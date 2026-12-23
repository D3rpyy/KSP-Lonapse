// Experimental (runtime voice): speaks lines at runtime with the standalone Piper binary. One Piper process per voice,
// started once and kept running (the model loads once), fed one JSON line per sentence on stdin. Piper writes a WAV
// and prints its path on stdout. A reader thread turns that WAV into samples (RuntimeSpeech: Kerbal shift, level
// shaping), and Tick() on the main thread makes the AudioClip, because Unity only allows that there.
// Files: GameData/Lonapse/PluginData/Runtime/<windows|linux|macos>/piper(.exe) with its libraries, the shared
// PluginData/Runtime/espeak-ng-data (only Spanish and English),
// and PluginData/Runtime/voices/<voice>.onnx(.json). KSP under Proton/Wine is the Windows player, so it uses windows/.
// The English voices are a separate mod, Lonapse - English Voices, in GameData/LonapseEnglishVoices/PluginData/voices.
// A folder of its own, so a manual update that replaces GameData/Lonapse keeps them.
// It must be under PluginData: KSP loads every .dll elsewhere in GameData as a plugin, and the native Piper DLLs
// make that loader throw, which stops the game loading.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;

namespace Lonapse
{
    public sealed class RuntimeVoice : IDisposable
    {
        public sealed class Result
        {
            public AudioClip clip;
            public string error;
            public float queueToReadyMs, piperMs;
            public string spoken;
        }

        sealed class Job
        {
            public string id, spoken, wavPath, cacheKey;
            public double pitchSt, highCutHz;
            public Action<Result> done;
            public Stopwatch sw;
            public float piperMs;
            public float[] samples;
            public string error;
            public int generation;
            public string warmKind;   // a warm-up line: the kind it loads
            public bool english;      // the language the line was made for
        }

        sealed class Worker
        {
            public RuntimeDelivery delivery;
            public Process proc;
            public Stream stdin;
            public Thread reader, errReader;
            public readonly Queue<Job> pending = new Queue<Job>();
            public volatile bool dead;
            public string lastErr;
            public long lastUsed;
        }

        /// <summary>Piper processes besides calm Mission Control running at once (one per kind and delivery band, see
        /// RuntimeDelivery.KindFor). Each holds its own copy of the model in memory, so the least recently used one
        /// stops when another is needed. Measured in game: about 108 MB per process. Room for every kind besides calm
        /// Mission Control (9, RuntimeVoiceHost.SessionKinds loads them all at the save start), so a voice is never
        /// stopped and loaded again in a flight.</summary>
        public static readonly int MaxCrewWorkers = RuntimeDelivery.Kinds.Length - 1;
        long useCounter;

        readonly Dictionary<string, Worker> workers = new Dictionary<string, Worker>();
        readonly Queue<Job> finished = new Queue<Job>();
        readonly object gate = new object();
        // requests go to one dispatcher thread: starting Piper takes about half a second, the game must not wait
        readonly Queue<KeyValuePair<string, Job>> requests = new Queue<KeyValuePair<string, Job>>();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        Thread dispatcher;
        int counter;
        volatile bool disposed;

        // paths and platform are read once on the main thread (Unity calls), the dispatcher thread uses the copies
        static string root, tempDir, platform, englishPackDir;

        /// <summary>Main thread: reads the KSP root and the player platform. The constructor calls it.</summary>
        public static void Init()
        {
            if (root != null) return;
            tempDir = Path.Combine(KSPUtil.ApplicationRootPath, "GameData/Lonapse/PluginData/RuntimeTemp");
            switch (Application.platform)
            {
                case RuntimePlatform.LinuxPlayer: platform = "linux"; break;
                case RuntimePlatform.OSXPlayer: platform = "macos"; break;
                default: platform = "windows"; break;
            }
            root = Path.Combine(KSPUtil.ApplicationRootPath, "GameData/Lonapse/PluginData/Runtime");
            englishPackDir = Path.Combine(KSPUtil.ApplicationRootPath, "GameData/LonapseEnglishVoices/PluginData/voices");
        }

        public RuntimeVoice() { Init(); }

