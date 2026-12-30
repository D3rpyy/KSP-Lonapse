// Optional subtitles for Lonapse lines.
// IMGUI. A rounded translucent panel per line with a small speaker label above the text.
// Speaker colour from a stable hash of the name, MC amber. Placement and maths in SubtitleLayout (pure).
// Per frame this only draws: every GUIContent and measurement is cached per entry.
using System;
using UnityEngine;

namespace Lonapse
{
    public class Subtitles
    {
        private sealed class Entry
        {
            public string who, line;
            public GUIContent label;          // null when there is no speaker
            public GUIContent text = new GUIContent();
            public float[] color;             // speaker colour with subtitleColors on
            public float start, end;
            public float measuredW = -1f;
            public int measuredFont = -1;
            public float textH, labelH;
            public bool active;
            public bool count;                // a count: the next number takes its place
        }

        private const int Cap = SubtitleLayout.MaxEntries;
        private readonly Entry[] entries = new Entry[Cap];      // oldest .. newest
        private readonly Entry[] visible = new Entry[Cap];
        private readonly float[] heights = new float[Cap];
        private readonly SubRect[] rects = new SubRect[Cap];

        /// <summary>Settings to read the subtitle keys from. Set once by the host (SettingsWindow does it too).</summary>
        public Settings settings;

        private GUIStyle textStyle, labelStyle, panelStyle;
        // one panel texture for the whole game session: a Subtitles object is made per flight scene, and a texture
        // with HideAndDontSave is never collected, so a per-instance texture leaked once per scene
        private static Texture2D panelTex;
        private int styledFont = -1;
        private readonly GUIContent probe = new GUIContent();
        private float probeWidth;
        private readonly Func<string, float> measure;

        // short log of the last lines for the Comms page on RasterPropMonitor screens (RpmCommsPage).
        // Apart from the entries above: those switch off when they leave the screen, the log keeps them.
        public const int LogCap = 32;
        public const float NoteSeconds = 4f;   // how long a note counts as live (bright) on the page
        private sealed class LogEntry { public string who, line; public float end; public bool merge, note; }
        private readonly LogEntry[] log = new LogEntry[LogCap];   // oldest .. newest
        private int logCount;

        /// <summary>Goes up by one for every line that enters the log, so a reader knows when to rebuild.</summary>
        public int LogVersion { get; private set; }

        /// <summary>Lines added as a new row (a merge does not count), so a scrolled page can keep its place.</summary>
        public int LogAdded { get; private set; }

        public Subtitles()
        {
            for (int i = 0; i < Cap; i++) entries[i] = new Entry();
            for (int i = 0; i < LogCap; i++) log[i] = new LogEntry();
            measure = Measure;
        }

        /// <summary>Show a line. <paramref name="who"/> is the speaker's display name, or "MC" for Mission Control.</summary>
        public void Show(string who, string line, float seconds)
        {
            Show(who, line, seconds, settings != null ? settings.subtitleHold : SubtitleLayout.DefaultHold);
        }

        /// <summary>Show with its own hold time after the line (the countdown keeps the default, one number a second).</summary>
        public void Show(string who, string line, float seconds, float hold)
        {
            Show(who, line, seconds, hold, false);
        }

        /// <summary>
        /// <paramref name="merge"/>: this line takes the place of the newest log line when that one was a merge line of
        /// the same speaker too. The countdown uses it, so ten numbers do not push the whole log off the screen.
        /// </summary>
        public void Show(string who, string line, float seconds, float hold, bool merge)
        {
            if (string.IsNullOrEmpty(line)) return;
            line = Shown(line);
            // newest at the end: rotate the oldest entry object to the end and reuse it
            Entry e = entries[0];
            for (int i = 0; i < Cap - 1; i++) entries[i] = entries[i + 1];
            entries[Cap - 1] = e;
            e.who = who;
            e.line = line;
            string lbl = SubtitleLayout.SpeakerLabel(who);
            e.label = lbl != null ? new GUIContent(lbl) : null;
            e.color = SubtitleLayout.SpeakerColor(who, true);
            e.measuredW = -1f;
            e.measuredFont = -1;
            e.start = Time.unscaledTime;
            e.end = e.start + SubtitleLayout.Duration(seconds, hold);
            e.active = true;
            e.count = false;
            AddToLog(who, line, e.end, merge, false);
        }

