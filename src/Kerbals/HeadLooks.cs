// While a kerbal shows a feeling we keep the Animator out of its idle state and hold the numbers that pick the head pose, so
// nothing else moves the head. Without this it stays in one pose for as long as the feeling lasts.
// Pure maths, so the offline tests can check it.
using System;

namespace Lonapse
{
    /// <summary>Small looks around on top of the held head pose, in degrees.</summary>
    public sealed class HeadLooks
    {
        public const float MaxYaw = 14f, MaxNod = 5f, MinTurn = 6f;
        public const float ShortWait = 2.5f, LongWait = 7f;
        const float Pull = 4f, Top = 35f;

        readonly Random random;
        float toYaw, toNod, wait, speed;

        public float Yaw { get; private set; }
        public float Nod { get; private set; }
        /// <summary>The head turned enough this frame to be worth a new portrait.</summary>
        public bool Moving { get; private set; }

        public HeadLooks(string name)
        {
            random = new Random((int)(StableHash.Hash(name, 74) & 0x7fffffff));
            wait = Wait();
        }

        float Wait() { return ShortWait + (LongWait - ShortWait) * (float)random.NextDouble(); }

        /// <summary>size is how far they look, 0..1. When it is off the head goes back to the pose under it.</summary>
        public void Update(bool on, float size, float dt)
        {
            Moving = false;
            if (!(dt > 0f)) return;
            if (!on) { toYaw = toNod = 0f; wait = Math.Max(wait, 1f); }
            else if ((wait -= dt) <= 0f)
            {
                wait = Wait();
                // always far enough from where it looks now, or it would still seem stuck
                float yaw = (float)random.NextDouble() * 2f * (MaxYaw - MinTurn) - (MaxYaw - MinTurn);
                yaw += yaw >= toYaw / Math.Max(0.1f, size) ? MinTurn : -MinTurn;
                toYaw = yaw * size;
                toNod = ((float)random.NextDouble() * 2f - 1f) * MaxNod * size;
            }
            float dy = toYaw - Yaw, dn = toNod - Nod, far = (float)Math.Sqrt(dy * dy + dn * dn);
            if (far < 0.02f) { Yaw = toYaw; Nod = toNod; speed = 0f; return; }
            float step = FaceMath.HeadStep(far, ref speed, dt, Pull, Top);
            Yaw += dy * step / far;
            Nod += dn * step / far;
            Moving = far > 0.3f;
        }

        public void Reset() { Yaw = Nod = toYaw = toNod = speed = 0f; Moving = false; }
    }
}
