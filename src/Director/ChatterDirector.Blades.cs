// The talk about a helicopter that lost a rotor blade. BladeWatch decides when, the lines are the events blade_lost in
// Phrases/Crew/readout.tsv and probe_blade_lost in Phrases/Probe/readout.tsv.
namespace Lonapse
{
    public partial class ChatterDirector
    {
        readonly BladeWatch bladeTalk = new BladeWatch();
        Vessel bladeVessel;

        /// <summary>Every frame. hold: something else has the air.</summary>
        void BladeTick(bool hold)
        {
            Vessel v = ActiveVessel;
            FlightSample s = host.sample;
            if (!ReferenceEquals(v, bladeVessel)) { bladeVessel = v; bladeTalk.Reset(); return; }
            if (v == null || !s.valid || !bladeTalk.TalkDue(s.bladesLost, clock)) return;
            // a ship that falls already has worse to talk about
            if (!s.heli || s.landed || !s.rotorCarries || fuelOut.Active || AftermathOn || Somber || host.railsWarp) { bladeTalk.Spoke(); return; }
            holdoff = System.Math.Max(holdoff, 0.5f);
            if (hold || airEventPrio > 0) return;
            ReadWay way = TalkWay();
            if (way == ReadWay.None) { bladeTalk.Spoke(); return; }
            if (way == ReadWay.Pair && ReadSignal) way = ReadWay.Control;    // the one who can send them down should know
            PreemptChatter(false);
            readTalk = null;
            rtNumbersAt = -100f;
            SayEvent("blade_lost", way);
            bladeTalk.Spoke();
            rtNumbersAt = -100f;
            holdoff = System.Math.Max(holdoff, 6f);
        }
    }
}
