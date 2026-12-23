// Stock ApplicationLauncher button and the IMGUI settings window.
using System;
using System.Collections.Generic;
using UnityEngine;
using KSP.UI.Screens;

namespace Lonapse
{
    public class SettingsWindow
    {
        private const int WindowId = 0x44434801;
        private const string LockId = "Lonapse_window";
        private const ControlTypes LockMask = ControlTypes.CAMERACONTROLS | ControlTypes.MAP_UI | ControlTypes.TARGETING |
                                              ControlTypes.TWEAKABLES | ControlTypes.MANNODE_ADDEDIT | ControlTypes.MANNODE_DELETE;
        private bool locked;
        private readonly UiClickBlocker uiBlocker = new UiClickBlocker("Lonapse_window_blocker");
        private readonly LonapseAddon host;
        private ApplicationLauncherButton button;
        private bool visible;
        private Rect rect;
        private Texture2D icon;

        private GUIStyle okStyle, lowStyle;
        private string[] folderLines;
        private bool[] folderLow;
        private string muteLabel;
        private bool capturing;   // "Set key" for the countdown: the next key press becomes the hotkey

        public bool CapturingKey { get { return capturing; } }

        private const float WindowWidth = 480f;
        private const float NameWidth = 190f;     // label column of a slider row, wide enough for "Jetpack (switch and thrusters)"
        private const float ValueWidth = 52f;
        private bool pendingSave; // a toggle flipped this frame: save once after the window is drawn

        public SettingsWindow(LonapseAddon host)
        {
            this.host = host;
            rect = new Rect(host.settings.windowX, host.settings.windowY, WindowWidth, 10f);
            BuildFolderLines();
            muteLabel = "Muted (" + host.HotkeyText + ")";
            if (host.subtitles != null) host.subtitles.settings = host.settings;
        }

        private void BuildFolderLines()
        {
            int n = ClipLibrary.Folders.Length;
            folderLines = new string[n];
            folderLow = new bool[n];
            for (int i = 0; i < n; i++)
            {
                int c = ClipLibrary.CountOf(ClipLibrary.Folders[i]);
                folderLines[i] = ClipLibrary.Folders[i] + ": " + c + " / " + ClipLibrary.MinimumOf(i);
                folderLow[i] = c < ClipLibrary.MinimumOf(i);
            }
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
                ApplicationLauncher.AppScenes.FLIGHT | ApplicationLauncher.AppScenes.MAPVIEW,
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
                if (over) InputLockManager.SetControlLock(LockMask, LockId);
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

        private void OnTrue() { visible = true; }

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
            if (okStyle == null)
            {
                okStyle = new GUIStyle(GUI.skin.label);
                headerStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
                headerStyle.normal.textColor = new Color(0.95f, 0.78f, 0.35f);
                valueStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleRight };
                hintStyle = new GUIStyle(GUI.skin.label) { wordWrap = true, fontSize = 11 };
                hintStyle.normal.textColor = new Color(0.68f, 0.72f, 0.78f);
                hintStyle.margin = new RectOffset(4, 4, 0, 4);
                problemStyle = new GUIStyle(hintStyle) { richText = false };
                problemStyle.normal.textColor = new Color(1f, 0.54f, 0.48f);
                lowStyle = new GUIStyle(GUI.skin.label);
                lowStyle.normal.textColor = new Color(1f, 0.35f, 0.3f);
            }
            Rect r = GUILayout.Window(WindowId, rect, DrawWindow, "Lonapse", GUILayout.Width(WindowWidth));
            if (pendingSave) { pendingSave = false; host.SaveSettings(); }
            r.x = Mathf.Clamp(r.x, 0f, Math.Max(0f, Screen.width - 60f));
            r.y = Mathf.Clamp(r.y, 0f, Math.Max(0f, Screen.height - 40f));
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

        private GUIStyle headerStyle, valueStyle, hintStyle, toggleStyle, problemStyle;

        /// <summary>Small grey line under a control that says what it does.</summary>
        private void Hint(string text)
        {
            GUILayout.Label(text, hintStyle);
        }

        private void Header(string text)
        {
            GUILayout.Space(8f);
            GUILayout.Label(text, headerStyle);
        }

        /// <summary>One row: name, slider, value. shown is the value in display units, fmt formats it.</summary>
        private float Row(string name, float v, float min, float max, float shown, string fmt)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(name, GUILayout.Width(NameWidth));
            GUILayout.BeginVertical();
            GUILayout.Space(8f);
            float nv = GUILayout.HorizontalSlider(v, min, max);
            GUILayout.EndVertical();
            GUILayout.Label(Label(name, shown, fmt), valueStyle, GUILayout.Width(ValueWidth));
            GUILayout.EndHorizontal();
            if (Math.Abs(nv - v) > 1e-5f) host.settingsDirty = true;
            return nv;
        }

        /// <summary>Volume headroom fills a 0 to 100 percent slider. Saved linear gains stay unchanged.</summary>
        private float Volume(string name, float v, float max = MixMath.MaxVolume)
        {
            return Row(name, v, 0f, max, Mathf.Round(v / max * 100f), "0'%'");
        }

        /// <summary>Old style slider (label above, slider below). Only on the Advanced and Debug tabs.</summary>
        private float Slider(string name, float v, float min, float max, string fmt)
        {
            GUILayout.Label(name + ": " + Label(name, v, fmt));
            float nv = GUILayout.HorizontalSlider(v, min, max);
            if (Math.Abs(nv - v) > 1e-5f) host.settingsDirty = true;
            return nv;
        }

        /// <summary>Toggle that saves the settings right after this window pass when it flips.</summary>
        private bool Toggle(bool v, string text)
        {
            if (toggleStyle == null) { toggleStyle = new GUIStyle(GUI.skin.toggle) { wordWrap = true }; }
            bool nv = GUILayout.Toggle(v, text, toggleStyle);
            if (nv != v) { host.settingsDirty = true; pendingSave = true; }
            return nv;
        }

        /// <summary>Row of buttons that act as radio buttons. Returns the chosen index.</summary>
        private static int Choice(int current, string[] options)
        {
            GUILayout.BeginHorizontal();
            int pick = current;
            for (int i = 0; i < options.Length; i++)
            {
                bool on = GUILayout.Toggle(current == i, options[i], GUI.skin.button);
                if (on && current != i) pick = i;
            }
            GUILayout.EndHorizontal();
            return pick;
        }

        // ------------------------------------------------ tabs

        private static readonly string[] AllTabs = { "General", "Sound", "Crew", "Probes", "Subtitles", "Mods", "Contracts", "Advanced", "Debug" };
        private const int TabGeneral = 0, TabSound = 1, TabCrew = 2, TabProbes = 3, TabSubtitles = 4, TabMods = 5, TabContracts = 6, TabAdvanced = 7, TabDebug = 8;
        private int tab;
        private int pendingTab = -1;   // applied on the next Layout event
        private int pendingModTools = -1;   // Mods tab: 1 open, 0 fold the tools for modders, on the next Layout event
        private string pendingPos;     // subtitle position preset, applied on the next Layout event (it shows or hides sliders)
        private string pendingSignalMode; // signal mode, applied on the next Layout event (fixed shows a slider)
        private readonly Vector2[] scrolls = new Vector2[9];

