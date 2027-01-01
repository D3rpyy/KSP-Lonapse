// Game events, the KSP side. Subscribes to GameEvents for the active vessel,
// feeds the pure watchers in EventWatchers.cs and hands every EventRequest to `play` (wired by the addon to
// ChatterDirector.PlayEvent). Init and Dispose add and remove exactly the same handlers.
#if !DC_OFFLINE_TEST
using System;
using System.Collections.Generic;

namespace Lonapse
{
    public class GameEventHub : IDisposable
    {
        /// <summary>Receives each event. Returns true when the director took it (played or queued).</summary>
        public Func<EventRequest, bool> play;

        public readonly SoiWatcher soi = new SoiWatcher();
        public readonly ScienceWatcher science = new ScienceWatcher();
        public readonly PartLossWatcher partLoss = new PartLossWatcher();
        public readonly PowerWatcher power = new PowerWatcher();
        public readonly SignalWatcher signalWatch = new SignalWatcher();
        public readonly CrewLossWatcher crewLoss = new CrewLossWatcher();

        // debug overlay
        public int sent, accepted;
        public string lastEvent = "";

        private LonapseAddon host;
        private bool subscribed;
        private double now;                 // hub clock: sum of the Tick dt values
        private Vessel lastVessel;          // active vessel at the last Tick (it may die before onPartDie fires)
        private bool lastPanic, lastPlasma;
        // power state per vessel, so an EVA and back does not repeat power_low
        private readonly Dictionary<Guid, bool> powerLowById = new Dictionary<Guid, bool>();

        /// <summary>An experiment outside a science batch waits here until the player decided in the results dialog.
        /// Its line only plays when the data is still aboard or went out by antenna: a reset goo canister or
        /// materials bay is not a finished experiment.</summary>
        private struct PendingScience { public string subject, body, bodyKey; public float amount; public double since; }
        private readonly List<PendingScience> pendingScience = new List<PendingScience>();
        private readonly HashSet<string> sentSubjects = new HashSet<string>();
        private double dialogSeenAt = double.NegativeInfinity;
        /// <summary>Seconds after the experiment, and after the results dialog closed, before the data is checked.
        /// After DecideMax s with the dialog still open the experiment is checked anyway.</summary>
        private const double DecideAfter = 1.0, DialogClosedFor = 0.5, DecideMax = 60.0;

        public double Now { get { return now; } }

        public void Init(LonapseAddon owner)
        {
            host = owner;
            now = 0;
            soi.Reset(); science.Reset(); partLoss.Reset(); power.Reset(); signalWatch.Reset(); crewLoss.Reset();
            powerLowById.Clear();
            pendingScience.Clear();
            sentSubjects.Clear();
            dialogSeenAt = double.NegativeInfinity;
            lastVessel = null;
            if (subscribed) return;
            try
            {
                GameEvents.onVesselSOIChanged.Add(OnSoiChanged);
                GameEvents.OnExperimentDeployed.Add(OnExperimentDeployed);
                GameEvents.OnTriggeredDataTransmission.Add(OnDataTransmission);
                GameEvents.onGroundSciencePartDeployed.Add(OnGroundPartDeployed);
                GameEvents.onPartDie.Add(OnPartDie);
                GameEvents.onPartJointBreak.Add(OnPartJointBreak);
                GameEvents.onKerbalStatusChange.Add(OnKerbalStatusChange);
                GameEvents.onCrewKilled.Add(OnCrewKilled);
                GameEvents.Contract.onCompleted.Add(OnContractCompleted);
                GameEvents.Contract.onFailed.Add(OnContractFailed);
                subscribed = true;
            }
            catch (Exception e) { Log.Exception("GameEventHub.Init", e); }
        }

