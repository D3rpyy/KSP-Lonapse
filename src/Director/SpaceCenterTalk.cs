// Talk at the Space Center: the debrief after a flight, and Mission Control on a contract that ends there.
//
// It asks the flight log what to talk about and never starts because the player arrives at the Space Center. A flight
// that still goes on has no finished trip, and a revert or a quickload takes the trip out of the log again.
// The flight addon does not exist in this scene, so this has its own channels, subtitles and settings.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using KSP.UI.Screens;

namespace Lonapse
{
    [KSPAddon(KSPAddon.Startup.SpaceCentre, false)]
    public sealed class SpaceCenterTalk : MonoBehaviour, ISettingsHost
    {
        public static SpaceCenterTalk Instance;

        const float FirstLook = 4f, LookEvery = 1f;     // s. The scene and the recovery summary come first
        const float DebriefWait = 3f;                   // s more before a debrief, the scene may still be loading then
        const float BetweenLines = 0.35f, BetweenTalks = 2.5f;
        const float VoiceWait = 20f;                    // s. The voices may still be loading when a save has just opened
        // a recovery can end many contracts at once. A line somebody wrote for the contract gets more room
        const int MaxContracts = 2, MaxOwnContracts = 4;
        const float ContractGap = 60f;                  // s before the next batch may be read out
        const string TableRel = "GameData/Lonapse/Phrases/SpaceCenter/debrief.tsv";

        sealed class Said
        {
            public CenterLine line;
            public KerbalVoice kerbal;
            public string who;
            public AudioClip clip;
            public bool asked, ready, shared;   // shared: the clip belongs to a clip library
            public float wait;
        }

        static DialogueTable table;     // read once per session, it is not part of the save
        static bool tableRead;

        internal Settings settings;
        SettingsWindow window;
        bool settingsDirty;
        string hotkeyText = "", countdownText = "";
        readonly System.Random rng = new System.Random();
        readonly Subtitles subtitles = new Subtitles();
        readonly Queue<Said> queue = new Queue<Said>();
        readonly List<AudioClip> own = new List<AudioClip>();
        VoiceChannel crewCh, controlCh, beepCh, playing;
        ProbeVoiceRegistry probeVoices;
        ProbeVoiceSpec probe;
        float look = FirstLook, gap, contractsAt = -1000f;
        int contracts;
        bool started, destroyed, paused, uiHidden, debriefNext;

        // ---------------- lifecycle ----------------

        private void Awake()
        {
            Instance = this;
            Log.SetMainThread();
            try
            {
                GameEvents.Contract.onCompleted.Add(OnCompleted);
                GameEvents.Contract.onFailed.Add(OnFailed);
                GameEvents.onGamePause.Add(OnPause);
                GameEvents.onGameUnpause.Add(OnUnpause);
                GameEvents.onHideUI.Add(OnHideUI);
                GameEvents.onShowUI.Add(OnShowUI);
                GameEvents.onGUIApplicationLauncherReady.Add(AddButton);
                GameEvents.onGUIApplicationLauncherDestroyed.Add(RemoveButton);
            }
            catch (Exception e) { Log.Exception("SpaceCenterTalk.Awake", e); }
        }

        private void Start()
        {
            try
            {
                ProbeLinesetNodes.Load();   // before the settings, as in a flight
                settings = Settings.Load();
                RuntimeVoice.Sniffs = settings.screams;
                subtitles.settings = settings;
                // before the channels: a voice channel reads its microphone ambience from the clip library once per session
                ClipLibrary.Build();
                // the lines of contract packs are in the big tables. The first flight then finds them read
                PhraseClips.SetMutedMods(settings.mutedMods);
                PhraseClips.Build();
                ReadTable();
                Tuning tu = settings.tuning;
                crewCh = new VoiceChannel(transform, "centerCrew", ChannelKind.Crew, 64, tu.crewHp, tu.crewLpCalm, 0f, true);
                controlCh = new VoiceChannel(transform, "centerControl", ChannelKind.Crew, 80, tu.crewHp, tu.crewLpCalm, 0f, true);
                beepCh = new VoiceChannel(transform, "centerBeep", ChannelKind.Beep, 100, 250f, 6000f, 0.08f, false);
                RefreshKeys();
                window = new SettingsWindow(this);
                started = true;
                if (ApplicationLauncher.Ready) AddButton();
            }
            catch (Exception e) { Log.Exception("SpaceCenterTalk.Start", e); }
        }

