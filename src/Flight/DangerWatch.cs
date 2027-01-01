namespace Lonapse
{
    /// <summary>What DangerWatch looks at. The parts are the stress components, 0 to 1.</summary>
    public struct DangerInput
    {
        public bool valid, landed, engineOut, panic;
        public float ground, spin, heat, fuelFear;
        public double vs;
    }

    /// <summary>
    /// Tells real danger from a rough ride. In danger nobody jokes, small news waits, and the worst problem is talked
    /// about first. A normal launch, entry or landing stays below these limits.
    /// </summary>
    public sealed class DangerWatch
    {
        public const float GroundOn = 0.6f, SpinOn = 0.25f, HeatOn = 0.6f;   // this spin is about 130 degrees per second
        // once in danger, a problem has to get clearly smaller before it is over
        public const float OffShare = 0.6f;
        public const float StartTime = 0.5f;   // a short peak is no danger
        public const float HoldTime = 6f;      // no joke in the first seconds after it
        public const double FallSpeed = -10;   // a dead engine is only a danger on the way down

        public bool On { get; private set; }
        /// <summary>The worst problem, null when there is none or when somebody only panics.</summary>
        public string Cause { get; private set; }

        /// <summary>s that the worst problem has been the same one.</summary>
        public float CauseTime { get; private set; }
        /// <summary>The ship spins out of control, or did a few seconds ago.</summary>
        public bool Spins { get { return On && last == "spin"; } }

        float since, calm;
        string last;

        public void Reset() { On = false; Cause = last = null; since = calm = CauseTime = 0f; }

        /// <summary>The problem that kills first goes first: the ground, then a spin (it has to stop before anything else
        /// can be fixed), then heat, a dead engine and the fuel.</summary>
        public static string Worst(DangerInput i, bool on)
        {
            float k = on ? OffShare : 1f;
            if (i.ground >= GroundOn * k) return "ground";
            if (i.spin >= SpinOn * k) return "spin";
            if (i.heat >= HeatOn * k) return "heat";
            if (i.engineOut && i.vs < FallSpeed) return "engine_out";
            if (i.fuelFear > 0f) return "fuel";
            return null;
        }

        /// <summary>Every frame. True in the frame the danger starts.</summary>
        public bool Update(DangerInput i, float dt)
        {
            // on the ground it is over at once, so the relief can be heard
            if (!i.valid || i.landed) { Reset(); return false; }
            string was = Cause;
            Cause = Worst(i, On);
            CauseTime = Cause == was ? CauseTime + dt : 0f;
            if (Cause != null) last = Cause;
            if (Cause != null || i.panic)
            {
                calm = 0f;
                since += dt;
                if (On || since < StartTime) return false;
                On = true;
                return true;
            }
            since = 0f;
            if (On && (calm += dt) >= HoldTime) On = false;
            return false;
        }
    }
}