        /// <summary>Show a line that takes the place of the line this speaker still has on the screen. The cockpit warnings
        /// repeat and follow each other fast, they would push every other line off the screen.</summary>
        public void ShowInPlace(string who, string line, float seconds)
        {
            for (int i = 0; i < Cap; i++)
                if (entries[i].active && entries[i].who == who) entries[i].active = false;
            Show(who, line, seconds, settings != null ? settings.subtitleHold : SubtitleLayout.DefaultHold, true);
        }

        /// <summary>The next word of a count, in the same place as the one before. Every word stays until the next one, only the
        /// last one stays as long as the player set. In the comms log it is one line.</summary>
        public void ShowCount(string who, string line, float seconds, bool last)
        {
            line = Shown(line);
            float hold = last && settings != null ? settings.subtitleHold : SubtitleLayout.DefaultHold, now = Time.unscaledTime;
            for (int i = 0; i < Cap; i++)
            {
                Entry e = entries[i];
                if (!e.active || !e.count || e.who != who || e.end <= now) continue;
                e.line = line;
                e.measuredW = -1f;
                e.end = now + SubtitleLayout.Duration(seconds, hold);
                AddToLog(who, line, e.end, true, false);
                return;
            }
            // an older line of the same speaker, like the warning before it, makes room
            for (int i = 0; i < Cap; i++)
                if (entries[i].active && entries[i].who == who) entries[i].active = false;
            Show(who, line, seconds, hold, true);
            entries[Cap - 1].count = true;
        }

        /// <summary>
        /// An event note for the comms log only (roger beep, SOI change), never in the subtitle overlay.
        /// <paramref name="merge"/>: a repeat of the same note right after it refreshes that one instead of adding a row.
        /// </summary>
        public void Note(string text, bool merge)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (settings != null && !settings.subtitles) return;
            AddToLog(text, text, Time.unscaledTime + NoteSeconds, merge, true);
        }

        private void AddToLog(string who, string line, float end, bool merge, bool note)
        {
            LogEntry last = logCount > 0 ? log[logCount - 1] : null;
            if (!(merge && last != null && last.merge && last.note == note && last.who == who))
            {
                LogAdded++;
                if (logCount < LogCap) logCount++;
                else
                {
                    LogEntry first = log[0];
                    for (int i = 0; i < LogCap - 1; i++) log[i] = log[i + 1];
                    log[LogCap - 1] = first;
                }
                last = log[logCount - 1];
            }
            last.who = who;
            last.line = line;
            last.end = end;
            last.merge = merge;
            last.note = note;
            LogVersion++;
        }

        /// <summary>
        /// Copies the log, oldest first, into <paramref name="dst"/> and returns how many lines it holds.
        /// A line is live while its subtitle is still on screen. No allocation.
        /// </summary>
        public int CopyLog(RpmLine[] dst)
        {
            if (dst == null) return 0;
            float now = Time.unscaledTime;
            int n = Math.Min(logCount, dst.Length);
            int from = logCount - n;
            for (int i = 0; i < n; i++)
            {
                LogEntry l = log[from + i];
                dst[i].who = l.note ? null : l.who;
                dst[i].text = l.line;
                dst[i].live = l.end > now;
                dst[i].note = l.note;
            }
            return n;
        }