        private void OnDestroy()
        {
            destroyed = true;
            if (ReferenceEquals(Instance, this)) Instance = null;
            try
            {
                GameEvents.Contract.onCompleted.Remove(OnCompleted);
                GameEvents.Contract.onFailed.Remove(OnFailed);
                GameEvents.onGamePause.Remove(OnPause);
                GameEvents.onGameUnpause.Remove(OnUnpause);
                GameEvents.onHideUI.Remove(OnHideUI);
                GameEvents.onShowUI.Remove(OnShowUI);
                GameEvents.onGUIApplicationLauncherReady.Remove(AddButton);
                GameEvents.onGUIApplicationLauncherDestroyed.Remove(RemoveButton);
            }
            catch (Exception e) { Log.Exception("SpaceCenterTalk.events", e); }
            RemoveButton();
            try { if (settingsDirty) SaveSettings(); } catch (Exception e) { Log.Exception("SpaceCenterTalk.save", e); }
            try { StopAll(); } catch (Exception e) { Log.Exception("SpaceCenterTalk.stop", e); }
            foreach (VoiceChannel c in new[] { crewCh, controlCh, beepCh })
                try { if (c != null) c.Destroy(); } catch (Exception e) { Log.Exception("SpaceCenterTalk.channel", e); }
            try { LonapseAddon.SaveLineMemory(); } catch (Exception e) { Log.Exception("SpaceCenterTalk.memory", e); }
        }

        void OnPause() { paused = true; foreach (VoiceChannel c in new[] { crewCh, controlCh, beepCh }) if (c != null) c.Pause(); }
        void OnUnpause() { paused = false; foreach (VoiceChannel c in new[] { crewCh, controlCh, beepCh }) if (c != null) c.UnPause(); }
        void OnHideUI() { uiHidden = true; }
        void OnShowUI() { uiHidden = false; }

        // ---------------- settings window ----------------

        void AddButton()
        {
            try { if (window != null) window.CreateButton(); }
            catch (Exception e) { Log.Exception("SpaceCenterTalk.AddButton", e); }
        }

        void RemoveButton()
        {
            try { if (window != null) window.RemoveButton(); }
            catch (Exception e) { Log.Exception("SpaceCenterTalk.RemoveButton", e); }
        }

        /// <summary>The settings in use at the Space Center. Everything there has to change this one copy, a save of a
        /// second copy would undo what the player just set in the window.</summary>
        internal static Settings Live()
        {
            return Instance != null && Instance.settings != null ? Instance.settings : Settings.Load();
        }

        Settings ISettingsHost.settings { get { return settings; } }
        Subtitles ISettingsHost.subtitles { get { return subtitles; } }
        bool ISettingsHost.settingsDirty { set { settingsDirty = value; } }
        public string HotkeyText { get { return hotkeyText; } }
        public string CountdownKeyText { get { return countdownText; } }

        public void RefreshKeys()
        {
            hotkeyText = LonapseAddon.KeyText(settings.MuteKeyCode, settings.MuteModifierCode);
            countdownText = LonapseAddon.KeyText(settings.CountdownKeyCode, settings.CountdownModifierCode);
        }

        public void SaveSettings()
        {
            if (LonapseAddon.Store(settings)) settingsDirty = false;
        }

        public void ResetTuning()
        {
            settings.tuning = new Tuning();
            SaveSettings();
            Log.Info("Tuning reset to defaults");
        }

