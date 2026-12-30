// The emotions of the lines: the poses, what wins, the automatic choice and the emotion column.
using System;
using System.Collections.Generic;
using Lonapse;

static class EmotionTests
{
    static LidInput Calm { get { return new LidInput { tenseAt = 0.3f, panicAt = 0.7f, rest = 0.25f }; } }
    static LidInput With(Emotion e) { LidInput i = Calm; i.emotion = e; i.emotionW = 1f; i.emotionT = 2f; i.busy = true; return i; }
    static LidPose At(LidInput i) { return LidState.Target(i, EyeReaction.None, 0f, 0f); }
    static bool Same(LidPose a, LidPose b) { return Far(a, b) < 0.01f; }
    static float Far(LidPose a, LidPose b) { return Math.Abs(a.up - b.up) + Math.Abs(a.low - b.low) + Math.Abs(a.slant - b.slant); }
    static string Text(LidPose p) { return p.up.ToString("0.00") + " " + p.low.ToString("0.00") + " " + p.slant.ToString("0.00"); }

    static LidState Run(LidState s, LidInput i, float seconds)
    {
        for (float t = 0; t < seconds; t += 0.02f) s.Update(i, 0.02f);
        for (int n = 0; n < 40 && s.Blinking; n++) s.Update(i, 0.02f);   // not in the middle of a blink
        return s;
    }

    static string Row(params string[] pairs)
    {
        var fields = new string[DialogueTable.Columns.Length];
        for (int n = 0; n < fields.Length; n++) fields[n] = "";
        for (int n = 0; n < pairs.Length; n += 2) fields[Array.IndexOf(DialogueTable.Columns, pairs[n])] = pairs[n + 1];
        return string.Join("\t", fields);
    }

    static readonly FaceStyle Bob = new FaceStyle("Bob");
    static MouthPose Mouth(Emotion e, bool inside, bool badass) { return Bob.Mouth(e, MouthKind.Wide, 0, inside, badass); }

