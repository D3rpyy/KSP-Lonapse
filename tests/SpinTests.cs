// The heat of a part and the spin that makes gravity.
using System;
using System.Collections.Generic;
using System.Linq;
using Lonapse;

static class SpinTests
{
    static SpinInput In(SpinKind kind, double rate, double radius)
    {
        return new SpinInput { ready = true, kind = kind, g = rate * rate * radius / 9.80665, x = rate };
    }

    static List<SpinMoment> Turn(CentrifugeWatch w, SpinInput i, double time)
    {
        var l = new List<SpinMoment>();
        for (double t = 0; t < time; t += 0.25) { SpinMoment m = w.Update(i, 0.25); if (m != SpinMoment.None) l.Add(m); }
        return l;
    }

    /// <summary>A ship that turns freely, with the cabin 23 m from the middle along its length. The weights are those of a real craft,
    /// a long one with the crew at the end. s until it counts, -1 when it never does or stops counting.</summary>
    static double Free(double rate, double roll, bool around, double time)
    {
        double a = 5871, b = around ? 50391 : 51338, c = around ? 51338 : 50391, since = -1;
        double ox = roll, oy = rate, oz = 0;
        double[] e = { 1, 0, 0 }, f = { 0, 1, 0 }, g = { 0, 0, 1 };     // the long side and the two across, seen from space
        var w = new CentrifugeWatch();
        Turn(w, new SpinInput { ready = true }, 5);
        const double Dt = 0.002;
        for (int n = 0; n * Dt < time; n++)
        {
            double[] s = new double[3];
            for (int k = 0; k < 3; k++) s[k] = e[k] * ox + f[k] * oy + g[k] * oz;
            if (n % 125 == 0)
            {
                var i = new SpinInput { ready = true, kind = SpinKind.Ship, g = (oy * oy + oz * oz) * 23 / 9.80665, x = s[0], y = s[1], z = s[2] };
                i.ax = s[0] - e[0] * ox; i.ay = s[1] - e[1] * ox; i.az = s[2] - e[2] * ox;
                w.Update(i, 0.25);
                if (w.On && since < 0) since = n * Dt;
                if (!w.On && since >= 0) return -1;
            }
            double dx = (b - c) * oy * oz / a, dy = (c - a) * oz * ox / b, dz = (a - b) * ox * oy / c;
            ox += dx * Dt; oy += dy * Dt; oz += dz * Dt;
            foreach (double[] v in new[] { e, f, g })
            {
                double x = s[1] * v[2] - s[2] * v[1], y = s[2] * v[0] - s[0] * v[2], z = s[0] * v[1] - s[1] * v[0];
                double l = Math.Sqrt((v[0] + x * Dt) * (v[0] + x * Dt) + (v[1] + y * Dt) * (v[1] + y * Dt) + (v[2] + z * Dt) * (v[2] + z * Dt));
                v[0] = (v[0] + x * Dt) / l; v[1] = (v[1] + y * Dt) / l; v[2] = (v[2] + z * Dt) / l;
            }
        }
        return since;
    }

