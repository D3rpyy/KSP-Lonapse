// Where the eyelids of a kerbal are: screams, passing out, high G, sorrow and normal blinks.
// Pure maths, so the offline tests can check it. Eyelids puts it on the model and FaceDriver feeds it.
using System;

namespace Lonapse
{
    public struct LidInput
    {
        public bool outCold;            // passed out from the G force, or comatose
        public Scream scream;
        public float screamW;           // 0..1, how much of the scream shows on the face
        public float gStrain;           // 0..1
        public float stress, tenseAt, panicAt;
        public bool badass, somber;
        public float stupidity;
        public bool flinch;             // a sudden jolt this frame
        public bool cue;                // a moment to blink: a line ended or the head starts to turn
        public float rest;              // 0..1, how far the lids hang in a calm face. 0 is the stock look
    }

    /// <summary>The lids of one kerbal. 0 is open and out of sight, 1 is shut.</summary>
    public sealed class LidState
    {
        // degrees around the side axis of the eye. Both edges end up below the middle, where the lids meet
        public const float OpenUp = -80f, OpenLow = 80f, ShutUp = 22f, ShutLow = 18f;
        /// <summary>Squeezed: the lower lid comes up too. That is why low can go over 1.</summary>
        public const float SqueezeUp = 0.89f, SqueezeLow = 1.21f;
        public const float CloseTime = 0.07f, HoldTime = 0.04f, OpenTime = 0.12f;
        public const float BlinkTime = CloseTime + HoldTime + OpenTime;
        const float MinGap = 2.5f, MaxGap = 6.5f, LagTime = 0.07f;

        readonly Random rng;
        float up, low;                  // the pose without the blink
        float blinkT = -1f, nextIn, sinceBlink = 10f;
        float lag;
        bool again;
        Scream last;
        bool wasOut;

        public LidState(int seed)
        {
            rng = new Random(seed);
            nextIn = 0.5f + (float)rng.NextDouble() * MaxGap;
        }

        public bool Blinking { get { return blinkT >= 0f; } }

        public void Blink()
        {
            if (blinkT >= 0f) return;
            blinkT = 0f;
            sinceBlink = 0f;
        }

        public void Update(LidInput i, float dt)
        {
            if (float.IsNaN(dt) || dt <= 0f) return;
            float tu, tl;
            Target(i, out tu, out tl);
            float speed = i.outCold ? 4f : wasOut ? 3f : i.scream != Scream.None ? 25f : 10f;
            up = Follow(up, tu, dt, speed);
            low = Follow(low, tl, dt, speed);
            if (!i.outCold && Math.Abs(up - tu) < 0.05f) wasOut = false;
            if (i.outCold) wasOut = true;

            bool held = i.outCold || (ScreamPose.IsScream(i.scream) && i.screamW > 0.3f);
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
                    again = !again && rng.NextDouble() < 0.12;
                }
                if (blinkT >= 0f)
                {
                    blinkT += dt;
                    if (blinkT >= BlinkTime + lag) { blinkT = -1f; nextIn = again ? 0.1f : Gap(i); }
                }
            }
            last = i.scream;
        }

        /// <summary>Seconds to the next blink. Fear makes it faster and sorrow slower.</summary>
        float Gap(LidInput i)
        {
            float g = MinGap + (float)rng.NextDouble() * (MaxGap - MinGap);
            if (i.scream == Scream.Whimper) return g * 0.2f;
            if (i.somber) g *= 1.6f;
            return g * (1f - 0.55f * Fear(i));
        }

        static float Fear(LidInput i)
        {
            float span = Math.Max(0.01f, i.panicAt - i.tenseAt);
            return Clamp01((i.stress - i.tenseAt) / span);
        }

        /// <summary>The pose the lids go to. Passing out wins, then the scream. The rest takes the more closed one.</summary>
        public static void Target(LidInput i, out float up, out float low)
        {
            if (i.outCold) { up = low = 1f; return; }
            // fear opens the eyes, so there the resting lids disappear
            float rest = Clamp01(i.rest) * (i.badass ? 1.4f : 1f) * (1f - Fear(i));
            up = Math.Min(0.7f, 0.6f * rest);
            low = 0.25f * Clamp01(rest);
            if (i.somber) { up = Math.Max(up, 0.45f); low = Math.Max(low, 0.1f); }
            float g = Clamp01(i.gStrain);
            up = Math.Max(up, 0.76f * g);
            low = Math.Max(low, 0.82f * g);

            float w = Clamp01(i.screamW), su, sl;
            if (i.scream == Scream.None || w <= 0f) return;
            switch (i.scream)
            {
                case Scream.Impact: su = SqueezeUp; sl = SqueezeLow; break;
                case Scream.Whimper: su = 0.62f; sl = 0.5f; break;
                default: su = sl = 0f; break;   // wide open
            }
            up += (su - up) * w;
            low += (sl - low) * w;
        }

        /// <summary>Closure with the blink on top. eye 1 lags a little behind with a kerbal who is not the brightest.</summary>
        public float Up(int eye) { return Math.Max(up, Curve(eye)); }
        public float Low(int eye) { return Math.Max(low, Curve(eye)); }

        float Curve(int eye) { return blinkT < 0f ? 0f : BlinkCurve(blinkT - (eye == 1 ? lag : 0f)); }

        public static float BlinkCurve(float t)
        {
            if (t <= 0f || t >= BlinkTime) return 0f;
            if (t < CloseTime) return Smooth(t / CloseTime);
            t -= CloseTime;
            return t < HoldTime ? 1f : 1f - Smooth((t - HoldTime) / OpenTime);
        }

        public static float UpAngle(float closed) { return OpenUp + (ShutUp - OpenUp) * closed; }
        public static float LowAngle(float closed) { return OpenLow + (ShutLow - OpenLow) * closed; }

        static float Follow(float v, float to, float dt, float speed)
        {
            v += (to - v) * (1f - (float)Math.Exp(-dt * speed));
            return Math.Abs(v - to) < 0.002f ? to : v;
        }

        static float Smooth(float x) { x = Clamp01(x); return x * x * (3f - 2f * x); }
        static float Clamp01(float x) { return !(x > 0f) ? 0f : x > 1f ? 1f : x; }
    }
}
