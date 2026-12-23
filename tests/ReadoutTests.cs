// Flies landings, dockings, burns, entries and EVAs through ReadoutRules and counts the lines of every scene.
using System;
using System.Collections.Generic;
using System.IO;
using Lonapse;

static class ReadoutTests
{
    const double Dt = 0.02;

    static string Join(List<string> l) { return string.Join(" | ", l.ToArray()); }
    static void Note(List<ReadCall> calls, List<string> said, List<double> at, double t)
    {
        foreach (ReadCall c in calls) { said.Add(c.Event ?? c.English); at.Add(t); }
        calls.Clear();
    }

    sealed class Lander
    {
        public readonly LandingReader r = new LandingReader();
        public readonly List<string> said = new List<string>(); public readonly List<double> at = new List<double>();
        readonly List<ReadCall> calls = new List<ReadCall>();
        public LandingInput i; double t;
        public Lander(double height)
        {
            i = new LandingInput { ready = true, engineOn = true, height = height, maxAccel = 8, gravity = 1.6, hover = 300 };
        }
        public Lander Leg(double seconds, double vs)
        {
            for (double s = 0; s < seconds; s += Dt)
            {
                i.vs = i.onGround ? 0 : vs;
                i.height += i.vs * Dt;
                if (i.height <= 0) { i.height = 0; i.onGround = true; }
                r.Update(i, Dt, calls); t += Dt;
                Note(calls, said, at, t);
            }
            return this;
        }
        public Lander To(double height, double vs) { return Leg(Math.Abs((height - i.height) / vs), vs); }
        public Lander Stop(double seconds) { i.engineOn = false; i.throttleZero = true; return Leg(seconds, 0); }
        public string Said { get { return Join(said); } }
    }

    static Lander Calm(Action<Lander> set = null)
    {
        var l = new Lander(1800);
        if (set != null) set(l);
        return l.To(600, -40).To(200, -25).To(60, -8).To(0.01, -2.5).Leg(1, -2.5).Stop(8);
    }

    static void Landing(Action<bool, string, string> ok)
    {
        var fast = ReadWords.HeightCall(500, false, 137);
        var slow = ReadWords.HeightCall(20, false, 1.8);
        ok(ReadWords.Digits(fast.English) == "500 meters. Down 137." && fast.Spanish.Contains("metros") &&
           ReadWords.Digits(slow.English) == "20 meters. Down 1.8." &&
           ReadWords.Digits(ReadWords.HeightCall(30, true, 0.6).English) == "30 feet. Down 0.6.",
           "landing: vertical rate above 100 and tenths on final approach", fast.English + slow.English);
        var blocked = new Lander(120).To(99, -10);
        blocked.r.MissedHeight();
        var resumed = new List<ReadCall>();
        blocked.r.ResumeHeight(blocked.i, false, resumed);
        bool silent = resumed.Count == 0;
        blocked.To(91, -4);
        blocked.r.ResumeHeight(blocked.i, true, resumed);
        blocked.r.ResumeHeight(blocked.i, true, resumed);
        ok(silent && resumed.Count == 1 && resumed[0].Number == 90 && resumed[0].English == "Ninety meters. Down four.",
           "landing: after a busy channel read live height and speed once", Join(resumed.ConvertAll(c => c.English)));
        blocked.r.MissedHeight();
        blocked.i.onGround = true;
        blocked.r.ResumeHeight(blocked.i, true, resumed);
        ok(resumed.Count == 1, "landing: never retry a missed reading after touchdown", "");
        Lander l = Calm();
        ok(l.Said.StartsWith("land_open | One thousand meters. Down forty.") && l.Said.EndsWith("land_contact | land_engine_off | land_done"), "readout: a calm landing from start to end", l.Said);
        ok(l.Said.Contains("Fifty meters. Down two and a half.") && l.Said.Contains("Ten meters. Down two and a half."), "readout: height and then speed", l.Said);
        ok(!l.Said.Contains("land_fast") && !l.Said.Contains("Holding") && !l.Said.Contains("seconds"), "readout: nothing is wrong in a calm landing", l.Said);
        double least = 99;
        for (int k = 1; k < l.said.Count; k++)
            if (l.said[k].Contains("Down") && l.said[k - 1].Contains("Down")) least = Math.Min(least, l.at[k] - l.at[k - 1]);
        ok(least >= 2.4, "readout: there is time between two numbers", least.ToString());

        l = Calm(x => { x.i.forward = 2.1; });
        ok(l.Said.Contains("Fifty meters. Down two and a half. Forward two.") || l.Said.Contains("Forty meters. Down two and a half. Forward two."), "readout: sideways drift", l.Said);
        ok(!l.Said.Contains("One hundred meters. Down eight. Forward two. | Seventy-five meters. Down eight. Forward two."), "readout: not with every number", l.Said);
        l = Calm(x => { x.i.right = -9; });
        ok(l.Said.Contains("Left, fast."), "readout: fast drift to the left", l.Said);

        l = new Lander(1400).To(300, -90);
        ok(l.Said.Contains("land_fast"), "readout: too fast to stop", l.Said);
        l = new Lander(1400); l.i.maxAccel = 60; l.To(400, -90);
        ok(!l.Said.Contains("land_fast"), "readout: strong engines can still stop it", l.Said);

        l = new Lander(400).To(50, -10).Leg(30, 0);
        ok(l.Said.Contains("Holding.") && l.said.FindAll(x => x.StartsWith("Holding")).Count == 2, "readout: hovering is said now and then", l.Said);
        // by hand: up and down a bit all the time
        l = new Lander(400).To(150, -10);
        for (int n = 0; n < 15; n++) l.Leg(1, n % 2 == 0 ? 1.4 : -1.5);
        ok(l.Said.Contains("Holding."), "readout: a wobbly hover is a hover too", l.Said);
        l = new Lander(400).To(60, -10).To(5, -1);
        ok(!l.Said.Contains("Holding."), "readout: a slow descent is no hover", l.Said);

        l = new Lander(1400).To(900, -20); l.r.Reset(); l.To(700, -20);
        ok(l.said.FindAll(x => x == "land_open").Count == 1, "readout: one opening per descent, also after a time warp", l.Said);
        l = new Lander(150); l.i.again = true; l.Leg(3, -5);
        ok(l.Said.Contains("land_again") && !l.Said.Contains("land_open"), "readout: the next landing opens with again, also after a small hop", l.Said);
        l = new Lander(40); l.i.again = true; l.Leg(3, -3);
        ok(!l.Said.Contains("land_again"), "readout: a bounce is no new landing", l.Said);

        l = new Lander(900).To(300, -20).Leg(5, 20);
        ok(l.Said.EndsWith("land_abort") && !l.r.Busy, "readout: climbing away breaks it off", l.Said);
        l.Leg(10, -20);
        ok(l.said.FindAll(x => x == "land_open").Count == 2, "readout: the next try starts over", l.Said);

        l = new Lander(300); l.i.legsIn = true; l.To(100, -10);
        Lander hill = Calm(x => x.i.slope = 20);
        ok(hill.said.FindAll(x => x == "land_slope").Count == 1, "readout: a slope is called once", hill.Said);
        ok(hill.Said.EndsWith("land_slope_done") && !hill.Said.Contains("land_done") && Calm().Said.EndsWith("land_done"), "readout: landed on the slope anyway", hill.Said);
        hill = new Lander(1200).To(100, -20); hill.i.slope = 20; hill.To(30, -5); hill.i.slope = 1; hill.To(0.01, -2.5).Leg(1, -2.5).Stop(8);
        ok(hill.Said.Contains("land_slope") && hill.Said.EndsWith("land_done") && !hill.Said.Contains("slope_done"), "readout: a pilot who moved to level ground gets the normal ending", hill.Said);
        foreach (double slope in new[] { 1.0, 20.0 })
        {
            hill = new Lander(1200); hill.i.slope = slope; hill.To(100, -20).To(0.01, -2.5).Leg(1, -2.5); hill.i.lean = 85; hill.Stop(9);
            ok(hill.Said.Contains("land_contact") && !hill.Said.Contains("_done") && hill.r.Tipped, "readout: no praise for a ship that fell over, slope " + slope, hill.Said);
        }
        hill = Calm(x => x.i.lean = 88);
        ok(hill.Said.EndsWith("land_done") && !hill.r.Tipped, "readout: a ship that lands lying down did not fall", hill.Said);
        hill = Calm(x => x.i.slope = 8);
        ok(!hill.Said.Contains("land_slope") && !Calm(x => x.i.slope = double.NaN).Said.Contains("land_slope"), "readout: a gentle or unknown slope is not called", hill.Said);
        hill = new Lander(1200).To(200, -20); hill.i.slope = 20; hill.Leg(3, -5); hill.i.slope = 2; hill.Leg(6, -5); hill.i.slope = 20; hill.Leg(6, -5);
        ok(hill.said.FindAll(x => x == "land_slope").Count == 2, "readout: a new slope after level ground is called again", hill.Said);
        hill = Calm(x => { x.i.slope = 20; x.i.legsIn = true; });
        int legsAt = hill.said.IndexOf("land_legs"), hillAt = hill.said.IndexOf("land_slope");
        ok(legsAt >= 0 && hillAt >= 0 && Math.Abs(hill.at[legsAt] - hill.at[hillAt]) >= 3.5, "readout: the legs and the slope do not talk over each other", hill.Said);
        ok(l.said.FindAll(x => x == "land_legs").Count == 1, "readout: the legs are asked for once", l.Said);

        l = new Lander(100); l.i.hover = 65; l.Leg(0.5, -3);
        for (double h = 65; h > 0; h -= 0.5) { l.i.hover = h; l.Leg(0.5, l.i.height > 10 ? -1 : 0); }
        l.i.hover = 0; l.Leg(0.5, -1);
        ok(l.Said.Contains("Sixty seconds.") && l.Said.Contains("Thirty seconds.") && l.Said.Contains("land_fuel_ten") && l.Said.Contains("land_fuel_out"), "readout: the fuel runs out", l.Said);
        l.Leg(12, -5).Stop(6);
        ok(l.Said.EndsWith("land_done") && l.r.HadFuelCall, "readout: the exchange after it knows about the fuel", l.Said);

        l = Calm(x => { x.i.ready = false; });
        ok(l.Said == "", "readout: nothing under a parachute, for a plane or without fuel", l.Said);
        l = Calm(x => { x.i.feet = true; });
        ok(l.Said.Contains("One hundred feet. Down eight.") && l.Said.Contains("One thousand feet. Down eighty-two."), "readout: in feet", l.Said);
        l = new Lander(0); l.i.onGround = true; l.Leg(2, 0); l.i.onGround = false; l.i.height = 1; l.Leg(20, 60).To(0, -3);
        ok(!l.Said.StartsWith("land_open | land_abort") && l.Said.IndexOf("land_contact", StringComparison.Ordinal) >= 0, "readout: a launch is no landing", l.Said);
        l = new Lander(20); l.Leg(3, -3);
        ok(!l.Said.Contains("land_open"), "readout: a small hop gets no opening", l.Said);
        ok(LandingReader.Reads(false, false) && LandingReader.Reads(false, true) && LandingReader.Reads(true, true) && !LandingReader.Reads(true, false),
           "readout: a plane is read only without air", "");
        double accel = 20, hover = 100;
        LandingReader.Flat(4, 1.6, ref accel, ref hover);
        bool belly = accel == 4 && hover == 100;
        LandingReader.Flat(0.2, 1.6, ref accel, ref hover);
        ok(belly && double.IsInfinity(accel) && double.IsNaN(hover), "readout: a flat plane counts only its push upward", "");
        l = Calm(x => { x.i.maxAccel = accel; x.i.hover = hover; });
        ok(l.Said.Contains("Fifty meters. Down two and a half.") && !l.Said.Contains("land_fast") && !l.Said.Contains("fuel") && l.Said.EndsWith("land_done"),
           "readout: a flat plane without belly engines gets its numbers", l.Said);
        l = Calm(); l.i.onGround = false; l.i.height = 1;
        ok(!l.r.Busy, "readout: done after the landing", "");
    }