        public void TryContract(bool completed, double funds, double sci, double rep, IList<string> keys)
        {
            CenterLine line = OwnContractLine(keys, completed, funds, sci, rep);
            if (line != null) queue.Enqueue(new Said { line = line, who = "MC" });
        }

        static void ReadTable()
        {
            if (tableRead) return;
            tableRead = true;
            string path = Path.Combine(KSPUtil.ApplicationRootPath, TableRel);
            if (!File.Exists(path)) { Log.Warn("Space Center: no lines, " + TableRel + " is missing"); return; }
            var errors = new List<string>();
            table = DialogueTable.Parse(File.ReadAllLines(path, System.Text.Encoding.UTF8), "SpaceCenter/debrief.tsv", errors);
            for (int i = 0; i < errors.Count && i < 10; i++) Log.Warn("Space Center lines: " + errors[i]);
            Log.Info("Space Center: " + table.Lines.Count + " lines");
        }

        // ---------------- every frame ----------------

        bool On { get { return settings.enabled && !settings.muted && !settings.loadFailed; } }

        private void Update()
        {
            if (!started) return;
            try { Tick(Mathf.Min(Time.unscaledDeltaTime, 0.1f)); }
            catch (Exception e) { Log.Exception("SpaceCenterTalk.Update", e); StopAll(); }
        }

        void Tick(float dt)
        {
            MuteKey();
            if (window != null && (!window.Visible || uiHidden || paused)) window.ReleaseLock();
            // muted or switched off in the window
            if (!On && (playing != null || queue.Count > 0)) StopAll();
            float all = settings.masterVolume * LonapseAddon.GameGain(settings, AudioListener.volume);
            crewCh.SetDsp(settings.useDsp); controlCh.SetDsp(settings.useDsp); beepCh.SetDsp(settings.useDsp);
            crewCh.Update(dt, settings.intercomVolume, all);
            controlCh.Update(dt, settings.controlVolume, all);
            beepCh.userGain = Math.Max(1f, settings.beepVolume);
            beepCh.Update(dt, Math.Min(settings.beepVolume, 1f), all);
            if (paused) return;

            if (playing != null)
            {
                if (playing.Busy) return;
                playing = null;
                gap = queue.Count > 0 ? BetweenLines : BetweenTalks;
                if (queue.Count == 0) FreeClips();
            }
            if (gap > 0f) { gap -= dt; return; }
            if (queue.Count > 0) { Head(dt); return; }
            if ((look -= dt) > 0f) return;
            look = LookEvery;
            LookForTalk();
        }

        void LookForTalk()
        {
            FlightLogModule m = FlightLogModule.Current;
            if (m == null || table == null) return;
            Debrief.Recall(m.book, LonapseAddon.LineMemory);
            DebriefJob job = Debrief.Next(m.book, FlightLogModule.Now());
            if (job == null) { debriefNext = false; return; }
            // not told yet, so a player who leaves in these seconds still gets it later
            if (!debriefNext) { debriefNext = true; look = DebriefWait; return; }
            debriefNext = false;
            // told as soon as it starts, so a talk the player walks out on does not come back
            job.MarkTold();
            Debrief.Remember(job, LonapseAddon.LineMemory);
            LonapseAddon.SaveLineMemory();
            if (!On || !settings.debriefs) return;
            string note = Begin(job);
            Log.Info("Debrief: " + note);
        }

        string Begin(DebriefJob job)
        {
            string why = RuntimeVoice.Missing("mc");
            if (why != null) return "no voices (" + why + ")";
            Goals(job);
            // a flight from before the log kept who they are
            KerbalRoster roster = HighLogic.CurrentGame != null ? HighLogic.CurrentGame.CrewRoster : null;
            if (roster != null) foreach (Trip x in job.Trips) if (!x.probe) FlightLogModule.Person(x, roster[x.key]);
            List<CenterLine> lines = Debrief.Write(table, job, World(), FlightLogModule.Current.book.Before(job.Trips), LonapseAddon.LineMemory, rng);
            if (lines.Count == 0) return "no lines fit";
            Trip t = job.Trips[0];
            if (job.Probe && !job.Lost) probe = ProbeVoice(t);
            var voices = new Dictionary<string, KerbalVoice>();
            foreach (CenterLine l in lines) Add(l, voices, job);
            Log.Info("Debrief lines: " + string.Join(" ", lines.ConvertAll(l => l.Id).ToArray()));
            return t.ship + ", " + job.Trips.Count + (job.Probe ? " probe" : " kerbal(s)") + (job.Lost ? " lost" : " recovered") + ", " + lines.Count + " lines";
        }

