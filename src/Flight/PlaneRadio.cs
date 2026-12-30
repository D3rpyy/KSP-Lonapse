// When a plane calls on the radio: takeoff, approach, final, go-around, touch and go, landing,
// once it stands still, and when the pilot wants to go again. Pure C#, no Unity or KSP, so the offline tests
// can fly it. ChatterDirector.Planes picks the lines. The limits are reasoned starting values, not tuned in the game.
using System;

namespace Lonapse
{
    public enum PlaneCall { None, Takeoff, Handoff, Inbound, Transfer, Approach, InSight, Final, GoAround, PassBy, TouchAndGo, Landed, Parked, Ready }

    /// <summary>One moment of the flight. Meters, m/s and seconds.</summary>
    public struct PlaneRadioInput
    {
        public bool plane, onGround;
        public bool runway;         // stands on the runway of that airfield
        public bool ready;          // physics runs, inside an atmosphere
        public GearState gear;
        public double height;       // wheels above the ground
        public double vs, speed;
        public double throttle;     // 0 to 1
        public double towerDist;    // along the ground to the airfield with a tower, infinity when there is none here
        public int field;           // which airfield that is, the distance jumps when it changes
        public double scale;        // PlaneRadio.Scale of the planet, 0 counts as 1
    }

    /// <summary>
    /// Landing anywhere looks the same: wheels down, low and sinking. So it also works for a base or another planet. Only
    /// near an airfield a plane that comes in from far is an approach before its wheels are down, when its descent ends there.
    /// </summary>
    public sealed class PlaneRadio
    {
        public const double TowerRange = 11000;    // the tower answers an approach from here, a fast plane earlier
        public const double TowerRangeMax = 18000, ApproachLead = 75;          // s of flight to the space center
        public const double InboundMin = 25000, InboundMax = 50000, InboundLead = 180;   // the same for the first call on the way back
        public const double ZoneIn = 16000;        // the radius of the tower, measured through the air
        public const double ZoneOut = 18000;       // a bit wider on the way out, so the edge does not flicker
        public const double FieldRange = 6000;     // the final call
        public const double SightRange = 8000;     // flying toward the runway from here it is in sight
        public const double ArriveHeight = 500;    // m above the field, a descent that ends lower there is meant to land
        public const double PassedBy = 5000;       // m further away than the closest point: the plane flew on
        public const double StopTime = 3;          // s on the ground without a break that end a flight, shorter is a bounce

        public const double ParkTime = 8;          // s standing still on the runway after a landing before the tower talks about it
        // Standing on the runway after a landing says nothing about another flight. The throttle does: closed, then open and kept open
        public const double PowerDown = 0.1, PowerUp = 0.6, PowerTime = 1;
        public const double TaxiSpeed = 15;        // m/s, slower with the throttle open can still be a plane that taxis
        public const double StandSpeed = 1;        // m/s, slower is standing still

        public const double StockRadius = 600000;  // m, the Kerbin that all these distances were made for

        /// <summary>How much wider the radius of a tower is on a bigger home planet (JNSQ, RSS). It grows with the square root:
        /// orbits and flights get longer there, but the planes and the runways stay the same. Never smaller than stock.</summary>
        public static double Scale(double bodyRadius)
        {
            return bodyRadius > StockRadius && !double.IsInfinity(bodyRadius) ? Math.Sqrt(bodyRadius / StockRadius) : 1;
        }

        /// <summary>Inside the radius of the tower. There only the tower talks, outside only Mission Control.</summary>
        public bool Zone { get; private set; }

        /// <summary>The wheels touched, but it can still be a bounce.</summary>
        public bool Settling { get { return tookOff && groundFor > 0; } }

        /// <summary>This plane has landed before and may get another clearance. For a vessel the player comes back to.</summary>
        public void LandedBefore() { landedOnce = parked = true; }

        /// <summary>The next flight is cleared, also when the plane was faster than the radio.</summary>
        public void Cleared() { landedOnce = false; }

        /// <summary>A plane that rolls means to take off. After a landing it can also be on its way to the hangar.</summary>
        public bool RollsOff(double speed, double throttle)
        {
            return landedOnce ? powerFor >= PowerTime && speed > TaxiSpeed : throttle > 0.3;
        }

        /// <summary>The crew has its hands full: leaving the ground, the last part of a landing and the roll after it.</summary>
        public bool Critical { get; private set; }

        /// <summary>On an approach, until the landing or a go-around.</summary>
        public bool Approaching { get { return approached; } }

