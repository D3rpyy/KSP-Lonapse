// What the crew and Mission Control talk about after something bad: a wreck, a crew split over two pieces of it, or a
// dead kerbal. While it lasts these lines take the place of the normal chatter. Pure C#, no Unity or KSP, so the offline
// tests can drive it. ChatterDirector.Aftermath picks the scenes. The times are reasoned starting values.
using System;

namespace Lonapse
{
    public enum AftermathKind { None, Probe, Damage, Wreck, Loss }

    public sealed class Aftermath
    {
        public const int WreckParts = 3;          // fewer on the ground is a damaged craft (Damage)
        public const int ProbeWreckParts = 3;     // a probe has fewer parts to lose
        public const double ProbeTime = 120;      // and less to say
        public const double MinGap = 6;           // s, an exchange needs about that long itself
        public const double WreckTime = 240, FlyingWreckTime = 75, DamageTime = 90;

        /// <summary>The most exchanges about it, whatever the radio amount is. Crew chatter resumes once the last exchange clears.</summary>
        public static int Most(AftermathKind kind)
        {
            return kind == AftermathKind.Wreck ? 6 : kind == AftermathKind.Loss ? 5 : kind == AftermathKind.Probe ? 4 : 3;
        }

        public AftermathKind Kind { get; private set; }
        public bool Done { get { return Said >= Most(Kind); } }
        public bool CrewReady { get { return (Done || misses >= 3) && (CanCelebrate || Kind == AftermathKind.Loss); } }
        public bool CanCelebrate { get { return Kind == AftermathKind.Damage || Kind == AftermathKind.Wreck; } }
        public int Said { get; private set; }
        private double until, next;
        private int misses;

        public bool Active(double now) { return Kind != AftermathKind.None && now < until; }
        public bool Due(double now) { return Active(now) && !Done && now >= next; }

        /// <summary>The lost parts make it a wreck: many of them in a crash, or at least half of the craft in the air.</summary>
        public static bool IsWreck(int lost, int left, bool down, bool probe = false)
        {
            return lost >= (probe ? ProbeWreckParts : WreckParts) && (down || lost >= left);
        }

        /// <summary>A dead kerbal outweighs the wreck, and a wreck never ends the mourning.</summary>
        public void Start(AftermathKind kind, double now, double seconds, double firstIn, bool again = false)
        {
            if (kind == AftermathKind.None || !(seconds > 0)) return;
            if (Active(now) && kind < Kind) return;
            misses = 0;
            // when it gets worse they have a few more things to say, not the whole list again
            if (!Active(now)) { Said = 0; next = now + firstIn; }
            else if (kind != Kind || again) { Said = Math.Min(Said, Most(kind) - 3); next = now + firstIn; }
            until = Math.Max(Active(now) ? until : now, now + seconds);
            Kind = kind;
        }

        /// <summary>An exchange was queued. roll 0..1. After a wreck they come one after the other at first and get rare
        /// later. A death starts slower. The gap counts from the start of the exchange.</summary>
        /// rate is the radio amount. It counts half as much here (the square root), so a high amount still slows down.
        public void Spoke(double now, double roll, double rate = 1)
        {
            misses = 0;
            Said++;
            double gap = Said < 3 ? (Kind == AftermathKind.Loss ? 11 : 7.5) : Said < 4 ? 18 : Said < 5 ? 30 : 45;
            next = now + Math.Max(MinGap, gap / Math.Sqrt(rate > 0 ? rate : 1) * (0.8 + 0.5 * roll));
        }

        /// <summary>Nothing fits now, try again soon.</summary>
        public void Later(double now) { misses++; next = now + 5; }

        public void Stop() { Kind = AftermathKind.None; }
    }

    /// <summary>After a crash Mission Control or the tower asks at most once if anybody is still there. Once somebody answered there is
    /// nothing left to ask, so then only the other lines play.</summary>
    public sealed class RadioCheck
    {
        public const double Window = Aftermath.WreckTime;      // s, a second crash in that time is the same accident
        // the other lines that ask for an answer. Every scene with an id that starts with contact_ does
        static readonly string[] Asks = { "af_crash_01", "af_crash_09", "af_crash_13", "af_crash_16", "af_crash_26", "af_after_wreck_21", "af_after_loss_10",
                                          "pa_crash_01", "pa_crash_04", "pa_wreck_33" };
        double at = double.NegativeInfinity;

        public static bool Is(string scene)
        {
            return scene != null && (scene.StartsWith("contact_", StringComparison.Ordinal) || Array.IndexOf(Asks, scene) >= 0);
        }

        public bool Done(double now) { return now >= at && now - at < Window; }

        /// <summary>A scene is queued. answered: the crew or the probe says something in it.</summary>
        public void Queued(string ev, string scene, bool answered, double now)
        {
            if (Is(scene) || (answered && (ev == "crash" || ev == "probe_crash"))) at = now;
        }

        public void Reset() { at = double.NegativeInfinity; }
    }
}