        /// <summary>Two sample lines (crew, then MC) so the user can check position, size and colours.</summary>
        public void ShowTest(string crewName)
        {
            string name = string.IsNullOrEmpty(crewName) ? "Jebediah Kerman" : crewName;
            if (settings != null && settings.spanishSubtitles)
            {
                Show(name, "Control, esto es un subtítulo de prueba. Las líneas largas pasan a una segunda fila y luego acaban en puntos, así que esta sigue un buen rato.", 5f);
                Show("MC", "Recibido. Los subtítulos se leen bien aquí abajo.", 5f);
                return;
            }
            Show(name, "Houston, this is a test subtitle. Long lines wrap to two rows and then end in dots, so this one keeps going for a while.", 5f);
            Show("MC", "Copy that. Subtitles read fine down here.", 5f);
        }

        /// <summary>The words of the player in Director Mode, never translated.</summary>
        public bool ownWords;

        /// <summary>Beeps, telemetry and warnings are English here. A spoken line comes in the right language already.</summary>
        private string Shown(string line)
        {
            return settings != null && settings.spanishSubtitles && !ownWords ? SubtitleWords.Shipped.Spanish(line) : line;
        }

        public void Clear()
        {
            for (int i = 0; i < Cap; i++) { entries[i].active = false; entries[i].end = 0f; }
            logCount = 0;
            LogVersion++;
        }

        /// <summary>Number of entries that are still on screen.</summary>
        public int ActiveCount
        {
            get
            {
                float now = Time.unscaledTime;
                int n = 0;
                for (int i = 0; i < Cap; i++) if (entries[i].active && entries[i].end > now) n++;
                return n;
            }
        }

        /// <summary>The time stands still for the lines on the screen, for a pause that only stops our own sound.</summary>
        public void Hold(float dt)
        {
            foreach (Entry e in entries) if (e.active) { e.start += dt; e.end += dt; }
        }

        public void Draw()
        {
            Draw(settings);
        }