        static RuntimeVoice shared;
        /// <summary>The one Piper set of the game session. It lives across scenes (RuntimeVoiceHost loads it when a
        /// save opens), so a flight finds its voices loaded. Main thread only.</summary>
        public static RuntimeVoice Shared { get { if (shared == null || shared.disposed) shared = new RuntimeVoice(); return shared; } }
        /// <summary>Stops the shared processes (the game quits).</summary>
        public static void DisposeShared() { if (shared != null) shared.Dispose(); shared = null; }

        int generation;
        readonly HashSet<string> warmPending = new HashSet<string>();

        /// <summary>English mode: the kerbals speak the English text with the English voices instead of loñapsE.</summary>
        public static bool English { get { return RuntimeSpeech.English; } }

        /// <summary>Main thread: switches the voice language. The running Piper processes hold the voices of the old
        /// language, so they stop, lines still on the way fail and fall back like any failed line, and every voice
        /// loads again in the new language. A switch to the same language does nothing.</summary>
        public static void SetLanguage(bool toEnglish)
        {
            if (RuntimeSpeech.English == toEnglish) return;
            RuntimeSpeech.English = toEnglish;
            lock (missingCache) missingCache.Clear();
            Log.Info("Runtime voice: language " + (toEnglish ? "English" : "loñapsE"));
            if (shared == null || shared.disposed) return;
            shared.Restart();
            if (Missing("mc") == null)
                foreach (string kind in RuntimeDelivery.Kinds) shared.Warm(kind);
            else Log.Warn("Runtime voice: " + Missing("mc"));
        }

        void Restart()
        {
            List<Worker> old;
            lock (workers)
            {
                old = new List<Worker>(workers.Values);
                workers.Clear();
            }
            // Stop waits up to half a second per process for it to exit: ten of them on the main thread froze the
            // game for seconds after a language switch
            foreach (Worker w in old) w.dead = true;
            new Thread(() => { foreach (Worker w in old) Stop(w); }) { IsBackground = true, Name = "Lonapse Piper stop" }.Start();
            warmPending.Clear();
            warmQueue.Clear();
            lock (gate) { speechCache.Clear(); speechCacheOrder.Clear(); speechCacheSize = 0; }
        }

        /// <summary>A scene that asked for lines ends: their done callbacks are dropped, the lines still in Piper
        /// finish without a clip. Main thread.</summary>
        public void DropCallbacks() { generation++; }

        /// <summary>The Piper process of a kind runs (or its warm-up line is on the way).</summary>
        public bool Loaded(string kind)
        {
            if (warmPending.Contains(kind)) return true;
            lock (workers)
            {
                Worker w;
                return workers.TryGetValue(kind, out w) && !w.dead && w.proc != null && !w.proc.HasExited;
            }
        }

        public static string Root { get { Init(); return root; } }
        public static string TempDir { get { Init(); return tempDir; } }

        /// <summary>Folder of the Piper binary for this player: windows (also under Proton/Wine), linux, macos.
        /// KSP on a Mac is an x64 build, so macos holds the x64 binary (Rosetta on Apple silicon).</summary>
        public static string Platform { get { Init(); return platform; } }

        public static string Binary
        {
            get { return Path.Combine(Path.Combine(Root, Platform), Platform == "windows" ? "piper.exe" : "piper"); }
        }

        /// <summary>A voice in PluginData/Runtime/voices, else in Lonapse - English Voices. A missing English voice
        /// gives the path in the pack, so the log says where it belongs.</summary>
        public static string VoicePath(string voice)
        {
            string own = Path.Combine(Path.Combine(Root, "voices"), voice + ".onnx");
            if (File.Exists(own)) return own;
            string pack = Path.Combine(englishPackDir, voice + ".onnx");
            return File.Exists(pack) || IsEnglishVoice(voice) ? pack : own;
        }

        static bool IsEnglishVoice(string voice)
        {
            foreach (RuntimeDelivery d in RuntimeDelivery.AllEnglish) if (d.Voice == voice) return true;
            return false;
        }

        static int englishPack = -1;   // -1 not looked yet. Installing a mod needs a restart, so once is enough
        /// <summary>Every voice of English mode is there with its config (Lonapse - English Voices installed).</summary>
        public static bool EnglishPackInstalled
        {
            get
            {
                if (englishPack < 0)
                {
                    Init();
                    bool all = true;
                    foreach (RuntimeDelivery d in RuntimeDelivery.AllEnglish)
                        if (!File.Exists(VoicePath(d.Voice)) || !File.Exists(VoicePath(d.Voice) + ".json")) all = false;
                    englishPack = all ? 1 : 0;
                    Log.Info("Runtime voice: Lonapse - English Voices " + (all ? "installed" : "not installed") + " (" + englishPackDir + ")");
                }
                return englishPack == 1;
            }
        }

