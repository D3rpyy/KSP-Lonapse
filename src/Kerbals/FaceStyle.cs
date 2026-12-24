// Why a crew with one feeling does not look like copies of each other. Every emotion has a few mouths, every kerbal has a
// favourite, and two of them do not wear the same one while there is another. Kerbals also differ in how much they show.
// Inside a ship the numbers of the mouth also pick the pose of the head, so with another mouth the head moves differently too.
// Pure maths, so the offline tests can check it.
using System;

namespace Lonapse
{
    /// <summary>Wide is for the first moment of something big, Quiet for a longer mood and Talk leaves room for the jaw.</summary>
    public enum MouthKind { Wide, Quiet, Talk }

    public sealed class FaceStyle
    {
        readonly string name;
        /// <summary>How much of an emotion this kerbal shows.</summary>
        public readonly float Show;
        /// <summary>How much this kerbal goes along with the line of somebody else.</summary>
        public readonly float Listen;

        public FaceStyle(string name)
        {
            this.name = name ?? "";
            Show = 0.82f + 0.3f * (float)StableHash.Unit(this.name, 71);
            Listen = 0.45f + 0.55f * (float)StableHash.Unit(this.name, 72);
        }

        /// <summary>The favourite mouth for this emotion. The turn goes up during a long mood, so it is not one mouth for minutes.</summary>
        public int Liked(Emotion e, int turn)
        {
            int n = Count(e);
            return ((int)(StableHash.Unit(name, 80 + (int)e) * n) + turn) % n;
        }

        /// <summary>The favourite, or the next one that nobody wears. Bit n of taken is mouth n.</summary>
        public static int Pick(int liked, int taken, int count)
        {
            for (int i = 0; i < count; i++)
            {
                int n = (liked + i) % count;
                if ((taken & (1 << n)) == 0) return n;
            }
            return liked;
        }

        public static int Count(Emotion e) { return Of(e, MouthKind.Quiet, true).Length; }

        public MouthPose Mouth(Emotion e, MouthKind kind, int variant, bool inside, bool badass)
        {
            MouthPose[] all = Of(e, kind, inside);
            MouthPose m = all[variant % all.Length];
            float most = kind == MouthKind.Wide ? 1f : kind == MouthKind.Talk ? 0.55f : 0.8f;
            m.expression = Math.Max(-most, Math.Min(most, m.expression * Show));
            // a worried mouth is small already, with half of it nothing was left to see
            if (badass && (e == Emotion.Worried || e == Emotion.Scared)) m.expression *= e == Emotion.Worried ? 0.75f : 0.5f;
            return m;
        }

        static MouthPose P(float expression, float variance, float second) { return new MouthPose(expression, variance, second); }

        // The numbers pick the mouths of KSP. The Animator inside a ship has other places for them than the one outside.
        // Inside, the smiles get crooked with a variance above 0.5, and a frown that is not at its strongest is mixed with those.
        // So a bad feeling stays at 0.5 or below, and so does everybody who talks: a crooked mouth with a moving jaw looks broken.
        static readonly MouthPose[] None = { P(0, 0, 0) };
        static readonly MouthPose[][] wideIn = new MouthPose[11][], wideOut = new MouthPose[11][], quietIn = new MouthPose[11][],
                                      quietOut = new MouthPose[11][], talkIn = new MouthPose[11][], talkOut = new MouthPose[11][];

        static MouthPose[] Of(Emotion e, MouthKind kind, bool inside)
        {
            int i = (int)e;
            MouthPose[] m = kind == MouthKind.Wide ? (inside ? wideIn : wideOut)[i] : kind == MouthKind.Talk ? (inside ? talkIn : talkOut)[i] : null;
            return m ?? (inside ? quietIn : quietOut)[i] ?? None;
        }

