// How everybody aboard feels over a longer time. The emotion of a line only shows while it plays, this goes on after it.
//
// Things that happen come in by name (Happened). Phrases/moods.tsv says which feelings that gives, how strong and how long, and
// a trait can feel something else. So a new event only needs one call and a row. A line leaves a bit of its emotion behind too
// (Line). Every kerbal keeps one level per emotion. A level holds, then fades, and the strongest one shows. That way a landing
// can give a short cheer that goes over into a long happy face.
//
// Pure rules, FaceDriver shows them. A probe has a mood too, and it chooses a fitting beep with it. Nothing is saved: after a
// load or a revert everybody starts plain.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Lonapse
{
    /// <summary>One row of moods.tsv.</summary>
    public struct MoodRow
    {
        public string ev, trait, until;
        public Emotion emotion;
        public float strength, seconds;
    }

    public sealed class MoodTable
    {
        public static readonly string[] Columns = { "event", "trait", "emotion", "strength", "seconds", "until" };
        /// <summary>Everything the mod reports. A row for another name would never do anything.</summary>
        public static readonly string[] Events = { "launch", "space", "orbit", "arrive", "land", "splash", "dock", "eva", "board", "flag", "experiment",
            "part_lost", "crash", "crew_lost", "power_low", "power_ok", "signal_lost", "signal_back", "contract_done", "contract_failed",
            "calm_again", "woke_up", "quiet" };
        /// <summary>The traits, and which one counts first for somebody with more than one.</summary>
        public static readonly string[] Traits = { "badass", "nervous", "brave", "dim", "veteran" };

        public readonly List<MoodRow> rows = new List<MoodRow>();

        public static MoodTable Parse(IEnumerable<string> lines, List<string> errors)
        {
            var t = new MoodTable();
            int n = 0;
            bool header = false;
            foreach (string raw in lines)
            {
                n++;
                string line = raw.TrimEnd('\r');
                if (line.Trim().Length == 0 || line[0] == '#') continue;
                string[] c = line.Split('\t');
                if (!header)
                {
                    header = true;
                    if (string.Join("\t", c) != string.Join("\t", Columns)) { errors.Add("the header must be " + string.Join(" ", Columns)); return t; }
                    continue;
                }
                Array.Resize(ref c, Columns.Length);
                for (int i = 0; i < c.Length; i++) c[i] = (c[i] ?? "").Trim();
                int e = Array.IndexOf(Emotions.Names, c[2]);
                float strength, seconds;
                string wrong = Array.IndexOf(Events, c[0]) < 0 ? "unknown event " + c[0]
                             : c[1].Length > 0 && Array.IndexOf(Traits, c[1]) < 0 ? "unknown trait " + c[1]
                             : e < 0 ? "unknown emotion " + c[2]
                             : !Read(c[3], out strength) || strength > 1f ? "strength must be 0 to 1"
                             : !Read(c[4], out seconds) ? "seconds must be a number"
                             : c[5].Length > 0 && Array.IndexOf(Events, c[5]) < 0 ? "unknown until " + c[5] : null;
                if (wrong != null) { errors.Add("line " + n + ": " + wrong); continue; }
                Read(c[3], out strength);
                Read(c[4], out seconds);
                t.rows.Add(new MoodRow { ev = c[0], trait = c[1], emotion = (Emotion)e, strength = strength, seconds = seconds, until = c[5] });
            }
            return t;
        }

        static bool Read(string s, out float f)
        {
            return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out f) && f >= 0f && f < 1e6f;
        }

        static bool Has(Persona p, string trait)
        {
            if (p == null) return false;
            switch (trait)
            {
                case "badass": return p.badass;
                case "nervous": return p.nervous;
                case "brave": return p.brave;
                case "dim": return p.dim;
                case "veteran": return p.veteran;
            }
            return false;
        }

        /// <summary>The trait whose rows count for this kerbal at this event, or "" for the rows of everybody.</summary>
        public string TraitFor(string ev, Persona p)
        {
            foreach (string t in Traits)
                if (Has(p, t))
                    for (int i = 0; i < rows.Count; i++)
                        if (rows[i].trait == t && rows[i].ev == ev) return t;
            return "";
        }
    }

    /// <summary>The feelings of one kerbal or probe.</summary>
    public sealed class Mood
    {
        /// <summary>Quiet seconds before somebody gets bored, times their patience. And how long a big moment shows at its fullest.</summary>
        public const float QuietAfter = 270f, BurstTime = 2.5f;
        const float Switch = 0.08f;     // another feeling must be this much stronger to take over, or the face would flicker

        struct Feeling
        {
            public float level, hold, fall, wait;
            public string until, from;
        }

        readonly Feeling[] all = new Feeling[Emotions.Names.Length];
        readonly float patience, late, phase;
        float quiet, burst, clock;
        Emotion shown;

        public Mood(string name)
        {
            patience = 0.75f + 0.9f * (float)StableHash.Unit(name ?? "", 41);
            late = 0.4f * (float)StableHash.Unit(name ?? "", 42);
            phase = (float)StableHash.Unit(name ?? "", 43);
        }

        public Emotion Shown { get { return shown; } }
        public float Level { get { return shown == Emotion.None ? 0f : all[(int)shown].level; } }
        /// <summary>What gave the feeling, for the Debug tab.</summary>
        public string From { get { return all[(int)shown].from ?? ""; } }
        /// <summary>A big moment just happened, so the whole face shows it.</summary>
        public bool Burst { get { return burst > 0f; } }
        /// <summary>Now and then the mouth lets go for a moment. Then the small idle animations of KSP come by, and the face is no mask.</summary>
        public bool Breather { get { return burst <= 0f && (clock / 26f + phase) % 1f > 0.84f; } }

        /// <summary>1 good, -1 bad, 0 neither.</summary>
        static int Tone(Emotion e)
        {
            if (Emotions.Bad(e)) return -1;
            return e == Emotion.Happy || e == Emotion.Excited || e == Emotion.Relieved ? 1 : 0;
        }

        /// <summary>A nervous kerbal worries more and longer, a brave or badass one less.</summary>
        static float Nerves(Emotion e, Persona p)
        {
            if (p == null || (e != Emotion.Worried && e != Emotion.Scared)) return 1f;
            return p.badass ? 0.5f : p.nervous ? 1.25f : p.brave ? 0.75f : 1f;
        }

        public void Happened(string ev, MoodTable table, Persona p)
        {
            if (string.IsNullOrEmpty(ev) || table == null) return;
            for (int i = 0; i < all.Length; i++) if (all[i].until == ev) { all[i].hold = 0f; all[i].until = ""; }
            string trait = table.TraitFor(ev, p);
            // two feelings of one event must not push each other away, so that is done once with the strongest
            float good = 0f, bad = 0f, most = 0f;
            foreach (MoodRow r in table.rows)
            {
                if (r.ev != ev || r.trait != trait) continue;
                int tone = Tone(r.emotion);
                if (tone > 0) good = Math.Max(good, r.strength);
                if (tone < 0) bad = Math.Max(bad, r.strength);
                most = Math.Max(most, r.strength);
            }
            if (ev != "quiet") { quiet = 0f; Push(good, bad, most); }
            foreach (MoodRow r in table.rows)
                if (r.ev == ev && r.trait == trait)
                {
                    float n = Nerves(r.emotion, p);
                    Raise(r.emotion, r.strength * n, r.seconds * (n > 1f ? n : 1f), r.until, ev, late);
                }
            if (most >= 0.8f) burst = BurstTime + late;
        }

        /// <summary>A line leaves something behind with who said it, and less with who heard it.</summary>
        public void Line(Emotion e, bool heard, Persona p)
        {
            float strength = 0.55f, seconds = 45f;
            switch (e)
            {
                case Emotion.None: return;
                case Emotion.Excited: e = Emotion.Happy; strength = 0.65f; break;
                case Emotion.Scared: e = Emotion.Worried; strength = 0.7f; break;
                case Emotion.Relieved: seconds = 30f; break;
                case Emotion.Doubtful: strength = 0.4f; seconds = 10f; break;
                case Emotion.Focused: strength = 0.45f; seconds = 20f; break;
                case Emotion.Angry: strength = 0.65f; break;
                case Emotion.Sad: seconds = 60f; break;
            }
            if (heard) { strength *= 0.7f; seconds *= 0.6f; }
            int tone = Tone(e);
            Push(tone > 0 ? strength * 0.3f : 0f, tone < 0 ? strength * 0.3f : 0f, strength);
            Raise(e, strength * Nerves(e, p), seconds, "", "a line", 0f);
        }

        /// <summary>Good news pushes the bad feelings away and the other way round. Sorrow does not go that easily.</summary>
        void Push(float good, float bad, float any)
        {
            for (int i = 1; i < all.Length; i++)
            {
                var e = (Emotion)i;
                int tone = Tone(e);
                float by = tone < 0 ? good : tone > 0 ? bad : e == Emotion.Bored ? any : 0f;
                all[i].level *= 1f - Math.Min(1f, by) * (e == Emotion.Sad ? 0.3f : 0.9f);
            }
        }

        void Raise(Emotion e, float level, float seconds, string until, string from, float wait)
        {
            if (e == Emotion.None || !(level > 0f)) return;
            level = Math.Min(1f, level);
            Feeling f = all[(int)e];
            // something weaker does not make it end sooner
            if (f.level > level && f.hold > seconds) return;
            f.hold = Math.Max(f.hold, seconds);
            f.fall = Math.Max(8f, seconds * 0.5f);
            if (level >= f.level) { f.level = level; f.from = from; f.wait = wait; }
            if (!string.IsNullOrEmpty(until)) f.until = until;
            all[(int)e] = f;
        }

        /// <summary>
        /// dt in seconds of play. calm is false with stress or a scream, that is not boring. Returns true when it was quiet for so
        /// long that the event "quiet" should come.
        /// </summary>
        public bool Update(float dt, bool calm)
        {
            if (!(dt > 0f)) return false;
            clock += dt;
            burst = Math.Max(0f, burst - dt);
            Emotion best = Emotion.None;
            for (int i = 1; i < all.Length; i++)
            {
                Feeling f = all[i];
                if (f.level <= 0f) continue;
                if (f.wait > 0f) { f.wait -= dt; all[i] = f; if (shown != (Emotion)i) continue; }
                else if (f.hold > 0f) f.hold -= dt;
                else f.level = Math.Max(0f, f.level - dt / f.fall);
                if (f.level <= 0f) f = new Feeling();
                all[i] = f;
                if (f.level > all[(int)best].level) best = (Emotion)i;
            }
            if (all[(int)shown].level <= 0f || all[(int)best].level > all[(int)shown].level + Switch) shown = best;
            quiet = calm ? quiet + dt : 0f;
            if (quiet < QuietAfter * patience) return false;
            quiet = 0f;
            return true;
        }

        /// <summary>The beep mood that fits, or null for no wish.</summary>
        public static string Beep(Emotion e)
        {
            switch (e)
            {
                case Emotion.Happy: case Emotion.Relieved: return "happy";
                case Emotion.Excited: return "proud";
                case Emotion.Doubtful: return "curious";
                case Emotion.Bored: return "bored";
                case Emotion.Worried: case Emotion.Scared: return "scared";
                case Emotion.Sad: case Emotion.Angry: return "offended";
            }
            return null;
        }
    }

    /// <summary>The moods of everybody, by name.</summary>
    public sealed class MoodBook
    {
        public MoodTable table = new MoodTable();
        readonly Dictionary<string, Mood> moods = new Dictionary<string, Mood>();

        public Mood Of(string key)
        {
            Mood m;
            if (!moods.TryGetValue(key, out m)) moods[key] = m = new Mood(key);
            return m;
        }

        public void Happened(string key, string ev, Persona p) { Of(key).Happened(ev, table, p); }

        /// <summary>Call once per frame for everybody who is there.</summary>
        public void Update(string key, float dt, bool calm, Persona p)
        {
            Mood m = Of(key);
            if (m.Update(dt, calm)) m.Happened("quiet", table, p);
        }
    }
}
