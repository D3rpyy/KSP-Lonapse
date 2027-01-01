// KSPAddon entry point for the flight scene. Owns all state, the crew gate, pause handling and the hotkey.
using System;
using System.Collections.Generic;
using UnityEngine;
using KSP.UI.Screens;

namespace Lonapse
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class LonapseAddon : MonoBehaviour, ISettingsHost
    {
        public const string Version = "1.5.1";

        // gate reasons (constant strings, no per-frame allocation)
        public const string GateOpenReason = "open";
        private const string RDisabled = "disabled", RMuted = "muted", RScene = "not flight", RNoVessel = "no vessel",
                             RNotLoaded = "not loaded", REva = "EVA", RNoCrew = "no crew", RWarp = "warp", RScenePlays = "Director Mode",
                             RPaused = "paused", RDestroyed = "vessel destroyed";

        public Settings settings;
        public StressModel stress;
        public readonly CrewRoster roster = new CrewRoster();
        public FlightSample sample;
        private readonly FlightSampler sampler = new FlightSampler();
        /// <summary>A rotor blade broke off in the air. The ship still flies, so it is no mayday.</summary>
        public bool BladeBroke(Part p) { return sampler.BladeBroke(p) && sample.valid && sample.heli && !sample.landed; }

        public VoiceChannel[] crew = new VoiceChannel[0];
        public VoiceChannel control, controlBed, staticCh, blackoutBedCh, blackoutBurstCh;
        public VoiceChannel crewBed;   // static loop under crew radio lines (radioStatic)
        public VoiceChannel[] beep = new VoiceChannel[0];
        public VoiceChannel computerCh;       // the beeps of MechJeb, apart so they do not wait for the talk
        public VoiceChannel[] allChannels = new VoiceChannel[0];

        public ChatterDirector director;
        public RuntimeVoice runtimeVoice;  // lines spoken at runtime by Piper: RuntimeVoice.Shared, kept across scenes
        public BeepDirector beeps;
        public BlackoutMachine blackout;
        private SettingsWindow window;
        private DebugOverlay overlay;
        public MouthDriver mouth;         // talking kerbals (jaw follows the playing voice line)
        public FaceDriver face;           // expression follows the line, head turns to the speaker
        public PortraitRefresh portraits; // portraits rendered again at the end of the frame, after the jaw and head writes
        public readonly CentrifugeReader spin = new CentrifugeReader();
        public RoverReader rover;          // the wheels, the drive and what happens on it
        public FlightLogWatcher flightLog; // writes the trip of the crew into the save
        public GameEventHub events;       // game events to director.PlayEvent
        private DeepFreezeBridge deepFreeze;   // DeepFreeze freeze and thaw as mod events, when it is installed
        public MechJebBridge mechJeb;          // MechJeb autopilots as mod events and mechjeb=1, when it is installed
        /// <summary>A DeepFreeze freeze or thaw is running or its line waits, or a cockpit warning sounds: the director
        /// starts no other talk.</summary>
        public bool ModHoldsAir { get { return deepFreeze != null && deepFreeze.Busy || warnings != null && warnings.HoldsAir; } }
        public CockpitWarnings warnings;   // the cockpit computer of a plane
        private bool eventsTickFailed;    // log a failing hub Tick once, never kill Update

        public bool gateOpen;
        public float gateGain;
        public string gateReason = RNoVessel;
        private bool silenced = true;
        public bool paused;
        private bool pauseEventFlag;
        private bool uiHidden;
        public bool settingsDirty;
        public float gameGain = 1f;
        private Vessel lastVessel;
        private Vessel destroyedVessel;   // gate stays closed for this vessel, even within the same frame
        private float activePartDiedAt = -100f;   // Time.unscaledTime a part of the active vessel blew up: a crash, not a recovery
        /// <summary>A destroyed probe counts as crashed when one of its parts blew up within this many s.</summary>
        private const float CrashPartWindow = 2f;
        private string silenceReason = "";  // gate reason at the last hard silence (warp end gets a ping)

        public bool stationMode;          // active vessel type is Station or Base
        public bool railsWarp;
        /// <summary>The time warp rate in a rails warp, else 1.</summary>
        public float warpRate = 1f;
        /// <summary>Rails warp with "Chatter during time warp" on: the gate stays open, calm chatter only. Events wait
        /// for the end of the warp, the alarm and the rover moments stay off.</summary>
        public bool warpChatter;
        private bool lastWarpChatter;
        public readonly DockingWatcher docking = new DockingWatcher();
        public readonly DockingGeometry dockGeo = new DockingGeometry();
        public readonly CalloutGate callouts = new CalloutGate();
        public readonly ChuteTracker chutes = new ChuteTracker();
        public VoiceChannel clickCh;
        public VoiceChannel calloutCh;    // callouts never wait for a free crew channel
        public VoiceChannel keyCh;        // 16: radio key-up and key-down (desk click or headset squelch)
        public VoiceChannel stepCh;       // footsteps, apart from the other effects
        public VoiceChannel groundCh;     // ground thuds, apart from sfxCh so a thud and a jetpack click never cut each other off
        public VoiceChannel thrustCh;     // jetpack thruster hiss loop on EVA
        public VoiceChannel breathCh;     // helmet breathing bed on EVA
        public VoiceChannel cabinCh;      // fan loop of the cabin in IVA
        public VoiceChannel cabinDownCh;  // the cabin power down, apart from the loop so the two can overlap
        public VoiceChannel cabinRattleCh;
        public VoiceChannel cabinSeparationCh;
        private readonly CabinAmbience cabin = new CabinAmbience();
        private readonly CabinStereo cabinStereo = new CabinStereo();
        private readonly List<ModuleEngines> cabinEngines = new List<ModuleEngines>();
        private Vessel cabinVessel;
        private int cabinPartCount = -1;
        private float cabinRattleLevel;

        // radio profile and signal
        public RadioProfile profile;
        public readonly SignalProvider signal = new SignalProvider();
        public readonly PlanWatcher plan = new PlanWatcher();
        public CountdownPlayer countdown;
        private ThrottleWatch throttle;
        public Subtitles subtitles = new Subtitles();
        public bool evaMode;              // gate open on an EVA kerbal with evaRadio on
        public bool launchPhase;          // from the pad until launchCapAlt (or landed again)
        private readonly RecentMax closing = new RecentMax(0.5f); // closing speed just before contact
        public float lastDockSpeed = -1f;
        private bool hardDockPending;
        private float listenerBase = -1f;
        private bool lastSubtitles;

        // probe mode: an uncrewed vessel with a probe core (minimumCrew 0) opens the gate in probe mode
        public bool probeMode;
        public bool frozenShip;           // nobody awake aboard, DeepFreeze has them frozen: only Mission Control talks (mod events, crew_lost)
        public bool touristCabin;         // probe mode with only tourists aboard: the probe flies, the tourists talk among themselves and to it
        public string probeCoreKey;       // ProbeCores key of the root-most probe core, null outside probe mode
        public ProbeSleepState probeSleepState = ProbeSleepState.Awake;
        private readonly ProbeSleep probeSleep = new ProbeSleep();
        // Milestones (session memory per vessel), rover moments and data beeps of the probe
        private readonly ProbeMilestones milestones = new ProbeMilestones();
        private readonly DataBeeps dataBeeps = new DataBeeps();
        private float probeMomentPoll;
        public double missionTime;        // s, active vessel mission time
        public double dayLength = ProbeRules.KerbinDay;    // seconds per day on the game clock
        private readonly List<ModuleCommand> probeCmds = new List<ModuleCommand>();
        private readonly List<string> probeNames = new List<string>();
        // probe voices: every core part root first, the voices that exist, and the result of the pick
        private readonly List<ProbeCorePart> probeCoreParts = new List<ProbeCorePart>();
        private static List<ProbeVoiceSpec> configVoices;   // LONAPSE_PROBE_VOICE nodes, read once per game session
        public ProbeVoiceRegistry probeVoices = new ProbeVoiceRegistry();

        // line memory: one for the game session, read from and written to PluginData/played.txt
        private static SceneMemory lineMemory;
        public static SceneMemory LineMemory { get { return lineMemory ?? (lineMemory = LoadLineMemory()); } }

        private static string LineMemoryPath
        {
            get { return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Settings.FilePath), "played.txt"); }
        }

        private static SceneMemory LoadLineMemory()
        {
            try
            {
                string p = LineMemoryPath;
                if (System.IO.File.Exists(p))
                {
                    // The tables can still be loading here. Preserve the previous pack's history until then.
                    string[] lines = System.IO.File.ReadAllLines(p);
                    SceneMemory m = SceneMemory.Parse(lines, Math.Max(0, lines.Length - SceneMemory.MaxEntries));
                    Log.Info("Line memory: " + m.Count + " scenes from " + p);
                    return m;
                }
            }
            catch (Exception e) { Log.Warn("Line memory could not be read, starting fresh: " + e.Message); }
            return new SceneMemory();
        }

        public static void SaveLineMemory()
        {
            if (lineMemory == null) return;
            try
            {
                string p = LineMemoryPath;
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(p));
                string tmp = p + ".tmp";
                System.IO.File.WriteAllLines(tmp, lineMemory.Serialize().ToArray());
                if (System.IO.File.Exists(p)) System.IO.File.Delete(p);
                System.IO.File.Move(tmp, p);
            }
            catch (Exception e) { Log.Warn("Line memory could not be saved: " + e.Message); }
        }
        public ProbeVoiceSpec probeVoice;                    // voice of the active probe, null without a core
        public string probeVoicePart;                        // part name of the core that decided it
        public string probeModuleName;                       // ModuleLonapse.displayName of that core, null without one
        public ProbeVoicePick.Why probeVoiceWhy;
        public string probeDefaultVoice;                     // what the pick gives without the player's own picks
        public ProbeVoicePick.Why probeDefaultWhy;
        private readonly List<int> probeStates = new List<int>();
        private readonly List<bool> probeHib = new List<bool>();
        private Vessel probeScanVessel;
        private int probeScanParts = -1;
        private bool probeDirty = true;
        private float probePollLeft;

        public VoiceChannel alarmCh;      // soft master alarm while a kerbal panics, far in the background
        private const float DockIntentRange = 600f;   // m, the port signs are read inside the furthest far callout
        /// <summary>An approach is on (from the approach call): other chatter waits.</summary>
        public bool DockingHoldsAir { get { return docking != null && settings != null && docking.HoldsChat(settings.tuning); } }
        private Vessel dockLogTarget;
        private bool dockEnterLogged;
        public int DockIntentFlags { get { return dockIntent; } }
        private int dockIntent;        // DockIntent flags of the nearest port pair, 0 beyond the approach distance
        public VoiceChannel sfxCh;        // short sound effects (hatch, SOI ping, flag, jetpack switch), no radio filtering
        public VoiceChannel airlockCh;    // airlock on dock and undock, apart from sfxCh so a later effect does not cut it off
        private float alarmHoldLeft;

        /// <summary>Extra answer delay of Mission Control far from Kerbin, see DcMath.LightDelay.</summary>
        public float LightDelay
        {
            get
            {
                if (!settings.lightDelay) return 0f;
                return DcMath.LightDelay(signal.homeKm, settings.tuning.lightDelayMax);
            }
        }

        /// <summary>Strength of MC dropouts: none at signal 0.6 or better, full at 0.</summary>
        public float Dropout
        {
            get
            {
                if (!settings.signalDropouts || settings.signalMode == "off") return 0f;
                return DcMath.Clamp01((0.6f - signal.signal) / 0.6f);
            }
        }

        /// <summary>Static level from the signal chain, 0 at full signal.</summary>
        public float StaticLevel { get { return signal.StaticLevel(settings); } }
        private float chutePollTimer;
        private readonly StagePoll stagePoll = new StagePoll();
        private bool started;
        /// <summary>True after Start succeeded (MouthDriver stays idle before that).</summary>
        public bool Started { get { return started; } }

        private KeyCode muteKey = KeyCode.Y;
        private KeyCode muteModifier = KeyCode.LeftAlt;
        private KeyCode countdownKey = KeyCode.C;
        private KeyCode countdownModifier = KeyCode.LeftAlt;

        private System.Random rng;

        /// <summary>
        /// The single condition every code path checks before it starts any sound.
        /// Gate open means: enabled, not muted, flight scene, loaded non-EVA active vessel with crew, warp ok.
        /// </summary>
        public bool CanStartAudio
        {
            get { return started && gateOpen && !paused && settings != null; }
        }

        /// <summary>MechJeb also beeps in time warp, when the talk is off: it is often MechJeb that warps.</summary>
        public bool ComputerMayBeep { get { return CanStartAudio || started && WarpCloses && !paused && settings != null; } }
        private bool WarpCloses { get { return ReferenceEquals(gateReason, RWarp); } }

        /// <summary>Director Mode closed the gate. Nobody talks by themselves, but the sounds of the ship and the suit go on.</summary>
        private bool ScenePlays { get { return ReferenceEquals(gateReason, RScenePlays); } }
        /// <summary>CanStartAudio for the sounds of the ship and the suit.</summary>
        public bool CanStartSounds { get { return CanStartAudio || started && ScenePlays && !paused && settings != null; } }

        /// <summary>A sound of the ship or the suit, not somebody who talks or the radio.</summary>
        private bool IsShipSound(VoiceChannel c)
        {
            return c.kind == ChannelKind.Sfx && !ReferenceEquals(c, blackoutBedCh) && !ReferenceEquals(c, blackoutBurstCh) || ReferenceEquals(c, breathCh);
        }

        // ---------------------------------------------------------------- lifecycle

        /// <summary>English mode as it plays: the setting, with Lonapse - English Voices installed.</summary>
        public bool EnglishActive { get { return RuntimeVoice.EnglishActive(settings.englishVoice); } }

        /// <summary>The running flight addon, for LonapseApi. Null outside flight.</summary>
        internal static LonapseAddon Instance;

        private void Awake()
        {
            Instance = this;
            Log.SetMainThread();
            try
            {
                ProbeLinesetNodes.Load();   // before the settings: a PROBE_VOICE there may name a lineset
                settings = Settings.Load();
                if (settings.migrated) { settings.migrated = false; settings.Save(); } // write the new keys once
                RuntimeVoiceHost.NoticeEnglishPack(settings);
                RuntimeVoice.Sniffs = settings.screams;
                RuntimeVoice.SetLanguage(EnglishActive); // nothing happens when the Space Center already set it
                Log.verbose = settings.verboseLog;
                RefreshKeys();
            }
            catch (Exception e)
            {
                Log.Exception("Awake", e);
                if (settings == null) settings = new Settings();
            }
        }

        /// <summary>The mod before the rename (GameData/Quindar, Quindar.dll) is still installed. Both would play at once.</summary>
        private static bool OldInstallLoaded()
        {
            try
            {
                foreach (AssemblyLoader.LoadedAssembly a in AssemblyLoader.loadedAssemblies)
                    if (a != null && a.name == "Quindar") return true;
            }
            catch (Exception) { }
            return false;
        }

        private void Start()
        {
            if (OldInstallLoaded())
            {
                // stay silent: the old copy runs its own audio. started stays false, so nothing plays from here.
                Log.Error("GameData/Quindar (the old name of this mod) is still installed. Delete that folder: Lonapse stays off until then.");
                try { ScreenMessages.PostScreenMessage("Lonapse: delete GameData/Quindar (old version), Lonapse is off until then", 15f); } catch (Exception) { }
                return;
            }
            try
            {
                rng = new System.Random(Environment.TickCount);
                Log.Info("Lonapse " + Version + " starting, settings: " + Settings.FilePath);
                ClipLibrary.Build();
                PhraseClips.SetMutedMods(settings.mutedMods);
                PhraseClips.Build();
                RebuildProbeVoices();

                stress = new StressModel(settings.tuning);
                ReadPhysicsGlobals();

                CreateChannels();
                Tuning tu0 = settings.tuning;
                throttle = new ThrottleWatch(tu0.throttleFullAt, tu0.throttleCutAt, 0.5f, 0.3f, tu0.throttleMinGap, 0.5f);
                // Keep the per-Kerbal voice spread at the original gender baselines. The mixer factor is
                // applied after the pitch safety floor, so lowering a slider stays audible.
                roster.genderPitchFemale = DcMath.GenderPitchFemale;
                roster.genderPitchMale = DcMath.GenderPitchMale;
                roster.personalityEffects = settings.personalityEffects;
                director = new ChatterDirector(this, rng);
                beeps = new BeepDirector(this, rng);
                countdown = new CountdownPlayer(this);
                blackout = new BlackoutMachine(this, rng);
                window = new SettingsWindow(this);
                overlay = new DebugOverlay(this);
                mouth = gameObject.AddComponent<MouthDriver>();
                mouth.host = this;
                face = gameObject.AddComponent<FaceDriver>();
                face.host = this;
                face.LoadMoods();
                portraits = gameObject.AddComponent<PortraitRefresh>();
                events = new GameEventHub();
                events.Init(this);
                events.play = director.PlayEvent;
                rover = new RoverReader();
                flightLog = new FlightLogWatcher(this);
                deepFreeze = new DeepFreezeBridge();
                deepFreeze.Init(this);
                mechJeb = new MechJebBridge();
                mechJeb.Init(this);

                LogGainInputs();
                Subscribe();
                if (ApplicationLauncher.Ready) window.CreateButton();
                started = true;
                Log.Info("Started. Mute hotkey: " + HotkeyText);
                LogBuildIdentity();
            }
            catch (Exception e)
            {
                started = false;
                Log.Error("Start failed, plugin stays silent: " + e);
            }
        }

        private void OnDestroy()
        {
            Log.Flush();
            if (ReferenceEquals(Instance, this)) Instance = null;
            started = false;
            gateOpen = false;
            DialogueTable.InRover = DialogueTable.OpenSeats = false;    // the Space Center uses the same tables
            if (countdown != null) countdown.Dispose();
            // the Piper processes stay for the next flight (RuntimeVoiceHost), only this flight's callbacks go
            try { if (runtimeVoice != null) runtimeVoice.DropCallbacks(); runtimeVoice = null; }
            catch (Exception e) { Log.Exception("OnDestroy.runtimeVoice", e); }
            try
            {
                for (int i = 0; i < allChannels.Length; i++) if (allChannels[i] != null) allChannels[i].Destroy();
            }
            catch (Exception e) { Log.Exception("OnDestroy.channels", e); }
            try { Unsubscribe(); } catch (Exception e) { Log.Exception("OnDestroy.events", e); }
            try { if (rover != null) rover.Dispose(); } catch (Exception e) { Log.Exception("OnDestroy.rover", e); }
            try { if (flightLog != null) flightLog.Dispose(); } catch (Exception e) { Log.Exception("OnDestroy.flightLog", e); }
            try { if (events != null) events.Dispose(); } catch (Exception e) { Log.Exception("OnDestroy.eventHub", e); }
            try { if (deepFreeze != null) deepFreeze.Dispose(); } catch (Exception e) { Log.Exception("OnDestroy.deepFreeze", e); }
            try { if (window != null) { window.ReleaseLock(); window.RemoveButton(); } } catch (Exception e) { Log.Exception("OnDestroy.button", e); }
            try { InputLockManager.RemoveControlLock("Lonapse_window"); } catch (Exception) { }
            try { if (settingsDirty && settings != null) settings.Save(); } catch (Exception e) { Log.Exception("OnDestroy.save", e); }
            try { SaveLineMemory(); } catch (Exception e) { Log.Exception("OnDestroy.lineMemory", e); }
        }

        private void CreateChannels()
        {
            Tuning tu = settings.tuning;
            Transform t = transform;
            crew = new VoiceChannel[6];   // talk uses three at most (maxCrewVoices), in a crash a whole crew screams
            for (int i = 0; i < crew.Length; i++)
                crew[i] = new VoiceChannel(t, "crew" + i, ChannelKind.Crew, 64, tu.crewHp, tu.crewLpCalm, 0f, true);
            control = new VoiceChannel(t, "control", ChannelKind.Control, 80, tu.controlHp, tu.controlLp, tu.controlDistortion, false);
            controlBed = new VoiceChannel(t, "controlBed", ChannelKind.ControlBed, 100, 300f, 3500f, 0.2f, false);
            beep = new VoiceChannel[2];
            for (int i = 0; i < 2; i++)
                beep[i] = new VoiceChannel(t, "beep" + i, ChannelKind.Beep, 100, 250f, 6000f, 0.08f, false);
            computerCh = new VoiceChannel(t, "computer", ChannelKind.Beep, 100, 250f, 6000f, 0.08f, false);
            staticCh = new VoiceChannel(t, "static", ChannelKind.Static, 100, 200f, 5000f, 0.4f, false);
            blackoutBedCh = new VoiceChannel(t, "blackoutBed", ChannelKind.Sfx, 101, 200f, 5000f, 0.4f, false);
            blackoutBurstCh = new VoiceChannel(t, "blackoutBurst", ChannelKind.Sfx, 101, 200f, 5000f, 0.4f, false);
            crewBed = new VoiceChannel(t, "crewBed", ChannelKind.Static, 100, 300f, 3500f, 0.2f, false);
            // dedicated intercom click source, so a click is never skipped when crew channels are busy
            clickCh = new VoiceChannel(t, "intercomClick", ChannelKind.IntercomClick, 90, 150f, 9000f, 0f, false);
            calloutCh = new VoiceChannel(t, "callout", ChannelKind.Crew, 40, tu.crewHp, tu.crewLpCalm, 0f, true);
            keyCh = new VoiceChannel(t, "radioKey", ChannelKind.Static, 70, 200f, 8000f, 0f, false);
            breathCh = new VoiceChannel(t, "breath", ChannelKind.Breath, 110, 100f, 4000f, 0f, false);
            stepCh = new VoiceChannel(t, "footstep", ChannelKind.Sfx, 94, 10f, 22000f, 0f, false);
            groundCh = new VoiceChannel(t, "groundThud", ChannelKind.Sfx, 96, 10f, 22000f, 0f, false);
            thrustCh = new VoiceChannel(t, "jetpackThrust", ChannelKind.Sfx, 96, 10f, 22000f, 0f, false);
            alarmCh = new VoiceChannel(t, "alarm", ChannelKind.Breath, 125, 300f, 3500f, 0f, false);
            sfxCh = new VoiceChannel(t, "sfx", ChannelKind.Sfx, 95, 10f, 22000f, 0f, false);
            airlockCh = new VoiceChannel(t, "airlock", ChannelKind.Sfx, 95, 10f, 22000f, 0f, false);
            cabinCh = new VoiceChannel(t, "cabin", ChannelKind.Sfx, 115, 10f, 22000f, 0f, false);
            cabinDownCh = new VoiceChannel(t, "cabinPowerDown", ChannelKind.Sfx, 115, 10f, 22000f, 0f, false);
            cabinRattleCh = new VoiceChannel(t, "cabinRattle", ChannelKind.Sfx, 115, 10f, 22000f, 0f, false);
            cabinSeparationCh = new VoiceChannel(t, "cabinSeparation", ChannelKind.Sfx, 94, 10f, 22000f, 0f, false);
            warnings = new CockpitWarnings(this, t);
            var all = new List<VoiceChannel>(crew);
            all.AddRange(new VoiceChannel[] { warnings.voice, warnings.shaker, control, controlBed, beep[0], beep[1], computerCh, staticCh, blackoutBedCh, blackoutBurstCh, crewBed, clickCh, calloutCh, keyCh, breathCh, alarmCh, sfxCh, airlockCh, thrustCh, groundCh, stepCh, cabinCh, cabinDownCh, cabinRattleCh, cabinSeparationCh });
            allChannels = all.ToArray();
        }

        private void ReadPhysicsGlobals()
        {
            try
            {
                stress.qvMin = PhysicsGlobals.CommNetQTimesVelForBlackoutMin;
                stress.qvMax = PhysicsGlobals.CommNetQTimesVelForBlackoutMax;
                stress.tempForBlackout = PhysicsGlobals.CommNetTempForBlackout;
                stress.densityForBlackout = PhysicsGlobals.CommNetDensityForBlackout;
            }
            catch (Exception e)
            {
                Log.Warn("PhysicsGlobals blackout thresholds unavailable (" + e.Message + "), using Physics.cfg defaults");
            }
            Log.Info("Blackout thresholds: qv " + stress.qvMin + ".." + stress.qvMax + ", temp " + stress.tempForBlackout + " K, density " + stress.densityForBlackout);
        }

        /// <summary>Logs which DLL build is loaded, so a swapped file on disk shows up in KSP.log.</summary>
        private static bool buildIdentityLogged;
        private void LogBuildIdentity()
        {
            if (buildIdentityLogged) return;
            buildIdentityLogged = true;
            try
            {
                var asm = typeof(LonapseAddon).Assembly;
                string path = asm.Location;
                string stamp = string.IsNullOrEmpty(path) || !System.IO.File.Exists(path)
                    ? "unknown" : System.IO.File.GetLastWriteTimeUtc(path).ToString("yyyy-MM-dd HH:mm:ss") + " UTC";
                Log.Info("Loaded build " + asm.ManifestModule.ModuleVersionId + ", DLL written " + stamp);
            }
            catch (Exception e) { Log.Warn("Could not read build identity: " + e.GetType().Name); }
        }

        private void LogGainInputs()
        {
            try
            {
                Log.Info("Gain inputs: AudioListener.volume " + AudioListener.volume.ToString("0.00") +
                         ", MASTER_VOLUME " + GameSettings.MASTER_VOLUME.ToString("0.00") +
                         ", VOICE_VOLUME " + GameSettings.VOICE_VOLUME.ToString("0.00") +
                         ", useGameVolume " + settings.useGameVolume);
            }
            catch (Exception e) { Log.Exception("LogGainInputs", e); }
        }

        public void RefreshKeys()
        {
            muteKey = settings.MuteKeyCode;
            muteModifier = settings.MuteModifierCode;
            countdownKey = settings.CountdownKeyCode;
            countdownModifier = settings.CountdownModifierCode;
        }

        public string CountdownKeyText
        {
            get { return KeyText(countdownKey, countdownModifier); }
        }

        public string HotkeyText
        {
            get { return KeyText(muteKey, muteModifier); }
        }

        internal static string KeyText(KeyCode key, KeyCode modifier)
        {
            return key == KeyCode.None ? "none" : (modifier == KeyCode.None ? "" : modifier + "+") + key;
        }

        // ---------------------------------------------------------------- events

        private void Subscribe()
        {
            GameEvents.onVesselChange.Add(OnVesselChange);
            GameEvents.onVesselWillDestroy.Add(OnVesselWillDestroy);
            GameEvents.onVesselCrewWasModified.Add(OnVesselCrewWasModified);
            GameEvents.onVesselWasModified.Add(OnVesselWasModified);
            GameEvents.onPartUndock.Add(OnPartUndock);
            GameEvents.onCommandSeatInteractionEnter.Add(OnSeat);
            GameEvents.onPartDeCouple.Add(OnPartDeCouple);
            GameEvents.onVesselGoOffRails.Add(OnVesselGoOffRails);
            GameEvents.onCrewOnEva.Add(OnCrewMoved);
            GameEvents.onCrewOnEva.Add(OnCrewOnEva);
            GameEvents.onCrewOnEva.Add(OnHatchExit);
            GameEvents.afterFlagPlanted.Add(OnFlagPlanted);
            GameEvents.onCrewBoardVessel.Add(OnCrewMoved);
            GameEvents.onCrewBoardVessel.Add(OnHatchBoard);
            GameEvents.onPartCouple.Add(OnPartCouple);
            GameEvents.onDockingComplete.Add(OnDockingComplete);
            GameEvents.onCrewTransferred.Add(OnCrewTransferred);
            GameEvents.onStageActivate.Add(OnStageActivate);
            GameEvents.onVesselSituationChange.Add(OnSituationChange);
            GameEvents.onPartDie.Add(OnPartDie);
            GameEvents.onGamePause.Add(OnGamePause);
            GameEvents.onGameUnpause.Add(OnGameUnpause);
            GameEvents.onHideUI.Add(OnHideUI);
            GameEvents.onShowUI.Add(OnShowUI);
            GameEvents.onGUIApplicationLauncherReady.Add(OnAppLauncherReady);
            GameEvents.onGUIApplicationLauncherDestroyed.Add(OnAppLauncherDestroyed);
        }

        private void Unsubscribe()
        {
            GameEvents.onVesselChange.Remove(OnVesselChange);
            GameEvents.onVesselWillDestroy.Remove(OnVesselWillDestroy);
            GameEvents.onVesselCrewWasModified.Remove(OnVesselCrewWasModified);
            GameEvents.onVesselWasModified.Remove(OnVesselWasModified);
            GameEvents.onPartUndock.Remove(OnPartUndock);
            GameEvents.onCommandSeatInteractionEnter.Remove(OnSeat);
            GameEvents.onPartDeCouple.Remove(OnPartDeCouple);
            GameEvents.onVesselGoOffRails.Remove(OnVesselGoOffRails);
            GameEvents.onCrewOnEva.Remove(OnCrewMoved);
            GameEvents.onCrewOnEva.Remove(OnCrewOnEva);
            GameEvents.onCrewOnEva.Remove(OnHatchExit);
            GameEvents.afterFlagPlanted.Remove(OnFlagPlanted);
            GameEvents.onCrewBoardVessel.Remove(OnCrewMoved);
            GameEvents.onCrewBoardVessel.Remove(OnHatchBoard);
            GameEvents.onPartCouple.Remove(OnPartCouple);
            GameEvents.onDockingComplete.Remove(OnDockingComplete);
            GameEvents.onCrewTransferred.Remove(OnCrewTransferred);
            GameEvents.onStageActivate.Remove(OnStageActivate);
            if (mechJeb != null) mechJeb.Dispose();
            GameEvents.onVesselSituationChange.Remove(OnSituationChange);
            GameEvents.onPartDie.Remove(OnPartDie);
            GameEvents.onGamePause.Remove(OnGamePause);
            GameEvents.onGameUnpause.Remove(OnGameUnpause);
            GameEvents.onHideUI.Remove(OnHideUI);
            GameEvents.onShowUI.Remove(OnShowUI);
            GameEvents.onGUIApplicationLauncherReady.Remove(OnAppLauncherReady);
            GameEvents.onGUIApplicationLauncherDestroyed.Remove(OnAppLauncherDestroyed);
        }

        private void OnVesselChange(Vessel v) { roster.dirty = true; switchAt = Time.unscaledTime; }
        private void OnVesselCrewWasModified(Vessel v) { roster.dirty = true; }
        private void OnVesselWasModified(Vessel v) { roster.dirty = true; dockGeo.dirty = true; }

        // Fires before the vessel splits, also for a decoupler used from the part menu or an action group
        private void OnPartDeCouple(Part p)
        {
            try { NoteSplit(p != null ? p.vessel : null); }
            catch (Exception e) { Log.Exception("OnPartDeCouple", e); }
        }

        /// <summary>Remembers how the active vessel was when it split. The first note counts: the staging event of the
        /// same split can come after it, with the new vessel.</summary>
        private void NoteSplit(Vessel v)
        {
            if (!started || v == null || !ReferenceEquals(v, FlightGlobals.ActiveVessel)) return;
            float now = Time.unscaledTime;
            if (now - splitAt < 0.1f) return;
            splitAt = now;
            splitGrounded = v.situation == Vessel.Situations.LANDED || v.situation == Vessel.Situations.SPLASHED
                            || v.situation == Vessel.Situations.PRELAUNCH;
            splitClimb = v.verticalSpeed;
        }

        private void OnPartUndock(Part p)
        {
            try { NoteSplit(p != null ? p.vessel : null); }
            catch (Exception e) { Log.Exception("OnPartUndock split", e); }
            roster.dirty = true;
            dockGeo.dirty = true;
            // moving away from the ship we just left must not trigger an approach call
            try
            {
                if (p != null && (ReferenceEquals(p.vessel, FlightGlobals.ActiveVessel) || stageVesselParts.Contains(p.flightID)))
                {
                    stagePoll.TopologyChanged(Time.unscaledTime);
                    docking.Reset();
                    dockShipA = dockShipB = null;
                    if (SeatedKerbal.Is(p)) { Log.Info(p.partInfo.title + " left a command seat"); return; }
                    Log.Info("Undocked: " + (p.partInfo != null ? p.partInfo.title : p.name));
                    PlaySfx("sfx/airlock_undock");
                    director.NoteUndock();
                }
            }
            catch (Exception e) { Log.Exception("OnPartUndock", e); }
        }
        /// <summary>A kerbal gets in or out of a command seat. KSP has its own event for stepping out, anything else threw it out.</summary>
        private void OnSeat(KerbalEVA eva, bool enter)
        {
            try
            {
                if (!started || director == null || eva == null || eva.part == null || eva.part.protoModuleCrew == null || eva.part.protoModuleCrew.Count == 0) return;
                bool fell = !enter && !ReferenceEquals(eva.fsm.LastEvent, eva.On_seatDeboard);
                if (enter || fell) director.NoteSeat(eva.part, eva.part.protoModuleCrew[0].name, fell);
            }
            catch (Exception e) { Log.Exception("OnSeat", e); }
        }

        private void OnCrewMoved(GameEvents.FromToAction<Part, Part> a) { roster.dirty = true; }

        /// <summary>A kerbal goes out: the hatch opens.</summary>
        private void OnHatchExit(GameEvents.FromToAction<Part, Part> a)
        {
            try { if (started && a.to != null && a.to.vessel != null) director.LeftCabin(a.to.vessel.vesselName); }
            catch (Exception e) { Log.Exception("LeftCabin", e); }
            try { if (started && InvolvesActive(a)) { PlaySfx("sfx/hatch_open", settings.hatchSfx, settings.hatchVolume); director.NoteHatch(true, null); } }
            catch (Exception e) { Log.Exception("OnHatchExit", e); }
        }

        /// <summary>A kerbal comes back in: the hatch closes.</summary>
        private void OnHatchBoard(GameEvents.FromToAction<Part, Part> a)
        {
            try { if (started && InvolvesActive(a)) { PlaySfx("sfx/hatch_close", settings.hatchSfx, settings.hatchVolume); director.NoteHatch(false, a.from.vessel != null ? a.from.vessel.vesselName : null); } }
            catch (Exception e) { Log.Exception("OnHatchBoard", e); }
        }

        /// <summary>An airlock sound on its own channel. Same gate as every other sound, and the setting.</summary>
        private void PlaySfx(string folder) { PlaySfx(folder, settings.dockingSfx, settings.dockingVolume, 1f, airlockCh); }

        /// <summary>The small sounds of the readouts: contact light, fuel light, data saved, program alarm.</summary>
        public void PlayReadSfx(string folder) { PlaySfx(folder, true); }

        /// <summary>The ping of a new sphere of influence. Called by the event hub.</summary>
        public void PlaySoiSfx() { PlaySfx("sfx/soi_change", settings.soiSfx); }

        /// <summary>Slider value to linear gain: the default slider position (80%) is gain 1, as loud as before the sliders.</summary>
        private static float SliderGain(float slider) { return slider / Settings.SfxVolumeDefault; }

        private void PlaySfx(string folder, bool enabled) { PlaySfx(folder, enabled, Settings.SfxVolumeDefault); }

        private void PlaySfx(string folder, bool enabled, float slider) { PlaySfx(folder, enabled, slider, 1f); }

        private void PlaySfx(string folder, bool enabled, float slider, float scale) { PlaySfx(folder, enabled, slider, scale, sfxCh); }

        private void PlaySfx(string folder, bool enabled, float slider, float scale, VoiceChannel ch)
        {
            if (!CanStartSounds || !enabled) return;
            AudioClip c = ClipLibrary.Next(folder, rng);
            if (c == null) return;
            ch.userGain = SliderGain(slider);
            ch.Play(c, DcMath.Clamp01(scale), 1f, false, 0f);
            Log.Info("Sound effect: " + folder);
        }

        /// <summary>A kerbal goes out: the director keeps the time, for the lines that fit only the start of an EVA.</summary>
        private void OnCrewOnEva(GameEvents.FromToAction<Part, Part> a)
        {
            try
            {
                Vessel ev = a.to != null ? a.to.vessel : null;
                if (ev == null || director == null) return;
                // The new EVA vessel can still be initializing its situation.
                Vessel source = a.from != null ? a.from.vessel : null;
                foreach (ProtoCrewMember pcm in ev.RealCrew()) director.NoteEvaStart(pcm.name, source ?? ev);
            }
            catch (Exception e) { Log.Exception("OnCrewOnEva", e); }
        }

        private Vessel flagEvaVessel;
        private KerbalEVA flagEva;
        private bool flagPlanting;     // the EVA kerbal is turning to plant or planting, last frame
        private bool flagSfxPlayed;    // the flag sound played at the press, so afterFlagPlanted stays quiet

        /// <summary>
        /// The flag sound starts when the kerbal starts to plant (the Plant Flag button). KSP fires afterFlagPlanted
        /// only after the planting animation and the naming dialog, which is too late for the sound. The press puts
        /// the kerbal's state machine in st_flagAcquireHeading, then st_flagPlant: the first frame in either plays it.
        /// </summary>
        private void TickFlagPress(Vessel v)
        {
            try
            {
                if (v == null || !v.isEVA) { flagEvaVessel = null; flagEva = null; flagPlanting = false; return; }
                if (!ReferenceEquals(v, flagEvaVessel)) { flagEvaVessel = v; flagEva = v.FindPartModuleImplementing<KerbalEVA>(); }
                KerbalEVA eva = flagEva;
                KFSMState st = eva != null && eva.fsm != null ? eva.fsm.CurrentState : null;
                bool now = st != null && (ReferenceEquals(st, eva.st_flagAcquireHeading) || ReferenceEquals(st, eva.st_flagPlant));
                if (now && !flagPlanting)
                {
                    PlaySfx("sfx/flag_plant", settings.flagSfx);
                    flagSfxPlayed = true;
                }
                flagPlanting = now;
            }
            catch (Exception e) { flagEva = null; Log.Exception("TickFlagPress", e); }
        }

        private bool thudAirborne;      // the EVA kerbal was off the ground last frame
        private float thudAirTime;      // s in the air since the last landing
        private float thudFallSpeed;    // fastest downward speed in that time, m/s
        private bool thudRagdollSeen;   // this ragdoll episode already had its thud
        private float thudLastLight = -1e9f;
        private float lastThudTime = -1e9f;     // a thud and a footstep never play together

        private static bool IsOnLadder(KerbalEVA eva)
        {
            try { return eva.OnALadder; } catch (Exception) { return false; }
        }

        private KFSMState stepPrevState;       // state of the EVA kerbal last frame
        private float stepDist;                // m walked or run since the last step
        private float lastStepTime = -1e9f;
        private float stepAir;                 // s off the ground since the last touchdown
        private bool stepPrevLanded;
        private float stepLandedTime = -1e9f;  // last time the kerbal stood on the ground
        private bool stepWalking;
        private string stepGait;               // name of the gait animation that sets the rhythm
        private int stepGaitIndex;             // half cycles of that animation so far

        private static void PickGait(KerbalAnimationState k, string name, ref string best, ref float bestWeight, ref float cycles)
        {
            if (k == null) return;
            UnityEngine.AnimationState s = k.State;
            if (s == null || !s.enabled || s.weight <= bestWeight) return;
            best = name; bestWeight = s.weight; cycles = s.normalizedTime;
        }

        /// <summary>The gait animation with the most weight (above 0.5), and how many cycles it has played.</summary>
        private static bool ReadGaitAnimation(KerbalEVA eva, out string name, out float cycles)
        {
            name = null; cycles = 0f;
            try
            {
                KerbalAnimationManager am = eva.Animations;
                if (am == null) return false;
                float w = 0.5f;
                PickGait(am.walkFwd, "walkFwd", ref name, ref w, ref cycles);
                PickGait(am.run, "run", ref name, ref w, ref cycles);
                PickGait(am.walkBack, "walkBack", ref name, ref w, ref cycles);
                PickGait(am.strafeLeft, "strafeLeft", ref name, ref w, ref cycles);
                PickGait(am.strafeRight, "strafeRight", ref name, ref w, ref cycles);
                return name != null;
            }
            catch (Exception) { name = null; return false; }
        }

        /// <summary>
        /// Footsteps from real ground contact, not from state names. Walking and running: one step per stride length of
        /// distance while the kerbal stands on the ground (a short loss of contact under 0.3 s does not count, a
        /// walking kerbal flickers between landed and flying). Low gravity: KSP bounds, and a step is the touchdown
        /// after a bound, when the ground flag turns on. Never a step in the air, on a ladder, in a ragdoll, under
        /// jetpack thrust, or within 0.4 s of a thud. Every change of state is logged so a wrong guess can be seen.
        /// </summary>
        private void TickFootsteps(Vessel v, float dt)
        {
            try
            {
                KerbalEVA eva = flagEva;
                KFSMState st = eva != null && eva.fsm != null ? eva.fsm.CurrentState : null;
                if (v == null || !v.isEVA || !evaMode || !sample.valid || st == null || sample.evaRagdoll || IsOnLadder(eva))
                {
                    stepPrevState = null; stepDist = 0f; stepAir = 0f; stepPrevLanded = sample.landed; stepWalking = false;
                    return;
                }
                Tuning tu = settings.tuning;
                float now = Time.unscaledTime;
                bool boundGr = ReferenceEquals(st, eva.st_bound_gr_acd) || ReferenceEquals(st, eva.st_bound_gr_fps);
                bool boundNow = boundGr || ReferenceEquals(st, eva.st_bound_fl);
                bool boundPrev = stepPrevState != null && (ReferenceEquals(stepPrevState, eva.st_bound_gr_acd)
                    || ReferenceEquals(stepPrevState, eva.st_bound_gr_fps) || ReferenceEquals(stepPrevState, eva.st_bound_fl));
                if (!ReferenceEquals(st, stepPrevState) && !boundNow && !boundPrev)
                    Log.Info("Footstep state: " + (stepPrevState != null ? stepPrevState.name : "-") + " -> " + st.name
                             + " (speed " + sample.srfSpeed.ToString("0.0") + " m/s, landed " + sample.landed + ")");
                bool landed = sample.landed;
                bool step = false, touchdown = false;
                float vol = 0.5f;

                if (landed) stepLandedTime = now;
                else stepAir += dt;
                if (landed && !stepPrevLanded)
                {
                    // touchdown after a bound, a jump or a short hop: one step, whatever state the kerbal was in (on a low
                    // gravity body a long bound goes through Landing or Idle (Floating)). A walking kerbal that flickers
                    // off the ground for a moment has a short stepAir, so it is no touchdown.
                    if (stepAir >= 0.15f) { step = true; touchdown = true; vol = 0.8f; }
                    stepAir = 0f;
                }
                stepPrevLanded = landed;

                float speed = (float)sample.srfSpeed;
                // only the real Walk and Run states: Jumping, Landing and Idle (Floating) are not steps of a gait
                bool inRun = ReferenceEquals(st, eva.st_run_acd) || ReferenceEquals(st, eva.st_run_fps);
                bool inWalk = ReferenceEquals(st, eva.st_walk_acd) || ReferenceEquals(st, eva.st_walk_fps);
                bool walking = (inRun || inWalk) && now - stepLandedTime < 0.3f && !sample.evaThrusting && speed > 0.3f;
                if (walking)
                {
                    bool run = inRun;
                    vol = run ? 0.95f : 0.7f;
                    string gait; float cycles;
                    if (ReadGaitAnimation(eva, out gait, out cycles))
                    {
                        // the playing gait animation (forward, back, left, right, run) sets the rhythm: two steps a cycle
                        int idx = (int)Math.Floor((cycles + tu.stepAnimOffset) * 2f);
                        if (!string.Equals(gait, stepGait))
                        {
                            Log.Info("Footstep gait: " + gait + (run ? " (run)" : " (walk)"));
                            stepGait = gait;
                        }
                        else if (idx > stepGaitIndex) step = true;
                        stepGaitIndex = idx;
                        stepDist = 0f;
                    }
                    else
                    {
                        // no animation found: one step per stride length of distance
                        stepGait = null;
                        float len = Math.Max(0.2f, run ? tu.stepLengthRun : tu.stepLengthWalk);
                        if (!stepWalking) stepDist = len * 0.6f;      // the first step comes soon after the start
                        stepDist += speed * dt;
                        if (stepDist >= len) { stepDist -= len; step = true; }
                    }
                }
                else { stepDist = 0f; stepGait = null; }
                stepWalking = walking;
                stepPrevState = st;
                if (!step || now - lastStepTime < (touchdown ? tu.stepMinGapBound : tu.stepMinGap) || now - lastThudTime < 0.4f) return;
                lastStepTime = now;
                PlaySfx("sfx/footstep", settings.footstepSfx, settings.footstepVolume, vol, stepCh);
            }
            catch (Exception e) { stepPrevState = null; Log.Exception("TickFootsteps", e); }
        }

        /// <summary>
        /// Two ground sounds for an EVA kerbal. A heavy thud when a ragdoll begins on the ground (a fall or a trip, the
        /// same moment as the eva_fall lines). A light thud, louder with the fall speed, when a hop or a jetpack flight
        /// ends. A landing needs a minimum time in the air and fall speed (thudMinAir, thudMinSpeed), so the small hops
        /// of low gravity and the steps of a walk stay quiet.
        /// </summary>
        private void TickGroundThud(Vessel v, float dt)
        {
            try
            {
                if (v == null || !v.isEVA || !evaMode || !sample.valid)
                {
                    thudAirborne = false; thudAirTime = 0f; thudFallSpeed = 0f; thudRagdollSeen = false;
                    return;
                }
                Tuning tu = settings.tuning;
                float now = Time.unscaledTime;
                if (!sample.landed)
                {
                    thudAirborne = true;
                    thudAirTime += dt;
                    // a new fall after a flight is a new episode, also when the kerbal never stood up in between.
                    // The short bounce right after an impact (under 0.5 s) still belongs to the old one.
                    if (thudRagdollSeen && (!sample.evaRagdoll || thudAirTime > 0.5f)) thudRagdollSeen = false;
                    float down = (float)Math.Max(0.0, -sample.vs);
                    if (down > thudFallSpeed) thudFallSpeed = down;
                    return;
                }
                float span = Math.Max(0.1f, tu.thudHardSpeed - tu.thudMinSpeed);
                float k = DcMath.Clamp01((thudFallSpeed - tu.thudMinSpeed) / span);
                if (sample.evaRagdoll)
                {
                    if (!thudRagdollSeen)
                    {
                        thudRagdollSeen = true;
                        lastThudTime = now;
                        Log.Info("Ground thud (fall): air " + thudAirTime.ToString("0.0") + " s, " + thudFallSpeed.ToString("0.0") + " m/s");
                        PlaySfx("sfx/thud_heavy", settings.thudSfx, settings.thudVolume, 0.6f + 0.4f * DcMath.Clamp01(thudFallSpeed / tu.thudHardSpeed), groundCh);
                    }
                }
                else
                {
                    thudRagdollSeen = false;
                    bool ok = thudAirTime >= tu.thudMinAir && thudFallSpeed >= tu.thudMinSpeed && now - thudLastLight > 0.3f;
                    if (thudAirborne && thudAirTime >= 0.3f)
                        Log.Info("Ground thud (landing): air " + thudAirTime.ToString("0.0") + " s, " + thudFallSpeed.ToString("0.0") + " m/s, " + (ok ? "played" : "too soft or too short"));
                    if (thudAirborne && ok)
                    {
                        thudLastLight = now;
                        lastThudTime = now;
                        PlaySfx("sfx/thud_light", settings.thudSfx, settings.thudVolume, 0.35f + 0.65f * k, groundCh);
                    }
                }
                thudAirborne = false; thudAirTime = 0f; thudFallSpeed = 0f;
            }
            catch (Exception e) { thudAirborne = false; Log.Exception("TickGroundThud", e); }
        }

        private int jetpackState = -1;     // -1 unknown (new EVA kerbal), 0 off, 1 on, as last seen
        private KerbalEVA jetpackEva;      // the kerbal that state belongs to

        /// <summary>
        /// The jetpack sound plays when the deployed state flips. The first frame on a kerbal only reads the state,
        /// so going out on EVA or switching to another kerbal stays quiet. Uses the kerbal found by TickFlagPress.
        /// </summary>
        private void TickJetpackSwitch(Vessel v)
        {
            try
            {
                if (v == null || !v.isEVA || flagEva == null) { jetpackState = -1; return; }
                if (!ReferenceEquals(flagEva, jetpackEva)) { jetpackEva = flagEva; jetpackState = -1; }
                int now = flagEva.JetpackDeployed ? 1 : 0;
                if (jetpackState >= 0 && now != jetpackState)
                    PlaySfx(now == 1 ? "sfx/jetpack_on" : "sfx/jetpack_off", settings.jetpackSfx, settings.jetpackVolume);
                jetpackState = now;
            }
            catch (Exception e) { jetpackState = -1; Log.Exception("TickJetpackSwitch", e); }
        }

        /// <summary>A flag stands: Mission Control and the kerbal who planted it have something to say.</summary>
        private void OnFlagPlanted(FlagSite f)
        {
            try
            {
                if (!started || f == null) return;
                // the sound already played at the press. Only when that was missed does it come now.
                if (!flagSfxPlayed) PlaySfx("sfx/flag_plant", settings.flagSfx);
                flagSfxPlayed = false;
                if (director == null) return;
                string flag = f.vessel != null ? f.vessel.vesselName : null;
                Log.Info("Flag planted by " + (f.placedBy ?? "?") + ": " + (flag ?? "?"));
                director.RuntimeFlag(f.placedBy, flag);
            }
            catch (Exception e) { Log.Exception("OnFlagPlanted", e); }
        }
        private bool InvolvesActive(GameEvents.FromToAction<Part, Part> a)
        {
            Vessel av = FlightGlobals.ActiveVessel;
            if (av == null) return false;
            return (a.from != null && ReferenceEquals(a.from.vessel, av)) || (a.to != null && ReferenceEquals(a.to.vessel, av));
        }

        /// <summary>Contact (fires before the merge): the roster changes and the jolt must not count as stress.</summary>
        private void OnPartCouple(GameEvents.FromToAction<Part, Part> a)
        {
            roster.dirty = true;
            dockGeo.dirty = true;
            try
            {
                if (!started || !InvolvesActive(a)) return;
                stagePoll.TopologyChanged(Time.unscaledTime);
                // KSP couples a kerbal to a command seat the same way as a ship to a port
                if (SeatedKerbal.Is(a.from) || SeatedKerbal.Is(a.to)) { stress.QuietMotion(settings.tuning.dockQuietTime); return; }
                PlaySfx("sfx/airlock_dock");
                Tuning tu = settings.tuning;
                // The closing speed of the last half second decides between soft capture and hard dock
                lastDockSpeed = closing.Max;
                float imp = StressModel.DockImpulse(lastDockSpeed, tu.dockSoftSpeed, tu.dockHardSpeed, tu.impulseDockHard);
                stress.QuietMotion(tu.dockQuietTime);
                hardDockPending = lastDockSpeed >= tu.dockHardSpeed;
                if (hardDockPending && director != null) director.GaspHardDock();
                if (imp > 0f)
                {
                    spin.Hit();
                    stress.AddImpulse(imp, true); // critical: passes the docking quiet window
                    Log.Info("Dock contact at " + lastDockSpeed.ToString("0.00") + " m/s, impulse " + imp.ToString("0.00") + (hardDockPending ? " (hard dock)" : ""));
                }
            }
            catch (Exception e) { Log.Exception("OnPartCouple", e); }
        }

        private void OnDockingComplete(GameEvents.FromToAction<Part, Part> a)
        {
            roster.dirty = true;
            dockGeo.dirty = true;
            try
            {
                if (!started || !InvolvesActive(a)) return;
                stress.QuietMotion(settings.tuning.dockQuietTime);
                docking.OnDocked();
                dockShipA = dockShipB = null;
                Log.Info("Docking complete");
                director.EnqueueDocked(hardDockPending, lastDockSpeed); // checks CanStartAudio itself
                hardDockPending = false;
            }
            catch (Exception e) { Log.Exception("OnDockingComplete", e); }
        }

        private void OnCrewTransferred(GameEvents.HostedFromToAction<ProtoCrewMember, Part> a) { roster.dirty = true; }

        private void OnVesselWillDestroy(Vessel v)
        {
            try
            {
                if (v != null && ReferenceEquals(v, FlightGlobals.ActiveVessel))
                {
                    // a probe that blew up, not one that was recovered or removed: Mission Control lost it
                    bool broke = !v.isEVA && Time.unscaledTime - activePartDiedAt < CrashPartWindow, crashed = probeMode && broke;
                    if (broke && director != null) director.NoteCrash(v);
                    destroyedVessel = v;
                    gateOpen = false;
                    gateReason = RDestroyed;
                    SilenceAfterCrash(RDestroyed);
                    if (crashed && director != null) director.OnVesselLost(v.mainBody != null && !ReferenceEquals(v.mainBody, FlightGlobals.GetHomeBody()));
                }
            }
            catch (Exception e) { Log.Exception("OnVesselWillDestroy", e); }
        }

        private void OnVesselGoOffRails(Vessel v)
        {
            try { if (stress != null && ReferenceEquals(v, FlightGlobals.ActiveVessel)) stress.StartWarmup(); }
            catch (Exception e) { Log.Exception("OnVesselGoOffRails", e); }
        }

        private void OnStageActivate(int stage)
        {
            try
            {
                if (!started) return;
                NoteSplit(FlightGlobals.ActiveVessel);
                stress.AddImpulse(settings.tuning.impulseStage);
                stagePoll.Activated(Time.unscaledTime);
                PlayCabinSeparation(stage);
                if (face != null) face.Happened("staging");
                beeps.OnStage(stage, null, mechJeb != null && mechJeb.Staged()); // checks the gate itself and logs every outcome
            }
            catch (Exception e) { Log.Exception("OnStageActivate", e); }
        }

        private bool evaFallPending;     // a fall happened and its lines wait for the kerbal to settle
        private float evaFallSince;      // when the first fall of this series began
        private float evaFallLastRagdoll;// last time the kerbal was a ragdoll
        private float lastEvaFall = -1e9f;
        // the last split of the vessel: a lander leaving its descent stage is no touchdown
        private float splitAt = -1e9f;
        private bool splitGrounded;
        private double splitClimb;
        // the last vessel switch: switching to a plane on the runway is no touchdown either
        private float switchAt = -1e9f;

        // KSP takes a vessel from PRELAUNCH to LANDED as soon as it rolls, before the takeoff. Retooled does that for a
        // rocket that already left the pad too, for one tick.
        private bool rolledOut;
        private float rolledOutAt = -1e9f;
        private const float RocketRollout = 1f;

        /// <summary>An engine gives thrust right now. The one in the sample can be a second old, too late for a liftoff.</summary>
        private static bool EnginePushes(Vessel v)
        {
            foreach (ModuleEngines e in v.FindPartModulesImplementing<ModuleEngines>()) if (e != null && e.finalThrust > 0f) return true;
            return false;
        }

        /// <summary>An EVA kerbal that ragdolls on the ground (a trip, a fall, a hard landing) gets eva_fall lines
        /// instead of the touchdown lines. A series of falls (tumbling, getting up and falling again) counts as one:
        /// the lines start when the kerbal has been calm for evaFallSettle s, or evaFallMaxWait s after the first fall.
        /// At most once per evaFallCooldown s.</summary>
        private void PollEvaFall()
        {
            if (!evaMode || !sample.valid) { evaFallPending = false; return; }
            // the talk about falling off the rover is about the same fall
            if (director.SeatFallTalk) { evaFallPending = false; return; }
            float now = Time.unscaledTime;
            Tuning tu = settings.tuning;
            if (sample.evaRagdoll)
            {
                evaFallLastRagdoll = now;
                if (!evaFallPending && sample.landed) { evaFallPending = true; evaFallSince = now; }
                if (!evaFallPending || now - evaFallSince < tu.evaFallMaxWait) return;
            }
            else if (!evaFallPending || now - evaFallLastRagdoll < tu.evaFallSettle || !sample.landed)
            {
                // not settled yet, or still in the air after a fall: keep waiting, but not forever
                if (!evaFallPending || now - evaFallSince < tu.evaFallMaxWait) return;
            }
            evaFallPending = false;
            if (now - lastEvaFall < tu.evaFallCooldown) return;
            if (director.EnqueueEvaFall()) lastEvaFall = now;
        }

        private void OnSituationChange(GameEvents.HostedFromToAction<Vessel, Vessel.Situations> a)
        {
            try
            {
                if (!started || a.host == null || !ReferenceEquals(a.host, FlightGlobals.ActiveVessel)) return;
                Vessel.Situations from = a.from, to = a.to;
                if (from == Vessel.Situations.PRELAUNCH)
                {
                    launchPhase = true;
                    rolledOut = to == Vessel.Situations.LANDED;
                    rolledOutAt = Time.unscaledTime;
                }
                if (to == Vessel.Situations.LANDED || to == Vessel.Situations.SPLASHED) launchPhase = false;
                if ((from == Vessel.Situations.PRELAUNCH || from == Vessel.Situations.LANDED || from == Vessel.Situations.SPLASHED)
                    && to == Vessel.Situations.FLYING && !a.host.isEVA) // an EVA hop is no liftoff
                {
                    bool planeOff = sample.valid && sample.plane && !sample.heli && PlaneWatch.RunwayTakeoff(a.host.srfSpeed, a.host.verticalSpeed);
                    bool rocketOff = rolledOut && !planeOff && (a.host.vesselType != VesselType.Rover || EnginePushes(a.host) || (sample.valid && sample.heli))
                                     && Time.unscaledTime - rolledOutAt < RocketRollout;
                    bool rotorOff = sample.valid && sample.rotorTurns && !EnginePushes(a.host)
                                    || sample.valid && sample.heli || RotorReader.EnginesLift(a.host, a.host.FindPartModulesImplementing<ModuleEngines>());
                    // a plane or a helicopter leaves the ground gently, and a bouncing landing would add one kick per bounce
                    if (!planeOff && !rotorOff) stress.AddImpulse(settings.tuning.impulseLiftoff);
                    // every takeoff of a plane gets the launch cap, also after a landing
                    if (planeOff || rocketOff) launchPhase = true;
                    // the liftoff exchange is for a launch from the pad or the runway, not a hop on another body
                    if (from == Vessel.Situations.PRELAUNCH || rocketOff || (planeOff && rolledOut)) director.OnLiftoff();
                    rolledOut = false;
                }
                // a new orbit from an ascent or an aerobrake, not a capture from an escape orbit
                if (to == Vessel.Situations.ORBITING && !a.host.isEVA
                    && (from == Vessel.Situations.FLYING || from == Vessel.Situations.SUB_ORBITAL))
                    director.OnOrbitReached();
                // an EVA kerbal goes LANDED and FLYING on every hop: no touchdown there, a fall has its own lines.
                // An ascent stage that decouples from a descent stage on the ground is LANDED for a moment too:
                // that is a split, not a touchdown. So is switching to a vessel that already stands on the ground.
                bool split = PacingRules.SplitTouchdown(Time.unscaledTime - splitAt, splitGrounded, splitClimb)
                             || PacingRules.SwitchTouchdown(Time.unscaledTime - switchAt);
                if ((to == Vessel.Situations.LANDED || to == Vessel.Situations.SPLASHED) && !a.host.isEVA && !split
                    && (from == Vessel.Situations.FLYING || from == Vessel.Situations.SUB_ORBITAL))
                    beeps.OnTouchdown(to == Vessel.Situations.SPLASHED); // checks CanStartAudio itself
            }
            catch (Exception e) { Log.Exception("OnSituationChange", e); }
        }

        private void OnPartDie(Part p)
        {
            try
            {
                if (!started || p == null || GameEventHub.IsClamp(p)) return;
                Vessel pv = p.vessel;
                // a ship that the player just left still comes down by itself
                if (pv != null && !ReferenceEquals(pv, FlightGlobals.ActiveVessel) && ReferenceEquals(p, pv.rootPart) && director != null) director.NoteCrash(pv);
                if (pv != null && ReferenceEquals(pv, FlightGlobals.ActiveVessel))
                {
                    activePartDiedAt = Time.unscaledTime;
                    // part deaths always count, also inside the docking quiet window
                    bool inDocking = stress.motionQuietLeft > 0f || docking.InGuard(settings.tuning);
                    stress.AddImpulse(settings.tuning.impulsePartDie, true);
                    spin.Hit();
                    if (director != null) director.ScreamPartLost();
                    if (inDocking)
                    {
                        // a couple that breaks parts is not gentle: stop hiding motion right away
                        stress.EndQuietMotion();
                        docking.BreakGuard();
                        Log.Info("Part destroyed during docking, docking guard ended");
                    }
                }
            }
            catch (Exception e) { Log.Exception("OnPartDie", e); }
        }

        private void OnGamePause() { pauseEventFlag = true; }
        private void OnGameUnpause() { pauseEventFlag = false; }
        private void OnHideUI() { uiHidden = true; }
        private void OnShowUI() { uiHidden = false; }

        private void OnAppLauncherReady()
        {
            try { if (window != null) window.CreateButton(); }
            catch (Exception e) { Log.Exception("OnAppLauncherReady", e); }
        }

        private void OnAppLauncherDestroyed()
        {
            try { if (window != null) window.RemoveButton(); }
            catch (Exception e) { Log.Exception("OnAppLauncherDestroyed", e); }
        }

        // ---------------------------------------------------------------- physics tick

        private void FixedUpdate()
        {
            long begin = FrameWatch.Begin();
            try { PhysicsTick(); }
            finally { FrameWatch.End(begin); }
        }

        private void PhysicsTick()
        {
            if (!started) return;
            try
            {
                Vessel v = FlightGlobals.ActiveVessel;
                if (v == null || !v.loaded) { sample.valid = false; return; }
                float dt = Time.fixedDeltaTime;
                // stress time constants are in real seconds: one physics tick covers fixedDeltaTime / timeScale
                // real seconds, so physics warp does not speed up attack, hold, decay, impulse decay or warmup
                float dtReal = dt / Mathf.Max(Time.timeScale, 1e-3f);
                sampler.Sample(v, dt, settings.tuning, ref sample);
                sampler.Drives = rover.Tick(v, ref sample, dt, settings.tuning);
                sampler.MotorWheels = rover.Motors > 0;
                sample.roverCalm = !settings.roverStress;
                spin.Tick(v, ref sample, dt);
                if (sample.valid) stress.Tick(ref sample, dtReal);
            }
            catch (Exception e) { Log.Exception("FixedUpdate", e); }
        }

        // ---------------------------------------------------------------- frame

        private void Update()
        {
            string slow = FrameWatch.Frame(Time.unscaledDeltaTime * 1000.0, GC.CollectionCount(0),
                                           started && !paused && FlightGlobals.ready && Time.timeSinceLevelLoad > 10f);
            if (slow != null) Log.Info(slow);
            long begin = FrameWatch.Begin();
            try { FrameTick(); }
            finally { FrameWatch.End(begin); }
        }

        private void FrameTick()
        {
            Log.Flush(); // the lines the Piper threads logged
            if (!started) return;
            try
            {
                float rawDt = Math.Max(0f, Time.unscaledDeltaTime); // unclamped: the gate fade must never take longer than gateFadeTime
                float dt = Math.Min(rawDt, 0.1f);
                railsWarp = ReadRailsWarp(); // every frame, for the gate and the overlay
                try { warpRate = railsWarp ? TimeWarp.CurrentRate : 1f; } catch (Exception) { warpRate = 1f; }
                HandleHotkey();
                if (runtimeVoice != null) runtimeVoice.Tick();
                if (window != null && (!window.Visible || uiHidden)) window.ReleaseLock();

                Vessel v = FlightGlobals.ActiveVessel;
                bool vesselChanged = false;
                if (!ReferenceEquals(v, lastVessel))
                {
                    vesselChanged = true;
                    bool evaHop = IsEvaHop(lastVessel, v);
                    lastVessel = v;
                    docking.Reset();
                    if (SwitchedInDocking(v)) { docking.Resume(); Log.Info("Docking: the player switched to the other ship, the approach goes on"); }
                    dockGeo.dirty = true;
                    stagePoll.Reset(SafeStage(v));
                    stageScanLeft = 0f;
                    stageVesselParts.Clear();
                    stress.ResetAll();
                    stress.StartWarmup();
                    roster.dirty = true;
                    director.ResetPacing(evaHop);
                    evaScanLeft = 0f;   // the group of the new vessel at once
                    if (throttle != null) throttle.Reset();
                    if (countdown != null) countdown.Abort("vessel change");
                    plan.Reset();
                    signal.Reset();
                    closing.Clear();
                    warnings.Reset();
                    hardDockPending = false;
                    rolledOut = false;
                    // subtitles stay: a line that is still playing keeps its subtitle after a switch
                    alarmCh.FadeOutOnce(0.5f);
                    alarmHoldLeft = 0f;
                    try { launchPhase = v != null && v.situation == Vessel.Situations.PRELAUNCH; } catch (Exception) { launchPhase = false; }
                    Log.Info("Active vessel: " + Names.Of(v));
                }
                // decouple/undock does not always fire a crew event, and onPartCouple fires before the merge,
                // so compare counts every frame as well
                ScanEvaGroup(v, dt);
                try { if (v != null && v.RealCrewCount() + GroupCrew() != roster.GroupCount) roster.dirty = true; }
                catch (Exception) { roster.dirty = true; }
                if (vesselChanged) { probeSleep.Reset(); probeSleepState = ProbeSleepState.Awake; dataBeeps.Reset(); }
                UpdateProbeScan(v, vesselChanged || roster.dirty, dt);
                if (roster.dirty)
                {
                    // roster.dirty also fires on onVesselWasModified (staging, decouple, part loss). The mouth rigs
                    // are only re-resolved on a vessel change or a real crew change. A rig whose bones were destroyed
                    // is dropped by MouthDriver.GetRig and the Tick loop on their own.
                    bool crewChanged = roster.Rebuild(v, evaNearby.Count > 0 ? evaNearby : null, radioNearby.Count > 0 ? radioNearby : null);
                    if (vesselChanged || crewChanged)
                    {
                        if (mouth != null) mouth.CrewChanged();
                        if (face != null) face.CrewChanged();
                    }
                }
                // persona switch: the settings window writes the bool, the roster applies it to every voice
                if (settings.personalityEffects != roster.personalityEffects) roster.SetPersonalityEffects(settings.personalityEffects);

                bool nowPaused = IsPaused();
                if (nowPaused != paused)
                {
                    paused = nowPaused;
                    for (int i = 0; i < allChannels.Length; i++)
                    {
                        if (paused) allChannels[i].Pause(); else allChannels[i].UnPause();
                    }
                    Log.Debug(paused ? "Paused" : "Unpaused");
                }
                if (paused)
                {
                    // everything frozen: sources are paused, directors do not run
                    TickEvents(0f); // handlers that fire during the pause still see a live hub, its clock stands still
                    if (overlay != null) overlay.Tick(dt);
                    return;
                }

                ReadListenerBase();
                gameGain = ComputeGameGain();
                UpdateStationMode(v);
                UpdateDocking(v, dt);
                TickFlagPress(v);
                TickJetpackSwitch(v);
                TickGroundThud(v, dt);
                TickFootsteps(v, dt);

                string reason = EvaluateGate(v);
                bool open = ReferenceEquals(reason, GateOpenReason);
                sample.probeCoreKey = probeMode ? probeCoreKey : null;
                sample.probeAsleep = probeMode && probeSleepState == ProbeSleepState.Asleep;
                if (!ReferenceEquals(reason, gateReason))
                    Log.Info(open ? "Gate open" : "Gate closed: " + reason);
                gateReason = reason;
                if (warpChatter != lastWarpChatter)
                {
                    lastWarpChatter = warpChatter;
                    Log.Info(warpChatter ? "Time warp: calm chatter goes on, events wait" : "Time warp chatter ended");
                }
                if (open && silenced)
                {
                    silenced = false;
                    if (ReferenceEquals(silenceReason, RWarp))
                    {
                        // radio back after rails warp: one short ping instead of the usual silent holdoff
                        director.OnGateOpenedAfterWarp();
                        beeps.OnGateOpenedAfterWarp(sample.situation);
                    }
                    else
                    {
                        director.OnGateOpened();
                        beeps.OnGateOpened(sample.situation);
                    }
                }
                if (gateOpen && !open && FinalCallAllowed(reason) && director.ScreamOnAir) SilenceAfterCrash(reason);
                gateOpen = open;

                float fade = Math.Max(0.01f, settings.tuning.gateFadeTime);
                if (open) gateGain = Math.Min(1f, gateGain + rawDt / fade);
                else gateGain = Math.Max(0f, gateGain - rawDt / fade);
                if (!open && gateGain <= 0f && !silenced) HardSilence(reason);
                else if (!open && silenced) silenceReason = reason; // latest closing reason decides the reopen behaviour

                UpdateLaunchCap();
                roster.UpdateStress(stress.stress);
                profile = RadioProfiles.Select(stationMode, evaMode, settings.radioProfile);
                signal.Update(dt, v, settings);
                // after the sample and the signal. Also with the gate closed, so the crew_lost delay runs after the
                // active vessel is destroyed (the director keeps the pending call until the gate opens again)
                TickEvents(dt);
                // the whole crew is gone: a pending crew_lost may still play its MC call with the gate closed
                if (!gateOpen) director.UpdateClosedGate(silenced && FinalCallAllowed(reason) && !SceneStage.Active);
                if (probeMode) UpdateProbeMoments(v, dt);
                flightLog.Tick(dt, v);
                if (settings.subtitles != lastSubtitles) { lastSubtitles = settings.subtitles; if (!lastSubtitles) subtitles.Clear(); }

                PollStage(v);
                director.PollActionGroups(v, dt);
                PollChutes(v, dt);
                PollThrottle(v, dt);
                countdown.Update(dt, v);
                PollPlan(v, dt);

                if (gateOpen && frozenShip) director.UpdateFrozenShip(dt);
                else if (gateOpen)
                {
                    blackout.Update(dt);
                    director.Update(dt);
                    beeps.Update(dt, ref sample);
                    PollEvaFall();
                }

                UpdateBreath(dt);
                UpdateCabin();
                warnings.Update(v, ref sample, InIva(), Time.deltaTime, dt);
                UpdateJetpackThrust();
                UpdateAlarm(dt);
                EnforceCategoryToggles();
                UpdateChannels(dt);
                if (overlay != null) overlay.Tick(dt);
            }
            catch (Exception e)
            {
                Log.Exception("Update", e);
            }
        }

        /// <summary>
        /// Gate reasons that let a pending crew_lost play its one MC line while the gate is closed: the crew or the
        /// vessel is gone. Not for pause, warp, a scene change, EVA, an unloaded vessel, mute or disabled.
        /// </summary>
        private static bool FinalCallAllowed(string reason)
        {
            return ReferenceEquals(reason, RNoCrew) || ReferenceEquals(reason, RDestroyed) || ReferenceEquals(reason, RNoVessel);
        }

        private void TickEvents(float dt)
        {
            if (events == null) return;
            try { if (deepFreeze != null) deepFreeze.Tick(dt); } catch (Exception e) { Log.Exception("DeepFreezeBridge.Tick", e); }
            try { if (mechJeb != null) mechJeb.Tick(dt); } catch (Exception e) { Log.Exception("MechJebBridge.Tick", e); }
            try { events.Tick(dt, sample); }
            catch (Exception e)
            {
                if (!eventsTickFailed) { eventsTickFailed = true; Log.Exception("GameEventHub.Tick (logged once)", e); }
            }
        }

        private void UpdateChannels(float dt)
        {
            // Also runs with an empty/frozen ship or a closed gate, when the ordinary director tick is skipped.
            if (director != null) { director.UpdateControlBed(); director.UpdateDelayHiss(); }
            float globalMul = gateGain * settings.masterVolume * gameGain * (evaMode ? settings.evaRadioVolume : 1f);
            // a sound effect is the ship or the kerbal itself, not the suit radio: the EVA radio volume leaves it alone
            float sfxMul = gateGain * settings.masterVolume * gameGain;
            if (!gateOpen && silenced) { globalMul = 0f; sfxMul = 0f; }
            // crew_lost final call with the gate closed: only the control channel, at full gate gain
            bool finalCall = !gateOpen && director != null && director.FinalCallActive;
            cabinStereo.Begin(settings.cabinStereo && !evaMode && InIva());
            for (int i = 0; i < allChannels.Length; i++)
            {
                VoiceChannel c = allChannels[i];
                c.SetDsp(settings.useDsp);
                if (c.kind == ChannelKind.Crew) cabinStereo.Place(c, settings.tuning);
                c.pickupGain = c.kind == ChannelKind.Crew && !cabin.Powered ? 0f : 1f;
                if (c.kind == ChannelKind.Beep) c.userGain = c.probeBeep ? Math.Max(1f, settings.beepVolume) : 1f;   // the slider above 100% is linear gain
                float mul = finalCall && ReferenceEquals(c, control) ? settings.masterVolume * gameGain : globalMul;
                if (ReferenceEquals(c, staticCh) && Time.unscaledTime < crashStaticUntil) mul = settings.masterVolume * gameGain;
                if (WarpCloses && ReferenceEquals(c, computerCh)) mul = settings.masterVolume * gameGain;
                if (c.kind == ChannelKind.Sfx) mul = sfxMul;   // sfxCh, airlockCh, thrustCh, groundCh and stepCh
                if (ScenePlays && IsShipSound(c)) mul = settings.masterVolume * gameGain * (ReferenceEquals(c, breathCh) && evaMode ? settings.evaRadioVolume : 1f);
                c.Update(dt, CategoryVolume(c), mul);
            }
        }

        // pings, descent, stage and landing tones: not on the Probe beeps slider, they keep the old default level
        private const float OtherBeepVolume = 0.6f;

        // squelch and roger beeps follow the Sound effects slider. At the default slider they are as loud as they were
        // on the Static slider (default 0.5)
        private const float KeySoundScale = 0.5f;

        private float CategoryVolume(VoiceChannel c)
        {
            if (ReferenceEquals(c, blackoutBedCh) || ReferenceEquals(c, blackoutBurstCh))
                return settings.sfxVolume * settings.blackoutStaticVolume;
            if (ReferenceEquals(c, keyCh) || c.keySound) return settings.sfxVolume * KeySoundScale;
            switch (c.kind)
            {
                case ChannelKind.Crew: return c.intercom ? settings.intercomVolume : settings.crewVolume;
                case ChannelKind.IntercomClick: return settings.intercomVolume;
                case ChannelKind.Control: return settings.controlVolume;
                case ChannelKind.ControlBed: return settings.controlVolume * RadioNoise.Gain(settings.radioStatic);
                case ChannelKind.Beep: return c.probeBeep ? Math.Min(settings.beepVolume, 1f) : OtherBeepVolume;   // above 100% the rest is gain, see UpdateChannels
                case ChannelKind.Breath: return settings.crewVolume;
                case ChannelKind.Sfx: return settings.sfxVolume;
                default: return RadioNoise.DefaultVolume * RadioNoise.Gain(settings.radioStatic);
            }
        }

        // ---------------------------------------------------------------- probe mode

        /// <summary>
        /// Finds the probe cores (ModuleCommand with minimumCrew 0) root-first on a vessel or part count change or a
        /// roster change, and polls their state at 4 Hz for the sleep state. probeCoreKey is null without a core.
        /// </summary>
        private void UpdateProbeScan(Vessel v, bool dirty, float dt)
        {
            int parts = -1;
            try { parts = v != null && v.parts != null ? v.parts.Count : -1; } catch (Exception) { }
            if (dirty || !ReferenceEquals(v, probeScanVessel) || parts != probeScanParts) probeDirty = true;
            if (probeDirty)
            {
                probeDirty = false;
                probeScanVessel = v;
                probeScanParts = parts;
                string before = probeCoreKey;
                ScanProbeCores(v);
                if (before != probeCoreKey)
                    Log.Info(probeCoreKey == null ? "No probe core" : "Probe core: " + probeCoreKey + " (" + string.Join(", ", probeNames.ToArray()) + ")");
                if (probeVoice != null)
                    Log.Debug("Probe voice " + probeVoice.Name + " from " + probeVoiceWhy + " (" + (probeVoicePart ?? "-") + ")");
                probePollLeft = 0f;
            }
            probePollLeft -= dt;
            if (probePollLeft > 0f) return;
            probePollLeft = 0.25f;
            dayLength = DayLengthLogged();
            try { missionTime = v != null ? v.missionTime : 0.0; } catch (Exception) { missionTime = 0.0; }
            if (probeCoreKey == null || !settings.probeSleep)
            {
                probeSleep.Reset();
                probeSleepState = ProbeSleepState.Awake;
                return;
            }
            probeStates.Clear();
            probeHib.Clear();
            for (int i = 0; i < probeCmds.Count; i++)
            {
                ModuleCommand c = probeCmds[i];
                if (c == null) continue; // destroyed module (Unity null)
                try
                {
                    probeStates.Add((int)c.ModuleState);
                    probeHib.Add(c.IsHibernating);
                }
                catch (Exception e) { Log.WarnOnce("probestate", "Probe core state unreadable: " + e.Message); }
            }
            bool forced = ProbeRules.ForcedAsleep(probeStates, probeHib);
            double ec = sample.valid ? sample.ecFrac : 1.0;
            if (sample.ecMax <= 0) ec = 1.0;
            ProbeSleepState was = probeSleepState;
            Tuning tu = settings.tuning;
            probeSleepState = probeSleep.Update(ec, tu.probeDrowsyFrac, tu.probeSleepFrac, ProbeCores.WakeMargin, forced);
            if (was != probeSleepState)
                Log.Info("Probe " + probeSleepState.ToString().ToLowerInvariant() + " (EC " + (ec * 100.0).ToString("0") + "%" + (forced ? ", no power or hibernating" : "") + ")");
        }

        private void ScanProbeCores(Vessel v)
        {
            probeCmds.Clear();
            probeNames.Clear();
            probeCoreParts.Clear();
            probeCoreKey = null;
            probeVoice = null;
            mechJebPart = null;
            probeVoicePart = null;
            probeModuleName = null;
            probeVoiceWhy = ProbeVoicePick.Why.None;
            if (v == null) return;
            try
            {
                // breadth first from the root part, so the names are root-first
                Part root = v.rootPart;
                var todo = new Queue<Part>();
                var seen = new HashSet<Part>();
                if (root != null) { todo.Enqueue(root); seen.Add(root); }
                while (todo.Count > 0)
                {
                    Part p = todo.Dequeue();
                    AddProbeCores(p);
                    if (p.children != null)
                        for (int i = 0; i < p.children.Count; i++)
                        {
                            Part ch = p.children[i];
                            if (ch != null && seen.Add(ch)) todo.Enqueue(ch);
                        }
                }
                // parts the tree walk did not reach (should not happen)
                if (v.parts != null)
                    for (int i = 0; i < v.parts.Count; i++)
                        if (v.parts[i] != null && seen.Add(v.parts[i])) AddProbeCores(v.parts[i]);
            }
            catch (Exception e) { Log.Exception("ScanProbeCores", e); }
            // the MechJeb case is a probe core for KSP. With another core aboard that one is the probe, and MechJeb the autopilot
            if (probeCoreParts.Exists(c => !MechJebRules.IsPart(c.partName))) probeCoreParts.RemoveAll(c => MechJebRules.IsPart(c.partName));
            int at;
            probeVoice = ProbeVoicePick.Resolve(probeCoreParts, settings.probeParts, probeVoices, out at, out probeVoiceWhy);
            probeVoicePart = at >= 0 && at < probeCoreParts.Count ? probeCoreParts[at].partName : null;
            if (ProbeIsComputer && probeVoiceWhy == ProbeVoicePick.Why.Generic) probeVoice = probeVoices.Get(MechJebRules.VoiceName) ?? MechJebRules.Voice();
            probeModuleName = ProbeVoicePick.ModuleName(probeCoreParts, at);
            int dat;
            ProbeVoiceSpec def = ProbeVoicePick.Resolve(probeCoreParts, null, probeVoices, out dat, out probeDefaultWhy);
            probeDefaultVoice = def != null ? def.Name : null;
            // the phrase table's core column: the module's lines, else the lines of the voice (a stock core or a lineset)
            probeCoreKey = ProbeVoicePick.LinesFor(probeCoreParts, at, probeVoiceWhy, probeVoice);
        }

        private Part mechJebPart;

        /// <summary>The only probe core is the MechJeb case, so the probe and the autopilot are the same computer.</summary>
        public bool ProbeIsComputer { get { return MechJebRules.IsPart(probeVoicePart); } }

        /// <summary>What everybody calls MechJeb: the name the player gave its part ("Configure Vessel Naming" in KSP), else MechJeb.</summary>
        public string ComputerName
        {
            get
            {
                if (ProbeIsComputer && !string.IsNullOrEmpty(probeModuleName)) return probeModuleName;
                // the ship is the probe and the probe is MechJeb, so a rename of the ship counts for all three
                string ship = ProbeIsComputer && probeMode && director != null ? director.GivenName : null;
                if (ship != null) return ship;
                VesselNaming n = mechJebPart != null ? mechJebPart.vesselNaming : null;
                return MechJebRules.NameOf(n != null ? n.vesselName : null);
            }
        }

        /// <summary>What everybody calls the probe: the name the player gave it in flight, else the name of its core.</summary>
        public string ProbeDisplayName
        {
            get { return (probeMode && director != null ? director.GivenName : null) ?? ProbeCoreName; }
        }

        /// <summary>
        /// The name of the core: the ModuleLonapse displayName of the deciding part when it has one, else the
        /// voice's display name. The unchanged generic voice (a core Lonapse does not know) and a voice without a name
        /// use the part's own title, like "Probodobodyne OKTO" or a mod's name.
        /// </summary>
        public string ProbeCoreName
        {
            get
            {
                if (probeVoice == null) return ProbeCores.DisplayName(probeCoreKey);
                if (!string.IsNullOrEmpty(probeModuleName)) return probeModuleName;
                if (ProbeIsComputer) return ComputerName;
                bool plainGeneric = probeVoice.Name == ProbeCores.Generic && probeVoices.SourceOf(ProbeCores.Generic) == ProbeVoiceSource.Stock;
                if ((plainGeneric || string.IsNullOrEmpty(probeVoice.DisplayName)) && !string.IsNullOrEmpty(probeVoicePart))
                    return PartTitle(probeVoicePart);
                return string.IsNullOrEmpty(probeVoice.DisplayName) ? "Probe" : probeVoice.DisplayName;
            }
        }

        /// <summary>The title of a part in the game ("Probodobodyne OKTO"), the part name when there is none.</summary>
        public static string PartTitle(string partName)
        {
            try
            {
                AvailablePart ap = PartLoader.getPartInfoByName(partName);
                if (ap != null && !string.IsNullOrEmpty(ap.title)) return ap.title;
            }
            catch (Exception) { }
            return partName;
        }

        /// <summary>
        /// Voices from stock, GameData (LONAPSE_PROBE_VOICE) and the settings, then a new pick for the vessel.
        /// Call after a voice was added or removed in the settings. A changed value needs no rebuild: the registry
        /// holds the same object the window edits.
        /// </summary>
        public void RebuildProbeVoices()
        {
            if (configVoices == null) configVoices = ReadConfigVoices();
            probeVoices = ProbeVoiceRegistry.Build(configVoices, settings != null ? settings.probeVoices : null);
            probeDirty = true;
        }

        /// <summary>Reads the LONAPSE_PROBE_VOICE nodes of GameData.</summary>
        internal static List<ProbeVoiceSpec> ReadConfigVoices()
        {
            var voices = new List<ProbeVoiceSpec>();
            try
            {
                if (GameDatabase.Instance != null)
                    foreach (ConfigNode n in GameDatabase.Instance.GetConfigNodes("LONAPSE_PROBE_VOICE"))
                    {
                        var errs = new List<string>();
                        ProbeVoiceSpec v = ProbeVoiceNodes.FromNode(n, errs);
                        foreach (string e in errs) Log.Warn("LONAPSE_PROBE_VOICE: " + e);
                        if (v != null) voices.Add(v);
                    }
                if (voices.Count > 0) Log.Info("Probe voices from GameData: " + voices.Count);
            }
            catch (Exception e) { Log.Exception("LONAPSE_PROBE_VOICE", e); }
            return voices;
        }

        /// <summary>LONAPSE_PROBE_VOICE voices from GameData (empty before the first RebuildProbeVoices).</summary>
        public IList<ProbeVoiceSpec> ConfigVoices { get { return configVoices ?? new List<ProbeVoiceSpec>(); } }

        /// <summary>The probe voice changed (window): pick again on the next frame.</summary>
        public void RefreshProbeVoice() { probeDirty = true; }

        private void AddProbeCores(Part p)
        {
            if (p == null || p.Modules == null) return;
            for (int m = 0; m < p.Modules.Count; m++)
            {
                ModuleCommand c = p.Modules[m] as ModuleCommand;
                if (c == null || c.minimumCrew != 0) continue;
                probeCmds.Add(c);
                string partName = p.partInfo != null && !string.IsNullOrEmpty(p.partInfo.name) ? p.partInfo.name : p.name;
                probeNames.Add(partName);
                if (mechJebPart == null && MechJebRules.IsPart(partName)) mechJebPart = p;
                string mv = null, dn = null, ln = null;
                int prio = 0;
                for (int k = 0; k < p.Modules.Count; k++)
                {
                    ModuleLonapse ml = p.Modules[k] as ModuleLonapse;
                    if (ml == null) continue;
                    mv = ml.voice;
                    prio = ml.priority;
                    dn = ml.displayName;
                    ln = ml.lines;
                    // a mod may give a localization tag (#autoLOC_... or its own #LOC_...)
                    if (!string.IsNullOrEmpty(dn) && dn.Trim().StartsWith("#", StringComparison.Ordinal))
                    {
                        try { dn = KSP.Localization.Localizer.Format(dn.Trim()); }
                        catch (Exception) { }
                    }
                    break;
                }
                probeCoreParts.Add(new ProbeCorePart(partName, mv, prio, dn, ln));
                return; // one entry per part
            }
        }

        /// <summary>Modded bodies all share the generic key, so a milestone there needs the internal body name. Stock
        /// bodies keep their key, it is in the saves.</summary>
        private string MilestoneBody(Vessel v)
        {
            return sample.body == FlightPhase.GenericBody && v.mainBody != null ? v.mainBody.bodyName : sample.body;
        }

        /// <summary>True for the first landing on a body in this save (milestone). A crew that was there before counts too.</summary>
        public bool ProbeFirstLanding()
        {
            if (!probeMode || !settings.probeMilestones) return false;
            try
            {
                Vessel v = FlightGlobals.ActiveVessel;
                if (v == null || FlightLogModule.Current == null) return false;
                CelestialBody home = FlightGlobals.GetHomeBody();
                return FlightLogModule.Current.book.FirstLanding(Names.OfBody(v.mainBody), home != null ? Names.OfBody(home) : "", FlightLogModule.ProbeKey + v.id)
                    && milestones.TakeLanding(v.id.ToString(), MilestoneBody(v));
            }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// Probe mode only: milestones (mission days, first orbit) as events and the
        /// data beeps while an antenna sends. Milestones also run with the gate closed (time warp): the event waits.
        /// </summary>
        private void UpdateProbeMoments(Vessel v, float dt)
        {
            if (v == null) return;
            milestones.WasRemembered = key => ProbeHistory.Current != null && ProbeHistory.Current.Has(key);
            milestones.Remember = key => { if (ProbeHistory.Current != null) ProbeHistory.Current.Remember(key); };
            Tuning tu = settings.tuning;
            try
            {
                probeMomentPoll -= dt;
                if (probeMomentPoll > 0f) return;
                probeMomentPoll = 0.5f;
                if (settings.probeMilestones)
                {
                    bool orbiting = v.situation == Vessel.Situations.ORBITING;
                    string m = milestones.Update(v.id.ToString(), missionTime, dayLength, orbiting, v.LandedOrSplashed, MilestoneBody(v));
                    if (m != null)
                    {
                        Log.Info("Probe milestone: " + m + " (" + sample.body + ")");
                        EventRequest mr = EventWatchers.Make(ProbeRules.MilestoneEvent, "calm", m, sample.body, false, 120f, EventPriority.Science);
                        mr.bodyName = Names.OfBody(v.mainBody);
                        director.PlayEvent(mr);
                    }
                }
                if (gateOpen && settings.probeTransmit)
                {
                    bool sending = false;
                    foreach (IScienceDataTransmitter t in v.FindPartModulesImplementing<IScienceDataTransmitter>())
                        if (t != null && t.IsBusy()) { sending = true; break; }
                    bool first;
                    if (dataBeeps.Update(0.5f, sending, tu.dataBeepGap, (int)tu.dataBeepMax, out first)) director.PlayProbeData(first);
                }
            }
            catch (Exception e) { Log.WarnOnce("probe:moments", "Probe moments failed: " + e.Message); }
        }

        private string EvaluateGate(Vessel v)
        {
            warpChatter = false;
            evaMode = false;
            probeMode = false;
            touristCabin = false;
            frozenShip = false;
            if (!settings.enabled) return RDisabled;
            if (settings.muted) return RMuted;
            if (!HighLogic.LoadedSceneIsFlight) return RScene;
            if (v == null) return RNoVessel;
            if (ReferenceEquals(v, destroyedVessel)) return RDestroyed;
            if (!v.loaded) return RNotLoaded;
            bool eva = v.isEVA;
            // An EVA kerbal has a suit radio to Mission Control (one kerbal per EVA vessel)
            if (eva && (!settings.evaRadio || v.RealCrewCount() != 1)) { evaMode = false; return REva; }
            if (v.RealCrewCount() <= 0)
            {
                // No crew but a probe core opens the gate in probe mode. Without one it stays RNoCrew, so
                // FinalCallAllowed (crew_lost with the gate closed) keeps working for crewed flights.
                if (settings.probeMode && probeCoreKey != null) probeMode = true;
                else if (deepFreeze != null && deepFreeze.FrozenAboard > 0) frozenShip = true;   // Mission Control can still call the freezer
                else return RNoCrew;
            }
            else if (!eva && settings.probeMode && probeCoreKey != null && OnlyTourists(v))
            {
                // tourists cannot fly: the probe core is the crew, Mission Control talks to it
                probeMode = true;
                touristCabin = true;
            }
            if (railsWarp && !settings.warpChatter) return RWarp;
            warpChatter = railsWarp;
            evaMode = eva;
            if (SceneStage.Active) return RScenePlays;
            return GateOpenReason;
        }

        /// <summary>Seconds per day on the game clock. Mods like Kronometer replace the date formatter, so JNSQ and
        /// rescale packs count their own day. Without a formatter the game setting picks 6 h or 24 h.</summary>
        public static double DayLength()
        {
            string from;
            return DayLength(out from);
        }

        /// <summary>DayLength, with where it came from for the log: the game clock (its formatter type) or the
        /// game setting.</summary>
        public static double DayLength(out string from)
        {
            try
            {
                var f = KSPUtil.dateTimeFormatter;
                if (f != null && f.Day > 0) { from = "game clock " + f.GetType().Name; return ProbeRules.SaneDay(f.Day); }
            }
            catch (Exception) { }
            from = "game setting";
            try { return GameSettings.KERBIN_TIME ? ProbeRules.KerbinDay : ProbeRules.EarthDay; }
            catch (Exception) { return ProbeRules.KerbinDay; }
        }

        private static double loggedDay = double.NaN;

        /// <summary>The day length, logged once and again when it changes (the calendar setting).</summary>
        private static double DayLengthLogged()
        {
            string from;
            double d = DayLength(out from);
            if (d != loggedDay)
            {
                loggedDay = d;
                Log.Info("Day length: " + (d / 3600.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                         + " h (from the " + from + ")");
            }
            return d;
        }

        /// <summary>Every kerbal aboard is a tourist (and there is at least one).</summary>
        private static bool OnlyTourists(Vessel v)
        {
            try
            {
                List<ProtoCrewMember> crew = v.RealCrew();
                if (crew == null || crew.Count == 0) return false;
                foreach (ProtoCrewMember c in crew)
                    if (c == null || Persona.TraitKey(c.trait) != Persona.Tourist) return false;
                return true;
            }
            catch (Exception) { return false; }
        }

        private static bool ReadRailsWarp()
        {
            try { return DcMath.IsRailsWarp(TimeWarp.WarpMode == TimeWarp.Modes.HIGH, TimeWarp.CurrentRate); }
            catch (Exception) { return false; }
        }

        private bool IsPaused()
        {
            bool p = pauseEventFlag;
            try { p |= FlightDriver.Pause; } catch (Exception) { }
            try { p |= PauseMenu.exists && PauseMenu.isOpen; } catch (Exception) { }
            return p;
        }

        /// <summary>
        /// Our sources apply the observed listener volume themselves.
        /// When the listener sits at 1, KSP did not put the master volume on it, so the master volume is applied here.
        /// </summary>
        private float ComputeGameGain()
        {
            return GameGain(settings, listenerBase >= 0f ? listenerBase : 1f);
        }

        /// <summary>The same for a scene without this addon. lb is the volume of the listener.</summary>
        internal static float GameGain(Settings settings, float lb)
        {
            try
            {
                float master = lb > 0.99f ? GameSettings.MASTER_VOLUME : lb;
                if (!settings.useGameVolume) return DcMath.Clamp01(lb > 0.99f ? 1f : lb);
                return DcMath.Clamp01(GameSettings.VOICE_VOLUME * master);
            }
            catch (Exception) { return 1f; }
        }

        /// <summary>Observe the game's listener volume without changing it.</summary>
        private void ReadListenerBase()
        {
            try { listenerBase = AudioListener.volume; } catch (Exception) { }
        }

        // ---------------------------------------------------------------- pollers

        /// <summary>Panic only in a real danger, and while the launch is below launchCapAlt only after a real failure.</summary>
        private void UpdateLaunchCap()
        {
            Tuning tu = settings.tuning;
            if (launchPhase && sample.valid && sample.h >= tu.launchCapAlt) launchPhase = false;
            bool fail = stress.fuelFear > 0f || StressModel.RealFailure(stress.comp[StressModel.Heat] >= 1f, sample.engineOut, stress.lossOfControlTime);
            roster.maxBand = launchPhase ? KerbalVoice.LaunchMaxBand(tu.launchCap >= 0.5f, sample.h, tu.launchCapAlt, fail) : Band.Panic;
            if (!stress.realDanger) roster.maxBand = Band.Tense;
        }

        private void PollThrottle(Vessel v, float dt)
        {
            if (throttle == null || v == null || v.isEVA) { if (throttle != null) throttle.Reset(); return; }
            float th;
            Vessel.Situations sit;
            try { th = v.ctrlState.mainThrottle; sit = v.situation; } catch (Exception) { return; }
            bool airborne = sit != Vessel.Situations.LANDED && sit != Vessel.Situations.SPLASHED;
            string ev = throttle.Update(dt, th, airborne);
            if (ev == null || !settings.throttleCallouts || director.FlightRead) return;
            if (countdown != null && countdown.Running) { Log.Info("Throttle callout skipped: countdown running"); return; }
            string evName = ev == "full" ? "throttle_full" : "throttle_cut";
            // a throttle call never cuts a line off, and it is checked before the shared cooldown, so a skipped one does
            // not take the cooldown from the next staging or parachute callout
            if (director.AirBusy) { Log.Info("Throttle callout skipped (" + evName + "): somebody is talking"); return; }
            if (!callouts.TryShared(Time.unscaledTime, settings.tuning.calloutCooldown)) { Log.Info("Throttle callout skipped (" + evName + "): cooldown"); return; }
            string why = director.PlayCallout(evName, null, 0f, evName);
            if (why != null) Log.Info("Throttle callout not spoken (" + evName + "): " + why);
        }

        private void PollPlan(Vessel v, float dt)
        {
            if (v == null || v.isEVA) return;
            // only while the radio can talk: a warning must not be used up during warp or blackout
            if (!CanStartAudio || !settings.radioEnabled || director.radioSilent) return;
            plan.Update(dt, v, settings.tuning);
            if (!settings.planChatter) { plan.planDue = plan.burnDue = false; return; }
            if (countdown.Running) return;
            if (plan.burnDue && director.EnqueueBurnSoon()) plan.burnDue = false;
            if (plan.planDue && director.EnqueuePlan()) plan.planDue = false;
        }

        /// <summary>EVA breathing bed of the radio profile. Fades out outside EVA.</summary>
        /// <summary>Master alarm: fades in slowly while the vessel stress is at or above alarmStress, holds a few seconds, fades out slowly.</summary>
        private void UpdateAlarm(float dt)
        {
            Tuning tu = settings.tuning;
            bool panic = gateOpen && settings.masterAlarm && !evaMode && !warpChatter && stress != null && stress.stress >= tu.alarmStress;
            if (panic) alarmHoldLeft = tu.alarmHold;
            else alarmHoldLeft -= dt;
            bool want = settings.masterAlarm && gateOpen && (panic || alarmHoldLeft > 0f) && ClipLibrary.CountOf("beeps/master_alarm") > 0;
            if (want && (!alarmCh.Busy || alarmCh.FadingOut))
            {
                AudioClip c = ClipLibrary.Next("beeps/master_alarm", rng);
                if (c != null) { alarmCh.Play(c, tu.alarmVolume, 1f, true, tu.alarmFadeIn); Log.Info("Master alarm on"); }
            }
            else if (!want && alarmCh.Busy && !alarmCh.FadingOut) { alarmCh.FadeOut(tu.alarmFadeOut); Log.Info("Master alarm off"); }
            if (alarmCh.Busy) alarmCh.volumeScale = tu.alarmVolume;
        }

        /// <summary>
        /// The thruster hiss loops for as long as KerbalEVA.JetpackIsThrusting is true (sample.evaThrusting).
        /// It fades in quickly and out a little slower, so short taps do not click.
        /// </summary>
        private void UpdateJetpackThrust()
        {
            bool want = CanStartSounds && settings.jetpackLoopSfx && evaMode && sample.valid && sample.evaThrusting
                        && ClipLibrary.CountOf("sfx/jetpack_loop") > 0;
            thrustCh.userGain = SliderGain(settings.jetpackVolume);
            if (want)
            {
                if (!thrustCh.Busy || thrustCh.FadingOut)
                {
                    AudioClip c = ClipLibrary.Next("sfx/jetpack_loop", rng);
                    if (c != null) thrustCh.Play(c, 1f, 1f, true, 0.08f);
                }
            }
            else thrustCh.FadeOutOnce(0.15f);
        }

        public float evaExertion;   // 0..1, EVA running builds it up slowly

        private float helmetBreathGain = 1f;

        private void UpdateBreath(float dt)
        {
            RadioProfile p = profile;
            Tuning tu = settings.tuning;
            float run = evaMode && sample.valid ? sample.evaRun : 0f;
            evaExertion = DcMath.Exertion(evaExertion, run, dt, tu.evaExertRise, tu.evaExertFall);
            bool want = (gateOpen || ScenePlays) && settings.radioEnabled && settings.evaBreathing && p != null && p.BedClip != null && ClipLibrary.CountOf(p.BedClip) > 0;
            float rate = 1f + (tu.evaBreathRate - 1f) * evaExertion;
            breathCh.userGain = SliderGain(settings.breathVolume);
            float gain = p != null ? p.BedGain * (1f + (tu.evaBreathGain - 1f) * evaExertion) : 0f;
            helmetBreathGain = want ? DcMath.HelmetBreathGain(helmetBreathGain, director.Talks(roster.Own), dt) : 1f;
            gain *= helmetBreathGain;
            if (want && !breathCh.Busy)
            {
                AudioClip c = ClipLibrary.Next(p.BedClip, rng);
                if (c != null) breathCh.Play(c, gain, rate, true, 1.5f);
            }
            else if (!want) breathCh.FadeOutOnce(0.8f);
            else if (breathCh.src != null)
            {
                // the loop speeds up and gets louder with the exertion, smoothly every frame
                breathCh.src.pitch = rate;
                breathCh.volumeScale = gain;
            }
        }

        /// <summary>The cabin of the ship can be heard. Not from the probe control room, that is at the Space Center.</summary>
        public bool IntercomOn { get { return settings.intercomEnabled && !ControlRoom.Active; } }

        /// <summary>The player looks through the eyes of a kerbal: IVA, or the internal view of a part.</summary>
        private static bool InIva()
        {
            try
            {
                CameraManager cm = CameraManager.Instance;
                if (cm == null || ControlRoom.Active) return false;
                return cm.currentCameraMode == CameraManager.CameraMode.IVA || cm.currentCameraMode == CameraManager.CameraMode.Internal;
            }
            catch (Exception) { return false; }
        }

        /// <summary>Fan loop of the cabin in IVA, and the power down when the batteries run flat (CabinAmbience).</summary>
        private void UpdateCabin()
        {
            bool inCabin = CanStartSounds && settings.cabinSfx && !evaMode && InIva();
            UpdateCabinRattle(inCabin);
            cabinSeparationCh.userGain = SliderGain(settings.cabinSeparationVolume);
            if (!inCabin) cabinSeparationCh.FadeOutOnce(0.1f);
            bool wasPowered = cabin.Powered;
            cabin.Step(inCabin, sample.valid, sample.ecFrac, sample.ecMax, settings.tuning.powerMinMax);
            if (wasPowered != cabin.Powered && inCabin) Log.Info("Cabin power " + (cabin.Powered ? "back" : "lost"));
            float g = SliderGain(settings.cabinVolume);
            cabinCh.userGain = g;
            cabinDownCh.userGain = g;
            if (cabin.PowerDownNow)
            {
                // the power down starts as loud as the loop, so the loop only needs a short fade under the relay
                cabinCh.FadeOutOnce(0.15f);
                AudioClip d = ClipLibrary.Next("sfx/cabin_power_down", rng);
                if (d != null) { cabinDownCh.Play(d, 1f, 1f, false, 0f); Log.Info("Sound effect: sfx/cabin_power_down"); }
            }
            else if (cabin.LoopWanted && !cabinCh.Busy)
            {
                AudioClip c = ClipLibrary.Next("sfx/cabin_loop", rng);
                if (c != null) cabinCh.Play(c, 1f, 1f, true, cabin.FadeIn);
            }
            else if (!cabin.LoopWanted) cabinCh.FadeOutOnce(0.8f);
            if (!inCabin) cabinDownCh.FadeOutOnce(0.5f);
        }

        private void PlayCabinSeparation(int stage)
        {
            if (!CanStartSounds || !settings.cabinSfx || evaMode || !InIva() || StageContents(stage) != StageKind.Separation) return;
            PlaySfx("sfx/cabin_separation", true, settings.cabinSeparationVolume, 1f, cabinSeparationCh);
        }

        private void UpdateCabinRattle(bool inCabin)
        {
            Vessel v = FlightGlobals.ActiveVessel;
            double thrust = 0, maxThrust = 0;
            if (!inCabin || v == null)
            {
                cabinVessel = null;
                cabinPartCount = -1;
                cabinEngines.Clear();
            }
            if (inCabin && v != null)
            {
                if (v != cabinVessel || v.parts.Count != cabinPartCount)
                {
                    cabinVessel = v;
                    cabinPartCount = v.parts.Count;
                    cabinEngines.Clear();
                    foreach (Part p in v.parts)
                        foreach (PartModule m in p.Modules)
                        {
                            ModuleEngines e = m as ModuleEngines;
                            if (e != null) cabinEngines.Add(e);
                        }
                    Log.Info("Cabin rattle: " + cabinEngines.Count + " engine module(s) in IVA");
                }
                foreach (ModuleEngines e in cabinEngines)
                    if (e != null && e.EngineIgnited && e.finalThrust > 0)
                    {
                        thrust += e.finalThrust;
                        maxThrust += Math.Max(e.maxThrust, e.finalThrust);
                    }
            }
            float target = CabinAmbience.RattleLevel(inCabin, thrust, maxThrust);
            cabinRattleLevel = FaceMath.Follow(cabinRattleLevel, target, Time.unscaledDeltaTime, 6f);
            cabinRattleCh.userGain = SliderGain(settings.cabinThrustVolume);
            cabinRattleCh.volumeScale = cabinRattleLevel;
            if (target > 0f && (!cabinRattleCh.Busy || cabinRattleCh.FadingOut))
            {
                AudioClip c = ClipLibrary.Next("sfx/cabin_rattle", rng);
                if (c != null)
                {
                    cabinRattleCh.Play(c, cabinRattleLevel, 1f, true, 0.15f);
                    Log.Info("Cabin rattle started: thrust " + thrust.ToString("0.0") + "/" + maxThrust.ToString("0.0")
                             + " kN, target " + target.ToString("0.00") + ", clip " + c.name);
                }
                else Log.WarnOnce("cabin-rattle-missing", "Cabin rattle cannot play: no sfx/cabin_rattle clip loaded");
            }
            else if (target <= 0f)
            {
                if (cabinRattleCh.Busy && !cabinRattleCh.FadingOut)
                    Log.Info("Cabin rattle stopped: " + (inCabin ? "no engine thrust" : "outside IVA or cabin sound disabled"));
                cabinRattleCh.FadeOutOnce(inCabin ? 0.4f : 0.15f);
            }
        }

        /// <summary>Immediate stop of every source, queue cleared, scheduler and blackout reset.</summary>
        public void HardSilence(string why)
        {
            for (int i = 0; i < allChannels.Length; i++)
            {
                if (ReferenceEquals(why, RScenePlays) && IsShipSound(allChannels[i])) continue;
                if (ReferenceEquals(why, RWarp) && ReferenceEquals(allChannels[i], computerCh)) continue;   // it tells about the warp
                try { allChannels[i].Stop(); } catch (Exception e) { Log.Exception("HardSilence", e); }
            }
            gateGain = 0f;
            if (director != null) director.HardReset();
            if (blackout != null) blackout.Reset();
            if (!silenced) Log.Info("All audio stopped (" + why + ")");
            silenced = true;
            silenceReason = why;
        }

        private const float CrashStatic = 0.45f;   // s
        private float crashStaticUntil = -1f;

        /// <summary>The crew or the ship is gone. A scream that still sounded ends in a short burst of static.</summary>
        private void SilenceAfterCrash(string why)
        {
            bool cut = director != null && director.ScreamOnAir && settings.enabled && !settings.muted && settings.radioEnabled
                       && Time.unscaledTime - activePartDiedAt < CrashPartWindow;
            HardSilence(why);
            if (cut) CrashBurst();
        }

        private void CrashBurst()
        {
            AudioClip c = ClipLibrary.Next("sfx/burst", new System.Random());
            if (c == null) return;
            staticCh.Play(c, 1f, 1f, false, 0f);
            staticCh.FadeOut(CrashStatic);
            crashStaticUntil = Time.unscaledTime + CrashStatic;
            Log.Info("Scream cut off by static");
        }

        private void UpdateStationMode(Vessel v)
        {
            bool st = false;
            try { st = v != null && (v.vesselType == VesselType.Station || v.vesselType == VesselType.Base); }
            catch (Exception) { st = false; }
            if (st != stationMode)
            {
                stationMode = st;
                Log.Info(st ? "Station/base mode on" : "Station/base mode off");
            }
        }

        public DockInput dockInput;   // for the crew that reads the distance

        // The two ships of the docking that is on. Each ship has its own target in KSP, so after a switch the other ship often has
        // none. It keeps this one then, until the player picks a target or they are far apart.
        private Vessel dockShipA, dockShipB;
        private bool dockGoesOn;
        private const float DockPairRange = 240f;   // m
        /// <summary>The target of the docking, also when the active ship itself has none.</summary>
        public ITargetable dockTarget;

        private bool SwitchedInDocking(Vessel v)
        {
            dockGoesOn = false;
            if (v != null && !IsDestroyed(dockShipA) && !IsDestroyed(dockShipB) && dockShipA != null && dockShipB != null)
                dockGoesOn = ReferenceEquals(v, dockShipA) || ReferenceEquals(v, dockShipB);
            if (!dockGoesOn) dockShipA = dockShipB = null;
            return dockGoesOn;
        }

        private Vessel DockPartner(Vessel v)
        {
            Vessel o = !dockGoesOn ? null : ReferenceEquals(v, dockShipA) ? dockShipB : ReferenceEquals(v, dockShipB) ? dockShipA : null;
            return o == null || IsDestroyed(o) || !o.loaded ? null : o;
        }

        private void ReadDock(Vessel v, float dist, float portDist, Vector3 shipVelocity)
        {
            Transform t = v.ReferenceTransform;
            Vector3 to, facing;
            if (t == null || !dockGeo.Best(out to, out facing)) return;
            // ports that are not lined up yet do not end a docking that is being read
            dockInput.ready = DockIntent.Count(dockIntent) >= (director.DockRead ? 1 : 2) || dockGoesOn;
            dockInput.going = dockGoesOn;
            dockInput.dist = portDist >= 0f ? portDist : dist;
            dockInput.closing = dockGeo.Closing(shipVelocity);
            dockInput.feet = settings.heightsInFeet;
            DockingGeometry.Sides(t, to, facing, ref dockInput);
            dockInput.angle = dockGeo.OffAngle;
        }

        /// <summary>Approach detection against the active target vessel (docking port targets resolve to their vessel).</summary>
        private void UpdateDocking(Vessel v, float dt)
        {
            bool valid = false;
            Vessel tv = null;
            float dist = -1f, rel = 0f, portDist = -1f, rate = float.NaN;
            Vector3 relVel = Vector3.zero;
            dockTarget = null;
            try
            {
                ITargetable t = (v != null && FlightGlobals.fetch != null) ? FlightGlobals.fetch.VesselTarget : null;
                if (IsDestroyed(t)) t = null;
                if (t == null && v != null) t = v.targetObject;
                if (IsDestroyed(t)) t = null;
                Vessel partner = DockPartner(v);
                if (t == null) t = partner;
                else if (dockGoesOn && !ReferenceEquals(t.GetVessel(), partner)) dockGoesOn = false;
                tv = t != null ? t.GetVessel() : null;
                if (tv != null && !ReferenceEquals(tv, v) && tv.loaded && v.loaded)
                {
                    Transform a = v.GetTransform(), b = t.GetTransform();
                    if (a != null && b != null)
                    {
                        dist = (a.position - b.position).magnitude;
                        relVel = (Vector3)(v.GetObtVelocity() - t.GetObtVelocity());
                        rel = relVel.magnitude;
                        if (dist > 0.01f) rate = -Vector3.Dot(relVel, (b.position - a.position) / dist);
                        dockTarget = t;
                        valid = !float.IsNaN(dist) && !float.IsNaN(rel);
                        if (valid && dist < DockIntentRange)
                        {
                            portDist = dockGeo.PortDistance(v, tv, t);
                            dockIntent = dockGeo.Intent(t, settings.tuning.dockIntentAngle);
                        }
                    }
                }
            }
            catch (Exception e) { valid = false; Log.Exception("UpdateDocking", e); }
            if (!valid || dist >= DockIntentRange) dockIntent = 0;
            dockInput = new DockInput();
            if (valid && dist < 400f) ReadDock(v, dist, portDist, relVel);
            if (!valid || dist > DockPairRange) dockGoesOn = false;
            if (valid && dist < DockPairRange && (director.DockRead || docking.approachActive || docking.closePhase)) { dockShipA = v; dockShipB = tv; }
            else if (valid && dist > DockPairRange) dockShipA = dockShipB = null;

            if (valid && dist < 200f) closing.Add(rel, dt); else closing.Add(0f, dt);
            if (docking.Update(valid, tv, dist, portDist, rel, dt, settings.tuning, rate))
            {
                float chance = DockIntent.Chance(dockIntent, settings.tuning.dockIntentBase);
                bool play = rng.NextDouble() < chance;
                Log.Info("Docking approach: " + dist.ToString("0.0") + " m at " + rel.ToString("0.00") + " m/s (" + DockIntent.Describe(dockIntent)
                         + ", chance " + chance.ToString("0.00") + (play ? "" : ", skipped") + ")");
                if (play) director.EnqueueDockingApproach(); // checks CanStartAudio itself
                else docking.SkipApproach();
            }
            Tuning tu = settings.tuning;
            float intentChance = DockIntent.Chance(dockIntent, tu.dockIntentBase);
            // Say in the log why a docking call does or does not come, one line per target and one on entering the approach distance
            if (!valid) { dockLogTarget = null; dockEnterLogged = false; }
            else
            {
                if (!ReferenceEquals(tv, dockLogTarget))
                {
                    dockLogTarget = tv;
                    dockEnterLogged = false;
                    Log.Info("Docking target: " + Names.Of(tv) + " at " + dist.ToString("0") + " m, "
                             + (docking.seenFar ? "seen far away, the approach call can come" : "closer than " + tu.dockApproachDist.ToString("0") + " m already: no approach call until it has been beyond that"));
                }
                if (dist < tu.dockApproachDist && !dockEnterLogged)
                {
                    dockEnterLogged = true;
                    Log.Info("Docking: within " + tu.dockApproachDist.ToString("0") + " m, seenFar " + docking.seenFar + ", armed " + docking.armed + ", fired " + docking.fired
                             + ", rel " + rel.ToString("0.00") + " m/s (call under " + tu.dockApproachSpeed.ToString("0.0") + "), range rate " + docking.rangeRate.ToString("0.00")
                             + " (call below -" + tu.dockClosingRate.ToString("0.00") + "), " + DockIntent.Describe(dockIntent));
                }
                if (dist > tu.dockApproachDist + 10f) dockEnterLogged = false;
            }
            if (docking.closePhaseJustStarted)
            {
                docking.closePhaseJustStarted = false;
                Log.Info("Docking close approach started: " + dist.ToString("0.0") + " m, closing at " + docking.ClosingSpeed.ToString("0.00") + " m/s");
            }
            if (docking.farCalloutDue > 0f)
            {
                float th = docking.farCalloutDue;
                docking.farCalloutDue = -1f;
                DockCallout(th, intentChance, tu);
            }
            if (docking.calloutDue > 0f)
            {
                float th = docking.calloutDue;
                docking.calloutDue = -1f;
                DockCallout(th, intentChance, tu);
            }
            if (docking.closeExchangeDue)
            {
                docking.closeExchangeDue = false;
                if (rng.NextDouble() >= intentChance) Log.Info("Docking close exchange skipped by chance " + intentChance.ToString("0.00"));
                else director.EnqueueDockingClose(docking.ClosingSpeed >= tu.dockTenseClosing); // checks the gate itself
            }
            if (docking.InGuard(settings.tuning)) stress.QuietMotion(settings.tuning.dockQuietTime);
        }

        /// <summary>One distance callout (far or near): by chance, from the runtime voice, else the old callout path.</summary>
        private void DockCallout(float th, float intentChance, Tuning tu)
        {
            if (rng.NextDouble() >= intentChance)
            {
                Log.Info("Docking callout at " + th.ToString("0") + " m skipped by chance " + intentChance.ToString("0.00") + " (" + DockIntent.Describe(dockIntent) + ")");
                return;
            }
            if (director.RuntimeDockCallout(th)) return;
            string why = director.PlayCallout(null, "crew/calm", tu.dockCalloutLen, "docking " + th.ToString("0") + " m");
            if (why != null) Log.Info("Docking callout at " + th.ToString("0") + " m not spoken: " + why);
        }

        /// <summary>A destroyed Unity object (e.g. a docking port that blew up) still passes a plain C# null check.</summary>
        private static bool IsDestroyed(ITargetable t)
        {
            UnityEngine.Object uo = t as UnityEngine.Object;
            if (ReferenceEquals(uo, null)) return false; // null, or not a Unity object
            return uo == null;                           // Unity's overloaded == is true for destroyed objects
        }

        /// <summary>
        /// True when the switch is a kerbal going out on EVA or
        /// coming back, or between a kerbal and a ship close by. Waiting science lines then stay (a crew report was lost on EVA
        /// without this).
        /// </summary>
        private static bool IsEvaHop(Vessel from, Vessel to)
        {
            try
            {
                if (from == null || to == null || (!from.isEVA && !to.isEVA)) return false;
                return Vector3d.Distance(from.GetWorldPos3D(), to.GetWorldPos3D()) < EvaHopDistance;
            }
            catch (Exception) { return false; }
        }
        private const double EvaHopDistance = 2500.0;   // m, about the physics range around the active vessel

        // evaGroup: other EVA kerbals near the active EVA kerbal join the roster, so they talk with Mission Control.
        // Kerbals of other vessels nearby (a ship, a lander, an EVA kerbal further out, or EVA kerbals near the
        // active ship) join as radio partners: they only talk over the radio with the kerbals of the active vessel.
        private readonly List<Vessel> evaNearby = new List<Vessel>();
        private readonly List<Vessel> radioNearby = new List<Vessel>();
        private readonly List<Vessel> evaScan = new List<Vessel>();
        private readonly List<Vessel> radioScan = new List<Vessel>();
        private float evaScanLeft;
        private const double EvaGroupRange = 150.0;    // m
        internal const double RadioGroupRange = 2300.0; // m, inside the physics range
        private const int RadioGroupMax = 6;           // kerbals, the nearest first

        /// <summary>Crew count of the scanned group vessels (for the roster count check).</summary>
        private int GroupCrew()
        {
            int n = 0;
            try
            {
                foreach (Vessel o in evaNearby) if (o != null) n += o.RealCrewCount();
                foreach (Vessel o in radioNearby) if (o != null) n += o.RealCrewCount();
            }
            catch (Exception) { }
            return n;
        }

        /// <summary>Once a second: on EVA the other EVA kerbals within EvaGroupRange, and the crewed vessels within
        /// RadioGroupRange as radio partners. A change marks the roster dirty.</summary>
        private void ScanEvaGroup(Vessel v, float dt)
        {
            bool on = v != null && settings.evaGroup && !probeMode;
            if (!on)
            {
                if (evaNearby.Count > 0 || radioNearby.Count > 0) { evaNearby.Clear(); radioNearby.Clear(); roster.dirty = true; }
                return;
            }
            evaScanLeft -= dt;
            if (evaScanLeft > 0f) return;
            evaScanLeft = 1f;
            evaScan.Clear();
            radioScan.Clear();
            try
            {
                bool eva = v.isEVA;
                Vector3d here = v.GetWorldPos3D();
                var dist = new Dictionary<Vessel, double>();
                List<Vessel> loaded = FlightGlobals.VesselsLoaded;
                for (int i = 0; i < loaded.Count; i++)
                {
                    Vessel o = loaded[i];
                    if (o == null || ReferenceEquals(o, v) || o.RealCrewCount() <= 0) continue;
                    double d = Vector3d.Distance(o.GetWorldPos3D(), here);
                    if (d > RadioGroupRange) continue;
                    if (eva && o.isEVA && o.RealCrewCount() == 1 && d <= EvaGroupRange) evaScan.Add(o);
                    else { radioScan.Add(o); dist[o] = d; }
                }
                radioScan.Sort((x, y) => dist[x].CompareTo(dist[y]));
                int crew = 0;
                for (int i = 0; i < radioScan.Count; i++)
                {
                    crew += radioScan[i].RealCrewCount();
                    if (crew > RadioGroupMax) { radioScan.RemoveRange(i, radioScan.Count - i); break; }
                }
            }
            catch (Exception e) { Log.WarnOnce("evagroup", "EVA group scan failed: " + e.Message); evaScan.Clear(); radioScan.Clear(); }
            if (SameSet(evaScan, evaNearby) && SameSet(radioScan, radioNearby)) return;
            bool evaSame = SameSet(evaScan, evaNearby);
            evaNearby.Clear();
            evaNearby.AddRange(evaScan);
            radioNearby.Clear();
            radioNearby.AddRange(radioScan);
            roster.dirty = true;
            if (!evaSame || evaNearby.Count > 0)
                Log.Info("EVA group: " + evaNearby.Count + " other kerbal(s) on EVA within " + EvaGroupRange.ToString("0") + " m");
            Log.Info("Radio group: " + radioNearby.Count + " other vessel(s) with crew within " + RadioGroupRange.ToString("0") + " m");
        }

        private static bool SameSet(List<Vessel> a, List<Vessel> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (!b.Contains(a[i])) return false;
            return true;
        }

        private static int SafeStage(Vessel v)
        {
            try { return v != null ? v.currentStage : int.MinValue; } catch (Exception) { return int.MinValue; }
        }

        /// <summary>
        /// Stage-number fallback requires lost parts or an ignited engine as proof. Docking topology changes
        /// rebase the observations while the vessel and stage list settle.
        /// </summary>
        // stage number -> bit 1 decoupler or fairing, bit 2 engine, bit 4 parachute. Refreshed every second, because the decoupled
        // parts may already belong to another vessel when onStageActivate arrives.
        private readonly Dictionary<int, int> stageParts = new Dictionary<int, int>();
        private readonly HashSet<uint> stageVesselParts = new HashSet<uint>();
        private float stageScanLeft;

        private static int IgnitedEngines(Vessel v)
        {
            int n = 0;
            for (int i = 0; i < v.parts.Count; i++)
            {
                Part p = v.parts[i];
                if (p == null) continue;
                for (int m = 0; m < p.Modules.Count; m++)
                {
                    var e = p.Modules[m] as ModuleEngines;
                    if (e != null && e.EngineIgnited) n++;
                }
            }
            return n;
        }

        /// <summary>What a module does in its stage, see stageParts. A docking port only counts when the player let it stage.
        /// The Procedural Fairings mod has its own module for its fairings.</summary>
        private static int StageBit(PartModule pm)
        {
            if (pm is ModuleDecouplerBase || pm is ModuleProceduralFairing || (pm is ModuleDockingNode && pm.StagingEnabled())
                || (pm != null && pm.moduleName == "ProceduralFairingDecoupler")) return 1;
            if (pm is ModuleEngines) return 2;
            return ChuteReader.IsChute(pm) ? 4 : 0;
        }

        private void ScanStages(Vessel v)
        {
            stageParts.Clear();
            stageVesselParts.Clear();
            if (v == null || v.parts == null) return;
            if (!stagePoll.Pending) stagePoll.Scan(v.parts.Count, IgnitedEngines(v));
            for (int i = 0; i < v.parts.Count; i++)
            {
                Part p = v.parts[i];
                if (p == null) continue;
                stageVesselParts.Add(p.flightID);
                int bits = 0;
                for (int m = 0; m < p.Modules.Count; m++) bits |= StageBit(p.Modules[m]);
                if (bits == 0) continue;
                int st = p.inverseStage, old;
                stageParts.TryGetValue(st, out old);
                stageParts[st] = old | bits;
            }
        }

        /// <summary>What the stage holds (cached scan plus a live scan of the active vessel).</summary>
        public StageKind StageContents(int stage)
        {
            int bits = StageBits(stage);
            return PacingRules.ClassifyStage((bits & 1) != 0, (bits & 2) != 0);
        }

        /// <summary>The stage only opens parachutes: the parachute callout speaks for it, not the staging one.</summary>
        public bool StageOnlyChutes(int stage)
        {
            int bits = StageBits(stage);
            return PacingRules.ChutesOnlyStage((bits & 1) != 0, (bits & 2) != 0, (bits & 4) != 0);
        }

        /// <summary>The bits of ScanStages for one stage, the cached scan plus a live scan of the active vessel.</summary>
        private int StageBits(int stage)
        {
            int bits;
            stageParts.TryGetValue(stage, out bits);
            try
            {
                Vessel v = FlightGlobals.ActiveVessel;
                if (v != null)
                    for (int i = 0; i < v.parts.Count; i++)
                    {
                        Part p = v.parts[i];
                        if (p == null || p.inverseStage != stage) continue;
                        for (int m = 0; m < p.Modules.Count; m++) bits |= StageBit(p.Modules[m]);
                    }
            }
            catch (Exception e) { Log.WarnOnce("stagecontents", "Stage scan failed: " + e.Message); }
            return bits;
        }

        private void PollStage(Vessel v)
        {
            stageScanLeft -= Time.unscaledDeltaTime;
            if (stageScanLeft <= 0f)
            {
                stageScanLeft = 1f;
                try { ScanStages(v); } catch (Exception e) { Log.WarnOnce("stagescan", "Stage scan failed: " + e.Message); }
            }
            int cur = SafeStage(v);
            if (v == null || cur == int.MinValue) return;
            float now = Time.unscaledTime;
            int ignited = stagePoll.NeedsProof(cur) || stagePoll.Settling(now) ? IgnitedEngines(v) : 0;
            StagePollResult result = stagePoll.Poll(now, cur, v.parts.Count, ignited);
            if (result == StagePollResult.Fired)
            {
                Log.Info("Staging detected by currentStage poll (" + stagePoll.From + " -> " + stagePoll.To + "), no onStageActivate seen");
                stress.AddImpulse(settings.tuning.impulseStage);
                PlayCabinSeparation(stagePoll.To);
                if (face != null) face.Happened("staging");
                beeps.OnStage(stagePoll.To, "poll");
            }
            else if (result == StagePollResult.Reordered)
                Log.Info("Stage order changed (" + stagePoll.From + " -> " + stagePoll.To + "), nothing fired: no staging callout");
        }

        /// <summary>Parachute callouts: poll deployment states at ~4 Hz on the cached module list.</summary>
        private void PollChutes(Vessel v, float dt)
        {
            chutePollTimer -= dt;
            if (chutePollTimer > 0f) return;
            Tuning tu = settings.tuning;
            chutePollTimer = Math.Max(0.05f, tu.chutePollInterval);
            int semi, full, drogue;
            try { chutes.Poll(v, out semi, out full, out drogue); }
            catch (Exception e) { Log.Exception("PollChutes", e); return; }
            if (semi == 0 && full == 0 && drogue == 0) return;
            ChuteCallout c = callouts.OnChutes(Time.unscaledTime, semi, full, tu.chuteGroupCooldown, tu.chuteFullMinGap, tu.calloutCooldown, drogue);
            string what = semi > 0 ? "parachute semi-deployed x" + semi : full > 0 ? "parachute deployed x" + full : "drogue deployed x" + drogue;
            if (c == ChuteCallout.None) { Log.Info("Parachute callout skipped (" + what + "): grouped or cooldown"); return; }
            string why = director.PlayCallout(c == ChuteCallout.Drogue ? "chute_drogue" : c == ChuteCallout.Semi ? "chute_semi" : "chute_full", null, 0f, what); // checks the gate itself
            if (why != null) Log.Info("Parachute callout not spoken (" + what + "): " + why);
        }

        /// <summary>Category toggles also silence what is already playing (fade once, never re-arm a fade).</summary>
        private void EnforceCategoryToggles()
        {
            if (!settings.radioEnabled)
            {
                control.FadeOutOnce(0.3f);
                controlBed.FadeOutOnce(0.3f);
                staticCh.FadeOutOnce(0.3f);
                crewBed.FadeOutOnce(0.3f);
                calloutCh.FadeOutOnce(0.3f);
                keyCh.FadeOutOnce(0.1f);
                breathCh.FadeOutOnce(0.3f);
                for (int i = 0; i < crew.Length; i++) if (!crew[i].intercom) crew[i].FadeOutOnce(0.3f);
            }
            if (!IntercomOn)
            {
                clickCh.FadeOutOnce(0.1f);
                for (int i = 0; i < crew.Length; i++) if (crew[i].intercom) crew[i].FadeOutOnce(0.3f);
            }
            if (!settings.beepsEnabled)
            {
                for (int i = 0; i < beep.Length; i++) beep[i].FadeOutOnce(0.2f);
                computerCh.FadeOutOnce(0.2f);
            }
        }

        /// <summary>Blackout: fade every radio channel except static.</summary>
        public void FadeOutRadio(float seconds)
        {
            for (int i = 0; i < crew.Length; i++) crew[i].FadeOut(seconds);
            control.FadeOut(seconds);
            controlBed.FadeOut(seconds);
            crewBed.FadeOut(seconds);
            calloutCh.FadeOut(seconds);
            keyCh.FadeOut(seconds);
            for (int i = 0; i < beep.Length; i++) beep[i].FadeOut(seconds);
            if (probeMode) computerCh.FadeOut(seconds);
        }

        // ---------------------------------------------------------------- hotkey and settings

        private void HandleHotkey()
        {
            if (window != null && window.CapturingKey) return;
            bool mute = muteKey != KeyCode.None && Input.GetKeyDown(muteKey);
            bool count = countdownKey != KeyCode.None && Input.GetKeyDown(countdownKey);
            mute = mute && (muteModifier == KeyCode.None || ModifierHeld(muteModifier));
            count = count && (countdownModifier == KeyCode.None || ModifierHeld(countdownModifier));
            if ((!mute && !count) || InputLocks.Block(mute ? "mute" : "countdown")) return;
            if (mute) ToggleMute();
            if (count) ToggleCountdown();
        }

        /// <summary>Countdown hotkey: starts the count on the pad, or stops a running count (with "Launch cancelled.").</summary>
        public void ToggleCountdown()
        {
            if (countdown == null) return;
            if (countdown.Running) countdown.Stop();
            else countdown.Start(FlightGlobals.ActiveVessel);
        }

        internal static bool ModifierHeld(KeyCode m)
        {
            if (Input.GetKey(m)) return true;
            switch (m)
            {
                case KeyCode.LeftAlt: return Input.GetKey(KeyCode.RightAlt) || Input.GetKey(KeyCode.AltGr);
                case KeyCode.RightAlt: return Input.GetKey(KeyCode.LeftAlt);
                case KeyCode.LeftControl: return Input.GetKey(KeyCode.RightControl);
                case KeyCode.RightControl: return Input.GetKey(KeyCode.LeftControl);
                case KeyCode.LeftShift: return Input.GetKey(KeyCode.RightShift);
                case KeyCode.RightShift: return Input.GetKey(KeyCode.LeftShift);
                default: return false;
            }
        }

        public void ToggleMute()
        {
            settings.muted = !settings.muted;
            SaveSettings();
            try { ScreenMessages.PostScreenMessage(settings.muted ? "Lonapse: muted" : "Lonapse: unmuted", 2f); }
            catch (Exception e) { Log.Exception("ToggleMute", e); }
            Log.Info(settings.muted ? "Muted by hotkey" : "Unmuted by hotkey");
        }

        public void SaveSettings()
        {
            if (Store(settings)) settingsDirty = false;
        }

        /// <summary>Saves the settings and what was heard. The Space Center uses it too.</summary>
        internal static bool Store(Settings s)
        {
            s.Clamp();
            Log.verbose = s.verboseLog;
            Log.quiet = s.quietLog;
            bool saved = s.Save();
            SaveLineMemory();   // also when the window closes, so a crash loses little
            return saved;
        }

        Settings ISettingsHost.settings { get { return settings; } }
        Subtitles ISettingsHost.subtitles { get { return subtitles; } }
        bool ISettingsHost.settingsDirty { set { settingsDirty = value; } }
        void ISettingsHost.TryContract(bool completed, double funds, double sci, double rep, IList<string> keys)
        {
            if (director != null) director.RuntimeContract(completed, funds, sci, rep, keys);
        }

        public void ResetTuning()
        {
            settings.tuning = new Tuning();
            stress.tu = settings.tuning;
            SaveSettings();
            Log.Info("Tuning reset to defaults");
        }

        public void TestExchange()
        {
            if (!CanStartAudio)
            {
                Log.Info("Test exchange ignored, gate is " + gateReason);
                try { ScreenMessages.PostScreenMessage("Lonapse: no test, gate is " + gateReason, 2f); } catch (Exception) { }
                return;
            }
            director.TriggerTestExchange();
        }

        // ---------------------------------------------------------------- GUI

        private void OnGUI()
        {
            if (!started || uiHidden) return;
            try
            {
                // with the gate closed only the crew_lost final call's line is shown (director.UpdateClosedGate)
                if (settings.subtitles && (gateOpen || (director != null && Time.unscaledTime < director.finalSubtitleUntil)))
                    subtitles.Draw();
                if (window != null) window.Draw();
                if (overlay != null && settings.showDebug) overlay.Draw();
            }
            catch (Exception e) { Log.Exception("OnGUI", e); }
        }
    }
}
