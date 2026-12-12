using System;
using System.Collections.Generic;
using Brasov.Content;
using Brasov.Jobs;
using Brasov.Net;
using Brasov.Sim;
using Brasov.World;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>
    /// The phone (Tab): a home screen of apps on a phone-shaped panel. Calls, messages, the job board, news,
    /// banking, buses, the camera, weather, taxi and food delivery, other players online and the story log.
    /// </summary>
    public sealed class PhoneScreen : UiScreen
    {
        readonly GameSession _s;
        PhoneApp _app = PhoneApp.Home;
        string _thread, _reply = "";
        NewsItem _article;
        JobDef _job;
        Vector2 _scroll;
        bool _boardTab;
        Rect _screen;

        public override bool ShowHud => true;
        public override bool BlocksGame => true;

        public PhoneScreen(GameSession s, PhoneApp app = PhoneApp.Home)
        {
            _s = s;
            _app = app;
        }

        public override void OnOpen()
        {
            Ui.ResetFocus();
            _s.Phone.ScreenOn = true;
            GameRoot.I.Audio.Click();
            // Opening the phone answers a ringing call.
            if (_s.Phone.Call == PhoneSystem.CallState.Ringing && _s.Phone.CallIncoming) _s.Phone.Answer();
        }

        public override void OnClose()
        {
            _s.Phone.ScreenOn = false;
            Root.Input.TextFocus = false;
        }

        public override void OnBack()
        {
            if (_article != null) { _article = null; return; }
            if (_job != null) { _job = null; return; }
            if (_thread != null) { _thread = null; return; }
            if (_app != PhoneApp.Home) { Open(PhoneApp.Home); return; }
            Root.Ui.Remove(this);
        }

        void Open(PhoneApp app)
        {
            _app = app;
            _scroll = Vector2.zero;
            _thread = null;
            _article = null;
            _job = null;
            Ui.ResetFocus();
            if (app != PhoneApp.Home) _s.Save.phone.MarkRead(app);
        }

        public override void Draw()
        {
            if (Root.Input.PhonePressed && !Fresh) { Root.Ui.Remove(this); return; }
            var frame = new Rect(Ui.W - 470, Ui.H * 0.5f - 400, 400, 800);
            Ui.Rect(new Rect(frame.x - 6, frame.y - 6, frame.width + 12, frame.height + 12), new Color(0.02f, 0.02f, 0.025f, 0.98f));
            _screen = new Rect(frame.x + 10, frame.y + 44, frame.width - 20, frame.height - 100);
            var ph = _s.Save.phone;
            // Wallpaper.
            var wall = ph.wallpaper % 3 == 0 ? new Color(0.1f, 0.13f, 0.2f) : ph.wallpaper % 3 == 1 ? new Color(0.16f, 0.1f, 0.12f) : new Color(0.08f, 0.14f, 0.11f);
            Ui.Rect(new Rect(frame.x, frame.y, frame.width, frame.height), wall);
            // Status bar.
            Ui.Label(new Rect(frame.x + 18, frame.y + 8, 120, 28), _s.Time.Clock, 18, TextAnchor.MiddleLeft, Ui.Text, true);
            Ui.Label(new Rect(frame.x, frame.y + 8, frame.width - 18, 28), Mathf.RoundToInt(ph.battery * 100f) + "%", 17, TextAnchor.MiddleRight, ph.battery < 0.15f ? Ui.Bad : Ui.Text);
            Ui.Label(new Rect(frame.x, frame.y + 8, frame.width, 28), _s.Online ? "Orange 5G" : "Vodafone RO", 15, TextAnchor.MiddleCenter, Ui.Dim);

            if (_s.Phone.Dead)
            {
                Ui.Rect(_screen, Color.black);
                Ui.Label(_screen, Loc.T("Battery empty.\nCharge at home or in a car.", "Baterie descărcată.\nÎncarcă acasă sau în mașină."), 20, TextAnchor.MiddleCenter, Ui.Dim);
            }
            else if (_s.Phone.Call != PhoneSystem.CallState.None) DrawCall();
            else
            {
                switch (_app)
                {
                    case PhoneApp.Home: DrawHome(); break;
                    case PhoneApp.Contacts: DrawContacts(); break;
                    case PhoneApp.Calls: DrawCalls(); break;
                    case PhoneApp.Messages: DrawMessages(); break;
                    case PhoneApp.Jobs: DrawJobs(); break;
                    case PhoneApp.News: DrawNews(); break;
                    case PhoneApp.Bank: DrawBank(); break;
                    case PhoneApp.Bus: DrawBus(); break;
                    case PhoneApp.Gallery: DrawGallery(); break;
                    case PhoneApp.Weather: DrawWeather(); break;
                    case PhoneApp.Settings: DrawSettings(); break;
                    case PhoneApp.Online: DrawOnline(); break;
                    case PhoneApp.Story: DrawStory(); break;
                    default: DrawHome(); break;
                }
            }
            // Home button.
            if (Ui.Button(new Rect(frame.center.x - 60, frame.yMax - 48, 120, 36), _app == PhoneApp.Home ? Loc.T("Close", "Închide") : "◯", false, true, 18))
            {
                if (_app == PhoneApp.Home) Root.Ui.Remove(this);
                else Open(PhoneApp.Home);
            }
        }

        // ------------------------------------------------------------------ home

        struct AppIcon { public PhoneApp app; public LocText name; public Color color; }

        List<AppIcon> Apps()
        {
            var list = new List<AppIcon>
            {
                new AppIcon { app = PhoneApp.Contacts, name = new LocText("Contacts", "Contacte"), color = new Color(0.3f, 0.7f, 0.4f) },
                new AppIcon { app = PhoneApp.Calls, name = new LocText("Calls", "Apeluri"), color = new Color(0.25f, 0.65f, 0.35f) },
                new AppIcon { app = PhoneApp.Messages, name = new LocText("Messages", "Mesaje"), color = new Color(0.3f, 0.55f, 0.95f) },
                new AppIcon { app = PhoneApp.Jobs, name = new LocText("Jobs", "Joburi"), color = new Color(0.95f, 0.6f, 0.2f) },
                new AppIcon { app = PhoneApp.Map, name = new LocText("Map", "Hartă"), color = new Color(0.4f, 0.75f, 0.6f) },
                new AppIcon { app = PhoneApp.News, name = new LocText("News", "Știri"), color = new Color(0.85f, 0.25f, 0.25f) },
                new AppIcon { app = PhoneApp.Bank, name = new LocText("Bank", "Bancă"), color = new Color(0.95f, 0.82f, 0.2f) },
                new AppIcon { app = PhoneApp.Bus, name = new LocText("RATBV", "RATBV"), color = new Color(0.2f, 0.45f, 0.85f) },
                new AppIcon { app = PhoneApp.Camera, name = new LocText("Camera", "Cameră"), color = new Color(0.5f, 0.5f, 0.55f) },
                new AppIcon { app = PhoneApp.Gallery, name = new LocText("Gallery", "Galerie"), color = new Color(0.75f, 0.45f, 0.8f) },
                new AppIcon { app = PhoneApp.Weather, name = new LocText("Weather", "Vremea"), color = new Color(0.45f, 0.7f, 0.95f) },
                new AppIcon { app = PhoneApp.Taxi, name = new LocText("Taxi", "Taxi"), color = new Color(0.95f, 0.76f, 0.05f) },
                new AppIcon { app = PhoneApp.Food, name = new LocText("Food", "Mâncare"), color = new Color(0.95f, 0.45f, 0.3f) },
                new AppIcon { app = PhoneApp.Settings, name = new LocText("Settings", "Setări"), color = new Color(0.45f, 0.47f, 0.5f) },
            };
            if (_s.Online) list.Add(new AppIcon { app = PhoneApp.Online, name = new LocText("Players", "Jucători"), color = new Color(0.55f, 0.35f, 0.95f) });
            if (_s.Story != null) list.Add(new AppIcon { app = PhoneApp.Story, name = new LocText("Diary", "Jurnal"), color = new Color(0.7f, 0.55f, 0.35f) });
            return list;
        }

        void DrawHome()
        {
            var apps = Apps();
            int cols = 4;
            float cell = _screen.width / cols;
            for (int i = 0; i < apps.Count; i++)
            {
                var a = apps[i];
                var r = new Rect(_screen.x + (i % cols) * cell, _screen.y + 30 + (i / cols) * 112, cell, 110);
                var icon = new Rect(r.center.x - 30, r.y + 8, 60, 60);
                if (Ui.Button(icon, "", false, true)) Launch(a.app);
                Ui.Rect(new Rect(icon.x + 4, icon.y + 4, icon.width - 8, icon.height - 8), a.color);
                Ui.Label(new Rect(icon.x, icon.y, icon.width, icon.height), a.name.Value.Substring(0, 1), 26, TextAnchor.MiddleCenter, Color.white, true);
                int unread = a.app == PhoneApp.Messages ? _s.Save.phone.UnreadMessages : _s.Save.phone.Unread(a.app);
                if (unread > 0)
                {
                    Ui.Dot(new Vector2(icon.xMax - 4, icon.y + 4), 11f, Ui.Bad);
                    Ui.Label(new Rect(icon.xMax - 16, icon.y - 8, 24, 24), Mathf.Min(unread, 99).ToString(), 13, TextAnchor.MiddleCenter, Color.white, true);
                }
                Ui.Label(new Rect(r.x, icon.yMax + 4, r.width, 24), a.name.Value, 14, TextAnchor.UpperCenter, Ui.Text);
            }
            // Latest notifications at the bottom.
            var notes = _s.Save.phone.notifications;
            float y = _screen.yMax - 3 * 58;
            for (int i = notes.Count - 1, shown = 0; i >= 0 && shown < 3; i--, shown++)
            {
                var n = notes[i];
                var r = new Rect(_screen.x + 6, y, _screen.width - 12, 52);
                Ui.Rect(r, new Color(0f, 0f, 0f, 0.35f));
                Ui.Label(new Rect(r.x + 10, r.y + 4, r.width - 20, 22), n.title.Value, 15, TextAnchor.UpperLeft, n.read ? Ui.Dim : Ui.Accent, true, false);
                Ui.Label(new Rect(r.x + 10, r.y + 24, r.width - 20, 26), n.text.Value, 14, TextAnchor.UpperLeft, Ui.Text, false, false);
                y += 58;
            }
        }

        void Launch(PhoneApp app)
        {
            switch (app)
            {
                case PhoneApp.Map: Root.Ui.Replace(new MapScreen(_s)); return;
                case PhoneApp.Camera: Root.Ui.Replace(new PhotoScreen(_s)); return;
                case PhoneApp.Taxi: Root.Ui.Remove(this); _s.Phone.HandleAction("taxi:call"); return;
                case PhoneApp.Food: _s.Phone.HandleAction("food:order"); return;
            }
            Open(app);
        }

        // ------------------------------------------------------------------ helpers

        void Header(string title)
        {
            Ui.Label(new Rect(_screen.x + 12, _screen.y + 4, _screen.width - 24, 40), title, 24, TextAnchor.MiddleLeft, Ui.Text, true);
            Ui.Rect(new Rect(_screen.x + 12, _screen.y + 46, 60, 3), Ui.Accent);
        }

        Rect Body(float top = 58f) => new Rect(_screen.x + 4, _screen.y + top, _screen.width - 8, _screen.height - top - 4);

        void BeginList(Rect view, float contentHeight) => _scroll = GUI.BeginScrollView(view, _scroll, new Rect(0, 0, view.width - 18, contentHeight));

        static string When(int day, float minute, GameTime now)
        {
            var t = new GameTime(day, minute);
            if (day == now.day) return t.Clock;
            if (day == now.day - 1) return Loc.T("yesterday", "ieri");
            return t.DayOfMonth + " " + Hud.MonthName(t.Month);
        }

        // ------------------------------------------------------------------ calls

        void DrawCall()
        {
            var ph = _s.Phone;
            Ui.Rect(_screen, new Color(0.05f, 0.08f, 0.07f));
            var c = new Vector2(_screen.center.x, _screen.y + 170);
            Ui.Dot(c, 60f, Ui.AccentDark);
            string name = ph.CallName ?? "?";
            Ui.Label(new Rect(c.x - 60, c.y - 60, 120, 120), name.Length > 0 ? name.Substring(0, 1) : "?", 54, TextAnchor.MiddleCenter, Ui.Text, true);
            Ui.Label(new Rect(_screen.x, c.y + 80, _screen.width, 36), name, 26, TextAnchor.UpperCenter, Ui.Text, true);
            string status = ph.Call == PhoneSystem.CallState.Ringing ? (ph.CallIncoming ? Loc.T("Incoming call…", "Te sună…") : Loc.T("Calling…", "Se sună…"))
                : ph.Call == PhoneSystem.CallState.Dialing ? Loc.T("Calling…", "Se sună…")
                : $"{Mathf.FloorToInt(ph.CallSeconds) / 60:00}:{Mathf.FloorToInt(ph.CallSeconds) % 60:00}";
            Ui.Label(new Rect(_screen.x, c.y + 118, _screen.width, 30), status, 19, TextAnchor.UpperCenter, Ui.Good);
            if (ph.VoiceCall && ph.Call == PhoneSystem.CallState.Active && _s.Settings.pushToTalk)
                Ui.Label(new Rect(_screen.x, c.y + 160, _screen.width, 30), Hud.Key(Loc.T("Hold V to talk", "Ține V apăsat ca să vorbești"), Loc.T("Hold D-pad left to talk", "Ține săgeata stânga ca să vorbești")), 16, TextAnchor.UpperCenter, Ui.Dim);
            float by = _screen.yMax - 110;
            if (ph.Call == PhoneSystem.CallState.Ringing && ph.CallIncoming)
            {
                if (Ui.Button(new Rect(_screen.x + 30, by, 140, 60), Loc.T("Answer", "Răspunde"))) ph.Answer();
                if (Ui.Button(new Rect(_screen.xMax - 170, by, 140, 60), Loc.T("Decline", "Respinge"))) ph.Decline();
            }
            else if (Ui.Button(new Rect(_screen.center.x - 90, by, 180, 60), Loc.T("Hang up", "Închide"))) ph.HangUp();
        }

        void DrawContacts()
        {
            Header(Loc.T("Contacts", "Contacte"));
            var view = Body();
            var ids = new List<string>(_s.Save.phone.contacts);
            if (_s is OnlineSession o)
                foreach (var rp in o.Client.Players.Values)
                    if (rp.id != o.Client.MyId && !ids.Contains("player:" + rp.Name)) ids.Add("player:" + rp.Name);
            ids.Sort((a, b) => string.Compare(_s.Phone.ContactName(a), _s.Phone.ContactName(b), StringComparison.CurrentCultureIgnoreCase));
            float rowH = 64f;
            BeginList(view, ids.Count * (rowH + 4));
            float y = 0;
            foreach (var id in ids)
            {
                var c = ContactBook.Get(id);
                if (c != null && c.darkOnly && !_s.Dark) continue;
                string role = c != null ? c.role.Value : id.StartsWith("player:") ? Loc.T("Player online", "Jucător online") : id.StartsWith("boss_") ? Loc.T("Boss", "Șef") : "";
                var r = new Rect(0, y, view.width - 22, rowH);
                if (Ui.Row(new Rect(r.x, r.y, r.width - 110, r.height), _s.Phone.ContactName(id), role)) _s.Phone.Dial(id);
                if (Ui.Button(new Rect(r.xMax - 100, r.y + 8, 96, r.height - 16), Loc.T("SMS", "SMS"), false, true, 17)) { _app = PhoneApp.Messages; _thread = id; }
                y += rowH + 4;
            }
            GUI.EndScrollView();
        }

        void DrawCalls()
        {
            Header(Loc.T("Recent calls", "Apeluri recente"));
            var view = Body();
            var calls = _s.Save.phone.calls;
            float rowH = 58f;
            BeginList(view, calls.Count * (rowH + 4));
            float y = 0;
            for (int i = calls.Count - 1; i >= 0; i--)
            {
                var c = calls[i];
                string what = c.missed ? Loc.T("missed", "pierdut") : c.incoming ? Loc.T("incoming", "primit") : Loc.T("outgoing", "efectuat");
                if (Ui.Row(new Rect(0, y, view.width - 22, rowH), _s.Phone.ContactName(c.contact), what + " · " + When(c.day, c.minute, _s.Time))) _s.Phone.Dial(c.contact);
                y += rowH + 4;
            }
            GUI.EndScrollView();
        }

        void DrawMessages()
        {
            var ph = _s.Save.phone;
            if (_thread == null)
            {
                Header(Loc.T("Messages", "Mesaje"));
                var view = Body();
                var threads = ph.Threads();
                float rowH = 70f;
                BeginList(view, threads.Count * (rowH + 4));
                float y = 0;
                foreach (var t in threads)
                {
                    var conv = ph.Conversation(t);
                    var last = conv.Count > 0 ? conv[conv.Count - 1] : null;
                    bool unread = false;
                    foreach (var m in conv) if (!m.read && !m.outgoing) unread = true;
                    string preview = last != null ? last.text.Value : "";
                    if (preview != null && preview.Length > 46) preview = preview.Substring(0, 45) + "…";
                    if (Ui.Row(new Rect(0, y, view.width - 22, rowH), (unread ? "● " : "") + _s.Phone.ContactName(t), preview, last != null ? When(last.day, last.minute, _s.Time) : null)) { _thread = t; _scroll = new Vector2(0, 99999); }
                    y += rowH + 4;
                }
                GUI.EndScrollView();
                return;
            }
            Header(_s.Phone.ContactName(_thread));
            var msgs = ph.Conversation(_thread);
            foreach (var m in msgs) m.read = true;
            var body = Body();
            body.height -= 60;
            float w = body.width - 30;
            float total = 0;
            foreach (var m in msgs) total += Ui.TextHeight(m.text.Value, 16, w * 0.75f - 20) + 30;
            BeginList(body, total);
            float yy = 0;
            foreach (var m in msgs)
            {
                float h = Ui.TextHeight(m.text.Value, 16, w * 0.75f - 20) + 18;
                var r = m.outgoing ? new Rect(w * 0.25f, yy, w * 0.75f, h) : new Rect(0, yy, w * 0.75f, h);
                Ui.Rect(r, m.outgoing ? new Color(0.2f, 0.42f, 0.8f, 0.9f) : new Color(1f, 1f, 1f, 0.12f));
                Ui.Label(new Rect(r.x + 10, r.y + 8, r.width - 20, h), m.text.Value, 16, TextAnchor.UpperLeft, Ui.Text);
                yy += h + 12;
            }
            GUI.EndScrollView();
            var field = new Rect(_screen.x + 8, _screen.yMax - 54, _screen.width - 110, 44);
            GUI.SetNextControlName("sms");
            _reply = GUI.TextField(field, _reply, Protocol.MaxSmsChars);
            Root.Input.TextFocus = GUI.GetNameOfFocusedControl() == "sms";
            bool enter = Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter) && Root.Input.TextFocus;
            if (Ui.Button(new Rect(field.xMax + 6, field.y, 90, 44), Loc.T("Send", "Trimite"), false, _reply.Trim().Length > 0, 17) || enter && _reply.Trim().Length > 0)
            {
                _s.Phone.SendMessage(_thread, _reply.Trim());
                _reply = "";
                _scroll = new Vector2(0, 99999);
            }
        }

        // ------------------------------------------------------------------ jobs

        void DrawJobs()
        {
            if (_job != null) { DrawJobDetail(); return; }
            Header(Loc.T("Jobs", "Joburi"));
            var js = _s.JobState;
            float top = 58f;
            if (js.Employed)
            {
                var job = JobCatalog.Get(js.employer);
                if (job != null)
                {
                    var rank = js.Rank(job);
                    var r = new Rect(_screen.x + 8, _screen.y + top, _screen.width - 16, 96);
                    Ui.Rect(r, new Color(0f, 0f, 0f, 0.35f));
                    Ui.Label(new Rect(r.x + 10, r.y + 6, r.width - 20, 26), job.title.Value, 19, TextAnchor.UpperLeft, Ui.Accent, true, false);
                    Ui.Label(new Rect(r.x + 10, r.y + 32, r.width - 20, 22), (rank != null ? rank.title.Value + " · " : "") + job.Hours, 15, TextAnchor.UpperLeft, Ui.Dim, false, false);
                    if (!_s.Jobs.Active && Ui.Button(new Rect(r.x + 10, r.y + 58, 170, 32), Loc.T("Start shift", "Începe tura"), false, job.IsOpen(_s.Time), 16))
                    {
                        if (_s.Jobs.StartShift(job)) Root.Ui.Remove(this);
                    }
                    if (Ui.Button(new Rect(r.xMax - 150, r.y + 58, 140, 32), Loc.T("Directions", "Traseu"), false, true, 16)) _s.Markers.SetWaypoint(JobTaskGenerator.Workplace(job, _s.City));
                    top += 106f;
                }
            }
            if (_s is OnlineSession)
            {
                if (Ui.Button(new Rect(_screen.x + 8, _screen.y + top, 180, 38), Loc.T("All jobs", "Toate"), !_boardTab, true, 16)) { _boardTab = false; _scroll = Vector2.zero; }
                if (Ui.Button(new Rect(_screen.x + 194, _screen.y + top, 180, 38), Loc.T("Job board", "Comenzi"), _boardTab, true, 16)) { _boardTab = true; _scroll = Vector2.zero; }
                top += 46f;
            }
            var view = Body(top);
            if (_boardTab && _s is OnlineSession os) { DrawBoard(os, view); return; }
            var jobs = new List<JobDef>();
            foreach (var j in JobCatalog.All) if (!j.darkOnly || _s.Dark) jobs.Add(j);
            float rowH = 70f;
            BeginList(view, jobs.Count * (rowH + 4));
            float y = 0;
            foreach (var j in jobs)
            {
                bool mine = js.CanWork(j);
                bool can = JobRules.CanApply(j, _s.Qualifications, _s.CleanRecord, _s.Dark, out _);
                if (Ui.Row(new Rect(0, y, view.width - 22, rowH), (mine ? "✓ " : "") + j.title.Value, j.employer.Value + " · " + j.Hours, j.payPerTask + " lei", false, true)) { _job = j; Ui.ResetFocus(); }
                if (!can && !mine) Ui.Rect(new Rect(view.width - 30, y + 8, 4, rowH - 16), Ui.Bad);
                y += rowH + 4;
            }
            GUI.EndScrollView();
        }

        void DrawJobDetail()
        {
            var j = _job;
            Header(j.title.Value);
            float y = _screen.y + 58;
            float x = _screen.x + 12, w = _screen.width - 24;
            Ui.Label(new Rect(x, y, w, 26), j.employer.Value, 18, TextAnchor.UpperLeft, Ui.Accent, true); y += 30;
            float dh = Ui.TextHeight(j.description.Value, 16, w);
            Ui.Label(new Rect(x, y, w, dh), j.description.Value, 16, TextAnchor.UpperLeft, Ui.Text); y += dh + 10;
            Ui.Label(new Rect(x, y, w, 24), Loc.T("Hours: ", "Program: ") + j.Hours, 16, TextAnchor.UpperLeft, Ui.Dim); y += 26;
            Ui.Label(new Rect(x, y, w, 24), Loc.T("Pay: ", "Plată: ") + j.payPerTask + Loc.T(" lei per task", " lei pe sarcină") + (j.tips ? Loc.T(" + tips", " + bacșiș") : ""), 16, TextAnchor.UpperLeft, Ui.Dim); y += 26;
            if (j.requires.Length > 0)
            {
                var names = new List<string>();
                foreach (var q in j.requires)
                {
                    var c = Brasov.Sim.Qualifications.Get(q);
                    bool has = _s.Qualifications.Contains(q);
                    names.Add((has ? "✓ " : "✗ ") + (c != null ? c.name.Value : q));
                }
                string req = Loc.T("Requires: ", "Necesită: ") + string.Join(", ", names);
                float rh = Ui.TextHeight(req, 16, w);
                Ui.Label(new Rect(x, y, w, rh), req, 16, TextAnchor.UpperLeft, Ui.Dim); y += rh + 4;
            }
            if (j.needsCleanRecord) { Ui.Label(new Rect(x, y, w, 24), Loc.T("Needs a clean criminal record", "Necesită cazier curat"), 16, TextAnchor.UpperLeft, Ui.Dim); y += 26; }
            var rec = _s.JobState.Record(j.id);
            if (rec.shifts > 0) { Ui.Label(new Rect(x, y, w, 24), $"{rec.shifts} {Loc.T("shifts", "ture")} · {rec.xp} XP · {Ui.Money(rec.earned)}", 16, TextAnchor.UpperLeft, Ui.Good); y += 26; }
            float by = _screen.yMax - 120;
            bool mine = _s.JobState.CanWork(j);
            if (mine)
            {
                if (Ui.Button(new Rect(x, by, w, 50), Loc.T("Start shift", "Începe tura"), false, !_s.Jobs.Active && j.IsOpen(_s.Time)) && _s.Jobs.StartShift(j)) { Root.Ui.Remove(this); return; }
                if (!j.IsGig && Ui.Button(new Rect(x, by + 58, w * 0.48f, 44), Loc.T("Quit job", "Demisionează"), false, true, 17)) { _s.QuitJob(); _s.Toast(new LocText("You quit.", "Ai demisionat.")); }
            }
            else if (Ui.Button(new Rect(x, by, w, 50), j.IsGig ? Loc.T("Sign up in the app", "Înscrie-te în aplicație") : Loc.T("Send application", "Trimite CV-ul")))
            {
                bool ok = _s.Hire(j, out var reason);
                _s.Toast(reason, ok ? Ui.Good : Ui.Bad);
            }
            if (Ui.Button(new Rect(x + w * 0.52f, by + 58, w * 0.48f, 44), Loc.T("Directions", "Traseu"), false, true, 17)) _s.Markers.SetWaypoint(JobTaskGenerator.Workplace(j, _s.City));
        }

        void DrawBoard(OnlineSession os, Rect view)
        {
            var offers = new List<JobOffer>();
            foreach (var o in os.Client.Offers) if (o.claimedBy < 0) offers.Add(o);
            if (offers.Count == 0) { Ui.Label(new Rect(view.x + 8, view.y + 8, view.width - 16, 60), Loc.T("No orders right now. Check back soon.", "Nicio comandă acum. Revino curând."), 17, TextAnchor.UpperLeft, Ui.Dim); return; }
            float rowH = 70f;
            BeginList(view, offers.Count * (rowH + 4));
            float y = 0;
            foreach (var o in offers)
            {
                var j = JobCatalog.Get(o.jobId);
                if (j == null) continue;
                bool can = _s.JobState.CanWork(j);
                string where = BrasovMap.DistrictNameAt(o.from) + " → " + BrasovMap.DistrictNameAt(o.to);
                if (Ui.Row(new Rect(0, y, view.width - 22, rowH), j.title.Value + $" · {o.distanceKm:0.0} km", where, o.pay + " lei", false, can && !_s.Jobs.Active) && os.TakeOffer(o))
                {
                    Root.Ui.Remove(this);
                    GUI.EndScrollView();
                    return;
                }
                y += rowH + 4;
            }
            GUI.EndScrollView();
        }

        // ------------------------------------------------------------------ news

        void DrawNews()
        {
            if (_article != null)
            {
                var a = _article;
                a.read = true;
                Header(Loc.T("Brașov News", "Știri Brașov"));
                var body = Body();
                float w = body.width - 30;
                float hh = Ui.TextHeight(a.headline.Value, 22, w);
                float bh = Ui.TextHeight(a.body.Value, 17, w);
                BeginList(body, hh + bh + 120);
                Ui.Label(new Rect(4, 4, w, hh), a.headline.Value, 22, TextAnchor.UpperLeft, Ui.Text, true);
                Ui.Label(new Rect(4, hh + 12, w, 22), (a.source ?? "") + " · " + When(a.day, a.minute, _s.Time), 14, TextAnchor.UpperLeft, Ui.Dim);
                Ui.Label(new Rect(4, hh + 44, w, bh), a.body.Value, 17, TextAnchor.UpperLeft, Ui.Text);
                if (a.hasLocation && Ui.Button(new Rect(4, hh + bh + 60, w, 44), Loc.T("Show on the map", "Arată pe hartă"), false, true, 17)) { _s.Markers.SetWaypoint(a.location); _s.Toast(new LocText("Waypoint set.", "Destinație setată.")); }
                GUI.EndScrollView();
                return;
            }
            Header(Loc.T("Brașov News", "Știri Brașov"));
            var view = Body();
            var items = new List<NewsItem>(_s.Save.news.Visible(_s.Dark));
            float rowH = 84f;
            BeginList(view, items.Count * (rowH + 4));
            float y = 0;
            foreach (var n in items)
            {
                string head = n.headline.Value;
                if (Ui.Row(new Rect(0, y, view.width - 22, rowH), (n.read ? "" : "● ") + Short(head, 60), (n.source ?? "") + " · " + When(n.day, n.minute, _s.Time))) { _article = n; _scroll = Vector2.zero; }
                if (n.importance >= 3) Ui.Rect(new Rect(0, y + 8, 4, rowH - 16), Ui.Bad);
                y += rowH + 4;
            }
            GUI.EndScrollView();
        }

        static string Short(string s, int n) => s == null || s.Length <= n ? s : s.Substring(0, n - 1) + "…";

        // ------------------------------------------------------------------ bank

        void DrawBank()
        {
            Header(Loc.T("Bank", "Bancă"));
            var w = _s.Save.wallet;
            float x = _screen.x + 12, y = _screen.y + 62, wd = _screen.width - 24;
            Ui.Label(new Rect(x, y, wd, 26), Loc.T("Current account", "Cont curent"), 16, TextAnchor.UpperLeft, Ui.Dim); y += 24;
            Ui.Label(new Rect(x, y, wd, 40), Ui.Money(_s.Bank), 32, TextAnchor.UpperLeft, Ui.Text, true); y += 44;
            Ui.Label(new Rect(x, y, wd, 24), Loc.T("Cash: ", "Numerar: ") + Ui.Money(_s.Cash), 17, TextAnchor.UpperLeft, Ui.Accent); y += 34;
            var unpaid = new List<Bill>();
            foreach (var b in w.bills) if (!b.paid) unpaid.Add(b);
            if (unpaid.Count > 0)
            {
                Ui.Label(new Rect(x, y, wd, 24), Loc.T("Bills to pay", "Facturi de plată"), 17, TextAnchor.UpperLeft, Ui.Bad, true); y += 28;
                foreach (var b in unpaid)
                {
                    if (y > _screen.y + 380) break;
                    bool overdue = _s.Time.day > b.dueDay;
                    if (Ui.Row(new Rect(x, y, wd, 56), b.description.Value, overdue ? Loc.T("Overdue · tap to pay", "Restantă · atinge pentru plată") : Loc.T("Tap to pay", "Atinge pentru plată"), Ui.Money(b.amount))) _s.PayBill(b);
                    y += 60;
                }
                y += 6;
            }
            Ui.Label(new Rect(x, y, wd, 24), Loc.T("Recent transactions", "Tranzacții recente"), 17, TextAnchor.UpperLeft, Ui.Text, true); y += 28;
            var view = new Rect(_screen.x + 4, y, _screen.width - 8, _screen.yMax - y - 4);
            var h = w.history;
            int count = Mathf.Min(40, h.Count);
            BeginList(view, count * 46);
            float yy = 0;
            for (int i = h.Count - 1; i >= h.Count - count; i--)
            {
                var t = h[i];
                Ui.Label(new Rect(8, yy, view.width - 150, 22), t.what.Value, 15, TextAnchor.UpperLeft, Ui.Text, false, false);
                Ui.Label(new Rect(8, yy + 20, view.width - 150, 20), When(t.day, t.minute, _s.Time), 13, TextAnchor.UpperLeft, Ui.Dim, false, false);
                Ui.Label(new Rect(0, yy, view.width - 30, 40), (t.amount > 0 ? "+" : "") + Ui.Money(t.amount), 16, TextAnchor.MiddleRight, t.amount > 0 ? Ui.Good : Ui.Text, true, false);
                yy += 46;
            }
            GUI.EndScrollView();
        }

        // ------------------------------------------------------------------ buses

        void DrawBus()
        {
            Header("RATBV");
            var view = Body();
            var lines = BrasovMap.BusLines;
            float total = 0;
            foreach (var l in lines) total += 40 + l.stopIds.Count * 34;
            BeginList(view, total);
            float y = 0;
            foreach (var l in lines)
            {
                Ui.Rect(new Rect(4, y + 6, 28, 28), l.color.ToUnity());
                Ui.Label(new Rect(40, y + 4, view.width - 60, 32), l.name.Value, 18, TextAnchor.MiddleLeft, Ui.Text, true, false);
                y += 40;
                foreach (var id in l.stopIds)
                {
                    var st = BrasovMap.Stop(id);
                    if (st == null) continue;
                    if (Ui.Button(new Rect(20, y, view.width - 44, 30), st.name, false, true, 15)) { _s.Markers.SetWaypoint(st.position); _s.Toast(new LocText("Stop marked: " + st.name, "Stație marcată: " + st.name)); }
                    y += 34;
                }
            }
            GUI.EndScrollView();
        }

        // ------------------------------------------------------------------ gallery, weather, settings, online, story

        void DrawGallery()
        {
            Header(Loc.T("Gallery", "Galerie"));
            var view = Body();
            var photos = _s.Save.phone.photos;
            if (photos.Count == 0) { Ui.Label(new Rect(view.x + 8, view.y + 8, view.width - 16, 60), Loc.T("No photos yet. Use the Camera app.", "Nicio fotografie încă. Folosește aplicația Cameră."), 17, TextAnchor.UpperLeft, Ui.Dim); return; }
            float rowH = 70f;
            BeginList(view, photos.Count * (rowH + 4));
            float y = 0;
            for (int i = photos.Count - 1; i >= 0; i--)
            {
                var p = photos[i];
                var names = new List<string>();
                foreach (var t in p.tags) names.Add(TagName(t));
                string subject = names.Count > 0 ? string.Join(", ", names) : Loc.T("Brașov", "Brașov");
                Ui.Rect(new Rect(4, y + 6, 58, 58), new Color(0.3f, 0.35f, 0.4f));
                Ui.Label(new Rect(70, y + 4, view.width - 96, 30), Short(subject, 40), 16, TextAnchor.UpperLeft, Ui.Text, true, false);
                Ui.Label(new Rect(70, y + 32, view.width - 96, 24), BrasovMap.DistrictNameAt(p.pos) + " · " + When(p.day, p.minute, _s.Time), 14, TextAnchor.UpperLeft, Ui.Dim, false, false);
                y += rowH + 4;
            }
            GUI.EndScrollView();
        }

        static string TagName(string tag)
        {
            if (tag.StartsWith("site:")) return Loc.T("construction site", "șantier");
            if (tag.StartsWith("place:")) return StoryCatalog.PlaceName(tag.Substring(6)).Value;
            var lm = BrasovMap.Landmark(tag.StartsWith("landmark:") ? tag.Substring(9) : tag);
            return lm != null ? lm.name.Value : tag;
        }

        void DrawWeather()
        {
            Header(Loc.T("Weather · Brașov", "Vremea · Brașov"));
            var w = _s.Weather;
            float x = _screen.x + 12, y = _screen.y + 70, wd = _screen.width - 24;
            Ui.Icon(new Rect(x, y, 90, 90), WeatherModel.Icon(w.kind), new Color(0.85f, 0.87f, 0.9f));
            Ui.Label(new Rect(x + 100, y + 4, wd - 100, 50), Mathf.RoundToInt(w.temperature) + "°C", 44, TextAnchor.UpperLeft, Ui.Text, true);
            Ui.Label(new Rect(x + 100, y + 56, wd - 100, 30), WeatherModel.Describe(w.kind).Value, 19, TextAnchor.UpperLeft, Ui.Dim);
            y += 110;
            Ui.Label(new Rect(x, y, wd, 24), Loc.T("Wind ", "Vânt ") + Mathf.RoundToInt(w.wind * 60f) + " km/h · " + Loc.T("Snow on the ground ", "Strat de zăpadă ") + Mathf.RoundToInt(w.snowCover * 40f) + " cm", 15, TextAnchor.UpperLeft, Ui.Dim);
            y += 40;
            for (int d = 1; d <= 4; d++)
            {
                var day = WeatherModel.ForDay(_s.Save.seed, _s.Time.day + d);
                var t = new GameTime(_s.Time.day + d, 720f);
                var r = new Rect(x, y, wd, 70);
                Ui.Rect(r, new Color(0f, 0f, 0f, 0.3f));
                Ui.Label(new Rect(r.x + 10, r.y + 6, 160, 26), Hud.WeekdayName(t.Weekday), 18, TextAnchor.UpperLeft, Ui.Text, true);
                Ui.Label(new Rect(r.x + 10, r.y + 36, 200, 24), WeatherModel.Describe(day.afternoon).Value, 15, TextAnchor.UpperLeft, Ui.Dim);
                Ui.Icon(new Rect(r.xMax - 150, r.y + 10, 50, 50), WeatherModel.Icon(day.afternoon), new Color(0.85f, 0.87f, 0.9f));
                Ui.Label(new Rect(r.xMax - 96, r.y, 86, r.height), Mathf.RoundToInt(day.maxTemp) + "° / " + Mathf.RoundToInt(day.minTemp) + "°", 17, TextAnchor.MiddleRight, Ui.Text);
                y += 78;
            }
        }

        void DrawSettings()
        {
            Header(Loc.T("Settings", "Setări"));
            var ph = _s.Save.phone;
            float x = _screen.x + 8, y = _screen.y + 66, w = _screen.width - 16;
            ph.silent = Ui.Toggle(new Rect(x, y, w, 50), Loc.T("Silent mode", "Mod silențios"), ph.silent); y += 58;
            ph.wallpaper = Ui.Selector(new Rect(x, y, w, 50), Loc.T("Wallpaper", "Fundal"), ph.wallpaper % 3, new[] { Loc.T("Night", "Noapte"), Loc.T("Wine", "Vișiniu"), Loc.T("Forest", "Pădure") }); y += 58;
            if (Ui.Button(new Rect(x, y, w, 50), Loc.T("Game settings", "Setările jocului"), false, true, 18)) Root.Ui.Push(new SettingsScreen());
        }

        void DrawOnline()
        {
            var os = _s as OnlineSession;
            if (os == null) return;
            Header(Loc.T("Players online", "Jucători online") + " · " + os.Client.OnlineCount);
            var view = Body();
            var players = new List<RemotePlayer>();
            foreach (var rp in os.Client.Players.Values) if (rp.id != os.Client.MyId) players.Add(rp);
            float rowH = 96f;
            BeginList(view, players.Count * (rowH + 6));
            float y = 0;
            foreach (var rp in players)
            {
                var r = new Rect(0, y, view.width - 22, rowH);
                Ui.Rect(r, new Color(0f, 0f, 0f, 0.3f));
                Ui.Label(new Rect(r.x + 10, r.y + 6, r.width - 20, 26), rp.Name, 18, TextAnchor.UpperLeft, Ui.Text, true, false);
                string where = rp.hasState ? BrasovMap.DistrictNameAt(new V2(rp.latest.pos.x, rp.latest.pos.z)) : "";
                Ui.Label(new Rect(r.x + 10, r.y + 30, r.width - 20, 22), (string.IsNullOrEmpty(rp.info.job) ? "" : rp.info.job + " · ") + where, 14, TextAnchor.UpperLeft, Ui.Dim, false, false);
                float bw = (r.width - 40) / 3f;
                if (Ui.Button(new Rect(r.x + 10, r.y + 56, bw, 32), Loc.T("Call", "Sună"), false, true, 15)) _s.Phone.Dial("player:" + rp.Name);
                if (Ui.Button(new Rect(r.x + 20 + bw, r.y + 56, bw, 32), "SMS", false, true, 15)) { _app = PhoneApp.Messages; _thread = "player:" + rp.Name; }
                if (Ui.Button(new Rect(r.x + 30 + bw * 2, r.y + 56, bw, 32), Loc.T("Send 50", "Trimite 50"), false, _s.Money >= 50, 15))
                {
                    os.Client.Transfer(rp.Name, 50, "");
                    _s.Toast(new LocText("Sent 50 lei to " + rp.Name, "Ai trimis 50 de lei lui " + rp.Name));
                }
                y += rowH + 6;
            }
            GUI.EndScrollView();
        }

        void DrawStory()
        {
            Header(Loc.T("Diary", "Jurnal"));
            var st = _s.Save.story;
            float x = _screen.x + 12, y = _screen.y + 66, w = _screen.width - 24;
            var ch = st.Chapter;
            if (ch != null)
            {
                Ui.Label(new Rect(x, y, w, 26), Loc.T("Chapter ", "Capitolul ") + ch.number, 16, TextAnchor.UpperLeft, Ui.Accent, true); y += 26;
                Ui.Label(new Rect(x, y, w, 30), ch.title.Value, 21, TextAnchor.UpperLeft, Ui.Text, true); y += 36;
                float ih = Ui.TextHeight(ch.intro.Value, 15, w);
                Ui.Label(new Rect(x, y, w, Mathf.Min(ih, 200)), ch.intro.Value, 15, TextAnchor.UpperLeft, Ui.Dim); y += Mathf.Min(ih, 200) + 10;
            }
            Ui.Label(new Rect(x, y, w, 24), Loc.T("Now:", "Acum:"), 16, TextAnchor.UpperLeft, Ui.Accent, true); y += 24;
            string obj = st.finished ? Loc.T("The story is complete.", "Povestea s-a încheiat.") : st.ObjectiveText.Value;
            float oh = Ui.TextHeight(obj, 17, w);
            Ui.Label(new Rect(x, y, w, oh), obj, 17, TextAnchor.UpperLeft, Ui.Text); y += oh + 14;
            if (st.path != StoryPath.Undecided) { Ui.Label(new Rect(x, y, w, 24), Loc.T("Path: ", "Drum: ") + (st.path == StoryPath.Dark ? Loc.T("the Garages", "Garajele") : Loc.T("the honest way", "calea cinstită")), 16, TextAnchor.UpperLeft, Ui.Dim); y += 30; }
            Ui.Label(new Rect(x, y, w, 24), Loc.T("People", "Oameni"), 16, TextAnchor.UpperLeft, Ui.Accent, true); y += 26;
            foreach (var kv in st.relationships)
            {
                if (y > _screen.yMax - 30) break;
                Ui.Label(new Rect(x, y, w * 0.6f, 24), Cast.NameOf(kv.Key, _s.PlayerName), 16, TextAnchor.UpperLeft, Ui.Text);
                Ui.Bar(new Rect(x + w * 0.62f, y + 8, w * 0.38f, 8), (kv.Value + 100) / 200f, kv.Value >= 0 ? Ui.Good : Ui.Bad);
                y += 26;
            }
        }
    }

    /// <summary>The phone camera: a viewfinder over the world; click to take a photo.</summary>
    public sealed class PhotoScreen : UiScreen
    {
        readonly GameSession _s;
        float _flash;
        string _last;
        public override bool BlocksGame => false;
        public override bool WantsCursor => false;
        public PhotoScreen(GameSession s) { _s = s; }

        public override void OnOpen() => Root.Rig.Photo(true);
        public override void OnClose() => Root.Rig.Photo(false);

        public override void Update(float dt)
        {
            _flash = Mathf.Max(0f, _flash - dt * 3f);
            var input = Root.Input;
            if (!Fresh && (input.PrimaryClick || input.InteractPressed)) Shoot();
            if (input.PhonePressed && !Fresh) Root.Ui.Remove(this);
        }

        void Shoot()
        {
            var cam = Root.Rig.Cam;
            float vfov = cam.fieldOfView;
            float hfov = 2f * Mathf.Atan(Mathf.Tan(vfov * 0.5f * Mathf.Deg2Rad) * cam.aspect) * Mathf.Rad2Deg;
            var tags = _s.Phone.TakePhoto(cam.transform.position, cam.transform.eulerAngles.y, hfov);
            if (tags == null) return;
            _flash = 1f;
            var names = new List<string>();
            foreach (var t in tags) names.Add(t.StartsWith("site:") ? Loc.T("construction site", "șantier") : t);
            _last = names.Count > 0 ? string.Join(", ", names) : Loc.T("Saved to the gallery", "Salvată în galerie");
        }

        public override void Draw()
        {
            float m = 60f;
            var c = new Color(1f, 1f, 1f, 0.8f);
            // Corner brackets and a centre cross.
            Ui.Rect(new Rect(m, m, 60, 3), c); Ui.Rect(new Rect(m, m, 3, 60), c);
            Ui.Rect(new Rect(Ui.W - m - 60, m, 60, 3), c); Ui.Rect(new Rect(Ui.W - m - 3, m, 3, 60), c);
            Ui.Rect(new Rect(m, Ui.H - m - 3, 60, 3), c); Ui.Rect(new Rect(m, Ui.H - m - 60, 3, 60), c);
            Ui.Rect(new Rect(Ui.W - m - 60, Ui.H - m - 3, 60, 3), c); Ui.Rect(new Rect(Ui.W - m - 3, Ui.H - m - 60, 3, 60), c);
            Ui.Rect(new Rect(Ui.W * 0.5f - 15, Ui.H * 0.5f - 1, 30, 2), c);
            Ui.Rect(new Rect(Ui.W * 0.5f - 1, Ui.H * 0.5f - 15, 2, 30), c);
            Ui.Shadowed(new Rect(0, Ui.H - m - 50, Ui.W, 30), Hud.Key(Loc.T("Click: photo · Scroll: zoom · Esc: back", "Click: poză · Rotiță: zoom · Esc: înapoi"), Loc.T("RT: photo · B: back", "RT: poză · B: înapoi")), 18, TextAnchor.UpperCenter, Ui.Text, false);
            Ui.Shadowed(new Rect(0, m + 10, Ui.W, 30), "×" + Root.Rig.PhotoZoom.ToString("0.0"), 20, TextAnchor.UpperCenter, Ui.Accent);
            if (_last != null) Ui.Shadowed(new Rect(0, Ui.H - m - 90, Ui.W, 30), _last, 18, TextAnchor.UpperCenter, Ui.Good, false);
            if (_flash > 0f) Ui.Rect(new Rect(0, 0, Ui.W, Ui.H), new Color(1f, 1f, 1f, _flash * 0.8f));
        }
    }
}