        /// <summary>The pilot still has to make the first call after a handoff. The calls of the approach wait for it.</summary>
        public bool CheckingIn;

        private bool wasCheckingIn;
        private bool requested;     // asked to land here, and not landed, gone around or flown on yet
        private double closest, leavingFor;
        private bool aimed;         // the descent ended at the field, also when it got flatter since
        private bool known, tookOff, approached, final, low;
        private bool sighted;       // the runway was called in sight on this approach
        private bool touched;       // the wheels touched, and the plane has not climbed away or settled since
        private bool rolling;       // landed and not stopped yet, a takeoff now is a touch and go
        private bool landedOnce;    // landed, and not cleared for another flight yet
        private bool parked;        // the stop after that landing was called
        private bool idled;         // the throttle was closed while it stood there
        private double powerFor;
        private double edge = ZoneOut;     // the way out of the radius, further for a plane that called from far
        private double inboundFor;
        private int field;
        private double standFor, groundFor, airTime, sinceCall, approachFor, climbFor, wait, lowest, lastDist, closing;

        public void Reset()
        {
            Critical = CheckingIn = wasCheckingIn = requested = aimed = false;
            leavingFor = 0;
            edge = ZoneOut;
            inboundFor = 0;
            Zone = known = tookOff = approached = final = low = touched = rolling = landedOnce = parked = idled = false;
            powerFor = standFor = groundFor = airTime = sinceCall = approachFor = climbFor = wait = closing = 0;
            lowest = lastDist = double.PositiveInfinity;
        }

        public PlaneRadio() { Reset(); }

