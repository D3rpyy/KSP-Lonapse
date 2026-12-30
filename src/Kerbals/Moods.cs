// How everybody aboard feels over a longer time. The emotion of a line only shows while it plays, this goes on after it.
//
// Things that happen come in by name (Happened). Phrases/moods.tsv says which feelings that gives, how strong and how long, and
// a trait can feel something else. So a new event only needs one call and a row. A line leaves a bit of its emotion behind too
// (Line). Every kerbal keeps one level per emotion. A level holds, then fades, and the strongest one shows. That way a landing
// can give a short cheer that goes over into a long happy face.
//
// A coast is different (quiet, long_quiet). That feeling lies under the others: it comes up slowly and stays until something
// really happens. Talk does not reset it, because a crew talks all the time. A line only breaks it for a moment.
//
// Pure rules, FaceDriver shows them. A probe has a mood too, and it chooses a fitting beep with it. Nothing is saved: after a
// load or a revert everybody starts with a feeling that fits the place of the ship (the start_ events).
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
            "engine_start", "staging", "node_plan", "node_close", "node_gone", "descent", "tipped", "entry", "chute", "stranded", "rescued", "comatose", "revived",
            "start_pad", "start_ground", "start_air", "start_space", "start_stuck", "roof",
            "part_lost", "crash", "crew_lost", "power_low", "power_ok", "signal_lost", "signal_back", "contract_done", "contract_failed",
            "jump", "rolled", "upright", "wheel", "wheel_fixed",
            "calm_again", "woke_up", "quiet", "long_quiet" };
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
        /// <summary>Quiet seconds before somebody gets bored and before they get tired, times their patience.</summary>
        public const float QuietAfter = 270f, LongQuietAfter = 900f;
        /// <summary>How long a big moment shows at its fullest.</summary>
        public const float BurstTime = 2.5f;
        /// <summary>How often somebody takes an event in their own way.</summary>
        public const float OwnShare = 0.25f;
        const float AlmostGone = 0.3f;
        const float EndedFade = 8f;     // s, a feeling whose reason is gone does not linger
        // after a sad or worried line the good feelings wait. This is how much of them counts and how long they take to come back
        const float PausedShare = 0.35f, PauseBack = 6f, BigNews = 0.6f;
        const string ALine = "a line";
        const float LineStrength = 0.55f, HeardStrength = 0.7f, ReliefPush = 0.8f;
        const float Switch = 0.08f;     // another feeling must be this much stronger to take over, or the face would flicker

        struct Feeling
        {
            public float level, hold, fall, wait;
            public string until, from;
        }

        readonly Feeling[] all = new Feeling[Emotions.Names.Length];
        readonly float patience, late, phase, lasting;
        readonly string name;
        int news;                       // events so far, so somebody does not always take the same event in the same way
        float quiet, burst, clock, pause;
        bool stuck;                     // no way home
        // the feeling of a coast: what it is, how strong it is now, how strong it gets and how fast it comes up
        Emotion coast;
        float coastLevel, coastTo, coastRise = 60f, tired;
        int stage;                      // 0 nothing yet, 1 quiet, 2 long quiet
        Emotion shown;

        public Mood(string name)
        {
            this.name = name ?? "";
            lasting = 0.75f + 0.5f * (float)StableHash.Unit(this.name, 44);
            patience = 0.75f + 0.9f * (float)StableHash.Unit(name ?? "", 41);
            late = 0.9f * (float)StableHash.Unit(name ?? "", 42);
            phase = (float)StableHash.Unit(name ?? "", 43);
        }

        public Emotion Shown { get { return shown; } }
        public float Level { get { return LevelOf((int)shown); } }
        /// <summary>0..1, how tired a very long coast made them. A line wakes them up a bit.</summary>
        public float Tired { get { return coastTo > 0f ? tired * coastLevel / coastTo : 0f; } }

        /// <summary>They just said something sad or worried, so the good mood waits. Else they grin again three seconds later.</summary>
        public bool Paused { get { return pause > PauseBack; } }

        float LevelOf(int i)
        {
            if (i == 0) return 0f;
            float level = i == (int)coast ? Math.Max(all[i].level, coastLevel) : all[i].level;
            return pause > 0f && Emotions.Good((Emotion)i) ? level * (1f - (1f - PausedShare) * Math.Min(1f, pause / PauseBack)) : level;
        }
        /// <summary>What gave the feeling, for the Debug tab.</summary>
        public string From { get { return shown == coast && coastLevel > all[(int)shown].level ? "the quiet" : all[(int)shown].from ?? ""; } }
        /// <summary>A big moment just happened, so the whole face shows it.</summary>
        public bool Burst { get { return burst > 0f; } }
        /// <summary>Now and then the mouth lets go for a moment. Then the small idle animations of KSP come by, and the face is no mask.
        /// Only with a good feeling, because most of the stock faces grin.</summary>
        public bool Breather { get { return burst <= 0f && Emotions.Good(shown) && (clock / 26f + phase) % 1f > 0.84f; } }

        /// <summary>Goes up at every breather. Then the face takes another mouth for the same feeling.</summary>
        public int Turn { get { return (int)(clock / 26f + phase + 0.16f); } }

        /// <summary>
        /// Some take the same event a bit differently, so a crew does not change its face like one kerbal. It stays close to the
        /// feeling of the table. Rows with a trait are already somebody's own.
        /// </summary>
        static Emotion OwnTake(Emotion e)
        {
            switch (e)
            {
                case Emotion.Excited: return Emotion.Happy;
                case Emotion.Happy: return Emotion.Relieved;
                case Emotion.Focused: return Emotion.Happy;
                case Emotion.Worried: return Emotion.Focused;
                case Emotion.Scared: return Emotion.Worried;
            }
            return e;
        }

        /// <summary>1 good, -1 bad, 0 neither.</summary>
        static int Tone(Emotion e)
        {
            if (Emotions.Bad(e)) return -1;
            return Emotions.Good(e) ? 1 : 0;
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
            for (int i = 0; i < all.Length; i++) if (all[i].until == ev) { all[i].hold = 0f; all[i].fall = Math.Min(all[i].fall, EndedFade); all[i].until = ""; }
            if (ev == "stranded" || ev == "start_stuck") stuck = true;
            else if (ev == "rescued" || ev == "launch") stuck = false;
            // a walk is no fun when there is no way home
            if (stuck && ev == "eva") return;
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
            if (IsQuiet(ev))
            {
                stage = ev == "quiet" ? 1 : 2;
                quiet = Math.Max(quiet, After(stage));
                foreach (MoodRow r in table.rows)
                    if (r.ev == ev && r.trait == trait)
                    {
                        if (r.emotion != coast) { coast = r.emotion; coastLevel = 0f; }
                        coastTo = r.strength;
                        coastRise = Math.Max(5f, r.seconds);
                    }
                return;
            }
            Awake();
            Push(good, bad, most);
            // a landing or a docking is worth a smile at once. The heat of an entry comes every few seconds, so that is no news
            if (good > BigNews && ev != "entry") EndPause();
            // a landing takes all of their attention. These two come again and again, and each time must be the same feeling
            bool own = trait == "" && ev != "descent" && ev != "entry" && p != null && StableHash.Unit(name + ev, 45 + news++ % 16) < OwnShare;
            // relief that goes over into happiness must not become only relief
            bool relief = table.rows.Exists(r => r.ev == ev && r.trait == trait && r.emotion == Emotion.Relieved);
            foreach (MoodRow r in table.rows)
                if (r.ev == ev && r.trait == trait)
                {
                    // and who keeps calm in trouble is not happy about it
                    bool keeps = relief && r.emotion == Emotion.Happy || bad > 0f && r.emotion == Emotion.Focused;
                    Emotion e = own && !keeps ? OwnTake(r.emotion) : r.emotion;
                    float n = Nerves(e, p);
                    Raise(e, r.strength * n, r.seconds * lasting * (n > 1f ? n : 1f), r.until, ev, late);
                }
            if (most >= 0.8f) burst = BurstTime + late;
        }

        static bool IsQuiet(string ev) { return ev == "quiet" || ev == "long_quiet"; }

        float After(int n) { return (n == 1 ? QuietAfter : LongQuietAfter) * patience; }

        /// <summary>The coast is over.</summary>
        void Awake() { quiet = 0f; stage = 0; coastTo = 0f; }

        /// <summary>A line leaves something behind with who said it, and less with who heard it. tempered is for a glad line that the
        /// mood did not let through (Emotions.Under). It takes some of the bad feeling away, and after a few of those they smile again.
        /// grave is for a bad line that a badass says with a cool face. It holds the smile back too.</summary>
        public void Line(Emotion e, bool heard, Persona p, bool tempered = false, bool grave = false)
        {
            if (grave || Emotions.Bad(e)) pause = Math.Max(pause, PauseBack + (e == Emotion.Sad ? 25f : e == Emotion.Focused ? 12f : 18f) * (heard ? 0.5f : 1f));
            else if (!heard && Emotions.Good(e)) EndPause();
            float strength = LineStrength, seconds = 45f;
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
            if (heard) { strength *= HeardStrength; seconds *= 0.6f; }
            // in the middle of a boring coast a joke helps, but not for long
            if (coastLevel > 0f && e != coast) { coastLevel *= 1f - strength; seconds *= 0.4f; }
            int tone = Tone(e);
            Push(tone > 0 ? strength * (e == Emotion.Relieved ? ReliefPush : tempered ? 0.5f : 0.3f) : 0f, tone < 0 ? strength * 0.3f : 0f, strength);
            if (!tempered) Raise(e, strength * Nerves(e, p), seconds, "", ALine, 0f);
        }

        /// <summary>The good mood may come back. What a line left behind goes away then, but only when there is a good mood.</summary>
        void EndPause()
        {
            if (pause <= 0f) return;
            pause = 0f;
            bool glad = false;
            for (int i = 1; i < all.Length; i++) glad |= Emotions.Good((Emotion)i) && LevelOf(i) >= AlmostGone;
            if (!glad) return;
            for (int i = 1; i < all.Length; i++)
                if (!Emotions.Good((Emotion)i) && all[i].from == ALine) all[i] = new Feeling();
        }

        /// <summary>How easily a feeling is pushed away. A contract that is done by the landing does not put the ship upright again.</summary>
        float Gives(int i) { return (Emotion)i == Emotion.Sad ? 0.3f : all[i].from == "tipped" && all[i].hold > 0f ? 0.1f : 0.9f; }

        /// <summary>True when a relieved line takes the bad feelings away. With a bigger worry they would look worried again right after it.</summary>
        public bool Relief(bool heard)
        {
            float strength = LineStrength * (heard ? HeardStrength : 1f);
            for (int i = 1; i < all.Length; i++)
                if (Emotions.Bad((Emotion)i) && all[i].level * (1f - strength * ReliefPush * Gives(i)) + Switch >= strength) return false;
            return true;
        }

        /// <summary>Good news pushes the bad feelings away and the other way round. Sorrow does not go that easily.</summary>
        void Push(float good, float bad, float any)
        {
            for (int i = 1; i < all.Length; i++)
            {
                var e = (Emotion)i;
                int tone = Tone(e);
                float by = tone < 0 ? good : tone > 0 ? bad : e == Emotion.Bored ? any : 0f;
                all[i].level *= 1f - Math.Min(1f, by) * Gives(i);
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
        /// dt in seconds of play. calm is false with stress, that is not boring. Returns the event that comes now because nothing
        /// happened for so long, or null. In a time warp the feelings fade much faster, so the coast starts as soon as the last
        /// one is almost gone. Else the face stays empty for the rest of a short warp. Nothing shakes the ship there either.
        /// </summary>
        public string Update(float dt, bool calm, bool warp = false)
        {
            if (!(dt > 0f)) return null;
            calm |= warp;
            clock += dt;
            burst = Math.Max(0f, burst - dt);
            if (pause > 0f && pause <= dt) EndPause();
            else pause = Math.Max(0f, pause - dt);
            if (!calm) Awake();
            coastLevel = coastTo > 0f ? Math.Min(coastTo, coastLevel + dt * coastTo / coastRise) : Math.Max(0f, coastLevel - dt / 5f);
            if (coastLevel <= 0f && coastTo <= 0f) coast = Emotion.None;
            tired = stage == 2 ? Math.Min(1f, tired + dt / 120f) : 0f;
            for (int i = 1; i < all.Length; i++)
            {
                Feeling f = all[i];
                if (f.level <= 0f) continue;
                if (f.wait > 0f) { f.wait -= dt; }
                else if (f.hold > 0f) f.hold -= dt;
                else f.level = Math.Max(0f, f.level - dt / f.fall);
                if (f.level <= 0f) f = new Feeling();
                all[i] = f;
            }
            Emotion best = Emotion.None;
            for (int i = 1; i < all.Length; i++)
                if (LevelOf(i) > LevelOf((int)best) && (all[i].wait <= 0f || shown == (Emotion)i)) best = (Emotion)i;
            if (Level <= 0f || LevelOf((int)best) > Level + Switch) shown = best;
            if (calm) quiet += dt;
            return stage < 1 && (quiet >= After(1) || warp && Level < AlmostGone) ? "quiet" : stage < 2 && quiet >= After(2) ? "long_quiet" : null;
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

    /// <summary>
    /// Sees work on a coast: the engine starts, a maneuver is planned or comes close. The radio has its own watchers for this, but
    /// those stand still when nobody can talk.
    /// </summary>
    public sealed class WorkWatch
    {
        /// <summary>Seconds without thrust before a start is news. Tapping the throttle is not.</summary>
        public const float EngineRest = 10f;
        /// <summary>Seconds before a maneuver when it is close.</summary>
        public const double Close = 60;
        /// <summary>A descent is on when the ground is less than this many seconds away, and the ship is this high at the start.</summary>
        public const double DescentTime = 120, DescentHigh = 10000, DescentLow = 25;
        /// <summary>A plane goes up and down all the time and flies low for minutes. Only the last part before the runway counts, or the
        /// pilot is focused for the whole flight and the mouth stays straight.</summary>
        public const double PlaneTime = 40, PlaneHigh = 300, PlaneFlare = 30;
        /// <summary>The descent comes again so often, so the feeling stays until the ground and ends soon after it.</summary>
        const float DescentAgain = 3f;
        /// <summary>The engine can start a little after the maneuver point, so a point that passed is only over after this long.</summary>
        const float NodeOver = 4f;
        float off, descentWait, entryWait, overFor;
        int closeNodes = -1;    // how many maneuvers there were when one came close, -1 when none is
        bool descent;
        int chute = -1;
        int nodes = -1;
        double last = -1;

        public void Reset() { off = descentWait = entryWait = 0f; chute = nodes = closeNodes = -1; last = -1; overFor = 0f; descent = false; }

        /// <summary>height in m above the ground and vs in m/s, up is positive.</summary>
        public void Fall(float dt, bool onGround, double height, double vs, List<string> into, bool plane = false)
        {
            bool down = !onGround && vs < -1 && height < (plane ? PlaneHigh : DescentHigh) && height < -vs * (plane ? PlaneTime : DescentTime);
            // a lander that hovers close to the ground is still landing, and so is a plane that flares
            if (descent) descent = !onGround && (down || vs < 2 && height < (plane ? PlaneFlare : 500));
            else if (down && height > DescentLow && vs < -2) { descent = true; descentWait = 0f; }
            if (!descent || (descentWait -= dt) > 0f) return;
            descentWait = DescentAgain;
            into.Add("descent");
        }

        /// <summary>The way back through the air: the heat, which goes on for a while, and the main parachute that opens.</summary>
        public void Entry(float dt, bool hot, bool open, bool onGround, List<string> into)
        {
            if (!hot) entryWait = 0f;
            else if ((entryWait -= dt) <= 0f) { entryWait = DescentAgain; into.Add("entry"); }
            if (open && chute == 0 && !onGround) into.Add("chute");
            chute = open ? 1 : 0;
        }

        /// <summary>count is how many maneuvers there are and next the seconds to the first one, below 0 without one.</summary>
        public void Update(float dt, bool thrust, int count, double next, List<string> into)
        {
            // the first look at a ship is only the start
            bool first = nodes < 0;
            if (thrust)
            {
                if (!first && off >= EngineRest) into.Add("engine_start");
                off = 0f;
            }
            else off = first ? EngineRest : off + Math.Max(0f, dt);
            if (!first && count > nodes) into.Add("node_plan");
            if (!first && next >= 0 && next <= Close && last > Close) { into.Add("node_close"); closeNodes = count; overFor = 0f; }
            if (closeNodes >= 0)
            {
                // burned, deleted or passed. As long as the engine runs the maneuver is still going on
                closeNodes = Math.Max(closeNodes, count);
                bool removed = count < closeNodes, over = !thrust && (removed || next < 0 || next > Close);
                overFor = over ? overFor + Math.Max(0f, dt) : 0f;
                if (over && (removed || overFor >= NodeOver)) { into.Add("node_gone"); closeNodes = -1; }
            }
            nodes = count;
            last = next;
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
        public void Update(string key, float dt, bool calm, Persona p, bool warp = false)
        {
            Mood m = Of(key);
            string ev = m.Update(dt, calm, warp);
            if (ev != null) m.Happened(ev, table, p);
        }
    }
}
