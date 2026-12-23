// Looks for slow frames and how much of them is Lonapse, so the log can tell whether a stutter is ours. Pure C#.
using System;
using System.Diagnostics;

namespace Lonapse
{
    public static class FrameWatch
    {
        public const double Slow = 50, Every = 15;   // ms, s between two lines in the log

        static double ours, clock, saidAt = -Every, worst, worstOurs, mostOurs;
        static int slow, lastGc, gcs;

        public static long Begin() { return Stopwatch.GetTimestamp(); }
        public static void End(long begin) { Add((Stopwatch.GetTimestamp() - begin) * 1000.0 / Stopwatch.Frequency); }
        public static void Add(double ms) { ours += ms; }

        /// <summary>Once per frame, before any work of Lonapse. ms: how long the last frame took. gc: garbage collections so
        /// far. count: false in a loading screen or a pause, those are slow anyway. Returns a line for the log or null.</summary>
        public static string Frame(double ms, int gc, bool count)
        {
            double mine = ours;
            bool collected = gc != lastGc;
            ours = 0;
            lastGc = gc;
            clock += ms / 1000;
            if (!count) return null;
            mostOurs = Math.Max(mostOurs, mine);
            if (ms >= Slow)
            {
                slow++;
                if (collected) gcs++;
                if (ms > worst) { worst = ms; worstOurs = mine; }
            }
            if (slow == 0 || clock - saidAt < Every) return null;
            string line = "Slow frames: " + slow + " over " + Slow + " ms, the worst " + worst.ToString("0") + " ms with " + worstOurs.ToString("0.0")
                          + " ms of Lonapse, " + gcs + " with a garbage collection. Most of Lonapse in one frame: " + mostOurs.ToString("0.0") + " ms";
            saidAt = clock;
            slow = gcs = 0;
            worst = worstOurs = mostOurs = 0;
            return line;
        }
    }
}
