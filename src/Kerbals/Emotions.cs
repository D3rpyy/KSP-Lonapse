// What a kerbal feels while a line plays. The line can name an emotion itself (column emotion), and otherwise Lonapse picks one
// from the event, how tense the line is and how the sentence ends. Pure rules. LidState shows them on the eyes and MouthState on
// the mouth.
using System;
using System.Collections.Generic;

namespace Lonapse
{
    public enum Emotion { None, Happy, Excited, Relieved, Doubtful, Focused, Bored, Worried, Scared, Sad, Angry }

    /// <summary>The three numbers that choose a mouth in the stock Animator.</summary>
    public struct MouthPose
    {
        public float expression, variance, second;
        public MouthPose(float expression, float variance, float second) { this.expression = expression; this.variance = variance; this.second = second; }
    }

    public static class Emotions
    {
        /// <summary>The names in the tables, in the order of the enum. "none" keeps the plain face.</summary>
        public static readonly string[] Names = { "none", "happy", "excited", "relieved", "doubtful", "focused", "bored", "worried", "scared", "sad", "angry" };

        /// <summary>The happiest a line without an emotion looks. At the full grin everybody looked happy all day.</summary>
        public const float PlainGrin = 0.35f;
        /// <summary>How much of an emotion a listener shows.</summary>
        public const float HeardShare = 0.6f;

        static readonly Dictionary<string, Emotion> events = new Dictionary<string, Emotion>();
        // Working calls: a tense voice, a question or a shout does not change the look
        static readonly HashSet<string> work = new HashSet<string>();

        static Emotions()
        {
            Add(Emotion.Sad, "crew_lost vessel_lost after_loss contract_failed");
            Add(Emotion.Scared, "fuel_out_last");
            Add(Emotion.Worried, "after_wreck after_split after_damage stranded stranded_open signal_lost power_low part_lost crash fuel_low fuel_short " +
                                 "fuel_out low_fall fuel_out_fall eva_low eva_empty eva_far engine_out");
            Add(Emotion.Relieved, "relief scare_over touchdown land_done land_late_done land_slope_done signal_back power_ok mayday_down entry_ease eva_in dock_good");
            Add(Emotion.Happy, "land_party welcome_home docked burn_done refuel_done sci_done land_body orbit_done rocket_space landing_rating contract_done contract_funds sunrise");
            Add(Emotion.Excited, "liftoff orbit_reached soi_enter splashdown");
            Add(Emotion.Bored, "engine_wait stranded_bridge land_tipped warp");
            Add(Emotion.Doubtful, "land_1202 sci_sample sci_value sci_again");
            const string calls = "crew_ready rocket_ready rocket_poll crew_speed crew_v1 crew_rotate staging throttle_full throttle_cut mayday";
            Add(Emotion.Focused, calls + " land_open land_again land_abort land_leave dock_open dock_abort dock_approach dock_close burn_open burn_soon plan_node " +
                                 "entry_open refuel_open tanks_move eva_check eva_out low_climb crew_plane");
            foreach (string s in calls.Split(' ')) work.Add(s);
        }

        static void Add(Emotion e, string names) { foreach (string s in names.Split(' ')) events[s] = e; }

        public static string Name(Emotion e) { return Names[(int)e]; }

        /// <summary>A value of the emotion column. Empty is fine too and means automatic.</summary>
        public static bool Known(string name) { return string.IsNullOrEmpty(name) || Array.IndexOf(Names, name) >= 0; }

        /// <summary>The emotion of a line: the one in the table, or else a fitting one.</summary>
        public static Emotion Of(PhraseEntry e)
        {
            if (e == null || e.Role == "probe") return Emotion.None;
            int named = string.IsNullOrEmpty(e.Emotion) ? -1 : Array.IndexOf(Names, e.Emotion);
            return named >= 0 ? (Emotion)named : Auto(e.Cue ?? e.Event, e.Band, e.SubtitleText);
        }

        /// <summary>The emotion of a line that names none. trigger is the event, with or without "flight.".</summary>
        public static Emotion Auto(string trigger, string band, string english)
        {
            if (band == "panic") return Emotion.Scared;
            string t = trigger ?? "";
            if (t.StartsWith("flight.", StringComparison.Ordinal)) t = t.Substring(7);
            if (t.EndsWith("_alone", StringComparison.Ordinal)) t = t.Substring(0, t.Length - 6);
            bool job = work.Contains(t) || t.StartsWith("tower_", StringComparison.Ordinal) || t.StartsWith("plane_", StringComparison.Ordinal);
            Emotion e;
            if (!events.TryGetValue(t, out e)) e = job ? Emotion.Focused : Emotion.None;
            if (e == Emotion.Sad || e == Emotion.Scared || e == Emotion.Worried) return e;
            if (band == "tense") return e == Emotion.Focused ? e : Emotion.Worried;
            if (job) return Emotion.Focused;
            string text = (english ?? "").TrimEnd(' ', '"', '\'', ')');
            if (text.EndsWith("?", StringComparison.Ordinal)) return Emotion.Doubtful;
            if (text.IndexOf('!') >= 0) return Emotion.Excited;
            return e;
        }

