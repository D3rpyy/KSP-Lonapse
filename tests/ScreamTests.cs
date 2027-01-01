// Flies falls, spins and broken parts through ScreamRules and looks at what is screamed, and when.
using System;
using System.Collections.Generic;
using Lonapse;

static class ScreamTests
{
    /// <summary>Falls to the ground in steps of 0.02 s. brake: full thrust starts as late as it can.</summary>
    static List<KeyValuePair<double, Scream>> Fall(ScreamInput i, double accel, bool brake)
    {
        var r = new ScreamRules();
        var said = new List<KeyValuePair<double, Scream>>();
        i.ready = true;
        i.stopAccel = accel;
        bool burns = false;
        for (double t = 0; t < 300 && i.height > 0 && i.vs < -0.5; t += 0.02)
        {
            burns |= brake && i.vs * i.vs / (2 * (accel - i.gravity)) >= i.height * 0.97;
            Scream s = r.Update(i, 0.02);
            if (s != Scream.None) said.Add(new KeyValuePair<double, Scream>(ScreamRules.TimeLeft(i), s));
            i.height += i.vs * 0.02;
            if (burns) i.vs += (accel - i.gravity) * 0.02;
            else if (!i.air) i.vs -= i.gravity * 0.02;
        }
        return said;
    }

    static string Text(List<KeyValuePair<double, Scream>> l)
    {
        return l.Count == 0 ? "silence" : string.Join(", ", l.ConvertAll(x => x.Value + " at " + x.Key.ToString("0.0") + " s").ToArray());
    }

    /// <summary>Runs GaspRules for some seconds and gives what came out, with the time.</summary>
    static string Play(GaspRules r, double seconds, Func<double, GaspInput> at)
    {
        string all = "";
        for (double t = 0; t < seconds; t += 0.02)
        {
            Scream s = r.Update(at(t), 0.02);
            if (s != Scream.None) all += s + (r.Survivors && s == Scream.Whimper ? " (radio)" : "") + " " + t.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " ";
        }
        return all.Trim();
    }

    static void Pose(Action<bool, string, string> check)
    {
        string bad = "";
        foreach (Scream k in Enum.GetValues(typeof(Scream)))
        {
            if (k == Scream.None) continue;
            for (float t = 0; t < 2.5f; t += 0.01f)
                foreach (float seed in new[] { 0f, 2f, 5f })
                {
                    float yaw, nod;
                    ScreamPose.Head(k, t, seed, out yaw, out nod);
                    if (float.IsNaN(yaw + nod) || Math.Abs(yaw) > 15 || Math.Abs(nod) > 15) bad += k + " ";
                }
            if (ScreamPose.Jaw(k, 0) != 0 || ScreamPose.Jaw(k, float.NaN) != 0 || ScreamPose.Jaw(k, 1) > ScreamPose.MaxJaw) bad += k + " jaw ";
            if (ScreamPose.Mood(k, false) > -0.5f || ScreamPose.Mood(k, true) >= 0) bad += k + " face ";
        }
        check(bad == "", "pose: the head stays on and every face is scared", bad);
        check(ScreamPose.Jaw(Scream.Fall, 0.6f) > 1 && ScreamPose.Jaw(Scream.Whimper, 0.6f) < 0.4f && ScreamPose.Jaw(Scream.None, 0.6f) == 0.6f,
              "pose: a scream is wide open, a whimper is not and speech stays the same", null);
    }

    static void Arms(Action<bool, string, string> check)
    {
        string bad = "";
        foreach (Scream k in new[] { Scream.Yelp, Scream.Spin, Scream.Fall, Scream.Impact })
            for (float t = 0; t < 3f; t += 0.01f)
                for (int side = 0; side < 2; side++)
                {
                    float ux, uy, uz, fx, fy, fz;
                    ScreamPose.Arm(k, side == 0, t, 1.7f, out ux, out uy, out uz, out fx, out fy, out fz);
                    double u = Math.Sqrt(ux * ux + uy * uy + uz * uz), f = Math.Sqrt(fx * fx + fy * fy + fz * fz);
                    double bend = Math.Acos((ux * fx + uy * fy + uz * fz) / (u * f)) * 180 / Math.PI;
                    if (!(ux / u > 0.5)) bad += k + " into the helmet ";
                    if (!(bend < 120)) bad += k + " elbow " + bend.ToString("0") + " ";
                }
        check(bad == "", "pose: the arms stay out of the helmet and the elbows bend normally", bad);
        // a bone that points ClearAngle away from the middle just touches the helmet, and a smaller angle goes into it
        string hit = "";
        for (double d = 0.05; d < 0.8; d += 0.01)
            for (double len = 0.08; len < 0.4; len += 0.02)
            {
                const double R = 0.32;
                double a = ScreamPose.ClearAngle(d, len, R) * Math.PI / 180, near = 9, end = 0;
                for (int n = 0; n <= 400; n++)
                {
                    double l = len * n / 400, x = l * Math.Cos(a) - d, y = l * Math.Sin(a);
                    end = Math.Sqrt(x * x + y * y);
                    near = Math.Min(near, end);
                }
                bool stuck = d + len < R;     // even straight away from it the end stays inside
                if (!stuck && d >= R && near < R - 0.001) hit += "through " + d.ToString("0.00") + "/" + len.ToString("0.00") + " ";
                if (!stuck && d < R && end < R - 0.001) hit += "end inside " + d.ToString("0.00") + "/" + len.ToString("0.00") + " ";
                if (a > 0 && !stuck && d >= R && near > R + 0.001) hit += "too wide " + d.ToString("0.00") + "/" + len.ToString("0.00") + " ";
            }
        check(hit == "" && ScreamPose.ClearAngle(1, 0.3, 0.32) == 0 && ScreamPose.ClearAngle(0.4, 0.3, double.NaN) == 0, "pose: an arm goes around the helmet and not through it", hit);
        check(ScreamPose.ArmAmount(Scream.Gasp, 0.1f, false) == 0 && ScreamPose.ArmAmount(Scream.Whimper, 0.1f, false) == 0
              && ScreamPose.ArmAmount(Scream.Fall, 1f, false) == 1 && ScreamPose.ArmAmount(Scream.Impact, 1f, true) < 1
              && ScreamPose.ArmAmount(Scream.Yelp, 2f, false) < 0.1f, "pose: only a scream moves the arms", null);
    }

