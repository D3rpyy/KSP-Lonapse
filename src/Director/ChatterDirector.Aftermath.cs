// After a crash or the death of a kerbal the normal chatter does not fit. Its place is taken by the events after_wreck,
// after_split and after_loss in Phrases/Crew/events.tsv, and for a probe by probe_wreck in Phrases/Probe/events.tsv. Aftermath decides when, this file picks who talks to whom.
using System;
using System.Collections.Generic;

namespace Lonapse
{
    public partial class ChatterDirector
    {
        readonly Aftermath aftermath = new Aftermath();
        readonly RadioCheck radioCheck = new RadioCheck();
        readonly HashSet<string> aftermathSaid = new HashSet<string>();
        readonly HashSet<string> aftermathCrew = new HashSet<string>();   // everyone of this flight, in any piece
        uint aftermathCraft;   // the craft that broke, every piece of it has the same number
        bool splitTurn;
        AirField wreckField;
        bool towerWreck;        // the tower had the air at the crash and stays with the crew
        float towerAt = -100f;  // when the tower last had the air of a flying plane

        uint wreckCraft;        // a wreck on the ground, also long after the aftermath
        readonly HashSet<string> wreckCrew = new HashSet<string>();

        /// <summary>The vessel is (a piece of) a craft that crashed, or a kerbal who climbed out of it. Nobody
        /// congratulates them on the landing. The rows with wreck=0 use it.</summary>
        bool InWreck(Vessel v)
        {
            if (wreckCraft == 0 || v == null) return false;
            try
            {
                if (!v.isEVA) return CraftOf(v) == wreckCraft;
                foreach (ProtoCrewMember m in v.RealCrew()) if (m != null && wreckCrew.Contains(m.name)) return true;
            }
            catch (Exception) { }
            return false;
        }

        /// <summary>What is left of the craft flies again, so its next landing counts.</summary>
        void ForgetWreck()
        {
            if (wreckCraft == 0) return;
            Vessel v = ActiveVessel;
            if (v == null || v.isEVA || v.LandedOrSplashed || FlightSampler.Height(v) < 100 || !InWreck(v)) return;
            wreckCraft = 0;
            Log.Info("Aftermath: the wreck flies again");
        }

        /// <summary>A wreck is no plane anymore, but the crew keeps talking to the tower that saw it happen.</summary>
        bool TowerStays(Vessel v)
        {
            if (!AftermathOn) towerWreck = false;
            return towerWreck && host.settings.towerRadio && DistanceTo(wreckField, v) < PlaneRadio.ZoneOut * TowerScale;
        }

        /// <summary>Something bad happened a short while ago: no normal chatter, jokes or reports.</summary>
        public bool AftermathOn { get { return aftermath.Active(clock) && host.probeMode == (aftermath.Kind == AftermathKind.Probe); } }

        /// <summary>From the events: the active vessel is a wreck. down: on the ground or in the water.</summary>
        public void StartWreck(bool down)
        {
            if (down) NoteCrash(ActiveVessel);
            if (down)
            {
                uint before = wreckCraft;
                wreckCraft = CraftOf(ActiveVessel);
                wreckCrew.Clear();
                if (host.events != null) host.events.crewLoss.CopyKnown(wreckCrew);
                NoteWreck(before);
            }
            if (host.probeMode)
            {
                float probeTime = (float)(down ? Aftermath.ProbeTime : Aftermath.FlyingWreckTime);
                StartAftermath(AftermathKind.Probe, probeTime);
                if (down) somberUntil = Math.Max(somberUntil, clock + probeTime);
                return;
            }
            StartAftermath(AftermathKind.Wreck, (float)(down ? Aftermath.WreckTime : Aftermath.FlyingWreckTime));
            // a wreck on the ground gets no tower calls, checklists or welcome home. One that still flies may need the tower
            if (down) somberUntil = Math.Max(somberUntil, clock + (float)Aftermath.WreckTime);
        }

        bool probeDamage;

        /// <summary>One or two parts broke off on the ground. They talk about that and not about their socks.</summary>
        public bool OnlyDamaged { get { return AftermathOn && (aftermath.Kind == AftermathKind.Damage || (aftermath.Kind == AftermathKind.Probe && probeDamage)); } }

        public void StartDamage()
        {
            if (AftermathOn) return;
            StartAftermath(host.probeMode ? AftermathKind.Probe : AftermathKind.Damage, (float)Aftermath.DamageTime, true);
        }