        /// <summary>What somebody feels who hears a line with this emotion.</summary>
        public static Emotion Heard(Emotion e)
        {
            switch (e)
            {
                case Emotion.Happy: case Emotion.Excited: return Emotion.Happy;
                case Emotion.Worried: case Emotion.Scared: case Emotion.Angry: return Emotion.Worried;
                case Emotion.Relieved: case Emotion.Focused: case Emotion.Sad: return e;
            }
            return Emotion.None;    // a question or a bored voice is no news
        }

        /// <summary>How good or bad it feels, -1 fear to 1 grin. A badass shows half of the bad side.</summary>
        public static float Mood(Emotion e, bool badass)
        {
            float m = 0f;
            switch (e)
            {
                case Emotion.Happy: m = 0.8f; break;
                case Emotion.Excited: m = 0.9f; break;
                case Emotion.Relieved: m = 0.5f; break;
                case Emotion.Focused: m = 0.1f; break;
                case Emotion.Worried: m = -0.5f; break;
                case Emotion.Scared: m = -1f; break;
                case Emotion.Sad: m = -0.35f; break;
                case Emotion.Angry: m = -0.3f; break;
            }
            return badass && m < 0f ? m * 0.5f : m;
        }

        /// <summary>
        /// The mouth. Stock KSP picks one of its many mouths with the two variances, and they wander about at random. With
        /// fixed ones every emotion always gets the same clear mouth. The Animator inside a ship has other places for them
        /// than the one outside.
        /// </summary>
        public static MouthPose Mouth(Emotion e, bool inside, bool badass)
        {
            switch (e)
            {
                case Emotion.Happy: return inside ? new MouthPose(0.5f, 0.5f, 0f) : new MouthPose(0.5f, 1f, 0f);           // open smile
                case Emotion.Excited: return inside ? new MouthPose(1f, 0.4f, 0f) : new MouthPose(1f, 1f, 1f);             // the biggest laugh
                case Emotion.Relieved: return new MouthPose(0.4f, 0f, 0f);                                                 // smile, lips closed
                case Emotion.Doubtful: return inside ? new MouthPose(0.4f, 1f, 0.1f) : new MouthPose(0.2f, 0f, 0f);        // crooked, outside there is none
                case Emotion.Focused: return new MouthPose(0f, 0f, 0f);                                                    // a straight line
                case Emotion.Bored: return inside ? new MouthPose(-0.3f, 0f, 0f) : new MouthPose(-0.5f, 1f, 1f);           // lips closed, corners down
                case Emotion.Worried: return Scale(inside ? new MouthPose(-0.3f, 1f, 1f) : new MouthPose(-0.5f, 1f, 0f), badass);
                case Emotion.Scared: return Scale(new MouthPose(-1f, 0f, 0f), badass);                                     // a wide open scream
                case Emotion.Sad: return inside ? new MouthPose(-0.3f, 0f, 1f) : new MouthPose(-0.5f, 0f, 0f);
                case Emotion.Angry: return inside ? new MouthPose(-0.45f, 1f, 0f) : new MouthPose(-0.6f, 0f, 1f);          // snarl
            }
            return new MouthPose(0f, 0f, 0f);
        }

        /// <summary>
        /// The same feeling with room to talk. The jaw moves with the voice, and on top of a wide laugh that opened the mouth far too
        /// much. It is also the mouth of a longer mood, nobody laughs out loud for minutes.
        /// </summary>
        public static MouthPose SoftMouth(Emotion e, bool inside, bool badass)
        {
            switch (e)
            {
                case Emotion.Happy: return new MouthPose(0.45f, 0f, 0f);                                                   // smile, lips closed
                case Emotion.Excited: return new MouthPose(0.5f, 0f, 1f);                                                  // smile, just open
                case Emotion.Relieved: return new MouthPose(0.25f, 0f, 0f);
                case Emotion.Scared: return Scale(inside ? new MouthPose(-0.5f, 0f, 1f) : new MouthPose(-0.55f, 0f, 0f), badass);
                case Emotion.Angry: return inside ? new MouthPose(-0.3f, 1f, 1f) : new MouthPose(-0.5f, 1f, 0f);
            }
            return Mouth(e, inside, badass);
        }