        /// <summary>English mode as it plays: the setting, and only with the English voices installed. Without them the
        /// setting is kept and the kerbals speak loñapsE until the pack is back.</summary>
        public static bool EnglishActive(bool setting) { return setting && EnglishPackInstalled; }

        /// <summary>Why runtime voice cannot work here, null when the files are there.</summary>
        static readonly Dictionary<string, KeyValuePair<float, string>> missingCache = new Dictionary<string, KeyValuePair<float, string>>();

        public static string Missing(string kind)
        {
            float now = Environment.TickCount / 1000f; // not a Unity call: the dispatcher thread asks too
            KeyValuePair<float, string> c;
            lock (missingCache)
                if (missingCache.TryGetValue(kind, out c) && now - c.Key < 5f) return c.Value;
            string why = MissingNow(kind);
            lock (missingCache) missingCache[kind] = new KeyValuePair<float, string>(now, why);
            return why;
        }

        static string MissingNow(string kind)
        {
            if (!File.Exists(Binary)) return "no Piper binary at " + Binary;
            RuntimeDelivery d = RuntimeDelivery.For(kind);
            if (d == null) return "unknown speaker kind " + kind;
            if (!File.Exists(VoicePath(d.Voice))) return "no voice " + VoicePath(d.Voice);
            if (!File.Exists(VoicePath(d.Voice) + ".json")) return "no voice config " + VoicePath(d.Voice) + ".json";
            return null;
        }

        // kinds waiting for their warm-up, calm voices first
        readonly List<string> warmQueue = new List<string>();

        /// <summary>Starts the Piper process of a kind (m, f, mc) in the background and speaks one short line it throws
        /// away, so the model is loaded before the first real line. One voice at a time: the next one loads when the
        /// warm-up line of the one before is done. All of them at once took every core for seconds and the game audio
        /// crackled. A line for a voice that is still waiting starts that voice itself.</summary>
        public void Warm(string kind)
        {
            if (Missing(kind) != null || Loaded(kind) || warmQueue.Contains(kind)) return;
            int at = warmQueue.Count;
            // a calm voice ("mc", "m", "f") goes before the band voices, so the common lines are ready first
            if (kind.IndexOf('.') < 0)
                for (int i = 0; i < warmQueue.Count; i++) if (warmQueue[i].IndexOf('.') >= 0) { at = i; break; }
            warmQueue.Insert(at, kind);
            PumpWarm();
        }

        void PumpWarm()
        {
            while (warmPending.Count == 0 && warmQueue.Count > 0)
            {
                string kind = warmQueue[0];
                warmQueue.RemoveAt(0);
                if (Missing(kind) != null || Loaded(kind)) continue;
                warmPending.Add(kind);
                Request(kind, "Hola.", "Hello.", null, kind);
            }
        }

        /// <summary>
        /// Speaks a Spanish template (names marked with RuntimeSpeech.MarkName) in the voice of a kind, or in English
        /// mode the English text of the line (its subtitle). done runs on the main thread (from Tick) with the clip,
        /// or with an error. done null: a warm-up line, no clip is made.
        /// Never blocks: the Piper process starts and gets the line on the dispatcher thread.
        /// </summary>
        public void Request(string kind, string spanishTemplate, string englishText, Action<Result> done)
        {
            Request(kind, spanishTemplate, englishText, done, null);
        }

        // Cache processed PCM, not AudioClips: each request owns its playback clip, so one scene cannot
        // destroy a clip still used by another. Bound to 16 MiB of samples and 128 sentences.
        const int SpeechCacheSamples = 4 * 1024 * 1024;
        readonly Dictionary<string, float[]> speechCache = new Dictionary<string, float[]>();
        readonly Queue<string> speechCacheOrder = new Queue<string>();
        int speechCacheSize;