    /// <summary>One long scream: it holds from the first moment to the ground, and stops when they are saved.</summary>
    static void Hold(Action<bool, string, string> check)
    {
        foreach (bool saved in new[] { false, true })
        {
            var r = new ScreamRules();
            var i = new ScreamInput { ready = true, air = true, height = 2000, vs = -150, gravity = 9.8, stopAccel = double.NaN };
            double began = -1, ended = -1, savedAt = -1;
            int other = 0, gaps = 0;
            for (double t = 0; t < 30 && i.height > 0; t += 0.02)
            {
                if (saved && i.height < 600 && savedAt < 0) { savedAt = t; i.chuteOpen = true; i.vs = -5; }
                // the height jumps for a moment and a part breaks off, the scream goes on
                var now = i;
                if (!saved && i.height < 700 && i.height > 640) now.chuteOpen = true;
                now.partLost = i.height < 900 && i.height > 890;
                now.spinTime = 60;
                Scream s = r.Update(now, 0.02);
                if (r.Holding && began < 0) began = t;
                if (began >= 0 && !r.Holding && ended < 0) ended = t;
                if (began >= 0 && savedAt < 0 && !r.Holding) gaps++;
                if (began >= 0 && savedAt < 0 && (s == Scream.Yelp || s == Scream.Spin)) other++;
                i.height += i.vs * 0.02;
            }
            if (!saved)
            {
                check(began >= 0 && gaps == 0 && other == 0, "scream: one scream goes on until the ground", gaps + " gaps, " + other + " others");
                i.down = true; i.vs = 0; i.side = 40; i.partLost = true;
                var slide = new ScreamRules();
                check(slide.Update(i, 0.02) == Scream.Impact && slide.Holding, "scream: a crash can start on the runway", null);
                for (int n = 0; n < 80; n++) r.Update(i, 0.02);
                check(r.Holding, "scream: losing parts while sliding does not end the scream", null);
                i.side = 0; i.partLost = false;
                for (double t = 0; t < 0.3; t += 0.02) r.Update(i, 0.02);
                check(!r.Holding, "scream: it stops on the ground", null);
            }
            else check(ended > savedAt && ended - savedAt < 1.2, "scream: it stops when a parachute saves them", (ended - savedAt).ToString("0.0") + " s later");
        }
    }

    /// <summary>Lands with the latest possible burn in small steps. brakes and fuel are what the ship really has. Gives the
    /// speed at the ground, or the moment it counted as doomed.</summary>
    static string Land(ScreamInput i, double brakes, double fuel)
    {
        double terminal = -i.vs, net = brakes - i.gravity;
        for (double t = 0; t < 600 && i.height > 0; t += 0.01)
        {
            // the height it takes to stop from this speed, with the drag, and a little to spare
            double need = i.air ? terminal * terminal / (2 * i.gravity) * Math.Log(1 + i.gravity * i.vs * i.vs / (terminal * terminal * net))
                                : i.vs * i.vs / (2 * net);
            bool burn = need * 1.03 + 1 > i.height && fuel > 0 && i.vs < -2;
            i.stopAccel = brakes; i.stopSpeed = fuel;
            if (ScreamRules.Doomed(i)) return "doomed at " + i.height.ToString("0");
            double a = -i.gravity + (i.air ? i.gravity * i.vs * i.vs / (terminal * terminal) : 0);
            if (burn) { a += brakes; fuel -= brakes * 0.01; }
            i.vs = Math.Min(-0.5, i.vs + a * 0.01);
            i.height += i.vs * 0.01;
        }
        return -i.vs < 5 ? "safe" : "hits at " + (-i.vs).ToString("0");
    }