        void Add(CenterLine l, Dictionary<string, KerbalVoice> voices, DebriefJob job)
        {
            var s = new Said { line = l, who = "MC" };
            if (l.Role == "probe") s.who = string.IsNullOrEmpty(job.Trips[0].name) ? "Probe" : job.Trips[0].name;
            else if (l.Kerbal != null)
            {
                KerbalVoice k;
                if (!voices.TryGetValue(l.Kerbal, out k)) voices[l.Kerbal] = k = VoiceOf(l.Kerbal, settings.personalityEffects) ?? VoiceOf(job.Trips.Find(x => x.key == l.Kerbal), settings.personalityEffects);
                if (k == null) return;      // gone from the roster, and the log does not know them either
                s.kerbal = k;
                s.who = k.displayName;
            }
            queue.Enqueue(s);
        }

        // ---------------- one line ----------------

        /// <summary>The first line in the queue: it plays when its voice is ready. The one after it is made meanwhile.</summary>
        void Head(float dt)
        {
            int n = 0;
            foreach (Said s in queue) { if (n++ == 2) break; Ask(s); }
            Said head = queue.Peek();
            if (!head.ready)
            {
                if ((head.wait += dt) < VoiceWait) return;
                Log.Warn("Space Center: " + head.line.Id + " took too long, only its subtitle is shown");
            }
            queue.Dequeue();
            head.ready = true;
            Play(head);
        }

        void Ask(Said s)
        {
            if (s.asked) return;
            s.asked = true;
            if (s.line.Role == "probe") { s.clip = Beep(s.line.Mood); s.shared = true; s.ready = true; return; }
            string kind = RuntimeDelivery.KindFor(s.kerbal == null ? "mc" : s.kerbal.isFemale ? "f" : "m", s.line.Band, "chatter", s.line.Topic);
            // the tower may have been the last voice on the air in the flight before
            if (s.kerbal == null) kind = kind != null && kind.EndsWith(".sad", StringComparison.Ordinal) ? "mc.sad" : "mc";
            string why = kind == null ? "no voice" : RuntimeVoice.Missing(kind);
            if (why != null) { Log.Warn("Space Center: " + s.line.Id + " has no voice (" + why + ")"); s.ready = true; return; }
            RuntimeVoice.Shared.Request(kind, s.line.Spanish, s.line.English, r =>
            {
                if (destroyed || s.ready) { if (r.clip != null) Destroy(r.clip); return; }
                s.clip = r.clip;
                if (r.clip != null) own.Add(r.clip);
                s.ready = true;
            });
        }

        void Play(Said s)
        {
            Tuning tu = settings.tuning;
            VoiceChannel c = s.line.Role == "probe" ? beepCh : s.kerbal != null ? crewCh : controlCh;
            float seconds = Mathf.Max(1.5f, (s.line.English ?? "").Length * 0.06f);
            if (s.clip == null) gap = seconds + BetweenLines;     // no sound, so only time to read it
            else if (s.line.Role == "probe")
            {
                c.Play(s.clip, 0.7f, 1f, false, 0f);
                c.probeBeep = true;
                c.baseDistortion = 0f;
            }
            else
            {
                // everybody sits in one room, so this is the sound of the intercom without the radio
                bool female = s.kerbal != null && s.kerbal.isFemale;
                float timbre = s.kerbal != null ? s.kerbal.timbre : 1f;
                float pitch = s.kerbal != null ? ChatterDirector.CrewPlaybackPitch(tu, s.kerbal, s.kerbal.Pitch, 0f, 0f, false) : 1f;
                c.SetPreset(true, tu, false, female);
                c.Play(s.clip, s.kerbal != null ? DcMath.CrewVolume(0f) : DcMath.McVolume, pitch, false, 0f);
                c.boost = MixMath.DbToLin(settings.voiceBoostDb);
                c.compressor = settings.voiceCompressor;
                c.SetIntercomFilters(timbre, 0f, tu);
            }
            if (s.clip != null) { playing = c; seconds = c.duration; }
            if (settings.subtitles) subtitles.Show(s.who, settings.spanishSubtitles && !string.IsNullOrEmpty(s.line.Spanish) ? RuntimeSpeech.Readable(s.line.Spanish) : s.line.English, seconds);
            Log.Debug("Space Center: " + s.who + ", " + s.line.Id);
        }

