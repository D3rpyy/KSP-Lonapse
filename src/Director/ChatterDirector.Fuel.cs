// The talk about fuel that the player pumps to another tank. PumpWatch notices it. The lines are the events refuel_open,
// refuel_done and tanks_move in Phrases/Crew/readout.tsv and Phrases/Probe/readout.tsv.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lonapse
{
    public partial class ChatterDirector
    {
        const float FuelLook = 0.5f;      // s between two looks at the tanks
        const float PumpMaxWait = 20f;    // s the talk waits for free air

        readonly PumpWatch pumpWatch = new PumpWatch();
        readonly List<PartResource> tankParts = new List<PartResource>();
        readonly List<int> tankShips = new List<int>();
        readonly List<FuelTank> tankList = new List<FuelTank>();
        Vessel fuelVessel;
        int fuelParts;
        float fuelLookAt = -1f, fuelTalkAt = -1f;
        double fuelLookUt;
        string fuelTalk;

        /// <summary>Every frame, after FlightTalkTick.</summary>
        void FuelTick(bool hold)
        {
            Vessel v = ActiveVessel;
            if (!host.settings.fuelTalk || v == null || host.evaMode || v.isEVA || AftermathOn || InWreck(v)) { fuelVessel = null; fuelTalk = null; return; }
            if (!ReferenceEquals(v, fuelVessel)) { fuelVessel = v; pumpWatch.Reset(); fuelParts = -1; fuelTalk = null; fuelLookAt = -1f; }
            if (clock - fuelLookAt >= FuelLook || clock < fuelLookAt)
            {
                float real = fuelLookAt < 0f ? 0f : clock - fuelLookAt;
                fuelLookAt = clock;
                try { LookAtTanks(v, real); }
                catch (Exception e) { pumpWatch.NewParts(); Log.Exception("LookAtTanks", e); }
            }
            if (fuelTalk == null) return;
            if (clock - fuelTalkAt > PumpMaxWait) { Log.Info("The talk about fuel dropped, no free air: " + fuelTalk); fuelTalk = null; return; }
            if (fuelTalk == "refuel_done" && pumpWatch.Flows) { fuelTalk = null; return; }   // it goes on after all
            if (hold || host.railsWarp || ReadoutHold || burnNear || FlightOnly || CriticalNow || !TakeoffAirFree || RadioAudible || airEventPrio != 0
                || pendingEvents.Count > 0 || readTalk != null || readUrgent != null || readRendering > 0) return;
            string ev = fuelTalk;
            fuelTalk = null;
            ReadWay way = TalkWay();
            if (way != ReadWay.None) SayEvent(ev, way);
        }

        void LookAtTanks(Vessel v, float real)
        {
            if (v.parts.Count != fuelParts)
            {
                fuelParts = v.parts.Count;
                FlightSampler.FuelTanks(v, tankParts, tankShips);
                pumpWatch.NewParts();
            }
            tankList.Clear();
            for (int k = 0; k < tankParts.Count; k++)
            {
                PartResource r = tankParts[k];
                tankList.Add(new FuelTank { resource = r.info.id, ship = tankShips[k], amount = r.amount, max = r.maxAmount });
            }
            double ut = Planetarium.GetUniversalTime(), game = ut - fuelLookUt;
            fuelLookUt = ut;
            PumpMoment m = pumpWatch.Update(tankList, real, game);
            if (m == PumpMoment.None) return;
            fuelTalk = m == PumpMoment.Refuel ? "refuel_open" : m == PumpMoment.Done ? "refuel_done" : "tanks_move";
            fuelTalkAt = clock;
            Log.Info("Fuel: " + (m == PumpMoment.Refuel ? "it goes from one docked ship to the other" : m == PumpMoment.Done ? "the refueling stopped" : "it goes to another tank of the ship"));
        }
    }
}
