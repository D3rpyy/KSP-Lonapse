// What the eyes of a kerbal do: screams, passing out, high G, sorrow, the emotion of a line, the mood of the face, news and blinks.
// Pure maths, so the offline tests can check it. Eyelids puts it on the model and FaceDriver feeds it.
using System;

namespace Lonapse
{
    /// <summary>A short reaction of the eyes to something that happened. The later one wins over the earlier one.</summary>
    public enum EyeReaction { None, Joy, Relief, Glare, Startle, Grief }

    /// <summary>0 is open, 1 is shut. slant 1 is stern, with the inner corners down, and -1 is sad or worried.</summary>
    public struct LidPose
    {
        public float up, low, slant;
        public LidPose(float up, float low, float slant) { this.up = up; this.low = low; this.slant = slant; }

        public LidPose To(LidPose p, float w)
        {
            return new LidPose(up + (p.up - up) * w, low + (p.low - low) * w, slant + (p.slant - slant) * w);
        }
    }

    public struct LidInput
    {
        public LidPose own;             // what the lids do extra with the mouth of this emotion, see FaceStyle.Eyes
        public bool outCold;            // passed out from the G force, or comatose
        public Scream scream;
        public float screamW;           // 0..1, how much of the scream shows on the face
        public float gStrain;           // 0..1
        public float mood;              // -1 fear .. 1 grin, the same mood the face shows
        public float stress, tenseAt, panicAt;
        public bool badass, somber;
        public float stupidity;
        public bool flinch;             // a sudden jolt this frame
        public bool cue;                // a moment to blink: a line ended or the head starts to turn
        public bool drowsy;             // for the test in the Debug tab: drowsy right away
        public bool busy;               // talking or listening, that keeps a kerbal awake
        public float glare;             // 0..1, the sun in the face
        public float rest;              // 0..1, how far the lids hang in a calm face
        public float tired;             // 0..1 after a very long coast, heavier lids and slower blinks
        public Emotion emotion;         // of the line this kerbal says or hears
        public float emotionW;          // how much of it shows, 1 is all
        public float emotionT;          // s since it started, LidState keeps that time itself
        public bool lasting;            // it is a longer mood and not a line, so it does not start with a long blink
        public bool slow;               // the way from a line to the mood after it, without a blink
        public bool down;               // fell over and lies or rolls on the ground
        public float hit;               // m/s, the bump of this frame while down
        public bool still;              // the player switched blinking off
        public bool hears;              // it is the line of somebody else, so the reaction comes a moment later
    }

    public static class EyeReactions
    {
        public const float DelayMax = 0.35f;    // s, so a crew does not react like one kerbal
        public const float Again = 8f;          // s before the same reaction can come again

        /// <summary>The reaction to a game event or to the event of a line. None for everything that is no news.</summary>
        public static EyeReaction For(string ev)
        {
            switch (ev)
            {
                case "part_lost": case "crash": case "probe_crash": case "power_low": case "engine_out":
                    return EyeReaction.Startle;
                case "crew_lost": case "vessel_lost":
                    return EyeReaction.Grief;
                case "science": case "soi_enter": case "contract_done": case "land_party": case "land_home": case "dock_good":
                    return EyeReaction.Joy;
                case "relief": case "scare_over": case "touchdown": case "land_done": case "land_slope_done": case "land_late_done":
                case "signal_back": case "power_ok": case "burn_done":
                    return EyeReaction.Relief;
                case "sunrise":
                    return EyeReaction.Glare;
            }
            return EyeReaction.None;
        }

        public static float Length(EyeReaction r)
        {
            switch (r)
            {
                case EyeReaction.Startle: return 1.4f;
                case EyeReaction.Relief: return 2.2f;
                case EyeReaction.Joy: return 2.6f;
                case EyeReaction.Grief: return 3.6f;
                case EyeReaction.Glare: return 4f;
            }
            return 0f;
        }

        /// <summary>The pose t seconds into the reaction, and how much of it counts.</summary>
        public static LidPose Pose(EyeReaction r, float t, out float w)
        {
            float len = Length(r);
            w = len <= 0f ? 0f : LidState.Smooth(t / 0.2f) * LidState.Smooth((len - t) / 0.6f);
            switch (r)
            {
                case EyeReaction.Startle: return new LidPose(0f, 0f, -0.25f);
                case EyeReaction.Relief: return t < 1f ? new LidPose(1f, 1f, 0f) : new LidPose(0.4f, 0.04f, -0.2f);    // a long blink
                case EyeReaction.Joy: return new LidPose(0.2f, 0f, 0f);
                case EyeReaction.Grief: return t < 2f ? new LidPose(1f, 1f, -0.4f) : new LidPose(0.5f, 0.15f, -0.9f);
            }
            return Glare;
        }

