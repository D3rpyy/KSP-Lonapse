// Offline tests for probes: the director rules, the beep synth, the cores, the linesets and the settings. Part of Tests.cs, run with tests/run.sh.
using System;
using System.Collections.Generic;
using Lonapse;

public static partial class Tests
{
    // ---- director rules in probe mode (ProbeRules) ----
    /// <summary>Runs the watch for some seconds with the same input, true when it ends in danger.</summary>
    static bool Danger(DangerWatch d, DangerInput i, float seconds)
    {
        for (float t = 0; t < seconds; t += 0.1f) d.Update(i, 0.1f);
        return d.On;
    }

    static void DangerTests()
    {
        var fly = new DangerInput { valid = true, vs = -50 };
        var d = new DangerWatch();
        Check(!Danger(d, fly, 5f), "danger: a quiet descent is none", null);
        DangerInput bumpy = fly; bumpy.spin = 0.1f; bumpy.ground = 0.3f; bumpy.heat = 0.4f;
        Check(!Danger(d, bumpy, 5f), "danger: a rough ride is none", null);
        DangerInput tumble = fly; tumble.spin = 0.4f;
        Check(!Danger(d, tumble, 0.3f) && Danger(d, tumble, 1f) && d.Cause == "spin", "danger: a tumble counts, a short peak does not", null);
        Check(Danger(d, fly, 4f) && !Danger(d, fly, 3f), "danger: it holds a few seconds after the problem is gone", null);
        Danger(d, tumble, 2f);
        bool spun = d.Spins && d.CauseTime > 1.5f;
        Danger(d, fly, 3f); bool after = d.Spins && d.Cause == null;
        Danger(d, fly, 5f);
        Check(spun && after && !d.Spins, "danger: other talk waits for a spin and a few seconds after it", null);
        DangerInput all = tumble; all.ground = 0.9f; all.heat = 1f; all.engineOut = true; all.fuelFear = 0.5f;
        Danger(d, all, 1f);
        Check(d.Cause == "ground", "danger: the ground goes before everything", d.Cause);
        all.ground = 0f; Danger(d, all, 0.2f);
        Check(d.Cause == "spin", "danger: a spin goes before heat and a dead engine", d.Cause);
        all.spin = 0f; Danger(d, all, 0.2f);
        Check(d.Cause == "heat", "danger: heat goes before a dead engine", d.Cause);
        all.heat = 0f; Danger(d, all, 0.2f);
        Check(d.Cause == "engine_out", "danger: a dead engine goes before the fuel", d.Cause);
        all.landed = true; Danger(d, all, 0.1f);
        Check(!d.On && d.Cause == null, "danger: over at once on the ground", null);
        DangerInput orbit = new DangerInput { valid = true, engineOut = true, vs = 0 };
        Check(!Danger(d, orbit, 5f), "danger: a dead engine in orbit is none", null);
        DangerInput scared = fly; scared.panic = true;
        Check(Danger(d, scared, 1f) && d.Cause == null, "danger: a panicking kerbal is enough, without a cause of its own", null);
        // the ground part of a landing under a parachute, and of an engine landing with room to spare
        var tu = new Tuning();
        bool calm = true;
        for (double h = 3000; h > 5; h -= 5) calm &= StressModel.GroundComponent(false, -7, h, tu) < DangerWatch.GroundOn;
        Check(calm, "danger: a landing under a parachute is none", null);
        calm = true;
        for (double h = 5000; h > 5; h -= 5)
        {
            double vs = -Math.Sqrt(2 * 5 * h) * 0.75;   // slows down in time
            calm &= StressModel.GroundComponent(false, vs, h, tu) * StressModel.StopDanger(vs, h, 20, 9.81, 2000) < DangerWatch.GroundOn;
        }
        Check(calm, "danger: an engine landing with room to spare is none", null);
        Check(StressModel.GroundComponent(false, -150, 600, tu) >= DangerWatch.GroundOn, "danger: falling at 150 m/s at 600 m counts", null);
    }

