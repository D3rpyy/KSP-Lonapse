// The player of Director Mode. It makes the voices of a scene and plays its lines when the player says so.
// The stage lives outside the flight addon. A quickload, a revert and a switch to a ship far away load the flight scene again,
// and that destroys the addon with all its channels. The scene, its voices and its place in the script have to survive that.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lonapse
{
    public sealed class SceneStage : MonoBehaviour
    {
        /// <summary>A line with its sound. The sound is kept, so every take sounds the same and a lost clip can be made again.</summary>
        sealed class Cue
        {
            public SceneLine line;
            public string made;           // what the sound was made from, another text or voice needs a new one
            public float[] samples;
            public AudioClip clip;
            public bool shared, asked;    // shared: the clip belongs to the clip library or the probe voices
            public bool gone;             // not in the scene any more
            public string error;
        }

        const float SkipFade = 0.12f, CutFade = 0.08f;
        const float RewindSeconds = 1f;      // game time that goes back this much is a quickload or a revert
        const float EditQuiet = 0.8f;        // seconds without a change before a new text gets a voice

        static SceneStage instance;

        /// <summary>A scene is on: the automatic talk stays quiet.</summary>
        public static bool Active { get { return instance != null && instance.script != null; } }
        public static SceneStage Current { get { return instance; } }
        static readonly VoiceChannel[] None = new VoiceChannel[0];
        /// <summary>The channels with kerbals, for the mouths and the faces.</summary>
        public static VoiceChannel[] Speakers { get { return Active ? instance.crew : None; } }

        /// <summary>Mission Control of the scene, so the crew hears it. Null without a scene.</summary>
        public static VoiceChannel Control { get { return Active ? instance.control : null; } }

        /// <summary>The line of a scene with an emotion that the writer chose. It goes before everything the flight does to a face.</summary>
        public static bool Directs(PhraseEntry line) { return line != null && line.Event == "scene" && Emotions.Of(line) != Emotion.None; }

        public SceneScript Script { get { return script; } }
        public bool Paused { get; private set; }

        SceneScript script;
        int seenVersion = -1, changedVersion = -1;
        float changedAt;
        bool seenEnglish;
        string seenProbe = "";               // the voice of the probe core on the ship, empty without one
        bool uiHidden, gamePaused;
        readonly Dictionary<SceneLine, Cue> cues = new Dictionary<SceneLine, Cue>();
        readonly List<Cue> old = new List<Cue>();
        readonly Dictionary<string, KerbalVoice> cast = new Dictionary<string, KerbalVoice>();
        VoiceChannel[] crew = None;
        VoiceChannel control, beep;
        VoiceChannel[] all = None;
        readonly Dictionary<VoiceChannel, Cue> cueOn = new Dictionary<VoiceChannel, Cue>();
        readonly Subtitles subtitles = new Subtitles { ownWords = true };
        Settings settings;
        LonapseAddon lastHost;
        double lastUt;

        // the place in the script. Lines and no numbers, because the player can move them while the scene is on
        SceneLine now, next, takeStart;      // the first line of what played last, what Next plays, where this take began
        int nextAt;
        bool takeOpen;

        // what the player asked for. It starts when it is quiet and its voices are ready
        SceneLine wanted;
        bool wantedOnly;

        // what plays
        readonly List<Cue> run = new List<Cue>();
        readonly HashSet<SceneLine> played = new HashSet<SceneLine>();   // the lines of the last block, a preview doesn't count
        float[] times = new float[0];
        int started;
        float clock;
        bool playing, previewing;
        bool auto;                           // the scene goes on by itself after every step
        float quiet;                         // seconds of silence since the last step

        // what was heard in the last take, for the .srt. It stays when the scene goes off
        sealed class Heard { public HeardLine line; public VoiceChannel on; public Cue cue; }
        readonly List<HeardLine> take = new List<HeardLine>();
        readonly List<Heard> hearing = new List<Heard>();
        double takeAt;
        SceneScript takeOf;
        string takeFile;                     // the file of this take, so a second save writes the same one

        /// <summary>This scene has a take with lines that can be saved as subtitles.</summary>
        public static bool HasTake(SceneScript s) { return instance != null && s != null && instance.takeOf == s && instance.take.Count > 0; }

        /// <summary>Saves the subtitles of the last take next to its scene. Gives what to tell the player.</summary>
        public string SaveTake()
        {
            if (takeOf == null || take.Count == 0) return "There is no take yet.";
            string why;
            string file = SceneLibrary.SaveSubtitles(takeOf, SceneSubtitles.Srt(take), takeFile, out why);
            if (file == null) return "The subtitles are not saved, " + why + ".";
            takeFile = file;
            return "Saved LonapseDirector/" + takeOf.folder + "/" + file;
        }

        /// <summary>Moves the end of every line that can still be heard. A line that fades out is over.</summary>
        void Listen()
        {
            for (int i = hearing.Count - 1; i >= 0; i--)
            {
                Heard h = hearing[i];
                Cue c;
                h.line.end = Time.realtimeSinceStartup - takeAt;
                if (!h.on.Busy || h.on.FadingOut || !cueOn.TryGetValue(h.on, out c) || c != h.cue) hearing.RemoveAt(i);
            }
        }

        public static SceneStage Ensure()
        {
            if (instance == null)
            {
                var go = new GameObject("Lonapse_SceneStage");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<SceneStage>();
                instance.useGUILayout = false;
            }
            return instance;
        }

        private void Awake()
        {
            GameEvents.onHideUI.Add(HideUi);
            GameEvents.onShowUI.Add(ShowUi);
        }

        private void OnDestroy()
        {
            GameEvents.onHideUI.Remove(HideUi);
            GameEvents.onShowUI.Remove(ShowUi);
        }

        void HideUi() { uiHidden = true; }
        void ShowUi() { uiHidden = false; }

        // ---------------- the scene ----------------

        /// <summary>Puts a scene on and makes its voices. Gives null, or why it can't.</summary>
        public string Load(LonapseAddon host, SceneScript s)
        {
            if (s == null) return "there is no scene";
            if (host == null || !host.Started) return "that only works in a flight";
            string why = RuntimeVoice.Missing("mc") ?? RuntimeVoice.Missing("m") ?? RuntimeVoice.Missing("f");
            if (why != null) return why;
            Close();
            settings = host.settings;
            subtitles.settings = settings;
            if (crew.Length == 0) MakeChannels();
            lastHost = host;
            lastUt = Planetarium.GetUniversalTime();
            script = s;
            Sync(host);
            next = takeStart = s.lines.Count > 0 ? s.lines[0] : null;
            nextAt = 0;
            Log.Info("Director Mode: scene \"" + s.title + "\" is on, " + s.lines.Count + " lines");
            return null;
        }

        public void Close()
        {
            if (script != null) Log.Info("Director Mode: scene off");
            Silence(0f);
            script = null;
            now = next = takeStart = wanted = null;
            takeOpen = Paused = auto = false;
            foreach (Cue c in cues.Values) Drop(c);
            cues.Clear();
            cast.Clear();
            Sweep();
        }

        void Drop(Cue c)
        {
            c.gone = true;
            old.Add(c);
        }

        /// <summary>Frees the sounds that nobody uses any more. A line that still plays keeps its sound until it is done.</summary>
        void Sweep()
        {
            for (int i = old.Count - 1; i >= 0; i--)
            {
                Cue c = old[i];
                if (c.asked) continue;
                bool used = playing && run.Contains(c);
                foreach (VoiceChannel ch in all) { Cue on; if (ch.Busy && cueOn.TryGetValue(ch, out on) && on == c) used = true; }
                if (used) continue;
                if (!c.shared && c.clip != null) Destroy(c.clip);
                old.RemoveAt(i);
            }
        }

        /// <summary>Follows the script after a change: new voices for new texts, and a place in the script that still exists.</summary>
        void Sync(LonapseAddon host)
        {
            seenVersion = script.version;
            seenEnglish = RuntimeSpeech.English;
            seenProbe = ProbeOf(host);
            Cast();
            foreach (SceneLine l in new List<SceneLine>(cues.Keys)) if (!script.lines.Contains(l)) { Drop(cues[l]); cues.Remove(l); }
            foreach (SceneLine l in script.lines)
            {
                string kind = l.IsProbe ? null : KindOf(l);
                string from = l.IsProbe ? "beep " + seenProbe + " " + l.mood : kind == null ? "nobody " + l.kerbal : (seenEnglish ? "en " : "es ") + kind + " " + l.text.Trim();
                Cue c;
                if (cues.TryGetValue(l, out c)) { if (c.made == from) continue; Drop(c); }
                cues[l] = c = new Cue { line = l, made = from };
                Prepare(c, kind, host);
            }
            if (now != null && script.lines.Contains(now)) SetNext(AfterPlayed());
            else
            {
                now = null;
                if (next != null || nextAt == 0) SetNext(next != null && script.lines.Contains(next) ? script.lines.IndexOf(next) : nextAt);
            }
            if (takeStart != null && !script.lines.Contains(takeStart)) takeStart = null;
            if (wanted != null && !script.lines.Contains(wanted)) wanted = null;
            Sweep();
        }

        int BlockAfter(SceneLine l) { return SceneTiming.BlockEnd(script.Starts(), script.lines.IndexOf(l)); }

        /// <summary>What comes after the lines that played. A line that was added at the end of a block while it played did not play
        /// yet, so that one is next.</summary>
        int AfterPlayed()
        {
            int at = script.lines.IndexOf(now), end = BlockAfter(now), last = at;
            for (int i = at + 1; i < end; i++) if (played.Contains(script.lines[i])) last = i;
            return last + 1;
        }

        void SetNext(int at)
        {
            nextAt = at;
            next = at >= 0 && at < script.lines.Count ? script.lines[at] : null;
        }

        /// <summary>The voices of every kerbal in the scene. They come from the save, so somebody who isn't here talks off-screen.
        /// The pitches are spread over this cast and not over a crew, so they stay the same after a switch.</summary>
        void Cast()
        {
            cast.Clear();
            foreach (SceneLine l in script.lines)
            {
                if (!l.IsKerbal || l.kerbal.Length == 0 || cast.ContainsKey(l.kerbal)) continue;
                KerbalVoice k = SpaceCenterTalk.VoiceOf(l.kerbal, settings.personalityEffects);
                if (k != null) cast[l.kerbal] = k;
            }
            foreach (bool female in new[] { false, true })
            {
                var group = new List<KerbalVoice>();
                foreach (KerbalVoice k in cast.Values) if (k.isFemale == female) group.Add(k);
                if (group.Count == 0) continue;
                float[] mul = DcMath.SpreadPitches(group.ConvertAll(k => k.basePitch).ToArray(), DcMath.CrewPitchGap(female),
                                                   DcMath.CrewFloor(female), DcMath.CrewTop(female));
                for (int i = 0; i < group.Count; i++) group[i].pitchSpread = mul[i];
            }
        }

        KerbalVoice VoiceOf(SceneLine l)
        {
            KerbalVoice k;
            return l.IsKerbal && cast.TryGetValue(l.kerbal, out k) ? k : null;
        }

        // ---------------- voices ----------------

        /// <summary>The voice kind of a line, null for a kerbal who is not in this save.</summary>
        string KindOf(SceneLine l)
        {
            KerbalVoice k = VoiceOf(l);
            if (l.IsKerbal && k == null) return null;
            // KindFor gives the tower for Mission Control near a runway, and a scene says itself who talks
            string who = k == null ? "mc" : k.isFemale ? "f" : "m";
            switch (l.Sounds)
            {
                case "tense": return who + ".tense";
                case "scared": return k == null ? "mc.mc_panic" : who + ".panic";
                case "sad":
                    RuntimeDelivery d = RuntimeDelivery.For(who);
                    return !RuntimeSpeech.English && d != null && RuntimeDelivery.SadSpeakers.ContainsKey(d.Voice) ? who + ".sad" : who;
            }
            return who;
        }

        void Prepare(Cue c, string kind, LonapseAddon host)
        {
            SceneLine l = c.line;
            if (l.IsProbe && host.probeVoice == null) { c.shared = true; c.error = "there is no probe core on this ship"; return; }
            if (l.IsProbe) { c.shared = true; c.clip = Beep(host, l.mood); if (c.clip == null) c.error = "this probe has no beep for that mood"; return; }
            if (kind == null) { c.error = l.kerbal.Length == 0 ? "nobody is picked" : Names.Localize(l.kerbal) + " is not in this save"; return; }
            string text = l.text.Trim();
            if (text.Length == 0) { c.error = "there is no text yet"; return; }
            c.asked = true;
            RuntimeVoice.Shared.RequestKept(kind, ActionVoiceDefaults.Dictionary.Translate(text), text, r =>
            {
                c.asked = false;
                c.clip = r.clip;
                c.samples = r.samples;
                if (r.clip == null) { c.error = r.error ?? "Piper gave no sound"; if (!c.gone) Log.Warn("Director Mode: a line has no sound, " + c.error); }
            });
        }

        static string ProbeOf(LonapseAddon host) { return host.probeVoice != null ? host.probeVoice.Name ?? "" : ""; }

        AudioClip Beep(LonapseAddon host, string mood)
        {
            var rng = new System.Random(1);
            ProbeVoiceRegistry voices = ProbeVoiceRegistry.Build(LonapseAddon.ReadConfigVoices(), settings.probeVoices);
            ProbeVoiceSpec v = host.probeVoice;
            if (voices.UsesStockClips(v)) return ClipLibrary.Next(ProbeCores.Folder(v.Name, mood), rng);
            return ProbeVoiceBank.Next(v, mood, rng) ?? ClipLibrary.Next(ProbeCores.Folder(v.Lines, mood), rng);
        }

        void MakeChannels()
        {
            Tuning tu = settings.tuning;
            crew = new VoiceChannel[4];
            for (int i = 0; i < crew.Length; i++)
                crew[i] = new VoiceChannel(transform, "stageCrew" + i, ChannelKind.Crew, 32, tu.crewHp, tu.crewLpCalm, 0f, true);
            control = new VoiceChannel(transform, "stageControl", ChannelKind.Control, 32, tu.controlHp, tu.controlLp, tu.controlDistortion, false);
            beep = new VoiceChannel(transform, "stageBeep", ChannelKind.Beep, 40, 250f, 6000f, 0.08f, false);
            var list = new List<VoiceChannel>(crew) { control, beep };
            all = list.ToArray();
        }

        // ---------------- the controls ----------------

        /// <summary>Plays the next line with everything that follows it by itself. Whoever still talks is cut off.</summary>
        public void Next() { if (script != null && next != null) Want(next, false); }

        public bool Auto { get { return auto; } }

        /// <summary>Plays the whole scene from the first line, without a key. Again: the line that plays is the last one.</summary>
        public void ToggleAuto()
        {
            if (script == null || script.lines.Count == 0) return;
            auto = !auto;
            Log.Info("Director Mode: autoplay " + (auto ? "on" : "off"));
            if (!auto) return;
            takeOpen = false;
            Want(script.lines[0], false);
        }

        /// <summary>Plays from this line, for a button or the key of the line.</summary>
        public void PlayFrom(SceneLine l) { if (script != null && script.lines.Contains(l)) { auto = false; Want(l, false); } }

        /// <summary>Plays one line to hear it. The place in the scene stays where it is.</summary>
        public void Preview(SceneLine l) { if (script != null && script.lines.Contains(l)) { auto = false; Want(l, true); } }

        public void Repeat()
        {
            if (script != null && (now ?? next) != null) Want(now ?? next, false);
        }

        public void Previous()
        {
            if (script == null || script.lines.Count == 0) return;
            int at = now != null ? script.lines.IndexOf(now) : next != null ? nextAt : script.lines.Count;
            Want(script.lines[at > 0 ? SceneTiming.BlockStart(script.Starts(), at - 1) : 0], false);
        }

        /// <summary>Stops and goes back to where this take began.</summary>
        public void StopTake()
        {
            if (script == null) return;
            Silence(SkipFade);
            Paused = false;
            HoldChannels();
            Rewind();
        }

        public void TogglePause()
        {
            if (script == null) return;
            Paused = !Paused;
            HoldChannels();
        }

        void Rewind()
        {
            auto = false;
            now = wanted = null;
            SetNext(takeStart != null ? Math.Max(0, script.lines.IndexOf(takeStart)) : 0);
            takeOpen = false;
        }

        /// <summary>Asks for a line. What plays now stops, and the line starts after that short fade, so they never overlap.</summary>
        void Want(SceneLine l, bool only)
        {
            if (Paused) { Paused = false; HoldChannels(); }
            Silence(SkipFade);
            wanted = l;
            wantedOnly = only;
        }

        void Begin()
        {
            SceneLine first = wanted;
            bool only = wantedOnly;
            wanted = null;
            int at = script.lines.IndexOf(first), end = only ? at + 1 : BlockAfter(first);
            if (at < 0) return;
            run.Clear();
            var plan = new List<CueTime>();
            for (int i = at; i < end; i++)
            {
                Cue c = cues[script.lines[i]];
                run.Add(c);
                plan.Add(new CueTime { start = c.line.start, delay = c.line.delay, cut = c.line.cut, mouth = c.line.Mouth, length = LengthOf(c) });
            }
            times = SceneTiming.Times(plan);
            started = 0;
            clock = 0f;
            playing = true;
            previewing = only;
            if (!only)
            {
                if (!takeOpen)
                {
                    takeOpen = true;
                    takeStart = first;
                    take.Clear();
                    hearing.Clear();
                    takeAt = Time.realtimeSinceStartup;
                    takeOf = script;
                    takeFile = null;
                }
                now = first;
                played.Clear();
                foreach (Cue c in run) played.Add(c.line);
                SetNext(end);
            }
            Log.Info("Director Mode: line " + (at + 1) + (end > at + 1 ? " to " + end : "") + " plays");
        }

        /// <summary>Stops every line. A short fade, because a hard stop clicks.</summary>
        void Silence(float fade)
        {
            Listen();
            hearing.Clear();
            playing = false;
            started = times.Length;
            wanted = null;
            foreach (VoiceChannel c in all) if (fade > 0f && !c.paused) c.FadeOutOnce(fade); else c.Stop();
            subtitles.Clear();
        }

        void HoldChannels()
        {
            foreach (VoiceChannel c in all) if (Paused || gamePaused) c.Pause(); else c.UnPause();
        }

        // ---------------- every frame ----------------

        private void Update()
        {
            if (script == null) return;
            try { Tick(Mathf.Max(0f, Time.unscaledDeltaTime)); }
            catch (Exception e) { Log.Exception("SceneStage.Update", e); Close(); }
        }

        void Tick(float dt)
        {
            if (HighLogic.LoadedScene == GameScenes.MAINMENU) { Close(); return; }
            LonapseAddon host = LonapseAddon.Instance;
            if (host == null || !host.Started || !FlightGlobals.ready)
            {
                auto = false;
                if (playing || Sounding() || wanted != null)
                {
                    Log.Info("Director Mode: the flight scene goes away while a line plays, it plays again on Next");
                    if (playing && now != null) { SetNext(script.lines.IndexOf(now)); now = null; }
                    Silence(0f);
                }
                return;
            }
            if (!ReferenceEquals(host, lastHost)) CameBack(host);
            // never lower: a quickload may set the clock back just before the old flight scene goes
            lastUt = Math.Max(lastUt, Planetarium.GetUniversalTime());

            if (script.version != seenVersion || RuntimeSpeech.English != seenEnglish || ProbeOf(host) != seenProbe)
            {
                if (changedVersion != script.version) { changedVersion = script.version; changedAt = Time.unscaledTime; }
                if (Time.unscaledTime >= changedAt + EditQuiet || wanted != null && !cues.ContainsKey(wanted)) Sync(host);
            }
            else if (old.Count > 0) Sweep();

            if (host.paused != gamePaused) { gamePaused = host.paused; HoldChannels(); }
            if (!gamePaused && Input.anyKeyDown) Keys();

            Listen();
            bool still = Paused || gamePaused;
            if (still) subtitles.Hold(dt);
            else if (wanted != null && !Sounding() && Ready()) Begin();
            else if (playing)
            {
                // the real time of the frame and no limit on it, because the sound goes on during a hitch too
                clock += dt;
                while (started < times.Length && times[started] <= clock)
                {
                    Cue c = run[started];
                    // the sound can be a frame behind the clock, and nobody may lose the last bit of a line
                    if (started > 0 && c.line.start != CueStart.With && Sounding()) { clock = times[started]; break; }
                    float late = clock - times[started++];
                    Play(c, late);
                }
                if (started >= times.Length && !Sounding())
                {
                    playing = false;
                    quiet = 0f;
                    if (next == null) { auto = false; Log.Info("Director Mode: end of the scene"); }
                }
            }
            else if (auto && !Sounding())
            {
                quiet += dt;
                if (next == null) auto = false;
                else if (quiet >= settings.directorGap) Want(next, false);
            }
            UpdateChannels(host, dt);
        }

        void Keys()
        {
            Settings s = settings;
            Action act = null;
            string name = null;
            if (HotKey.Of(s.directorNext).Down()) { act = Next; name = "next line"; }
            else if (HotKey.Of(s.directorPrevious).Down()) { act = Previous; name = "previous line"; }
            else if (HotKey.Of(s.directorRepeat).Down()) { act = Repeat; name = "repeat"; }
            else if (HotKey.Of(s.directorAuto).Down()) { act = ToggleAuto; name = "autoplay"; }
            else if (HotKey.Of(s.directorPause).Down()) { act = TogglePause; name = "scene pause"; }
            else if (HotKey.Of(s.directorStop).Down()) { act = StopTake; name = "scene stop"; }
            else
                foreach (SceneLine l in script.lines)
                    if (HotKey.Of(l.key).Down()) { act = () => PlayFrom(l); name = "line"; break; }
            if (act != null && !InputLocks.Block(name)) act();
        }

        /// <summary>The voices of what the player asked for are there, or they will never come.</summary>
        bool Ready()
        {
            if (script.version != seenVersion && changedAt + EditQuiet > Time.unscaledTime) return false;   // typed a moment ago
            int at = script.lines.IndexOf(wanted), end = wantedOnly ? at + 1 : BlockAfter(wanted);
            if (at < 0) return false;
            for (int i = at; i < end; i++)
            {
                Cue c;
                if (!cues.TryGetValue(script.lines[i], out c) || c.asked) return false;
            }
            return true;
        }

        /// <summary>The flight scene is new. Time that went back means the player does the shot again.</summary>
        void CameBack(LonapseAddon host)
        {
            double ut = Planetarium.GetUniversalTime();
            bool again = ut < lastUt - RewindSeconds;
            lastHost = host;
            settings = host.settings;
            subtitles.settings = settings;
            uiHidden = Paused = gamePaused = false;
            if (again) Rewind();
            int lost = 0;
            foreach (Cue c in cues.Values) if (!c.shared && c.samples != null && c.clip == null) lost++;
            Log.Info("Director Mode: back in flight, game time " + lastUt.ToString("0.0") + " to " + ut.ToString("0.0") + " s, "
                     + (again ? "back to the start of the take" : "same place") + ", next is line " + (nextAt + 1) + ", " + lost + " clip(s) lost");
            lastUt = ut;
        }

        /// <summary>Anything can still be heard, also a line that fades out.</summary>
        bool Sounding()
        {
            foreach (VoiceChannel c in all) if (c.Busy) return true;
            return false;
        }

        float PitchOf(SceneLine l)
        {
            KerbalVoice k = VoiceOf(l);
            return k != null ? ChatterDirector.CrewPlaybackPitch(settings.tuning, k, k.Pitch, l.shake, 0f, false) : 1f;
        }

        float LengthOf(Cue c)
        {
            float s = c.clip != null ? c.clip.length : c.samples != null ? c.samples.Length / (float)RuntimeSpeech.OutRate : 0f;
            return s / Math.Max(0.05f, PitchOf(c.line));
        }

        void Play(Cue c, float late)
        {
            SceneLine l = c.line;
            if (c.clip == null && c.samples != null)
            {
                Log.Info("Director Mode: a clip was gone, made again from its samples");
                c.clip = AudioClip.Create("scene", c.samples.Length, 1, RuntimeSpeech.OutRate, false);
                c.clip.SetData(c.samples, 0);
            }
            if (c.clip == null) return;
            if (l.start == CueStart.With && l.cut && started > 1)
                foreach (VoiceChannel o in all) o.FadeOutOnce(CutFade);
            VoiceChannel ch = l.IsProbe ? beep : l.IsKerbal ? Free() : control;
            if (ch == null) { Log.Warn("Director Mode: more than " + crew.Length + " kerbals at once, a line is skipped"); return; }
            Tuning tu = settings.tuning;
            KerbalVoice k = VoiceOf(l);
            string shown = l.text.Trim();
            if (l.IsProbe && shown.Length == 0) shown = ProbeRules.BeepSubtitle(l.mood);
            // band none: a line without an emotion has the face that the flight gives
            var entry = new PhraseEntry { ClipKey = "scene", Event = "scene", Severity = "chatter", Band = "none", Role = k != null ? "crew" : l.IsProbe ? "probe" : "mc",
                                          Emotion = l.emotion.Length == 0 ? "none" : l.emotion, English = shown, Spanish = shown };
            if (k != null)
            {
                k.sk = l.shake;
                ch.SetPreset(l.intercom, tu, false, k.isFemale);
                ch.Play(c.clip, DcMath.CrewVolume(l.shake), PitchOf(l), false, 0f);
                ch.speaker = k;
                ch.tremRate = k.tremRate;
                if (l.intercom) ch.SetIntercomFilters(k.timbre, 0f, tu);
                else
                {
                    ch.SetCrewFilters(l.shake, k.timbre, 0f, tu);
                    ch.SetRadioVoice(OnEva(k.name) ? RadioVoice.Helmet : RadioVoice.Headset);
                }
            }
            else if (l.IsProbe)
            {
                ch.Play(c.clip, 0.7f, 1f, false, 0f);
                ch.probeBeep = true;
                ch.baseDistortion = 0f;
            }
            else
            {
                ch.Play(c.clip, DcMath.McVolume, 1f, false, 0f);
                ch.SetRadioVoice(RadioVoice.Control);
                ch.baseDistortion = tu.controlDistortion;
            }
            if (!l.IsProbe) { ch.boost = MixMath.DbToLin(settings.voiceBoostDb); ch.compressor = settings.voiceCompressor; }
            ch.SetLine(entry, entry);
            cueOn[ch] = c;
            string who = k != null ? k.displayName : l.IsProbe ? LonapseAddon.Instance.ProbeDisplayName : "MC";
            subtitles.Show(who, shown, ch.duration);
            if (!previewing)
            {
                double at = Time.realtimeSinceStartup - takeAt;
                var heard = new HeardLine { who = SubtitleLayout.SpeakerLabel(who), text = shown, start = at, end = at };
                take.Add(heard);
                hearing.Add(new Heard { line = heard, on = ch, cue = c });
            }
            int talking = 0;
            foreach (VoiceChannel o in all) if (o.Busy && !o.FadingOut) talking++;
            Log.Info("Director Mode: " + who + " at " + clock.ToString("0.00") + " s, " + (late * 1000f).ToString("0") + " ms late, "
                     + ch.duration.ToString("0.0") + " s long, " + talking + " at once");
        }

        VoiceChannel Free()
        {
            foreach (VoiceChannel c in crew) if (!c.Busy) return c;
            return null;
        }

        static bool OnEva(string name)
        {
            foreach (Vessel v in FlightGlobals.VesselsLoaded)
                if (v != null && v.isEVA) foreach (ProtoCrewMember p in v.RealCrew()) if (p != null && p.name == name) return true;
            return false;
        }

        void UpdateChannels(LonapseAddon host, float dt)
        {
            Settings s = settings;
            float level = s.enabled && !s.muted ? s.masterVolume * host.gameGain : 0f;
            foreach (VoiceChannel c in all)
            {
                c.SetDsp(s.useDsp);
                float volume = c.kind == ChannelKind.Crew ? c.intercom ? s.intercomVolume : s.crewVolume
                             : c.kind == ChannelKind.Control ? s.controlVolume : Math.Min(s.beepVolume, 1f);
                if (c.kind == ChannelKind.Beep) c.userGain = Math.Max(1f, s.beepVolume);
                c.Update(Mathf.Min(dt, 0.1f), volume, level);
            }
        }

        private void OnGUI()
        {
            if (script == null || settings == null || !settings.subtitles || uiHidden && !settings.directorSubtitles) return;
            if (LonapseAddon.Instance == null) return;
            try { subtitles.Draw(); }
            catch (Exception e) { Log.WarnOnce("stage-subtitles", "Director Mode subtitles: " + e.Message); }
        }

        // ---------------- for the window ----------------

        public bool Speaks(SceneLine l)
        {
            foreach (VoiceChannel c in all) { Cue on; if (c.Busy && !c.FadingOut && cueOn.TryGetValue(c, out on) && on.line == l) return true; }
            return false;
        }

        /// <summary>What there is to say about a line now: that it plays, that its voice is being made, or what is wrong.</summary>
        public string StateOf(SceneLine l)
        {
            Cue c;
            if (script == null || !cues.TryGetValue(l, out c)) return "";
            if (Speaks(l)) return Paused ? "paused" : "playing";
            if (c.asked) return "making the voice";
            if (c.error != null) return c.error;
            return LengthOf(c).ToString("0.0") + " s" + (l == next ? ", next" : "");
        }

        public string Status
        {
            get
            {
                if (script == null) return "The scene is off.";
                if (script.lines.Count == 0) return "The scene is on, but it has no lines yet.";
                string after = next != null ? "Next is line " + (nextAt + 1) + " of " + script.lines.Count + "." : "That was the last line. Stop goes back to the start.";
                if (Paused) return "Paused.";
                if (wanted != null)
                    return "Line " + (script.lines.IndexOf(wanted) + 1) + " waits for its voice.";
                if (auto) return "Autoplay. " + after;
                if (playing) return "Playing. " + after;
                return next != null ? "Waiting for you. " + after : after;
            }
        }
    }
}