        public static readonly LidPose Glare = new LidPose(0.5f, 0.65f, 0f);

        /// <summary>The sun only makes the eyes smaller. They keep the slant of the mood, or a sad kerbal looks angry. Sad lids
        /// hang at the outside, so the lower one comes up less there.</summary>
        public static LidPose Squint(LidPose mood)
        {
            return new LidPose(Glare.up, Glare.low + 0.2f * Math.Min(0f, mood.slant), mood.slant);
        }
    }

    /// <summary>The lids of one kerbal.</summary>
    public sealed class LidState
    {
        public const float CloseTime = 0.07f, HoldTime = 0.04f, OpenTime = 0.12f;
        public const float BlinkTime = CloseTime + HoldTime + OpenTime;
        const float MinGap = 2.5f, MaxGap = 6.5f, LagTime = 0.07f;
        /// <summary>Seconds of nothing happening before somebody gets drowsy, and how long the lids take to come down.</summary>
        public const float DrowsyAfter = 240f, DrowsyTime = 90f;

        static readonly LidPose Shut = new LidPose(1f, 1f, 0f);

        readonly Random rng;
        readonly float patience;        // some get drowsy sooner than others
        LidPose pose;                   // without the blink
        float blinkT = -1f, nextIn, sinceBlink = 10f;
        float lag, quiet;
        bool again, wasOut;
        Scream last;
        EyeReaction react;
        float reactT, sinceReact = 1000f;
        EyeReaction lastReact;
        /// <summary>Seconds for an emotion to come up and to go, and the least time it stays.</summary>
        public const float FeelRise = 0.35f, FeelFall = 0.9f, FeelMin = 1.2f;
        Emotion feel, asked;
        float feelW, feelT, feelAmount, feelWait, skew, pupil = 1f;
        float hurt, hurtHold;           // 0..1, how far the last bump still shuts the eyes
        bool wasDown;
        bool still;                     // no blinks at all, the lids still go along with everything else
        int wakeBlinks;                 // blinks to go after getting up
        readonly int openEye;           // the eye that stays open in doubt
        readonly float ownUp, ownSlant; // everybody has slightly other lids in an emotion. A calm face is the same for all

        public LidState(int seed)
        {
            rng = new Random(seed);
            nextIn = 0.5f + (float)rng.NextDouble() * MaxGap;
            patience = 0.8f + (float)rng.NextDouble() * 0.9f;
            openEye = rng.Next(2);
            var own = new Random(seed ^ 0x5bd1);
            ownUp = ((float)own.NextDouble() - 0.5f) * 0.14f;
            ownSlant = ((float)own.NextDouble() - 0.5f) * 0.2f;
        }

        public bool Blinking { get { return blinkT >= 0f; } }
        public EyeReaction Reaction { get { return react; } }
        public Emotion Feeling { get { return feel; } }
        public float FeelingW { get { return Smooth(feelW) * feelAmount; } }
        /// <summary>The size of the pupils, 1 is normal.</summary>
        public float Pupil { get { return pupil; } }
        public float Drowsy { get { return Smooth((quiet - DrowsyAfter * patience) / DrowsyTime); } }

        public void Blink()
        {
            if (still || blinkT >= 0f) return;
            blinkT = 0f;
            sinceBlink = 0f;
        }

        /// <summary>Something happened. A weaker reaction does not cut off a stronger one.</summary>
        public void React(EyeReaction r)
        {
            if (r == EyeReaction.None || (react != EyeReaction.None && r <= react)) return;
            if (r == lastReact && sinceReact < EyeReactions.Again) return;
            react = lastReact = r;
            sinceReact = 0f;
            reactT = -(float)rng.NextDouble() * (r == EyeReaction.Startle ? 0.1f : EyeReactions.DelayMax);
            quiet = 0f;
            if (r == EyeReaction.Startle) Blink();
        }

