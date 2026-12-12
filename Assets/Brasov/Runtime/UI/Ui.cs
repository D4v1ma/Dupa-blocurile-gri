using System;
using System.Collections.Generic;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>
    /// The game's immediate-mode UI toolkit: a generated skin (dark glass panels, warm amber accent taken from the
    /// old town roofs), OS fonts with Romanian diacritics, resolution-independent layout (1080p reference) and
    /// widgets that work with mouse, keyboard and gamepad.
    /// </summary>
    public static class Ui
    {
        public static readonly Color Accent = new Color(0.96f, 0.69f, 0.22f);
        public static readonly Color AccentDark = new Color(0.62f, 0.38f, 0.08f);
        public static readonly Color Text = new Color(0.94f, 0.94f, 0.92f);
        public static readonly Color Dim = new Color(0.68f, 0.7f, 0.72f);
        public static readonly Color Good = new Color(0.4f, 0.85f, 0.45f);
        public static readonly Color Bad = new Color(0.95f, 0.35f, 0.3f);
        public static readonly Color PanelColor = new Color(0.07f, 0.08f, 0.1f, 0.86f);
        public static readonly Color Blue = new Color(0.35f, 0.62f, 0.95f);

        public static GUISkin Skin { get; private set; }
        public static Font Font { get; private set; }
        public static Texture2D White { get; private set; }
        public static float Scale { get; private set; } = 1f;
        public static float W => Screen.width / Scale;
        public static float H => Screen.height / Scale;
        public static float UserScale = 1f;

        static readonly Dictionary<int, GUIStyle> _labels = new Dictionary<int, GUIStyle>();

        static readonly Dictionary<int, GUIStyle> _buttons = new Dictionary<int, GUIStyle>();
        static Texture2D _panel, _button, _buttonHover, _buttonActive, _field, _round;
        static int _focus, _focusCount, _lastFocusFrame;
        static bool _submit, _left, _right;

        public static void Init()
        {
            if (Skin != null) return;
            Font = LoadFont();
            White = Tex(Color.white);
            _panel = Tex(PanelColor);
            _button = Rounded(new Color(1f, 1f, 1f, 0.09f), new Color(1f, 1f, 1f, 0.16f));
            _buttonHover = Rounded(new Color(0.96f, 0.69f, 0.22f, 0.28f), new Color(0.96f, 0.69f, 0.22f, 0.7f));
            _buttonActive = Rounded(new Color(0.96f, 0.69f, 0.22f, 0.55f), new Color(1f, 0.85f, 0.5f, 0.9f));
            _field = Rounded(new Color(0f, 0f, 0f, 0.45f), new Color(1f, 1f, 1f, 0.22f));
            _round = Circle(64);

            Skin = ScriptableObject.CreateInstance<GUISkin>();
            Skin.font = Font;
            Skin.label = new GUIStyle { font = Font, fontSize = 20, wordWrap = true, richText = true, normal = { textColor = Text } };
            Skin.button = new GUIStyle
            {
                font = Font, fontSize = 21, alignment = TextAnchor.MiddleCenter, richText = true,
                border = new RectOffset(10, 10, 10, 10), padding = new RectOffset(14, 14, 8, 8),
                normal = { background = _button, textColor = Text },
                hover = { background = _buttonHover, textColor = Color.white },
                active = { background = _buttonActive, textColor = Color.white },
                focused = { background = _buttonHover, textColor = Color.white },
                onNormal = { background = _buttonActive, textColor = Color.white },
                onHover = { background = _buttonActive, textColor = Color.white },
            };
            Skin.textField = new GUIStyle
            {
                font = Font, fontSize = 21, alignment = TextAnchor.MiddleLeft, border = new RectOffset(10, 10, 10, 10),
                padding = new RectOffset(12, 12, 6, 6), clipping = TextClipping.Clip,
                normal = { background = _field, textColor = Text }, focused = { background = _field, textColor = Color.white },
                hover = { background = _field, textColor = Text },
            };
            Skin.textArea = new GUIStyle(Skin.textField) { wordWrap = true, alignment = TextAnchor.UpperLeft };
            Skin.box = new GUIStyle { normal = { background = _panel }, border = new RectOffset(4, 4, 4, 4) };
            Skin.window = new GUIStyle(Skin.box);
            Skin.horizontalSlider = new GUIStyle { normal = { background = Tex(new Color(1f, 1f, 1f, 0.18f)) }, fixedHeight = 6, margin = new RectOffset(0, 0, 12, 12) };
            Skin.horizontalSliderThumb = new GUIStyle { normal = { background = _round }, hover = { background = _round }, active = { background = _round }, fixedWidth = 22, fixedHeight = 22, margin = new RectOffset(0, 0, -8, 0) };
            Skin.verticalScrollbar = new GUIStyle { normal = { background = Tex(new Color(1f, 1f, 1f, 0.06f)) }, fixedWidth = 10 };
            Skin.verticalScrollbarThumb = new GUIStyle { normal = { background = Tex(new Color(1f, 1f, 1f, 0.3f)) }, fixedWidth = 10 };
            Skin.verticalScrollbarUpButton = new GUIStyle();
            Skin.verticalScrollbarDownButton = new GUIStyle();
            Skin.horizontalScrollbar = new GUIStyle { fixedHeight = 0 };
            Skin.horizontalScrollbarThumb = new GUIStyle();
            Skin.horizontalScrollbarLeftButton = new GUIStyle();
            Skin.horizontalScrollbarRightButton = new GUIStyle();
            Skin.scrollView = new GUIStyle();
            Skin.toggle = new GUIStyle(Skin.label);
            Skin.settings.cursorColor = Accent;
            Skin.settings.selectionColor = new Color(0.96f, 0.69f, 0.22f, 0.4f);
        }

        static Font LoadFont()
        {
            Font f = null;
            try
            {
                f = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Helvetica Neue", "SF Pro Text", "Roboto", "Noto Sans", "Ubuntu", "DejaVu Sans", "Liberation Sans", "Arial" }, 20);
            }
            catch (Exception) { }
            if (f == null)
            {
                foreach (var n in new[] { "LegacyRuntime.ttf", "Arial.ttf" })
                {
                    try { f = Resources.GetBuiltinResource<Font>(n); } catch (Exception) { }
                    if (f != null) break;
                }
            }
            return f;
        }

        public static Texture2D Tex(Color c)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            t.SetPixels(new[] { c, c, c, c });
            t.Apply(false, true);
            return t;
        }

        static Texture2D Rounded(Color fill, Color edge)
        {
            const int s = 32, r = 9;
            var t = new Texture2D(s, s, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[s * s];
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Max(r - x - 0.5f, x + 0.5f - (s - r))), dy = Mathf.Max(0f, Mathf.Max(r - y - 0.5f, y + 0.5f - (s - r)));
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(r - d);
                    float edgeK = Mathf.Clamp01(1f - Mathf.Abs(d - (r - 1.2f)));
                    bool border = x < 1 || y < 1 || x >= s - 1 || y >= s - 1;
                    var c = Color.Lerp(fill, edge, Mathf.Max(edgeK * (d > 0 ? 1f : 0f), border ? 1f : 0f));
                    c.a *= a;
                    px[y * s + x] = c;
                }
            t.SetPixels(px);
            t.Apply(false, true);
            return t;
        }

        static Texture2D Circle(int s)
        {
            var t = new Texture2D(s, s, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[s * s];
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(s * 0.5f, s * 0.5f));
                    px[y * s + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(s * 0.5f - d));
                }
            t.SetPixels(px);
            t.Apply(false, true);
            return t;
        }

        public static Texture2D CircleTexture => _round;

        /// <summary>Call at the start of OnGUI.</summary>
        public static void Begin(InputService input)
        {
            Init();
            GUI.skin = Skin;
            Scale = Mathf.Max(0.5f, Screen.height / 1080f) * Mathf.Clamp(UserScale, 0.7f, 1.4f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(Scale, Scale, 1f));
            if (Event.current.type == EventType.Layout && Time.frameCount != _lastFocusFrame)
            {
                _lastFocusFrame = Time.frameCount;
                if (input != null)
                {
                    if (input.UiDown) _focus++;
                    if (input.UiUp) _focus--;
                    _submit = input.SubmitPressed && input.UsingGamepad;
                    _left = input.UiLeft;
                    _right = input.UiRight;
                }
                if (_focusCount > 0) _focus = (_focus % _focusCount + _focusCount) % _focusCount;
                _focusCount = 0;
            }
        }

        /// <summary>Resets keyboard/gamepad focus (when a new screen opens).</summary>
        public static void ResetFocus() { _focus = 0; }

        /// <summary>False while drawing screens under the top one: they are shown but take no input or focus.</summary>
        public static bool Interactive = true;

        /// <summary>Rect of the control that had keyboard/gamepad focus this frame (scroll views keep it visible).</summary>
        public static Rect FocusRect { get; private set; }
        public static int FocusFrame { get; private set; } = -1;

        static bool Focused(Rect r, out bool submit)
        {
            if (!Interactive) { submit = false; return false; }
            int idx = _focusCount++;
            bool f = idx == _focus && InputHasFocusDevice;
            submit = f && _submit && Event.current.type == EventType.Repaint;
            if (submit) _submit = false;
            if (f) { FocusRect = r; FocusFrame = Time.frameCount; }
            return f;
        }

        /// <summary>Scrolls <paramref name="scroll"/> so the focused control (in content coordinates) is inside a view of height <paramref name="viewH"/>.</summary>
        public static void KeepFocusVisible(ref Vector2 scroll, float viewH)
        {
            if (FocusFrame != Time.frameCount || !InputHasFocusDevice) return;
            var r = FocusRect;
            if (r.y < scroll.y) scroll.y = Mathf.Max(0f, r.y - 12f);
            else if (r.yMax > scroll.y + viewH) scroll.y = r.yMax - viewH + 12f;
        }

        static bool InputHasFocusDevice => GameRoot.I != null && GameRoot.I.Input.UsingGamepad;

        public static GUIStyle Style(int size, TextAnchor anchor = TextAnchor.UpperLeft, bool bold = false, bool wrap = true)
        {
            int key = (size << 8) | ((int)anchor << 2) | (bold ? 1 : 0) | (wrap ? 2 : 0);
            if (!_labels.TryGetValue(key, out var s))
            {
                s = new GUIStyle(Skin.label) { fontSize = size, alignment = anchor, wordWrap = wrap, fontStyle = bold ? FontStyle.Bold : FontStyle.Normal, clipping = TextClipping.Clip };
                _labels[key] = s;
            }
            return s;
        }

        public static void Label(Rect r, string text, int size = 20, TextAnchor anchor = TextAnchor.UpperLeft, Color? color = null, bool bold = false, bool wrap = true)
        {
            var s = Style(size, anchor, bold, wrap);
            var old = GUI.contentColor;
            if (color.HasValue) GUI.contentColor = color.Value;
            GUI.Label(r, text, s);
            GUI.contentColor = old;
        }

        public static void Shadowed(Rect r, string text, int size, TextAnchor anchor = TextAnchor.UpperLeft, Color? color = null, bool bold = true)
        {
            var s = Style(size, anchor, bold, false);
            var old = GUI.contentColor;
            GUI.contentColor = new Color(0f, 0f, 0f, 0.7f);
            GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), text, s);
            GUI.contentColor = color ?? Text;
            GUI.Label(r, text, s);
            GUI.contentColor = old;
        }

        public static float TextHeight(string text, int size, float width) => Style(size).CalcHeight(new GUIContent(text), width);

        public static void Panel(Rect r, float alpha = 1f)
        {
            var old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.DrawTexture(r, _panel);
            GUI.color = old;
        }

        public static void Rect(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, White);
            GUI.color = old;
        }

        public static void Frame(Rect r, Color c, float t = 2f)
        {
            Rect(new Rect(r.x, r.y, r.width, t), c);
            Rect(new Rect(r.x, r.yMax - t, r.width, t), c);
            Rect(new Rect(r.x, r.y, t, r.height), c);
            Rect(new Rect(r.xMax - t, r.y, t, r.height), c);
        }

        public static void Dot(Vector2 center, float radius, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2, radius * 2), _round);
            GUI.color = old;
        }

        public static void Bar(Rect r, float value, Color fill, Color? back = null)
        {
            Rect(r, back ?? new Color(1f, 1f, 1f, 0.12f));
            Rect(new Rect(r.x, r.y, r.width * Mathf.Clamp01(value), r.height), fill);
        }

        public static bool Button(Rect r, string text, bool selected = false, bool enabled = true, int size = 21)
        {
            bool focused = Focused(r, out bool submit);
            var old = GUI.enabled;
            GUI.enabled = enabled && old;
            var style = Skin.button;
            if (size != 21 && !_buttons.TryGetValue(size, out style))
            {
                style = new GUIStyle(Skin.button) { fontSize = size };
                _buttons[size] = style;
            }
            bool hit = GUI.Toggle(r, selected || focused, text, style) != (selected || focused);
            GUI.enabled = old;
            if (focused) Frame(r, Accent, 2f);
            bool pressed = enabled && (hit || submit);
            if (pressed) GameRoot.I?.Audio?.Click();
            return pressed;
        }

        /// <summary>A button that looks like a list row: title, optional subtitle and right-aligned value.</summary>
        public static bool Row(Rect r, string title, string subtitle = null, string value = null, bool selected = false, bool enabled = true)
        {
            bool click = Button(r, "", selected, enabled);
            float pad = 14f;
            var c = enabled ? Text : Dim;
            if (string.IsNullOrEmpty(subtitle)) Label(new Rect(r.x + pad, r.y, r.width - pad * 2, r.height), title, 20, TextAnchor.MiddleLeft, c, false, false);
            else
            {
                Label(new Rect(r.x + pad, r.y + 6, r.width - pad * 2, 26), title, 20, TextAnchor.UpperLeft, c, true, false);
                Label(new Rect(r.x + pad, r.y + 32, r.width - pad * 2 - 140, r.height - 34), subtitle, 16, TextAnchor.UpperLeft, Dim, false, true);
            }
            if (!string.IsNullOrEmpty(value)) Label(new Rect(r.x, r.y, r.width - pad, r.height), value, 19, TextAnchor.MiddleRight, Accent, true, false);
            return click;
        }

        public static bool Toggle(Rect r, string label, bool value)
        {
            bool focused = Focused(r, out bool submit);
            if (focused) Rect(r, new Color(0.96f, 0.69f, 0.22f, 0.12f));
            Label(new Rect(r.x + 8, r.y, r.width - 110, r.height), label, 20, TextAnchor.MiddleLeft, Text, false, false);
            var sw = new Rect(r.xMax - 84, r.y + r.height * 0.5f - 15, 68, 30);
            Rect(sw, value ? new Color(0.96f, 0.69f, 0.22f, 0.85f) : new Color(1f, 1f, 1f, 0.15f));
            Dot(new Vector2(value ? sw.xMax - 15 : sw.x + 15, sw.center.y), 12f, Color.white);
            if (GUI.Button(r, GUIContent.none, GUIStyle.none) || submit || (focused && (_left || _right)))
            {
                _left = _right = false;
                GameRoot.I?.Audio?.Click();
                return !value;
            }
            return value;
        }

        public static float Slider(Rect r, string label, float value, float min, float max, string shown)
        {
            bool focused = Focused(r, out _);
            if (focused) Rect(r, new Color(0.96f, 0.69f, 0.22f, 0.12f));
            Label(new Rect(r.x + 8, r.y, r.width * 0.42f, r.height), label, 20, TextAnchor.MiddleLeft, Text, false, false);
            var sr = new Rect(r.x + r.width * 0.45f, r.y + r.height * 0.5f - 11, r.width * 0.4f, 22);
            float v = GUI.HorizontalSlider(sr, value, min, max);
            if (focused)
            {
                float step = (max - min) / 20f;
                if (_left) { v -= step; _left = false; }
                if (_right) { v += step; _right = false; }
            }
            Label(new Rect(r.xMax - r.width * 0.13f, r.y, r.width * 0.13f - 8, r.height), shown, 19, TextAnchor.MiddleRight, Accent, true, false);
            return Mathf.Clamp(v, min, max);
        }

        /// <summary>‹ option ›</summary>
        public static int Selector(Rect r, string label, int index, string[] options)
        {
            bool focused = Focused(r, out bool submit);
            if (focused) Rect(r, new Color(0.96f, 0.69f, 0.22f, 0.12f));
            Label(new Rect(r.x + 8, r.y, r.width * 0.42f, r.height), label, 20, TextAnchor.MiddleLeft, Text, false, false);
            float bw = 44f;
            var right = new Rect(r.xMax - bw - 6, r.y + 6, bw, r.height - 12);
            var left = new Rect(r.x + r.width * 0.45f, r.y + 6, bw, r.height - 12);
            int n = options.Length;
            if (GUI.Button(left, "‹") || (focused && _left)) { index = (index - 1 + n) % n; _left = false; GameRoot.I?.Audio?.Click(); }
            if (GUI.Button(right, "›") || (focused && _right) || submit) { index = (index + 1) % n; _right = false; GameRoot.I?.Audio?.Click(); }
            Label(new Rect(left.xMax, r.y, right.x - left.xMax, r.height), options[Mathf.Clamp(index, 0, n - 1)], 20, TextAnchor.MiddleCenter, Accent, true, false);
            return index;
        }

        public static string Field(Rect r, string value, int max = 32, string controlName = null)
        {
            if (controlName != null) GUI.SetNextControlName(controlName);
            var s = GUI.TextField(r, value ?? "", max);
            return s;
        }

        public static void Title(Rect r, string text, string subtitle = null)
        {
            Shadowed(new Rect(r.x, r.y, r.width, 54), text, 40, TextAnchor.UpperLeft, Text);
            Rect(new Rect(r.x, r.y + 58, 90, 4), Accent);
            if (!string.IsNullOrEmpty(subtitle)) Label(new Rect(r.x, r.y + 70, r.width, 30), subtitle, 18, TextAnchor.UpperLeft, Dim);
        }

        public static void Icon(Rect r, string kind, Color c)
        {
            // Tiny vector-ish icons from rectangles and dots, so no art assets are needed.
            var cx = r.center;
            float s = Mathf.Min(r.width, r.height);
            switch (kind)
            {
                case "sun": Dot(cx, s * 0.28f, new Color(1f, 0.82f, 0.3f)); break;
                case "moon": Dot(cx, s * 0.28f, new Color(0.85f, 0.88f, 1f)); Dot(cx + new Vector2(s * 0.12f, -s * 0.08f), s * 0.24f, new Color(0.1f, 0.12f, 0.18f)); break;
                case "cloud": case "partly":
                    if (kind == "partly") Dot(cx + new Vector2(s * 0.14f, -s * 0.14f), s * 0.2f, new Color(1f, 0.82f, 0.3f));
                    Dot(cx + new Vector2(-s * 0.12f, s * 0.04f), s * 0.18f, c); Dot(cx + new Vector2(s * 0.08f, 0), s * 0.22f, c); Rect(new Rect(cx.x - s * 0.3f, cx.y + s * 0.02f, s * 0.6f, s * 0.18f), c);
                    break;
                case "rain": case "storm":
                    Dot(cx + new Vector2(-s * 0.1f, -s * 0.08f), s * 0.18f, c); Dot(cx + new Vector2(s * 0.1f, -s * 0.1f), s * 0.2f, c);
                    for (int i = 0; i < 3; i++) Rect(new Rect(cx.x - s * 0.2f + i * s * 0.17f, cx.y + s * 0.12f, s * 0.05f, s * 0.2f), Blue);
                    if (kind == "storm") Rect(new Rect(cx.x, cx.y + s * 0.05f, s * 0.06f, s * 0.3f), new Color(1f, 0.9f, 0.3f));
                    break;
                case "snow":
                    Dot(cx, s * 0.22f, c); for (int i = 0; i < 4; i++) Dot(cx + new Vector2(Mathf.Cos(i * 1.57f), Mathf.Sin(i * 1.57f)) * s * 0.3f, s * 0.06f, Color.white);
                    break;
                case "fog": for (int i = 0; i < 3; i++) Rect(new Rect(cx.x - s * 0.3f, cx.y - s * 0.15f + i * s * 0.14f, s * 0.6f, s * 0.07f), c); break;
                default: Dot(cx, s * 0.25f, c); break;
            }
        }

        public static Rect Centered(float w, float h) => new Rect((W - w) * 0.5f, (H - h) * 0.5f, w, h);

        /// <summary>Darkens the whole screen behind a modal.</summary>
        public static void Shade(float a = 0.55f) => Rect(new Rect(0, 0, W, H), new Color(0f, 0f, 0f, a));

        public static string Money(long lei) => Loc.Lei(lei);
    }
}