        public void Draw(Settings s)
        {
            Event ev = Event.current;
            if (ev == null || ev.type != EventType.Repaint) return;   // no controls, so only Repaint matters
            float now = Time.unscaledTime;

            int maxEntries = s != null ? s.subtitleMaxEntries : 2;
            if (maxEntries < 1) maxEntries = 1;
            if (maxEntries > Cap) maxEntries = Cap;
            // the newest maxEntries active entries, then reversed to oldest first. Older active entries beyond
            // maxEntries are switched off, so they do not come back when a newer one ends.
            int count = 0;
            for (int i = Cap - 1; i >= 0; i--)
            {
                Entry e = entries[i];
                if (!e.active) continue;
                if (e.end <= now || count >= maxEntries) { e.active = false; continue; }
                visible[count++] = e;
            }
            if (count == 0) return;
            for (int a = 0, b = count - 1; a < b; a++, b--) { Entry t = visible[a]; visible[a] = visible[b]; visible[b] = t; }

            float size = s != null ? s.subtitleSize : 1f;
            float opacity = s != null ? s.subtitleOpacity : 0.55f;
            bool showSpeaker = s == null || s.subtitleSpeaker;
            bool colors = s == null || s.subtitleColors;
            string pos = s != null ? s.subtitlePos : SubtitleLayout.Custom;
            float cx = s != null ? s.subtitleX : 0.5f, cy = s != null ? s.subtitleY : 0.78f;

            EnsureStyles(SubtitleLayout.FontSize(size), SubtitleLayout.LabelFontSize(size));

            float widthScale = s != null ? s.subtitleWidth : 1f;
            SubColumn col = SubtitleLayout.Column(pos, Screen.width, Screen.height, ReadScales(), cx, cy, widthScale);
#if !DC_OFFLINE_TEST
            bool avoidHud = s != null && s.subtitleAvoidHud && pos != SubtitleLayout.Custom && ReadPanels();
            if (avoidHud && pos == SubtitleLayout.AboveNavball)
                col = SubtitleLayout.Column(SubtitleLayout.Custom, Screen.width, Screen.height, ReadScales(), 0.5f, 1f, widthScale);
#endif
            bool stripe = colors && !showSpeaker;
            float textW = Math.Max(20f, col.w - 2f * SubtitleLayout.PadX - (stripe ? 6f : 0f));
            float maxTextH = textStyle.lineHeight * SubtitleLayout.MaxLines + 1f;

            for (int i = 0; i < count; i++)
            {
                Entry e = visible[i];
                if (e.measuredW != textW || e.measuredFont != styledFont)
                {
                    probeWidth = textW;
                    e.text.text = SubtitleLayout.Ellipsize(e.line, measure, maxTextH);
                    e.textH = textStyle.CalcHeight(e.text, textW);
                    e.labelH = e.label != null ? labelStyle.CalcHeight(e.label, textW) : 0f;
                    e.measuredW = textW;
                    e.measuredFont = styledFont;
                }
                heights[i] = SubtitleLayout.EntryHeight(showSpeaker && e.label != null, e.labelH, e.textH);
            }

#if !DC_OFFLINE_TEST
            if (avoidHud) col = SubtitleLayout.AvoidHud(col, Screen.width, Screen.height, panels, heights, count);
#endif
            int first = SubtitleLayout.Stack(col, heights, count, rects);
            Color old = GUI.color;
            float[] tc = SubtitleLayout.TextColor, pc = SubtitleLayout.PanelColor;
            for (int i = first; i < count; i++)
            {
                Entry e = visible[i];
                float[] sc = colors ? e.color : SubtitleLayout.PlainColor;
                float a = SubtitleLayout.Alpha(now, e.start, e.end);
                if (a <= 0f) continue;
                SubRect r = rects[i];
                Rect panel = new Rect(r.x, r.y, r.w, r.h);
                if (opacity > 0f)
                {
                    GUI.color = new Color(pc[0], pc[1], pc[2], opacity * a);
                    panelStyle.Draw(panel, false, false, false, false);
                }
                float x = r.x + SubtitleLayout.PadX, y = r.y + SubtitleLayout.PadY;
                if (stripe)
                {
                    GUI.color = new Color(sc[0], sc[1], sc[2], a);
                    GUI.DrawTexture(new Rect(r.x + 4f, y, 3f, r.h - 2f * SubtitleLayout.PadY), Texture2D.whiteTexture);
                    x += 6f;
                }
                if (showSpeaker && e.label != null)
                {
                    Rect lr = new Rect(x, y, textW, e.labelH);
                    GUI.color = new Color(0f, 0f, 0f, 0.7f * a);
                    labelStyle.Draw(new Rect(lr.x + 1f, lr.y + 1f, lr.width, lr.height), e.label, false, false, false, false);
                    GUI.color = new Color(sc[0], sc[1], sc[2], a);
                    labelStyle.Draw(lr, e.label, false, false, false, false);
                    y += e.labelH + SubtitleLayout.LabelGap;
                }
                Rect tr = new Rect(x, y, textW, e.textH);
                GUI.color = new Color(0f, 0f, 0f, 0.8f * a);
                textStyle.Draw(new Rect(tr.x + 1.5f, tr.y + 1.5f, tr.width, tr.height), e.text, false, false, false, false);
                GUI.color = new Color(tc[0], tc[1], tc[2], a);
                textStyle.Draw(tr, e.text, false, false, false, false);
            }
            GUI.color = old;
        }

        private float Measure(string str)
        {
            probe.text = str;
            return textStyle.CalcHeight(probe, probeWidth);
        }

#if !DC_OFFLINE_TEST
        readonly SubRect[] panels = new SubRect[8];
        readonly Vector3[] corners = new Vector3[4];

