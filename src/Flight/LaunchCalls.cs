// When the crew calls the steps of a rocket launch: clear of the tower, Mach 1, past max Q and out of the atmosphere.
// Pure C#, no Unity or KSP, so the offline tests can fly it. Only a launch from the pad counts. The limits are reasoned
// starting values, not tuned in the game.
using System;

namespace Lonapse
{
    public enum LaunchCall { None, Clear, Mach, MaxQ, Space }

    /// <summary>One moment of the launch. Meters, m/s and kPa.</summary>
    public struct LaunchInput
    {
        public bool onPad;
        public double height, alt, atmDepth;
        public double vs, mach, q;
    }

    public sealed class LaunchCalls
    {
        public const double ClearHeight = 100;   // m above the height on the pad
        public const double MinMaxQ = 6;         // kPa, a lower peak is too gentle to talk about
        public const double PastPeak = 0.92;     // of the highest pressure, held for PeakTime
        public const double PeakTime = 1.5;
        public const double LeaveTime = 12;      // s after the liftoff without small talk, also when the rocket is slow

        private bool armed, clear, mach, maxQ;
        private double padHeight, flown, peak, below, falling;

        /// <summary>The rocket has just left the pad.</summary>
        public bool Leaving { get { return armed && flown > 0 && !clear && flown < LeaveTime; } }

        public void Reset()
        {
            armed = clear = mach = maxQ = false;
            padHeight = flown = peak = below = falling = 0;
        }

        public LaunchCall Update(LaunchInput i, double dt)
        {
            if (!(dt > 0) || double.IsNaN(i.height) || double.IsNaN(i.vs) || double.IsNaN(i.q) || double.IsNaN(i.mach)) return LaunchCall.None;
            if (i.onPad)
            {
                Reset();
                armed = true;
                padHeight = i.height;
                return LaunchCall.None;
            }
            if (!armed) return LaunchCall.None;
            flown += dt;
            // it comes down again, nothing to count off anymore
            falling = i.vs < -5 ? falling + dt : 0;
            if (falling > 3 || flown > 1200) { Reset(); return LaunchCall.None; }

            peak = Math.Max(peak, i.q);
            below = peak >= MinMaxQ && i.q < peak * PastPeak ? below + dt : 0;
            if (!clear && i.vs > 5 && i.height - padHeight > ClearHeight) { clear = true; return LaunchCall.Clear; }
            if (i.atmDepth > 0 && i.alt >= i.atmDepth) { Reset(); return LaunchCall.Space; }
            if (!mach && i.mach >= 1.02 && i.vs > 0) { mach = true; return LaunchCall.Mach; }
            // throttling down before Mach 1 also lowers the pressure, the real peak comes later
            if (!maxQ && mach && below >= PeakTime && i.vs > 0) { maxQ = true; return LaunchCall.MaxQ; }
            return LaunchCall.None;
        }

        /// <summary>The phrase event of a call.</summary>
        public static string Event(LaunchCall c)
        {
            switch (c)
            {
                case LaunchCall.Clear: return "rocket_clear";
                case LaunchCall.Mach: return "rocket_mach";
                case LaunchCall.MaxQ: return "rocket_maxq";
                case LaunchCall.Space: return "rocket_space";
                default: return null;
            }
        }

        /// <summary>Seconds a call may wait for free air.</summary>
        public static float MaxWait(LaunchCall c) { return c == LaunchCall.Space ? 20f : c == LaunchCall.Clear ? 5f : 7f; }
    }
}