        // phrase test (Debug tab).
        private static readonly string[] TestEvents =
        {
            "", "chatter", "relief", "staging", "countdown", "touchdown", "splashdown", "throttle_full", "throttle_cut",
            "plan_node", "burn_soon", "eva_check", "eva_fall", "station_check", "dock_approach", "dock_close", "dock_hard", "docked",
            "chute_semi", "chute_drogue", "chute_full", "blackout_enter", "launch_pad", "liftoff", "orbit_reached", "fuel_low",
            "reentry_heat", "welcome_home",
            "tower_ready", "tower_clear", "tower_airborne", "tower_handoff", "tower_approach", "tower_runway", "tower_final", "tower_go_around", "tower_passing", "tower_touch_go", "tower_landed", "tower_landed_out",
            "control_handoff", "tower_checkin", "tower_departure", "tower_transfer",
            "plane_checkin", "plane_takeoff", "plane_approach", "plane_go_around", "plane_touch_go", "plane_landed",
            "crew_ready", "crew_ready_alone", "crew_speed", "crew_v1", "crew_rotate", "crew_climb_out", "crew_plane", "landing_rating", "mayday", "mayday_down",
            "rocket_ready", "rocket_ready_alone", "rocket_poll", "rocket_clear", "rocket_mach", "rocket_maxq", "rocket_space",
            // the crew reads the numbers
            "land_open", "land_open_alone", "land_done", "land_abort", "land_abort_alone", "land_again", "land_again_alone", "land_party", "land_party_alone", "land_leave", "land_leave_alone", "land_body",
            "land_tipped", "land_tipped_alone", "land_late_open", "land_late_open_alone", "land_late_now", "land_late_now_alone", "land_late_done", "land_late_done_alone", "fuel_short", "fuel_short_alone", "fuel_out", "fuel_out_alone", "fuel_out_fall", "fuel_out_last", "fuel_out_last_alone", "stranded_open", "stranded_open_alone", "stranded", "stranded_alone", "stranded_bridge", "stranded_bridge_alone", "fuel_out_fall_alone", "engine_wait", "engine_wait_alone", "low_climb", "low_climb_alone", "low_fall", "low_fall_alone",
            "land_fast",
            "land_fast_alone", "land_legs", "land_legs_alone", "land_slope", "land_slope_alone", "land_slope_done", "land_slope_done_alone", "land_fuel_ten", "land_fuel_out", "land_contact", "land_engine_off", "land_1202",
            "dock_open", "dock_abort", "dock_fast", "dock_away", "dock_crooked", "dock_left", "dock_right", "dock_up",
            "dock_down", "dock_forward", "dock_back", "dock_capture", "dock_good", "dock_good_alone", "burn_open", "burn_point", "burn_ignition", "burn_late", "burn_over", "burn_done", "burn_done_alone", "burn_short",
            "orbit_apoapsis", "orbit_done", "orbit_low", "entry_open", "entry_heavy", "entry_ease", "entry_shield", "entry_steep",
            "entry_skip", "entry_chute_safe", "entry_chute_now", "entry_alone", "eva_out", "eva_far", "eva_in", "eva_in_alone",
            "eva_pack", "eva_low", "eva_empty", "eva_slow", "eva_feet", "eva_ladder", "sci_done", "sci_alone",
            "sci_again", "sci_value", "sci_send", "sci_send_alone", "sci_sample", "refuel_open", "refuel_open_alone", "refuel_done", "refuel_done_alone", "tanks_move", "tanks_move_alone",
            "probe_land_open", "probe_land_far", "probe_land_done", "probe_land_abort", "probe_land_again", "probe_land_party", "probe_land_leave", "probe_land_body",
            "probe_land_tipped", "probe_land_late_open", "probe_land_late_now", "probe_land_late_done", "probe_fuel_short", "probe_fuel_out", "probe_fuel_out_fall", "probe_fuel_out_last", "probe_stranded_open", "probe_stranded", "probe_stranded_bridge", "probe_engine_wait", "probe_low_climb", "probe_low_fall",
            "probe_land_fast", "probe_land_legs", "probe_land_slope", "probe_land_slope_done", "probe_land_fuel_ten",
            "probe_land_fuel_out", "probe_land_contact", "probe_land_engine_off", "probe_land_1202", "probe_dock_open", "probe_dock_fast", "probe_dock_away", "probe_dock_crooked",
            "probe_dock_left", "probe_dock_right", "probe_dock_up", "probe_dock_down", "probe_dock_forward", "probe_dock_back", "probe_dock_capture", "probe_dock_good", "probe_burn_far", "probe_burn_point", "probe_burn_ignition",
            "probe_burn_late", "probe_burn_short", "probe_burn_done", "probe_burn_over", "probe_orbit_apoapsis", "probe_orbit_done", "probe_orbit_low", "probe_entry_ease", "probe_entry_shield", "probe_entry_steep",
            "probe_entry_skip", "probe_entry_chute_safe", "probe_entry_chute_now", "probe_entry_back", "probe_sci_done", "probe_refuel_open", "probe_refuel_done", "probe_tanks_move",
            // game events
            "soi_enter", "science", "part_lost", "power_low", "power_ok", "signal_lost", "signal_back", "crew_lost", "vessel_lost",
            "crash", "after_wreck", "after_damage", "after_split", "after_loss", "scare_over", "scream_mc",
            // Probe and crew in the cabin (a crewed vessel with a probe core)
            "probe_crew",
            // probe events
            "probe_chat", "probe_sleepy",
            "probe_hail", "probe_stress", "probe_say_again", "probe_milestone", "probe_rover", "probe_data", "probe_blackout",
            "probe_crash", "probe_wreck", "probe_damage", "probe_scare_over", "probe_scream_mc", "probe_goodbye", "probe_landing", "probe_mayday", "probe_mayday_down", "probe_ready", "probe_clear", "probe_checklist", "probe_takeoff", "probe_approach", "probe_go_around", "probe_touch_go", "probe_passing",
        };
        // "" (any), the science topics and home (soi_enter)
        private static readonly string[] TestTopics = PhraseTable.TopicCycle();
        private static readonly string[] TestPhases =
        {
            "", "prelaunch", "launch", "ascent", "orbit", "coast", "reentry", "descent", "cruise", "landed", "blackout", "serious", "calm",
        };
        private static readonly string[] ForcePhases =
        {
            null, "prelaunch", "launch", "ascent", "orbit", "coast", "reentry", "descent", "cruise", "landed", "blackout",
        };
        private static readonly string[] TestCauses =
        {
            "", "spin", "gforce", "q", "ground", "heat", "plasma", "fuel", "impulse", "engine_out",
        };
        private static readonly string[] TestBodies =
        {
            "", "sun", "moho", "eve", "gilly", "kerbin", "mun", "minmus", "duna", "ike", "dres", "jool", "laythe", "vall",
            "tylo", "bop", "pol", "eeloo", "generic",
        };
        private static readonly string[] AxisNames = { "X", "Y", "Z" };
        private static readonly string[] CountDirections = { "Up (1 to 10)", "Down (10 to 1)" };
        private string testEvent = "", testPhase = "", testCause = "", testBody = "", testTopic = "";
        private string testStatus = "";
        private string modTestEvent, modTestStatus;
        private string[] modEventIds;
        private string runtimeTestStatus;

        /// <summary>A button that steps through a list: 1 on a left click (forward), -1 on a right click (back),
        /// else 0.</summary>
        private static int StepButton(string text, params GUILayoutOption[] options)
        {
            Rect r = GUILayoutUtility.GetRect(new GUIContent(text), GUI.skin.button, options);
            Event e = Event.current;
            if (e.button == 1 && r.Contains(e.mousePosition))
            {
                // the right button is handled here, so it never also counts as a press of the button
                if (e.type == EventType.MouseDown) { e.Use(); return -1; }
                if (e.type == EventType.MouseUp) e.Use();
            }
            return GUI.Button(r, text) ? 1 : 0;
        }

        /// <summary>The value dir steps after cur in list, wrapping around. An unknown cur gives the first (forward)
        /// or the last (back) value.</summary>
        private static string Step(string[] list, string cur, int dir)
        {
            int i = Array.IndexOf(list, cur);
            if (i < 0) return dir < 0 ? list[list.Length - 1] : list[0];
            return list[((i + dir) % list.Length + list.Length) % list.Length];
        }