    static void ProbeRulesTests()
    {
        var repeat = new ProbeRepeatCooldown();
        Check(repeat.Allowed("pressure", "probe_stress", "q", 0, 45, 600), "probe pressure first warning is allowed", null);
        repeat.Stamp("pressure", "probe_stress", "q", 0);
        bool suppressed = true;
        for (int pressureTime = 4; pressureTime < 45; pressureTime += 4) suppressed &= !repeat.Allowed("pressure", "probe_stress", "q", pressureTime, 45, 600);
        Check(suppressed, "sustained pressure cannot repeat every four seconds even with one scene", null);
        Check(!repeat.Allowed("other-pressure", "probe_stress", "q", 8, 45, 600), "alternate pressure wording shares the cause cooldown", null);
        Check(repeat.Allowed("heat", "probe_stress", "heat", 8, 45, 600), "a new stress cause can still warn immediately", null);
        Check(repeat.Allowed("pressure", "probe_stress", "q", 45, 45, 600), "pressure can be mentioned after its cooldown", null);
        Check(repeat.Allowed("pressure", "part_lost", "q", 4, 45, 600), "critical event reactions bypass scheduled chatter cooldowns", null);
        repeat.Stamp("turning", "probe_stress", "spin", 0);
        Check(!repeat.Allowed("turning", "probe_stress", "spin", 12, 10, 600) && repeat.Allowed("other-turning", "probe_stress", "spin", 12, 10, 600), "a spin can come back after 10 s, but with other words", null);
        Check(!repeat.Allowed("other-pressure", "probe_stress", "q", 44, 10, 600) && repeat.Allowed("other-pressure", "probe_stress", "q", 45, 10, 600), "pressure still waits 45 s", null);
        foreach (string slow in new[] { "q", "heat", "gforce", "plasma" })
            Check(ProbeRepeatCooldown.CauseGap(slow, 10) == 45 && ProbeRepeatCooldown.CauseGap(slow, 90) == 90 && Array.IndexOf(StressModel.Names, slow) >= 0, "the long gap counts for " + slow, null);
        repeat.Stamp("generic", "probe_stress", "any", 0);
        Check(!repeat.Allowed("generic", "probe_stress", "any", 45, 45, 600) && repeat.Allowed("generic", "probe_stress", "any", 600, 45, 600), "generic stress reassurance uses the longer conversation cooldown", null);
        repeat.Clear();
        Check(repeat.Allowed("pressure", "probe_stress", "q", 4, 45, 600), "vessel reset clears probe repetition cooldowns", null);

        Near(ProbeRules.BeepPitch(0f, false, 1.35f), 1f, 1e-5f, "probe rules: beep pitch 1 at stress 0");
        Near(ProbeRules.BeepPitch(0.8f, false, 1.35f), 1.2f, 1e-5f, "probe rules: beep pitch 1 + 0.25 x stress");
        Near(ProbeRules.BeepPitch(1f, false, 1.2f), 1.2f, 1e-5f, "probe rules: beep pitch capped at probeBeepPitchMax");
        Near(ProbeRules.BeepPitch(5f, false, 9f), 1.25f, 1e-5f, "probe rules: stress above 1 counts as 1");
        Near(ProbeRules.BeepPitch(float.NaN, false, 0.5f), 1f, 1e-5f, "probe rules: NaN stress and a cap below 1 give pitch 1");
        Near(ProbeRules.BeepPitch(1f, true, 1.35f), 0.8f, 1e-5f, "probe rules: drowsy beeps at pitch 0.8");

        Check(ProbeRules.BeepMood("proud", false) == "proud" && ProbeRules.BeepMood("proud", true) == "scared"
              && ProbeRules.BeepMood("", false) == "happy" && ProbeRules.BeepMood("weird", false) == "happy"
              && ProbeRules.BeepMood(null, false) == "happy", "probe rules: beep mood from the row, scared when tense, happy fallback", null);
        Check(ProbeRules.BeepSubtitle("scared") == "[beeps nervously]" && ProbeRules.BeepSubtitle(null) == "[beeps happily]"
              && ProbeRules.BeepSubtitle("bored") == "[beeps flatly]", "probe rules v6: short beep subtitle", ProbeRules.BeepSubtitle("scared"));
        bool allMoodsOk = true;
        foreach (string m in ProbeCores.Moods) if (!PhraseTable.ProbeSubtitleOk(ProbeRules.BeepSubtitle(m))) allMoodsOk = false;
        Check(allMoodsOk && PhraseTable.ProbeSubtitleOk("[beeps excitedly]") && PhraseTable.ProbeSubtitleOk("[beeps a bit louder]")
              && !PhraseTable.ProbeSubtitleOk("[beeps excitedly, then something else]") && !PhraseTable.ProbeSubtitleOk("[happy beeps]")
              && !PhraseTable.ProbeSubtitleOk("[beeps]") && !PhraseTable.ProbeSubtitleOk("[beeps one two three four]")
              && !PhraseTable.ProbeSubtitleOk(null), "probe rules v6: probe subtitles are [beeps] plus 1 to 3 lowercase words", null);

        Check(ProbeRules.SpeakerName("probe", "okto") == "OKTO"
              && ProbeRules.SpeakerName("mc", "hecs") == "MC"
              && ProbeRules.SpeakerName("probe", "snob") == "Probe", "probe rules: subtitle speaker names", null);

        // forced sleep from the core states
        Check(!ProbeRules.ForcedAsleep(new List<int> { 6, 5 }, new List<bool> { false, false }), "probe rules: nominal cores are awake", null);
        Check(ProbeRules.ForcedAsleep(new List<int> { 6, 1 }, new List<bool> { false, false }), "probe rules: a core without power forces sleep", null);
        Check(ProbeRules.ForcedAsleep(new List<int> { 6 }, new List<bool> { true }), "probe rules: a hibernating core forces sleep", null);
        Check(!ProbeRules.ForcedAsleep(null, null) && !ProbeRules.ForcedAsleep(new List<int>(), new List<bool>()), "probe rules: no cores, no forced sleep", null);

        // event plan
        Check(ProbeRules.PlanFor("crew_lost") == ProbeEventPlan.Drop && ProbeRules.PlanFor("signal_lost") == ProbeEventPlan.Drop
              && ProbeRules.PlanFor("vessel_lost") == ProbeEventPlan.Drop
              && ProbeRules.PlanFor("science") == ProbeEventPlan.Radio && ProbeRules.PlanFor("signal_back") == ProbeEventPlan.Radio
              && ProbeRules.PlanFor("touchdown") == ProbeEventPlan.Radio && ProbeRules.PlanFor("burn_soon") == ProbeEventPlan.Radio,
              "probe rules: crew_lost, vessel_lost and signal_lost dropped, the rest radio", null);
        // Only Mission Control and the probe talk in probe mode
        Check(PhraseTable.Roles.Length == 3 && Array.IndexOf(PhraseTable.Roles, "diary") < 0 && Array.IndexOf(PhraseTable.Roles, "flight") < 0 && Array.IndexOf(PhraseTable.Roles, "intern") < 0
              && Array.IndexOf(PhraseTable.Roles, "coffee") < 0 && Array.IndexOf(PhraseTable.Events, "room_chat") < 0
              && Array.IndexOf(PhraseTable.Events, "probe_bet_open") < 0 && PhraseTable.IsProbeEvent("probe_hail"),
              "probe rules v6: no room or diary roles, no room events, probe_hail is a probe event", null);
        Check(Array.IndexOf(PhraseTable.ProbeVariantEvents, "touchdown") >= 0 && Array.IndexOf(PhraseTable.ProbeVariantEvents, "splashdown") >= 0
              && Array.IndexOf(PhraseTable.ProbeVariantEvents, "docked") >= 0 && Array.IndexOf(PhraseTable.ProbeVariantEvents, "burn_soon") >= 0,
              "probe rules v6: touchdown, splashdown, docked and burn_soon have probe variants", null);
        Check(ProbeRules.HailMayStart("orbit", true, false) && !ProbeRules.HailMayStart("orbit", false, false)
              && !ProbeRules.HailMayStart("orbit", true, true) && !ProbeRules.HailMayStart("launch", true, false),
              "probe rules v6: a hail needs the link, an awake probe and a calm phase", null);
        Check(!ProbeRules.HailMayStart("orbit", true, false, true)
              && !ProbeRules.HailMayStart("landed", true, false, true)
              && ProbeRules.HailMayStart("orbit", true, false, false),
              "probe station: self-initiated hails are disabled independently of station style or chatter settings", null);
        bool moodsOk = true;
        foreach (string ev in PhraseTable.ProbeVariantEvents)
        {
            string m = ProbeRules.FallbackMood(ev);
            if (ev == "signal_lost") { if (m != null) moodsOk = false; }
            else if (m == null || Array.IndexOf(ProbeCores.Moods, m) < 0) moodsOk = false;
        }
        Check(moodsOk && ProbeRules.FallbackMood("crew_lost") == null, "probe rules: every probe variant event but signal_lost has a known fallback mood", null);

        // scene shapes and fits, on a parsed table
        List<string> rows = new List<string> {
            "clip_key\tevent\tseverity\tband\trole\tscene\tseq\tgender\tphase\tcause\tcore\tbeep\tspanish\tenglish",
            "pt_a_1\tprobe_chat\tchatter\tcalm\tmc\tpt_a\t1\tm\tany\tany\tokto\t\tHola\tHello little one",
            "pt_a_2\tprobe_chat\tchatter\tcalm\tprobe\tpt_a\t2\tboth\tany\tany\tokto\thappy\t\t[beeps happily]",
            "pt_b_1\tprobe_chat\tchatter\tcalm\tmc\tpt_b\t1\tm\tany\tany\tany\t\tHola\tHello probe",
            "pt_b_2\tprobe_chat\tchatter\tcalm\tprobe\tpt_b\t2\tboth\tany\tany\tany\tscared\t\t[beeps nervously]",
            "ph_a_1\tprobe_hail\tchatter\tcalm\tprobe\tph_a\t1\tboth\tcalm\tany\tany\tcurious\t\t[beeps curiously]",
            "ph_a_2\tprobe_hail\tchatter\tcalm\tmc\tph_a\t2\tm\tcalm\tany\tany\t\tSi\tYes?",
            "td_a_1\ttouchdown\tchatter\tnone\tprobe\ttd_a\t1\tboth\tany\tany\tany\thappy\t\t[beeps with relief]" };
        // The diary role and the long probe subtitles are rejected
        List<string> badErrs = new List<string>();
        PhraseTable.Parse(new List<string> { rows[0],
            "dy_a_1\tprobe_chat\tchatter\tcalm\tdiary\tdy_a\t1\tboth\tany\tany\tany\t\t\tDay 3.",
            "lb_a_1\tprobe_chat\tchatter\tcalm\tprobe\tlb_a\t1\tboth\tany\tany\tany\thappy\t\t[beeps excitedly, then a song]" }, badErrs);
        Check(badErrs.Count == 2, "probe rules v6: diary role and long probe subtitle rejected", string.Join(" | ", badErrs.ToArray()));

        // Probe and crew in the cabin (probe_crew). Probe and crew rows, never MC. A probe scene, so the crew
        // pickers skip it, and it is found by its event like the probe events.
        List<string> pcErr = new List<string>();
        PhraseTable pct = PhraseTable.Parse(new List<string> { rows[0],
            "pc_a_1\tprobe_crew\tchatter\tcalm\tprobe\tpc_a\t1\tboth\tcalm\tany\tany\tproud\t\t[beeps with a report]",
            "pc_a_2\tprobe_crew\tchatter\tcalm\tcrew\tpc_a\t2\tboth\tcalm\tany\tany\t\tBuenos datos\tGood data." }, pcErr);
        PhraseScene pcs = pcErr.Count == 0 && pct.Scenes.Count == 1 ? pct.Scenes[0] : null;
        Check(pcs != null && pcs.IsProbe && pcs.CrewLines == 1 && !pcs.IsIntercom,
              "0.6.0 probe_crew: probe plus crew parses, is a probe scene, not an intercom scene", string.Join(" | ", pcErr.ToArray()));
        Check(pcs != null && pct.ProbeScenesFor("probe_crew", "okto", "orbit", false, null).Count == 1
              && pct.ProbeScenesFor("probe_crew", "okto", "ascent", false, null).Count == 0,
              "0.6.0 probe_crew: found by its event, only in its phase", null);
        List<string> pcBad = new List<string>();
        PhraseTable.Parse(new List<string> { rows[0],
            "pc_b_1\tprobe_crew\tchatter\tcalm\tmc\tpc_b\t1\tm\tcalm\tany\tany\t\tHola\tHello." }, pcBad);
        Check(pcBad.Count == 1 && pcBad[0].Contains("cannot have mc rows"), "0.6.0 probe_crew: an mc row is rejected",
              string.Join(" | ", pcBad.ToArray()));
        Check(!PhraseTable.IsProbeEvent("probe_crew") && PhraseTable.IsProbeCrewEvent("probe_crew"),
              "0.6.0 probe_crew: not a probe mode event", null);
        List<string> errs = new List<string>();
        PhraseTable t = PhraseTable.Parse(rows, errs);
        Check(errs.Count == 0, "probe rules: test probe table parses", string.Join(" | ", errs.ToArray()));
        if (errs.Count == 0)
        {
            PhraseScene pa = null, rm = null, td = null;
            foreach (PhraseScene sc in t.Scenes)
            {
                if (sc.Id == "pt_a") pa = sc; else if (sc.Id == "ph_a") rm = sc; else if (sc.Id == "td_a") td = sc;
            }
            ProbeShape sa = ProbeRules.ShapeOf(pa), sr = ProbeRules.ShapeOf(rm);
            Check(sa.mc == 1 && sa.probe == 1 && sa.NeedsSignal, "probe rules: pet talk shape", null);
            Check(sr.mc == 1 && sr.probe == 1 && ProbeRules.StartsWithProbe(rm.Lines) && !ProbeRules.StartsWithProbe(pa.Lines)
                  && !ProbeRules.StartsWithProbe(null) && rm.IsProbe, "probe rules v6: a hail scene starts with the probe", null);
            Check(td != null && td.IsProbe && PhraseTable.IsProbeScene(td), "probe rules v6: a touchdown row with a probe role is a probe scene", null);
            Check(ProbeRules.SceneFits(sa, false, true) && !ProbeRules.SceneFits(sa, true, true)
                  && !ProbeRules.SceneFits(sa, false, false), "probe rules: pet talk needs an awake probe and the link", null);
            ProbeShape crew = default(ProbeShape); crew.crew = 1;
            Check(!ProbeRules.SceneFits(crew, false, true), "probe rules: crew rows never fit", null);

            // weighted pick: exact core about twice as often as core any
            List<PhraseScene> pool = t.ProbeScenesFor("probe_chat", "okto", "orbit", false, null);
            Check(pool.Count == 2 && t.ProbeScenesFor("probe_chat", "hecs", "orbit", false, null).Count == 1,
                  "probe rules: pool holds exact-core and core-any scenes", pool.Count.ToString());
            Check(ProbeRules.CoreWeight("okto", "okto") == 2 && ProbeRules.CoreWeight("any", "okto") == 1 && ProbeRules.CoreWeight("hecs", "okto") == 1,
                  "probe rules: core weights", null);
            Random rng = new Random(7);
            int exact = 0, n = 6000;
            for (int i = 0; i < n; i++) if (ProbeRules.PickWeighted(pool, "okto", rng, null).Id == "pt_a") exact++;
            double frac = exact / (double)n;
            Check(Math.Abs(frac - 2.0 / 3.0) < 0.03, "probe rules: exact core picked about 2 of 3 times", frac.ToString("0.000"));
            bool avoids = true;
            for (int i = 0; i < 200; i++) if (ProbeRules.PickWeighted(pool, "okto", rng, "pt_a").Id != "pt_b") avoids = false;
            Check(avoids, "probe rules: the last scene is avoided when there is another", null);
            Check(ProbeRules.PickWeighted(new List<PhraseScene>(), "okto", rng, null) == null && ProbeRules.PickWeighted(null, "okto", rng, null) == null
                  && ProbeRules.PickWeighted(new List<PhraseScene> { pa }, "okto", rng, "pt_a") == pa,
                  "probe rules: empty pool gives null, a single scene is always picked", null);
        }
    }