    /// <summary>Not enough thrust, fuel or air means a scream, and a burn that can work never does.</summary>
    static void Stop(Action<bool, string, string> check)
    {
        // it will be 137 m/s at the ground, so fuel for 100 is not enough although it only falls at 50 now
        var mun = new ScreamInput { height = 5000, vs = -50, gravity = 1.63, stopAccel = 8, stopSpeed = 100 };
        check(ScreamRules.Doomed(mun), "stop: the speed it still gets on the way down counts for the fuel", null);
        mun.stopSpeed = 400;
        check(!ScreamRules.Doomed(mun), "stop: with enough fuel there is nothing to fear", null);
        mun.stopAccel = 1.2;
        check(ScreamRules.Doomed(mun), "stop: an engine that can not carry the ship is no help", null);
        var kerbin = new ScreamInput { height = 1500, vs = -180, gravity = 9.81, air = true, stopAccel = 7, stopSpeed = 900 };
        check(ScreamRules.Doomed(kerbin), "stop: also not in air", null);
        var pullout = kerbin;
        pullout.plane = true;
        pullout.height = 600;
        pullout.slows = 35;
        check(!ScreamRules.Doomed(pullout), "plane: a pullout already clearing the ground avoids the crash call", null);
        pullout.height = 300;
        check(ScreamRules.Doomed(pullout), "plane: too little height even at the current recovery rate", null);
        kerbin.stopAccel = 25;
        check(!ScreamRules.Doomed(kerbin), "stop: a strong one is", null);
        kerbin.stopSpeed = 120;
        check(ScreamRules.Doomed(kerbin), "stop: not without the fuel", null);
        var low = new ScreamInput { height = 200, vs = -8, gravity = 0.05, side = 400, stopAccel = 8, stopSpeed = 100 };
        check(ScreamRules.Doomed(low), "stop: too fast along the ground without air", null);
        low.stopSpeed = 900;
        check(!ScreamRules.Doomed(low), "stop: and with the fuel for it there is hope", null);

        // burns that work, started as late as they can with a little to spare. Nobody may scream
        string bad = "";
        int flown = 0;
        foreach (bool air in new[] { false, true })
            foreach (double g in new[] { 0.5, 1.63, 3, 9.81 })
                foreach (double twr in new[] { 1.4, 2.0, 4.0 })
                    foreach (double v in new[] { 30.0, 90, 200 })
                    {
                        var i = new ScreamInput { height = 6000, vs = -v, gravity = g, air = air };
                        double a = g * twr, fastest = air ? v : Math.Sqrt(v * v + 2 * g * 6000);
                        if (fastest * fastest / (2 * (a - g)) > 5500) continue;
                        flown++;
                        string r = Land(i, a, fastest * a / (a - g) * 1.1 + 10);
                        if (r != "safe") bad += (air ? "air " : "") + "g " + g + " twr " + twr + " v " + v + " " + r + ", ";
                    }
        check(bad == "" && flown > 20, "stop: nobody screams in a landing burn that works", flown + " landings " + bad);
    }

    /// <summary>Falls with a parachute. small and big are the speeds it ends at half and all the way open. Gives the first scream.</summary>
    static string Chute(double height, double speed, double half, double small, double full, double big)
    {
        var r = new ScreamRules();
        var w = new ChuteWatch();
        double h = height, vs = -speed, drag = 9.81 / (speed * speed);
        for (double t = 0; t < 600 && h > 0; t += 0.02)
        {
            bool isFull = h < full, isHalf = h < half && !isFull;
            double to = 9.81 / Math.Pow(isFull ? big : isHalf ? small : speed, 2);
            drag += (to - drag) * 0.02;   // it takes about a second to fill
            vs += (drag * vs * vs - 9.81) * 0.02;
            h += vs * 0.02;
            w.Update(h >= half, isHalf, isFull, vs, 0.02);
            var i = new ScreamInput { ready = true, air = true, height = h, vs = vs, gravity = 9.81, stopAccel = double.NaN, stopSpeed = double.NaN,
                                      chuteOpen = w.Hope, chuteFull = w.Full, slows = w.Slows };
            Scream s = r.Update(i, 0.02);
            if (s != Scream.None) return s + " at " + ScreamRules.TimeLeft(i).ToString("0") + " s, lands at " + ScreamRules.ChuteSpeed(i).ToString("0");
        }
        return "silence, lands at " + (-vs).ToString("0");
    }

    static void Chutes(Action<bool, string, string> check)
    {
        string t = Chute(5000, 220, 3000, 80, 1000, 7);
        check(t.StartsWith("silence", StringComparison.Ordinal), "chute: a good one keeps everybody quiet", t);
        t = Chute(5000, 220, 1500, 60, 300, 7);
        check(t.StartsWith("silence", StringComparison.Ordinal), "chute: also one that opens late", t);
        t = Chute(5000, 220, 3000, 90, 1000, 35);
        check(t.StartsWith("Fall", StringComparison.Ordinal), "chute: one that is too small does not", t);
        t = Chute(5000, 220, 3000, 90, 1000, 17);
        check(t.StartsWith("silence", StringComparison.Ordinal), "chute: a rough landing is no crash", t);
        t = Chute(5000, 220, -1, 90, -1, 7);
        check(t.StartsWith("Impact", StringComparison.Ordinal), "chute: armed, but it never opens", t);
        foreach (string f in new[] { "Crew", "Probe" })
        {
            int n = 0;
            foreach (string row in System.IO.File.ReadAllLines("GameData/Lonapse/Phrases/" + f + "/events.tsv"))
            {
                string[] c = row.Split('\t');
                if (c.Length > 6 && c[5].EndsWith("scream_mc", StringComparison.Ordinal) && c[4] == "mission_control") n++;
            }
            check(n >= 8, "scream: Mission Control has enough to call, " + f, n + "");
        }
    }

    /// <summary>Falls from rest through air like that of Kerbin, or without air. Gives the seconds before the ground of the first worry.</summary>
    static string Worry(double height, double side, double terminal, double accel, double fuel, double g, bool air)
    {
        var w = new FallWatch();
        double h = height, vs = 0, k = g / (terminal * terminal), first = -1, worst = 0, t = 0;
        for (; t < 900 && h > 0; t += 0.02)
        {
            double rho = air ? 1.2 * Math.Exp(-h / 5600) : 0, v = Math.Sqrt(vs * vs + side * side), d = k * rho / 1.2 * v;
            vs += (-g - d * vs) * 0.02;
            side -= d * side * 0.02;
            h += vs * 0.02;
            w.Update(new FallInput { counts = vs < -5, air = air, height = h, vs = vs, side = side, gravity = g, drag = d * v, density = rho, groundDensity = air ? 1.2 : 0,
                                     stopAccel = accel, stopSpeed = fuel }, 0.02);
            if (w.Short && first < 0) { first = t; worst = w.Ground; }
        }
        return first < 0 ? "calm" : "worried " + (t - first).ToString("0") + " s before, " + worst.ToString("0") + " m/s";
    }

