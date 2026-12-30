// When the crew reads the numbers: landing, docking, burns, atmospheric entry and EVA. Pure C#, tested offline.
// Each part looks at one moment of the flight per frame and adds the calls that are due. A call is a fixed text (a number)
// or the name of an event in the phrase tables. ChatterDirector.Readout decides who says it and plays it.
using System;
using System.Collections.Generic;

namespace Lonapse
{
    /// <summary>After: it waits until the number has been said, and it is kept until then.</summary>
    public enum ReadRank { Talk, Number, After, Urgent }

    public sealed class ReadCall
    {
        public string Event;             // scene event, null for a fixed text
        public string Spanish, English;
        public ReadRank Rank;
        public bool Cutoff, Cancelled;  // the maneuver count and its pending audio share this call
        public int EarlyCut;           // remaining m/s for an interrupted cutoff countdown
        public bool Spaced;              // the sentences come one second apart
        public string Mood;              // beep of a probe with this call
        public int Number;               // the step, for the subtitle of the probe. 0 for a call without one
        public double Room = 99;         // s until the next step
        public bool LandingHeight;
        public bool Fuel;                // the fuel light sounds first
        public bool Count;               // the count before a late burn
        public bool Clock;               // it says how long until a burn, so it is wrong a moment later
        public double Lead = 1;          // s from the first sentence to the second, when they are spaced
    }

    /// <summary>The fixed words. Always the same, so a number is understood without thinking.</summary>
    /// <summary>A count is one sound, but every word of it has its own subtitle. This knows when each of them is heard.</summary>
    public sealed class CountSteps
    {
        public readonly string[] Lines;
        /// <summary>s in the clip at which each line starts.</summary>
        public readonly double[] Starts;
        int shown = -1;

        public CountSteps(string[] sentences, double pitch, double lead)
        {
            Lines = new string[sentences.Length];
            Starts = new double[sentences.Length];
            for (int k = 0; k < Lines.Length; k++)
            {
                string d = ReadWords.Digits(sentences[k]);
                Lines[k] = d.EndsWith(" in.", StringComparison.Ordinal) || d.EndsWith(" en.", StringComparison.Ordinal) ? d + ".." : d;   // the number is still to come
                Starts[k] = Start(k, pitch, lead);
            }
        }

        /// <summary>One second apart when it is heard, the second one after lead seconds. A higher voice plays its clip faster.</summary>
        public static double Start(int k, double pitch, double lead)
        {
            return (k + (k > 0 ? Math.Max(0, lead - 1) : 0)) * Math.Max(0.5, Math.Min(2, pitch));
        }

        /// <summary>The line that starts at this time in the clip, or -1 when the one on the screen is still right.</summary>
        public int Next(double clipTime)
        {
            int k = shown;
            while (k + 1 < Starts.Length && clipTime >= Starts[k + 1]) k++;
            if (k == shown) return -1;
            return shown = k;
        }

        public bool Last(int k) { return k == Lines.Length - 1; }
    }

    public static class ReadWords
    {
        /// <summary>A scene of the tables readout.tsv for a kerbal alone: with Mission Control (c), in the cabin (s) or after the
        /// landing (o).</summary>
        public static bool ForOne(string scene)
        {
            return scene != null && System.Text.RegularExpressions.Regex.IsMatch(scene, @"^rd_.*_[cso]\d+$");
        }