        static FaceStyle()
        {
            int i = (int)Emotion.Happy;     // smile, smile with teeth, crooked to one side and to the other, open smile
            quietIn[i] = new[] { P(.45f, 0, 0), P(.45f, 0, 1), P(.4f, 1, .1f), P(.45f, .25f, 0), P(.4f, 1, .9f) };
            quietOut[i] = new[] { P(.45f, 0, 0), P(.5f, 0, 1), P(.3f, 0, .5f), P(.5f, .4f, 0), P(.35f, .2f, 0) };
            talkIn[i] = new[] { P(.45f, 0, 0), P(.45f, 0, .7f), P(.3f, 0, .15f), P(.35f, 0, .4f), P(.4f, .1f, 0) };
            talkOut[i] = new[] { P(.45f, 0, 0), P(.45f, 0, .7f), P(.3f, 0, .5f), P(.4f, .1f, 0), P(.3f, 0, 0) };
            wideIn[i] = new[] { P(.5f, .5f, 0), P(.5f, 0, 1), P(.5f, 1, .5f) };
            wideOut[i] = new[] { P(.5f, 1, 0), P(.5f, 0, 1), P(.8f, 1, 0) };

            i = (int)Emotion.Excited;       // always an open mouth, but only wide in the first moment
            quietIn[i] = new[] { P(.55f, .5f, 0), P(.5f, 1, .5f), P(.55f, .35f, 0), P(.75f, 0, .5f) };
            quietOut[i] = new[] { P(.5f, 1, 0), P(.7f, 1, 0), P(.5f, .7f, 0), P(.75f, 0, .6f) };
            talkIn[i] = new[] { P(.5f, 0, 1), P(.5f, .12f, .3f), P(.45f, 0, .7f), P(.5f, 0, .85f) };
            talkOut[i] = new[] { P(.5f, 0, 1), P(.5f, .15f, .2f), P(.45f, 0, .7f), P(.5f, 0, .85f) };
            wideIn[i] = new[] { P(1, .4f, 0), P(1, 1, 1), P(1, 0, 1) };
            wideOut[i] = new[] { P(1, 1, 1), P(1, 1, 0), P(1, 0, 1) };

            i = (int)Emotion.Relieved;      // small smiles
            quietIn[i] = new[] { P(.25f, 0, 0), P(.3f, 0, .5f), P(.22f, 1, .1f), P(.22f, 1, .9f) };
            talkIn[i] = new[] { P(.25f, 0, 0), P(.3f, 0, .5f), P(.2f, 0, .2f), P(.35f, 0, .2f) };
            quietOut[i] = new[] { P(.25f, 0, 0), P(.35f, 0, .6f), P(.3f, .2f, 0), P(.2f, 0, 1) };

            i = (int)Emotion.Doubtful;      // crooked. Outside there is no crooked one. A straight mouth is for bored
            quietIn[i] = new[] { P(.4f, 1, .1f), P(.4f, 1, .9f), P(.28f, 1, .1f) };
            talkIn[i] = new[] { P(.12f, 0, 0), P(-.05f, 0, .4f), P(-.15f, 0, 0) };
            quietOut[i] = new[] { P(.2f, 0, 0), P(-.2f, 1, 1), P(.14f, 0, .5f) };
            talkOut[i] = new[] { P(.12f, 0, 0), P(-.05f, 0, 0), P(-.15f, 0, 0) };

            i = (int)Emotion.Focused;       // straight or a slight grin. A mood shows about half of it
            quietIn[i] = new[] { P(0, 0, 0), P(.28f, 0, 0), P(.06f, 0, 0), P(.32f, 0, .5f) };
            quietOut[i] = new[] { P(0, 0, 0), P(.28f, 0, 0), P(.06f, 0, 0), P(.32f, 0, .5f) };

            i = (int)Emotion.Bored;         // almost straight. Corners that hang far down look angry
            quietIn[i] = new[] { P(-.12f, 0, 0), P(0, 0, 0), P(-.08f, 0, .4f) };
            quietOut[i] = new[] { P(-.2f, 0, 0), P(0, 0, 0), P(-.1f, 0, 0) };

            i = (int)Emotion.Worried;
            quietIn[i] = new[] { P(-.33f, .5f, 1), P(-.36f, .4f, .5f), P(-.48f, .5f, 1), P(-.24f, .5f, .8f) };
            quietOut[i] = new[] { P(-.5f, 1, 0), P(-.45f, 0, 1), P(-.6f, 1, .3f), P(-.3f, 1, 0) };
            talkIn[i] = new[] { P(-.33f, .5f, 1), P(-.36f, .4f, .5f), P(-.4f, .5f, 1), P(-.24f, .5f, .8f) };
            talkOut[i] = new[] { P(-.5f, 1, 0), P(-.4f, 0, 1), P(-.45f, 1, .3f), P(-.3f, 1, 0) };

            i = (int)Emotion.Scared;
            quietIn[i] = new[] { P(-.5f, 0, 1), P(-.55f, .5f, 0), P(-.6f, .5f, 1) };
            quietOut[i] = new[] { P(-.55f, 0, 0), P(-.65f, 1, 0), P(-.6f, 0, .5f) };
            talkIn[i] = new[] { P(-.5f, 0, 1), P(-.5f, .5f, 0), P(-.45f, .5f, 1) };
            talkOut[i] = new[] { P(-.55f, 0, 0), P(-.5f, 1, 0), P(-.5f, 0, .5f) };
            wideIn[i] = new[] { P(-1, 0, 0), P(-1, .5f, 1), P(-1, 0, 1) };
            wideOut[i] = new[] { P(-1, 0, 0), P(-1, 0, .5f), P(-1, 1, 0) };

            i = (int)Emotion.Sad;
            quietIn[i] = new[] { P(-.3f, 0, 1), P(-.28f, 0, .5f), P(-.2f, 0, 1) };
            quietOut[i] = new[] { P(-.5f, 0, 0), P(-.45f, .5f, .5f), P(-.33f, 0, 0) };

            i = (int)Emotion.Angry;
            quietIn[i] = new[] { P(-.36f, .5f, .9f), P(-.4f, .5f, .2f), P(-.32f, .3f, .6f) };
            quietOut[i] = new[] { P(-.5f, 1, 0), P(-.5f, 0, 1), P(-.45f, .5f, .6f) };
            wideIn[i] = new[] { P(-.5f, .5f, 0), P(-.6f, .5f, .9f), P(-.45f, .4f, .4f) };
            wideOut[i] = new[] { P(-.6f, 0, 1), P(-.65f, 1, 0), P(-.55f, .5f, .6f) };
        }
    }
}