    /// <summary>A fall with the engine off that ends in a burn. lightAt: seconds before the last moment in which the pilot lights it, NaN never.</summary>
    static string LateFall(double height, double lightAt, Func<LateInput, double, LateInput> set, out bool callBefore)
    {
        var r = new LandingReader(); var l = new LateBurn(); var calls = new List<ReadCall>(); var said = new List<string>(); var at = new List<double>();
        const double g = 1.63, accel = 8;
        double h = height, vs = -20, t = 0, on = double.NaN, down = 0;
        callBefore = false;
        while (t < 2000 && down < 8)
        {
            var i = new LateInput { ready = true, height = h, vs = vs, speed = -vs, maxAccel = accel, gravity = g, throttleZero = double.IsNaN(on), engineOn = !double.IsNaN(on) && down == 0, off = 2, onGround = down > 0 };
            i = set(i, t);
            double then;
            if (double.IsNaN(on) && LateBurn.TimeLeft(i, out then) <= lightAt) on = t;
            bool burns = !double.IsNaN(on) && down == 0;
            // it holds three down when it is slow enough
            if (down == 0) { vs += (burns ? (vs < -3 ? accel - g : 0) : -g) * Dt; h += vs * Dt; }
            if (h <= 0) { h = 0; vs = 0; down += Dt; }
            r.Update(new LandingInput { ready = i.ready, onGround = down > 0, engineOn = burns, throttleZero = !burns, height = h, vs = vs, maxAccel = accel, gravity = g, hover = 300 }, Dt, calls);
            l.Update(i, Dt, calls);
            if (!burns && calls.Exists(c => c.Event == "land_late_now")) callBefore = true;
            Note(calls, said, at, t);
            t += Dt;
        }
        return Join(said);
    }

    /// <summary>Falls to the given time before the last safe moment and gives what was said.</summary>
    static List<ReadCall> CountFall(LateBurn l, ref LateInput i, double until, Action<double> each)
    {
        var all = new List<ReadCall>(); var calls = new List<ReadCall>(); double then;
        while (LateBurn.TimeLeft(i, out then) > until) { i.vs -= i.gravity * Dt; i.height += i.vs * Dt; i.speed = -i.vs; l.Update(i, Dt, calls); all.AddRange(calls); calls.Clear(); if (each != null) each(l.Left); }
        return all;
    }

    static void CountTests(Action<bool, string, string> ok)
    {
        var start = new LateInput { ready = true, throttleZero = true, height = 6000, vs = -20, speed = 20, maxAccel = 8, gravity = 1.63, off = 2 };
        var calls = new List<ReadCall>();
        LateInput i = start; var l = new LateBurn(); double at = 0;
        CountFall(l, ref i, 0.2, left => { if (l.Counting && at == 0) at = left; });
        // the voice needs a moment, then one number a second
        ok(Math.Abs(at - LateBurn.Render - LateBurn.Lead - 5 - LateBurn.Zero) < 0.2 && l.Still, "late burn: the count ends at its zero", at.ToString());
        i = start; l = new LateBurn(); CountFall(l, ref i, 4, null);
        i.engineOn = true; i.throttleZero = false; l.Update(i, Dt, calls);
        ok(l.CutCount && !l.Counting, "late burn: the engine comes early and the count stops", ""); calls.Clear();
        l.Update(i, Dt, calls); ok(!l.CutCount, "late burn: it stops once", "");
        i = start; l = new LateBurn(); CountFall(l, ref i, 1, null);
        i.engineOn = true; i.throttleZero = false; l.Update(i, Dt, calls);
        ok(!l.CutCount, "late burn: lit at the last number, so the count may end", "");
        i = start; l = new LateBurn(); CountFall(l, ref i, 5, null); l.CountFailed();
        var after = CountFall(l, ref i, 1.5, null);
        ok(after.Exists(c => c.Event == "land_late_now") || after.Exists(c => c.Count), "late burn: no voice for the count, so they still call it in time", "");
        // a plan that is seen late, after a time warp
        i = start; l = new LateBurn(); double then;
        while (LateBurn.TimeLeft(i, out then) > 7.6) { i.vs -= i.gravity * Dt; i.height += i.vs * Dt; i.speed = -i.vs; }
        var late = CountFall(l, ref i, 0.2, null);
        ok(late.Exists(c => c.English == "Three. Two. One. Now.") && !late.Exists(c => c.Event == "land_late_open"), "late burn: with little time left the count starts lower", late.Count.ToString());
        i = start; l = new LateBurn();
        while (LateBurn.TimeLeft(i, out then) > 10.2) { i.vs -= i.gravity * Dt; i.height += i.vs * Dt; i.speed = -i.vs; }
        late = CountFall(l, ref i, 0.2, null);
        ok(late.FindAll(c => c.Count).Count == 1 && late.Exists(c => c.English == "Suicide burn in. Three. Two. One. Now." && c.Lead > 2), "late burn: with a bit more time it still says what it is", late.Count.ToString());
        ok(LateBurn.Count(5, true).Spanish == "Encendido suicida en. Cinco. Cuatro. Tres. Dos. Uno. Ya." && LateBurn.Warning(21.3).Spanish == "Encendido suicida en veinte segundos.", "late burn: the Spanish words", LateBurn.Count(5, true).Spanish + LateBurn.Warning(21.3).Spanish);
    }

    static void Late(Action<bool, string, string> ok)
    {
        bool before;
        Func<LateInput, double, LateInput> plain = (i, t) => i;
        const string count = "Suicide burn in. Five. Four. Three. Two. One. Now.";
        string s = LateFall(6000, 0.05, plain, out before);
        ok(s.Contains("land_late_open") && before && s.EndsWith("land_late_done") && !s.Contains("land_fast") && !s.Contains("land_done"), "late burn: they wait for it, call it and are glad", s);
        int warn = s.IndexOf("Suicide burn in twenty seconds.", StringComparison.Ordinal), talk = s.IndexOf("land_late_open", StringComparison.Ordinal);
        int five = s.IndexOf(count, StringComparison.Ordinal), now = s.IndexOf("land_late_now", StringComparison.Ordinal);
        ok(warn >= 0 && warn < talk && talk < five && five < now, "late burn: a warning, the talk, the count and then the shout", s);
        ok(!s.Substring(five, now - five).Contains("Down ") && s.Substring(now).Contains("Down "), "late burn: no heights in the count, they go on after it", s);
        s = LateFall(6000, 0.5, plain, out before);
        ok(s.Contains(count) && !before && s.EndsWith("land_late_done"), "late burn: lit on the count, so nobody shouts", s);
        s = LateFall(6000, 3, plain, out before);
        ok(s.Contains("land_late_open") && !s.Contains("land_late_now") && s.EndsWith("land_late_done"), "late burn: lit in time, so nobody has to shout", s);
        s = LateFall(6000, 12, plain, out before);
        ok(!s.Contains(count) && !s.Contains("land_late_now") && !s.Contains("land_late_done") && s.EndsWith("land_done"), "late burn: lit early, so it was a normal landing", s);
        s = LateFall(6000, double.NaN, plain, out before);
        ok(before && s.Contains("land_fast") && !s.Contains("land_late_done") , "late burn: the engine never came", s);
        s = LateFall(6000, 1, (i, t) => { i.off = 90; return i; }, out before);
        ok(!s.Contains("late_open"), "late burn: a ship that points sideways has no plan", s);
        s = LateFall(6000, 1, (i, t) => { i.throttleZero = false; return i; }, out before);
        ok(!s.Contains("late_open"), "late burn: with the throttle open it is no plan but a dead engine", s);
        s = LateFall(6000, 1, (i, t) => { i.maxAccel = 1.8; return i; }, out before);
        ok(!s.Contains("late_"), "late burn: a weak engine can not do it", s);
        s = LateFall(6000, 1, (i, t) => { i.ready = false; return i; }, out before);
        ok(!s.Contains("late_"), "late burn: not over water, under a parachute or without fuel", s);
        s = LateFall(60, 0.1, plain, out before);
        ok(!s.Contains("late_"), "late burn: a drop from low down is too slow for it", s);
        CountTests(ok);
        CountSubtitles(ok);
        Bodies(ok);
        Hills(ok);
        // flown out in small steps: the Mun, the Mun of a larger system, the Moon and Mars, from straight down to nearly an orbit
        string bad = ""; int flown = 0;
        double[][] bodies = { new[] { 200e3, 1.63 }, new[] { 540e3, 1.63 }, new[] { 1737e3, 1.62 }, new[] { 3390e3, 3.73 } };
        foreach (double[] body in bodies)
            foreach (double tw in new[] { 2.0, 3.0, 6.0 })
                foreach (double part in new[] { 0, 0.2, 0.5, 0.9 })
                    foreach (double sinks in new[] { 40.0, 150.0 })
                    {
                        double sideways = Math.Sqrt(body[0] * body[1]) * part, accel = tw * body[1], end;
                        // the height at which it has ten seconds left
                        double lo = 10, hi = 2e6;
                        var f = new LateInput { vs = -sinks, speed = Math.Sqrt(sinks * sinks + sideways * sideways), maxAccel = accel, gravity = body[1], radius = body[0], exhaust = 3100 };
                        for (int k = 0; k < 60; k++) { f.height = (lo + hi) / 2; f.radius = body[0] + f.height; f.gravity = body[1] * body[0] * body[0] / (f.radius * f.radius); if (LateBurn.TimeLeft(f, out end) < 10) lo = f.height; else hi = f.height; }
                        double rest = FlyBurn(body[0], body[1], hi, -sinks, sideways, accel, 10), tooLate = FlyBurn(body[0], body[1], hi, -sinks, sideways, accel, 18);
                        flown++;
                        if (rest <= 0 || rest > hi * 0.2) bad += body[0] / 1000 + " km, " + tw + " g, " + sideways.ToString("0") + " m/s: " + rest.ToString("0") + " of " + hi.ToString("0") + " | ";
                        if (part == 0 && tooLate > 0) bad += "eight seconds later still works | ";
                    }
        ok(bad == "" && flown == 96, "late burn: lit at the last moment it stops just above the ground, on any size of body", bad);
        double then, need = LateBurn.Need(50, 50, 8, 1.6);
        ok(Math.Abs(need - 2500 / 12.8) < 0.01 && double.IsInfinity(LateBurn.Need(50, 50, 1.6, 1.6)) && LateBurn.TimeLeft(new LateInput { height = 100, vs = -50, speed = 50, maxAccel = 8, gravity = 1.6 }, out then) == 0, "late burn: the height it needs", need.ToString());

        // the legs never take the moment of a number
        var l = new Lander(1200); l.i.legsIn = true; l.To(20, -30);
        int legs = l.said.IndexOf("land_legs"), three = l.said.FindIndex(x => x.StartsWith("Three hundred", StringComparison.Ordinal));
        ok(legs > three && three >= 0 && l.at[legs] - l.at[three] >= LandingReader.NumberTime - 0.05, "readout: the legs come after the three hundred", l.Said);
        var r = new LandingReader(); var calls = new List<ReadCall>(); string ranks = "", steps = "";
        var li = new LandingInput { ready = true, engineOn = true, height = 320, vs = -10, maxAccel = 8, gravity = 1.6, hover = 300, legsIn = true, slope = 20 };
        for (; li.height > 60; li.height += li.vs * Dt) { r.Update(li, Dt, calls); foreach (ReadCall c in calls) { if (c.Event == "land_legs" || c.Event == "land_slope") ranks += c.Rank + " "; if (c.Number > 0) steps += ProbeRules.NumberSubtitle(c.Number) + (c.Room > 0 && c.Room < 60 ? " " : "! "); } calls.Clear(); }
        ok(ranks == "After After ", "readout: the legs and the slope wait for the air", ranks);
        ok(steps.StartsWith("[beeps 300] [beeps 200] ", StringComparison.Ordinal) && !steps.Contains("!"), "readout: the probe shows the step it passes", steps);
    }

