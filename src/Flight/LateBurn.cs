// The late landing burn. The ship falls with its engine off and stops itself at the last moment. A fast fall alone is no plan,
// so this looks for a pilot who means it: engine off, throttle closed, the engine pointing at the ground the ship falls to,
// and a burn that still can stop it. Pure C#, tested offline. The limits are reasoned starting values, not tuned in the game.
using System;
using System.Collections.Generic;

namespace Lonapse
{
    public struct LateInput
    {
        public bool ready;           // a lander over solid ground, with an engine that has fuel, no open parachute
        public bool onGround, engineOn, throttleZero;
        public double height, vs, speed;      // m above the ground, m/s up, m/s over the ground in any direction
        public double maxAccel, gravity;      // m/s2 of full thrust, also of an engine that is off
        public double radius, exhaust;        // m from the center of the body, m/s of the engine. 0 when unknown
        public double alt;                    // m of the lowest part above sea level, as the heights in the path
        public GroundPath path;               // the ground ahead, null when unknown. Then the ground below counts as flat
        public double off;                    // degrees between the push of the engine and straight against the flight
    }

    /// <summary>The height of the ground along the way the ship goes, in a few spots with straight lines between them.</summary>
    public sealed class GroundPath
    {
        readonly double[] at, height;
        public double Moved;                  // m along the ground since the spots were taken

        public GroundPath(double[] at, double[] height) { this.at = at; this.height = height; }

        /// <summary>The height that far ahead of the ship, in m above sea level. Past the last spot it stays flat.</summary>
        public double Height(double ahead)
        {
            double x = ahead + Moved;
            int n = at.Length;
            if (x <= at[0]) return height[0];
            if (x >= at[n - 1]) return height[n - 1];
            int low = 0, high = n - 1;
            while (high - low > 1) { int mid = (low + high) / 2; if (at[mid] <= x) low = mid; else high = mid; }
            return height[low] + (height[high] - height[low]) * (x - at[low]) / (at[high] - at[low]);
        }

        /// <summary>Where to look, for a burn that stops that far away: the whole way, and closer together around the end.</summary>
        public static double[] Spots(double reach)
        {
            var x = new double[28];
            for (int k = 0; k < 12; k++) x[k] = reach * 0.8 * k / 12;
            for (int k = 0; k < 16; k++) x[12 + k] = reach * (0.8 + 0.45 * k / 15);
            return x;
        }
    }

    public sealed class LateBurn
    {
        public const double MinSpeed = 25;     // m/s at the ignition, slower is no late burn but a normal landing
        public const double AimTime = 3;       // s the plan has to hold
        public const double Look = 25;         // s before the ignition it can be called a plan
        public const double Off = 25;          // degrees
        public const double CallAt = 1.8;      // s before the last safe moment, the voice needs some of it
        public const double Zero = 0.7;        // s before the last safe moment, where the count ends with "now"
        public const double Render = 0.6;      // s the voice needs to make the count
        public const double Lead = 2.2;        // s for "suicide burn in". Measured with Piper, the slowest voice needs about that
        public const double TalkRoom = 16;     // s before that moment. With less there is no time to talk about the plan
        public const double StillAt = 10.8;    // s before that moment. From here on only the count has the air
        public const double Late = 5;          // s before the last safe moment. Lit later than this the burn was late
        public const double Spare = 1.1;       // a tenth more room than the sum says
        const double Most = 60;                // s it looks ahead

        double aimFor, climbFor, sinceOpen = 99, sinceNow = 99, left = double.PositiveInfinity;
        bool late, lit, fastHeld, counted;
        double countFor, countTime, litFor, offFor;
        readonly List<ReadCall> held = new List<ReadCall>();   // fuel calls that came in the count

        /// <summary>They noticed the plan and wait for it.</summary>
        public bool Open { get; private set; }
        /// <summary>The urgent call came before the engine did.</summary>
        public bool Called { get; private set; }
        /// <summary>The engine is off and the moment comes closer.</summary>
        public bool Waiting { get; private set; }
        /// <summary>The count is close or on. Nothing else may take the air.</summary>
        public bool Still { get; private set; }
        public bool HoldNumbers { get { return Open && (Still || (Called && sinceNow < 1.5) || (lit && litFor < 1)); } }
        /// <summary>The count is on.</summary>
        public bool Counting { get { return counted && !lit && countFor < countTime; } }
        /// <summary>The engine came well before the end of the count, so the rest of it is wrong. True for one update.</summary>
        public bool CutCount { get; private set; }
        /// <summary>s until the last safe moment.</summary>
        public double Left { get { return left; } }

        /// <summary>The count could not be said, so the shout has to come in time again.</summary>
        public void CountFailed() { counted = false; countFor = countTime; }