        public void Dispose()
        {
            if (!subscribed) return;
            subscribed = false;
            try
            {
                GameEvents.onVesselSOIChanged.Remove(OnSoiChanged);
                GameEvents.OnExperimentDeployed.Remove(OnExperimentDeployed);
                GameEvents.OnTriggeredDataTransmission.Remove(OnDataTransmission);
                GameEvents.onGroundSciencePartDeployed.Remove(OnGroundPartDeployed);
                GameEvents.onPartDie.Remove(OnPartDie);
                GameEvents.onPartJointBreak.Remove(OnPartJointBreak);
                GameEvents.onKerbalStatusChange.Remove(OnKerbalStatusChange);
                GameEvents.onCrewKilled.Remove(OnCrewKilled);
                GameEvents.Contract.onCompleted.Remove(OnContractCompleted);
                GameEvents.Contract.onFailed.Remove(OnContractFailed);
            }
            catch (Exception e) { Log.Exception("GameEventHub.Dispose", e); }
            play = null;
            host = null;
        }

        /// <summary>Call once per frame from the addon, after the sample and the signal provider are updated.</summary>
        public void Tick(float dt, FlightSample s)
        {
            if (host == null || host.settings == null) return;
            if (dt > 0f && !float.IsNaN(dt)) now += dt;
            Settings cfg = host.settings;
            Tuning tu = cfg.tuning;
            try
            {
                Vessel v = FlightGlobals.ActiveVessel;
                if (!ReferenceEquals(v, lastVessel)) OnActiveVesselChanged(v);
                lastVessel = v;

                // kerbals of this flight (raw names, the same as ProtoCrewMember.name)
                List<KerbalVoice> voices = host.roster.voices;
                for (int i = 0; i < voices.Count; i++) crewLoss.Know(voices[i].name);
                lastPanic = host.roster.AnyPanic;
                lastPlasma = s.valid && s.inPlasmaStock;

                TickPendingScience(v);
                EventRequest r;
                if (science.Tick(now, tu.scienceCooldown, out r))
                {
                    Log.Info("Event science (from the queue): topic " + r.topic);
                    string bn = v != null ? Names.OfBody(v.mainBody) : null;
                    // runtime voice: a science talk, like an experiment that did not have to wait
                    bool talk = Enabled && cfg.eventScience && host.director != null && science.firedSubject != null
                                && host.director.RuntimeScienceTakeover(science.firedSubject, science.firedAmount, bn);
                    if (!talk && Enabled && cfg.eventScience) Send(r);
                }
                if (partLoss.Tick(now, tu.partLostWindow, tu.partLostCooldown, lastPanic, out r))
                {
                    Log.Info("Event part_lost: " + partLoss.lastCount + " parts");
                    // pieces that break off are vessels of their own, so what is left can be small
                    bool down = v != null && (v.LandedOrSplashed || FlightSampler.Height(v) < 30);
                    bool wreck = v != null && !v.isEVA && Aftermath.IsWreck(partLoss.lastCount, v.parts.Count, down, host.probeMode);
                    bool after = host.director != null && host.director.AftermathOn && !host.director.OnlyDamaged;
                    Felt(wreck ? EventWatchers.Crash : EventWatchers.PartLost);
                    bool damage = !wreck && !after && down && v != null && !v.isEVA && host.director != null;
                    if (cfg.eventPartLoss && wreck && !after && host.director != null)
                    {
                        host.director.StartWreck(down);
                        r.ev = host.probeMode ? EventWatchers.ProbeCrash : EventWatchers.Crash;
                    }
                    if (cfg.eventPartLoss && !after) Send(r);
                    if (cfg.eventPartLoss && damage) host.director.StartDamage();
                }
                if (crewLoss.Tick(now, tu.crewLostDelay, tu.eventMaxAge, StillLost, out r))
                {
                    Log.Info("Event crew_lost: " + string.Join(", ", crewLoss.lastNames.ToArray()));
                    Felt(r.ev);
                    if (cfg.eventCrewLoss) Send(r);
                }
                if (s.valid && power.Update(s.ecFrac, s.ecMax, s.eva, tu.powerLowFrac, tu.powerOkFrac, tu.powerMinMax, out r))
                {
                    Log.Info("Event " + r.ev + ": EC " + (s.ecFrac * 100.0).ToString("0") + "% of " + s.ecMax.ToString("0"));
                    Felt(r.ev);
                    if (cfg.eventPower) Send(r);
                }
                if (v != null && signalWatch.Update(now, host.signal.connected, lastPlasma, tu.signalHold, tu.signalCooldown, out r))
                {
                    Log.Info("Event " + r.ev);
                    Felt(r.ev);
                    if (cfg.eventSignal) Send(r);
                }
            }
            catch (Exception e) { Log.Exception("GameEventHub.Tick", e); }
        }