    static void Flight(Action<bool, string, string> ok)
    {
        var w = new WarpTalk(); int lines = 0; double first = -1;
        for (int n = 0; n < 20; n++) { for (double t = 0; t < 4; t += 0.1) { w.Update(true, 0.1); if (w.Due) lines++; } w.Update(false, 1); }
        ok(lines == 0, "warp: short warps get no line about it", lines.ToString());
        for (double t = 0; t < 300; t += 0.1) { w.Update(true, 0.1); if (w.Due) { if (first < 0) first = t; lines++; w.Said(); } }
        ok(first >= 24 && first < 27 && lines == 4, "warp: the first line after a while, and then now and then", first + " " + lines);
        w.Update(false, 1); for (double t = 0; t < 30; t += 0.1) { w.Update(true, 0.1); if (w.Due && t < 25) lines++; }
        ok(lines == 4, "warp: the wait between two lines goes on in the next warp", lines.ToString());

        // it falls over
        Func<double, double, TipInput> stand = (deg, h) => new TipInput { onGround = h <= 0, counts = true, height = h, y = Math.Cos(deg * Math.PI / 180), x = Math.Sin(deg * Math.PI / 180) };
        Func<TipWatch, TipInput, double, int> hold = (tw, i, time) => { int n = 0; for (double t = 0; t < time; t += 0.1) if (tw.Update(i, 0.1)) { n++; tw.Spoke(); } return n; };
        var tip = new TipWatch();
        int said = hold(tip, stand(80, 0), 30);
        ok(said == 0, "tipped: a ship on the pad that never flew is not watched", "");
        hold(tip, stand(0, 500), 5); said = hold(tip, stand(5, 0), 60);
        ok(said == 0 && !tip.Tipped, "tipped: it stands", "");
        said = hold(tip, stand(85, 0), 10); int more = hold(tip, stand(85, 0), 300);
        ok(said == 1 && more == 2 && tip.Tipped, "tipped: one call a minute after the landing, and two more with air between", said + " " + more);
        hold(tip, stand(3, 0), 5); bool up = !tip.Tipped; said = hold(tip, stand(85, 0), 10);
        ok(up && said == 1, "tipped: put back up and over again", said.ToString());
        tip.Reset(); hold(tip, stand(0, 500), 5); hold(tip, stand(5, 0), 400); said = hold(tip, stand(85, 0), 60);
        ok(said == 0, "tipped: long after the landing it is something else", said.ToString());
        tip.Reset(); hold(tip, stand(0, 500), 5); hold(tip, stand(85, 0), 20);
        ok(!tip.Tipped, "tipped: a ship that lands lying down did not fall", "");
        tip.Reset(); hold(tip, stand(0, 500), 5); var capsule = stand(0, 0); capsule.counts = false; hold(tip, capsule, 5); said = hold(tip, stand(85, 0), 60);
        ok(said == 0, "tipped: a capsule under a parachute may lie down", "");

        // no fuel
        Func<FuelWatch, FuelInput, double, double> dry = (f, i, time) =>
        {
            double at = -1;
            for (double t = 0; t < time; t += 0.1) if (f.Update(i, 0.1)) { if (at < 0) at = t; f.Spoke(FuelWatch.TimeLeft(i), 0.5); }
            return at;
        };
        var moon = new FuelInput { ready = true, engines = true, height = 60000, vs = -100, gravity = 1.6 };
        var fuel = new FuelWatch(); double far = dry(fuel, moon, 5);
        double fearFar = fuel.Fear; int follow = fuel.Follow; dry(fuel, moon, 60); int slow = fuel.Follow;
        ok(far >= 0.8 && far < 1.5 && follow == 0 && slow >= 2 && slow <= 4, "fuel out: one call at once and talk now and then", far + " " + slow);
        var near = moon; near.height = 800; near.vs = -100; dry(fuel, near, 1);
        ok(fearFar >= 0.6 && fearFar < 0.75 && fuel.Fear > 0.98, "fuel out: more fear close to the ground", fearFar + " " + fuel.Fear);
        var air = moon; air.airHeight = 500; fuel.Reset(); dry(fuel, air, 2);
        ok(fuel.Fear > 0.95, "fuel out: and close to the atmosphere", fuel.Fear.ToString());
        string quiet = "";
        for (int n = 0; n < 4; n++)
        {
            var f = new FuelWatch(); var i = moon;
            if (n == 0) i.usable = true; else if (n == 1) { i.height = 40; i.vs = -2; } else if (n == 2) i.safe = true; else i.ready = false;
            if (dry(f, i, 60) >= 0 || f.Active) quiet += n + " ";
        }
        ok(quiet == "", "fuel out: not with fuel in another stage, on a small drop, in an orbit or coming home on a parachute", quiet);
        // no engine aboard at all
        var bare = moon; bare.engines = false; fuel = new FuelWatch(); double start = dry(fuel, bare, 60);
        ok(start >= 1.8 && start < 2.5 && fuel.Active && fuel.Follow >= 2, "no engine: they panic on the way down too", start.ToString());
        bare.vs = 80; fuel = new FuelWatch(); ok(dry(fuel, bare, 30) < 0, "no engine: not while it still climbs", "");
        bare.vs = -100; bare.safe = true; fuel = new FuelWatch(); ok(dry(fuel, bare, 30) < 0, "no engine: not under a parachute where there is air, or in an orbit", "");
        fuel = new FuelWatch(); dry(fuel, moon, 3); var gone = moon; gone.engines = false; dry(fuel, gone, 3);
        ok(fuel.Active, "fuel out: throwing the dry stage away does not help", "");
        gone.safe = true; fuel.Update(gone, 0.1);
        ok(!fuel.Active && fuel.Fear == 0, "fuel out: over when it is safe", "");
        fuel = new FuelWatch(); fuel.Update(moon, 0.5); fuel.Known(); double next = dry(fuel, moon, 40);
        ok(!fuel.First && next > 8, "fuel out: the landing readout said it already", next.ToString());

        var st = new StressModel(new Tuning()); st.warmupLeft = 0;
        var sample = new FlightSample { valid = true, vs = -100, h = 60000, gravity = 1.6, fuelFrac = 1, g = 0, heatRatio = 0 };
        st.fuelFear = 0.65f; for (int n = 0; n < 1000; n++) st.Tick(ref sample, 0.02f);
        float scared = st.stress; st.fuelFear = 1f; for (int n = 0; n < 1000; n++) st.Tick(ref sample, 0.02f);
        ok(scared >= 0.6f && scared < 0.8f && st.stress > 0.95f, "fuel out: the crew panics", scared + " " + st.stress);

        // the next engine
        Func<EngineWatch, EngineInput, double, int> wait = (e, i, time) => { int n = 0; for (double t = 0; t < time; t += 0.1) if (e.Update(i, 0.1)) { n++; e.Spoke(); } return n; };
        var ei = new EngineInput { ready = true, stage = 3, parts = 30, running = true, canLight = true, wanted = true };
        var ew = new EngineWatch(); wait(ew, ei, 5); ei.stage = 2; ei.parts = 20; ei.running = false;
        int early = wait(ew, ei, 4), soon = wait(ew, ei, 2), all = wait(ew, ei, 300);
        ok(early == 0 && soon == 1 && all == 2 && !ew.Waiting, "next engine: asked for after a few seconds, three times at most", early + " " + soon + " " + all);
        ei.running = true; wait(ew, ei, 2); ok(!ew.Waiting, "next engine: lit", "");
        ew = new EngineWatch(); ei.stage = 3; ei.parts = 30; wait(ew, ei, 5); ei.stage = 2; ei.parts = 20; ei.running = false; ei.wanted = false;
        ok(wait(ew, ei, 200) == 0, "next engine: a planned coast is left alone", "");
        ew = new EngineWatch(); ei.parts = 30; ei.running = true; ei.wanted = true; wait(ew, ei, 5); ei.running = false;
        ok(wait(ew, ei, 60) == 0, "next engine: an engine the pilot turns off is no separation", "");

        // a plane
        var cruise = new SteadyInput { plane = true, thrust = true, height = 3000, vs = 1, speed = 200, bank = 2, load = 1, fuel = 0.8 };
        Func<SteadyPlane, SteadyInput, double, bool> fly = (p, i, time) => { bool x = p.Steady; for (double t = 0; t < time; t += 0.1) x = p.Update(i, 0.1); return x; };
        var plane = new SteadyPlane();
        ok(!fly(plane, cruise, 5) && fly(plane, cruise, 7), "steady plane: after ten seconds of level flight", "");
        var bump = cruise; bump.vs = -15; bump.load = 1.8; bool kept = fly(plane, bump, 2) && fly(plane, cruise, 3) && fly(plane, bump, 2);
        ok(kept, "steady plane: a bump does not end it", "");
        ok(!fly(plane, bump, 6) && !fly(plane, cruise, 4) && fly(plane, cruise, 8), "steady plane: a longer one does, and it comes back after a while", "");
        string hard = "";
        for (int n = 0; n < 8; n++)
        {
            var p = new SteadyPlane(); fly(p, cruise, 15); var i = cruise;
            if (n == 0) i.warning = true; else if (n == 1) i.approach = true; else if (n == 2) i.engineOut = true; else if (n == 3) i.vs = -60; else if (n == 4) i.fuel = 0.05; else if (n == 5) i.height = 80; else if (n == 6) i.onGround = true; else i.plane = false;
            if (p.Update(i, 0.1)) hard += n + " ";
        }
        ok(hard == "", "steady plane: a warning, the approach, an engine, a dive, low fuel or low height end it at once", hard);
        var climb = cruise; climb.vs = 40; var turn = cruise; turn.bank = 50; var glide = cruise; glide.thrust = false;
        ok(!fly(new SteadyPlane(), climb, 60) && !fly(new SteadyPlane(), turn, 60) && !fly(new SteadyPlane(), glide, 60), "steady plane: not in the climb, a steep turn or a glide", "");

        // low flight
        Func<double, double, double, double, string> lowFly = (height, vs, time, rate) =>
        {
            var lw = new LowWatch(); int up2 = 0, dn = 0; double least = 99, last = -99;
            for (double t = 0; t < time; t += 0.1)
            {
                LowCall c = lw.Update(true, height, vs, 0.1);
                if (c == LowCall.None) continue;
                if (c == LowCall.Climb) up2++; else dn++;
                least = Math.Min(least, t - last); last = t;
                lw.Spoke(rate, 0);
            }
            return (up2 > 0 ? "climb" : dn > 0 ? "fall" : "none") + (lw.Low ? " low" : "") + (least < 13.9 ? " fast" : "") + (up2 + dn > 6 ? " many" : "");
        };
        string lows = lowFly(3000, 100, 100, 1) + "," + lowFly(3000, -100, 100, 4) + "," + lowFly(3000, 1, 100, 1) + "," + lowFly(12000, 100, 100, 1);
        ok(lows == "climb low,fall low,none low,none", "low flight: talk about the climb or the fall and no small talk", lows);
        var lowest = new LowWatch(); lowest.Update(true, 9900, 50, 0.1); lowest.Update(true, 10200, 50, 0.1); bool still = lowest.Low; lowest.Update(false, 5000, 0, 0.1);
        ok(still && !lowest.Low, "low flight: no flicker at the edge, and an orbit, a steady plane or the ground end it", "");
    }

