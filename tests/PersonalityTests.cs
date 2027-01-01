// Offline tests for personalities, event watchers, faces, the subtitle layout and settings. Part of Tests.cs, run with tests/run.sh.
using System;
using System.Collections.Generic;
using Lonapse;

public static partial class Tests
{
    // ==== persona, phrase table columns, event watchers, faces, subtitle layout, new settings ====
    static class PersonalityTests
    {
        static string Short(List<string> items, int max)
        {
            if (items.Count == 0) return "none";
            List<string> head = items.Count > max ? items.GetRange(0, max) : items;
            return string.Join(", ", head.ToArray()) + (items.Count > max ? " ... (" + items.Count + " in total)" : "");
        }

        public static void Run()
        {
            PersonaTests();
            TableTests();
            WatcherTests();
            FaceTests();
            BadassTests();
            SubtitleTests();
            SettingsTests();
        }

        static void PersonaTests()
        {
            Persona p = new Persona(0.65f, 0.6f, true, true, "Scientist");
            Check(p.badass && p.brave && p.dim && p.veteran && !p.nervous, "persona: flags at the edges (courage 0.65 brave, stupidity 0.6 dim)", p.ToString());
            Check(new Persona(0.35f, 0.59f, false, false, null).nervous && !new Persona(0.351f, 0.5f, false, false, null).nervous,
                  "persona: nervous at courage <= 0.35 only", null);
            Check(!new Persona(0.649f, 0.599f, false, false, null).brave && !new Persona(0.649f, 0.599f, false, false, null).dim,
                  "persona: just below brave and dim gives neither", null);
            Check(!Persona.None.AnyFlag && Persona.None.trait == "any" && Persona.None.FlagText() == "none", "persona: None has no flags and trait any", null);
            Check(new Persona(2f, -1f, false, false, null).courage == 1f && new Persona(2f, -1f, false, false, null).stupidity == 0f,
                  "persona: stats clamped to 0..1", null);
            Check(p.trait == "scientist" && Persona.TraitKey("Tourist") == "tourist" && Persona.TraitKey(" pilot ") == "pilot"
                  && Persona.TraitKey("ENGINEER") == "engineer" && Persona.TraitKey("Xyz") == "any" && Persona.TraitKey(null) == "any"
                  && Persona.TraitKey("") == "any", "persona: TraitKey maps the KSP trait, unknown or empty gives any", null);
            Check(p.Matches("any") && p.Matches("") && p.Matches(null) && p.Matches(" Badass ") && p.Matches("veteran")
                  && !p.Matches("nervous") && !p.Matches("foo"), "persona: Matches (any and empty match, unknown never)", null);
            Check(p.TraitMatches("scientist") && p.TraitMatches("any") && p.TraitMatches(null) && p.TraitMatches("Scientist") && !p.TraitMatches("pilot"),
                  "persona: TraitMatches", null);
            Check(!new Persona(0.5f, 0.5f, false, false, "Unknown").TraitMatches("pilot") && new Persona(0.5f, 0.5f, false, false, "Unknown").TraitMatches("any"),
                  "persona: an unknown trait matches only any rows", null);
            Near(new Persona(0f, 1f, false, false, null).IntercomWeight, 1.4, 1e-5, "persona: IntercomWeight 1 + 0.4 x stupidity (stupidity 1)");
            Near(new Persona(0f, 0f, false, false, null).IntercomWeight, 1.0, 1e-5, "persona: IntercomWeight 1 at stupidity 0");
            Near(Persona.VeteranPanicAt(0.8f, true), 0.84, 1e-5, "persona: veteran panicAt +0.04");
            Near(Persona.VeteranExponent(1.2f, true), 1.08, 1e-5, "persona: veteran exponent x0.9");
            Check(Persona.VeteranPanicAt(0.8f, false) == 0.8f && Persona.VeteranExponent(1.2f, false) == 1.2f, "persona: no tweak for a non-veteran", null);

            KerbalVoice k = KerbalVoice.Create("Jebediah Kerman", 0.5f, 0.5f, false);
            float pa = k.panicAt, e = k.exponent;
            k.ApplyPersona(new Persona(0.5f, 0.5f, false, true, "Pilot"), true);
            k.ApplyPersona(k.persona, true);
            k.ApplyPersona(k.persona, true);
            Check(Math.Abs(k.panicAt - (pa + 0.04f)) < 1e-5 && Math.Abs(k.exponent - e * 0.9f) < 1e-5,
                  "persona: veteran tweak applied once, ApplyPersona three times does not stack", k.panicAt.ToString("0.####") + " " + k.exponent.ToString("0.####"));
            k.ApplyPersona(k.persona, false);
            Check(k.panicAt == pa && k.exponent == e, "persona: personalityEffects off restores the stock panicAt and exponent", null);
            k.ApplyPersona(null, true);
            Check(k.persona == Persona.None && k.panicAt == pa, "persona: ApplyPersona(null) gives Persona.None", null);
            KerbalVoice dimK = KerbalVoice.Create("Bill Kerman", 0.5f, 1f, false);
            dimK.ApplyPersona(new Persona(0.5f, 1f, false, false, "Engineer"), true);
            Near(dimK.IntercomWeight(true), 1.4, 1e-5, "persona: KerbalVoice.IntercomWeight with effects on");
            Check(dimK.IntercomWeight(false) == 1f, "persona: KerbalVoice.IntercomWeight is 1 with effects off", null);

            // trait pick
            KerbalVoice jeb = KerbalVoice.Create("Jebediah Kerman", 0.5f, 0.5f, false);
            jeb.ApplyPersona(new Persona(0.5f, 0.5f, false, false, "Pilot"), true);
            KerbalVoice bob = KerbalVoice.Create("Bob Kerman", 0.5f, 0.5f, false);
            bob.ApplyPersona(new Persona(0.5f, 0.5f, false, false, "Scientist"), true);
            KerbalVoice bill = KerbalVoice.Create("Bill Kerman", 0.5f, 0.5f, false);
            bill.ApplyPersona(new Persona(0.5f, 0.5f, false, false, "Engineer"), true);
            List<KerbalVoice> crew = new List<KerbalVoice> { jeb, bob, bill };
            Random rng = new Random(1);
            bool allBob = true;
            for (int i = 0; i < 200; i++) if (KerbalVoice.PickWithTrait(crew, "scientist", null, rng, null) != bob) allBob = false;
            Check(allBob, "roster: PickWithTrait scientist picks only the scientist (200 picks)", null);
            Dictionary<string, int> seen = new Dictionary<string, int>();
            for (int i = 0; i < 300; i++)
            {
                KerbalVoice v = KerbalVoice.PickWithTrait(crew, "any", null, rng, null);
                string n = v == null ? "null" : v.name;
                seen[n] = seen.ContainsKey(n) ? seen[n] + 1 : 1;
            }
            Check(seen.Count == 3 && !seen.ContainsKey("null"), "roster: PickWithTrait any picks everyone", seen.Count + " names");
            Check(KerbalVoice.PickWithTrait(crew, "tourist", null, rng, null) == null, "roster: PickWithTrait gives null when nobody has the trait", null);
            Check(KerbalVoice.PickWithTrait(crew, "pilot", null, rng, v => v != jeb) == null && KerbalVoice.PickWithTrait(crew, "any", null, rng, v => v == bill) == bill,
                  "roster: PickWithTrait applies the extra predicate", null);
            bob.outDueToG = true;
            Check(KerbalVoice.PickWithTrait(crew, "scientist", null, rng, null) == null, "roster: a scientist out due to G is not picked", null);
            bool neverBob = true;
            for (int i = 0; i < 200; i++) if (KerbalVoice.PickWithTrait(crew, "any", null, rng, null) == bob) neverBob = false;
            Check(neverBob, "roster: an unconscious kerbal is never picked for any", null);
            Check(KerbalVoice.PickWithTrait(null, "any", null, rng, null) == null && KerbalVoice.PickWithTrait(new List<KerbalVoice>(), "any", null, rng, null) == null,
                  "roster: PickWithTrait on a null or empty list gives null", null);
        }

        static void TableTests()
        {
            string head9 = "clip_key\tevent\tseverity\tband\trole\tscene\tseq\tgender\tspanish";
            List<string> e = new List<string>();
            PhraseTable t = PhraseTable.Parse(new List<string> { head9, "a_1\tchatter\tchatter\tcalm\tcrew\ta\t1\tboth\tHola" }, e);
            PhraseEntry a = t.Get("a_1");
            Check(e.Count == 0 && a != null && a.Trait == "any" && a.Persona == "any" && a.Topic == "any",
                  "v4 table: without the new columns trait, persona and topic are any", null);
            Check(t.Scenes.Count == 1 && t.Scenes[0].Trait == "any" && t.Scenes[0].Persona == "any" && t.Scenes[0].Topic == "any",
                  "v4 table: scene tags default to any", null);

            string head = "clip_key\tevent\tseverity\tband\trole\tscene\tseq\tgender\ttrait\tpersona\ttopic\tspanish\tenglish";
            List<string> good = new List<string> {
                head,
                "e_1\tchatter\tchatter\tcalm\tcrew\te\t1\tboth\t\t\t\tHola\tHi",
                "s_1\tscience\tchatter\tcalm\tcrew\ts\t1\tboth\tscientist\tany\tmysterygoo\tGoo\tGoo",
                "s_2\tscience\tchatter\tcalm\tmc\ts\t2\tm\tscientist\tany\tmysterygoo\tBien\tGood",
                "sa_1\tscience\tchatter\tcalm\tcrew\tsa\t1\tboth\tany\tany\tany\tCiencia\tScience",
                "h_1\tsoi_enter\tchatter\tcalm\tmc\th\t1\tm\tany\tany\thome\tCasa\tHome",
                "b_1\tchatter\tchatter\ttense\tcrew\tb\t1\tboth\tany\tbadass\tany\tVamos\tLet's go",
                "p_1\tpart_lost\twarning\ttense\tcrew\tp\t1\tboth\tany\tany\tany\t¡Boom!\tSomething blew up!",
                "l_1\tchatter\tchatter\tcalm\tcrew\tl\t1\tboth\tany\tany\tany\tDespegue\tReady for blast off" };
            List<string> eg = new List<string>();
            PhraseTable tg = PhraseTable.Parse(good, eg);
            Check(eg.Count == 0 && tg.Count == 8, "v4 table: good rows with trait, persona and topic parse", Short(eg, 3));
            Check(tg.Get("e_1") != null && tg.Get("e_1").Trait == "any" && tg.Get("e_1").Persona == "any" && tg.Get("e_1").Topic == "any",
                  "v4 table: empty trait, persona and topic cells are any", null);
            PhraseScene ss = tg.Scenes.Find(x => x.Id == "s");
            Check(ss != null && ss.Trait == "scientist" && ss.Topic == "mysterygoo" && ss.Persona == "any", "v4 table: scene carries trait and topic", null);
            Check(!PhraseTable.HasExplosionWord("Ready for blast off") && !PhraseTable.HasExplosionWord("Let's explore")
                  && PhraseTable.HasExplosionWord("Something blew up!") && PhraseTable.HasExplosionWord("Explosion")
                  && PhraseTable.HasExplosionWord("¡Ha estallado!") && PhraseTable.HasExplosionWord("explotó") && PhraseTable.HasExplosionWord("BOOM")
                  && !PhraseTable.HasExplosionWord(null), "v4 table: HasExplosionWord (blast off and explore are fine)", null);

            string[] bad = {
                "x_1\tchatter\tchatter\tcalm\tcrew\tx1\t1\tboth\twizard\tany\tany\tHola\tHi",          // unknown trait
                "x_2\tchatter\tchatter\tcalm\tcrew\tx2\t1\tboth\tany\tgrumpy\tany\tHola\tHi",          // unknown persona
                "x_3\tchatter\tchatter\tcalm\tcrew\tx3\t1\tboth\tany\tany\tmysterygoo\tHola\tHi",      // topic on chatter
                "x_4\tsoi_enter\tchatter\tcalm\tmc\tx4\t1\tm\tany\tany\tmysterygoo\tHola\tHi",         // science topic on soi
                "x_5\tscience\tchatter\tcalm\tcrew\tx5\t1\tboth\tany\tany\thome\tHola\tHi",            // soi topic on science
                "x_6\tchatter\tchatter\ttense\tcrew\tx6\t1\tboth\tany\tany\tany\t¡Explotó!\tIt exploded!",  // explosion outside part_lost
                "s_3\tscience\tchatter\tcalm\tcrew\ts\t3\tboth\tany\tany\tmysterygoo\tMas\tMore",       // trait differs from its scene
                "s_4\tscience\tchatter\tcalm\tcrew\ts\t4\tboth\tscientist\tany\tany\tMas\tMore",       // topic differs from its scene
                "s_5\tscience\tchatter\tcalm\tcrew\ts\t5\tboth\tscientist\tbrave\tmysterygoo\tMas\tMore" }; // persona differs
            List<string> lines = new List<string>(good);
            lines.AddRange(bad);
            List<string> eb = new List<string>();
            PhraseTable tb = PhraseTable.Parse(lines, eb);
            Check(tb.Count == 8 && eb.Count == bad.Length, "v4 table: bad trait, persona, topic, explosion word and mixed scene rows are rejected",
                  eb.Count + "/" + bad.Length + " errors");

            // topic only for science and soi_enter
            Check(Array.IndexOf(PhraseTable.TopicsFor("science"), "roc") >= 0 && Array.IndexOf(PhraseTable.TopicsFor("soi_enter"), "home") >= 0
                  && PhraseTable.TopicsFor("touchdown").Length == 1 && PhraseTable.TopicsFor("part_lost")[0] == "any",
                  "v4 table: TopicsFor (science topics, soi home, solar on chatter and power, any elsewhere)", null);
            List<string> missingTopic = new List<string>();
            foreach (string k in EventWatchers.KnownExperiments) if (Array.IndexOf(PhraseTable.ScienceTopics, k) < 0) missingTopic.Add(k);
            if (Array.IndexOf(PhraseTable.ScienceTopics, "roc") < 0) missingTopic.Add("roc");
            Check(missingTopic.Count == 0 && PhraseTable.ScienceTopics.Length == EventWatchers.KnownExperiments.Length + 2,
                  "v4 table: every ExperimentId topic is a table topic (plus roc and any)", Short(missingTopic, 4));
            List<string> evMissing = new List<string>();
            foreach (string ev in new string[] { EventWatchers.SoiEnter, EventWatchers.Science, EventWatchers.PartLost, EventWatchers.PowerLow,
                                                 EventWatchers.PowerOk, EventWatchers.SignalLost, EventWatchers.SignalBack, EventWatchers.CrewLost })
                if (Array.IndexOf(PhraseTable.Events, ev) < 0) evMissing.Add(ev);
            Check(evMissing.Count == 0, "v4 table: every watcher event is a table event", Short(evMissing, 4));
            // the table traits: any, the KSP jobs and the two intercom pair traits for tourists
            Check(Array.IndexOf(PhraseTable.Traits, "any") == 0 && Persona.TraitKeys.Length == PhraseTable.Traits.Length - 3
                  && Array.IndexOf(PhraseTable.Traits, Persona.ToTourist) > 0 && Array.IndexOf(PhraseTable.Traits, Persona.TouristPair) > 0
                  && Array.TrueForAll(Persona.TraitKeys, x => Array.IndexOf(PhraseTable.Traits, x) > 0)
                  && Array.TrueForAll(Persona.PersonaKeys, x => Array.IndexOf(PhraseTable.Personas, x) > 0)
                  && Persona.PersonaKeys.Length == PhraseTable.Personas.Length - 1,
                  "v4 table: Persona trait and persona keys equal the table values", null);

            // matching
            Check(PhraseTable.TopicMatches("any", "mysterygoo") && PhraseTable.TopicMatches("mysterygoo", "mysterygoo") && PhraseTable.TopicMatches("mysterygoo", null)
                  && PhraseTable.TopicMatches("mysterygoo", "any") && !PhraseTable.TopicMatches("mysterygoo", "crewreport"),
                  "v4 table: TopicMatches loose (any on either side)", null);
            Check(PhraseTable.TopicMatchesExact("mysterygoo", "mysterygoo") && !PhraseTable.TopicMatchesExact("any", "mysterygoo")
                  && !PhraseTable.TopicMatchesExact("mysterygoo", null) && PhraseTable.TopicMatchesExact("any", null) && PhraseTable.TopicMatchesExact("", "any")
                  && !PhraseTable.TopicMatchesExact("home", "any"), "v4 table: TopicMatchesExact (null means any, any only takes any)", null);
            Check(PhraseTable.TraitMatches("any", "pilot") && PhraseTable.TraitMatches("pilot", null) && !PhraseTable.TraitMatches("pilot", "scientist")
                  && PhraseTable.PersonaMatches("badass", "badass") && !PhraseTable.PersonaMatches("badass", "dim") && PhraseTable.PersonaMatches(null, "dim"),
                  "v4 table: TraitMatches and PersonaMatches", null);
            int exact = tg.ScenesFor("science", null, null, null, null, null, "mysterygoo", true, null).Count;
            int loose = tg.ScenesFor("science", null, null, null, null, null, "mysterygoo", false, null).Count;
            int exactAny = tg.ScenesFor("science", null, null, null, null, null, null, true, null).Count;
            int pilot = tg.ScenesFor("science", null, null, null, "pilot", null, "mysterygoo", false, null).Count;
            int bad2 = tg.ScenesFor("chatter", "tense", null, null, null, "dim", null, false, null).Count;
            int bad3 = tg.ScenesFor("chatter", "tense", null, null, null, "badass", null, false, null).Count;
            Check(exact == 1 && loose == 2 && exactAny == 1 && pilot == 1 && bad2 == 0 && bad3 == 1,
                  "v4 table: ScenesFor with trait, persona and topic (exact vs loose)",
                  exact + " " + loose + " " + exactAny + " " + pilot + " " + bad2 + " " + bad3);
            Check(!PhraseTable.SceneMatches(null, null, null, null, false), "v4 table: SceneMatches(null) is false", null);
        }