    public static void Run(Action<bool, string, string> check)
    {
        check(Emotions.Names.Length == Enum.GetValues(typeof(Emotion)).Length && Emotions.Name(Emotion.Sad) == "sad" && Emotions.Name(Emotion.Angry) == "angry" && Emotions.Name(Emotion.None) == "none",
              "emotions: every emotion has a name", null);

        // the poses
        var all = (Emotion[])Enum.GetValues(typeof(Emotion));
        float least = 9f;
        string pair = "";
        foreach (Emotion a in all)
            foreach (Emotion b in all)
            {
                float d = 9f;
                if (a != b)
                    foreach (bool inside in new[] { true, false })
                    {
                        MouthPose p = Mouth(a, inside, false), q = Mouth(b, inside, false);
                        // the eyes of a doubtful kerbal are not the same, so the other one counts too
                        LidPose no = new LidPose(0f, 0f, 0f);
                        float uneven = a == Emotion.Doubtful || b == Emotion.Doubtful ? Far(Emotions.Skew, no) / 2f : 0f;
                        d = Math.Min(d, uneven + Far(At(With(a)), At(With(b))) + Math.Abs(p.expression - q.expression) + Math.Abs(Emotions.Pupil(a) - Emotions.Pupil(b)));
                    }
                if (d < least) { least = d; pair = a + " and " + b; }
            }
        check(least > 0.4f, "emotions: every emotion has its own look", pair + " " + least.ToString("0.00"));
        foreach (Emotion e in all)
            if (e != Emotion.Relieved) check(At(With(e)).low <= 0.2f, "emotions: no bags under the eyes when " + Emotions.Name(e), Text(At(With(e))));
        check(At(With(Emotion.Focused)).slant < 0.2f && At(With(Emotion.Angry)).slant > 0.6f, "emotions: focused is not angry", null);
        LidState s = Run(new LidState(3), With(Emotion.Scared), 2f);
        float tiny = s.Pupil;
        Run(s, Calm, 4f);
        check(tiny < 0.55f && s.Pupil == 1f, "emotions: fear makes small pupils and they come back", tiny.ToString("0.00") + " " + s.Pupil.ToString("0.00"));

        // the mouth
        var m = new MouthState();
        MouthPose smile = Mouth(Emotion.Happy, true, false), scream = Mouth(Emotion.Scared, true, false);
        float before = 0f, jump = 0f, was = 0f;
        for (int n = 0; n < 400; n++)
        {
            bool on = n < 200;
            m.Update(on, n < 100 ? smile : scream, 1f, 0.01f);
            float x = m.Pose.expression * m.Weight;
            jump = Math.Max(jump, Math.Abs(x - was));
            was = x;
            if (n == 99) before = x;
            if (n == 199) check(Math.Abs(x - scream.expression) < 0.01f && !m.Moving && Math.Abs(before - smile.expression) < 0.01f, "emotions: the mouth reaches every emotion", x.ToString("0.00"));
        }
        check(jump < 0.15f, "emotions: the mouth never snaps", jump.ToString("0.000"));
        check(m.Weight == 0f && !m.Moving, "emotions: after the line the stock mouth is back", null);
        m.Update(true, smile, float.NaN, 0.1f);
        check(m.Weight == 0f, "emotions: no number is no mouth", null);
        check(Math.Abs(Mouth(Emotion.Scared, true, true).expression - 0.5f * scream.expression) < 0.001f && Mouth(Emotion.Angry, true, true).expression == Mouth(Emotion.Angry, true, false).expression,
              "emotions: a badass is less scared but just as angry", null);

        LidInput small = With(Emotion.Doubtful); small.emotionW = 0.55f;
        s = Run(new LidState(3), small, 1f);
        check(Math.Min(s.Pose(0).up, s.Pose(1).up) > 0.3f, "emotions: a small doubt lowers both eyes too", null);
        s = Run(new LidState(3), With(Emotion.Doubtful), 1f);
        LidPose left = s.Pose(0), right = s.Pose(1);
        check(Math.Abs(left.up - right.up) > 0.08f && Math.Min(left.up, right.up) > 0.15f && Math.Max(left.slant, right.slant) < 0f, "emotions: doubt narrows both eyes and one of them more", Text(left) + ", " + Text(right));
        bool soft = true, both = true, apart = true;
        for (int seed = 0; seed < 60; seed++)
        {
            LidState one = Run(new LidState(seed), With(Emotion.Bored), 1f);
            LidState two = Run(new LidState(seed), With(Emotion.Doubtful), 1f);
            if (Math.Max(one.Pose(0).slant, one.Pose(1).slant) > -0.2f || Math.Max(two.Pose(0).slant, two.Pose(1).slant) > 0f) soft = false;
            float l = two.Pose(0).up, r = two.Pose(1).up;
            if (Math.Min(l, r) < 0.22f || Math.Abs(l - r) < 0.08f) both = false;
            // one eye is clearly further open than both eyes of a bored kerbal, and the two bored eyes are the same
            if (one.Pose(0).up - Math.Min(l, r) < 0.35f || Math.Abs(l - r) < 0.25f || !Same(one.Pose(0), one.Pose(1))) apart = false;
        }
        float lowBored = 0f, lowDoubt = 0f;
        for (int seed = 0; seed < 60; seed++)
            for (int n = 0; n < 6; n++)
            {
                LidInput b = With(Emotion.Bored), d = With(Emotion.Doubtful);
                b.own = FaceStyle.Eyes(Emotion.Bored, n); d.own = FaceStyle.Eyes(Emotion.Doubtful, n);
                b.tired = 1f;
                b.still = d.still = true;
                LidState bs = Run(new LidState(seed), b, 1.5f), ds = Run(new LidState(seed), d, 1.5f);
                lowBored = Math.Max(lowBored, bs.Pose(0).up);
                lowDoubt = Math.Max(lowDoubt, Math.Max(ds.Pose(0).up, ds.Pose(1).up));
            }
        check(lowBored < 0.83f && lowDoubt < 0.61f, "lids: bored and doubtful lids stay off the pupils with every mouth", lowBored.ToString("0.00") + " " + lowDoubt.ToString("0.00"));
        check(soft, "lids: nobody looks stern when bored or doubtful", "");
        check(apart, "lids: doubtful does not look like bored", "");
        check(both, "lids: doubtful lowers both eyes and one of them more", "");
        s = Run(new LidState(3), With(Emotion.Focused), 1f);
        check(Same(s.Pose(0), s.Pose(1)), "emotions: the other looks are the same for both eyes", null);

        // who hears a line
        string copy = "";
        foreach (Emotion e in all)
        {
            int none = 0, along = 0;
            for (int n = 0; n < 1000; n++)
            {
                Emotion r = Emotions.Reaction(e, n / 1000.0, false);
                if (r == Emotion.None) none++;
                else if (r == Emotions.Heard(e)) along++;
                if (Emotions.Heard(e) != Emotion.None && Emotions.Reaction(e, n / 1000.0, true) == Emotions.Heard(e)) copy += e + " ";
            }
            if (along > 500 || none < 300) copy += e + "! ";
        }
        check(copy == "", "emotions: a crew does not copy the one who talks", copy);

        // from the line to the mood after it
        var slowMouth = new MouthState();
        slowMouth.Update(true, smile, 1f, 1f);
        MouthPose frown = Mouth(Emotion.Sad, true, false);
        float half_ = 0f;
        for (int n = 0; n < 300; n++)
        {
            slowMouth.Update(true, frown, 1f, 0.01f, true);
            if (n == 29) half_ = slowMouth.Pose.expression;
        }
        s = Run(new LidState(3), With(Emotion.Excited), 2f);
        LidInput after = With(Emotion.Bored);
        after.lasting = after.slow = true;
        float lid0 = s.Pose(0).up;
        s.Update(after, 0.01f);
        bool blinked = s.Blinking;
        for (int n = 0; n < 20; n++) s.Update(after, 0.01f);
        float lid1 = s.Pose(0).up;
        check(half_ > 0f && Math.Abs(slowMouth.Pose.expression - frown.expression) < 0.02f && !blinked && lid1 - lid0 < 0.35f, "emotions: the face glides from a line to the mood after it",
              half_.ToString("0.00") + ", lids " + lid0.ToString("0.00") + " to " + lid1.ToString("0.00"));

        // the time
        s = new LidState(6);
        Run(s, With(Emotion.Happy), 0.6f);
        check(s.FeelingW == 1f, "emotions: it comes with the voice", s.FeelingW.ToString("0.00"));
        Run(s, With(Emotion.Happy), 10f);
        check(s.FeelingW == 1f, "emotions: it stays as long as the line", null);
        Run(s, Calm, 0.3f);
        float half = s.FeelingW;
        Run(s, Calm, 0.9f);
        check(half > 0f && half < 1f && s.Feeling == Emotion.None, "emotions: it fades after the line", half.ToString("0.00"));
        s = new LidState(6);
        s.Update(With(Emotion.Sad), 0.02f);
        for (float t = 0; t < 1.2f; t += 0.02f) s.Update(Calm, 0.02f);
        check(s.Feeling == Emotion.Sad, "emotions: a very short line shows long enough to see", null);
        bool shut = false;
        s = new LidState(6);
        for (float t = 0; t < 1f; t += 0.02f) { s.Update(With(Emotion.Relieved), 0.02f); shut |= s.Pose(0).up > 0.9f; }
        Run(s, With(Emotion.Relieved), 1.5f);
        check(shut && s.Pose(0).up < 0.6f, "emotions: relief starts with a long blink", Text(s.Pose(0)));
        LidInput i = With(Emotion.Happy);
        i.hears = true;
        s = new LidState(6);
        s.Update(i, 0.05f);
        bool late = s.Feeling == Emotion.None;
        Run(s, i, 1f);
        check(late && s.Feeling == Emotion.Happy, "emotions: a listener reacts a moment later", null);

        // what wins
        foreach (Emotion e in all)
        {
            i = With(e); i.outCold = true;
            bool good = At(i).up == 1f;
            i = With(e); i.scream = Scream.Fall; i.screamW = 1f;
            good &= At(i).up == 0f && At(i).low == 0f;
            i = With(e); i.gStrain = 1f;
            LidInput g = Calm; g.gStrain = 1f;
            good &= Same(At(i), At(g));
            i = With(e); i.somber = true;
            good &= At(i).slant < -0.6f;
            check(good, "emotions: passing out, a scream, high G and mourning win from " + Emotions.Name(e), null);
        }
        i = With(Emotion.Doubtful); i.gStrain = 1f;
        s = Run(new LidState(3), i, 1f);
        check(Same(s.Pose(0), s.Pose(1)), "emotions: high G squints with both eyes", null);
        i = With(Emotion.Happy); i.stress = 0.9f;
        check(At(i).low < 0.05f, "emotions: no happy eyes in fear", Text(At(i)));
        i = With(Emotion.Worried); i.stress = 0.9f;
        check(At(i).slant < -0.6f, "emotions: worry stays in fear", Text(At(i)));
        i = With(Emotion.Worried);
        LidInput tough = i; tough.badass = true;
        check(At(tough).slant > At(i).slant * 0.6f, "emotions: a badass shows half of the worry", Text(At(tough)));
        check(Emotions.Mood(Emotion.Scared, true) >= 0f && Emotions.Mood(Emotion.Worried, true) >= 0f && Emotions.Fearless(Emotion.Angry) == Emotion.Angry && Emotions.Fearless(Emotion.Sad) == Emotion.Sad && Emotions.Mood(Emotion.Happy, true) == Emotions.Mood(Emotion.Happy, false), "emotions: a badass has no fear, but still laughs, mourns and gets angry", null);
        i = With(Emotion.Happy); i.emotionW = 0f;
        check(Same(At(i), At(Calm)), "emotions: strength 0 is off", null);
        i.emotionW = 1.5f; i.emotion = Emotion.Sad;
        LidPose most = At(i);
        check(most.up <= 1f && most.low >= 0f && most.slant >= -1f, "emotions: full strength stays in range", Text(most));
        s = new LidState(1);
        i = With(Emotion.Doubtful); i.emotionW = float.NaN;
        Run(s, i, 1f);
        check(!float.IsNaN(s.Pose(0).up) && !float.IsNaN(s.Pose(1).slant), "emotions: no number is no emotion", null);

        // the automatic choice
        Auto(check, "flight.stranded", "calm", "We live here now!", Emotion.Worried);
        Auto(check, "flight.stranded_alone", "calm", "I live here now.", Emotion.Worried);
        Auto(check, "flight.crew_lost", "tense", "Oh no.", Emotion.Sad);
        Auto(check, "flight.fuel_out_last", "calm", "That was it.", Emotion.Scared);
        Auto(check, "flight.staging", "panic", "Stage!", Emotion.Scared);
        Auto(check, "flight.staging", "tense", "Stage!", Emotion.Focused);
        Auto(check, "flight.stress", "tense", "It shakes.", Emotion.Worried);
        Auto(check, "flight.rocket_poll", "calm", "Go!", Emotion.Focused);
        Auto(check, "flight.tower_clear", "calm", "Ready?", Emotion.Focused);
        foreach (string call in new[] { "land_legs", "land_slope", "land_late_now", "land_fast", "dock_fast", "burn_late", "entry_shield" })
            Auto(check, "flight." + call, "tense", "Now!", Emotion.Focused);
        Auto(check, "flight.land_fuel_out", "tense", "Out of fuel.", Emotion.Worried);
        Auto(check, "flight.land_tipped", "calm", "Why is the door up there?", Emotion.None);
        Auto(check, "flight.stranded_bridge", "calm", "Is it too soon for a joke?", Emotion.None);
        Auto(check, "flight.land_party", "calm", "Did we really do that?", Emotion.Happy);
        Auto(check, "flight.eva_check", "calm", "How is the voice?", Emotion.Focused);
        check(Emotions.Of(new PhraseEntry { Role = "crew", Event = "chatter", Band = "tense", Cause = "ground", English = "Ground is close." }) == Emotion.Focused
              && Emotions.Of(new PhraseEntry { Role = "crew", Event = "chatter", Band = "tense", Cause = "spin", English = "We spin." }) == Emotion.Worried, "emotions: the ground that comes closer is work", null);
        check(Emotions.Of(new PhraseEntry { Role = "mc", Event = "chatter", Band = "tense", Cause = "spin", English = "Turn on SAS." }) == Emotion.Focused
              && Emotions.Of(new PhraseEntry { Role = "mc", Event = "chatter", Band = "panic", Cause = "spin", English = "Hold on!" }) == Emotion.Scared, "emotions: Mission Control stays with the work in tense talk", null);
        check(Emotions.Of(new PhraseEntry { Role = "crew", Event = "chatter", Band = "tense", Cause = "spin", Persona = "badass", English = "Nothing we can't fix." }) == Emotion.Focused
              && Emotions.Of(new PhraseEntry { Role = "crew", Event = "chatter", Band = "tense", Cause = "spin", Persona = "nervous", English = "Is that normal?" }) == Emotion.Worried, "emotions: a badass is not worried in tense talk, a nervous kerbal is", null);
        Auto(check, "chat", "calm", "Did you hear that?", Emotion.Doubtful);
        Auto(check, "chat", "calm", "Snacks!", Emotion.Excited);
        Auto(check, "chat", "calm", "It is quiet.", Emotion.None);
        Auto(check, "flight.touchdown", "calm", "We are down.", Emotion.Relieved);
        Auto(check, "flight.docked", "calm", "Hello there.", Emotion.Happy);
        Auto(check, "flight.soi_enter", "calm", "A new place.", Emotion.Excited);
        Auto(check, "flight.warp", "calm", "Still waiting.", Emotion.Bored);
        Auto(check, "flight.engine_wait", "calm", "Did it break?", Emotion.Doubtful);
        Auto(check, "flight.engine_wait", "calm", "Still waiting.", Emotion.None);
        Auto(check, "flight.scream_mc", "tense", "We hear you. Breathe.", Emotion.Focused);
        Auto(check, "flight.plan_node", "calm", "Burn in ten.", Emotion.Focused);
        Auto(check, null, null, null, Emotion.None);
        check(Emotions.Heard(Emotion.Scared) == Emotion.Worried && Emotions.Heard(Emotion.Excited) == Emotion.Happy && Emotions.Heard(Emotion.Bored) == Emotion.None,
              "emotions: listeners feel something that fits", null);
        check(Emotions.Of(new PhraseEntry { Role = "probe", Event = "crew_lost", English = "Beep!" }) == Emotion.None, "emotions: a probe has no face", null);
        check(Emotions.Of(new PhraseEntry { Role = "crew", Event = "chatter", Cue = "sunrise", English = "There it is." }) == Emotion.Happy,
              "emotions: a line made during the flight uses its real trigger", null);

        // the column
        string header = string.Join("\t", DialogueTable.Columns);
        string[] first = { "id", "a_1", "line", "a_1", "scene", "a", "seq", "1", "speaker", "kerbal_a", "trigger", "flight.chatter", "prefer", "0", "spanish", "Hola.", "english", "Hello.", "emotion", "bored" };
        var second = (string[])first.Clone(); second[1] = "a_1_2"; second[15] = "Adiós."; second[17] = "Bye."; second[19] = "sad";
        var third = (string[])first.Clone(); third[1] = "a_1_3"; third[15] = "Eh."; third[17] = "Eh."; third[19] = "";
        var errors = new List<string>();
        var doc = DialogueTable.Parse(new List<string> { header, Row(first), Row(second), Row(third) }, "emotion.tsv", errors);
        var alts = doc.Lines[0].Alternatives;
        check(errors.Count == 0 && alts.Count == 3 && alts[0].Emotion == "bored" && alts[1].Emotion == "sad" && alts[2].Emotion == "",
              "emotions: every wording can have its own", string.Join(" | ", errors.ToArray()));

        PhraseTable table = PhraseTable.Parse(doc.SceneRows(), errors);
        PhraseEntry e0 = table.Get("a_1");
        e0.Dialogue = doc.Lines[0];
        bool named;
        var filled = SubtitleSlots.Fill(new[] { e0 }, null, null, null, (pool, options) => options[1], null, null, false, false, out named);
        check(filled.Count == 1 && filled[0].Emotion == "sad" && Emotions.Of(filled[0]) == Emotion.Sad && Emotions.Of(SubtitleSlots.ForTower(filled[0])) == Emotion.Sad,
              "emotions: the chosen wording takes its emotion along", null);

        third[19] = "hungry";
        errors.Clear();
        doc = DialogueTable.Parse(new List<string> { header, Row(third) }, "emotion.tsv", errors);
        check(errors.Count == 1 && doc.Lines.Count == 1 && doc.Lines[0].Alternatives[0].Emotion == "", "emotions: a wrong name is reported and the line stays", null);
        string[] beep = { "id", "p_1", "line", "p_1", "scene", "p", "seq", "1", "speaker", "probe", "trigger", "flight.probe_chat", "prefer", "0", "english", "Beep.", "beep", "happy", "emotion", "happy" };
        errors.Clear();
        // one kerbal alone
        check(!LoneWords.Fits("crew", "We're spinning more than I'd like.") && LoneWords.Fits("crew", "This is getting ugly.") && LoneWords.Fits("mc", "Good angle. Hold it.")
              && !LoneWords.Fits("mc", "Good work, you two.") && LoneWords.ForOne("x", "flight.crew_ready_alone", "") && LoneWords.ForOne("x", "", "a crew=1") && !LoneWords.ForOne("x", "", "crew>=2"),
              "lone: no \"we\" from a kerbal without a crew", null);
        var stress = DialogueTable.Parse(new List<string>(System.IO.File.ReadAllLines("GameData/Lonapse/Phrases/Crew/stress.tsv")), "stress.tsv", errors);
        DialogueLine spin = stress.Lines.Find(l => l.Id == "tn_spin_01"), calm = stress.Lines.Find(l => l.Id == "tn_any_01");
        var noNums = new Dictionary<string, double>();
        var noNames = new Dictionary<string, string[]>();
        DialogueTable.Lone = true;
        bool lone = !spin.Fits(noNums, noNames) && calm.Fits(noNums, noNames);
        DialogueTable.Lone = false;
        check(lone && spin.Fits(noNums, noNames), "lone: the tables follow that rule, and a crew still says it", null);
        doc = DialogueTable.Parse(new List<string> { header, Row(beep) }, "emotion.tsv", errors);
        check(errors.Count == 1 && doc.Lines.Count == 1, "emotions: not for a probe row", string.Join(" | ", errors.ToArray()));
        errors.Clear();
        third[19] = "";
        string old = header.Substring(0, header.LastIndexOf('\t')), row = Row(third);
        doc = DialogueTable.Parse(new List<string> { old, row.Substring(0, row.LastIndexOf('\t')) }, "emotion.tsv", errors);
        check(errors.Count == 0 && doc.Lines.Count == 1, "emotions: a table without the column works", null);
    }

    static void Auto(Action<bool, string, string> check, string trigger, string band, string english, Emotion want)
    {
        Emotion got = Emotions.Auto(trigger, band, english);
        check(got == want, "emotions: " + (trigger ?? "nothing") + " " + band + " \"" + english + "\" is " + Emotions.Name(want), Emotions.Name(got));
    }
}
