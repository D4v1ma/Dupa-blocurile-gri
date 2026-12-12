using System;
using System.Collections.Generic;
using Brasov.Content;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>The menu of a place: shelves, services, travel, bills, jobs and courses, grouped by section.</summary>
    public sealed class PoiScreen : UiScreen
    {
        readonly GameSession _s;
        readonly LocText _title, _subtitle;
        readonly Func<List<PoiAction>> _build;
        List<PoiAction> _actions;
        Vector2 _scroll;
        int _tab;
        readonly List<string> _sections = new List<string>();

        public override bool PausesGame => !_s.Online;

        public PoiScreen(GameSession s, LocText title, LocText subtitle, Func<List<PoiAction>> build)
        {
            _s = s;
            _title = title;
            _subtitle = subtitle;
            _build = build;
        }

        public override void OnOpen()
        {
            Ui.ResetFocus();
            Rebuild();
        }

        void Rebuild()
        {
            _actions = _build();
            _sections.Clear();
            foreach (var a in _actions)
            {
                string sec = a.section.Value ?? "";
                if (!_sections.Contains(sec)) _sections.Add(sec);
            }
            _tab = Mathf.Clamp(_tab, 0, Mathf.Max(0, _sections.Count - 1));
        }

        public override void Draw()
        {
            Ui.Shade(0.45f);
            var r = Ui.Centered(980, Mathf.Min(860, Ui.H - 80));
            Ui.Panel(r, 0.96f);
            Ui.Title(new Rect(r.x + 36, r.y + 26, r.width - 72, 60), _title.Value, _subtitle.Value);
            Ui.Label(new Rect(r.x + 36, r.y + 30, r.width - 72, 40), Ui.Money(_s.Cash) + "  ·  " + Loc.T("bank ", "bancă ") + Ui.Money(_s.Bank), 19, TextAnchor.UpperRight, Ui.Accent, true);

            if (_actions.Count == 0)
            {
                Ui.Label(new Rect(r.x + 36, r.y + 140, r.width - 72, 60), Loc.T("Nothing to do here right now.", "Nimic de făcut aici acum."), 21, TextAnchor.UpperLeft, Ui.Dim);
            }
            else
            {
                // Section tabs.
                float tx = r.x + 36;
                for (int i = 0; i < _sections.Count; i++)
                {
                    float w = Mathf.Max(140f, Ui.Style(19).CalcSize(new GUIContent(_sections[i])).x + 40f);
                    if (Ui.Button(new Rect(tx, r.y + 120, w, 46), _sections[i], i == _tab, true, 19)) { _tab = i; _scroll = Vector2.zero; }
                    tx += w + 8;
                }
                string current = _sections.Count > 0 ? _sections[_tab] : "";
                var view = new Rect(r.x + 24, r.y + 182, r.width - 48, r.height - 260);
                int count = 0;
                foreach (var a in _actions) if ((a.section.Value ?? "") == current) count++;
                float rowH = 76f;
                _scroll = GUI.BeginScrollView(view, _scroll, new Rect(0, 0, view.width - 22, count * (rowH + 6)));
                float y = 0;
                PoiAction clicked = null;
                foreach (var a in _actions)
                {
                    if ((a.section.Value ?? "") != current) continue;
                    string price = a.price > 0 ? Ui.Money(a.price) : null;
                    string detail = a.detail.IsEmpty ? null : a.detail.Value;
                    if (Ui.Row(new Rect(0, y, view.width - 26, rowH), a.label.Value, detail, price, false, a.enabled)) clicked = a;
                    y += rowH + 6;
                }
                GUI.EndScrollView();
                if (clicked != null && clicked.run != null)
                {
                    bool close = clicked.run();
                    if (close) { Root.Ui.Remove(this); return; }
                    Rebuild();
                }
            }
            if (Ui.Button(new Rect(r.xMax - 220, r.yMax - 66, 184, 48), Loc.T("Leave", "Ieși"))) Root.Ui.Remove(this);
        }
    }
}