        void Request(string kind, string spanishTemplate, string englishText, Action<Result> done, string warmKind)
        {
            bool en = RuntimeSpeech.English;
            var job = new Job { id = "rt" + Interlocked.Increment(ref counter),
                                spoken = en ? RuntimeSpeech.SpokenEnglish(englishText) : RuntimeSpeech.Spoken(spanishTemplate),
                                done = done, sw = Stopwatch.StartNew(), generation = generation, warmKind = warmKind, english = en };
            if (disposed) return;
            if (job.spoken.Length == 0)
            {
                // a line without English text has nothing to say in English mode
                job.error = "no " + (en ? "English" : "Spanish") + " text for this line";
                lock (gate) finished.Enqueue(job);
                return;
            }
            job.cacheKey = kind + "\n" + job.spoken;
            if (done != null)
                lock (gate)
                {
                    float[] cached;
                    if (speechCache.TryGetValue(job.cacheKey, out cached))
                    { job.samples = cached; finished.Enqueue(job); return; }
                }
            lock (requests)
            {
                requests.Enqueue(new KeyValuePair<string, Job>(kind, job));
                if (dispatcher == null)
                {
                    dispatcher = new Thread(Dispatch) { IsBackground = true, Name = "Lonapse Piper dispatch" };
                    dispatcher.Start();
                }
            }
            wake.Set();
        }

        void Dispatch()
        {
            while (!disposed)
            {
                KeyValuePair<string, Job> r;
                bool have;
                lock (requests) { have = requests.Count > 0; r = have ? requests.Dequeue() : default(KeyValuePair<string, Job>); }
                if (!have) { wake.WaitOne(1000); continue; }
                Send(r.Key, r.Value);
            }
        }

        void Send(string kind, Job job)
        {
            string why = job.english != RuntimeSpeech.English ? "the voice language changed" : Missing(kind);
            Worker w = null;
            if (why == null) why = GetWorker(kind, out w);
            if (why != null)
            {
                job.error = why;
                lock (gate) finished.Enqueue(job);
                return;
            }
            job.pitchSt = w.delivery.PitchSt;
            job.highCutHz = w.delivery.HighCutHz;
            job.wavPath = Path.Combine(TempDir, job.id + "_" + kind + ".wav").Replace('\\', '/');
            string json = "{\"text\": " + RuntimeSpeech.Json(job.spoken)
                          + (w.delivery.SpeakerId >= 0 ? ", \"speaker_id\": " + w.delivery.SpeakerId : "")
                          + ", \"output_file\": " + RuntimeSpeech.Json(job.wavPath) + "}\n";
            byte[] bytes = new UTF8Encoding(false).GetBytes(json);
            try
            {
                lock (w.pending) w.pending.Enqueue(job);
                w.stdin.Write(bytes, 0, bytes.Length);
                w.stdin.Flush();
            }
            catch (Exception e)
            {
                w.dead = true;
                lock (w.pending) if (w.pending.Count > 0 && w.pending.Peek() == job) w.pending.Dequeue();
                job.error = "write to Piper failed: " + e.Message;
                lock (gate) finished.Enqueue(job);
            }
        }

        string GetWorker(string kind, out Worker w)
        {
            lock (workers) return GetWorkerLocked(kind, out w);
        }

