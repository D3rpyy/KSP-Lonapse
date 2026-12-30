// MechJeb 2: its autopilots become Lonapse mod events, so the lines in Compat/MechJeb2/mechjeb.tsv play when the
// ascent, rendezvous, docking, landing or node autopilot takes over or lets go too early. A done ascent, landing or
// node burn has no event: the bridge sets mechjeb_ascent=1, mechjeb_land=1 or mechjeb_burn=1 while that autopilot flies
// and for a moment after, and the scenes written for it go first in Lonapse's own orbit_reached, land_done, touchdown and
// burn_done (MechJebRules). A probe gets the same events with its own scenes, probe_autopilot in Phrases/Probe/events.tsv.
// Every burn that an autopilot starts is a beep of MechJeb itself (AutopilotBurns), and the probe or the crew checks it.
// MechJeb is found through reflection, there is no dependency.
#if !DC_OFFLINE_TEST
using System;
using System.Collections.Generic;
using System.Reflection;

namespace Lonapse
{
    public sealed class MechJebBridge
    {
        private sealed class Pilot
        {
            public string key;
            public string[] types;
            public readonly AutopilotState state = new AutopilotState();
            public AutopilotTalk talk;
            public int nodesAtStart, partsAtStart;
            public float doneAt = -100f;
        }

        private const float PollEvery = 0.25f;
        /// <summary>After a vessel switch or a load the autopilots are taken as they are this long, without lines.</summary>
        private const float SettleAfterSwitch = 3f;

        private LonapseAddon host;
        private MethodInfo getMaster, getModule;
        private PropertyInfo enabledProp;
        private readonly List<Pilot> pilots = new List<Pilot>();
        private readonly AutopilotBurns burns = new AutopilotBurns();
        private Vessel vessel;
        private float clock, pollLeft, settleUntil, contactAt = -100f;
        private bool failed;
        // MechJeb searches its whole list for every name, so the modules found are kept
        private readonly Dictionary<string, object> modules = new Dictionary<string, object>();
        private object modulesOf;
        private float searchUntil;

        public bool Active { get { return getMaster != null && enabledProp != null && !failed; } }

        /// <summary>There is a ship whose autopilots count. Not on EVA, and not while MechJeb2 is switched off in the Mods
        /// tab.</summary>
        private bool Counts
        {
            get { return Active && vessel != null && !vessel.isEVA && !PhraseClips.mutedMods.Contains("MechJeb2"); }
        }

        private bool Flew(Pilot p) { return p.state.On || clock - p.doneAt < MechJebRules.MomentAfter; }

        /// <summary>An autopilot flies the active vessel, or did its job less than MechJebRules.MomentAfter ago:
        /// mechjeb=1 for the tables.</summary>
        public bool Moment
        {
            get
            {
                if (!Counts) return false;
                foreach (Pilot p in pilots) if (Flew(p)) return true;
                return false;
            }
        }

        /// <summary>The same for one job: MechJebRules.Ascent is mechjeb_ascent=1 and MechJebRules.Landing mechjeb_land=1.</summary>
        public bool Did(string key)
        {
            if (!Counts) return false;
            foreach (Pilot p in pilots) if (p.key == key && Flew(p)) return true;
            return false;
        }

        /// <summary>mechjeb_burn=1: the node executor did this burn, or another autopilot is flying and burns by itself.</summary>
        public bool Burned
        {
            get
            {
                if (!Counts) return false;
                foreach (Pilot p in pilots) if (p.key == MechJebRules.Node ? Flew(p) : p.state.On) return true;
                return false;
            }
        }

