// When somebody aboard screams, and which kind of scream fits. Pure C#, so the offline tests can drive it.
// The recordings are in Sounds/screams/<kind>_<m|f>, made by audio/build_screams.py.
using System;

namespace Lonapse
{
    public enum Scream { None, Yelp, Spin, Fall, Impact, Gasp, Whimper }   // the last two come from GaspRules

    public struct ScreamInput
    {
        public bool ready;           // physics runs and somebody can scream
        public bool down;            // on the ground or in the water
        public bool partLost;        // a part of the ship was destroyed since the last tick
        public bool plane;           // flies as a plane, so it can pull up
        public bool air;
        public bool chuteOpen;       // a parachute opens, opens further or opens by itself, so it can still get better (ChuteWatch)
        public bool chuteFull;       // the open ones do all they can
        public double slows;         // m/s2 that it brakes now, measured, below 0 when it gets faster. Only used with a parachute
        public bool chutePacked;     // somebody can still open one
        public double height, vs, gravity;
        public double side;          // m/s along the ground
        public double stopAccel;     // m/s2 at full thrust, NaN or 0 when nothing can brake
        public double stopSpeed;     // m/s the fuel can still take away, NaN when unknown
        public double wallTime;      // s until a plane flies into a slope or a building, 0 for none. Measured a few times a second
        public bool spinWait;        // everybody who could scream about the spin did so a moment ago
        public bool longWait;        // a mayday is on the air, the long scream of a spin must not cut it off
        public double stress;        // 0..1, of the ship
        public double spinTime;      // s that the ship is out of control (StressModel.lossOfControlTime)
    }

    /// <summary>Knows when a parachute can still get better and how much the ship brakes, so one that is too small does not
    /// keep the crew calm.</summary>
    public sealed class ChuteWatch
    {
        public const double Opening = 3;   // s until an open one pulls with all it has

        double fullFor, last;
        bool known;

        public bool Hope { get; private set; }
        public bool Full { get; private set; }
        public double Slows { get; private set; }   // m/s2

        public void Reset() { fullFor = Slows = 0; known = Hope = Full = false; }

        public void Update(bool armed, bool half, bool full, double vs, double dt)
        {
            if (!(dt > 0)) return;
            if (known) Slows += ((vs - last) / dt - Slows) * Math.Min(1, dt / 0.5);
            last = vs;
            known = true;
            fullFor = full && !half ? fullFor + dt : 0;
            Hope = armed || half || (full && fullFor < Opening);
            Full = full && !Hope;
        }
    }

    public struct FallInput
    {
        public bool counts;          // it falls, with an engine that has fuel and no other one or parachute left for later
        public bool thrust;          // an engine burns, so the drag can not be measured
        public bool air;             // the world has air
        public double height, vs, side, gravity;
        public double drag;          // m/s2 that everything but gravity pulls, 0 without air
        public double density, groundDensity;   // of the air here and at the ground
        public double stopAccel, stopSpeed;     // the same as in ScreamInput
    }

    /// <summary>Knows long before the ground that the fuel is not enough. High up the ship is still slow or the air is thin, so
    /// this works out how fast it will be down there.</summary>
    public sealed class FallWatch
    {
        public const double After = 2, Until = 3;   // s before they believe it, and before they believe it is fine again
        public const double Margin = 0.95;          // of the speed at the ground. The drag changes near the speed of sound
        public const double Longest = 300;          // s, a fall that takes longer is not worked out

        double dragOf, shortFor, fineFor;           // dragOf: m/s2 for every (m/s)2 and kg/m3

        public bool Short { get; private set; }
        public double Ground { get; private set; }  // m/s down at the ground, NaN when unknown

        public FallWatch() { Reset(); }

        public void Reset() { dragOf = shortFor = fineFor = 0; Short = false; Ground = double.NaN; }

        public void Update(FallInput i, double dt)
        {
            if (!(dt > 0)) return;
            if (!i.counts) { Reset(); return; }
            double v2 = i.vs * i.vs + i.side * i.side;
            if (i.air && !i.thrust && v2 > 2500 && i.drag > 0.3 && i.density > 0)
            {
                double now = i.drag / (v2 * i.density);
                dragOf = dragOf > 0 ? dragOf + (now - dragOf) * Math.Min(1, dt) : now;
            }
            Ground = Fall(i, dragOf);
            bool bad = false;
            if (!double.IsNaN(Ground))
                bad = !ScreamRules.CanStop(new ScreamInput { air = i.air, height = i.height, vs = i.air ? -Ground * Margin : i.vs, side = i.side,
                                                             gravity = i.gravity, stopAccel = i.stopAccel, stopSpeed = i.stopSpeed });
            shortFor = bad ? shortFor + dt : 0;
            fineFor = bad ? 0 : fineFor + dt;
            if (shortFor >= After) Short = true;
            else if (fineFor >= Until) Short = false;
        }

