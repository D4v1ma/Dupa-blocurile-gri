using System.Collections.Generic;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>A full-screen or modal UI page (main menu, settings, phone, pause...).</summary>
    public abstract class UiScreen
    {
        protected GameRoot Root => GameRoot.I;
        /// <summary>The mouse pointer is free while this screen is open.</summary>
        public virtual bool WantsCursor => true;
        /// <summary>Gameplay input is ignored while this screen is on top.</summary>
        public virtual bool BlocksGame => true;
        /// <summary>The HUD stays visible under this screen.</summary>
        public virtual bool ShowHud => false;
        /// <summary>Game time stops (single player only).</summary>
        public virtual bool PausesGame => false;
        public abstract void Draw();
        /// <summary>Escape / B pressed.</summary>
        public virtual void OnBack() => Root.Ui.Pop();
        public virtual void OnOpen() { }
        public virtual void OnClose() { }
        public virtual void Update(float dt) { }
        /// <summary>Frame the screen was opened on (the key that opened it is still "pressed" during that frame).</summary>
        public int OpenedFrame;
        protected bool Fresh => Time.frameCount <= OpenedFrame;
    }

    /// <summary>Screen stack plus toasts (short notices in the corner).</summary>
    public sealed class UiRoot
    {
        struct ToastItem { public string text; public Color color; public float until; }

        readonly List<UiScreen> _stack = new List<UiScreen>();
        readonly List<ToastItem> _toasts = new List<ToastItem>();
        string _banner, _bannerSub;
        float _bannerUntil;

        public UiScreen Top => _stack.Count > 0 ? _stack[_stack.Count - 1] : null;
        /// <summary>The screen <paramref name="fromTop"/> places below the top one (0 = top).</summary>
        public UiScreen At(int fromTop) => fromTop >= 0 && fromTop < _stack.Count ? _stack[_stack.Count - 1 - fromTop] : null;
        public int Count => _stack.Count;
        public bool WantsCursor { get { foreach (var s in _stack) if (s.WantsCursor) return true; return false; } }
        public bool BlocksGame => Top != null && Top.BlocksGame;
        public bool ShowHud => Top == null || Top.ShowHud;
        public bool PausesGame { get { foreach (var s in _stack) if (s.PausesGame) return true; return false; } }

        public void Push(UiScreen s)
        {
            s.OpenedFrame = Time.frameCount;
            _stack.Add(s);
            Ui.ResetFocus();
            s.OnOpen();
        }

        public void Pop()
        {
            if (_stack.Count == 0) return;
            var s = _stack[_stack.Count - 1];
            _stack.RemoveAt(_stack.Count - 1);
            Ui.ResetFocus();
            s.OnClose();
        }

        public void Replace(UiScreen s)
        {
            s.OpenedFrame = Time.frameCount;
            Pop();
            Push(s);
        }

        public void Clear()
        {
            while (_stack.Count > 0) Pop();
        }

        public bool Contains<T>() where T : UiScreen
        {
            foreach (var s in _stack) if (s is T) return true;
            return false;
        }

        public T Find<T>() where T : UiScreen
        {
            foreach (var s in _stack) if (s is T t) return t;
            return null;
        }

        public void Remove(UiScreen s)
        {
            if (_stack.Remove(s)) { Ui.ResetFocus(); s.OnClose(); }
        }

        public void Toast(LocText text, Color? color = null) => Toast(text.Value, color);

        public void Toast(string text, Color? color = null)
        {
            if (string.IsNullOrEmpty(text)) return;
            _toasts.Add(new ToastItem { text = text, color = color ?? Ui.Text, until = Time.unscaledTime + 4.5f });
            if (_toasts.Count > 6) _toasts.RemoveAt(0);
        }

        /// <summary>A big centred title (chapter start, job promotion, "Wasted"-style moments).</summary>
        public void Banner(string title, string subtitle = null, float seconds = 4f)
        {
            _banner = title;
            _bannerSub = subtitle;
            _bannerUntil = Time.unscaledTime + seconds;
        }

        public void Update(float dt)
        {
            for (int i = _stack.Count - 1; i >= 0 && i < _stack.Count; i--) _stack[i].Update(dt);
        }

        public void Draw()
        {
            // Copy: a screen may push or pop while drawing.
            var screens = _stack.ToArray();
            for (int i = 0; i < screens.Length; i++)
            {
                bool top = i == screens.Length - 1;
                var enabled = GUI.enabled;
                GUI.enabled = top;
                Ui.Interactive = top;
                try { screens[i].Draw(); }
                finally { GUI.enabled = enabled; Ui.Interactive = true; }
            }
            DrawBanner();
            DrawToasts();
        }

        void DrawToasts()
        {
            float now = Time.unscaledTime;
            _toasts.RemoveAll(t => t.until < now);
            float y = 24f;
            float w = 460f;
            foreach (var t in _toasts)
            {
                float a = Mathf.Clamp01((t.until - now) / 0.5f);
                float h = Mathf.Max(48f, Ui.TextHeight(t.text, 19, w - 32) + 22);
                var r = new Rect(Ui.W - w - 24, y, w, h);
                Ui.Panel(r, 0.9f * a);
                Ui.Rect(new Rect(r.x, r.y, 4, r.height), new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, a));
                Ui.Label(new Rect(r.x + 18, r.y + 11, w - 32, h - 16), t.text, 19, TextAnchor.UpperLeft, new Color(t.color.r, t.color.g, t.color.b, a));
                y += h + 8;
            }
        }

        void DrawBanner()
        {
            if (_banner == null) return;
            float left = _bannerUntil - Time.unscaledTime;
            if (left <= 0f) { _banner = null; return; }
            float a = Mathf.Clamp01(left / 0.6f) * Mathf.Clamp01((4.2f - left) * 3f + 0.3f);
            var r = new Rect(0, Ui.H * 0.3f, Ui.W, 140);
            Ui.Rect(r, new Color(0f, 0f, 0f, 0.55f * a));
            Ui.Shadowed(new Rect(0, r.y + 22, Ui.W, 60), _banner, 50, TextAnchor.UpperCenter, new Color(1f, 1f, 1f, a));
            if (_bannerSub != null) Ui.Label(new Rect(0, r.y + 86, Ui.W, 40), _bannerSub, 22, TextAnchor.UpperCenter, new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, a));
        }
    }
}
