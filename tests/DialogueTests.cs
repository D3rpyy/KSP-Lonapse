// Offline tests for the dialogue tables: claims about the flight, the line memory and the unified format. Part of Tests.cs, run with tests/run.sh.
using System;
using System.Collections.Generic;
using Lonapse;

public static partial class Tests
{
    // Lines that claim something about the flight only fit when it is true.
    static void ClaimTests()
    {
        var f = new FlightFacts();
        var i = new FactInput { radio = true, plasmaEnter = 0.35 };
        Action<double> fly = t => { for (double d = 0; d < t; d += 0.02) f.Update(i, 0.02); };
        fly(5);
        Check(f.Rolling == 0 && !f.BlackoutSoon && !f.BlackoutOver && !f.PartLost, "facts: a quiet flight claims nothing", null);
        i.rollRate = 0.3; fly(0.5);
        bool early = f.Rolling != 0;
        fly(2);
        bool rolls = f.Rolling == 1;
        i.rollRate = 0; fly(1);
        bool done = f.Rolling == 2;
        fly(15);
        Check(!early && rolls && done && f.Rolling == 0, "facts: a roll starts, ends and is forgotten", null);
        for (int n = 0; n < 200; n++) { i.plasma = n * 0.0015; f.Update(i, 0.02); }
        bool soon = f.BlackoutSoon;
        fly(30);
        bool steady = f.BlackoutSoon;
        i.plasma = 0.2; fly(1);
        Check(soon && !steady && !f.BlackoutSoon, "facts: a blackout is only near while the plasma grows", null);
        i.recovering = true; fly(1); i.recovering = false; fly(60);
        bool back = f.BlackoutOver;
        fly(80);
        Check(back && !f.BlackoutOver, "facts: the radio is back for two minutes", null);
        f.PartBroke(); fly(5);
        bool lost = f.PartLost;
        fly(40);
        Check(lost && !f.PartLost, "facts: a lost part is news for a short time", null);

        var g = new LandingFacts();
        Action<double, double, double> air = (secs, vs, h) => { for (double d = 0; d < secs; d += 0.02) g.Update(false, vs, h, 0.02); };
        g.Update(true, 0, 0, 0.02); air(1, -3, 1); g.Update(true, 0, 0, 0.02);
        Check(!g.Landed, "facts: a hop on the ground is no landing", null);
        air(20, 50, 2000); air(5, -20, 400); air(3, 10, 300); air(5, -1.2, 5); g.Update(true, 0, 0, 0);
        Check(g.Landed && g.Tries == 2 && g.Bounces == 0 && Math.Abs(g.Sink - 1.2) < 0.01, "facts: a soft landing at the second try", g.Tries + " " + g.Sink);
        g.Update(true, 0, 0, 0.02); air(1, -4, 1); g.Update(true, 0, 0, 0.02);
        Check(g.Bounces == 1 && Math.Abs(g.Sink - 4) < 0.01 && g.Tries == 2, "facts: a bounce makes it a harder landing", g.Bounces + " " + g.Sink);
        air(12, 50, 3000); bool gone = !g.Landed; air(5, -6, 100); g.Update(true, 0, 0, 0.02);
        Check(gone && g.Landed && g.Tries == 1 && g.Bounces == 0 && Math.Abs(g.Sink - 6) < 0.01, "facts: the next landing starts over", g.Tries + " " + g.Sink);

        var calls = new LaunchCalls();
        var l = new LaunchInput { onPad = true, height = 5, atmDepth = 70000 };
        calls.Update(l, 0.1);
        l.onPad = false; l.vs = 100; l.height = l.alt = 500; l.q = 3; l.mach = 0.4; calls.Update(l, 0.1);
        bool low = calls.MaxQ == 0;
        l.mach = 0.9; l.q = 15; calls.Update(l, 0.1);
        bool near = calls.MaxQ == 1;
        l.mach = 1.5; l.q = 20; calls.Update(l, 0.1);
        l.q = 12; for (int n = 0; n < 30; n++) calls.Update(l, 0.1);
        Check(low && near && calls.MaxQ == 2, "facts: max Q comes and goes", null);

        // the shipped rows, with the values that make each claim false and true
        var lines = new Dictionary<string, List<DialogueLine>>();
        var errors = new List<string>();
        foreach (string dir in new[] { "Crew", "Probe" })
            foreach (string path in System.IO.Directory.GetFiles("GameData/Lonapse/Phrases/" + dir, "*.tsv"))
                foreach (DialogueLine line in DialogueTable.Parse(System.IO.File.ReadAllLines(path), path, errors).Lines)
                {
                    List<DialogueLine> own;
                    if (!lines.TryGetValue(line.Get("scene"), out own)) lines[line.Get("scene")] = own = new List<DialogueLine>();
                    own.Add(line);
                }
        Check(errors.Count == 0 && !lines.ContainsKey("re_orb_s1"), "claims: the deorbit call is no small talk", string.Join(", ", errors.ToArray()));
        string bad = "";
        Action<string, string, string> claim = (scene, no, yes) =>
        {
            foreach (bool want in new[] { false, true })
            {
                var nums = new Dictionary<string, double> { { "danger", 0 } };   // the game always gives it, 0 on a quiet flight
                foreach (string pair in (want ? yes : no).Split(' '))
                {
                    if (pair.Length == 0) continue;
                    string[] kv = pair.Split('=');
                    nums[kv[0]] = double.Parse(kv[1], System.Globalization.CultureInfo.InvariantCulture);
                }
                var names = new Dictionary<string, string[]> { { "other", new[] { "Bob", "Bob" } }, { "vessel", new[] { "Nave", "Ship" } }, { "body", new[] { "Mun", "the Mun" } }, { "probe", new[] { "Sonda", "Probe" } } };
                List<DialogueLine> own;
                if (!lines.TryGetValue(scene, out own) || own.TrueForAll(x => x.Matching(nums, names).Count > 0) != want) bad += " " + scene + (want ? " never plays" : " plays too early");
            }
        };
        claim("im_039", "day=1", "day=3");
        claim("tp_days", "day=1", "day=2");
        claim("cm_120", "sunrises=3", "sunrises=4");
        claim("im_060", "rookies=0", "rookies=1");
        claim("px_okto_chat_01", "has_node=0", "has_node=1");
        claim("ct_pil_06", "prograde=0", "prograde=1");
        claim("la_asc_s1", "turn_deg=1", "turn_deg=8");
        claim("re_ent_s7", "blackout_over=0", "blackout_over=1");
        claim("rx_tense_11", "part_lost=0", "part_lost=1");
        claim("rx_tense_02", "air_hot=1 heat_shield=0", "air_hot=1 heat_shield=1");
        claim("tu_ct_08", "wreck=0 at_home=1", "wreck=0 at_home=0");
        claim("sp_jump", "on_eva=1 low_g=0", "on_eva=1 low_g=1");
        claim("ct_pil_02", "wreck=0 touch_ms=0 bounces=0", "wreck=0 touch_ms=1.5 bounces=0");
        claim("lx_pad_12", "crew=1", "crew=2");
        claim("cm_228", "tag_landed=1", "tag_orbit=1");
        claim("px_hecs_chat_01", "tag_landed=1", "tag_orbit=1");
        claim("pp_okto_hail_03", "has_node=0", "has_node=1");
        claim("pp_stress_heat_hecs", "heat_shield=0", "heat_shield=1");
        claim("rd_land_leave_alone_s20", "flag_near=0", "flag_near=1");
        claim("rd_eva_in_c12", "tag_orbit=1 splashed=0", "tag_landed=1 splashed=0");
        claim("af_after_wreck_61", "tag_flight=1 has_chute=0", "tag_flight=1 has_chute=1");
        claim("scare_over_04", "screamed=0", "screamed=1");
        claim("rd_land_done_k05", "crew=2 land_tries=2", "crew=2 land_tries=1");
        claim("rd_land_done_k19", "crew=2 land_ms=5 land_bounces=0", "crew=2 land_ms=1 land_bounces=0");
        claim("rd_land_party_c43", "", "land_ms=1 land_bounces=0");
        claim("warp_maneuver_checklist", "has_node=0", "has_node=1");
        claim("warp_checking_arrival_date", "day=2", "soi_h=0.5");
        Check(bad.Length == 0, "claims: a line about the flight waits until it is true", bad);
        // a scene with a second wording that names no shield still plays without one
        List<int> heat = lines["rh_heat_05"][0].Matching(new Dictionary<string, double> { { "heat_shield", 0 } }, new Dictionary<string, string[]>());
        Check(heat.Count == 1 && heat[0] == 1, "claims: without a shield the other wording is chosen", null);
    }