        private void OnActiveVesselChanged(Vessel v)
        {
            try
            {
                if (lastVessel != null) powerLowById[lastVessel.id] = power.low;
                bool low;
                power.low = v != null && powerLowById.TryGetValue(v.id, out low) && low;
            }
            catch (Exception) { power.Reset(); }
            // a new vessel has its own link: its first reading sets the state without a call
            signalWatch.Reset();
            // partLoss is kept: the root part blowing up switches the active vessel while the losses still count
        }

        /// <summary>The crew feels it, also when the lines about it are switched off.</summary>
        private void Felt(string ev) { if (host != null && host.face != null) host.face.Happened(ev); }

        private void Send(EventRequest r)
        {
            sent++;
            lastEvent = r.ev;
            Func<EventRequest, bool> p = play;
            if (p == null) { Log.Debug("Event " + r.ev + " dropped: no director wired"); return; }
            bool ok = false;
            try { ok = p(r); }
            catch (Exception e) { Log.Exception("GameEventHub.play", e); }
            if (ok) accepted++;
            Log.Debug("Event " + r + (ok ? " taken" : " refused"));
        }

        private bool Enabled { get { return host != null && host.settings != null && host.settings.enabled; } }

        private static bool IsActive(Vessel v)
        {
            return v != null && ReferenceEquals(v, FlightGlobals.ActiveVessel);
        }

        // ---- GameEvents handlers ----

        private void OnSoiChanged(GameEvents.HostedFromToAction<Vessel, CelestialBody> d)
        {
            try
            {
                if (!Enabled || !IsActive(d.host) || d.to == null) return;
                host.PlaySoiSfx();   // the ping has its own setting and does not depend on the spoken event
                if (host.subtitles != null)
                    host.subtitles.Note("SOI change: " + (d.from != null ? Names.OfBody(d.from) + " to " : "") + Names.OfBody(d.to), false);
                if (!host.settings.eventSoi) return;
                // no welcome while the crew panics or the ship is in plasma
                if (lastPanic || lastPlasma) { Log.Debug("SOI change to " + d.to.bodyName + " skipped (panic or plasma)"); return; }
                Tuning tu = host.settings.tuning;
                CelestialBody home = FlightGlobals.GetHomeBody();
                bool isHome = home != null && ReferenceEquals(d.to, home);
                EventRequest r;
                if (soi.OnSoiChange(now, d.to.bodyName, FlightPhase.BodyKey(d.to.bodyName), isHome, tu.soiCooldown,
                                    EventWatchers.MaxAgeFor(EventWatchers.SoiEnter, tu.eventMaxAge, tu.eventMaxAge), out r))
                {
                    r.bodyName = Names.OfBody(d.to);
                    Log.Info("Event soi_enter: " + (d.from != null ? d.from.bodyName : "?") + " -> " + d.to.bodyName);
                    Send(r);
                    if (host.director != null) host.director.NoteArrival(d.host, d.to);
                }
            }
            catch (Exception e) { Log.Exception("GameEventHub.OnSoiChanged", e); }
        }

        private void OnExperimentDeployed(ScienceData data)
        {
            try
            {
                if (!Enabled || !host.settings.eventScience || data == null) return;
                Vessel v = FlightGlobals.ActiveVessel;   // ScienceData carries no vessel: the active one ran it
                if (v == null) return;
                string bodyKey = v.mainBody != null ? FlightPhase.BodyKey(v.mainBody.bodyName) : FlightPhase.GenericBody;
                // every experiment counts for {sci_flight} and {exp_runs}, also one in a cooldown
                if (host.director != null) host.director.NoteExperiment(data.subjectID, data.dataAmount);
                // runtime voice with a link: experiments run close together become one science talk, no cooldown
                string bodyName = Names.OfBody(v.mainBody);
                if (host.director != null && host.director.ScienceBatchTakes(data.subjectID, data.dataAmount, bodyName)) return;
                // the rest waits for the results dialog: the player may still reset the data
                sentSubjects.Remove(data.subjectID);
                if (pendingScience.Count < 8)
                    pendingScience.Add(new PendingScience { subject = data.subjectID, body = bodyName, bodyKey = bodyKey, amount = data.dataAmount, since = now });
                Log.Info("Science " + data.subjectID + " waits for the results dialog");
            }
            catch (Exception e) { Log.Exception("GameEventHub.OnExperimentDeployed", e); }
        }