        static MouthPose Scale(MouthPose m, bool badass) { if (badass) m.expression *= 0.5f; return m; }

        /// <summary>The size of the pupils, 1 is normal. Fear makes them small.</summary>
        public static float Pupil(Emotion e)
        {
            switch (e)
            {
                case Emotion.Excited: return 1.25f;
                case Emotion.Happy: case Emotion.Sad: return 1.08f;
                case Emotion.Focused: return 0.9f;
                case Emotion.Worried: case Emotion.Angry: return 0.8f;
                case Emotion.Scared: return 0.5f;
            }
            return 1f;
        }

        /// <summary>
        /// The lids t seconds into the emotion. The lower lid stays low, because a high one looks like bags under the eyes.
        /// For doubtful this is the narrow eye, see Skew.
        /// </summary>
        public static LidPose Pose(Emotion e, float t)
        {
            switch (e)
            {
                case Emotion.Happy: return new LidPose(0.2f, 0f, 0f);
                case Emotion.Excited: return new LidPose(0f, 0f, 0f);
                case Emotion.Relieved: return t < 0.9f ? new LidPose(1f, 1f, 0f) : new LidPose(0.5f, 0.04f, -0.25f);    // a long blink
                case Emotion.Doubtful: return new LidPose(0.5f, 0.2f, 0.3f);
                case Emotion.Focused: return new LidPose(0.38f, 0.14f, 0.12f);
                case Emotion.Bored: return new LidPose(0.62f, 0f, 0f);
                case Emotion.Worried: return new LidPose(0.3f, 0f, -1f);
                case Emotion.Scared: return new LidPose(0f, 0f, 0f);
                case Emotion.Sad: return new LidPose(0.58f, 0f, -0.9f);
                case Emotion.Angry: return new LidPose(0.45f, 0.12f, 0.9f);
            }
            return new LidPose(0f, 0f, 0f);
        }

        /// <summary>What the other eye of a doubtful kerbal has more than the narrow one.</summary>
        public static readonly LidPose Skew = new LidPose(-0.45f, -0.15f, -0.4f);

        /// <summary>Times the normal seconds between two blinks.</summary>
        public static float BlinkGap(Emotion e)
        {
            switch (e)
            {
                case Emotion.Excited: case Emotion.Worried: return 0.6f;
                case Emotion.Scared: return 0.4f;
                case Emotion.Focused: case Emotion.Angry: return 1.5f;
                case Emotion.Bored: return 1.2f;
                case Emotion.Sad: return 1.6f;
            }
            return 1f;
        }

        /// <summary>Times the normal length of a blink.</summary>
        public static float BlinkSlow(Emotion e) { return e == Emotion.Bored ? 1.8f : e == Emotion.Sad ? 1.6f : 1f; }

        /// <summary>Worry, fear, sorrow and anger stay under stress. The rest fades.</summary>
        public static bool Bad(Emotion e) { return e == Emotion.Worried || e == Emotion.Scared || e == Emotion.Sad || e == Emotion.Angry; }
    }

    /// <summary>The mouth of one kerbal. It eases in, glides to the next emotion and eases back to the stock face.</summary>
    public sealed class MouthState
    {
        public const float Rise = 0.35f, Fall = 0.9f;
        const float Glide = 9f;     // 1/s
        MouthPose now;
        float w, amount;

        public MouthPose Pose { get { return now; } }
        /// <summary>0 is the stock face, 1 is all of the emotion.</summary>
        public float Weight { get { return LidState.Smooth(w) * amount; } }
        /// <summary>The mouth still changes, so the portrait needs new renders.</summary>
        public bool Moving { get; private set; }

        /// <summary>share is how much shows, 1 is all.</summary>
        public void Update(bool on, MouthPose to, float share, float dt)
        {
            if (float.IsNaN(dt) || dt < 0f) dt = 0f;
            share = share > 0f ? Math.Min(1f, share) : 0f;
            Moving = on ? w < 1f : w > 0f;
            if (on && w <= 0f) { now = to; amount = share; }
            else if (on)
            {
                float k = 1f - (float)Math.Exp(-dt * Glide);
                Moving |= Math.Abs(to.expression - now.expression) + Math.Abs(to.variance - now.variance) + Math.Abs(to.second - now.second) > 0.01f;
                now.expression += (to.expression - now.expression) * k;
                now.variance += (to.variance - now.variance) * k;
                now.second += (to.second - now.second) * k;
                amount += (share - amount) * k;
            }
            w = Math.Max(0f, Math.Min(1f, w + (on ? dt / Rise : -dt / Fall)));
        }
    }
}