    static void Docking(Action<bool, string, string> ok)
    {
        Func<double[][], double, double, string> fly = (legs, right, angle) =>
        {
            var r = new DockReader(); var calls = new List<ReadCall>(); var said = new List<string>(); var at = new List<double>();
            var i = new DockInput { ready = true, dist = 230, right = right, angle = angle };
            double t = 0;
            foreach (double[] leg in legs)
                while (leg[1] > 0 ? i.dist > leg[0] : i.dist < leg[0])
                {
                    i.closing = leg[1]; i.dist -= leg[1] * Dt; t += Dt;
                    r.Update(i, Dt, calls); Note(calls, said, at, t);
                }
            return Join(said);
        };
        string s = fly(new[] { new[] { 100.0, 3 }, new[] { 20.0, 1 }, new[] { 0.5, 0.2 } }, 0, 2);
        ok(s.StartsWith("dock_open | ") && s.Contains("Fifty. Closing at one.") && s.Contains("Ten. Closing at point two.") && s.EndsWith("One. Closing at point two."), "readout: a calm docking", s);
        ok(!s.Contains("dock_fast") && !s.Contains("dock_crooked") && !s.Contains("dock_left"), "readout: nothing is wrong in a calm docking", s);
        var park = new DockReader(); var heard = new List<ReadCall>();
        var near = new DockInput { ready = true, dist = 30, right = 8, angle = 30, closing = 1 };
        park.Update(near, Dt, heard);
        near.closing = 0;
        for (double w = 0; w < 30; w += Dt) park.Update(near, Dt, heard);
        bool held = park.Hold;
        for (double w = 0; w < 30; w += Dt) park.Update(near, Dt, heard);
        heard.Clear();
        for (double w = 0; w < 300; w += Dt) park.Update(near, Dt, heard);
        ok(held && park.Active && !park.Hold && heard.Count == 0, "readout: parked next to a station nobody waits or gives directions", heard.Count.ToString());
        near.right = 6;
        park.Update(near, Dt, heard);
        ok(park.Hold, "readout: a parked ship that moves again is docking again", null);
        s = fly(new[] { new[] { 5.0, 6.0 } }, 0, 2);
        ok(s.Contains("dock_fast"), "readout: docking too fast", s);
        s = fly(new[] { new[] { 5.0, 0.8 } }, 6, 20);
        ok(s.Contains("dock_right") && !s.Contains("dock_left") && s.Contains("dock_crooked"), "readout: off to the side and crooked", s);
        s = fly(new[] { new[] { 40.0, 2.0 }, new[] { 120.0, -2.0 } }, 0, 2);
        ok(s.Contains("dock_away") && s.EndsWith("dock_abort"), "readout: the docking is broken off", s);

        string[] sides = { DockReader.SideCall(3, 1, 0, 0.4), DockReader.SideCall(-3, 1, 0, 0.4), DockReader.SideCall(1, 3, 0, 0.4), DockReader.SideCall(1, -3, 0, 0.4),
                           DockReader.SideCall(1, 0, 3, 0.4), DockReader.SideCall(1, 0, -3, 0.4), DockReader.SideCall(0.1, 0.2, 0.3, 0.4) ?? "none" };
        ok(string.Join(" ", sides) == "dock_right dock_left dock_up dock_down dock_forward dock_back none", "readout: every side of the port has its own word", string.Join(" ", sides));
        string es, en; ReadWords.Slow(2.1, out es, out en); string two = en; ReadWords.Slow(1.5, out es, out en); string half = en; ReadWords.Slow(0.5, out es, out en);
        ok(two == "two" && half == "one and a half" && en == "point five", "readout: docking speeds", two + " " + half + " " + en);

        Func<DockReader, double, double, double, bool, bool, string> leg2 = (r, from, speed, time, going, ready) =>
        {
            var calls = new List<ReadCall>(); var said = new List<string>(); var at = new List<double>();
            var i = new DockInput { dist = from, closing = speed, going = going, ready = ready, angle = 2 };
            for (double t = 0; t < time; t += Dt) { i.dist -= speed * Dt; r.Update(i, Dt, calls); Note(calls, said, at, t); }
            return Join(said);
        };
        var d = new DockReader(); s = leg2(d, 8, 0.2, 20, true, true);
        ok(d.Active && !s.Contains("dock_open") && s.StartsWith("Five. Closing at point two."), "readout: the docking goes on after a switch to the other ship", s);
        d = new DockReader(); s = leg2(d, 2, -0.3, 20, false, true);
        ok(!d.Active && s == "", "readout: a ship that just undocked is no docking", s);
        d = new DockReader(); leg2(d, 8, 0.2, 4, false, true); bool began = d.Active;
        leg2(d, 7, 0.2, 2, false, false); bool kept = d.Active; leg2(d, 7, 0.2, 2, false, false);
        ok(began && kept && !d.Active, "readout: ports that turn away for a moment do not end the docking", began + " " + kept + " " + d.Active);
    }

    /// <summary>Falls for the given time and then burns against the flight. Gives the height left at the stop, -1 for a crash.</summary>
    static double FlyBurn(double radius, double g0, double height, double vs, double vx, double accel, double fall)
    {
        const double step = 0.01;
        double r = radius + height, t = 0, mass = 1;
        while (t < 5000)
        {
            double v = Math.Sqrt(vs * vs + vx * vx), push = t < fall ? 0 : accel / mass, g = g0 * radius * radius / (r * r);
            if (r <= radius) return -1;
            if (t >= fall && (v < 1 || vs >= 0)) return r - radius;
            double up = -g + vx * vx / r - push * vs / v, along = -vs * vx / r - push * vx / v;
            vs += up * step; vx += along * step; r += vs * step; t += step;
            if (push > 0) mass -= accel / 3100 * step;
        }
        return -1;
    }

    /// <summary>The countdowns on any body: stock, larger planet packs and the real solar system. Each ship falls with the real
    /// code listening, lights the engine when the count says "now" and has to stop just above the ground.</summary>
    static void Bodies(Action<bool, string, string> ok)
    {
        // radius in km and gravity at the surface
        var bodies = new Dictionary<string, double[]>
        {
            { "Gilly", new[] { 13, 0.049 } }, { "Pol", new[] { 44, 0.373 } }, { "Minmus", new[] { 60, 0.491 } }, { "Bop", new[] { 65, 0.589 } }, { "Ike", new[] { 130, 1.1 } },
            { "Dres", new[] { 138, 1.13 } }, { "Mun", new[] { 200, 1.63 } }, { "Eeloo", new[] { 210, 1.69 } }, { "Moho", new[] { 250, 2.7 } }, { "Vall", new[] { 300, 2.31 } },
            { "Duna", new[] { 320, 2.94 } }, { "Laythe", new[] { 500, 7.85 } }, { "Tylo", new[] { 600, 7.85 } }, { "Kerbin", new[] { 600, 9.81 } }, { "Eve", new[] { 700, 16.7 } },
            { "a Mun 2.7 times as large", new[] { 540, 1.63 } }, { "a Kerbin 2.7 times as large", new[] { 1620, 9.81 } },
            { "Phobos", new[] { 11, 0.0057 } }, { "Enceladus", new[] { 252, 0.113 } }, { "Ceres", new[] { 473, 0.28 } }, { "the Moon", new[] { 1737, 1.62 } }, { "Io", new[] { 1822, 1.8 } },
            { "Mercury", new[] { 2440, 3.7 } }, { "Titan", new[] { 2575, 1.35 } }, { "Mars", new[] { 3390, 3.73 } }, { "Earth", new[] { 6371, 9.81 } },
        };
        string silent = "", crashed = "", high = "";
        int flown = 0;
        foreach (var b in bodies)
            foreach (double accel in new[] { b.Value[1] * 1.6, Math.Max(15, b.Value[1] * 3) })   // a weak engine and a strong one
                foreach (double part in new[] { 0, 0.5, 0.9 })                                    // straight down to nearly an orbit
                {
                    const double step = 0.1;
                    double radius = b.Value[0] * 1000, g0 = b.Value[1], circle = Math.Sqrt(radius * g0), vs = -Math.Max(30, circle * 0.15), vx = circle * part, end;
                    Func<double, LateInput> at = x => new LateInput { ready = true, throttleZero = true, off = 2, height = x, vs = vs, speed = Math.Sqrt(vs * vs + vx * vx), maxAccel = accel,
                        gravity = g0 * radius * radius / ((radius + x) * (radius + x)), radius = radius + x, exhaust = 3100 };
                    double lo = 0, hi = 2e7;
                    for (int k = 0; k < 60; k++) { double x = (lo + hi) / 2; if (LateBurn.TimeLeft(at(x), out end) < 30) lo = x; else hi = x; }
                    double h = hi, start = hi;
                    var l = new LateBurn(); var calls = new List<ReadCall>(); bool counted = false;
                    for (int k = 0; k < 600 && h > 0; k++)
                    {
                        LateInput i = at(h);
                        l.Update(i, step, calls);
                        counted |= calls.Exists(c => c.Count);
                        calls.Clear();
                        if (l.Left <= LateBurn.Zero) break;
                        double r = radius + h;
                        vs += (-i.gravity + vx * vx / r) * step; vx += -vs * vx / r * step; h += vs * step;
                    }
                    flown++;
                    string what = b.Key + " (" + accel.ToString("0.0") + " m/s2, " + part + " of an orbit)";
                    if (!counted) silent += what + " ";
                    double rest = h > 0 ? FlyBurn(radius, g0, h, vs, vx, accel, 0) : -1;
                    if (rest <= 0) crashed += what + " ";
                    else if (rest > start * 0.25) high += what + " " + rest.ToString("0") + " of " + start.ToString("0") + " m ";
                }
        ok(silent == "" && flown == bodies.Count * 6, "any body: there is a count to the suicide burn", silent);
        ok(crashed == "", "any body: lit on \"now\" the ship stops above the ground", crashed);
        ok(high == "", "any body: and not far above it", high);

        // a maneuver: a small push around a tiny moon to an escape from a giant, with a short and a very long burn
        string wrong = "";
        foreach (double[] o in new[] { new[] { 8, 6, 1, 5, 1.0 }, new[] { 100, 90, 70, 260, 52.0 }, new[] { 400, 300, 140, 3200, 600.0 }, new[] { 90000, 4000, 2000, 2500, 1500.0 } })
        {
            var m = new Burner();
            m.i.apKm = o[0]; m.i.peKm = o[1]; m.i.safeKm = o[2]; m.i.left = o[3]; m.i.burnTime = o[4];
            string s = m.Coast(80).Said;
            if (!s.Contains("Ten seconds.") || !s.Contains("Five. Four. Three. Two. One.")) wrong += o[0] + " km: " + s + " | ";
        }
        ok(wrong == "", "any body: the count to a maneuver does not depend on the orbit", wrong);

        // no body gets its own treatment
        string named = "";
        foreach (string file in new[] { "Flight/LateBurn", "Flight/ReadoutRules", "Director/ChatterDirector.Readout" })
            foreach (string row in File.ReadAllLines("src/" + file + ".cs"))
            {
                string code = row.Split(new[] { "//" }, StringSplitOptions.None)[0];
                if (System.Text.RegularExpressions.Regex.IsMatch(code, @"\b(Kerbin|Mun|Minmus|Moho|Eve|Gilly|Duna|Ike|Dres|Jool|Laythe|Vall|Tylo|Bop|Pol|Eeloo|Sun|Earth|Moon|Mars)\b")) named += file + ": " + code.Trim() + " ";
            }
        ok(named == "", "any body: the callouts have no body by name", named);
    }

    /// <summary>Falls over hilly ground with the count listening. It lights at "now" and gives the height above the ground where it
    /// stops, -1 for a crash, NaN without a "now". sees: the ship knows the ground ahead, read in the same spots as in the game.</summary>
    static double HillFall(double radius, double g0, double alt, double vs, double vx, double accel, Func<double, double> hill, bool sees, double x = 0)
    {
        double step = 0.1;
        double r = radius + alt, t = 0, mass = 1, read = -1;
        var l = new LateBurn(); var calls = new List<ReadCall>();
        GroundPath path = null;
        bool burns = false;
        for (; t < 3000; t += step)
        {
            double h = r - radius - hill(x), v = Math.Sqrt(vs * vs + vx * vx), g = g0 * radius * radius / (r * r);
            if (h <= 0) return -1;
            if (burns && (v < 1 || vs >= 0)) return h;
            if (!burns)
            {
                var i = new LateInput { ready = true, throttleZero = true, off = 2, height = h, vs = vs, speed = v, maxAccel = accel, gravity = g, radius = r, exhaust = 3100, alt = r - radius, path = path };
                if (sees && t - read > 0.4)
                {
                    read = t;
                    double[] at = GroundPath.Spots(LateBurn.Reach(i));
                    double here = x;
                    i.path = path = new GroundPath(at, Array.ConvertAll(at, d => hill(here + d)));
                }
                l.Update(i, step, calls);
                calls.Clear();
                burns = l.Open && l.Left <= LateBurn.Zero;
                step = burns ? 0.02 : l.Left > 8 ? 0.25 : 0.1;
            }
            double push = burns ? accel / mass : 0;
            double up = -g + vx * vx / r - push * vs / v, along = -vs * vx / r - push * vx / v;
            vs += up * step; vx += along * step; r += vs * step; x += vx * step * radius / r;
            if (push > 0) mass -= accel / 3100 * step;
            if (path != null) path.Moved += vx * step * radius / r;
        }
        return double.NaN;
    }