        void StopAll()
        {
            queue.Clear();
            foreach (VoiceChannel c in new[] { crewCh, controlCh, beepCh }) if (c != null) c.Stop();
            playing = null;
            subtitles.Clear();
            FreeClips();
        }

        void FreeClips()
        {
            foreach (AudioClip c in own) if (c != null) Destroy(c);
            own.Clear();
        }

        private void OnGUI()
        {
            if (!started || uiHidden || paused) return;
            try
            {
                if (settings.subtitles) subtitles.Draw(settings);
                if (window != null) window.Draw();
            }
            catch (Exception e) { Log.Exception("SpaceCenterTalk.OnGUI", e); }
        }

        // ---------------- voices ----------------

        /// <summary>The voice of a kerbal in this save, also one who is not in a ship here. Null when the save has no such kerbal.</summary>
        internal static KerbalVoice VoiceOf(string name, bool personalityEffects)
        {
            Game g = HighLogic.CurrentGame;
            ProtoCrewMember pcm = g != null && g.CrewRoster != null ? g.CrewRoster[name] : null;
            if (pcm == null) return null;
            KerbalVoice k = KerbalVoice.Create(pcm.name, pcm.courage, pcm.stupidity, pcm.isBadass, pcm.gender == ProtoCrewMember.Gender.Female);
            k.displayName = Names.Localize(pcm.name);
            k.ApplyPersona(new Persona(pcm.courage, pcm.stupidity, pcm.isBadass, pcm.veteran, pcm.trait), personalityEffects);
            return k;
        }

        /// <summary>The voice of a kerbal who is not on the roster any more, out of the flight log. The same voice as in the flight.</summary>
        static KerbalVoice VoiceOf(Trip t, bool personalityEffects)
        {
            if (t == null || t.job.Length == 0) return null;
            KerbalVoice k = KerbalVoice.Create(t.key, t.courage, t.stupidity, t.badass, t.female);
            k.displayName = t.name;
            k.ApplyPersona(new Persona(t.courage, t.stupidity, t.badass, t.veteran, t.job), personalityEffects);
            return k;
        }

        /// <summary>The beeps this probe had in the flight. A voice that is gone gives the default one.</summary>
        ProbeVoiceSpec ProbeVoice(Trip t)
        {
            if (probeVoices == null) probeVoices = ProbeVoiceRegistry.Build(LonapseAddon.ReadConfigVoices(), settings.probeVoices);
            return probeVoices.Get(t.voice) ?? probeVoices.Get(ProbeCores.Keys[0]);
        }

        AudioClip Beep(string mood)
        {
            if (probe == null || !settings.beepsEnabled) return null;
            if (probeVoices.UsesStockClips(probe)) return ClipLibrary.Next(ProbeCores.Folder(probe.Name, mood), rng);
            return ProbeVoiceBank.Next(probe, mood, rng) ?? ClipLibrary.Next(ProbeCores.Folder(probe.Lines, mood), rng);
        }

        internal static DebriefWorld World()
        {
            var w = new DebriefWorld { Home = Names.OfHome(), Day = DayLength() };
            foreach (CelestialBody b in FlightGlobals.Bodies) if (FlightLogWatcher.IsStar(b)) w.Stars.Add(Trip.Clean(Names.OfBody(b)));
            return w;
        }