    // The C# probe beep synth must give the same samples as audio/build_clips.py
    static void ProbeSynthTests()
    {
        string here = System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
        string refPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(here, "../../tests/probe_reference.tsv"));
        string coresPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(here, "../../audio/probe/cores.tsv"));
        Dictionary<string, ProbeVoiceSpec> stock = new Dictionary<string, ProbeVoiceSpec>();
        foreach (ProbeVoiceSpec v in ProbeVoiceSpec.Stock()) stock[v.Name] = v;

        // the stock voices in C# hold the same values as audio/probe/cores.tsv
        {
            int same = 0, rows = 0;
            string bad = null;
            foreach (string raw in System.IO.File.ReadAllLines(coresPath))
            {
                if (raw.Trim().Length == 0 || raw.TrimStart().StartsWith("#") || raw.StartsWith("key\t")) continue;
                string[] f = raw.Split('\t');
                rows++;
                ProbeVoiceSpec v;
                if (f.Length == 5 && stock.TryGetValue(f[0].Trim(), out v)
                    && Math.Abs(v.BaseHz - double.Parse(f[1], System.Globalization.CultureInfo.InvariantCulture)) < 1e-9
                    && v.Wave == f[2].Trim() && v.Rhythm == f[3].Trim()
                    && Math.Abs(v.Glide - double.Parse(f[4], System.Globalization.CultureInfo.InvariantCulture)) < 1e-9) same++;
                else if (bad == null) bad = raw;
            }
            Check(rows == ProbeCores.Keys.Length && same == rows && stock.Count == rows,
                  "probe synth: ProbeVoiceSpec.Stock matches audio/probe/cores.tsv", bad ?? (same + "/" + rows));
        }

        // every stock clip against the Python fingerprint (midpoint jitter on both sides)
        {
            int clips = 0, lenOk = 0, ptsOk = 0;
            double worst = 0.0, worstRms = 0.0;
            string first = null;
            foreach (string raw in System.IO.File.ReadAllLines(refPath))
            {
                if (raw.StartsWith("#") || raw.Trim().Length == 0 || raw.StartsWith("core\t")) continue;
                string[] f = raw.Split('\t');
                clips++;
                ProbeVoiceSpec v = stock[f[0]];
                int variant = int.Parse(f[2]);
                int n = int.Parse(f[3]);
                double rms = double.Parse(f[4], System.Globalization.CultureInfo.InvariantCulture);
                double[] y = ProbeSynth.Normalize(ProbeSynth.Beep(v, f[1], variant, null), ProbeSynth.TargetRmsDb);
                if (y.Length != n) { if (first == null) first = f[0] + "/" + f[1] + "/" + variant + " length " + y.Length + " vs " + n; continue; }
                lenOk++;
                int pts = f.Length - 5;
                double clipWorst = 0.0;
                for (int k = 0; k < pts; k++)
                {
                    double want = double.Parse(f[5 + k], System.Globalization.CultureInfo.InvariantCulture);
                    double got = y[(long)k * (n - 1) / (pts - 1)];
                    clipWorst = Math.Max(clipWorst, Math.Abs(got - want));
                }
                worst = Math.Max(worst, clipWorst);
                worstRms = Math.Max(worstRms, Math.Abs(ProbeSynth.GatedRmsDb(y) - rms));
                if (clipWorst < 1e-6) ptsOk++;
                else if (first == null) first = f[0] + "/" + f[1] + "/" + variant + " off by " + clipWorst.ToString("E2");
            }
            Check(clips == ProbeCores.Keys.Length * ProbeCores.Moods.Length * ProbeSynth.VariantsPerMood && lenOk == clips && ptsOk == clips && worstRms < 1e-4,
                  "probe synth: all " + clips + " stock clips match build_clips.py (length, 48 samples within 1e-6, gated RMS)",
                  first ?? ("max sample error " + worst.ToString("E2") + ", RMS " + worstRms.ToString("E2") + " dB"));
        }

        // with a real random jitter: loudness and peak stay in the build contract, the length stays near the reference
        {
            Random rng = new Random(7);
            ProbeSynth.Uniform u = (a, b) => a + (b - a) * rng.NextDouble();
            ProbeVoiceSpec custom = new ProbeVoiceSpec("test", 1600, "fm", "stutter", 0.8);
            int bad = 0, total = 0;
            double peakMax = 0.0;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            foreach (string mood in ProbeCores.Moods)
                for (int i = 0; i < ProbeSynth.VariantsPerMood; i++)
                {
                    float[] y = ProbeSynth.Render(custom, mood, i, u);
                    double[] d = new double[y.Length];
                    double pk = 0.0;
                    for (int k = 0; k < y.Length; k++) { d[k] = y[k]; pk = Math.Max(pk, Math.Abs(y[k])); }
                    peakMax = Math.Max(peakMax, pk);
                    total++;
                    double sec = y.Length / (double)ProbeSynth.SampleRate;
                    if (Math.Abs(ProbeSynth.GatedRmsDb(d) - ProbeSynth.TargetRmsDb) > 1.0 || 20 * Math.Log10(pk) > -1.0 || sec < 0.08 || sec > 1.8) bad++;
                }
            sw.Stop();
            Check(bad == 0 && total == 21, "probe synth: a custom voice with real jitter gives 21 clips at -22 dB RMS +-1, peak under -1 dBFS, 0.08 to 1.8 s",
                  bad + " bad, peak " + (20 * Math.Log10(peakMax)).ToString("0.00") + " dBFS");
            // informational: how long one voice takes here (not the game's Mono)
            Check(true, "probe synth: 21 clips of one voice rendered", sw.ElapsedMilliseconds + " ms on this machine");
        }

        // extras and mood patterns of a voice's own
        {
            ProbeVoiceSpec baseV = ProbeVoiceSpec.Stock()[1];   // okto: triangle, swing
            int baseLen = ProbeSynth.Beep(baseV, "happy", 0, null).Length;
            ProbeVoiceSpec fast = baseV.Clone("fast"); fast.Speed = 2.0;
            ProbeVoiceSpec slow = baseV.Clone("slow"); slow.Speed = 0.5;
            int fastLen = ProbeSynth.Beep(fast, "happy", 0, null).Length, slowLen = ProbeSynth.Beep(slow, "happy", 0, null).Length;
            Check(Math.Abs(fastLen - baseLen / 2.0) < 20 && Math.Abs(slowLen - baseLen * 2.0) < 20,
                  "probe voice: speed 2 halves the phrase, 0.5 doubles it", baseLen + " / " + fastLen + " / " + slowLen);
            bool allDiffer = true;
            string which = null;
            ProbeVoiceSpec[] extras = { baseV.Clone("a"), baseV.Clone("b"), baseV.Clone("c") };
            extras[0].Spread = 1.5; extras[1].Vibrato = 0.5; extras[2].Buzz = 0.8;
            double[] plain = ProbeSynth.Beep(baseV, "curious", 0, null);
            for (int k = 0; k < extras.Length; k++)
            {
                double[] y = ProbeSynth.Beep(extras[k], "curious", 0, null);
                double diff = 0.0;
                for (int i = 0; i < Math.Min(y.Length, plain.Length); i++) diff = Math.Max(diff, Math.Abs(y[i] - plain[i]));
                if (diff < 0.05) { allDiffer = false; which = "extra " + k; }
                if (extras[k].Signature() == baseV.Signature()) { allDiffer = false; which = "signature " + k; }
            }
            Check(allDiffer, "probe voice: note jumps, vibrato and grit each change the sound and the signature", which);

            List<string> e = new List<string>();
            ProbeMoodSpec m = ProbeMoodSpec.FromValues(new Dictionary<string, string> { { "name", "Happy" }, { "length", "0.05" }, { "gap", "0.02" }, { "rhythm", "false" } },
                                                       new List<string> { "0>3 5 rest:0.1 7>12:0.2@0.8" }, "t", e);
            Check(e.Count == 0 && m != null && m.Name == "happy" && !m.UseRhythm && m.Variants.Count == 1 && m.Variants[0].Count == 3
                  && m.Variants[0][0].st1 == 3.0 && m.Variants[0][1].st0 == 5.0 && m.Variants[0][1].st1 == 5.0
                  && Math.Abs(m.Variants[0][1].gap - 0.12) < 1e-9 && m.Variants[0][2].dur == 0.2 && m.Variants[0][2].amp == 0.8
                  && m.Variants[0][0].dur == 0.05,
                  "probe mood: notes parse (glide, flat note, rest, length, level, mood defaults)", string.Join("; ", e.ToArray()));
            List<ProbeNote> v1 = m.NotesFor(1), v2 = m.NotesFor(2);
            Check(v1[0].st0 == 2.0 && v2[0].st0 == -2.0 && v1[v1.Count - 1].gap == 0.0, "probe mood: one notes line gives variants at 0, +2 and -2, no pause after the last note", null);
            ProbeMoodSpec m3 = ProbeMoodSpec.FromValues(new Dictionary<string, string> { { "name", "scared" } }, new List<string> { "0 1", "5 6 7", "-3" }, "t", null);
            Check(m3 != null && m3.NotesFor(0).Count == 2 && m3.NotesFor(1).Count == 3 && m3.NotesFor(2)[0].st0 == -3.0,
                  "probe mood: three notes lines are three variants, not transposed", null);
            List<string> eb = new List<string>();
            ProbeMoodSpec bad = ProbeMoodSpec.FromValues(new Dictionary<string, string> { { "name", "happy" } }, new List<string> { "0 x 99 1:5 2@3 rest:0.1x" }, "t", eb);
            Check(bad != null && bad.Variants[0].Count == 1 && eb.Count == 5, "probe mood: each bad note is reported and left out", eb.Count + ": " + string.Join("; ", eb.ToArray()));
            List<string> en = new List<string>();
            Check(ProbeMoodSpec.FromValues(new Dictionary<string, string> { { "name", "angry" } }, new List<string> { "0" }, "t", en) == null && en.Count == 1
                  && ProbeMoodSpec.FromValues(new Dictionary<string, string> { { "name", "happy" } }, new List<string> { "x" }, "t", en) == null,
                  "probe mood: an unknown mood or a mood without notes is rejected", null);

            ProbeVoiceSpec own = baseV.Clone("own");
            own.SetMood(m);
            double[] ownHappy = ProbeSynth.Beep(own, "happy", 0, null), ownSad = ProbeSynth.Beep(own, "sleepy", 0, null);
            double[] stockSad = ProbeSynth.Beep(baseV, "sleepy", 0, null);
            bool sadSame = ownSad.Length == stockSad.Length;
            for (int i = 0; sadSame && i < ownSad.Length; i++) sadSame = ownSad[i] == stockSad[i];
            int expect = (int)(0.05 * ProbeSynth.SampleRate) + (int)Math.Round(0.12 * ProbeSynth.SampleRate) + (int)(0.05 * ProbeSynth.SampleRate)
                         + (int)Math.Round(0.02 * ProbeSynth.SampleRate) + (int)(0.2 * ProbeSynth.SampleRate);
            Check(Math.Abs(ownHappy.Length - expect) <= 3 && sadSame && own.Signature() != baseV.Signature() && own.Clone("x").Moods.Count == 1,
                  "probe mood: an own mood replaces only that mood, it is in the signature and copies keep it", ownHappy.Length + " vs " + expect);
            float[] r = ProbeSynth.Render(own, "happy", 0, null);
            double pk = 0.0;
            foreach (float f in r) pk = Math.Max(pk, Math.Abs(f));
            Check(r.Length > 0 && 20 * Math.Log10(pk) <= -1.0, "probe mood: an own mood renders under the peak limit", (20 * Math.Log10(pk)).ToString("0.00"));
            var ev = new Dictionary<string, string>();
            foreach (var kv in own.ToValues()) ev[kv.Key] = kv.Value;
            ProbeVoiceSpec rt = ProbeVoiceSpec.FromValues(ev, null);
            var mv = new Dictionary<string, string>();
            foreach (var kv in m.ToValues()) mv[kv.Key] = kv.Value;
            rt.SetMood(ProbeMoodSpec.FromValues(mv, m.Notes, rt.Name, null));
            ProbeVoiceSpec ex = baseV.Clone("ex"); ex.Speed = 1.35; ex.Vibrato = 0.2; ex.Buzz = 0.1; ex.Spread = 0.75;
            var xv = new Dictionary<string, string>();
            foreach (var kv in ex.ToValues()) xv[kv.Key] = kv.Value;
            Check(rt.SameSound(own) && ProbeVoiceSpec.FromValues(xv, null).SameSound(ex),
                  "probe voice: extras and moods survive the settings round trip", null);
        }

        // registry and the pick per vessel
        {
            ProbeVoiceSpec cfgVoice = new ProbeVoiceSpec("modcore", 610, "saw", "even", 0.2);
            ProbeVoiceSpec cfgOkto = new ProbeVoiceSpec("okto", 900, "triangle", "swing", 0.35);   // a mod changes OKTO
            ProbeVoiceSpec mine = new ProbeVoiceSpec("custom1", 1500, "fm", "lazy", 0.5);
            ProbeVoiceRegistry reg = ProbeVoiceRegistry.Build(new[] { cfgVoice, cfgOkto }, new[] { mine });
            Check(reg.Get("OKTO ") == cfgOkto && reg.SourceOf("okto") == ProbeVoiceSource.Config && reg.SourceOf("custom1") == ProbeVoiceSource.Settings
                  && reg.Names.Count == 12 && reg.Names[0] == ProbeCores.Stayputnik && reg.Names[10] == "modcore" && reg.Names[11] == "custom1",
                  "probe voice: registry order stock, GameData, settings, a later voice replaces one with the same name", string.Join(" ", new List<string>(reg.Names).ToArray()));
            Check(!reg.UsesStockClips(cfgOkto) && reg.UsesStockClips(reg.Get("hecs")) && !reg.UsesStockClips(mine)
                  && reg.UsesStockClips(reg.Get("hecs").Clone(null)),
                  "probe voice: only a voice that sounds like its stock voice uses the prebuilt clips", null);
            Check(reg.FreeName("custom") == "custom2" && reg.Cycle("custom1", 1) == ProbeCores.Stayputnik && reg.Cycle(ProbeCores.Stayputnik, -1) == "custom1",
                  "probe voice: free name and cycling wrap around", null);

            ProbeVoicePick.Why why;
            int at;
            var parts = new List<ProbeCorePart> {
                new ProbeCorePart("probeCoreOcto.v2", null, 0),
                new ProbeCorePart("modProbe", "modcore", 0),
                new ProbeCorePart("otherMod", "custom1", 5),
                new ProbeCorePart("probeCoreHex.v2", null, 0) };
            ProbeVoiceSpec r1 = ProbeVoicePick.Resolve(parts, null, reg, out at, out why);
            Check(r1 == mine && at == 2 && why == ProbeVoicePick.Why.Module, "probe voice: the module voice with the highest priority wins over stock parts", r1 != null ? r1.Name : "null");
            var player = new Dictionary<string, string> { { ProbeCores.Normalise("probeCoreHex.v2"), "modcore" } };
            ProbeVoiceSpec r2 = ProbeVoicePick.Resolve(parts, player, reg, out at, out why);
            Check(r2 == cfgVoice && at == 3 && why == ProbeVoicePick.Why.Player, "probe voice: a voice the player gave a part wins over modules", r2 != null ? r2.Name : "null");
            var tie = new List<ProbeCorePart> { new ProbeCorePart("a", "modcore", 1), new ProbeCorePart("b", "custom1", 1) };
            Check(ProbeVoicePick.Resolve(tie, null, reg, out at, out why) == cfgVoice && at == 0, "probe voice: equal priority, the root-most core wins", null);
            var stockOnly = new List<ProbeCorePart> { new ProbeCorePart("someModCore", "nosuchvoice", 9), new ProbeCorePart("probeCoreOcto.v2", null, 0) };
            Check(ProbeVoicePick.Resolve(stockOnly, new Dictionary<string, string> { { "someModCore".ToLowerInvariant(), "missing" } }, reg, out at, out why) == cfgOkto
                  && at == 1 && why == ProbeVoicePick.Why.StockPart,
                  "probe voice: unknown voice names are skipped, then the first stock part decides", null);
            // Patches/Lonapse_StockCores.cfg: a stock core with its own voice from the patch (priority -1)
            var patched = new List<ProbeCorePart> { new ProbeCorePart("probeCoreOcto.v2", "okto", -1), new ProbeCorePart("modProbe", "modcore", 0) };
            ProbeVoiceSpec pm = ProbeVoicePick.Resolve(patched, null, reg, out at, out why);
            ProbeVoiceSpec ps = ProbeVoicePick.Resolve(new List<ProbeCorePart> { new ProbeCorePart("probeCoreOcto.v2", "okto", -1) }, null, reg, out at, out why);
            Check(pm == cfgVoice && ps == cfgOkto && why == ProbeVoicePick.Why.StockPart,
                  "probe voice: a patched stock core still says stock, and a modded core with priority 0 still wins over it", pm != null ? pm.Name : "null");
            {
                // every part in the patch is a known stock core and gets its own stock voice
                string cfgPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(here, "../../GameData/Lonapse/Patches/Lonapse_StockCores.cfg"));
                string cfg = System.IO.File.ReadAllText(cfgPath);
                var badPatch = new List<string>();
                int patchedParts = 0;
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(cfg,
                         @"@PART\[([^\]]+)\][^\n]*\n\{\s*MODULE\s*\{\s*name = ModuleLonapse\s*\n\s*voice = ([a-z0-9]+)\s*\n\s*priority = (-?[0-9]+)\s*\n\s*\}"))
                    foreach (string pn in m.Groups[1].Value.Split('|'))
                    {
                        patchedParts++;
                        if (!ProbeCores.IsKnown(pn) || ProbeCores.KeyFor(pn) != m.Groups[2].Value) badPatch.Add(pn + " = " + m.Groups[2].Value);
                        if (m.Groups[3].Value != "-1") badPatch.Add(pn + " priority " + m.Groups[3].Value);
                    }
                Check(badPatch.Count == 0 && patchedParts == 17, "probe voice: the MM patch gives all " + patchedParts + " stock cores their own voice at priority -1",
                      string.Join(" ; ", badPatch.ToArray()));
            }
            ProbeVoiceSpec g = ProbeVoicePick.Resolve(new List<ProbeCorePart> { new ProbeCorePart("x", null, 0) }, null, reg, out at, out why);
            Check(g != null && g.Name == ProbeCores.Generic && at == 0 && why == ProbeVoicePick.Why.Generic
                  && ProbeVoicePick.Resolve(new List<ProbeCorePart>(), null, reg, out at, out why) == null && at == -1,
                  "probe voice: an unknown core gets generic, no core gives null", null);
            // ModuleLonapse displayName: two parts share one voice and keep their own subtitle name
            var named = new List<ProbeCorePart> {
                new ProbeCorePart("nfexSTP", "modcore", 1, " STP "),
                new ProbeCorePart("nfexPLTO", "modcore", 0, "PLTO"),
                new ProbeCorePart("probeCoreOcto.v2", null, 0, "   ") };
            ProbeVoiceSpec n1 = ProbeVoicePick.Resolve(named, null, reg, out at, out why);
            Check(n1 == cfgVoice && ProbeVoicePick.ModuleName(named, at) == "STP",
                  "probe voice: the deciding part's module displayName is the subtitle name, trimmed", ProbeVoicePick.ModuleName(named, at));
            var plto = new List<ProbeCorePart> { named[1] };
            Check(ProbeVoicePick.Resolve(plto, null, reg, out at, out why) == cfgVoice && ProbeVoicePick.ModuleName(plto, at) == "PLTO",
                  "probe voice: another part with the same voice has its own name", null);
            var plPick = new Dictionary<string, string> { { ProbeCores.Normalise("nfexPLTO"), "hecs" } };
            Check(ProbeVoicePick.Resolve(plto, plPick, reg, out at, out why).Name == "hecs" && why == ProbeVoicePick.Why.Player
                  && ProbeVoicePick.ModuleName(plto, at) == "PLTO",
                  "probe voice: the part name stays when the player picks another voice", null);
            Check(ProbeVoicePick.ModuleName(named, 2) == null && ProbeVoicePick.ModuleName(parts, 0) == null
                  && ProbeVoicePick.ModuleName(named, -1) == null && ProbeVoicePick.ModuleName(named, 9) == null && ProbeVoicePick.ModuleName(null, 0) == null,
                  "probe voice: no, blank or out of range module name gives null", null);
            // a voice written to the settings reads back the same
            var vals = new Dictionary<string, string>();
            foreach (var kv in mine.ToValues()) vals[kv.Key] = kv.Value;
            List<string> er = new List<string>();
            ProbeVoiceSpec back = ProbeVoiceSpec.FromValues(vals, er);
            Check(er.Count == 0 && back != null && back.SameSound(mine) && back.Name == mine.Name && back.Lines == mine.Lines && back.DisplayName == mine.DisplayName,
                  "probe voice: ToValues and FromValues round trip", string.Join("; ", er.ToArray()));
            Settings st = new Settings();
            st.probeVoices.Add(new ProbeVoiceSpec("dup", 500, "sine", "even", 0));
            ProbeVoiceSpec last = new ProbeVoiceSpec("dup", 700, "sine", "even", 0);
            st.probeVoices.Add(last);
            st.probeVoices.Add(null);
            st.Clamp();
            Check(st.probeVoices.Count == 1 && st.probeVoices[0] == last && st.SettingsVoice("dup") == last, "probe voice: Settings.Clamp keeps the last voice per name", st.probeVoices.Count.ToString());
        }

        // voice values from a config node or the settings
        {
            List<string> e = new List<string>();
            ProbeVoiceSpec v = ProbeVoiceSpec.FromValues(new Dictionary<string, string> {
                { "name", " MyProbe " }, { "displayName", "Kerbalism Core" }, { "lines", "OKTO" },
                { "baseHz", "760.5" }, { "wave", "FM" }, { "rhythm", "swing" }, { "glide", "0.4" } }, e);
            Check(e.Count == 0 && v != null && v.Name == "myprobe" && v.DisplayName == "Kerbalism Core" && v.Lines == "okto"
                  && Math.Abs(v.BaseHz - 760.5) < 1e-9 && v.Wave == "fm" && v.Rhythm == "swing" && Math.Abs(v.Glide - 0.4) < 1e-9,
                  "probe voice: values parse, case and spaces ignored, invariant decimal point", string.Join("; ", e.ToArray()));
            List<string> e2 = new List<string>();
            ProbeVoiceSpec w = ProbeVoiceSpec.FromValues(new Dictionary<string, string> {
                { "name", "bad" }, { "lines", "mycore" }, { "baseHz", "90" }, { "wave", "noise" }, { "rhythm", "fast" }, { "glide", "2" } }, e2);
            ProbeVoiceSpec def = new ProbeVoiceSpec();
            Check(e2.Count == 5 && w != null && w.Lines == ProbeCores.Generic && w.BaseHz == def.BaseHz && w.Wave == def.Wave
                  && w.Rhythm == def.Rhythm && w.Glide == def.Glide,
                  "probe voice: each bad value is reported and keeps its default", e2.Count + " errors");
            ProbeVoiceSpec okt = ProbeVoiceSpec.FromValues(new Dictionary<string, string> { { "name", "okto" }, { "baseHz", "900" } }, null);
            Check(okt != null && okt.Lines == "okto" && okt.DisplayName == "OKTO", "probe voice: a voice named after a stock core keeps its lines and name", okt != null ? okt.Lines : "null");
            List<string> e3 = new List<string>();
            Check(ProbeVoiceSpec.FromValues(new Dictionary<string, string> { { "wave", "sine" } }, e3) == null && e3.Count == 1,
                  "probe voice: a voice without a name is rejected", null);
        }
    }

    static void ProbeCoreTests()
    {
        string[,] stock =
        {
            { "probeCoreSphere", "stayputnik" }, { "probeCoreSphere_v2", "stayputnik" }, { "probeCoreCube", "qbe" },
            { "probeCoreOcto", "okto" }, { "probeCoreOcto_v2", "okto" }, { "probeCoreOcto2", "okto" }, { "probeCoreOcto2_v2", "okto" },
            { "probeCoreHex", "hecs" }, { "probeCoreHex_v2", "hecs" }, { "HECS2_ProbeCore", "hecs" },
            { "roverBody", "rovemate" }, { "roverBody_v2", "rovemate" },
            { "probeStackSmall", "snob" }, { "probeStackLarge", "snob" }, { "mk2DroneCore", "mk2drone" }, { "MpoProbe", "mpo" }, { "MtmStage", "mtm" },
        };
        string bad = "";
        for (int i = 0; i < stock.GetLength(0); i++)
        {
            string n = stock[i, 0], want = stock[i, 1];
            if (ProbeCores.KeyFor(n) != want) bad += n + "=" + ProbeCores.KeyFor(n) + " ";
            string dotted = n.Replace('_', '.');
            if (ProbeCores.KeyFor(dotted) != want) bad += dotted + "=" + ProbeCores.KeyFor(dotted) + " ";
            if (ProbeCores.KeyFor(n.ToUpperInvariant()) != want) bad += n.ToUpperInvariant() + " ";
            if (!ProbeCores.IsKnown(dotted)) bad += "!known " + dotted + " ";
        }
        Check(bad == "", "probe: KeyFor maps every stock core in the '_' and '.' forms", bad == "" ? stock.GetLength(0) + " names" : bad);
        Check(ProbeCores.KeyFor("mk1pod_v2") == "generic" && ProbeCores.KeyFor(null) == "generic" && ProbeCores.KeyFor("") == "generic"
              && ProbeCores.KeyFor("  probeCoreOcto.v2 ") == "okto", "probe: unknown, null and empty names are generic, whitespace trimmed", null);

        Check(ProbeCores.Pick(null) == null && ProbeCores.Pick(new List<string>()) == null, "probe: Pick of no cores is null", null);
        Check(ProbeCores.Pick(new List<string> { "someModCore", "probeCoreHex.v2", "probeCoreOcto" }) == "hecs",
              "probe: Pick skips unknown cores and takes the root-most known one", ProbeCores.Pick(new List<string> { "someModCore", "probeCoreHex.v2", "probeCoreOcto" }));
        Check(ProbeCores.Pick(new List<string> { "roverBody.v2", "probeCoreSphere" }) == "rovemate", "probe: Pick takes the root core first", null);
        Check(ProbeCores.Pick(new List<string> { "someModCore", null }) == "generic", "probe: Pick of only unknown cores is generic", null);

        string[] f = ProbeCores.Folders();
        bool shape = f.Length == 70 && f[0] == "beeps/probe_stayputnik_happy" && f[6] == "beeps/probe_stayputnik_bored"
                     && f[69] == "beeps/probe_generic_bored" && new HashSet<string>(f).Count == 70;
        Check(shape && ProbeCores.Keys.Length == 10 && ProbeCores.Moods.Length == 7, "probe: Folders is 10 cores x 7 moods", f.Length + " folders");
        Check(ProbeCores.DisplayName("okto") == "OKTO" && ProbeCores.DisplayName("hecs") == "HECS" && ProbeCores.DisplayName("rovemate") == "RoveMate"
              && ProbeCores.DisplayName("stayputnik") == "Stayputnik" && ProbeCores.DisplayName("snob") == "Probe" && ProbeCores.DisplayName("generic") == "Probe"
              && ProbeCores.DisplayName("qbe") == "QBE" && ProbeCores.DisplayName("mk2drone") == "Drone Core"
              && ProbeCores.DisplayName("mpo") == "MPO" && ProbeCores.DisplayName("mtm") == "MTM"
              && ProbeCores.DisplayName(null) == "Probe", "probe: display names", null);
        {
            bool own = true;
            foreach (string k in ProbeCores.Keys) own &= ProbeCores.DefaultLines(k) == k;
            Check(own && ProbeCores.BorrowGenericLines.Length == 0, "probe: every stock core uses its own lines", null);
        }
        {
            bool stockOk = true;
            foreach (ProbeVoiceSpec v in ProbeVoiceSpec.Stock()) stockOk &= v.Lines == ProbeCores.DefaultLines(v.Name);
            var vals = new Dictionary<string, string> { { "name", "qbe" }, { "baseHz", "1500" } };
            ProbeVoiceSpec cfgQbe = ProbeVoiceSpec.FromValues(vals, new List<string>());
            Check(stockOk && cfgQbe != null && cfgQbe.Lines == "qbe" && cfgQbe.DisplayName == "QBE",
                  "probe: stock voices and a config voice named qbe use DefaultLines and the core's display name", null);
        }

        ProbeSleep sl = new ProbeSleep();
        const float dr = 0.15f, sp = 0.03f;
        bool a1 = sl.Update(0.5, dr, sp) == ProbeSleepState.Awake;
        bool d1 = sl.Update(0.14, dr, sp) == ProbeSleepState.Drowsy;
        bool d2 = sl.Update(0.17, dr, sp) == ProbeSleepState.Drowsy;    // inside the margin: still drowsy
        bool a2 = sl.Update(0.21, dr, sp) == ProbeSleepState.Awake;     // above 0.15 + 0.05
        Check(a1 && d1 && d2 && a2, "probe sleep: drowsy below 0.15, awake again only above 0.20", null);
        bool z1 = sl.Update(0.02, dr, sp) == ProbeSleepState.Asleep;    // straight from awake to asleep
        bool z2 = sl.Update(0.10, dr, sp) == ProbeSleepState.Asleep && sl.Update(0.19, dr, sp) == ProbeSleepState.Asleep;
        bool z3 = sl.Update(0.25, dr, sp) == ProbeSleepState.Awake;
        Check(z1 && z2 && z3, "probe sleep: asleep below 0.03 stays asleep until the charge passes 0.20", null);
        sl.Update(0.12, dr, sp);
        bool z4 = sl.Update(0.01, dr, sp) == ProbeSleepState.Asleep && sl.Asleep && !sl.Drowsy;
        Check(z4, "probe sleep: drowsy falls asleep below 0.03", null);
        sl.Reset();
        bool f1 = sl.Update(0.9, dr, sp, ProbeCores.WakeMargin, true) == ProbeSleepState.Asleep;
        bool f2 = sl.Update(0.9, dr, sp, ProbeCores.WakeMargin, false) == ProbeSleepState.Awake;
        Check(f1 && f2, "probe sleep: forced sleep (no power, hibernating) is asleep at once and wakes when lifted", null);
        sl.Reset();
        Check(sl.Update(double.NaN, dr, sp) == ProbeSleepState.Awake, "probe sleep: NaN charge counts as full", null);

        FlightSample fs = new FlightSample();
        Check(fs.probeCoreKey == null && !fs.probeAsleep, "probe: FlightSample defaults mean no probe", null);

        LinesetTests();
    }

    static void LinesetTests()
    {
        ProbeCores.ClearLinesets();
        var errs = new List<string>();
        Check(ProbeCores.RegisterLineset(new Dictionary<string, string> { { "name", " My_Probe2 " }, { "displayName", " Pip " } }, errs)
              && errs.Count == 0 && ProbeCores.IsLineset("my_probe2") && ProbeCores.DisplayName("my_probe2") == "Pip",
              "lineset: a node registers a lowercase id with its display name", string.Join(" ; ", errs.ToArray()));
        errs.Clear();
        bool noName = !ProbeCores.RegisterLineset(new Dictionary<string, string>(), errs);
        bool badChars = !ProbeCores.RegisterLineset(new Dictionary<string, string> { { "name", "my probe" } }, errs);
        bool stockClash = !ProbeCores.RegisterLineset(new Dictionary<string, string> { { "name", "okto" } }, errs);
        bool anyClash = !ProbeCores.RegisterLineset(new Dictionary<string, string> { { "name", "any" } }, errs);
        bool tooLong = !ProbeCores.RegisterLineset(new Dictionary<string, string> { { "name", new string('a', 33) } }, errs);
        bool twice = !ProbeCores.RegisterLineset(new Dictionary<string, string> { { "name", "my_probe2" }, { "displayName", "Other" } }, errs);
        Check(noName && badChars && stockClash && anyClash && tooLong && twice && errs.Count == 6 && ProbeCores.DisplayName("my_probe2") == "Pip",
              "lineset: no name, bad characters, a stock key, any, a long id and a double id are refused", errs.Count.ToString());
        ProbeCores.RegisterLineset(new Dictionary<string, string> { { "name", "aaa" } }, null);
        string[] keys = ProbeCores.LinesKeys();
        Check(keys.Length == ProbeCores.Keys.Length + 2 && keys[0] == ProbeCores.Keys[0] && keys[ProbeCores.Keys.Length] == "aaa"
              && keys[keys.Length - 1] == "my_probe2" && ProbeCores.DisplayName("aaa") == "Probe" && ProbeCores.IsLinesKey("okto") && !ProbeCores.IsLinesKey("nope"),
              "lineset: LinesKeys is the stock keys then the linesets in name order", string.Join(" ", keys));

        // the phrase table: the core column accepts a registered lineset, not an unknown id
        string head = "clip_key\tevent\tseverity\tband\trole\tscene\tseq\tgender\tphase\tcause\ttrait\tpersona\ttopic\tcore\tbeep\tspanish\tenglish";
        Func<string, string> row = core => "px_t_1\tprobe_chat\tchatter\tcalm\tmc\tpx_t\t1\tm\tcalm\tany\tany\tany\tany\t" + core + "\t\tHola\tHello";
        var e1 = new List<string>();
        PhraseTable t1 = PhraseTable.Parse(new List<string> { head, row("my_probe2") }, e1);
        var e2 = new List<string>();
        PhraseTable t2 = PhraseTable.Parse(new List<string> { head, row("unknownset") }, e2);
        Check(e1.Count == 0 && t1.Entries.Count == 1 && t1.Entries[0].Core == "my_probe2",
              "lineset: a table row with a registered lineset in the core column is accepted", string.Join(" ; ", e1.ToArray()));
        Check(e2.Count == 1 && e2[0].Contains("unknown core") && t2.Entries.Count == 0,
              "lineset: an unregistered core in the table is still refused", string.Join(" ; ", e2.ToArray()));
        Check(PhraseTable.CoreMatches("my_probe2", "my_probe2") && !PhraseTable.CoreMatches("my_probe2", "okto") && PhraseTable.CoreMatches("any", "my_probe2"),
              "lineset: scenes of a lineset match only that lineset, any scenes match too", null);

        // a voice names a lineset in lines
        var verrs = new List<string>();
        ProbeVoiceSpec lv = ProbeVoiceSpec.FromValues(new Dictionary<string, string> { { "name", "pipvoice" }, { "lines", "My_Probe2" } }, verrs);
        ProbeVoiceSpec bad = ProbeVoiceSpec.FromValues(new Dictionary<string, string> { { "name", "pipvoice" }, { "lines", "nosuch" } }, verrs);
        Check(lv != null && lv.Lines == "my_probe2" && bad != null && bad.Lines == ProbeCores.Generic && verrs.Count == 1,
              "lineset: a voice may name a lineset in lines, an unknown name falls back to generic with a warning", string.Join(" ; ", verrs.ToArray()));

        // ModuleLonapse lines: the deciding core's module wins, except for a voice the player chose
        var reg = ProbeVoiceRegistry.Build(new List<ProbeVoiceSpec> { lv }, null);
        var parts = new List<ProbeCorePart> { new ProbeCorePart("modProbe", "pipvoice", 0, null, "AAA") };
        int at;
        ProbeVoicePick.Why why;
        ProbeVoiceSpec picked = ProbeVoicePick.Resolve(parts, null, reg, out at, out why);
        Check(ProbeVoicePick.LinesFor(parts, at, why, picked) == "aaa", "lineset: the module's lines win over the lines of the voice", null);
        var plain = new List<ProbeCorePart> { new ProbeCorePart("modProbe", "pipvoice", 0) };
        picked = ProbeVoicePick.Resolve(plain, null, reg, out at, out why);
        Check(ProbeVoicePick.LinesFor(plain, at, why, picked) == "my_probe2", "lineset: without module lines the voice decides", null);
        var badLines = new List<ProbeCorePart> { new ProbeCorePart("modProbe", "pipvoice", 0, null, "nosuch") };
        picked = ProbeVoicePick.Resolve(badLines, null, reg, out at, out why);
        Check(ProbeVoicePick.LinesFor(badLines, at, why, picked) == "my_probe2", "lineset: module lines that name nothing known are ignored", null);
        picked = ProbeVoicePick.Resolve(parts, new Dictionary<string, string> { { ProbeCores.Normalise("modProbe"), "pipvoice" } }, reg, out at, out why);
        Check(why == ProbeVoicePick.Why.Player && ProbeVoicePick.LinesFor(parts, at, why, picked) == "my_probe2",
              "lineset: a voice the player picked keeps its own lines", null);
        Check(ProbeVoicePick.LinesFor(parts, 0, ProbeVoicePick.Why.None, null) == null, "lineset: no voice, no lines", null);

        // the example in docs/api stays valid: the cfg registers pip, the table parses clean with pip registered
        {
            string dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "../../docs/api"));
            string exTsv = System.IO.Path.Combine(dir, "example_lineset.tsv"), exCfg = System.IO.Path.Combine(dir, "example_lineset.cfg");
            if (System.IO.File.Exists(exTsv) && System.IO.File.Exists(exCfg))
            {
                ProbeCores.ClearLinesets();
                var ee = new List<string>();
                PhraseTable noSet = PhraseTable.Parse(RuntimeSceneTable.Compile(System.IO.File.ReadAllLines(exTsv, System.Text.Encoding.UTF8), exTsv, ee), ee);
                bool refused = ee.Count > 0 && noSet.Entries.Count == 0;
                ProbeCores.RegisterLineset(new Dictionary<string, string> { { "name", "pip" } }, null);
                ee.Clear();
                PhraseTable ex = PhraseTable.Parse(RuntimeSceneTable.Compile(System.IO.File.ReadAllLines(exTsv, System.Text.Encoding.UTF8), exTsv, ee), ee);
                bool probeRows = false;
                foreach (PhraseEntry pe in ex.Entries) probeRows |= pe.Role == "probe" && pe.Core == "pip";
                Check(refused && ee.Count == 0 && ex.Entries.Count == 5 && probeRows && ex.Scenes.Count == 2
                      && System.IO.File.ReadAllText(exCfg).Contains("name = pip"),
                      "lineset: docs/api/example_lineset.tsv parses clean once its lineset is registered, and not before",
                      ee.Count + " errors, " + ex.Entries.Count + " rows, " + string.Join(" ; ", ee.ToArray()));
                var contextualErrors = new List<string>();
                var contextualExample = ProbeRuntimeTable.Parse(System.IO.File.ReadAllLines(System.IO.Path.Combine(dir, "example_probe_lineset.tsv")), "ExampleMod/Lonapse/Probe/power.tsv", contextualErrors);
                var contextualValues = new Dictionary<string, double> { { "ec", 10 }, { "x_core_pip", 1 } };
                var contextualNames = new Dictionary<string, string[]> { { "probe", new[] { "Pip", "Pip" } } };
                var fittingExamples = RuntimeLines.Fitting(contextualExample.Templates, "event", "orbit", contextualValues, contextualNames);
                var examplePlan = fittingExamples.Count > 0 ? ProbeRuntimeTable.Fill(fittingExamples[0], contextualValues, contextualNames, new SceneMemory(), new Random(1)) : null;
                Check(contextualErrors.Count == 0 && examplePlan != null && examplePlan.Count == 3
                    && examplePlan[0].Role == "mc" && examplePlan[0].English.Contains("10 percent")
                    && examplePlan[1].Role == "probe" && examplePlan[1].Mood == "offended" && examplePlan[2].Role == "mc",
                    "API examples: contextual power exchange shares pip registration and fills in authored order", string.Join("; ", contextualErrors.ToArray()));
            }
            else Console.WriteLine("INFO  lineset example not found next to the tests");
        }
        ProbeCores.ClearLinesets();
    }

    static void ProbeSettingsTests()
    {
        Settings d = new Settings();
        Tuning t = d.tuning;
        Check(d.probeMode && d.probePetTalk && d.probeHail && d.probeSleep,
              "settings v5: probe bools default true", null);
        Check(t.hailInterval == 120f && t.probeRateFactor == 1.0f
              && t.probeDrowsyFrac == 0.15f && t.probeSleepFrac == 0.03f && t.probeBeepPitchMax == 1.35f, "settings v5: TUNING defaults of the plan", null);
        Tuning t0 = new Tuning(); t0.Sanitize();
        Check(t0.hailInterval == 120f && t0.probeRateFactor == 1.0f
              && t0.probeDrowsyFrac == 0.15f && t0.probeSleepFrac == 0.03f && t0.probeBeepPitchMax == 1.35f, "settings v5: Sanitize keeps the defaults", null);

        // round trip of the TUNING node: Save and Load copy every public float by reflection under its own name
        Tuning src = new Tuning();
        src.hailInterval = 300f; src.probeRateFactor = 2f;
        src.probeDrowsyFrac = 0.2f; src.probeSleepFrac = 0.05f; src.probeBeepPitchMax = 1.5f;
        Dictionary<string, string> node = new Dictionary<string, string>();
        foreach (System.Reflection.FieldInfo fi in typeof(Tuning).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            if (fi.FieldType == typeof(float)) node[fi.Name] = ((float)fi.GetValue(src)).ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        Tuning dst = new Tuning();
        foreach (System.Reflection.FieldInfo fi in typeof(Tuning).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            if (fi.FieldType == typeof(float) && node.ContainsKey(fi.Name))
                fi.SetValue(dst, float.Parse(node[fi.Name], System.Globalization.CultureInfo.InvariantCulture));
        dst.Sanitize();
        string[] v5 = { "hailInterval", "probeRateFactor", "probeDrowsyFrac", "probeSleepFrac", "probeBeepPitchMax" };
        bool all = true;
        for (int i = 0; i < v5.Length; i++) if (!node.ContainsKey(v5[i])) all = false;
        Check(all && dst.hailInterval == 300f && dst.probeRateFactor == 2f
              && dst.probeDrowsyFrac == 0.2f && dst.probeSleepFrac == 0.05f && dst.probeBeepPitchMax == 1.5f,
              "settings v5: probe tuning survives the TUNING round trip and Sanitize", null);

        Tuning bt = new Tuning();
        bt.hailInterval = 1e5f; bt.probeRateFactor = float.NaN; bt.probeDrowsyFrac = 0.05f; bt.probeSleepFrac = 0.1f;
        bt.probeBeepPitchMax = 0.5f; bt.Sanitize();
        Check(bt.hailInterval == 600f && bt.probeRateFactor == 1.0f && bt.probeSleepFrac == 0.05f && bt.probeBeepPitchMax == 1f,
              "settings v5: Sanitize clamps probe tuning and keeps sleep at or below drowsy", bt.probeSleepFrac.ToString());
        Near(DcMath.StaticCurve(0f), 0.0, 1e-6, "radio static: 0 % is silent");
        Near(DcMath.StaticCurve(0.25f), 0.5, 1e-6, "radio static: 25 % is half the full level");
        Near(DcMath.StaticCurve(1f), 1.0, 1e-6, "radio static: 100 % is the full level");
        Near(DcMath.StaticCurve(float.NaN), 0.0, 1e-6, "radio static: NaN is silent");
        Check(new Settings().radioStatic == 0.5f, "radio static: on by default (50 %)", null);
        var stationDefaults = new Tuning();
        var stationOld = new Settings();
        stationOld.tuning.stationMcMin = 150f;
        stationOld.tuning.stationMcMax = 300f;
        stationOld.MigrateValues(14);
        Check(stationDefaults.stationMcMin == 60f && stationDefaults.stationMcMax == 60f
              && stationOld.tuning.stationMcMin == 60f && stationOld.tuning.stationMcMax == 60f,
              "station: new and migrated default settings use one-minute check-ins", null);
        var checkGap = new Tuning();
        checkGap.stationMcMin = checkGap.stationMcMax = 15f;
        checkGap.Sanitize();
        Check(checkGap.stationMcMin == 15f && checkGap.stationMcMax == 15f,
              "station: the shortest check-in setting survives settings sanitization", null);
        checkGap.stationMcMin = 1f; checkGap.stationMcMax = 500f;
        checkGap.Sanitize();
        Check(checkGap.stationMcMin == 15f && checkGap.stationMcMax == 180f,
              "station: saved check-in intervals stay within the slider range", null);
        var cabinSplit = new Settings();
        cabinSplit.cabinVolume = 0.43f;
        cabinSplit.MigrateValues(15);
        Check(cabinSplit.cabinVolume == 0.43f && cabinSplit.cabinThrustVolume == 0.43f,
              "cabin: migrating the shared slider preserves both fan and thrust volume", null);
        cabinSplit.cabinThrustVolume = 0f;
        cabinSplit.Clamp();
        Check(cabinSplit.cabinVolume == 0.43f && cabinSplit.cabinThrustVolume == 0f,
              "cabin: thrust can be muted without changing fan volume", null);
        {
            float source, filter;
            MixMath.SplitChannelGain(0.4f, 1f, out source, out filter);
            Check(source == 0.4f && filter == 1f, "volume: existing gain below unity remains unchanged", null);
            MixMath.SplitChannelGain(0.4f, 2f, out source, out filter);
            Check(source == 0.4f && filter == 2f, "volume: existing boosted effects retain their gain split", null);
            MixMath.SplitChannelGain(4f, 1f, out source, out filter);
            Check(source == 1f && filter == 4f, "volume: master and category headroom survive the source-volume ceiling", null);
            MixMath.SplitChannelGain(4f, 2.5f, out source, out filter);
            Check(source == 1f && filter == 10f, "volume: effect, category and master headroom combine without lost gain", null);
            MixMath.SplitChannelGain(4f, 0f, out source, out filter);
            Check(source == 0f, "volume: a muted effect stays silent even with master and category boosted", null);
            MixMath.SplitChannelGain(float.NaN, 1f, out source, out filter);
            Check(source == 0f && filter == 1f, "volume: invalid levels cannot reach the audio thread", null);
            var volumes = new Settings();
            string[] volumeFields = { "crewVolume", "controlVolume", "beepVolume", "sfxVolume",
                "warningVolume", "thudVolume", "footstepVolume", "hatchVolume", "dockingVolume", "jetpackVolume", "breathVolume",
                "cabinVolume", "cabinThrustVolume", "cabinSeparationVolume", "weakSignalVolume", "intercomVolume", "calloutVolume", "screamVolume", "evaRadioVolume", "radioStatic" };
            foreach (string field in volumeFields) typeof(Settings).GetField(field).SetValue(volumes, 2f);
            volumes.Clamp();
            Check(Array.TrueForAll(volumeFields, field => (float)typeof(Settings).GetField(field).GetValue(volumes) == 2f),
                  "volume: category sliders retain the expanded maximum", null);
            Check(volumes.masterVolume == 0.8f && volumes.blackoutStaticVolume == 0.8f,
                  "volume: master and blackout static default to 80%", null);
            volumes.cabinVolume = 0.43f; volumes.cabinThrustVolume = 0.8f;
            volumes.Clamp();
            Check(volumes.cabinVolume == 0.43f && volumes.cabinThrustVolume == 0.8f,
                  "volume: saved listening levels are preserved on the expanded slider range", null);
            Check(RadioNoise.Gain(2f) == 2f * RadioNoise.Gain(1f), "volume: radio static has the same doubled headroom", null);
        }
        Settings old = new Settings(); old.tuningVersion = Tuning.CurrentVersion;
        Check(old.MigrateValues(Tuning.CurrentVersion).Count == 0 && Tuning.CurrentVersion == 23, "settings: no migration needed at the current version", null);
        Settings gap = new Settings(), ownGap = new Settings(); gap.tuning.causeRepeatGap = 45f; ownGap.tuning.causeRepeatGap = 90f;
        gap.MigrateValues(22); ownGap.MigrateValues(22);
        Check(gap.tuning.causeRepeatGap == 10f && ownGap.tuning.causeRepeatGap == 90f, "settings: a danger is mentioned again after 10 s, an own value stays", null);
        {
            Settings v20 = new Settings(); v20.tuning.genderPitchMale = 1.08f;
            v20.MigrateValues(20);
            Settings v19 = new Settings(); v19.tuning.genderPitchMale = 1.08f;
            v19.MigrateValues(19);
            Settings mine = new Settings(); mine.tuning.genderPitchMale = 1.0f;
            mine.MigrateValues(20);
            Check(v20.tuning.genderPitchMale == DcMath.GenderPitchMale && v19.tuning.genderPitchMale == 1.08f && mine.tuning.genderPitchMale == 1.0f,
                  "settings: the 1.08 male slider of the test build goes back to 0.96, a value the player set stays",
                  v20.tuning.genderPitchMale + " " + v19.tuning.genderPitchMale + " " + mine.tuning.genderPitchMale);
        }
        Settings boostedMaster = new Settings();
        boostedMaster.masterVolume = 1.6f;
        boostedMaster.MigrateValues(17);
        boostedMaster.Clamp();
        Check(Math.Abs(boostedMaster.masterVolume - 0.8f) < 0.0001f,
              "volume: old boosted master setting maps to its displayed percentage", null);
        Settings delayOn = new Settings(); delayOn.lightDelay = true;
        List<string> delayReset = delayOn.MigrateValues(18);
        Check(!delayOn.lightDelay && delayReset.Contains("lightDelay on -> off"),
              "migration v19: light delay that was on is turned off", null);
        Settings delayOff = new Settings();
        Check(delayOff.MigrateValues(18).Count == 0 && !delayOff.lightDelay,
              "migration v19: light delay that was off stays off", null);
        Settings delayNew = new Settings(); delayNew.tuningVersion = Tuning.CurrentVersion; delayNew.lightDelay = true;
        delayNew.MigrateValues(Tuning.CurrentVersion);
        Check(delayNew.lightDelay, "migration v19: light delay turned on after the update stays on", null);
    }
}
