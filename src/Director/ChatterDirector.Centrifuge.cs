// The talk about a spin that makes gravity. CentrifugeReader sees it and SpinPace decides how much is said about it.
// The lines are the events spin_* in Phrases/Crew/voyage.tsv and probe_spin_* in Phrases/Probe/events.tsv. A crew in the hub floats and
// only sees the spin, so they have their own lines in spin_hub_*.
using System;
using System.Collections.Generic;

namespace Lonapse
{
    public partial class ChatterDirector
    {
        const float SpinWait = 45f;     // s for free air

        readonly SpinPace spinPace = new SpinPace();
        Vessel spinVessel;
        SpinMoment spinMoment;
        float spinAt;
        bool spinWasOn;

        string SpinEventOf(SpinMoment m)
        {
            return SpinEvent(m == SpinMoment.Up ? "up" : m == SpinMoment.Steady ? "steady" : "down");
        }

        /// <summary>A probe has no hub: its own core or an empty cabin is measured.</summary>
        string SpinEvent(string what)
        {
            Vessel v = ActiveVessel;
            bool hub = !host.spin.Felt && v != null && v.GetCrewCount() > 0;
            return (hub ? "spin_hub_" : "spin_") + what;
        }

        void SpinValues(Dictionary<string, double> nums)
        {
            CentrifugeWatch w = host.spin != null ? host.spin.watch : null;
            nums["spin_kind"] = w != null ? (int)w.Kind : 0;
            if (w != null && w.On && host.spin.Felt) nums["spin_g"] = Math.Round(w.G, 1);
            nums["hot_cabin"] = HeatFelt ? 1 : 0;
        }

        /// <summary>The crew feels the heat: it is their own cabin, or the air that heats the whole ship. A hot engine or reactor is only a number.</summary>
        bool HeatFelt
        {
            get
            {
                FlightSample s = host.sample;
                return s.heatCabin || s.atmDensity > 0 && s.mach > 2 || PacingRules.AirHot(host.stress.plasma);
            }
        }

        /// <summary>Every frame. hold: something else has the air.</summary>
        void SpinTick(bool hold)
        {
            CentrifugeReader r = host.spin;
            Vessel v = ActiveVessel;
            if (r == null || v == null) return;
            if (!ReferenceEquals(v, spinVessel)) { spinVessel = v; spinPace.Reset(); spinMoment = SpinMoment.None; spinWasOn = false; }
            bool mute = !host.settings.spinTalk || host.railsWarp || host.evaMode || AftermathOn || Somber;
            while (r.Moments.Count > 0)
            {
                SpinMoment m = r.Moments.Dequeue();
                if (mute) Log.Info("Centrifuge talk: " + SpinEventOf(m) + " dropped, no talk about it now");
                else if (spinPace.Free(m, clock)) { spinMoment = m; spinAt = clock; }
            }
            bool on = r.watch.On;
            if (on && !spinWasOn) spinPace.Begin(clock);
            if (!on && spinWasOn) spinPace.End(clock);
            spinWasOn = on;
            if (mute) { spinMoment = SpinMoment.None; return; }
            // it changed while the words waited
            if (spinMoment == SpinMoment.Steady && !on || spinMoment == SpinMoment.Down && on) spinMoment = SpinMoment.None;
            bool free = !hold && TakeoffAirFree && !RadioAudible && airEventPrio == 0;
            if (spinMoment == SpinMoment.None)
            {
                if (!free || !on || !spinPace.TalkDue(clock) || danger.On || CriticalNow || host.stress.stress > Tu.intercomMaxStress) return;
                bool said = SayRover(SpinEvent("talk"), false);
                spinPace.Talked(clock, rng.NextDouble());
                if (said) holdoff = Math.Max(holdoff, 8f);
                return;
            }
            if (clock - spinAt > SpinWait)
            {
                Log.Info("Centrifuge talk: " + SpinEventOf(spinMoment) + " dropped, no free air");
                spinMoment = SpinMoment.None;
                return;
            }
            holdoff = Math.Max(holdoff, 0.5f);
            if (!free) return;
            rtNumbersAt = -100f;
            if (!SayRover(SpinEventOf(spinMoment), rng.NextDouble() < 0.6)) return;
            rtNumbersAt = -100f;
            spinPace.Spoke(spinMoment, clock);
            spinMoment = SpinMoment.None;
            holdoff = Math.Max(holdoff, 6f);
        }
    }
}