        public void Update(LidInput i, float dt)
        {
            if (float.IsNaN(dt) || dt <= 0f) return;
            still = i.still;
            if (still) { blinkT = -1f; again = false; }
            sinceReact += dt;
            if (react != EyeReaction.None && (reactT += dt) >= EyeReactions.Length(react)) react = EyeReaction.None;

            // nothing to do for minutes: the lids come down. Any news, talk or jolt wakes them up again
            Fall(i, dt);
            if (i.busy || i.down || i.flinch || i.outCold || i.somber || i.scream != Scream.None || !(i.stress < 0.12f) || i.gStrain > 0.05f)
            {
                if (Drowsy > 0.3f) Blink();
                quiet = 0f;
            }
            else quiet = i.drowsy ? Math.Max(quiet, (DrowsyAfter + DrowsyTime) * 1.7f) : quiet + dt;

            Feel(i, dt);
            i.emotion = feel;
            // half of a doubtful look seems like one lazy eye, so that one shows more of itself in a mood
            i.emotionW = feel == Emotion.Doubtful ? Math.Max(FeelingW, Math.Min(1f, FeelingW * 1.5f)) : FeelingW;
            // relief starts with a long blink, so without blinks it starts right after that
            i.emotionT = still && feel == Emotion.Relieved ? Math.Max(feelT, 1f) : feelT;
            LidPose to = Target(i, react, still && react == EyeReaction.Relief && reactT > 0f ? Math.Max(reactT, 1f) : reactT, Drowsy);
            if (feel != Emotion.None && react == EyeReaction.None && !i.outCold && !i.somber && i.scream == Scream.None && to.up < 0.9f)
            {
                float w = Clamp01(FeelingW) * (1f - Clamp01(i.gStrain));
                to.up = Clamp01(to.up + (ownUp + i.own.up) * w);
                float limit = Emotions.LidLimit(feel, Clamp01(i.tired)), g = Clamp01(i.gStrain);
                to.up = Math.Min(to.up, limit + (1f - limit) * g);
                // never toward stern in these two, a bit is enough to make them look angry
                to.slant += (feel == Emotion.Bored || feel == Emotion.Doubtful ? -Math.Abs(ownSlant + i.own.slant) : ownSlant + i.own.slant) * w;
            }
            if (!i.outCold)
            {
                if (i.down && i.scream == Scream.None) to = to.To(Dazed, 1f);
                to = to.To(Hurt, hurt);
            }
            float speed = i.outCold ? 4f : wasOut ? 3f : i.scream != Scream.None || hurt > 0f ? 25f : react == EyeReaction.Startle ? 20f : i.slow && react == EyeReaction.None && !(i.gStrain > 0.05f) ? 2f : 10f;
            pose.up = Follow(pose.up, to.up, dt, speed);
            pose.low = Follow(pose.low, to.low, dt, speed);
            pose.slant = Follow(pose.slant, to.slant, dt, speed);
            skew = Follow(skew, SkewOf(i, react != EyeReaction.None && reactT > 0f), dt, speed);
            pupil = Follow(pupil, PupilOf(i), dt, i.slow ? 2f : 6f);
            if (i.outCold) wasOut = true;
            else if (Math.Abs(pose.up - to.up) < 0.05f) wasOut = false;

            bool held = i.outCold || i.down || (ScreamPose.IsScream(i.scream) && i.screamW > 0.3f);
            sinceBlink += dt;
            lag = i.stupidity > 0.7f ? LagTime : 0f;
            if (held) { blinkT = -1f; again = false; nextIn = Math.Max(nextIn, 0.4f); }
            else
            {
                if (i.scream == Scream.Gasp && last != Scream.Gasp) Blink();
                if (i.flinch && sinceBlink > 0.4f) Blink();
                if (i.cue && sinceBlink > 0.8f && rng.NextDouble() < 0.6) Blink();
                if (blinkT < 0f && (nextIn -= dt) <= 0f)
                {
                    Blink();
                    if (wakeBlinks > 0) wakeBlinks--;
                    again = !again && rng.NextDouble() < 0.12;
                }
                if (blinkT >= 0f)
                {
                    blinkT += dt / BlinkSlow(i);
                    if (blinkT >= BlinkTime + lag) { blinkT = -1f; nextIn = wakeBlinks > 0 ? 0.08f + 0.14f * (float)rng.NextDouble() : again ? 0.1f : Gap(i); }
                }
            }
            last = i.scream;
        }

        /// <summary>Half shut while lying there, shut at a bump: a soft one a bit, a hard one all the way.</summary>
        static readonly LidPose Dazed = new LidPose(0.55f, 0.3f, 0.1f), Hurt = new LidPose(1f, 1.1f, 0.2f);
        public const float HitSoft = 0.6f, HitHard = 3.5f;  // m/s