        /// <summary>Per Tick: experiments whose results dialog closed. Data still aboard or sent gets its line, data
        /// that is gone was reset or discarded and gets none.</summary>
        private void TickPendingScience(Vessel v)
        {
            if (pendingScience.Count == 0) return;
            bool dialog = ResultsDialogOpen;
            if (dialog) dialogSeenAt = now;
            for (int i = 0; i < pendingScience.Count; i++)
            {
                PendingScience p = pendingScience[i];
                bool decided = !dialog && now - p.since >= DecideAfter && now - dialogSeenAt >= DialogClosedFor;
                if (!decided && now - p.since < DecideMax) continue;
                pendingScience.RemoveAt(i--);
                if (!DataKept(v, p.subject)) { Log.Info("Science " + p.subject + " was reset, no line about it"); continue; }
                ExperimentLine(p);
            }
        }

        /// <summary>The crew talked about these experiments already.</summary>
        internal void ScienceWasSaid() { pendingScience.Clear(); }

        private static bool ResultsDialogOpen
        {
            get
            {
                try { return KSP.UI.Screens.Flight.Dialogs.ExperimentsResultDialog.Instance != null; }
                catch (Exception) { return false; }
            }
        }

        /// <summary>The data of the subject is aboard the active vessel, went out by antenna, or may be on its way
        /// (an antenna is sending). True when it cannot be checked.</summary>
        internal bool DataKept(Vessel v, string subject)
        {
            if (sentSubjects.Contains(subject)) return true;
            try
            {
                if (v == null) return true;
                List<Vessel> ships = ChatterDirector.DataVessels(v);     // a kerbal outside leaves the data in the ship
                foreach (Vessel ship in ships) foreach (IScienceDataContainer c in ship.FindPartModulesImplementing<IScienceDataContainer>())
                {
                    if (ChatterDirector.Resetting(c)) continue;
                    ScienceData[] data = c.GetData();
                    if (data != null) foreach (ScienceData d in data) if (d != null && d.subjectID == subject) return true;
                }
                foreach (Vessel ship in ships) foreach (IScienceDataTransmitter t in ship.FindPartModulesImplementing<IScienceDataTransmitter>())
                    if (t != null && t.IsBusy()) return true;
                return false;
            }
            catch (Exception e) { Log.Debug("Science data check: " + e.Message); return true; }
        }

        /// <summary>The line of a finished experiment: the science event (cooldown and queue), a runtime talk or the
        /// numbers after it.</summary>
        private void ExperimentLine(PendingScience p)
        {
            if (!Enabled || !host.settings.eventScience) return;
            Tuning tu = host.settings.tuning;
            EventRequest r;
            if (science.OnExperiment(now, p.subject, p.bodyKey, tu.scienceCooldown, tu.scienceTopicCooldown,
                                     EventWatchers.MaxAgeFor(EventWatchers.Science, tu.eventMaxAge, tu.eventMaxAge), out r, p.amount, p.body))
            {
                Log.Info("Event science: " + p.subject + " -> topic " + r.topic);
                // runtime voice: an EVA experiment, or any without a link, as a chat with the biome and the body
                if (host.director != null && host.director.RuntimeScienceTakeover(p.subject, p.amount, p.body)) return;
                Send(r);
                // experimental runtime voice: sometimes the numbers after the reaction
                if (host.director != null) host.director.RuntimeScience(p.subject, p.amount, p.body);
            }
            else Log.Debug("Science " + p.subject + (science.QueuedCount > 0 ? " queued or skipped (" + science.QueuedCount + " waiting)" : " skipped (cooldown)"));
        }