        /// <summary>The speed at the ground when nobody brakes. NaN when the drag is not known yet or the fall takes too long.</summary>
        public static double Fall(FallInput i, double dragOf)
        {
            double down = -i.vs, side = i.side, h = Math.Max(0, i.height), g = i.gravity;
            if (!(g > 0) || (i.air && !(dragOf > 0 && i.density > 0))) return double.NaN;
            double grows = i.air && h > 1 && i.groundDensity > i.density ? Math.Log(i.groundDensity / i.density) / h : 0;
            double start = h;
            for (double t = 0; t < Longest; t += 0.1)
            {
                if (h <= 0) return down;
                double k = i.air ? dragOf * i.density * Math.Exp(grows * (start - h)) * Math.Sqrt(down * down + side * side) : 0;
                // divided, so a strong drag can not turn the ship around
                down = (down + g * 0.1) / (1 + k * 0.1);
                side /= 1 + k * 0.1;
                h -= down * 0.1;
            }
            return double.NaN;
        }
    }

    public sealed class ScreamRules
    {
        public const double CrashSpeed = 20;       // m/s at the ground that is worth a scream
        public const double SideSpeed = 50;        // m/s along the ground that a ship without air does not survive, picked by feel
        public const double ChuteTime = 1;        // s before the ground that a parachute has to be open
        public const double ImpactLead = 0.9;      // s before the ground. The recordings are longer, so the crash cuts them off
        public const double WallLead = 1.1, WallSure = 0.3;   // s, a slope that close can not be missed anymore
        public const double FallLead = 8, PackedLead = 4;   // s before the ground, later while there is still a parachute to open
        public const double FallGap = 2.5, YelpGap = 15, SpinGap = 25;   // FallGap: who does not scream yet joins in
        public const double SafeAfter = 1, DownAfter = 0.15;   // s until a held scream stops, after a rescue and on the ground

        public const double LongSpinAfter = 10, LongSpinGap = 60, LongSpinTime = 6;   // s of spinning, between two starts, and how long it is held

        public const double StressDrop = 0.06, PeakFades = 0.02;   // so far under its recent peak the stress goes down. The peak fades per s, so an old bang is forgotten

        double sinceLong, longLeft, peak;
        double wallSeen, wallLeft, wallFor, doomedFor, safeFor, sinceFall, sinceYelp, sinceSpin, quiet, calmFor;
        bool impactDone;

        /// <summary>The last scream is out, so a part that breaks now is the crash.</summary>
        public bool ImpactSaid { get { return impactDone; } }

        /// <summary>The crash is seconds away and nothing helps anymore. Nobody talks now, they scream.</summary>
        public bool Certain { get; private set; }

        /// <summary>The long scream goes on. It starts with the fall or the last second and ends when they are saved, a short
        /// moment later, because the height and the wall are not steady. Sliding wreckage can still be dangerous.</summary>
        public bool Holding { get; private set; }

        /// <summary>The long scream of a spin that goes on and on. Nobody is about to crash, so the talk is not cut off for it.</summary>
        public bool LongSpin { get { return longLeft > 0 && !Holding; } }

        /// <summary>Any long scream goes on.</summary>
        public bool Long { get { return Holding || LongSpin; } }

        public ScreamRules() { Reset(); }

        public void Reset()
        {
            doomedFor = safeFor = quiet = wallSeen = wallFor = 0;
            wallLeft = double.PositiveInfinity;
            sinceFall = sinceYelp = sinceSpin = sinceLong = 1e6;
            longLeft = peak = 0;
            calmFor = 0;
            impactDone = Certain = Holding = false;
        }

        /// <summary>The Sounds folder of a kind for one gender.</summary>
        public static string Folder(Scream s, bool female)
        {
            return "screams/" + s.ToString().ToLowerInvariant() + (female ? "_f" : "_m");
        }

        public static string Subtitle(Scream s)
        {
            switch (s)
            {
                case Scream.Yelp: return "Aah!";
                case Scream.Spin: return "Aa-a-a-aah!";
                case Scream.Fall: return "Aaaaaah!";
                case Scream.Impact: return "AAAAAAH!";
                case Scream.Gasp: return "[gasps]";
                case Scream.Whimper: return "[whimpers]";
                default: return null;
            }
        }