        void StartAftermath(AftermathKind kind, float seconds, bool damage = false)
        {
            if (host.probeMode != (kind == AftermathKind.Probe)) return;
            bool worse = probeDamage && !damage;
            probeDamage = damage && kind == AftermathKind.Probe;
            if (!AftermathOn || aftermath.Kind != kind || worse)
            {
                aftermathSaid.Clear();
                contactHeard = false;
            }
            aftermath.Start(kind, clock, seconds, kind == AftermathKind.Wreck ? U(4f, 6f) : U(7f, 10f), worse);
            // the plane can lose its wings, and with them the tower, a moment before this
            if (!towerWreck) wreckField = talkField;
            towerWreck |= kind != AftermathKind.Probe && (RuntimeDelivery.TowerOnAir || clock - towerAt < 10f);
            aftermathCrew.Clear();
            if (host.events != null) host.events.crewLoss.CopyKnown(aftermathCrew);
            aftermathCraft = CraftOf(ActiveVessel);
            splitTurn = true;
            if (HasChatItems() && !chatStarted) DropChat("aftermath");
            Log.Info("Aftermath: " + aftermath.Kind + " for " + seconds.ToString("0") + " s");
        }

        static uint CraftOf(Vessel v)
        {
            try { return v != null && v.rootPart != null ? v.rootPart.missionID : 0; }
            catch (Exception) { return 0; }
        }

        /// <summary>Vessel switch. Another piece of the wreck or a kerbal who climbed out keeps the aftermath, a ship
        /// with other kerbals has nothing to do with it.</summary>
        void AftermathVesselChanged()
        {
            if (!aftermath.Active(clock)) { radioCheck.Reset(); return; }
            try
            {
                Vessel v = FlightGlobals.ActiveVessel;
                if (aftermath.Kind == AftermathKind.Probe && aftermathCraft != 0 && CraftOf(v) == aftermathCraft) return;
                if (v != null)
                    foreach (ProtoCrewMember m in v.RealCrew())
                        if (m != null && aftermathCrew.Contains(m.name)) return;
            }
            catch (Exception e) { Log.Exception("AftermathVesselChanged", e); }
            if (aftermath.Kind != AftermathKind.Loss) somberUntil = -1f;
            aftermath.Stop();
            radioCheck.Reset();
            Log.Info("Aftermath: ended, another vessel");
        }

        /// <summary>Every frame. hold: something else has the air.</summary>
        void AftermathTick(bool hold)
        {
            ForgetWreck();
            if (!hold && !MaydayWaits && AftermathOn && aftermath.CrewReady && TakeoffAirFree && !RadioAudible &&
                airEventPrio == 0 && pendingEvents.Count == 0 && !ScreamOnAir)
            {
                bool reliefDue = aftermath.CanCelebrate && (host.sample.landed || (ActiveVessel != null && ActiveVessel.LandedOrSplashed));
                aftermath.Stop();
                somberUntil = -1f;
                if (reliefDue && !strand.Busy)
                    ReliefLine(true);
                Log.Info("Aftermath: survivors resume chatter");
                return;
            }
            // A stranded probe can move on to the rescue calls.
            if (strand.Busy && AftermathOn && aftermath.Kind == AftermathKind.Probe && aftermath.Done && TakeoffAirFree)
            {
                aftermath.Stop();
                somberUntil = -1f;
                Log.Info("Aftermath: on to the rescue");
            }
            if (hold || !AftermathOn || !aftermath.Due(clock)) return;
            if (!host.CanStartAudio || radioSilent || !TakeoffAirFree || airEventPrio > 0 || pendingEvents.Count > 0) return;
            if (AftermathLine())
            {
                aftermath.Spoke(clock, rng.NextDouble(), RadioRate);
                if (aftermath.Done) Log.Info("Aftermath: " + aftermath.Said + " exchanges, that is enough");
            }
            else aftermath.Later(clock);
        }

        Guid acknowledgedCraft;
        float acknowledgedAt = -1000f;
        bool contactHeard;

        // Only a survivor actually heard on the radio can unlock the follow-up.
        void HeardSurvivor(PhraseEntry line)
        {
            if (AftermathOn && line != null && line.Scene != null &&
                line.Scene.StartsWith("contact_", StringComparison.Ordinal)) contactHeard = true;
        }