        static void WatcherTests()
        {
            EventRequest r;
            // ExperimentId
            object[][] ids = {
                new object[] { "crewReport@KerbinSrfLandedLaunchPad", "crewreport" }, new object[] { "evaReport@MunInSpaceLow", "evareport" },
                new object[] { "mysteryGoo@KerbinFlyingLow", "mysterygoo" }, new object[] { "surfaceSample@MunSrfLandedMidlands", "surfacesample" },
                new object[] { "mobileMaterialsLab@x", "mobilematerialslab" }, new object[] { "temperatureScan@x", "temperaturescan" },
                new object[] { "barometerScan@x", "barometerscan" }, new object[] { "seismicScan@x", "seismicscan" },
                new object[] { "gravityScan@x", "gravityscan" }, new object[] { "atmosphereAnalysis@x", "atmosphereanalysis" },
                new object[] { "asteroidSample@x", "asteroidsample" }, new object[] { "infraredTelescope@x", "infraredtelescope" },
                new object[] { "magnetometer@x", "magnetometer" }, new object[] { "evaScience@MunSrfLanded", "evascience" }, new object[] { "ROCScience_MunStone@MunSrfLanded", "roc" },
                new object[] { "rocscience_x", "roc" }, new object[] { "cometSample_short@KerbolInSpaceHigh", "cometsample" },
                new object[] { "cometSample_long@x", "cometsample" }, new object[] { "cometSample@x", "cometsample" },
                new object[] { "deployedSeismicSensor@x", "other" }, new object[] { "@Kerbin", "other" }, new object[] { "crewReport", "crewreport" },
                new object[] { " CREWREPORT @x", "crewreport" }, new object[] { "", "other" }, new object[] { null, "other" } };
            List<string> wrong = new List<string>();
            foreach (object[] c in ids)
            {
                string got = EventWatchers.ExperimentId((string)c[0]);
                if (got != (string)c[1]) wrong.Add((c[0] ?? "null") + " -> " + got);
            }
            Check(wrong.Count == 0, "events: ExperimentId (" + ids.Length + " cases: stock ids, ROC, comet variants, unknown, null)", Short(wrong, 5));

            // SOI
            SoiWatcher so = new SoiWatcher();
            Check(so.OnSoiChange(0, "Mun", "mun", false, 60, 600, out r) && r.ev == "soi_enter" && r.topic == "any" && r.body == "mun"
                  && r.band == "calm" && !r.crewOnly && r.maxAge == 600f && r.priority == EventPriority.Soi, "events: SOI enter Mun", r.ToString());
            Check(!so.OnSoiChange(30, "Mun", "mun", false, 60, 600, out r), "events: SOI same body within soiCooldown is a duplicate", null);
            {
                string phraseDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "../../GameData/Lonapse/Phrases/Crew"));
                var homeErr = new List<string>();
                Func<string, string, DialogueLine> lineOf = (file, id) =>
                    DialogueTable.Parse(System.IO.File.ReadAllLines(System.IO.Path.Combine(phraseDir, file)), file, homeErr).Lines.Find(x => x.Id == id);
                Dictionary<string, double> hn; Dictionary<string, string[]> hm; string hes, hen;
                var earth = new Dictionary<string, string> { { "home", "Earth" }, { "other", "Bob" } };
                DialogueLine homeLine = lineOf("voyage.tsv", "tp_home_when_2"), munLine = lineOf("radio_chatter.tsv", "cm_160_1");
                int atHome = homeLine.Alternatives.FindIndex(x => x.English.Contains("{home}"));
                var there = DialogueTable.Resolve(homeLine, earth, null, null, new[] { "kerbin" }, out hn, out hm);
                bool said = RuntimeLines.FillText(homeLine.Alternatives[atHome].Spanish, homeLine.Alternatives[atHome].English, hn, hm, out hes, out hen) && hen == "You're still at Earth. Patience.";
                bool awayOk = !DialogueTable.Resolve(homeLine, earth, null, null, new[] { "away" }, out hn, out hm).Contains(atHome);
                int munModded = DialogueTable.Resolve(munLine, earth, null, null, new[] { "away" }, out hn, out hm).Count;
                int munStock = DialogueTable.Resolve(munLine, earth, null, null, new[] { "away", "stock" }, out hn, out hm).Count;
                Check(there.Contains(atHome) && said && awayOk && munModded == 0 && munStock > 0,
                      "bodies: {home} names a modded home world, and a Mun line needs the stock system", hen + " / " + munModded + " / " + munStock);
            }
            Check(RuntimeLines.BodyTitle("Earth", "Earth^N", true, false) == "Earth" && RuntimeLines.BodyTitle("Kerbin", "Earth", true, false) == "Earth"
                  && RuntimeLines.BodyTitle("Moon", "the Moon^N", true, false) == "Moon" && RuntimeLines.BodyTitle("Mun", "the Mun^N", true, true) == "Mun"
                  && RuntimeLines.BodyTitle("Kerbin", "Кербин", false, true) == "Kerbin" && RuntimeLines.BodyTitle("Foo", "#LOC_Foo", true, true) == "Foo"
                  && RuntimeLines.BodyTitle("Sun", "The Sun^N", true, true) == "Kerbol" && RuntimeLines.BodyTitle("Sun", "the Sun^N", true, false) == "Sun"
                  && RuntimeLines.BodyTitle("Foo", null, true, true) == "Foo" && RuntimeLines.BodySpoken("the Mun") == "la Mun",
                  "bodies: lines use the name of a modded body, never the generic key", null);
            {
                var nq = new ScienceWatcher(); EventRequest nr;
                bool first = nq.OnExperiment(0, "crewReport@a", "generic", 30, 60, 600, out nr, 0f, "Earth") && nr.bodyName == "Earth";
                nq.OnExperiment(1, "mysteryGoo@a", "generic", 30, 60, 600, out nr, 0f, "Moon");
                Check(first && nq.Tick(40, 30, out nr) && nr.bodyName == "Moon" && nr.body == "generic", "events: a queued science result keeps its body name", null);
            }
            Check(so.OnSoiChange(40, "Kerbin", "kerbin", true, 60, 600, out r) && r.topic == "home" && r.body == "kerbin", "events: SOI home body gives topic home", null);
            Check(PacingRules.SplitTouchdown(0.09f, true, 0.0) && PacingRules.SplitTouchdown(0.09f, false, 12.0)
                  && !PacingRules.SplitTouchdown(0.5f, false, -0.5) && !PacingRules.SplitTouchdown(0.5f, false, 0.0)
                  && !PacingRules.SplitTouchdown(0.5f, false, -8.0) && !PacingRules.SplitTouchdown(1.5f, true, 0.0)
                  && !PacingRules.SplitTouchdown(1e9f, true, 12.0),
                  "touchdown: leaving a descent stage is no landing, a skycrane drop or a soft landing is", null);
            Check(PacingRules.SwitchTouchdown(0.07f) && PacingRules.SwitchTouchdown(1.9f) && !PacingRules.SwitchTouchdown(2.5f)
                  && !PacingRules.SwitchTouchdown(-1f) && !PacingRules.SwitchTouchdown(1e9f),
                  "touchdown: switching to a vessel on the runway is no landing, a landing seconds later is", null);
            Check(so.OnSoiChange(50, "Mun", "mun", false, 60, 600, out r), "events: SOI a different body always fires", null);
            Check(so.OnSoiChange(111, "Mun", "mun", false, 60, 600, out r), "events: SOI same body after the cooldown fires", null);
            Check(!so.OnSoiChange(200, null, "x", false, 60, 600, out r) && !so.OnSoiChange(200, "", "x", false, 60, 600, out r), "events: SOI without a body is ignored", null);
            so.Reset();
            Check(so.OnSoiChange(112, "Mun", "mun", false, 60, 600, out r), "events: SOI Reset forgets the last body", null);
            Check(so.OnSoiChange(500, "Jool", "jool", false, 60, -5, out r) && r.maxAge == 0f, "events: negative maxAge clamped to 0", null);