        /// <summary>"Suicide burn in twenty seconds."</summary>
        public static ReadCall Warning(double seconds)
        {
            string es, en;
            ReadWords.Time(seconds, out es, out en);
            return ReadWords.Say("Encendido suicida en " + es + ".", "Suicide burn in " + en + ".", ReadRank.Urgent);
        }

        /// <summary>from: the first number, 5 to 3. named: it says first what it counts for.</summary>
        public static ReadCall Count(int from, bool named)
        {
            string es = named ? "Encendido suicida en. " : "", en = named ? "Suicide burn in. " : "";
            for (int n = from; n > 0; n--) { es += ReadWords.Cap(ReadWords.Es(n)) + ". "; en += ReadWords.Cap(ReadWords.En(n)) + ". "; }
            // no room for a beep in it. Only a probe that is too far away for the words beeps the first number
            return new ReadCall { Spanish = es + "Ya.", English = en + "Now.", Rank = ReadRank.Urgent, Spaced = true, Number = from, Room = 0, Count = true, Lead = named ? Lead : 1 };
        }

        public void Reset()
        {
            Open = Called = Waiting = late = lit = fastHeld = counted = Still = CutCount = false;
            countFor = countTime = litFor = offFor = 0;
            held.Clear();
            aimFor = climbFor = 0;
            sinceOpen = sinceNow = 99;
            left = double.PositiveInfinity;
        }

        /// <summary>The height a full burn against the flight needs, infinite when the engine is too weak. It flies the burn in
        /// steps: gravity bends the path down while the ship brakes, and at a high speed the ground curves away below it.
        /// radius: from the center of the body, 0 for flat ground. exhaust: m/s, 0 when the ship does not get lighter. ground: the
        /// radius at the ground. Gravity grows on the way down, on a small moon by a lot.</summary>
        public static double Need(double sink, double speed, double accel, double gravity, double radius = 0, double exhaust = 0, double ground = 0)
        {
            if (!(sink > 0)) return 0;
            double lost, reach;
            var f = new Fall { down = sink, side = Math.Sqrt(Math.Max(0, speed * speed - sink * sink)), gravity = gravity, radius = radius };
            return Brake(f, accel, exhaust, ground, null, 1, out lost, out reach) ? lost : double.PositiveInfinity;
        }

        /// <summary>Where the ship is in a fall that is worked out ahead.</summary>
        struct Fall { public double down, side, gravity, radius, alt, along; }

        /// <summary>A full burn against the flight, in steps. False when the engine is too weak, or when the burn meets the ground
        /// of the path. spare: the drop counts that many times. lost: the drop, reach: where it stops along the ground.</summary>
        static bool Brake(Fall f, double accel, double exhaust, double ground, GroundPath path, double spare, out double lost, out double reach)
        {
            double down = f.down, side = f.side, gravity = f.gravity, radius = f.radius;
            lost = 0;
            reach = f.along;
            bool round = radius > 0 && ground > 0 && ground < radius;
            if (!(accel > gravity * (round ? radius * radius / (ground * ground) : 1) * 1.2)) return false;
            double v = Math.Sqrt(down * down + side * side), mass = 1;
            double step = v / (accel - gravity * Math.Min(1, Math.Max(0, down) / Math.Max(0.01, v))) / 40;
            // the last part of the path is steep, so it takes longer than the first guess
            for (int k = 0; k < 400; k++)
            {
                v = Math.Sqrt(down * down + side * side);
                if (v < 0.01 || down <= 0) break;
                double push = accel / mass;
                double dt = Math.Min(step, v / push / 3);
                double ad, asi, ad2, as2, r = radius, g = gravity;
                if (round) { r = Math.Max(ground, radius - lost); g = gravity * radius * radius / (r * r); }
                Pull(down, side, push, g, r, out ad, out asi);
                double md = down + ad * dt / 2, ms = side + asi * dt / 2;
                Pull(md, ms, push, g, r, out ad2, out as2);
                bool stops = down + ad2 * dt <= 0;
                lost += !stops ? md * dt : ad2 < 0 ? down * down / (-2 * ad2) : 0;
                reach += Math.Max(0, ms) * dt * (round ? ground / r : 1);
                if (path != null && f.alt - lost * spare <= path.Height(reach)) return false;
                if (stops) break;
                down += ad2 * dt;
                side = Math.Max(0, side + as2 * dt);
                if (exhaust > 0) mass = Math.Max(0.1, mass - accel / exhaust * dt);
            }
            return true;
        }