        /// <summary>Data goes out by antenna: an experiment of the science batch that is no longer aboard was sent,
        /// not reset.</summary>
        private void OnDataTransmission(ScienceData data, Vessel v, bool aborted)
        {
            try
            {
                // only data the active vessel sends, or the ship beside a kerbal outside: another vessel's antenna says nothing about this batch
                if (data != null && !aborted && v != null && ChatterDirector.DataVessels(FlightGlobals.ActiveVessel).Contains(v))
                {
                    if (sentSubjects.Count >= 64) sentSubjects.Clear();   // a long flight, the old ones are long decided
                    sentSubjects.Add(data.subjectID);
                    if (host.director != null) host.director.NoteTransmitted(data.subjectID);
                }
                if (data != null && aborted && host.director != null && v != null && ReferenceEquals(v, FlightGlobals.ActiveVessel))
                    host.director.ProbeTransmissionAborted(data.subjectID);
            }
            catch (Exception e) { Log.Exception("GameEventHub.OnDataTransmission", e); }
        }

        /// <summary>Breaking Ground: a kerbal on EVA deployed a ground science part close by.</summary>
        private void OnGroundPartDeployed(ModuleGroundSciencePart m)
        {
            try
            {
                if (!Enabled || !host.settings.eventScience || m == null || m.part == null || host.director == null) return;
                Vessel v = FlightGlobals.ActiveVessel;
                if (v == null || !v.isEVA || m.part.vessel == null) return;
                if (Vector3d.Distance(m.part.vessel.GetWorldPos3D(), v.GetWorldPos3D()) > 50.0) return;
                string kind = m is ModuleGroundExpControl ? "station" : m is ModuleGroundCommsPart ? "comms"
                            : m is ModuleGroundExperiment ? "experiment" : m.PowerUnitsProduced > 0 ? "power" : "part";
                string name = m.part.partInfo != null ? m.part.partInfo.name : m.part.name;
                Log.Info("Event deploy: " + name + " (" + kind + ")");
                // a mod's device row gives its own part a topic and words
                host.director.RuntimeDeploy(RuntimeLines.DeviceWords(PhraseClips.runtimeTemplates, name, kind),
                                            RuntimeLines.DeviceTopic(PhraseClips.runtimeTemplates, name));
            }
            catch (Exception e) { Log.Exception("GameEventHub.OnGroundPartDeployed", e); }
        }

        // experimental runtime voice: Mission Control on a finished or failed contract, only in flight
        private void OnContractCompleted(Contracts.Contract c)
        {
            try
            {
                if (!Enabled || c == null || !HighLogic.LoadedSceneIsFlight || host.director == null) return;
                Felt("contract_done");
                host.director.RuntimeContract(true, c.FundsCompletion, c.ScienceCompletion, c.ReputationCompletion, ContractIdentity.Keys(c));
                if (LonapseContractLines.Current != null) LonapseContractLines.Current.Remove(c.ContractGuid);
            }
            catch (Exception e) { Log.Exception("GameEventHub.OnContractCompleted", e); }
        }

        private void OnContractFailed(Contracts.Contract c)
        {
            try
            {
                if (!Enabled || c == null || !HighLogic.LoadedSceneIsFlight || host.director == null) return;
                if (!ContractIdentity.Cancelled(c))
                {
                    Felt("contract_failed");
                    host.director.RuntimeContract(false, Math.Abs(c.FundsFailure), 0, Math.Abs(c.ReputationFailure), ContractIdentity.Keys(c));
                }
                if (LonapseContractLines.Current != null) LonapseContractLines.Current.Remove(c.ContractGuid);
            }
            catch (Exception e) { Log.Exception("GameEventHub.OnContractFailed", e); }
        }

        /// <summary>A launch clamp belongs to the pad. KSP removes them when a ship is moved off the pad with the cheat menu, and
        /// that is no crash.</summary>
        internal static bool IsClamp(Part p) { return p.FindModuleImplementing<LaunchClamp>() != null; }

