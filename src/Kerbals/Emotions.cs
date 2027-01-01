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
        static Emotions()
        {
            Add(Emotion.Sad, "crew_lost vessel_lost after_loss contract_failed");
            Add(Emotion.Scared, "fuel_out_last");
            Add(Emotion.Worried, "after_wreck after_split after_damage rescue_crash stranded stranded_open signal_lost power_low part_lost crash fuel_low fuel_short " +
                                 "fuel_out fuel_out_fall eva_low eva_empty eva_far engine_out tour_part_lost");
            // the road shows what they think of it by itself
            Add(Emotion.Worried, "rover_wheel rover_rolled blade_lost");
            Add(Emotion.Excited, "rover_jump spin_up spin_hub_up");
            Add(Emotion.Happy, "spin_steady spin_hub_steady");
            Add(Emotion.Focused, "rover_slope rover_slide");
            Add(Emotion.Happy, "rover_go rover_mark rover_arrive rover_back");
            Add(Emotion.Relieved, "rover_fixed rover_upright rover_seat haven_ride haven_base haven_in_ride haven_in rescue rescue_empty");
            Add(Emotion.Doubtful, "rover_fall haven_dark haven_in_dark");
            Add(Emotion.Relieved, "relief scare_over touchdown land_done land_late_done land_slope_done signal_back power_ok mayday_down entry_ease entry_chute_safe chute_full eva_in eva_fall dock_good");
            Add(Emotion.Happy, "land_party land_home welcome_home docked burn_done refuel_done sci_done land_body orbit_done rocket_space landing_rating contract_done contract_funds sunrise " +
                               "rocket_clear flag eva_feet science science_pts sci_sample sci_value");
            Add(Emotion.Excited, "liftoff orbit_reached soi_enter splashdown tour_liftoff tour_space tour_orbit tour_arrive tour_splashed");
            Add(Emotion.Happy, "tour_docked tour_landed");
            Add(Emotion.Bored, "warp");
            // jokes about a ship on its side or about the wait for a rescue. The mood shows how they really feel (tipped and stranded in moods.tsv)
            Add(Emotion.None, "land_tipped stranded_bridge");
            Add(Emotion.Doubtful, "land_1202 sci_again burn_over entry_skip");
            // Work. A tense voice, a question or a shout does not change that look
            Add(Emotion.Focused, "crew_ready rocket_ready rocket_poll crew_speed crew_v1 crew_rotate crew_plane launch_pad countdown staging throttle_full throttle_cut " +
                                 "rocket_mach rocket_maxq low_climb low_fall mayday orbit_apoapsis plan_node burn_open burn_soon burn_point burn_late burn_ignition " +
                                 "land land_open land_again land_abort land_leave land_legs land_slope land_late_open land_late_now land_fast land_contact land_engine_off " +
                                 "dock dock_callout dock_open dock_abort dock_approach dock_close dock_fast dock_crooked dock_away dock_capture " +
                                 "scream_mc dock_left dock_right dock_up dock_down dock_forward dock_back undock " +
                                 "entry_open entry_shield entry_chute_now chute_drogue chute_semi refuel_open tanks_move eva_check eva_out eva_slow eva_pack eva_ladder");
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
            // the ground comes closer, and they are busy with it
            if (named < 0 && e.Band == "tense" && (e.Cue ?? e.Event) == "chatter" && (e.Cause == "ground" || e.Phase == "descent" && e.Cause == "any")) return Emotion.Focused;
            if (named < 0 && e.Band == "tense" && (e.Cue ?? e.Event) == "chatter" && Calm(e)) return Emotion.Focused;
            return named >= 0 ? (Emotion)named : Auto(e.Cue ?? e.Event, e.Band, e.SubtitleText);
        }

        /// <summary>Who keeps calm in tense talk. Mission Control gives advice, and those kerbals say that they can handle it.</summary>
        static bool Calm(PhraseEntry e) { return e.Role == "mc" || e.Persona == "badass" || e.Persona == "brave" || e.Persona == "veteran"; }

        /// <summary>The emotion of a line that names none. trigger is the event, with or without "flight.".</summary>
        public static Emotion Auto(string trigger, string band, string english)
        {
            if (band == "panic") return Emotion.Scared;
            string t = trigger ?? "";
            if (t.StartsWith("flight.", StringComparison.Ordinal)) t = t.Substring(7);
            if (t.EndsWith("_alone", StringComparison.Ordinal)) t = t.Substring(0, t.Length - 6);
            bool job = t.StartsWith("tower_", StringComparison.Ordinal) || t.StartsWith("plane_", StringComparison.Ordinal);
            Emotion e;
            if (!events.TryGetValue(t, out e)) e = job ? Emotion.Focused : Emotion.None;
            else if (e == Emotion.None) return e;
            if (e == Emotion.Sad || e == Emotion.Scared || e == Emotion.Worried || e == Emotion.Focused) return e;
            if (band == "tense") return Emotion.Worried;
            string text = (english ?? "").TrimEnd(' ', '"', '\'', ')');
            if (text.EndsWith("?", StringComparison.Ordinal)) return e == Emotion.None ? Emotion.Doubtful : e;    // a joke at a party is no doubt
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

        /// <summary>
        /// How one listener takes a line. Most of them keep their own face, some go along and some think something else of it.
        /// dice is 0..1. copied is true when somebody else goes along already, because a crew that copies the speaker looks strange.
        /// </summary>
        public static Emotion Reaction(Emotion said, double dice, bool copied)
        {
            double along = 0, other = 0;
            Emotion own = Emotion.None;
            switch (said)
            {
                case Emotion.Happy: case Emotion.Excited: along = 0.4; other = 0.15; own = Emotion.Doubtful; break;     // not everybody likes the joke
                case Emotion.Worried: case Emotion.Scared: along = 0.4; other = 0.25; own = Emotion.Focused; break;
                case Emotion.Angry: along = 0.3; other = 0.25; own = Emotion.Doubtful; break;
                case Emotion.Relieved: along = 0.4; other = 0.15; own = Emotion.Happy; break;
                case Emotion.Sad: along = 0.5; other = 0.2; own = Emotion.Worried; break;
                case Emotion.Focused: along = 0.2; break;
            }
            if (dice < along) return copied ? Emotion.None : Heard(said);
            return dice < along + other ? own : Emotion.None;
        }

        /// <summary>What a badass shows. Fear becomes focus, the rest stays.</summary>
        public static Emotion Fearless(Emotion e) { return e == Emotion.Worried || e == Emotion.Scared ? Emotion.Focused : e; }

        /// <summary>
        /// How a line looks on somebody with this mood. Somebody who feels bad keeps that face through a joke or a callout, or they
        /// smile for three seconds and look worried again. A focused face is no way out, because half of those mouths grin a bit.
        /// relief is true when a relieved line is strong enough to end the bad mood (Mood.Relief).
        /// </summary>
        public static Emotion Under(Emotion line, Emotion mood, bool relief)
        {
            return !Bad(mood) || Bad(line) || line == Emotion.Relieved && relief ? line : mood;
        }

        /// <summary>How good or bad it feels, -1 fear to 1 grin. A badass has no fear and shows half of the rest of the bad side.</summary>
        public static float Mood(Emotion e, bool badass)
        {
            if (badass) e = Fearless(e);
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
                case Emotion.Happy: return new LidPose(0.26f, 0f, 0f);
                case Emotion.Excited: return new LidPose(0f, 0f, 0f);
                case Emotion.Relieved: return t < 0.9f ? new LidPose(1f, 1f, 0f) : new LidPose(0.5f, 0.04f, -0.25f);    // a long blink
                case Emotion.Doubtful: return new LidPose(0.58f, 0.14f, -0.1f);    // with the inner corners down it looks annoyed
                case Emotion.Focused: return new LidPose(0.38f, 0.14f, 0.12f);
                case Emotion.Bored: return new LidPose(0.76f, 0f, -0.28f);   // low and flat lids look angry, soft ones look tired. Lower than doubtful, or they look the same
                case Emotion.Worried: return new LidPose(0.3f, 0f, -1f);
                case Emotion.Scared: return new LidPose(0f, 0f, 0f);
                case Emotion.Sad: return new LidPose(0.58f, 0f, -0.9f);
                case Emotion.Angry: return new LidPose(0.45f, 0.12f, 0.9f);
            }
            return new LidPose(0f, 0f, 0f);
        }

        /// <summary>What the other eye of a doubtful kerbal has more than the narrow one. It is lowered too, or it looks like one lid
        /// got stuck. With a small difference it looks bored: -0.45 was one eye and -0.15 was bored.</summary>
        public static readonly LidPose Skew = new LidPose(-0.27f, -0.1f, -0.15f);

        /// <summary>How far the upper lid comes down at most. Below this the pupils of a bored kerbal are gone, and the narrow eye
        /// of a doubtful one looks shut.</summary>
        public static float LidLimit(Emotion e, float tired) { return e == Emotion.Bored ? 0.78f + 0.04f * tired : e == Emotion.Doubtful ? 0.6f : 1f; }

        /// <summary>Degrees that a doubtful head leans to one side.</summary>
        public const float DoubtTilt = 7f;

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
        public static bool Good(Emotion e) { return e == Emotion.Happy || e == Emotion.Excited || e == Emotion.Relieved; }
        public static bool Bad(Emotion e) { return e == Emotion.Worried || e == Emotion.Scared || e == Emotion.Sad || e == Emotion.Angry; }
    }

    /// <summary>The mouth of one kerbal. It eases in, glides to the next emotion and eases back to the stock face.</summary>
    public sealed class MouthState
    {
        public const float Rise = 0.35f, Fall = 0.9f;
        const float Glide = 9f, SlowGlide = 1.6f;     // 1/s
        MouthPose now;
        float w, amount;

        public MouthPose Pose { get { return now; } }
        /// <summary>0 is the stock face, 1 is all of the emotion.</summary>
        public float Weight { get { return LidState.Smooth(w) * amount; } }
        /// <summary>Which mouth it is, 1 is ours. A weak feeling is a small version of its own mouth. A mix with the random mouth of
        /// KSP turns a closed smile into a row of teeth.</summary>
        public float Shape { get { return LidState.Smooth(w * 2f) * Math.Min(1f, amount * 4f); } }
        /// <summary>The mouth still changes, so the portrait needs new renders.</summary>
        public bool Moving { get; private set; }

        /// <summary>share is how much shows, 1 is all.
        /// slow is for the way from a line to the mood after it.</summary>
        public void Update(bool on, MouthPose to, float share, float dt, bool slow = false)
        {
            if (float.IsNaN(dt) || dt < 0f) dt = 0f;
            share = share > 0f ? Math.Min(1f, share) : 0f;
            Moving = on ? w < 1f : w > 0f;
            if (on && w <= 0f) { now = to; amount = share; }
            else if (on)
            {
                float k = 1f - (float)Math.Exp(-dt * (slow ? SlowGlide : Glide));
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