        /// <summary>The fall with the engine off for that long. False when it meets the ground of the path.</summary>
        static bool Coast(ref Fall f, double time, double ground, GroundPath path)
        {
            int steps = Math.Max(1, (int)Math.Ceiling(time / 0.5));
            double dt = time / steps;
            for (int k = 0; k < steps; k++)
            {
                double pull = f.gravity - f.side * f.side / f.radius, fell = f.down * dt + pull * dt * dt / 2, low = f.radius - fell;
                f.down += pull * dt;
                f.alt -= fell;
                f.along += f.side * dt * ground / f.radius;
                f.side *= f.radius / low;
                f.gravity *= f.radius * f.radius / (low * low);
                f.radius = low;
                if (f.alt <= path.Height(f.along)) return false;
            }
            return true;
        }

        static Fall Now(LateInput i)
        {
            return new Fall { down = -i.vs, side = Math.Sqrt(Math.Max(0, i.speed * i.speed - i.vs * i.vs)), gravity = i.gravity, radius = i.radius, alt = i.alt };
        }

        /// <summary>TimeLeft over the real ground. It is the first moment after which a burn hits something, also when the ship
        /// would pass over that hill later on. So a burn at any time before it is safe. atThat: the speed at that moment.</summary>
        static double TimeLeftOver(LateInput i, double most, out double atThat, out double reach)
        {
            double ground = i.radius - i.alt, lost, t = 0, next = 0;
            Fall f = Now(i);
            atThat = i.speed;
            if (!Brake(f, i.maxAccel, i.exhaust, ground, i.path, Spare, out lost, out reach)) return 0;
            while (t < most)
            {
                // fine steps close by, larger ones further away
                next = Math.Min(most, t + Math.Max(0.5, t * 0.15));
                double there;
                Fall n = f;
                if (!Coast(ref n, next - t, ground, i.path) || !Brake(n, i.maxAccel, i.exhaust, ground, i.path, Spare, out lost, out there)) break;
                f = n;
                t = next;
                reach = there;
            }
            if (t < most)
            {
                double low = 0, high = next - t;
                while (high - low > 0.02)
                {
                    double mid = (low + high) / 2, there;
                    Fall n = f;
                    if (Coast(ref n, mid, ground, i.path) && Brake(n, i.maxAccel, i.exhaust, ground, i.path, Spare, out lost, out there)) { low = mid; reach = there; }
                    else high = mid;
                }
                Coast(ref f, low, ground, i.path);
                t += low;
            }
            atThat = Math.Sqrt(f.down * f.down + f.side * f.side);
            return t;
        }

        /// <summary>How far along the ground a burn at the last moment stops, in m. Over flat ground while the path is unknown.</summary>
        public static double Reach(LateInput i)
        {
            double then, reach;
            if (!(i.radius > 0) || !(i.vs < 0)) return 0;
            if (i.path == null) i.path = new GroundPath(new[] { 0.0 }, new[] { i.alt - i.height });
            TimeLeftOver(i, Most, out then, out reach);
            return reach;
        }

        /// <summary>How the speed down and sideways change under full thrust against the flight.</summary>
        static void Pull(double down, double side, double push, double gravity, double radius, out double dDown, out double dSide)
        {
            double v = Math.Max(0.001, Math.Sqrt(down * down + side * side));
            dDown = gravity - push * down / v - (radius > 0 ? side * side / radius : 0);
            dSide = -push * side / v + (radius > 0 ? down * side / radius : 0);
        }

        /// <summary>Seconds of falling left until the last moment at which the engine still stops the ship. Drag is left out, with
        /// it there is a little more time. atThat: the speed down at that moment.</summary>
        public static double TimeLeft(LateInput i, out double atThat)
        {
            const double most = Most;
            double low = 0, high = most;
            if (i.path != null && i.radius > 0) { double reach; return TimeLeftOver(i, most, out atThat, out reach); }
            if (!Stops(i, 0, out atThat)) return 0;
            if (Stops(i, most, out atThat)) return most;
            while (high - low > 0.02)
            {
                double t = (low + high) / 2;
                if (Stops(i, t, out atThat)) low = t; else high = t;
            }
            Stops(i, low, out atThat);
            return low;
        }

        /// <summary>Whether a burn that starts t seconds from now still stops the ship above the ground.</summary>
        static bool Stops(LateInput i, double t, out double sink)
        {
            double side = Math.Sqrt(Math.Max(0, i.speed * i.speed - i.vs * i.vs)), h = i.height, g = i.gravity, r = i.radius;
            sink = -i.vs;
            // the fall until then, in steps: gravity grows, and so does the sideways speed
            const int steps = 12;
            double dt = t / steps;
            for (int k = 0; k < steps && dt > 0; k++)
            {
                double pull = g - (r > 0 ? side * side / r : 0), fell = sink * dt + pull * dt * dt / 2;
                sink += pull * dt;
                h -= fell;
                if (h <= 0) return false;
                if (!(r > 0)) continue;
                double low = r - fell;
                side *= r / low;
                g *= r * r / (low * low);
                r = low;
            }
            return h > 0 && Need(sink, Math.Sqrt(Math.Max(0, sink) * Math.Max(0, sink) + side * side), i.maxAccel, g, r, i.exhaust, i.radius > 0 ? i.radius - i.height : 0) * Spare < h;
        }

