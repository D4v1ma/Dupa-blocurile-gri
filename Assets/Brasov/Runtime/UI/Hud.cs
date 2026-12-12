using System.Collections.Generic;
using Brasov.Content;
using Brasov.Gfx;
using Brasov.Sim;
using Brasov.World;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>
    /// The in-game overlay: minimap with the GPS route, clock and weather, money, needs, the current objective
    /// or job, interaction prompts, the speedometer, incoming calls, wanted stars and the online chat.
    /// </summary>
    public static class Hud
    {
        const float MiniSize = 300f, MiniRange = 260f;
        static float _fps, _fpsTimer;
        static int _frames;

        public static string Key(string keyboard, string pad) => GameRoot.I.Input.UsingGamepad ? pad : keyboard;

        public static void Draw(GameSession s)
        {
            if (s.Player == null) return;
            DrawMinimap(s);
            DrawClock(s);
            DrawMoney(s);
            DrawNeeds(s);
            DrawObjective(s);
            DrawPrompt(s);
            DrawVehicle(s);
            DrawCall(s);
            DrawGps(s);
            if (s is OnlineSession o) DrawChat(o);
        }

        // ------------------------------------------------------------------ minimap

        public static Rect MiniRect => new Rect(30, Ui.H - MiniSize - 30, MiniSize, MiniSize);

        static void DrawMinimap(GameSession s)
        {
            var map = s.World.MapTexture;
            var r = MiniRect;
            Ui.Rect(new Rect(r.x - 4, r.y - 4, r.width + 8, r.height + 8), new Color(0f, 0f, 0f, 0.6f));
            var p = s.Player.MapPos;
            float range = s.Player.InVehicle ? MiniRange * 1.6f : MiniRange;
            var uv = MapRenderer.WorldToUv(p);
            float h = range / BrasovMap.Size;
            var tc = new Rect(uv.x - h, uv.y - h, h * 2f, h * 2f);
            if (map != null) GUI.DrawTextureWithTexCoords(r, map, tc);
            else Ui.Rect(r, new Color(0.2f, 0.22f, 0.2f));

            // GPS route.
            var route = s.Markers.Route;
            for (int i = 0; i < route.Count; i++)
            {
                if (!ToMini(route[i], p, range, r, out var sp)) continue;
                Ui.Dot(sp, 3.2f, new Color(0.35f, 0.62f, 0.95f, 0.95f));
                if (i + 1 < route.Count)
                {
                    // Fill gaps between far apart points.
                    var q = route[i + 1];
                    float d = V2.Distance(route[i], q);
                    int steps = Mathf.Min(20, Mathf.FloorToInt(d / (range / 40f)));
                    for (int k = 1; k < steps; k++)
                        if (ToMini(V2.Lerp(route[i], q, k / (float)steps), p, range, r, out var sp2)) Ui.Dot(sp2, 2.6f, new Color(0.35f, 0.62f, 0.95f, 0.9f));
                }
            }

            // Markers (clamped to the edge when outside).
            foreach (var m in s.Markers.All)
            {
                bool inside = ToMini(m.pos, p, range, r, out var sp);
                if (!inside)
                {
                    sp.x = Mathf.Clamp(sp.x, r.x + 6, r.xMax - 6);
                    sp.y = Mathf.Clamp(sp.y, r.y + 6, r.yMax - 6);
                }
                Ui.Dot(sp, inside ? 7f : 5f, Color.black);
                Ui.Dot(sp, inside ? 5.5f : 4f, m.color);
            }

            // Police cars.
            if (s.Crime != null)
                foreach (var v in s.Crime.Police)
                    if (v != null && ToMini(new V2(v.transform.position.x, v.transform.position.z), p, range, r, out var sp))
                        Ui.Dot(sp, 5f, (Time.unscaledTime * 3f % 1f) < 0.5f ? Ui.Bad : Ui.Blue);

            // The player: a dot and a heading tick.
            var c = r.center;
            float yaw = s.Player.YawRadians;
            var dir = new Vector2(Mathf.Sin(yaw), -Mathf.Cos(yaw));
            for (int i = 1; i <= 4; i++) Ui.Dot(c + dir * (i * 3.2f), 3.4f - i * 0.4f, Color.white);
            Ui.Dot(c, 6f, Color.black);
            Ui.Dot(c, 4.5f, Ui.Accent);
            Ui.Label(new Rect(r.x, r.y - 30, r.width, 26), s.DistrictName(p), 18, TextAnchor.LowerLeft, Ui.Text, true);
            Ui.Label(new Rect(r.x, r.y + 4, r.width - 8, 22), "N", 16, TextAnchor.UpperCenter, Ui.Text, true);
        }

        static bool ToMini(V2 w, V2 center, float range, Rect r, out Vector2 sp)
        {
            float x = (w.x - center.x) / (range * 2f) + 0.5f;
            float y = (w.y - center.y) / (range * 2f) + 0.5f;
            sp = new Vector2(r.x + x * r.width, r.y + (1f - y) * r.height);
            return x >= 0f && x <= 1f && y >= 0f && y <= 1f;
        }

        // ------------------------------------------------------------------ corners

        static void DrawClock(GameSession s)
        {
            var t = s.Time;
            var w = s.Weather;
            string clock = s.Settings.clock24h ? t.Clock : TwelveHour(t);
            Ui.Shadowed(new Rect(30, 22, 400, 50), clock, 42, TextAnchor.UpperLeft, Ui.Text);
            string date = t.DayOfMonth + " " + MonthName(t.Month) + " · " + WeekdayName(t.Weekday);
            Ui.Shadowed(new Rect(30, 72, 500, 30), date, 19, TextAnchor.UpperLeft, Ui.Dim, false);
            Ui.Icon(new Rect(170, 24, 44, 44), WeatherModel.Icon(w.kind), new Color(0.85f, 0.87f, 0.9f));
            Ui.Shadowed(new Rect(218, 30, 200, 36), Mathf.RoundToInt(w.temperature) + "°C", 26, TextAnchor.UpperLeft, Ui.Text);
            if (s.Online && s is OnlineSession o)
                Ui.Shadowed(new Rect(30, 100, 500, 26), o.ServerName + " · " + o.Client.OnlineCount + Loc.T(" online · ", " online · ") + Mathf.RoundToInt(o.Client.PingMs) + " ms", 16, TextAnchor.UpperLeft, Ui.Dim, false);
        }

        static string TwelveHour(GameTime t)
        {
            int h = t.HourInt % 12;
            if (h == 0) h = 12;
            int m = Mathf.FloorToInt(t.minute % 60f);
            return $"{h}:{m:00} {(t.HourInt < 12 ? "AM" : "PM")}";
        }

        static readonly string[] MonthsEn = { "January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December" };
        static readonly string[] MonthsRo = { "ianuarie", "februarie", "martie", "aprilie", "mai", "iunie", "iulie", "august", "septembrie", "octombrie", "noiembrie", "decembrie" };
        static readonly string[] DaysEn = { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" };
        static readonly string[] DaysRo = { "luni", "marți", "miercuri", "joi", "vineri", "sâmbătă", "duminică" };

        public static string MonthName(int m) { m = Mathf.Clamp(m, 1, 12) - 1; return Loc.Current == Language.Romanian ? MonthsRo[m] : MonthsEn[m]; }
        public static string WeekdayName(int d) { d = ((d % 7) + 7) % 7; return Loc.Current == Language.Romanian ? DaysRo[d] : DaysEn[d]; }

        static void DrawMoney(GameSession s)
        {
            Ui.Shadowed(new Rect(Ui.W - 530, 22, 500, 44), Ui.Money(s.Cash), 34, TextAnchor.UpperRight, Ui.Accent);
            Ui.Shadowed(new Rect(Ui.W - 530, 64, 500, 28), Loc.T("bank ", "bancă ") + Ui.Money(s.Bank), 18, TextAnchor.UpperRight, Ui.Dim, false);
            if (s.Crime != null && s.Crime.Wanted > 0)
            {
                float blink = s.Crime.Seen || (Time.unscaledTime * 2f % 1f) < 0.6f ? 1f : 0.35f;
                string stars = new string('★', s.Crime.Wanted) + new string('☆', CrimeState.MaxStars - s.Crime.Wanted);
                Ui.Shadowed(new Rect(Ui.W - 530, 94, 500, 40), stars, 32, TextAnchor.UpperRight, new Color(1f, 0.85f, 0.25f, blink));
            }
            int unread = s.Save.phone.UnreadMessages + s.Save.phone.Unread(PhoneApp.News) + s.Save.phone.Unread(PhoneApp.Bank) + s.Save.phone.Unread(PhoneApp.Jobs);
            if (unread > 0)
                Ui.Shadowed(new Rect(Ui.W - 530, 136, 500, 30), Key("[Tab] ", "[Back] ") + Loc.T("Phone", "Telefon") + " · " + unread, 18, TextAnchor.UpperRight, Ui.Blue);
        }

        static void DrawNeeds(GameSession s)
        {
            var n = s.Save.needs;
            if (!n.enabled) return;
            float x = Ui.W - 250, y = Ui.H - 160;
            Need(x, ref y, Loc.T("Hunger", "Foame"), n.hunger);
            Need(x, ref y, Loc.T("Energy", "Energie"), n.energy);
            Need(x, ref y, Loc.T("Mood", "Dispoziție"), n.mood);
            Need(x, ref y, Loc.T("Health", "Sănătate"), n.health);
            Need(x, ref y, Loc.T("Hygiene", "Igienă"), n.hygiene);
        }

        static void Need(float x, ref float y, string label, float v)
        {
            var col = v < 20f ? Ui.Bad : v < 45f ? Ui.Accent : new Color(0.85f, 0.9f, 0.85f);
            Ui.Shadowed(new Rect(x - 130, y - 6, 124, 24), label, 15, TextAnchor.MiddleRight, col, false);
            Ui.Bar(new Rect(x, y, 200, 9), v / 100f, col, new Color(0f, 0f, 0f, 0.45f));
            y += 26;
        }

        static void DrawObjective(GameSession s)
        {
            float y = 140f;
            if (s.Story != null && !s.Save.story.finished && s.Save.story.Current != null)
            {
                var r = new Rect(30, y, 560, 70);
                Ui.Rect(new Rect(r.x, r.y, 4, r.height - 10), Ui.Accent);
                Ui.Shadowed(new Rect(r.x + 16, r.y, r.width, 26), Loc.T("STORY", "POVESTE") + " · " + (s.Save.story.Chapter != null ? s.Save.story.Chapter.title.Value : ""), 15, TextAnchor.UpperLeft, Ui.Accent);
                Ui.Shadowed(new Rect(r.x + 16, r.y + 24, r.width - 16, 50), s.Save.story.ObjectiveText.Value, 20, TextAnchor.UpperLeft, Ui.Text, false);
                y += 80f;
            }
            string job = s.Jobs.Status;
            if (job != null)
            {
                var r = new Rect(30, y, 560, 60);
                Ui.Rect(new Rect(r.x, r.y, 4, r.height - 10), Ui.Blue);
                Ui.Shadowed(new Rect(r.x + 16, r.y, r.width, 24), Loc.T("WORK", "MUNCĂ"), 15, TextAnchor.UpperLeft, Ui.Blue);
                Ui.Shadowed(new Rect(r.x + 16, r.y + 22, r.width - 16, 50), job, 19, TextAnchor.UpperLeft, Ui.Text, false);
                y += 70f;
            }
            if (s.Crime != null && s.Crime.ActiveJob != null)
            {
                Ui.Shadowed(new Rect(46, y, 560, 26), s.Crime.ActiveJob.name.Value, 19, TextAnchor.UpperLeft, Ui.Bad);
            }
        }

        static void DrawPrompt(GameSession s)
        {
            string prompt = s.Interactions.Prompt;
            if (prompt == null || GameRoot.I.Ui.BlocksGame) return;
            string text = Key("[E] ", "(X) ") + prompt;
            float w = Mathf.Max(260f, Ui.Style(22).CalcSize(new GUIContent(text)).x + 50f);
            var r = new Rect((Ui.W - w) * 0.5f, Ui.H * 0.68f, w, 54);
            Ui.Panel(r, 0.85f);
            Ui.Label(r, text, 22, TextAnchor.MiddleCenter, Ui.Text, true, false);
        }

        static void DrawVehicle(GameSession s)
        {
            if (!s.Player.InVehicle) return;
            var v = s.Player.Vehicle;
            var c = new Vector2(Ui.W - 170, Ui.H - 330);
            Ui.Dot(c, 92f, new Color(0f, 0f, 0f, 0.55f));
            float max = Mathf.Max(60f, v.Spec.maxSpeedKmh);
            // Ticks around the dial.
            for (int i = 0; i <= 12; i++)
            {
                float a = Mathf.Lerp(-220f, 40f, i / 12f) * Mathf.Deg2Rad;
                var p = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 80f;
                Ui.Dot(p, i % 3 == 0 ? 3f : 1.8f, Ui.Dim);
            }
            float k = Mathf.Clamp01(v.SpeedKmh / max);
            float na = Mathf.Lerp(-220f, 40f, k) * Mathf.Deg2Rad;
            for (int i = 2; i < 14; i++) Ui.Dot(c + new Vector2(Mathf.Cos(na), Mathf.Sin(na)) * (i * 5.4f), 2.6f, Ui.Accent);
            Ui.Label(new Rect(c.x - 80, c.y - 10, 160, 50), Mathf.RoundToInt(v.SpeedKmh).ToString(), 40, TextAnchor.MiddleCenter, Ui.Text, true);
            Ui.Label(new Rect(c.x - 80, c.y + 34, 160, 24), "km/h · " + (v.ForwardSpeed < -0.5f ? "R" : v.Gear.ToString()), 16, TextAnchor.MiddleCenter, Ui.Dim);
            Ui.Label(new Rect(c.x - 120, c.y - 130, 240, 26), v.Model.name.Value, 17, TextAnchor.MiddleCenter, Ui.Text, true);
            Ui.Bar(new Rect(c.x - 60, c.y + 64, 120, 6), v.Health, v.Health < 0.35f ? Ui.Bad : Ui.Good, new Color(0f, 0f, 0f, 0.5f));
            if (v.Model.siren) Ui.Label(new Rect(c.x - 120, c.y + 74, 240, 22), Key("[Q] ", "(RB) ") + Loc.T("siren", "sirenă"), 15, TextAnchor.MiddleCenter, v.SirenOn ? Ui.Bad : Ui.Dim);
        }

        static void DrawCall(GameSession s)
        {
            var ph = s.Phone;
            if (ph.Call == PhoneSystem.CallState.None || GameRoot.I.Ui.Contains<PhoneScreen>()) return;
            var r = new Rect(Ui.W * 0.5f - 230, 24, 460, 92);
            Ui.Panel(r, 0.92f);
            bool ringing = ph.Call == PhoneSystem.CallState.Ringing;
            float pulse = ringing ? 0.6f + 0.4f * Mathf.Sin(Time.unscaledTime * 8f) : 1f;
            Ui.Dot(new Vector2(r.x + 46, r.center.y), 26f, new Color(Ui.Good.r, Ui.Good.g, Ui.Good.b, pulse));
            Ui.Label(new Rect(r.x + 86, r.y + 12, 360, 32), ph.CallName, 22, TextAnchor.UpperLeft, Ui.Text, true);
            string sub = ringing ? (ph.CallIncoming ? Loc.T("Incoming call · ", "Apel primit · ") + Key("[Tab] answer", "[Back] răspunde") : Loc.T("Calling…", "Se sună…"))
                : Loc.T("In call ", "În apel ") + $"{Mathf.FloorToInt(ph.CallSeconds) / 60:00}:{Mathf.FloorToInt(ph.CallSeconds) % 60:00}";
            Ui.Label(new Rect(r.x + 86, r.y + 48, 360, 28), sub, 17, TextAnchor.UpperLeft, ringing ? Ui.Accent : Ui.Good);
        }

        static void DrawGps(GameSession s)
        {
            var m = s.Markers;
            if (m.RouteTarget == null || m.Route.Count < 2) return;
            float dist = m.RouteDistance;
            string d = dist >= 1000f ? (dist / 1000f).ToString("0.0") + " km" : Mathf.RoundToInt(dist / 10f) * 10 + " m";
            string turn = "";
            if (m.NextTurn != 0 && m.NextTurnDistance < 400f)
                turn = (m.NextTurn < 0 ? Loc.T("Turn left in ", "Virează la stânga în ") : Loc.T("Turn right in ", "Virează la dreapta în ")) + Mathf.RoundToInt(m.NextTurnDistance / 10f) * 10 + " m · ";
            var r = MiniRect;
            Ui.Shadowed(new Rect(r.x, r.yMax + 2, 600, 26), turn + m.RouteTarget.label.Value + " · " + d, 17, TextAnchor.UpperLeft, Ui.Blue, false);
        }

        static void DrawChat(OnlineSession o)
        {
            float now = Time.unscaledTime;
            bool typing = GameRoot.I.Ui.Contains<ChatScreen>();
            var lines = o.Chat;
            int start = Mathf.Max(0, lines.Count - 8);
            float y = Ui.H - 340 - (lines.Count - start) * 26f;
            for (int i = start; i < lines.Count; i++)
            {
                var l = lines[i];
                float age = now - l.time;
                float a = typing ? 1f : Mathf.Clamp01((14f - age) / 2f);
                if (a <= 0f) { y += 26f; continue; }
                string text = l.system ? l.text : l.from + ": " + l.text;
                var col = l.system ? new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, a) : new Color(1f, 1f, 1f, a);
                Ui.Shadowed(new Rect(36, y, 640, 26), text, 17, TextAnchor.UpperLeft, col, false);
                y += 26f;
            }
            if (!typing && lines.Count > 0) Ui.Shadowed(new Rect(36, Ui.H - 336, 400, 22), Key("[T] chat", "chat"), 14, TextAnchor.UpperLeft, new Color(1f, 1f, 1f, 0.4f), false);
        }

        // ------------------------------------------------------------------ debug

        public static void DrawDebug(GameSession s)
        {
            _frames++;
            _fpsTimer += Time.unscaledDeltaTime;
            if (_fpsTimer >= 0.5f) { _fps = _frames / _fpsTimer; _frames = 0; _fpsTimer = 0f; }
            var p = s.Player.Position;
            var lines = new List<string>
            {
                $"FPS {_fps:0}",
                $"pos {p.x:0.0} {p.y:0.0} {p.z:0.0}  yaw {s.Player.YawDegrees:0}",
                $"time {s.Time.Clock} day {s.Time.day}  ×{s.MinutesPerSecond:0.00} min/s",
                $"weather {s.Weather.kind} rain {s.Weather.rain:0.00} snow {s.Weather.snowCover:0.00} {s.Weather.temperature:0.0}°C",
                $"traffic {s.Traffic.Count}  people {s.People.Count}  vehicles {s.Vehicles.Count}",
                $"markers {s.Markers.All.Count}  route {s.Markers.Route.Count}",
                $"new buildings {s.Save.construction.Count}  login {s.Save.loginNumber}",
                GameRoot.I.RenderReport,
            };
            if (s.Player.InVehicle) lines.Add($"car {s.Player.Vehicle.SpeedKmh:0} km/h rpm {s.Player.Vehicle.Rpm:0} grip {s.Player.Vehicle.Grip:0.00}");
            var r = new Rect(Ui.W * 0.5f - 380, 130, 760, lines.Count * 22 + 16);
            Ui.Rect(r, new Color(0f, 0f, 0f, 0.6f));
            for (int i = 0; i < lines.Count; i++) Ui.Label(new Rect(r.x + 10, r.y + 8 + i * 22, r.width - 20, 22), lines[i], 15, TextAnchor.UpperLeft, Color.white, false, false);
        }
    }
}