        /// <summary>The line says there is enough fuel. Such a line only plays when that is known to be true.</summary>
        public static bool PraisesFuel(string english)
        {
            return english != null && System.Text.RegularExpressions.Regex.IsMatch(english, @"\bfuel\b(?! gauge)[^.?!]*\b(good|fine|okay|plenty)\b",
                                                                                   System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }

        static readonly string[] Small = { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve",
            "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen" };
        static readonly string[] Ten = { "", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety" };

        public static ReadCall EarlyCut(int left, int variant)
        {
            string en = variant == 1 ? "Thrust cut early." : variant == 2 ? "Engine off before the mark." : "Early cutoff.";
            string es = variant == 1 ? "Empuje cortado antes de tiempo." : variant == 2 ? "Motor apagado antes de la marca." : "Corte anticipado.";
            ReadCall call = Say(es + (left == 1 ? " Falta uno." : " Faltan " + Es(left) + "."),
                en + " " + Cap(En(left)) + " to go.", ReadRank.Talk);
            call.EarlyCut = left;
            return call;
        }

        public static string En(int n)
        {
            if (n < 20) return Small[Math.Max(0, n)];
            if (n < 100) return Ten[n / 10] + (n % 10 > 0 ? "-" + Small[n % 10] : "");
            if (n < 1000) return Small[n / 100] + " hundred" + (n % 100 > 0 ? " " + En(n % 100) : "");
            return En(n / 1000) + " thousand" + (n % 1000 > 0 ? " " + En(n % 1000) : "");
        }

        static readonly System.Text.RegularExpressions.Regex Words = new System.Text.RegularExpressions.Regex(
            @"\b(?:(point) )?((?:" + string.Join("|", Small) + "|" + string.Join("|", Ten, 2, 8) + @"|hundred|thousand)\b(?:[ -](?:"
            + string.Join("|", Small) + "|" + string.Join("|", Ten, 2, 8) + @"|hundred|thousand)\b)*)( and a half)?",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        /// <summary>The same text with digits, for the subtitle: "Fifty. Down two and a half." is "50. Down 2.5."</summary>
        public static string Digits(string en)
        {
            if (string.IsNullOrEmpty(en)) return en;
            string digits = Words.Replace(en, m =>
            {
                int all = 0, part = 0;
                foreach (string w in m.Groups[2].Value.ToLowerInvariant().Split(' ', '-'))
                {
                    if (w == "thousand") { all += part * 1000; part = 0; }
                    else if (w == "hundred") part *= 100;
                    else part += Math.Max(Array.IndexOf(Small, w), Array.IndexOf(Ten, w) * 10);
                }
                string n = (all + part).ToString(System.Globalization.CultureInfo.InvariantCulture);
                return m.Groups[1].Success ? "0." + n : m.Groups[3].Success ? n + ".5" : n;
            });
            return System.Text.RegularExpressions.Regex.Replace(digits, @"\b([12]) 0\.(\d)\b", "$1.$2");
        }

        public static string Es(int n) { return RuntimeLines.Number(n, false); }

        public static string Cap(string s) { return s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1); }

        /// <summary>A time in minutes and seconds, rounded to 5 s: "two minutes ten", "forty seconds".</summary>
        public static void Time(double seconds, out string es, out string en)
        {
            int s = Math.Max(5, (int)Math.Round(seconds / 5) * 5), m = s / 60;
            s %= 60;
            if (m >= 10) { if (s >= 30) m++; s = 0; }
            if (m == 0) { es = Es(s) + " segundos"; en = En(s) + " seconds"; return; }
            es = (m == 1 ? "un minuto" : Es(m) + " minutos") + (s > 0 ? " y " + Es(s) : "");
            en = En(m) + (m == 1 ? " minute" : " minutes") + (s > 0 ? " " + En(s) : "");
        }

        // A descent rate is a snapshot at the height call. Keep tenths near touchdown.
        public static ReadCall HeightCall(int height, bool feet, double sink)
        {
            string es = Cap(Es(height)) + (feet ? " pies. " : " metros. ");
            string en = Cap(En(height)) + (feet ? " feet. " : " meters. ");
            if (sink < 0.05) return Say(es + "Parados.", en + "Holding.");
            string a, b;
            int tenths = (int)Math.Round(sink * 10, MidpointRounding.AwayFromZero);
            if (sink < 3 && tenths % 10 != 0 && tenths != 15 && tenths != 25)
            {
                a = Es(tenths / 10) + " coma " + Es(tenths % 10);
                b = (tenths < 10 ? "" : En(tenths / 10) + " ") + "point " + En(tenths % 10);
            }
            else Speed(sink, out a, out b);
            return Say(es + "Bajando a " + a + ".", en + "Down " + b + ".");
        }

        public static void Speed(double v, out string es, out string en)
        {
            v = Math.Abs(v);
            if (v >= 1.25 && v < 1.75) { es = "uno y medio"; en = "one and a half"; return; }
            if (v >= 2.25 && v < 2.75) { es = "dos y medio"; en = "two and a half"; return; }
            int n = (int)Math.Round(v, MidpointRounding.AwayFromZero);
            n = Math.Max(1, n);
            es = Es(n); en = En(n);
        }

        /// <summary>Docking speeds: tenths below 1.</summary>
        public static void Slow(double v, out string es, out string en)
        {
            int tenths = (int)Math.Round(Math.Abs(v) * 10);
            if (tenths >= 10) { Speed(Math.Min(20, Math.Abs(v)), out es, out en); return; }
            tenths = Math.Max(1, tenths);
            es = "cero coma " + Es(tenths); en = "point " + En(tenths);
        }

        public static ReadCall Say(string es, string en, ReadRank rank = ReadRank.Number)
        {
            return new ReadCall { Spanish = es, English = en, Rank = rank };
        }

        public static ReadCall Ev(string ev, ReadRank rank = ReadRank.Talk) { return new ReadCall { Event = ev, Rank = rank }; }
    }

    /// <summary>Numbers that are passed on the way down, each once. One that comes too soon after the last is skipped.</summary>
    public sealed class ReadLadder
    {
        readonly double[] steps;
        readonly bool[] done;
        double since = 99;

        public ReadLadder(params double[] steps) { this.steps = steps; done = new bool[steps.Length]; }

        public void RestartGap() { since = 0; }

        public void Reset() { Array.Clear(done, 0, done.Length); since = 99; }

        /// <summary>Everything from here up is behind us.</summary>
        public void StartAt(double value) { for (int i = 0; i < steps.Length; i++) done[i] = steps[i] >= value; }

        /// <summary>The next step below the value, or 0.</summary>
        public double Next(double value)
        {
            double best = 0;
            for (int i = 0; i < steps.Length; i++) if (steps[i] < value) best = Math.Max(best, steps[i]);
            return best;
        }

        /// <summary>The step that is passed now, or -1. soon: the value a moment from now, when the voice is ready.</summary>
        public double Passed(double value, double soon, double dt, double gap)
        {
            since += dt;
            double hit = -1;
            for (int i = 0; i < steps.Length; i++)
            {
                if (value > steps[i] * 1.3) { done[i] = false; continue; }
                if (done[i] || soon > steps[i]) continue;
                done[i] = true;
                hit = steps[i];
            }
            // passed while nobody could read it: far below it by now, so it stays unsaid
            if (hit < 0 || since < gap || value < hit * 0.7) return -1;
            since = 0;
            return hit;
        }
    }

    public struct LandingInput
    {
        public bool air;               // the body has an atmosphere
        public bool ready;          // a rocket or lander with an engine that has fuel, also when it is off, and no parachute, not packed
        public bool onGround, engineOn, throttleZero, legsIn;
        public double height, vs;   // m above the ground measured from the lowest part, m/s
        public double forward, right;   // sideways speed, m/s
        public double maxAccel, gravity;   // maxAccel: what full thrust can do against the fall, infinite when unknown
        public double hover;        // s of hovering left in the tanks, NaN when unknown
        public bool feet;
        public bool again;          // this ship landed here before
        public double slope;        // degrees, the ground where it comes down, NaN when unknown
        public double lean;         // degrees between the top of the ship and straight up
        public bool chute;          // a parachute that still works here is aboard
    }

    public sealed class LandingReader
    {
        public const double StartHeight = 1500, Lead = 0.35, Gap = 2.5, Foot = 3.28084;
        public const double HoverTime = 4, HoverHeight = 500;
        /// <summary>From this slope on a lander can tip over or slide, so they warn. Picked by feel.</summary>
        public const double Steep = 12;
        /// <summary>So much further over than at the touch, and the ship fell.</summary>
        public const double Fell = 40;
        /// <summary>A number takes about this long to say, s. The legs and the slope come after it.</summary>
        public const double NumberTime = 2;
        /// <summary>Hitting the ground faster than this breaks a ship, m/s. Picked by feel.</summary>
        public const double CrashSpeed = 12;
        /// <summary>Full thrust can not save it anymore, so nobody reads numbers.</summary>
        public bool Doomed { get; private set; }

        /// <summary>The speed at the ground with full thrust from now on, m/s. A tenth extra thrust, because a ship gets
        /// lighter while it brakes and this must be sure.</summary>
        public static double ImpactSpeed(double sink, double height, double maxAccel, double gravity)
        {
            if (!(sink > 0)) return 0;
            if (double.IsNaN(maxAccel) || double.IsInfinity(maxAccel)) return 0;   // nobody knows
            double left = sink * sink - 2 * (maxAccel * 1.1 - gravity) * Math.Max(0, height);
            return left > 0 ? Math.Sqrt(left) : 0;
        }

        double leanAt;
        bool onSlope;   // they warned, and it landed there anyway
        /// <summary>The ship fell over after the touch. Nobody praises that landing or celebrates it.</summary>
        public bool Tipped { get; private set; }
        readonly ReadLadder heights = new ReadLadder(1000, 500, 300, 200, 100, 75, 50, 40, 30, 20, 10);
        static readonly double[] FuelSteps = { 60, 30, 10, 0.3 };
        readonly bool[] fuelDone = new bool[4];
        bool legs, steep, driftLast, contact, stopped;
        bool missedHeight;
        bool opened;    // once per descent, also when a time warp interrupts it
        double climbing, fastQuiet, hoverFor, hoverQuiet, steepFor, levelFor, warned, sinceNumber = 99, legsWait, rise, riseLow, riseHigh, legsFor, lowest, downFor, engineAgo;

        public bool Active { get; private set; }
        /// <summary>A plane in the air has its cockpit voice. Without air the wings do nothing, so it lands like a lander.</summary>
        public static bool Reads(bool plane, bool airless) { return !plane || airless; }

        /// <summary>The slope in degrees from four heights around a spot, each one that far from it.</summary>
        public static double Slope(double east, double west, double north, double south, double away)
        {
            double x = (east - west) / (2 * away), y = (north - south) / (2 * away);
            return Math.Atan(Math.Sqrt(x * x + y * y)) * 180 / Math.PI;
        }

        /// <summary>For a vessel that lies flat only the push upward counts. When that can not carry it, it lands some other
        /// way and neither a braking distance nor a hover time means anything.</summary>
        public static void Flat(double lift, double gravity, ref double maxAccel, ref double hover)
        {
            if (lift > gravity) maxAccel = lift;
            else { maxAccel = double.PositiveInfinity; hover = double.NaN; }
        }

        /// <summary>From the first call until a moment after the touchdown.</summary>
        public bool Busy { get { return Active || downFor > 0; } }
        public bool HadFuelCall { get; private set; }
        public bool HadFastCall { get; private set; }
        public double Height { get; private set; }

        public void Reset()
        {
            missedHeight = false;
            steepFor = levelFor = warned = legsWait = 0;
            sinceNumber = 99;
            onSlope = Tipped = Doomed = false;
            Active = legs = steep = driftLast = contact = stopped = HadFuelCall = HadFastCall = false;
            climbing = fastQuiet = hoverFor = hoverQuiet = rise = riseLow = riseHigh = legsFor = downFor = 0;
            engineAgo = 99;
            heights.Reset();
            Array.Clear(fuelDone, 0, 4);
        }

        /// <summary>Another ship.</summary>
        public void Forget() { Reset(); opened = false; }

        /// <summary>Nobody holds a ship perfectly still by hand. It hovers when it stays within a few meters for a while. The
        /// height is added up from the vertical speed, so drifting over a slope does not count.</summary>
        bool Hovers(LandingInput i, double dt)
        {
            rise += i.vs * dt;
            riseLow = Math.Min(riseLow, rise);
            riseHigh = Math.Max(riseHigh, rise);
            if (i.height < 4 || i.height > HoverHeight || riseHigh - riseLow > Math.Max(3, Math.Min(5, i.height * 0.02)))
            {
                rise = riseLow = riseHigh = hoverFor = 0;
                return false;
            }
            hoverFor += dt;
            return hoverFor > HoverTime;
        }

        public void Update(LandingInput i, double dt, List<ReadCall> calls)
        {
            Height = i.height;
            if (i.onGround || i.height > StartHeight * 1.3) opened = false;
            engineAgo = i.engineOn ? 0 : engineAgo + dt;
            if (downFor > 0) { Down(i, dt, calls); return; }
            if (Active && i.onGround) { Touch(i, calls); return; }
            if (!i.ready || i.onGround) { if (Active) Reset(); return; }
            double unit = i.feet ? Foot : 1, h = i.height * unit, vs = i.vs * unit;
            if (!Active)
            {
                if (i.height > StartHeight || i.height < 25 || i.vs > -2) return;
                Reset();
                Active = true;
                lowest = i.height;
                heights.StartAt(h);
                if (double.IsNaN(i.hover) || i.hover < 60) for (int k = 0; k < 4; k++) fuelDone[k] = i.hover < FuelSteps[k];
                if (!opened && i.height > (i.again ? 60 : 250)) { opened = true; calls.Add(ReadWords.Ev(i.again ? "land_again" : "land_open")); }
            }
            lowest = Math.Min(lowest, i.height);
            climbing = i.vs > 2 ? climbing + dt : 0;
            if (climbing >= 2 || i.height > StartHeight * 1.3)
            {
                bool was = lowest < 600;
                Forget();
                if (was) calls.Add(ReadWords.Ev("land_abort"));
                return;
            }

            // a ship that is too weak to brake still has time high up, somebody can stage
            // in air the drag about carries the weight, so a booster has more room than without it
            double hit = ImpactSpeed(-i.vs, i.height, i.maxAccel, i.air ? 0 : i.gravity);
            Doomed = !i.chute && (i.maxAccel > i.gravity * 1.1 || i.height < -i.vs * 8) && hit > (Doomed ? CrashSpeed / 2 : CrashSpeed);

            // full thrust can only just stop it
            fastQuiet -= dt;
            double sink = -i.vs, brake = i.maxAccel - i.gravity;
            bool fast = sink > 6 && (brake > 0.2 ? sink * sink / (2 * brake) > i.height * 0.95 : i.height < sink * 8);
            if (fast && fastQuiet <= 0) { calls.Add(ReadWords.Ev("land_fast", ReadRank.Urgent)); fastQuiet = 6; HadFastCall = true; warned = 4; }

            if (Doomed)
            {
                heights.StartAt(h);   // passed unsaid
                hoverFor = rise = riseLow = riseHigh = 0;
                return;
            }

            // a number is worth more than the legs, so those wait for the room after it. The slope does the same
            sinceNumber += dt;
            bool room = sinceNumber >= NumberTime;
            legsFor = i.legsIn && i.height < 300 ? legsFor + dt : 0;
            if (legsFor > 1 && !legs)
            {
                legsWait += dt;
                // better not right before the next number either, but not forever
                double next = (h - heights.Next(h)) / Math.Max(0.1, -vs);
                if (room && (next > 1.5 || legsWait > 4)) { legs = true; warned = 4; calls.Add(ReadWords.Ev("land_legs", ReadRank.After)); }
            }
            // the slope, once. Again only after the ship found level ground and left it
            warned -= dt;
            bool near = i.height < 300 && i.height > 10;
            steepFor = near && i.slope >= Steep ? steepFor + dt : 0;
            levelFor = near && i.slope < Steep * 0.6 ? levelFor + dt : 0;
            if (levelFor > 3) steep = false;
            if (steepFor > 1 && !steep && !fast && room && warned <= 0) { steep = true; warned = 4; calls.Add(ReadWords.Ev("land_slope", ReadRank.After)); }
            FuelCalls(i, calls);

            double step = heights.Passed(h, h + vs * Lead, dt, h < 15 * unit ? 1.6 : Gap);
            if (step > 0) AddHeight(i, (int)step, calls);
            hoverQuiet -= dt;
            if (Hovers(i, dt) && hoverQuiet <= 0)
            {
                hoverQuiet = 20;
                string es = "Parados.", en = "Holding.";
                Drift(i, unit, ref es, ref en);
                calls.Add(ReadWords.Say(es, en));
            }
        }

        void AddHeight(LandingInput i, int step, List<ReadCall> calls)
        {
            double unit = i.feet ? Foot : 1;
            ReadCall c = ReadWords.HeightCall(step, i.feet, -i.vs * unit);
            driftLast = i.height < 100 && !driftLast && Drift(i, unit, ref c.Spanish, ref c.English);
            c.LandingHeight = true;
            c.Number = step;
            c.Room = (i.height * unit - heights.Next(step)) / Math.Max(0.1, -i.vs * unit);
            c.Mood = step == 300 || step == 100 ? "curious" : step == 50 || step == 20 || step == 10 ? "scared" : null;
            calls.Add(c);
            missedHeight = false;
            sinceNumber = 0;
            hoverFor = rise = riseLow = riseHigh = 0;
        }

        public void MissedHeight() { if (Active) missedHeight = true; }

        // Never replay the old step. Give one current reading once the count and urgent calls are clear.
        public void ResumeHeight(LandingInput i, bool free, List<ReadCall> calls)
        {
            if (!missedHeight || !Active || Doomed || !free || calls.Count != 0 || !i.ready || i.onGround
                || i.vs >= -0.05 || i.height < 3 || i.height < -i.vs * 1.5) return;
            int height = (int)Math.Round((i.height + i.vs * Lead) * (i.feet ? Foot : 1));
            heights.RestartGap();
            AddHeight(i, height, calls);
        }

        static bool Drift(LandingInput i, double unit, ref string es, ref string en)
        {
            double f = Math.Abs(i.forward), r = Math.Abs(i.right), v = Math.Max(f, r);
            if (v < 1) return false;
            string wes = f >= r ? (i.forward > 0 ? "Adelante" : "Atrás") : i.right > 0 ? "Derecha" : "Izquierda";
            string wen = f >= r ? (i.forward > 0 ? "Forward" : "Back") : i.right > 0 ? "Right" : "Left";
            int n = (int)Math.Round(v * unit);
            es += " " + wes + ", " + (v > 5.5 ? "rápido" : ReadWords.Es(n)) + ".";
            en += " " + wen + (v > 5.5 ? ", fast" : " " + ReadWords.En(n)) + ".";
            return true;
        }

        void FuelCalls(LandingInput i, List<ReadCall> calls)
        {
            if (double.IsNaN(i.hover) || i.height < 3) return;
            int hit = -1;
            for (int k = 0; k < 4; k++) if (!fuelDone[k] && i.hover <= FuelSteps[k]) { fuelDone[k] = true; hit = k; }
            if (hit < 0) return;
            HadFuelCall = true;
            ReadCall c = hit == 0 ? ReadWords.Say("Sesenta segundos.", "Sixty seconds.", ReadRank.Urgent)
                       : hit == 1 ? ReadWords.Say("Treinta segundos.", "Thirty seconds.", ReadRank.Urgent)
                       : ReadWords.Ev(hit == 2 ? "land_fuel_ten" : "land_fuel_out", ReadRank.Urgent);
            c.Fuel = hit < 2;
            calls.Add(c);
        }

        void Touch(LandingInput i, List<ReadCall> calls)
        {
            if (Doomed) { Reset(); return; }   // no contact light for a crash
            Active = false;
            downFor = 0.001;
            contact = stopped = false;
            onSlope = steep && i.slope >= Steep * 0.6;
            leanAt = i.lean;
            calls.Add(ReadWords.Ev("land_contact", ReadRank.Urgent));
        }

        void Down(LandingInput i, double dt, List<ReadCall> calls)
        {
            downFor += dt;
            if (!i.onGround && i.height > 8) { Reset(); return; }   // it bounced away
            if (!contact && downFor > 1.2 && i.throttleZero)
            {
                contact = true;
                if (engineAgo < 4 + downFor) { stopped = true; calls.Add(ReadWords.Ev("land_engine_off")); }
            }
            // on a slope it can still slide or fall, so that word waits a little longer
            if (downFor < (stopped ? 5 : 3.5) + (onSlope ? 2 : 0) || !i.onGround) return;
            bool fuel = HadFuelCall, fast = HadFastCall, slope = onSlope, fell = i.lean > leanAt + Fell;
            Reset();
            HadFuelCall = fuel; HadFastCall = fast;   // the exchange after it can mention them
            Tipped = fell;
            if (!fell) calls.Add(ReadWords.Ev(slope ? "land_slope_done" : "land_done"));
        }
    }

    public struct DockInput
    {
        public bool ready;           // a target port the player means to dock with
        public double dist, closing; // m between the ports, m/s toward it
        public double right, up, ahead;   // m the target port is off to the side of our port. ahead is toward the nose of the ship
        public bool going;           // this docking was on already, before the player switched to the other ship
        public double angle;         // degrees the ports are out of line, NaN when unknown
        public bool feet;
    }

    public sealed class DockReader
    {
        public const double StartDist = 200, LostTime = 3;
        readonly ReadLadder steps = new ReadLadder(200, 150, 100, 75, 50, 40, 30, 20, 10, 5, 3, 2, 1);
        double nearest, away, fastQuiet, sideQuiet, crookedFor, crookedQuiet, awayQuiet, closeFor, lostFor;
        int numbers;

        /// <summary>The call for the side the target port is on, null when it is straight ahead of our port. A port can point any
        /// way: along the nose, then the sides are right, left, up and down. On top or on a side of the ship, then forward and
        /// back take the place of two of them.</summary>
        public static string SideCall(double right, double up, double ahead, double least)
        {
            double r = Math.Abs(right), u = Math.Abs(up), a = Math.Abs(ahead);
            if (!(Math.Max(a, Math.Max(r, u)) > least)) return null;
            return a > r && a > u ? (ahead > 0 ? "dock_forward" : "dock_back") : r >= u ? (right > 0 ? "dock_right" : "dock_left") : up > 0 ? "dock_up" : "dock_down";
        }

        public bool Active { get; private set; }
        /// <summary>s within a meter and a half of the same spot, also sideways. After it the ship is parked, not docking.</summary>
        public const double ParkedTime = 45;
        double still, stillDist, stillRight, stillUp, stillAhead;
        /// <summary>No small talk. Not for a ship that waits next to a station.</summary>
        public bool Hold { get { return Active && still < ParkedTime; } }
        /// <summary>The first number and the one at 10 also get an answer from Mission Control.</summary>
        public double AnswerAt { get; private set; }

        public void Reset()
        {
            Active = false;
            steps.Reset();
            still = nearest = away = fastQuiet = sideQuiet = crookedFor = crookedQuiet = awayQuiet = closeFor = lostFor = AnswerAt = 0;
            numbers = 0;
        }

        public void Update(DockInput i, double dt, List<ReadCall> calls)
        {
            AnswerAt = 0;
            if (!i.ready || double.IsNaN(i.dist) || i.dist < 0)
            {
                closeFor = 0;
                lostFor += dt;   // ports that turn away for a moment do not end it
                if (Active && lostFor > LostTime) Reset();
                return;
            }
            lostFor = 0;
            double unit = i.feet ? LandingReader.Foot : 1;
            if (!Active)
            {
                if (i.dist > StartDist) return;
                // this close only when it really closes in, so a ship that just undocked is left alone
                closeFor = i.closing >= 0.1 ? closeFor + dt : 0;
                bool near = i.dist < 12;
                if (i.going ? i.closing < -0.15 : closeFor < (near ? 1.5 : dt * 0.5)) return;
                Reset();
                Active = true;
                nearest = i.dist;
                steps.StartAt(i.dist * unit);
                if (!i.going && !near) calls.Add(ReadWords.Ev("dock_open"));
            }
            nearest = Math.Min(nearest, i.dist);
            fastQuiet -= dt; sideQuiet -= dt; crookedQuiet -= dt; awayQuiet -= dt;
            away = i.closing < -0.15 ? away + dt : 0;
            still += dt;
            if (Math.Abs(i.dist - stillDist) > 1.5 || Math.Abs(i.right - stillRight) > 1.5 || Math.Abs(i.up - stillUp) > 1.5 || Math.Abs(i.ahead - stillAhead) > 1.5)
            { still = 0; stillDist = i.dist; stillRight = i.right; stillUp = i.up; stillAhead = i.ahead; }
            if ((away > 4 && i.dist > nearest + 25) || i.dist > StartDist * 1.2)
            {
                bool was = nearest < 120;
                Reset();
                if (was) calls.Add(ReadWords.Ev("dock_abort"));
                return;
            }
            if (i.closing > 0.6 + i.dist * 0.07 && i.dist < 120 && fastQuiet <= 0)
            {
                fastQuiet = 8;
                calls.Add(ReadWords.Ev("dock_fast", ReadRank.Urgent));
            }
            if (away > 2.5 && i.dist < 60 && awayQuiet <= 0) { awayQuiet = 25; calls.Add(ReadWords.Ev("dock_away")); }
            crookedFor = !double.IsNaN(i.angle) && i.angle > 12 && i.dist < 20 ? crookedFor + dt : 0;
            if (Hold && crookedFor > 2 && crookedQuiet <= 0) { crookedQuiet = 20; calls.Add(ReadWords.Ev("dock_crooked")); }

            double d = i.dist * unit;
            double step = steps.Passed(d, d - i.closing * unit * LandingReader.Lead, dt, i.dist < 6 ? 1.6 : 2.5);
            if (step > 0)
            {
                string a, b;
                ReadWords.Slow(i.closing * unit, out a, out b);
                calls.Add(new ReadCall { Spanish = ReadWords.Cap(ReadWords.Es((int)step)) + ". Cerrando a " + a + ".",
                                         English = ReadWords.Cap(ReadWords.En((int)step)) + ". Closing at " + b + ".", Rank = ReadRank.Number, Number = (int)step, Room = (d - steps.Next(step)) / Math.Max(0.05, i.closing * unit),
                                         Mood = step == 50 || step == 20 ? "curious" : step == 5 || step == 1 ? "scared" : null });
                if (numbers++ == 0 || step == 10) AnswerAt = step;
            }
            else if (Hold && i.dist < 50 && i.dist > 1.5 && sideQuiet <= 0)
            {
                string side = SideCall(i.right, i.up, i.ahead, Math.Max(0.4, i.dist * 0.12));
                if (side != null) { sideQuiet = 9; calls.Add(ReadWords.Ev(side)); }
            }
        }
    }

    public struct BurnInput
    {
        public bool ready, hasNode, thrusting, flameout;
        public double ignitionIn;    // s until the burn has to start, half of it before the node
        public double nodeIn;        // s until the node itself
        public double left;          // m/s the node still asks for
        public double burnTime;      // s at full thrust, NaN when unknown
        public double accel;         // m/s2 the engines give now
        public double pointing;      // degrees off the node
        public double apKm, peKm, safeKm;   // orbit, and the lowest height that holds
        public double toAp;          // s to the apoapsis
        public bool rising, lowBusy; // going up. lowBusy: a landing or entry is on, this is no maneuver
    }

    /// <summary>How long before the node the burn starts. The navball of the game knows it best: it counts every stage and the
    /// percentage the player set there. It stops counting while it is folded in, and knows nothing before the delta-v is worked out.</summary>
    public sealed class BurnLead
    {
        object node;
        double value, at, lead = double.NaN, speed;

        /// <summary>s before the node. shown: the start time on the navball in s from now. known: the navball has a burn time.
        /// own: our own answer for when it has none. steady: no time warp. hold: the engine runs, so the start is in the past.</summary>
        public double Update(object n, double ut, double nodeIn, double nodeSpeed, double shown, bool known, double own, bool steady, bool hold)
        {
            if (!ReferenceEquals(n, node)) { node = n; value = shown; at = ut; lead = double.NaN; return own; }
            if (!hold)
            {
                bool moved = shown != value;
                if (moved) { value = shown; at = ut; }
                double l = nodeIn - shown;
                if (moved && steady)
                {
                    bool good = known && l > -1 && l < 1e7;   // also false for NaN
                    lead = good ? Math.Max(0, l) : double.NaN;
                    speed = nodeSpeed;
                }
                // it stands still and the plan was changed since
                else if (ut - at > 1 && Math.Abs(nodeSpeed - speed) > 0.1) lead = double.NaN;
            }
            return double.IsNaN(lead) ? own : lead;
        }
    }

    public sealed class BurnReader
    {
        readonly ReadLadder toGo = new ReadLadder(100, 50, 20, 10);
        bool open, tenSaid, countSaid, pointSaid, lit, lateSaid, halfSaid, cutSaid, overSaid, shortSaid, apSaid;
        double total, least, burning, idle, pe0, orbitDue, litLong;
        const double Open = 1e8;   // km, an apoapsis beyond it means the ship does not stay
        bool suborbital0, done, lowSaid;
        double thrustFor, offFor, sinceNumber = 99, last, jumpQuiet;
        ReadCall cutoff, earlyCut;
        double cutoffTime, secondsLeft, cutLeft;
        bool thirtySaid, nodeTenSaid, nodeSaid, doneSaid, stopSaid;

        /// <summary>So little is left that the burn counts as done.</summary>
        bool Enough(double left) { return left < Math.Max(Math.Min(2, total * 0.3), total * 0.05); }

        /// <summary>The word after the cut, once for each burn. A burn that went too far has its own.</summary>
        void Finish(List<ReadCall> calls)
        {
            if (cutLeft > 0 || doneSaid || overSaid || !lit || burning < 0.5 || !Enough(least)) return;
            doneSaid = true;
            calls.Add(ReadWords.Ev("burn_done"));
        }
        readonly ReadLadder early = new ReadLadder(600, 300, 120);

        /// <summary>"Two minutes to the burn. Node in two minutes ten." The node is left out when the burn is so short that
        /// both are nearly the same.</summary>
        public static ReadCall TimeCall(double burn, double node)
        {
            string a, b, es, en;
            ReadWords.Time(burn, out es, out en);
            es = ReadWords.Cap(es) + " para encender."; en = ReadWords.Cap(en) + " to the burn.";
            if (node - burn >= 5) { ReadWords.Time(node, out a, out b); es += " Nodo en " + a + "."; en += " Node in " + b + "."; }
            ReadCall c = ReadWords.Say(es, en, ReadRank.Talk);
            c.Clock = true;
            return c;
        }

        public bool Busy { get; private set; }
        /// <summary>No small talk: from a moment before the first word about the burn until it is over.</summary>
        public bool Hold { get; private set; }
        /// <summary>s before the burn. A chat that runs then still has time to end before the first call.</summary>
        public const double QuietFrom = 75;
        /// <summary>s after the ignition time. Nobody lit the engine by then, so the burn is skipped and the small talk goes on.</summary>
        public const double Missed = 40;
        /// <summary>The count of five is on.</summary>
        public bool Counting { get { return countSaid && !lit && last > 0; } }

        /// <summary>A burn is close or on. The same question when nobody reads the numbers. rate: the time warp, a chat takes just
        /// as long in it while the burn comes faster.</summary>
        public static bool Near(BurnInput i, double rate)
        {
            if (!i.ready || i.lowBusy || !i.hasNode || i.left < 2) return false;
            // a node that was left behind long ago has nothing to do with the burn of now
            if (i.thrusting) return i.ignitionIn < QuietFrom && i.pointing < 30 && i.ignitionIn > -60 - (i.burnTime > 0 ? i.burnTime * 1.5 : 540);
            return i.ignitionIn > -Missed && i.ignitionIn < Math.Max(QuietFrom, 25 * rate);
        }

        /// <summary>The burn is on, or it stopped a moment ago.</summary>
        public bool Running { get { return lit && !done; } }

        /// <summary>The burn of this node was missed, or it is over, and the player left the node there. The next node takes its place.
        /// nextIn: s until that node. running: this is the burn that is on.</summary>
        public static bool Passed(BurnInput i, double nextIn, bool running)
        {
            if (!(i.ignitionIn < -Missed)) return false;
            if (running && i.ignitionIn > -60 - (i.burnTime > 0 ? i.burnTime * 1.5 : 540)) return false;
            // the engine runs for this node, also when nobody saw it start
            return !(i.thrusting && nextIn > QuietFrom && Near(i, 1));
        }

        public void Reset()
        {
            apSaid = lowSaid = false;
            early.Reset();
            last = jumpQuiet = 0;
            orbitDue = burning = idle = litLong = thrustFor = offFor = 0;
            Busy = Hold = false;
            NewNode();
        }

        void NewNode()
        {
            CancelCutoff();
            thirtySaid = nodeTenSaid = nodeSaid = doneSaid = stopSaid = false;
            done = tenSaid = countSaid = pointSaid = lit = lateSaid = halfSaid = cutSaid = overSaid = shortSaid = open = false;
            total = least = 0;
            toGo.Reset();
        }

        public void CancelCutoff()
        {
            if (cutoff != null) cutoff.Cancelled = true;
            if (earlyCut != null) earlyCut.Cancelled = true;
            cutoff = earlyCut = null;
            cutLeft = 0;
        }

        public void Update(BurnInput i, double dt, List<ReadCall> calls)
        {
            if (cutoff != null && (!i.thrusting || !i.hasNode || i.lowBusy || !i.ready))
            {
                cutoff.Cancelled = true;
                cutoff = null;
                // The normal completion tolerance can be several seconds on a long burn.
                // Use the time at the last measured thrust instead, allowing for a normal trim.
                if (i.hasNode && !i.flameout && !overSaid && cutoffTime < 3.8 &&
                    secondsLeft > 0.6 && i.left > 0.5 && i.left <= least + 0.1)
                    cutLeft = i.left;
            }
            if (i.thrusting && cutLeft > 0) CancelCutoff();
            if (!i.ready) apSaid = lowSaid = false;   // on the ground, so the next flight starts over
            if (!i.ready || i.lowBusy) { if (open || Busy || Hold) Reset(); return; }
            Orbit(i, dt, calls);
            // many players throw the node away right after the cut
            if (!i.hasNode) { if (open) { Finish(calls); NewNode(); } early.Reset(); last = 0; Busy = Hold = false; return; }
            // a time warp, or a plan that was moved
            bool jump = last - i.ignitionIn > 3;
            // the burn comes later than it seemed: the plan was moved, or another engine was lit. The calls come again
            if (open && !lit && last < -Missed && i.ignitionIn > last + 3) NewNode();   // that one was missed, this is another burn
            if (open && !lit && i.ignitionIn > last + 3)
            {
                thirtySaid &= i.ignitionIn < 30.5;
                tenSaid &= i.ignitionIn < 10.4;
                countSaid &= i.ignitionIn < 5.4;
                lateSaid &= i.ignitionIn < -5;
            }
            if (lit && last - i.ignitionIn > 120) doneSaid = stopSaid = true;   // long ago by now
            last = i.ignitionIn;
            jumpQuiet -= dt;
            if (!open)
            {
                double far = early.Passed(i.ignitionIn, i.ignitionIn, dt, 5);
                if (far > 0 && i.left >= 2 && !i.thrusting && i.ignitionIn > far - 5) calls.Add(TimeCall(far, far + i.nodeIn - i.ignitionIn));
                if (i.ignitionIn > 60 || i.ignitionIn < -40 || i.left < 2 || (i.thrusting && i.pointing > 30)) { Busy = false; Hold = Near(i, 1); return; }
                NewNode();
                open = true;
                total = least = i.left;
                toGo.StartAt(i.left);
                // the burn runs already, only its end is still news
                if (i.thrusting) { lit = halfSaid = true; burning = idle = 0; }
                else if (i.ignitionIn > 50) calls.Add(ReadWords.Ev("burn_open"));
                else jump = true;
            }
            else if (lit && !i.thrusting && i.ignitionIn > 12 && idle > 2)
            {
                // another node took the place of this one
                Finish(calls);
                NewNode();
                Busy = Hold = false;
                return;
            }
            Busy = true;
            if (!lit)
            {
                total = least = i.left;
                toGo.StartAt(i.left);
                if (i.ignitionIn > 90 || i.ignitionIn < -90) { NewNode(); Busy = Hold = false; return; }   // the plan was moved
                Hold = i.ignitionIn > -Missed || i.thrusting;
                // back from a time warp: how much is left now
                if (jump && jumpQuiet <= 0 && i.ignitionIn > 13 && i.ignitionIn < 58)
                {
                    jumpQuiet = 4;
                    thirtySaid |= i.ignitionIn < 36;
                    calls.Add(TimeCall(i.ignitionIn, i.nodeIn));
                }
                if (!thirtySaid && i.ignitionIn < 30.5) { thirtySaid = true; if (i.ignitionIn > 27) calls.Add(TimeCall(30, 30 + i.nodeIn - i.ignitionIn)); }
                if (!pointSaid && i.ignitionIn < 20 && i.ignitionIn > 12 && i.pointing > 12) { pointSaid = true; calls.Add(ReadWords.Ev("burn_point")); }
                if (!tenSaid && i.ignitionIn < 10.4) { tenSaid = true; if (i.ignitionIn > 8.5) calls.Add(ReadWords.Say("Diez segundos.", "Ten seconds.")); }
                // rendered early, five sentences take a moment
                if (!countSaid && i.ignitionIn < 5.4)
                {
                    countSaid = true;
                    if (i.ignitionIn > 4.6 && !i.thrusting)
                        calls.Add(new ReadCall { Spanish = "Cinco. Cuatro. Tres. Dos. Uno.", English = "Five. Four. Three. Two. One.", Rank = ReadRank.Urgent, Spaced = true });
                }
                litLong = i.thrusting ? litLong + dt : 0;   // a tap of the throttle is no ignition
                if (litLong > 0.25 && i.ignitionIn < 60) { lit = true; burning = 0; idle = 0; calls.Add(ReadWords.Ev("burn_ignition", ReadRank.Urgent)); }
                else if (!lateSaid && i.ignitionIn < -5 && i.ignitionIn > -40) { lateSaid = true; calls.Add(ReadWords.Ev("burn_late", ReadRank.Urgent)); }
                return;
            }

            least = Math.Min(least, i.left);
            sinceNumber += dt;
            if (i.thrusting) { burning += dt; idle = 0; } else idle += dt;
            double seconds = i.accel > 0.01 ? i.left / i.accel : double.PositiveInfinity;
            Hold = i.thrusting || idle < 6;
            if (!shortSaid && i.flameout && i.left > Math.Max(5, total * 0.03)) { shortSaid = true; calls.Add(ReadWords.Ev("burn_short", ReadRank.Urgent)); }
            // the node itself, only in a burn that is long enough to have room for it
            bool room = i.thrusting && i.burnTime > 14 && seconds > 6;
            if (!nodeTenSaid && i.nodeIn < 10.4) { nodeTenSaid = true; if (room && i.nodeIn > 9 && i.burnTime > 30 && sinceNumber > 3) { sinceNumber = 0; calls.Add(ReadWords.Say("Nodo en diez segundos.", "Node in ten seconds.")); } }
            if (!nodeSaid && i.nodeIn < 0.35)
            {
                nodeSaid = true;
                if (room && i.nodeIn > -2)
                {
                    bool half = !halfSaid && Math.Abs(i.left / total - 0.5) < 0.12;
                    halfSaid |= half;
                    sinceNumber = 0;
                    calls.Add(half ? ReadWords.Say("Estamos en el nodo. La mitad.", "At the node. Halfway.") : ReadWords.Say("Estamos en el nodo.", "At the node."));
                }
            }
            double step = toGo.Passed(i.left, i.left - i.accel * LandingReader.Lead, dt, 3);
            if (i.thrusting && !cutSaid && seconds < 3.8)
            {
                cutSaid = true;
                if (seconds > 2.6 && burning > 3)
                {
                    cutoffTime = 0;
                    cutoff = new ReadCall { Spanish = "Tres. Dos. Uno. Corta.", English = "Three. Two. One. Cut.", Rank = ReadRank.Urgent, Spaced = true, Cutoff = true, Mood = "proud" };
                    calls.Add(cutoff);
                }
            }
            else if (i.thrusting && !halfSaid && i.left < total / 2)
            {
                halfSaid = true;
                if (i.burnTime > 20 && sinceNumber > 3) { sinceNumber = 0; calls.Add(ReadWords.Say("La mitad.", "Halfway.")); }
            }
            else if (step > 0 && i.thrusting && seconds > 5 && sinceNumber > 3)
            {
                sinceNumber = 0;
                ReadCall c = ReadWords.Say("Faltan " + ReadWords.Es((int)step) + ".", ReadWords.Cap(ReadWords.En((int)step)) + " to go.");
                c.Number = (int)step;
                c.Room = (i.left - toGo.Next(step)) / Math.Max(0.01, i.accel);
                calls.Add(c);
            }
            if (cutoff != null)
            {
                secondsLeft = seconds;
                cutoffTime += dt;
            }
            if (cutLeft > 0 && idle >= 0.35 && !stopSaid && !shortSaid && !overSaid && !i.flameout)
            {
                stopSaid = true;
                earlyCut = ReadWords.EarlyCut(Math.Max(1, (int)Math.Round(cutLeft)), 0);
                calls.Add(earlyCut);
            }
            // a plan that is changed after the burn also asks for more again
            if (!overSaid && !doneSaid && !done && idle < 3 && least < 10 && i.left > least + Math.Max(1.5, total * 0.01) && burning > 1)
            { overSaid = true; calls.Add(ReadWords.Ev("burn_over")); }
            // a moment of rest, so a last tap of the throttle still belongs to the burn
            if (idle > 1.5 && Enough(i.left)) Finish(calls);
            else if (idle > 4 && !stopSaid && !doneSaid && !overSaid && !shortSaid && !i.flameout && burning > 1 && !Enough(i.left))
            {
                stopSaid = true;
                int rest = (int)(i.left >= 100 ? Math.Round(i.left / 10) * 10 : Math.Max(1, Math.Round(i.left)));
                calls.Add(ReadWords.Say(rest == 1 ? "Motor apagado. Falta uno." : "Motor apagado. Faltan " + ReadWords.Es(rest) + ".", "Engine off. " + ReadWords.Cap(ReadWords.En(rest)) + " to go.", ReadRank.Talk));
            }
            if (idle > 6 && ((cutLeft == 0 && i.left < Math.Max(2, total * 0.05)) || overSaid || idle > 60)) done = true;
            if (!done) return;
            Busy = Hold = false;
            if (i.ignitionIn > 12) NewNode();   // the next node of the plan
        }

        void Orbit(BurnInput i, double dt, List<ReadCall> calls)
        {
            bool held = i.peKm >= i.safeKm;
            if (i.thrusting)
            {
                if (thrustFor <= 0) { pe0 = i.peKm; suborbital0 = !held || i.apKm > Open; }
                thrustFor += dt;
                offFor = 0;
            }
            else if (thrustFor > 0)
            {
                offFor += dt;
                if (offFor > 3)
                {
                    bool big = thrustFor > 6, raised = i.peKm > pe0 + 5;
                    thrustFor = 0;
                    // only when there was no orbit before this burn. A burn in orbit that changes it is no news
                    if (big && held && suborbital0 && i.apKm <= Open) orbitDue = 4;   // after the word about the cut
                    // a deorbit burn lowers the periapsis on purpose
                    else if (big && !held && suborbital0 && raised && i.apKm > i.safeKm && !i.rising && !lowSaid) { lowSaid = true; calls.Add(ReadWords.Ev("orbit_low")); }
                }
            }
            if (orbitDue > 0) { orbitDue -= dt; if (orbitDue <= 0) calls.Add(ReadWords.Ev("orbit_done")); }
            if (held) { apSaid = lowSaid = false; return; }
            if (i.apKm < i.safeKm) return;   // the air can pull it down and the engine up again, that is no new flight
            if (!apSaid && !i.hasNode && i.rising && !i.thrusting && i.toAp <= 60 && i.toAp > 40)
            { apSaid = true; calls.Add(ReadWords.Ev("orbit_apoapsis")); }
        }
    }

    public struct EntryInput
    {
        public bool ready, fast;       // fast: at least 0.6 of orbit speed
        public double altKm, topKm, vs, g, height, steep;   // steep: degrees below the horizon
        public bool shield;            // a heat shield is aboard
        public double shieldOff;       // degrees the shield points away from the flight direction
        // the main parachutes, a drogue alone does not land a ship
        public bool hot, chuteStowed, chuteSafe, chuteOpen, landing, plane, engineOn;
    }

    public sealed class EntryReader
    {
        readonly ReadLadder heights = new ReadLadder(60, 50, 40, 30, 20, 10);
        int gSaid;
        double peak, g, easeFor, shieldFor, shieldQuiet, chuteQuiet, sinceCall;
        bool heavy, eased, steepSaid, safeSaid;

        public bool Active { get; private set; }
        public bool Hold { get { return Active && sinceCall < 3; } }

        public void Reset()
        {
            Active = heavy = eased = steepSaid = safeSaid = false;
            gSaid = 0;
            peak = easeFor = shieldFor = shieldQuiet = chuteQuiet = 0;
            g = 1;
            sinceCall = 99;
            heights.Reset();
        }

        public void Update(EntryInput i, double dt, List<ReadCall> calls)
        {
            int had = calls.Count;
            sinceCall += dt;
            chuteQuiet -= dt;
            if (!i.ready || i.topKm <= 0) { if (Active) Reset(); return; }
            // low, fast and nothing open yet. This one also counts for a fall that was no entry
            if (!i.plane && i.chuteStowed && !i.chuteOpen && !i.engineOn && !i.landing && i.height < 1200 && i.height > 60 && i.vs < -40 && chuteQuiet <= 0)
            { chuteQuiet = 5; calls.Add(ReadWords.Ev("entry_chute_now", ReadRank.Urgent)); }
            if (!Active)
            {
                if (!i.fast || i.vs > -5 || i.altKm > i.topKm || i.altKm < i.topKm * 0.6) return;
                Reset();
                Active = true;
                heights.StartAt(i.altKm);
                calls.Add(ReadWords.Ev("entry_open"));
            }
            if (i.altKm > i.topKm * 1.01 && i.vs > 0) { Reset(); calls.Add(ReadWords.Ev("entry_skip")); return; }
            if (i.chuteOpen || i.landing || i.height < 1500) { Reset(); return; }

            if (!steepSaid && i.altKm > i.topKm * 0.5 && i.steep > 14) { steepSaid = true; calls.Add(ReadWords.Ev("entry_steep")); }
            shieldQuiet -= dt;
            shieldFor = i.shield && i.hot && i.shieldOff > 40 ? shieldFor + dt : 0;
            if (shieldFor > 0.8 && shieldQuiet <= 0) { shieldQuiet = 10; calls.Add(ReadWords.Ev("entry_shield", ReadRank.Urgent)); }

            g += (i.g - g) * Math.Min(1, dt / 0.4);
            peak = Math.Max(peak, g);
            for (int k = 8; k >= 2; k -= 2)
                if (g >= k && gSaid < k)
                {
                    gSaid = k;
                    calls.Add(ReadWords.Say(ReadWords.Cap(ReadWords.Es(k)) + " ge.", ReadWords.Cap(ReadWords.En(k)) + " G."));
                    break;
                }
            if (!heavy && g >= 6) { heavy = true; calls.Add(ReadWords.Ev("entry_heavy")); }
            easeFor = peak > 2.5 && g < peak * 0.6 ? easeFor + dt : 0;
            if (!eased && easeFor > 2) { eased = true; calls.Add(ReadWords.Ev("entry_ease")); }

            double step = heights.Passed(i.altKm, i.altKm + i.vs / 1000 * LandingReader.Lead, dt, 4);
            if (step > 0)
            {
                ReadCall c = ReadWords.Say(ReadWords.Cap(ReadWords.Es((int)step)) + " kilómetros.", ReadWords.Cap(ReadWords.En((int)step)) + " kilometers.");
                c.Number = (int)step;
                calls.Add(c);
            }
            if (!safeSaid && i.chuteStowed && i.chuteSafe && i.vs < -20 && i.altKm < i.topKm * 0.35) { safeSaid = true; calls.Add(ReadWords.Ev("entry_chute_safe")); }
            if (calls.Count > had) sinceCall = 0;
        }
    }

    public struct EvaInput
    {
        public bool ready, flying, pack, ladder, onGround;   // flying: off the ground and not on a ladder
        public bool onShip;       // stands on a vessel. Then it is neither flying nor on the ground
        public double ship;       // m to the ship, NaN without one
        public double closing;    // m/s toward it
        public double fuel;       // 0 to 1
        public double height, vs, gravity;
        public bool feet;
    }

    public sealed class EvaReader
    {
        static readonly double[] Dist = { 10, 25, 50, 100, 200, 500 };
        readonly ReadLadder fall = new ReadLadder(100, 75, 50, 40, 30, 20, 10);
        double last = double.NaN, sinceNumber, slowQuiet, brakeQuiet, airFor, ladderFor, groundFor;
        double packQuiet, feetQuiet, ladderQuiet;
        bool far, half, low, empty, packSaid, ladderSaid, feetSaid, flew;

        public bool Hold { get { return sinceNumber < 2.5; } }
        /// <summary>The jetpack, the feet on the ground and the ladder each wait this long before they are news again, s.</summary>
        public const double Again = 15;

        public void Reset()
        {
            packQuiet = feetQuiet = ladderQuiet = 0;
            last = double.NaN;
            sinceNumber = 99;
            slowQuiet = brakeQuiet = airFor = ladderFor = groundFor = 0;
            far = half = low = empty = packSaid = ladderSaid = feetSaid = flew = false;
            fall.Reset();
        }

        public void Update(EvaInput i, double dt, List<ReadCall> calls)
        {
            sinceNumber += dt; slowQuiet -= dt; brakeQuiet -= dt; packQuiet -= dt; feetQuiet -= dt; ladderQuiet -= dt;
            if (!i.ready) { last = double.NaN; return; }
            double unit = i.feet ? LandingReader.Foot : 1;
            if (i.pack && i.flying && !packSaid) { packSaid = true; if (packQuiet <= 0) { packQuiet = Again; calls.Add(ReadWords.Ev("eva_pack")); } }
            if (!i.pack) packSaid = false;
            airFor = i.flying ? airFor + dt : 0;
            if (airFor > 3 && i.pack) flew = true;

            ladderFor = i.ladder ? ladderFor + dt : 0;
            if (ladderFor > 0.5 && flew && !ladderSaid) { ladderSaid = true; flew = false; if (ladderQuiet <= 0) { ladderQuiet = Again; calls.Add(ReadWords.Ev("eva_ladder")); } }
            if (!i.ladder) ladderSaid = false;
            groundFor = i.onGround ? groundFor + dt : 0;
            if (groundFor > 1 && flew && !feetSaid) { feetSaid = true; flew = false; if (feetQuiet <= 0) { feetQuiet = Again; calls.Add(ReadWords.Ev("eva_feet")); } }
            // on top of a ship after a flight: it came down, but not on the ground
            if (i.onShip) flew = false;
            if (!i.onGround) feetSaid = false;

            if (i.pack || i.flying)
            {
                if (!empty && i.fuel <= 0.10) { empty = low = half = true; calls.Add(Fuel("eva_empty")); }
                else if (!low && i.fuel <= 0.25) { low = half = true; calls.Add(Fuel("eva_low")); }
                else if (!half && i.fuel <= 0.50) { half = true; calls.Add(ReadWords.Say("Mochila a la mitad.", "Jetpack at half.")); }
            }
            if (i.fuel > 0.9) half = low = empty = false;

            if (!i.flying || !i.pack) { last = double.NaN; return; }
            // coming down on a planet: the ground counts and not the ship
            if (i.gravity > 0.1 && i.height < 130 && i.vs < -1.2)
            {
                if (i.vs < -8 && i.height < -i.vs * 12 && brakeQuiet <= 0) { brakeQuiet = 4; calls.Add(ReadWords.Say("¡Frena!", "Brake!", ReadRank.Urgent)); }
                double h = i.height * unit, step = fall.Passed(h, h + i.vs * unit * LandingReader.Lead, dt, 2.2);
                if (step > 0) { calls.Add(ReadWords.Say(ReadWords.Cap(ReadWords.Es((int)step)) + ".", ReadWords.Cap(ReadWords.En((int)step)) + ".")); sinceNumber = 0; }
                return;
            }
            if (double.IsNaN(i.ship)) return;
            if (i.closing > 3 && i.ship < 25 && slowQuiet <= 0) { slowQuiet = 8; calls.Add(ReadWords.Ev("eva_slow", ReadRank.Urgent)); }
            if (!far && i.ship > 200) { far = true; calls.Add(ReadWords.Ev("eva_far")); }
            if (i.ship < 100) far = false;
            double d = i.ship * unit;
            if (!double.IsNaN(last) && sinceNumber > 4)
                foreach (double s in Dist)
                    if ((last < s) != (d < s) && !(s == 200 && far && !i.feet && i.closing < 0))
                    {
                        calls.Add(ReadWords.Say(ReadWords.Cap(ReadWords.Es((int)s)) + (i.feet ? " pies." : " metros."), ReadWords.Cap(ReadWords.En((int)s)) + (i.feet ? " feet." : " meters.")));
                        sinceNumber = 0;
                        break;
                    }
            last = d;
        }

        static ReadCall Fuel(string ev) { ReadCall c = ReadWords.Ev(ev, ReadRank.Urgent); c.Fuel = true; return c; }
    }
}