        private void OnPartDie(Part p)
        {
            try
            {
                if (!Enabled || p == null || IsClamp(p)) return;
                Vessel v = p.vessel;
                if (v == null) return;
                if (!IsActive(v) && !ReferenceEquals(v, lastVessel)) return;
                if (v.isEVA) return;   // a kerbal, not a part: crew_lost covers it
                host.spin.Hit();
                if (host.BladeBroke(p)) return;      // the crew has its own words for it
                partLoss.OnPartLost(now, 1);
                if (host.director != null) host.director.PlanePartBroke(FlightSampler.FliesThePlane(p));
            }
            catch (Exception e) { Log.Exception("GameEventHub.OnPartDie", e); }
        }

        // a wing that breaks off is not destroyed until it hits the ground
        private void OnPartJointBreak(PartJoint joint, float force)
        {
            try
            {
                if (!FlightSampler.JointBroke(force)) return;
                Part p = joint != null ? joint.Child : null;
                if (!Enabled || p == null || host.director == null) return;
                if (!IsActive(p.vessel) && !(joint.Host != null && IsActive(joint.Host.vessel))) return;
                host.spin.Hit();
                if (host.BladeBroke(p)) return;
                host.director.PlanePartBroke(FlightSampler.FliesThePlane(p));
            }
            catch (Exception e) { Log.Exception("GameEventHub.OnPartJointBreak", e); }
        }

        private void OnKerbalStatusChange(ProtoCrewMember pcm, ProtoCrewMember.RosterStatus from, ProtoCrewMember.RosterStatus to)
        {
            try
            {
                if (pcm == null || from == to) return;   // set_rosterStatus fires even when the value stays the same
                if (to != ProtoCrewMember.RosterStatus.Dead && to != ProtoCrewMember.RosterStatus.Missing) return;
                // DeepFreeze makes a frozen kerbal Unowned before it sets Dead: stored, not lost
                if (pcm.type == ProtoCrewMember.KerbalType.Unowned) { Log.Info("Crew frozen or stored, not lost: " + Names.Localize(pcm.name)); return; }
                if (crewLoss.OnLost(now, pcm.name)) Log.Info("Crew lost: " + Names.Localize(pcm.name) + " (" + to + ")");
            }
            catch (Exception e) { Log.Exception("GameEventHub.OnKerbalStatusChange", e); }
        }

        /// <summary>At crew_lost time: the kerbal is still dead or missing, not frozen or thawed in the meantime.
        /// A kerbal the roster does not know counts as lost.</summary>
        private static bool StillLost(string name)
        {
            try
            {
                ProtoCrewMember pcm = HighLogic.CurrentGame != null ? HighLogic.CurrentGame.CrewRoster[name] : null;
                if (pcm == null) return true;
                if (pcm.type == ProtoCrewMember.KerbalType.Unowned) return false;
                return pcm.rosterStatus == ProtoCrewMember.RosterStatus.Dead || pcm.rosterStatus == ProtoCrewMember.RosterStatus.Missing;
            }
            catch (Exception) { return true; }
        }

        /// <summary>DeepFreeze: a frozen kerbal died with the freezer. The roster status stays Dead, so no status change
        /// comes for it. aboard: DeepFreeze listed them in the active vessel, also when the ship was loaded with them
        /// frozen (then the crew list never had them).</summary>
        public void OnFrozenKerbalDied(string name, bool aboard)
        {
            if (aboard) crewLoss.Know(name);
            if (crewLoss.OnLost(now, name)) Log.Info("Crew lost: " + Names.Localize(name) + " (died frozen)");
        }

        // fallback for a death that does not go through the roster status (sender is the kerbal name)
        private void OnCrewKilled(EventReport rep)
        {
            try
            {
                if (rep == null) return;
                if (crewLoss.OnLost(now, rep.sender)) Log.Info("Crew killed: " + Names.Localize(rep.sender));
            }
            catch (Exception e) { Log.Exception("GameEventHub.OnCrewKilled", e); }
        }
    }
}
#endif
