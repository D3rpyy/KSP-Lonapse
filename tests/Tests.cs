// Offline tests for the pure-math parts of Lonapse. Compiled with -define:DC_OFFLINE_TEST against
// plain Mono (no KSP or Unity). Run with tests/run.sh. This file has the helpers and Main, the other parts of the class
// are in the files next to it.
using System;
using System.Collections.Generic;
using Lonapse;

public static partial class Tests
{
    static int pass, fail;

    static void Check(bool ok, string name, string detail)
    {
        if (ok) { pass++; Console.WriteLine("PASS  " + name + (detail != null ? "  (" + detail + ")" : "")); }
        else { fail++; Console.WriteLine("FAIL  " + name + (detail != null ? "  (" + detail + ")" : "")); }
    }

    static void Near(double actual, double expected, double tol, string name)
    {
        Check(Math.Abs(actual - expected) <= tol, name, "got " + actual.ToString("0.#####") + ", expected " + expected.ToString("0.#####") + " +- " + tol);
    }

    static FlightSample Calm()
    {
        FlightSample s = new FlightSample();
        s.valid = true; s.h = 100000; s.fuelFrac = 1; s.vs = 0;
        return s;
    }

    static StressModel Fresh()
    {
        StressModel m = new StressModel(new Tuning());
        m.warmupLeft = 0f;
        return m;
    }

    static void Run(StressModel m, FlightSample s, float seconds, float dt)
    {
        int n = (int)Math.Round(seconds / dt);
        for (int i = 0; i < n; i++) m.Tick(ref s, dt);
    }

    static FlightSample Air(double q, double v, double vs, double h, double g, double om, double heat, double shock, double rho,
                            double fuel, double throttle, string phase)
    {
        FlightSample s = Calm();
        s.qKPa = q; s.srfSpeed = v; s.vs = vs; s.h = h; s.alt = h; s.g = g; s.omega = om; s.heatRatio = heat; s.shockTemp = shock;
        s.atmDensity = rho; s.atmDepth = 70000; s.fuelFrac = fuel; s.throttle = throttle; s.classifiedPhase = phase;
        return s;
    }

    // 10 s per leg after a liftoff kick. The wanted values were recorded before planes had their own rules.
    static void RocketStays(string name, FlightSample[] legs, double[] want)
    {
        StressModel m = Fresh();
        m.AddImpulse(0.25f);
        for (int i = 0; i < legs.Length; i++)
        {
            Run(m, legs[i], 10f, 0.02f);
            Near(m.stress, want[i], 2e-5, "rocket stress unchanged: " + name + ", leg " + (i + 1));
        }
    }

    static Band CrewBand(float stress, float courage)
    {
        KerbalVoice k = KerbalVoice.Create("Test Kerman", courage, 0.5f, false);
        k.UpdateStress(stress);
        return k.band;
    }

    static float PlaneStress(FlightSample s, float seconds)
    {
        s.plane = true;
        StressModel m = Fresh();
        Run(m, s, seconds, 0.02f);
        return m.stress;
    }

