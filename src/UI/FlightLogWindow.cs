// A readout of the flight log, for testing. It works in a flight, at the Space Center and in the Tracking Station, so you
// can see what a revert, a quickload or a recovery does to it. The switch is in the Debug tab.
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Lonapse
{
    [KSPAddon(KSPAddon.Startup.AllGameScenes, false)]
    public sealed class FlightLogWindow : MonoBehaviour
    {
        const int Id = 0x4C4F4731;
        const int LastMoments = 8;
        Rect rect = new Rect(60f, 120f, 520f, 420f);
        Vector2 scroll;
        Settings own;               // outside a flight, where there is no addon with settings
        readonly UiClickBlocker blocker = new UiClickBlocker("Lonapse_flightlog_blocker");
        string text = "";
        float refreshAt;
        bool hidden;
        string replayNote = "";

        static bool SceneFits
        {
            get { return HighLogic.LoadedSceneIsFlight || HighLogic.LoadedScene == GameScenes.SPACECENTER || HighLogic.LoadedScene == GameScenes.TRACKSTATION; }
        }

        Settings Cfg
        {
            get
            {
                if (HighLogic.LoadedSceneIsFlight) return LonapseAddon.Instance != null ? LonapseAddon.Instance.settings : null;
                if (SpaceCenterTalk.Instance != null && SpaceCenterTalk.Instance.settings != null) return SpaceCenterTalk.Instance.settings;
                return own ?? (own = Settings.Load());
            }
        }

        void Start()
        {
            GameEvents.onHideUI.Add(Hide);
            GameEvents.onShowUI.Add(Show);
        }

        void OnDestroy()
        {
            GameEvents.onHideUI.Remove(Hide);
            GameEvents.onShowUI.Remove(Show);
            blocker.Destroy();
        }

        void Hide() { hidden = true; }
        void Show() { hidden = false; }

        void OnGUI()
        {
            Settings s = SceneFits ? Cfg : null;
            if (s == null || !s.flightLogWindow || hidden) { blocker.Hide(); return; }
            if (Event.current.type == EventType.Layout && Time.unscaledTime >= refreshAt)
            {
                refreshAt = Time.unscaledTime + 0.5f;
                try { text = Build(); }
                catch (Exception e) { text = "error: " + e.Message; Log.Exception("FlightLogWindow.Build", e); }
            }
            Look.Begin();
            try { rect = GUILayout.Window(Id, rect, Draw, "Lonapse flight log"); }
            finally { Look.End(); }
            rect.x = Mathf.Clamp(rect.x, 0f, Mathf.Max(0f, Screen.width - rect.width));
            rect.y = Mathf.Clamp(rect.y, 0f, Mathf.Max(0f, Screen.height - rect.height));
            blocker.Cover(rect);
        }

        void Draw(int id)
        {
            scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(340f));
            GUILayout.Label(text);
            GUILayout.EndScrollView();
            if (SpaceCenterTalk.Instance != null)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Play last debrief", GUILayout.ExpandWidth(false)))
                {
                    try { replayNote = SpaceCenterTalk.Instance.Replay(); }
                    catch (Exception e) { replayNote = "failed: " + e.Message; Log.Exception("FlightLogWindow.Replay", e); }
                }
                GUILayout.Label(replayNote);
                GUILayout.EndHorizontal();
            }
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Write to KSP.log")) Log.Always("Flight log readout\n" + text);
            if (GUILayout.Button("Clear finished") && FlightLogModule.Current != null) { FlightLogBook b = FlightLogModule.Current.book; while (b.done.Count > 0) b.Retire(); refreshAt = 0f; }
            if (GUILayout.Button("Close"))
            {
                Settings s = Cfg;
                if (s != null) { s.flightLogWindow = false; s.Save(); }
            }
            GUILayout.EndHorizontal();
            GUI.DragWindow();
        }

        static string Build()
        {
            FlightLogModule m = FlightLogModule.Current;
            if (m == null) return "No flight log in this scene.";
            double now = FlightLogModule.Now();
            var sb = new StringBuilder();
            sb.Append("Game time ").Append(Trip.Span(now)).Append(", ").Append(m.loadNote).Append("\n\n");
            List(sb, "GOING ON", m.book.open, now);
            List(sb, "FINISHED", m.book.done, now);
            Scores(sb, m.book);
            return sb.ToString();
        }

        /// <summary>What the debrief finds worth talking about in the last flight, the highest score first.</summary>
        static void Scores(StringBuilder sb, FlightLogBook book)
        {
            Trip last = book.done.FindLast(t => t.how == TripEnd.Recovered);
            if (last == null) return;
            var job = new DebriefJob { Probe = last.probe };
            job.Trips.AddRange(book.done.FindAll(t => t.probe == last.probe && (ReferenceEquals(t, last) || FlightHistory.SameFlight(t, last))));
            sb.Append("SCORES OF ").Append(last.ship).Append(", compared with ").Append(book.past.Size).Append(" older things")
              .Append(book.past.Sure ? "" : ", nothing counts as a first").Append('\n');
            foreach (string s in Debrief.Explain(job, SpaceCenterTalk.World(), book.Before(job.Trips), new System.Random(1))) sb.Append("    ").Append(s).Append('\n');
        }

        static void List(StringBuilder sb, string title, List<Trip> trips, double now)
        {
            sb.Append(title).Append(" (").Append(trips.Count).Append(")\n");
            foreach (Trip t in trips)
            {
                sb.Append(t.Describe(now)).Append('\n');
                int from = Math.Max(0, t.moments.Count - LastMoments);
                if (from > 0) sb.Append("    ").Append(from).Append(" earlier\n");
                for (int i = from; i < t.moments.Count; i++)
                    sb.Append("    +").Append(Trip.Span(t.moments[i].ut - t.start)).Append(' ').Append(t.moments[i].kind)
                      .Append(' ').Append(t.moments[i].detail).Append('\n');
            }
            sb.Append('\n');
        }
    }
}