        /// <summary>How the contracts of this flight stand now. Many of them only end with the recovery.</summary>
        static void Goals(DebriefJob job)
        {
            Contracts.ContractSystem all = Contracts.ContractSystem.Instance;
            if (all == null) return;
            foreach (Trip t in job.Trips)
                foreach (TripGoal g in t.goals.ToArray())
                {
                    if (g.state.Length > 0) continue;
                    Predicate<Contracts.Contract> same = x => x != null && x.ContractGuid.ToString("N") == g.id;
                    Contracts.Contract c = all.Contracts.Find(same) ?? all.ContractsFinished.Find(same);
                    if (c == null) continue;
                    if (ContractIdentity.Cancelled(c)) t.Goal(g.id, 0, 0, "cancelled");
                    else if (c.ContractState == Contracts.Contract.State.Completed) g.state = "done";
                    else if (c.ContractState == Contracts.Contract.State.Failed || c.ContractState == Contracts.Contract.State.DeadlineExpired) g.state = "failed";
                }
        }

        static double DayLength()
        {
            try { return KSPUtil.dateTimeFormatter.Day; } catch (Exception) { return 21600; }
        }

        // ---------------- contracts ----------------

        void OnCompleted(Contracts.Contract c)
        {
            if (c != null) Contract(c, true, c.FundsCompletion, c.ScienceCompletion, c.ReputationCompletion);
        }

        void OnFailed(Contracts.Contract c)
        {
            if (c == null) return;
            if (!ContractIdentity.Cancelled(c)) Contract(c, false, Math.Abs(c.FundsFailure), 0, Math.Abs(c.ReputationFailure));
            else if (LonapseContractLines.Current != null) LonapseContractLines.Current.Remove(c.ContractGuid);
        }

        void Contract(Contracts.Contract c, bool completed, double funds, double sci, double rep)
        {
            try
            {
                // a contract event can come while the scene is still changing, the flight addon has its own
                if (!started || HighLogic.LoadedScene != GameScenes.SPACECENTER || !On || !settings.centerContracts) return;
                CenterLine line = OwnContractLine(ContractIdentity.Keys(c), completed, funds, sci, rep);
                bool mine = line != null;
                if (Time.unscaledTime - contractsAt > ContractGap) { contracts = 0; contractsAt = Time.unscaledTime; }
                if (contracts >= (mine ? MaxOwnContracts : MaxContracts)) return;
                if (line == null) line = table != null ? Debrief.Contract(table, completed, funds, LonapseAddon.LineMemory, rng) : null;
                if (line == null) return;
                contracts++;
                queue.Enqueue(new Said { line = line, who = "MC" });
                Log.Info("Space Center: contract " + (completed ? "completed" : "failed") + ", " + line.Id + (mine ? " (own line)" : ""));
            }
            catch (Exception e) { Log.Exception("SpaceCenterTalk.Contract", e); }
            finally { if (LonapseContractLines.Current != null) LonapseContractLines.Current.Remove(c.ContractGuid); }
        }