    public static void Run(Action<bool, string, string> check)
    {
        // ---- heat ----
        double never = double.PositiveInfinity;
        Func<double, double, bool, float> fear = (ratio, left, cabin) => HeatRules.Fear(ratio, 0.625, 0.75, 0.92, left, cabin);
        check(fear(0.62, 5, true) == 0f, "heat: nothing where KSP shows no bar", "");
        check(fear(0.8, never, false) > 0.05f && fear(0.9, never, false) <= HeatRules.SteadyPart, "heat: an engine that stays hot is noticed but not scary", "" + fear(0.9, never, false));
        check(fear(0.9, never, true) > fear(0.9, never, false) && fear(0.9, never, true) < DangerWatch.HeatOn, "heat: a hot cabin is worse, but no danger while it holds", "");
        check(fear(0.8, 29, false) >= DangerWatch.HeatOn && fear(0.8, 2, false) > 0.9f, "heat: close to breaking is a danger for every part", "" + fear(0.8, 29, false));
        check(fear(0.7, 10, true) < DangerWatch.HeatOn, "heat: no panic before the part glows", "");
        check(fear(0.93, never, false) == 1f, "heat: almost at the limit is always bad", "");
        check(HeatRules.Fear(0.8, 0.85, 0.9, 0.92, 5, true) == 0f, "heat: a part with its own higher bar starts there", "");
        check(double.IsInfinity(HeatRules.TimeLeft(0.8, 0)) && Math.Abs(HeatRules.TimeLeft(0.8, 0.02) - 10) < 1e-6 && HeatRules.TimeLeft(1.1, 0.02) == 0, "heat: the time to the limit", "");

        // ---- centrifuge ----
        var still = new SpinInput { ready = true };
        var w = new CentrifugeWatch();
        Turn(w, still, 5);
        List<SpinMoment> m = Turn(w, In(SpinKind.Ring, 0.6, 10), 60);
        check(w.On && m.SequenceEqual(new[] { SpinMoment.Up, SpinMoment.Steady }), "centrifuge: a ring turns and is steady", string.Join(" ", m));
        m = Turn(w, still, 5);
        check(!w.On && m.SequenceEqual(new[] { SpinMoment.Down }), "centrifuge: it stops", string.Join(" ", m));

        w = new CentrifugeWatch();
        Turn(w, still, 5);
        m = Turn(w, In(SpinKind.Ring, 0.3, 4), 8);
        m.AddRange(Turn(w, still, 5));
        check(m.Count == 0, "centrifuge: a cabin on a hinge is not one", string.Join(" ", m));

        w = new CentrifugeWatch();
        Turn(w, still, 5);
        m = Turn(w, In(SpinKind.Ship, 0.6, 20), 19);
        bool early = w.On;
        m.AddRange(Turn(w, In(SpinKind.Ship, 0.6, 20), 5));
        check(!early && w.On && m.SequenceEqual(new[] { SpinMoment.Steady }), "centrifuge: a whole ship counts after 20 s", string.Join(" ", m));
        Turn(w, In(SpinKind.Ship, 2, 20), 1);
        check(!w.On, "centrifuge: a ship that suddenly spins up is scary again", "");

        w = new CentrifugeWatch();
        Turn(w, still, 5);
        for (double t = 0; t < 120; t += 0.25)
        {
            SpinInput i = In(SpinKind.Ship, 1, 10);
            i.x = Math.Cos(t * 0.3); i.y = Math.Sin(t * 0.3);
            if (w.Update(i, 0.25) != SpinMoment.None || w.On) break;
        }
        check(!w.On, "centrifuge: a ship that tumbles is not one", "");
        check(Turn(w, In(SpinKind.Ship, 3, 0.05), 60).Count == 0 && !w.On, "centrifuge: a crew in the middle feels no gravity", "");

        string slow = "";
        foreach (bool around in new[] { false, true })
            foreach (double roll in new[] { 0, 0.005, 0.025, 0.05, 0.1 })
            {
                double since = Free(0.71, roll, around, 180);
                if (since < 0 || since > 25) slow += around + " " + roll + ": " + since + "; ";
            }
        check(slow == "", "centrifuge: a long ship end over end counts and keeps counting, also when it rolls a little", slow);
        check(Free(0.71, 0.9, false, 180) < 0 && Free(0.71, 0.9, true, 180) < 0, "centrifuge: one that rolls as fast as it spins does not", "");

        // the crew in the hub, the ring empty
        w = new CentrifugeWatch();
        Turn(w, still, 5);
        bool felt = true;
        Turn(w, CentrifugeWatch.Pick(In(SpinKind.Ship, 0.7, 0.2), In(SpinKind.Ship, 0.7, 7.4), ref felt), 25);
        check(w.On && !felt, "centrifuge: an empty ring counts, but the crew in the hub does not feel it", "" + w.G);
        SpinInput outside = CentrifugeWatch.Pick(In(SpinKind.Ship, 0.7, 7.4), In(SpinKind.Ship, 0.7, 20), ref felt);
        check(felt && Math.Abs(outside.g - In(SpinKind.Ship, 0.7, 7.4).g) < 1e-9, "centrifuge: with somebody in the ring their own gravity counts", "" + outside.g);
        CentrifugeWatch.Pick(In(SpinKind.Ship, 0.3, 7.4), In(SpinKind.Ship, 0.3, 7.4), ref felt);
        CentrifugeWatch.Pick(still, still, ref felt);
        check(felt, "centrifuge: who was in the ring still knows it when it stops", "");

        // a cabin beside the hub of a wheel: without the roll the spin goes around with the cabin
        w = new CentrifugeWatch();
        Turn(w, still, 5);
        for (double t = 0; t < 60; t += 0.25)
        {
            SpinInput i = In(SpinKind.Ship, 0.7, 10);
            i.ax = 0.35; i.ay = 0.35 * Math.Cos(0.7 * t); i.az = 0.35 * Math.Sin(0.7 * t);
            w.Update(i, 0.25);
        }
        check(w.On, "centrifuge: a wheel with its cabins beside the hub counts", "");

        w = new CentrifugeWatch();
        Turn(w, still, 5);
        SpinInput hit = In(SpinKind.Ship, 0.8, 10);
        hit.hit = true;
        w.Update(hit, 0.25);
        Turn(w, In(SpinKind.Ship, 0.8, 10), 120);
        check(!w.On && w.Hit, "centrifuge: a spin after a hit never counts", "");
        Turn(w, still, 40);
        Turn(w, In(SpinKind.Ship, 0.8, 10), 30);
        check(w.On, "centrifuge: after it stood still it may count again", "");
        w.Update(hit, 0.25);
        Turn(w, In(SpinKind.Ship, 0.8, 10), 10);
        check(w.On, "centrifuge: a bump that changes nothing leaves it on", "");

        w = new CentrifugeWatch();
        m = Turn(w, In(SpinKind.Ship, 0.6, 20), 60);
        check(w.On && m.Count == 0, "centrifuge: one that turned before the player came is no news", string.Join(" ", m));
        var air = In(SpinKind.Ship, 0.6, 20);
        air.ready = false;
        w.Update(air, 0.25);
        check(!w.On, "centrifuge: not in an atmosphere", "");

        // ---- how much is said ----
        var p = new SpinPace();
        p.Reset();
        p.Begin(0);
        int talks = 0;
        for (float t = 0; t < 36000; t++) if (p.TalkDue(t)) { talks++; p.Talked(t, 0); }
        check(talks == SpinPace.MostTalks, "centrifuge: there is a maximum", "" + talks);
        p = new SpinPace();
        p.Begin(0);
        check(!p.TalkDue(29) && p.TalkDue(30), "centrifuge: the first small talk comes after 30 s", "");
        p.End(20); p.Begin(120);
        check(!p.TalkDue(125) && p.TalkDue(131), "centrifuge: time warp does not start the wait for small talk again", "");
        for (float t = 131; t < 3600; t++) if (p.TalkDue(t)) p.Talked(t, 0);
        p.End(3600); p.Begin(3700);
        check(!p.TalkDue(4000), "centrifuge: time warp does not get past the maximum", "");
        p.End(4000); p.Begin(4000 + SpinPace.SameSpin + 1);
        check(!p.TalkDue(4302) && p.TalkDue(4400), "centrifuge: a later spin is a new one", "");
        p.Reset();
        p.Spoke(SpinMoment.Up, 100);
        check(!p.Free(SpinMoment.Up, 159) && p.Free(SpinMoment.Down, 159) && p.Free(SpinMoment.Up, 160), "centrifuge: on and off and on is not said twice", "");

        // ---- stress ----
        var s = new FlightSample { valid = true, omega = 3, fuelFrac = 1, heatRead = true, heatFear = 0.3f, heatRatio = 0.99 };
        Func<FlightSample, StressModel> after = x => { var st = new StressModel(new Tuning()); for (int n = 0; n < 200; n++) st.Tick(ref x, 0.1f); return st; };
        StressModel wild = after(s);
        s.spinCalm = true;
        StressModel calm = after(s);
        check(wild.comp[StressModel.Spin] > 0.3f && calm.comp[StressModel.Spin] == 0f, "stress: a centrifuge does not scare", "" + wild.comp[StressModel.Spin]);
        check(Math.Abs(calm.comp[StressModel.Heat] - 0.3f) < 1e-4, "stress: the measured fear counts, not the temperature", "" + calm.comp[StressModel.Heat]);

        // ---- lines ----
        var count = new Dictionary<string, int>();
        string ring = "";
        foreach (string file in new[] { "Crew/voyage.tsv", "Probe/events.tsv" })
        {
            var errors = new List<string>();
            DialogueTable t = DialogueTable.Parse(System.IO.File.ReadAllLines("GameData/Lonapse/Phrases/" + file), file, errors);
            check(errors.Count == 0, "lines: " + file + " reads without errors", string.Join(", ", errors.ToArray()));
            foreach (IGrouping<string, DialogueLine> scene in t.Lines.Where(l => l.Get("scene").StartsWith("cen")).GroupBy(l => l.Get("scene")))
            {
                DialogueLine l = scene.First();
                if (scene.Any(x => x.Alternatives.Any(y => System.Text.RegularExpressions.Regex.IsMatch(y.English + " " + y.Spanish, @"\b(rings?|anillos?)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)))) ring += scene.Key + "; ";
                if (l.Alternatives[0].When != "" || scene.Any(x => x.Alternatives[0].English.Contains("{"))) continue;    // these do not always fit
                bool lone = scene.All(x => x.Get("role") != "partner" && x.Alternatives.All(y => LoneWords.Fits(x.Get("role") == "mc" ? "mc" : "crew", y.English)));
                string who = file[0] == 'P' ? "probe" : l.Get("channel") == "radio" ? lone ? "control" : "controlpair" : scene.Count() > 1 ? "pair" : lone ? "one" : "bad";
                string k = l.Get("trigger").Substring(7) + " " + who;
                int n; count.TryGetValue(k, out n); count[k] = n + 1;
            }
        }
        check(ring == "", "centrifuge: nobody names a ring, it may be one cabin on an arm", ring);
        string few = "";
        Action<string, int> need = (k, n) => { int have; count.TryGetValue(k, out have); if (have < n) few += k + " " + have + "; "; };
        foreach (string ev in new[] { "up", "steady", "down" })
        {
            foreach (string who in new[] { "pair", "one", "control" }) { need("spin_" + ev + " " + who, 2); need("spin_hub_" + ev + " " + who, 2); }
            need("probe_spin_" + ev + " probe", 4);
        }
        need("spin_hub_talk pair", 4); need("spin_hub_talk one", 4); need("spin_talk pair", 8); need("spin_talk one", 7); need("probe_spin_talk probe", 8);
        check(few == "", "centrifuge: lines for two, for one, with Mission Control and for a probe", few);
    }
}
