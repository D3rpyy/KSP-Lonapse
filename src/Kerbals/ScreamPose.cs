// How a kerbal looks while the scream, gasp or whimper sounds: the face, how far the jaw goes and what the head and arms do.
// Pure maths, so the offline tests can check it. FaceDriver and MouthDriver put it on the bones.
using System;

namespace Lonapse
{
    public static class ScreamPose
    {
        public const float MaxJaw = 1.5f;       // times the jaw of normal speech (mouthOpenDeg)
        public const float Rise = 0.08f, Fall = 0.35f;   // s

        public static bool IsScream(Scream k) { return k == Scream.Yelp || k == Scream.Spin || k == Scream.Fall || k == Scream.Impact; }

        /// <summary>A fall and the last second are one scream. The same movement goes on, only faster.</summary>
        public static bool Held(Scream k) { return k == Scream.Fall || k == Scream.Impact; }
        public static float Speed(Scream k) { return k == Scream.Impact ? 1.4f : 1f; }

        /// <summary>The face, -1 is full fear. It does not wait for the stress, that is often still low here.</summary>
        public static float Mood(Scream k, bool badass)
        {
            float m = IsScream(k) ? -1f : k == Scream.Gasp ? -0.8f : -0.6f;
            return badass ? m * 0.5f : m;
        }

        /// <summary>The jaw for a loudness of 0..1. A scream holds it wide open, a whimper hardly opens it.</summary>
        public static float Jaw(Scream k, float open)
        {
            if (float.IsNaN(open) || open <= 0f) return 0f;
            float j = IsScream(k) ? open * 2f : k == Scream.Gasp ? open * 1.4f : k == Scream.Whimper ? open * 0.5f : open;
            float most = IsScream(k) ? MaxJaw : k == Scream.Gasp ? 1.1f : 1f;
            return j > most ? most : j;
        }

        /// <summary>Degrees on top of the head turn, t seconds into the clip. nod: positive is down. seed keeps two
        /// kerbals from shaking in step.</summary>
        public static void Head(Scream k, float t, float seed, out float yaw, out float nod)
        {
            yaw = nod = 0f;
            if (float.IsNaN(t) || t < 0f) return;
            switch (k)
            {
                case Scream.Yelp:      // a jerk back, then it comes forward again
                    nod = -10f * Decay(t, 0.35f) + Wave(t, 9f, seed);
                    break;
                case Scream.Spin:      // thrown from side to side
                    yaw = 9f * Wave(t, 1.6f, seed) + 2f * Wave(t, 8f, seed);
                    nod = -5f + 4f * Wave(t, 2.1f, seed + 1.3f);
                    break;
                case Scream.Fall:
                    yaw = 4f * Wave(t, 2.6f, seed);
                    nod = -9f + 1.8f * Wave(t, 8f, seed);
                    break;
                case Scream.Impact:    // head back and shaking all over
                    yaw = 5f * Wave(t, 2.6f, seed);
                    nod = -11f + 2.2f * Wave(t, 8f, seed);
                    break;
                case Scream.Gasp:
                    nod = -7f * Decay(t, 0.5f);
                    break;
                case Scream.Whimper:   // the head goes down and trembles a little
                    yaw = 0.8f * Wave(t, 5f, seed);
                    nod = 7f + 0.9f * Wave(t, 7f, seed);
                    break;
            }
        }

        /// <summary>How much of the arm pose is used, 0..1. A gasp and a whimper leave the arms alone.</summary>
        public static float ArmAmount(Scream k, float t, bool badass)
        {
            if (!IsScream(k) || float.IsNaN(t) || t < 0f) return 0f;
            float a = k == Scream.Yelp ? Decay(t, 0.5f) : 1f;
            return badass ? a * 0.6f : a;
        }

        /// <summary>
        /// Where the upper arm and the forearm point, t seconds into the clip. x is away from the body, y is up and z is
        /// forward. The upper arm always stays well away from the body, because the helmet is big. The length does not matter.
        /// </summary>
        public static void Arm(Scream k, bool left, float t, float seed, out float ux, out float uy, out float uz,
                               out float fx, out float fy, out float fz)
        {
            float s = left ? seed : seed + 2.4f;   // the arms do not move in step
            switch (k)
            {
                case Scream.Spin:      // the arms swing out, one up while the other goes down
                    s = left ? seed : seed + (float)Math.PI;
                    ux = 1f; uy = 0.2f + 0.6f * Wave(t, 1.6f, s); uz = 0.25f;
                    fx = 0.8f; fy = 0.5f + 0.6f * Wave(t, 1.6f, s - 0.7f); fz = 0.35f;
                    break;
                case Scream.Yelp:      // thrown up once
                    ux = 0.85f; uy = 0.5f; uz = 0.4f;
                    fx = 0.3f; fy = 1f; fz = 0.4f + 0.1f * Wave(t, 6f, s);
                    break;
                default:               // up in the air and waving
                    ux = 0.85f; uy = 0.6f + 0.35f * Wave(t, 2.6f, s); uz = 0.25f + 0.3f * Wave(t, 2.1f, s + 1f);
                    fx = 0.35f + 0.45f * Wave(t, 3.1f, s + 0.5f); fy = 1f; fz = 0.25f + 0.35f * Wave(t, 2.7f, s + 2f);
                    break;
            }
        }

        /// <summary>
        /// How far an arm bone has to point away from the middle of the helmet, in degrees. toMiddle is the distance from its joint to that
        /// middle, length that of the bone with the hand, and radius that of the helmet with the thickness of the arm. 0: it can't reach.
        /// </summary>
        public static double ClearAngle(double toMiddle, double length, double radius)
        {
            if (!(toMiddle > 1e-6) || !(length > 1e-6) || !(radius > 0) || toMiddle >= length + radius) return 0;
            double cos;
            // a long bone touches the helmet halfway, a short one with its end. Both give the same angle where they meet
            if (toMiddle > radius && toMiddle * toMiddle - radius * radius <= length * length)
                cos = Math.Sqrt(toMiddle * toMiddle - radius * radius) / toMiddle;
            else
                cos = (toMiddle * toMiddle + length * length - radius * radius) / (2 * toMiddle * length);
            return Math.Acos(Math.Max(-1, Math.Min(1, cos))) * 180 / Math.PI;
        }

        static float Wave(float t, float hz, float seed) { return (float)Math.Sin(2 * Math.PI * hz * t + seed); }
        static float Decay(float t, float s) { return (float)Math.Exp(-t / s); }
    }
}