        /// <summary>The line the player, a contract pack or a mod gave this contract, null when there is none that fits.</summary>
        CenterLine OwnContractLine(IList<string> keys, bool completed, double funds, double sci, double rep)
        {
            IList<RuntimeTemplate> all = PhraseClips.runtimeTemplates;
            string type = RuntimeLines.ContractFor(all, keys, completed, funds >= 1);
            string topic = RuntimeLines.ContractTopic(all, type);
            if (topic == null) return null;
            bool every = type == ContractLines.EveryContract;
            var nums = new Dictionary<string, double>();
            // a line for every contract says 0 for a value this one does not pay
            if (funds >= 1 || every) nums["funds"] = funds;
            if (completed && (sci >= 0.05 || every)) nums["con_sci"] = sci;
            if (rep >= 0.5 || every) nums["con_rep"] = rep;
            if (Funding.Instance != null) nums["funds_total"] = Funding.Instance.Funds;
            if (Contracts.ContractSystem.Instance != null)
                nums["contracts"] = Contracts.ContractSystem.Instance.Contracts.FindAll(x => x != null && x.ContractState == Contracts.Contract.State.Active).Count;
            var names = new Dictionary<string, string[]>();
            string[] words = RuntimeLines.ContractWords(all, type);
            if (words != null) names["contract"] = new[] { LonapseText.ReverseText(words[0]), words[1] };
            string home = Names.OfHome();
            if (home != null) names["body"] = names["home"] = new[] { RuntimeLines.BodySpoken(home), RuntimeLines.BodyEnglish(home) };
            // the ship that just came home, there is no active one here
            FlightLogModule m = FlightLogModule.Current;
            Trip last = m != null ? m.book.done.FindLast(t => t.how == TripEnd.Recovered) : null;
            string ship = last != null ? RuntimeLines.VesselSpeakable(last.ship) : null;
            if (ship != null) names["vessel"] = new[] { RuntimeSpeech.Respell(ship), RuntimeLines.CleanName(last.ship) };
            // this mission day has no meaning here, so a line with it falls back to a general one
            foreach (string kind in completed ? new[] { "contract_funds", "contract_done" } : new[] { "contract_failed" })
            {
                List<RuntimeTemplate> fit = RuntimeLines.Fitting(all, kind, null, nums, names).FindAll(t => t.On.Contains(topic));
                if (fit.Count == 0) continue;
                fit = LonapseAddon.LineMemory.Freshest(fit, t => t.Id);
                RuntimeTemplate pick = fit[rng.Next(fit.Count)];
                List<int> ways = RuntimeLines.FillableVersions(pick, nums, names);
                string es, en;
                if (ways.Count == 0 || !RuntimeLines.Fill(pick, ways[rng.Next(ways.Count)], nums, names, out es, out en)) continue;
                LonapseAddon.LineMemory.Stamp(pick.Id);
                return new CenterLine { Id = pick.Id, Role = "mc", Band = "calm", Spanish = es, English = en };
            }
            return null;
        }

        // ---------------- keys and testing ----------------

        /// <summary>The mute key of a flight also works here. It is the only way to stop a talk that is going on.</summary>
        void MuteKey()
        {
            if (window != null && window.CapturingKey) return;
            KeyCode key = settings.MuteKeyCode, mod = settings.MuteModifierCode;
            if (key == KeyCode.None || !Input.GetKeyDown(key) || (mod != KeyCode.None && !LonapseAddon.ModifierHeld(mod))) return;
            if (InputLocks.Block("mute")) return;
            settings.muted = !settings.muted;
            SaveSettings();
            if (settings.muted) StopAll();
            ScreenMessages.PostScreenMessage(settings.muted ? "Lonapse: muted" : "Lonapse: unmuted", 2f);
        }

        /// <summary>For the log window: the talk about the last finished flight again. Says what it does.</summary>
        public string Replay()
        {
            FlightLogModule m = FlightLogModule.Current;
            if (!started || m == null) return "not ready yet";
            if (table == null) return "the lines are missing";
            if (m.book.done.Count == 0) return "no finished flight in the log";
            // the last recovered flight, or the last lost one when nobody came home yet
            Trip last = m.book.done.FindLast(t => t.how == TripEnd.Recovered) ?? m.book.done[m.book.done.Count - 1];
            var copy = new FlightLogBook();
            foreach (Trip t in m.book.done)
            {
                bool same = ReferenceEquals(t, last) || (last.group.Length > 0 && t.group == last.group);
                if (!same) continue;
                Trip c = Trip.FromValues(t.ToValues());
                c.told = false;
                copy.done.Add(c);
            }
            DebriefJob job = Debrief.Next(copy, last.end);
            if (job == null) return "nothing to say";
            StopAll();
            gap = 0f;
            return Begin(job);
        }
    }
}