        /// <summary>Every bump of a fall shuts the eyes, and who gets up blinks a few times.</summary>
        void Fall(LidInput i, float dt)
        {
            float bump = 0f;
            if (i.down && !wasDown) bump = 0.7f;        // whatever knocked them over
            if (i.down && i.hit >= HitSoft) bump = Math.Max(bump, 0.45f + 0.55f * Clamp01((i.hit - HitSoft) / (HitHard - HitSoft)));
            if (bump > 0f && bump >= hurt) { hurt = bump; hurtHold = 0.15f + 0.25f * bump; }
            else if (hurtHold > 0f) hurtHold -= dt;
            else hurt = Math.Max(0f, hurt - dt * 2f);
            if (wasDown && !i.down && !i.outCold) { wakeBlinks = 3 + rng.Next(2); nextIn = 0.25f; }
            if (i.down || i.outCold) wakeBlinks = 0;
            wasDown = i.down;
        }

        /// <summary>Follows the emotion of the line. It stays a moment after a short line and then fades.</summary>
        void Feel(LidInput i, float dt)
        {
            if (i.emotion != asked)
            {
                asked = i.emotion;
                feelWait = i.hears ? 0.1f + (float)rng.NextDouble() * EyeReactions.DelayMax : 0f;
            }
            bool on = asked != Emotion.None;
            if (on && feelWait > 0f) { feelWait -= dt; on = feel == asked; }
            else if (on && feel != asked)
            {
                feel = asked;
                feelT = i.lasting ? 10f : 0f;
                if ((i.lasting || feel != Emotion.Relieved) && !i.outCold && !i.slow) Blink();   // a face changes in a blink, and relief is a long blink itself
            }
            if (feel == Emotion.None) return;
            feelT += dt;
            if (on)
            {
                float to = float.IsNaN(i.emotionW) ? 0f : Math.Max(0f, Math.Min(1.5f, i.emotionW));
                feelAmount = feelW <= 0f ? to : Follow(feelAmount, to, dt, 4f);     // from a line to the mood after it without a jump
            }
            feelW = Clamp01(feelW + (on || feelT < FeelMin ? dt / FeelRise : -dt / FeelFall));
            if (feelW <= 0f) feel = Emotion.None;
        }

        /// <summary>How crooked a doubtful look is now. Everything that wins from the emotion makes the eyes equal again.</summary>
        static float SkewOf(LidInput i, bool reacting)
        {
            if (i.emotion != Emotion.Doubtful || i.outCold || i.somber || reacting || i.scream != Scream.None) return 0f;
            return Clamp01(i.emotionW) * (1f - Fear(i)) * (1f - Clamp01(i.gStrain)) * (1f - Clamp01(i.glare));
        }

        /// <summary>A scream makes the pupils small, and otherwise the emotion decides.</summary>
        static float PupilOf(LidInput i)
        {
            if (i.outCold || i.somber) return 1f;
            float p = i.emotion == Emotion.None || float.IsNaN(i.emotionW) ? 1f : 1f + (Emotions.Pupil(i.emotion) - 1f) * i.emotionW * Tough(i);
            if (i.scream != Scream.None) p += (Emotions.Pupil(Emotion.Scared) - p) * Clamp01(i.screamW) * Nerve(i);
            return Math.Max(0.4f, Math.Min(1.4f, p));
        }

        /// <summary>A badass shows half of the worry and the fear, but all of the rest.</summary>
        static float Tough(LidInput i) { return i.emotion == Emotion.Worried || i.emotion == Emotion.Scared ? Nerve(i) : 1f; }

        /// <summary>A sad, bored or drowsy kerbal blinks slowly.</summary>
        float BlinkSlow(LidInput i) { return 1f + (i.somber ? 0.6f : 0f) + 2f * Math.Max(Drowsy, feel == Emotion.Bored ? Clamp01(i.tired) : 0f) + (Emotions.BlinkSlow(feel) - 1f) * Clamp01(FeelingW); }

        /// <summary>Seconds to the next blink. Fear makes it faster and sorrow slower.</summary>
        float Gap(LidInput i)
        {
            float g = MinGap + (float)rng.NextDouble() * (MaxGap - MinGap);
            if (i.scream == Scream.Whimper) return g * 0.2f;
            if (i.somber) g *= 1.6f;
            else g *= 1f + (Emotions.BlinkGap(feel) - 1f) * Clamp01(FeelingW);
            return g * (1f - 0.55f * Fear(i));
        }

        /// <summary>A badass has the same eyes in rest, but shows only half of the fear.</summary>
        static float Nerve(LidInput i) { return i.badass ? 0.5f : 1f; }

        static float Fear(LidInput i)
        {
            float span = Math.Max(0.01f, i.panicAt - i.tenseAt);
            return Clamp01((i.stress - i.tenseAt) / span) * Nerve(i);
        }

