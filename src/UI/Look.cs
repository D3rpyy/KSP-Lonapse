// The look of the Lonapse windows: one skin for all of them, with solid panels so the text stays readable over a bright
// planet, and the few styles the skin has no place for. The textures are drawn here, so there are no image files to ship.
using System;
using UnityEngine;

namespace Lonapse
{
    internal static class Look
    {
        public static readonly Color Text = new Color(0.91f, 0.93f, 0.95f);
        public static readonly Color Soft = new Color(0.68f, 0.73f, 0.79f);
        public static readonly Color Accent = new Color(0.95f, 0.78f, 0.35f);
        public static readonly Color Bad = new Color(1f, 0.54f, 0.48f);
        private static readonly Color Dark = new Color(0.08f, 0.09f, 0.11f);
        private static readonly Color Edge = new Color(0.33f, 0.38f, 0.45f);

        private static GUISkin skin, before;
        private static Texture2D probe;   // gone when Unity threw our textures away, then everything is made again

        /// <summary>A group of options, the title of one, the title of a page, the small grey text, a warning, a value at
        /// the right of a row, a value between two arrows, a button of the page list, and the bar with the explanation.</summary>
        public static GUIStyle Card, Header, Title, Hint, Problem, Value, Picked, Page, Help, Fold, Off;

        /// <summary>Our skin from here on. Call it at the start of OnGUI, and End when the windows are drawn.</summary>
        public static void Begin()
        {
            before = GUI.skin;
            if (skin == null || probe == null) Build();
            GUI.skin = skin;
        }

        public static void End() { GUI.skin = before; }

        private static void Build()
        {
            skin = UnityEngine.Object.Instantiate(GUI.skin);
            skin.hideFlags = HideFlags.HideAndDontSave;

            Texture2D button = Panel(new Color(0.23f, 0.27f, 0.32f), Edge), buttonOver = Panel(new Color(0.30f, 0.35f, 0.42f), Edge),
                      buttonDown = Panel(new Color(0.17f, 0.20f, 0.24f), Edge), chosen = Panel(Accent, Accent),
                      field = Panel(new Color(0.07f, 0.08f, 0.10f), Edge), fieldOn = Panel(new Color(0.07f, 0.08f, 0.10f), Accent),
                      window = Panel(new Color(0.10f, 0.115f, 0.14f, 0.98f), Edge), card = Panel(new Color(0.155f, 0.18f, 0.215f), new Color(0.155f, 0.18f, 0.215f)),
                      over = Panel(new Color(0.19f, 0.22f, 0.265f), new Color(0.19f, 0.22f, 0.265f)), thumb = Panel(new Color(0.40f, 0.46f, 0.54f), new Color(0.40f, 0.46f, 0.54f));
            probe = button;

            GUIStyle s = skin.window;
            Paint(s, window, window, window, window, Accent, Accent);
            s.border = Even(7); s.padding = new RectOffset(12, 12, 32, 12); s.overflow = Even(0);
            s.fontSize = 14; s.fontStyle = FontStyle.Bold; s.alignment = TextAnchor.UpperLeft; s.contentOffset = new Vector2(2f, -24f);

            s = skin.label;
            s.fontSize = 13; s.normal.textColor = Text; s.wordWrap = true;

            s = skin.button;
            Paint(s, button, buttonOver, buttonDown, chosen, Text, Dark);
            s.border = Even(7); s.padding = new RectOffset(6, 6, 4, 4); s.overflow = Even(0); s.fontSize = 13;

            s = skin.toggle;
            Texture2D box = Box(false, Edge), boxOver = Box(false, Soft), tick = Box(true, Accent);
            Paint(s, box, boxOver, boxOver, tick, Text, Text);
            // the picture is a box with an empty column and row behind it. Only those stretch.
            s.border = new RectOffset(BoxSize, 0, BoxSize, 0); s.padding = new RectOffset(BoxSize + 7, 4, 2, 3); s.overflow = Even(0);
            s.contentOffset = Vector2.zero; s.fontSize = 13; s.wordWrap = true;

            s = skin.textField;
            Paint(s, field, field, field, field, Text, Text);
            s.focused.background = s.onFocused.background = fieldOn;
            s.focused.textColor = s.onFocused.textColor = Text;
            s.border = Even(7); s.padding = new RectOffset(6, 6, 4, 4); s.overflow = Even(0); s.fontSize = 13;

            s = skin.box;
            Paint(s, card, card, card, card, Text, Text);
            s.border = Even(7);

            Texture2D line = Draw(8, 14, (x, y) => Mix(new Color(0.36f, 0.42f, 0.49f), 2.5f - Math.Abs(y - 7f)));
            s = skin.horizontalSlider;
            Paint(s, line, line, line, line, Text, Text);
            s.border = new RectOffset(2, 2, 0, 0); s.padding = Even(0); s.overflow = Even(0); s.fixedHeight = 14f;
            s = skin.horizontalSliderThumb;
            Texture2D knob = Knob(Accent), knobOver = Knob(new Color(1f, 0.88f, 0.55f));
            Paint(s, knob, knobOver, knobOver, knob, Text, Text);
            s.border = Even(0); s.padding = Even(0); s.overflow = Even(0); s.fixedWidth = 14f; s.fixedHeight = 14f;

            s = skin.verticalScrollbar;
            Paint(s, null, null, null, null, Text, Text);
            s.fixedWidth = 10f;
            s = skin.verticalScrollbarThumb;
            Paint(s, thumb, thumb, thumb, thumb, Text, Text);
            s.border = Even(7); s.overflow = Even(0); s.fixedWidth = 10f;

            Card = new GUIStyle(skin.box) { padding = new RectOffset(10, 10, 7, 9), margin = new RectOffset(0, 4, 0, 8), alignment = TextAnchor.UpperLeft };
            Header = new GUIStyle(skin.label) { fontSize = 14, fontStyle = FontStyle.Bold };
            Header.normal.textColor = Accent;
            Title = new GUIStyle(skin.label) { fontSize = 18, fontStyle = FontStyle.Bold, wordWrap = false };
            Hint = new GUIStyle(skin.label) { fontSize = 12, margin = new RectOffset(4, 4, 0, 4) };
            Hint.normal.textColor = Soft;
            Problem = new GUIStyle(Hint) { richText = false };
            Problem.normal.textColor = Bad;
            Value = new GUIStyle(skin.label) { alignment = TextAnchor.MiddleRight, wordWrap = false };
            Picked = new GUIStyle(skin.textField) { alignment = TextAnchor.MiddleCenter, wordWrap = false, clipping = TextClipping.Clip };
            Off = new GUIStyle(skin.label);
            Off.normal.textColor = new Color(0.55f, 0.58f, 0.62f);
            Help = new GUIStyle(skin.box) { fontSize = 12, wordWrap = true, alignment = TextAnchor.UpperLeft, padding = new RectOffset(10, 10, 6, 6), clipping = TextClipping.Clip };
            Help.normal.textColor = Soft;
            Page = new GUIStyle(skin.button) { alignment = TextAnchor.MiddleLeft, padding = new RectOffset(12, 6, 6, 6), margin = new RectOffset(0, 0, 0, 3), wordWrap = false };
            Paint(Page, null, over, over, chosen, Text, Dark);
            Fold = new GUIStyle(Header) { alignment = TextAnchor.MiddleLeft };
            Fold.hover.textColor = Fold.active.textColor = Text;
            Fold.hover.background = Fold.active.background = over;
            Fold.border = Even(7);
        }