        bool ReadPanels()
        {
            FlightUIModeController hud = FlightUIModeController.Instance;
            if (hud == null) return false;
            float w = Screen.width, h = Screen.height;
            HudScales scales = ReadScales();
            panels[0] = Panel(hud.navBall, SubtitleLayout.Navball(w, h, scales));
            panels[1] = Panel(hud.crew, SubtitleLayout.Portraits(w, h, scales));
            panels[2] = Panel(hud.stagingQuadrant, SubtitleLayout.Staging(w, h, scales));
            panels[3] = Panel(hud.timeFrame, SubtitleLayout.TimeWarp(w, h, scales));
            panels[4] = Panel(hud.altimeterFrame, SubtitleLayout.Altimeter(w, h, scales));
            panels[5] = Panel(hud.uiModeFrame, new SubRect());
            panels[6] = Panel(hud.dockingRotQuadrant, new SubRect());
            panels[7] = Panel(hud.dockingLinQuadrant, new SubRect());
            return true;
        }

        SubRect Panel(KSP.UI.UIPanelTransition panel, SubRect fallback)
        {
            if (panel == null) return fallback;
            // KSP can leave the frame active after its contents have slid out.
            if (!panel.gameObject.activeInHierarchy || (!panel.Transitioning && panel.State == "Out")) return new SubRect();
            RectTransform rect = panel.transform as RectTransform;
            if (rect == null) return fallback;
            Canvas canvas = rect.GetComponentInParent<Canvas>();
            if (canvas == null) return fallback;
            canvas = canvas.rootCanvas;
            if (!canvas.isActiveAndEnabled) return new SubRect();
            Camera cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            rect.GetWorldCorners(corners);
            Vector2 lo = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
            Vector2 hi = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
            if (!(hi.x > lo.x && hi.y > lo.y) || (hi.x - lo.x >= Screen.width && hi.y - lo.y >= Screen.height)) return fallback;
            float left = Mathf.Max(0, lo.x), top = Mathf.Max(0, Screen.height - hi.y);
            return new SubRect(left, top, Mathf.Min(Screen.width, hi.x) - left, Mathf.Min(Screen.height, Screen.height - lo.y) - top);
        }
#endif

        private static HudScales ReadScales()
        {
#if !DC_OFFLINE_TEST
            try
            {
                return new HudScales(GameSettings.UI_SCALE, GameSettings.UI_SCALE_NAVBALL, GameSettings.UI_SCALE_STAGINGSTACK,
                                     GameSettings.UI_SCALE_TIME, GameSettings.UI_SCALE_CREW);
            }
            catch (Exception) { return HudScales.One; }
#else
            return HudScales.One;
#endif
        }

        private void EnsureStyles(int font, int labelFont)
        {
            if (panelTex == null) // Unity null: also true when the texture was destroyed
            {
                int n = SubtitleLayout.PanelTexSize;
                panelTex = new Texture2D(n, n, TextureFormat.ARGB32, false);
                panelTex.hideFlags = HideFlags.HideAndDontSave;
                panelTex.wrapMode = TextureWrapMode.Clamp;
                panelTex.filterMode = FilterMode.Bilinear;
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                        panelTex.SetPixel(x, y, new Color(1f, 1f, 1f, SubtitleLayout.RoundedAlpha(x, y, n, SubtitleLayout.PanelRadius)));
                panelTex.Apply();
                panelStyle = null;
            }
            if (panelStyle == null || panelStyle.normal.background != panelTex)
            {
                panelStyle = new GUIStyle();
                panelStyle.normal.background = panelTex;
                int b = SubtitleLayout.PanelRadius;
                panelStyle.border = new RectOffset(b, b, b, b);
            }
            if (textStyle == null || styledFont != font)
            {
                textStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.UpperLeft, fontSize = font, wordWrap = true, richText = false,
                    padding = new RectOffset(0, 0, 0, 0), margin = new RectOffset(0, 0, 0, 0),
                };
                textStyle.normal.textColor = Color.white;   // tinted with GUI.color
                labelStyle = new GUIStyle(textStyle) { fontSize = labelFont, fontStyle = FontStyle.Bold, wordWrap = false, clipping = TextClipping.Clip };
                styledFont = font;
            }
        }
    }
}
