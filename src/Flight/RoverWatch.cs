// Knows when a ship is a rover, measures the drive and says when there is something to talk about.
// RoverRecord is what has to survive a load, it is in the save with the flight log. RoverPace decides how much is said.
// Pure code: no Unity or KSP references, so the offline tests can compile it.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Lonapse
{
    /// <summary>What one rover did, kept in the save.</summary>
    public sealed class RoverRecord
    {
        public const int MaxRecords = 40;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public string id = "";
        public bool drives;             // it showed that it is a rover, also when KSP calls it a ship
        public double driven;           // m, all its drives together
        public int marks;               // how many of RoverWatch.Marks were called
        public int broken = -1;         // broken wheels the last time somebody looked, -1 when nobody did
        public double lastDrove = -1;   // game time
        public string from = "";        // the ship or base where it set off, empty when there was none
        public bool away;               // it went away from there

        public string ToValue()
        {
            return string.Join("|", new[] { Trip.Clean(id), drives ? "1" : "0", driven.ToString("R", Inv), marks.ToString(Inv), broken.ToString(Inv),
                                            lastDrove.ToString("R", Inv), Trip.Clean(from), away ? "1" : "0" });
        }

        /// <summary>Null when it makes no sense.</summary>
        public static RoverRecord FromValue(string s)
        {
            string[] p = (s ?? "").Split('|');
            double driven, last;
            int marks, broken;
            if (p.Length != 8 || p[0].Length == 0 || !Read(p[2], out driven) || !int.TryParse(p[3], out marks) || !int.TryParse(p[4], out broken) || !Read(p[5], out last)) return null;
            return new RoverRecord { id = p[0], drives = p[1] == "1", driven = Math.Max(0, driven), marks = Math.Max(0, marks), broken = Math.Max(-1, broken),
                                     lastDrove = last, from = p[6], away = p[7] == "1" };
        }

        static bool Read(string s, out double d)
        {
            return double.TryParse(s, NumberStyles.Float, Inv, out d) && !double.IsNaN(d) && !double.IsInfinity(d);
        }
    }

    public struct RoverInput
    {
        public bool marked;             // the type is Rover
        public bool mayBe;              // Ship, Lander or Probe
        public bool plane;
        public int wheels, motors;      // wheels without the landing legs, and how many of them have a motor
        public int touching, broken;    // wheels on the ground, broken wheels
        public bool down;               // on the ground, water does not count
        public bool thrust;
        public double speed, vs, gravity, height;
        public double rough;            // m/s2, how much the vertical acceleration jumps around
        public double slope;            // degrees of the ground, NaN when unknown
        public double ux, uy, uz;       // up, seen from the ship
        public double vx, vy, vz;       // the way it moves, seen from the ship
        public double ut;
    }

    public enum RoverMoment { None, Go, Bump, Jump, Slope, Fast, Slide, Wheel, Fixed, Rolled, Upright, Mark, Idle }

    /// <summary>Tells a jump of a rover from a flight. A jump starts on the ground, without an engine, and does not last long.
    /// Anything else in the air flies: a rocket with the type Rover, a rover that is flown somewhere or one in orbit.</summary>
    public sealed class RoverAir
    {
        public const float LongestJump = 60f;       // s, more than a jump on a small moon takes
        public const float ShortHop = 2f;           // s under thrust, a rover with thrusters that bounces is still a rover
        public const float FirstDrive = 20f;        // m on the ground before it is a rover again

        bool flew, touched;
        float driven;

        /// <summary>s since the wheels last touched the ground.</summary>
        public float Time { get; private set; }
        /// <summary>It flies, and stays that way until it is on the ground again.</summary>
        public bool Flies { get; private set; }

        /// <summary>It is a ship for now and no rover: it flies, or it landed and did not drive yet. So a lander stage with a rover
        /// on it has the landing of a lander. Until it touches the ground nobody knows better.</summary>
        public bool Ship { get { return flew || !touched; } }

        public RoverAir() { Reset(); }

        /// <summary>A part came off on the ground. That can be the stage that carried the rover.</summary>
        public void Split() { if (touched && Time == 0f) flew = false; }

        /// <summary>Another ship. Until it touches the ground nobody saw it jump.</summary>
        public void Reset() { Time = driven = 0f; Flies = true; flew = touched = false; }

        /// <summary>lifted: an engine or a rotor holds it up.</summary>
        public void Update(bool landed, bool lifted, float speed, float dt)
        {
            if (landed)
            {
                Time = 0f;
                Flies = false;
                touched = true;
                if (flew && speed > RoverWatch.Moves && (driven += speed * dt) >= FirstDrive) flew = false;
                return;
            }
            Time += dt;
            if (lifted || Time > LongestJump) Flies = true;
            if (Flies && Time > ShortHop) { flew = true; driven = 0f; }
        }
    }

    public sealed class RoverWatch
    {
        public const double Learn = 100;            // m on motor wheels before a ship counts as a rover
        public const double StartDrive = 50;        // m
        public const double EndDrive = 60;          // s standing still
        public const double Moves = 0.3;            // m/s
        public const double LongStop = 1800;        // s of game time, after that they say again that they leave
        const double TakeoffTime = 3, TakeoffHeight = 5, SettleTime = 1;
        const double SlopeTime = 2, SlideTime = 0.8, SlideSpeed = 4, SlideAngle = 35, BumpSpeed = 3, RolledTime = 2, UprightTime = 2, RolledAngle = 60;
        /// <summary>km that are worth a word, each once per rover.</summary>
        public static readonly double[] Marks = { 1, 5, 10, 25, 50, 100 };

        public double FastSpeed = 8, FastTime = 5, JumpTime = 0.7, SlopeAngle = 20, BumpRough = 5, IdleTime = 600;

        public RoverRecord Record { get; private set; }
        /// <summary>It counts as a rover now.</summary>
        public bool IsRover { get; private set; }
        public bool Driving { get; private set; }
        /// <summary>A drive that just ended keeps its numbers until the next one.</summary>
        public double Drive { get; private set; }
        public double TopSpeed { get; private set; }
        public double LongestJump { get; private set; }
        /// <summary>The roughest moment of this drive. It goes to the log, so the limit for a bump can be tuned on real drives.</summary>
        public double Roughest { get; private set; }
        public double Steepest { get; private set; }
        public double LastJump { get; private set; }
        /// <summary>The mark of the last RoverMoment.Mark, in km.</summary>
        public double LastMark { get; private set; }
        public bool Rolled { get; private set; }
        public bool Uphill { get; private set; }
        public int Broken { get; private set; }
        public int Wheels { get; private set; }

        double learned, still, thrustUp, airTime, jump, settled, fast, steep, slide, rolled, upright, idle;
        bool said, known, slopeDone, bumped;
        double ux, uy, uz, fx, fy, fz;              // up and ahead of the rover itself, learned while it drives
        bool hasUp, hasAhead;

        public void Reset(RoverRecord record)
        {
            Record = record ?? new RoverRecord();
            IsRover = Driving = Rolled = said = known = slopeDone = bumped = hasUp = hasAhead = false;
            Drive = TopSpeed = LongestJump = Roughest = Steepest = LastJump = LastMark = 0;
            learned = still = thrustUp = airTime = jump = settled = fast = steep = slide = rolled = upright = idle = 0;
            Broken = Math.Max(0, Record.broken);
            Wheels = lastWheels = 0;
        }

        /// <summary>Weak gravity makes a jump of every bump, so there it takes longer to count.</summary>
        public double JumpLimit(double gravity) { return JumpTime * Math.Max(1, Math.Min(15, Math.Sqrt(9.81 / Math.Max(0.01, gravity)))); }
        /// <summary>What is fast on the Mun is a calm drive at home.</summary>
        public double FastLimit(double gravity) { return FastSpeed * (1 + Math.Min(1, Math.Max(0, gravity) / 9.81)); }

        static double Angle(double ax, double ay, double az, double bx, double by, double bz)
        {
            double a = Math.Sqrt(ax * ax + ay * ay + az * az), b = Math.Sqrt(bx * bx + by * by + bz * bz);
            if (a < 1e-6 || b < 1e-6) return 0;
            return Math.Acos(Math.Max(-1, Math.Min(1, (ax * bx + ay * by + az * bz) / (a * b)))) * 180 / Math.PI;
        }

        /// <summary>Every frame of an unpacked ship. The moment that matters most comes first, the others wait a frame.</summary>
        public RoverMoment Update(RoverInput i, double dt)
        {
            if (Record == null) Reset(null);
            if (double.IsNaN(dt) || dt <= 0) return RoverMoment.None;
            Wheels = i.wheels;

            // it flies away: a ship that landed again has to show once more that it drives
            thrustUp = !i.down && i.thrust && i.height > TakeoffHeight ? thrustUp + dt : 0;
            bool gone = i.plane || thrustUp > TakeoffTime;
            if (gone) { if (!i.marked) Record.drives = false; learned = 0; Record.lastDrove = -1; Record.from = ""; Record.away = false; hasUp = hasAhead = false; Stop(); }

            bool rolls = i.motors > 0 && !i.thrust && !i.plane;
            if (i.down && rolls && i.speed > Moves && i.speed < 200 && !Record.drives && i.mayBe && i.touching > 0 && (learned += i.speed * dt) >= Learn) Record.drives = true;
            IsRover = !i.plane && (i.marked || (i.mayBe && Record.drives));

            RoverMoment hit = Trouble(i, dt);
            Measure(i, dt, gone, rolls || i.marked && !i.thrust);
            if (hit != RoverMoment.None) return hit;
            if (!IsRover || gone) return RoverMoment.None;
            if (Driving && !said && Drive >= StartDrive)
            {
                said = true;
                bool first = Record.lastDrove < 0 || i.ut - Record.lastDrove > LongStop || i.ut < Record.lastDrove;
                Record.lastDrove = i.ut;
                if (first) return RoverMoment.Go;
            }
            if (Driving && said) Record.lastDrove = i.ut;
            RoverMoment m = Road(i, dt);
            // the mark is only passed when somebody can say it, and an old one is not said after a bigger one
            if (m != RoverMoment.None) return m;
            idle = i.down && !i.thrust && i.speed < Moves && !Rolled ? idle + dt : 0;
            if (idle >= IdleTime) { idle = 0; return RoverMoment.Idle; }
            if (!Driving || !said || Rolled) return RoverMoment.None;
            int reached = Record.marks;
            while (reached < Marks.Length && Record.driven >= Marks[reached] * 1000) reached++;
            if (reached > Record.marks) { Record.marks = reached; LastMark = Marks[reached - 1]; return RoverMoment.Mark; }
            return RoverMoment.None;
        }

        void Stop()
        {
            Driving = said = false;
            still = airTime = jump = settled = 0;
        }

        void Measure(RoverInput i, double dt, bool gone, bool rolls)
        {
            if (gone) return;
            if (i.down)
            {
                if (airTime > 0) { jump = airTime; settled = 0; airTime = 0; }
                if (rolls && i.speed > Moves && i.speed < 200 && !Rolled)
                {
                    double step = i.speed * dt;
                    if (!Driving) { Driving = true; Drive = TopSpeed = LongestJump = Roughest = Steepest = 0; }
                    Drive += step;
                    if (IsRover) Record.driven += step;
                    TopSpeed = Math.Max(TopSpeed, i.speed);
                    if (!double.IsNaN(i.slope)) Steepest = Math.Max(Steepest, i.slope);
                    still = 0;
                    LearnBody(i, dt);
                }
                else if (Driving && (still += dt) >= EndDrive) Stop();
            }
            else if (Driving) { airTime += dt; if (i.thrust) airTime = 0; else if (IsRover && airTime < 60) { Drive += i.speed * dt; Record.driven += i.speed * dt; } }
        }

        /// <summary>The parts of a rover do not say which side is up or in front. So it is the side that is up while its wheels
        /// touch the ground, and the way it goes most of the time.</summary>
        void LearnBody(RoverInput i, double dt)
        {
            if (i.touching * 4 < i.wheels * 3 || i.wheels == 0) return;
            double k = hasUp ? 1 - Math.Exp(-dt / 10) : 1;
            ux += (i.ux - ux) * k; uy += (i.uy - uy) * k; uz += (i.uz - uz) * k;
            hasUp = true;
            double v = Math.Sqrt(i.vx * i.vx + i.vy * i.vy + i.vz * i.vz);
            if (v < 1) return;
            double s = hasAhead && fx * i.vx + fy * i.vy + fz * i.vz < 0 ? -1 / v : 1 / v;     // backwards is no slide
            k = hasAhead ? 1 - Math.Exp(-dt / 4) : 1;
            fx += (i.vx * s - fx) * k; fy += (i.vy * s - fy) * k; fz += (i.vz * s - fz) * k;
            hasAhead = true;
        }

        RoverMoment Trouble(RoverInput i, double dt)
        {
            RoverMoment m = RoverMoment.None;
            // a wheel that came off is another story, the talk about lost parts has that one
            if (i.wheels > 0)
            {
                // broken before anybody looked is no news
                int was = Record.broken < 0 ? i.broken : Record.broken, had = lastWheels;
                Broken = i.broken;
                lastWheels = i.wheels;
                if (IsRover && known && Broken > was) m = RoverMoment.Wheel;
                else if (IsRover && Broken < was && (!known || i.wheels >= had)) m = RoverMoment.Fixed;
                Record.broken = Broken;
                known = true;
            }
            bool over = i.down && i.speed < 3 && hasUp && Angle(i.ux, i.uy, i.uz, ux, uy, uz) > RolledAngle && i.touching * 2 < Math.Max(1, i.wheels);
            bool stands = i.down && i.touching * 2 >= i.wheels && i.wheels > 0 && hasUp && Angle(i.ux, i.uy, i.uz, ux, uy, uz) < RolledAngle;
            rolled = over ? rolled + dt : 0;
            upright = stands ? upright + dt : 0;
            if (m != RoverMoment.None) return m;
            if (!Rolled && IsRover && rolled >= RolledTime) { Rolled = true; jump = 0; return RoverMoment.Rolled; }
            if (Rolled && upright >= UprightTime) { Rolled = false; return RoverMoment.Upright; }
            return RoverMoment.None;
        }
        int lastWheels;

        RoverMoment Road(RoverInput i, double dt)
        {
            if (!Driving || !said || Rolled) { fast = steep = slide = jump = 0; return RoverMoment.None; }
            if (jump > 0)
            {
                // first see how it came down
                if (!i.down) return RoverMoment.None;
                if ((settled += dt) < SettleTime) return RoverMoment.None;
                double j = jump;
                jump = 0;
                LongestJump = Math.Max(LongestJump, j);
                if (j >= JumpLimit(i.gravity)) { LastJump = j; bumped = true; return RoverMoment.Jump; }
            }
            if (!i.down) return RoverMoment.None;
            if (Driving) Roughest = Math.Max(Roughest, i.rough);
            bool shaken = i.rough >= BumpRough && i.speed > BumpSpeed;
            if (!shaken) bumped = false;
            else if (!bumped) { bumped = true; return RoverMoment.Bump; }
            double off = !hasAhead || i.speed < SlideSpeed ? 0 : Angle(i.vx, i.vy, i.vz, fx, fy, fz);
            if (off > 90) off = 180 - off;
            slide = off > SlideAngle ? slide + dt : 0;
            if (slide >= SlideTime) { slide = -10; return RoverMoment.Slide; }
            bool hill = !double.IsNaN(i.slope) && i.slope >= SlopeAngle && i.speed > 0.5;
            if (double.IsNaN(i.slope) || i.slope < SlopeAngle * 0.7) slopeDone = false;
            steep = hill ? steep + dt : 0;
            if (!slopeDone && steep >= SlopeTime) { slopeDone = true; Uphill = i.vs > 0; return RoverMoment.Slope; }
            fast = i.speed > FastLimit(i.gravity) ? fast + dt : 0;
            if (fast >= FastTime) { fast = 0; return RoverMoment.Fast; }
            return RoverMoment.None;
        }
    }

    /// <summary>How much of a drive is talked about. The radio amount has no say in this.</summary>
    public sealed class RoverPace
    {
        public const int PerDrive = 6, PerTrouble = 3;
        public const double AgainMin = 25, AgainMax = 45;               // s until the next words about the same trouble
        public const double TalkMin = 80, TalkMax = 130, RareMin = 200, RareMax = 320;
        public const int Talks = 4;                                     // small talk at the normal pace, later it gets rare

        public double Pause = 180;                                      // s between two moments on the road
        double next, talkAt = -1, againAt = -1;
        int talks;
        /// <summary>Moments on the road that were talked about in this drive.</summary>
        public int Road { get; private set; }
        /// <summary>Exchanges about the trouble of now.</summary>
        public int Said { get; private set; }
        public RoverMoment About { get; private set; }

        public void Reset() { next = 0; talkAt = againAt = -1; talks = Road = Said = 0; About = RoverMoment.None; }

        /// <summary>A new drive has its own room, the pause goes on.</summary>
        public void NewDrive(double now, double dice) { Road = talks = 0; talkAt = now + TalkMin + dice * (TalkMax - TalkMin); }
        public void EndDrive() { talkAt = -1; }

        public bool RoadFree(double now) { return Road < PerDrive && now >= next; }
        public void SpokeRoad(double now, double dice) { Road++; next = now + Pause; Later(now, dice); }

        public bool TalkDue(double now) { return talkAt >= 0 && now >= talkAt; }
        public void SpokeTalk(double now, double dice) { talks++; talkAt = now + (talks < Talks ? TalkMin + dice * (TalkMax - TalkMin) : RareMin + dice * (RareMax - RareMin)); }
        /// <summary>Something else was said, so the small talk waits a while.</summary>
        public void Later(double now, double dice) { if (talkAt >= 0) talkAt = Math.Max(talkAt, now + 40 + dice * 30); }

        /// <summary>False when this trouble had all its words. A second broken wheel does not start over.</summary>
        public bool Start(RoverMoment about)
        {
            if (About != about) { About = about; Said = 0; }
            againAt = -1;
            return Said < PerTrouble;
        }
        public void SpokeTrouble(double now, double dice, bool more) { Said++; againAt = more && Said < PerTrouble ? now + AgainMin + dice * (AgainMax - AgainMin) : -1; Later(now, dice); }
        public bool Again(double now) { return againAt >= 0 && now >= againAt; }
        /// <summary>It is solved, so the next time it is news again.</summary>
        public void Solved() { About = RoverMoment.None; Said = 0; againAt = -1; }
    }

    /// <summary>Somebody was thrown out of a command seat. A few seconds decide how many went off together, and then there is
    /// one exchange about it. Getting back in the seat gets one too.</summary>
    public sealed class SeatFalls
    {
        public const double Wait = 1.5, Late = 25, Pause = 40;     // s: the first words, too old to talk about, between two exchanges
        public const int Most = 6;                                 // exchanges per flight, after that it is no news any more
        readonly List<string> off = new List<string>();
        readonly HashSet<string> down = new HashSet<string>();
        double since = -1, spokeAt = double.NegativeInfinity;
        int said;
        /// <summary>The ones of this fall.</summary>
        public List<string> Off { get { return off; } }
        /// <summary>Which fall of this flight it is.</summary>
        public int Count { get; private set; }

        public void Fell(string name, double now)
        {
            down.Add(name);
            if (since < 0 || now - since > Late) { off.Clear(); since = now; Count++; }
            if (!off.Contains(name)) off.Add(name);
        }

        /// <summary>True when this kerbal fell off before. Climbing in for the first time is nothing special.</summary>
        public bool BackIn(string name)
        {
            if (!down.Remove(name)) return false;
            Done();
            return said <= Most;
        }

        public bool Waiting { get { return since >= 0; } }
        /// <summary>There are words due. A fall that waited too long, or came right after the last one, is dropped.</summary>
        public bool Due(double now)
        {
            if (since < 0) return false;
            if (now - since > Late || said >= Most || since - spokeAt < Pause) { Done(); return false; }
            return now - since >= Wait;
        }
        public void Spoke(double now) { said++; spokeAt = now; Done(); }
        public bool Recent(double now) { return Waiting || now - spokeAt < Pause; }
        void Done() { since = -1; }
    }

    /// <summary>A flag, ship or base on the ground close to the rover.</summary>
    public struct RoverPlace { public string id; public int kind; public double dist; }

    /// <summary>Finds out that the rover comes back to where it set off, or reaches something it drove to.</summary>
    public sealed class RoverPlaces
    {
        public const int Ship = 1, Base = 2, Flag = 3;
        public const double Near = 120, Away = 500, Close = 80, Slow = 3;
        readonly HashSet<string> done = new HashSet<string>();
        bool started;

        public void Reset() { done.Clear(); started = false; }

        /// <summary>From the first meters. What stands next to the rover then is where it comes from.</summary>
        public void Start(RoverRecord r, List<RoverPlace> near, bool fresh)
        {
            started = true;
            done.Clear();
            RoverPlace best = new RoverPlace { dist = double.MaxValue };
            foreach (RoverPlace p in near) if (p.dist < Near) { done.Add(p.id); if (p.kind != Flag && p.dist < best.dist) best = p; }
            if (!fresh && r.from.Length > 0) return;    // still the same trip
            r.from = best.id ?? "";
            r.away = false;
        }

        /// <summary>A few times a minute is enough. back: it is where they set off. 0 when nothing is reached.</summary>
        public int Update(RoverRecord r, List<RoverPlace> near, double homeDist, double drive, double speed, out bool back)
        {
            back = false;
            if (!started) return 0;
            if (r.from.Length > 0 && homeDist > Away) { r.away = true; done.Remove(r.from); }
            foreach (RoverPlace p in near)
            {
                bool own = p.id == r.from;
                if (p.dist > Close || speed > Slow || done.Contains(p.id) || (own ? !r.away : drive < Away)) continue;
                done.Add(p.id);
                if (own) { r.away = false; back = true; }
                return p.kind;
            }
            return 0;
        }
    }
}