        /// <summary>Seconds until the ship hits the ground. In the air the drag holds the speed about where it is.</summary>
        public static double TimeLeft(ScreamInput i)
        {
            double sink = -i.vs, h = Math.Max(0, i.height);
            if (!(sink > 0)) return double.PositiveInfinity;
            if (i.air || !(i.gravity > 0)) return h / sink;
            return (Math.Sqrt(sink * sink + 2 * i.gravity * h) - sink) / i.gravity;
        }

        /// <summary>Nothing can prevent a hard crash anymore, not even full thrust or pulling up. An open parachute can.</summary>
        public static bool Doomed(ScreamInput i)
        {
            if (i.down || !(i.vs < -5)) return false;
            if (i.chuteOpen && TimeLeft(i) > ChuteTime) return false;
            if (i.chuteOpen || i.chuteFull) i.vs = -ChuteSpeed(i);
            if (i.plane && i.air)
            {
                // A pullout already in progress needs no reaction time.
                if (i.slows > 0 && i.vs * i.vs < 2 * i.slows * i.height) return false;
                return StressModel.PlaneGround(i.vs, i.height, i.gravity) >= 0.95f;
            }
            return !CanStop(i);
        }

        /// <summary>The speed at the ground under parachutes that stay as they are, from how much they brake now. With drag the
        /// speed goes to the one where drag and gravity are equal.</summary>
        public static double ChuteSpeed(ScreamInput i)
        {
            double sink = -i.vs, drag = (i.gravity + i.slows) / (sink * sink);
            if (!(drag > 1e-9)) return sink;
            double end = i.gravity / drag;
            return Math.Sqrt(end + (sink * sink - end) * Math.Exp(-2 * drag * Math.Max(0, i.height)));
        }

        /// <summary>
        /// Is there a burn that still ends in a soft enough landing? The latest burn costs the least fuel, so this goes back
        /// up from the ground until it meets the fall of the ship. It must be sure, so the engine gets a tenth extra, because
        /// a ship gets lighter, and the fuel a twentieth.
        /// </summary>
        public static bool CanStop(ScreamInput i)
        {
            double sink = -i.vs, h = Math.Max(0, i.height), g = Math.Max(0, i.gravity);
            double accel = i.stopAccel > 0 ? i.stopAccel * 1.1 : 0;
            double fuel = double.IsNaN(i.stopSpeed) ? double.PositiveInfinity : i.stopSpeed * 1.05;
            // without air nothing slows it down along the ground either
            double side = i.air || !(i.side > SideSpeed) ? 0 : i.side - SideSpeed;
            // in air the drag already holds the ship at about this speed, without air it gets faster all the way down
            double fastest = i.air ? sink : Math.Sqrt(sink * sink + 2 * g * h);
            if (side > 0 && (accel <= 0 || fuel < side)) return false;
            if (fastest <= CrashSpeed) return true;
            double step = (fastest - CrashSpeed) / 60, up = 0, used = 0;
            for (int n = 0; n < 60; n++)
            {
                double v = CrashSpeed + (n + 0.5) * step;
                if (!i.air && v * v >= sink * sink + 2 * g * (h - up)) break;   // from here up it just falls
                double brake = accel - g + (i.air ? g * (v / sink) * (v / sink) : 0);
                if (brake <= 0.01) return false;
                up += v * step / brake;
                used += accel * step / brake;
                if (up > h || Math.Sqrt(used * used + side * side) > fuel) return false;
            }
            return true;
        }

        public Scream Update(ScreamInput i, double dt)
        {
            if (!(dt > 0)) return Scream.None;
            sinceLong += dt;
            peak = Math.Max(i.stress, peak - PeakFades * dt);
            // the spin stopped or they calm down, so the scream ends too, a short moment later
            if (longLeft > 0 && (!i.ready || i.down || !(i.spinTime > 0) || Calms(i))) longLeft = Math.Min(longLeft, i.down ? DownAfter : SafeAfter);
            longLeft = Math.Max(0, longLeft - dt);
            Scream s = Pick(i, dt);
            bool movingWreck = i.ready && i.down && (Math.Abs(i.vs) > 5 || i.side > 15 || i.spinTime > 0);
            if (movingWreck && i.partLost && !Holding)
            {
                impactDone = true;
                s = Say(Scream.Impact);
            }
            calmFor = Certain || movingWreck ? 0 : calmFor + dt;
            if (s == Scream.None && LongSpinStarts(i))
            {
                sinceLong = sinceSpin = 0;
                longLeft = LongSpinTime;
                return Say(Scream.Fall);
            }
            if (s == Scream.Fall || s == Scream.Impact) { Holding = true; longLeft = 0; calmFor = 0; }
            else if (calmFor > (i.down ? DownAfter : SafeAfter)) Holding = false;
            return s;
        }

