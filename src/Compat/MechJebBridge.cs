// MechJeb 2: its autopilots become Lonapse mod events, so the lines in Compat/MechJeb2/mechjeb.tsv play when the
// ascent, rendezvous, docking, landing or node autopilot takes over or lets go too early. A done ascent, landing or
// node burn has no event: the bridge sets mechjeb_ascent=1, mechjeb_land=1 or mechjeb_burn=1 while that autopilot flies
// and for a moment after, and the scenes written for it go first in Lonapse's own orbit_reached, land_done, touchdown and
// burn_done (MechJebRules). A probe gets the same events with its own scenes, probe_autopilot in Phrases/Probe/events.tsv.
// MechJeb beeps itself at everything it does: a burn, a stage, a planned node, time warp, holding a direction, the gear, the
// parachutes and the panels. KSP tells that a stage or a node came, and the call stack tells if MechJeb asked for it.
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
        private readonly AutopilotWarp warp = new AutopilotWarp();
        private readonly AutopilotGaps gaps = new AutopilotGaps();
        private Assembly mechJeb;
        private bool warpAsked, stopAsked, wasFast;
        private int pointing, holds, chutesOut = -1, legsOut = -1, panelsOut = -1;
        private float piecesAt;
        private readonly Dictionary<string, FieldInfo> fields = new Dictionary<string, FieldInfo>();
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
                    mechJeb = la.assembly;
                    Type ext = la.assembly.GetType("MuMech.VesselExtensions", false);
                    if (ext != null) getMaster = ext.GetMethod("GetMasterMechJeb", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Vessel) }, null);
                    Type cm = la.assembly.GetType("MuMech.ComputerModule", false);
                    if (cm != null) enabledProp = cm.GetProperty("Enabled", BindingFlags.Public | BindingFlags.Instance);
                    break;
                }
                if (Active)
                {
                    Log.Info("MechJeb found: autopilot lines on");
                    GameEvents.onManeuverAdded.Add(OnNode);
                    GameEvents.onTimeWarpRateChanged.Add(OnWarp);
                }
                else Log.Warn("MechJeb is installed but GetMasterMechJeb or ComputerModule.Enabled is missing: no autopilot lines (a new MechJeb version?)");
            }
            catch (Exception e) { getMaster = null; Log.Exception("MechJebBridge.Init", e); }
        }

        private void Add(string key, params string[] types) { pilots.Add(new Pilot { key = key, types = types, talk = new AutopilotTalk(key, Cancel, Offer) }); }

        /// <summary>Every frame: reads the autopilots a few times a second and offers the events.</summary>
        public void Tick(float dt)
        {
            clock += dt;
            if (host != null && host.director != null) host.director.ComputerTick(clock);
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
                NewShip();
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
            Actions(v, core, settling);
        }

        /// <summary>The node executor also flies the burns of the others, so another autopilot goes first.</summary>
        private string Flying()
        {
            string key = null;
            foreach (Pilot p in pilots) if (p.state.On && (key == null || p.key != MechJebRules.Node)) key = p.key;
            return key;
        }

        public void Dispose()
        {
            GameEvents.onManeuverAdded.Remove(OnNode);
            GameEvents.onTimeWarpRateChanged.Remove(OnWarp);
        }

        private void NewShip()
        {
            burns.Reset(); warp.Reset(); gaps.Reset();
            warpAsked = stopAsked = false;
            if (host != null && host.director != null) host.director.ComputerReset();
        }

        /// <summary>MechJeb is somewhere in the calls that led here. KSP sends these events inside the call itself, so a stage or a
        /// node of the player does not have it.</summary>
        private bool ByMechJeb()
        {
            if (!Counts || clock < settleUntil) return false;
            var frames = new System.Diagnostics.StackTrace(false).GetFrames();
            if (frames == null) return false;
            foreach (System.Diagnostics.StackFrame f in frames)
            {
                MethodBase m = f != null ? f.GetMethod() : null;
                if (m != null && m.DeclaringType != null && ReferenceEquals(m.DeclaringType.Assembly, mechJeb)) return true;
            }
            return false;
        }

        /// <summary>Called when a stage fires. True when MechJeb did it, and then it beeps.</summary>
        public bool Staged()
        {
            try
            {
                if (!ByMechJeb()) return false;
                Did(vessel.situation == Vessel.Situations.PRELAUNCH ? "burn_climb" : "stage", true);
                return true;
            }
            catch (Exception e) { Log.Exception("MechJebBridge.Staged", e); return false; }
        }

        private void OnNode(Vessel v, PatchedConicSolver solver)
        {
            try { if (ReferenceEquals(v, vessel) && ByMechJeb()) Did("plan", true); }
            catch (Exception e) { Log.Exception("MechJebBridge.OnNode", e); }
        }

        private void OnWarp()
        {
            try
            {
                if (!ByMechJeb()) return;
                // the new rate is already set here. MechJeb can also stop a warp that the player starts
                if (TimeWarp.CurrentRateIndex > 0) warpAsked = true; else stopAsked = true;
            }
            catch (Exception e) { Log.Exception("MechJebBridge.OnWarp", e); }
        }

        /// <summary>MechJeb did something: it beeps, and somebody may say something about it.</summary>
        private void Did(string topic, bool talk)
        {
            if (!Counts || host == null || host.director == null || !gaps.Take(topic, clock)) return;
            Log.Info("MechJeb does " + topic);
            host.director.ComputerSays(topic, clock);
            if (talk) host.director.ComputerComment(topic, Flying(), clock);
        }

        private void Actions(Vessel v, object core, bool settling)
        {
            bool fast = TimeWarp.CurrentRateIndex > 0;
            int nowPointing = core != null ? Pointing(core) : 0, nowHolds = core != null ? Holds(core) : 0;
            if (settling)
            {
                burns.Reset(); warp.Reset();
                pointing = nowPointing; holds = nowHolds; wasFast = fast; warpAsked = stopAsked = false;
                chutesOut = legsOut = panelsOut = -1;
                return;
            }
            string key = Flying();
            bool throttle = v.ctrlState != null && v.ctrlState.mainThrottle > 0.01f;
            string topic = burns.Step(key, throttle, key != null && throttle && Pushes(v), High(v), clock);
            if (topic != null) Did(topic, true);
            topic = warp.Step(warpAsked, stopAsked, fast, wasFast, clock);
            warpAsked = stopAsked = false; wasFast = fast;
            if (topic != null) Did(topic, true);
            if (nowPointing != pointing) { pointing = nowPointing; if (pointing != 0) Did("point", true); }
            for (int bit = 1; bit <= 2; bit <<= 1)
                if (((nowHolds ^ holds) & bit) != 0) Did((bit == 1 ? "plane" : "drive") + ((nowHolds & bit) != 0 ? "_on" : "_off"), false);
            holds = nowHolds;
            if (clock >= piecesAt) { piecesAt = clock + 1f; Pieces(v, core); }
        }

        /// <summary>The direction the player asked from Smart A.S.S., 0 for off. AUTO is another autopilot that steers.</summary>
        private int Pointing(object core)
        {
            object m = Module(core, "MechJebModuleSmartASS"), t = Field(m, "target");
            if (t == null) return 0;
            string name = t.ToString();
            return name == "OFF" || name == "AUTO" ? 0 : Convert.ToInt32(t);
        }

        /// <summary>1 when MechJeb steers a plane, 2 when it drives a rover. Their modules can be on without holding anything.</summary>
        private int Holds(object core)
        {
            int n = 0;
            if (Any(core, "MechJebModuleAirplaneAutopilot", "HeadingHoldEnabled", "AltitudeHoldEnabled", "VertSpeedHoldEnabled", "SpeedHoldEnabled", "RollHoldEnabled")) n |= 1;
            if (Any(core, "MechJebModuleRoverController", "ControlHeading", "ControlSpeed") && (n & 1) == 0) n |= 2;
            return n;
        }

        private bool Any(object core, string type, params string[] names)
        {
            if (!ModuleOn(core, type)) return false;
            foreach (string f in names) if (Equals(Field(Module(core, type), f), true)) return true;
            return false;
        }

        private object Field(object m, string name)
        {
            if (m == null) return null;
            string id = m.GetType().Name + "." + name;
            FieldInfo f;
            if (!fields.TryGetValue(id, out f)) fields[id] = f = m.GetType().GetField(name, BindingFlags.Public | BindingFlags.Instance);
            return f != null ? f.GetValue(m) : null;
        }

        /// <summary>The landing autopilot opens the gear and the parachutes, and MechJeb can open the panels and antennas after an
        /// ascent. KSP does not tell who did it, so what opens while MechJeb has that job counts as its work.</summary>
        private void Pieces(Vessel v, object core)
        {
            bool landing = false, panels = false;
            foreach (Pilot p in pilots) if (p.state.On) { landing |= p.key == MechJebRules.Landing; panels |= p.key == MechJebRules.Ascent; }
            if (core != null) foreach (string t in new[] { "MechJebModuleSolarPanelController", "MechJebModuleDeployableAntennaController" })
                panels |= Equals(Field(Module(core, t), "autoDeploy"), true);
            int chutes = 0, legs = 0, open = 0;
            if (landing || panels)
                foreach (Part p in v.parts)
                    foreach (PartModule m in p.Modules)
                    {
                        var c = m as ModuleParachute;
                        if (c != null) { if (c.deploymentState != ModuleParachute.deploymentStates.STOWED) chutes++; continue; }
                        var g = m as ModuleWheels.ModuleWheelDeployment;
                        if (g != null) { if (g.fsm != null && g.fsm.Started && g.fsm.CurrentState != g.st_retracted) legs++; continue; }
                        var d = m as ModuleDeployablePart;
                        if (d != null && (d.deployState == ModuleDeployablePart.DeployState.EXTENDING || d.deployState == ModuleDeployablePart.DeployState.EXTENDED)) open++;
                    }
            if (landing && chutesOut >= 0 && chutes > chutesOut) Did("chute", true);
            if (landing && legsOut >= 0 && legs > legsOut) Did("gear", true);
            if (panels && panelsOut >= 0 && open > panelsOut) Did("panels", false);
            chutesOut = landing ? chutes : -1; legsOut = landing ? legs : -1; panelsOut = panels ? open : -1;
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
            object m = Module(core, type);
            return m != null && (bool)enabledProp.GetValue(m, null);
        }

        private object Module(object core, string type)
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
            return m;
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
            Did(MechJebRules.ProbeTopic(ev), false);
            string why = host.director.OfferModEvent(ev, vessel, null, null, null);
            Log.Info("MechJeb " + ev + (why == null ? "" : " (not played: " + why + ")"));
        }
    }
}
#endif