        public void Init(LonapseAddon owner)
        {
            host = owner;
            // MechJeb 2.15 calls its PVG ascent MechJebModuleAscentPVGAutopilot, newer builds MechJebModulePSGAutopilot
            Add(MechJebRules.Ascent, "MechJebModuleAscentPVGAutopilot", "MechJebModulePSGAutopilot", "MechJebModuleAscentClassicAutopilot");
            Add(MechJebRules.Rendezvous, "MechJebModuleRendezvousAutopilot");
            Add(MechJebRules.Docking, "MechJebModuleDockingAutopilot");
            Add(MechJebRules.Landing, "MechJebModuleLandingAutopilot");
            Add(MechJebRules.Node, "MechJebModuleNodeExecutor");
            try
            {
                if (!PhraseClips.AssemblyLoaded("MechJeb2")) return;
                foreach (AssemblyLoader.LoadedAssembly la in AssemblyLoader.loadedAssemblies)
                {
                    if (la == null || la.assembly == null || la.assembly.GetName().Name != "MechJeb2") continue;
                    Type ext = la.assembly.GetType("MuMech.VesselExtensions", false);
                    if (ext != null) getMaster = ext.GetMethod("GetMasterMechJeb", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Vessel) }, null);
                    Type cm = la.assembly.GetType("MuMech.ComputerModule", false);
                    if (cm != null) enabledProp = cm.GetProperty("Enabled", BindingFlags.Public | BindingFlags.Instance);
                    break;
                }
                if (Active) Log.Info("MechJeb found: autopilot lines on");
                else Log.Warn("MechJeb is installed but GetMasterMechJeb or ComputerModule.Enabled is missing: no autopilot lines (a new MechJeb version?)");
            }
            catch (Exception e) { getMaster = null; Log.Exception("MechJebBridge.Init", e); }
        }

        private void Add(string key, params string[] types) { pilots.Add(new Pilot { key = key, types = types, talk = new AutopilotTalk(key, Cancel, Offer) }); }

        /// <summary>Every frame: reads the autopilots a few times a second and offers the events.</summary>
        public void Tick(float dt)
        {
            clock += dt;
            if (!Active) return;
            // every frame, a bounce can be short
            if (vessel != null && vessel.LandedOrSplashed) contactAt = clock;
            pollLeft -= dt;
            if (pollLeft > 0f) return;
            pollLeft = PollEvery;
            try { Poll(); }
            catch (Exception e)
            {
                failed = true;
                Exception why = e.InnerException ?? e;   // reflection wraps what MechJeb threw
                Log.Warn("MechJeb: reading the autopilots failed, stopped: " + why.GetType().Name + ", " + why.Message);
            }
        }

        private void Poll()
        {
            Vessel v = FlightGlobals.ActiveVessel;
            if (!ReferenceEquals(v, vessel))
            {
                vessel = v;
                settleUntil = clock + SettleAfterSwitch;
                contactAt = -100f;
                burns.Reset();
                foreach (Pilot p in pilots) { p.doneAt = -100f; p.talk.Reset(false); }
            }
            if (v == null || v.isEVA || !HighLogic.LoadedSceneIsFlight) return;
            object core = getMaster.Invoke(null, new object[] { v });
            if (!ReferenceEquals(core, modulesOf)) { modulesOf = core; modules.Clear(); searchUntil = clock + SettleAfterSwitch; }
            bool settling = clock < settleUntil;
            foreach (Pilot p in pilots)
            {
                bool on = false;
                if (core != null) foreach (string t in p.types) if (ModuleOn(core, t)) { on = true; break; }
                bool was = p.state.Raw, changed = p.state.Step(on, clock, settling);
                if (settling) { AtStart(p, v); p.talk.Settle(OtherOn(p)); continue; }
                if (changed) { if (p.state.On) Engaged(p, v); else Released(p, v); }
                else if (p.state.On && was != on) { if (on) p.talk.Back(); else p.talk.Dropped(); }
            }
            if (settling) burns.Reset(); else Burn(v);
        }

        /// <summary>The node executor also flies the burns of the others, so another autopilot goes first.</summary>
        private string Flying()
        {
            string key = null;
            foreach (Pilot p in pilots) if (p.state.On && (key == null || p.key != MechJebRules.Node)) key = p.key;
            return key;
        }

        private void Burn(Vessel v)
        {
            string key = Flying();
            bool throttle = v.ctrlState != null && v.ctrlState.mainThrottle > 0.01f;
            string topic = burns.Step(key, throttle, key != null && throttle && Pushes(v), High(v), clock);
            if (topic == null || !Counts || host == null || host.director == null) return;
            bool check = burns.WantsCheck;
            if (host.director.ComputerBurn(topic, ref check)) burns.Played(check, clock);
        }

        private static bool Pushes(Vessel v)
        {
            if (v.packed || v.LandedOrSplashed) return false;
            foreach (ModuleEngines e in v.FindPartModulesImplementing<ModuleEngines>())
                if (e != null && e.EngineIgnited && e.finalThrust > 0f) return true;
            return false;
        }

        private bool ModuleOn(object core, string type)
        {
            object m;
            // a name this MechJeb does not have is only searched for in the first seconds
            if (!modules.TryGetValue(type, out m) || m == null && clock < searchUntil)
            {
                if (getModule == null)
                    getModule = core.GetType().GetMethod("GetComputerModule", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(string) }, null);
                if (getModule == null) throw new MissingMethodException("MechJebCore.GetComputerModule is missing (a new MechJeb version?)");
                modules[type] = m = getModule.Invoke(core, new object[] { type });
            }
            return m != null && (bool)enabledProp.GetValue(m, null);
        }

        private bool OtherOn(Pilot self)
        {
            foreach (Pilot p in pilots) if (p != self && p.key != MechJebRules.Node && p.state.Raw) return true;
            return false;
        }

        private static int Nodes(Vessel v)
        {
            try { return v.patchedConicSolver != null ? v.patchedConicSolver.maneuverNodes.Count : 0; } catch (Exception) { return 0; }
        }

        private static void AtStart(Pilot p, Vessel v) { p.nodesAtStart = Nodes(v); p.partsAtStart = v.parts.Count; }

        /// <summary>The top of the flight path is clear of the air or the mountains.</summary>
        private static bool High(Vessel v)
        {
            return v.orbit != null && v.mainBody != null && (v.orbit.eccentricity >= 1 || v.orbit.ApR >= v.mainBody.minOrbitalDistance);
        }

        private void Engaged(Pilot p, Vessel v)
        {
            AtStart(p, v);
            p.talk.Engaged(OtherOn(p));
        }

        private void Released(Pilot p, Vessel v)
        {
            bool orbiting = v.situation == Vessel.Situations.ORBITING || v.situation == Vessel.Situations.ESCAPING;
            string outcome = MechJebRules.Outcome(p.key, orbiting, High(v), MechJebRules.Touched(contactAt, p.state.Since),
                                                  TargetDistance(v), Nodes(v), p.nodesAtStart, v.parts.Count, p.partsAtStart);
            if (outcome == "done") p.doneAt = clock;
            Log.Info("MechJeb " + p.key + " autopilot: " + (outcome ?? "ended") + (outcome == "done" ? ", its scenes go first for a moment" : ""));
            p.talk.Released(outcome);
        }

        private static double TargetDistance(Vessel v)
        {
            try
            {
                ITargetable t = v.targetObject;
                if (t == null || t.GetTransform() == null) return double.MaxValue;
                return (t.GetTransform().position - v.transform.position).magnitude;
            }
            catch (Exception) { return double.MaxValue; }
        }

        private bool Cancel(string ev) { return host != null && host.director != null && host.director.CancelModEvent(ev); }

        private void Offer(string ev)
        {
            if (host == null || host.director == null || vessel == null) return;
            string why = host.director.OfferModEvent(ev, vessel, null, null, null);
            Log.Info("MechJeb " + ev + (why == null ? "" : " (not played: " + why + ")"));
        }
    }
}
#endif