    static void Short(Action<bool, string, string> check)
    {
        Func<string, int> when = s => s.StartsWith("worried", StringComparison.Ordinal) ? int.Parse(s.Split(' ')[1]) : 0;
        // like a real one: a capsule and a tank, 265 m/s of fuel left, and about 300 m/s at the ground
        string t = Worry(12000, 0, 300, 64.7, 265, 9.81, true);
        check(when(t) > 30, "short: too little fuel, long before the ground", t);
        t = Worry(12000, 200, 300, 64.7, 265, 9.81, true);
        check(when(t) > 30, "short: also when it flies sideways at first", t);
        t = Worry(12000, 0, 300, 64.7, 450, 9.81, true);
        // nobody brakes here, so in the last seconds it is too late after all
        check(when(t) < 5, "short: enough fuel", t);
        t = Worry(12000, 0, 120, 64.7, 265, 9.81, true);
        check(t == "calm", "short: the air does most of it", t);
        t = Worry(12000, 0, 300, 11, 3000, 9.81, true);
        check(when(t) > 20, "short: an engine that is too weak", t);
        t = Worry(20000, 0, 1e9, 10, 150, 1.63, false);
        check(when(t) > 60, "short: a moon without air", t);
        t = Worry(20000, 0, 1e9, 10, 400, 1.63, false);
        check(when(t) < 15, "short: a moon and enough fuel", t);
        t = Worry(20000, 540, 1e9, 10, 400, 1.63, false);
        check(when(t) > 60, "short: a moon, but the fuel can not take the speed along the ground away", t);
        double blind = FallWatch.Fall(new FallInput { air = true, height = 50000, vs = -200, gravity = 9 }, 0);
        check(double.IsNaN(blind), "short: no guess before there is air to feel", blind + "");
    }

    static void Relief(Action<bool, string, string> check)
    {
        // screams at 5 s, the danger ends at 8 s
        Func<Scream, double, double> line = (kind, broken) =>
        {
            var r = new ReliefWatch();
            for (double t = 0; t < 60; t += 0.02)
            {
                r.Update(Math.Abs(t - 5) < 0.011 ? kind : Scream.None, t < 8, t > broken, 0.02);
                if (r.Due) return t;
            }
            return -1;
        };
        double at = line(Scream.Fall, 99);
        check(at > 10.5 && at < 11.5, "relief: a line when it has been calm for a moment", at.ToString("0.0"));
        check(line(Scream.Impact, 8) < 0, "relief: none after a real crash", null);
        check(line(Scream.Yelp, 99) < 0 && line(Scream.None, 99) < 0, "relief: none for a yelp or without a scream", null);
        var kinds = new ReliefWatch();
        kinds.Update(Scream.Spin, true, false, 0.1);
        bool spin = kinds.About == Scream.Spin;
        kinds.Done();
        check(spin && kinds.About == Scream.None, "relief: it knows what the scare was, until it was talked about", null);
        var own = new Dictionary<string, HashSet<string>>();
        string loose = "";
        foreach (string row in System.IO.File.ReadAllLines("GameData/Lonapse/Phrases/Crew/badass.tsv"))
        {
            string[] c = row.Split('\t');
            if (c.Length < 29 || c[5] != "flight.scare_over") continue;
            if (!own.ContainsKey(c[6])) own[c[6]] = new HashSet<string>();
            own[c[6]].Add(c[2]);
            if (System.Text.RegularExpressions.Regex.IsMatch(c[12], @"(?i)\bspin|\bturns\b") && !c[9].Contains("after_spin=1")
                || System.Text.RegularExpressions.Regex.IsMatch(c[12], @"(?i)\bfell\b|\bfall") && !c[9].Contains("after_fall=1")
                || System.Text.RegularExpressions.Regex.IsMatch(c[12], @"(?i)scream") && !c[9].Contains("screamed=1")
                || c[4] == "kerbal_a" && (c[28] == "worried" || c[28] == "scared")) loose += c[0] + " ";
        }
        check(own.Count == 2 && own["radio"].Count >= 30 && own["intercom"].Count >= 30, "relief: a badass has enough lines of their own", null);
        check(loose == "", "relief: a badass only talks about a spin, a fall or a scream that happened, and is never scared", loose);
        // alone and without a signal nobody answers, so there have to be lines that need nobody
        string quiet = "";
        foreach (string ev in new[] { "scare_over", "relief", "after_wreck", "after_damage", "after_loss" })
        {
            int any = 0, badass = 0, lands = 0;
            var alone = new Dictionary<string, int>();
            var rows = new List<string[]>();
            foreach (string f in new[] { "events", "badass" })
                foreach (string row in System.IO.File.ReadAllLines("GameData/Lonapse/Phrases/Crew/" + f + ".tsv"))
                {
                    string[] c = row.Split('\t');
                    if (c.Length < 29 || c[5] != "flight." + ev) continue;
                    int n;
                    alone[c[2]] = (alone.TryGetValue(c[2], out n) ? n : 0) + 1;
                    rows.Add(c);
                }
            foreach (string[] c in rows)
            {
                if (alone[c[2]] != 1 || c[4] != "kerbal_a" || c[6] != "radio" || c[12].Contains("Control") || c[9].Contains("link=1")) continue;
                if (c[2].Contains("scare_over_crash_")) { lands++; continue; }
                if (c[19] == "badass") badass++; else if (c[19] == "any") any++;
            }
            if (any < 8 || (ev == "scare_over" || ev == "relief") && badass < 25 || ev == "scare_over" && lands < 20) quiet += ev + " " + any + "/" + badass + "/" + lands + " ";
        }
        check(quiet == "", "relief: a kerbal alone without a signal has lines after a danger", quiet);
        var again = new ReliefWatch();
        int lines = 0, late = 0;
        for (double t = 0; t < 130; t += 0.02)
        {
            again.Update(Math.Abs(t % 25 - 5) < 0.011 ? Scream.Spin : Scream.None, t % 25 < 8, false, 0.02);
            if (again.Due) { lines++; again.Done(); }
        }
        var busy = new ReliefWatch();
        for (double t = 0; t < 60; t += 0.02) { busy.Update(t < 0.01 ? Scream.Fall : Scream.None, false, false, 0.02); if (t > 30 && busy.Due) late++; }
        check(lines == 2 && late == 0, "relief: not after every scream, and not much later", lines + " lines");

        // a line that says they did or did not scream needs to know it
        string blind = "", first = "";
        foreach (string file in System.IO.Directory.GetFiles("GameData/Lonapse/Phrases/Crew", "*.tsv"))
            foreach (string row in System.IO.File.ReadAllLines(file))
            {
                string[] c = row.Split('\t');
                if (c.Length < 13) continue;
                if (c[3] == "1") first = c[9];
                if (System.Text.RegularExpressions.Regex.IsMatch(c[12], @"(?i)\bnobody screamed|\bI screamed|\bI didn't scream|\bwe didn't scream|\bwe both screamed|\bwho screamed|\bone scream\b|is screaming!|\byou were screaming|\bdid you scream|\bscream even more|\byou didn't scream")
                    && !(c[9] + first).Contains("screamed=")) blind += c[0] + " ";
            }
        check(blind == "", "relief: every line about their own screams checks if they did", blind);

        foreach (string f in new[] { "Crew", "Probe" })
        {
            var scenes = new HashSet<string>();
            foreach (string row in System.IO.File.ReadAllLines("GameData/Lonapse/Phrases/" + f + "/events.tsv"))
            {
                string[] c = row.Split('\t');
                if (c.Length > 6 && c[5].EndsWith("scare_over", StringComparison.Ordinal)) scenes.Add(c[2]);
            }
            check(scenes.Count >= 8, "relief: " + f + " has enough lines", scenes.Count + "");
        }
    }

