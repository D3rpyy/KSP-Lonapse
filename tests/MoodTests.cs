// The longer moods: moods.tsv, how feelings last, push each other away and fade, and what a probe does with them.
using System;
using System.Collections.Generic;
using System.IO;
using Lonapse;

static class MoodTests
{
    static readonly Persona Plain = new Persona(0.5f, 0.3f, false, false, null), Badass = new Persona(0.5f, 0.3f, true, false, null),
                            Nervous = new Persona(0.1f, 0.3f, false, false, null);

    static void Wait(MoodBook b, string who, float seconds, Persona p, bool calm = true)
    {
        for (float t = 0; t < seconds; t += 0.1f) b.Update(who, 0.1f, calm, p);
    }

    public static void Run(string tableFile, Action<bool, string, string> check)
    {
        var errors = new List<string>();
        var table = MoodTable.Parse(File.ReadAllLines(tableFile), errors);
        check(errors.Count == 0 && table.rows.Count > 30, "moods: the table loads", table.rows.Count + " rows " + string.Join(" | ", errors.ToArray()));
        string missing = "";
        foreach (string ev in MoodTable.Events) if (!table.rows.Exists(r => r.ev == ev && r.trait == "")) missing += ev + " ";
        check(missing == "", "moods: every event does something to everybody", missing);

        string head = string.Join("\t", MoodTable.Columns);
        MoodTable.Parse(new[] { head, "lannd\t\thappy\t1\t9\t", "land\tshy\thappy\t1\t9\t", "land\t\thungry\t1\t9\t", "land\t\thappy\t2\t9\t", "land\t\thappy\t1\tlong\t", "land\t\thappy\t1\t9\tlater" }, errors);
        check(errors.Count == 6, "moods: every mistake in a row is reported", string.Join(" | ", errors.ToArray()));
        errors.Clear();
        check(MoodTable.Parse(new[] { "a\tb" }, errors).rows.Count == 0 && errors.Count == 1, "moods: another header is reported", null);

        var b = new MoodBook { table = table };
        Mood m = b.Of("Bob");
        b.Happened("Bob", "land", Plain);
        Wait(b, "Bob", 1f, Plain);
        Emotion first = m.Shown;
        Wait(b, "Bob", 14f, Plain);
        Emotion later = m.Shown;
        Wait(b, "Bob", 165f, Plain);
        check(first == Emotion.Relieved && (later == Emotion.Excited || later == Emotion.Happy) && m.Shown == Emotion.Happy, "moods: a short relief after a landing, then a cheer and minutes of happiness", first + " " + later + " " + m.Shown);
        Wait(b, "Bob", 260f, Plain, false);
        check(m.Shown == Emotion.None && m.Level == 0f, "moods: it fades in the end", m.Shown + " " + m.Level);

        b.Happened("Jeb", "part_lost", Badass);
        b.Happened("Bill", "part_lost", Plain);
        Wait(b, "Jeb", 20f, Badass);
        Wait(b, "Bill", 20f, Plain);
        check(b.Of("Jeb").Shown == Emotion.Angry && b.Of("Bill").Shown == Emotion.Worried, "moods: a lost part makes a badass angry and the others worried", b.Of("Jeb").Shown + " " + b.Of("Bill").Shown);
        b.Happened("Bill", "land", Plain);
        Wait(b, "Bill", 1f, Plain);
        check(b.Of("Bill").Shown == Emotion.Relieved, "moods: good news pushes worries away", b.Of("Bill").Shown.ToString());

        b.Happened("Val", "crew_lost", Plain);
        Wait(b, "Val", 10f, Plain);
        b.Happened("Val", "experiment", Plain);
        Wait(b, "Val", 5f, Plain);
        check(b.Of("Val").Shown == Emotion.Sad, "moods: grief does not go with some good news", b.Of("Val").Shown.ToString());

        b.Happened("Sam", "power_low", Plain);
        Wait(b, "Sam", 300f, Plain, false);
        bool still = b.Of("Sam").Shown == Emotion.Worried;
        b.Happened("Sam", "power_ok", Plain);
        Wait(b, "Sam", 2f, Plain, false);
        check(still && b.Of("Sam").Shown == Emotion.Relieved, "moods: worry about the power stays until it is back", b.Of("Sam").Shown.ToString());

        Wait(b, "Joe", 200f, Plain);
        bool early = b.Of("Joe").Shown == Emotion.None;
        Wait(b, "Joe", 300f, Plain);
        bool bored = b.Of("Joe").Shown == Emotion.Bored;
        b.Happened("Joe", "orbit", Plain);
        Wait(b, "Joe", 1f, Plain);
        check(early && bored && b.Of("Joe").Shown == Emotion.Excited, "moods: a quiet flight bores them until something happens", null);
        // a long coast with a chat every minute
        int dull = 0, glad = 0, said = 0, heard = 0;
        for (int i = 0; i < 40; i++)
        {
            Wait(b, "Tim", 58f, Plain);
            if (i >= 9 && b.Of("Tim").Shown == Emotion.Bored) dull++;
            b.Of("Tim").Line(Emotion.Happy, i % 2 == 0, Plain);
            Wait(b, "Tim", 2f, Plain);
            if (i < 9) continue;
            bool happy = b.Of("Tim").Shown == Emotion.Happy;
            if (i % 2 == 0) { heard++; if (happy) glad++; }
            else if (happy) said++;
        }
        check(dull == 31 && said == 16 && heard == 15 && glad == 0, "moods: on a coast a joke cheers up who tells it for a moment, and then they are bored again",
              dull + " times bored after a minute, " + said + " glad after their own line, " + glad + " after one they heard");
        float sleepy = b.Of("Tim").Tired;
        b.Happened("Tim", "experiment", Plain);
        Wait(b, "Tim", 6f, Plain);
        check(sleepy > 0.2f && b.Of("Tim").Tired == 0f && b.Of("Tim").Shown == Emotion.Happy, "moods: a very long coast makes tired until something happens", sleepy.ToString("0.00"));
        Wait(b, "Nan", 420f, Nervous);
        bool uneasy = b.Of("Nan").Shown == Emotion.Worried;
        Wait(b, "Nan", 1400f, Nervous);
        check(uneasy && b.Of("Nan").Shown == Emotion.Bored, "moods: a nervous kerbal worries on a coast and gets bored in the end", b.Of("Nan").Shown.ToString());
        // 20 times warp at 50 frames per second, right after a load and again after a maneuver was planned. Also with some stress
        // left from before the warp
        foreach (string who in new[] { "Wes", "Wendy", "Walt", "Wilma" })
        {
            Persona p = who == "Walt" ? Nervous : Plain;
            float gap = 0f, longest = 0f;
            b.Happened(who, "start_space", p);
            for (int i = 0; i < 3000; i++)
            {
                if (i == 1500) b.Happened(who, "node_plan", p);
                b.Update(who, 0.4f, who != "Wendy", p, true);
                gap = b.Of(who).Shown == Emotion.None ? gap + 0.02f : 0f;
                longest = Math.Max(longest, gap);
            }
            check(longest < 0.1f && b.Of(who).Shown == Emotion.Bored, "moods: in a time warp " + who + " always has a feeling", longest.ToString("0.00") + " s none, " + b.Of(who).Shown);
        }
        Wait(b, "Pat", 600f, Plain, false);
        check(b.Of("Pat").Shown == Emotion.None, "moods: stress is not boring", null);

        // a landing on the legs and one on the side
        string land = "", side = "";
        foreach (string who in new[] { "Ada", "Ben", "Cas", "Dot", "Eli", "Fay" })
        {
            Mood x = b.Of(who);
            x.Line(Emotion.Worried, false, Plain);
            for (int n = 0; n < 20; n++) { b.Happened(who, "descent", Plain); Wait(b, who, 3f, Plain, false); if (x.Shown != Emotion.Focused) land += who + " " + x.Shown + " "; }
            b.Happened(who, "tipped", Plain);
            Wait(b, who, 12f, Plain);
            b.Happened(who, "contract_done", Plain);
            Wait(b, who, 8f, Plain);
            if (x.Shown != Emotion.Worried && x.Shown != Emotion.Focused) side += who + " " + x.Shown + " ";
            Wait(b, who, 65f, Plain);
            if (x.Shown != Emotion.Excited && x.Shown != Emotion.Happy) side += who + " later " + x.Shown + " ";
        }
        check(land == "", "moods: everybody is focused until the ground", land);
        check(side == "", "moods: a ship that fell over worries them for a while and then they cheer, also with a contract that is done", side);
        var f = new WorkWatch();
        var falls = new List<string>();
        for (float t = 0; t < 60f; t += 0.5f) f.Fall(0.5f, false, 60000, -300, falls);
        int high = falls.Count;
        for (float t = 0; t < 60f; t += 0.5f) f.Fall(0.5f, false, 1500 - 20 * t, -20, falls);
        for (float t = 0; t < 9f; t += 0.5f) f.Fall(0.5f, false, 30, 0, falls);
        int low = falls.Count;
        for (float t = 0; t < 9f; t += 0.5f) f.Fall(0.5f, true, 0, 0, falls);
        check(high == 0 && low >= 22 && low <= 25 && falls.Count == low, "moods: a descent counts from two minutes above the ground, also while it hovers", high + " " + low + " " + falls.Count);
        // stress takes the smile away, and then the mouth must show something else
        var pilot = new FaceStyle("Lee");
        string flat = "";
        for (float sk = 0f; sk <= 0.9f; sk += 0.01f)
            foreach (Emotion e in new[] { Emotion.Happy, Emotion.Excited, Emotion.Relieved })
            {
                Emotion on = FaceMath.Strained(false, sk, 0.2f, 0.62f) ? Emotion.Worried : e;
                float cap = FaceMath.StressCap(sk, 0.2f, 0.62f);
                for (int n = 0; n < FaceStyle.Count(on); n++)
                    if (cap <= 0f && Math.Min(cap, pilot.Mouth(on, MouthKind.Quiet, n, true, true).expression) > -0.14f) flat += sk.ToString("0.00") + " " + e + " ";
            }
        check(flat == "", "moods: a badass under stress has no blank mouth", flat);
        check(FaceMath.Strained(true, 0.25f, 0.2f, 0.62f) && !FaceMath.Strained(false, 0.25f, 0.2f, 0.62f) && !FaceMath.Strained(true, 0.19f, 0.2f, 0.62f),
              "moods: the worried face of stress stays until they are calm", null);
        // a plane that dips and flies low, and then its real landing
        falls.Clear();
        f.Reset();
        for (float t = 0; t < 120f; t += 0.5f) f.Fall(0.5f, false, 700 + 60 * Math.Cos(t / 9), -7 * Math.Sin(t / 9), falls, true);
        for (float t = 0; t < 60f; t += 0.5f) f.Fall(0.5f, false, 150, Math.Sin(t), falls, true);
        int dips = falls.Count;
        for (float t = 0; t < 45f; t += 0.5f) f.Fall(0.5f, false, 225 - 5 * t, -5, falls, true);
        check(dips == 0 && falls.Count >= 9, "moods: a plane that dips or flies low does not land yet, and its landing counts", dips + " " + falls.Count);
        falls.Clear();
        f.Entry(0.5f, false, false, false, falls);
        for (float t = 0; t < 9f; t += 0.5f) f.Entry(0.5f, true, false, false, falls);
        for (float t = 0; t < 9f; t += 0.5f) f.Entry(0.5f, false, true, false, falls);
        check(string.Join(" ", falls.ToArray()) == "entry entry entry chute", "moods: the heat goes on for a while and a parachute opens once", string.Join(" ", falls.ToArray()));

        // a sad mouth does not let go, there is a stock grin under it
        b.Happened("Gus", "crew_lost", Plain);
        bool grin = false;
        for (int n = 0; n < 1500; n++) { b.Update("Gus", 0.1f, true, Plain); grin |= b.Of("Gus").Breather; }
        check(!grin && b.Of("Gus").Shown == Emotion.Sad, "moods: a sad face has no breathers", null);

        // after a load nobody starts with an empty face
        string empty = "";
        foreach (string ev in new[] { "start_pad", "start_ground", "start_air", "start_space" })
            foreach (Persona p in new[] { Plain, Badass, Nervous })
            {
                string who = ev + p.badass + p.nervous;
                b.Happened(who, ev, p);
                Wait(b, who, 2f, p);
                if (b.Of(who).Shown == Emotion.None || b.Of(who).Burst) empty += who + " ";
            }
        check(empty == "", "moods: everybody has a quiet feeling after a load", empty);

        // no way back, and then help comes
        string lost = "";
        foreach (string who in new[] { "Hal", "Ida", "Jon", "Kay" })
        {
            b.Happened(who, "land", Plain);
            Wait(b, who, 20f, Plain);
            b.Happened(who, "stranded", Plain);
            Wait(b, who, 60f, Plain);
            if (Emotions.Good(b.Of(who).Shown)) lost += who + " " + b.Of(who).Shown + " ";
            b.Happened(who, "rescued", Plain);
            Wait(b, who, 3f, Plain);
            if (!Emotions.Good(b.Of(who).Shown)) lost += who + " rescued " + b.Of(who).Shown + " ";
        }
        check(lost == "", "moods: a stranded crew does not keep the cheer of the landing, and help makes them glad", lost);

        // the whole wait, also for the ones who take it in their own way
        string cheered = "";
        for (int n = 0; n < 60; n++)
        {
            string who = "Waits" + n;
            Persona p = n % 3 == 0 ? Badass : n % 3 == 1 ? Nervous : Plain;
            b.Happened(who, "stranded", p);
            bool good = false;
            for (int sec = 0; sec < 900; sec++) { b.Update(who, 1f, true, p); good |= Emotions.Good(b.Of(who).Shown) || b.Of(who).Breather; }
            if (good) cheered += who + " ";
        }
        check(cheered == "", "moods: nobody gets happy or lets the stock grin through while they are stranded", cheered);
        check(FaceMath.NoGrin(1f, 1f) == 0f && FaceMath.NoGrin(1f, 0f) == 1f && FaceMath.NoGrin(-0.6f, 1f) == -0.6f, "face: a feeling that is not glad takes the stock grin away and leaves the fear", null);

        // somebody stays asleep after the freezer failed
        b.Happened("Lou", "comatose", Plain);
        Wait(b, "Lou", 240f, Plain);
        Emotion asleep = b.Of("Lou").Shown;
        b.Happened("Lou", "revived", Plain);
        Wait(b, "Lou", 3f, Plain);
        check((asleep == Emotion.Worried || asleep == Emotion.Focused) && b.Of("Lou").Shown == Emotion.Relieved, "moods: they worry about a comatose friend until they wake up", asleep + " " + b.Of("Lou").Shown);

        // work on the ship
        var w = new WorkWatch();
        var got = new List<string>();
        Action<float, bool, int, double> look = (sec, thrust, count, next) => { for (float t = 0; t < sec; t += 0.5f) w.Update(0.5f, thrust, count, next, got); };
        look(1f, true, 1, 30);
        check(got.Count == 0, "moods: a ship that is already busy is no news", string.Join(" ", got.ToArray()));
        look(2f, false, 1, -1); look(1f, true, 1, -1);
        check(got.Count == 0, "moods: tapping the throttle is no news", string.Join(" ", got.ToArray()));
        look(30f, false, 1, -1); look(5f, true, 1, -1); look(1f, false, 2, 500); look(1f, false, 2, 400); look(5f, false, 2, 50); look(1f, false, 1, 900);
        check(string.Join(" ", got.ToArray()) == "engine_start node_plan node_close node_gone", "moods: an engine start, a new maneuver, one that comes close and its end count once", string.Join(" ", got.ToArray()));
        got.Clear(); w.Reset();
        look(1f, false, 1, 90); look(5f, false, 1, 20); look(20f, true, 1, -1); string burning = string.Join(" ", got.ToArray());
        look(1f, false, 0, -1);
        check(burning == "node_close engine_start" && got.Count == 3 && got[2] == "node_gone", "moods: a maneuver is over after the burn and not during it", string.Join(" ", got.ToArray()));
        got.Clear(); w.Reset();
        look(1f, false, 1, 90); look(5f, false, 1, 20); look(2f, false, 1, -1); int soonAfter = got.Count; look(5f, false, 1, -1);
        check(soonAfter == 1 && string.Join(" ", got.ToArray()) == "node_close node_gone", "moods: a maneuver point that passes without a burn is over after a moment", string.Join(" ", got.ToArray()));
        foreach (Persona p in new[] { Nervous, Plain, Badass })
        {
            string who = "Node" + p.nervous + p.badass;
            b.Happened(who, "node_close", p); Wait(b, who, 40f, p); b.Happened(who, "engine_start", p); Wait(b, who, 15f, p);
            b.Happened(who, "node_gone", p); Wait(b, who, 3f, p);
            check(!Emotions.Bad(b.Of(who).Shown), "moods: nobody worries about a maneuver that is gone", who + " " + b.Of(who).Shown);
        }
        foreach (string ev in new[] { "engine_start", "staging", "node_plan", "node_close" })
        {
            Wait(b, ev, 1500f, Plain);
            bool slept = b.Of(ev).Tired > 0.5f;
            b.Happened(ev, ev, Plain);
            Wait(b, ev, 3f, Plain);
            check(slept && b.Of(ev).Tired == 0f && b.Of(ev).Shown != Emotion.Bored, "moods: " + ev + " wakes them up", b.Of(ev).Shown.ToString());
        }

        // lines
        string smiles = "";
        foreach (Emotion line in (Emotion[])Enum.GetValues(typeof(Emotion)))
            foreach (Emotion mood in (Emotion[])Enum.GetValues(typeof(Emotion)))
            {
                Emotion want = Emotions.Bad(mood) && !Emotions.Bad(line) ? mood : line;
                if (Emotions.Under(line, mood, false) != want) smiles += line + " on " + mood + " ";
            }
        check(smiles == "" && Emotions.Under(Emotion.Relieved, Emotion.Worried, true) == Emotion.Relieved, "moods: a line without a worry does not change a worried face", smiles);
        // a relieved line only shows when the face stays relieved after it
        string relief = "";
        foreach (string ev in new[] { "part_lost", "crash", "power_low", "stranded", "crew_lost", "tipped", "" })
            foreach (bool hears in new[] { false, true })
            {
                string who = "relief " + ev + hears;
                if (ev == "") b.Of(who).Line(Emotion.Worried, true, Plain); else b.Happened(who, ev, Plain);
                Wait(b, who, 15f, Plain, false);
                if (!Emotions.Bad(b.Of(who).Shown)) continue;     // some take it as focused, and that is no worry
                bool ends = b.Of(who).Relief(hears);
                b.Of(who).Line(Emotion.Relieved, hears, Plain, !ends);
                Wait(b, who, 8f, Plain, false);
                if (ends != (b.Of(who).Shown == Emotion.Relieved)) relief += who + " " + ends + " " + b.Of(who).Shown + " ";
            }
        check(relief == "", "moods: relief shows when it lasts", relief);
        // a sad or worried line in a good mood
        string soon = "", back = "";
        foreach (Emotion line in new[] { Emotion.Sad, Emotion.Worried, Emotion.Scared, Emotion.Angry })
            foreach (Persona p in new[] { Plain, Badass, Nervous })
                foreach (string ev in new[] { "land", "orbit", "start_space" })
                {
                    string who = "grin " + line + ev + (p == Badass ? " badass" : p == Nervous ? " nervous" : "");
                    b.Happened(who, ev, p);
                    Wait(b, who, 20f, p, false);
                    Emotion shows = p == Badass ? Emotions.Fearless(line) : line;
                    b.Of(who).Line(shows, false, p, false, true);
                    for (int i = 0; i < 100; i++) { b.Update(who, 0.1f, false, p); if (Emotions.Good(b.Of(who).Shown)) { soon += who + " "; break; } }
                    if (!b.Of(who).Paused) soon += who + " short ";
                    Wait(b, who, 25f, p, false);
                    if (ev == "land" && !Emotions.Good(b.Of(who).Shown)) back += who + " " + b.Of(who).Shown + " ";
                }
        check(soon == "", "moods: no grin right after a sad or worried line", soon);
        check(back == "", "moods: the joy of a landing comes back after it", back);
        foreach (bool joke in new[] { false, true })
        {
            string who = "sad then " + joke;
            b.Happened(who, "land", Plain);
            Wait(b, who, 20f, Plain, false);
            b.Of(who).Line(Emotion.Sad, false, Plain);
            Wait(b, who, 5f, Plain, false);
            bool sad = b.Of(who).Shown == Emotion.Sad;
            if (joke) b.Of(who).Line(Emotion.Happy, false, Plain, true); else b.Happened(who, "dock", Plain);
            Wait(b, who, 2f, Plain, false);
            check(sad && Emotions.Good(b.Of(who).Shown), "moods: " + (joke ? "a joke" : "a docking") + " ends the pause of a sad line", b.Of(who).Shown.ToString());
        }
        {
            b.Happened("Val", "crew_lost", Plain);
            b.Of("Val").Line(Emotion.Sad, false, Plain);
            Wait(b, "Val", 60f, Plain, false);
            check(b.Of("Val").Shown == Emotion.Sad, "moods: real sorrow is not over after a line", b.Of("Val").Shown.ToString());
        }
        {
            var bob = new Mood("Bob"); bob.Line(Emotion.Scared, false, Plain); bob.Update(0.1f, false, false);
            bool worried = bob.Shown == Emotion.Worried, never = true; float before = bob.Level;
            for (int i = 0; i < 3; i++) { bob.Line(Emotion.Happy, false, Plain, true); bob.Update(0.1f, false, false); never &= bob.Shown != Emotion.Happy; }
            check(worried && never && bob.Level < before * 0.6f, "moods: glad lines take a worry away bit by bit", before + " " + bob.Level + " " + bob.Shown);
        }
        b.Of("Kim").Line(Emotion.Excited, false, Plain);
        Wait(b, "Kim", 30f, Plain);
        check(b.Of("Kim").Shown == Emotion.Happy && b.Of("Kim").Level > 0.5f, "moods: a happy line leaves a happy face", b.Of("Kim").Shown.ToString());
        b.Happened("Lee", "land", Plain);
        Wait(b, "Lee", 40f, Plain);
        for (int i = 0; i < 3; i++) b.Of("Lee").Line(Emotion.Doubtful, false, Plain);
        Wait(b, "Lee", 1f, Plain);
        check(b.Of("Lee").Shown == Emotion.Happy, "moods: small talk does not end a big moment", b.Of("Lee").Shown.ToString());
        b.Of("Ann").Line(Emotion.Worried, false, Nervous);
        b.Of("Dan").Line(Emotion.Worried, false, Badass);
        Wait(b, "Ann", 1f, Nervous);
        Wait(b, "Dan", 1f, Badass);
        check(b.Of("Ann").Level > b.Of("Dan").Level * 1.5f, "moods: a nervous kerbal worries more than a badass", b.Of("Ann").Level + " " + b.Of("Dan").Level);

        // the face must not flicker, and a big moment is short
        b.Happened("Max", "launch", Plain);
        int changes = 0, burst = 0, rest = 0;
        Emotion was = Emotion.None;
        for (int i = 0; i < 3000; i++)
        {
            b.Update("Max", 0.1f, true, Plain);
            if (b.Of("Max").Shown != was) { was = b.Of("Max").Shown; changes++; }
            if (b.Of("Max").Burst) burst++;
            if (b.Of("Max").Breather) rest++;
        }
        check(changes <= 4 && burst > 20 && burst < 35, "moods: no flicker and a short burst", changes + " changes, burst " + burst / 10f + " s");
        check(rest > 100 && rest < 700, "moods: a glad mouth takes a breather now and then", rest / 10f + " of 300 s");
        b.Update("Max", float.NaN, true, Plain);
        check(!float.IsNaN(b.Of("Max").Level), "moods: no number is no time", null);

        // probes
        string wrong = "";
        foreach (Emotion e in (Emotion[])Enum.GetValues(typeof(Emotion)))
            if (Mood.Beep(e) != null && Array.IndexOf(ProbeCores.Moods, Mood.Beep(e)) < 0) wrong += e + " ";
        b.Happened("probe:1", "crash", null);
        Wait(b, "probe:1", 1f, null);
        check(wrong == "" && Mood.Beep(b.Of("probe:1").Shown) == "scared", "moods: a probe beeps like it feels", wrong);

        // room to talk, and no two kerbals with one mouth
        string same = "", shut = "";
        foreach (string who in new[] { "Jebediah Kerman", "Bill Kerman", "Valentina Kerman" })
            foreach (bool inside in new[] { true, false })
                foreach (Emotion e in (Emotion[])Enum.GetValues(typeof(Emotion)))
                {
                    var style = new FaceStyle(who);
                    int n = FaceStyle.Count(e);
                    if (e != Emotion.None && n < 4) same += e + " ";
                    for (int i = 0; i < n; i++)
                    {
                        MouthPose p = style.Mouth(e, MouthKind.Talk, i, inside, false), q = style.Mouth(e, MouthKind.Quiet, i, inside, false);
                        if (Math.Abs(p.expression) > 0.56f) wrong += e + " ";
                        if (e == Emotion.Excited && q.variance < 0.3f && q.expression < 0.6f) shut += i + " ";
                        for (int j = 0; j < i; j++)
                        {
                            MouthPose o = style.Mouth(e, MouthKind.Quiet, j, inside, false);
                            if (Math.Abs(o.expression - q.expression) + Math.Abs(o.variance - q.variance) + Math.Abs(o.second - q.second) < 0.04f) same += e + " ";
                        }
                    }
                }
        string stern = "";
        int grins = 0, straights = 0;
        foreach (bool inside in new[] { true, false })
            foreach (MouthKind kind in new[] { MouthKind.Quiet, MouthKind.Talk })
                for (int i = 0; i < FaceStyle.Count(Emotion.Focused); i++)
                {
                    float x = new FaceStyle("Bill Kerman").Mouth(Emotion.Focused, kind, i, inside, false).expression;
                    if (x < -0.01f || x > (kind == MouthKind.Talk ? 0.4f : 0.46f)) stern += x + " ";
                    if (x > 0.15f) grins++;
                    else straights++;
                }
        check(stern == "" && grins == 12 && straights == 12, "faces: somebody focused has a straight mouth or a slight grin", stern);
        check(same == "", "faces: every emotion has at least four different mouths", same);
        // Inside, the smiles at 0.26 to 0.57 turn into crooked smirks from variance 0.5 to 1. A mouth on the way from a frown at -0.3
        // to there gets a part of that
        string crooked = "";
        foreach (string who in new[] { "Jebediah Kerman", "Bill Kerman", "Valentina Kerman", "Luhat Kerman", "Kerry Kerman" })
            foreach (bool badass in new[] { true, false })
                foreach (MouthKind kind in (MouthKind[])Enum.GetValues(typeof(MouthKind)))
                    foreach (Emotion e in (Emotion[])Enum.GetValues(typeof(Emotion)))
                        for (int i = 0; i < FaceStyle.Count(e); i++)
                        {
                            MouthPose p = new FaceStyle(who).Mouth(e, kind, i, true, badass);
                            // a weaker emotion lies between this mouth and a straight one
                            for (float part = 0.25f; part <= 1f; part += 0.25f)
                            {
                                float x = p.expression * part, smile = x < 0.26f ? (x + 0.3f) / 0.56f : (1f - x) / 0.43f;
                                float tilt = Math.Max(0f, Math.Min(1f, smile)) * Math.Max(0f, p.variance - 0.5f) * 2f * Math.Min(1f, Math.Abs(p.second - 0.5f) / 0.3f);
                                string tag = kind + " " + e + " " + i + ", ";
                                if (tilt > 0.03f && (Emotions.Bad(e) || kind == MouthKind.Talk) && !crooked.Contains(tag)) crooked += tag;
                            }
                        }
        check(crooked == "", "faces: nobody talks or worries with a crooked mouth", crooked);
        string sideways = "";
        foreach (Emotion e in (Emotion[])Enum.GetValues(typeof(Emotion)))
        {
            int n = 0;
            for (int i = 0; e != Emotion.Doubtful && i < FaceStyle.Count(e); i++)
            {
                MouthPose p = new FaceStyle("Bill Kerman").Mouth(e, MouthKind.Quiet, i, true, false);
                if (p.variance > 0.5f && Math.Abs(p.second - 0.5f) > 0.05f) n++;
            }
            if (n > (e == Emotion.Happy ? 1 : 0)) sideways += e + " " + n + " ";
        }
        check(sideways == "", "faces: a crooked smile is rare, only doubt has more of them", sideways);
        // variance 0 with a high second number is a flat row of teeth, inside and outside
        string teeth = "";
        foreach (bool inside in new[] { true, false })
            foreach (MouthKind kind in new[] { MouthKind.Quiet, MouthKind.Talk })
                foreach (Emotion e in new[] { Emotion.Happy, Emotion.Excited, Emotion.Relieved, Emotion.Focused, Emotion.Doubtful })
                    for (int i = 0; i < FaceStyle.Count(e); i++)
                    {
                        MouthPose p = new FaceStyle("Bill Kerman").Mouth(e, kind, i, inside, false);
                        if (p.expression > 0.1f && p.variance < 0.1f && p.second > 0.3f) teeth += kind + " " + e + " " + i + ", ";
                    }
        check(teeth == "", "faces: no smile is only a row of teeth", teeth);
        var weak = new MouthState();
        for (int i = 0; i < 50; i++) weak.Update(true, new MouthPose(0.45f, 0f, 0f), 0.4f, 0.02f);
        check(weak.Weight < 0.41f && weak.Shape == 1f, "faces: a weak feeling is a small version of its own mouth", weak.Shape.ToString("0.00"));
        check(shut == "", "faces: somebody excited has an open mouth when they do not talk", shut);
        int taken = 0;
        for (int i = 0; i < 4; i++) taken |= 1 << FaceStyle.Pick(2, taken, 4);
        check(taken == 15 && FaceStyle.Pick(2, taken, 4) == 2, "faces: a crew of four gets four mouths, and then it starts again", null);
        var crew = new HashSet<Emotion>();
        int late = 0;
        for (int i = 0; i < 40; i++)
        {
            b.Happened("crew" + i, "orbit", Plain);
            b.Update("crew" + i, 0.1f, true, Plain);
            b.Update("crew" + i, 0.1f, true, Plain);
            if (b.Of("crew" + i).Shown == Emotion.None) late++;
            Wait(b, "crew" + i, 2f, Plain);
            crew.Add(b.Of("crew" + i).Shown);
        }
        string cheery = "";
        foreach (string ev in new[] { "stranded", "start_stuck" })
            for (int i = 0; i < 20; i++)
            {
                string who = ev + i;
                b.Happened(who, ev, Plain);
                Wait(b, who, 5f, Plain);
                b.Happened(who, "eva", Plain);
                Wait(b, who, 5f, Plain);
                if (Emotions.Good(b.Of(who).Shown)) cheery += who + " " + b.Of(who).Shown + ", ";
                b.Happened(who, "rescued", Plain);
                b.Happened(who, "eva", Plain);
                Wait(b, who, 5f, Plain);
                if (!Emotions.Good(b.Of(who).Shown)) cheery += who + " after the rescue " + b.Of(who).Shown + ", ";
            }
        check(cheery == "", "moods: nobody without a way home is glad to go outside, and after the rescue they are", cheery);
        check(crew.Count > 1 && late > 10 && late < 39, "faces: a crew does not react like one kerbal", crew.Count + " emotions, " + late + " of 40 later");
        check(wrong == "", "moods: no wide mouth while they talk", wrong);
    }
}