        /// <summary>Button that cycles <paramref name="value"/> through <paramref name="list"/>: left click forward,
        /// right click back. Empty shows as "any".</summary>
        private static string Cycle(string caption, string value, string[] list)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(caption, GUILayout.Width(60f));
            string shown = string.IsNullOrEmpty(value) ? "any" : value;
            int dir = StepButton(shown);
            if (dir != 0 && list.Length > 0) value = Step(list, value, dir);
            GUILayout.EndHorizontal();
            return value;
        }

        private void DrawWindow(int id)
        {
            try
            {
                Settings s = host.settings;
                // Apply changes that add or remove controls only on a Layout event, so Layout and the following
                // events draw the same controls.
                if (Event.current.type == EventType.Layout)
                {
                    if (pendingTab >= 0) { tab = pendingTab; pendingTab = -1; GUI.FocusControl(null); }
                    if (pendingModTools >= 0)
                    {
                        s.modTools = pendingModTools == 1; pendingModTools = -1;
                        host.settingsDirty = true; pendingSave = true;
                    }
                    if (pendingPos != null)
                    {
                        s.subtitlePos = pendingPos; pendingPos = null;
                        host.settingsDirty = true; pendingSave = true;
                    }
                    if (pendingSignalMode != null)
                    {
                        s.signalMode = pendingSignalMode; pendingSignalMode = null;
                        host.settingsDirty = true; pendingSave = true;
                    }
                }
                if (tab >= AllTabs.Length) tab = TabGeneral;
                int nt = GUILayout.SelectionGrid(tab, AllTabs, 3);
                if (nt != tab) pendingTab = nt;
                GUILayout.Space(4f);
                // no horizontal scrollbar: nothing in a tab may be wider than the window, or the value at the right of a
                // slider would be pushed out of sight
                scrolls[tab] = GUILayout.BeginScrollView(scrolls[tab], false, false, GUIStyle.none, GUI.skin.verticalScrollbar,
                                                         GUILayout.Height(Math.Min(460f, Screen.height * 0.6f)));
                GUILayout.BeginVertical();
                switch (tab)
                {
                    case TabGeneral: DrawGeneral(s); break;
                    case TabSound: DrawSound(s); break;
                    case TabCrew: DrawCrew(s); break;
                    case TabProbes: DrawProbes(s); break;
                    case TabSubtitles: DrawSubtitles(s); break;
                    case TabMods: DrawMods(s); break;
                    case TabContracts: DrawContracts(s); break;
                    case TabAdvanced: DrawAdvanced(s); break;
                    default: DrawDebug(s); break;
                }
                GUILayout.EndVertical();
                GUILayout.EndScrollView();
                if (GUILayout.Button("Close"))
                {
                    if (button != null) button.SetFalse(true);
                    else OnFalse();
                }
            }
            catch (Exception e) { Log.Exception("SettingsWindow", e); }
            UpdateTypingLock();
            GUI.DragWindow();
        }

        // ------------------------------------------------ tab contents

        private void RuntimeTest(ChatterDirector d, Func<ChatterDirector, string> test, string what)
        {
            try { runtimeTestStatus = d != null ? test(d) : "no director"; }
            catch (Exception e) { runtimeTestStatus = "error: " + e.Message; Log.Exception(what, e); }
        }

        private void DrawGeneral(Settings s)
        {
            s.enabled = Toggle(s.enabled, "Enabled");
            s.muted = Toggle(s.muted, muteLabel);

            Header("Chatter");
            bool pack = RuntimeVoice.EnglishPackInstalled;
            bool wasEnglish = s.englishVoice;
            GUI.enabled = pack;
            s.englishVoice = Toggle(s.englishVoice, "Speak English instead of loñapsE");
            GUI.enabled = true;
            if (s.englishVoice != wasEnglish) RuntimeVoice.SetLanguage(RuntimeVoice.EnglishActive(s.englishVoice));
            Hint(!pack
                 ? "The kerbals speak loñapsE, the Kerbal language. Install Lonapse - English Voices (CKAN or GitHub) to hear them in English."
                 : s.englishVoice
                 ? "The kerbals and Mission Control say the subtitle text with English voices. Switching loads every voice again. The radio is quiet for a moment and the game audio can crackle briefly while they load."
                 : "The kerbals speak loñapsE, the Kerbal language. The subtitles show what they say. Switching loads every voice again. The radio is quiet for a moment and the game audio can crackle briefly while they load.");
            s.radioEnabled = Toggle(s.radioEnabled, "Radio with Mission Control");
            s.intercomEnabled = Toggle(s.intercomEnabled, "Intercom between kerbals");
            s.beepsEnabled = Toggle(s.beepsEnabled, "Telemetry beeps");
            s.warpChatter = Toggle(s.warpChatter, "Chatter during time warp");
            Hint("Calm talk goes on in time warp. Events wait until the warp ends. With the runtime voice Mission Control also talks about the warp.");
            s.evaGroup = Toggle(s.evaGroup, "Nearby kerbals join the radio (EVA, other ships)");
            Hint("On EVA, other kerbals on EVA within 150 m talk with Mission Control too. Kerbals in other vessels within 2.3 km (a kerbal outside, a lander) talk with the crew over the radio, also without a link to Mission Control.");
            s.rateMultiplier = Mathf.Round(Row("Radio amount", s.rateMultiplier, 0.25f, 4f, s.rateMultiplier, "0.0#'x'") * 20f) / 20f;
            Hint("How often the crew and Mission Control talk. 2x is twice as often.");
            Tuning tu = s.tuning;
            float checkGap = Mathf.Round(Row("MC check-in gap", tu.stationMcMin, 15f, 180f, tu.stationMcMin, "0' s'"));
            if (checkGap != tu.stationMcMin || checkGap != tu.stationMcMax)
            {
                tu.stationMcMin = tu.stationMcMax = checkGap;
                host.settingsDirty = true;
                if (host.director != null) host.director.ResetStationCheckTimer();
            }
            Hint("Time between Mission Control check-ins at stations and bases. The new wait starts when you change this.");
            // TUNING/intercomInterval in seconds, shown in minutes
            float g = Row("Intercom gap", tu.intercomInterval, 30f, 900f, tu.intercomInterval / 60f, "0.#' min'");
            tu.intercomInterval = Mathf.Round(g / 10f) * 10f;
            Hint("Average time between two crew chats on a calm flight. Stress makes it shorter.");
            if (s.warpChatter)
            {
                s.tuning.warpRateGain = Mathf.Round(Slider("Warp: more talk per 10x", s.tuning.warpRateGain, 0f, 2f, "0.00") * 20f) / 20f;
                s.tuning.warpPitchGain = Mathf.Round(Slider("Warp: faster voices per 10x", s.tuning.warpPitchGain, 0f, 0.2f, "0.00") * 100f) / 100f;
                Hint("The faster the warp, the more the crew talks and the faster they sound. 0 turns it off.");
            }

            Header("Launch countdown");
            GUILayout.BeginHorizontal();
            bool onPad = FlightGlobals.ActiveVessel != null && FlightGlobals.ActiveVessel.situation == Vessel.Situations.PRELAUNCH;
            bool running = host.countdown != null && host.countdown.Running;
            GUI.enabled = host.countdown != null && (running || onPad);
            if (GUILayout.Button(running ? "Stop" : "Start", GUILayout.Width(70f)))
            {
                if (running) host.countdown.Stop();
                else host.countdown.Start(FlightGlobals.ActiveVessel);
            }
            GUI.enabled = true;
            GUILayout.Label(capturing ? "Press a key" : "Key: " + host.CountdownKeyText);
            if (GUILayout.Button(capturing ? "Cancel" : "Change", GUILayout.Width(70f))) capturing = !capturing;
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Count", GUILayout.Width(60f));
            int dir = Choice(s.countdownDown ? 1 : 0, CountDirections);
            GUILayout.EndHorizontal();
            if ((dir == 1) != s.countdownDown) { s.countdownDown = dir == 1; host.settingsDirty = true; pendingSave = true; }
            Hint("Up: 1 to 10, the Lonapse way. Down: from 10 to 1, like a real launch. Both end with liftoff.");
            s.countdownAutoStage = Toggle(s.countdownAutoStage, "Stage on liftoff");
        }

        private void DrawSound(Settings s)
        {
            s.masterVolume = Volume("Master", s.masterVolume, 1f);
            s.controlVolume = Volume("Mission Control", s.controlVolume);
            s.crewVolume = Volume("Crew", s.crewVolume);
            s.intercomVolume = Volume("Intercom", s.intercomVolume);
            s.calloutVolume = Volume("Callouts", s.calloutVolume, 2f);
            s.screamVolume = Volume("Screams and gasps", s.screamVolume, 2f);
            s.beepVolume = Volume("Probe beeps", s.beepVolume, 2f);
            s.sfxVolume = Volume("Sound effects", s.sfxVolume);
            s.blackoutStaticVolume = Volume("Blackout static", s.blackoutStaticVolume, 1f);
            s.evaRadioVolume = Volume("EVA radio", s.evaRadioVolume);
            Hint("Master and blackout static run from silent to 100%. Other volume sliders can boost above their old maximum.");

            Header("Cockpit warnings");
            s.cockpitWarnings = Toggle(s.cockpitWarnings, "Cockpit warnings in planes");
            s.heightCallouts = Toggle(s.heightCallouts, "Read out the height while landing");
            if (s.heightCallouts || s.readNumbers) s.heightsInFeet = Toggle(s.heightsInFeet, "Heights and distances in feet");
            s.warningsIvaOnly = Toggle(s.warningsIvaOnly, "Only in IVA");
            s.warningVolume = Volume("Cockpit warnings", s.warningVolume);
            if (GUILayout.Button("Open the folder for your own warning sounds")) CockpitWarnings.OpenCustomFolder();
            Hint("Pull up, stall, terrain, sinking, wheels, bank angle and traffic. Your own sounds replace ours after a restart of KSP.");

            Header("Crew voice mixer");
            Tuning tu = s.tuning;
            tu.genderPitchMale = Mathf.Round(Row("Male pitch", tu.genderPitchMale, 0.8f, 1.3f, tu.genderPitchMale, "0.00'x'") * 100f) / 100f;
            tu.genderPitchFemale = Mathf.Round(Row("Female pitch", tu.genderPitchFemale, 0.8f, 1.3f, tu.genderPitchFemale, "0.00'x'") * 100f) / 100f;
            Hint("Each Kerbal keeps their own voice. Male and female pitches have separate starting points.");
            tu.crewPlaybackSpeed = Mathf.Round(Row("Playback speed", tu.crewPlaybackSpeed, 0.75f, 1.25f, tu.crewPlaybackSpeed, "0.00'x'") * 100f) / 100f;
            Hint("Changes speaking speed and pitch together. Use the pitch sliders to balance the result.");
            tu.crewStressSemitones = Mathf.Round(Row("Stress pitch", tu.crewStressSemitones, 0f, 6f, tu.crewStressSemitones, "0.0' st'") * 10f) / 10f;
            tu.crewPitchMax = Mathf.Round(Row("Pitch ceiling", tu.crewPitchMax, DcMath.CrewSpreadMax, 1.6f, tu.crewPitchMax, "0.00'x'") * 100f) / 100f;
            Hint("Stress pitch raises a voice under stress, up to the pitch ceiling. The gender sliders and the speed come on top.");
            tu.crewLpCalm = Mathf.Round(Row("Radio brightness", tu.crewLpCalm, 1800f, 8000f, tu.crewLpCalm, "0' Hz'") / 100f) * 100f;
            tu.crewGritMix = Mathf.Round(Row("Stress grit", tu.crewGritMix, 0f, 2f, tu.crewGritMix * 100f, "0'%'" ) * 20f) / 20f;
            tu.crewWobbleMix = Mathf.Round(Row("Voice wobble", tu.crewWobbleMix, 0f, 2f, tu.crewWobbleMix * 100f, "0'%'" ) * 20f) / 20f;
            s.voiceCompressor = Toggle(s.voiceCompressor, "Voice compression");
            s.voiceBoostDb = Mathf.Round(Row("Voice boost", s.voiceBoostDb, 0f, 12f, s.voiceBoostDb, "0' dB'"));
            Hint("Grit and wobble follow stress and G forces. Compression evens out loud and quiet speech.");

            Header("Effects");
            s.radioStatic = Volume("Radio static", s.radioStatic);
            Hint("Volume of all radio hiss, bursts and crackle, for the crew and Mission Control. 0% silences it.");
            s.intercomRadioFx = Toggle(s.intercomRadioFx, "Radio sound effects on the intercom");
            Hint("Crew-to-crew chats sound like the radio instead of a voice in the cabin.");
            s.rogerBeep = Toggle(s.rogerBeep, "Roger beep");
            s.masterAlarm = Toggle(s.masterAlarm, "Master alarm at very high stress");
            s.dockingSfx = Toggle(s.dockingSfx, "Airlock sounds on dock and undock");
            s.soiSfx = Toggle(s.soiSfx, "Ping when entering a new sphere of influence");
            s.hatchSfx = Toggle(s.hatchSfx, "Hatch sounds on EVA exit and boarding");
            s.flagSfx = Toggle(s.flagSfx, "Sound when a flag is planted");
            s.jetpackSfx = Toggle(s.jetpackSfx, "Sound when the EVA jetpack is switched on or off");
            s.thudSfx = Toggle(s.thudSfx, "Thud when a kerbal lands hard or falls on EVA");
            s.footstepSfx = Toggle(s.footstepSfx, "Footsteps on EVA");
            s.jetpackLoopSfx = Toggle(s.jetpackLoopSfx, "Thruster hiss while the EVA jetpack is firing");
            s.evaBreathing = Toggle(s.evaBreathing, "Helmet breathing on EVA");
            s.cabinSfx = Toggle(s.cabinSfx, "Cabin sound in IVA");
            Hint("Fans and hum in IVA, with a cabin rattle while the engines thrust. When the batteries run flat the fans power down.");
            Header("Sound effect volumes");
            s.hatchVolume = Volume("Hatch", s.hatchVolume);
            s.dockingVolume = Volume("Airlock (dock and undock)", s.dockingVolume);
            s.jetpackVolume = Volume("Jetpack (switch and thrusters)", s.jetpackVolume);
            s.breathVolume = Volume("Helmet breathing", s.breathVolume);
            s.cabinVolume = Volume("Cabin fan noise (IVA)", s.cabinVolume);
            s.cabinThrustVolume = Volume("Cabin thrust noise (IVA)", s.cabinThrustVolume);
            s.cabinSeparationVolume = Volume("Cabin separation noise (IVA)", s.cabinSeparationVolume);
            s.thudVolume = Volume("Ground thud (EVA)", s.thudVolume);
            s.footstepVolume = Volume("Footsteps (EVA)", s.footstepVolume);
            Hint("80% is the normal loudness. Above 80% the effect is boosted, and loud hits can distort a little.");
        }

        private void DrawCrew(Settings s)
        {
            Header("Radio");
            s.throttleCallouts = Toggle(s.throttleCallouts, "Throttle callouts");
            s.planChatter = Toggle(s.planChatter, "Maneuver node talk");
            s.fuelTalk = Toggle(s.fuelTalk, "Talk about refueling and moving fuel");
            s.groundTalk = Toggle(s.groundTalk, "Talk after landing on and leaving a planet or moon");
            s.towerRadio = Toggle(s.towerRadio, "Airfield towers talk to planes");
            s.takeoffCalls = Toggle(s.takeoffCalls, "Takeoff calls (V1, rotate) and launch calls (checklist, Mach 1, max Q)");
            s.readNumbers = Toggle(s.readNumbers, "Crew callouts");
            if (s.readNumbers)
            {
                s.readLanding = Toggle(s.readLanding, "  Landing (height, speed, fuel)");
                s.readDocking = Toggle(s.readDocking, "  Docking (distance, speed)");
                s.readBurns = Toggle(s.readBurns, "  Burns and orbit");
                s.readEntry = Toggle(s.readEntry, "  Atmospheric entry");
                s.readEva = Toggle(s.readEva, "  EVA (distance, jetpack)");
                s.readScience = Toggle(s.readScience, "  Science");
                Hint("With two kerbals aboard one flies and the other reads. A kerbal alone or a probe hears it from Mission Control. Needs the runtime voice.");
            }
            s.lightDelay = Toggle(s.lightDelay, "Light delay");
            if (s.lightDelay)
            {
                Tuning tu = s.tuning;
                tu.lightDelayMax = Row("Longest light delay", tu.lightDelayMax, 1f, DcMath.LightDelayCeiling, tu.lightDelayMax, "0' s'");
                Hint("Far from Kerbin, Mission Control answers later. The longest wait is near the outer planets, Duna gets about 80% of it and the Mun under 10%. You hear a faint hiss while the call travels, and far out the talk keeps to shorter exchanges.");
            }
            else Hint("Off: Mission Control answers right away, wherever you are.");

            Header("Runtime voice");
            s.runtimeVoice = true;
            {
                string why = RuntimeVoice.Missing("mc");
                Hint(why != null ? "Not available: " + why
                     : "All dialogue is spoken at runtime. Piper and the bundled voices are required (Windows or Linux).");
            }
            s.runtimeReports = Toggle(s.runtimeReports, "Mission Control reports with numbers");
            Hint("Now and then: orbit, altitude, speed, fuel or the mission day, read out with the real values.");
            s.runtimeScience = Toggle(s.runtimeScience, "Science points and contract funds");
            Hint("After a science reaction or a finished contract, Mission Control says the numbers.");

            Header("Action group voicelines");
            s.actionVoicelines = Toggle(s.actionVoicelines, "A voiceline when an action group fires");
            Hint("Abort, Gear, Lights, Brakes, RCS, SAS and Custom 1 to 10. Set the lines of a craft up in the VAB or SPH, with the Lonapse button there.");
            s.actionVoiceDefaults = Toggle(s.actionVoiceDefaults, "Built-in lines on craft without their own");
            Hint("A craft you never set up calls out Abort, Gear and Lights with the built-in lines.");
            s.actionVoiceCooldown = Row("Quiet time per action group", s.actionVoiceCooldown, 1f, 30f, s.actionVoiceCooldown, "0.0' s'");

            Header("Mission Control reacts to");
            s.eventSoi = Toggle(s.eventSoi, "A new sphere of influence");
            s.eventScience = Toggle(s.eventScience, "Science");
            s.eventPartLoss = Toggle(s.eventPartLoss, "Lost parts");
            s.eventPower = Toggle(s.eventPower, "Low power");
            s.eventSignal = Toggle(s.eventSignal, "Lost and regained signal");
            s.eventCrewLoss = Toggle(s.eventCrewLoss, "A lost kerbal");
            s.eventVesselLoss = Toggle(s.eventVesselLoss, "A crashed probe");

            Header("Kerbals");
            s.personalityEffects = Toggle(s.personalityEffects, "Personality");
            s.screams = Toggle(s.screams, "Screams and gasps");
            s.faceExpressions = Toggle(s.faceExpressions, "Facial expressions");
            s.headTurn = Toggle(s.headTurn, "Turn to the speaker");
            s.armFlail = Toggle(s.armFlail, "Flail the arms while screaming");
            s.eyelids = Toggle(s.eyelids, "Eyelids: blinks and reactions of the eyes");
            if (s.eyelids) s.eyelashes = Toggle(s.eyelashes, "Eyelashes");

            Header("EVA");
            s.evaRadio = Toggle(s.evaRadio, "Suit radio");
            s.evaRelay = Toggle(s.evaRelay, "Relay through a nearby ship");
        }

        private void DrawProbes(Settings s)
        {
            Tuning tu = s.tuning;
            // every control is always drawn, so Layout and Repaint see the same control count
            s.probeMode = Toggle(s.probeMode, "Probe mode");
            s.probePetTalk = Toggle(s.probePetTalk, "Mission Control talks to the probe");
            s.probeHail = Toggle(s.probeHail, "Probe calls Mission Control");
            s.probeSleep = Toggle(s.probeSleep, "Sleepy on low power");
            float h = Row("Call gap", tu.hailInterval, 60f, 600f, tu.hailInterval / 60f, "0.#' min'");
            tu.hailInterval = Mathf.Round(h / 10f) * 10f;
            Hint("Average time between two calls from the probe to Mission Control.");

            Header("Reactions");
            s.probeCallouts = Toggle(s.probeCallouts, "Staging, chutes and throttle");
            s.probePlanTalk = Toggle(s.probePlanTalk, "Maneuver nodes");
            s.probeStressTalk = Toggle(s.probeStressTalk, "Stress");
            s.probeMilestones = Toggle(s.probeMilestones, "Milestones");
            s.probeRover = Toggle(s.probeRover, "Rover driving");
            s.probeTransmit = Toggle(s.probeTransmit, "Sending science");
            s.probeSayAgain = Toggle(s.probeSayAgain, "\"Say again?\" on a weak signal");

            Header("With crew aboard");
            s.probeCrewChats = Toggle(s.probeCrewChats, "Probe talks with the crew");
            Hint("A crewed vessel with a probe core: the probe beeps in the cabin and the crew answers. Uses the intercom, so the intercom must be on.");

            DrawProbeVoice(s);
        }

        // ------------------------------------------------ probe voice

        private int previewMood;
        private string voiceStatus = "";
        private string newVoiceName = "";
        private const string NameField = "lonapse_voice_name", NewNameField = "lonapse_new_voice";
        private const string TypeLockId = "Lonapse_typing";
        private bool typingLock;

        /// <summary>While a name field has the keyboard or a new hotkey is picked, the game gets no keys (no staging on
        /// space, no hotkeys).</summary>
        private void UpdateTypingLock()
        {
            if (tab != TabGeneral) capturing = false;   // the Cancel button is out of sight there
            string f = GUI.GetNameOfFocusedControl();
            bool typing = visible && (capturing || f == NameField || f == NewNameField || (f != null && f.StartsWith(ContractField, StringComparison.Ordinal)));
            if (typing == typingLock) return;
            try
            {
                if (typing) InputLockManager.SetControlLock(ControlTypes.All, TypeLockId);
                else InputLockManager.RemoveControlLock(TypeLockId);
                typingLock = typing;
            }
            catch (Exception e) { Log.Exception("SettingsWindow.TypingLock", e); }
        }

        /// <summary>
        /// Voice of the active probe: pick another voice for its core part, change the sound, try it.
        /// Every control is always drawn (disabled without a probe), so Layout and Repaint see the same controls.
        /// </summary>
        private void DrawProbeVoice(Settings s)
        {
            Header("Voice");
            ProbeVoiceSpec v = host.probeVoice;
            string part = host.probeVoicePart;
            bool have = v != null && !string.IsNullOrEmpty(part);
            ProbeVoiceRegistry reg = host.probeVoices;

            string status = !have ? "No probe core on this vessel."
                : PartTitle(part) + ": voice " + v.Name + " (" + WhyText(host.probeVoiceWhy, reg.SourceOf(v.Name)) + ")";
            // a pick of the player's own wins over a mod's ModuleLonapse: say what Default would give
            if (have && host.probeVoiceWhy == ProbeVoicePick.Why.Player && host.probeDefaultVoice != null)
                status += ". Default: " + host.probeDefaultVoice + " (" + WhyText(host.probeDefaultWhy, reg.SourceOf(host.probeDefaultVoice)) + ")";
            GUILayout.Label(status);
            GUI.enabled = have;
            GUILayout.BeginHorizontal();
            GUILayout.Label("Voice", GUILayout.Width(60f));
            if (GUILayout.Button("<", GUILayout.Width(26f)) && have) AssignVoice(s, part, reg.Cycle(v.Name, -1));
            GUILayout.Label(have ? v.Name : "-", valueStyle);
            if (GUILayout.Button(">", GUILayout.Width(26f)) && have) AssignVoice(s, part, reg.Cycle(v.Name, 1));
            bool assigned = have && s.probeParts.ContainsKey(ProbeCores.Normalise(part));
            GUI.enabled = assigned;
            if (GUILayout.Button("Default", GUILayout.Width(64f)) && assigned) AssignVoice(s, part, null);
            GUI.enabled = have;
            GUILayout.EndHorizontal();
            Hint("The voice for every probe core of this part. Default: the voice the part or its mod gives it.");

            GUILayout.BeginHorizontal();
            GUILayout.Label("Name", GUILayout.Width(60f));
            GUI.SetNextControlName(NameField);
            // the raw name, so the field can be cleared while typing. An unknown core shows its part title.
            // A part with a ModuleLonapse displayName keeps that name: the field shows it and cannot change it.
            bool partNamed = have && !string.IsNullOrEmpty(host.probeModuleName);
            string shownName = !have ? "" : partNamed || host.probeVoiceWhy == ProbeVoicePick.Why.Generic ? host.ProbeDisplayName : (v.DisplayName ?? "");
            GUI.enabled = have && !partNamed;
            string typedName = GUILayout.TextField(shownName, 32);
            GUI.enabled = have;
            GUILayout.EndHorizontal();
            if (have && !partNamed && typedName != shownName) EditVoice(s).DisplayName = typedName;
            Hint(partNamed ? "The name in the subtitles. This part sets its own name."
                           : "The name in the subtitles. Empty: the name of the part.");

            double hz = have ? v.BaseHz : 940.0;
            // only a moved slider edits: a value off the 10 Hz or 5 % grid (from a CFG) stays as it is until then
            float rh = Row("Pitch", (float)hz, (float)ProbeVoiceSpec.MinHz, (float)ProbeVoiceSpec.MaxHz, Mathf.Round((float)hz), "0' Hz'");
            if (have && rh != (float)hz) EditVoice(s).BaseHz = Mathf.Round(rh / 10f) * 10f;
            double gl = have ? v.Glide : 0.0;
            float rg = Row("Glide", (float)gl, 0f, 1f, Mathf.Round((float)gl * 100f), "0'%'");
            if (have && rg != (float)gl) EditVoice(s).Glide = Mathf.Round(rg * 20f) / 20f;
            // extras
            double sp = have ? v.Speed : 1.0;
            float rs = Row("Speed", (float)sp, (float)ProbeVoiceSpec.MinSpeed, (float)ProbeVoiceSpec.MaxSpeed, (float)sp, "0.0#'x'");
            if (have && rs != (float)sp) EditVoice(s).Speed = Mathf.Round(rs * 20f) / 20f;
            double jp = have ? v.Spread : 1.0;
            float rj = Row("Note jumps", (float)jp, (float)ProbeVoiceSpec.MinSpread, (float)ProbeVoiceSpec.MaxSpread, (float)jp, "0.0#'x'");
            if (have && rj != (float)jp) EditVoice(s).Spread = Mathf.Round(rj * 20f) / 20f;
            double vb = have ? v.Vibrato : 0.0;
            float rv = Row("Vibrato", (float)vb, 0f, (float)ProbeVoiceSpec.MaxVibrato, Mathf.Round((float)vb * 100f), "0'%'");
            if (have && rv != (float)vb) EditVoice(s).Vibrato = Mathf.Round(rv * 20f) / 20f;
            double bz = have ? v.Buzz : 0.0;
            float rb = Row("Grit", (float)bz, 0f, (float)ProbeVoiceSpec.MaxBuzz, Mathf.Round((float)bz * 100f), "0'%'");
            if (have && rb != (float)bz) EditVoice(s).Buzz = Mathf.Round(rb * 20f) / 20f;
            Hint("Speed: how fast the notes go. Note jumps: how far the pitch jumps between notes. Vibrato: a wobble on every note. Grit: a rough, buzzing edge.");

            GUILayout.BeginHorizontal();
            GUILayout.Label("Wave", GUILayout.Width(60f));
            int wd = StepButton(have ? v.Wave : "-");
            if (wd != 0 && have) EditVoice(s).Wave = Step(ProbeVoiceSpec.Waves, v.Wave, wd);
            GUILayout.Label("Rhythm", GUILayout.Width(52f));
            int rd = StepButton(have ? v.Rhythm : "-");
            if (rd != 0 && have) EditVoice(s).Rhythm = Step(ProbeVoiceSpec.Rhythms, v.Rhythm, rd);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Lines of", GUILayout.Width(60f));
            int ld = StepButton(have ? ProbeCores.DisplayName(v.Lines) + " (" + v.Lines + ")" : "-");
            if (ld != 0 && have) EditVoice(s).Lines = Step(ProbeCores.LinesKeys(), v.Lines, ld);
            GUILayout.EndHorizontal();
            Hint("Wave and rhythm shape the sound, glide slides from note to note. Lines of: whose phrase table lines the probe gets.");
            GUILayout.Label(have && v.Moods.Count > 0 ? "Own moods (from a config): " + string.Join(", ", new List<string>(v.Moods.Keys).ToArray())
                                                      : "Moods: stock patterns");   // always drawn

            GUILayout.BeginHorizontal();
            int md = StepButton(ProbeCores.Moods[previewMood % ProbeCores.Moods.Length]);
            if (md != 0) previewMood = ((previewMood + md) % ProbeCores.Moods.Length + ProbeCores.Moods.Length) % ProbeCores.Moods.Length;
            if (GUILayout.Button("Play", GUILayout.Width(60f)) && have && host.director != null)
            {
                try { voiceStatus = host.director.PreviewProbeVoice(v, ProbeCores.Moods[previewMood % ProbeCores.Moods.Length]); }
                catch (Exception e) { voiceStatus = "error: " + e.Message; Log.Exception("PreviewProbeVoice", e); }
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUI.SetNextControlName(NewNameField);
            newVoiceName = GUILayout.TextField(newVoiceName ?? "", 32);
            if (GUILayout.Button("New voice", GUILayout.Width(80f)) && have)
            {
                string key = VoiceKey(newVoiceName);
                if (key.Length == 0) key = VoiceKey(PartTitle(part));
                if (key.Length == 0 || reg.Get(key) != null) key = reg.FreeName(key.Length == 0 ? "custom" : key + "_");
                ProbeVoiceSpec copy = v.Clone(key);
                string shown = (newVoiceName ?? "").Trim();
                copy.DisplayName = shown.Length > 0 ? shown : PartTitle(part);
                s.probeVoices.Add(copy);
                host.RebuildProbeVoices();
                AssignVoice(s, part, copy.Name);
                voiceStatus = "Made " + copy.Name + " (\"" + copy.DisplayName + "\") for this part";
                newVoiceName = "";
                GUI.FocusControl(null);
            }
            GUILayout.EndHorizontal();
            Hint("Type a name and press New voice for a copy of this voice that only this part uses. Without a name it is named after the part.");
            GUILayout.BeginHorizontal();
            bool own = have && s.SettingsVoice(v.Name) != null;
            GUI.enabled = own;
            bool onlyMine = own && !reg.IsStockName(v.Name) && !ConfigHas(v.Name);
            if (GUILayout.Button(onlyMine ? "Delete voice" : "Reset voice") && own)
                ResetVoice(s, v.Name);
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.Label(string.IsNullOrEmpty(voiceStatus) ? " " : voiceStatus);   // always drawn
            Hint("A change to a stock or mod voice is saved in your settings and changes every probe with that voice. New voice makes a copy for this part only. Reset voice brings back the original.");
        }

        private static string PartTitle(string partName) { return LonapseAddon.PartTitle(partName); }

        /// <summary>Internal voice name from what the player typed: lower case, a-z 0-9 and _, at most 24 characters.</summary>
        private static string VoiceKey(string typed)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char ch in (typed ?? "").Trim().ToLowerInvariant())
            {
                if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9')) sb.Append(ch);
                else if ((ch == ' ' || ch == '_' || ch == '-') && sb.Length > 0 && sb[sb.Length - 1] != '_') sb.Append('_');
                if (sb.Length >= 24) break;
            }
            return sb.ToString().Trim('_');
        }

        private static string WhyText(ProbeVoicePick.Why why, ProbeVoiceSource src)
        {
            string w;
            switch (why)
            {
                case ProbeVoicePick.Why.Player: w = "your pick"; break;
                case ProbeVoicePick.Why.Module: w = "from the part"; break;
                case ProbeVoicePick.Why.StockPart: w = "stock"; break;
                default: w = "unknown core, generic"; break;
            }
            if (src == ProbeVoiceSource.Settings) w += ", changed";
            else if (src == ProbeVoiceSource.Config) w += ", mod voice";
            return w;
        }

        private bool ConfigHas(string name)
        {
            // a settings voice that replaces a GameData voice is reset, not deleted
            foreach (ProbeVoiceSpec c in host.ConfigVoices) if (c.Name == name) return true;
            return false;
        }

        /// <summary>The voice of this part (null: back to the default). Saved at once.</summary>
        private void AssignVoice(Settings s, string part, string voice)
        {
            string key = ProbeCores.Normalise(part);
            if (voice == null) s.probeParts.Remove(key);
            else s.probeParts[key] = voice;
            host.RefreshProbeVoice();
            host.settingsDirty = true;
            pendingSave = true;
            voiceStatus = voice == null ? "Default voice for this part" : "Voice " + voice + " for this part";
        }

        /// <summary>
        /// The settings copy of the active voice, made on the first change. The registry is rebuilt so the probe uses
        /// the copy. The caller changes one value on the copy.
        /// </summary>
        private ProbeVoiceSpec EditVoice(Settings s)
        {
            ProbeVoiceSpec v = host.probeVoice;
            if (host.probeVoiceWhy == ProbeVoicePick.Why.Generic && !string.IsNullOrEmpty(host.probeVoicePart))
            {
                // a core Lonapse does not know shares the generic voice with every other unknown core: the first
                // change gives this part a voice of its own, named after the part, so the others stay as they are
                string title = PartTitle(host.probeVoicePart);
                string key = VoiceKey(title);
                if (key.Length == 0 || host.probeVoices.Get(key) != null) key = host.probeVoices.FreeName(key.Length == 0 ? "custom" : key + "_");
                ProbeVoiceSpec mine = v.Clone(key);
                mine.DisplayName = title;
                s.probeVoices.Add(mine);
                host.RebuildProbeVoices();
                AssignVoice(s, host.probeVoicePart, key);
                host.probeVoice = mine;
                host.probeVoiceWhy = ProbeVoicePick.Why.Player;
                voiceStatus = "Made " + key + " for this part";
                return mine;
            }
            ProbeVoiceSpec own = s.SettingsVoice(v.Name);
            if (own == null)
            {
                own = v.Clone(v.Name);
                s.probeVoices.Add(own);
                host.RebuildProbeVoices();
                host.probeVoice = own;   // the new pick on the next frame gives the same object
            }
            host.settingsDirty = true;
            pendingSave = true;
            return own;
        }

        private void ResetVoice(Settings s, string name)
        {
            s.probeVoices.RemoveAll(x => x.Name == name);
            host.RebuildProbeVoices();
            if (host.probeVoices.Get(name) == null)
            {
                // a voice only the settings had: parts that used it go back to their default
                var drop = new List<string>();
                foreach (var kv in s.probeParts) if (kv.Value == name) drop.Add(kv.Key);
                foreach (string k in drop) s.probeParts.Remove(k);
                voiceStatus = "Deleted " + name;
            }
            else voiceStatus = "Reset " + name;
            host.RefreshProbeVoice();
            host.settingsDirty = true;
            pendingSave = true;
        }

        private void DrawSubtitles(Settings s)
        {
            s.subtitles = Toggle(s.subtitles, "Show subtitles");
            GUI.enabled = s.subtitles;
            s.subtitleSpeaker = Toggle(s.subtitleSpeaker, "Speaker name");
            s.subtitleAvoidHud = Toggle(s.subtitleAvoidHud, "Avoid stock flight UI");
            s.subtitleColors = Toggle(s.subtitleColors, "Colour per speaker");

            GUILayout.BeginHorizontal();
            GUILayout.Label("Position", GUILayout.Width(NameWidth));
            int pd = StepButton(SubtitleLayout.PresetCaption(pendingPos ?? s.subtitlePos));
            if (pd != 0) pendingPos = SubtitleLayout.StepPreset(pendingPos ?? s.subtitlePos, pd);
            GUILayout.EndHorizontal();
            if (s.subtitlePos == SubtitleLayout.Custom)
            {
                s.subtitleX = Mathf.Round(Row("Horizontal", s.subtitleX, 0f, 1f, Mathf.Round(s.subtitleX * 100f), "0'%'") * 100f) / 100f;
                s.subtitleY = Mathf.Round(Row("Vertical", s.subtitleY, 0f, 1f, Mathf.Round(s.subtitleY * 100f), "0'%'") * 100f) / 100f;
            }

            s.subtitleSize = Mathf.Round(Row("Text size", s.subtitleSize, 0.7f, 1.6f, Mathf.Round(s.subtitleSize * 100f), "0'%'") * 20f) / 20f;
            s.subtitleWidth = Mathf.Round(Row("Width", s.subtitleWidth, SubtitleLayout.MinWidthScale, SubtitleLayout.MaxWidthScale,
                                              Mathf.Round(s.subtitleWidth * 100f), "0'%'") * 20f) / 20f;
            Hint("Width of the subtitle box. It never covers the navball, the portraits or the staging list, so it can stop growing.");
            s.subtitleOpacity = Mathf.Round(Row("Background", s.subtitleOpacity, 0f, 1f, Mathf.Round(s.subtitleOpacity * 100f), "0'%'") * 20f) / 20f;
            int max = (int)Math.Round(Row("Lines", s.subtitleMaxEntries, 1f, Settings.SubtitleMaxEntriesCap, Mathf.Round(s.subtitleMaxEntries), "0"));
            if (max < 1) max = 1;
            if (max > Settings.SubtitleMaxEntriesCap) max = Settings.SubtitleMaxEntriesCap;
            s.subtitleMaxEntries = max;
            s.subtitleHold = Mathf.Round(Row("Stay on screen", s.subtitleHold, 0f, SubtitleLayout.MaxHold, s.subtitleHold, "0.0' s'") * 10f) / 10f;
            Hint("Background: how dark the box behind the text is. Lines: how many subtitles show at once. Stay on screen: how long a subtitle stays after its line is spoken.");

            GUILayout.Space(6f);
            if (GUILayout.Button("Preview") && host.subtitles != null)
            {
                host.subtitles.settings = s;
                host.subtitles.ShowTest(FirstCrewName());
            }
            GUI.enabled = true;
        }

        /// <summary>Options most players never touch.</summary>
        private void DrawAdvanced(Settings s)
        {
            Tuning tu = s.tuning;
            ChatterDirector d = host.director;

            Header("Sound");
            s.landingTones = Toggle(s.landingTones, "Landing and splashdown tones");
            s.stageTone = Toggle(s.stageTone, "Stage tone");
            s.weakSignalVolume = Volume("Weak signal noise", s.weakSignalVolume);
            Hint("Extra static, crackle and grit on Mission Control when the signal gets weak. 0% keeps a weak signal clean.");
            s.signalDropouts = Toggle(s.signalDropouts, "Dropouts on a weak signal");
            Hint("Mission Control lines cut out for a moment when the signal is weak.");

            Header("Signal");
            GUILayout.BeginHorizontal();
            string[] modes = { "auto", "off", "fixed" };
            string shownMode = pendingSignalMode ?? s.signalMode;
            for (int i = 0; i < modes.Length; i++)
            {
                bool on = GUILayout.Toggle(shownMode == modes[i], modes[i], GUI.skin.button);
                // applied on the next Layout event: "fixed" adds a slider, the control count must not change mid-event
                if (on && shownMode != modes[i]) pendingSignalMode = modes[i];
            }
            GUILayout.EndHorizontal();
            if (s.signalMode == "fixed") s.signalFixed = Volume("Fixed signal", s.signalFixed, 1f);
            Hint("auto: the signal comes from CommNet or RemoteTech. off: always a perfect signal. fixed: the signal stays at the level you set.");

            Header("Timing");
            // calm gap: TUNING/tQuiet, the mean interval at stress 0 before the rate multiplier
            float q = Row("Calm radio gap", tu.tQuiet, 20f, 600f, Mathf.Round(tu.tQuiet), "0' s'");
            tu.tQuiet = Mathf.Round(q / 5f) * 5f;
            Hint("Average time between radio transmissions on a calm flight, before Radio amount. Stress makes it shorter.");
            tu.probeRateFactor = Mathf.Round(Row("Probe talk gap", tu.probeRateFactor, 0.5f, 4f, tu.probeRateFactor, "0.0#'x'") * 20f) / 20f;
            Hint("The radio gap is this many times longer on a probe. 2x means half as much talk.");
            tu.probeCrewShare = Mathf.Round(Volume("Probe and crew chats", tu.probeCrewShare, 1f) * 20f) / 20f;
            Hint("With 2 or more crew and a probe core: the share of intercom chats where the probe joins in.");
            GUILayout.Label(d != null ? "Radio gap now: " + Label("radio now", Mathf.Round(d.currentInterval), "0' s'") : "Radio gap now: -");
            if (d != null)
            {
                float next = d.IntercomTimeToNext;
                GUILayout.Label(next < 0f ? "Next intercom: not now" : "Next intercom in " + Label("intercom next", Mathf.Round(next), "0' s'"));
            }
            else GUILayout.Label("Next intercom: -");

            Header("Line choice");
            tu.traitPreference = Mathf.Round(Row("Fit the job", tu.traitPreference, 0f, 1f, Mathf.Round(tu.traitPreference * 100f), "0'%'") * 20f) / 20f;
            tu.personaPreference = Mathf.Round(Row("Fit the character", tu.personaPreference, 0f, 1f, Mathf.Round(tu.personaPreference * 100f), "0'%'") * 20f) / 20f;
            Hint("Fit the job: chance that a kerbal says a line for their job (pilot, engineer, scientist). Fit the character: chance of a line for their personality (brave, dim, badass). Higher values make lines repeat sooner.");

            Header("Probe");
            tu.probeDrowsyFrac = Mathf.Round(Row("Drowsy below", tu.probeDrowsyFrac, 0f, 0.5f, Mathf.Round(tu.probeDrowsyFrac * 100f), "0'%'") * 100f) / 100f;
            tu.probeSleepFrac = Mathf.Round(Row("Asleep below", tu.probeSleepFrac, 0f, 0.2f, Mathf.Round(tu.probeSleepFrac * 100f), "0'%'") * 100f) / 100f;
            if (tu.probeSleepFrac > tu.probeDrowsyFrac) tu.probeSleepFrac = tu.probeDrowsyFrac;
            Hint("Electric charge left (of the full battery) where the probe gets drowsy and then falls asleep. Needs \"Sleepy on low power\".");
            // ProbeRules.BeepPitch never goes above 1.25x, so a higher maximum would do nothing
            float shownPitch = Math.Min(tu.probeBeepPitchMax, 1.25f);
            float np = Mathf.Round(Row("Max beep pitch", shownPitch, 1f, 1.25f, shownPitch, "0.0#'x'") * 20f) / 20f;
            if (np != shownPitch) tu.probeBeepPitchMax = np;   // only a moved slider writes, the saved default stays as it is
            Hint("Stressed probes beep higher. This is the highest pitch they reach.");

            GUILayout.Space(8f);
            if (GUILayout.Button("Reset timing to defaults")) host.ResetTuning();
        }

        private static string FirstCrewName()
        {
            try
            {
                Vessel v = FlightGlobals.ActiveVessel;
                if (v == null) return null;
                List<ProtoCrewMember> crew = v.GetVesselCrew();
                return crew != null && crew.Count > 0 && crew[0] != null ? crew[0].name : null;
            }
            catch (Exception) { return null; }
        }

        /// <summary>Mods tab: the other mods that ship lines for Lonapse (GameData/&lt;Mod&gt;/Lonapse), a toggle per
        /// mod, and the tools for modders: reload the lines, test an event, the last mod events.</summary>
        // ------------------------------------------------ contracts

        private const string ContractField = "lonapse_contract_";
        /// <summary>The text in each contract's two fields (finished, fails), by ContractGuid, until it is saved.</summary>
        private readonly Dictionary<Guid, string[]> contractDrafts = new Dictionary<Guid, string[]>();
        /// <summary>Why the last Save of a contract did not save, by ContractGuid.</summary>
        private readonly Dictionary<Guid, string> contractProblems = new Dictionary<Guid, string>();
        /// <summary>The active contracts, read on the Layout event so Layout and Repaint draw the same controls.</summary>
        private readonly List<Contracts.Contract> shownContracts = new List<Contracts.Contract>();
        private float contractsPruned = -1f;
        /// <summary>The text in the two fields for every contract until it is saved, null when nothing changed.</summary>
        private string[] everyDraft;
        private string everyProblem;

        /// <summary>The player's own line per active contract: Mission Control says it when the contract is finished.</summary>
        private void DrawContracts(Settings s)
        {
            LonapseContractLines store = LonapseContractLines.Current;
            if (Event.current.type == EventType.Layout)
            {
                shownContracts.Clear();
                if (Contracts.ContractSystem.Instance != null)
                    foreach (Contracts.Contract c in Contracts.ContractSystem.Instance.Contracts)
                        if (c != null && c.ContractState == Contracts.Contract.State.Active) shownContracts.Add(c);
                // lines of contracts that ended outside a flight (or were cancelled) are forgotten, now and then. Not with
                // an empty list: the contracts of a game that is still loading would take every line with them
                if (store != null && shownContracts.Count > 0 && Time.realtimeSinceStartup - contractsPruned > 10f)
                {
                    contractsPruned = Time.realtimeSinceStartup;
                    var active = new List<Guid>();
                    foreach (Contracts.Contract c in shownContracts) active.Add(c.ContractGuid);
                    store.Prune(active);
                }
            }
            if (store == null)
            {
                Header("Your lines for contracts");
                s.askContractLine = Toggle(s.askContractLine, "Ask for a line when I accept a contract in Mission Control");
                Hint("Not available in this game.");
                return;
            }
            DrawEveryContract(store);
            Header("Lines for one contract");
            Hint("Type what Mission Control says when a contract is finished or fails, in English. Lonapse makes the loñapsE itself. "
                 + "<funds>, <science> and <rep> say the funds, science and reputation it pays, in a failed line what it costs. "
                 + "<vessel> is your vessel. These lines are saved with this game and go when their contract ends.");
            s.askContractLine = Toggle(s.askContractLine, "Ask for a line when I accept a contract in Mission Control");
            if (shownContracts.Count == 0) { Hint("No active contracts."); return; }
            bool hasEvery = store.GetEvery().Length > 0 || store.GetEvery(true).Length > 0;
            foreach (Contracts.Contract c in shownContracts)
            {
                Guid g = c.ContractGuid;
                string[] saved = { store.Get(g), store.Get(g, true) };
                string[] draft;
                if (!contractDrafts.TryGetValue(g, out draft)) draft = (string[])saved.Clone();
                GUILayout.Label(c.Title ?? c.GetType().Name, headerStyle);
                string[] typed = new string[2];
                for (int k = 0; k < 2; k++)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(k == 0 ? "Finished" : "Fails", GUILayout.Width(60f));
                    GUI.SetNextControlName(ContractField + g.ToString("N") + k);
                    typed[k] = GUILayout.TextField(draft[k] ?? "", 200);
                    GUILayout.EndHorizontal();
                }
                if (typed[0] != draft[0] || typed[1] != draft[1]) contractDrafts[g] = typed;
                bool changed = typed[0] != saved[0] || typed[1] != saved[1];
                GUILayout.BeginHorizontal();
                GUI.enabled = changed;
                if (GUILayout.Button("Save"))
                {
                    string bad = ContractLines.Problem(typed[0], false, c.FundsCompletion, c.ScienceCompletion, c.ReputationCompletion);
                    if (bad != null) bad = "Finished: " + bad;
                    else
                    {
                        bad = ContractLines.Problem(typed[1], true, c.FundsFailure, 0, c.ReputationFailure);
                        if (bad != null) bad = "Fails: " + bad;
                    }
                    if (bad != null) contractProblems[g] = bad;
                    else
                    {
                        contractProblems.Remove(g);
                        store.Set(g, typed[0], typed[1]);
                        contractDrafts.Remove(g);
                        GUI.FocusControl(null);
                    }
                }
                GUI.enabled = !changed && saved[0].Length > 0;
                if (GUILayout.Button("Test"))
                {
                    host.director.RuntimeContract(true, c.FundsCompletion, c.ScienceCompletion, c.ReputationCompletion, ContractIdentity.Keys(c));
                    try { ScreenMessages.PostScreenMessage("Lonapse: Mission Control says the line of " + c.Title, 3f); } catch (Exception) { }
                }
                GUI.enabled = !changed && saved[1].Length > 0;
                if (GUILayout.Button("Test fail"))
                {
                    host.director.RuntimeContract(false, Math.Abs(c.FundsFailure), 0, Math.Abs(c.ReputationFailure), ContractIdentity.Keys(c));
                    try { ScreenMessages.PostScreenMessage("Lonapse: Mission Control says the failed line of " + c.Title + " (only a test)", 3f); } catch (Exception) { }
                }
                GUI.enabled = saved[0].Length > 0 || saved[1].Length > 0;
                if (GUILayout.Button("Clear"))
                {
                    contractProblems.Remove(g);
                    store.Set(g, "", "");
                    contractDrafts.Remove(g);
                    GUI.FocusControl(null);
                }
                GUI.enabled = true;
                GUILayout.EndHorizontal();
                string pack = RuntimeLines.RegisteredContract(PhraseClips.runtimeTemplates, ContractIdentity.PackKeys(c));
                string problem;
                if (contractProblems.TryGetValue(g, out problem)) GUILayout.Label(problem, problemStyle);
                if (saved[0].Length > 0 || saved[1].Length > 0)
                    Hint(pack != null ? "Saved. Your lines play instead of the lines this contract already has."
                         : hasEvery ? "Saved. These play instead of your lines for every contract." : "Saved.");
                else if (pack != null)
                    Hint(hasEvery && store.EveryFirst ? "This contract has lines from a contract pack or mod. Your lines for every contract play instead."
                         : "This contract has lines from a contract pack or mod.");
                else if (hasEvery) Hint("Your lines for every contract play here.");
            }
        }

        /// <summary>The player's two lines for every contract. A line the player gave one contract plays instead, and
        /// unless the player lets these beat them, the lines of contract packs and mods. Saved with this game, they stay
        /// when contracts end.</summary>
        private void DrawEveryContract(LonapseContractLines store)
        {
            Header("Lines for every contract");
            Hint("Mission Control says these when any contract is finished or fails. A line you give one contract below plays instead. "
                 + "<funds>, <science> and <rep> say what the contract pays, in a failed line what it costs. A contract that doesn't pay it says 0. "
                 + "The lines are saved with this game.");
            string[] saved = { store.GetEvery(), store.GetEvery(true) };
            string[] draft = everyDraft ?? (string[])saved.Clone();
            string[] typed = new string[2];
            for (int k = 0; k < 2; k++)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(k == 0 ? "Finished" : "Fails", GUILayout.Width(60f));
                GUI.SetNextControlName(ContractField + "every" + k);
                typed[k] = GUILayout.TextField(draft[k] ?? "", 200);
                GUILayout.EndHorizontal();
            }
            if (typed[0] != draft[0] || typed[1] != draft[1]) everyDraft = typed;
            bool changed = typed[0] != saved[0] || typed[1] != saved[1];
            GUILayout.BeginHorizontal();
            GUI.enabled = changed;
            if (GUILayout.Button("Save"))
            {
                string bad = ContractLines.ProblemForEvery(typed[0], false);
                if (bad != null) bad = "Finished: " + bad;
                else
                {
                    bad = ContractLines.ProblemForEvery(typed[1], true);
                    if (bad != null) bad = "Fails: " + bad;
                }
                everyProblem = bad;
                if (bad == null)
                {
                    store.SetEvery(typed[0], typed[1]);
                    everyDraft = null;
                    GUI.FocusControl(null);
                }
            }
            // a test with made up rewards, so a line with <funds>, <science> or <rep> can be heard too
            var keys = new List<string> { ContractLines.EveryContract };
            GUI.enabled = !changed && saved[0].Length > 0;
            if (GUILayout.Button("Test"))
            {
                host.director.RuntimeContract(true, ExampleFunds, ExampleScience, ExampleRep, keys);
                try { ScreenMessages.PostScreenMessage("Lonapse: Mission Control says your line for every contract, with made up rewards", 3f); } catch (Exception) { }
            }
            GUI.enabled = !changed && saved[1].Length > 0;
            if (GUILayout.Button("Test fail"))
            {
                host.director.RuntimeContract(false, ExampleFunds, 0, ExampleRep, keys);
                try { ScreenMessages.PostScreenMessage("Lonapse: Mission Control says your failed line for every contract, with made up costs", 3f); } catch (Exception) { }
            }
            GUI.enabled = saved[0].Length > 0 || saved[1].Length > 0;
            if (GUILayout.Button("Clear"))
            {
                everyProblem = null;
                store.SetEvery("", "");
                everyDraft = null;
                GUI.FocusControl(null);
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            if (everyProblem != null) GUILayout.Label(everyProblem, problemStyle);
            store.EveryFirst = Toggle(store.EveryFirst, "Also play these instead of the lines of contract packs and mods");
        }

        /// <summary>The player's contract lines for the Debug tab: how many contracts have their own, and the lines for
        /// every contract.</summary>
        private static string ContractLinesStatus()
        {
            LonapseContractLines store = LonapseContractLines.Current;
            if (store == null) return "not available in this game";
            return store.Count + " contract(s) with your own lines, every contract: finished "
                 + (store.GetEvery().Length > 0 ? "yes" : "no") + ", fails " + (store.GetEvery(true).Length > 0 ? "yes" : "no");
        }

        private const double ExampleFunds = 25000, ExampleScience = 10, ExampleRep = 8;

        private void DrawMods(Settings s)
        {
            ChatterDirector d = host.director;
            Header("Mods with lines for Lonapse");
            if (PhraseClips.modTemplateCounts.Count == 0)
                Hint("No other mod ships lines for Lonapse. A mod puts them in GameData/<Mod>/Lonapse/*.tsv (docs/API.md).");
            else
            {
                bool changed = false;
                if (PhraseClips.modTemplateCounts.Count > 5)
                {
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button("All on")) { PhraseClips.mutedMods.Clear(); changed = true; }
                    if (GUILayout.Button("All off"))
                    {
                        foreach (var kv in PhraseClips.modTemplateCounts) PhraseClips.mutedMods.Add(kv.Key);
                        changed = true;
                    }
                    GUILayout.EndHorizontal();
                }
                foreach (var kv in PhraseClips.modTemplateCounts)
                {
                    bool on = !PhraseClips.mutedMods.Contains(kv.Key);
                    bool non = Toggle(on, kv.Key + " (" + kv.Value + " lines" + (PhraseClips.compatMods.Contains(kv.Key) ? ", by Lonapse" : "") + ")");
                    if (non == on) continue;
                    if (non) PhraseClips.mutedMods.Remove(kv.Key); else PhraseClips.mutedMods.Add(kv.Key);
                    changed = true;
                }
                if (changed)
                {
                    PhraseClips.ApplyModMutes();
                    s.mutedMods = PhraseClips.MutedModsValue();
                    host.settingsDirty = true; pendingSave = true;
                }
                Hint("Off: Lonapse never plays the lines that mod ships, and ignores its events.");
            }

            Header("For modders");
            if (GUILayout.Button(s.modTools ? "Hide the tools for modders" : "Show the tools for modders"))
                pendingModTools = s.modTools ? 0 : 1;
            if (!s.modTools) return;
            if (GUILayout.Button("Reload lines (Lonapse and mods)"))
            {
                try { modTestStatus = PhraseClips.ReloadRuntimeTemplates(); }
                catch (Exception e) { modTestStatus = "reload error: " + e.Message; Log.Exception("ReloadRuntimeTemplates", e); }
                // the event list follows at the next Layout pass (changing it now breaks the IMGUI layout)
            }
            Hint("Reads every line file again, so an edited file works without a restart. Bad rows go to KSP.log.");
            if (modEventIds == null || Event.current.type == EventType.Layout)
                modEventIds = ModEvents.Ids(PhraseClips.runtimeTemplates).ToArray();
            if (modEventIds.Length > 0)
            {
                if (modTestEvent == null || Array.IndexOf(modEventIds, modTestEvent) < 0) modTestEvent = modEventIds[0];
                modTestEvent = Cycle("Event", modTestEvent, modEventIds);
            }
            else GUILayout.Label("No mod events loaded.");
            if (GUILayout.Button("Test mod event") && d != null && modEventIds.Length > 0)
            {
                try { modTestStatus = d.TestModEvent(modTestEvent); }
                catch (Exception e) { modTestStatus = "error: " + e.Message; Log.Exception("TestModEvent", e); }
            }
            GUILayout.Label(string.IsNullOrEmpty(modTestStatus) ? " " : modTestStatus);
            Header("Last mod events");
            GUILayout.Label(d != null && d.modLog.Count > 0 ? string.Join("\n", d.modLog.ToArray()) : "No mod events yet.");
        }

        private void DrawDebug(Settings s)
        {
            Tuning tu = s.tuning;
            ChatterDirector d = host.director;

            s.showDebug = Toggle(s.showDebug, "Debug overlay");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Test exchange")) host.TestExchange();
            if (GUILayout.Button("Dump kerbal bones"))
            {
                string r = KerbalDump.Run();
                try { ScreenMessages.PostScreenMessage("Lonapse: " + r, 6f); } catch (Exception) { }
            }
            GUILayout.EndHorizontal();
            GUILayout.Label("Lonapse " + LonapseAddon.Version + ": " + PhraseClips.status);
            GUILayout.Label("Contract lines: " + ContractLinesStatus());
            GUILayout.BeginHorizontal();
            GUILayout.Label("Line memory: " + LonapseAddon.LineMemory.Count + " scenes heard");
            if (GUILayout.Button("Forget", GUILayout.Width(70f))) { LonapseAddon.LineMemory.Clear(); LonapseAddon.SaveLineMemory(); }
            GUILayout.EndHorizontal();

            // --- talking mouths ---
            Header("Mouth");
            bool anim = Toggle(s.mouthAnimation, "Mouth animation");
            if (anim != s.mouthAnimation) { s.mouthAnimation = anim; if (host.mouth != null) host.mouth.Invalidate(); }
            s.mouthDebug = Toggle(s.mouthDebug, "Mouth debug");
            GUILayout.Label("Status: " + (host.mouth != null ? (host.mouth.Status ?? "") : "no mouth driver"));
            if (host.mouth != null) GUILayout.Label(host.mouth.PortraitStatus ?? "");
            bool refresh = Toggle(tu.portraitRefresh >= 0.5f, "Portraits: render again after the pose (end of frame)");
            tu.portraitRefresh = refresh ? 1f : 0f;
            if (host.portraits != null) GUILayout.Label(host.portraits.Status);
            bool alt = Toggle(tu.mouthPortraitAlternate >= 0.5f, "Portraits: wide/closed per portrait frame");
            tu.mouthPortraitAlternate = alt ? 1f : 0f;
            if (GUILayout.Button("Test mouth (3 s)") && host.mouth != null) host.mouth.TestMouth(3f);
            GUILayout.Label("Everybody aboard, with face and head:");
            GUILayout.BeginHorizontal();
            foreach (Scream kind in new[] { Scream.Yelp, Scream.Spin, Scream.Fall, Scream.Impact, Scream.Gasp, Scream.Whimper })
                if (GUILayout.Button(kind.ToString()) && host.director != null) Log.Info("Test " + kind + ": " + host.director.TestScream(kind));
            GUILayout.EndHorizontal();
            GUILayout.Label("Hinge axis:");
            int axis = Choice((int)Math.Round(tu.mouthAxis), AxisNames);
            if (axis != (int)Math.Round(tu.mouthAxis)) { tu.mouthAxis = axis; pendingSave = true; }
            bool inv = Toggle(tu.mouthInvert >= 0.5f, "Invert jaw direction");
            tu.mouthInvert = inv ? 1f : 0f;
            tu.mouthOpenDeg = Mathf.Round(Slider("Mouth open degrees", tu.mouthOpenDeg, 0f, 45f, "0") * 2f) / 2f;
            tu.mouthLead = Mathf.Round(Slider("Mouth lead seconds", tu.mouthLead, 0f, 0.3f, "0.00") * 100f) / 100f;

            // --- faces and head turn (axis and sign are not verified offline: tune them live) ---
            Header("Faces and head turn");
            GUILayout.Label("Head turn axis:");
            int hax = Choice((int)Math.Round(tu.headTurnAxis), AxisNames);
            if (hax != (int)Math.Round(tu.headTurnAxis)) { tu.headTurnAxis = hax; host.settingsDirty = true; pendingSave = true; }
            bool hinv = Toggle(tu.headTurnInvert >= 0.5f, "Invert head turn direction");
            tu.headTurnInvert = hinv ? 1f : 0f;
            tu.headTurnMaxDeg = Mathf.Round(Slider("Head turn max degrees", tu.headTurnMaxDeg, 0f, 60f, "0"));
            tu.headTurnSpeed = Mathf.Round(Slider("Head turn speed", tu.headTurnSpeed, 0.1f, 30f, "0.0") * 10f) / 10f;
            tu.headNodDeg = Mathf.Round(Slider("Head nod degrees", tu.headNodDeg, 0f, 15f, "0.0") * 2f) / 2f;
            bool ninv = Toggle(tu.headNodInvert >= 0.5f, "Invert head nod direction");
            tu.headNodInvert = ninv ? 1f : 0f;
            tu.faceWeight = Mathf.Round(Slider("Face expression weight", tu.faceWeight, 0f, 1f, "0.00") * 20f) / 20f;
            bool flip = Toggle(tu.faceExpressionSign < 0f, "Flip expression sign (grin vs fear)");
            tu.faceExpressionSign = flip ? -1f : 1f;

            // --- eyelids ---
            Header("Eyelids");
            GUILayout.Label(host.face != null ? host.face.LidStatus : "no face driver");
            if (GUILayout.Button("Test every pose (40 s)") && host.face != null) host.face.TestLids();
            tu.lidCalm = Mathf.Round(Slider("Resting lids", tu.lidCalm, 0f, 1f, "0.00") * 20f) / 20f;
            if (host.face != null)
            {
                bool hold = GUILayout.Toggle(host.face.lidForce >= 0f, "Hold the lids at a fixed position");
                float at = Mathf.Max(0f, host.face.lidForce);
                GUILayout.Label("Closed: " + at.ToString("0.00"));
                at = GUILayout.HorizontalSlider(at, 0f, 1f);
                host.face.lidForce = hold ? at : -1f;

                Header("Emotions");
                GUILayout.Label(host.face.EmotionStatus);
                if (GUILayout.Button("Test every emotion (40 s)")) host.face.TestEmotions();
                host.face.emotionHold = (Emotion)Array.IndexOf(Emotions.Names, Cycle("Hold", Emotions.Name(host.face.emotionHold), Emotions.Names));
                host.face.emotionTestHears = GUILayout.Toggle(host.face.emotionTestHears, "Show the test like a listener");
                host.face.moodTest = Cycle("Something happens", host.face.moodTest, MoodTable.Events);
                if (GUILayout.Button("Let it happen now")) host.face.Happened(host.face.moodTest);
            }
            tu.emotionStrength = Mathf.Round(Slider("Emotion strength", tu.emotionStrength, 0f, 1.5f, "0.00") * 20f) / 20f;
            tu.moodStrength = Mathf.Round(Slider("Mood strength", tu.moodStrength, 0f, 1f, "0.00") * 20f) / 20f;

            Header("Flight log");
            GUILayout.Label(host.flightLog != null ? host.flightLog.Status : "no flight log");
            s.flightLogWindow = Toggle(s.flightLogWindow, "Show the flight log window (also at the Space Center)");

            // --- phrase test ---
            Header("Phrase test");
            testEvent = Cycle("Event", testEvent, TestEvents);
            testPhase = Cycle("Phase", testPhase, TestPhases);
            testCause = Cycle("Cause", testCause, TestCauses);
            testBody = Cycle("Body", testBody, TestBodies);
            testTopic = Cycle("Topic", testTopic, TestTopics);
            // not a setting: GUILayout.Toggle, so nothing is saved. Drawn without a director too (same controls in Layout and Repaint)
            bool slotOnly = GUILayout.Toggle(d != null && d.debugSlotsOnly, "Only scenes with slots (experimental)");
            if (d != null) d.debugSlotsOnly = slotOnly;
            if (GUILayout.Button("Play random line"))
            {
                if (d == null) testStatus = "no director";
                else
                {
                    try { testStatus = d.DebugPlayRandom(testEvent, testPhase, testCause, testBody, testTopic) ?? ""; }
                    catch (Exception e) { testStatus = "error: " + e.Message; Log.Exception("DebugPlayRandom", e); }
                }
            }
            GUILayout.Label(string.IsNullOrEmpty(testStatus) ? " " : testStatus);   // always drawn: keeps the control count stable
            GUILayout.Label("Runtime lines: " + (d != null ? d.RuntimeStats : "-"));
            if (GUILayout.Button("Test MC report"))
            {
                try { runtimeTestStatus = d != null ? d.DebugRuntimeReport() : "no director"; }
                catch (Exception e) { runtimeTestStatus = "error: " + e.Message; Log.Exception("DebugRuntimeReport", e); }
            }
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Test chat")) RuntimeTest(d, x => x.DebugRuntimeChat(), "DebugRuntimeChat");
            if (GUILayout.Button("Test reply")) RuntimeTest(d, x => x.DebugRuntimeReply(), "DebugRuntimeReply");
            if (GUILayout.Button("Test warp line")) RuntimeTest(d, x => x.DebugWarpLine(), "DebugWarpLine");
            if (GUILayout.Button("Test sunrise")) RuntimeTest(d, x => x.DebugSunrise(), "DebugSunrise");
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            // the experiment of the Topic above, a random one when it is not a science topic
            if (GUILayout.Button("Test science talk")) RuntimeTest(d, x => x.DebugScienceTalk(testTopic), "DebugScienceTalk");
            // not a setting: drawn without a director too (same controls in Layout and Repaint)
            bool special = GUILayout.Toggle(d != null && d.debugTalkSpecial, "Only talks that fit now");
            if (d != null) d.debugTalkSpecial = special;
            GUILayout.EndHorizontal();
            if (GUILayout.Button("Test science batch (3 experiments at once)")) RuntimeTest(d, x => x.DebugScienceBatch(), "DebugScienceBatch");
            GUILayout.Label(string.IsNullOrEmpty(runtimeTestStatus) ? " " : runtimeTestStatus);   // always drawn: keeps the control count stable

            GUILayout.Label("Current phase: " + (d != null ? (d.CurrentPhase ?? "-") : "-"));
            if (d != null)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Force phase", GUILayout.Width(80f));
                int fd = StepButton(d.forcePhase ?? "auto");
                if (fd != 0)
                {
                    int i = Array.IndexOf(ForcePhases, d.forcePhase);
                    if (i < 0) i = 0;
                    d.forcePhase = ForcePhases[((i + fd) % ForcePhases.Length + ForcePhases.Length) % ForcePhases.Length];
                }
                GUILayout.EndHorizontal();
            }

            Header("Clips per folder (have / target)");
            for (int i = 0; i < folderLines.Length; i++)
                GUILayout.Label(folderLines[i], folderLow[i] ? lowStyle : okStyle);
        }
    }
}