    static void Hills(Action<bool, string, string> ok)
    {
        var p = new GroundPath(new[] { 0.0, 100, 300 }, new[] { 10.0, 20, 60 });
        ok(p.Height(-5) == 10 && p.Height(50) == 15 && p.Height(200) == 40 && p.Height(900) == 60, "hills: the ground between the spots", "");
        p.Moved = 100;
        ok(p.Height(0) == 20 && p.Height(100) == 40, "hills: the ground moves along with the ship", "");

        Func<double, double, double, double, double> bump = (x, at, wide, high) => high * Math.Exp(-(x - at) * (x - at) / (2 * wide * wide));
        string crashed = "", silent = "", high2 = "";
        int blind = 0, flown = 0, late = 0;
        foreach (var b in new[] { new[] { 60e3, 0.491, 150 }, new[] { 200e3, 1.63, 450 }, new[] { 600e3, 7.85, 1500 }, new[] { 1737e3, 1.62, 1200 }, new[] { 3390e3, 3.73, 2000 } })
            foreach (double twr in new[] { 2.0, 5.0 })
                foreach (double part in new[] { 0.4, 1 })
                    foreach (double place in new[] { 0.5, 0.8, 1, 1.15 })
                        foreach (int kind in new[] { 0, 1, 2 })
                        {
                            double vx = b[2] * part, vs = -vx * 0.35, accel = b[1] * twr, lo = 0, hi = 1e6, end;
                            Func<double, LateInput> at = y => new LateInput { height = y, alt = y, vs = vs, speed = Math.Sqrt(vs * vs + vx * vx), maxAccel = accel, radius = b[0] + y, gravity = b[1] * b[0] * b[0] / ((b[0] + y) * (b[0] + y)), exhaust = 3100 };
                            for (int k = 0; k < 50; k++) { double y = (lo + hi) / 2; if (LateBurn.TimeLeft(at(y), out end) < 35) lo = y; else hi = y; }
                            double stop = LateBurn.Reach(at(hi)), tall = hi * 0.3;
                            // a mountain, a plateau that starts with a slope, and a valley behind a low ridge
                            Func<double, double> hill = x => kind == 0 ? bump(x, stop * place, stop * 0.08, tall)
                                : kind == 1 ? tall / (1 + Math.Exp(-(x - stop * place) / (stop * 0.03)))
                                : bump(x, stop * place * 0.8, stop * 0.05, tall * 0.4) - tall / (1 + Math.Exp(-(x - stop * place) / (stop * 0.05)));
                            string what = (b[0] / 1000) + " km, " + twr + " g, " + vx + " m/s, ground " + kind + " at " + place + " ";
                            // back along the fall, until a burn still has 30 s. A high hill asks for an earlier one
                            double fr = b[0] + hi, fs = vs, fx = vx, x0 = 0;
                            Func<double> room = () =>
                            {
                                var i = new LateInput { height = fr - b[0] - hill(x0), alt = fr - b[0], vs = fs, speed = Math.Sqrt(fs * fs + fx * fx), maxAccel = accel, radius = fr, gravity = b[1] * b[0] * b[0] / (fr * fr), exhaust = 3100 };
                                var spots = new double[200]; var tops = new double[200];
                                for (int k = 0; k < 200; k++) { spots[k] = stop * 2 * k / 199; tops[k] = hill(x0 + spots[k]); }
                                i.path = new GroundPath(spots, tops);
                                return LateBurn.TimeLeft(i, out end);
                            };
                            for (int k = 0; k < 3000 && fs < -20 && (k % 50 != 0 || room() < 30); k++)
                            {
                                x0 -= fx * 0.1 * b[0] / fr; fr -= fs * 0.1;
                                double ds = -b[1] * b[0] * b[0] / (fr * fr) + fx * fx / fr, dx = -fs * fx / fr;
                                fs -= ds * 0.1; fx -= dx * 0.1;
                            }
                            if (room() < 20) { late++; continue; }
                            double rest = HillFall(b[0], b[1], fr - b[0], fs, fx, accel, hill, true, x0);
                            flown++;
                            if (double.IsNaN(rest)) silent += what;
                            else if (rest < 0) crashed += what;
                            else if (rest > hi * 0.5) high2 += what + rest.ToString("0") + " of " + hi.ToString("0") + " | ";
                            if (HillFall(b[0], b[1], fr - b[0], fs, fx, accel, hill, false, x0) < 0) blind++;
                        }
        ok(silent == "" && flown >= 230, "hills: there is always a \"now\"", silent + flown + " flown, " + late + " had no safe start");
        ok(crashed == "", "hills: lit on \"now\" the ship never hits a hill", crashed);
        ok(high2 == "", "hills: and does not stop much too high", high2);
        ok(blind > 20, "hills: without the ground ahead it would hit them", blind + " of " + flown);
    }

    sealed class Burner
    {
        public readonly BurnReader r = new BurnReader(); readonly List<ReadCall> calls = new List<ReadCall>();
        public readonly List<string> said = new List<string>(); readonly List<double> at = new List<double>();
        public BurnInput i = new BurnInput { ready = true, hasNode = true, left = 260, burnTime = 52, ignitionIn = 80, apKm = 100, peKm = 90, safeKm = 70, toAp = 900 };
        public Burner Coast(double s) { i.thrusting = false; i.accel = 0; for (double t = 0; t < s; t += Dt) Step(); return this; }
        public Burner Burn(double s) { i.thrusting = true; i.accel = 5; for (double t = 0; t < s; t += Dt) { togo = over ? togo - 5 * Dt : i.left - 5 * Dt; over = togo < 0; i.left = Math.Abs(togo); Step(); } return this; }
        double togo; bool over;
        public ReadCall cutoff, earlyCut;
        void Step()
        {
            if (i.hasNode) i.ignitionIn -= Dt;
            i.nodeIn = i.ignitionIn + i.burnTime / 2;
            r.Update(i, Dt, calls);
            foreach (ReadCall call in calls)
            {
                if (call.Cutoff) cutoff = call;
                if (call.EarlyCut > 0) earlyCut = call;
            }
            Note(calls, said, at, 0);
        }
        public string Said { get { return Join(said); } }
    }

