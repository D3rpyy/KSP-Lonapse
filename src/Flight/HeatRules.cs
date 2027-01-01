// How worrying the heat of one part is. Pure C#, no Unity or KSP, so the offline tests can drive it.
using System;

namespace Lonapse
{
    public static class HeatRules
    {
        public const double Doomed = 30;        // s to the limit that are a real danger
        public const float DoomedFear = 0.6f;   // the same as DangerWatch.HeatOn
        // a part that stays hot is no news: an engine or a reactor is made for it, the cabin is not
        public const float SteadyCabin = 0.5f, SteadyPart = 0.3f;
        const double SlowestRise = 0.0005;      // of the limit per second, less is noise

        /// <summary>Seconds until the part is at its limit, infinity when it does not get hotter.</summary>
        public static double TimeLeft(double ratio, double rise)
        {
            return rise > SlowestRise ? Math.Max(0, 1 - ratio) / rise : double.PositiveInfinity;
        }

        /// <summary>0 to 1. ratio: the temperature as a share of the limit. start and glow: where KSP shows its heat bar and lets the
        /// part glow red. high: from here it can go wrong any moment.</summary>
        public static float Fear(double ratio, double start, double glow, double high, double timeLeft, bool cabin)
        {
            if (double.IsNaN(ratio) || ratio < start) return 0f;
            if (ratio >= Math.Max(high, start)) return 1f;
            float x = DcMath.Ramp(ratio, start, high);
            if (ratio >= glow && timeLeft <= Doomed) return Math.Max(x, 1f - (1f - DoomedFear) * (float)(timeLeft / Doomed));
            return Math.Min(x, cabin ? SteadyCabin : SteadyPart);
        }
    }
}
