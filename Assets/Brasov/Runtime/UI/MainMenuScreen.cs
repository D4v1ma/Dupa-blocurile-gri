using System;
using System.Collections.Generic;
using Brasov.Net;
using Brasov.Sim;
using Brasov.World;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>Shared layout for the main menu pages: a dark band on the left over the flyover of the city.</summary>
    static class MenuLayout
    {
        public const float Left = 90f;
        public const float Top = 250f;

        /// <summary>The panel a sub-page draws into, below the game's title.</summary>
        public static Rect Page(float width) => new Rect(Left, Top, Mathf.Min(width, Ui.W - Left * 2f), Ui.H - Top - 60f);

        public static void Backdrop()
        {
            // A soft dark gradient on the left so text reads over any shot of the city.
            const int steps = 18;
            float w = Mathf.Min(1100f, Ui.W * 0.7f);
            for (int i = 0; i < steps; i++)
            {
                float k = i / (float)steps;
                Ui.Rect(new Rect(w * k, 0, w / steps + 1f, Ui.H), new Color(0f, 0f, 0f, 0.62f * Mathf.Pow(1f - k, 1.6f)));
            }
            Ui.Rect(new Rect(0, Ui.H - 120f, Ui.W, 120f), new Color(0f, 0f, 0f, 0.25f));
        }

        public static void Logo()
        {
            Ui.Shadowed(new Rect(Left, 70, 1200, 90), "După Blocurile Gri", 70, TextAnchor.UpperLeft, Ui.Text);
            Ui.Rect(new Rect(Left + 4, 160, 140, 5), Ui.Accent);
            var root = GameRoot.I;
            var t = root.MenuTime;
            var w = root.MenuWeather;
            string line = $"Brașov · {t.DateString} · {WeatherModel.Describe(w.kind).Value} · {Mathf.RoundToInt(w.temperature)}°C";
            Ui.Shadowed(new Rect(Left + 2, 178, 1200, 34), line, 22, TextAnchor.UpperLeft, new Color(0.9f, 0.88f, 0.82f), false);
        }

        /// <summary>
        /// True when <paramref name="page"/> is the menu page in front: on top, or only covered by a dialog
        /// (a question, a message, the host settings). Pages under another page are not drawn.
        /// </summary>
        public static bool IsActivePage(UiScreen page)
        {
            var ui = GameRoot.I.Ui;
            for (int i = 0; i < ui.Count; i++)
            {
                var s = ui.At(i);
                if (s is ConfirmScreen || s is MessageScreen || s is HostGameScreen) continue;
                return s == page;
            }
            return false;
        }

        public static bool BackButton(Rect page)
        {
            return Ui.Button(new Rect(page.x, page.yMax - 56, 200, 52), "‹ " + Loc.T("Back", "Înapoi"));
        }

        public static string SavedAgo(DateTime saved)
        {
            var span = DateTime.Now - saved;
            if (span.TotalMinutes < 1) return Loc.T("just now", "chiar acum");
            if (span.TotalHours < 1) return Loc.T($"{(int)span.TotalMinutes} min ago", $"acum {(int)span.TotalMinutes} min");
            if (span.TotalDays < 1) return Loc.T($"{(int)span.TotalHours} h ago", $"acum {(int)span.TotalHours} h");
            return saved.ToString("dd.MM.yyyy HH:mm");
        }
    }

    /// <summary>
    /// The title screen: continue, story, sandbox, online, settings, credits, quit - over a slow flyover of
    /// Brașov at the real date and close to sunset.
    /// </summary>
    public sealed class MainMenuScreen : UiScreen
    {
        SaveSystem.SlotInfo _continue;
        bool _wasTop;
        float _appear;

        public override void OnOpen()
        {
            RefreshContinue();
            _appear = 0f;
        }

        void RefreshContinue()
        {
            _continue = null;
            foreach (var mode in new[] { GameMode.Story, GameMode.Sandbox })
                foreach (var info in SaveSystem.List(mode))
                    if (info.exists && !info.broken && (_continue == null || info.saved > _continue.saved)) _continue = info;
        }

        public override void Update(float dt)
        {
            _appear = Mathf.Min(1f, _appear + dt * 1.5f);
            bool top = Root.Ui.Top == this;
            // Back from a sub-page: a save may have been deleted or created.
            if (top && !_wasTop) RefreshContinue();
            _wasTop = top;
        }

        public override void Draw()
        {
            MenuLayout.Backdrop();
            MenuLayout.Logo();
            DrawFooter();
            if (!MenuLayout.IsActivePage(this)) return;

            float x = MenuLayout.Left, y = MenuLayout.Top + 10f, w = 520f, h = 58f;
            float slide = (1f - _appear) * -60f;
            x += slide;

            if (_continue != null)
            {
                string who = string.IsNullOrEmpty(_continue.save.playerName) ? "" : _continue.save.playerName + " · ";
                if (Ui.Row(new Rect(x, y, w, 84), Loc.T("Continue", "Continuă"), who + _continue.summary)) Continue();
                y += 84 + 14;
            }
            if (Ui.Button(new Rect(x, y, w, h), Loc.T("Story", "Poveste"))) Root.Ui.Push(new SaveSlotsScreen(GameMode.Story));
            y += h + 10;
            if (Ui.Button(new Rect(x, y, w, h), Loc.T("Sandbox", "Sandbox"))) Root.Ui.Push(new SaveSlotsScreen(GameMode.Sandbox));
            y += h + 10;
            if (Ui.Button(new Rect(x, y, w, h), Loc.T("Online", "Online"))) Root.Ui.Push(new ServerBrowserScreen());
            y += h + 24;
            if (Ui.Button(new Rect(x, y, w, h), Loc.T("Settings", "Setări"))) Root.Ui.Push(new SettingsScreen());
            y += h + 10;
            if (Ui.Button(new Rect(x, y, w, h), Loc.T("Credits", "Credite"))) Root.Ui.Push(new CreditsScreen());
            y += h + 10;
            if (Ui.Button(new Rect(x, y, w, h), Loc.T("Quit", "Ieșire"))) Root.Quit();
        }

        void DrawFooter()
        {
            float y = Ui.H - 52f;
            string dark = Root.Settings.darkContent ? Loc.T("18+ content on", "Conținut 18+ pornit") : Loc.T("18+ content off", "Conținut 18+ oprit");
            Ui.Label(new Rect(MenuLayout.Left, y, 700, 30), $"v{GameRoot.Version} · {dark}", 17, TextAnchor.MiddleLeft, Ui.Dim);

            if (MenuLayout.IsActivePage(this))
            {
                // Quick language switch.
                float bx = Ui.W - 250f;
                bool ro = Root.Settings.language == Language.Romanian;
                if (Ui.Button(new Rect(bx, y - 6, 100, 42), "Română", ro, true, 18) && !ro) SetLanguage(Language.Romanian);
                if (Ui.Button(new Rect(bx + 110, y - 6, 100, 42), "English", !ro, true, 18) && ro) SetLanguage(Language.English);
            }

            if (HostedServer.Running)
            {
                var cfg = HostedServer.Config;
                string text = Loc.T($"Hosting “{cfg.name}” · {HostedServer.Server.OnlineCount} online", $"Găzduiești „{cfg.name}” · {HostedServer.Server.OnlineCount} online");
                Ui.Label(new Rect(MenuLayout.Left, y - 34, 700, 30), text, 17, TextAnchor.MiddleLeft, Ui.Good);
            }
        }

        void SetLanguage(Language l)
        {
            var s = Root.Settings.Clone();
            s.language = l;
            Root.UseSettings(s);
        }

        void Continue()
        {
            var save = SaveSystem.Load(_continue.slot, out string error);
            if (save == null)
            {
                Root.Ui.Push(new MessageScreen(new LocText("Could not load", "Nu s-a putut încărca"), new LocText(error ?? "?", error ?? "?")));
                RefreshContinue();
                return;
            }
            Root.StartSession(new LocalSession(save, false));
        }

        public override void OnBack()
        {
            Root.Ui.Push(new ConfirmScreen(new LocText("Quit the game?", "Ieși din joc?"), new LocText("See you around the blocks.", "Ne vedem printre blocuri."),
                new LocText("Quit", "Ieșire"), new LocText("Stay", "Rămân"), () => Root.Quit()));
        }
    }

    /// <summary>Three save slots for story or sandbox: load, start a new game, delete.</summary>
    public sealed class SaveSlotsScreen : UiScreen
    {
        readonly GameMode _mode;
        List<SaveSystem.SlotInfo> _slots = new List<SaveSystem.SlotInfo>();
        bool _wasTop;

        public SaveSlotsScreen(GameMode mode) { _mode = mode; }

        public override void OnOpen() => Refresh();

        void Refresh() => _slots = SaveSystem.List(_mode);

        public override void Update(float dt)
        {
            bool top = Root.Ui.Top == this;
            if (top && !_wasTop) Refresh();
            _wasTop = top;
        }

        public override void Draw()
        {
            if (!MenuLayout.IsActivePage(this)) return;
            var page = MenuLayout.Page(900f);
            bool story = _mode == GameMode.Story;
            Ui.Title(new Rect(page.x, page.y, page.width, 60), story ? Loc.T("Story", "Poveste") : Loc.T("Sandbox", "Sandbox"),
                story ? Loc.T("You arrive at the railway station with a suitcase and 180 lei. Find work, a home and your own way in Brașov.",
                              "Ajungi în gară cu o valiză și 180 de lei. Găsește-ți de lucru, o casă și propriul drum în Brașov.")
                      : Loc.T("The whole city with your rules: every job open, your own car, money, time and weather as you like them.",
                              "Tot orașul, cu regulile tale: toate joburile deschise, mașina ta, bani, timp și vreme cum vrei."));

            float y = page.y + 120f;
            float rowW = page.width - 160f;
            for (int i = 0; i < _slots.Count; i++)
            {
                var info = _slots[i];
                var r = new Rect(page.x, y, rowW, 96);
                string slotName = Loc.T("Slot", "Slot") + " " + (i + 1);
                if (info.exists && !info.broken)
                {
                    string title = slotName + " · " + (string.IsNullOrEmpty(info.save.playerName) ? "?" : info.save.playerName);
                    string sub = info.summary + "\n" + Loc.T("Saved ", "Salvat ") + MenuLayout.SavedAgo(info.saved);
                    if (Ui.Row(r, title, sub)) Load(info);
                    if (Ui.Button(new Rect(r.xMax + 10, y + 22, 140, 52), Loc.T("Delete", "Șterge"), false, true, 18)) AskDelete(info, i);
                }
                else if (info.broken)
                {
                    Ui.Row(r, slotName + " · " + Loc.T("Damaged save", "Salvare deteriorată"), info.summary, null, false, false);
                    if (Ui.Button(new Rect(r.xMax + 10, y + 22, 140, 52), Loc.T("Delete", "Șterge"), false, true, 18)) AskDelete(info, i);
                }
                else
                {
                    if (Ui.Row(r, slotName + " · " + Loc.T("Empty", "Liber"), Loc.T("Start a new game here", "Începe un joc nou aici"), "+"))
                        Root.Ui.Push(new NewGameScreen(_mode, info.slot));
                }
                y += 96 + 12;
            }

            if (MenuLayout.BackButton(page)) OnBack();
        }

        void Load(SaveSystem.SlotInfo info)
        {
            var save = SaveSystem.Load(info.slot, out string error);
            if (save == null)
            {
                Root.Ui.Push(new MessageScreen(new LocText("Could not load", "Nu s-a putut încărca"), new LocText(error ?? "?", error ?? "?")));
                return;
            }
            Root.StartSession(new LocalSession(save, false));
        }

        void AskDelete(SaveSystem.SlotInfo info, int index)
        {
            Root.Ui.Push(new ConfirmScreen(new LocText($"Delete slot {index + 1}?", $"Ștergi slotul {index + 1}?"),
                new LocText("The save is gone for good.", "Salvarea se pierde definitiv."),
                new LocText("Delete", "Șterge"), new LocText("Keep", "Păstrează"),
                () => { SaveSystem.Delete(info.slot); Refresh(); }, null, true));
        }
    }

    /// <summary>
    /// New story or sandbox game: name, look (with a live 3D preview standing outside the block),
    /// the optional 18+ content and, for sandbox, the world rules.
    /// </summary>
    public sealed class NewGameScreen : UiScreen
    {
        readonly GameMode _mode;
        readonly string _slot;
        string _name;
        Appearance _look;
        bool _dark;
        readonly SandboxSettings _sandbox = new SandboxSettings { allJobsUnlocked = true };
        int _tab;
        Vector2 _scroll;

        CharacterPuppet _puppet;
        string _builtLook;
        Vector3 _spot, _camPos, _camLook;
        float _faceYaw, _baseYaw;

        static readonly string[] NamesM = { "Andrei", "Mihai", "Radu", "Vlad", "Alexandru", "Ionuț", "Bogdan", "Cristi" };
        static readonly string[] NamesF = { "Ioana", "Elena", "Ana", "Maria", "Andreea", "Bianca", "Cristina", "Raluca" };

        public NewGameScreen(GameMode mode, string slot)
        {
            _mode = mode;
            _slot = slot;
        }

        public override void OnOpen()
        {
            var rng = new Rng((ulong)DateTime.Now.Ticks);
            _look = Root.Settings.appearance != null ? Root.Settings.appearance.Clone() : Appearance.Random(rng);
            _name = !string.IsNullOrEmpty(Root.Settings.playerName) ? Root.Settings.playerName : (_look.gender == 0 ? rng.Pick(NamesM) : rng.Pick(NamesF));
            _dark = Root.Settings.darkContent;
            SpawnPreview();
        }

        public override void OnClose()
        {
            if (_puppet != null) UnityEngine.Object.Destroy(_puppet.gameObject);
            _puppet = null;
            Root.ResumeMenuCamera();
        }

        void SpawnPreview()
        {
            var world = Root.World;
            if (world == null || !world.Ready) return;
            var lm = BrasovMap.Landmark("player_home");
            V2 p = lm != null ? lm.position : V2.Zero;
            float yaw = lm != null ? lm.yaw : 0f;
            V2 fwd = V2.FromHeading(yaw);
            V2 charPos = p + fwd * 4f;
            _spot = new Vector3(charPos.x, world.GroundHeight(charPos.x, charPos.y), charPos.y);
            _baseYaw = yaw * Mathf.Rad2Deg;
            _faceYaw = _baseYaw + 20f;

            V2 camPos2 = charPos + fwd * 3.4f;
            _camPos = new Vector3(camPos2.x, world.GroundHeight(camPos2.x, camPos2.y) + 1.45f, camPos2.y);
            var chest = _spot + Vector3.up * 1.05f;
            var forward = (chest - _camPos);
            forward.y = 0f;
            var right = Vector3.Cross(Vector3.up, forward.normalized).normalized;
            // Look a little to the left of the character so they stand in the right half, next to the panel.
            _camLook = chest - right * 0.85f;
            Root.Rig.Fixed(_camPos, _camLook, 42f);

            _puppet = CharacterPuppet.Create(_look, null, Layers.Npc, 0);
            _puppet.transform.position = _spot;
            _builtLook = LookKey(_look);
        }

        static string LookKey(Appearance a) => $"{a.gender}/{a.skinTone}/{a.hairStyle}/{a.hairColor}/{a.topColor}/{a.bottomColor}/{a.shoeColor}/{a.topStyle}/{a.height:0.00}";

        public override void Update(float dt)
        {
            if (_puppet == null) return;
            string key = LookKey(_look);
            if (key != _builtLook)
            {
                _builtLook = key;
                _puppet.SetLook(_look, 0);
            }
            _puppet.transform.rotation = Quaternion.Euler(0f, _faceYaw, 0f);
            _puppet.Animate(0f, dt, true);
        }

        public override void Draw()
        {
            if (!MenuLayout.IsActivePage(this)) return;
            var page = MenuLayout.Page(760f);
            bool story = _mode == GameMode.Story;
            Ui.Panel(new Rect(page.x - 30, page.y - 20, page.width + 60, page.height + 30), 0.75f);
            Ui.Title(new Rect(page.x, page.y, page.width, 60), story ? Loc.T("New story", "Poveste nouă") : Loc.T("New sandbox", "Sandbox nou"));

            float y = page.y + 90f;
            if (!story)
            {
                if (Ui.Button(new Rect(page.x, y, 220, 44), Loc.T("Character", "Personaj"), _tab == 0, true, 19)) _tab = 0;
                if (Ui.Button(new Rect(page.x + 230, y, 220, 44), Loc.T("World rules", "Regulile lumii"), _tab == 1, true, 19)) _tab = 1;
                y += 56f;
            }

            var view = new Rect(page.x, y, page.width, page.yMax - 76 - y);
            float contentH = _tab == 0 ? 900f : 620f;
            Ui.KeepFocusVisible(ref _scroll, view.height);
            _scroll = GUI.BeginScrollView(view, _scroll, new Rect(0, 0, view.width - 24, contentH));
            float cy = 0f, w = view.width - 30f, h = 50f;
            if (_tab == 0) DrawCharacter(w, h, ref cy);
            else SandboxOptionsScreen.Draw(_sandbox, 0f, ref cy, w, h);
            GUI.EndScrollView();

            if (MenuLayout.BackButton(page)) OnBack();
            if (Ui.Button(new Rect(page.xMax - 260, page.yMax - 56, 260, 52), Loc.T("Start", "Începe") + " ›")) StartGame();

            DrawTurnButtons();
        }

        void DrawCharacter(float w, float h, ref float y)
        {
            Ui.Label(new Rect(0, y, w, 26), Loc.T("Name", "Nume"), 18, TextAnchor.UpperLeft, Ui.Dim);
            y += 28f;
            _name = Ui.Field(new Rect(0, y, w, 48), _name, 20, "newgame_name");
            y += 60f;

            _look.gender = Ui.Selector(new Rect(0, y, w, h), Loc.T("Body", "Corp"), _look.gender, new[] { Loc.T("Male", "Bărbat"), Loc.T("Female", "Femeie") }); y += h + 4;
            _look.skinTone = Swatch(new Rect(0, y, w, h), Loc.T("Skin", "Piele"), _look.skinTone, Appearance.SkinTones); y += h + 4;
            _look.hairStyle = Ui.Selector(new Rect(0, y, w, h), Loc.T("Hair", "Păr"), _look.hairStyle,
                new[] { Loc.T("Shaved", "Ras"), Loc.T("Short", "Scurt"), Loc.T("Medium", "Mediu"), Loc.T("Long", "Lung"), Loc.T("Bun", "Coc") }); y += h + 4;
            _look.hairColor = Swatch(new Rect(0, y, w, h), Loc.T("Hair colour", "Culoarea părului"), _look.hairColor, Appearance.HairColors); y += h + 4;
            _look.topStyle = Ui.Selector(new Rect(0, y, w, h), Loc.T("Top", "Sus"), _look.topStyle,
                new[] { Loc.T("T-shirt", "Tricou"), Loc.T("Jacket", "Geacă"), Loc.T("Hoodie", "Hanorac"), Loc.T("Shirt", "Cămașă") }); y += h + 4;
            _look.topColor = Swatch(new Rect(0, y, w, h), Loc.T("Top colour", "Culoarea de sus"), _look.topColor, Appearance.ClothColors); y += h + 4;
            _look.bottomColor = Swatch(new Rect(0, y, w, h), Loc.T("Trousers", "Pantaloni"), _look.bottomColor, Appearance.ClothColors); y += h + 4;
            _look.shoeColor = Swatch(new Rect(0, y, w, h), Loc.T("Shoes", "Pantofi"), _look.shoeColor, Appearance.ClothColors); y += h + 4;
            int cm = Mathf.RoundToInt((_look.gender == 0 ? 177f : 165f) * _look.height);
            _look.height = Ui.Slider(new Rect(0, y, w, h), Loc.T("Height", "Înălțime"), _look.height, 0.9f, 1.1f, cm + " cm"); y += h + 4;
            if (Ui.Button(new Rect(0, y + 6, 240, 46), Loc.T("Random look", "Aspect la întâmplare"), false, true, 18))
                _look = Appearance.Random(new Rng((ulong)DateTime.Now.Ticks));
            y += 66f;

            Ui.Rect(new Rect(0, y, w, 1), new Color(1f, 1f, 1f, 0.12f));
            y += 14f;
            bool dark = Ui.Toggle(new Rect(0, y, w, h), Loc.T("Optional 18+ content (gangs, drugs, crime)", "Conținut opțional 18+ (găști, droguri, infracțiuni)"), _dark);
            if (dark != _dark)
            {
                if (!dark) _dark = false;
                else if (Root.Settings.darkContent) _dark = true;
                else DarkContentGate.Ask(() =>
                {
                    var s = Root.Settings.Clone();
                    s.darkContent = true;
                    Root.UseSettings(s);
                    _dark = true;
                });
            }
            y += h + 4;
            Ui.Label(new Rect(8, y, w - 16, 60), _dark
                ? Loc.T("The dark side of the city is open to you. It stays optional: nobody forces you into it.", "Partea întunecată a orașului îți e deschisă. Rămâne opțională: nimeni nu te obligă.")
                : Loc.T("Off: the city has no gangs, drugs or crime jobs. You can turn it on later only in a new game.", "Oprit: orașul nu are găști, droguri sau joburi infracționale. Se poate porni doar într-un joc nou."),
                16, TextAnchor.UpperLeft, Ui.Dim);
            y += 64f;
        }

        /// <summary>A selector with a colour sample.</summary>
        static int Swatch(Rect r, string label, int index, ColorF[] palette)
        {
            var names = new string[palette.Length];
            for (int i = 0; i < names.Length; i++) names[i] = (i + 1) + " / " + palette.Length;
            index = Ui.Selector(r, label, Mathf.Clamp(index, 0, palette.Length - 1), names);
            var c = palette[index];
            var sw = new Rect(r.x + r.width * 0.45f - 46, r.y + 10, 30, r.height - 20);
            Ui.Rect(sw, new Color(c.r, c.g, c.b));
            Ui.Frame(sw, new Color(1f, 1f, 1f, 0.5f), 1f);
            return index;
        }

        void DrawTurnButtons()
        {
            if (_puppet == null) return;
            float cx = Ui.W * 0.72f;
            float y = Ui.H - 120f;
            if (GUI.RepeatButton(new Rect(cx - 130, y, 110, 46), "⟲")) _faceYaw -= 120f * Time.unscaledDeltaTime;
            if (GUI.RepeatButton(new Rect(cx + 20, y, 110, 46), "⟳")) _faceYaw += 120f * Time.unscaledDeltaTime;
            var input = Root.Input;
            if (input.UsingGamepad) _faceYaw += input.Look.x * 90f * Time.unscaledDeltaTime;
        }

        void StartGame()
        {
            string name = (_name ?? "").Trim();
            if (name.Length == 0) name = _look.gender == 0 ? "Andrei" : "Ioana";

            // Remember the look and name for the next new game and for online play.
            var settings = Root.Settings.Clone();
            settings.appearance = _look.Clone();
            if (string.IsNullOrEmpty(settings.playerName)) settings.playerName = name;
            Root.UseSettings(settings);

            var now = DateTime.Now;
            var start = GameTime.FromDate(now.Year, now.Month, now.Day, _mode == GameMode.Story ? 9f : 10f);
            int seed = (int)(Rng.StableHash(name) ^ (uint)Environment.TickCount);
            var save = SaveGame.NewGame(_mode, name, _look.Clone(), seed, _dark && Root.Settings.darkContent, start, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            save.slot = _slot;
            if (_mode == GameMode.Sandbox) save.sandbox = _sandbox;
            Root.StartSession(new LocalSession(save, true));
        }
    }

    /// <summary>
    /// Online: servers announced on the local network, favourites, a direct address, and hosting a game
    /// from this computer.
    /// </summary>
    public sealed class ServerBrowserScreen : UiScreen
    {
        LanDiscovery _lan;
        string _lanError;
        List<LanServerInfo> _servers = new List<LanServerInfo>();
        float _refresh;
        string _name, _host, _port;
        Vector2 _scroll;

        public override void OnOpen()
        {
            var s = Root.Settings;
            _name = s.playerName ?? "";
            _host = string.IsNullOrEmpty(s.lastServer) ? "127.0.0.1" : s.lastServer;
            _port = (s.lastPort > 0 ? s.lastPort : Protocol.DefaultPort).ToString();
            try { _lan = new LanDiscovery(); }
            catch (Exception e) { _lanError = e.Message; }
        }

        public override void OnClose()
        {
            _lan?.Dispose();
            _lan = null;
        }

        public override void Update(float dt)
        {
            _refresh -= dt;
            if (_refresh <= 0f && _lan != null)
            {
                _refresh = 0.5f;
                try { _servers = _lan.Servers(); }
                catch (Exception e) { _lanError = e.Message; }
            }
        }

        public override void Draw()
        {
            if (!MenuLayout.IsActivePage(this)) return;
            var page = MenuLayout.Page(1120f);
            Ui.Panel(new Rect(page.x - 30, page.y - 20, page.width + 60, page.height + 30), 0.75f);
            Ui.Title(new Rect(page.x, page.y, page.width, 60), Loc.T("Online", "Online"),
                Loc.T("Work, call people and live in the same Brașov with other players.", "Muncește, sună oameni și trăiește în același Brașov cu alți jucători."));

            float colW = (page.width - 40f) * 0.5f;
            float lx = page.x, rx = page.x + colW + 40f;
            float y = page.y + 120f;

            // Left column: player name, direct connect, hosting.
            Ui.Label(new Rect(lx, y, colW, 26), Loc.T("Your name online", "Numele tău online"), 18, TextAnchor.UpperLeft, Ui.Dim);
            _name = Ui.Field(new Rect(lx, y + 28, colW, 46), _name, 20, "online_name");
            y += 92f;

            Ui.Label(new Rect(lx, y, colW, 26), Loc.T("Server address and port", "Adresa și portul serverului"), 18, TextAnchor.UpperLeft, Ui.Dim);
            _host = Ui.Field(new Rect(lx, y + 28, colW - 130, 46), _host, 64, "online_host");
            _port = Ui.Field(new Rect(lx + colW - 120, y + 28, 120, 46), _port, 5, "online_port");
            y += 86f;
            if (Ui.Button(new Rect(lx, y, colW * 0.5f - 5, 50), Loc.T("Connect", "Conectează"))) Connect(_host, ParsePort(_port));
            if (Ui.Button(new Rect(lx + colW * 0.5f + 5, y, colW * 0.5f - 5, 50), Loc.T("Add to favourites", "La favorite"), false, true, 18)) AddFavourite(_host, ParsePort(_port));
            y += 74f;

            Ui.Label(new Rect(lx, y, colW, 26), Loc.T("Host a game", "Găzduiește un joc"), 18, TextAnchor.UpperLeft, Ui.Dim);
            y += 30f;
            if (HostedServer.Running)
            {
                var cfg = HostedServer.Config;
                Ui.Label(new Rect(lx, y, colW, 50), Loc.T($"“{cfg.name}” runs on port {HostedServer.Port} · {HostedServer.Server.OnlineCount} online",
                    $"„{cfg.name}” rulează pe portul {HostedServer.Port} · {HostedServer.Server.OnlineCount} online"), 18, TextAnchor.UpperLeft, Ui.Good);
                y += 52f;
                if (Ui.Button(new Rect(lx, y, colW * 0.5f - 5, 50), Loc.T("Join", "Intră"))) Connect("127.0.0.1", HostedServer.Port);
                if (Ui.Button(new Rect(lx + colW * 0.5f + 5, y, colW * 0.5f - 5, 50), Loc.T("Stop server", "Oprește serverul"), false, true, 18)) HostedServer.Stop();
            }
            else
            {
                Ui.Label(new Rect(lx, y, colW, 50), Loc.T("Start a server on this computer. Friends on the same network see it in their list.",
                    "Pornește un server pe calculatorul ăsta. Prietenii din aceeași rețea îl văd în listă."), 16, TextAnchor.UpperLeft, Ui.Dim);
                y += 52f;
                if (Ui.Button(new Rect(lx, y, colW, 50), Loc.T("Host on this computer…", "Găzduiește pe calculatorul ăsta…"))) Root.Ui.Push(new HostGameScreen(this));
            }

            // Right column: LAN servers and favourites.
            float ry = page.y + 120f;
            float listH = page.yMax - 76f - ry;
            var view = new Rect(rx, ry, colW, listH);
            float contentH = 40f + Mathf.Max(1, _servers.Count) * 92f + 50f + Mathf.Max(1, Root.Settings.favoriteServers.Count) * 70f + 20f;
            Ui.KeepFocusVisible(ref _scroll, view.height);
            _scroll = GUI.BeginScrollView(view, _scroll, new Rect(0, 0, colW - 24, contentH));
            float cy = 0f, cw = colW - 30f;
            Ui.Label(new Rect(0, cy, cw, 30), Loc.T("On your network", "În rețeaua ta"), 20, TextAnchor.UpperLeft, Ui.Text, true);
            cy += 36f;
            if (_lanError != null)
            {
                Ui.Label(new Rect(0, cy, cw, 80), Loc.T("Network search unavailable: ", "Căutarea în rețea nu merge: ") + _lanError, 16, TextAnchor.UpperLeft, Ui.Bad);
                cy += 92f;
            }
            else if (_servers.Count == 0)
            {
                Ui.Label(new Rect(0, cy, cw, 80), Loc.T("Looking for servers…", "Caut servere…"), 17, TextAnchor.UpperLeft, Ui.Dim);
                cy += 92f;
            }
            else
            {
                foreach (var sv in _servers)
                {
                    string sub = $"{sv.address}:{sv.port} · {sv.players}/{sv.maxPlayers}" + (sv.dark ? " · 18+" : "") +
                                 (sv.Compatible ? "" : " · " + Loc.T("other version", "altă versiune"));
                    if (Ui.Row(new Rect(0, cy, cw, 84), sv.name, sub, sv.players + "/" + sv.maxPlayers, false, sv.Compatible && sv.players < sv.maxPlayers))
                        Connect(sv.address, sv.port);
                    cy += 92f;
                }
            }

            cy += 8f;
            Ui.Label(new Rect(0, cy, cw, 30), Loc.T("Favourites", "Favorite"), 20, TextAnchor.UpperLeft, Ui.Text, true);
            cy += 36f;
            var favs = Root.Settings.favoriteServers;
            if (favs.Count == 0)
            {
                Ui.Label(new Rect(0, cy, cw, 60), Loc.T("Servers you add appear here.", "Serverele adăugate apar aici."), 17, TextAnchor.UpperLeft, Ui.Dim);
                cy += 70f;
            }
            for (int i = 0; i < favs.Count; i++)
            {
                SplitAddress(favs[i], out string host, out int port);
                if (Ui.Row(new Rect(0, cy, cw - 70, 62), host, Loc.T("port ", "port ") + port)) Connect(host, port);
                if (Ui.Button(new Rect(cw - 62, cy + 6, 62, 50), "✕", false, true, 18)) { RemoveFavourite(i); break; }
                cy += 70f;
            }
            GUI.EndScrollView();

            if (MenuLayout.BackButton(page)) OnBack();
        }

        static int ParsePort(string s) => int.TryParse(s, out int p) && p > 0 && p < 65536 ? p : Protocol.DefaultPort;

        static void SplitAddress(string address, out string host, out int port)
        {
            host = address ?? "";
            port = Protocol.DefaultPort;
            int colon = host.LastIndexOf(':');
            if (colon > 0 && int.TryParse(host.Substring(colon + 1), out int p)) { port = p; host = host.Substring(0, colon); }
        }

        void AddFavourite(string host, int port)
        {
            host = (host ?? "").Trim();
            if (host.Length == 0) return;
            string key = host + ":" + port;
            var s = Root.Settings.Clone();
            if (!s.favoriteServers.Contains(key)) s.favoriteServers.Add(key);
            Root.UseSettings(s);
            Root.Ui.Toast(Loc.T("Added to favourites.", "Adăugat la favorite."));
        }

        void RemoveFavourite(int i)
        {
            var s = Root.Settings.Clone();
            if (i >= 0 && i < s.favoriteServers.Count) s.favoriteServers.RemoveAt(i);
            Root.UseSettings(s);
        }

        public void Connect(string host, int port)
        {
            host = (host ?? "").Trim();
            string name = (_name ?? "").Trim();
            if (name.Length < 2)
            {
                Root.Ui.Push(new MessageScreen(new LocText("Pick a name", "Alege un nume"),
                    new LocText("Other players see this name above your head and in calls. At least 2 characters.", "Ceilalți jucători văd numele deasupra capului tău și în apeluri. Măcar 2 caractere.")));
                return;
            }
            if (host.Length == 0) return;
            var s = Root.Settings.Clone();
            s.playerName = name;
            s.lastServer = host;
            s.lastPort = port;
            Root.UseSettings(s);
            Root.StartSession(new OnlineSession(host, port));
        }

        public string PlayerName => (_name ?? "").Trim();
    }

    /// <summary>Settings for a server hosted inside the game.</summary>
    public sealed class HostGameScreen : UiScreen
    {
        readonly ServerBrowserScreen _browser;
        string _serverName, _port;
        int _maxIndex = 2, _speedIndex = 1;
        bool _dark, _lan = true;
        static readonly int[] MaxPlayers = { 4, 8, 16, 32 };
        static readonly float[] Speeds = { 0.5f, 1f, 2f, 4f };

        public HostGameScreen(ServerBrowserScreen browser) { _browser = browser; }
        public override bool PausesGame => true;

        public override void OnOpen()
        {
            string who = _browser.PlayerName;
            _serverName = string.IsNullOrEmpty(who) ? "Server Brașov" : Loc.T(who + "'s Brașov", "Brașovul lui " + who);
            _port = Protocol.DefaultPort.ToString();
            _dark = false;
        }

        public override void Draw()
        {
            Ui.Shade(0.6f);
            var r = Ui.Centered(820, 720);
            Ui.Panel(r);
            Ui.Title(new Rect(r.x + 40, r.y + 30, 740, 60), Loc.T("Host a game", "Găzduiește un joc"));
            float x = r.x + 40, y = r.y + 116, w = 740, h = 50;
            Ui.Label(new Rect(x, y, w, 26), Loc.T("Server name", "Numele serverului"), 18, TextAnchor.UpperLeft, Ui.Dim);
            _serverName = Ui.Field(new Rect(x, y + 28, w, 46), _serverName, 32, "host_name");
            y += 88f;
            Ui.Label(new Rect(x, y, w, 26), Loc.T("Port", "Port"), 18, TextAnchor.UpperLeft, Ui.Dim);
            _port = Ui.Field(new Rect(x, y + 28, 160, 46), _port, 5, "host_port");
            y += 88f;
            var maxNames = new string[MaxPlayers.Length];
            for (int i = 0; i < maxNames.Length; i++) maxNames[i] = MaxPlayers[i].ToString();
            _maxIndex = Ui.Selector(new Rect(x, y, w, h), Loc.T("Players", "Jucători"), _maxIndex, maxNames); y += h + 4;
            var speedNames = new string[Speeds.Length];
            for (int i = 0; i < speedNames.Length; i++) speedNames[i] = "×" + Speeds[i].ToString("0.#");
            _speedIndex = Ui.Selector(new Rect(x, y, w, h), Loc.T("Time speed", "Viteza timpului"), _speedIndex, speedNames); y += h + 4;
            _lan = Ui.Toggle(new Rect(x, y, w, h), Loc.T("Announce on the local network", "Anunță în rețeaua locală"), _lan); y += h + 4;
            if (Root.Settings.darkContent)
                _dark = Ui.Toggle(new Rect(x, y, w, h), Loc.T("Allow 18+ content on the server", "Permite conținut 18+ pe server"), _dark);
            else
                Ui.Label(new Rect(x + 8, y, w, h), Loc.T("18+ content stays off (turn it on in Settings first).", "Conținutul 18+ rămâne oprit (pornește-l întâi din Setări)."), 17, TextAnchor.MiddleLeft, Ui.Dim);
            y += h + 4;
            Ui.Label(new Rect(x + 8, y + 6, w - 16, 60), Loc.T("Others connect to this computer's address. Over the internet the port must be forwarded on your router.",
                "Ceilalți se conectează la adresa calculatorului tău. Prin internet, portul trebuie deschis în router."), 16, TextAnchor.UpperLeft, Ui.Dim);

            if (Ui.Button(new Rect(r.x + 40, r.yMax - 76, 200, 52), Loc.T("Cancel", "Anulează"))) OnBack();
            if (Ui.Button(new Rect(r.xMax - 300, r.yMax - 76, 260, 52), Loc.T("Start and join", "Pornește și intră"))) StartServer();
        }

        void StartServer()
        {
            int port = int.TryParse(_port, out int p) && p > 0 && p < 65536 ? p : Protocol.DefaultPort;
            var cfg = new ServerConfig
            {
                name = string.IsNullOrWhiteSpace(_serverName) ? "Server Brașov" : _serverName.Trim(),
                port = port,
                maxPlayers = MaxPlayers[Mathf.Clamp(_maxIndex, 0, MaxPlayers.Length - 1)],
                darkContent = _dark && Root.Settings.darkContent,
                seed = GameRoot.CitySeed,
                timeScale = GameTime.DefaultMinutesPerSecond * Speeds[Mathf.Clamp(_speedIndex, 0, Speeds.Length - 1)],
                lanBeacon = _lan,
            };
            if (!HostedServer.Start(cfg, Root.City, out string error))
            {
                Root.Ui.Push(new MessageScreen(new LocText("The server did not start", "Serverul nu a pornit"),
                    new LocText("Is the port already in use? " + error, "Portul e deja folosit? " + error)));
                return;
            }
            Root.Ui.Remove(this);
            _browser.Connect("127.0.0.1", HostedServer.Port);
        }
    }

    /// <summary>Who made the game, and the usual note about fiction and real places.</summary>
    public sealed class CreditsScreen : UiScreen
    {
        Vector2 _scroll;

        static readonly LocText[] Lines =
        {
            new LocText("# După Blocurile Gri", "# După Blocurile Gri"),
            new LocText("A game about ordinary life in Brașov: work, bills, buses, neighbours, the mountain above the city.", "Un joc despre viața de zi cu zi în Brașov: muncă, facturi, autobuze, vecini, muntele de deasupra orașului."),
            new LocText("", ""),
            new LocText("# Design, code and city", "# Design, cod și oraș"),
            new LocText("Made in Brașov, between the blocks of Răcădău and the cobblestones of the old town.", "Făcut în Brașov, între blocurile din Răcădău și pietrele din centrul vechi."),
            new LocText("Everything you see is generated by code: terrain, streets, blocks, people, cars, weather and light.", "Tot ce vezi e generat din cod: teren, străzi, blocuri, oameni, mașini, vreme și lumină."),
            new LocText("", ""),
            new LocText("# A note on fiction", "# O notă despre ficțiune"),
            new LocText("Streets, districts and landmarks are real. Every business, person, gang and story is invented; any resemblance to real people or companies is coincidental.", "Străzile, cartierele și reperele sunt reale. Toate firmele, persoanele, găștile și poveștile sunt inventate; orice asemănare cu oameni sau firme reale e întâmplătoare."),
            new LocText("Car brands in the game are fictional too.", "Și mărcile de mașini din joc sunt fictive."),
            new LocText("The optional 18+ content shows crime as it is: it costs more than it pays.", "Conținutul opțional 18+ arată infracțiunea așa cum e: costă mai mult decât aduce."),
            new LocText("", ""),
            new LocText("# Thanks", "# Mulțumiri"),
            new LocText("To the drivers of the 4 and the 17, the ladies selling covrigi at dawn, the Salvamont teams, and everyone who keeps the city running.", "Șoferilor de pe 4 și 17, doamnelor care vând covrigi în zori, echipelor Salvamont și tuturor celor care țin orașul în mișcare."),
            new LocText("Built with Unity.", "Construit cu Unity."),
        };

        public override void Draw()
        {
            if (!MenuLayout.IsActivePage(this)) return;
            var page = MenuLayout.Page(980f);
            Ui.Panel(new Rect(page.x - 30, page.y - 20, page.width + 60, page.height + 30), 0.75f);
            Ui.Title(new Rect(page.x, page.y, page.width, 60), Loc.T("Credits", "Credite"));
            var view = new Rect(page.x, page.y + 96, page.width, page.height - 96 - 76);
            float w = view.width - 30f;
            float total = 0f;
            foreach (var l in Lines) total += LineHeight(l.Value, w);
            _scroll = GUI.BeginScrollView(view, _scroll, new Rect(0, 0, view.width - 24, total + 20));
            float y = 0f;
            foreach (var l in Lines)
            {
                string text = l.Value;
                float lh = LineHeight(text, w);
                if (text.StartsWith("# ")) Ui.Label(new Rect(0, y + 8, w, lh), text.Substring(2), 24, TextAnchor.UpperLeft, Ui.Accent, true);
                else Ui.Label(new Rect(0, y, w, lh), text, 19, TextAnchor.UpperLeft, Ui.Text);
                y += lh;
            }
            GUI.EndScrollView();
            if (MenuLayout.BackButton(page)) OnBack();
        }

        static float LineHeight(string text, float w)
        {
            if (string.IsNullOrEmpty(text)) return 14f;
            if (text.StartsWith("# ")) return 46f;
            return Ui.TextHeight(text, 19, w) + 6f;
        }
    }
}