        bool AftermathLine()
        {
            if (aftermath.Kind == AftermathKind.Probe) return ProbeWreckLine();
            bool wreck = aftermath.Kind == AftermathKind.Wreck;
            // a kerbal in another piece of the wreck comes first, and then every other time
            if (wreck)
            {
                bool now = splitTurn;
                splitTurn = !splitTurn;
                if (now && SplitCrewLine()) return true;
            }
            KerbalVoice pilot, other;
            bool cabin = CockpitPair(out pilot, out other) && host.IntercomOn && !host.evaMode;
            if (wreck && HavenLine(pilot, other, cabin)) return true;
            string ev = wreck ? "after_wreck" : aftermath.Kind == AftermathKind.Damage ? "after_damage" : "after_loss";
            PhraseScene sc = null;
            if ((wreck || aftermath.Kind == AftermathKind.Loss) && host.settings.radioEnabled &&
                host.signal.connected && !mcBlackout && !host.evaMode)
            {
                string prefix = contactHeard ? "checkback_" : "contact_";
                bool attempted = !contactHeard && radioCheck.Done(clock);
                foreach (string id in aftermathSaid) if (id.StartsWith(prefix, StringComparison.Ordinal)) attempted = true;
                if (!attempted)
                {
                    bool acknowledged = wreck && ActiveVessel != null && ActiveVessel.id == acknowledgedCraft
                        && clock >= acknowledgedAt && clock - acknowledgedAt < 90f;
                    if (acknowledged && !contactHeard)
                        sc = PickAftermath(ev, x => x.Id.StartsWith("contact_mayday_", StringComparison.Ordinal));
                    if (sc == null) sc = PickAftermath(ev, x => x.Id.StartsWith(prefix, StringComparison.Ordinal)
                        && !x.Id.StartsWith("contact_mayday_", StringComparison.Ordinal));
                }
            }
            if (sc == null) sc = PickAftermath(ev, x => !x.Id.StartsWith("contact_", StringComparison.Ordinal)
                && !x.Id.StartsWith("checkback_", StringComparison.Ordinal)
                && (x.IsIntercom ? cabin && (SuitsPair(x, pilot, other) || SuitsPair(x, other, pilot)) : host.settings.radioEnabled));
            if (sc == null) return false;
            bool ok;
            if (sc.IsIntercom)
            {
                var lines = PlayLines(sc);
                if (!SuitsPair(sc, pilot, other)) { KerbalVoice k = pilot; pilot = other; other = k; }
                // forced: the crew is under stress now, and that would end a normal chat
                ok = lines.Count > 0 && QueueChatTurns(pilot, other, lines, lines.Count, null, true);
            }
            else ok = EnqueueRadioScene(sc, null, 0.2f);
            return AftermathQueued(sc, ok);
        }

        /// <summary>Mission Control and what is left of the probe. Without a link nobody hears the other, and a probe
        /// without power gets lines that need no answer.</summary>
        bool ProbeWreckLine()
        {
            if (!host.settings.radioEnabled || !ProbeLink) return false;
            bool asleep = ProbeAsleep;
            PhraseScene sc = PickProbe(probeDamage ? "probe_damage" : "probe_wreck", x => !aftermathSaid.Contains(x.Id) && (ProbeRules.ShapeOf(x).probe == 0) == asleep);
            return sc != null && AftermathQueued(sc, EnqueueProbeScene(sc, 0.2f, asleep));
        }

        PhraseScene PickAftermath(string ev, Predicate<PhraseScene> filter)
        {
            return PickScene(ev, null, x => !aftermathSaid.Contains(x.Id) && filter(x));
        }

        bool AftermathQueued(PhraseScene sc, bool ok)
        {
            aftermathSaid.Add(sc.Id);   // also when it failed, so another one gets its turn
            Log.Info("Aftermath: " + sc.Id + (ok ? " queued" : " not queued"));
            return ok;
        }

        /// <summary>The crew ended up in two pieces: they call each other on the radio. Only kerbals who were on this
        /// flight, other vessels are parked near the space center too.</summary>
        bool SplitCrewLine()
        {
            if (!host.settings.radioEnabled || host.events == null) return false;
            KerbalVoice here = null, there = null;
            foreach (KerbalVoice k in host.roster.voices) if (CanChat(k) && !k.away) { here = k; break; }
            foreach (KerbalVoice k in host.roster.radio)
                if (CanChat(k) && !k.onEva && aftermathCrew.Contains(k.name)) { there = k; break; }
            if (here == null || there == null) return false;
            PhraseScene sc = PickAftermath("after_split", x => SuitsPair(x, here, there));
            if (sc == null) return false;
            var lines = PlayLines(sc);
            return AftermathQueued(sc, lines.Count > 0 && QueueRadioChat(here, there, lines));
        }
    }
}