    static void Burns(Action<bool, string, string> ok)
    {
        ok(LandingReader.Slope(100, 100, 50, 50, 15) == 0 && Math.Abs(LandingReader.Slope(15, -15, 0, 0, 15) - 45) < 1e-9 && Math.Abs(LandingReader.Slope(0, 0, -15, 15, 15) - 45) < 1e-9,
           "readout: the slope of the ground", "");
        var at = new Dictionary<string, double>();
        bool unknown = DialogueTable.Holds("slope<=5", at); at["slope"] = 12; bool hill = DialogueTable.Holds("slope<=5", at); at["slope"] = 3;
        ok(!unknown && !hill && DialogueTable.Holds("slope<=5", at), "readout: flat ground is only called when it is known to be flat", "");
        var b = new Burner().Coast(80).Burn(52).Coast(8);
        ok(b.Said == "burn_open | Thirty seconds to the burn. Node in fifty-five seconds. | Ten seconds. | Five. Four. Three. Two. One. | burn_ignition | Node in ten seconds. | At the node. Halfway. | One hundred to go. | Fifty to go. | Three. Two. One. Cut. | burn_done", "readout: a burn from start to end", b.Said);
        ok(!b.r.Busy && !b.r.Hold, "readout: free again after the burn", "");
        b.i.ignitionIn = 70; b.i.left = 100; b.said.Clear(); b.Coast(72);
        ok(b.Said.StartsWith("burn_open | Thirty seconds to the burn."), "readout: the next node starts over", b.Said);
        b = new Burner().Coast(80).Burn(52).Coast(8); b.i.hasNode = false; b.Coast(5); b.i.hasNode = true; b.i.ignitionIn = 50; b.i.left = 60; b.said.Clear(); b.Coast(45);
        ok(b.Said.StartsWith("Fifty seconds to the burn."), "readout: a new node after the old one was removed", b.Said);

        // a time warp: nothing is read in it, and the clock jumps
        b = new Burner().Coast(25); b.i.ignitionIn = 11; b.said.Clear(); b.Coast(11).Burn(52).Coast(8);
        ok(b.Said.StartsWith("Ten seconds. | Five. Four. Three. Two. One. | burn_ignition") && b.Said.Contains("Cut.") && !b.Said.Contains("burn_open"), "readout: a burn right after a time warp", b.Said);
        b = new Burner(); b.i.ignitionIn = 8; b.Coast(8).Burn(52);
        ok(b.Said.StartsWith("Five. Four. Three. Two. One. | burn_ignition"), "readout: out of the warp at the last moment", b.Said);
        b = new Burner().Coast(25); b.i.ignitionIn = 42; b.said.Clear(); b.Coast(2);
        ok(b.Said == "Forty seconds to the burn. Node in one minute ten.", "readout: after a time warp it says how much is left", b.Said);
        b = new Burner(); b.i.ignitionIn = -10; b.Burn(40);
        ok(!b.Said.Contains("burn_ignition") && !b.Said.Contains("burn_late") && b.Said.Contains("to go."), "readout: a burn that runs already", b.Said);
        b = new Burner(); b.i.ignitionIn = 310; b.Coast(230);
        ok(b.Said == "Five minutes to the burn. Node in five minutes twenty-five. | Two minutes to the burn. Node in two minutes twenty-five.", "readout: long before the burn", b.Said);
        b = new Burner(); b.i.burnTime = 4; b.i.ignitionIn = 35; b.i.left = 20; b.Coast(35); string tiny = b.Said; b.Burn(5);
        ok(tiny.StartsWith("Thirty-five seconds to the burn. | Ten seconds.") && !b.Said.Contains("ode"), "readout: no node in a short burn", b.Said);
        string t1, t2; ReadWords.Time(70, out t1, out t2);
        ok(t1 == "un minuto y diez" && t2 == "one minute ten" && ReadWords.Digits("Two minutes to the burn. Node in two minutes ten.") == "2 minutes to the burn. Node in 2 minutes 10.", "readout: minutes and seconds", t1 + " " + t2);
        b = new Burner().Coast(88).Burn(5);
        ok(b.Said.Contains("burn_late") && b.Said.EndsWith("burn_ignition"), "readout: lit too late", b.Said);
        b = new Burner(); b.i.pointing = 60; b.Coast(70);
        ok(b.Said.Contains("burn_point"), "readout: not pointed right", b.Said);
        b = new Burner().Coast(80).Burn(56);
        ok(b.Said.Contains("burn_over"), "readout: burned too long", b.Said);
        b.Coast(8);
        ok(!b.Said.Contains("burn_done"), "readout: no praise after burning too long", b.Said);
        b = new Burner(); b.i.left = 20; b.i.burnTime = 4; b.Coast(80).Burn(3.9).Coast(8);
        ok(b.Said.EndsWith("burn_done"), "readout: a short burn gets its word too", b.Said);
        b = new Burner().Coast(80).Burn(51.8).Coast(0.5); b.i.hasNode = false; b.Coast(8);
        ok(b.Said.Contains("burn_done") && b.Said.IndexOf("burn_done") == b.Said.LastIndexOf("burn_done"), "readout: the node is thrown away right after the cut", b.Said);
        b = new Burner().Coast(80).Burn(51).Coast(3).Burn(0.8).Coast(8);
        ok(b.Said.IndexOf("burn_done") > 0 && b.Said.IndexOf("burn_done") == b.Said.LastIndexOf("burn_done"), "readout: a last correction is not praised twice", b.Said);
        b = new Burner().Coast(80).Burn(50);
        bool counting = b.cutoff != null && !b.cutoff.Cancelled;
        b.Coast(Dt);
        ok(counting && b.cutoff.Cancelled && b.earlyCut == null, "burn: the first frame without thrust cancels the active count", b.Said);
        b.Coast(8);
        ok(b.earlyCut != null && b.earlyCut.EarlyCut == 10 && b.Said.EndsWith("Early cutoff. Ten to go.") &&
           b.Said.IndexOf("Early cutoff.") == b.Said.LastIndexOf("Early cutoff.") && !b.Said.Contains("burn_done"),
           "burn: two seconds short gets one warning even within five percent", b.Said);
        b.Burn(2).Coast(4);
        ok(b.earlyCut != null && b.earlyCut.Cancelled && b.Said.EndsWith("burn_done"), "burn: correction clears the warning and completes the node", b.Said);
        b = new Burner().Coast(80).Burn(50).Coast(0.1).Burn(2).Coast(4);
        ok(b.earlyCut == null && b.Said.EndsWith("burn_done"), "burn: quick throttle correction gets no early cut warning", b.Said);
        b = new Burner().Coast(80).Burn(51.8).Coast(4);
        ok(b.earlyCut == null && b.Said.EndsWith("burn_done"), "burn: normal trim gets no early cut warning", b.Said);
        b = new Burner().Coast(80).Burn(49); b.i.flameout = true; b.Coast(5);
        ok(b.cutoff != null && b.cutoff.Cancelled && b.earlyCut == null && b.Said.Contains("burn_short"), "burn: flameout stops the count and keeps its own warning", b.Said);
        b = new Burner().Coast(80).Burn(48).Coast(8); string early = b.Said; b.Burn(3.8).Coast(8);
        ok(early.Contains("Engine off. Twenty to go.") && !early.Contains("burn_done") && b.Said.Contains("burn_done"), "readout: stopped early, then finished", b.Said);
        b = new Burner().Coast(80).Burn(20); b.i.hasNode = false; b.Coast(8);
        ok(!b.Said.Contains("burn_done"), "readout: a plan thrown away halfway is not done", b.Said);
        b = new Burner().Coast(80).Burn(20); b.i.flameout = true; b.Coast(3);
        ok(b.Said.Contains("burn_short"), "readout: the engine quit", b.Said);
        b = new Burner(); b.i.lowBusy = true; b.Coast(80).Burn(52).Coast(8);
        ok(b.Said == "", "readout: a landing burn is no maneuver", b.Said);

        // an orbit is news once
        b = new Burner(); b.i.peKm = -200; b.Coast(80).Burn(26); b.i.peKm = 90; b.Burn(26).Coast(9);
        ok(b.Said.EndsWith("burn_done | orbit_done"), "readout: the burn that makes the orbit says so", b.Said);
        b.said.Clear(); b.i.ignitionIn = 70; b.i.left = 100; b.Coast(80).Burn(20).Coast(9);
        ok(!b.Said.Contains("orbit_"), "readout: a later burn in orbit does not reach it again", b.Said);
        b = new Burner(); b.i.hasNode = false; b.i.peKm = -200;
        for (int k = 0; k < 3; k++) { b.i.peKm += 20; b.Burn(8); b.i.peKm += 20; b.Coast(5); }
        ok(b.Said == "orbit_low", "readout: burning in steps gives one warning about the low orbit", b.Said);

        // quiet from before the first word until the burn is over
        b = new Burner(); b.Coast(2); bool before = b.r.Hold; b.Coast(5); bool close = b.r.Hold; b.Coast(73).Burn(20); bool on = b.r.Hold; b.Burn(32).Coast(8);
        ok(!before && close && on && !b.r.Hold, "readout: no small talk close to a burn and in it", before + " " + close + " " + on + " " + b.r.Hold);
        var n = new BurnInput { ready = true, hasNode = true, left = 100, ignitionIn = 500, burnTime = 20 };
        bool far = BurnReader.Near(n, 1), warp = BurnReader.Near(n, 50); n.ignitionIn = 70; bool soon = BurnReader.Near(n, 1);
        n.ignitionIn = -60; bool gone = BurnReader.Near(n, 1); n.thrusting = true; bool runs = BurnReader.Near(n, 1); n.left = 0.5; bool end = BurnReader.Near(n, 1);
        ok(!far && warp && soon && !gone && runs && !end, "readout: when a burn is near", far + " " + warp + " " + soon + " " + gone + " " + runs + " " + end);
        // a time warp through the burn, and the node stays there
        foreach (double late in new double[] { -20, -60, -5000 })
        {
            b = new Burner().Coast(60); b.i.ignitionIn = late; b.i.nodeIn = late + 10; b.Coast(45);
            bool held = false;
            for (int k = 0; k < 120; k++) { b.Coast(1); held |= b.r.Hold || BurnReader.Near(b.i, 1); }
            ok(!held, "readout: a burn that was skipped does not stop the small talk", late.ToString());
        }
        b = new Burner().Coast(80).Burn(10); b.i.ignitionIn = -5000; b.i.nodeIn = -4990; b.Coast(70);
        bool stuck = b.r.Hold || b.r.Busy || BurnReader.Near(b.i, 1);
        b.i.thrusting = true; stuck |= BurnReader.Near(b.i, 1);
        ok(!stuck, "readout: nor does a burn that stopped halfway", b.Said);
        // the start time of the navball, 30 s before the node where our own answer is 10
        var ld = new BurnLead(); object nd = new object(); string leads = "";
        Func<double, double, double, double, bool, bool, bool, double> lead = (ut, shown, dv, node, known, steady, hold) => ld.Update(nd, ut, node - ut, dv, shown, known, 10, steady, hold);
        Action<double> add = x => leads += x.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " ";
        add(lead(0, 0, 100, 200, true, true, false));          // never filled in
        add(lead(5, 0, 100, 200, true, true, false));
        add(lead(6, 164, 100, 200, true, true, false));        // the navball counts
        add(lead(6, 164, 100, 200, true, true, false));        // asked twice in a frame
        add(lead(20, 164, 100, 200, true, true, false));       // folded in, the plan is the same
        add(lead(21, 100, 100, 200, true, false, false));      // a time warp, the number is a frame old
        add(lead(25, 164, 100, 200, true, true, true));        // the engine runs
        add(lead(26, 163, 100, 200, true, true, true));
        add(lead(27, 173, 100, 200, true, true, false));       // a percentage of 0
        add(lead(30, 173, 150, 200, true, true, false));       // folded in and the plan changed
        add(lead(31, 139, 150, 200, true, true, false));
        add(lead(32, 168, 150, 200, false, true, false));      // no burn time known
        add(lead(33, double.NegativeInfinity, 150, 200, true, true, false));
        nd = new object(); add(lead(34, 100, 150, 200, true, true, false));
        ok(leads == "10 10 30 30 30 30 30 30 0 10 30 10 10 10 ", "readout: the start time of the navball counts when it is there", leads);
        // a node that was left behind makes room for the next one
        var p = new BurnInput { ready = true, hasNode = true, left = 100, burnTime = 20, ignitionIn = -20 };
        bool soonAfter = BurnReader.Passed(p, 500, false); p.ignitionIn = -41; bool missed = BurnReader.Passed(p, 500, false), busy = BurnReader.Passed(p, 500, true);
        p.thrusting = true; bool flying = BurnReader.Passed(p, 500, false), next = BurnReader.Passed(p, 30, false);
        p.ignitionIn = -5000; bool old = BurnReader.Passed(p, 500, true);
        ok(!soonAfter && missed && !busy && !flying && next && old, "readout: when a node was left behind", soonAfter + " " + missed + " " + busy + " " + flying + " " + next + " " + old);
        b = new Burner().Coast(60); b.i.ignitionIn = -41; b.Coast(1); b.said.Clear(); b.i.ignitionIn = 80; b.Coast(80).Burn(52).Coast(8);
        ok(b.Said.StartsWith("burn_open | Thirty seconds to the burn.") && b.Said.Contains("Five. Four.") && b.Said.EndsWith("burn_done"), "readout: the next node is counted after a missed one", b.Said);
        b = new Burner().Coast(72); b.i.ignitionIn = 25; b.said.Clear(); b.Coast(21);
        ok(b.Said == "Ten seconds. | Five. Four. Three. Two. One.", "readout: a burn that moved away is counted again", b.Said);

        b = new Burner(); b.i.hasNode = false; b.i.rising = true; b.i.peKm = -300; b.i.toAp = 100;
        for (double t = 100; t > 30; t -= 1) { b.i.toAp = t; b.Coast(1); }
        ok(b.Said == "orbit_apoapsis", "readout: one minute to the top without an orbit", b.Said);
        b.i.rising = false; b.Burn(10); b.i.peKm = 20; b.Coast(5);
        ok(b.Said.EndsWith("orbit_low"), "readout: the orbit still touches the air", b.Said);
        b.Burn(10); b.i.peKm = 80; b.Coast(9);
        ok(b.Said.EndsWith("orbit_done"), "readout: the orbit holds", b.Said);
        b.said.Clear(); b.Burn(10); b.i.peKm = 20; b.Coast(6);
        ok(b.Said == "", "readout: a deorbit burn is no mistake", b.Said);
    }

    static void Entry(Action<bool, string, string> ok)
    {
        Func<Func<double, EntryInput, EntryInput>, string> fall = set =>
        {
            var r = new EntryReader(); var calls = new List<ReadCall>(); var said = new List<string>(); var at = new List<double>();
            double alt = 75000, t = 0;
            while (alt > 400)
            {
                double vs = alt > 30000 ? -250 : alt > 10000 ? -200 : -90;
                var i = new EntryInput { ready = true, fast = alt > 35000, altKm = alt / 1000, topKm = 70, vs = vs, height = alt, steep = 5, shield = true, chuteStowed = true,
                    g = alt > 45000 ? 0.2 : alt > 25000 ? 4.5 : 1.1, hot = alt < 50000 && alt > 25000, chuteSafe = alt < 8000 };
                i = set(alt, i);
                alt += i.vs * Dt; t += Dt;
                r.Update(i, Dt, calls); Note(calls, said, at, t);
                if (t > 2000) break;
            }
            return Join(said);
        };
        string s = fall((a, i) => i);
        ok(s.StartsWith("entry_open | Sixty kilometers. | Fifty kilometers.") && s.Contains("Two G.") && s.Contains("Four G.") && !s.Contains("Six G.")
           && s.Contains("entry_ease") && s.Contains("entry_chute_safe") && s.Contains("entry_chute_now"), "readout: an entry from start to end", s);
        ok(!s.Contains("entry_shield") && !s.Contains("entry_steep") && !s.Contains("entry_skip"), "readout: nothing is wrong in a calm entry", s);
        s = fall((a, i) => { i.shieldOff = 90; i.steep = 30; return i; });
        ok(s.Contains("entry_shield") && s.Contains("entry_steep"), "readout: sideways and steep", s);
        s = fall((a, i) => { i.chuteOpen = a < 5000; return i; });
        ok(!s.Contains("entry_chute_now"), "readout: an open parachute is not asked for", s);
        s = fall((a, i) => { i.plane = true; i.chuteStowed = false; return i; });
        ok(!s.Contains("chute"), "readout: a spaceplane hears nothing about parachutes", s);
        var e = new EntryReader(); var c = new List<ReadCall>(); var l = new List<string>();
        e.Update(new EntryInput { ready = true, fast = true, altKm = 69, topKm = 70, vs = -50, g = 1, height = 69000 }, Dt, c);
        e.Update(new EntryInput { ready = true, fast = true, altKm = 71, topKm = 70, vs = 50, g = 1, height = 71000 }, Dt, c);
        Note(c, l, new List<double>(), 0);
        ok(Join(l) == "entry_open | entry_skip" && !e.Active, "readout: back out to space", Join(l));
    }

    static void Eva(Action<bool, string, string> ok)
    {
        var r = new EvaReader(); var calls = new List<ReadCall>(); var said = new List<string>(); var at = new List<double>();
        r.Reset();
        var i = new EvaInput { ready = true, flying = true, pack = true, ship = 2, fuel = 1, height = 1e6 };
        Action<double, double> go = (seconds, closing) =>
        {
            for (double t = 0; t < seconds; t += Dt) { i.closing = closing; i.ship = Math.Max(1, i.ship - closing * Dt); r.Update(i, Dt, calls); Note(calls, said, at, 0); }
        };
        go(120, -2);
        string s = Join(said);
        ok(s == "eva_pack | Ten meters. | Twenty-five meters. | Fifty meters. | One hundred meters. | eva_far", "readout: away from the ship", s);
        said.Clear(); i.fuel = 0.45; go(1, 0); i.fuel = 0.2; go(1, 0); i.fuel = 0.08; go(1, 0);
        ok(Join(said) == "Jetpack at half. | eva_low | eva_empty", "readout: the jetpack runs empty", Join(said));
        said.Clear(); go(60, 4);
        ok(Join(said).Contains("One hundred meters.") && Join(said).Contains("eva_slow"), "readout: back, and too fast", Join(said));
        i.flying = false; i.ladder = true; said.Clear(); go(2, 0);
        ok(Join(said) == "eva_ladder", "readout: the ladder", Join(said));
        r.Reset(); said.Clear();
        i = new EvaInput { ready = true, onGround = true, ship = 5, fuel = 1, gravity = 1.6 }; go(60, -2);
        ok(Join(said) == "", "readout: walking is not read", Join(said));
        r.Reset(); said.Clear();
        i = new EvaInput { ready = true, flying = true, pack = true, ship = double.NaN, fuel = 1, gravity = 1.6, height = 120 };
        while (i.height > 0.5) { i.vs = i.height > 40 ? -9 : -3; i.height += i.vs * Dt; go(Dt, 0); }
        i.flying = false; i.onGround = true; i.vs = 0; go(3, 0);
        s = Join(said);
        Func<string, int> times = x => said.FindAll(y => y == x).Count;
        int feetOnce = times("eva_feet");
        i.flying = true; i.onGround = false; i.height = 10; i.vs = 1; i.pack = false; go(1, 0); i.pack = true; go(4, 0); i.flying = false; i.onGround = true; i.vs = 0; go(2, 0);
        ok(feetOnce == 1 && times("eva_feet") == 1, "readout: the feet are no news again within 15 seconds", Join(said));
        go(15, 0); i.flying = true; i.onGround = false; i.vs = 1; go(5, 0); i.flying = false; i.onGround = true; go(2, 0);
        ok(times("eva_feet") == 2, "readout: later they are", Join(said));
        r.Reset(); said.Clear(); i = new EvaInput { ready = true, flying = true, pack = true, ship = 2, fuel = 1, gravity = 1.6, height = 30 }; go(6, 0);
        i.pack = false; go(1, 0); i.pack = true; go(1, 0);
        ok(times("eva_pack") == 1, "readout: the jetpack off and on again is no news", Join(said));
        i.flying = false; i.onShip = true; go(5, 0);
        ok(times("eva_feet") == 0, "readout: the top of a rocket is not the ground", Join(said));
        i.onShip = false; i.onGround = true; go(3, 0);
        ok(times("eva_feet") == 0, "readout: and climbing down from it is no landing", Join(said));
        ok(s.StartsWith("eva_pack") && s.Contains("Brake!") && s.Contains("Twenty.") && s.EndsWith("eva_feet"), "readout: down on the jetpack", s);
    }