        public PlaneCall Update(PlaneRadioInput i, double dt)
        {
            if (!i.plane) { Reset(); return PlaneCall.None; }
            if (!i.ready || !(dt > 0) || double.IsNaN(i.height) || double.IsNaN(i.vs)) return PlaneCall.None;
            double scale = i.scale > 0 ? i.scale : 1, zoneOut = ZoneOut * scale;
            bool first = !known;
            if (first)
            {
                known = true;
                // loaded in flight: no takeoff to talk about. A plane that appears on the runway hangs a little above it at first
                if (!i.onGround && i.height > PlaneMoments.FlightHeight) { tookOff = true; airTime = 30; }
            }
            bool moved = !first && i.field != field;
            field = i.field;
            sinceCall += dt;
            if (wasCheckingIn && !CheckingIn) sinceCall = 0;   // the first call counts as one, the next keeps its distance
            wasCheckingIn = CheckingIn;
            bool holdCalls = CheckingIn && i.height > 300;     // lower down the landing matters more
            wait -= dt;
            double away = double.IsInfinity(i.towerDist) ? i.towerDist : Math.Sqrt(i.towerDist * i.towerDist + i.height * i.height);
            bool wasInside = Zone;
            if (moved)
            {
                // another airfield is closer now: nothing measured or said for the old one counts
                lastDist = double.PositiveInfinity;
                closing = inboundFor = approachFor = 0;
                edge = zoneOut;
                if (!i.onGround) approached = final = low = sighted = requested = aimed = false;
            }
            double lead = Math.Max(InboundMin * scale, Math.Min(InboundMax * scale, i.speed * InboundLead));
            // flying back: the first call comes minutes before the runway. Right after a handoff it would only be confusing
            bool returning = !Zone && !i.onGround && tookOff && away < lead && closing > 0.5 * i.speed && sinceCall > 40;
            inboundFor = returning ? inboundFor + dt : 0;
            if (Zone)
            {
                edge = Math.Max(zoneOut, Math.Min(edge, away + 4000 * scale));
                Zone = away < edge;
            }
            else if (away < ZoneIn * scale || inboundFor >= 3)
            {
                Zone = true;
                edge = Math.Max(zoneOut, away + 4000 * scale);
            }
            Critical = i.onGround ? tookOff || (rolling && i.speed > 15)
                : airTime < 12 || (approached && i.height < 300) || (i.gear == GearState.Down && i.height < 600 && (approached || i.vs < -1));
            if (i.onGround)
            {
                groundFor += dt;
                approachFor = climbFor = 0;
                standFor = i.speed < StandSpeed ? standFor + dt : 0;
                if (tookOff) touched = true;
                if (groundFor < StopTime) return PlaneCall.None;
                bool landed = tookOff;
                tookOff = approached = final = low = touched = requested = false;
                airTime = wait = 0;
                if (landed)
                {
                    rolling = landedOnce = true;
                    parked = idled = false;
                    powerFor = 0;
                    return Call(PlaneCall.Landed);
                }
                if (standFor > 0) rolling = false;
                if (!landedOnce) return PlaneCall.None;
                idled |= standFor > 0 && i.throttle <= PowerDown;
                powerFor = idled && i.throttle >= PowerUp ? powerFor + dt : 0;
                if (i.runway && standFor > 0 && powerFor >= PowerTime)
                {
                    landedOnce = false;
                    return Call(PlaneCall.Ready);
                }
                if (!parked && i.runway && standFor >= ParkTime && powerFor <= 0)
                {
                    parked = true;
                    return Call(PlaneCall.Parked);
                }
                return PlaneCall.None;
            }
            groundFor = standFor = powerFor = 0;
            airTime += dt;

            if (!double.IsInfinity(i.towerDist) && !double.IsInfinity(lastDist))
                closing += ((lastDist - i.towerDist) / dt - closing) * Math.Min(1, dt);
            else closing = 0;
            lastDist = i.towerDist;
            if (wasInside && !Zone)
            {
                approached = final = low = touched = rolling = requested = false;
                tookOff = true;
                return Call(PlaneCall.Handoff);
            }

            // straight from one radius into the next
            if (moved && Zone && wasInside && tookOff) return Call(PlaneCall.Transfer);

            // loaded inside the radius is not an arrival
            if (Zone && !wasInside && !first && tookOff) return Call(PlaneCall.Inbound);

            if (!tookOff)
            {
                if (airTime > 30) { tookOff = true; rolling = false; }   // a hop along the ground
                else if (airTime >= 4 && i.height > 25 && i.vs > 0)
                {
                    bool again = rolling;
                    tookOff = true;
                    rolling = false;
                    return Call(again ? PlaneCall.TouchAndGo : PlaneCall.Takeoff);
                }
                return PlaneCall.None;
            }

            climbFor = i.vs > 3 ? climbFor + dt : 0;
            if (touched && climbFor >= 2.5 && i.height > 25)
            {
                touched = approached = final = low = requested = false;
                approachFor = 0;
                wait = 25;
                return Call(PlaneCall.TouchAndGo);
            }

            // Asked to land and then flown on. With the wheels down it is a wide circuit, and a short way past the field can be
            // one too, so this waits until the plane is well past it.
            if (requested)
            {
                closest = Math.Min(closest, i.towerDist);
                bool leaving = i.gear != GearState.Down && i.height > 100 && closing < -0.5 * i.speed
                               && i.towerDist > Math.Max(SightRange, closest + PassedBy);
                leavingFor = leaving ? leavingFor + dt : 0;
                if (leavingFor >= 5 && sinceCall > 10 && Zone && !CheckingIn)
                {
                    requested = approached = final = low = false;
                    approachFor = 0;
                    wait = 60;
                    return Call(PlaneCall.PassBy);
                }
            }

            if (!approached)
            {
                bool inbound = i.towerDist < Math.Max(TowerRange, Math.Min(TowerRangeMax, i.speed * ApproachLead)) && i.towerDist > 2500 && closing > 0.5 * i.speed && i.speed < 350
                               && i.vs < -1 && i.height < 5000;
                // a shallow descent that still is high over the field only passes it
                aimed &= inbound;
                inbound = inbound && (aimed || i.gear == GearState.Down || i.height + i.vs * i.towerDist / closing < Math.Min(ArriveHeight, i.height / 2));
                bool landing = i.gear == GearState.Down && i.vs < -1 && i.height < 600;
                bool fixedGear = i.gear == GearState.None && i.vs < -1.5 && i.height < 200;
                approachFor = inbound || landing || fixedGear ? approachFor + dt : 0;
                aimed |= inbound && approachFor >= 4;   // the call may have to wait, and near the field a pilot levels off
                if (approachFor >= 4 && airTime > 40 && wait <= 0 && sinceCall > 10 && !holdCalls)
                {
                    approached = true;
                    sighted = aimed = false;
                    lowest = i.height;
                    requested = !double.IsInfinity(i.towerDist);
                    closest = i.towerDist;
                    leavingFor = 0;
                    return Call(PlaneCall.Approach);
                }
                return PlaneCall.None;
            }

            lowest = Math.Min(lowest, i.height);
            if (i.height < 100 && i.gear != GearState.Up) low = true;
            if (climbFor >= 2.5 && i.height > lowest + (low ? 25 : 300))
            {
                // high up it may come back or fly on, requested finds out
                bool around = low || final;
                if (around) requested = false;
                approached = final = low = false;
                approachFor = 0;
                wait = around ? 25 : 60;
                return around ? Call(PlaneCall.GoAround) : PlaneCall.None;
            }
            if (!final && !sighted && i.towerDist < SightRange && i.towerDist > 3000 && closing > 0.5 * i.speed && sinceCall > 12 && !holdCalls)
            {
                sighted = true;
                return Call(PlaneCall.InSight);
            }
            if (!final && i.towerDist < FieldRange && i.height < 300 && i.height > 40 && i.vs < -1 && i.gear != GearState.Up && sinceCall > 8)
            {
                final = true;
                return Call(PlaneCall.Final);
            }
            return PlaneCall.None;
        }

