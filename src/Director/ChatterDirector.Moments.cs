// The landing rating and the mayday of a plane. PlaneMoments decides when. A crew has the events landing_rating, mayday and
// mayday_down in Phrases/Crew/planes.tsv, a probe has probe_landing, probe_mayday and probe_mayday_down in
// Phrases/Probe/events.tsv.
using System;
using UnityEngine;

namespace Lonapse
{
    public partial class ChatterDirector
    {
        const float MomentMaxWait = 25f;     // s a mayday waits for a free radio
        const float RatingMaxWait = 45f;     // s the rating waits until the plane has slowed down
        const float MaydayQuiet = 20f;       // s without small talk after the call

        readonly PlaneMoments moments = new PlaneMoments();
        Vessel momentVessel;
        string momentEvent;
        float momentAt, quietUntil = -1f;
        bool momentCalm;                     // the rating, it waits for everything else
        bool partBroke, partBrokeBig;

        /// <summary>From the events: a part of the active vessel broke off or was destroyed.</summary>
        public void PlanePartBroke(bool big) { partBroke = true; partBrokeBig |= big; facts.PartBroke(); TouristsSawPartLost(); }

        /// <summary>This landing ends an emergency. It has its own exchange in place of the normal one.</summary>
        bool EmergencyLanding { get { return moments.Emergency || (moments.WasEmergency && clock - momentAt < 5f); } }

        /// <summary>A mayday goes before every other call of the plane.</summary>
        bool MaydayWaits { get { return momentEvent != null && !momentCalm; } }

        const double HoverSpeed = 3;    // m/s

        /// <summary>The numbers the rows can use in when.</summary>
        void MomentValues(System.Collections.Generic.Dictionary<string, double> nums)
        {
            nums["touch_ms"] = moments.TouchSink;
            nums["bounces"] = moments.Bounces;
            nums["engine_out"] = moments.EngineCause ? 1 : 0;
            nums["near_field"] = NearField ? 1 : 0;
            nums["off_runway"] = offRunway ? 1 : 0;
            nums["sunlit"] = ActiveVessel != null && ActiveVessel.directSunlight ? 1 : 0;
            nums["heat_shield"] = readShield != null ? 1 : 0;
            nums["air_hot"] = PacingRules.AirHot(host.stress.plasma) ? 1 : 0;
            nums["after_burn"] = AfterBurn ? 1 : 0;
            nums["from_pad"] = fromPad ? 1 : 0;
            nums["danger"] = danger.On ? 1 : 0;
            RoverValues(nums);
            SpinValues(nums);
            HavenValues(nums);
            FlightSample s = host.sample;
            nums["has_air"] = s.valid && s.atmDepth > 0 ? 1 : 0;
            nums["in_air"] = s.valid && s.atmDepth > 0 && s.alt < s.atmDepth ? 1 : 0;
            nums["has_chute"] = s.valid && s.chuteStowed ? 1 : 0;
            nums["chute_out"] = s.valid && s.chuteOpen ? 1 : 0;
            nums["main_chute"] = s.valid && s.mainStowed ? 1 : 0;
            nums["engine_on"] = s.valid && (s.thrust || engineBurns) ? 1 : 0;
            // 4: a rotor that lost too many blades. 3: a helicopter with a rotor that stopped, which has no engine for KSP
            // 2: the engine works and has fuel, so neither the lines about empty tanks nor those about no engine fit
            nums["no_engine"] = fuelShort.Active ? 2 : fuelOut.Active && !enginesAboard && host.sample.heli ? (host.sample.bladesFail ? 4 : 3) : fuelOut.Active && !enginesAboard ? 1 : 0;
            nums["list_again"] = listAgain ? 1 : 0;
            nums["stranded"] = strand.Stranded ? 1 : 0;
            nums["plane"] = s.valid && s.plane ? 1 : 0;
            nums["heli"] = s.valid && s.heli ? 1 : 0;
            nums["blades_lost"] = s.valid && s.heli ? s.bladesLost : 0;
            nums["blades_half"] = s.valid && s.heli && s.bladesHalf ? 1 : 0;
            nums["hover"] = s.valid && s.heli && !s.landed && s.srfSpeed < HoverSpeed ? 1 : 0;
            nums["tips"] = tip.Tipped ? Math.Min(TipWatch.Lines, tip.Said + 1) : 0;
            nums["late_call"] = lateCalled ? 1 : 0;
            nums["screamed"] = CrewScreamed ? 1 : 0;
            nums["after_spin"] = relief.About == Scream.Spin ? 1 : 0;
            nums["after_fall"] = relief.About == Scream.Fall ? 1 : 0;
            double slope = GroundSlope();
            if (!double.IsNaN(slope)) nums["slope"] = slope;
            nums["fuel_call"] = landing.HadFuelCall ? 1 : 0;
            nums["fast_call"] = landing.HadFastCall ? 1 : 0;
            nums["tower_air"] = RuntimeDelivery.TowerOnAir ? 1 : 0;
        }

