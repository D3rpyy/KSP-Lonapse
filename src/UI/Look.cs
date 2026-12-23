// The look of the Lonapse windows: the window skin of KSP itself, like most mods have, with calmer text and dark cards so it
// stays readable over a bright planet. The pictures come from KSP, only the flat cards are drawn here.
using System;
using UnityEngine;

namespace Lonapse
{
    internal static class Look
    {
        public static readonly Color Text = new Color(0.94f, 0.95f, 0.96f);
        public static readonly Color Orange = new Color(0.95f, 0.64f, 0.23f);   // the orange of the Lonapse icon
        public static readonly Color Light = new Color(1f, 0.85f, 0.62f);       // a lighter one for values and text fields
        public static readonly Color Bad = new Color(1f, 0.62f, 0.5f);
        private static readonly Color Dim = new Color(0.62f, 0.65f, 0.69f);

        private static GUISkin skin, before;
        private static Texture2D probe;   // gone when Unity threw our textures away, then everything is made again
        private static Texture2D ledOff, ledOn;
        private static GUIStyle switchStyle;
        private static readonly GUIContent content = new GUIContent();

        /// <summary>A group of options, the title of one, the title of a page, the smaller text, a warning, a value at
        /// the right of a row, a value between two arrows, a button of the page list, the bar with the explanation, the
        /// title of a card that opens and closes, and a line that is switched off.</summary>
        public static GUIStyle Card, Header, Title, Hint, Problem, Value, Picked, Page, Help, Fold, Off;

        /// <summary>Our skin from here on. Call it at the start of OnGUI, and End when the windows are drawn.</summary>
        public static void Begin()
        {
            before = GUI.skin;
            if (skin == null || probe == null) Build();
            GUI.skin = skin;
        }

        public static void End() { GUI.skin = before; }

        /// <summary>A toggle with the LED of KSP. The one in the skin only reacts to a click on the LED itself and takes a
        /// row twice as high, here the whole row works.</summary>
        public static bool Toggle(bool on, string text, params GUILayoutOption[] options)
        {
            if (ledOff == null || ledOn == null) return GUILayout.Toggle(on, text, options);
            content.text = text;
            Rect r = GUILayoutUtility.GetRect(content, switchStyle, options);
            bool now = GUI.Toggle(r, on, content, switchStyle);
            if (Event.current.type == EventType.Repaint)
            {
                // the lamp is a third of its picture, the rest is the glow
                const float size = 44f;
                Color was = GUI.color;
                if (!GUI.enabled) GUI.color = new Color(was.r, was.g, was.b, was.a * 0.4f);
                GUI.DrawTexture(new Rect(r.x + 11f - size * 0.48f, r.y + 11f - size * 0.5f, size, size), on ? ledOn : ledOff);
                GUI.color = was;
            }
            return now;
        }