    static void Gasps(Action<bool, string, string> check)
    {
        var fly = new GaspInput { silent = true, ship = new ScreamInput { ready = true, height = 5000, vs = 5, gravity = 9.81, air = true, stopAccel = double.NaN, stopSpeed = double.NaN } };
        string p = Play(new GaspRules(), 200, t => fly);
        check(p == "", "gasp: a normal flight is quiet", p);
        p = Play(new GaspRules(), 60, t => { var g = fly; g.engineOut = t > 10 && t < 30; return g; });
        check(p == "Gasp 10", "gasp: a dead engine, once", p);

        p = Play(new GaspRules(), 60, t => { var g = fly; g.ship.plane = true; g.stall = (t > 10 && t < 12) || (t > 13 && t < 15) || (t > 40 && t < 42); return g; });
        check(p == "Gasp 10 Gasp 40", "gasp: a stall, and one that comes right back is the same one", p);

        Func<double, double, GaspInput> touch = (t, sink) => { var g = fly; g.ship.down = t > 10; g.ship.vs = t > 10 ? 0 : -sink; g.ship.height = t > 10 ? 0 : (10 - t) * sink; return g; };
        p = Play(new GaspRules(), 30, t => touch(t, 10));
        check(p == "Gasp 10", "gasp: a hard landing", p);
        p = Play(new GaspRules(), 30, t => touch(t, 6.5));
        check(p == "", "gasp: a landing under parachutes is fine", p);
        p = Play(new GaspRules(), 30, t => { var g = touch(t, 10); g.ship.partLost = Math.Abs(t - 10.1) < 0.011; return g; });
        check(p.StartsWith("Whimper 14", StringComparison.Ordinal), "gasp: something broke, so a whimper later and no gasp", p);

        // dives, and pulls out at 40 or at 1000 m
        Func<double, double, GaspInput> pull = (t, low) => { var g = fly; g.ship.plane = true; g.ship.vs = t < 10 ? -60 : Math.Min(5, -60 + (t - 10) * 60); g.ship.height = low + Math.Max(0, (10 - t) * 60) + 30; return g; };
        p = Play(new GaspRules(), 30, t => pull(t, 40));
        check(p == "Gasp 11", "gasp: a plane that pulls up late", p);
        p = Play(new GaspRules(), 30, t => pull(t, 1000));
        check(p == "", "gasp: a plane that pulls up in time", p);

        // a landing burn on the Mun, with all the thrust or with room to spare
        foreach (bool late in new[] { true, false })
        {
            var i = new ScreamInput { ready = true, height = 3000, vs = -50, gravity = 1.63, stopAccel = 8, stopSpeed = 2000 };
            var r = new GaspRules();
            bool burns = false; int n = 0;
            for (double t = 0; t < 200 && i.height > 0 && i.vs < -1; t += 0.02)
            {
                if (r.Update(new GaspInput { ship = i, silent = true }, 0.02) == Scream.Gasp) n++;
                burns |= i.vs * i.vs / (2 * (8 - 1.63)) >= i.height * (late ? 0.97 : 0.5);
                i.height += i.vs * 0.02;
                i.vs += (burns ? i.vs * i.vs / (2 * Math.Max(0.1, i.height)) : -1.63) * 0.02;
            }
            check(n == (late ? 1 : 0), late ? "gasp: a burn that only just stops in time" : "gasp: a burn with room to spare is quiet", n + " gasps");
        }

        p = Play(new GaspRules(), 40, t => { var g = fly; g.ship.spinTime = t > 5 && t < 12 ? t - 5 : 0; return g; });
        check(p.StartsWith("Whimper 1", StringComparison.Ordinal) && p.IndexOf(' ', 8) < 0, "gasp: a whimper when the spin is over", p);
        p = Play(new GaspRules(), 40, t => { var g = fly; g.ship.down = g.wreck = t > 5; return g; });
        check(p == "Whimper (radio) 7", "gasp: the survivors of a crash are heard on the radio", p);
        p = Play(new GaspRules(), 60, t => { var g = fly; g.ship.partLost = Math.Abs(t - 5) < 0.011; g.silent = false; return g; });
        check(p == "", "gasp: no whimper while they talk, and not much later either", p);
        p = Play(new GaspRules(), 100, t => { var g = fly; g.stress = 0.9; return g; });
        check(p == "Whimper 8 Whimper 68", "gasp: long stress without talk, at most once a minute", p);
        p = Play(new GaspRules(), 5, t => { var g = fly; g.hardDock = Math.Abs(t - 2) < 0.011; return g; });
        check(p == "Gasp 2", "gasp: a hard dock", p);
        p = Play(new GaspRules(), 5, t => { var g = fly; g.hardDock = Math.Abs(t - 2) < 0.011; g.screamed = t < 2.5; return g; });
        check(p == "", "gasp: never over a scream", p);
    }