    /// <summary>Openings, endings and exchanges have 30 for each reader with two wordings, short calls 6 and urgent ones 4.</summary>
    static void Lines(Action<bool, string, string> ok)
    {
        var scenes = new Dictionary<string, HashSet<string>>(); var lines = new Dictionary<string, int>(); var firsts = new Dictionary<string, string>();
        var cores = new Dictionary<string, HashSet<string>>(); string bad = "";
        foreach (string file in new[] { "Crew", "Probe" })
            foreach (string row in File.ReadAllLines("GameData/Lonapse/Phrases/" + file + "/readout.tsv"))
            {
                string[] c = row.Split('\t');
                if (c.Length < 23 || c[0] == "id" || c[0] == "") continue;
                if (c[0].StartsWith("#", StringComparison.Ordinal)) continue;
                string ev = c[5].Substring(7), reader = System.Text.RegularExpressions.Regex.Match(c[2], "_([pcsbko])\\d+$").Groups[1].Value, k = ev + " " + reader;
                if (c[21] != "any") { if (!cores.ContainsKey(ev)) cores[ev] = new HashSet<string>(); cores[ev].Add(c[21]); continue; }
                if (!scenes.ContainsKey(k)) scenes[k] = new HashSet<string>();
                scenes[k].Add(c[2]);
                int n; lines.TryGetValue(c[1], out n); lines[c[1]] = n + 1; if (c[4] != "probe") firsts[c[1]] = k;
                if (Array.IndexOf(PhraseTable.Events, ev) < 0) bad += ev + " ";
                if ((file == "Probe") != PhraseTable.IsProbeEvent(ev)) bad += ev + "? ";
            }
        ok(bad == "", "readout: every event is known", bad);
        foreach (string k in new[] { "eva_out p", "eva_out c", "eva_out s" })
            ok(scenes.ContainsKey(k) && scenes[k].Count >= 40, "EVA: 40 departure scenes for " + k, "");
        string[] thirty = { "land_open p", "land_open c", "land_open_alone s", "probe_land_open b", "probe_land_far b", "land_done k", "land_done o", "probe_land_done b",
            "land_again p", "land_again c", "land_again_alone s", "probe_land_again b", "land_party p", "land_party c", "land_party_alone s", "probe_land_party b",
            "land_home p", "land_home c", "land_home_alone s", "probe_land_home b",
            "land_leave p", "land_leave c", "land_leave_alone s", "probe_land_leave b", "land_body c", "probe_land_body b",
            "land_abort p", "land_abort c", "land_abort_alone s", "probe_land_abort b", "land_1202 p", "land_1202 c", "probe_land_1202 b", "dock_open p", "dock_open c", "probe_dock_open b",
            "dock_abort p", "dock_good p", "dock_good c", "dock_good_alone s", "probe_dock_good b", "burn_open p", "probe_burn_far b", "land_slope_done p", "land_slope_done c", "land_slope_done_alone s", "probe_land_slope_done b", "burn_done p", "burn_done c", "burn_done_alone s", "probe_burn_done b", "entry_open p", "probe_entry_back b", "eva_out p", "eva_out c", "eva_out s", "eva_far p", "eva_far c", "eva_far s",
            "eva_in p", "eva_in c", "eva_in_alone s", "sci_done p", "sci_alone s", "sci_again p", "sci_value p", "sci_send p", "sci_send_alone s", "sci_sample p", "probe_sci_done b",
            "refuel_open p", "refuel_open c", "refuel_open_alone s", "probe_refuel_open b", "refuel_done p", "refuel_done c", "refuel_done_alone s", "probe_refuel_done b",
            "tanks_move p", "tanks_move c", "tanks_move_alone s", "probe_tanks_move b",
            "land_tipped p", "land_tipped c", "land_tipped_alone s", "probe_land_tipped b", "fuel_out_fall p", "fuel_out_fall c", "fuel_out_fall_alone s", "probe_fuel_out_fall b",
            "engine_wait p", "engine_wait c", "engine_wait_alone s", "probe_engine_wait b",
            "low_climb p", "low_climb c", "low_climb_alone s", "probe_low_climb b", "low_fall p", "low_fall c", "low_fall_alone s", "probe_low_fall b",
            "land_late_open p", "land_late_open c", "land_late_open_alone s", "probe_land_late_open b", "land_late_done p", "land_late_done c", "land_late_done_alone s", "probe_land_late_done b" };
        string few = "", one = "";
        foreach (string k in thirty) { int n = scenes.ContainsKey(k) ? scenes[k].Count : 0; if (n < 30) few += k + "=" + n + " "; }
        foreach (var f in firsts) if (Array.IndexOf(thirty, f.Value) >= 0 && lines[f.Key] < 2) one += f.Key + " ";
        ok(few == "", "readout: 30 exchanges per scene and reader", few);
        ok(one == "", "readout: two wordings for every line of them", one);
        foreach (string k in new[] { "land_party p", "land_party c", "land_party_alone s", "land_body c" })
            ok(scenes.ContainsKey(k) && scenes[k].Count >= 60, "readout: 60 crew landing celebrations for " + k, "");
        few = "";
        foreach (var s in scenes)
        {
            string ev = s.Key.Split(' ')[0];
            int least = ev.Contains("contact") || ev.Contains("ignition") ? 3 : ev.Contains("_fast") || ev.Contains("_now") || ev.Contains("fuel_") || ev.Contains("chute_") ? 4 : 6;
            if (s.Value.Count < least) few += s.Key + "=" + s.Value.Count + " ";
        }
        ok(few == "", "readout: enough short calls", few);
        foreach (string ev in new[] { "probe_land_open", "probe_dock_open", "probe_burn_ignition" })
            ok(cores.ContainsKey(ev) && cores[ev].Count == PhraseTable.Cores.Length - 1, "readout: " + ev + " has a line for every core", "");
        few = "";
        foreach (string ev in PhraseTable.Events)
            if (System.Text.RegularExpressions.Regex.IsMatch(ev, "^(probe_)?((land|dock|burn|orbit|entry|eva|sci|low|engine|refuel|tanks)_|fuel_out)") && !HasEvent(scenes, ev)
                && Array.IndexOf(new[] { "dock_approach", "dock_close", "dock_hard", "burn_soon", "orbit_reached", "eva_check", "eva_fall" }, ev) < 0) few += ev + " ";
        ok(few == "", "readout: no event without lines", few);
    }
    /// <summary>The subtitles of a count, one for every word.</summary>
    static void CountSubtitles(Action<bool, string, string> ok)
    {
        Func<string[], double, double, double, string> play = (words, pitch, lead, until) =>
        {
            var c = new CountSteps(words, pitch, lead);
            string seen = "";
            // heard is the real time, the clip runs faster for a higher voice
            for (double heard = 0; heard < until; heard += Dt) { int k = c.Next(heard * pitch); if (k >= 0) seen += heard.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " " + c.Lines[k] + (c.Last(k) ? "! " : " "); }
            return seen.Trim();
        };
        string[] five = { "Five.", "Four.", "Three.", "Two.", "One." };
        string s = play(five, 1, 1, 9);
        ok(s == "0.0 5. 1.0 4. 2.0 3. 3.0 2. 4.0 1.!", "count subtitles: every number at its own second", s);
        string high = play(five, 1.12, 1, 9);
        ok(high == s, "count subtitles: also with a higher voice", high);
        s = play(new[] { "Suicide burn in.", "Three.", "Two.", "One.", "Now." }, 1, 2, 9);
        ok(s == "0.0 Suicide burn in... 2.0 3. 3.0 2. 4.0 1. 5.0 Now.!", "count subtitles: what it is comes first and has its own time", s);
        s = play(five, 1, 1, 2.5);
        ok(s == "0.0 5. 1.0 4. 2.0 3.", "count subtitles: a count that is cut off shows no more", s);
        var late = new CountSteps(five, 1, 1);
        ok(late.Next(2.1) == 2 && late.Next(2.2) == -1, "count subtitles: after a slow frame it goes on with the right one", "");
    }

    static void Crash(Action<bool, string, string> ok)
    {
        // a fall that full thrust can not stop anymore
        Func<double, double, double, bool, string> fall = (height, sink, accel, chute) =>
        {
            var r = new LandingReader(); var calls = new List<ReadCall>(); var said = new List<string>(); var at = new List<double>();
            var i = new LandingInput { ready = true, engineOn = true, height = height, vs = -sink, maxAccel = accel, gravity = 1.6, hover = 900, slope = 0, chute = chute };
            for (double t = 0; t < 60 && i.height > 0; t += Dt) { i.vs -= 1.6 * Dt; i.height += i.vs * Dt; r.Update(i, Dt, calls); Note(calls, said, at, t); }
            i.height = 0; i.onGround = true; r.Update(i, Dt, calls); Note(calls, said, at, 0);
            return Join(said);
        };
        string s = fall(1400, 120, 4, false);
        ok(s.Contains("land_fast") && !s.Contains("Down") && !s.Contains("land_contact"), "readout: no numbers and no contact light in a certain crash", s);
        s = fall(1400, 120, 4, true);
        ok(s.Contains("Down"), "readout: with a parachute the numbers go on", s);
        s = fall(1400, 20, 20, false);
        int last = s.IndexOf("Fifty meters. Down"), five = s.IndexOf("Five hundred meters. Down");
        ok(five > 0 && last < 0, "readout: the numbers stop at the moment it can not be saved", s);
        ok(LandingReader.ImpactSpeed(30, 100, 20, 1.6) == 0 && LandingReader.ImpactSpeed(100, 100, 10, 1.6) > 80 && LandingReader.ImpactSpeed(50, 100, double.PositiveInfinity, 1.6) == 0, "readout: the speed at the ground", "");
    }