        /// <summary>
        /// The pose the lids go to. Passing out wins, then a scream, then high G, then a reaction, the sun, sorrow, the
        /// emotion of the line, and last the mood and the character of the kerbal.
        /// </summary>
        public static LidPose Target(LidInput i, EyeReaction react, float reactT, float drowsy)
        {
            if (i.outCold) return Shut;
            float fear = Fear(i), mood = float.IsNaN(i.mood) ? 0f : Math.Max(-1f, Math.Min(1f, i.mood));

            // calm: a little lid above the eye. Fear takes it away, so wide open eyes can be seen
            LidPose p = new LidPose(0.6f * Clamp01(i.rest), 0.15f * Clamp01(i.rest), 0f);
            if (mood > 0f) p = p.To(new LidPose(p.up, 0.08f, p.slant), mood * (1f - fear));   // a high lower lid looks tired
            else if (mood < 0f) p.slant += (-0.55f - p.slant) * -mood * Nerve(i);                          // worried
            p.up *= 1f - fear;
            p.low *= 1f - fear;
            p = p.To(new LidPose(0.5f, 0.12f, p.slant), Clamp01(drowsy));
            if (i.emotion != Emotion.None && i.emotionW > 0f)
            {
                float w = Math.Min(1.5f, i.emotionW);
                if (!Emotions.Bad(i.emotion)) w *= 1f - fear;
                else w *= Tough(i);
                p = p.To(Emotions.Pose(i.emotion, i.emotionT), w);
                p = new LidPose(Clamp01(p.up), Clamp01(p.low), Math.Max(-1f, Math.Min(1f, p.slant)));   // above 1 it goes past the pose
            }
            if (i.emotion == Emotion.Bored) p.up += (Math.Max(p.up, 0.86f) - p.up) * Clamp01(i.tired) * (1f - fear);
            if (i.somber) p = p.To(new LidPose(Math.Max(p.up, 0.42f), Math.Max(p.low, 0.08f), -0.85f), 0.9f);
            LidPose squint = EyeReactions.Squint(p);
            p = p.To(squint, Clamp01(i.glare) * (1f - fear));

            if (react != EyeReaction.None && reactT > 0f)
            {
                float rw;
                LidPose r = EyeReactions.Pose(react, reactT, out rw);
                if (react == EyeReaction.Glare) r = squint;
                p = p.To(r, rw);
            }
            // both lids squeeze, the lower one past its normal end. It comes up early, half a squint looks like a hanging lid
            float g = Clamp01(i.gStrain);
            p = p.To(new LidPose(0.68f, 1.15f, 0.15f), g * (2f - g));

            LidPose s;
            switch (i.scream)
            {
                case Scream.None: return p;
                case Scream.Impact: s = new LidPose(0.8f, 1.25f, 0.5f); break;      // squeezed: the lower lid comes up too
                case Scream.Whimper: s = new LidPose(0.55f, 0.45f, -0.9f); break;
                case Scream.Gasp: s = new LidPose(0f, 0f, -0.2f); break;
                default: s = new LidPose(0f, 0f, -0.35f * Nerve(i)); break;         // wide open
            }
            return p.To(s, Clamp01(i.screamW));
        }

        /// <summary>The pose with the blink on top. eye 1 lags a little behind with a kerbal who is not the brightest.</summary>
        public LidPose Pose(int eye)
        {
            float b = blinkT < 0f ? 0f : BlinkCurve(blinkT - (eye == 1 ? lag : 0f));
            float k = eye == openEye ? skew : 0f;
            return new LidPose(Math.Max(Clamp01(pose.up + Emotions.Skew.up * k), b), Math.Max(Math.Max(0f, pose.low + Emotions.Skew.low * k), b),
                               pose.slant + Emotions.Skew.slant * k);
        }

        public static float BlinkCurve(float t)
        {
            if (t <= 0f || t >= BlinkTime) return 0f;
            if (t < CloseTime) return Smooth(t / CloseTime);
            t -= CloseTime;
            return t < HoldTime ? 1f : 1f - Smooth((t - HoldTime) / OpenTime);
        }

        static float Follow(float v, float to, float dt, float speed)
        {
            v += (to - v) * (1f - (float)Math.Exp(-dt * speed));
            return Math.Abs(v - to) < 0.002f ? to : v;
        }

        internal static float Smooth(float x) { x = Clamp01(x); return x * x * (3f - 2f * x); }
        static float Clamp01(float x) { return !(x > 0f) ? 0f : x > 1f ? 1f : x; }
    }
}
