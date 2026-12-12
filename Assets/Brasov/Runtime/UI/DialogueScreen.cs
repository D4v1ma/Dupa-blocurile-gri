using System;
using System.Collections.Generic;
using Brasov.Content;
using Brasov.Sim;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>
    /// A conversation: subtitles at the bottom with the speaker's name, choices as buttons. Face to face the
    /// camera frames the other person; on the phone a call card is shown instead. Text appears letter by letter.
    /// </summary>
    public sealed class DialogueScreen : UiScreen
    {
        readonly GameSession _s;
        readonly DialogueRunner _runner;
        readonly Vector3? _npcHead;
        readonly Action _onEnd;
        float _reveal, _shownAt;
        bool _closed;

        public override bool PausesGame => !_s.Online;
        public override bool ShowHud => false;

        public DialogueScreen(GameSession s, DialogueTree tree, Vector3? npcHead, Action onEnd)
        {
            _s = s;
            _npcHead = npcHead;
            _onEnd = onEnd;
            _runner = new DialogueRunner(tree, s.Host);
            _runner.NodeShown += n => { _reveal = 0f; _shownAt = Time.unscaledTime; };
            _runner.Ended += Close;
        }

        public override void OnOpen()
        {
            Ui.ResetFocus();
            _s.InputLocked = true;
            if (_npcHead.HasValue) GameRoot.I.Rig.Dialogue(_s.Player.HeadPosition, _npcHead.Value);
            _runner.Start();
        }

        public override void OnClose()
        {
            _s.InputLocked = false;
            if (_npcHead.HasValue) GameRoot.I.Rig.EndDialogue();
        }

        void Close()
        {
            if (_closed) return;
            _closed = true;
            Root.Ui.Remove(this);
            _s.ReportStory(StoryEvent.Of(StoryEventKind.DialogueEnded, _runner.Tree.id));
            _onEnd?.Invoke();
        }

        public override void OnBack()
        {
            // Esc skips the typing; it does not abandon a conversation with choices.
            var node = _runner.Current;
            if (node == null) { Close(); return; }
            string text = node.text.Value ?? "";
            if (_reveal < text.Length) _reveal = text.Length;
            else if (_runner.Choices.Count == 0) _runner.Continue();
        }

        public override void Update(float dt) => _reveal += dt * 55f;

        public override void Draw()
        {
            var node = _runner.Current;
            if (node == null) return;
            bool call = _runner.Tree.isCall;
            string speaker = node.speaker == "player" ? _s.PlayerName : node.speaker == "narrator" ? "" : Cast.NameOf(node.speaker, _s.PlayerName);
            string text = node.text.Value ?? "";
            int shown = Mathf.Clamp((int)_reveal, 0, text.Length);
            bool done = shown >= text.Length;

            // Letterbox for face-to-face conversations.
            if (!call)
            {
                Ui.Rect(new Rect(0, 0, Ui.W, 70), new Color(0f, 0f, 0f, 0.85f));
                Ui.Rect(new Rect(0, Ui.H - 70, Ui.W, 70), new Color(0f, 0f, 0f, 0.85f));
            }
            else DrawCallCard();

            int choices = _runner.Choices.Count;
            float boxH = 170f + (done ? choices * 58f : 0f);
            var box = new Rect(Ui.W * 0.5f - 560, Ui.H - 90 - boxH, 1120, boxH);
            Ui.Panel(box, 0.9f);
            if (!string.IsNullOrEmpty(speaker))
            {
                bool player = node.speaker == "player";
                Ui.Label(new Rect(box.x + 30, box.y + 18, 600, 32), speaker, 24, TextAnchor.UpperLeft, player ? Ui.Blue : Ui.Accent, true);
            }
            Ui.Label(new Rect(box.x + 30, box.y + 56, box.width - 60, 100), text.Substring(0, shown), 23, TextAnchor.UpperLeft, Ui.Text);

            bool ready = Time.unscaledTime - _shownAt > 0.25f;
            if (!done)
            {
                if (Clicked() && ready) _reveal = text.Length;
                return;
            }
            if (choices > 0)
            {
                float y = box.y + 160;
                for (int i = 0; i < choices; i++)
                {
                    var c = _runner.Choices[i];
                    if (Ui.Button(new Rect(box.x + 30, y, box.width - 60, 50), (i + 1) + ".  " + c.text.Value, false, true, 20) || NumberKey(i))
                    {
                        _runner.Choose(i);
                        return;
                    }
                    y += 58;
                }
            }
            else
            {
                Ui.Label(new Rect(box.x, box.yMax - 40, box.width - 30, 30), Loc.T("Click or Space to continue", "Click sau Spațiu pentru a continua"), 16, TextAnchor.MiddleRight, Ui.Dim);
                if (Clicked() && ready) _runner.Continue();
            }
        }

        void DrawCallCard()
        {
            var r = new Rect(Ui.W * 0.5f - 170, 110, 340, 140);
            Ui.Panel(r, 0.92f);
            var who = _s.Phone.CallName ?? "";
            Ui.Dot(new Vector2(r.x + 60, r.center.y), 36f, Ui.AccentDark);
            Ui.Label(new Rect(r.x + 24, r.center.y - 30, 72, 60), who.Length > 0 ? who.Substring(0, 1) : "?", 34, TextAnchor.MiddleCenter, Ui.Text, true);
            Ui.Label(new Rect(r.x + 110, r.y + 32, 220, 34), who, 24, TextAnchor.UpperLeft, Ui.Text, true);
            int secs = Mathf.FloorToInt(_s.Phone.CallSeconds);
            Ui.Label(new Rect(r.x + 110, r.y + 72, 220, 30), $"{secs / 60:00}:{secs % 60:00}", 19, TextAnchor.UpperLeft, Ui.Good);
        }

        bool Clicked()
        {
            var e = Event.current;
            bool click = e.type == EventType.MouseDown && e.button == 0 && GUI.enabled;
            if (click) e.Use();
            var input = Root.Input;
            return click || (e.type == EventType.Repaint && (input.SubmitPressed || input.JumpPressed || input.InteractPressed));
        }

        static bool NumberKey(int i)
        {
            var e = Event.current;
            if (e.type != EventType.KeyDown) return false;
            if (e.keyCode == KeyCode.Alpha1 + i || e.keyCode == KeyCode.Keypad1 + i) { e.Use(); return true; }
            return false;
        }
    }
}