        private static void Build()
        {
            GUISkin ksp = HighLogic.Skin;
            skin = UnityEngine.Object.Instantiate(ksp != null ? ksp : GUI.skin);
            skin.hideFlags = HideFlags.HideAndDontSave;
            ledOff = ksp != null ? ksp.toggle.normal.background : null;
            ledOn = ksp != null ? ksp.toggle.hover.background : null;     // KSP shows its orange LED under the mouse, here it means on
            Texture2D card = Panel(new Color(0.07f, 0.08f, 0.10f, 0.72f)), help = Panel(new Color(0.04f, 0.045f, 0.055f, 0.95f)),
                      over = Panel(new Color(1f, 1f, 1f, 0.10f));
            probe = card;

            GUIStyle s = skin.window;
            s.padding = new RectOffset(10, 10, 30, 10);
            s.normal.textColor = s.active.textColor = s.focused.textColor = s.hover.textColor = Orange;
            s.onNormal.textColor = s.onActive.textColor = s.onFocused.textColor = s.onHover.textColor = Orange;

            s = skin.label;
            s.fontSize = 13; s.normal.textColor = Text; s.wordWrap = true;

            s = skin.button;
            // with the borders of KSP a small button like an arrow is all border
            s.border = Even(8); s.padding = new RectOffset(6, 6, 4, 5); s.margin = new RectOffset(4, 4, 3, 3);
            s.fontSize = 13; s.fontStyle = FontStyle.Normal;
            s.normal.textColor = s.hover.textColor = s.active.textColor = Color.white;
            s.onNormal.textColor = s.onHover.textColor = s.onActive.textColor = Orange;

            s = skin.textField;
            s.fontSize = 13; s.fontStyle = FontStyle.Normal; s.padding = new RectOffset(7, 5, 4, 4); s.overflow = Even(0);
            s.normal.textColor = s.hover.textColor = s.focused.textColor = s.onNormal.textColor = Light;

            // the box of KSP has green text
            s = skin.box;
            s.fontSize = 13; s.normal.textColor = Text;

            switchStyle = new GUIStyle(skin.label) { padding = new RectOffset(26, 4, 3, 3), margin = new RectOffset(0, 4, 2, 2), alignment = TextAnchor.UpperLeft, stretchWidth = true };
            switchStyle.hover.textColor = switchStyle.onHover.textColor = switchStyle.active.textColor = switchStyle.onActive.textColor = Color.white;
            switchStyle.onNormal.textColor = switchStyle.focused.textColor = switchStyle.onFocused.textColor = Text;

            Card = new GUIStyle { padding = new RectOffset(10, 10, 6, 8), margin = new RectOffset(0, 4, 0, 7), border = Even(6), stretchWidth = true };
            Card.normal.background = card;
            Header = new GUIStyle(skin.label) { fontSize = 14, fontStyle = FontStyle.Bold };
            Header.normal.textColor = Orange;
            Title = new GUIStyle(skin.label) { fontSize = 17, fontStyle = FontStyle.Bold, wordWrap = false };
            Title.normal.textColor = Color.white;
            Hint = new GUIStyle(skin.label) { fontSize = 12, margin = new RectOffset(4, 4, 0, 4) };
            Problem = new GUIStyle(Hint) { richText = false };
            Problem.normal.textColor = Bad;
            Value = new GUIStyle(skin.label) { alignment = TextAnchor.MiddleRight, wordWrap = false };
            Value.normal.textColor = Light;
            Picked = new GUIStyle(skin.textField) { alignment = TextAnchor.MiddleCenter, wordWrap = false, clipping = TextClipping.Clip };
            Off = new GUIStyle(skin.label);
            Off.normal.textColor = Dim;
            Help = new GUIStyle(skin.label) { fontSize = 13, alignment = TextAnchor.UpperLeft, padding = new RectOffset(10, 10, 6, 6), border = Even(6), clipping = TextClipping.Clip };
            Help.normal.background = help;
            Help.normal.textColor = Color.white;
            Page = new GUIStyle(skin.button) { alignment = TextAnchor.MiddleLeft, padding = new RectOffset(10, 6, 5, 6), margin = new RectOffset(0, 0, 0, 3), wordWrap = false };
            Fold = new GUIStyle(Header) { alignment = TextAnchor.MiddleLeft, border = Even(6), stretchWidth = true };
            Fold.hover.textColor = Fold.active.textColor = Color.white;
            Fold.hover.background = Fold.active.background = over;
        }

        private static RectOffset Even(int n) { return new RectOffset(n, n, n, n); }

        /// <summary>A flat panel with round corners, made to stretch.</summary>
        private static Texture2D Panel(Color fill)
        {
            const int size = 16;
            const float round = 4f, half = size / 2f;
            var t = new Texture2D(size, size, TextureFormat.ARGB32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = Math.Max(Math.Abs(x + 0.5f - half) - half + round, 0f), dy = Math.Max(Math.Abs(y + 0.5f - half) - half + round, 0f);
                    Color c = fill;
                    c.a *= Mathf.Clamp01(round + 0.5f - Mathf.Sqrt(dx * dx + dy * dy));
                    t.SetPixel(x, y, c);
                }
            t.Apply();
            return t;
        }
    }
}