        string GetWorkerLocked(string kind, out Worker w)
        {
            if (workers.TryGetValue(kind, out w) && !w.dead && w.proc != null && !w.proc.HasExited) { w.lastUsed = ++useCounter; return null; }
            if (w != null) { Stop(w); workers.Remove(kind); }
            if (kind != "mc")
            {
                // one crew process too many: stop the one used longest ago (its waiting lines fail and fall back)
                var crew = new List<string>();
                foreach (var kv in workers) if (kv.Key != "mc") crew.Add(kv.Key);
                while (crew.Count >= MaxCrewWorkers)
                {
                    string old = crew[0];
                    foreach (string k in crew) if (workers[k].lastUsed < workers[old].lastUsed) old = k;
                    lock (workers[old].pending) if (workers[old].pending.Count > 0) break; // busy: run one more for now
                    Log.Info("Runtime voice: stopping Piper " + old + " (more than " + MaxCrewWorkers + " crew voices)");
                    Stop(workers[old]);
                    workers.Remove(old);
                    crew.Remove(old);
                }
            }
            RuntimeDelivery d = RuntimeDelivery.For(kind);
            w = new Worker { delivery = d, lastUsed = ++useCounter };
            try
            {
                Directory.CreateDirectory(TempDir);
                string bin = Binary, dir = Path.GetDirectoryName(bin);
                if (Platform != "windows") MakeExecutable(bin);
                var psi = new ProcessStartInfo(bin)
                {
                    Arguments = "--model \"" + VoicePath(d.Voice) + "\" --json-input --quiet"
                        + " --length_scale " + d.LengthScale.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture)
                        + " --noise_scale " + d.NoiseScale.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)
                        + " --noise_w " + d.NoiseW.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)
                        + " --sentence_silence 0.12"
                        + " --espeak_data \"" + Path.Combine(Root, "espeak-ng-data") + "\"",
                    WorkingDirectory = dir,
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                };
                if (Platform == "linux") psi.EnvironmentVariables["LD_LIBRARY_PATH"] = dir;
                if (Platform == "macos") psi.EnvironmentVariables["DYLD_LIBRARY_PATH"] = dir;
                var sw = Stopwatch.StartNew();
                w.proc = Process.Start(psi);
                // below the game: loading a model and the first line take all cores for a moment, KSP keeps its frames
                try { w.proc.PriorityClass = ProcessPriorityClass.BelowNormal; }
                catch (Exception e) { Log.Info("Runtime voice: Piper priority not lowered (" + e.Message + ")"); }
                SetAffinity(w.proc, kind);
                w.stdin = w.proc.StandardInput.BaseStream;
                Worker ww = w;
                w.reader = new Thread(() => ReadLoop(ww)) { IsBackground = true, Name = "Lonapse Piper " + kind };
                w.reader.Start();
                w.errReader = new Thread(() => ErrLoop(ww)) { IsBackground = true, Name = "Lonapse Piper err " + kind };
                w.errReader.Start();
                workers[kind] = w;
                Log.Info("Runtime voice: started Piper for " + kind + " (" + d.Voice + (d.SpeakerId >= 0 ? " speaker " + d.SpeakerId : "") + ", length scale "
                         + d.LengthScale.ToString("0.000") + ", noise " + d.NoiseScale.ToString("0.000") + ") in " + sw.ElapsedMilliseconds + " ms");
                return null;
            }
            catch (Exception e)
            {
                w.dead = true;
                return "Piper did not start: " + e.Message;
            }
        }

        static bool affinityLogged;

        /// <summary>The logical cores Piper may use: all but a quarter (at least 2), which stay free for the game.
        /// Below 4 cores there is no limit. Bit i is core i.</summary>
        public static long AffinityMask(int cores)
        {
            int n = Math.Min(cores, 64);
            if (n < 4) return 0;
            int keep = Math.Max(2, n / 4);
            long mask = 0;
            for (int i = keep; i < n; i++) mask |= 1L << i;
            return mask;
        }

        /// <summary>Piper (ONNX Runtime) takes a thread on nearly every core for each line, and the lower priority does
        /// not help under Proton: the game audio crackled while a line rendered. Each Piper process leaves the first
        /// quarter of the logical cores to the game. Measured under Proton on 8 cores with 16 threads: as fast as on
        /// all of them. Native Linux Piper sets its own thread affinity, so there it changes nothing.</summary>
        static void SetAffinity(Process p, string kind)
        {
            long mask = AffinityMask(Environment.ProcessorCount);
            if (mask == 0) return;
            try
            {
                p.ProcessorAffinity = new IntPtr(mask);
                if (!affinityLogged)
                {
                    affinityLogged = true;
                    int n = Math.Min(Environment.ProcessorCount, 64), keep = Math.Max(2, n / 4);
                    Log.Info("Runtime voice: Piper runs on cores " + keep + " to " + (n - 1) + ", the game keeps 0 to " + (keep - 1));
                }
            }
            catch (Exception e) { Log.Info("Runtime voice: Piper " + kind + " affinity not set (" + e.Message + ")"); }
        }

        static void MakeExecutable(string path)
        {
            try
            {
                var p = Process.Start(new ProcessStartInfo("chmod", "+x \"" + path + "\"") { UseShellExecute = false, CreateNoWindow = true });
                if (p != null) p.WaitForExit(2000);
            }
            catch (Exception) { }
        }

        void ReadLoop(Worker w)
        {
            try
            {
                StreamReader so = w.proc.StandardOutput;
                string line;
                while (!disposed && (line = so.ReadLine()) != null)
                {
                    line = line.Trim();
                    if (line.Length == 0) continue;
                    Job job;
                    lock (w.pending) job = w.pending.Count > 0 ? w.pending.Dequeue() : null;
                    if (job == null) continue;
                    job.piperMs = (float)job.sw.Elapsed.TotalMilliseconds;
                    try
                    {
                        byte[] wav = ReadWhenClosed(job.wavPath);
                        job.samples = RuntimeSpeech.FromPiperWav(wav, job.pitchSt, job.highCutHz);
                        if (job.samples == null) job.error = "Piper WAV had no speech";
                    }
                    catch (Exception e) { job.error = "reading the Piper WAV failed: " + e.Message; }
                    try { File.Delete(job.wavPath); } catch (Exception) { }
                    lock (gate) finished.Enqueue(job);
                }
            }
            catch (Exception e) { w.lastErr = e.Message; }
            w.dead = true;
            // whatever is still waiting will not come
            lock (w.pending)
                while (w.pending.Count > 0)
                {
                    Job j = w.pending.Dequeue();
                    j.error = "Piper stopped" + (w.lastErr != null ? ": " + w.lastErr : "");
                    lock (gate) finished.Enqueue(j);
                }
        }

        /// <summary>Under Wine Piper can print the path a moment before it closes the file (a sharing violation).
        /// Tries again for up to half a second.</summary>
        static byte[] ReadWhenClosed(string path)
        {
            for (int i = 0; ; i++)
            {
                try { return File.ReadAllBytes(path); }
                catch (IOException) { if (i >= 25) throw; Thread.Sleep(20); }
            }
        }

        void ErrLoop(Worker w)
        {
            try
            {
                string line;
                while (!disposed && (line = w.proc.StandardError.ReadLine()) != null)
                    if (line.Trim().Length > 0) w.lastErr = line.Trim();
            }
            catch (Exception) { }
        }

        /// <summary>Main thread, every frame: makes the clips of finished lines and calls their done.</summary>
        public void Tick()
        {
            PumpWarm();
            while (true)
            {
                Job j;
                lock (gate) { if (finished.Count == 0) return; j = finished.Dequeue(); }
                if (j.warmKind != null) { warmPending.Remove(j.warmKind); PumpWarm(); }
                if (j.generation != generation) j.done = null; // asked by a scene that has ended
                if (j.error == null && j.samples != null && j.warmKind == null && j.samples.Length <= SpeechCacheSamples)
                    lock (gate)
                    {
                        if (!speechCache.ContainsKey(j.cacheKey))
                        {
                            while (speechCacheOrder.Count > 0 && (speechCacheSize + j.samples.Length > SpeechCacheSamples || speechCacheOrder.Count >= 128))
                            { string old = speechCacheOrder.Dequeue(); speechCacheSize -= speechCache[old].Length; speechCache.Remove(old); }
                            speechCache[j.cacheKey] = j.samples; speechCacheOrder.Enqueue(j.cacheKey); speechCacheSize += j.samples.Length;
                        }
                    }
                var r = new Result { error = j.error, spoken = j.spoken, piperMs = j.piperMs };
                if (j.error == null && j.samples != null && j.done != null) // no clip for a warm-up line
                {
                    r.clip = AudioClip.Create(j.id, j.samples.Length, 1, RuntimeSpeech.OutRate, false);
                    r.clip.SetData(j.samples, 0);
                }
                r.queueToReadyMs = (float)j.sw.Elapsed.TotalMilliseconds;
                if (r.error != null) Log.Warn("Runtime voice: " + r.error);
                try { if (j.done != null) j.done(r); }
                catch (Exception e) { Log.Warn("Runtime voice: callback failed: " + e.Message); }
            }
        }

        static void Stop(Worker w)
        {
            w.dead = true;
            try { if (w.stdin != null) w.stdin.Close(); } catch (Exception) { }
            try { if (w.proc != null && !w.proc.HasExited && !w.proc.WaitForExit(500)) w.proc.Kill(); } catch (Exception) { }
        }

        public void Dispose()
        {
            disposed = true;
            wake.Set();
            lock (workers)
            {
                foreach (Worker w in workers.Values) Stop(w);
                workers.Clear();
            }
        }
    }
}