        /// <summary>The steepest ground in degrees under the ship and along its path to the ground. The pilot brakes somewhere on
        /// that path, so the whole of it has to be flat before anybody may say so. NaN when the ground is far away or unknown,
        /// then no line talks about it.</summary>
        double GroundSlope()
        {
            const int Spots = 5;
            Vessel v = ActiveVessel;
            FlightSample s = host.sample;
            if (v == null || v.mainBody == null || v.mainBody.pqsController == null || !s.valid) return double.NaN;
            bool down = s.landed || v.LandedOrSplashed;
            if (!down && (s.vs > -1 || FlightSampler.Height(v) > LandingReader.StartHeight * 1.5)) return double.NaN;
            try
            {
                Vector3d up = v.upAxis, here = v.CoMD;
                Vector3d path = down ? Vector3d.zero : Vector3d.Exclude(up, v.srf_velocity) * Math.Min(120, FlightSampler.Height(v) / -s.vs);
                double worst = 0;
                int spots = path.magnitude < SlopeAway ? 1 : Spots;
                for (int i = 0; i < spots; i++)
                    worst = Math.Max(worst, SlopeAt(v, here + path * (spots > 1 ? i / (spots - 1.0) : 0)));
                return worst;
            }
            catch (Exception e) { Log.Exception("GroundSlope", e); return double.NaN; }
        }

        const double SlopeAway = 15;   // m to each side of a spot

        internal static double SlopeAt(Vessel v, Vector3d p)
        {
            CelestialBody b = v.mainBody;
            Vector3d up = v.upAxis, north = Vector3d.Exclude(up, v.north).normalized * SlopeAway, east = Vector3d.Cross(up, north);
            Func<Vector3d, double> height = x => GroundAt(b, b.GetLatitude(x), b.GetLongitude(x));
            return LandingReader.Slope(height(p + east), height(p - east), height(p + north), height(p - north), SlopeAway);
        }

        /// <summary>The slope where the ship comes down with its speed of now, four times a second. In a hover it looks a few
        /// seconds ahead. NaN above 400 m or when it is unknown.</summary>
        double SlopeAhead(Vessel v, double vs)
        {
            if (v.mainBody.pqsController == null || FlightSampler.Height(v) > 400) return double.NaN;
            if (clock - slopeAt < 0.25f && clock >= slopeAt && ReferenceEquals(v, slopeShip)) return slopeAhead;
            slopeAt = clock;
            slopeShip = v;
            double time = Math.Min(20, FlightSampler.Height(v) / Math.Max(2, -vs));
            try { slopeAhead = SlopeAt(v, v.CoMD + Vector3d.Exclude(v.upAxis, v.srf_velocity) * time); }
            catch (Exception e) { slopeAhead = double.NaN; Log.Exception("SlopeAhead", e); }
            return slopeAhead;
        }
        /// <summary>The height of the ground or the sea. Without a sea it can be below zero.</summary>
        static double GroundAt(CelestialBody b, double lat, double lon) { return b.TerrainAltitude(lat, lon, !b.ocean); }

        /// <summary>The ground along the way the ship falls, for the suicide burn. It reads a few spots per frame and starts again
        /// when it has them all. Null while it is unknown, and for a ship that comes straight down.</summary>
        GroundPath PathAhead(Vessel v, LateInput i, float dt)
        {
            CelestialBody b = v.mainBody;
            double side = Math.Sqrt(Math.Max(0, i.speed * i.speed - i.vs * i.vs));
            if (!ReferenceEquals(v, pathShip) || !ReferenceEquals(b, pathBody) || !i.ready || i.onGround || i.vs > -5 || side < 8 || b.pqsController == null)
            {
                pathNow = null; pathAt = null; pathWait = 0;
                pathShip = v; pathBody = b;
                return null;
            }
            double moved = side * dt * b.Radius / i.radius;
            if (pathNow != null) pathNow.Moved += moved;
            pathMoved += moved;
            pathWait -= dt;
            try
            {
                if (pathAt == null && pathWait <= 0)
                {
                    i.path = pathNow;
                    double reach = LateBurn.Reach(i);
                    pathWait = 0.3f;
                    if (reach < 30) return pathNow;
                    pathAt = GroundPath.Spots(reach);
                    pathHeight = new double[pathAt.Length];
                    pathLat = new double[pathAt.Length];
                    pathLon = new double[pathAt.Length];
                    Vector3d up = v.upAxis, ahead = Vector3d.Exclude(up, v.srf_velocity).normalized;
                    for (int k = 0; k < pathAt.Length; k++)
                    {
                        double turn = pathAt[k] / b.Radius;
                        Vector3d p = b.position + (up * Math.Cos(turn) + ahead * Math.Sin(turn)) * b.Radius;
                        pathLat[k] = b.GetLatitude(p);
                        pathLon[k] = b.GetLongitude(p);
                    }
                    pathDone = 0;
                    pathMoved = 0;
                }
                for (int k = 0; k < 5 && pathAt != null; k++)
                {
                    pathHeight[pathDone] = GroundAt(b, pathLat[pathDone], pathLon[pathDone]);
                    if (++pathDone < pathAt.Length) continue;
                    pathNow = new GroundPath(pathAt, pathHeight) { Moved = pathMoved };
                    pathAt = null;
                }
            }
            catch (Exception e) { pathNow = null; pathAt = null; pathWait = 5; Log.Exception("PathAhead", e); }
            return pathNow;
        }
        GroundPath pathNow;
        double[] pathAt, pathHeight, pathLat, pathLon;
        double pathMoved;
        float pathWait;
        int pathDone;
        Vessel pathShip;
        CelestialBody pathBody;

