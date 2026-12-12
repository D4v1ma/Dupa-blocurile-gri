using System;
using System.Collections.Generic;
using Brasov.Content;
using Brasov.Jobs;
using Brasov.Net;
using Brasov.Sim;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>A title, some text and an OK button.</summary>
    public sealed class MessageScreen : UiScreen
    {
        readonly LocText _title, _text;
        readonly Action _onClose;
        public override bool PausesGame => true;

        public MessageScreen(LocText title, LocText text, Action onClose = null)
        {
            _title = title;
            _text = text;
            _onClose = onClose;
        }

        public override void OnOpen() => Ui.ResetFocus();

        public override void Draw()
        {
            Ui.Shade(0.6f);
            float w = 760f;
            float th = Ui.TextHeight(_text.Value, 21, w - 80);
            float h = Mathf.Min(Ui.H - 80f, 230f + th);
            var r = Ui.Centered(w, h);
            Ui.Panel(r);
            Ui.Title(new Rect(r.x + 40, r.y + 30, w - 80, 60), _title.Value);
            Ui.Label(new Rect(r.x + 40, r.y + 110, w - 80, h - 190), _text.Value, 21);
            if (Ui.Button(new Rect(r.xMax - 220, r.yMax - 70, 180, 48), Loc.T("OK", "OK")) || Root.Input.SubmitPressed && !Root.Input.UsingGamepad) Close();
        }

        void Close()
        {
            Root.Ui.Remove(this);
            _onClose?.Invoke();
        }

        public override void OnBack() => Close();
    }

    /// <summary>A yes/no question.</summary>
    public sealed class ConfirmScreen : UiScreen
    {
        readonly LocText _title, _text, _yes, _no;
        readonly Action _onYes, _onNo;
        readonly bool _danger;
        public override bool PausesGame => true;

        public ConfirmScreen(LocText title, LocText text, LocText yes, LocText no, Action onYes, Action onNo = null, bool danger = false)
        {
            _title = title;
            _text = text;
            _yes = yes;
            _no = no;
            _onYes = onYes;
            _onNo = onNo;
            _danger = danger;
        }

        public override void Draw()
        {
            Ui.Shade(0.6f);
            float w = 760f;
            float th = Ui.TextHeight(_text.Value, 21, w - 80);
            float h = Mathf.Min(Ui.H - 80f, 240f + th);
            var r = Ui.Centered(w, h);
            Ui.Panel(r);
            if (_danger) Ui.Rect(new Rect(r.x, r.y, r.width, 4), Ui.Bad);
            Ui.Title(new Rect(r.x + 40, r.y + 30, w - 80, 60), _title.Value);
            Ui.Label(new Rect(r.x + 40, r.y + 110, w - 80, h - 190), _text.Value, 21);
            float bw = 300f;
            if (Ui.Button(new Rect(r.x + 40, r.yMax - 72, bw - 60, 50), _no.Value)) OnBack();
            if (Ui.Button(new Rect(r.xMax - 40 - bw, r.yMax - 72, bw, 50), _yes.Value))
            {
                Root.Ui.Remove(this);
                _onYes?.Invoke();
            }
        }

        public override void OnBack()
        {
            Root.Ui.Remove(this);
            _onNo?.Invoke();
        }
    }

    /// <summary>The age question before the optional 18+ content (gangs, drugs, crime) is turned on.</summary>
    public static class DarkContentGate
    {
        public static void Ask(Action onConfirmed, Action onCancelled = null)
        {
            GameRoot.I.Ui.Push(new ConfirmScreen(
                new LocText("Optional 18+ content", "Conținut opțional 18+"),
                new LocText("This opens the dark side of the city: street gangs, drug dealing, car theft, robberies, bribes and police chases. " +
                            "It is fiction, it has consequences in the game, and the rest of the game is complete without it.\n\n" +
                            "It is meant for adults only. Are you 18 or older?",
                            "Asta deschide partea întunecată a orașului: găști de cartier, trafic de droguri, furturi de mașini, jafuri, șpăgi și urmăriri cu poliția. " +
                            "E ficțiune, are urmări în joc, iar restul jocului e complet și fără ea.\n\n" +
                            "E doar pentru adulți. Ai cel puțin 18 ani?"),
                new LocText("I am 18+, turn it on", "Am 18+ ani, pornește"),
                new LocText("No", "Nu"),
                onConfirmed, onCancelled, true));
        }
    }

    /// <summary>The boot failed: the reason and a way out.</summary>
    public sealed class ErrorScreen : UiScreen
    {
        readonly string _error;
        public ErrorScreen(string error) { _error = error; }

        public override void Draw()
        {
            Ui.Rect(new Rect(0, 0, Ui.W, Ui.H), new Color(0.05f, 0.05f, 0.06f));
            var r = Ui.Centered(900, 460);
            Ui.Title(new Rect(r.x, r.y, r.width, 60), Loc.T("The city could not be built", "Orașul nu a putut fi construit"));
            Ui.Label(new Rect(r.x, r.y + 110, r.width, 230), _error ?? "?", 19, TextAnchor.UpperLeft, Ui.Dim);
            if (Ui.Button(new Rect(r.x, r.yMax - 60, 220, 52), Loc.T("Quit", "Ieșire"))) Root.Quit();
        }

        public override void OnBack() { }
    }

    /// <summary>
    /// The loading screen: the city's name over a slowly moving gradient, progress, what is being built,
    /// and a ticker of local trivia.
    /// </summary>
    public sealed class LoadingScreen : UiScreen
    {
        readonly bool _boot;
        float _t;
        int _tip;

        static readonly LocText[] Tips =
        {
            new LocText("Tip: buses are cheap. A ticket costs 4 lei, a monthly pass 110.", "Sfat: autobuzul e ieftin. Biletul costă 4 lei, abonamentul lunar 110."),
            new LocText("Tip: bears come down to the bins in Răcădău at night. Keep your distance.", "Sfat: noaptea, urșii coboară la tomberoane în Răcădău. Păstrează distanța."),
            new LocText("Tip: every time you log in, new blocks appear somewhere in the city. Read the news.", "Sfat: de fiecare dată când intri în joc, apar blocuri noi prin oraș. Citește știrile."),
            new LocText("Tip: the cable car takes you to the top of Tâmpa in three minutes.", "Sfat: telecabina te duce pe Tâmpa în trei minute."),
            new LocText("Tip: pay the întreținere on time or the block administrator will call.", "Sfat: plătește întreținerea la timp, altfel te sună administratorul."),
            new LocText("Tip: Strada Sforii is one of the narrowest streets in Europe.", "Sfat: Strada Sforii e una dintre cele mai înguste străzi din Europa."),
            new LocText("Tip: a hot covrig and a coffee keep you going until lunch.", "Sfat: un covrig cald și o cafea te țin până la prânz."),
            new LocText("Tip: in winter wear a jacket. The cold drains your energy.", "Sfat: iarna poartă geacă. Frigul îți consumă energia."),
            new LocText("Tip: press Tab for the phone, M for the map, F to get in or out of a car.", "Sfat: Tab pentru telefon, M pentru hartă, F ca să urci sau să cobori din mașină."),
        };

        public LoadingScreen(bool boot)
        {
            _boot = boot;
            _tip = UnityEngine.Random.Range(0, Tips.Length);
        }

        public override void Update(float dt)
        {
            _t += dt;
            if (_t > 7f) { _t = 0f; _tip = (_tip + 1) % Tips.Length; }
        }

        public override void OnBack() { }

        public override void Draw()
        {
            float time = Time.unscaledTime;
            // Dusk gradient over the Carpathians.
            int bands = 24;
            for (int i = 0; i < bands; i++)
            {
                float k = i / (float)(bands - 1);
                var c = Color.Lerp(new Color(0.05f, 0.07f, 0.13f), new Color(0.55f, 0.32f, 0.2f), Mathf.Pow(k, 1.6f));
                Ui.Rect(new Rect(0, Ui.H * k, Ui.W, Ui.H / bands + 1), c);
            }
            // Mountain silhouettes.
            for (int layer = 0; layer < 2; layer++)
            {
                var col = layer == 0 ? new Color(0.09f, 0.1f, 0.14f) : new Color(0.04f, 0.05f, 0.07f);
                float baseY = Ui.H * (layer == 0 ? 0.62f : 0.74f);
                for (int x = 0; x < (int)Ui.W; x += 6)
                {
                    float n = Mathf.PerlinNoise(x * 0.004f + layer * 13f + time * 0.002f, layer * 7f) * (layer == 0 ? 160f : 90f);
                    Ui.Rect(new Rect(x, baseY - n, 7, Ui.H - baseY + n), col);
                }
            }
            Ui.Shadowed(new Rect(0, Ui.H * 0.2f, Ui.W, 90), "După Blocurile Gri", 72, TextAnchor.UpperCenter, Ui.Text);
            Ui.Label(new Rect(0, Ui.H * 0.2f + 92, Ui.W, 40), Loc.T("Life in Brașov", "Viața în Brașov"), 26, TextAnchor.UpperCenter, Ui.Accent, true);

            float p = Root.Progress;
            var bar = new Rect(Ui.W * 0.25f, Ui.H * 0.84f, Ui.W * 0.5f, 6);
            Ui.Bar(bar, p, Ui.Accent, new Color(1f, 1f, 1f, 0.12f));
            string status = Root.Status.Value ?? "";
            Ui.Label(new Rect(bar.x, bar.y - 40, bar.width, 32), status, 20, TextAnchor.LowerLeft, Ui.Text);
            Ui.Label(new Rect(bar.x, bar.y - 40, bar.width, 32), Mathf.RoundToInt(p * 100f) + "%", 20, TextAnchor.LowerRight, Ui.Accent, true);
            Ui.Label(new Rect(Ui.W * 0.15f, Ui.H * 0.9f, Ui.W * 0.7f, 60), Tips[_tip].Value, 19, TextAnchor.UpperCenter, Ui.Dim);
            if (_boot) Ui.Label(new Rect(20, Ui.H - 34, 400, 30), "v" + GameRoot.Version, 15, TextAnchor.LowerLeft, Ui.Dim);
        }
    }

    /// <summary>Esc during the game.</summary>
    public sealed class PauseScreen : UiScreen
    {
        readonly GameSession _s;
        public override bool PausesGame => true;
        public PauseScreen(GameSession s) { _s = s; }

        public override void OnOpen() => Ui.ResetFocus();

        public override void Draw()
        {
            Ui.Shade(0.55f);
            var r = new Rect(80, 0, 520, Ui.H);
            Ui.Panel(r, 0.95f);
            Ui.Title(new Rect(r.x + 40, 70, 440, 60), Loc.T("Paused", "Pauză"), _s.Online ? (_s as OnlineSession)?.ServerName : _s.Mode == GameMode.Sandbox ? "Sandbox" : Loc.T("Story", "Poveste"));
            float y = 190;
            float w = 440;
            if (Ui.Button(new Rect(r.x + 40, y, w, 56), Loc.T("Resume", "Continuă"))) Root.Ui.Remove(this);
            y += 68;
            if (Ui.Button(new Rect(r.x + 40, y, w, 56), Loc.T("Map", "Hartă"))) Root.Ui.Replace(new MapScreen(_s));
            y += 68;
            if (Ui.Button(new Rect(r.x + 40, y, w, 56), Loc.T("Phone", "Telefon"))) Root.Ui.Replace(new PhoneScreen(_s));
            y += 68;
            if (_s.CanSave)
            {
                if (Ui.Button(new Rect(r.x + 40, y, w, 56), Loc.T("Save game", "Salvează"))) _s.SaveNow(false);
                y += 68;
            }
            if (_s.Mode == GameMode.Sandbox)
            {
                if (Ui.Button(new Rect(r.x + 40, y, w, 56), Loc.T("Sandbox options", "Opțiuni sandbox"))) Root.Ui.Push(new SandboxOptionsScreen(_s.Save.sandbox, () => { _s.Save.needs.enabled = _s.Save.sandbox.needs; _s.ApplySettings(_s.Settings); }));
                y += 68;
            }
            if (Ui.Button(new Rect(r.x + 40, y, w, 56), Loc.T("Settings", "Setări"))) Root.Ui.Push(new SettingsScreen());
            y += 68;
            if (_s.Jobs.Active && _s.JobState.shift != null)
            {
                if (Ui.Button(new Rect(r.x + 40, y, w, 56), Loc.T("End shift early", "Termină tura mai devreme"))) { _s.Jobs.EndShift(true); Root.Ui.Remove(this); }
                y += 68;
            }
            string quit = _s.CanSave ? Loc.T("Save and quit to menu", "Salvează și ieși în meniu") : Loc.T("Leave the server", "Ieși de pe server");
            if (Ui.Button(new Rect(r.x + 40, y, w, 56), quit)) Root.EndSession(true);
            y += 68;
            if (Ui.Button(new Rect(r.x + 40, y, w, 56), Loc.T("Quit to desktop", "Ieșire din joc"))) Root.Quit();

            // Status on the right: money, needs, time.
            var info = new Rect(Ui.W - 520, 80, 440, 320);
            Ui.Panel(info, 0.9f);
            Ui.Label(new Rect(info.x + 24, info.y + 20, 400, 30), _s.PlayerName, 26, TextAnchor.UpperLeft, Ui.Text, true);
            Ui.Label(new Rect(info.x + 24, info.y + 56, 400, 26), _s.DistrictName(_s.Player.MapPos) + " · " + _s.Time.Clock + " · " + WeatherModel.Describe(_s.Weather.kind).Value, 18, TextAnchor.UpperLeft, Ui.Dim);
            Ui.Label(new Rect(info.x + 24, info.y + 92, 400, 26), Loc.T("Cash ", "Numerar ") + Ui.Money(_s.Cash) + " · " + Loc.T("Bank ", "Bancă ") + Ui.Money(_s.Bank), 19, TextAnchor.UpperLeft, Ui.Accent, true);
            var n = _s.Save.needs;
            Need(info, 136, Loc.T("Hunger", "Foame"), n.hunger);
            Need(info, 172, Loc.T("Energy", "Energie"), n.energy);
            Need(info, 208, Loc.T("Mood", "Dispoziție"), n.mood);
            Need(info, 244, Loc.T("Health", "Sănătate"), n.health);
            Need(info, 280, Loc.T("Hygiene", "Igienă"), n.hygiene);
        }

        static void Need(Rect info, float y, string label, float v)
        {
            Ui.Label(new Rect(info.x + 24, info.y + y, 150, 26), label, 18, TextAnchor.MiddleLeft, Ui.Text);
            Ui.Bar(new Rect(info.x + 180, info.y + y + 9, 230, 10), v / 100f, v < 25f ? Ui.Bad : v < 50f ? Ui.Accent : Ui.Good);
        }
    }

    /// <summary>Sandbox switches: money, needs, police, time, weather, density, construction.</summary>
    public sealed class SandboxOptionsScreen : UiScreen
    {
        readonly SandboxSettings _o;
        readonly Action _changed;
        public override bool PausesGame => true;
        public SandboxOptionsScreen(SandboxSettings o, Action changed) { _o = o; _changed = changed; }

        public override void OnOpen() => Ui.ResetFocus();

        public override void Draw()
        {
            Ui.Shade(0.6f);
            var r = Ui.Centered(820, 820);
            Ui.Panel(r);
            Ui.Title(new Rect(r.x + 40, r.y + 30, 740, 60), Loc.T("Sandbox options", "Opțiuni sandbox"));
            float y = r.y + 120, x = r.x + 40, w = 740, h = 50;
            Draw(_o, x, ref y, w, h);
            if (Ui.Button(new Rect(r.xMax - 220, r.yMax - 70, 180, 48), Loc.T("Done", "Gata"))) OnBack();
        }

        /// <summary>Shared with the new-game page of the main menu.</summary>
        public static void Draw(SandboxSettings o, float x, ref float y, float w, float h)
        {
            o.infiniteMoney = Ui.Toggle(new Rect(x, y, w, h), Loc.T("Infinite money", "Bani nelimitați"), o.infiniteMoney); y += h + 4;
            o.needs = Ui.Toggle(new Rect(x, y, w, h), Loc.T("Hunger and tiredness", "Foame și oboseală"), o.needs); y += h + 4;
            o.police = Ui.Toggle(new Rect(x, y, w, h), Loc.T("Police (dark content)", "Poliție (conținut întunecat)"), o.police); y += h + 4;
            o.freezeTime = Ui.Toggle(new Rect(x, y, w, h), Loc.T("Freeze time", "Oprește timpul"), o.freezeTime); y += h + 4;
            o.timeScale = Ui.Slider(new Rect(x, y, w, h), Loc.T("Time speed", "Viteza timpului"), o.timeScale, 0.25f, 20f, "×" + o.timeScale.ToString("0.0")); y += h + 4;
            string[] weathers = { Loc.T("Natural", "Naturală"), WeatherModel.Describe(WeatherKind.Clear).Value, WeatherModel.Describe(WeatherKind.PartlyCloudy).Value, WeatherModel.Describe(WeatherKind.Overcast).Value, WeatherModel.Describe(WeatherKind.Fog).Value, WeatherModel.Describe(WeatherKind.Drizzle).Value, WeatherModel.Describe(WeatherKind.Rain).Value, WeatherModel.Describe(WeatherKind.Thunderstorm).Value, WeatherModel.Describe(WeatherKind.Snow).Value, WeatherModel.Describe(WeatherKind.Blizzard).Value };
            o.weather = Ui.Selector(new Rect(x, y, w, h), Loc.T("Weather", "Vreme"), o.weather + 1, weathers) - 1; y += h + 4;
            o.traffic = Ui.Slider(new Rect(x, y, w, h), Loc.T("Traffic", "Trafic"), o.traffic, 0f, 2f, Mathf.RoundToInt(o.traffic * 100f) + "%"); y += h + 4;
            o.pedestrians = Ui.Slider(new Rect(x, y, w, h), Loc.T("Pedestrians", "Pietoni"), o.pedestrians, 0f, 2f, Mathf.RoundToInt(o.pedestrians * 100f) + "%"); y += h + 4;
            o.allJobsUnlocked = Ui.Toggle(new Rect(x, y, w, h), Loc.T("All jobs open", "Toate joburile deschise"), o.allJobsUnlocked); y += h + 4;
            o.allQualifications = Ui.Toggle(new Rect(x, y, w, h), Loc.T("All qualifications", "Toate calificările"), o.allQualifications); y += h + 4;
            o.constructionEveryHour = Ui.Toggle(new Rect(x, y, w, h), Loc.T("New buildings every game hour", "Clădiri noi în fiecare oră de joc"), o.constructionEveryHour); y += h + 4;
        }

        public override void OnBack()
        {
            Root.Ui.Remove(this);
            _changed?.Invoke();
        }
    }

    /// <summary>End of a work shift: tasks, money, experience, promotion.</summary>
    public sealed class ShiftSummaryScreen : UiScreen
    {
        readonly GameSession _s;
        readonly JobDef _job;
        readonly ShiftSummary _sum;
        readonly bool _early;
        public override bool PausesGame => !_s.Online;

        public ShiftSummaryScreen(GameSession s, JobDef job, ShiftSummary sum, bool early)
        {
            _s = s;
            _job = job;
            _sum = sum;
            _early = early;
        }

        public override void OnOpen() { Ui.ResetFocus(); Root.Audio.Success(); }

        public override void Draw()
        {
            Ui.Shade(0.55f);
            var r = Ui.Centered(700, 470);
            Ui.Panel(r);
            Ui.Title(new Rect(r.x + 40, r.y + 30, 620, 60), _early ? Loc.T("Shift ended early", "Tură încheiată mai devreme") : Loc.T("Shift complete!", "Tură încheiată!"), _job.title.Value + " · " + _job.employer.Value);
            float y = r.y + 140;
            Line(r, ref y, Loc.T("Tasks", "Sarcini"), _sum.tasks.ToString());
            Line(r, ref y, Loc.T("Earned", "Câștigat"), Ui.Money(_sum.earned));
            if (_sum.tips > 0) Line(r, ref y, Loc.T("Tips", "Bacșiș"), Ui.Money(_sum.tips));
            if (_sum.bonus > 0) Line(r, ref y, Loc.T("Bonus", "Bonus"), Ui.Money(_sum.bonus));
            Line(r, ref y, Loc.T("Experience", "Experiență"), "+" + _sum.xp + " XP");
            if (_sum.promoted && _sum.newRank != null)
                Ui.Label(new Rect(r.x + 40, y + 6, 620, 34), Loc.T("Promoted: ", "Promovat(ă): ") + _sum.newRank.title.Value, 24, TextAnchor.UpperLeft, Ui.Good, true);
            if (Ui.Button(new Rect(r.xMax - 220, r.yMax - 70, 180, 48), Loc.T("OK", "OK"))) Root.Ui.Remove(this);
        }

        static void Line(Rect r, ref float y, string label, string value)
        {
            Ui.Label(new Rect(r.x + 40, y, 300, 34), label, 21, TextAnchor.MiddleLeft, Ui.Text);
            Ui.Label(new Rect(r.x + 340, y, 320, 34), value, 21, TextAnchor.MiddleRight, Ui.Accent, true);
            y += 40;
        }
    }

    /// <summary>B: a wheel of emotes (seen by other players online).</summary>
    public sealed class EmoteScreen : UiScreen
    {
        readonly GameSession _s;
        public override bool ShowHud => true;
        public EmoteScreen(GameSession s) { _s = s; }

        static readonly LocText[] Names =
        {
            new LocText("Wave", "Salută"), new LocText("Dance", "Dansează"), new LocText("Laugh", "Râzi"), new LocText("Shrug", "Ridică din umeri"),
            new LocText("Point", "Arată"), new LocText("Clap", "Aplaudă"), new LocText("Facepalm", "Palma pe frunte"), new LocText("Cheer", "Bucurie"),
        };

        public override void OnOpen() => Ui.ResetFocus();

        public override void Draw()
        {
            var c = new Vector2(Ui.W * 0.5f, Ui.H * 0.5f);
            Ui.Dot(c, 250f, new Color(0f, 0f, 0f, 0.45f));
            for (int i = 0; i < Names.Length; i++)
            {
                float a = i / (float)Names.Length * Mathf.PI * 2f - Mathf.PI * 0.5f;
                var p = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 170f;
                if (Ui.Button(new Rect(p.x - 95, p.y - 28, 190, 56), Names[i].Value))
                {
                    var e = (Emote)i;
                    if (_s is OnlineSession o) o.Emote(e);
                    else _s.Player.Puppet.PlayEmote(e, 3f);
                    Root.Ui.Remove(this);
                    return;
                }
            }
            Ui.Label(new Rect(c.x - 100, c.y - 20, 200, 40), Loc.T("Emotes", "Gesturi"), 22, TextAnchor.MiddleCenter, Ui.Accent, true);
            if (Root.Input.EmotePressed && !Fresh) Root.Ui.Remove(this);
        }
    }

    /// <summary>I: what the player carries; food and medicine can be used.</summary>
    public sealed class InventoryScreen : UiScreen
    {
        readonly GameSession _s;
        Vector2 _scroll;
        public override bool ShowHud => true;
        public InventoryScreen(GameSession s) { _s = s; }

        public override void OnOpen() => Ui.ResetFocus();

        public override void Draw()
        {
            var r = new Rect(Ui.W - 620, 90, 560, Ui.H - 180);
            Ui.Panel(r, 0.94f);
            Ui.Title(new Rect(r.x + 30, r.y + 24, 500, 60), Loc.T("Backpack", "Rucsac"), Loc.T("Cash ", "Numerar ") + Ui.Money(_s.Cash));
            var items = new List<(ItemDef def, int count)>();
            foreach (var def in ItemCatalog.All)
            {
                int n = _s.Items.Count(def.id);
                if (n > 0) items.Add((def, n));
            }
            var view = new Rect(r.x + 20, r.y + 120, r.width - 40, r.height - 140);
            if (items.Count == 0) { Ui.Label(view, Loc.T("Empty. Shops are everywhere.", "Gol. Magazine sunt peste tot."), 20, TextAnchor.UpperLeft, Ui.Dim); }
            float rowH = 74f;
            _scroll = GUI.BeginScrollView(view, _scroll, new Rect(0, 0, view.width - 20, items.Count * (rowH + 6)));
            float y = 0;
            foreach (var (def, count) in items)
            {
                bool usable = def.category == ItemCategory.Food || def.category == ItemCategory.Drink || def.category == ItemCategory.Medicine;
                string value = count > 1 ? "×" + count : "";
                if (Ui.Row(new Rect(0, y, view.width - 24, rowH), def.name.Value, usable ? Loc.T("Click to use", "Click pentru a folosi") : def.description.Value, value, false, true) && usable)
                    _s.UseItem(def);
                y += rowH + 6;
            }
            GUI.EndScrollView();
            if (Root.Input.InventoryPressed && !Fresh) Root.Ui.Remove(this);
        }
    }

    /// <summary>T / Enter online: type a chat line.</summary>
    public sealed class ChatScreen : UiScreen
    {
        readonly OnlineSession _s;
        string _text = "";
        bool _focused;
        public override bool ShowHud => true;
        public ChatScreen(OnlineSession s) { _s = s; }

        public override void Draw()
        {
            var r = new Rect(30, Ui.H - 330, 640, 50);
            Ui.Panel(r, 0.9f);
            GUI.SetNextControlName("chat");
            _text = GUI.TextField(new Rect(r.x + 10, r.y + 8, r.width - 20, 34), _text, Protocol.MaxChatChars);
            if (!_focused) { GUI.FocusControl("chat"); _focused = true; }
            Root.Input.TextFocus = true;
            var e = Event.current;
            if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
            {
                _s.SendChat(_text);
                _text = "";
                Close();
                e.Use();
            }
        }

        void Close()
        {
            Root.Input.TextFocus = false;
            GUI.FocusControl(null);
            Root.Ui.Remove(this);
        }

        public override void OnBack() => Close();
    }
}