    public static int Main()
    {
        var shippedChoiceErrors = new List<string>();
        string shippedChoicePath = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
            "../../GameData/Lonapse/Phrases/choices.tsv"));
        DialogueChoices.Configure(System.IO.File.ReadAllLines(shippedChoicePath), shippedChoiceErrors);
        Check(shippedChoiceErrors.Count == 0, "phrase pools: the shipped paired fragments load cleanly", string.Join("; ", shippedChoiceErrors.ToArray()));
        // Context prioritizes recovery and power before routine telemetry; custom linesets stay neutral.
        {
            // contract lines (LONAPSE_CONTRACT_LINE nodes and the Contracts tab) become normal contract rows
            var dict = EnglishSpanish.Parse(new List<string> { "english\tspanish", "good\tbuena", "work\ttrabajo", "we\tnosotros",
                                                                "got\ttenemos", "funds\tfondos", "the\tel", "data\tdatos" }, new List<string>());
            var specs = new List<ContractLineSpec> {
                new ContractLineSpec { Contract = "MyPack_MunFlyby", English = "Good work, we got the data!", Where = "MyPack/Lonapse/lines.cfg" },
                new ContractLineSpec { Contract = "MyPack_MunFlyby", English = "We got <funds> funds.", Where = "MyPack/Lonapse/lines.cfg" },
                new ContractLineSpec { Contract = "MyPack_MunFlyby", On = "failed", English = "We lost it.\tSorry.", Spanish = "Lo perdimos.", Where = "MyPack/Lonapse/lines.cfg" },
                new ContractLineSpec { Contract = "guid-0a1b2c3d-0000-4000-8000-123456789abc", English = "Jeb's own contract is done.", Where = "Contracts tab" },
                new ContractLineSpec { Contract = "MyPack_SciProbe", English = "We got <con_sci> science and <con_rep> reputation.", Where = "MyPack/Lonapse/lines.cfg" },
                new ContractLineSpec { Contract = "Bad Name!", English = "x" },
                new ContractLineSpec { Contract = "MyPack_Other", On = "accepted", English = "x" },
                new ContractLineSpec { Contract = "MyPack_Other", English = "  " },
            };
            var specErrors = new List<string>();
            List<string> rows = ContractLines.Rows(specs, dict, specErrors);
            Check(specErrors.Count == 3, "contract lines: a bad name, a bad on= and an empty line are left out with an error", string.Join("; ", specErrors.ToArray()));
            var parseErrors = new List<string>();
            List<RuntimeTemplate> parsed = RuntimeLines.ParseAll(new[] { new KeyValuePair<string, IList<string>>("MyPack/Lonapse/lines.cfg", rows) }, parseErrors);
            Check(parseErrors.Count == 0, "contract lines: the generated rows load without errors", string.Join("; ", parseErrors.ToArray()));
            string topic = RuntimeLines.ContractTopic(parsed, "mypack_munflyby");
            Check(topic == ContractLines.Topic("MyPack_MunFlyby") && ContractLines.IsOwnTopic(topic),
                  "contract lines: the contract type is registered under its own topic, case does not matter", topic);
            Check(RuntimeLines.ContractTopic(parsed, "guid-0a1b2c3d-0000-4000-8000-123456789abc") != null,
                  "contract lines: a player's line registers the contract by its guid", null);
            var kinds = new List<string>();
            foreach (RuntimeTemplate t in parsed) if (t.On.Contains(topic) && t.Kind.StartsWith("contract_")) kinds.Add(t.Kind);
            kinds.Sort();
            Check(string.Join(",", kinds.ToArray()) == "contract_done,contract_failed,contract_funds",
                  "contract lines: completed, completed with {funds} and failed become their own kinds", string.Join(",", kinds.ToArray()));
            string done = null, funds = null, failed = null;
            foreach (RuntimeTemplate t in parsed)
            {
                if (!t.On.Contains(topic) || t.Versions.Count == 0) continue;
                if (t.Kind == "contract_done") done = t.Versions[0][0];
                if (t.Kind == "contract_funds") funds = t.Versions[0][0];
                if (t.Kind == "contract_failed") failed = t.Versions[0][0] + "|" + t.Versions[0][1];
            }
            Check(done != null && done.ToLowerInvariant().Contains("buena") && done.Contains("trabajo"), "contract lines: without Spanish the dictionary makes it", done);
            Check(funds != null && funds.Contains("{funds}") && funds.Contains("fondos"), "contract lines: a slot survives the translation", funds);
            Check(failed == "Lo perdimos.|We lost it. Sorry.", "contract lines: the given Spanish is used, a tab becomes a space", failed);
            Check(ContractLines.Storable("Pays {funds}, {oops") == "Pays <funds>, oops" && ContractLines.TableText("Pays <funds>.") == "Pays {funds}.",
                  "contract lines: slots are stored as <funds> (a brace breaks a config value) and loaded as {funds}", ContractLines.Storable("Pays {funds}, {oops"));
            Check(ContractLines.Topic("A.b") != ContractLines.Topic("A_b"), "contract lines: names that differ in punctuation keep their own topic", null);
            Check(ContractLines.TableText("Got <science> science, <Rep> rep and <reputation>.") == "Got {con_sci} science, {con_rep} rep and {con_rep}.",
                  "contract lines: <science>, <rep> and <reputation> are the player names of the reward values", ContractLines.TableText("Got <science> science, <Rep> rep and <reputation>."));
            Check(ContractLines.UnknownValues("Got <sciense> and <funds> and {foo}").Count == 2,
                  "contract lines: an unknown value name is found, in either spelling", string.Join(",", ContractLines.UnknownValues("Got <sciense> and <funds> and {foo}").ToArray()));
            var badSpec = new List<string>();
            ContractLines.Rows(new List<ContractLineSpec> { new ContractLineSpec { Contract = "MyPack_X", English = "We got <sciense>." } }, dict, badSpec);
            Check(badSpec.Count == 1 && badSpec[0].Contains("<sciense>"), "contract lines: a pack line with an unknown value is an error, not a silent line", badSpec.Count > 0 ? badSpec[0] : "");
            Check(ContractLines.Problem("Nice, <science> science!", false, 1000, 0, 2) != null
                  && ContractLines.Problem("Nice, <science> science!", false, 1000, 5, 2) == null
                  && ContractLines.Problem("Ouch, <science> gone.", true, 1000, 5, 2) != null
                  && ContractLines.Problem("That cost <funds> and <rep>.", true, 400, 0, 3) == null
                  && ContractLines.Problem("Hello <scince>", false, 1, 1, 1).Contains("isn't a value")
                  && ContractLines.Problem("", false, 0, 0, 0) == null,
                  "contract lines: a line with a value the contract doesn't have, or an unknown value, gets a reason", ContractLines.Problem("Nice, <science> science!", false, 1000, 0, 2));
            {
                var replyRows = new List<string> {
                    "id\tline\tscene\tseq\tspeaker\ttrigger\tchannel\tto\twhen\tspanish\tenglish",
                    "r_done\tr_done\tr_done\t1\tcrew\treply\tradio\tcon_funds con_done*\t\t¿Nos toca algo?\tDo we get a cut?",
                    "r_fail\tr_fail\tr_fail\t1\tcrew\treply\tradio\tcon_fail*\t\tUy.\tOops.",
                };
                var replyErr = new List<string>();
                List<RuntimeTemplate> replies = RuntimeLines.ParseAll(new[] { new KeyValuePair<string, IList<string>>("replies.tsv", replyRows) }, replyErr);
                RuntimeTemplate own = parsed.Find(t => t.Kind == "contract_done" && t.On.Contains(topic));
                RuntimeTemplate ownFail = parsed.Find(t => t.Kind == "contract_failed" && t.On.Contains(topic));
                RuntimeTemplate rDone = replies.Find(t => t.Id == "r_done"), rFail = replies.Find(t => t.Id == "r_fail");
                Check(replyErr.Count == 0 && own != null && ownFail != null && rDone != null && rFail != null
                      && RuntimeLines.Answers(rDone, own.Id, own.Kind) && !RuntimeLines.Answers(rFail, own.Id, own.Kind)
                      && RuntimeLines.Answers(rFail, ownFail.Id, ownFail.Kind) && !RuntimeLines.Answers(rDone, ownFail.Id, ownFail.Kind),
                      "contract lines: the crew answers a pack's or player's contract line like a shipped one, done and failed apart",
                      string.Join("; ", replyErr.ToArray()));
            }
            string sciTopic = RuntimeLines.ContractTopic(parsed, "MyPack_SciProbe");
            RuntimeTemplate sciLine = parsed.Find(t => sciTopic != null && t.On.Contains(sciTopic) && t.Kind.StartsWith("contract_") && t.Versions.Count > 0);
            string sciEs = sciLine == null ? null : sciLine.Versions[0][0];
            Check(sciLine != null && sciLine.Kind == "contract_done" && sciEs.Contains("{con_sci}") && sciEs.Contains("{con_rep}"),
                  "contract lines: science and reputation survive the translation, a line without funds is a done line", sciEs);
            var noSci = new Dictionary<string, double> { { "con_rep", 3 } };
            var withSci = new Dictionary<string, double> { { "con_rep", 3 }, { "con_sci", 12 } };
            var noNames = new Dictionary<string, string[]>();
            Check(sciLine != null && RuntimeLines.FillableVersions(sciLine, noSci, noNames).Count == 0
                  && RuntimeLines.FillableVersions(sciLine, withSci, noNames).Count > 0,
                  "contract lines: a science line is skipped for a contract without science", null);
            {
                // the player's lines for every contract next to a contract with only a finished line of its own
                const string guid = "guid-11111111-2222-4333-8444-555555555555";
                var player = new List<ContractLineSpec> {
                    new ContractLineSpec { Contract = guid, English = "That one was mine." },
                    new ContractLineSpec { Contract = ContractLines.EveryContract, English = "Another one done." },
                    new ContractLineSpec { Contract = ContractLines.EveryContract, On = "failed", English = "Well, that didn't work." },
                };
                var everyErr = new List<string>();
                List<RuntimeTemplate> all = RuntimeLines.ParseAll(new[] { new KeyValuePair<string, IList<string>>("Contracts tab",
                    ContractLines.Rows(player, dict, everyErr)) }, everyErr);
                var own = new List<string> { guid, "MyPack_MunFlyby", "PartTest", ContractLines.EveryContract };
                var other = new List<string> { "guid-99999999-2222-4333-8444-555555555555", "PartTest", ContractLines.EveryContract };
                Check(everyErr.Count == 0 && RuntimeLines.ContractFor(all, own, true, false) == guid,
                      "contract lines: a contract's own finished line wins over the line for every contract", string.Join("; ", everyErr.ToArray()));
                Check(RuntimeLines.ContractFor(all, own, false, false) == ContractLines.EveryContract,
                      "contract lines: without a failed line of its own the failed line for every contract plays", RuntimeLines.ContractFor(all, own, false, false));
                Check(RuntimeLines.ContractFor(all, other, true, true) == ContractLines.EveryContract
                      && RuntimeLines.ContractFor(all, other, false, false) == ContractLines.EveryContract,
                      "contract lines: a contract without lines of its own gets the lines for every contract", RuntimeLines.ContractFor(all, other, true, true));
                var packAndEvery = new List<RuntimeTemplate>(parsed);
                packAndEvery.AddRange(all);
                Check(RuntimeLines.ContractFor(packAndEvery, new List<string> { "MyPack_MunFlyby", ContractLines.EveryContract }, true, true) == "MyPack_MunFlyby",
                      "contract lines: a contract pack's line for the contract wins over the line for every contract", null);
                var onlyDone = all.FindAll(t => !(t.Kind == "contract_failed"));
                onlyDone.RemoveAll(t => t.On.Contains(ContractLines.Topic(ContractLines.EveryContract)) && t.Kind == "contract_done");
                Check(RuntimeLines.ContractFor(onlyDone, other, false, false) == null,
                      "contract lines: the registration of every contract alone gives no contract", RuntimeLines.ContractFor(onlyDone, other, false, false));
                Check(ContractLines.ProblemForEvery("Got <funds> and <science>.", false) == null && ContractLines.ProblemForEvery("Got <fund>.", false) != null
                      && ContractLines.ProblemForEvery("Lost <funds> and <rep>.", true) == null && ContractLines.ProblemForEvery("Lost <science>.", true) != null,
                      "contract lines: a line for every contract may use every value it can have, an unknown name or science in a failed line is a problem",
                      ContractLines.ProblemForEvery("Got <fund>.", false));
                Check(RuntimeLines.ContractFor(packAndEvery, new List<string> { ContractLines.EveryContract, "MyPack_MunFlyby" }, true, true) == ContractLines.EveryContract,
                      "contract lines: with the lines for every contract first they beat a contract pack's line", null);
                var fundsOnly = new List<ContractLineSpec> {
                    new ContractLineSpec { Contract = ContractLines.EveryContract, English = "That's <funds> funds for us." },
                };
                List<RuntimeTemplate> fundsEvery = RuntimeLines.ParseAll(new[] { new KeyValuePair<string, IList<string>>("Contracts tab",
                    ContractLines.Rows(fundsOnly, dict, everyErr)) }, everyErr);
                RuntimeTemplate fundsLine = fundsEvery.Find(t => t.Kind == "contract_funds");
                Check(RuntimeLines.ContractFor(fundsEvery, other, true, false) == ContractLines.EveryContract
                      && fundsLine != null && RuntimeLines.FillableVersions(fundsLine, new Dictionary<string, double> { { "funds", 0 } }, noNames).Count > 0,
                      "contract lines: a line for every contract with <funds> also plays for a contract that pays no funds, with 0",
                      RuntimeLines.ContractFor(fundsEvery, other, true, false));
            }
        }
        {
            var s = new Settings();
            Check(!s.NoticeEnglishPack(false) && !s.englishVoice && !s.englishPackSeen, "english pack: nothing changes without the pack", null);
            Check(s.NoticeEnglishPack(true) && s.englishVoice && s.englishPackSeen, "english pack: the first sight switches English on", null);
            s.englishVoice = false;
            Check(!s.NoticeEnglishPack(true) && !s.englishVoice, "english pack: a player who switched it off keeps loñapsE", null);
            Check(!s.NoticeEnglishPack(false) && s.englishPackSeen, "english pack: removing the pack keeps it seen", null);
        }
        Check(ProbeContext.Topic(12, false, true, false, false, false) == "power", "probe power outranks maneuver chatter", null);
        Check(ProbeContext.Topic(50, true, true, false, false, false) == "recovery", "probe recovery follows earlier low power", null);
        Check(ProbeContext.Topic(50, false, false, true, true, true) == "spin", "probe spin outranks biome chatter", null);
        Check(ProbeContext.Personality("custom_lines") == "neutral", "custom probe lineset has no borrowed stock personality", null);
        var rememberedProbe = new HashSet<string>();
        var pm1 = new ProbeMilestones { WasRemembered = rememberedProbe.Contains, Remember = key => rememberedProbe.Add(key) };
        Check(pm1.TakeLanding("v1", "Duna"), "probe history first landing", null);
        var pm2 = new ProbeMilestones { WasRemembered = rememberedProbe.Contains, Remember = key => rememberedProbe.Add(key) };
        Check(!pm2.TakeLanding("v1", "Duna") && pm2.TakeLanding("v2", "Duna") && pm2.TakeLanding("v1", "Mun"), "probe landing history survives watcher recreation and isolates vessels and bodies", null);

        // ---- FNV-1a test vectors ----
        Check(StableHash.Hash("Jebediah Kerman", 0) == 0x213D3FD0u, "fnv1a Jebediah", StableHash.Hash("Jebediah Kerman", 0).ToString("X8"));
        Check(StableHash.Hash("Bill Kerman", 0) == 0x91AF6BB9u, "fnv1a Bill", StableHash.Hash("Bill Kerman", 0).ToString("X8"));
        Check(StableHash.Hash("Bob Kerman", 0) == 0xCD0D01F1u, "fnv1a Bob", StableHash.Hash("Bob Kerman", 0).ToString("X8"));
        Check(StableHash.Hash("Valentina Kerman", 0) == 0xC07AB29Au, "fnv1a Valentina", StableHash.Hash("Valentina Kerman", 0).ToString("X8"));
        Check(StableHash.Fnv1a("") == 0x811C9DC5u, "fnv1a empty string = offset basis", null);

        Near(KerbalVoice.Create("Jebediah Kerman", 0.5f, 0.5f, true).basePitch, 0.929, 0.001, "basePitch Jeb");
        Near(KerbalVoice.Create("Bill Kerman", 0.5f, 0.5f, false).basePitch, 1.025, 0.001, "basePitch Bill");
        Near(KerbalVoice.Create("Bob Kerman", 0.5f, 0.5f, false).basePitch, 1.076, 0.001, "basePitch Bob");
        Near(KerbalVoice.Create("Valentina Kerman", 0.5f, 0.5f, true).basePitch, 1.065, 0.001, "basePitch Val");
        KerbalVoice j1 = KerbalVoice.Create("Jebediah Kerman", 0.5f, 0.5f, true), j2 = KerbalVoice.Create("Jebediah Kerman", 0.5f, 0.5f, true);
        Check(j1.tremRate == j2.tremRate && j1.timbre == j2.timbre && j1.rngSeed == j2.rngSeed, "voice profile is stable for the same name", null);

        // ---- helpers ----
        Near(DcMath.Ramp(5, 0, 10), 0.5, 1e-6, "Ramp mid");
        Near(DcMath.Ramp(-1, 0, 10), 0, 1e-6, "Ramp below");
        Near(DcMath.Ramp(11, 0, 10), 1, 1e-6, "Ramp above");
        Near(DcMath.Ramp(3, 3, 3), 1, 1e-6, "Ramp zero span at hi");
        Near(DcMath.Ramp(double.NaN, 0, 1), 0, 1e-6, "Ramp NaN -> 0");
        Near(DcMath.Smooth(0.5, 0, 1), 0.5, 1e-6, "Smooth mid");
        Near(DcMath.Smooth(0.25, 0, 1), 0.15625, 1e-6, "Smooth quarter");

        // ---- scheduler interval curve ----
        Near(DcMath.MeanInterval(0f, 110f, 1f, 1f), 110.0, 0.01, "T(0)");
        Near(DcMath.MeanInterval(0.25f, 110f, 1f, 1f), 34.0, 0.3, "T(0.25)");
        Near(DcMath.MeanInterval(0.5f, 110f, 1f, 1f), 10.5, 0.1, "T(0.5)");
        Near(DcMath.MeanInterval(0.75f, 110f, 1f, 1f), 3.2, 0.05, "T(0.75)");
        Near(DcMath.MeanInterval(1f, 110f, 1f, 1f), 1.0, 0.001, "T(1)");
        Near(DcMath.ParkedInterval(60f, 0f, 1f, 1f), 30.0, 0.01, "parked plane: 30 s at a rate of 1");
        Near(DcMath.ParkedInterval(30f, 0f, 1f, 2f), 15.0, 0.01, "parked plane: the radio amount still counts");
        Near(DcMath.ParkedInterval(15f, 0f, 1f, 4f), 10.0, 0.01, "parked plane: not closer than 10 s");
        Near(DcMath.ParkedInterval(5f, 0f, 1f, 4f), 5.0, 0.01, "parked plane: never longer than normal");
        Near(DcMath.MeanInterval(0f, 110f, 1f, 2f), 55.0, 0.01, "T(0) with rate x2");
        Near(DcMath.MeanInterval(2f, 110f, 1f, 1f), 1.0, 0.001, "T clamps stress above 1");

        // simulate the progress accumulator at constant stress
        foreach (float st in new float[] { 0f, 0.5f, 1f })
        {
            Random rng = new Random(42);
            float T = DcMath.MeanInterval(st, 110f, 1f, 1f);
            float dt = 0.02f, progress = 0f, target = DcMath.Uniform(rng, 0.6f, 1.4f), since = 0f;
            List<float> gaps = new List<float>();
            for (int i = 0; i < 5000000 && gaps.Count < 2000; i++)
            {
                progress += dt / T; since += dt;
                if (progress >= target) { gaps.Add(since); since = 0f; progress = 0f; target = DcMath.Uniform(rng, 0.6f, 1.4f); }
            }
            double sum = 0, mn = double.MaxValue, mx = 0;
            foreach (float g in gaps) { sum += g; mn = Math.Min(mn, g); mx = Math.Max(mx, g); }
            double mean = sum / gaps.Count;
            Check(Math.Abs(mean - T) / T < 0.03 && mn >= 0.6 * T - dt - 1e-3 && mx <= 1.4 * T + dt + 1e-3,
                  "scheduler at stress " + st + ": mean ~T, range 0.6T..1.4T",
                  "T " + T.ToString("0.00") + " s, mean " + mean.ToString("0.00") + ", min " + mn.ToString("0.00") + ", max " + mx.ToString("0.00") + ", n " + gaps.Count);
        }

        // ---- combine ----
        float[] w = { 1.0f, 0.85f, 0.6f, 0.9f, 0.8f, 0.35f, 0.4f, 1.0f };
        float[] c = new float[8];
        Near(StressModel.Combine(c, w), 0, 1e-6, "combine all zero");
        c[0] = 1f;
        Near(StressModel.Combine(c, w), 1, 1e-6, "combine: spin alone reaches 1");
        c = new float[8]; c[2] = 0.5f; c[4] = 0.5f;
        Near(StressModel.Combine(c, w), 1 - (1 - 0.3) * (1 - 0.4), 1e-5, "combine: q 0.5 + heat 0.5 = 0.58 (probabilistic OR)");
        c = new float[8]; for (int i = 0; i < 8; i++) c[i] = 1f;
        Check(StressModel.Combine(c, w) <= 1f, "combine stays <= 1", null);

        // Normal reentry readings overlap, while severe heating and an imminent impact still warrant panic.
        {
            StressModel m = Fresh();
            FlightSample s = Calm();
            s.phase = FlightPhase.Blackout; s.classifiedPhase = FlightPhase.Reentry;
            s.vs = -500; s.qKPa = 45; s.g = 4;
            s.heatRatio = 0.70; s.inPlasmaStock = true;
            Run(m, s, 20f, 0.02f);
            Check(m.stress < 0.68f && m.stress > 0.5f,
                  "reentry: routine pressure, heat, plasma and G stay tense", "stress " + m.stress.ToString("0.00"));
            s.heatRatio = 0.92;
            Run(m, s, 10f, 0.02f);
            Check(m.stress > 0.68f, "reentry: severe heating can still cause panic", "stress " + m.stress.ToString("0.00"));
            m = Fresh(); s = Calm(); s.classifiedPhase = FlightPhase.Reentry; s.h = 150; s.vs = -40;
            Run(m, s, 2f, 0.02f);
            Check(m.stress > 0.68f, "reentry: imminent impact still causes panic", "stress " + m.stress.ToString("0.00"));
        }

        PlaneTests();
        WarningTests();
        PlaneRadioTests();

        // ---- stress model ----
        Tuning tu = new Tuning();
        {
            StressModel m = Fresh();
            FlightSample s = Calm(); s.omega = 6.0;
            Run(m, s, 3.0f, 0.01f);
            Near(m.stress, 1 - Math.Exp(-1), 0.02, "attack: 63% after attackTau (3 s) of manic spin");
            Run(m, s, 25f, 0.01f);
            Check(m.stress > 0.99f, "attack: spin saturates stress to ~1", "stress " + m.stress.ToString("0.000"));
            float peak = m.stress;
            s.omega = 0;
            Run(m, s, 1.4f, 0.01f);
            Near(m.stress, peak, 1e-4, "hold: no decay during the 1.5 s peak hold");
            Run(m, s, 0.1f + 9f, 0.01f);
            Near(m.stress, peak * Math.Exp(-1), 0.02, "decay: 37% left one decayTau (9 s) after the hold");
        }
        {
            StressModel m = new StressModel(new Tuning()); // warmup active
            FlightSample s = Calm(); s.g = 10;
            Run(m, s, 2.9f, 0.02f);
            Check(m.comp[StressModel.GForce] == 0f && m.gStrain == 0f, "warmup: G ignored for the first 3 s", "gforce " + m.comp[1] + ", gStrain " + m.gStrain);
            Run(m, s, 1.5f, 0.02f);
            Near(m.comp[StressModel.GForce], 1.0, 1e-3, "after warmup: 10 g gives gforce component 1");
            Check(m.gStrain > 0.9f, "after warmup: gStrain rises at 10 g", "gStrain " + m.gStrain.ToString("0.000"));
            s.packed = true;
            Run(m, s, 0.1f, 0.02f);
            Check(m.comp[StressModel.GForce] == 0f, "packed: G forced to 0", null);
        }
        {
            Near(StressModel.GroundComponent(false, -30, 300, tu), DcMath.Ramp(30, 6, 40) * Math.Sqrt(DcMath.Ramp(15, 0, 22)), 1e-5, "ground: vs -30 at 300 m (tti 10 s)");
            Near(StressModel.GroundComponent(true, -30, 300, tu), 0, 0, "ground: 0 when landed");
            Near(StressModel.GroundComponent(false, 5, 300, tu), 0, 0, "ground: 0 when climbing");
            Near(StressModel.GroundComponent(false, -30, 6000, tu), 0, 0, "ground: 0 above 5000 m");
            Near(StressModel.GroundComponent(false, -5, 10, tu), 0, 1e-6, "ground: 0 for a gentle 5 m/s touchdown");
        }
        {
            StressModel m = Fresh();
            FlightSample s = Calm(); s.throttle = 1; s.fuelFrac = 0.05;
            m.Tick(ref s, 0.02f);
            Near(m.comp[StressModel.Fuel], 0.5, 1e-5, "fuel: 5% left under throttle -> 0.5");
            s.throttle = 0; m.Tick(ref s, 0.02f);
            Near(m.comp[StressModel.Fuel], 0, 0, "fuel: 0 with throttle off");
        }
        {
            StressModel m = Fresh();
            FlightSample s = Calm(); s.shockTemp = 1500; s.atmDensity = 1e-3; s.qKPa = 10; s.srfSpeed = 150;
            m.Tick(ref s, 0.02f);
            Near(m.plasmaRaw, 0.5, 1e-5, "plasma: qv 1500 between 500 and 2500 -> 0.5");
            s.shockTemp = 900; m.Tick(ref s, 0.02f);
            Near(m.plasmaRaw, 0, 0, "plasma: 0 below CommNet shock temperature");
            s.inPlasmaStock = true; m.Tick(ref s, 0.02f);
            Near(m.plasmaRaw, 1, 0, "plasma: stock InPlasma forces 1");
            Run(m, s, 3f, 0.02f);
            Check(m.plasma > 0.99f, "plasma: smoothed index follows (tau 0.5 s)", "p " + m.plasma.ToString("0.000"));
        }
        {
            StressModel m = Fresh();
            m.AddImpulse(0.4f);
            FlightSample s = Calm();
            Run(m, s, 4f, 0.01f);
            Near(m.impulse, 0.4 * Math.Exp(-1), 0.005, "impulse decays exp(-t/4 s)");
            m.AddImpulse(5f);
            Check(m.impulse <= 1f, "impulse capped at 1", null);
        }

        // ---- a reaction wheel roll does not cause panic, sudden events still count at once ----
        {
            StressModel m = Fresh();
            FlightSample s = Calm(); s.omega = 2.5;   // small ship rolled with E on reaction wheels
            Run(m, s, 10f, 0.02f);
            Check(m.stress < 0.45f, "spin: a 2.5 rad/s roll stays far below panic even after 10 s", "stress " + m.stress.ToString("0.00"));
            m = Fresh(); s = Calm(); s.omega = 6.0;
            Run(m, s, 1f, 0.02f);
            Check(m.stress < 0.35f, "spin: a real tumble needs a few seconds to build up", "stress " + m.stress.ToString("0.00"));
            m = Fresh(); s = Calm();
            m.AddImpulse(0.4f, true);
            Run(m, s, 0.35f, 0.01f);
            Check(m.stress > 0.2f, "impulse: a part death still raises stress at once", "stress " + m.stress.ToString("0.00"));
            Settings m5 = new Settings(); m5.tuning.spinLo = 0.35f; m5.tuning.spinHi = 2.5f; m5.tuning.attackTau = 0.35f;
            m5.MigrateValues(5);
            Check(m5.tuning.spinLo == 1f && m5.tuning.spinHi == 5f && m5.tuning.attackTau == 3f, "migration v6: old spin and attack defaults replaced", null);
        }
        // ---- warmup suppresses spin and impulse too ----
        {
            StressModel m = new StressModel(new Tuning()); // warmup active
            FlightSample s = Calm(); s.omega = 6.0;
            m.AddImpulse(0.4f);
            Run(m, s, 2.9f, 0.02f);
            Check(m.comp[StressModel.Spin] == 0f && m.comp[StressModel.Impulse] == 0f && m.stress == 0f,
                  "warmup: spin and impulse ignored, stress stays 0 on a jittering vessel", "stress " + m.stress);
            Run(m, s, 0.5f, 0.02f);
            Check(m.comp[StressModel.Spin] > 0.99f, "after warmup: spin counts again", null);
            s.packed = true; m.Tick(ref s, 0.02f);
            Check(m.comp[StressModel.Spin] == 0f, "packed: spin forced to 0", null);
        }

        // ---- fuel groups ----
        {
            // index order: LF, Ox, Solid, Mono, Xenon
            Func<double[], double[], bool[], bool, double> F = FuelMath.Fraction;
            bool[] none = new bool[5];
            Near(F(new double[] { 900, 1100, 0, 0, 0 }, new double[] { 900, 1100, 300, 0, 0 }, none, false), 1.0, 1e-9,
                 "fuel: empty SRB/escape tower ignored, full LF+Ox -> 1");
            Near(F(new double[] { 0, 0, 0, 0, 0 }, new double[] { 0, 0, 300, 0, 0 }, none, false), 1.0, 1e-9,
                 "fuel: only an empty SRB on board -> 1 (no fuel stress)");
            Near(F(new double[] { 45, 55, 0, 0, 0 }, new double[] { 900, 1100, 300, 0, 0 }, none, false), 0.05, 1e-9,
                 "fuel: LF+Ox at 5%, empty SRB -> 0.05");
            Near(F(new double[] { 900, 55, 0, 0, 0 }, new double[] { 900, 1100, 0, 0, 0 }, none, false), 0.05, 1e-9,
                 "fuel: LF+Ox is one group, min of members (oxidizer at 5%)");
            Near(F(new double[] { 45, 55, 150, 0, 0 }, new double[] { 900, 1100, 300, 0, 0 }, none, false), 0.5, 1e-9,
                 "fuel: max over groups (solid 50% while liquid 5%)");
            Near(F(new double[] { 900, 1100, 0, 1, 0 }, new double[] { 900, 1100, 0, 100, 0 }, none, false), 1.0, 1e-9,
                 "fuel: monoprop ignored without engine info");
            Near(F(new double[] { 900, 1100, 0, 1, 0 }, new double[] { 900, 1100, 0, 100, 0 }, new bool[] { false, false, false, true, false }, true), 0.01, 1e-9,
                 "fuel: monoprop counts when an ignited engine burns it");
            Near(F(new double[] { 45, 1100, 0, 0, 0 }, new double[] { 900, 1100, 0, 0, 0 }, new bool[] { true, false, false, false, false }, true), 0.05, 1e-9,
                 "fuel: jet engine (LF only) ignores oxidizer");
            Near(F(new double[] { 0, 0, 0, 0, 0 }, new double[] { 900, 1100, 0, 0, 0 }, none, false), 0.0, 1e-9,
                 "fuel: liquid really empty -> 0");
            StressModel m = Fresh();
            FlightSample s = Calm(); s.throttle = 1;
            s.fuelFrac = F(new double[] { 900, 1100, 0, 0, 0 }, new double[] { 900, 1100, 300, 0, 0 }, none, false);
            m.Tick(ref s, 0.02f);
            Near(m.comp[StressModel.Fuel], 0, 0, "fuel: full tanks plus spent SRB under throttle gives no fuel stress");
        }

        // ---- rails warp gate ----
        Check(DcMath.IsRailsWarp(true, 5f), "warp: rails 5x closes the gate", null);
        Check(DcMath.IsRailsWarp(true, 2f), "warp: rails 2x closes the gate (no more >10x rule)", null);
        Check(!DcMath.IsRailsWarp(true, 1f), "warp: rails mode at 1x is not warp", null);
        Check(!DcMath.IsRailsWarp(false, 4f), "warp: physics warp 4x keeps playing", null);

        // ---- docking watcher ----
        {
            Tuning t = new Tuning();
            float dt = 0.1f;
            Check(DockIntent.Count(DockIntent.All) == 3 && DockIntent.Count(DockIntent.Armed | DockIntent.Facing) == 2 && DockIntent.Count(0) == 0, "dock intent: sign count", null);
            Check(Math.Abs(DockIntent.Chance(0, 0.3f) - 0.3f) < 1e-4f && Math.Abs(DockIntent.Chance(DockIntent.All, 0.3f) - 1f) < 1e-4f, "dock intent: chance is the base with no sign and 1 with all", null);
            Check(Math.Abs(DockIntent.Chance(DockIntent.Compatible, 0.3f) - 0.65f) < 1e-4f, "dock intent: one sign is halfway", null);
            Check(Math.Abs(DockIntent.Chance(DockIntent.Compatible | DockIntent.Facing, 0.3f) - 1f) < 1e-4f
                  && Math.Abs(DockIntent.Chance(DockIntent.Armed | DockIntent.Facing, 0.3f) - 1f) < 1e-4f,
                  "dock intent: two signs are sure, no Control From Here needed", null);
            Check(DockIntent.Chance(0, float.NaN) == 0f && DockIntent.Chance(0, 5f) == 1f, "dock intent: a bad base is clamped", null);
            Check(DockIntent.AxesFace(-1f, 45f) && DockIntent.AxesFace(-0.8f, 45f) && !DockIntent.AxesFace(-0.6f, 45f) && !DockIntent.AxesFace(1f, 45f) && !DockIntent.AxesFace(0f, 45f), "dock intent: ports face within the angle", null);
            {
                // far callouts: once each at 500, 250 and 100 m, again after the target went away and came back
                Tuning ft = new Tuning(); DockingWatcher fw = new DockingWatcher(); object fo = new object();
                System.Collections.Generic.List<float> seenFar = new System.Collections.Generic.List<float>();
                float fd = 700f;
                for (int i = 0; i < 4000 && fd > 20f; i++)
                {
                    fd -= 0.5f; fw.Update(true, fo, fd, -1f, 5f, 0.1f, ft);
                    if (fw.farCalloutDue > 0f) { seenFar.Add(fw.farCalloutDue); fw.farCalloutDue = -1f; }
                }
                Check(seenFar.Count == 3 && seenFar[0] == 500f && seenFar[1] == 250f && seenFar[2] == 100f, "docking: far callouts at 500, 250 and 100 m once each", "got " + string.Join(" ", seenFar.ConvertAll(x => x.ToString("0")).ToArray()));
                for (int i = 0; i < 1500; i++) { fd += 0.5f; fw.Update(true, fo, fd, -1f, 5f, 0.1f, ft); }
                seenFar.Clear();
                for (int i = 0; i < 4000 && fd > 20f; i++)
                {
                    fd -= 0.5f; fw.Update(true, fo, fd, -1f, 5f, 0.1f, ft);
                    if (fw.farCalloutDue > 0f) { seenFar.Add(fw.farCalloutDue); fw.farCalloutDue = -1f; }
                }
                Check(seenFar.Count == 3, "docking: far callouts come again after moving away", "got " + seenFar.Count);
            }
            {
                // the approach holds other chatter from the approach call until the time is up, the dock or the target going away
                Tuning ht = new Tuning(); DockingWatcher hw = new DockingWatcher(); object ho = new object();
                float hd = 150f; bool fired2 = false;
                for (int i = 0; i < 4000 && !fired2; i++) { hd -= 0.1f; fired2 = hw.Update(true, ho, hd, -1f, 1f, 0.1f, ht); }
                hw.Update(true, ho, hd, -1f, 1f, 0.1f, ht);   // the hold starts with the frame after the call
                Check(fired2 && hw.HoldsChat(ht), "docking: chatter waits once the approach call is made", null);
                for (int i = 0; i < 100; i++) hw.Update(true, ho, 40f, -1f, 0.1f, 1f, ht);
                Check(hw.HoldsChat(ht), "docking: the hold is still on after 100 s", "time " + hw.approachTime.ToString("0"));
                for (int i = 0; i < 150; i++) hw.Update(true, ho, 40f, -1f, 0.1f, 1f, ht);
                Check(!hw.HoldsChat(ht), "docking: the chatter hold ends after dockChatHold seconds", "time " + hw.approachTime.ToString("0"));
                hw = new DockingWatcher(); hd = 150f; fired2 = false;
                for (int i = 0; i < 4000 && !fired2; i++) { hd -= 0.1f; fired2 = hw.Update(true, ho, hd, -1f, 1f, 0.1f, ht); }
                hw.Update(true, ho, hd, -1f, 1f, 0.1f, ht);
                bool holdBefore = hw.HoldsChat(ht);
                hw.OnDocked();
                Check(holdBefore && !hw.HoldsChat(ht), "docking: docking ends the chatter hold", null);
                hw = new DockingWatcher(); hd = 150f; fired2 = false;
                for (int i = 0; i < 4000 && !fired2; i++) { hd -= 0.1f; fired2 = hw.Update(true, ho, hd, -1f, 1f, 0.1f, ht); }
                hw.SkipApproach();
                hw.Update(true, ho, hd, -1f, 1f, 0.1f, ht);
                Check(fired2 && !hw.HoldsChat(ht), "docking: a skipped approach call holds no chatter", null);
            }
            {
                // KSP moves ships in physics steps, so at a high frame rate most frames see the same distance. The measured rate counts
                DockingWatcher pw = new DockingWatcher(); object po = new object(); float pd = 60f;
                for (int i = 0; i < 2000; i++) { if (i % 4 == 0) pd -= 2.1f * 0.02f; pw.Update(true, po, pd, -1f, 2.1f, 0.005f, t, -2.1f); }
                Check(Math.Abs(pw.ClosingSpeed - 2.1f) < 0.01f, "docking: the closing speed is the measured one", pw.ClosingSpeed.ToString("0.00"));
                pw.Reset(); pw.Resume();
                for (int i = 0; i < 100; i++) pw.Update(true, new object[] { po }[0], 20f - i * 0.02f, -1f, 0.2f, 0.1f, t, -0.2f);
                Check(pw.closePhase && pw.HoldsChat(t) && !pw.armed, "docking: the approach goes on after a switch to the other ship", null);
            }
            // normal approach from far away: closing at 1 m/s
            DockingWatcher dw = new DockingWatcher();
            object tgt = new object();
            int fires = 0; float d = 150f; int frames = 0, fireFrame = -1;
            while (d > 1f) { if (dw.Update(true, tgt, d, -1f, 1f, dt, t)) { fires++; fireFrame = frames; } d -= 1f * dt; frames++; }
            Check(fires == 1, "docking: approach from 150 m at 1 m/s gives exactly one call", "fires " + fires);
            float distAtFire = 150f - fireFrame * dt;
            Check(distAtFire < 50f && distAtFire > 47.5f, "docking: call about 1 s after crossing 50 m", "at " + distAtFire.ToString("0.0") + " m");

            // loaded next to a targeted vessel (never seen far): no call even when closing
            dw = new DockingWatcher(); fires = 0; d = 30f;
            for (int i = 0; i < 200; i++) { if (dw.Update(true, tgt, d, -1f, 0.5f, dt, t)) fires++; d -= 0.05f; }
            Check(fires == 0, "docking: no call when the target was never seen beyond 50 m (load next to it)", null);

            // after undock: reset, then moving away inside 50 m
            dw = new DockingWatcher();
            for (int i = 0; i < 20; i++) dw.Update(true, tgt, 80f, -1f, 0.5f, dt, t); // seen far earlier
            dw.Reset(); fires = 0; d = 1f;
            for (int i = 0; i < 300; i++) { if (dw.Update(true, tgt, d, -1f, 0.5f, dt, t)) fires++; d += 0.05f; }
            Check(fires == 0, "docking: no call after undock while drifting away", null);

            // seen far, but now parked inside 50 m (range not closing)
            dw = new DockingWatcher(); fires = 0;
            for (int i = 0; i < 20; i++) dw.Update(true, tgt, 60f, -1f, 0.1f, dt, t);
            for (int i = 0; i < 300; i++) if (dw.Update(true, tgt, 40f, -1f, 0.1f, dt, t)) fires++;
            Check(fires == 0, "docking: no call after a 20 m jump into range, then parked (range rate ~0)", null);
            dw = new DockingWatcher(); fires = 0; d = 60f;
            while (d > 45f) { dw.Update(true, tgt, d, -1f, 1f, dt, t); d -= 1f * dt; } // drifts in, stops right after 50 m
            for (int i = 0; i < 300; i++) if (dw.Update(true, tgt, 45f + 0.01f * (float)Math.Sin(i), -1f, 0.03f, dt, t)) fires++;
            int firesAfterStop = fires;
            Check(firesAfterStop <= 1, "docking: parked with jitter inside 50 m gives no repeated calls", "fires " + fires);
            // moving away inside 50 m after being far
            for (int i = 0; i < 100; i++) if (dw.Update(true, tgt, 40f + i * 0.05f, -1f, 0.5f, dt, t)) fires++;
            Check(fires == 0, "docking: no call while opening the range", null);

            // fast approach does not count
            dw = new DockingWatcher(); fires = 0; d = 120f;
            while (d > 5f) { if (dw.Update(true, tgt, d, -1f, 5f, dt, t)) fires++; d -= 5f * dt; }
            Check(fires == 0, "docking: fast approach (5 m/s) gives no call", null);

            // re-arm rules
            dw = new DockingWatcher(); d = 80f;
            while (d > 20f) { dw.Update(true, tgt, d, -1f, 1f, dt, t); d -= 0.1f; }
            Check(dw.fired && !dw.armed, "docking: disarmed after the call", null);
            dw.Update(true, tgt, 70f, -1f, 1f, dt, t);
            Check(!dw.armed, "docking: 70 m is not enough to re-arm after a call", null);
            dw.Update(true, tgt, 120f, -1f, 1f, dt, t);
            Check(dw.armed, "docking: re-armed beyond 100 m", null);
            dw.Update(true, new object(), 30f, -1f, 1f, dt, t);
            Check(!dw.armed && !dw.seenFar, "docking: new target starts unarmed until seen far", null);
            dw.OnDocked();
            Check(!dw.armed && !dw.seenFar, "docking: after docking the next approach must start far away", null);

            // guard uses the port distance, capped at dockGuardMax, ends when broken
            dw = new DockingWatcher();
            dw.Update(true, tgt, 6f, 2.5f, 0.2f, dt, t);
            Check(dw.InGuard(t), "docking guard: port distance 2.5 m engages (vessel distance 6 m)", null);
            dw.Update(true, tgt, 6f, 4f, 0.2f, dt, t);
            Check(!dw.InGuard(t), "docking guard: port distance 4 m does not", null);
            int guardFrames = 0;
            for (int i = 0; i < 100; i++) { dw.Update(true, tgt, 5f, 1f, 0.1f, dt, t); if (dw.InGuard(t)) guardFrames++; }
            Near(guardFrames * dt, 5.0 - dt, 0.15, "docking guard: capped at about 5 s per approach");
            dw = new DockingWatcher();
            dw.Update(true, tgt, 5f, 1f, 0.1f, dt, t);
            dw.BreakGuard();
            dw.Update(true, tgt, 5f, 1f, 0.1f, dt, t);
            Check(!dw.InGuard(t), "docking guard: ends when parts broke", null);
            dw.Update(false, null, 0f, -1f, 0f, dt, t);
            Check(!dw.InGuard(t) && !dw.hasTarget, "docking: no target, no guard", null);
        }
        {
            StressModel m = Fresh();
            FlightSample s = Calm(); s.omega = 1.5;
            m.QuietMotion(2f);
            m.AddImpulse(0.4f);
            Run(m, s, 1.9f, 0.02f);
            Check(m.stress == 0f && m.impulse == 0f, "docking quiet: spin and gentle impulses ignored for 2 s around contact", "stress " + m.stress);
            Run(m, s, 0.5f, 0.02f);
            Check(m.comp[StressModel.Spin] > 0f, "docking quiet: spin counts again afterwards", null);

            m = Fresh(); s = Calm();
            m.QuietMotion(2f);
            m.AddImpulse(0.4f, true);
            m.Tick(ref s, 0.02f);
            Check(m.impulse > 0.39f && m.comp[StressModel.Impulse] > 0.39f, "docking quiet: part deaths (critical impulse) still count", null);
            m.EndQuietMotion();
            s.omega = 6.0; Run(m, s, 0.1f, 0.02f);
            Check(m.comp[StressModel.Spin] > 0.99f, "docking quiet: EndQuietMotion restores spin at once", null);
        }

        // ---- warp ping cooldown, intercom pitch gap ----
        Check(DcMath.WarpPingAllowed(100f, -999f, 15f), "warp ping: first one allowed", null);
        Check(!DcMath.WarpPingAllowed(110f, 100f, 15f), "warp ping: no second ping within 15 s", null);
        Check(DcMath.WarpPingAllowed(116f, 100f, 15f), "warp ping: allowed again after 15 s", null);
        Near(DcMath.PairPitchNudge(1.00f, 1.20f, 0.05f), 1.0, 1e-6, "intercom pitch: no nudge when far apart");
        Near(1.02f * DcMath.PairPitchNudge(1.00f, 1.02f, 0.05f), 1.05, 1e-4, "intercom pitch: second voice pushed up to a 0.05 gap");
        Near(0.99f * DcMath.PairPitchNudge(1.00f, 0.99f, 0.05f), 0.95, 1e-4, "intercom pitch: second voice pushed down to a 0.05 gap");
        Near(1.00f * DcMath.PairPitchNudge(1.00f, 1.00f, 0.05f), 1.05, 1e-4, "intercom pitch: identical pitches get the full gap");
        Near(0.86f * DcMath.PairPitchNudge(0.87f, 0.86f, 0.05f, DcMath.CrewPitchMin, 1.12f), 0.92, 1e-4, "intercom pitch: near the crew floor the second voice goes up, not down");
        Check(DcMath.CrewPairNudge(1.00f, false, 0.99f, true, 0.05f, 1.12f) == 1f, "intercom pitch: a woman keeps her own pitch next to a man", null);
        Near(0.99f * DcMath.CrewPairNudge(1.00f, true, 0.99f, true, 0.05f, 1.12f), 1.0 + DcMath.CrewPitchGap(true), 1e-4, "intercom pitch: of two women the second one goes up");
        Near(0.99f * DcMath.CrewPairNudge(1.00f, false, 0.99f, false, 0.05f, 1.12f), 0.95, 1e-4, "intercom pitch: men as before");
        Near(1.11f * DcMath.PairPitchNudge(1.10f, 1.11f, 0.05f, DcMath.CrewPitchMin, 1.12f), 1.05, 1e-4, "intercom pitch: near the top the second voice goes down");
        {
            KerbalVoice jeb = KerbalVoice.Create("Jebediah Kerman", 0.5f, 0.5f, true), bob = KerbalVoice.Create("Bob Kerman", 0.5f, 0.5f, false);
            KerbalVoice val = KerbalVoice.Create("Valentina Kerman", 0.5f, 0.5f, true);
            float gap = Math.Abs(bob.basePitch - val.basePitch * DcMath.PairPitchNudge(bob.basePitch, val.basePitch, 0.05f));
            Check(gap >= 0.0499f, "intercom pitch: Bob and Val (1.076 vs 1.065) end up >= 0.05 apart", "gap " + gap.ToString("0.000"));
            Check(Math.Abs(jeb.basePitch - bob.basePitch) >= 0.05f, "intercom pitch: Jeb and Bob already distinct", null);
        }

        // ---- station mode and intercom ----
        Near(DcMath.MeanInterval(0f, 110f, 1f, 1f * 0.5f), 220.0, 0.01, "station: rate factor 0.5 doubles the quiet interval");
        Near(DcMath.IntercomInterval(240f, false, false, 2.5f, 2f), 240.0, 1e-3, "intercom: base interval 240 s");
        Near(DcMath.IntercomInterval(240f, true, false, 2.5f, 2f), 96.0, 1e-3, "intercom: station/base 2.5x more often");
        Near(DcMath.IntercomInterval(240f, false, true, 2.5f, 2f), 120.0, 1e-3, "intercom: quiet coast 2x more often");
        Near(DcMath.IntercomInterval(240f, true, true, 2.5f, 2f), 48.0, 1e-3, "intercom: station and quiet boosts combine");
        Check(KerbalVoice.Calmer(Band.Panic) == Band.Tense && KerbalVoice.Calmer(Band.Tense) == Band.Calm && KerbalVoice.Calmer(Band.Calm) == Band.Calm,
              "station: relaxed mix moves one band calmer", null);
        {
            List<KerbalVoice> crewList = new List<KerbalVoice>();
            crewList.Add(KerbalVoice.Create("Jebediah Kerman", 0.5f, 0.5f, true));
            KerbalVoice a, b;
            Random rng = new Random(3);
            Check(!KerbalVoice.PickPair(crewList, rng, out a, out b), "intercom: no chat with 1 crew", null);
            crewList.Add(KerbalVoice.Create("Bob Kerman", 0.3f, 0.1f, false));
            crewList.Add(KerbalVoice.Create("Bill Kerman", 0.5f, 0.8f, false));
            bool distinct = true;
            for (int i = 0; i < 10000; i++)
            {
                if (!KerbalVoice.PickPair(crewList, rng, out a, out b) || ReferenceEquals(a, b)) { distinct = false; break; }
            }
            Check(distinct, "intercom: always two different voices with 3 crew", null);
            crewList[1].outDueToG = true; crewList[2].outDueToG = true;
            Check(!KerbalVoice.PickPair(crewList, rng, out a, out b) && KerbalVoice.SpeakableCount(crewList) == 1,
                  "intercom: kerbals out due to G do not count", null);
        }

        // ---- crew voice mixer ----
        {
            Tuning mt = new Tuning();
            float defA = DcMath.CrewVoicePitch(1.05f, false, 0.5f, 0.2f, 0.5f, 1.12f, mt.genderPitchFemale, mt.genderPitchMale, 1f, false);
            Near(defA, DcMath.CrewPitch(1.05f, 0.5f, 0.2f, 0.5f, 1.12f), 1e-6, "voice mixer: default sliders change nothing");
            double manSt = 0, manEnSt = 0;
            foreach (RuntimeDelivery d in RuntimeDelivery.All) if (d.Kind == "m") manSt = d.PitchSt;
            foreach (RuntimeDelivery d in RuntimeDelivery.AllEnglish) if (d.Kind == "m") manEnSt = d.PitchSt;
            Check(manSt == 7.0 && manEnSt == 8.0, "voice mixer: the men are raised in the voice itself (same tempo), not with the slider (faster)",
                  manSt + " " + manEnSt);
            // a high female slider: two close kerbals stay apart, nobody is pressed onto the ceiling
            float f1 = DcMath.CrewVoicePitch(1.10f, true, 0f, 0f, 0f, 1.12f, 1.3f, mt.genderPitchMale, 1f, false);
            float f2 = DcMath.CrewVoicePitch(1.12f, true, 0f, 0f, 0f, 1.12f, 1.3f, mt.genderPitchMale, 1f, false);
            Check(f2 - f1 > 0.015f && f1 > 1.12f, "voice mixer: a raised gender slider keeps two kerbals apart", f1.ToString("0.000") + " " + f2.ToString("0.000"));
            // a low male slider is heard, also for the lowest kerbal (the factor comes after the floor)
            float lowDef = DcMath.CrewVoicePitch(DcMath.CrewPitchMin, false, 0f, 0f, 0f, 1.12f, mt.genderPitchFemale, mt.genderPitchMale, 1f, false);
            float lowSlid = DcMath.CrewVoicePitch(DcMath.CrewPitchMin, false, 0f, 0f, 0f, 1.12f, mt.genderPitchFemale, 0.8f, 1f, false);
            Check(lowSlid < lowDef - 0.05f, "voice mixer: lowering a gender slider is heard on the lowest kerbal", lowSlid.ToString("0.000"));
            // the male slider leaves the women alone and the other way around
            Near(DcMath.CrewVoicePitch(1f, true, 0f, 0f, 0f, 1.12f, mt.genderPitchFemale, 1.3f, 1f, false), 1.0, 1e-6,
                 "voice mixer: the male slider does not move a female voice");
            Near(DcMath.CrewVoicePitch(1f, false, 0f, 0f, 0f, 1.12f, 0.8f, DcMath.GenderPitchMale, 1.2f, false), 1.2, 1e-5,
                 "voice mixer: playback speed multiplies, the female slider does not move a male voice");
            // stress raises up to the ceiling, the ceiling holds before the mixer factors
            float calm = DcMath.CrewVoicePitch(1.05f, false, 0f, 0f, 3f, 1.2f, mt.genderPitchFemale, DcMath.GenderPitchMale, 1f, false);
            float hot = DcMath.CrewVoicePitch(1.05f, false, 1f, 0f, 3f, 1.2f, mt.genderPitchFemale, DcMath.GenderPitchMale, 1f, false);
            Check(hot > calm && hot <= 1.2f + 1e-5f, "voice mixer: stress pitch rises up to the ceiling", calm + " " + hot);
            bool sane = true;
            foreach (float bad in new[] { float.NaN, float.PositiveInfinity, -1f, 0f })
            {
                float p = DcMath.CrewVoicePitch(bad, true, bad, bad, bad, bad, bad, bad, bad, false);
                if (float.IsNaN(p) || float.IsInfinity(p) || p <= 0f || p > 3f) sane = false;
            }
            Check(sane, "voice mixer: NaN, infinite, zero and negative inputs give a playable pitch", null);
            // radio brightness: stress only ever darkens, also with the calm cutoff under the stress one
            Check(DcMath.CrewLowPass(1800f, 3200f, 1f, 1f, 0f, 1400f) <= DcMath.CrewLowPass(1800f, 3200f, 0f, 1f, 0f, 1400f) + 1e-3f
                  && Math.Abs(DcMath.CrewLowPass(4000f, 3200f, 1f, 1f, 0f, 1400f) - 3200f) < 1e-3f
                  && Math.Abs(DcMath.CrewLowPass(4000f, 3200f, 0f, 1f, 0f, 1400f) - 4000f) < 1e-3f
                  && DcMath.CrewLowPass(4000f, 3200f, 0f, 1f, 1f, 1400f) == 1400f
                  && DcMath.CrewLowPass(8000f, 3200f, 0.5f, 1.15f, 0f, 1400f) > DcMath.CrewLowPass(4000f, 3200f, 0.5f, 1.15f, 0f, 1400f),
                  "voice mixer: radio brightness, stress darkens, G darkens to the floor, a brighter slider stays brighter", null);
            // saved values out of range, broken or from an old version
            Tuning bt = new Tuning();
            bt.crewPitchMax = 1.0f; bt.genderPitchFemale = float.NaN; bt.genderPitchMale = 5f; bt.crewPlaybackSpeed = float.NaN;
            bt.crewLpCalm = 100f; bt.crewGritMix = -1f; bt.crewWobbleMix = 9f; bt.crewStressSemitones = float.PositiveInfinity;
            bt.Sanitize();
            Check(bt.crewPitchMax >= DcMath.CrewSpreadMax && bt.genderPitchFemale == DcMath.GenderPitchFemale && bt.genderPitchMale == 1.3f
                  && bt.crewPlaybackSpeed >= 0.75f && bt.crewPlaybackSpeed <= 1.25f && bt.crewLpCalm == 1800f && bt.crewGritMix == 1f
                  && bt.crewWobbleMix == 2f && bt.crewStressSemitones >= 0f && bt.crewStressSemitones <= 12f,
                  "voice mixer: a broken or out of range saved mixer is repaired, the ceiling never under the crew spread",
                  bt.crewPitchMax + " " + bt.genderPitchFemale + " " + bt.crewPlaybackSpeed + " " + bt.crewStressSemitones);
        }

        // ---- crew delivery ----
        Near(DcMath.CrewPitch(1.0f, 0f, 0f, 2f, 1.2f), 1.0, 1e-6, "pitch: calm kerbal at base pitch");
        Near(DcMath.CrewPitch(1.0f, 1f, 0f, 2f, 1.2f), Math.Pow(2, 2.0 / 12), 1e-4, "pitch: stress 1 adds 2 semitones (x1.122)");
        Near(DcMath.CrewPitch(1.12f, 1f, 0f, 2f, 1.2f), 1.2, 1e-6, "pitch: total capped at 1.2");
        Near(DcMath.CrewPitch(1.0f, 0f, 1f, 2f, 1.2f), 0.94, 1e-6, "pitch: full G strain lowers 6%");
        Near(DcMath.CrewPitch(0.82f, 0f, 1f, 0.5f, 1.12f), DcMath.CrewPitchMin, 1e-6, "pitch: a low kerbal under full G stays at the crew floor");
        Check(5.0 + 12.0 * Math.Log(DcMath.CrewPitch(0.5f, 0f, 1f, 0.5f, 1.12f), 2.0) > 2.0,
              "pitch: the playback pitch never undoes the male Kerbal shift (+5 st) to under +2 st", null);
        Near(DcMath.CrewPitch(1.0f, 1f, 0f, 0.5f, 1.12f, true), 1.0, 1e-6, "pitch: recorded panic clip gets no stress raise");
        Near(DcMath.CrewPitch(1.05f, 1f, 1f, 0.5f, 1.12f, true), 1.05 * 0.94, 1e-6, "pitch: recorded panic keeps base pitch and G drop");
        Near(DcMath.CrewPitch(1.0f, 1f, 0f, 0.5f, 1.12f, false), DcMath.CrewPitch(1.0f, 1f, 0f, 0.5f, 1.12f), 1e-6, "pitch: other clips unchanged");
        Check(DcMath.TruncFraction(1f, 0.85f, 0.8f, true) == 1f && Math.Abs(DcMath.TruncFraction(1f, 0.85f, 0.8f, false) - 0.8f) < 1e-6,
              "truncation: a recorded panic clip is never cut, other lines still are", null);
        Near(DcMath.CrewVolume(0f), 0.70, 1e-6, "volume: calm crew line 0.70");
        Near(DcMath.CrewVolume(1f), 0.90, 1e-6, "volume: full stress crew line 0.90 (about 2 dB louder)");
        Near(20 * Math.Log10(DcMath.CrewVolume(1f) / DcMath.CrewVolume(0f)), 2.18, 0.05, "volume: crew stress range about 2 dB");
        Check(DcMath.CrewVolume(5f) == DcMath.CrewVolume(1f) && DcMath.CalloutVolume(0f) > DcMath.CrewVolume(0f) && DcMath.McVolume == 0.75f,
              "volume: clamped, callouts a little higher, Mission Control steady", null);
        Near(DcMath.TruncFraction(0.8f, 0.85f, 0.8f), 1.0, 1e-6, "truncation: none below sk 0.85");
        Near(DcMath.TruncFraction(1.0f, 0.85f, 0.8f), 0.8, 1e-6, "truncation: at most 20% cut at sk 1");
        {
            Tuning t3 = new Tuning();
            Near(DcMath.DescentInterval(1f, t3.descentSlow, t3.descentFast), 1.5, 1e-6, "descent blips: never faster than 1.5 s");
            Near(DcMath.DescentInterval(0f, t3.descentSlow, t3.descentFast), 5.0, 1e-6, "descent blips: 5 s when barely descending");
            Check(t3.descentMaxH == 500f && t3.descentVolHi <= 0.5f, "descent blips: only below 500 m, softer volume", null);
        }

        // ---- intercom click ----
        {
            float[] c1 = ClickSynth.Generate(44100, 12345, 0.025f), c2 = ClickSynth.Generate(44100, 12345, 0.025f);
            float peak = 0f; double e1 = 0, e2 = 0;
            for (int i = 0; i < c1.Length; i++) { peak = Math.Max(peak, Math.Abs(c1[i])); if (i < c1.Length / 2) e1 += c1[i] * c1[i]; else e2 += c1[i] * c1[i]; }
            bool same = c1.Length == c2.Length; for (int i = 0; same && i < c1.Length; i++) same = c1[i] == c2[i];
            Check(c1.Length == 1102, "click: 25 ms at 44.1 kHz", "samples " + c1.Length);
            Near(peak, 0.8, 1e-4, "click: normalized to 0.8 peak");
            Check(Math.Abs(c1[c1.Length - 1]) < 1e-6 && e1 > e2, "click: decays and ends at zero", null);
            Check(same, "click: deterministic for a seed", null);
        }

        // ---- callouts (staging, parachutes) ----
        {
            CalloutGate g = new CalloutGate();
            Check(g.TryShared(10f, 1.5f), "callout: first stage callout allowed", null);
            Check(g.OnChutes(10.3f, 3, 0, 5f, 3f, 1.5f) == ChuteCallout.None, "callout: staging that deploys chutes gives no second callout within 1.5 s", null);
            Check(g.OnChutes(12f, 1, 0, 5f, 3f, 1.5f) == ChuteCallout.None, "callout: chutes of the same group (within 5 s) stay silent", null);
            Check(g.OnChutes(20f, 2, 0, 5f, 3f, 1.5f) == ChuteCallout.Semi, "callout: a new chute group speaks once", null);
            Check(g.OnChutes(21f, 1, 0, 5f, 3f, 1.5f) == ChuteCallout.None, "callout: second chute 1 s later is grouped", null);
            Check(g.OnChutes(22f, 0, 2, 5f, 3f, 1.5f) == ChuteCallout.None, "callout: full deployment within 3 s of semi is silent", null);
            Check(g.OnChutes(25f, 0, 1, 5f, 3f, 1.5f) == ChuteCallout.None, "callout: full-deploy group consumed (within 5 s)", null);
            Check(g.OnChutes(35f, 0, 2, 5f, 3f, 1.5f) == ChuteCallout.Full, "callout: full deployment later speaks once", null);
            Check(!g.TryShared(35.5f, 1.5f), "callout: staging 0.5 s after a chute callout is suppressed", null);
            Check(g.TryShared(37f, 1.5f), "callout: allowed again after 1.5 s", null);
            g = new CalloutGate();
            Check(g.OnChutes(10f, 0, 0, 5f, 3f, 1.5f, 2) == ChuteCallout.Drogue && g.OnChutes(10.5f, 0, 0, 5f, 3f, 1.5f, 1) == ChuteCallout.None
                  && g.OnChutes(13f, 3, 0, 5f, 3f, 1.5f) == ChuteCallout.Semi && g.OnChutes(20f, 0, 3, 5f, 3f, 1.5f) == ChuteCallout.Full,
                  "callout: the main chutes speak too when they open right after the drogues", null);
            Check(new CalloutGate().OnChutes(10f, 1, 0, 5f, 3f, 1.5f, 1) == ChuteCallout.Semi, "callout: main chutes go before drogues that open with them", null);
            ChuteState packed = ChuteNames.State("STOWED"), half = ChuteNames.State("SEMIDEPLOYED"), open = ChuteNames.State("DEPLOYED");
            Check(ChuteNames.State("ACTIVE") == packed && ChuteNames.State("PREDEPLOYED") == half && ChuteNames.State("LOWDEPLOYED") == half
                  && ChuteNames.State("CUT") == ChuteState.Cut && ChuteNames.State("") == ChuteState.None, "chute: the states of KSP, RealChute and FAR", null);
            Check(ChuteNames.Change(packed, half, false) == ChuteCallout.Semi && ChuteNames.Change(half, open, false) == ChuteCallout.Full
                  && ChuteNames.Change(packed, open, false) == ChuteCallout.Full && ChuteNames.Change(packed, open, true) == ChuteCallout.Drogue
                  && ChuteNames.Change(half, open, true) == ChuteCallout.None && ChuteNames.Change(open, ChuteState.Cut, false) == ChuteCallout.None
                  && ChuteNames.Change(ChuteState.None, open, false) == ChuteCallout.None, "chute: a drogue counts once, also when it opens at once", null);
            Check(ChuteNames.IsDrogue("RC_cone_double", "RealChute Cone Double Chute", 6, 50) && !ChuteNames.IsDrogue("RC_cone_double", null, 50, 50)
                  && !ChuteNames.IsDrogue("RC_radial", null, 30, 50) && !ChuteNames.IsDrogue("parachuteSingle", null, 0, 50),
                  "chute: RealChute drogues by their size", null);
            Check(ChuteNames.IsDrogue("radialDrogue", null) && ChuteNames.IsDrogue("parachuteDrogue", null)
                  && ChuteNames.IsDrogue("modChute", "Mk3 Drogue Chute") && !ChuteNames.IsDrogue("parachuteSingle", "Mk16 Parachute")
                  && !ChuteNames.IsDrogue(null, null),
                  "callout: drogues by part name or title, stock and modded", null);
            Check(PacingRules.ChutesOnlyStage(false, false, true) && !PacingRules.ChutesOnlyStage(true, false, true)
                  && !PacingRules.ChutesOnlyStage(false, true, true) && !PacingRules.ChutesOnlyStage(false, false, false),
                  "callout: a stage of parachutes only leaves the callout to the parachutes", null);
            // Kerbin: radius 600 km, atmosphere 70 km
            Check(PacingRules.StableOrbit(0.01, 680000, 670000) && !PacingRules.StableOrbit(0.01, 660000, 670000)
                  && !PacingRules.StableOrbit(1.2, 900000, 670000) && !PacingRules.StableOrbit(double.NaN, 680000, 670000),
                  "orbit: stable only closed and with the periapsis above the lowest safe orbit", null);
            Check(PacingRules.FuelLow(8, 1, 10) && PacingRules.FuelLow(10, 0.5, 10) && !PacingRules.FuelLow(12, 1, 10)
                  && !PacingRules.FuelLow(8, 0, 10) && !PacingRules.FuelLow(0.2, 1, 10) && !PacingRules.FuelLow(double.NaN, 1, 10),
                  "fuel: low fuel calls with the throttle open and some fuel left, never without a burning engine", null);
            // air pressure times speed in a normal entry on Kerbin from a rough simulation: 163 at 62 km, 903 at 55 km. KSP
            // starts the plasma at 500 and has it full at 2500, the radio goes at 0.35
            Check(!PacingRules.AirHot(DcMath.Ramp(0, 500, 2500)) && !PacingRules.AirHot(DcMath.Ramp(163, 500, 2500)) && PacingRules.AirHot(DcMath.Ramp(903, 500, 2500))
                  && PacingRules.HotPlasma < 0.3f, "entry heat: nothing at the top of the atmosphere, but before the radio blackout", null);
            var hotWords = new System.Text.RegularExpressions.Regex(@"\b(glow\w*|fire|flames? out|oven|cooking|hot in here|little hot|temperature('s| is)? rising|heating up|heat is|heat numbers)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var early = new List<string>();
            foreach (string file in new[] { "landing", "stress", "radio_chatter", "readout" })
            {
                string[] rows = System.IO.File.ReadAllLines("GameData/Lonapse/Phrases/Crew/" + file + ".tsv"), head = rows[0].Split('\t');
                int cPhase = Array.IndexOf(head, "phase"), cCause = Array.IndexOf(head, "cause"), cWhen = Array.IndexOf(head, "when"), cEn = Array.IndexOf(head, "english"), cSeq = Array.IndexOf(head, "seq"), cOn = Array.IndexOf(head, "trigger");
                foreach (string row in rows)
                {
                    string[] cell = row.Split('\t');
                    if (row.StartsWith("#") || cell.Length < head.Length || cell[cSeq] == "2") continue;
                    if (!(cell[cPhase] == "reentry" && cell[cCause] == "any") && !cell[cOn].EndsWith("entry_open")) continue;
                    if (hotWords.IsMatch(cell[cEn]) && !cell[cWhen].Contains("air_hot=1") && !cell[cEn].Contains("part with fire")) early.Add(cell[0]);
                }
            }
            Check(early.Count == 0, "entry heat: a line that opens about heat waits for hot air", string.Join(" ", early.ToArray()));
            Check(PacingRules.HomeRest(true, true, true, 0.3, 1) && !PacingRules.HomeRest(false, true, true, 0.3, 1)
                  && !PacingRules.HomeRest(true, false, true, 0.3, 1) && !PacingRules.HomeRest(true, true, false, 0.3, 1)
                  && !PacingRules.HomeRest(true, true, true, 3, 1),
                  "welcome home: only after a trip to space, at rest on the home body", null);
            CalloutGate g2 = new CalloutGate();
            Check(g2.OnChutes(5f, 1, 1, 5f, 3f, 1.5f) == ChuteCallout.Semi, "callout: semi and full in the same poll speak once (semi)", null);
        }
        {
            List<KerbalVoice> cl = new List<KerbalVoice>();
            KerbalVoice eng = KerbalVoice.Create("Bill Kerman", 0.5f, 0.8f, false);
            KerbalVoice pil = KerbalVoice.Create("Jebediah Kerman", 0.5f, 0.5f, true); pil.isPilot = true;
            cl.Add(eng); cl.Add(pil);
            Random rng = new Random(5);
            bool alwaysPilot = true;
            for (int i = 0; i < 200; i++) if (KerbalVoice.PickCallout(cl, rng) != pil) alwaysPilot = false;
            Check(alwaysPilot, "callout: the pilot speaks", null);
            pil.outDueToG = true;
            Check(KerbalVoice.PickCallout(cl, rng) == eng, "callout: falls back to other crew when the pilot is out", null);
            eng.outDueToG = true;
            Check(KerbalVoice.PickCallout(cl, rng) == null, "callout: nobody when all are out", null);
        }

        // ---- docking close-approach phase ----
        {
            Tuning t = new Tuning();
            DockingWatcher dw = new DockingWatcher();
            object tgt = new object();
            float dt = 0.1f, d = 80f;
            int started = 0, exchanges = 0; List<float> callouts = new List<float>();
            float inClose = 0f;
            while (d > 0.5f)
            {
                dw.Update(true, tgt, d, d, 0.5f, dt, t);
                if (dw.closePhaseJustStarted) { started++; dw.closePhaseJustStarted = false; }
                if (dw.calloutDue > 0f) { callouts.Add(dw.calloutDue); dw.calloutDue = -1f; }
                if (dw.closeExchangeDue) { exchanges++; dw.closeExchangeDue = false; }
                if (dw.closePhase) inClose += dt;
                d -= 0.5f * dt;
            }
            Check(started == 1, "docking close: phase starts once below 30 m", "started " + started);
            Check(callouts.Count == 3 && callouts[0] == 30f && callouts[1] == 15f && callouts[2] == 5f,
                  "docking close: callouts at 30, 15 and 5 m", "callouts " + string.Join(",", callouts.ConvertAll(x => x.ToString()).ToArray()));
            double expected = inClose / ((t.dockCloseMin + t.dockCloseMax) / 2.0);
            Check(exchanges >= 3 && exchanges <= 8, "docking close: exchanges every 8 to 15 s", "exchanges " + exchanges + " over " + inClose.ToString("0") + " s (about " + expected.ToString("0.0") + " expected)");
            dw.OnDocked();
            Check(!dw.closePhase, "docking close: ends on docking", null);

            // parked within 30 m: no phase, no callouts
            dw = new DockingWatcher();
            for (int i = 0; i < 30; i++) dw.Update(true, tgt, 60f, 60f, 0.1f, dt, t);
            int calls = 0;
            for (int i = 0; i < 300; i++) { dw.Update(true, tgt, 20f, 20f, 0.02f, dt, t); if (dw.calloutDue > 0f || dw.closeExchangeDue) calls++; dw.calloutDue = -1f; dw.closeExchangeDue = false; }
            Check(calls == 0 && !dw.closePhase, "docking close: nothing while parked (not closing)", null);

            // backing out beyond 40 m ends the phase
            dw = new DockingWatcher(); d = 60f;
            while (d > 25f) { dw.Update(true, tgt, d, d, 0.5f, dt, t); d -= 0.5f * dt; }
            bool wasClose = dw.closePhase;
            while (d < 45f) { dw.Update(true, tgt, d, d, 0.5f, dt, t); d += 0.5f * dt; }
            Check(wasClose && !dw.closePhase, "docking close: backing out beyond 40 m ends the phase", null);
        }

        // ---- settings migration ----
        {
            Settings old = new Settings();
            old.tuning.intercomInterval = 240f; old.tuning.stationMcFactor = 0.5f; old.tuning.descentMaxH = 3000f;
            old.tuning.descentFast = 0.25f; old.tuning.spinHi = 1.8f; old.maxCrewVoices = 3;
            old.rateMultiplier = 4f; old.crewVolume = 0.83f;
            List<string> reset = old.MigrateValues(2);
            Check(old.tuning.intercomInterval == 60f && old.tuning.stationMcFactor == 1f && old.tuning.descentMaxH == 500f
                  && old.tuning.descentFast == 1.5f && old.maxCrewVoices == 2,
                  "migration: changed defaults reset for a 0.2 file", reset.Count + " value(s) reset");
            Check(old.tuning.spinHi == 1.8f && old.rateMultiplier == 4f && old.crewVolume == 0.83f && old.tuningVersion == Tuning.CurrentVersion,
                  "migration: other user values kept, version bumped", null);
            Settings cur = new Settings(); cur.tuning.intercomInterval = 900f; cur.tuningVersion = Tuning.CurrentVersion;
            Check(cur.MigrateValues(Tuning.CurrentVersion).Count == 0 && cur.tuning.intercomInterval == 900f,
                  "migration: a current file is left alone", null);
        }

        // ---- stress-driven intercom ----
        {
            Tuning t = new Tuning();
            float lo = DcMath.IntercomInterval(t.intercomInterval, false, false, t.intercomStationBoost, t.intercomQuietBoost);
            Near(lo, 60.0, 1e-3, "intercom: 60 s on ordinary ships at stress 0");
            Near(DcMath.IntercomIntervalStress(lo, 0f, t.intercomStressMin, t.intercomStressPeak), 60.0, 1e-2, "intercom: stress 0 keeps the base interval");
            Near(DcMath.IntercomIntervalStress(lo, 0.3f, t.intercomStressMin, t.intercomStressPeak), Math.Sqrt(60.0 * 25.0), 0.05, "intercom: stress 0.3 is the log midpoint (~39 s)");
            Near(DcMath.IntercomIntervalStress(lo, 0.6f, t.intercomStressMin, t.intercomStressPeak), 25.0, 1e-3, "intercom: 25 s at stress 0.6");
            Near(DcMath.IntercomIntervalStress(lo, 0.68f, t.intercomStressMin, t.intercomStressPeak), 25.0, 1e-3, "intercom: flat above the peak");
            bool mono = true; float prev = float.MaxValue;
            for (int i = 0; i <= 70; i++) { float v = DcMath.IntercomIntervalStress(lo, i / 100f, 25f, 0.6f); if (v > prev + 1e-4f) mono = false; prev = v; }
            Check(mono, "intercom: interval never grows with stress", null);
            float st = DcMath.IntercomInterval(t.intercomInterval, true, false, t.intercomStationBoost, t.intercomQuietBoost);
            Near(DcMath.IntercomIntervalStress(st, 0f, 25f, 0.6f), 60.0, 1e-2, "intercom: stations get the same 60 s by default (boost 1)");
            Near(DcMath.IntercomInterval(t.intercomInterval, false, true, t.intercomStationBoost, t.intercomQuietBoost), 60.0, 1e-3, "intercom: quiet coasts get the same 60 s by default (boost 1)");
            Check(t.intercomMaxStress == 0.7f && t.intercomAbortStress > t.intercomMaxStress, "intercom: chats start below 0.7, abort slightly above", null);

            // delivery band follows each speaker's personal band
            KerbalVoice brave = KerbalVoice.Create("Valentina Kerman", 0.9f, 0.1f, true);
            KerbalVoice nervous = KerbalVoice.Create("Bill Kerman", 0.1f, 0.9f, false);
            brave.UpdateStress(0.5f); nervous.UpdateStress(0.5f);
            Check(KerbalVoice.FolderFor(brave.band) == "crew/calm" && KerbalVoice.FolderFor(nervous.band) != "crew/calm",
                  "intercom band: at stress 0.5 the brave kerbal stays calm, the nervous one does not",
                  brave.BandName + " / " + nervous.BandName);
            nervous.UpdateStress(0.68f);
            Check(KerbalVoice.FolderFor(nervous.band) == "crew/panic", "intercom band: nervous kerbal panics at 0.68", nervous.BandName + " sk " + nervous.sk.ToString("0.00"));

            // migration to version 4
            Settings m3 = new Settings(); m3.tuning.intercomInterval = 600f; m3.tuning.intercomMaxStress = 0.35f; m3.tuning.intercomAbortStress = 0.5f;
            m3.MigrateValues(3);
            Check(m3.tuning.intercomInterval == 60f && m3.tuning.intercomMaxStress == 0.7f && m3.tuning.intercomAbortStress == 0.78f,
                  "migration v4: old intercom defaults replaced", null);
            Settings mu = new Settings(); mu.tuning.intercomInterval = 450f;
            mu.MigrateValues(3);
            Check(mu.tuning.intercomInterval == 450f, "migration v4: a user-set intercom interval is kept", null);
            Settings m10 = new Settings(); m10.tuning.intercomInterval = 300f; m10.tuning.probeRateFactor = 1.5f; m10.subtitles = false;
            m10.MigrateValues(10);
            Check(m10.tuning.intercomInterval == 60f && m10.tuning.probeRateFactor == 1f && m10.subtitles,
                  "migration v11: old intercom, probe rate and subtitle defaults move", null);
            Settings m10u = new Settings(); m10u.tuning.intercomInterval = 450f; m10u.tuning.probeRateFactor = 2f;
            m10u.MigrateValues(10);
            Check(m10u.tuning.intercomInterval == 450f && m10u.tuning.probeRateFactor == 2f, "migration v11: user-set values are kept", null);
            Settings m11 = new Settings(); m11.runtimeVoice = false; m11.runtimeReports = false;
            m11.MigrateValues(11);
            Check(m11.runtimeVoice && !m11.runtimeReports, "migration v12: runtime voice on, a user-set report toggle is kept", null);
            Check(new Settings().runtimeVoice && new Settings().runtimeReports && new Settings().runtimeScience,
                  "defaults: all runtime voice settings are on", null);
            Settings m4 = new Settings(); m4.tuning.lightDelayMax = 2f;
            m4.MigrateValues(4);
            Check(m4.tuning.lightDelayMax == 10f, "migration v5: light delay up to 10 s replaces the old default", null);
            Settings m4u = new Settings(); m4u.tuning.lightDelayMax = 5f;
            m4u.MigrateValues(4);
            Check(m4u.tuning.lightDelayMax == 5f, "migration v5: a user-set light delay cap is kept", null);
            Settings big = new Settings(); big.tuning.lightDelayMax = 60f; big.Clamp();
            Check(big.tuning.lightDelayMax == 30f, "light delay: capped at 30 s", big.tuning.lightDelayMax.ToString());
            Settings full = new Settings(); full.tuning.lightDelayMax = 30f; full.Clamp();
            Check(full.tuning.lightDelayMax == 30f, "light delay: 30 s is allowed", null);
            Check(!new Settings().lightDelay, "defaults: light delay is off", null);

            // light delay curve: the slider value is the far end, nearby stays short, bad input gives no delay
            Check(Math.Abs(DcMath.LightDelay(12000, 10f) - 0.86f) < 0.05f, "light delay: Mun about 0.9 s at 10 s", DcMath.LightDelay(12000, 10f).ToString());
            Check(Math.Abs(DcMath.LightDelay(47000, 10f) - 1.9f) < 0.1f, "light delay: Minmus about 2 s at 10 s", DcMath.LightDelay(47000, 10f).ToString());
            float duna30 = DcMath.LightDelay(15e6, 30f);
            Check(duna30 > 20f && duna30 < 30f, "light delay: Duna gets most of a 30 s setting", duna30.ToString());
            Check(DcMath.LightDelay(1e12, 30f) == 30f && DcMath.LightDelay(1e12, 99f) == 30f, "light delay: never above the setting or 30 s", null);
            Check(DcMath.LightDelay(0, 30f) == 0f && DcMath.LightDelay(-5, 30f) == 0f && DcMath.LightDelay(double.NaN, 30f) == 0f
                  && DcMath.LightDelay(1e9, 0f) == 0f && DcMath.LightDelay(1e9, float.NaN) == 0f, "light delay: zero for bad distance or setting", null);
            Check(DcMath.LightDelay(5e6, 30f) > DcMath.LightDelay(5e5, 30f), "light delay: grows with distance", null);

            // far out, ping-pong scenes count their delayed MC turns
            Check(PacingRules.DelayedTurns(new[] { "crew", "mc", "crew", "mc" }) == 2, "delayed turns: crew mc crew mc has 2", null);
            Check(PacingRules.DelayedTurns(new[] { "mc", "crew" }) == 0, "delayed turns: MC first has no wait of its own", null);
            Check(PacingRules.DelayedTurns(new[] { "crew", "crew", "mc", "mc" }) == 1, "delayed turns: back to back MC lines wait once", null);
            Check(PacingRules.DelayedTurns(null) == 0 && PacingRules.DelayedTurns(new string[0]) == 0, "delayed turns: empty scene", null);
        }

        // ---- per-kerbal ----
        Near(KerbalVoice.Exponent(0.5f, 0.5f, false), 1.0, 1e-6, "exponent neutral kerbal = 1");
        Near(KerbalVoice.Exponent(1f, 0f, false), 0.4, 1e-6, "exponent brave+smart clamps to 0.4");
        Near(KerbalVoice.Exponent(0f, 1f, false), 1.8, 1e-6, "exponent nervous+dumb clamps to 1.8");
        Near(KerbalVoice.Exponent(0.5f, 0.5f, true), 0.75, 1e-6, "exponent badass x0.75");
        Near(KerbalVoice.PersonalStress(0.5f, 1f), 0.5, 1e-6, "sk = stress for e = 1");
        Check(KerbalVoice.PersonalStress(0.5f, 0.4f) < 0.5f && KerbalVoice.PersonalStress(0.5f, 1.8f) > 0.5f, "sk: brave damped, nervous amplified",
              "e 0.4 -> " + KerbalVoice.PersonalStress(0.5f, 0.4f).ToString("0.000") + ", e 1.8 -> " + KerbalVoice.PersonalStress(0.5f, 1.8f).ToString("0.000"));
        Near(KerbalVoice.TenseAt(0.5f, 0.5f), 0.30, 1e-6, "tenseAt neutral 0.30");
        Near(KerbalVoice.PanicAt(0.5f, 0.5f, false), 0.68, 1e-6, "panicAt neutral 0.68");
        Near(KerbalVoice.PanicAt(0.5f, 0.5f, true), 0.76, 1e-6, "panicAt badass +0.08");
        {
            Band b = Band.Calm;
            b = KerbalVoice.NextBand(b, 0.31f, 0.30f, 0.68f); Check(b == Band.Tense, "band: calm -> tense at 0.31", null);
            b = KerbalVoice.NextBand(b, 0.27f, 0.30f, 0.68f); Check(b == Band.Tense, "band: hysteresis keeps tense at 0.27", null);
            b = KerbalVoice.NextBand(b, 0.25f, 0.30f, 0.68f); Check(b == Band.Calm, "band: tense -> calm below 0.26", null);
            b = KerbalVoice.NextBand(b, 0.70f, 0.30f, 0.68f); Check(b == Band.Panic, "band: calm -> panic at 0.70", null);
            b = KerbalVoice.NextBand(b, 0.65f, 0.30f, 0.68f); Check(b == Band.Panic, "band: hysteresis keeps panic at 0.65", null);
            b = KerbalVoice.NextBand(b, 0.63f, 0.30f, 0.68f); Check(b == Band.Tense, "band: panic -> tense below 0.64", null);
        }
        {
            List<KerbalVoice> list = new List<KerbalVoice>();
            list.Add(KerbalVoice.Create("A", 0.5f, 0.5f, false));
            list.Add(KerbalVoice.Create("B", 0.5f, 0.5f, false));
            Random rng = new Random(7);
            int prevPicked = 0, n = 100000;
            for (int i = 0; i < n; i++) if (KerbalVoice.Pick(list, list[0], rng) == list[0]) prevPicked++;
            Near(prevPicked / (double)n, 0.4 * 0.3 / (0.4 * 0.3 + 0.3), 0.01, "speaker: previous speaker weight x0.4");
            list[0].outDueToG = true; list[1].outDueToG = true;
            Check(KerbalVoice.Pick(list, null, rng) == null, "speaker: none when all are out due to G", null);
        }

        // ---- shuffle bag ----
        foreach (int count in new int[] { 1, 2, 3, 4, 10, 24 })
        {
            ShuffleBag bag = new ShuffleBag(count);
            Random rng = new Random(count);
            int window = Math.Min(3, count - 1);
            List<int> hist = new List<int>();
            bool ok = true; int[] seen = new int[count];
            for (int i = 0; i < 20000; i++)
            {
                int k = bag.Next(rng);
                if (k < 0 || k >= count) { ok = false; break; }
                seen[k]++;
                for (int j = Math.Max(0, hist.Count - window); j < hist.Count; j++) if (hist[j] == k) ok = false;
                hist.Add(k);
            }
            bool all = true; for (int i = 0; i < count; i++) if (seen[i] == 0) all = false;
            Check(ok && all, "shuffle bag n=" + count + ": no repeat within last " + window + ", all clips used", null);
        }
        Check(new ShuffleBag(0).Next(new Random(1)) == -1, "shuffle bag empty returns -1", null);

        // ---- settings sanitizing ----
        {
            Settings s = new Settings();
            s.rateMultiplier = 10f; s.masterVolume = float.NaN; s.maxCrewVoices = 9;
            s.tuning.decayTau = float.NaN; s.tuning.spinHi = 0.1f; s.tuning.gateFadeTime = 2f;
            s.Clamp();
            Check(s.rateMultiplier == 4f && s.masterVolume == 0f && s.maxCrewVoices == 3, "settings clamp", null);
            Check(s.tuning.decayTau == 9f && s.tuning.spinHi > s.tuning.spinLo && s.tuning.gateFadeTime <= 0.45f,
                  "tuning sanitize: NaN -> default, hi > lo, gate fade <= 0.45 s", null);
        }

        CoreModuleTests.Run();
        StressCrewTests.Run();
        PhraseTableTests.Run();
        PersonalityTests.Run();

        // ---- Lonapse phrase table (self-contained block, src/Phrases/PhraseTable.cs) ----
        {
            Check(LonapseText.ReverseWord("hola") == "aloh", "lonapse: hola -> aloh", null);
            string espanol = "espa\u00f1ol";
            string espanolNfd = "espan\u0303ol";
            Check(LonapseText.ReverseText("Espa\u00f1ol") == "lo\u00f1apsE", "lonapse: Espanol (NFC) -> lo\u00f1apsE", null);
            Check(LonapseText.ReverseText("Espan\u0303ol") == "lo\u00f1apsE", "lonapse: Espanol (NFD) -> lo\u00f1apsE after NFC", null);
            Check(LonapseText.ReverseText(espanol) == "lo\u00f1apse", "lonapse: lowercase espanol keeps its case -> lo\u00f1apse", null);
            Check(LonapseText.ReverseText(espanolNfd) == LonapseText.ReverseText(espanol), "lonapse: NFD and NFC give identical output", null);
            Check(LonapseText.ReverseText("¿Qué tal?") == "¿éuQ lat?", "lonapse: punctuation and spaces stay in place", null);
            Check(LonapseText.ReverseText("Separación") == "nóicarapeS", "lonapse: Separacion -> noicarapeS (accent stays on its letter)", null);
            Check(LonapseText.ReverseText("") == "", "lonapse: empty text", null);
            string marks = "ÁÉÍÓÚáéíóúÜüñÑ";
            Check(LonapseText.ComposeSpanish(marks) == marks.Normalize(System.Text.NormalizationForm.FormC),
                  "lonapse: hand-made composition equals NFC for Spanish marks", null);
            Check(LonapseText.ComposeSpanish(espanolNfd) == espanol, "lonapse: hand-made composition of espanol", null);

            List<string> good = new List<string> {
                "# comment line",
                "clip_key\tevent\tseverity\tband\trole\tscene\tseq\tgender\tspanish",
                "stg_a_1\tstaging\tcallout\tnone\tcrew\tstg_a\t1\tboth\tSeparación",
                "stg_a_2\tstaging\tcallout\tnone\tmc\tstg_a\t2\tm\tRecibido",
                "chat_c_1\tchatter\tchatter\tcalm\tcrew\tchat_c\t1\tboth\tHola mundo" };
            List<string> errs = new List<string>();
            PhraseTable t = PhraseTable.Parse(good, errs);
            Check(errs.Count == 0 && t.Count == 3, "phrase table: good rows parse, comments skipped", errs.Count + " errors");
            Check(t.Get("chat_c_1") != null && t.Get("chat_c_1").LonapseText == "aloH odnum", "phrase table: lonapse computed when column is absent", null);
            Check(t.Find("staging", "none", "crew").Count == 1 && t.Find("staging", "none", "mc").Count == 1, "phrase table: Find by event, band, role", null);
            Check(LonapseText.SubtitleFor(t, "chat_c_1") == "aloH odnum" && LonapseText.SubtitleFor(t, "nope") == null,
                  "subtitle: without an english column the Lonapse text, unknown key gives null", null);

            // english column (subtitles): last column in the source and in the built table
            List<string> en = new List<string> {
                "clip_key\tevent\tseverity\tband\trole\tscene\tseq\tgender\tspanish\tenglish",
                "e_1\tchatter\tchatter\tcalm\tcrew\te_1\t1\tboth\tHola mundo\tHello world",
                "e_2\tchatter\tchatter\tcalm\tcrew\te_2\t1\tboth\tHola\t" };
            List<string> errEn = new List<string>();
            PhraseTable te = PhraseTable.Parse(en, errEn);
            Check(te.Count == 1 && errEn.Count == 1 && LonapseText.SubtitleFor(te, "e_1") == "Hello world" && te.Get("e_1").LonapseText == "aloH odnum",
                  "subtitle: english column gives English only, an empty english is an error", errEn.Count + " errors");
            List<string> enBuilt = new List<string> {
                "clip_key\tevent\tseverity\tband\trole\tscene\tseq\tgender\tspanish\tlonapse_text\tfolder\tenglish",
                "e_1\tchatter\tchatter\tcalm\tcrew\te_1\t1\tboth\tHola\taloH\tcrew/calm\tHello" };
            List<string> errEnB = new List<string>();
            PhraseTable teb = PhraseTable.Parse(enBuilt, errEnB);
            Check(errEnB.Count == 0 && teb.Count == 1 && teb.Get("e_1").English == "Hello" && teb.Get("e_1").Folder == "crew/calm",
                  "phrase table: built table with folder and english parses", errEnB.Count + " errors");
            {
                KerbalVoice k1 = KerbalVoice.Create("Jebediah Kerman", 0.5f, 0.5f, true);
                KerbalVoice k2 = KerbalVoice.Create("Bill Kerman", 0.5f, 0.5f, false);
                List<KerbalVoice> cr = new List<KerbalVoice> { k1, k2 };
                bool before = KerbalVoice.AnyPanic(cr);
                k2.band = Band.Panic;
                Check(!before && KerbalVoice.AnyPanic(cr), "alarm: AnyPanic only when a kerbal is in the panic band", null);
            }
            Check(PacingRules.ClassifyStage(true, false) == StageKind.Separation && PacingRules.ClassifyStage(true, true) == StageKind.Separation
                  && PacingRules.ClassifyStage(false, true) == StageKind.Ignition && PacingRules.ClassifyStage(false, false) == StageKind.Any,
                  "staging: decoupler gives separation (also with an engine), engine alone ignition, neither neutral", null);
            {
                var stage = new StagePoll();
                stage.Reset(2); stage.Scan(160, 4);
                stage.TopologyChanged(10f);
                Check(stage.Poll(10.122f, 1, 158, 4) == StagePollResult.None
                      && stage.Poll(11.4f, 1, 158, 4) == StagePollResult.None
                      && stage.Poll(12f, 1, 158, 4) == StagePollResult.None,
                      "staging: logged station undock renumbers 2 to 1 and loses parts without a callout", null);
                Check(stage.Poll(12.1f, 0, 158, 5) == StagePollResult.Fired && stage.To == 0,
                      "staging: fallback detects real ignition after undocking settles", null);
                stage.Reset(3); stage.Scan(50, 0);
                Check(stage.Poll(20f, 2, 50, 0) == StagePollResult.None && stage.Pending,
                      "staging: stage-number change alone waits for physical proof", null);
                stage.TopologyChanged(20.1f);
                Check(!stage.Pending && stage.Poll(20.2f, 1, 40, 0) == StagePollResult.None
                      && stage.Poll(22f, 1, 40, 0) == StagePollResult.None,
                      "staging: undocking cancels an already pending fallback and discards stale part counts", null);
                stage.Reset(3); stage.Scan(50, 0);
                Check(stage.Poll(30f, 2, 49, 0) == StagePollResult.Fired,
                      "staging: real separation still works when the activation event is missing", null);
                stage.Reset(3); stage.Scan(50, 0); stage.Activated(40f);
                Check(stage.Poll(40.1f, 2, 49, 1) == StagePollResult.None && !stage.Pending,
                      "staging: explicit activation is not duplicated by the fallback", null);
                stage.Reset(3); stage.Scan(50, 0);
                stage.Poll(50f, 2, 50, 0);
                Check(stage.Poll(51.6f, 2, 50, 0) == StagePollResult.Reordered,
                      "staging: editing stage order without firing anything stays silent", null);
                stage.TopologyChanged(60f);
                stage.Poll(60.1f, 1, 200, 6);
                stage.Reset(1);
                Check(stage.Poll(60.2f, 0, 40, 0) == StagePollResult.None,
                      "staging: switching to the undocked vessel retains topology settling protection", null);
            }
            Check(ProbeRules.StationChecks(true, "auto", 0.1f, 0.45f, 0.6f)
                  && ProbeRules.StationChecks(true, "check", 0.1f, 0.45f, 0.6f)
                  && !ProbeRules.StationChecks(true, "exchange", 0.1f, 0.45f, 0.6f)
                  && !ProbeRules.StationChecks(false, "auto", 0.1f, 0.45f, 0.6f),
                  "probe station: healthy stations use one check-in schedule, ships and explicit exchanges keep normal traffic", null);
            Check(!ProbeRules.StationChecks(true, "auto", 0.45f, 0.45f, 0.6f)
                  && !ProbeRules.StationChecks(true, "check", 0.8f, 0.45f, 0.6f),
                  "probe station: stressed probes keep their normal safety conversation even with station check style", null);
            Check(PacingRules.StagingSceneKind("staging_ign_s1", "any") == StageKind.Ignition && PacingRules.StagingSceneKind("staging_any_01", "any") == StageKind.Any
                  && PacingRules.StagingSceneKind("staging_s1", "any") == StageKind.Separation && PacingRules.StagingSceneKind("staging_01", "any") == StageKind.Separation,
                  "staging: scene ids map to separation, ignition and neutral", null);
            ScreamTests.Run((ok, name, detail) => Check(ok, name, detail));
            LidTests.Run((ok, name, detail) => Check(ok, name, detail));
            EmotionTests.Run((ok, name, detail) => Check(ok, name, detail));
            MoodTests.Run(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "../../GameData/Lonapse/Phrases/moods.tsv"), Check);
            FlightLogTests.Run((ok, name, detail) => Check(ok, name, detail));
            DebriefTests.Run((ok, name, detail) => Check(ok, name, detail));
            TouristTests.Run((ok, name, detail) => Check(ok, name, detail));
            SceneTimingTests.Run((ok, name, detail) => Check(ok, name, detail));
            RoverTests.Run((ok, name, detail) => Check(ok, name, detail));
            SpinTests.Run((ok, name, detail) => Check(ok, name, detail));
            HeliTests.Run((ok, name, detail) => Check(ok, name, detail));

            // generated file: lonapse_text column is read as written
            List<string> gen = new List<string> {
                "clip_key\tevent\tseverity\tband\trole\tscene\tseq\tgender\tspanish\tlonapse_text",
                "a_1\tchatter\tchatter\tcalm\tcrew\ta\t1\tboth\tHola\taloH" };
            List<string> errsGen = new List<string>();
            PhraseTable tg = PhraseTable.Parse(gen, errsGen);
            Check(errsGen.Count == 0 && tg.Get("a_1").LonapseText == "aloH", "phrase table: lonapse_text column is used as written", null);

            // each bad row is reported and skipped, parsing goes on
            string[] badRows = {
                "b_1\tbogus\tchatter\tcalm\tcrew\tb_1\t1\tboth\tHola",
                "b_2\tchatter\tchatter\tcalm\tcrew\tb_2\t0\tboth\tHola",
                "b_3\tchatter\tchatter\tcalm\tmc\tb_3\t1\tf\tHola",
                "b_4\tchatter\tchatter\tcalm\tcrew\tb_4\t1\tboth\t",
                "Bad-Key\tchatter\tchatter\tcalm\tcrew\tbk\t1\tboth\tHola",
                "b_6\tchatter\tchatter\tcalm\tcrew\tb_6\t1\tboth",
                "chat_c_1\tchatter\tchatter\tcalm\tcrew\tchat_c\t2\tboth\tOtra",
                "b_8\tchatter\tchatter\ttense\tcrew\tchat_c\t2\tboth\tOtra" };
            List<string> lines = new List<string> { good[1] };
            lines.Add(good[4]);
            lines.AddRange(badRows);
            List<string> errBad = new List<string>();
            PhraseTable tb = PhraseTable.Parse(lines, errBad);
            Check(tb.Count == 1 && errBad.Count == badRows.Length, "phrase table: each bad row reported and skipped (" + errBad.Count + " errors)", null);

            List<string> errHead = new List<string>();
            Check(PhraseTable.Parse(new List<string> { "clip\tevent" }, errHead).Count == 0 && errHead.Count == 1,
                  "phrase table: wrong header rejected", null);

            // the source tables in audio/legacy/lonapse/phrases and, when built, the generated phrases.tsv
            string here = System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
            PhraseTableTests.SourceTables(System.IO.Path.GetFullPath(System.IO.Path.Combine(here, "../../audio/legacy/lonapse/phrases")));

            string builtPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(here, "../../audio/build/lonapse/phrases.tsv"));
            if (System.IO.File.Exists(builtPath))
            {
                List<string> e2 = new List<string>();
                PhraseTable built = PhraseTable.Parse(new List<string>(System.IO.File.ReadAllLines(builtPath, System.Text.Encoding.UTF8)), e2);
                bool same = true;
                foreach (PhraseEntry pe in built.Entries)
                {
                    if (pe.LonapseText != LonapseText.ReverseText(pe.Spanish)) same = false;
                }
                Check(e2.Count == 0 && built.Count >= 40 && same, "phrase table: built phrases.tsv parses, lonapse_text matches ReverseText (" + built.Count + " rows)", e2.Count + " errors");
                // Parse rejects a folder column that disagrees with FolderFor, so e2 == 0 means the Python and
                // C# folder rules agree on every row. Also check every clip of the table exists on disk.
                string sounds = System.IO.Path.GetFullPath(System.IO.Path.Combine(here, "../../audio/build/Sounds"));
                int missing = 0;
                string firstMissing = null;
                foreach (PhraseEntry pe in built.Entries)
                {
                    if (pe.SubtitleOnly) continue; // probe rows make no clip
                    List<string> gs = new List<string>();
                    string fixedG = PhraseTable.FixedGender(pe.Role);
                    if (fixedG != null) gs.Add(fixedG);
                    else
                    {
                        if (pe.Gender != "f") gs.Add("m");
                        if (pe.Gender != "m") gs.Add("f");
                    }
                    foreach (string g in gs)
                    {
                        string p = System.IO.Path.Combine(sounds, pe.Folder + "/" + pe.ClipKey + "_" + g + ".ogg");
                        if (!System.IO.File.Exists(p)) { missing++; if (firstMissing == null) firstMissing = p; }
                    }
                }
                Check(missing == 0, "phrase table: every built row has its clips in Sounds/<folder>/", missing + " missing, e.g. " + firstMissing);
            }
            else Console.WriteLine("SKIP  phrase table: built phrases.tsv not found (run audio/build_lonapse.py first)");

            // folder rule: crew/control folder per band
            Check(PhraseTable.FolderFor("crew", "callout", "none", "staging") == "crew/callout", "folder: crew callout", null);
            Check(PhraseTable.FolderFor("crew", "chatter", "none", "relief") == "crew/relief", "folder: crew relief", null);
            Check(PhraseTable.FolderFor("crew", "chatter", "panic", "chatter") == "crew/panic", "folder: crew panic", null);
            Check(PhraseTable.FolderFor("crew", "chatter", "none", "touchdown") == "crew/calm", "folder: crew band none goes to calm", null);
            Check(PhraseTable.FolderFor("mc", "callout", "none", "staging") == "control/calm", "folder: mc callout goes to control/calm", null);
            Check(PhraseTable.FolderFor("mc", "warning", "tense", "burn_soon") == "control/tense", "folder: mc tense", null);
            Check(PhraseTable.FolderFor("mc", "chatter", "panic", "chatter") == "control/tense", "folder: mc panic goes to control/tense", null);
            List<string> eBadFolder = new List<string>();
            PhraseTable.Parse(new List<string> {
                "clip_key\tevent\tseverity\tband\trole\tscene\tseq\tgender\tspanish\tlonapse_text\tfolder",
                "k1\tchatter\tchatter\tcalm\tcrew\ts1\t1\tboth\tHola\taloH\tcrew/panic" }, eBadFolder);
            Check(eBadFolder.Count == 1, "folder: a folder column that breaks the rule is rejected", eBadFolder.Count.ToString());

            // ---- scenes ----
            {
                List<string> es = new List<string>();
                PhraseTable st = PhraseTable.Parse(new List<string> {
                    "clip_key\tevent\tseverity\tband\trole\tscene\tseq\tgender\tspanish",
                    "a2\tchatter\tchatter\tcalm\tmc\tsa\t2\tm\tRecibido",
                    "a1\tchatter\tchatter\tcalm\tcrew\tsa\t1\tboth\tTodo bien",
                    "b1\tchatter\tchatter\tcalm\tcrew\tsb\t1\tm\tUno",
                    "b2\tchatter\tchatter\tcalm\tcrew\tsb\t2\tboth\tDos",
                    "c1\tchatter\tchatter\ttense\tcrew\tsc\t1\tboth\tTres" }, es);
                Check(es.Count == 0 && st.Scenes.Count == 3, "scene: rows group into 3 scenes", es.Count + " errors, " + st.Scenes.Count);
                PhraseScene sa = st.Scenes[0], sb2 = st.Scenes[1];
                Check(sa.Lines[0].ClipKey == "a1" && sa.Lines[1].ClipKey == "a2", "scene: lines sorted by seq", sa.Lines[0].ClipKey);
                Check(!sa.IsIntercom && sa.McLines == 1 && sa.CrewLines == 1, "scene: crew plus MC is a radio exchange", null);
                Check(sb2.IsIntercom, "scene: two crew-only lines are an intercom talk", null);
                Check(sb2.GenderOk(false) && !sb2.GenderOk(true), "scene: a male-only line rules out a female speaker", null);
                Check(sa.GenderOk(true), "scene: MC lines do not count for the crew gender", null);
                Check(st.ScenesFor("chatter", "calm", null).Count == 2 && st.ScenesFor("chatter", null, x => x.IsIntercom).Count == 1,
                      "scene: ScenesFor filters by event, band and predicate", null);
                Random pr = new Random(3);
                List<PhraseScene> two = st.ScenesFor("chatter", "calm", null);
                bool avoided = true;
                for (int i = 0; i < 50; i++) if (PhraseTable.Pick(two, pr, "sa").Id == "sa") avoided = false;
                Check(avoided, "scene: Pick avoids the last scene when there is another", null);
                Check(PhraseTable.Pick(st.ScenesFor("chatter", "tense", null), pr, "sc").Id == "sc", "scene: Pick returns the only scene even when it was the last", null);
                Check(PhraseTable.Pick(new List<PhraseScene>(), pr, null) == null, "scene: Pick on an empty list gives null", null);
            }
            string builtScenes = System.IO.Path.GetFullPath(System.IO.Path.Combine(here, "../../audio/build/lonapse/phrases.tsv"));
            if (System.IO.File.Exists(builtScenes))
            {
                PhraseTable bt = PhraseTable.Parse(new List<string>(System.IO.File.ReadAllLines(builtScenes, System.Text.Encoding.UTF8)), new List<string>());
                string[] needEvents = { "staging", "chute_semi", "chute_full", "throttle_full", "throttle_cut", "touchdown", "splashdown",
                                        "relief", "dock_approach", "dock_close", "dock_hard", "docked", "plan_node", "burn_soon",
                                        "station_check", "eva_check", "eva_fall" };
                string lack = null;
                foreach (string ev in needEvents) if (bt.ScenesFor(ev, null, null).Count == 0 && lack == null) lack = ev;
                Check(lack == null, "scene: the built table has a scene for every event the director uses", lack);
                string[] callouts = { "staging", "chute_semi", "chute_full", "throttle_full", "throttle_cut" };
                string bad = null;
                foreach (string ev in callouts)
                    if (bt.ScenesFor(ev, null, x => x.Lines[0].Role == "crew").Count == 0 && bad == null) bad = ev;
                Check(bad == null, "scene: every callout event has a scene that starts with a crew line", bad);
                int radio = 0, intercom = 0;
                foreach (string b in new[] { "calm", "tense", "panic" })
                {
                    radio += bt.ScenesFor("chatter", b, x => !x.IsIntercom && x.GenderOk(true) && x.GenderOk(false)).Count > 0 ? 1 : 0;
                }
                intercom = bt.ScenesFor("chatter", null, x => x.IsIntercom).Count;
                Check(radio == 3 && intercom >= 2, "scene: radio chatter for both genders in every band, and intercom scenes", radio + " bands, " + intercom + " intercom");
            }

            // ---- launch countdown (counts up in Lonapse) ----
            {
                LaunchCountdown lc = new LaunchCountdown(0.6f, 1f);
                Check(lc.Update(1f) == 0 && !lc.Running, "countdown: nothing before Start", null);
                lc.Start();
                var said = new List<int>();
                float tt = 0f;
                while (lc.Running && tt < 30f) { int st = lc.Update(0.1f); tt += 0.1f; if (st != 0) said.Add(st); }
                bool order = said.Count == 11;
                for (int i = 0; i < said.Count; i++) if (said[i] != i + 1) order = false;
                Check(order, "countdown: says 1 to 10 then liftoff, once each", string.Join(",", said));
                Check(tt > 10.4f && tt < 10.8f, "countdown: liftoff about 10.6 s after Start", tt.ToString("0.0"));
                Check(LaunchCountdown.ClipKey(1) == "countdown_01" && LaunchCountdown.ClipKey(10) == "countdown_10"
                      && LaunchCountdown.ClipKey(LaunchCountdown.Liftoff) == "countdown_liftoff" && LaunchCountdown.ClipKey(0) == null,
                      "countdown: clip keys", null);
                lc.Start(); lc.Update(2f); lc.Abort();
                Check(!lc.Running && lc.Update(5f) == 0, "countdown: Abort stops it", null);
            }
            if (System.IO.File.Exists(builtScenes))
            {
                PhraseTable ct = PhraseTable.Parse(new List<string>(System.IO.File.ReadAllLines(builtScenes, System.Text.Encoding.UTF8)), new List<string>());
                bool allKeys = ct.Get(LaunchCountdown.AbortKey) != null;
                for (int i = 1; i <= LaunchCountdown.Liftoff; i++) if (ct.Get(LaunchCountdown.ClipKey(i)) == null) allKeys = false;
                Check(allKeys, "countdown: the built table has every countdown clip and the abort scream", null);
            }

            // ---- pacing rules (11, 14, 18) ----
            Check(PacingRules.StationChoice("auto", 0.2f, 0.6f) == StationAction.Check && PacingRules.StationChoice("auto", 0.7f, 0.6f) == StationAction.Exchange,
                  "station: auto is check-in below burstBand and exchange above", null);
            Check(PacingRules.StationChoice("check", 0.9f, 0.6f) == StationAction.Check && PacingRules.StationChoice("exchange", 0.1f, 0.6f) == StationAction.Exchange,
                  "station: forced styles ignore stress", null);
            Check(DcMath.GroundHeight(800, 800, -2500, true) == 800 && DcMath.GroundHeight(800, 800, -2500, false) == 3300
                  && DcMath.GroundHeight(300, 1300, 1000, false) == 300 && DcMath.GroundHeight(40, -2460, -2500, false) == 40, "height: to the water over the sea, to the ground below zero", null);
            Check(PacingRules.PlanNews(0, 1, false) && PacingRules.PlanNews(1, 1, false) && !PacingRules.PlanNews(2, 1, false)
                  && PacingRules.PlanNews(2, 1, true) && !PacingRules.PlanNews(1, 0, true), "plan: deleting a flown node is no new plan", null);
            Check(PacingRules.PlanSignature(1, new[] { 100.2 }, new[] { 50.0 }) == PacingRules.PlanSignature(1, new[] { 100.1 }, new[] { 50.02 }),
                  "plan: UT jitter under 0.25 s and tiny dv changes keep the signature", null);
            Check(PacingRules.PlanSignature(1, new[] { 100.0 }, new[] { 50.0 }) != PacingRules.PlanSignature(1, new[] { 130.0 }, new[] { 50.0 })
                  && PacingRules.PlanSignature(1, new[] { 100.0 }, new[] { 50.0 }) != PacingRules.PlanSignature(2, new[] { 100.0, 200.0 }, new[] { 50.0, 1.0 }),
                  "plan: moving a node or adding one changes the signature", null);
            Check(!PacingRules.PanicAllowed(10f, 5f, 8f, true) && PacingRules.PanicAllowed(14f, 5f, 8f, true) && !PacingRules.PanicAllowed(14f, 5f, 8f, false),
                  "panic: global gap and speaker cooldown both gate a panic line", null);
            Check(PacingRules.VoiceBand("tense", true) == "panic" && PacingRules.VoiceBand("tense", false) == "tense"
                  && PacingRules.VoiceBand("calm", true) == "calm" && PacingRules.VoiceBand("panic", false) == "panic",
                  "panic: a kerbal who panics says a tense line scared, a calm line stays calm", null);
            DangerTests();
            Escalation many = new Escalation();
            for (int i = 0; i < 10; i++) many.Bump(4f);
            Check(many.Offset(0.04f, Math.Min(0.16f, PacingRules.PanicMaxOffset)) <= PacingRules.PanicMaxOffset + 1e-6f,
                  "panic: a row of panic lines hardly raises the threshold", null);

            // ---- air arbiter: intercom vs radio (intercom over the radio) ----
            Check(!AirRules.IntercomMayStart(true, false, false, 99f) && !AirRules.IntercomMayStart(false, true, false, 99f)
                  && !AirRules.IntercomMayStart(false, false, true, 99f), "air: no chat while the radio plays, is queued or pending", null);
            Check(!AirRules.IntercomMayStart(false, false, false, 1.9f) && AirRules.IntercomMayStart(false, false, false, 2.0f),
                  "air: a new chat waits 2 s after the radio", null);
            Check(!AirRules.ChatTurnMayStart(true, false, false, false, 1.4f) && AirRules.ChatTurnMayStart(true, false, false, false, 1.5f)
                  && !AirRules.ChatTurnMayStart(false, false, false, false, 1.5f), "air: a paused chat resumes 1.5 s after the radio, a new one needs 2 s", null);
            Check(!AirRules.ChatTurnMayStart(true, true, false, false, 99f), "air: a paused chat never resumes over the radio", null);
            Check(!AirRules.RadioMayStart(true) && AirRules.RadioMayStart(false), "air: the radio waits for the open intercom turn", null);
            Check(AirRules.ChatShouldYield(true, true) && !AirRules.ChatShouldYield(false, true) && !AirRules.ChatShouldYield(true, false),
                  "air: the chat yields only between turns and only when radio waits", null);
            Check(!AirRules.ChatPausedTooLong(20f) && AirRules.ChatPausedTooLong(20.1f), "air: a chat paused over 20 s is dropped", null);
            // ---- air queue: a started chat holds the air, no chat right before the radio (radio cut into a chat) ----
            Check(AirRules.ChatHoldsAir(true, true, false) && AirRules.ChatHoldsAir(false, false, true)
                  && !AirRules.ChatHoldsAir(false, true, false) && !AirRules.ChatHoldsAir(true, false, false),
                  "air: a started chat with items left, or an audible line, holds the air", null);
            Check(!AirRules.RadioMayStart(false, true) && !AirRules.RadioMayStart(true, false) && AirRules.RadioMayStart(false, false),
                  "air: the radio waits for the whole started chat", null);
            Check(!AirRules.IntercomMayStart(false, false, false, 99f, 14.9f, 0f) && AirRules.IntercomMayStart(false, false, false, 99f, 15f, 0f)
                  && AirRules.IntercomMayStart(false, false, false, 99f, -1f, 0f),
                  "air: no new chat when the radio fires within 15 s (radio off: no look ahead)", null);
            Check(!AirRules.IntercomMayStart(false, false, false, 99f, 5f, 44.9f) && AirRules.IntercomMayStart(false, false, false, 99f, 5f, 45f)
                  && !AirRules.IntercomMayStart(true, false, false, 99f, 99f, 99f),
                  "air: a chat that waited 45 s for the radio starts anyway, never over the radio", null);
            Check(AirRules.CalloutRank("staging") == 2 && AirRules.CalloutRank("chute_semi") == 2 && AirRules.CalloutRank("chute_full") == 2
                  && AirRules.CalloutRank("throttle_full") == 1 && AirRules.CalloutRank(null) == 1, "air: staging and chutes outrank throttle and docking", null);
            Check(AirRules.CalloutReplacesPending("throttle_cut", "staging") && !AirRules.CalloutReplacesPending("staging", "throttle_full")
                  && !AirRules.CalloutReplacesPending("chute_full", null) && AirRules.CalloutReplacesPending(null, null)
                  && AirRules.CalloutReplacesPending("staging", "chute_semi") && AirRules.CalloutReplacesPending("staging", "staging"),
                  "air: the waiting slot goes to the higher rank, a newer docking distance replaces the older one", null);
            Check(AirRules.CalloutMaxDeferFor("staging") == 4f && AirRules.CalloutMaxDeferFor(null) == 2f,
                  "air: callouts wait at most 4 s for the intercom, docking distances 2 s", null);
            {
                // ring of 8 starting at 6, wrapping: chat items (odd) and radio items (even) mixed
                int[] ring = new int[8], scratch = new int[8];
                int[] items = { 1, 3, 2, 5, 4, 7 }; // chat 1,3 then radio 2, chat 5, radio 4, chat 7
                for (int i = 0; i < items.Length; i++) ring[(6 + i) % 8] = items[i];
                int front = AirRules.StablePartitionRing(ring, 6, items.Length, x => x % 2 == 0, scratch);
                string got = "";
                for (int i = 0; i < items.Length; i++) got += ring[(6 + i) % 8];
                Check(front == 2 && got == "241357", "air: radio items move ahead of the chat, both keep their order (wrapping ring)", got);
                int front2 = AirRules.StablePartitionRing(ring, 6, 0, x => true, scratch);
                Check(front2 == 0 && ring[6] == 2, "air: partition of an empty slice changes nothing", null);
            }
            RecentMax rm = new RecentMax(0.5f);
            rm.Add(0.9f, 0.1f); for (int i = 0; i < 3; i++) rm.Add(0.1f, 0.1f);
            bool keeps = Math.Abs(rm.Max - 0.9f) < 1e-4f;
            for (int i = 0; i < 6; i++) rm.Add(0.1f, 0.1f);
            Check(keeps && Math.Abs(rm.Max - 0.1f) < 1e-4f, "dock: RecentMax keeps the peak for the window, then forgets it", rm.Max.ToString());
            Check(KerbalVoice.NextBand(Band.Tense, 0.80f, 0.4f, 0.75f, Band.Panic) == Band.Panic, "escalation: base panic threshold", null);
            KerbalVoice ev1 = KerbalVoice.Create("Escalation Kerman", 0.5f, 0.5f, false);
            ev1.panicAt = 0.75f; ev1.tenseAt = 0.4f; ev1.exponent = 1f; ev1.band = Band.Tense;
            ev1.UpdateStress(0.8f, Band.Panic, 0.16f);
            Check(ev1.band == Band.Tense, "escalation: an offset of 0.16 holds a stress of 0.8 at tense", ev1.band.ToString());
        }

        Check(LaunchCountdown.ClipKey(1, false) == "countdown_01" && LaunchCountdown.ClipKey(10, false) == "countdown_10"
              && LaunchCountdown.ClipKey(1, true) == "countdown_10" && LaunchCountdown.ClipKey(10, true) == "countdown_01"
              && LaunchCountdown.ClipKey(LaunchCountdown.Liftoff, true) == "countdown_liftoff" && LaunchCountdown.ClipKey(0, true) == null,
              "countdown: up says 1 .. 10, down says 10 .. 1, both end with liftoff", null);
        SceneMemoryTests();
        SubtitleSlotTests();
        RpmPageTests();
        CabinTests();
        RadioDspTests.Run(Check);
        ActionVoicelineTests.Run(Check);
        ReadoutTests.Run(Check);
        RuntimeSpeechTests();
        UnifiedDialogueTests();
        ProbeCoreTests();
        ProbeSynthTests();
        ProbeSettingsTests();
        ProbeRulesTests();
        ReviewFixTests();

        Console.WriteLine();
        Console.WriteLine("Result: " + pass + " passed, " + fail + " failed");
        return fail == 0 ? 0 : 1;
    }
}