        /// <summary>After LandingReader.Update, with the same list. It adds its own calls, and takes out the ones that would say
        /// the same or that do not fit a burn the pilot planned.</summary>
        public void Update(LateInput i, double dt, List<ReadCall> calls)
        {
            if (!(dt > 0)) return;
            sinceOpen += dt;
            sinceNow += dt;
            countFor += dt;
            CutCount = false;
            if (i.onGround)
            {
                Waiting = Still = false;
                if (Open && late)
                    for (int k = 0; k < calls.Count; k++) if (calls[k].Event == "land_done") { calls[k] = ReadWords.Ev("land_late_done"); Reset(); return; }
                if (calls.Exists(c => c.Event == "land_slope_done")) Reset();
                return;
            }
            climbFor = i.vs > 2 ? climbFor + dt : 0;
            if (!i.ready || climbFor > 2) { if (Open || aimFor > 0) Reset(); return; }

            double then = 0, before = left;
            bool falls = i.vs < -15;
            left = falls ? TimeLeft(i, out then) : double.PositiveInfinity;
            bool can = i.maxAccel > i.gravity * 1.3 && !double.IsInfinity(i.maxAccel);
            bool coast = can && falls && !i.engineOn && i.throttleZero && i.off < Off;
            aimFor = coast && left < Look && left > CallAt && then >= MinSpeed ? aimFor + dt : 0;
            if (!Open && aimFor >= AimTime)
            {
                Open = true;
                sinceOpen = 0;
                if (left > StillAt) calls.Add(Warning(left - Zero));
                if (left > TalkRoom) calls.Add(ReadWords.Ev("land_late_open"));
            }
            if (!Open) return;
            // it passed over the hill it was warned for, so the next ground gets its own count
            if (!i.engineOn && Called && sinceNow > 6 && left > StillAt) Called = counted = false;

            if (i.engineOn && !lit)
            {
                CutCount = Counting && countFor < countTime - 1;
                lit = true;
                late |= Called || before < Late;
            }
            else if (!i.engineOn)
            {
                // braking in steps: the next fall gets its own count
                if (lit) { counted = false; if (sinceNow > 6) Called = false; }
                lit = false;
            }
            offFor = lit ? 0 : offFor + dt;
            litFor = lit ? litFor + dt : 0;
            Waiting = !lit;
            // what it is, five to one and "now". With less time left it starts lower, and at last without saying what it is
            for (int k = 0; k < 6 && !counted && !Called && coast; k++)
            {
                bool named = k < 3;
                int n = 5 - k % 3;
                double time = n + Render + (named ? Lead : 0);
                if (left > time + Zero || left <= time + Zero - 0.3) continue;
                counted = true;
                countFor = 0;
                countTime = time;
                calls.Add(Count(n, named));
            }
            // after a count this is the second word about it, so only when the engine still does not come
            if (!i.engineOn && !Called && left <= (counted ? 0.11 : CallAt))
            {
                Called = true;
                sinceNow = 0;
                calls.Add(ReadWords.Ev("land_late_now", ReadRank.Urgent));
            }
            // it is meant to come in fast. Only when the engine stays off, or can not do it anymore, they say so
            double need = Need(-i.vs, i.speed, i.maxAccel, i.gravity, i.radius, i.exhaust, i.radius > 0 ? i.radius - i.height : 0);
            double drop, end;
            bool hits = i.path != null && i.radius > 0 ? i.vs < 0 && !Brake(Now(i), i.maxAccel, i.exhaust, i.radius - i.alt, i.path, 0.8, out drop, out end) : need > i.height * 1.25;
            bool trouble = sinceNow > 3 && (i.engineOn ? hits : Called);
            if (!trouble) fastHeld |= calls.RemoveAll(c => c.Event == "land_fast") > 0;
            else if (fastHeld) { fastHeld = false; calls.Add(ReadWords.Ev("land_fast", ReadRank.Urgent)); }
            // they talk about this landing already
            calls.RemoveAll(c => c.Event == "land_open" || c.Event == "land_again");
            Still = !lit && !Called && left < StillAt && offFor > 1.5;
            if (HoldNumbers)
            {
                // a height is old when the count is over, the fuel does not burn while the engine is off
                calls.RemoveAll(c => c.Rank == ReadRank.Number);
                held.AddRange(calls.FindAll(c => c.Fuel || c.Event == "land_fuel_ten"));
                calls.RemoveAll(held.Contains);
            }
            else if (held.Count > 0) { calls.Add(held[held.Count - 1]); held.Clear(); }
        }
    }
}
