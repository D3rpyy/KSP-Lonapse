// The toolbar button and the settings window: the list of tabs at the left, the options in cards, and one bar at the bottom
// that explains the option under the mouse. The tabs are in the other SettingsWindow files.
using System;
using System.Collections.Generic;
using UnityEngine;
using KSP.UI.Screens;

namespace Lonapse
{
    public partial class SettingsWindow
    {
        private const int WindowId = 0x44434801;
        private const string LockId = "Lonapse_window";
        private const ControlTypes LockMask = ControlTypes.CAMERACONTROLS | ControlTypes.MAP_UI | ControlTypes.TARGETING |
                                              ControlTypes.TWEAKABLES | ControlTypes.MANNODE_ADDEDIT | ControlTypes.MANNODE_DELETE;
        private bool locked;
        private readonly UiClickBlocker uiBlocker = new UiClickBlocker("Lonapse_window_blocker");
        // at the Space Center a click that goes through the window would open the building behind it
        private const ControlTypes CenterMask = ControlTypes.CAMERACONTROLS | ControlTypes.KSC_FACILITIES | ControlTypes.KSC_UI;
        private readonly ISettingsHost host;
        private readonly LonapseAddon flight;   // null at the Space Center
        private ChatterDirector Director { get { return flight != null ? flight.director : null; } }
        private FaceDriver Face { get { return flight != null ? flight.face : null; } }
        private MouthDriver Mouth { get { return flight != null ? flight.mouth : null; } }
        private CountdownPlayer Countdown { get { return flight != null ? flight.countdown : null; } }
        private ApplicationLauncherButton button;
        private bool visible;
        private bool fit;         // just opened: the whole window comes back on the screen
        private Rect rect;
        private Texture2D icon;
        private bool capturing;   // "Change" for the countdown: the next key press becomes the hotkey

        public bool CapturingKey { get { return capturing; } }

        private const float WindowWidth = 680f, ListWidth = 112f, HelpHeight = 62f;
        private const float NameWidth = 200f;     // name column of a row
        private const float ValueWidth = 56f;
        private bool pendingSave; // a toggle flipped this frame: save once after the window is drawn

        public SettingsWindow(ISettingsHost host)
        {
            this.host = host;
            flight = host as LonapseAddon;
            rect = new Rect(host.settings.windowX, host.settings.windowY, WindowWidth, 10f);
            if (host.subtitles != null) host.subtitles.settings = host.settings;
        }

        // ------------------------------------------------ button

        public void CreateButton()
        {
            if (button != null) return;
            if (!ApplicationLauncher.Ready || ApplicationLauncher.Instance == null) return;
            visible = false; // a fresh button starts in the off state
            ReleaseLock();
            button = ApplicationLauncher.Instance.AddModApplication(
                OnTrue, OnFalse, Noop, Noop, Noop, Noop,
                flight != null ? ApplicationLauncher.AppScenes.FLIGHT | ApplicationLauncher.AppScenes.MAPVIEW : ApplicationLauncher.AppScenes.SPACECENTER,
                GetIcon());
            Log.Debug("AppLauncher button added");
        }

        public void RemoveButton()
        {
            if (button == null) return;
            try { if (ApplicationLauncher.Instance != null) ApplicationLauncher.Instance.RemoveModApplication(button); }
            catch (Exception e) { Log.Exception("RemoveButton", e); }
            button = null;
            visible = false;
            ReleaseLock();
            uiBlocker.Destroy();
        }

        public bool Visible { get { return visible; } }

        /// <summary>Block clicks and scrolling from reaching the game while the mouse is over the window.</summary>
        private void SetLock(bool over)
        {
            if (over == locked) return;
            try
            {
                if (over) InputLockManager.SetControlLock(flight != null ? LockMask : CenterMask, LockId);
                else InputLockManager.RemoveControlLock(LockId);
                locked = over;
            }
            catch (Exception e) { Log.Exception("SettingsWindow.SetLock", e); }
        }

        public void ReleaseLock()
        {
            uiBlocker.Hide();
            if (locked) SetLock(false);
            if (typingLock)
            {
                try { InputLockManager.RemoveControlLock(TypeLockId); } catch (Exception) { }
                typingLock = false;
            }
        }

        private static void Noop() { }

        private void OnTrue() { visible = true; fit = true; }

        private void OnFalse()
        {
            visible = false;
            ReleaseLock();
            host.SaveSettings();
        }