        bool Calms(ScreamInput i) { return i.stress < peak - StressDrop; }

        bool LongSpinStarts(ScreamInput i)
        {
            return i.ready && !i.down && !i.longWait && i.spinTime >= LongSpinAfter && sinceLong > LongSpinGap && quiet <= 0
                   && !Holding && !Certain && !impactDone && !Calms(i);
        }

        Scream Pick(ScreamInput i, double dt)
        {
            quiet = Math.Max(0, quiet - dt);
            sinceFall += dt; sinceYelp += dt; sinceSpin += dt;
            if (!i.ready) { doomedFor = wallFor = 0; Certain = false; return Scream.None; }

            // it is not measured every frame, so count down in between
            if (!(i.wallTime > 0) || i.down) { wallLeft = double.PositiveInfinity; wallFor = 0; }
            else
            {
                wallLeft = i.wallTime != wallSeen ? i.wallTime : wallLeft - dt;
                wallFor += dt;
            }
            wallSeen = i.wallTime;
            bool wall = wallFor > WallSure && wallLeft <= WallLead;

            if (wall) safeFor = 0;
            if (Doomed(i)) { doomedFor += dt; safeFor = 0; }
            else
            {
                doomedFor = 0;
                if (!wall) safeFor += dt;
                if (safeFor > 1) impactDone = false;   // saved, the next fall is a new one
            }
            double left = doomedFor > 0 ? TimeLeft(i) : double.PositiveInfinity;
            double lead = i.chutePacked ? PackedLead : FallLead;
            Certain = wall || left <= ImpactLead || (doomedFor > 0.6 && left < lead);
            // the last one goes before everything, also when somebody just screamed
            if (!impactDone && (wall || left <= ImpactLead)) { impactDone = true; return Say(Scream.Impact); }
            if (quiet > 0 || impactDone) return Scream.None;
            if (Holding && !Certain) return Scream.None;
            if (!Long && i.partLost && sinceYelp > YelpGap) { sinceYelp = 0; return Say(Scream.Yelp); }
            // a short moment first, the height under a ship jumps at a cliff
            if (Certain && sinceFall > FallGap && left > ImpactLead + 1)
            {
                sinceFall = 0;
                return Say(Scream.Fall);
            }
            if (!Long && !i.down && !i.spinWait && i.spinTime >= StressModel.LossOfControlTime && sinceSpin > SpinGap) { sinceSpin = 0; return Say(Scream.Spin); }
            return Scream.None;
        }

        Scream Say(Scream s) { quiet = 2.5; return s; }
    }

    /// <summary>They screamed, and then it went well after all. Once it is calm again somebody says something about it.</summary>
    public sealed class ReliefWatch
    {
        public const double Calm = 3, GiveUp = 25, Gap = 60;   // s

        bool scared;
        double calmFor, sinceLast = 1e6;

        /// <summary>What the scare was, so a line about a spin or a fall only comes after one. None when there is none to talk about.</summary>
        public Scream About { get; private set; }

        /// <summary>The danger is over and the line still has to come.</summary>
        public bool Due { get { return scared && calmFor >= Calm; } }
        /// <summary>The same, or it is nearly over. Other talk waits for a moment.</summary>
        public bool Waiting { get { return scared && calmFor > 0; } }

        public void Reset() { scared = false; calmFor = 0; About = Scream.None; }

        public void Done() { Reset(); sinceLast = 0; }

        /// <summary>kind: what they scream now. danger: it can still go wrong. broken: it did, the crash has its own lines.</summary>
        public void Update(Scream kind, bool danger, bool broken, double dt)
        {
            if (!(dt > 0)) return;
            sinceLast += dt;
            if (broken) { Reset(); return; }
            // a yelp is about a part that is gone, and nobody is relieved about that
            if ((kind == Scream.Fall || kind == Scream.Spin || kind == Scream.Impact) && sinceLast > Gap) { scared = true; calmFor = 0; About = kind; }
            if (!scared) return;
            calmFor = danger ? 0 : calmFor + dt;
            if (calmFor > GiveUp) Reset();   // too late to mention it
        }
    }
}