        private PlaneCall Call(PlaneCall c) { sinceCall = 0; return c; }

        /// <summary>The phrase event of a call, null when nobody has lines for it (a final away from the tower).</summary>
        public static string Event(PlaneCall c, bool tower)
        {
            switch (c)
            {
                case PlaneCall.Takeoff: return tower ? "tower_airborne" : "plane_takeoff";
                case PlaneCall.Handoff: return "tower_handoff";
                case PlaneCall.Inbound: return "control_handoff";
                case PlaneCall.Transfer: return "tower_transfer";
                case PlaneCall.Approach: return tower ? "tower_approach" : "plane_approach";
                case PlaneCall.InSight: return tower ? "tower_runway" : null;
                case PlaneCall.Final: return tower ? "tower_final" : null;
                case PlaneCall.GoAround: return tower ? "tower_go_around" : "plane_go_around";
                case PlaneCall.PassBy: return tower ? "tower_passing" : null;
                case PlaneCall.TouchAndGo: return tower ? "tower_touch_go" : "plane_touch_go";
                case PlaneCall.Parked: return tower ? "tower_parked" : null;
                case PlaneCall.Ready: return tower ? "tower_again" : null;
                case PlaneCall.Landed: return tower ? "tower_landed" : "plane_landed";
                default: return null;
            }
        }

        /// <summary>The same for a probe. It has no tower: Mission Control flies it and asks the tower for it. Its landing is
        /// in probe_landing. atField: near an airfield, only there is a runway to ask for.</summary>
        public static string ProbeEvent(PlaneCall c, bool atField)
        {
            switch (c)
            {
                case PlaneCall.Parked: return atField ? "probe_parked" : null;
                case PlaneCall.Ready: return atField ? "probe_again" : null;
                case PlaneCall.Takeoff: return "probe_takeoff";
                case PlaneCall.Approach: return "probe_approach";
                case PlaneCall.GoAround: return "probe_go_around";
                case PlaneCall.TouchAndGo: return "probe_touch_go";
                case PlaneCall.PassBy: return atField ? "probe_passing" : null;
                default: return null;
            }
        }

        private static readonly System.Text.RegularExpressions.Regex Address = new System.Text.RegularExpressions.Regex(
            @"(?<!Mission )\bControl\b(?=\s*([,.!?]|$)| (to|here|is|can|a|aquí|sigue|también)\b)");

        /// <summary>A line written for Mission Control, when the tower is on the air: the names in a call change with
        /// it. "Control," becomes "Tower," or "Torre,". Other uses of the word stay.</summary>
        public static string ForTower(string text, bool spanish)
        {
            return string.IsNullOrEmpty(text) ? text : Address.Replace(text, spanish ? "Torre" : "Tower");
        }

        /// <summary>The lines of a plane already name the right one, a handoff even names both.</summary>
        public static bool NamesItself(string ev)
        {
            return ev != null && (ev.StartsWith("tower_", StringComparison.Ordinal) || ev.StartsWith("plane_", StringComparison.Ordinal) || ev == "control_handoff");
        }

        /// <summary>Distance along the ground between two places, in meters. Angles in degrees.</summary>
        public static double GroundDistance(double lat1, double lon1, double lat2, double lon2, double radius)
        {
            const double D = Math.PI / 180;
            double a = Math.Sin((lat2 - lat1) * D / 2), b = Math.Sin((lon2 - lon1) * D / 2);
            double h = a * a + Math.Cos(lat1 * D) * Math.Cos(lat2 * D) * b * b;
            return 2 * radius * Math.Asin(Math.Min(1, Math.Sqrt(h)));
        }
    }
}