            // science
            ScienceWatcher sc = new ScienceWatcher();
            Check(sc.OnExperiment(0, "crewReport@a", "kerbin", 30, 300, 600, out r) && r.ev == "science" && r.topic == "crewreport" && r.body == "kerbin"
                  && r.priority == EventPriority.Science, "events: science crew report", r.ToString());
            Check(!sc.OnExperiment(10, "mysteryGoo@a", "kerbin", 30, 60, 600, out r) && sc.QueuedCount == 1, "events: science during the overall cooldown is queued", null);
            Check(!sc.OnExperiment(12, "mysteryGoo@b", "kerbin", 30, 60, 600, out r) && sc.QueuedCount == 1, "events: science topic already queued is not queued twice", null);
            Check(!sc.Tick(20, 30, out r), "events: science queue waits for the overall cooldown", null);
            Check(sc.Tick(31, 30, out r) && r.topic == "mysterygoo" && r.body == "kerbin" && sc.QueuedCount == 0, "events: science queue releases after the overall cooldown", null);
            Check(!sc.OnExperiment(40, "crewReport@b", "mun", 0, 60, 600, out r) && sc.QueuedCount == 0, "events: science per-topic cooldown (60 s)", null);
            Check(sc.OnExperiment(70, "crewReport@b", "mun", 30, 60, 600, out r), "events: science topic again after scienceTopicCooldown", null);
            // a burst of experiments: one now, the rest one per cooldown, at most MaxQueued wait
            ScienceWatcher bu = new ScienceWatcher();
            string[] sciIds = { "crewReport@x", "temperatureScan@x", "barometerScan@x", "mysteryGoo@x", "mobileMaterialsLab@x" };
            int now0 = 0, fired = 0; bool firstNow = bu.OnExperiment(0, sciIds[0], "kerbin", 30, 60, 600, out r);
            for (int k = 1; k < sciIds.Length; k++) bu.OnExperiment(k, sciIds[k], "kerbin", 30, 60, 600, out r);
            Check(firstNow && bu.QueuedCount == ScienceWatcher.MaxQueued, "events: science burst plays one and queues up to MaxQueued", bu.QueuedCount.ToString());
            for (int s2 = 1; s2 <= 200; s2++) if (bu.Tick(now0 + s2, 30, out r)) fired++;
            Check(fired == ScienceWatcher.MaxQueued, "events: science burst queue plays one per 30 s", fired.ToString());
            ScienceWatcher ol = new ScienceWatcher(); ol.OnExperiment(0, "crewReport@x", "kerbin", 1000, 60, 600, out r); ol.OnExperiment(1, "mysteryGoo@x", "kerbin", 1000, 60, 600, out r);
            Check(!ol.Tick(200, 1000, out r) && ol.QueuedCount == 0, "events: science queued too long is dropped", null);
            Check(sc.OnExperiment(400, "foo@b", "kerbin", 30, 300, 600, out r) && r.topic == "any", "events: unknown experiment uses the any rows", null);
            Check(!sc.OnExperiment(450, "bar@b", "kerbin", 0, 300, 600, out r), "events: unknown experiments share the topic cooldown", null);
            Check(sc.OnExperiment(460, null, "kerbin", 0, 0, 600, out r) && r.topic == "any", "events: null subject gives topic any", null);
            sc.Reset();
            Check(sc.OnExperiment(461, "mysteryGoo@a", "kerbin", 30, 300, 600, out r), "events: science Reset clears the cooldowns", null);