        private Texture GetIcon()
        {
            if (icon != null) return icon;
            try
            {
                GameDatabase db = GameDatabase.Instance;
                if (db != null && db.ExistsTexture("Lonapse/Icons/button"))
                {
                    Texture2D t = db.GetTexture("Lonapse/Icons/button", false);
                    if (t != null) { icon = t; return icon; }
                }
            }
            catch (Exception e) { Log.Exception("GetIcon", e); }

            // procedural 38x38 icon: antenna mast with two radio arcs
            const int size = 38;
            Texture2D tex = new Texture2D(size, size, TextureFormat.ARGB32, false);
            Color clear = new Color(0f, 0f, 0f, 0f);
            Color fg = new Color(0.85f, 0.95f, 1f, 1f);
            float cx = 19f, cy = 22f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - cx, dy = y - cy;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    bool upper = dy > 2f;
                    bool arc = upper && ((Mathf.Abs(r - 8f) < 1.3f) || (Mathf.Abs(r - 14f) < 1.3f));
                    bool mast = Mathf.Abs(dx) < 1.3f && y >= 4 && y <= 22;
                    bool dot = r < 2.6f;
                    bool foot = y >= 4 && y <= 6 && Mathf.Abs(dx) < 7f;
                    tex.SetPixel(x, y, (arc || mast || dot || foot) ? fg : clear);
                }
            }
            tex.Apply();
            icon = tex;
            return icon;
        }

        // ------------------------------------------------ window

        public void Draw()
        {
            if (host.subtitles != null && host.subtitles.settings != host.settings) host.subtitles.settings = host.settings;
            if (!visible) { capturing = false; if (typingLock) ReleaseLock(); return; }
            if (capturing) CaptureKey();
            Look.Begin();
            Rect r;
            try { r = GUILayout.Window(WindowId, rect, DrawWindow, "Lonapse", GUILayout.Width(WindowWidth)); }
            finally { Look.End(); }
            if (pendingSave) { pendingSave = false; host.SaveSettings(); }
            // it can be dragged partly off the screen, but it always opens in full view
            bool whole = fit && r.height > 100f;
            if (whole) fit = false;
            r.x = Mathf.Clamp(r.x, 0f, Math.Max(0f, Screen.width - (whole ? r.width : 60f)));
            r.y = Mathf.Clamp(r.y, 0f, Math.Max(0f, Screen.height - (whole ? r.height : 40f)));
            if (r.x != rect.x || r.y != rect.y)
            {
                host.settings.windowX = r.x;
                host.settings.windowY = r.y;
                host.settingsDirty = true;
            }
            rect = r;
            uiBlocker.Cover(rect);
            SetLock(visible && rect.Contains(Event.current.mousePosition));
        }

        private void CaptureKey()
        {
            Event ev = Event.current;
            if (ev == null || ev.type != EventType.KeyDown || ev.keyCode == KeyCode.None) return;
            KeyCode k = ev.keyCode;
            // a modifier alone is not a hotkey, wait for the real key
            if (k == KeyCode.LeftAlt || k == KeyCode.RightAlt || k == KeyCode.AltGr || k == KeyCode.LeftControl ||
                k == KeyCode.RightControl || k == KeyCode.LeftShift || k == KeyCode.RightShift) return;
            Settings s = host.settings;
            if (k == KeyCode.Escape) { capturing = false; ev.Use(); return; }
            if (k == KeyCode.Backspace || k == KeyCode.Delete) { s.countdownKey = "None"; s.countdownModifier = "None"; }
            else
            {
                s.countdownKey = k.ToString();
                s.countdownModifier = ev.alt ? "LeftAlt" : ev.control ? "LeftControl" : ev.shift ? "LeftShift" : "None";
            }
            capturing = false;
            ev.Use();
            host.RefreshKeys();
            host.SaveSettings();
            Log.Info("Countdown hotkey set to " + host.CountdownKeyText);
        }

        // ------------------------------------------------ tabs

        private enum Pages { General, Sound, Crew, Kerbals, Planes, Probes, Signal, Subtitles, Contracts, Mods, Debug }
        private static readonly string[] PageNames = Enum.GetNames(typeof(Pages));
        private Pages page;
        private int pendingPage = -1;  // applied on the next Layout event
        private readonly Vector2[] scrolls = new Vector2[PageNames.Length];
        private Rect pageRect;         // where the options are in the window, from the last Repaint
        private bool mouseOnPage;
        private string help;           // the explanation of the option under the mouse

        private void DrawWindow(int id)
        {
            try
            {
                Settings s = host.settings;
                Event e = Event.current;
                // Changes that add or remove controls are applied on a Layout event only, so Layout and the following
                // events draw the same controls.
                if (e.type == EventType.Layout)
                {
                    if (pendingPage >= 0) { page = (Pages)pendingPage; pendingPage = -1; resetArmed = false; GUI.FocusControl(null); }
                    if (pendingFold != null)
                    {
                        if (!open.Remove(pendingFold)) open.Add(pendingFold);
                        pendingFold = null;
                    }
                }
                if (e.type == EventType.Repaint) help = null;
                float height = Mathf.Clamp(Screen.height - 230f, 200f, 520f);

                GUILayout.BeginHorizontal();
                GUILayout.BeginVertical(GUILayout.Width(ListWidth));
                for (int i = 0; i < PageNames.Length; i++)
                {
                    if (i == (int)Pages.Debug) GUILayout.FlexibleSpace();
                    if (GUILayout.Toggle((int)page == i, PageNames[i], Look.Page) && (int)page != i) pendingPage = i;
                }
                if (GUILayout.Button("Close"))
                {
                    if (button != null) button.SetFalse(true);
                    else OnFalse();
                }
                GUILayout.EndVertical();
                GUILayout.Space(10f);

                GUILayout.BeginVertical();
                GUILayout.BeginHorizontal();
                GUILayout.Label(PageNames[(int)page], Look.Title);
                GUILayout.FlexibleSpace();
                GUILayout.Label(!s.enabled ? "Lonapse is switched off" : s.muted ? "Lonapse is muted" : " ", Look.Problem);
                GUILayout.EndHorizontal();
                mouseOnPage = pageRect.Contains(e.mousePosition);
                // no horizontal scrollbar: nothing in a tab may be wider than the window, or the value at the right of a
                // slider would be pushed out of sight
                int at = (int)page;
                scrolls[at] = GUILayout.BeginScrollView(scrolls[at], false, true, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.Height(height));
                switch (page)
                {
                    case Pages.General: DrawGeneral(s); break;
                    case Pages.Sound: DrawSound(s); break;
                    case Pages.Crew: DrawCrew(s); break;
                    case Pages.Kerbals: DrawKerbals(s); break;
                    case Pages.Planes: DrawPlanes(s); break;
                    case Pages.Probes: DrawProbes(s); break;
                    case Pages.Signal: DrawSignal(s); break;
                    case Pages.Subtitles: DrawSubtitles(s); break;
                    case Pages.Contracts: DrawContracts(s); break;
                    case Pages.Mods: DrawMods(s); break;
                    default: DrawDebug(s); break;
                }
                GUILayout.EndScrollView();
                if (e.type == EventType.Repaint) pageRect = GUILayoutUtility.GetLastRect();
                GUILayout.EndVertical();
                GUILayout.EndHorizontal();
                GUILayout.Space(6f);
                GUILayout.Box(help ?? "Point at an option to read what it does. Everything is saved by itself.", Look.Help, GUILayout.Height(HelpHeight), GUILayout.ExpandWidth(true));
            }
            catch (Exception e) { Log.Exception("SettingsWindow", e); }
            UpdateTypingLock();
            GUI.DragWindow();
        }

        // ------------------------------------------------ building blocks

        // cached value texts, keyed by row name: rebuilt only when the shown value changes
        private sealed class CachedLabel { public float value = float.NaN; public string text; }
        private readonly Dictionary<string, CachedLabel> labels = new Dictionary<string, CachedLabel>();

        private string Label(string name, float v, string fmt)
        {
            CachedLabel c;
            if (!labels.TryGetValue(name, out c)) { c = new CachedLabel(); labels[name] = c; }
            if (c.text == null || v != c.value)
            {
                c.value = v;
                c.text = v.ToString(fmt);
            }
            return c.text;
        }

        private static GUIStyle valueStyle { get { return Look.Value; } }
        private static GUIStyle hintStyle { get { return Look.Hint; } }
        private static GUIStyle problemStyle { get { return Look.Problem; } }

        /// <summary>Small grey text that is always in view, for what somebody has to know before they use the option.</summary>
        private static void Hint(string text) { GUILayout.Label(text, Look.Hint); }

        /// <summary>The explanation of the control just drawn. It shows in the bar at the bottom while the mouse is on it.</summary>
        private void Tip(string text)
        {
            if (text == null || !mouseOnPage || Event.current.type != EventType.Repaint) return;
            if (GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition)) help = text;
        }

        private static void Card(string title)
        {
            GUILayout.BeginVertical(Look.Card);
            GUILayout.Label(title, Look.Header);
        }

        private static void EndCard() { GUILayout.EndVertical(); }

        private readonly HashSet<string> open = new HashSet<string>();   // the cards that were opened, by key
        private string pendingFold;
        private readonly Dictionary<string, string[]> foldTitles = new Dictionary<string, string[]>();

        /// <summary>A card that starts closed, for things most players never touch. True when its rows must be drawn.
        /// EndCard comes after it either way.</summary>
        private bool Folded(string title, string key)
        {
            bool shown = open.Contains(key);
            string[] text;
            if (!foldTitles.TryGetValue(key, out text)) foldTitles[key] = text = new[] { "+  " + title, "-  " + title };
            GUILayout.BeginVertical(Look.Card);
            if (GUILayout.Button(text[shown ? 1 : 0], Look.Fold)) pendingFold = key;
            Tip(shown ? "Click to close this part." : "Click to open this part.");
            return shown;
        }

        private readonly Dictionary<string, bool> latched = new Dictionary<string, bool>();

        /// <summary>A condition that shows or hides rows. It only changes on a Layout event, so one pass of the window never
        /// sees two different sets of controls.</summary>
        private bool If(string key, bool now)
        {
            bool was;
            if (Event.current.type == EventType.Layout || !latched.TryGetValue(key, out was)) latched[key] = was = now;
            return was;
        }

        /// <summary>One row: name, slider, value. shown is the value in display units, fmt formats it.</summary>
        private float Row(string name, float v, float min, float max, float shown, string fmt, string tip = null)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(name, GUILayout.Width(NameWidth));
            float nv = Slide(name, v, min, max, shown, fmt);
            GUILayout.EndHorizontal();
            Tip(tip);
            return nv;
        }

        private float Slide(string name, float v, float min, float max, float shown, string fmt)
        {
            GUILayout.BeginVertical();
            GUILayout.Space(4f);
            float nv = GUILayout.HorizontalSlider(v, min, max);
            GUILayout.EndVertical();
            GUILayout.Label(Label(name, shown, fmt), Look.Value, GUILayout.Width(ValueWidth));
            if (Math.Abs(nv - v) > 1e-5f) host.settingsDirty = true;
            return nv;
        }

        /// <summary>Volume headroom fills a 0 to 100 percent slider. Saved linear gains stay unchanged.</summary>
        private float Volume(string name, float v, float max = MixMath.MaxVolume, string tip = null)
        {
            return Row(name, v, 0f, max, Mathf.Round(v / max * 100f), "0'%'", tip);
        }

        /// <summary>Toggle that saves the settings right after this window pass when it flips.</summary>
        private bool Toggle(bool v, string text, params GUILayoutOption[] options)
        {
            bool nv = Look.Toggle(v, text, options);
            if (nv != v) { host.settingsDirty = true; pendingSave = true; }
            return nv;
        }

        private void Switch(ref bool v, string text, string tip = null)
        {
            v = Toggle(v, text);
            Tip(tip);
        }

        /// <summary>A sound with its switch and its volume in one row.</summary>
        private void SwitchVolume(ref bool on, ref float volume, string text, string tip = null)
        {
            GUILayout.BeginHorizontal();
            on = Toggle(on, text, GUILayout.Width(NameWidth));
            bool was = GUI.enabled;
            GUI.enabled = was && on;
            volume = Slide(text, volume, 0f, MixMath.MaxVolume, Mathf.Round(volume / MixMath.MaxVolume * 100f), "0'%'");
            GUI.enabled = was;
            GUILayout.EndHorizontal();
            Tip(tip);
        }

        /// <summary>Row of buttons that act as radio buttons. Returns the chosen index.</summary>
        private int Choice(string name, int current, string[] options, string tip = null)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(name, GUILayout.Width(NameWidth));
            int pick = current;
            for (int i = 0; i < options.Length; i++)
            {
                bool on = GUILayout.Toggle(current == i, options[i], GUI.skin.button);
                if (on && current != i) pick = i;
            }
            GUILayout.EndHorizontal();
            Tip(tip);
            return pick;
        }

        /// <summary>A row with a value between two arrows: -1 for back, 1 for forward, else 0.</summary>
        private int Pick(string name, string value, string tip = null)
        {
            int dir = 0;
            GUILayout.BeginHorizontal();
            GUILayout.Label(name, GUILayout.Width(NameWidth));
            if (GUILayout.Button("<", GUILayout.Width(26f))) dir = -1;
            GUILayout.Label(value, Look.Picked);
            if (GUILayout.Button(">", GUILayout.Width(26f))) dir = 1;
            GUILayout.EndHorizontal();
            Tip(tip);
            return dir;
        }

        /// <summary>The value dir steps after cur in list, wrapping around. An unknown cur gives the first (forward)
        /// or the last (back) value.</summary>
        private static string Step(string[] list, string cur, int dir)
        {
            int i = Array.IndexOf(list, cur);
            if (i < 0) return dir < 0 ? list[list.Length - 1] : list[0];
            return list[((i + dir) % list.Length + list.Length) % list.Length];
        }

        /// <summary>A row that steps value through list. Empty shows as "any".</summary>
        private string Cycle(string name, string value, string[] list, string tip = null)
        {
            int dir = Pick(name, string.IsNullOrEmpty(value) ? "any" : value, tip);
            return dir != 0 && list.Length > 0 ? Step(list, value, dir) : value;
        }
    }
}
