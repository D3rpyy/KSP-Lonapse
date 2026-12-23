using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace Lonapse
{
    /// <summary>Reads the log switch while KSP is still loading, so it also counts for the lines before the first real
    /// load of the settings.</summary>
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public sealed class LogStart : MonoBehaviour
    {
        void Awake()
        {
            Log.SetMainThread();
            try
            {
                Log.quiet = Settings.ReadFlag("quietLog");
                if (Log.quiet) Log.Always("Lonapse " + LonapseAddon.Version + ". Its log lines are switched off in the Debug tab, only warnings and errors show");
            }
            catch (Exception e) { Log.Exception("LogStart", e); }
        }
    }

    public static class Log
    {
        public const string Prefix = "[Lonapse] ";
        public static bool verbose;
        /// <summary>The player switched the log lines off (Settings.quietLog). Warnings and errors still come through, or
        /// a real problem would be invisible.</summary>
        public static volatile bool quiet;

        private static readonly Dictionary<string, float> lastBySite = new Dictionary<string, float>();
        private static readonly Dictionary<string, int> suppressedBySite = new Dictionary<string, int>();
        private static readonly HashSet<string> onceKeys = new HashSet<string>();

        // A log line from another thread (the Piper threads) waits here for the main thread. Debug.Log itself may be
        // called from any thread, but KSP hands every line to its debug console, which builds UI objects. Doing
        // that off the main thread crashed the game (access violation in Mesh.Internal_Create).
        private static int mainThread;
        private static readonly Queue<Action> fromOtherThreads = new Queue<Action>();
        private const int MaxWaiting = 500;

        /// <summary>Marks the calling thread as the main thread. Called from the addon's Awake.</summary>
        public static void SetMainThread() { mainThread = Thread.CurrentThread.ManagedThreadId; }

        /// <summary>True when this call must wait for the main thread. Before SetMainThread every thread counts as main.</summary>
        private static bool Defer(Action a)
        {
            if (mainThread == 0 || Thread.CurrentThread.ManagedThreadId == mainThread) return false;
            lock (fromOtherThreads) if (fromOtherThreads.Count < MaxWaiting) fromOtherThreads.Enqueue(a);
            return true;
        }

        /// <summary>Writes the lines other threads logged. Main thread only, once per frame.</summary>
        public static void Flush()
        {
            while (true)
            {
                Action a;
                lock (fromOtherThreads) { if (fromOtherThreads.Count == 0) return; a = fromOtherThreads.Dequeue(); }
                try { a(); } catch { }
            }
        }

        public static void Info(string msg) { if (!quiet) Always(msg); }
        /// <summary>A line somebody asked for with a button. It is written with the log lines off too.</summary>
        public static void Always(string msg) { if (!Defer(() => Always(msg))) UnityEngine.Debug.Log(Prefix + msg); }
        public static void Warn(string msg) { if (!Defer(() => Warn(msg))) UnityEngine.Debug.LogWarning(Prefix + msg); }
        public static void Error(string msg) { if (!Defer(() => Error(msg))) UnityEngine.Debug.LogError(Prefix + msg); }

        public static void Debug(string msg)
        {
            if (verbose && !quiet && !Defer(() => Debug(msg))) UnityEngine.Debug.Log(Prefix + "[debug] " + msg);
        }

        /// <summary>Logs an info line only the first time the key is seen in this game session.</summary>
        public static void InfoOnce(string key, string msg)
        {
            if (!quiet && !Defer(() => InfoOnce(key, msg)) && onceKeys.Add(key)) Info(msg);
        }

        public static void WarnOnce(string key, string msg)
        {
            if (!Defer(() => WarnOnce(key, msg)) && onceKeys.Add(key)) Warn(msg);
        }

        /// <summary>Exception from a Unity callback. At most one log line per 10 s per site.</summary>
        public static void Exception(string site, Exception e)
        {
            if (Defer(() => Exception(site, e))) return;
            float now = Time.realtimeSinceStartup;
            float last;
            if (lastBySite.TryGetValue(site, out last) && now - last < 10f)
            {
                int n;
                suppressedBySite.TryGetValue(site, out n);
                suppressedBySite[site] = n + 1;
                return;
            }
            int suppressed;
            suppressedBySite.TryGetValue(site, out suppressed);
            suppressedBySite[site] = 0;
            lastBySite[site] = now;
            string extra = suppressed > 0 ? " (" + suppressed + " similar suppressed)" : "";
            // Formatting the exception can throw itself (broken runtime state). Never let that escape
            // into the KSP event that called us.
            string text;
            try { text = e == null ? "null" : e.ToString(); }
            catch { try { text = e.GetType().Name; } catch { text = "unprintable exception"; } }
            try { UnityEngine.Debug.LogError(Prefix + "Exception in " + site + extra + ": " + text); }
            catch { }
        }
    }
}