    // ==== event max ages, debug topic cycle, expression override check, badass with effects ====
    // ---- probe cores, sleep hysteresis ----
    // line memory: a shuffle bag over the changing scene lists

    static void SceneMemoryTests()
    {
        var pool = new List<PhraseScene>();
        for (int i = 0; i < 20; i++) pool.Add(new PhraseScene("s" + i, "chatter", "calm", "chatter"));
        Random rng = new Random(3);

        // a fixed list of 20: all 20 before the first repeat, then never one of the last 15 again
        {
            SceneMemory m = new SceneMemory();
            var seen = new HashSet<string>();
            bool firstRound = true;
            for (int i = 0; i < 20; i++) firstRound &= seen.Add(m.Take(pool, rng, null).Id);
            var recent = new List<string>();
            int tooSoon = 0;
            for (int i = 0; i < 500; i++)
            {
                string id = m.Take(pool, rng, null).Id;
                int at = recent.LastIndexOf(id);
                if (at >= 0 && recent.Count - at < 15) tooSoon++;
                recent.Add(id);
            }
            Check(firstRound && tooSoon == 0, "line memory: 20 lines all play once before a repeat, then a line waits at least 15 picks", tooSoon + " too soon");
        }
        // plain random from the same list repeats much sooner (for comparison, informational)
        {
            int firstRepeat = 0, runs = 200;
            for (int r = 0; r < runs; r++)
            {
                var seen = new HashSet<string>();
                int n = 0;
                while (seen.Add(pool[rng.Next(pool.Count)].Id)) n++;
                firstRepeat += n + 1;
            }
            Check(true, "line memory: plain random from 20 lines repeats after this many picks on average", (firstRepeat / (double)runs).ToString("0.0"));
        }
        // a changing list: a new scene that joins the list comes first, the list order does not matter
        {
            SceneMemory m = new SceneMemory();
            foreach (PhraseScene sc in pool) m.Stamp(sc.Id);
            var grown = new List<PhraseScene>(pool) { new PhraseScene("new", "chatter", "calm", "chatter") };
            Check(m.Take(grown, rng, null).Id == "new", "line memory: a scene never heard comes first", null);
            List<PhraseScene> fresh = m.Freshest(pool);
            Check(fresh.Count == 5 && fresh.TrueForAll(x => m.LastSeq(x.Id) <= m.LastSeq("s4")), "line memory: after a full round, the oldest quarter is the choice", fresh.Count.ToString());
        }
        // avoid the last scene, a single scene, empty lists
        {
            SceneMemory m = new SceneMemory();
            var two = new List<PhraseScene> { pool[0], pool[1] };
            m.Stamp("s0"); m.Stamp("s1");
            bool avoided = true;
            for (int i = 0; i < 20; i++) avoided &= m.Take(two, rng, "s1").Id == "s0" && m.Take(two, rng, "s0").Id == "s1";
            Check(avoided, "line memory: with two scenes they take turns", null);
            var one = new List<PhraseScene> { pool[2] };
            Check(m.Take(one, rng, "s2") == pool[2] && m.Take(new List<PhraseScene>(), rng, null) == null && m.Take(null, rng, null) == null,
                  "line memory: one scene is returned as it is, empty gives null", null);
            SceneMemory a = new SceneMemory();
            a.Stamp("x"); a.Stamp("y");
            string pick = a.Take(new List<PhraseScene> { new PhraseScene("x", "chatter", "calm", "chatter"), new PhraseScene("y", "chatter", "calm", "chatter") }, rng, "x").Id;
            Check(pick == "y", "line memory: the last scene is left out when there is another choice", pick);
        }
        // A pack added mid-save, overlapping eligibility and unrelated reports between chats.
        {
            var history = new SceneMemory();
            var chats = new List<RuntimeTemplate>();
            for (int i = 0; i < 80; i++) chats.Add(new RuntimeTemplate("pack_chat_" + i, "chat", "", ""));
            var seen = new HashSet<string>();
            bool covered = true;
            for (int i = 0; i < chats.Count; i++)
            {
                if (i == 32) history = SceneMemory.Parse(history.Serialize());
                RuntimeTemplate pick = history.Choose(chats, t => t.Id, rng);
                covered &= seen.Add(pick.Id);
                history.Stamp(pick.Id);
                for (int n = 0; n < 10; n++) history.Stamp("report_" + n);
                chats.Reverse();
            }
            Check(covered, "rotation: all eligible chats before a repeat across reloads and other categories", seen.Count.ToString());
            var subset = chats.GetRange(0, 7);
            var added = new RuntimeTemplate("addon_new", "chat", "", "");
            subset.Add(added);
            Check(history.Choose(subset, t => t.Id, rng) == added && history.LastSeq(added.Id) < 0,
                  "rotation: new mod content wins and an uncommitted pick stays fresh", "");
            history.Stamp(added.Id);
            Check(history.Choose(subset, t => t.Id, rng) != added &&
                  history.Choose(new[] { added }, t => t.Id, rng) == added,
                  "rotation: prefer older choices but always allow the sole eligible line", "");
            history.Reserve(5000);
            for (int i = 0; i < SceneMemory.MaxEntries; i++) history.Stamp("slot:mod:" + i);
            var restored = SceneMemory.Parse(history.Serialize(), 5000);
            Check(restored.LastSeq(added.Id) > 0 && restored.Count == history.Count,
                  "rotation: installed packs can grow past the default history size", restored.Count.ToString());
        }
        // file round trip and bad lines
        {
            SceneMemory m = new SceneMemory();
            m.Stamp("ct_pil_01"); m.Stamp("mj some id"); m.Stamp("ct_pil_01");
            SceneMemory back = SceneMemory.Parse(m.Serialize());
            Check(back.Count == 2 && back.LastSeq("ct_pil_01") == 3 && back.LastSeq("mj some id") == 2 && back.Sequence == 3,
                  "line memory: file round trip keeps ids (spaces too) and the counter", back.Count + " " + back.Sequence);
            back.Stamp("z");
            SceneMemory junk = SceneMemory.Parse(new[] { "# x", "", "noseq", "a -4", "b 12", " c 7 " });
            Check(back.LastSeq("z") == 4 && junk.Count == 2 && junk.LastSeq("b") == 12 && junk.LastSeq("c") == 7 && junk.Sequence == 12,
                  "line memory: the counter continues, bad lines are skipped", junk.Count.ToString());
            SceneMemory big = new SceneMemory();
            for (int i = 0; i < SceneMemory.MaxEntries + 10; i++) big.Stamp("id" + i);
            Check(big.Count <= SceneMemory.MaxEntries && big.LastSeq("id" + (SceneMemory.MaxEntries + 9)) > 0 && big.LastSeq("id0") < 0,
                  "line memory: past the cap the oldest scenes are forgotten", big.Count.ToString());
        }
    }