        // ------------------------------------------------ drawing

        private const int BoxSize = 18;

        private static RectOffset Even(int n) { return new RectOffset(n, n, n, n); }

        private static void Paint(GUIStyle s, Texture2D normal, Texture2D hover, Texture2D active, Texture2D on, Color text, Color onText)
        {
            State(s.normal, normal, text); State(s.hover, hover, text); State(s.active, active, text); State(s.focused, normal, text);
            State(s.onNormal, on, onText); State(s.onHover, on, onText); State(s.onActive, on, onText); State(s.onFocused, on, onText);
        }

        private static void State(GUIStyleState st, Texture2D t, Color text) { st.background = t; st.textColor = text; }

        private static Color Mix(Color c, float cover) { c.a *= Mathf.Clamp01(cover); return c; }

        private static Texture2D Draw(int w, int h, Func<float, float, Color> at)
        {
            var t = new Texture2D(w, h, TextureFormat.ARGB32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++) t.SetPixel(x, y, at(x + 0.5f, y + 0.5f));
            t.Apply();
            return t;
        }

        /// <summary>How far a point is outside a square with round corners around (cx, cy), negative inside.</summary>
        private static float Outside(float x, float y, float cx, float cy, float half, float round)
        {
            float dx = Math.Abs(x - cx) - half + round, dy = Math.Abs(y - cy) - half + round;
            float ox = Math.Max(dx, 0f), oy = Math.Max(dy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(dx, dy), 0f) - round;
        }

        /// <summary>A panel with round corners and a thin edge, made to stretch.</summary>
        private static Texture2D Panel(Color fill, Color edge)
        {
            return Draw(16, 16, (x, y) =>
            {
                float d = Outside(x, y, 8f, 8f, 8f, 5f);
                return Mix(d > -1f ? edge : fill, 0.5f - d);
            });
        }

        private static Texture2D Knob(Color c)
        {
            return Draw(14, 14, (x, y) => Mix(c, 7f - Mathf.Sqrt((x - 7f) * (x - 7f) + (y - 7f) * (y - 7f))));
        }

        /// <summary>The box of a toggle, filled with a tick when it is on. The two lowest rows and the last
        /// two columns stay empty, or the edge would show in the part that stretches.</summary>
        private static Texture2D Box(bool on, Color c)
        {
            return Draw(BoxSize + 1, BoxSize + 1, (x, y) =>
            {
                float d = Outside(x, y, 9f, 10f, 8f, 4f);
                if (!on) return Mix(d > -1.5f ? c : new Color(0.07f, 0.08f, 0.10f), 0.5f - d);
                float tick = Math.Min(Along(x, y, 5f, 10f, 8f, 7f), Along(x, y, 8f, 7f, 13.2f, 13.5f));
                return Color.Lerp(Mix(c, 0.5f - d), Dark, Mathf.Clamp01(1.6f - tick));
            });
        }

        /// <summary>The distance from a point to a line from a to b.</summary>
        private static float Along(float x, float y, float ax, float ay, float bx, float by)
        {
            float dx = bx - ax, dy = by - ay, t = Mathf.Clamp01(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy));
            float ex = x - ax - t * dx, ey = y - ay - t * dy;
            return Mathf.Sqrt(ex * ex + ey * ey);
        }
    }
}
