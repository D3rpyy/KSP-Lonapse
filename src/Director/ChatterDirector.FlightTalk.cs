// What the crew, or the probe with Mission Control, says about the flight itself: a ship that fell over after the landing,
// a fall without fuel, an engine nobody lights, and the climb and the fall under 10 km. FlightWatch decides when, this file
// reads the ship and plays the events land_tipped, fuel_out, fuel_out_fall, engine_wait, low_climb and low_fall from
// Phrases/Crew/readout.tsv and Phrases/Probe/readout.tsv. While one of them has the flight there is no small talk.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lonapse
{
    public partial class ChatterDirector
    {
        const float FlightTalkAir = 3f;        // s of quiet air before the next word about the flight
        const float LowTalkStress = 0.6f;      // above it the crew has other things to say

        readonly WarpTalk warpTalk = new WarpTalk();
        readonly TipWatch tip = new TipWatch();
        readonly FuelWatch fuelOut = new FuelWatch();
        readonly FuelWatch fuelShort = new FuelWatch();   // there is fuel, but not enough to stop
        readonly FallWatch fall = new FallWatch();
        bool solidSpare;                       // a solid motor that is still off
        readonly EngineWatch engineWait = new EngineWatch();
        readonly SteadyPlane steadyPlane = new SteadyPlane();
        readonly LowWatch low = new LowWatch();
        readonly StrandWatch strand = new StrandWatch();
        bool rcsFuel;
        double rcsSpeed, engineSpeed;   // m/s that the RCS and the best engine still give

        /// <summary>The crew already talks about the ground that comes closer, the cockpit does not have to.</summary>
        public bool GroundIsKnown { get { return fuelOut.Active || fuelShort.Active || lateBurn.Waiting; } }

        Vessel talkVessel;
        float shipScanAt = -1f, chuteSeenAt = -100f;
        bool enginesAboard, engineUsable, engineOff, engineBurns, wasFlightOnly, wasSteady, fuelAlarm;
        Guid fuelOutShip;                      // the ship whose first call was made, also after a walk outside
        int lowTalks, engineTalks, scanParts;

        /// <summary>No small talk: low over the ground, without fuel, or while they wait for an engine. A steady plane, a stable
        /// orbit and a ship on the ground are not in here.</summary>
        bool FlightOnly { get { return (strand.Busy && !host.railsWarp) || (!host.evaMode && (low.Low || fuelOut.Active || fuelShort.Active || engineWait.Waiting || lateBurn.Waiting)); } }

        void ResetFlightTalk()
        {
            tip.Reset(); fuelOut.Reset(); fuelShort.Reset(); fall.Reset(); engineWait.Reset(); steadyPlane.Reset(); low.Reset();
            host.stress.fuelFear = 0f;
            shipScanAt = -1f;
            chuteSeenAt = -100f;
            enginesAboard = engineUsable = engineOff = engineBurns = wasFlightOnly = wasSteady = fuelAlarm = false;
            lowTalks = engineTalks = 0;
        }

        /// <summary>An orbit that does not come down by itself, or a path that leaves the body.</summary>
        static bool OrbitHolds(Vessel v)
        {
            Orbit o = v.orbit;
            CelestialBody b = v.mainBody;
            if (o == null || b == null || v.LandedOrSplashed) return false;
            // KSP wants a lot of room over the mountains. A low orbit of a moon is no fall either
            double lowest = b.atmosphere ? b.atmosphereDepth : Math.Min(5000, Math.Max(1000, b.minOrbitalDistance - b.Radius));
            return o.PeA > lowest || (o.eccentricity >= 1 && v.verticalSpeed > 0 && !(b.atmosphere && v.altitude < b.atmosphereDepth));
        }

        /// <summary>Every frame, after ReadoutTick and GroundTick.</summary>
        void FlightTalkTick(float dt, bool hold)
        {
            warpTalk.Update(host.warpChatter, dt);
            Vessel v = ActiveVessel;
            FlightSample s = host.sample;
            if (!ReferenceEquals(v, talkVessel)) { talkVessel = v; ResetFlightTalk(); }
            StrandTick(v, s, dt, hold);
            if (v == null || !s.valid || s.eva || host.evaMode || AftermathOn || InWreck(v) || v.vesselType == VesselType.Debris) { ResetFlightTalk(); return; }
            if (host.railsWarp || s.packed) return;
            // also right at a separation, the engine that just left still counted as running
            if (clock - shipScanAt > 1f || v.parts.Count != scanParts)
            {
                shipScanAt = clock;
                scanParts = v.parts.Count;
                try { ScanShip(v); }
                catch (Exception e) { engineUsable = true; engineOff = false; Log.Exception("ScanShip", e); }
            }
            float game = Time.deltaTime;
            bool air = s.atmDepth > 0, inAir = air && s.alt < s.atmDepth, flies = s.plane && inAir;
            bool down = s.landed || water.Afloat || v.LandedOrSplashed || v.situation == Vessel.Situations.PRELAUNCH;
            bool holds = OrbitHolds(v);
            if (s.chuteOpen) chuteSeenAt = clock;

            bool free = !hold && TakeoffAirFree && !RadioAudible && airEventPrio == 0 && pendingEvents.Count == 0
                        && readTalk == null && readUrgent == null && readRendering == 0;
            bool quiet = free && clock - Math.Max(lastRadioClock, lastChatClock) > FlightTalkAir;

            TipTick(v, s, down, flies, game, hold, free);
            bool safe = down || holds || (s.heli ? s.rotorCarries : s.plane && air) || s.rover || (s.rotorLift && !s.heli) || (air && (s.chuteStowed || s.chuteOpen));
            FuelOutTick(v, s, safe, inAir, game, hold, quiet);
            FuelShortTick(v, s, safe, inAir, game, hold, quiet);

            var lit = new EngineInput
            {
                ready = !down && !holds && !flies && !s.rover && !s.rotorLift, stage = v.currentStage, parts = v.parts.Count,
                running = engineBurns, canLight = engineOff, wanted = s.throttle > 0.05 || s.vs < -5,
            };
            bool waits = engineWait.Update(lit, game);
            if (waits && free && !fuelOut.Active && !fuelShort.Active && !lateBurn.Open && !launchCalls.Leaving && !(readLive && landing.Busy && s.h < 500))
            {
                engineWait.Spoke();
                SayFlight("engine_wait", engineTalks++);
            }

            bool steady = SteadyTick(s, flies, down, game);
            LowCall call = low.Update(!down && !holds && !s.rover && !steady, s.h, s.vs, game);
            if (call != LowCall.None && quiet && LowTalkFits(s)) SayLow(call);

            bool only = FlightOnly;
            if (only && !wasFlightOnly && HasChatItems() && !chatForced) DropChat("talk about the flight");
            if (only != wasFlightOnly) Log.Info("Small talk " + (only ? "stops: " + (fuelOut.Active ? "no fuel" : fuelShort.Active ? "not enough fuel" : engineWait.Waiting ? "no engine is on" : lateBurn.Waiting ? "a late burn" : strand.Busy ? "no way to come back" : "low flight") : "may go on"));
            wasFlightOnly = only;
        }

        /// <summary>Engines in every stage: is there one, does one still have something to burn, and does one wait to be lit.</summary>
        void ScanShip(Vessel v)
        {
            bool aboard = false, usable = false, off = false, burns = false, litUsable = false, oxygen = v.mainBody != null && v.mainBody.atmosphereContainsOxygen;
            engineSpeed = 0;
            double solidNow = 0, solidMax = 0, solidLit = 0, solidIsp = 0;
            foreach (Part p in v.parts)
            {
                if (p == null) continue;
                foreach (PartModule m in p.Modules)
                {
                    var e = m as ModuleEngines;
                    if (e == null || !(e.maxThrust > 0)) continue;
                    if (FlightSampler.Solid(e))
                    {
                        foreach (PartResource r in p.Resources)
                        {
                            if (r.resourceName != "SolidFuel") continue;
                            solidMax += r.maxAmount * r.info.density;
                            if (e.finalThrust > 0f) solidLit += r.maxAmount * r.info.density;
                            else if (!e.EngineIgnited) solidNow += r.amount * r.info.density;
                        }
                        if (e.atmosphereCurve != null) solidIsp = Math.Max(solidIsp, e.atmosphereCurve.Evaluate(0f));
                        continue;
                    }
                    // a jet is no engine where there is no oxygen
                    if (FlightSampler.BreathesAir(e) && !oxygen) continue;
                    aboard = true;
                    if (e.finalThrust > 0f) { burns = usable = litUsable = true; continue; }
                    if (FlightSampler.RanDry(p, e)) continue;
                    usable = true;
                    engineSpeed = Math.Max(engineSpeed, SpeedLeft(p, e, v.totalMass));
                    if (e.EngineIgnited) litUsable = true; else off = true;
                }
            }
            double mass = v.totalMass;
            solidSpare = false;
            if (FlightSampler.Push(mass, solidMax, solidIsp) >= FlightSampler.SmallSolid) aboard = true;
            if (FlightSampler.Push(mass, solidLit, solidIsp) >= FlightSampler.SmallSolid) burns = usable = litUsable = true;
            if (FlightSampler.Push(mass, solidNow, solidIsp) >= FlightSampler.SmallSolid) { usable = off = solidSpare = true; engineSpeed = double.PositiveInfinity; }
            rcsFuel = false;
            rcsSpeed = 0;
            if (!usable || engineSpeed < WayHome.Drops)
            {
                bool lands = false;
                RcsLands(v, mass, ref aboard, ref lands);
                if (lands) { usable = true; engineSpeed = Math.Max(engineSpeed, rcsSpeed); }
            }
            enginesAboard = aboard;
            engineUsable = usable;
            engineBurns = burns;
            engineOff = off && !litUsable;
        }

        /// <summary>m/s that this engine can still give with the fuel it reaches.</summary>
        static double SpeedLeft(Part p, ModuleEngines e, double mass)
        {
            if (e.propellants == null || e.atmosphereCurve == null) return double.PositiveInfinity;
            double fuel = 0;
            foreach (Propellant pr in e.propellants)
            {
                PartResourceDefinition def = pr != null && pr.name != "IntakeAir" ? PartResourceLibrary.Instance.GetDefinition(pr.id) : null;
                if (def == null) continue;
                double amount, max;
                p.GetConnectedResourceTotals(pr.id, pr.GetFlowMode(), out amount, out max, true);
                fuel += amount * def.density;
            }
            // something without a weight, that says nothing about the speed
            return fuel > 0 ? WayHome.Speed(mass, fuel, e.atmosphereCurve.Evaluate(0f)) : double.PositiveInfinity;
        }

        /// <summary>A small lander can come down on its RCS. One nozzle of every block counts, the others point elsewhere.</summary>
        readonly Dictionary<int, double> rcsTanks = new Dictionary<int, double>();

        void RcsLands(Vessel v, double mass, ref bool aboard, ref bool usable)
        {
            double all = 0, fed = 0;
            double isp = 0;
            rcsTanks.Clear();
            foreach (ModuleRCS r in v.FindPartModulesImplementing<ModuleRCS>())
            {
                if (r == null || !r.moduleIsEnabled || !(r.thrusterPower > 0)) continue;
                all += r.thrusterPower;
                bool dry = false;
                foreach (Propellant pr in r.propellants)
                {
                    double amount, max;
                    r.part.GetConnectedResourceTotals(pr.id, pr.GetFlowMode(), out amount, out max, true);
                    dry |= !(amount > 0.01);
                    double had;
                    PartResourceDefinition def = PartResourceLibrary.Instance.GetDefinition(pr.id);
                    // the blocks share a tank, and one without a crossfeed has its own small one
                    if (def != null) rcsTanks[pr.id] = Math.Max(rcsTanks.TryGetValue(pr.id, out had) ? had : 0, amount * def.density);
                }
                if (dry) continue;
                fed += r.thrusterPower;
                if (r.atmosphereCurve != null) isp = Math.Max(isp, r.atmosphereCurve.Evaluate(0f));
            }
            double fuel = 0;
            foreach (double t in rcsTanks.Values) fuel += t;
            rcsSpeed = fed > 0 ? WayHome.Speed(mass, fuel, isp) : 0;
            // the gravity on the ground. High above a planet it is so small that the RCS of a capsule looked like a landing engine
            CelestialBody b = v.mainBody;
            double need = mass * (b != null ? b.gravParameter / (b.Radius * b.Radius) : host.sample.gravity) * 1.1;
            if (all > need) aboard = true;
            if (fed > need) usable = true;
            rcsFuel = fed > 0;
        }

        // ---------------- it fell over ----------------

        void TipTick(Vessel v, FlightSample s, bool down, bool flies, float dt, bool hold, bool free)
        {
            Transform t = v.rootPart != null ? v.rootPart.transform : null;
            if (t == null) return;
            Vector3 up = t.InverseTransformDirection((Vector3)v.upAxis);
            bool due = tip.Update(new TipInput
            {
                onGround = down, height = s.h, x = up.x, y = up.y, z = up.z,
                // a capsule under a parachute lies down however it likes
                counts = !s.rover && !flies && clock - chuteSeenAt > 5f && v.situation != Vessel.Situations.SPLASHED,
            }, dt);
            if (tip.Tipped) StopParty();
            if (!due || hold) return;
            if (tip.Said == 0)
            {
                // nobody finishes a nice word about the landing while the ship falls over
                if (airEventPrio > 0) return;
                readTalk = null;
                PreemptChatter(false);
                Log.Info("The ship fell over after the landing");
            }
            else if (!free) return;
            rtNumbersAt = -100f;
            SayFlight("land_tipped", 0);
            tip.Spoke();
            rtNumbersAt = -100f;
            holdoff = Math.Max(holdoff, 6f);
        }

        // ---------------- no fuel ----------------

        void FuelOutTick(Vessel v, FlightSample s, bool safe, bool inAir, float dt, bool hold, bool quiet)
        {
            var i = new FuelInput
            {
                ready = true, engines = enginesAboard, usable = engineUsable, safe = safe, height = s.h, vs = s.vs, gravity = s.gravity,
                airHeight = s.atmDepth > 0 && !inAir ? s.alt - s.atmDepth : 0,
            };
            if (engineUsable && v.id == fuelOutShip) fuelOutShip = Guid.Empty;
            bool was = fuelOut.Active, due = fuelOut.Update(i, dt);
            host.stress.fuelFear = fuelOut.Active ? (float)fuelOut.Fear : 0f;
            if (!fuelOut.Active) { if (was) Log.Info("Out of fuel: it is over"); fuelAlarm = false; return; }
            double left = FuelWatch.TimeLeft(i);
            if (!fuelAlarm)
            {
                fuelAlarm = true;
                fuelAt = -1f;   // "low on fuel" is old news
                rtNumbersAt = -100f;
                Log.Info((enginesAboard ? "Out of fuel: no engine can help anymore, " : s.heli ? (s.bladesFail ? "No way to stop: too many blades are gone, " : "No way to stop: the rotor stands still, ") : "No way to stop: no engine aboard, ") + s.h.ToString("0") + " m up, about " + left.ToString("0") + " s left");
                if (v.id == fuelOutShip) fuelOut.Known();
                else if (fuelOut.First) host.PlayReadSfx("sfx/fuel_light");
                return;
            }
            if (!due || hold) return;
            ReadWay way = TalkWay();
            if (way == ReadWay.None) return;
            if (fuelOut.First)
            {
                if (airEventPrio > 0) return;
                PreemptChatter(false);
                readTalk = null;
                SayEvent("fuel_out", way);
                fuelOutShip = v.id;
            }
            else if (!SayFalling(fuelOut, left, way, quiet)) return;
            fuelOut.Spoke(left, rng.NextDouble());
        }

        /// <summary>The talk between the first call and the crash. False when there is no room for it now.</summary>
        bool SayFalling(FuelWatch w, double left, ReadWay way, bool quiet)
        {
            // no numbers anymore near the ground, they panic, and Mission Control does most of it
            if (left < FuelWatch.LastPart)
            {
                if (!TakeoffAirFree || RadioAudible || airEventPrio > 0 || readRendering > 0) return false;
                if (way != ReadWay.Pair || !ReadSignal || w.Follow % 3 == 2 || !SayEvent("fuel_out_last", ReadWay.Control)) SayEvent("fuel_out_last", way);
                return true;
            }
            if (!quiet) return false;
            SayFlight("fuel_out_fall", w.Follow);
            return true;
        }

        // ---------------- fuel, but not enough ----------------

        void FuelShortTick(Vessel v, FlightSample s, bool safe, bool inAir, float dt, bool hold, bool quiet)
        {
            bool air = s.atmDepth > 0;
            var f = new FallInput
            {
                // a later stage or a solid motor can still save them, and that is not worked out
                counts = !safe && s.vs < -5 && engineUsable && !fuelOut.Active && !stopLater && !solidSpare && host.stress.stopAccel > 0,
                thrust = s.thrust, air = air, height = s.h, vs = s.vs, gravity = s.gravity,
                side = Math.Sqrt(Math.Max(0, s.srfSpeed * s.srfSpeed - s.vs * s.vs)),
                drag = inAir ? s.g * 9.81 : 0, density = s.atmDensity,
                stopAccel = host.stress.stopAccel, stopSpeed = host.stress.stopSpeed,
            };
            if (air && f.counts)
            {
                double ground = Math.Max(0, s.alt - s.h);
                f.groundDensity = v.mainBody.GetDensity(v.mainBody.GetPressure(ground), v.mainBody.GetTemperature(ground));
            }
            fall.Update(f, dt);
            var i = new FuelInput
            {
                ready = true, engines = true, usable = !fall.Short, safe = safe, height = s.h, vs = s.vs, gravity = s.gravity,
                airHeight = air && !inAir ? s.alt - s.atmDepth : 0,
            };
            bool was = fuelShort.Active, due = fuelShort.Update(i, dt);
            if (fuelShort.Active != was)
                Log.Info(was ? "Not enough fuel: it is over" : "Not enough fuel to stop: " + s.h.ToString("0") + " m up, about " + FuelWatch.TimeLeft(i).ToString("0") + " s left, "
                         + fall.Ground.ToString("0") + " m/s at the ground, fuel for " + f.stopSpeed.ToString("0") + " m/s, brakes " + f.stopAccel.ToString("0.0") + " m/s2");
            if (!fuelShort.Active) return;
            host.stress.fuelFear = Math.Max(host.stress.fuelFear, (float)fuelShort.Fear);
            if (!due || hold) return;
            ReadWay way = TalkWay();
            if (way == ReadWay.None) return;
            double left = FuelWatch.TimeLeft(i);
            if (fuelShort.First)
            {
                if (airEventPrio > 0) return;
                PreemptChatter(false);
                readTalk = null;
                SayEvent("fuel_short", way);
            }
            else if (!SayFalling(fuelShort, left, way, quiet)) return;
            fuelShort.Spoke(left, rng.NextDouble());
        }

        // ---------------- no way to come back ----------------

        float strandScanAt = -100f;
        bool strandCanMove;
        double homeNeeds;   // m/s, see SpeedHome
        Vessel strandVessel;
        readonly HashSet<string> strandDone = new HashSet<string>();   // ships that had the whole talk

        /// <summary>The least speed that this path still needs to come home, in m/s. 0: it comes down through the air of home by itself,
        /// also after it leaves a moon. NaN when the path is not known. Infinity far from home, where leaving the planet does not help.</summary>
        static double SpeedHome(Vessel v)
        {
            Orbit o = v.orbit;
            for (int n = 0; n < 6 && o != null && o.referenceBody != null; n++, o = o.nextPatch)
            {
                CelestialBody b = o.referenceBody;
                double mu = b.gravParameter;
                // on its way out the lowest point is behind it
                if (b.isHomeWorld && n == 0 && v.verticalSpeed > 0 && (o.eccentricity >= 1 || o.patchEndTransition == Orbit.PatchTransitionType.ESCAPE)) return double.PositiveInfinity;
                if (b.isHomeWorld) return WayHome.Lower(mu, o.eccentricity < 1 ? o.ApR : double.NaN, o.PeR, b.Radius + (b.atmosphere ? b.atmosphereDepth : 0));
                if (o.patchEndTransition == Orbit.PatchTransitionType.ESCAPE || o.patchEndTransition == Orbit.PatchTransitionType.ENCOUNTER)
                {
                    // KSP looks no further. Only from a moon of home, or in front of a planet, it may still go well
                    if (o.nextPatch == null || !o.nextPatch.activePatch || o.nextPatch.referenceBody == null)
                        return NextToHome(b) || IsSun(b) ? double.NaN : double.PositiveInfinity;
                    continue;
                }
                // around the sun nothing small helps
                // and who leaves Jool is not home yet
                if (!NextToHome(b)) return double.PositiveInfinity;
                if (o.eccentricity >= 1) return double.NaN;
                double r = n == 0 ? b.Radius + v.altitude : o.ApR;
                return Math.Max(1, WayHome.Escape(mu, r, o.PeR, b.Radius + (b.atmosphere ? b.atmosphereDepth : 0), o.semiMajorAxis));
            }
            return double.NaN;
        }

        static bool IsSun(CelestialBody b) { return b.referenceBody == null || ReferenceEquals(b.referenceBody, b); }

        /// <summary>A moon of home, so who leaves it is close to home.</summary>
        static bool NextToHome(CelestialBody b) { return !IsSun(b) && b.referenceBody.isHomeWorld; }

        /// <summary>No engine and no RCS can bring the ship home: in space, or on another world, also as a wreck. Or a kerbal
        /// is outside there without a ship. A ship with fuel left for its engine may still make it, that
        /// is not worked out. The last drops and the fuel of the RCS are, because every capsule has some.</summary>
        void StrandTick(Vessel v, FlightSample s, float dt, bool hold)
        {
            if (!ReferenceEquals(v, strandVessel)) { strandVessel = v; strand.NewShip(); strandScanAt = -100f; }
            NoteShips();
            InsideTick(v, hold);
            RescueTick(v, hold, dt);
            if (v == null || !s.valid || v.vesselType == VesselType.Debris) { strand.Reset(); return; }
            if (host.railsWarp || s.packed || v.mainBody == null) return;
            bool wreck = InWreck(v), down = s.landed || v.LandedOrSplashed || v.situation == Vessel.Situations.PRELAUNCH;
            if (!s.eva && (clock - strandScanAt > 2f || clock < strandScanAt))
            {
                strandScanAt = clock;
                try { ScanShip(v); homeNeeds = down ? double.NaN : SpeedHome(v); strandCanMove = WayHome.CanMove(engineBurns, engineUsable, engineSpeed, rcsFuel, rcsSpeed, down, homeNeeds); strand.HadEngines |= enginesAboard; }
                catch (Exception e) { strandCanMove = true; Log.Exception("StrandTick", e); }
            }
            double far;
            Vessel ship = ShipNear(v, out far);
            // the rest of the wreck is no help
            if (ship != null && InWreck(ship)) ship = null;
            bool home = v.mainBody.isHomeWorld;
            bool holds = !down && OrbitHolds(v);
            bool longFall = !down && !holds && !s.eva && !host.probeMode && StrandWatch.LongFall(home, s.alt > s.atmDepth,
                FuelWatch.TimeLeft(new FuelInput { height = s.h, vs = s.vs, gravity = s.gravity }));
            Haven place = home || host.probeMode ? Haven.None : HavenNow(v);
            var i = new StrandInput { ready = down ? !home : (holds || longFall) && (s.eva || homeNeeds != 0), after = longFall ? 5 : down || s.eva ? 20 : 10 };
            if (s.eva)
            {
                i.counts = true;
                i.canMove = v.evaController != null && v.evaController.OnALadder;
                // after a crash only a ship that can leave is a way home. Without one, somebody next to any ship is just out for a walk
                i.helpNear = wreck && down ? place == Haven.Ride || ownFlies
                    : (ship != null && (down || s.evaPropFrac > 0.02 || far < 30)) || (place != Haven.None && (down || s.evaPropFrac > 0.02));
            }
            else
            {
                i.canMove = strandCanMove;
                // a cabin that never had an engine and stands next to another one is part of a base, nobody is stuck there
                i.helpNear = host.probeMode ? ship != null
                    : place == Haven.Ride || (!wreck && (havenTug || (place != Haven.None && (!down || !strand.HadEngines))));
                bool stays = v.vesselType == VesselType.Station || v.vesselType == VesselType.Base || (v.vesselType == VesselType.Relay && !s.heli) || host.stationMode;
                i.counts = strand.Counts(stays, s.roverCraft, wreck, host.probeMode, down);
            }
            string key = wreck ? WreckKey : v.id.ToString();
            bool was = strand.Stranded;
            StrandCall call = strand.Update(i, AftermathOn || Somber || TimeWarp.CurrentRate > 1.01f, dt);
            if (i.canMove || i.helpNear) strandDone.Remove(key);
            else if (strand.Stranded && strandDone.Contains(key)) { strand.Known(); call = StrandCall.None; }
            if (strand.Stranded != was)
            {
                rtNumbersAt = -100f;
                if (strand.Stranded && !host.probeMode && !wreck && !s.eva)
                {
                    stuckShip = v.id;
                    stuckCrew.Clear();
                    foreach (ProtoCrewMember m in v.RealCrew()) if (m != null) stuckCrew.Add(m.name);
                }
                Log.Info(strand.Stranded ? "Stranded: no way to come back from " + v.mainBody.bodyName + (wreck ? ", in a wreck" : s.eva ? ", outside" : "") : "Not stranded anymore");
                // coming back to a ship that had its talk is no news
                if (host.face != null && (!strand.Stranded || !strandDone.Contains(key)))
                {
                    if (strand.Stranded) host.face.Happened("stranded");
                    else if (i.canMove || i.helpNear) host.face.Happened("rescued");
                }
            }
            // stuck, but not without a roof: one exchange about that place instead of the calls for a rescue
            bool roof = down && (place == Haven.Shelter || place == Haven.Dark);
            if (roof && strand.Busy && havenSaid == key) { strand.Known(); call = StrandCall.None; }
            if (strand.Done) strandDone.Add(key);
            if (call == StrandCall.None || hold) return;
            if (!TakeoffAirFree || RadioAudible || airEventPrio > 0 || pendingEvents.Count > 0 || readTalk != null || readUrgent != null || readRendering > 0
                || clock - Math.Max(lastRadioClock, lastChatClock) < FlightTalkAir) return;
            ReadWay way = TalkWay(true);
            if (way == ReadWay.None) return;
            // outside there is nobody next to you
            if (s.eva && way == ReadWay.Pair) way = ReadSignal ? ReadWay.Control : ReadWay.Alone;
            else if (way == ReadWay.Pair && ReadSignal && strand.Said % 2 == 0) way = ReadWay.Control;
            StopParty();
            if (roof)
            {
                if (!SayEvent(HavenEvent(place), way)) { strand.Retry(); return; }
                havenSaid = key;
                strand.Known();
                strandDone.Add(key);
                return;
            }
            string ev = call == StrandCall.Open ? "stranded_open" : call == StrandCall.Talk ? "stranded" : "stranded_bridge";
            bool landedReply = strand.LandingReply(v.situation == Vessel.Situations.LANDED, s.eva);
            Predicate<PhraseScene> only = null;
            if (call == StrandCall.Talk)
                only = x => x.Id.StartsWith("rd_stranded_landed_", StringComparison.Ordinal) == landedReply;
            if (!SayEvent(ev, way, only)) { strand.Retry(); return; }
            if (call == StrandCall.Bridge) holdoff = Math.Max(holdoff, 10f);
            strand.Spoke(call, rng.NextDouble());
            if (strand.Done) { strandDone.Add(key); Log.Info("Stranded: back to the normal talk"); }
        }

        const double FuelFinePercent = 25;     // less than this is not "fuel is fine"
        readonly Dictionary<PhraseScene, bool> praisesFuel = new Dictionary<PhraseScene, bool>();
        float fuelNowAt = -100f;
        double fuelNow = double.NaN;
        Vessel fuelNowShip;

        /// <summary>Percent in the stage that burns, 0 when it is empty, NaN when unknown.</summary>
        double FuelNow
        {
            get
            {
                Vessel v = ActiveVessel;
                if (v == null) return double.NaN;
                if (fuelOut.Active) return 0;
                if (ReferenceEquals(v, fuelNowShip) && clock - fuelNowAt < 1f && clock >= fuelNowAt) return fuelNow;
                fuelNowShip = v;
                fuelNowAt = clock;
                return fuelNow = StageFuelPercent(v, false);
            }
        }

        // ---------------- low flight ----------------

        /// <summary>A plane in steady cruise keeps its small talk, also under 10 km.</summary>
        bool SteadyTick(FlightSample s, bool flies, bool down, float dt)
        {
            WarningInput w = host.warnings != null ? host.warnings.input : WarningInput.None;
            bool steady = steadyPlane.Update(new SteadyInput
            {
                plane = flies && w.ready, onGround = down, engineOut = s.planeEngineOut || s.engineOut, thrust = s.thrust,
                warning = host.warnings != null && (host.warnings.rules.Active != PlaneWarning.None || host.warnings.rules.Rattle),
                approach = planeRadio.Approaching || planeRadio.Critical || moments.Emergency,
                height = w.height, vs = w.vs, speed = w.speed, bank = Math.Abs(w.bank), load = w.load, fuel = s.fuelFrac,
            }, dt);
            if (steady != wasSteady) { wasSteady = steady; Log.Info(steady ? "The plane flies steady, small talk is fine" : "The plane is not steady anymore"); }
            return steady;
        }

        bool LowTalkFits(FlightSample s)
        {
            return !fuelOut.Active && !fuelShort.Active && !engineWait.Waiting && !lateBurn.Open && !ReadoutHold && !CriticalNow && !launchCalls.Leaving
                   && waitingLaunch == LaunchCall.None && !(liftoffAt >= 0f && !liftoffDone) && planeEvent == null && momentEvent == null && clock >= quietUntil
                   && !planeRadio.Approaching && (climbTalkAt < 0f || climbTalkAt - clock > 10f)
                   && (host.countdown == null || !host.countdown.Running) && host.stress.stress < LowTalkStress && !CommentWaits && !runtimeChatPending && !danger.Spins;
        }

        void SayLow(LowCall call)
        {
            bool ok = SayFlight(call == LowCall.Climb ? "low_climb" : "low_fall", lowTalks++);
            low.Spoke(ok ? RadioRate : 0.25, rng.NextDouble());
        }

        // ---------------- who says it ----------------

        /// <summary>With two aboard and a signal every third one is for Mission Control.</summary>
        bool SayFlight(string ev, int turn)
        {
            ReadWay way = TalkWay();
            if (way == ReadWay.None) return false;
            if (way == ReadWay.Pair && turn % 3 == 2 && ReadSignal && SayEvent(ev, ReadWay.Control)) return true;
            return SayEvent(ev, way);
        }

        /// <summary>One kerbal aboard has nobody on the intercom, so everything it says goes out with an open microphone, also
        /// when nobody can hear it. With the radio off in the settings the cabin voice stays.</summary>
        bool SoloOnAir
        {
            get { return !host.evaMode && host.roster.voices.Count == 1 && host.settings.radioEnabled && !radioSilent; }
        }

        bool QueueSoloMic(KerbalVoice k, List<PhraseEntry> lines, float delay)
        {
            int start = count;
            if (!QueueOpenMic(k, null, lines)) return false;
            queue[(head + start) % Capacity].startDelay = delay;
            return true;
        }

        // ---------------- a kerbal on top of a ship ----------------

        static readonly RaycastHit[] standHits = new RaycastHit[16];
        static Vessel standVessel;
        static float standAt = -1f;
        static bool standOnShip;

        /// <summary>The kerbal outside stands on a part of a vessel. KSP calls that landed, but it is not the ground.</summary>
        static bool OnShip(Vessel v)
        {
            if (v == null || !v.isEVA) return false;
            float now = Time.unscaledTime;
            if (ReferenceEquals(v, standVessel) && now - standAt < 0.2f && now >= standAt) return standOnShip;
            standVessel = v;
            standAt = now;
            standOnShip = false;
            try
            {
                int n = Physics.RaycastNonAlloc(v.CoM, -(Vector3)v.upAxis, standHits, 1.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                float best = float.MaxValue;
                for (int i = 0; i < n; i++)
                {
                    Part p = standHits[i].collider != null ? standHits[i].collider.GetComponentInParent<Part>() : null;
                    if ((p != null && ReferenceEquals(p.vessel, v)) || standHits[i].distance >= best) continue;
                    best = standHits[i].distance;
                    standOnShip = p != null;
                }
            }
            catch (Exception e) { Log.Exception("OnShip", e); }
            return standOnShip;
        }
    }
}