    // Experimental (runtime voice): names in loñapsE, the Spanish respelling, WAV reading and the build level shaping.
    static void UnifiedDialogueTests()
    {
        Func<Dictionary<string, string>, string> row = values => {
            var fields = new List<string>(); foreach (string key in DialogueTable.Columns) fields.Add(values.ContainsKey(key) ? values[key] : "");
            return string.Join("\t", fields.ToArray());
        };
        string header = string.Join("\t", DialogueTable.Columns);
        Func<string, string, string, string, string, Dictionary<string, string>> alternative = (id, trigger, when, prefer, text) =>
            new Dictionary<string, string> { { "id", id }, { "line", "home_reply" }, { "scene", "home_scene" }, { "seq", "1" },
                { "speaker", "mission_control" }, { "trigger", trigger }, { "channel", "radio" }, { "when", when }, { "prefer", prefer }, { "spanish", text }, { "english", text } };
        var choiceErrors = new List<string>();
        DialogueChoices.Configure(new[] { "pool\tid\tspanish\tenglish", "remedy\tv01\tcontar\tcounting",
            "remedy\tv02\tmirar {body}\twatching {body}" }, choiceErrors);
        var choiceRow = alternative("choice_test", "report", "ec>=20", "2", "Try {remedy}. Again, {remedy}.");
        choiceRow["spanish"] = "Prueba a {remedy}. Otra vez, {remedy}.";
        var choiceDoc = DialogueTable.Parse(new[] { header, row(choiceRow) }, "choice-test.tsv", choiceErrors);
        var choiceNums = new Dictionary<string, double> { { "ec", 50 } };
        var choiceNames = new Dictionary<string, string[]>();
        bool choiceMissing = choiceDoc.Lines[0].Matching(choiceNums, choiceNames).Count == 1;
        choiceNames["body"] = new[] { "Mun", "Mun" };
        string choiceEs, choiceEn;
        bool choiceFilled = RuntimeLines.Fill(choiceDoc.Lines[0].Template("report"), 1, choiceNums, choiceNames, out choiceEs, out choiceEn);
        Check(choiceErrors.Count == 0 && choiceDoc.Lines[0].Alternatives.Count == 2 && choiceMissing
            && choiceDoc.Lines[0].Matching(choiceNums, choiceNames).Count == 2 && choiceFilled
            && RuntimeSpeech.Unmarked(choiceEs) == "Prueba a mirar Mun. Otra vez, mirar Mun."
            && choiceEn == "Try watching Mun. Again, watching Mun.",
            "phrase pools: paired choices repeat consistently within a line and retain flight-value eligibility", string.Join("; ", choiceErrors.ToArray()));
        choiceNums["ec"] = 5;
        Check(choiceDoc.Lines[0].Matching(choiceNums, choiceNames).Count == 0,
            "phrase pools: expansion preserves the authored conditions", null);
        choiceRow["spanish"] = "Sin variable.";
        var mismatchChoices = new List<string>();
        DialogueTable.Parse(new[] { header, row(choiceRow) }, "choice-mismatch.tsv", mismatchChoices);
        Check(mismatchChoices.Count > 0, "phrase pools: one-language choices are rejected", null);
        var invalidChoices = new List<string>();
        DialogueChoices.Configure(new[] { "pool\tid\tspanish\tenglish", "body\tv01\tluna\tmoon",
            "nested\tv01\t{remedy}\t{remedy}", "bad\tv01\t{body}\tmoon" }, invalidChoices);
        Check(invalidChoices.Count == 3, "phrase pools: reserved names, recursion and unpaired variables are rejected", null);
        var tooManyChoices = new List<string> { "pool\tid\tspanish\tenglish" };
        for (int i = 0; i < 17; i++)
        { tooManyChoices.Add("first\tv" + i + "\tuno " + i + "\tone " + i); tooManyChoices.Add("second\tv" + i + "\tdos " + i + "\ttwo " + i); }
        var capErrors = new List<string>(); DialogueChoices.Configure(tooManyChoices, capErrors);
        choiceRow["spanish"] = choiceRow["english"] = "{first} {second}";
        DialogueTable.Parse(new[] { header, row(choiceRow) }, "choice-cap.tsv", capErrors);
        Check(capErrors.Count == 1, "phrase pools: combinations beyond the limit are rejected before expansion", null);
        DialogueChoices.Configure(null, new List<string>());
        var rows = new List<string> { header,
            row(alternative("home_reply", "flight.chatter", "", "0", "Soon.")),
            row(alternative("home_here", "flight.chatter", "kerbin", "1", "Still at Kerbin.")),
            row(alternative("home_ground", "flight.chatter", "landed", "1", "Take off first.")),
            row(alternative("home_value", "flight.chatter", "landed", "2", "Height {height_m}.")) };
        var errors = new List<string>(); var doc = DialogueTable.Parse(rows, "choices.tsv", errors); var line = doc.Lines[0];
        var nums = new Dictionary<string, double>(); var names = new Dictionary<string, string[]>();
        Check(errors.Count == 0 && line.Alternatives.Count == 4 && line.Matching(nums, names)[0] == 0,
            "unified alternatives: fallback stays available when conditions do not match", string.Join("; ", errors.ToArray()));
        nums["tag_kerbin"] = 1;
        Check(line.Matching(nums, names).Count == 1 && line.Matching(nums, names)[0] == 1,
            "unified alternatives: conditional wording is preferred to an unconditional fallback", null);
        nums["tag_landed"] = 1;
        var equal = line.Matching(nums, names);
        Check(equal.Count == 2 && equal.Contains(1) && equal.Contains(2), "unified alternatives: equal-priority matching choices remain eligible", null);
        nums["height_m"] = 4;
        Check(line.Matching(nums, names).Count == 1 && line.Matching(nums, names)[0] == 3,
            "unified alternatives: preference applies after checking variable availability", null);
        var compiled = PhraseTable.Parse(doc.SceneRows(), errors);
        var entry = compiled.Get("home_reply");
        var shown = SubtitleSlots.Fill(new List<PhraseEntry> { entry }, null, new Dictionary<string, string> { { "height_m", "4" } }, null,
            (pool, choices) => choices[0], null, new List<string> { "landed" }, true);
        Check(entry.Dialogue != null && shown.Count == 1 && shown[0].English == "Height 4." && !string.IsNullOrEmpty(shown[0].RuntimeSpanish),
            "unified alternatives: ordinary scene playback uses the same variable/condition engine", null);
        var probeRows = new List<string> { header };
        var probeFirst = alternative("probe_words", "probe", "ec<15", "0", "Battery {ec}.");
        probeFirst["line"] = "probe_words"; probeFirst["scene"] = "probe_scene"; probeFirst["on"] = "probe.power";
        probeRows.Add(row(probeFirst));
        var probeBeep = alternative("probe_beep", "probe", "", "0", "[beeps happily]");
        probeBeep["line"] = "probe_beep"; probeBeep["scene"] = "probe_scene"; probeBeep["seq"] = "2";
        probeBeep["speaker"] = "probe"; probeBeep["spanish"] = ""; probeBeep["beep"] = "happy";
        probeRows.Add(row(probeBeep));
        var probeErrors = new List<string>(); var probes = ProbeRuntimeTable.Parse(probeRows, "Probe/power.tsv", probeErrors);
        var probeNums = new Dictionary<string, double> { { "ec", 10 } };
        var plan = ProbeRuntimeTable.Fill(probes.Templates[0], probeNums, names, new SceneMemory(), new Random(1));
        Check(probeErrors.Count == 0 && plan != null && plan.Count == 2 && plan[0].English == "Battery 10." && plan[1].English == "[beeps happily]",
            "unified alternatives: contextual probes use the same schema without interpreting beep subtitles as conditions", string.Join("; ", probeErrors.ToArray()));
        probeNums["ec"] = 80;
        Check(!ProbeRuntimeTable.CanFill(probes.Templates[0], probeNums, names), "unified alternatives: stale contextual probe values make the exchange ineligible", null);
        var broken = new List<string>(rows); var bad = alternative("invalid", "flight.chatter", "kerbin", "0", "A | B"); broken.Add(row(bad));
        var badErrors = new List<string>(); DialogueTable.Parse(broken, "bad.tsv", badErrors);
        Check(badErrors.Count > 0, "unified alternatives: parallel pipe strings are rejected in the canonical format", null);
        var missing = alternative("unknown", "flight.chatter", "", "0", "{unknown_variable}");
        var missingErrors = new List<string>(); DialogueTable.Parse(new List<string> { header, row(missing) }, "unknown.tsv", missingErrors);
        Check(missingErrors.Count > 0, "unified alternatives: unknown variables are reported at load time", null);
        var conversation = new List<string> { header };
        var first = alternative("first", "chat", "", "0", "{self}"); first["line"] = "first"; first["channel"] = "intercom"; first["speaker"] = "kerbal_a";
        var second = new Dictionary<string,string>(first); second["id"] = "second"; second["line"] = "second"; second["seq"] = "2";
        conversation.Add(row(first)); conversation.Add(row(second));
        var conversationErrors = new List<string>(); var templates = RuntimeLines.Parse(conversation, conversationErrors); var chats = RuntimeLines.Chats(templates);
        Check(conversationErrors.Count == 0 && chats.Count == 1 && RuntimeLines.ChatFits(chats[0], "orbit", new Dictionary<string,double>(),
            new Dictionary<string,string[]> { { "self", new[] { "Bob", "Bob" } } }, new Dictionary<string,string[]>()),
            "unified alternatives: explicit speakers are independent of alternating sequence numbers", string.Join("; ", conversationErrors.ToArray()));
        second["when"] = "ec<15 orbit job_a=engineer";
        var guardedErrors = new List<string>();
        var guarded = RuntimeLines.Chats(RuntimeLines.Parse(new List<string> { header, row(first), row(second) }, guardedErrors))[0];
        var actorNames = new Dictionary<string,string[]> { { "self", new[] { "Bob", "Bob" } } };
        var guardedNums = new Dictionary<string,double> { { "ec", 10 } };
        Check(guardedErrors.Count == 0 && RuntimeLines.ChatFits(guarded, "orbit", guardedNums, actorNames, names, "engineer", "pilot")
            && !RuntimeLines.ChatFits(guarded, "landed", guardedNums, actorNames, names, "engineer", "pilot")
            && !RuntimeLines.ChatFits(guarded, "orbit", guardedNums, actorNames, names, "scientist", "pilot"),
            "unified alternatives: later chat lines enforce situation and actor conditions", string.Join("; ", guardedErrors.ToArray()));
        guardedNums["ec"] = 80;
        Check(!RuntimeLines.ChatFits(guarded, "orbit", guardedNums, actorNames, names, "engineer", "pilot"),
            "unified alternatives: later chat lines enforce shared numeric guards", null);
        var orA = alternative("or_a", "report", "orbit flight", "0", "A.");
        var orB = alternative("or_b", "report", "orbit landed", "0", "B.");
        var orErrors = new List<string>();
        var orTemplates = RuntimeLines.Parse(new List<string> { header, row(orA), row(orB) }, orErrors);
        Check(orErrors.Count == 0 && RuntimeLines.Fitting(orTemplates, "report", "flight", nums, names).Count == 1
            && RuntimeLines.Fitting(orTemplates, "report", "landed", nums, names).Count == 1
            && RuntimeLines.Fitting(orTemplates, "report", "escape", nums, names).Count == 0,
            "unified alternatives: overlapping situation alternatives do not become mandatory common guards", string.Join("; ", orErrors.ToArray()));
        probeBeep["when"] = "ec<5";
        var guardedProbeErrors = new List<string>();
        var guardedProbe = ProbeRuntimeTable.Parse(new List<string> { header, row(probeFirst), row(probeBeep) }, "Probe/guarded.tsv", guardedProbeErrors);
        probeNums["ec"] = 10;
        Check(guardedProbeErrors.Count == 0 && !ProbeRuntimeTable.CanFill(guardedProbe.Templates[0], probeNums, names),
            "unified alternatives: beep guards participate in whole-exchange eligibility", string.Join("; ", guardedProbeErrors.ToArray()));
        probeBeep["when"] = ""; probeBeep["english"] = "[{probe} beeps happily]";
        var namedProbeErrors = new List<string>();
        var namedProbe = ProbeRuntimeTable.Parse(new List<string> { header, row(probeFirst), row(probeBeep) }, "Probe/named.tsv", namedProbeErrors);
        bool missingCaptionName = !ProbeRuntimeTable.CanFill(namedProbe.Templates[0], probeNums, names);
        var probeNames = new Dictionary<string,string[]> { { "probe", new[] { "Pip", "Pip" } } };
        var namedPlan = ProbeRuntimeTable.Fill(namedProbe.Templates[0], probeNums, probeNames, new SceneMemory(), new Random(1));
        Check(namedProbeErrors.Count == 0 && missingCaptionName && namedPlan != null && namedPlan[1].English == "[Pip beeps happily]",
            "unified alternatives: beep caption variables use the same availability and fill rules", string.Join("; ", namedProbeErrors.ToArray()));
        first["trigger"] = "science_talk"; first["on"] = "science"; first["channel"] = "radio";
        second["trigger"] = "science_talk"; second["on"] = "science"; second["channel"] = "radio"; second["speaker"] = "mission_control";
        var talkErrors = new List<string>();
        var talks = RuntimeLines.Talks(RuntimeLines.Parse(new List<string> { header, row(first), row(second) }, talkErrors));
        guardedNums["ec"] = 10;
        Check(talkErrors.Count == 0 && talks.Count == 1 && RuntimeLines.TalkFits(talks[0], "orbit", guardedNums, actorNames, actorNames, "engineer")
            && !RuntimeLines.TalkFits(talks[0], "orbit", guardedNums, actorNames, actorNames, "scientist"),
            "unified alternatives: science talks enforce conditions on later MC lines", string.Join("; ", talkErrors.ToArray()));
        probeBeep["seq"] = "3";
        var gapErrors = new List<string>();
        DialogueTable.Parse(new List<string> { header, row(probeFirst), row(probeBeep) }, "Probe/gap.tsv", gapErrors);
        Check(gapErrors.Count > 0, "unified alternatives: contextual probe sequence gaps are reported", null);
        var jobRow = alternative("job_specialist", "report", "job_a=scientist trait_a=brave", "0", "Calibrated.");
        jobRow["job"] = "scientist"; jobRow["trait"] = "brave"; jobRow["type"] = "callout";
        var jobOther = new Dictionary<string, string>(jobRow);
        jobOther["id"] = "job_other"; jobOther["when"] = "job_a!=scientist";
        jobOther["spanish"] = jobOther["english"] = "I think it is calibrated.";
        var jobErrors = new List<string>();
        var jobDoc = DialogueTable.Parse(new List<string> { header, row(jobRow), row(jobOther) }, "jobs.tsv", jobErrors);
        var actorNums = new Dictionary<string, double>();
        RuntimeLines.ActorConditions(actorNums, "scientist brave", "pilot");
        bool expertFits = jobDoc.Lines[0].Matching(actorNums, names).Count == 1 && jobDoc.Lines[0].Matching(actorNums, names)[0] == 0;
        RuntimeLines.ActorConditions(actorNums, "pilot", "scientist brave");
        Check(jobErrors.Count == 0 && jobDoc.Lines[0].Get("trait") == "scientist" && jobDoc.Lines[0].Get("persona") == "brave"
            && jobDoc.Lines[0].Get("severity") == "callout" && expertFits && jobDoc.Lines[0].Matching(actorNums, names)[0] == 1,
            "dialogue schema: job and personality trait remain distinct; other jobs receive uncertain wording", string.Join("; ", jobErrors.ToArray()));
        var oldColumns = new List<string>(); foreach (string key in DialogueTable.Columns) oldColumns.Add(DialogueTable.FieldKey(key));
        var oldErrors = new List<string>();
        var oldDoc = DialogueTable.Parse(new List<string> { string.Join("\t", oldColumns.ToArray()), row(jobRow).Replace("mission_control", "mc") }, "legacy.tsv", oldErrors);
        Check(oldErrors.Count == 0 && oldDoc.Lines[0].Get("trait") == "scientist" && oldDoc.Lines[0].Get("persona") == "brave",
            "dialogue schema: older role/severity/trait/persona headers retain their original meanings", string.Join("; ", oldErrors.ToArray()));
        var invalidJob = new Dictionary<string, string>(jobRow); invalidJob["when"] = "job_a=brave";
        var invalidJobErrors = new List<string>(); DialogueTable.Parse(new List<string> { header, row(invalidJob) }, "wrong-job.tsv", invalidJobErrors);
        Check(invalidJobErrors.Count > 0, "dialogue schema: personality flags are rejected as job filters", null);
        RuntimeLines.ActorConditions(actorNums, null, null);
        Check(!DialogueTable.Holds("job_b=scientist", actorNums) && !DialogueTable.Holds("job_b!=scientist", actorNums)
            && jobDoc.Lines[0].Matching(actorNums, names).Count == 0,
            "dialogue schema: absent actors cannot satisfy either a job or an other-job condition", null);
        var namedExperiment = RuntimeLines.ExperimentWords(null, "newExperiment", "New Experiment^N");
        Check(namedExperiment[1] == "New Experiment" && !string.IsNullOrEmpty(namedExperiment[0])
            && RuntimeLines.ExperimentWords(null, "newExperiment")[1] == "experiment"
            && RuntimeLines.ExperimentWords(null, "temperatureScan", "Temperature Scan")[1] == "temperature",
            "science names: unlisted experiment titles work, stock translations and missing-title fallback remain available", null);
        var allErrors = new List<string>(); int lines = 0, alternatives = 0;
        string baseDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "../../GameData/Lonapse"));
        DialogueChoices.Configure(System.IO.File.ReadAllLines(System.IO.Path.Combine(baseDir, "Phrases/choices.tsv")), allErrors);
        foreach (string directory in new[] { "Phrases/Crew", "Phrases/Probe", "Phrases/SpaceCenter", "Compat/DeepFreeze", "Compat/MechJeb2" })
            foreach (string path in System.IO.Directory.GetFiles(System.IO.Path.Combine(baseDir,directory), "*.tsv"))
            {
                var parsed = DialogueTable.Parse(System.IO.File.ReadAllLines(path), path, allErrors);
                lines += parsed.Lines.Count;
                foreach (var parsedLine in parsed.Lines) alternatives += parsedLine.Alternatives.Count;
            }
        Check(allErrors.Count == 0 && lines >= 6479 && alternatives >= 10393,
            "unified alternatives: the same parser validates every shipped Crew, Probe and compatibility category", lines + " lines / " + alternatives + " alternatives; " + string.Join("; ", allErrors.ToArray()));
        var gooLine = DialogueTable.Find("st_mysterygoo_a_1");
        RuntimeLines.ActorConditions(actorNums, "scientist", null);
        var scientistChoices = gooLine.Matching(actorNums, names);
        RuntimeLines.ActorConditions(actorNums, "pilot", null);
        var pilotChoices = gooLine.Matching(actorNums, names);
        Check(scientistChoices.Count > 0 && scientistChoices.TrueForAll(i => !gooLine.Alternatives[i].Id.EndsWith("__other_job"))
            && pilotChoices.Count == 1 && gooLine.Alternatives[pilotChoices[0]].Id.EndsWith("__other_job"),
            "shipped science: scientists retain specialist lines and pilots select the uncertain alternative", null);
        var scannerLine = DialogueTable.Find("surface_scanner");
        var scannerNums = new Dictionary<string, double> { { "tag_landed", 1 }, { "resource_pct", 0 } };
        var scannerNames = new Dictionary<string, string[]> { { "resource", new[] { "Ore", "Ore" } } };
        bool zeroReading = scannerLine.Matching(scannerNums, scannerNames).Count == 1;
        scannerNums.Remove("resource_pct");
        Check(zeroReading && scannerLine.Matching(scannerNums, scannerNames).Count == 0,
            "surface scanner dialogue: zero is a valid reading and absent readings prevent playback", null);
        string apiGuide = System.IO.File.ReadAllText(System.IO.Path.GetFullPath(System.IO.Path.Combine(baseDir, "../../docs/API.md")));
        var guideErrors = new List<string>(); int guideExamples = 0;
        foreach (System.Text.RegularExpressions.Match example in System.Text.RegularExpressions.Regex.Matches(apiGuide, @"```tsv\r?\n([\s\S]*?)```"))
        {
            var exampleDoc = DialogueTable.Parse(example.Groups[1].Value.Split('\n'), "docs/API.md", guideErrors);
            guideExamples += exampleDoc.Lines.Count;
        }
        Check(guideExamples > 0 && guideErrors.Count == 0,
            "API examples: inline TSV examples are complete and load without adding missing conversation lines", string.Join("; ", guideErrors.ToArray()));
    }
}