    static void Ground(Action<bool, string, string> ok)
    {
        const double dt = 0.02;
        foreach (string prefix in new[] { "rd_stranded_bridge_wait_p", "rd_stranded_bridge_wait_c",
                 "rd_stranded_bridge_alone_wait_s", "scare_over_crash_radio_", "scare_over_crash_cabin_" })
        {
            var endings = new HashSet<string>();
            string fileName = prefix.StartsWith("scare_over_", StringComparison.Ordinal) ? "events" : "readout";
            foreach (string row in File.ReadAllLines("GameData/Lonapse/Phrases/Crew/" + fileName + ".tsv"))
            {
                if (!row.StartsWith(prefix, StringComparison.Ordinal)) continue;
                string[] cells = row.Split('\t');
                if (cells[3] == "1" && cells[11] != "" && cells[12] != "") endings.Add(cells[12]);
            }
            ok(endings.Count >= 12, "distinct bilingual transitions for " + prefix, endings.Count.ToString());
        }
        var g = new GroundWatch(); string said = "";
        Action<double, bool, double, double> leg = (time, down, height, vs) =>
        { for (double t = 0; t < time; t += dt) { GroundMoment m = g.Update(down, height, vs, Math.Abs(vs), 1.6, dt); if (m != GroundMoment.None) said += m + " "; } };
        leg(5, false, 900, -20); leg(1, true, 5, 0); leg(1, false, 8, 2); leg(12, true, 5, 0);
        ok(said == "Landed ", "ground: one landing, also with a bounce", said);
        leg(2, false, 40, 3); leg(12, true, 5, 0);
        ok(said == "Landed ", "ground: a small hop is nothing", said);
        leg(20, false, 150, 20); leg(5, false, 150, -10); leg(5, false, 150, 20); leg(12, true, 5, 0);
        ok(said == "Landed ", "ground: a hop to another spot is no departure, also when it goes up twice", said);
        leg(5, false, 100, 90); leg(5, false, 250, 90); leg(5, false, 250, -20); leg(12, true, 5, 0);
        ok(said == "Landed Left Landed ", "ground: away and down again", said);
        g.Switch(true); leg(3, false, 100, 90);
        ok(said == "Landed Left Landed Left ", "ground: the upper part of a lander leaves too", said);
        g = new GroundWatch(); said = ""; leg(10, false, 100, 90);
        ok(said == "", "ground: a ship that is loaded in the air does not leave", said);
        leg(5, false, 400, -20); leg(3, true, 5, 0); leg(10, false, 100, 90);
        ok(said == "", "ground: touching the ground for a moment and going up again is an aborted landing", said);
        g = new GroundWatch(); said = ""; leg(15, true, 5, 0); leg(1, false, 5000, -20); leg(5, false, 900, -30); leg(5, false, 900, 90);
        ok(said == "", "ground: a ship that a cheat moved to another place did not leave it", said);
        g = new GroundWatch(); leg(15, true, 5, 0); leg(1, false, 6, 2); double bounce = g.Top; leg(1, true, 5, 0); leg(1, false, 200, 40);
        ok(bounce < TipWatch.Flown && g.Top >= 200, "ground: a takeoff that bounces stays low", bounce + " " + g.Top);

        foreach (double rate in new[] { 0.25, 1, 4 })
        {
            var p = new LandingParty(); p.Start(0, 3, rate, true); int n = 0; double last = -99, least = 99, begin = 0;
            for (double t = 0; t < 300; t += 0.1) if (p.Due(t)) { p.Spoke(t, 0.5); if (n == 0) begin = t; n++; least = Math.Min(least, t - last); last = t; }
            ok(n == (rate < 1 ? 2 : 3) && least >= LandingParty.MinGap - 0.2 && last - begin <= LandingParty.MaxTime + 0.1, "ground: the party at a radio amount of " + rate, n + " " + least + " " + last);
        }
        var short1 = new LandingParty(); short1.Start(0, 3, 4, true, true); int two = short1.Left; short1.Start(0, 3, 0.25, true, true); int one = short1.Left; short1.Start(0, 3, 4, false, true);
        ok(two == 2 && one == 1 && short1.Left == 1, "ground: the party at home is shorter, there is a welcome home too", two + " " + one + " " + short1.Left);

        // a capsule in the water: KSP calls it flying every time it bobs up
        var w = new WaterWatch(); g = new GroundWatch(); said = ""; int splashes = 0; bool was = false;
        Action<double, bool, double, double> sea = (time, wet, height, vs) =>
        {
            for (double t = 0; t < time; t += dt)
            {
                if (wet && !was && w.First()) splashes++;
                was = wet;
                w.Update(wet, false, height, dt);
                GroundMoment m = g.Update(w.Afloat, height, vs, w.Afloat ? 0 : Math.Abs(vs), 9.8, dt);
                if (m != GroundMoment.None) said += m + " ";
            }
        };
        sea(5, false, 400, -7);
        for (int i = 0; i < 20; i++) { sea(4, true, 0, 0.4); sea(0.4, false, 0.6, 0.8); }
        ok(splashes == 1 && said == "Landed ", "water: a capsule that bobs splashes down once and has landed once", splashes + " " + said);
        sea(20, false, 300, 15); sea(8, true, 0, 0);
        ok(splashes == 2, "water: up in the air and down again is a new splashdown", "" + splashes);
        w.Switch(true, 0);
        ok(!w.First() && w.Afloat, "water: a ship that floats there already does not splash down", "");
        w.Update(false, true, 1, dt);
        ok(!w.Afloat && w.First(), "water: a ship that drives onto the land is out of the water", "");
        // what is said at home has to fit home, and home is not always Kerbin
        string away = "";
        foreach (string file in new[] { "Crew", "Probe" })
            foreach (string row in File.ReadAllLines("GameData/Lonapse/Phrases/" + file + "/readout.tsv"))
            {
                string[] c = row.Split('\t');
                if (c.Length > 12 && c[5].Contains("land_home") && System.Text.RegularExpressions.Regex.IsMatch(c[12], @"(?i)\b(kerbin|flag|planet|water(?! them| my)|sea|splash|way back|name this)\b")) away += c[0] + " ";
            }
        ok(away == "", "ground: the party at home has no flags, water or planet names", away);
        var name = new BodyTalk(); name.Touched(10); name.Start(15, 2);
        bool early = name.Due(16), due = name.Due(18); name.Spoke(18, false);
        ok(!early && due && !name.Due(20) && name.Due(24), "body: Mission Control names it, and tries again when the line could not start", "");
        name.Spoke(24, true);
        ok(!name.Waiting && !name.Due(60), "body: once is enough", "");
        name = new BodyTalk(); name.Named(5); name.Touched(10); name.Start(15, 2);
        bool still = name.Due(18); name.Named(19);
        ok(still && !name.Due(20), "body: a talk after the touch that names it counts, one before it does not", "");
        name = new BodyTalk(); name.Touched(10); name.Start(15, 2);
        ok(name.Due(400) && !name.Due(15 + BodyTalk.MaxWait + 1), "body: it waits for a signal, but not forever", "");
        ok(BodyTalk.Names("Welcome to Mun.", "Mun") && !BodyTalk.Names("All communication is Munday.", "Mun") && !BodyTalk.Names(null, "Mun") && !BodyTalk.Names("Hi.", ""), "body: its name is a word of its own", "");
        string nameless = "";
        foreach (string file in new[] { "Crew", "Probe" })
            foreach (string row in File.ReadAllLines("GameData/Lonapse/Phrases/" + file + "/readout.tsv"))
            {
                string[] c = row.Split('\t');
                if (c.Length > 12 && c[5].EndsWith("land_body", StringComparison.Ordinal) && c[4] == "mission_control" && c[3] == "1" && !(c[11].Contains("{body}") && c[12].Contains("{body}"))) nameless += c[0] + " ";
            }
        ok(nameless == "", "body: every one of these lines has the name in it", nameless);
        var late = new LandingParty(); late.Start(0, 3, 1, true);
        ok(!late.Due(3 + LandingParty.FirstWait + 1) && late.Left == 0, "ground: no party long after the landing", "");
        late.Start(0, 3, 4, true); late.Spoke(3, 1);
        ok(!late.Due(3 + LandingParty.MaxTime + 1) && late.Left == 0, "ground: the party is over within a minute, also when the air was busy", "");
        late.Start(0, 3, 4, false); late.Spoke(3, 0.5);
        ok(late.Left == 0, "ground: one cheer for a later landing, whatever the radio amount is", "");

        ok(StressModel.StopDanger(-60, 1800, 10, 1.6, 900) == 0, "ground: no fear while the engines can easily stop it", "");
        ok(StressModel.StopDanger(-60, 220, 10, 1.6, 900) == 1, "ground: fear when it is almost too late", "");
        ok(StressModel.StopDanger(-60, 1800, 0, 1.6, double.NaN) == 1 && StressModel.StopDanger(-60, 1800, 1.5, 1.6, 900) == 1 && StressModel.StopDanger(-60, 1800, 10, 1.6, 40) == 1
           && StressModel.StopDanger(-60, 1800, double.NaN, 1.6, 900) == 1, "ground: fear without an engine, with a weak one, without fuel and when nothing is known", "");
        ok(DcMath.StressRate(4, 0) == 4 && Math.Abs(DcMath.StressRate(4, 0.8f) - 2) < 1e-5 && DcMath.StressRate(0.5f, 1) == 0.5f, "a high radio amount counts less under stress", "");
    }

    static bool HasEvent(Dictionary<string, HashSet<string>> scenes, string ev) { foreach (string k in scenes.Keys) if (k.StartsWith(ev + " ", StringComparison.Ordinal)) return true; return false; }

    public static void Run(Action<bool, string, string> ok)
    {
        Ground(ok);
        FrameWatch.Frame(900, 0, false);
        string slow = null; FrameWatch.Add(3); slow += FrameWatch.Frame(16, 0, true); FrameWatch.Add(7); slow += FrameWatch.Frame(80, 1, true);
        ok(slow != null && slow.StartsWith("Slow frames: 1 over 50 ms, the worst 80 ms with 7", StringComparison.Ordinal) && slow.Contains(" 1 with a garbage"), "slow frames: what the frame cost and what is ours", slow);
        ok(FrameWatch.Frame(90, 1, true) == null, "slow frames: not a line for every one", "");
        ok(ReadWords.En(75) == "seventy-five" && ReadWords.En(1000) == "one thousand" && ReadWords.En(150) == "one hundred fifty" && ReadWords.En(0) == "zero", "readout: English numbers", ReadWords.En(150));
        string a = "";
        foreach (int n in new[] { 1, 10, 21, 50, 75, 100, 200, 500, 1000 }) a += ReadWords.Es(n) + " ";
        ok(a == "uno diez veintiuno cincuenta setenta y cinco cien doscientos quinientos mil ", "readout: Spanish numbers", a);
        ok(ReadWords.ForOne("rd_land_done_o12") && ReadWords.ForOne("rd_sci_send_alone_s03") && ReadWords.ForOne("rd_eva_out_c01")
           && !ReadWords.ForOne("rd_land_done_k12") && !ReadWords.ForOne("rd_eva_out_p01") && !ReadWords.ForOne("cs_01") && !ReadWords.ForOne(null), "readout: the lines for one kerbal", "");
        string mood = "";
        // these come from the docking watcher, or only two kerbals say them
        string[] other = { "dock_approach", "dock_close", "dock_hard", "burn_soon", "burn_open", "orbit_reached", "entry_open", "entry_heavy" };
        foreach (string ev in PhraseTable.Events)
            if (System.Text.RegularExpressions.Regex.IsMatch(ev, "^((land|dock|burn|orbit|entry|low|engine|refuel|tanks)_|fuel_out)") && !ev.EndsWith("_alone", StringComparison.Ordinal) && Array.IndexOf(other, ev) < 0
                && Array.IndexOf(ProbeCores.Moods, ProbeRules.FallbackMood("probe_" + ev)) < 0) mood += ev + " ";
        ok(mood == "", "readout: a probe has a beep for a call without words", mood);
        ok(ReadWords.PraisesFuel("Control, fuel is fine.") && ReadWords.PraisesFuel("Engine good, fuel good.") && ReadWords.PraisesFuel("Engine and fuel, all good.")
           && !ReadWords.PraisesFuel("Science doesn't use fuel. Good thing.") && !ReadWords.PraisesFuel("Fuel is low.") && !ReadWords.PraisesFuel("The fuel gauge is fine art."), "fuel: the lines that say it is fine are known", "");
        string wrong = "";
        for (int n = 0; n < 10000; n++)
            if (ReadWords.Digits(ReadWords.Cap(ReadWords.En(n)) + ". Down " + ReadWords.En(n) + ".") != n + ". Down " + n + ".") wrong += n + " ";
        foreach (string[] t in new[] { new[] { "Fifty. Down two and a half. Forward two.", "50. Down 2.5. Forward 2." }, new[] { "Ten. Closing at point two.", "10. Closing at 0.2." },
            new[] { "Five. Four. Three. Two. One.", "5. 4. 3. 2. 1." }, new[] { "One hundred to go.", "100 to go." }, new[] { "Seventy-five. Holding.", "75. Holding." },
            new[] { "Sixty kilometers.", "60 kilometers." }, new[] { "Two G.", "2 G." }, new[] { "Jetpack at half.", "Jetpack at half." }, new[] { "Forward, fast.", "Forward, fast." } })
            if (ReadWords.Digits(t[0]) != t[1]) wrong += t[0] + " -> " + ReadWords.Digits(t[0]) + " ";
        ok(wrong == "", "readout: digits in the subtitle", wrong);
        Landing(ok); Crash(ok); Late(ok); Flight(ok); Docking(ok); Burns(ok); Entry(ok); Eva(ok); Lines(ok);
    }
}