        double slopeAhead = double.NaN;
        float slopeAt = -1f;
        Vessel slopeShip;

        void SetMoment(string ev, bool calm)
        {
            momentEvent = ev;
            momentCalm = calm;
            momentAt = clock;
            rtNumbersAt = -100f;
        }

        /// <summary>Every frame, before PlaneTick.</summary>
        void MomentTick(bool hold)
        {
            Vessel v = ActiveVessel;
            if (!ReferenceEquals(v, momentVessel)) { momentVessel = v; moments.Reset(); momentEvent = null; quietUntil = -1f; }
            bool broke = partBroke, big = partBrokeBig;
            partBroke = partBrokeBig = false;
            FlightSample s = host.sample;
            if (v == null || host.warnings == null || !s.valid || s.eva || host.railsWarp) { momentEvent = null; return; }
            // it waits for its flight, so nothing that happens here is a landing
            if (v.situation == Vessel.Situations.PRELAUNCH) { moments.Reset(); momentEvent = null; return; }
            WarningInput w = host.warnings.input;
            PlaneMoment m = moments.Update(new MomentInput
            {
                plane = s.plane, ready = w.ready && w.inAir, onGround = w.onGround, height = w.height, vs = w.vs,
                thrust = s.thrust, engineOut = s.planeEngineOut, parts = v.parts.Count, broke = broke, brokeBig = big,
            }, Time.deltaTime);
            bool probe = host.probeMode;
            if (m == PlaneMoment.Mayday)
            {
                SetMoment(probe ? "probe_mayday" : "mayday", false);
                climbTalkAt = -1f;
                Log.Info("Plane moment: mayday, " + (moments.EngineCause ? "engine out" : "lost parts") + " at " + w.height.ToString("0") + " m");
            }
            else if (m == PlaneMoment.Landed)
            {
                NoteLandingPlace(v);
                Log.Info("Plane moment: landed with " + moments.TouchSink.ToString("0.0") + " m/s down, " + moments.Bounces + " bounces"
                         + (moments.WasEmergency ? ", after a mayday" : "") + (offRunway ? ", not on the airfield" : ""));
                if (v.situation == Vessel.Situations.SPLASHED && !moments.WasEmergency) momentEvent = null;   // has its own exchange
                else if (moments.WasEmergency) SetMoment(probe ? "probe_mayday_down" : "mayday_down", false);
                else SetMoment(probe ? "probe_landing" : "landing_rating", true);
            }
            if (clock < quietUntil) holdoff = Math.Max(holdoff, 0.5f);
            if (momentEvent == null) return;
            bool rating = momentCalm, mayday = momentEvent == "mayday" || momentEvent == "probe_mayday";
            string why = InWreck(v) || (!mayday && AftermathOn) ? "it is a wreck now"
                : mayday && w.onGround ? "already on the ground"
                : !mayday && !w.onGround ? "in the air again"
                : clock - momentAt > (rating ? RatingMaxWait : MomentMaxWait) ? "no free radio" : null;
            if (why != null) { Log.Info("Plane moment: " + momentEvent + " dropped, " + why); momentEvent = null; return; }
            if (!rating) holdoff = Math.Max(holdoff, 0.5f);
            if (hold || (rating && (planeEvent != null || CriticalNow))) return;
            if (probe ? ProbeSay(momentEvent) : CrewMoment(rating))
            {
                if (mayday) quietUntil = clock + MaydayQuiet;
                momentEvent = null;
            }
        }

        /// <summary>True when it was said or never can be. The crew rates its landing among themselves, a pilot alone
        /// does it on the radio.</summary>
        bool CrewMoment(bool rating)
        {
            if (!TakeoffAirFree) return false;
            if (rating && CrewScene(momentEvent, true)) return true;   // forced: a hard landing is tense, and that would end a chat
            if (!LaunchAirFree) return false;
            PlayLaunchScene(momentEvent, 0f);
            return true;
        }
    }
}
