using System.Collections.Generic;
using Brasov.Content;
using Brasov.Gfx;
using Brasov.Sim;
using Brasov.World;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>
    /// The city map (M): drag to pan, scroll to zoom, click to set a GPS waypoint, right-click to clear it.
    /// In taxi mode a click picks the destination and shows the fare.
    /// </summary>
    public sealed class MapScreen : UiScreen
    {
        public enum Mode { Normal, Taxi }

        readonly GameSession _s;
        readonly Mode _mode;
        V2 _center;
        float _metersPerPixel = 4f;
        bool _dragging;
        Vector2 _dragStart;
        V2 _dragCenter;
        V2? _taxiDest;
        bool _showPlaces = true;

        public override bool PausesGame => _mode == Mode.Normal && !_s.Online;

        public MapScreen(GameSession s, Mode mode = Mode.Normal)
        {
            _s = s;
            _mode = mode;
            _center = s.Player.MapPos;
        }

        public override void OnOpen() => Ui.ResetFocus();

        public override void Update(float dt)
        {
            var input = Root.Input;
            if (input.MapPressed && !Fresh) { Root.Ui.Remove(this); return; }
            // Gamepad / keyboard panning and zoom.
            var move = input.Move;
            if (move.sqrMagnitude > 0.01f) _center += new V2(move.x, move.y) * (_metersPerPixel * 900f * dt);
            if (Mathf.Abs(input.Zoom) > 0.01f) _metersPerPixel = Mathf.Clamp(_metersPerPixel * Mathf.Pow(0.85f, input.Zoom), 0.4f, 9f);
        }

        Rect MapRect => new Rect(0, 0, Ui.W, Ui.H);

        Vector2 ToScreen(V2 w)
        {
            var r = MapRect;
            return new Vector2(r.center.x + (w.x - _center.x) / _metersPerPixel, r.center.y - (w.y - _center.y) / _metersPerPixel);
        }

        V2 ToWorld(Vector2 sp)
        {
            var r = MapRect;
            return new V2(_center.x + (sp.x - r.center.x) * _metersPerPixel, _center.y - (sp.y - r.center.y) * _metersPerPixel);
        }

        public override void Draw()
        {
            var r = MapRect;
            Ui.Rect(r, new Color(0.12f, 0.14f, 0.13f));
            var map = _s.World.MapTexture;
            if (map != null)
            {
                // Texture coordinates of the visible window.
                var bl = MapRenderer.WorldToUv(ToWorld(new Vector2(r.x, r.yMax)));
                var tr = MapRenderer.WorldToUv(ToWorld(new Vector2(r.xMax, r.y)));
                GUI.DrawTextureWithTexCoords(r, map, new Rect(bl.x, bl.y, tr.x - bl.x, tr.y - bl.y));
            }
            HandleMouse(r);

            // District names.
            if (_metersPerPixel > 1.4f)
                foreach (var d in BrasovMap.Districts)
                {
                    if (d.polygon.Count == 0) continue;
                    V2 c = V2.Zero;
                    foreach (var p in d.polygon) c += p;
                    c /= d.polygon.Count;
                    var sp = ToScreen(c);
                    Ui.Shadowed(new Rect(sp.x - 150, sp.y - 14, 300, 28), d.name, 18, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.75f), false);
                }
            // Landmarks.
            if (_showPlaces)
                foreach (var lm in BrasovMap.Landmarks)
                {
                    var sp = ToScreen(lm.position);
                    if (!r.Contains(sp)) continue;
                    Ui.Dot(sp, 5f, Color.black);
                    Ui.Dot(sp, 3.6f, new Color(1f, 0.9f, 0.6f));
                    if (_metersPerPixel < 3.2f) Ui.Shadowed(new Rect(sp.x + 8, sp.y - 11, 260, 22), lm.name.Value, 14, TextAnchor.MiddleLeft, Ui.Text, false);
                }
            // Bus stops when zoomed in.
            if (_metersPerPixel < 1.6f)
                foreach (var st in BrasovMap.BusStops)
                {
                    var sp = ToScreen(st.position);
                    if (r.Contains(sp)) Ui.Dot(sp, 3.4f, Ui.Blue);
                }
            // New buildings (finished and under construction).
            foreach (var rec in _s.Save.construction)
            {
                var plot = ConstructionPlanner.FindPlot(_s.City.plots, rec.plotId);
                if (plot == null) continue;
                var sp = ToScreen(plot.box.center);
                if (!r.Contains(sp)) continue;
                Ui.Dot(sp, 6f, rec.Finished ? new Color(0.4f, 0.85f, 1f) : new Color(1f, 0.6f, 0.15f));
                if (_metersPerPixel < 2.2f) Ui.Shadowed(new Rect(sp.x + 9, sp.y - 11, 300, 22), rec.project + (rec.Finished ? "" : Loc.T(" (construction)", " (în construcție)")), 13, TextAnchor.MiddleLeft, Ui.Text, false);
            }
            // GPS route.
            var route = _s.Markers.Route;
            for (int i = 0; i + 1 < route.Count; i++)
            {
                var a = ToScreen(route[i]);
                var b = ToScreen(route[i + 1]);
                float len = Vector2.Distance(a, b);
                int steps = Mathf.Max(1, Mathf.FloorToInt(len / 4f));
                for (int k = 0; k < steps; k++) Ui.Dot(Vector2.Lerp(a, b, k / (float)steps), 2.6f, new Color(0.35f, 0.62f, 0.95f));
            }
            // Markers.
            foreach (var m in _s.Markers.All)
            {
                var sp = ToScreen(m.pos);
                Ui.Dot(sp, 9f, Color.black);
                Ui.Dot(sp, 7f, m.color);
                if (!m.label.IsEmpty && r.Contains(sp)) Ui.Shadowed(new Rect(sp.x + 12, sp.y - 12, 320, 24), m.label.Value, 15, TextAnchor.MiddleLeft, m.color, false);
            }
            // Player.
            var pp = ToScreen(_s.Player.MapPos);
            float yaw = _s.Player.YawRadians;
            var dir = new Vector2(Mathf.Sin(yaw), -Mathf.Cos(yaw));
            for (int i = 1; i <= 5; i++) Ui.Dot(pp + dir * (i * 3.5f), 4f - i * 0.5f, Color.white);
            Ui.Dot(pp, 8f, Color.black);
            Ui.Dot(pp, 6f, Ui.Accent);
            if (_s is OnlineSession os)
                foreach (var rp in os.Client.Players.Values)
                {
                    if (rp.id == os.Client.MyId || !rp.hasState) continue;
                    var sp = ToScreen(new V2(rp.latest.pos.x, rp.latest.pos.z));
                    Ui.Dot(sp, 6f, new Color(0.7f, 0.5f, 1f));
                    Ui.Shadowed(new Rect(sp.x + 8, sp.y - 10, 200, 20), rp.Name, 13, TextAnchor.MiddleLeft, Ui.Text, false);
                }

            DrawPanel();
        }

        void HandleMouse(Rect r)
        {
            var e = Event.current;
            if (!GUI.enabled) return;
            var mouse = e.mousePosition;
            switch (e.type)
            {
                case EventType.ScrollWheel:
                {
                    var before = ToWorld(mouse);
                    _metersPerPixel = Mathf.Clamp(_metersPerPixel * (e.delta.y > 0 ? 1.15f : 0.87f), 0.4f, 9f);
                    var after = ToWorld(mouse);
                    _center += before - after;
                    e.Use();
                    break;
                }
                case EventType.MouseDown when e.button == 0 && mouse.x < Ui.W - 440:
                    _dragging = true;
                    _dragStart = mouse;
                    _dragCenter = _center;
                    e.Use();
                    break;
                case EventType.MouseDrag when _dragging:
                {
                    var d = mouse - _dragStart;
                    _center = _dragCenter + new V2(-d.x, d.y) * _metersPerPixel;
                    e.Use();
                    break;
                }
                case EventType.MouseUp when e.button == 0 && _dragging:
                    _dragging = false;
                    if ((mouse - _dragStart).sqrMagnitude < 16f) Pick(ToWorld(mouse));
                    e.Use();
                    break;
                case EventType.MouseUp when e.button == 1:
                    if (_mode == Mode.Normal) _s.Markers.ClearWaypoint();
                    else _taxiDest = null;
                    e.Use();
                    break;
            }
        }

        void Pick(V2 w)
        {
            if (!BrasovMap.InBounds(w, 50f)) return;
            if (_mode == Mode.Taxi) { _taxiDest = w; return; }
            _s.Markers.SetWaypoint(w);
            Root.Audio.Click();
        }

        void DrawPanel()
        {
            var p = new Rect(Ui.W - 430, 30, 400, _mode == Mode.Taxi ? 360 : 300);
            Ui.Panel(p, 0.92f);
            Ui.Title(new Rect(p.x + 24, p.y + 18, 360, 60), _mode == Mode.Taxi ? Loc.T("Taxi", "Taxi") : Loc.T("Map", "Hartă"), BrasovMap.DistrictNameAt(_center));
            float y = p.y + 110;
            if (_mode == Mode.Normal)
            {
                Ui.Label(new Rect(p.x + 24, y, 360, 80), Loc.T("Click: set a waypoint\nRight-click: clear it\nDrag: move · Scroll: zoom", "Click: setează destinația\nClick dreapta: șterge\nTrage: mută · Rotiță: zoom"), 16, TextAnchor.UpperLeft, Ui.Dim);
                y += 90;
                _showPlaces = Ui.Toggle(new Rect(p.x + 16, y, 368, 44), Loc.T("Show landmarks", "Arată obiectivele"), _showPlaces);
                y += 52;
                if (Ui.Button(new Rect(p.x + 24, y, 170, 44), Loc.T("Centre", "Centrează"), false, true, 17)) _center = _s.Player.MapPos;
                if (Ui.Button(new Rect(p.x + 206, y, 170, 44), Loc.T("Close", "Închide"), false, true, 17)) Root.Ui.Remove(this);
                return;
            }
            if (_taxiDest == null)
            {
                Ui.Label(new Rect(p.x + 24, y, 360, 80), Loc.T("Pick where you want to go on the map.", "Alege pe hartă unde vrei să mergi."), 18, TextAnchor.UpperLeft, Ui.Text);
            }
            else
            {
                var dest = _taxiDest.Value;
                float km = V2.Distance(_s.Player.MapPos, dest) * 1.35f / 1000f;
                long fare = 6 + Mathf.RoundToInt(km * 3.5f);
                float minutes = 4f + km / 30f * 60f;
                var sp = ToScreen(dest);
                Ui.Dot(sp, 10f, Color.black);
                Ui.Dot(sp, 8f, new Color(0.95f, 0.76f, 0.05f));
                Ui.Label(new Rect(p.x + 24, y, 360, 28), BrasovMap.DistrictNameAt(dest), 20, TextAnchor.UpperLeft, Ui.Text, true);
                Ui.Label(new Rect(p.x + 24, y + 32, 360, 28), $"{km:0.0} km · ~{Mathf.RoundToInt(minutes)} min", 17, TextAnchor.UpperLeft, Ui.Dim);
                Ui.Label(new Rect(p.x + 24, y + 62, 360, 30), Loc.T("Fare: ", "Tarif: ") + Ui.Money(fare), 20, TextAnchor.UpperLeft, Ui.Accent, true);
                if (Ui.Button(new Rect(p.x + 24, y + 110, 352, 50), Loc.T("Order the taxi", "Comandă taxiul")))
                {
                    if (_s.Spend(fare, new LocText("Taxi", "Taxi"), MoneyCategory.Transport))
                    {
                        Root.Ui.Remove(this);
                        _s.Travel(dest, minutes, new LocText("Taxi: " + BrasovMap.DistrictNameAt(dest), "Taxi: " + BrasovMap.DistrictNameAt(dest)));
                        return;
                    }
                }
            }
            if (Ui.Button(new Rect(p.x + 24, p.yMax - 64, 352, 44), Loc.T("Cancel", "Anulează"), false, true, 17)) Root.Ui.Remove(this);
        }
    }
}