            // aftermath: a wreck or a dead kerbal replaces the normal chatter
            Check(Aftermath.IsWreck(22, 5, true) && Aftermath.IsWreck(4, 30, true) && Aftermath.IsWreck(3, 1, true) && !Aftermath.IsWreck(2, 1, true) && Aftermath.IsWreck(10, 8, false) && !Aftermath.IsWreck(6, 40, false),
                  "aftermath: a wreck is many parts in a crash or half the craft in the air", null);
            var rc = new RadioCheck();
            Check(RadioCheck.Is("contact_after_wreck_group_01") && RadioCheck.Is("af_crash_16") && !RadioCheck.Is("af_after_wreck_01") && !rc.Done(0), "radio check: known by its scene", null);
            rc.Queued("crash", "af_crash_04", true, 10);
            Check(rc.Done(10) && rc.Done(200) && !rc.Done(10 + RadioCheck.Window), "radio check: none after the crew reported the crash itself", null);
            rc.Reset(); rc.Queued("after_wreck", "af_after_wreck_01", true, 10);
            bool open = !rc.Done(11); rc.Queued("after_wreck", "contact_after_wreck_solo_01", true, 20);
            Check(open && rc.Done(21), "radio check: only once after a crash", null);
            string asked = "";
            foreach (string f in new[] { "Crew/events.tsv", "Probe/events.tsv" })
                foreach (string row in System.IO.File.ReadAllLines("GameData/Lonapse/Phrases/" + f))
                {
                    string[] c = row.Split('\t');
                    if (c.Length < 13 || c[4] != "mission_control" || c[3] != "1" || RadioCheck.Is(c[2])) continue;
                    if (c[5] != "flight.crash" && c[5] != "flight.after_wreck" && c[5] != "flight.after_loss" && c[5] != "flight.probe_crash" && c[5] != "flight.probe_wreck") continue;
                    if (System.Text.RegularExpressions.Regex.IsMatch(c[12], @"radio check|read me\?|hear me\?|still there|hear your voice|who can talk|can you talk|holding up|answer me|respond!|talk to me|give me a beep|any beep", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) asked += c[0] + " ";
                }
            Check(asked == "", "radio check: every line that asks for an answer counts as one", asked);
            var am = new Aftermath();
            foreach (AftermathKind kind in new[] { AftermathKind.Damage, AftermathKind.Wreck, AftermathKind.Loss, AftermathKind.Probe })
            {
                var scene = new Aftermath();
                scene.Start(kind, 0, 240, 1);
                for (int n = 0; n < Aftermath.Most(kind); n++) scene.Spoke(n * 10, 0.5);
                Check(scene.CrewReady == (kind != AftermathKind.Probe),
                      "aftermath: normal crew chatter resumes after the last exchange", kind.ToString());
                Check(scene.CanCelebrate == (kind == AftermathKind.Damage || kind == AftermathKind.Wreck),
                      "aftermath: only damage and wrecks allow relief", kind.ToString());
            }
            var mourning = new Aftermath();
            mourning.Start(AftermathKind.Loss, 0, 180, 8);
            mourning.Later(8); mourning.Later(13);
            Check(!mourning.CrewReady, "aftermath: give loss dialogue a chance to play", null);
            mourning.Later(18);
            Check(mourning.CrewReady && !mourning.CanCelebrate, "aftermath: no loss dialogue resumes chatter without celebration", null);
            var limited = new Aftermath();
            limited.Start(AftermathKind.Wreck, 0, 240, 1);
            limited.Later(1); limited.Later(6); limited.Later(11);
            Check(limited.CrewReady && limited.Said == 0, "aftermath: no matching dialogue releases the air after retries", null);
            Check(!am.Active(0) && !am.Due(0), "aftermath: none at the start", null);
            am.Start(AftermathKind.Wreck, 100, 240, 8);
            bool amOk = am.Active(100) && !am.Due(107) && am.Due(108); am.Spoke(108, 0); amOk &= !am.Due(113.9) && am.Due(114.1);
            am.Spoke(114, 1); am.Spoke(120, 1); amOk &= !am.Due(140) && am.Due(144);
            Check(amOk, "aftermath: the first lines are close together, later ones further apart", null);
            string paces = ""; bool slows = true; double before = 1e9;
            foreach (double rate in new[] { 0.25, 1, 4 })
            {
                var pace = new Aftermath(); pace.Start(AftermathKind.Wreck, 0, 240, 5); int said = 0; double end = 0;
                for (double t = 0; t < 240; t += 0.5) if (pace.Due(t)) { pace.Spoke(t, 0.5, rate); said++; end = t; }
                paces += said + " in " + end + " s, ";
                slows &= said <= 6 && said >= 5 && end < before; before = end;
            }
            Check(slows, "aftermath: never more than six exchanges, the radio amount only changes the pace", paces);
            var worse = new Aftermath(); worse.Start(AftermathKind.Damage, 0, 90, 1);
            int all = 0;
            for (double t = 0; t < 600; t += 0.5)
            {
                if (t == 40) worse.Start(AftermathKind.Wreck, t, 240, 5);
                if (t == 200) worse.Start(AftermathKind.Loss, t, 180, 5);
                if (worse.Due(t)) { worse.Spoke(t, 0.5, 4); all++; }
            }
            Check(all == 3 + 3 + 3, "aftermath: a few more when it gets worse, not everything again", all + "");
            var praise = new List<string>(); var rep = DialogueTable.Parse(System.IO.File.ReadAllLines("GameData/Lonapse/Phrases/Crew/reports.tsv"), "reports.tsv", praise);
            int gated = 0; foreach (DialogueLine dl in rep.Lines) if (dl.Id == "landed" || dl.Id == "landed_home" || dl.Id == "landed_far") if (new List<string>(dl.Common).Contains("wreck=0")) gated++;
            Check(gated == 3 && Slots.IsNumber("wreck"), "aftermath: no welcome to the surface for a wreck", gated + string.Join(";", praise.ToArray()));
            am.Start(AftermathKind.Loss, 170, 180, 8); am.Start(AftermathKind.Wreck, 175, 240, 8);
            Check(am.Kind == AftermathKind.Loss && Aftermath.Most(am.Kind) - am.Said == 3 && am.Active(349) && !am.Active(351), "aftermath: a death outweighs the wreck and ends on its own time", am.Kind.ToString());
            am.Start(AftermathKind.Wreck, 400, 75, 8);
            Check(am.Kind == AftermathKind.Wreck && am.Active(474) && !am.Active(476), "aftermath: a later wreck starts again", null);
            am = new Aftermath(); am.Start(AftermathKind.Loss, 0, 0, 8);
            Check(!am.Active(0), "aftermath: a mourning time of 0 switches it off", null);
            Check(Aftermath.IsWreck(3, 20, true, true) && !Aftermath.IsWreck(2, 1, true, true) && !Aftermath.IsWreck(3, 9, false, true), "aftermath: a probe is a wreck from 3 lost parts", null);
            am = new Aftermath(); am.Start(AftermathKind.Wreck, 0, 240, 8); am.Start(AftermathKind.Probe, 1, 120, 8);
            Check(am.Kind == AftermathKind.Wreck, "aftermath: a probe never replaces the wreck of a crew", null);

            // part loss
            PartLossWatcher pl = new PartLossWatcher();
            pl.OnPartLost(0, 1);
            Check(!pl.Tick(1, 1.5, 20, false, out r), "events: part loss waits for the window", null);
            pl.OnPartLost(1, 1);
            Check(pl.Tick(1.6, 1.5, 20, false, out r) && r.ev == "part_lost" && r.band == "tense" && pl.lastCount == 2 && r.priority == EventPriority.PartLost
                  && r.maxAge == EventWatchers.PartLostMaxAge, "events: two parts in the window give one tense call", r.ToString());
            Check(!pl.Tick(1.7, 1.5, 20, false, out r), "events: part loss fires once", null);
            pl.OnPartLost(5, 3);
            Check(pl.pending == 0 && !pl.Tick(7, 1.5, 20, false, out r), "events: parts lost in the cooldown are ignored", null);
            pl.OnPartLost(30, 2); pl.OnPartLost(30.5, 1);
            Check(pl.Tick(31.5, 1.5, 20, false, out r) && r.band == "panic" && pl.lastCount == 3, "events: 3 parts in the window give panic", null);
            pl.OnPartLost(60, 1);
            Check(pl.Tick(62, 1.5, 20, true, out r) && r.band == "panic", "events: one part while the crew panics gives panic", null);
            pl.OnPartLost(100, 0); pl.OnPartLost(100, -2);
            Check(pl.pending == 0, "events: zero or negative part counts are ignored", null);
            pl.OnPartLost(100, 1);
            Check(!pl.Tick(101.4, 1.5, 20, false, out r) && pl.Tick(101.5, 1.5, 20, false, out r), "events: the window starts at the first loss", null);

            // power
            PowerWatcher pw = new PowerWatcher();
            Check(!pw.Update(0.05, 3, false, .1, .25, 5, out r) && !pw.low, "events: power below powerMinMax capacity is ignored", null);
            Check(!pw.Update(0.05, 0, false, .1, 0.25, 0, out r), "events: power with zero capacity is ignored", null);
            Check(!pw.Update(double.NaN, 100, false, .1, .25, 5, out r) && !pw.Update(0.05, double.NaN, false, .1, .25, 5, out r), "events: power NaN is ignored", null);
            Check(pw.Update(0.05, 100, false, .1, .25, 5, out r) && r.ev == "power_low" && r.band == "tense" && r.priority == EventPriority.Power,
                  "events: power_low below powerLowFrac (first reading counts)", null);
            Check(!pw.Update(0.04, 100, false, .1, .25, 5, out r), "events: power_low once", null);
            Check(!pw.Update(0.2, 100, false, .1, .25, 5, out r) && !pw.Update(0.25, 100, false, .1, .25, 5, out r), "events: power hysteresis (no ok at 0.2 or 0.25)", null);
            Check(!pw.Update(0.9, 100, true, .1, .25, 5, out r) && pw.low, "events: power on EVA fires nothing and keeps the state", null);
            Check(pw.Update(0.3, 100, false, .1, .25, 5, out r) && r.ev == "power_ok" && r.band == "calm", "events: power_ok above powerOkFrac", null);
            Check(!pw.Update(0.3, 100, false, .1, .25, 5, out r) && !pw.Update(0.0, 100, true, .1, .25, 5, out r) && !pw.low, "events: power_ok once, EVA no low", null);
            int flips = 0;
            PowerWatcher pb = new PowerWatcher();
            for (int i = 0; i < 40; i++) if (pb.Update(i % 2 == 0 ? 0.09 : 0.15, 100, false, 0.2, 0.1, 5, out r)) flips++;
            Check(flips == 1, "events: power okFrac below lowFrac (broken setting) does not flap between them", flips + " events");

            // signal
            SignalWatcher sg = new SignalWatcher();
            Check(!sg.Update(0, false, true, 3, 45, out r) && !sg.hasState, "events: signal first reading during plasma is skipped", null);
            Check(!sg.Update(0, true, false, 3, 45, out r) && sg.hasState && sg.connected, "events: signal first reading sets the state silently", null);
            Check(!sg.Update(1, false, false, 3, 45, out r) && !sg.Update(3.9, false, false, 3, 45, out r), "events: signal loss must hold signalHold", null);
            Check(sg.Update(4, false, false, 3, 45, out r) && r.ev == "signal_lost" && r.crewOnly && r.band == "tense" && r.priority == EventPriority.Signal,
                  "events: signal_lost after the hold, crew only", r.ToString());
            Check(!sg.Update(5, true, false, 3, 45, out r) && sg.Update(8, true, false, 3, 45, out r) && r.ev == "signal_back" && !r.crewOnly,
                  "events: signal_back after an announced loss", null);
            Check(!sg.Update(9, false, false, 3, 45, out r) && !sg.Update(12, false, false, 3, 45, out r) && !sg.connected,
                  "events: signal_lost within signalCooldown is silent", null);
            Check(!sg.Update(13, true, false, 3, 45, out r) && !sg.Update(17, true, false, 3, 45, out r) && sg.connected,
                  "events: signal_back without an announced loss is silent (pairs match)", null);
            Check(!sg.Update(100, false, true, 3, 45, out r) && !sg.Update(110, false, true, 3, 45, out r) && sg.connected,
                  "events: signal loss during plasma blackout is skipped", null);
            Check(!sg.Update(111, false, false, 3, 45, out r) && sg.Update(114, false, false, 3, 45, out r), "events: the hold restarts after plasma", null);
            Check(!sg.Update(115, true, false, 3, 45, out r) && !sg.Update(116, false, false, 3, 45, out r) && !sg.Update(117.5, true, false, 3, 45, out r)
                  && !sg.Update(120, true, false, 3, 45, out r) && sg.Update(120.5, true, false, 3, 45, out r) && r.ev == "signal_back",
                  "events: a flicker restarts the hold", null);
            sg.Reset();
            Check(!sg.hasState && !sg.announcedLost && sg.connected, "events: signal Reset", null);

            // crew loss
            CrewLossWatcher cl = new CrewLossWatcher();
            cl.Know("Jebediah Kerman"); cl.Know("Bill Kerman"); cl.Know(null); cl.Know("");
            Check(cl.KnownCount == 2, "events: crew Know ignores empty names", cl.KnownCount.ToString());
            Check(!cl.OnLost(0, "Valentina Kerman") && !cl.OnLost(0, null), "events: crew loss of an unknown kerbal is ignored", null);
            Check(cl.OnLost(0, "Jebediah Kerman") && !cl.Tick(1, 3, 600, out r), "events: crew loss waits crewLostDelay", null);
            Check(cl.OnLost(2, "Bill Kerman") && !cl.OnLost(2.5, "Jebediah Kerman"), "events: second loss joins, a duplicate is refused", null);
            Check(cl.Tick(3, 3, 600, out r) && cl.lastNames.Count == 2 && r.losses == 2 && r.ev == "crew_lost" && r.band == "tense" && r.priority == EventPriority.CrewLost
                  && r.maxAge == 600f && cl.pending.Count == 0, "events: one merged crew_lost call for two kerbals", r.ToString());
            Check(!cl.Tick(10, 3, 600, out r) && !cl.OnLost(10, "Bill Kerman"), "events: each kerbal reported once", null);
            cl.Reset();
            Check(cl.KnownCount == 0 && !cl.OnLost(11, "Bill Kerman"), "events: crew Reset forgets the flight", null);
            // DeepFreeze: a kerbal that is back (thawed) when the call is due is dropped and can be lost later
            cl.Know("Bill Kerman"); cl.Know("Jebediah Kerman");
            cl.OnLost(20, "Bill Kerman"); cl.OnLost(20, "Jebediah Kerman");
            Check(cl.Tick(24, 3, 600, n => n == "Jebediah Kerman", out r) && cl.lastNames.Count == 1 && cl.lastNames[0] == "Jebediah Kerman",
                  "events: crew_lost names only the kerbals still lost", string.Join(", ", cl.lastNames.ToArray()));
            Check(cl.OnLost(30, "Bill Kerman") && !cl.Tick(34, 3, 600, n => false, out r) && cl.pending.Count == 0,
                  "events: a dropped kerbal can be reported again, nobody still lost gives no call", null);

            // DeepFreeze groups: one line for kerbals frozen one after another
            NameBatch nb = new NameBatch();
            nb.Add(0, "Jebediah Kerman"); nb.Add(8, "Bill Kerman"); nb.Add(9, "Bill Kerman");
            Check(nb.Take(16.5) == null && nb.Count == 2, "DeepFreeze group: still open while a freeze came less than 9 s ago", null);
            List<string> grp = nb.Take(17.5);
            Check(grp != null && grp.Count == 2 && grp[0] == "Jebediah Kerman" && nb.Count == 0 && nb.Take(100) == null,
                  "DeepFreeze group: due 9 s after the last freeze, each name once, then empty", grp == null ? "null" : string.Join(", ", grp.ToArray()));
            for (int i = 0; i < 10; i++) nb.Add(200 + i * 10, "K" + i);
            Check(nb.Take(260) != null, "DeepFreeze group: a long row of freezes plays after 60 s at the latest", null);
            NameBatch nb2 = new NameBatch();
            nb2.Add(300, "Jebediah Kerman");
            Check(nb2.Take(310, true, NameBatch.Grace) == null, "DeepFreeze group: waits while the next freeze runs", null);
            nb2.Add(311, "Bill Kerman");
            Check(nb2.Take(313.5, false, NameBatch.Grace) == null && nb2.Take(314.1, false, NameBatch.Grace).Count == 2,
                  "DeepFreeze group: with the starts known, due 3 s after the last freeze ends", null);
                        Check(NameBatch.IdFor("deepfreeze.frozen", 1) == "deepfreeze.frozen" && NameBatch.IdFor("deepfreeze.frozen", 2) == "deepfreeze.frozen_two"
                  && NameBatch.IdFor("deepfreeze.frozen", 7) == "deepfreeze.frozen_group", "DeepFreeze group: one, two and group event ids", null);

            // MechJeb: an autopilot state counts after 1.5 s, how a job ended and which mod event that is
            var ap = new AutopilotState();
            bool apFirst = ap.Step(true, 0f, false), apEarly = ap.Step(true, 1f, false), apCounts = ap.Step(true, 1.6f, false);
            bool apFlicker = ap.Step(false, 2f, false) || ap.Step(true, 2.5f, false) || ap.Step(true, 5f, false);
            var apLoad = new AutopilotState();
            bool apSettle = !apLoad.Step(true, 0f, true) && apLoad.On && !apLoad.Step(true, 9f, false);
            Check(!apFirst && !apEarly && apCounts && ap.On && !apFlicker && ap.On && apSettle,
                  "MechJeb: a state counts after 1.5 s, a short flicker changes nothing, a load takes it as it is", null);
            Check(MechJebRules.OnEvent("ascent", false) == "mechjeb.ascent_on" && MechJebRules.OnEvent("node", true) == null
                  && MechJebRules.OnEvent("node", false) == "mechjeb.node_on",
                  "MechJeb: switched on is an event, the node executor under another autopilot stays quiet", null);
            Func<string, bool, bool, double, int, int, int, int, string> mjEnd = (k, orb, land, dist, nodes, nodes0, parts, parts0)
                => MechJebRules.EndEvent(k, MechJebRules.Outcome(k, orb, false, land, dist, nodes, nodes0, parts, parts0)) ?? "-";
            Check(mjEnd("ascent", true, false, 0, 0, 0, 10, 10) == "-" && mjEnd("ascent", false, false, 0, 0, 0, 10, 10) == "mechjeb.ascent_off"
                  && mjEnd("land", false, true, 0, 0, 0, 10, 10) == "-" && mjEnd("land", false, false, 0, 0, 0, 10, 10) == "mechjeb.land_off"
                  && mjEnd("node", true, false, 0, 0, 1, 10, 10) == "-" && mjEnd("node", true, false, 0, 1, 1, 10, 10) == "-"
                  && mjEnd("rdv", true, false, 400, 0, 0, 10, 10) == "mechjeb.rdv_done" && mjEnd("rdv", true, false, 5000, 0, 0, 10, 10) == "mechjeb.rdv_off"
                  && mjEnd("dock", true, false, 0, 0, 0, 20, 10) == "-" && mjEnd("dock", true, false, 0, 0, 0, 10, 10) == "mechjeb.dock_off"
                  && MechJebRules.Outcome("ascent", true, true, false, 0, 0, 0, 1, 1) == "done" && MechJebRules.Outcome("node", true, true, false, 0, 0, 1, 1, 1) == "done",
                  "MechJeb: a done ascent, landing or node burn has no event (Lonapse's own moment plays), early off, rendezvous and docking do", null);
            Check(MechJebRules.AsksMechJeb("mechjeb=1") && MechJebRules.AsksMechJeb("crew=1 mechjeb_burn=1") && !MechJebRules.AsksMechJeb("mechjeb_land=0") && MechJebRules.AsksMechJeb("mechjeb=1 crew>=2") && !MechJebRules.AsksMechJeb("crew=1")
                  && !MechJebRules.AsksMechJeb("mechjeb=10") && !MechJebRules.AsksMechJeb(null),
                  "MechJeb: a scene asks for the autopilot with mechjeb=1", null);
            Check(MechJebRules.Outcome("ascent", false, true, false, 0, 0, 0, 1, 1) == null
                  && MechJebRules.EndEvent("ascent", MechJebRules.Outcome("ascent", false, false, false, 0, 0, 0, 1, 1)) == "mechjeb.ascent_off",
                  "MechJeb: an ascent that ends high without an orbit is not switched off, one that ends low is", null);
            Check(MechJebRules.Touched(10f, 10.2f) && MechJebRules.Touched(11f, 10f) && !MechJebRules.Touched(-100f, 10f) && !MechJebRules.Touched(5f, 10f),
                  "MechJeb: a bounce still counts as landed", null);
            {
                // the talk on the real queue: a line that waits is taken back when it is no longer true
                var mq = new ModEventQueue(); double at = 0;
                Func<string, AutopilotTalk> talk = k => new AutopilotTalk(k, mq.Cancel, ev => mq.Offer(ev, 1, 120, at, null));
                Func<string> next = () => { ModEventQueue.Entry e = mq.Take(at, 0); return e == null ? "-" : e.Id; };
                AutopilotTalk node = talk("node");
                node.Engaged(false); at = 20; node.Dropped();
                string held = next(); node.Released("done"); held += next();
                AutopilotTalk land = talk("land");
                at = 100; land.Engaged(false); string on = next();
                at = 105; land.Released("off"); at = 110; land.Engaged(false); at = 140; string again = next();
                at = 200; land.Released("off"); string off = next();
                Check(held == "--" && on == "mechjeb.land_on" && again == "-" && off == "mechjeb.land_off",
                      "MechJeb: no 'it has the burn' after the burn, no 'landing off' while it flies again", held + " " + on + " " + again + " " + off);
                AutopilotTalk dock = talk("dock");
                at = 300; dock.Engaged(false); at = 301; dock.Released("off"); string never = next();
                dock.Engaged(false); dock.Dropped(); dock.Back(); at = 340; string gap = next();
                Check(never == "-" && gap == "mechjeb.dock_on", "MechJeb: switched on and off unheard says nothing, a short gap loses no line", never + " " + gap);
                AutopilotTalk rdv = talk("rdv");
                at = 500; rdv.Engaged(false); next(); at = 540; rdv.Released("done"); rdv.Reset(false); string other = next();
                AutopilotTalk under = talk("node");
                at = 700; under.Engaged(true); string quiet = next();
                Check(other == "-" && quiet == "-", "MechJeb: another ship drops what waits, the node executor under another autopilot is quiet", other + " " + quiet);
            }
            {
                // MechJeb beeps at every burn. Seconds with the throttle open, one reading every quarter of a second
                Func<string, bool, bool, Func<float, bool>, float, string> fly = (job, pushes, high, lit, end) =>
                {
                    var b = new AutopilotBurns(); string said = "";
                    for (float t = 0; t < end; t += 0.25f)
                    {
                        string topic = b.Step(job, lit(t), lit(t) && pushes, high, t);
                        if (topic != null) said += topic + " ";
                    }
                    return said.Trim();
                };
                Func<float, bool> twice = t => t > 10 && t < 40 || t > 100 && t < 130;
                Check(fly("node", true, true, twice, 200) == "burn burn_end burn burn_end" && fly("land", true, false, twice, 200) == "burn_land burn_land"
                      && fly("ascent", true, false, twice, 200) == "burn_climb burn_end burn_climb burn_end" && fly("ascent", true, true, twice, 200) == "burn_orbit burn_end burn_orbit burn_end",
                      "MechJeb: every burn beeps at its start and its end, also in the climb, and the ground ends a landing burn", fly("ascent", true, false, twice, 200));
                Check(fly("dock", true, true, twice, 200) == "" && fly(null, true, true, twice, 200) == "" && fly("node", false, true, twice, 200) == "" && fly("node", true, true, t => true, 200) == "",
                      "MechJeb: no beep for docking, a burn of the player, an engine that does not push or a burn that ran at the load", null);
                Check(fly("node", true, true, t => t > 10 && t < 11 || t > 16 && t < 17, 40) == "burn burn", "MechJeb: short burns close together both beep", fly("node", true, true, t => t > 10 && t < 11 || t > 16 && t < 17, 40));
                Check(fly("land", true, false, t => t > 10 && t % 6 < 3, 40) == "burn_land burn_land burn_land" && fly("land", true, false, t => t > 10 && t % 1 < 0.5f, 40) == "burn_land",
                      "MechJeb: a landing engine that pulses does not keep beeping", fly("land", true, false, t => t > 10 && t % 6 < 3, 40));
                // time warp: MechJeb asks for a rate at some seconds, the rate is fast in others
                Func<Func<float, bool>, Func<float, bool>, string> warps = (asks, quick) =>
                {
                    var w = new AutopilotWarp(); string said = ""; bool was = false;
                    for (float t = 0; t < 60; t += 0.25f) { string topic = w.Step(asks(t) && quick(t), asks(t) && !quick(t), quick(t), was, t); was = quick(t); if (topic != null) said += topic + " "; }
                    return said.Trim();
                };
                Func<float, bool> warped = t => t >= 10 && t < 30;
                Check(warps(t => t % 1 == 0, warped) == "warp_on warp_off" && warps(t => t == 10, t => warped(t) && t != 20) == "warp_on warp_off"
                      && warps(t => false, warped) == "" && warps(t => t == 30, warped) == "warp_off" && warps(t => t == 9, warped) == "",
                      "MechJeb: a warp beeps once at its start and its end, not for the player, and once when MechJeb stops the player's", warps(t => t % 1 == 0, warped));
                var gap = new AutopilotGaps();
                Check(gap.Take("stage", 0) && !gap.Take("stage", 0.03f) && gap.Take("plan", 0.1f) && gap.Take("stage", 3), "MechJeb: two stages in one moment are one beep", null);
                var probeChecks = new ProbeChecks(); int answers = 0, stages = 0;
                probeChecks.Job("ascent");
                for (float t = 0; t < 600; t += 1)
                {
                    if (probeChecks.Wants("stage", t)) { probeChecks.Checked("stage", t); stages++; }
                    if (probeChecks.WantsAnswer(t)) { probeChecks.Answered(t); answers++; }
                }
                bool rested = !probeChecks.WantsAnswer(600); probeChecks.Job("node");
                Check(stages == 50 && answers == ProbeChecks.MaxAnswers && rested && probeChecks.WantsAnswer(600), "MechJeb: a probe checks a stage every 12 s at most, and MechJeb beeps back a limited number of times", stages + " " + answers);
                Check(!probeChecks.Wants("ascent_on", 900) && !probeChecks.Wants("land_done", 900) && probeChecks.Wants("warp_on", 900) && probeChecks.Wants("plane_off", 900) && probeChecks.Wants("drive_on", 900) && probeChecks.Wants("plan", 900), "MechJeb: an autopilot that goes on has its own talk with the probe", null);
                var talkOf = new AutopilotComments(); int spoken = 0;
                talkOf.Job("ascent");
                for (float t = 0; t < 500; t += 1) foreach (string topic in AutopilotComments.Topics) if (talkOf.Wants(topic, t)) { talkOf.Said(topic, t); spoken++; }
                bool full = spoken == AutopilotComments.MaxPerJob;
                talkOf.Job(null); bool still = !talkOf.Wants("stage", 510); talkOf.Job("node");
                Check(full && still && talkOf.Wants("stage", 510) && !talkOf.Wants("burn_end", 510) && !new AutopilotComments().Wants("panels", 0),
                      "MechJeb: the talk about its work has a maximum per job, and some beeps get none", spoken.ToString());
                var lost = new AutopilotComments(); lost.Said("plan", 100); lost.Said("burn_climb", 200); lost.Unsaid();
                bool back = lost.Wants("burn_climb", 201) && !lost.Wants("plan", 180);
                lost.Unsaid();
                Check(back && !lost.Wants("plan", 180) && AutopilotComments.LateFor("stage") < AutopilotComments.LateFor("burn_climb"),
                      "MechJeb: a comment that never came on the air does not count, and only the last one is taken back", null);
                Check(MechJebRules.NameOf("Otto") == "Otto" && MechJebRules.NameOf(null) == "MechJeb" && MechJebRules.NameOf("") == "MechJeb" && MechJebRules.NameOf("#autoLOC_501232") == "MechJeb"
                      && MechJebRules.IsPart("mumech.MJ2.AR202") && !MechJebRules.IsPart("probeCoreHex.v2") && !MechJebRules.IsPart(null),
                      "MechJeb: it goes by the name of its part, and only the MechJeb case is that part", MechJebRules.NameOf("Otto"));
                var named = new List<string>();
                foreach (string f in System.IO.Directory.GetFiles(System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "../../GameData/Lonapse")), "*.tsv", System.IO.SearchOption.AllDirectories))
                    foreach (string row in System.IO.File.ReadAllLines(f))
                    {
                        string[] c = row.Split('\t');
                        if (c.Length > 13 && !row.StartsWith("#") && (c[11].Contains("MechJeb") || c[12].Contains("MechJeb"))) named.Add(c[0]);
                    }
                Check(named.Count == 0, "MechJeb: no line has its name written in, because a player can rename it", string.Join(", ", named.ToArray()));
                ProbeVoiceSpec mjVoice = MechJebRules.Voice();
                Check(Array.TrueForAll(ProbeVoiceSpec.Stock(), v => !v.SameSound(mjVoice) && v.Name != mjVoice.Name) && ProbeSynth.Render(mjVoice, "happy", 0, (lo, hi) => (lo + hi) / 2).Length > 1000
                      && Array.IndexOf(ProbeVoiceSpec.Waves, mjVoice.Wave) >= 0, "MechJeb: it has a voice of its own", null);
            }
            {
                string gd = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "../../GameData/Lonapse"));
                var mjErrors = new List<string>();
                var mjTable = DialogueTable.Parse(System.IO.File.ReadAllLines(System.IO.Path.Combine(gd, "Compat/MechJeb2/mechjeb.tsv")), "mechjeb.tsv", mjErrors);
                var missing = new List<string>();
                foreach (string k in new[] { "ascent", "rdv", "dock", "land", "node" })
                    foreach (string ev in new[] { MechJebRules.OnEvent(k, false), MechJebRules.EndEvent(k, "off"), MechJebRules.EndEvent(k, "done") })
                    {
                        if (ev == null || ev == "mechjeb.node_off") continue;
                        string line = ev.Replace('.', '_');
                        bool meta = mjTable.Lines.Exists(l => l.Get("trigger") == "meta" && l.Get("on") == ev);
                        bool mc = mjTable.Lines.Exists(l => l.Get("trigger") == "event" && l.Get("on") == ev && l.Alternatives.Count >= 3);
                        bool re = mjTable.Lines.Exists(l => l.Get("trigger") == "reply" && l.Get("to") == line && l.Alternatives.Count >= 3);
                        if (!meta || !mc || !re) missing.Add(ev);
                    }
                // the lines as the game has them: a scene with the condition in its table has to be recognised there too
                foreach (string f in new[] { "Crew/launch.tsv", "Crew/readout.tsv", "Crew/landing.tsv", "Probe/readout.tsv" })
                {
                    int asking = 0, others = 0;
                    foreach (DialogueLine l in DialogueTable.Parse(System.IO.File.ReadAllLines(System.IO.Path.Combine(gd, "Phrases/" + f)), f, mjErrors).Lines)
                        if (l.Get("seq") == "1")
                        {
                            bool asks = MechJebRules.AboutMechJeb(new PhraseEntry { Dialogue = l });
                            if (asks) asking++;
                            else if (l.Get("scene").StartsWith("mechjeb_", StringComparison.Ordinal)) others++;
                        }
                    Check(asking >= 3 && others == 0, "MechJeb: its scenes in " + f + " are recognised and go first", asking + " " + others);
                }
                var notAsking = new List<string>(); int scenes = 0;
                foreach (string f in new[] { "launch.tsv", "readout.tsv", "landing.tsv" })
                    foreach (DialogueLine l in DialogueTable.Parse(System.IO.File.ReadAllLines(System.IO.Path.Combine(gd, "Phrases/Crew/" + f)), f, mjErrors).Lines)
                        if (l.Get("scene").StartsWith("mechjeb_", StringComparison.Ordinal) && l.Get("seq") == "1")
                        {
                            scenes++;
                            if (!l.Alternatives.TrueForAll(a => MechJebRules.AsksMechJeb(a.When))) notAsking.Add(l.Id);
                        }
                // a probe has its own scenes for every one of these events, and for what the autopilot did
                var probeScenes = new Dictionary<string, int>();
                foreach (string f in new[] { "events.tsv", "readout.tsv" })
                    foreach (DialogueLine l in DialogueTable.Parse(System.IO.File.ReadAllLines(System.IO.Path.Combine(gd, "Phrases/Probe/" + f)), f, mjErrors).Lines)
                    {
                        if (l.Get("seq") != "1") continue;
                        bool asks = l.Alternatives.Count > 0 && l.Alternatives.TrueForAll(a => MechJebRules.AsksMechJeb(a.When));
                        string k = l.Get("trigger") == "flight.probe_autopilot" ? l.Get("topic") : asks ? l.Get("trigger") : null;
                        if (k == null) continue;
                        if (l.Get("trigger") == "flight.probe_autopilot" && k != MechJebRules.AloneTopic && k != ProbeChecks.AnswerTopic && k != AutopilotComments.Praise && k != AutopilotComments.StageCheck && !l.Alternatives.TrueForAll(x => MechJebRules.IsBeep(x.Id))) missing.Add("beep " + l.Id);
                        int n; probeScenes.TryGetValue(k, out n); probeScenes[k] = n + 1;
                    }
                foreach (string k in new List<string>(PhraseTable.AutopilotTopics) { "flight.touchdown", "flight.probe_burn_done", "flight.probe_land_done" })
                {
                    int n; probeScenes.TryGetValue(k, out n);
                    if (k != "any" && n < 3) missing.Add("probe " + k);
                }
                foreach (string k in new List<string>(AutopilotComments.Topics) { AutopilotComments.StageCheck })
                {
                    if (!mjTable.Lines.Exists(l => l.Get("trigger") == "meta" && l.Get("on") == "mechjeb." + k)) missing.Add("crew " + k);
                    if (!mjTable.Lines.Exists(l => l.Get("trigger") == "chat" && l.Get("on") == "mechjeb." + k)) missing.Add("chat " + k);
                }
                foreach (DialogueLine l in mjTable.Lines)
                    if (l.Get("trigger") == "meta" && Array.IndexOf(PhraseTable.AutopilotTopics, MechJebRules.ProbeTopic(l.Get("on"))) < 0) missing.Add("topic " + l.Get("on"));
                Check(mjErrors.Count == 0 && missing.Count == 0 && scenes >= 55 && notAsking.Count == 0,
                      "MechJeb: every event has its meta row, Mission Control lines and replies, every autopilot scene asks for it, a probe has its own",
                      string.Join("; ", mjErrors.ToArray()) + " missing " + string.Join(", ", missing.ToArray()) + " / " + scenes + " scenes, not asking " + string.Join(", ", notAsking.ToArray()));
            }

            // priorities
            Check(EventPriority.CrewLost > EventPriority.PartLost && EventPriority.PartLost > EventPriority.Power && EventPriority.Power > EventPriority.Signal
                  && EventPriority.Signal > EventPriority.Science && EventPriority.Science > EventPriority.Soi, "events: priority order of the plan", null);
        }

        static void BadassTests()
        {
            KerbalVoice b = KerbalVoice.Create("Tough Kerman", 0.5f, 0.5f, true), n = KerbalVoice.Create("Soft Kerman", 0.5f, 0.5f, false);
            b.ApplyPersona(new Persona(0.5f, 0.5f, true, false, null), true); n.ApplyPersona(new Persona(0.5f, 0.5f, false, false, null), true);
            for (int i = 0; i < 5; i++) { b.UpdateStress(1f); n.UpdateStress(1f); }
            Check(b.band == Band.Tense && n.band == Band.Panic && b.sk > 0.9f && b.VoiceStress < b.tenseAt && n.VoiceStress == n.sk, "badass: the stress is there, but no panic and nothing to hear", b.band + " " + b.VoiceStress);
            b.ApplyPersona(new Persona(0.5f, 0.5f, true, false, null), false); b.UpdateStress(1f);
            Check(b.band == Band.Panic && b.VoiceStress == b.sk, "badass: with the personality off a badass panics like everybody", b.band.ToString());
            Check(PacingRules.VoiceBand("tense", true, true) == "calm" && PacingRules.VoiceBand("panic", false, true) == "calm" && PacingRules.VoiceBand("calm", false, true) == "calm"
                  && PacingRules.VoiceBand("tense", true, false) == "panic", "badass: always the calm voice", null);
            var errors = new List<string>();
            string path = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "../../GameData/Lonapse/Phrases/Crew/badass.tsv"));
            var causes = new Dictionary<string, int>(); var events = new HashSet<string>(); string bad = "";
            foreach (DialogueLine l in DialogueTable.Parse(System.IO.File.ReadAllLines(path), "badass.tsv", errors).Lines)
            {
                if (l.Get("persona") != "badass") bad += " trait " + l.Id;
                events.Add(l.Get("trigger"));
                if (l.Get("trigger") == "flight.chatter" && l.Get("seq") == "1") { int c; causes.TryGetValue(l.Get("cause"), out c); causes[l.Get("cause")] = c + 1; }
                if (l.Get("speaker") != "kerbal_a") continue;
                foreach (DialogueAlternative a in l.Alternatives)
                    if (a.Emotion == null || a.Emotion.Length == 0 || a.Emotion == "worried" || a.Emotion == "scared") bad += " afraid " + a.Id;
            }
            foreach (string c in PhraseTable.Causes) { int k; if (!causes.TryGetValue(c, out k) || k < 4) bad += " few " + c; }
            foreach (string ev in new[] { "fuel_out", "fuel_out_fall", "fuel_out_last" }) if (!events.Contains("flight." + ev) || !events.Contains("flight." + ev + "_alone")) bad += " no " + ev;
            Check(errors.Count == 0 && bad == "", "badass: own lines for every danger, and never a scared one", bad + string.Join(" ", errors.ToArray()));
        }

        static void FaceTests()
        {
            Check(FaceMath.Mood("panic", "chatter", "ascent", false, false) == -1f && FaceMath.Mood("panic", null, null, false, true) == FaceMath.MoodBadass,
                  "face: panic is full fear, a badass grins", null);
            Check(FaceMath.Mood("tense", "chatter", "ascent", false, false) == -0.5f && FaceMath.Mood("tense", null, null, false, true) == 0.4f,
                  "face: tense -0.5, badass tense +0.4", null);
            Check(FaceMath.Mood("calm", "chatter", "ascent", false, false) == 0.8f && FaceMath.Mood("calm", "staging", "orbit", false, false) == 0.8f
                  && FaceMath.Mood("calm", "staging", "launch", true, false) == 0.8f && FaceMath.Mood("calm", "relief", null, false, false) == 0.8f,
                  "face: calm chatter, calm phase, intercom and relief grin +0.8", null);
            Check(FaceMath.Mood("calm", "staging", "launch", false, false) == FaceMath.MoodCalm && FaceMath.Mood("none", "staging", "ascent", false, true) == 0.4f
                  && FaceMath.Mood(null, "touchdown", null, false, false) == FaceMath.MoodCalm, "face: plain calm callout a hint of a smile, badass +0.4", null);
            Check(FaceMath.IsCalmPhase("landed") && !FaceMath.IsCalmPhase("reentry")
                  && Array.TrueForAll(PhraseTable.Phases, ph => FaceMath.IsCalmPhase(ph) == PhraseTable.IsCalmPhase(ph)),
                  "face: IsCalmPhase equals PhraseTable.IsCalmPhase", null);
            Check(FaceMath.BandName(0) == "calm" && FaceMath.BandName(1) == "tense" && FaceMath.BandName(2) == "panic" && FaceMath.BandName(7) == "panic"
                  && FaceMath.BandName((int)Band.Panic) == "panic" && FaceMath.BandName((int)Band.Tense) == "tense", "face: BandName follows the Band enum", null);
            Check(FaceMath.Stronger(0.4f, -0.8f) == -0.8f && FaceMath.Stronger(-0.5f, 0.5f) == -0.5f, "face: Stronger by magnitude", null);

            Check(Math.Abs(FaceMath.Blend(0.3f, -1f, 0f, 1f) - 0.3f) < 1e-5f && Math.Abs(FaceMath.Blend(0.3f, -1f, 1f, 1f) + 1f) < 1e-5f
                  && Math.Abs(FaceMath.Blend(0.3f, -1f, 1f, -1f) - 1f) < 1e-5f && Math.Abs(FaceMath.Blend(0.3f, 0.8f, 5f, 1f) - 0.8f) < 1e-5f,
                  "face: Blend weight 0 keeps stock, 1 gives mood, sign -1 flips, weight clamped to 1", null);
            Near(FaceMath.Blend(0f, 0.8f, 0.5f, 1f), 0.4, 1e-6, "face: Blend half way");
            bool inRange = true;
            float[] vals = { -5f, -1f, -0.3f, 0f, 0.7f, 1f, 3f, float.NaN, float.PositiveInfinity, float.NegativeInfinity };
            foreach (float s in vals) foreach (float m in vals) foreach (float w in vals) foreach (float sign in new float[] { -1f, 1f })
            {
                float b = FaceMath.Blend(s, m, w, sign);
                if (float.IsNaN(b) || b < -1f || b > 1f) inRange = false;
            }
            Check(inRange, "face: Blend stays in -1..1 for any input (NaN and Infinity included)", null);
            float wr = 0f;
            for (int i = 0; i < 10; i++) wr = FaceMath.Ramp(wr, true, 0.02f, 0.2f, 0.4f);
            Near(wr, 1.0, 1e-5, "face: Ramp rises to 1 in the rise time");
            wr = FaceMath.Ramp(wr, false, 0.1f, 0.2f, 0.4f);
            Near(wr, 0.75, 1e-5, "face: Ramp falls at 1/fall per second");
            Check(FaceMath.Ramp(0.5f, true, 1f, 0f, 0f) == 1f && FaceMath.Ramp(0.5f, false, 10f, 0.2f, 0.4f) == 0f && FaceMath.Ramp(float.NaN, true, float.NaN, 1f, 1f) == 0f,
                  "face: Ramp limits 0..1, zero time jumps, NaN safe", null);
            Check(FaceMath.Smooth01(-1f) == 0f && FaceMath.Smooth01(2f) == 1f && FaceMath.Smooth01(0.5f) == 0.5f && FaceMath.Smooth01(float.NaN) == 0f, "face: Smooth01", null);
            float f = 0f;
            for (int i = 0; i < 200; i++) f = FaceMath.Follow(f, 20f, 0.02f, 4f);
            Check(Math.Abs(f - 20f) < 0.01f && FaceMath.Follow(5f, 20f, 0.02f, 0f) == 5f && FaceMath.Follow(5f, float.NaN, 0.02f, 4f) == 5f
                  && FaceMath.Follow(5f, 20f, -1f, 4f) == 5f, "face: Follow converges, rate 0, NaN target or negative dt hold", f.ToString("0.###"));
            Near(FaceMath.Follow(0f, 1f, 0.25f, 4f), 1 - Math.Exp(-1), 1e-5, "face: Follow one time constant");
            Check(FaceMath.WrapDeg(190f) == -170f && FaceMath.WrapDeg(-190f) == 170f && FaceMath.WrapDeg(720f) == 0f && FaceMath.WrapDeg(float.NaN) == 0f,
                  "face: WrapDeg to -180..180", null);
            Check(FaceMath.ClampAngle(40f, 25f) == 25f && FaceMath.ClampAngle(-40f, 25f) == -25f && FaceMath.ClampAngle(200f, 25f) == -25f
                  && FaceMath.ClampAngle(10f, 25f) == 10f && FaceMath.ClampAngle(150f, 500f) == 90f && FaceMath.ClampAngle(10f, -5f) == 0f
                  && FaceMath.ClampAngle(10f, float.NaN) == 0f, "face: ClampAngle limits to +-max, max clamped to 0..90", null);
            Near(FaceMath.SignedAngleAround(0, 1, 0, 0, 0, 1, 1, 0, 0), 90, 1e-3, "face: SignedAngleAround +Z to +X around +Y is +90 (Rodrigues)");
            Near(FaceMath.SignedAngleAround(0, 1, 0, 0, 0, 1, -1, 0, 0), -90, 1e-3, "face: SignedAngleAround +Z to -X around +Y is -90");
            Near(FaceMath.SignedAngleAround(0, 2, 0, 0, 0.3f, 1, 1, 5f, 1), 45, 1e-3, "face: SignedAngleAround ignores the axis component");
            Check(FaceMath.SignedAngleAround(0, 0, 0, 0, 0, 1, 1, 0, 0) == 0f && FaceMath.SignedAngleAround(0, 1, 0, 0, 0, 1, 0, 3, 0) == 0f
                  && FaceMath.SignedAngleAround(0, 1, 0, 0, 1, 0, 1, 0, 0) == 0f, "face: SignedAngleAround 0 for a zero axis or a target on the axis", null);
            Check(FaceMath.TurnTarget(60f, 25f, 0.5f) == 12.5f && FaceMath.TurnTarget(-10f, 25f, 1f) == -10f && FaceMath.TurnTarget(60f, 25f, 3f) == 25f,
                  "face: TurnTarget clamps, then scales (scale clamped to 0..1)", null);
            Check(FaceMath.AxisIndex(0f) == 0 && FaceMath.AxisIndex(1.4f) == 1 && FaceMath.AxisIndex(9f) == 2 && FaceMath.AxisIndex(-3f) == 0 && FaceMath.AxisIndex(float.NaN) == 1,
                  "face: AxisIndex rounds and clamps", null);
            bool testOk = true;
            for (float t = 0f; t < 10f; t += 0.05f)
            {
                float m = FaceMath.TestMood(t), y = FaceMath.TestYaw(t, 25f);
                if (m < -1f || m > 1f || y < -25f || y > 25f) testOk = false;
            }
            Check(testOk && Math.Abs(FaceMath.TestMood(1f) - 1f) < 1e-5, "face: test mood and test yaw stay in range", null);
        }

        static string HudName(int i) { return new string[] { "navball", "portraits", "staging", "time", "altimeter" }[i]; }

        static void SubtitleTests()
        {
            // clearance of the HUD for every preset, screen and scale
            int[][] screens = { new int[] { 1280, 720 }, new int[] { 1920, 1080 }, new int[] { 3840, 2160 } };
            float[] scales = { 0.8f, 1.0f, 1.2f, 1.5f };
            List<string> hits = new List<string>();
            List<string> narrow = new List<string>();
            List<string> oneOnly = new List<string>();
            int cases = 0;
            float maxH = SubtitleLayout.EntryHeight(true, 11f * 1.6f + 3f, 2f * (15f * 1.6f + 4f));
            foreach (int[] sc in screens)
                foreach (float ui in scales)
                    foreach (float nav in scales)
                        foreach (string pos in new string[] { SubtitleLayout.AboveNavball, SubtitleLayout.TopLeft, SubtitleLayout.BottomLeft })
                        {
                            cases++;
                            float W = sc[0], H = sc[1];
                            HudScales s = new HudScales(ui, nav, 1f, 1f, 1f);
                            SubColumn c = SubtitleLayout.Column(pos, W, H, s, 0.5f, 0.78f);
                            SubRect band = c.growUp ? new SubRect(c.x, c.minY, c.w, c.anchorY - c.minY) : new SubRect(c.x, c.anchorY, c.w, c.maxY - c.anchorY);
                            SubRect[] hud = { SubtitleLayout.Navball(W, H, s), SubtitleLayout.Portraits(W, H, s), SubtitleLayout.Staging(W, H, s),
                                              SubtitleLayout.TimeWarp(W, H, s), SubtitleLayout.Altimeter(W, H, s) };
                            string id = pos + " " + W + "x" + H + " ui " + ui + " nav " + nav;
                            if (!band.InsideScreen(W, H)) hits.Add(id + " off screen " + band);
                            for (int i = 0; i < hud.Length; i++) if (band.Overlaps(hud[i])) hits.Add(id + " hits " + HudName(i) + " " + band + " vs " + hud[i]);
                            if (c.w < SubtitleLayout.MinWidth) narrow.Add(id + " w " + c.w.ToString("0"));
                            // two entries of two lines at the largest size fit and stay in the band
                            float[] hs = { maxH, maxH };
                            SubRect[] rects = new SubRect[2];
                            int first = SubtitleLayout.Stack(c, hs, 2, rects);
                            for (int i = first; i < 2; i++)
                            {
                                if (!rects[i].InsideScreen(W, H)) hits.Add(id + " entry " + i + " off screen");
                                foreach (SubRect h in hud) if (rects[i].Overlaps(h)) { hits.Add(id + " entry " + i + " hits HUD " + rects[i]); break; }
                            }
                            if (first > 1 || rects[1].h < maxH - 0.01f) narrow.Add(id + " newest entry not placed in full");
                            if (first != 0) oneOnly.Add(W + "x" + H + " ui " + ui + " nav " + nav + " " + pos);
                            if (pos == SubtitleLayout.AboveNavball && ui * nav <= 1.5f * 1.5f + 1e-3f)
                            {
                                float want = H - 200f * ui * nav - 12f;
                                if (Math.Abs(c.anchorY - want) > 0.5f && c.anchorY > want) hits.Add(id + " anchor " + c.anchorY + " below " + want);
                            }
                        }
            Check(hits.Count == 0, "subtitle: column and 2 stacked entries clear navball, portraits, staging, time and altimeter (" + cases + " cases, 1280x720 to 3840x2160, UI and navball 0.8 to 1.5)", Short(hits, 4));
            Check(narrow.Count == 0, "subtitle: every column is at least " + SubtitleLayout.MinWidth + " px wide and holds the newest entry at size 1.6", Short(narrow, 4));
            // informational: where two 2-line entries at size 1.6 do not fit, Stack drops the older one
            Check(true, "subtitle: cases where only 1 entry of 2 lines at size 1.6 fits (the older one is dropped)", oneOnly.Count + " of " + cases + ": " + Short(oneOnly, 4));
            {
                var bottom = SubtitleLayout.Column(SubtitleLayout.Custom, 1920, 1080, HudScales.One, .5f, 1f);
                var panels = new[] { SubtitleLayout.Navball(1920, 1080, HudScales.One), SubtitleLayout.Portraits(1920, 1080, HudScales.One) };
                var sizes = new[] { 57.3f, 48.2f };
                var boxes = new SubRect[2];
                var open = SubtitleLayout.AvoidHud(bottom, 1920, 1080, panels, sizes, 2);
                Check(SubtitleLayout.Stack(open, sizes, 2, boxes) == 0 && boxes[1].Bottom == 868 && boxes[0].InsideScreen(1920, 1080),
                      "subtitle: both lines fit above the navball", open.anchorY.ToString());
                panels[0] = new SubRect(800, 990, 320, 90);
                var sliding = SubtitleLayout.AvoidHud(bottom, 1920, 1080, panels, sizes, 2);
                panels[0] = new SubRect();
                var closed = SubtitleLayout.AvoidHud(bottom, 1920, 1080, panels, sizes, 2);
                Check(sliding.anchorY == 978 && closed.anchorY == 1068 && closed.x == bottom.x,
                      "subtitle: slide down as the navball closes", sliding.anchorY + " " + closed.anchorY);
                var custom = SubtitleLayout.Column(SubtitleLayout.Custom, 1920, 1080, HudScales.One, 1, 1);
                var clear = SubtitleLayout.AvoidHud(custom, 1920, 1080, panels, sizes, 2);
                SubtitleLayout.Stack(clear, sizes, 2, boxes);
                Check(!boxes[1].Overlaps(panels[1]) && boxes[1].InsideScreen(1920, 1080) && custom.anchorY == 1068,
                      "subtitle: dodge portraits without changing the saved custom position", boxes[1].ToString());
            }
            {
                SubColumn c = SubtitleLayout.Column(SubtitleLayout.AboveNavball, 1920, 1080, HudScales.One, 0.5f, 0.78f);
                SubColumn cc = SubtitleLayout.Column(SubtitleLayout.Custom, 1920, 1080, HudScales.One, 0.5f, 0.78f);
                Check(Math.Abs(c.anchorY - 1080 * 0.78f) < 0.01f && Math.Abs(c.w - 640f) < 0.01f && Math.Abs(c.x + c.w * 0.5f - 960f) < 0.01f && c.growUp
                      && Math.Abs(c.anchorY - cc.anchorY) < 0.01f && Math.Abs(c.x - cc.x) < 0.01f,
                      "subtitle: above_navball at 1920x1080 sits where custom X 0.5 / Y 0.78 sits (640 wide, centred, bottom edge at 0.78 H)", c.x + " " + c.w + " " + c.anchorY);
                SubColumn c2 = SubtitleLayout.Column(SubtitleLayout.AboveNavball, 1280, 720, new HudScales(1.2f, 1.1f, 1f, 1f, 1f), 0.5f, 0.78f);
                Check(Math.Abs(c2.anchorY - (720 - 200 * 1.2f * 1.1f - 12)) < 0.01f, "subtitle: above_navball stays above a large navball (UI_SCALE x UI_SCALE_NAVBALL)", c2.anchorY.ToString("0.#"));
            }
            {
                SubColumn cu = SubtitleLayout.Column(SubtitleLayout.Custom, 1920, 1080, HudScales.One, 0.5f, 0.78f);
                SubColumn cl = SubtitleLayout.Column(SubtitleLayout.Custom, 1920, 1080, HudScales.One, -3f, 9f);
                Check(Math.Abs(cu.anchorY - 1080 * 0.78f) < 0.01f && Math.Abs(cu.x + cu.w * 0.5f - 960f) < 0.01f
                      && cl.x >= SubtitleLayout.Margin && cl.anchorY <= 1080 - SubtitleLayout.Margin,
                      "subtitle: custom position from subtitleX/Y, clamped on screen", null);
                SubColumn bad = SubtitleLayout.Column("bogus", float.NaN, 0f, new HudScales(float.NaN, 0f, -1f, 99f, 1f), float.NaN, float.NaN);
                Check(!float.IsNaN(bad.x) && !float.IsNaN(bad.anchorY) && bad.w >= 1f, "subtitle: Column survives NaN and zero input", null);
                // subtitleWidth: a factor on the preset width, never past the HUD, the position stays
                bool widthOk = true;
                string widthBad = null;
                string[] wpos = { SubtitleLayout.AboveNavball, SubtitleLayout.Custom, SubtitleLayout.TopLeft, SubtitleLayout.BottomLeft };
                for (int pi = 0; pi < wpos.Length; pi++)
                {
                    SubColumn w1 = SubtitleLayout.Column(wpos[pi], 1920, 1080, HudScales.One, 0.5f, 0.78f, 1f);
                    SubColumn w0 = SubtitleLayout.Column(wpos[pi], 1920, 1080, HudScales.One, 0.5f, 0.78f);
                    SubColumn wn = SubtitleLayout.Column(wpos[pi], 1920, 1080, HudScales.One, 0.5f, 0.78f, 0.5f);
                    SubColumn ww = SubtitleLayout.Column(wpos[pi], 1920, 1080, HudScales.One, 0.5f, 0.78f, 1.6f);
                    SubColumn wx = SubtitleLayout.Column(wpos[pi], 1920, 1080, HudScales.One, 0.5f, 0.78f, 99f);
                    bool ok = Math.Abs(w1.w - w0.w) < 0.01f && Math.Abs(w1.x - w0.x) < 0.01f
                              && wn.w < w1.w - 1f && ww.w >= w1.w - 0.01f && Math.Abs(wx.w - ww.w) < 0.01f
                              && Math.Abs(wn.anchorY - w1.anchorY) < 0.01f && Math.Abs(ww.anchorY - w1.anchorY) < 0.01f
                              && ww.x >= 0f && ww.x + ww.w <= 1920f;
                    if (!ok) { widthOk = false; widthBad = wpos[pi] + ": " + wn.w + " / " + w1.w + " / " + ww.w; }
                }
                Check(widthOk, "subtitle: width scale 0.5 makes every preset narrower, 1.6 wider or the same, same anchor, clamped to 1.6", widthBad);
                SubColumn wc = SubtitleLayout.Column(SubtitleLayout.Custom, 1920, 1080, HudScales.One, 0.5f, 0.78f, 1.6f);
                SubColumn wa = SubtitleLayout.Column(SubtitleLayout.AboveNavball, 1920, 1080, HudScales.One, 0.5f, 0.78f, 1.6f);
                Check(Math.Abs(wc.w - 1024f) < 0.01f && Math.Abs(wc.x + wc.w * 0.5f - 960f) < 0.01f && wa.w <= 1920f - 2f * SubtitleLayout.Margin,
                      "subtitle: custom at 1.6 is 1024 px wide and centred, above_navball stays on screen", wc.w + " " + wa.w);
                SubColumn wNaN = SubtitleLayout.Column(SubtitleLayout.Custom, 1920, 1080, HudScales.One, 0.5f, 0.78f, float.NaN);
                Check(Math.Abs(wNaN.w - 640f) < 0.01f, "subtitle: width scale NaN counts as 1", null);
                HudScales hs = new HudScales(float.NaN, 0f, -1f, 99f, 0.1f).Sanitized();
                Check(hs.ui == 1f && hs.navball == 1f && hs.staging == 1f && hs.time == 3f && hs.crew == 0.3f, "subtitle: HudScales.Sanitized", null);
            }
            {
                // stacking: newest at the bottom, the oldest is dropped when it does not fit
                SubColumn c = new SubColumn { x = 10, w = 300, anchorY = 500, minY = 400, maxY = 500, growUp = true };
                float[] hs = { 40, 40, 40 };
                SubRect[] rects = new SubRect[3];
                int first = SubtitleLayout.Stack(c, hs, 3, rects);
                Check(first == 1 && rects[2].Bottom == 500f && rects[1].Bottom == 500f - 40f - SubtitleLayout.Gap, "subtitle: Stack newest at the bottom, oldest dropped when there is no room",
                      "first " + first);
                SubColumn d = new SubColumn { x = 10, w = 300, anchorY = 100, minY = 100, maxY = 120, growUp = false };
                Check(SubtitleLayout.Stack(d, new float[] { 50, 50 }, 2, new SubRect[2]) == 1, "subtitle: Stack always places the newest entry", null);
                Check(SubtitleLayout.Stack(d, hs, 0, rects) == 0, "subtitle: Stack with no entries", null);
            }
            {
                // Ellipsize with a fake measure: 8 px per char, 300 px wide, 20 px per line
                Func<string, float> h = s => (float)Math.Ceiling(Math.Max(1, s.Length) * 8f / 300f) * 20f;
                string shortT = "Copy that.";
                string longT = "Control, we have a small problem with the fuel lines and the left booster is making a very strange noise right now, please advise us soon.";
                string el = SubtitleLayout.Ellipsize(longT, h, 40f);
                Check(SubtitleLayout.Ellipsize(shortT, h, 40f) == shortT, "subtitle: Ellipsize leaves fitting text alone", null);
                Check(el.EndsWith("...") && h(el) <= 40f && el.Length > 40 && longT.StartsWith(el.Substring(0, el.Length - 3).TrimEnd())
                      && el[el.Length - 4] != ' ', "subtitle: Ellipsize cuts long text to 2 lines with ...", el);
                string cut = el.Substring(0, el.Length - 3);
                Check(longT.Length > cut.Length && (longT[cut.Length] == ' ' || longT[cut.Length] == ','), "subtitle: Ellipsize cuts at a word", cut);
                Check(SubtitleLayout.Ellipsize(null, h, 40f) == "" && SubtitleLayout.Ellipsize("abc", null, 40f) == "abc", "subtitle: Ellipsize null safe", null);
            }
            {
                int[] counts = new int[SubtitleLayout.Palette.Length];
                string[] first = { "Jebediah", "Bill", "Bob", "Valentina", "Jenmy", "Kirrim", "Dunford", "Tomgel", "Lodan", "Herbie", "Sigdred", "Mitzon",
                                   "Ludwig", "Gemory", "Samkin", "Wernher", "Gene", "Linus", "Mortimer", "Walt", "Bartbert", "Corgan", "Adeny", "Haldun", "Erlin" };
                int n = 0;
                foreach (string a in first) foreach (string b in new string[] { "Kerman", "Kermin", "Kerbal", "Kermy" }) { counts[SubtitleLayout.ColorIndex(a + " " + b)]++; n++; }
                int min = int.MaxValue, max = 0;
                foreach (int c in counts) { min = Math.Min(min, c); max = Math.Max(max, c); }
                Check(min > 0 && max <= 2.2 * n / counts.Length, "subtitle: ColorIndex spreads " + n + " names over all 8 colours",
                      string.Join(",", Array.ConvertAll(counts, x => x.ToString())));
                Check(SubtitleLayout.ColorIndex(" Jebediah Kerman ") == SubtitleLayout.ColorIndex("jebediah kerman") && SubtitleLayout.ColorIndex(null) == SubtitleLayout.ColorIndex(""),
                      "subtitle: ColorIndex ignores case and spaces, null safe", null);
                Check(SubtitleLayout.SpeakerColor("MC", true) == SubtitleLayout.McColor && SubtitleLayout.SpeakerColor("Mission Control", true) == SubtitleLayout.McColor
                      && SubtitleLayout.SpeakerColor(" capcom ", true) == SubtitleLayout.McColor && SubtitleLayout.SpeakerColor("MC", false) == SubtitleLayout.PlainColor
                      && SubtitleLayout.SpeakerColor("Bob Kerman", false) == SubtitleLayout.PlainColor
                      && SubtitleLayout.SpeakerColor("Bob Kerman", true) == SubtitleLayout.Palette[SubtitleLayout.ColorIndex("Bob Kerman")],
                      "subtitle: MC amber, crew palette, PlainColor with colours off", null);
                double minDist = 9;
                foreach (float[] p in SubtitleLayout.Palette)
                {
                    double d = Math.Sqrt(Math.Pow(p[0] - SubtitleLayout.McColor[0], 2) + Math.Pow(p[1] - SubtitleLayout.McColor[1], 2) + Math.Pow(p[2] - SubtitleLayout.McColor[2], 2));
                    minDist = Math.Min(minDist, d);
                }
                Check(minDist > 0.25, "subtitle: no palette colour close to the MC amber", "min RGB distance " + minDist.ToString("0.###"));
                Check(SubtitleLayout.SpeakerLabel("MC") == "Mission Control" && SubtitleLayout.SpeakerLabel(" Bob Kerman ") == "Bob Kerman" && SubtitleLayout.SpeakerLabel(null) == null,
                      "subtitle: SpeakerLabel", null);
            }
            {
                Check(SubtitleLayout.Alpha(10f, 10f, 13f) == 0f && Math.Abs(SubtitleLayout.Alpha(10.075f, 10f, 13f) - 0.5f) < 1e-3f && SubtitleLayout.Alpha(11.5f, 10f, 13f) == 1f
                      && Math.Abs(SubtitleLayout.Alpha(12.8f, 10f, 13f) - 0.5f) < 1e-3f && SubtitleLayout.Alpha(13f, 10f, 13f) == 0f && SubtitleLayout.Alpha(9f, 10f, 13f) == 0f
                      && SubtitleLayout.Alpha(float.NaN, 10f, 13f) == 0f, "subtitle: Alpha fades in 0.15 s and out 0.4 s", null);
                bool alphaRange = true;
                for (float now = 9f; now < 11f; now += 0.01f) { float a = SubtitleLayout.Alpha(now, 10f, 10.3f); if (a < 0f || a > 1f) alphaRange = false; }
                Check(alphaRange, "subtitle: Alpha in 0..1 for a very short entry", null);
                Check(SubtitleLayout.Duration(2f) == 2.6f && SubtitleLayout.Duration(0.1f) == 1.2f && SubtitleLayout.Duration(float.NaN) == 1.2f, "subtitle: Duration line + 0.6 s, min 1.2 s", null);
                Check(SubtitleLayout.Duration(2f, 3f) == 5f && SubtitleLayout.Duration(2f, 0f) == 2f && SubtitleLayout.Duration(0.1f, 0f) == 1.2f
                      && SubtitleLayout.Duration(2f, 99f) == 2f + SubtitleLayout.MaxHold && SubtitleLayout.Duration(2f, float.NaN) == 2.6f,
                      "subtitle: the hold setting adds its seconds after the line, 0 to 10 s, at least 1.2 s on screen", null);
                var sh = new Settings { subtitleHold = 25f };
                sh.Clamp();
                var sh2 = new Settings { subtitleHold = float.NaN };
                sh2.Clamp();
                Check(sh.subtitleHold == SubtitleLayout.MaxHold && sh2.subtitleHold == SubtitleLayout.DefaultHold && new Settings().subtitleHold == 0.6f,
                      "subtitle: the hold setting is clamped, the default keeps the old 0.6 s", sh.subtitleHold + " " + sh2.subtitleHold);
                Check(SubtitleLayout.FontSize(1f) == 15 && SubtitleLayout.FontSize(5f) == 24 && SubtitleLayout.FontSize(0.1f) == (int)Math.Round(15f * 0.7f) && SubtitleLayout.LabelFontSize(0.7f) >= 9,
                      "subtitle: font 15 px x size, size clamped 0.7..1.6", null);
            }
            {
                string p = SubtitleLayout.AboveNavball;
                List<string> seen = new List<string>();
                for (int i = 0; i < 4; i++) { seen.Add(p); p = SubtitleLayout.NextPreset(p); }
                Check(p == SubtitleLayout.AboveNavball && seen.Count == 4 && new HashSet<string>(seen).Count == 4, "subtitle: NextPreset cycles through all 4 presets", string.Join(",", seen.ToArray()));
                Check(SubtitleLayout.NextPreset("bogus") == SubtitleLayout.AboveNavball && SubtitleLayout.NextPreset(null) == SubtitleLayout.AboveNavball,
                      "subtitle: NextPreset of an unknown value gives the first preset", null);
                string[] ps = SubtitleLayout.Presets;
                Check(SubtitleLayout.StepPreset(ps[0], -1) == ps[ps.Length - 1] && SubtitleLayout.StepPreset(ps[ps.Length - 1], 1) == ps[0]
                      && SubtitleLayout.StepPreset(ps[1], -1) == ps[0] && SubtitleLayout.StepPreset(ps[0], 1) == SubtitleLayout.NextPreset(ps[0])
                      && SubtitleLayout.StepPreset("bogus", -1) == ps[ps.Length - 1] && SubtitleLayout.StepPreset(null, 1) == ps[0],
                      "subtitle: StepPreset goes forward and back, wrapping both ways", null);
                bool same = Settings.SubtitlePresets.Length == SubtitleLayout.Presets.Length;
                for (int i = 0; same && i < SubtitleLayout.Presets.Length; i++) if (Settings.SubtitlePresets[i] != SubtitleLayout.Presets[i]) same = false;
                Check(same && SubtitleLayout.IsPreset("custom") && !SubtitleLayout.IsPreset("Custom"), "subtitle: Settings and SubtitleLayout use the same preset strings", null);
                Check(SubtitleLayout.RoundedAlpha(0, 0, 16, 6f) < 0.1f && SubtitleLayout.RoundedAlpha(8, 8, 16, 6f) == 1f && SubtitleLayout.RoundedAlpha(8, 0, 16, 6f) == 1f,
                      "subtitle: rounded panel corners transparent, edges and centre opaque", null);
            }
        }

        static void SettingsTests()
        {
            {
                float muted = DcMath.HelmetBreathGain(1f, true, 0.016f);
                float returning = DcMath.HelmetBreathGain(muted, false, 0.175f);
                Check(muted == 0f && DcMath.HelmetBreathGain(muted, true, 2f) == 0f
                      && Math.Abs(returning - 0.5f) < 0.001f && DcMath.HelmetBreathGain(returning, false, 0.2f) == 1f
                      && DcMath.HelmetBreathGain(returning, true, 0.016f) == 0f,
                      "eva breath: silent throughout speech, fades back in and mutes again on the next line", null);
                // EVA breathing speeds up gradually while running
                Check(DcMath.EvaRunLevel(0.5f, 1f, 3f) == 0f && Math.Abs(DcMath.EvaRunLevel(2f, 1f, 3f) - 0.5f) < 1e-5f && DcMath.EvaRunLevel(9f, 1f, 3f) == 1f
                      && DcMath.EvaRunLevel(float.NaN, 1f, 3f) == 0f && DcMath.EvaRunLevel(2.5f, 0f, 0f) == 1f,
                      "eva breath: run level 0 at walk speed, 1 at run speed, fallback speeds", null);
                float x = 0f;
                for (int i = 0; i < 100; i++) x = DcMath.Exertion(x, 1f, 0.1f, 20f, 30f); // 10 s of running
                float up10 = x;
                for (int i = 0; i < 500; i++) x = DcMath.Exertion(x, 1f, 0.1f, 20f, 30f); // 60 s in total
                float up60 = x;
                for (int i = 0; i < 300; i++) x = DcMath.Exertion(x, 0f, 0.1f, 20f, 30f); // 30 s standing
                Check(up10 > 0.3f && up10 < 0.5f && up60 > 0.9f && x > 0.3f && x < up60 * 0.45f && DcMath.Exertion(float.NaN, 1f, 0f, 20f, 30f) == 0f,
                      "eva breath: exertion builds over about 20 s of running and fades over about 30 s", up10.ToString("0.00") + " " + up60.ToString("0.00") + " " + x.ToString("0.00"));
                Check(Array.IndexOf(PhraseTable.TopicsFor("chatter"), PhraseTable.SolarTopic) >= 0 && Array.IndexOf(PhraseTable.TopicsFor("power_low"), PhraseTable.SolarTopic) >= 0
                      && Array.IndexOf(PhraseTable.TopicsFor("touchdown"), PhraseTable.SolarTopic) < 0,
                      "solar: chatter and power scenes may carry the solar topic", null);
            }
            Settings d = new Settings();
            Tuning t = d.tuning;
            Check(d.personalityEffects && d.faceExpressions && d.headTurn && d.subtitleSpeaker && d.subtitleColors && d.eventSoi && d.eventScience
                  && d.eventPartLoss && d.eventPower && d.eventSignal && d.eventCrewLoss, "settings v4: new bools default true", null);
            Check(d.subtitleAvoidHud && d.subtitlePos == "above_navball" && d.subtitleX == 0.5f && d.subtitleY == 0.78f && d.subtitleSize == 1f && d.subtitleOpacity == 0.55f
                  && d.subtitleMaxEntries == 2, "settings v4: subtitle defaults", null);
            Check(t.traitPreference == 0.35f && t.personaPreference == 0.4f && t.powerLowFrac == 0.10f && t.powerOkFrac == 0.25f && t.powerMinMax == 5f
                  && t.scienceCooldown == 30f && t.scienceTopicCooldown == 60f && t.soiCooldown == 60f && t.partLostWindow == 1.5f && t.partLostCooldown == 20f
                  && t.signalHold == 3f && t.signalCooldown == 45f && t.crewLostDelay == 3f && t.somberTime == 180f && t.eventMaxAge == 600f
                  && t.headTurnMaxDeg == 25f && t.headTurnAxis == 1f && t.headTurnInvert == 0f && t.headTurnSpeed == 4f && t.faceWeight == 0.8f
                  && t.faceExpressionSign == 1f, "settings v4: TUNING defaults of the plan", null);
            Tuning t0 = new Tuning(); t0.Sanitize();
            Check(t0.traitPreference == 0.35f && t0.powerOkFrac == 0.25f && t0.eventMaxAge == 600f && t0.faceExpressionSign == 1f,
                  "settings v4: Sanitize keeps the defaults", null);

            Settings s = new Settings();
            s.subtitlePos = " TOP_LEFT ";
            s.Clamp();
            Check(s.subtitlePos == "top_left", "settings v4: subtitlePos trimmed and lower-cased", s.subtitlePos);
            s.subtitlePos = "middle"; s.Clamp();
            Check(s.subtitlePos == "above_navball", "settings v4: unknown subtitlePos falls back to above_navball", s.subtitlePos);
            s.subtitlePos = null; s.Clamp();
            Check(s.subtitlePos == "above_navball", "settings v4: null subtitlePos falls back to above_navball", null);
            {
                Settings m7 = new Settings(); m7.subtitlePos = "above_navball"; m7.MigrateValues(7);
                Settings k7 = new Settings(); k7.subtitlePos = "top_left"; k7.MigrateValues(7);
                Check(m7.subtitlePos == "above_navball" && k7.subtitlePos == "top_left", "settings v8 and v9: old above_navball ends at the new above_navball, a chosen preset stays", m7.subtitlePos + " " + k7.subtitlePos);
                Settings m8 = new Settings(); m8.subtitlePos = "custom"; m8.MigrateValues(8);
                Settings k8 = new Settings(); k8.subtitlePos = "custom"; k8.subtitleY = 0.6f; k8.MigrateValues(8);
                Settings p9 = new Settings(); p9.tuning.crewStressSemitones = 2f; p9.tuning.crewPitchMax = 1.2f; p9.MigrateValues(9);
                Settings q9 = new Settings(); q9.tuning.crewStressSemitones = 3f; q9.tuning.crewPitchMax = 1.3f; q9.MigrateValues(9);
                Check(p9.tuning.crewStressSemitones == 0f && p9.tuning.crewPitchMax == 1.12f && q9.tuning.crewStressSemitones == 3f && q9.tuning.crewPitchMax == 1.3f,
                      "settings v10: old stress pitch defaults move to the new defaults, own values stay", null);
                Settings p12 = new Settings(); p12.tuning.crewStressSemitones = 0.5f; p12.MigrateValues(12);
                Settings q12 = new Settings(); q12.tuning.crewStressSemitones = 1f; q12.MigrateValues(12);
                Check(p12.tuning.crewStressSemitones == 0f && q12.tuning.crewStressSemitones == 1f,
                      "settings v13: the old 0.5 st stress pitch goes to 0, an own value stays", null);
                Check(m8.subtitlePos == "above_navball" && k8.subtitlePos == "custom", "settings v9: custom at the old default becomes above_navball, a moved custom stays", m8.subtitlePos + " " + k8.subtitlePos);
            }
            s.subtitleX = float.NaN; s.subtitleY = 7f; s.subtitleSize = 9f; s.subtitleOpacity = -1f; s.subtitleMaxEntries = 99; s.Clamp();
            Check(s.subtitleX == 0.5f && s.subtitleY == 1f && s.subtitleSize == 1.6f && s.subtitleOpacity == 0f && s.subtitleMaxEntries == 4,
                  "settings v4: subtitle numbers clamped (NaN to default)", null);
            s.subtitleSize = 0.1f; s.subtitleMaxEntries = 0; s.Clamp();
            Check(s.subtitleSize == 0.7f && s.subtitleMaxEntries == 1, "settings v4: subtitle size and entries lower limits", null);

            Tuning n = new Tuning();
            n.faceExpressionSign = -1f; n.Sanitize();
            Check(n.faceExpressionSign == -1f, "settings v4: faceExpressionSign -1 survives Sanitize", null);
            n.faceExpressionSign = -0.3f; n.Sanitize();
            Check(n.faceExpressionSign == -1f, "settings v4: a negative faceExpressionSign becomes -1", null);
            n.faceExpressionSign = float.NaN; n.Sanitize();
            Check(n.faceExpressionSign == 1f, "settings v4: NaN faceExpressionSign becomes +1", null);
            n.faceExpressionSign = 0f; n.Sanitize();
            Check(n.faceExpressionSign == 1f, "settings v4: zero faceExpressionSign becomes +1", null);
            n.headTurnMaxDeg = -5f; n.traitPreference = 3f; n.powerLowFrac = 0.5f; n.powerOkFrac = 0.2f; n.headTurnAxis = 1.7f; n.headTurnInvert = 0.6f;
            n.Sanitize();
            Check(n.headTurnMaxDeg == 25f && n.traitPreference == 1f && n.powerOkFrac > n.powerLowFrac && n.headTurnAxis == 2f && n.headTurnInvert == 1f,
                  "settings v4: negative to default, preferences clamped, power ok above low, axis rounded, invert 0 or 1", null);
            Check(Array.IndexOf(Tuning.SignedFields, "faceExpressionSign") >= 0 && Tuning.SignedFields.Length == 1, "settings v4: only faceExpressionSign may be negative", null);
        }
    }
}