    public static void Run(Action<bool, string, string> check)
    {
        var mun = new ScreamInput { height = 5000, vs = -50, gravity = 1.63, stopSpeed = 2000 };
        var l = Fall(mun, 0, false);
        check(l.Count == 4 && l[0].Value == Scream.Fall && l[2].Value == Scream.Fall && l[3].Value == Scream.Impact
              && l[0].Key <= ScreamRules.FallLead && l[3].Key > 0.7 && l[3].Key <= ScreamRules.ImpactLead,
              "scream: a fall without an engine screams on the way down and right before the crash", Text(l));
        l = Fall(mun, 8, true);
        check(l.Count == 0, "scream: a late burn that works stays quiet", Text(l));
        l = Fall(mun, 8, false);
        check(l.Count > 0 && l[l.Count - 1].Value == Scream.Impact, "scream: an engine that nobody lights ends in a scream", Text(l));
        var dry = mun; dry.stopSpeed = 10;
        l = Fall(dry, 8, false);
        check(l.Count == 4, "scream: an engine without the fuel for it is no help", Text(l));

        var kerbin = new ScreamInput { height = 3000, vs = -120, gravity = 9.81, air = true, stopSpeed = double.NaN };
        l = Fall(kerbin, double.NaN, false);
        check(l.Count == 4 && l[3].Value == Scream.Impact, "scream: a capsule without a parachute falls through the air", Text(l));
        var packed = kerbin; packed.chutePacked = true;
        l = Fall(packed, double.NaN, false);
        check(l.Count == 2 && l[0].Key <= ScreamRules.PackedLead, "scream: they wait longer while a parachute can still open", Text(l));
        var open = kerbin; open.chuteOpen = true; open.vs = -15; open.height = 900;
        check(Fall(open, double.NaN, false).Count == 0, "scream: an open parachute keeps everybody quiet", null);
        var sure = new ScreamRules();
        var near = kerbin; near.ready = true; near.height = 600;
        for (int n = 0; n < 50; n++) sure.Update(near, 0.02);
        bool certain = sure.Certain;
        near.chuteOpen = true;
        sure.Update(near, 0.02);
        check(certain && !sure.Certain, "scream: the talk stops when the crash is certain, and comes back when they are saved", null);
        var slow = kerbin; slow.vs = -12; slow.height = 200;
        check(Fall(slow, double.NaN, false).Count == 0, "scream: a soft drop is no reason to scream", null);
        var glide = kerbin; glide.plane = true; glide.vs = -8; glide.height = 300;
        check(Fall(glide, double.NaN, false).Count == 0, "scream: the approach of a plane is quiet", null);
        var dive = kerbin; dive.plane = true; dive.vs = -150; dive.height = 2000;
        l = Fall(dive, double.NaN, false);
        check(l.Count >= 1 && l[l.Count - 1].Value == Scream.Impact, "scream: a dive nobody can pull out of", Text(l));

        int spoken = 0;
        foreach (string row in System.IO.File.ReadAllLines("GameData/Lonapse/Phrases/Crew/stress.tsv")) if (row.StartsWith("scream", StringComparison.Ordinal)) spoken++;
        check(spoken == 0, "scream: the voice never speaks one, they are recordings", spoken + " rows");
        foreach (Scream k in Enum.GetValues(typeof(Scream)))
            foreach (bool f in new[] { false, true })
                if (k != Scream.None)
                {
                    string dir = "GameData/Lonapse/Sounds/" + ScreamRules.Folder(k, f);
                    check(System.IO.Directory.Exists(dir) && System.IO.Directory.GetFiles(dir, "*.ogg").Length > 0, "scream: recordings in " + ScreamRules.Folder(k, f), null);
                }

        // level at a mountain. The distance is only measured every 0.25 s
        Func<double, double, Scream, int> wallFlight = (until, gone, want) =>
        {
            var w = new ScreamRules();
            var at = new ScreamInput { ready = true, plane = true, air = true, gravity = 9.81, height = 400, vs = -2 };
            int hits = 0;
            for (double t = 0; t < until; t += 0.02)
            {
                at.wallTime = t < gone ? until - Math.Floor(t / 0.25) * 0.25 : 0;
                if (w.Update(at, 0.02) == want) { hits++; if (until - t > ScreamRules.WallLead + 0.05 || until - t < 0.8) hits += 10; }
            }
            return hits;
        };
        int wallHits = wallFlight(8, 99, Scream.Impact);
        check(wallHits == 1, "scream: a plane that flies into a mountain, in the last second", wallHits + "");
        check(wallFlight(8, 6, Scream.Impact) == 0, "scream: a plane that turns away from a mountain in time is quiet", null);

        // a ship in orbit right after a switch or an EVA has no reading of what lies ahead yet
        var none = WarningInput.None;
        none.plane = none.ready = true; none.speed = 2200; none.height = 150000;
        var unread = none; unread.wallTime = 0;
        var orbit = new ScreamRules();
        var aloft = new ScreamInput { ready = true, plane = true, height = 150000, vs = 0, gravity = 6, side = 2200 };
        bool calmStart = none.WallAhead == 0 && unread.WallAhead == 0;
        for (double t = 0; t < 2; t += 0.02) { aloft.wallTime = t < 1 ? none.WallAhead : unread.WallAhead; calmStart &= orbit.Update(aloft, 0.02) == Scream.None; }
        check(calmStart, "scream: no reading of what lies ahead is no wall", null);
        var slope = none; slope.wallTime = 0.8; slope.height = 200;
        var hangar = slope; hangar.gear = GearState.Down; hangar.height = 20;
        var taxi = slope; taxi.onGround = true;
        check(slope.WallAhead == 0.8 && hangar.WallAhead == 0 && taxi.WallAhead == 0, "scream: a slope ahead counts, a hangar on short final does not", null);

        // out of control, high up
        var r = new ScreamRules();
        var spin = new ScreamInput { ready = true, height = 50000, vs = 10, gravity = 9 };
        int spins = 0, early = 0;
        for (double t = 0; t < 40; t += 0.02) { spin.spinTime = t; if (r.Update(spin, 0.02) == Scream.Spin) { spins++; if (t < 2) early++; } }
        // a spin that goes on gets a long scream now and then, and it is no crash
        var dizzy = new ScreamRules(); var dizzyIn = spin; dizzyIn.stress = 0.8; var starts = new List<double>(); double heldFor = 0; bool dizzyCrash = false;
        for (double t = 0; t < 100; t += 0.02)
        {
            dizzyIn.spinTime = t;
            if (dizzy.Update(dizzyIn, 0.02) == Scream.Fall) starts.Add(t);
            if (dizzy.LongSpin) heldFor += 0.02;
            dizzyCrash |= dizzy.Holding || dizzy.Certain;
        }
        check(starts.Count == 2 && Math.Abs(starts[0] - 10) < 0.1 && Math.Abs(starts[1] - 70) < 0.2 && Math.Abs(heldFor - 12) < 0.2 && !dizzyCrash,
              "scream: a long spin gets a long scream after 10 s and again after 60 s", starts.Count + " " + heldFor);
        Func<bool, double, double> stopsAfter = (spinning, falls) =>
        {
            var stops = new ScreamRules(); var o = spin; o.stress = 0.8; double last = 0;
            for (double t = 0; t < 10.5; t += 0.02) { o.spinTime = t; stops.Update(o, 0.02); }
            if (!stops.LongSpin) return -1;
            for (double t = 0; t < 8; t += 0.02)
            {
                o.spinTime = spinning ? 10.5 + t : 0; o.stress = Math.Max(0, o.stress - falls * 0.02);
                stops.Update(o, 0.02);
                if (stops.Long) last = t;
            }
            return last;
        };
        double bySpin = stopsAfter(false, 0), byStress = stopsAfter(true, 0.08), wobble = stopsAfter(true, 0.005);
        check(bySpin > 0.8 && bySpin < 1.1, "scream: the long one stops soon after the spin", bySpin.ToString());
        check(byStress > 1 && byStress < 2.5 && wobble > 5, "scream: the long one stops when the stress goes down, and not for a small wobble", byStress + " " + wobble);
        var easing = new ScreamRules(); var easingIn = spin; bool easingLong = false;
        for (double t = 0; t < 14; t += 0.02) { easingIn.spinTime = t; easingIn.stress = Math.Max(0.1, 0.9 - 0.06 * t); easingLong |= easing.Update(easingIn, 0.02) == Scream.Fall; }
        check(!easingLong, "scream: no long one starts while the stress goes down", null);
        var alarm = new ScreamRules(); var alarmIn = spin; alarmIn.longWait = true; bool alarmCut = false, alarmLater = false;
        for (double t = 0; t < 30; t += 0.02) { alarmIn.spinTime = t; alarmCut |= alarm.Update(alarmIn, 0.02) == Scream.Fall; }
        alarmIn.longWait = false;
        for (double t = 30; t < 34; t += 0.02) { alarmIn.spinTime = t; alarmLater |= alarm.Update(alarmIn, 0.02) == Scream.Fall; }
        check(!alarmCut && alarmLater, "scream: the long one of a spin waits for a mayday", null);
        var ground = new ScreamRules(); var groundIn = spin;
        for (double t = 0; t < 12; t += 0.02) { groundIn.spinTime = t; ground.Update(groundIn, 0.02); }
        groundIn.height = 300; groundIn.vs = -150; groundIn.air = true; bool goesOn = ground.LongSpin;
        for (double t = 12; t < 13.5; t += 0.02) { groundIn.spinTime = t; groundIn.height -= 3; ground.Update(groundIn, 0.02); goesOn &= ground.Long; }
        check(goesOn && ground.Holding && !ground.LongSpin, "scream: the scream of a spin goes over into the one of a crash", null);
        // alone in a long spin: the cooldown of 30 s must not cost every other scream
        var solo = new ScreamRules(); var soloIn = spin; double lastSpin = -99; int soloSpins = 0;
        for (double t = 0; t < 100; t += 0.02)
        {
            soloIn.spinTime = t; soloIn.spinWait = t - lastSpin < 30;
            if (solo.Update(soloIn, 0.02) == Scream.Spin) { soloSpins++; lastSpin = t; }
        }
        check(soloSpins == 4, "screams: one kerbal in a long spin screams every 30 s", soloSpins.ToString());
        check(PacingRules.PanicWait(45f, 1f) == 12f && PacingRules.PanicWait(45f, 2f) == 6f && PacingRules.PanicWait(45f, 0.5f) == 24f, "panic: the wait of one kerbal follows the radio amount", null);
        var oldScream = new Settings(); oldScream.tuning.screamCooldown = 60f; oldScream.MigrateValues(21);
        var ownScream = new Settings(); ownScream.tuning.screamCooldown = 90f; ownScream.MigrateValues(21);
        check(oldScream.tuning.screamCooldown == 30f && ownScream.tuning.screamCooldown == 90f, "screams: a saved old default moves to 30 s, an own value stays", null);
        check(spins == 2 && early == 0, "scream: a ship out of control gets one scream in 25 s, and not at once", spins + " spins");

        Gasps(check);
        Relief(check);
        Pose(check);
        Arms(check);
        Hold(check);
        Stop(check);
        Chutes(check);
        Short(check);

        r = new ScreamRules();
        var calm = new ScreamInput { ready = true, height = 50000, vs = 10, gravity = 9 };
        var part = calm; part.partLost = true;
        check(r.Update(part, 0.02) == Scream.Yelp && r.Update(part, 0.02) == Scream.None, "scream: a ship that falls apart gives one yelp", null);
        part.ready = false;
        check(new ScreamRules().Update(part, 0.02) == Scream.None, "scream: silent when it may not play", null);
        check(ScreamRules.Folder(Scream.Fall, true) == "screams/fall_f" && Array.IndexOf(new[] { ScreamRules.Subtitle(Scream.Yelp), ScreamRules.Subtitle(Scream.Spin),
              ScreamRules.Subtitle(Scream.Fall), ScreamRules.Subtitle(Scream.Impact) }, null) < 0, "scream: every kind has a folder and a subtitle", null);

        // the sniffs with sad lines
        int sniffed = 0, lines = 0, most = 0, pairs = 0;
        var dice = new Random(5);
        for (int talk = 0; talk < 400; talk++)
        {
            var rules = new SniffRules();
            int here = 0;
            bool last = false;
            for (int n = 0; n < 10; n++)
            {
                bool now = rules.Next(100 + n * 4, dice) != SniffRules.Sniff.None;
                if (now && last) pairs++;
                last = now;
                if (now) here++;
                if (n == 0) { lines++; if (now) sniffed++; }
            }
            most = Math.Max(most, here);
        }
        check(most == SniffRules.MostPerTalk && pairs == 0 && sniffed > lines / 4 && sniffed < lines * 5 / 12, "sniff: about one in three sad lines, two at most in a talk, never two in a row",
              most + " " + pairs + " " + sniffed + "/" + lines);
        check(SniffRules.Fits("m.sad") && SniffRules.Fits("f.sad") && !SniffRules.Fits("mc.sad") && !SniffRules.Fits("tower.sad") && !SniffRules.Fits("m") && !SniffRules.Fits("f.tense")
              && SniffRules.Folder("f.sad") == "screams/sniff_f" && SniffRules.Folder("m.sad") == "screams/sniff_m", "sniff: only the sad crew", null);
        var words = new float[44100]; var nose = new float[22050];
        for (int n = 0; n < words.Length; n++) words[n] = 0.2f * (float)Math.Sin(n * 0.1);
        for (int n = 0; n < nose.Length; n++) nose[n] = 0.7f * (float)Math.Sin(n * 0.3);
        float[] before = SniffRules.Join(words, nose, 44100, SniffRules.Sniff.Before), after = SniffRules.Join(words, nose, 44100, SniffRules.Sniff.After);
        float loudest = 0;
        for (int n = 0; n < nose.Length; n++) loudest = Math.Max(loudest, Math.Abs(before[n]));
        bool whole = true;
        for (int n = 0; n < words.Length; n++) whole &= before[before.Length - words.Length + n] == words[n] && after[n] == words[n];
        check(whole && before.Length == 44100 + 22050 + 11025 && after.Length == 44100 + 22050 + (int)(44100 * SniffRules.GapAfter) && Math.Abs(loudest - 0.0796f) < 0.002f
              && ReferenceEquals(SniffRules.Join(words, new float[100], 44100, SniffRules.Sniff.After), words), "sniff: quieter than the words, and it never touches them", loudest.ToString());
    }
}
