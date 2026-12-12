using System;
using System.Collections;
using System.Collections.Generic;
using Brasov.Content;
using Brasov.Jobs;
using Brasov.Sim;
using Brasov.World;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>
    /// Story mode and sandbox: time, money and saving are owned by this machine. Every login builds a few new
    /// blocks somewhere unimportant and writes the morning news about them.
    /// </summary>
    public sealed class LocalSession : GameSession
    {
        float _autosave = 300f, _constructionTimer;
        int _lastDay, _lastHour;
        readonly bool _newGame;

        public override GameMode Mode => Save.mode;
        public override bool CanSave => true;
        bool Sandbox => Save.mode == GameMode.Sandbox;

        public override float MinutesPerSecond
        {
            get
            {
                if (!Sandbox) return GameTime.DefaultMinutesPerSecond;
                if (Save.sandbox.freezeTime) return 0f;
                return GameTime.DefaultMinutesPerSecond * Mathf.Clamp(Save.sandbox.timeScale, 0.1f, 60f);
            }
        }

        public LocalSession(SaveGame save, bool newGame)
        {
            Save = save;
            _newGame = newGame;
        }

        public override IEnumerator Load(Action<float, LocText> progress)
        {
            progress?.Invoke(0.05f, new LocText("Reading the save…", "Se citește salvarea…"));
            Time = Save.time;
            Host = new GameHost(Save, () => Time);
            Host.GameAction += HandleGameAction;
            Host.Toast += t => Toast(t);
            if (Sandbox && Save.sandbox.allQualifications)
                foreach (var c in Brasov.Sim.Qualifications.Courses) if (!Save.qualifications.Contains(c.id)) Save.qualifications.Add(c.id);
            Save.needs.enabled = !Sandbox || Save.sandbox.needs;

            // A new login: the city has moved on a little.
            progress?.Invoke(0.2f, new LocText("The cranes are moving…", "Se mișcă macaralele…"));
            Save.loginNumber++;
            var events = ConstructionPlanner.OnLogin(Save.construction, Save.loginNumber, City.plots, Save.seed, 3);
            var ctx = NewsContextNow();
            ctx.construction = events;
            ctx.playerCrimes = Save.crime.reports;
            Save.news.Refresh(ctx);
            Save.wallet.IssueMonthlyBills(Time, 0, true);
            yield return null;

            var spawn = Save.position;
            if (spawn.x == 0f && spawn.z == 0f)
            {
                var home = BrasovMap.Landmark("player_home");
                if (home != null) spawn = new V3(home.position.x, 0f, home.position.y);
            }
            yield return LoadWorld(Save.construction, new Vector3(spawn.x, 0f, spawn.z), Save.yaw * Mathf.Rad2Deg, progress);

            if (!string.IsNullOrEmpty(Save.vehicle))
            {
                var model = VehicleCatalog.Get(Save.vehicle);
                if (model != null)
                {
                    var paint = model.paint ?? VehicleCatalog.RandomPaint(new System.Random(Save.seed));
                    SpawnVehicle(model, paint, Player.MapPos, true);
                }
            }
            _lastDay = Time.day;
            _lastHour = Time.HourInt;
        }

        protected override void CreateModeSystems()
        {
            base.CreateModeSystems();
            if (Save.mode == GameMode.Story) Story = new StoryDirector(this);
        }

        public override void Begin()
        {
            base.Begin();
            if (_newGame)
            {
                if (Save.mode == GameMode.Story) Root.Ui.Banner("Brașov", Loc.T("Gara Brașov · " + Time.Clock, "Gara Brașov · " + Time.Clock), 5f);
                else Root.Ui.Banner(Loc.T("Sandbox", "Sandbox"), Loc.T("The whole city is yours. Every job is open.", "Tot orașul e al tău. Toate joburile sunt deschise."), 5f);
            }
            else Root.Ui.Banner(Loc.T("Welcome back", "Bine ai revenit"), DistrictName(Player.MapPos) + " · " + Time.Clock, 4f);
            // Show the login news (new blocks!) once the player is in.
            int fresh = 0;
            foreach (var n in Save.news.items) if (n.day == Time.day && !n.read) fresh++;
            if (fresh > 0) Save.phone.Notify(PhoneApp.News, new LocText("Brașov News", "Știri Brașov"), new LocText($"{fresh} new stories today", $"{fresh} știri noi azi"), Time);
        }

        protected override float AdvanceClock(float realDt)
        {
            float minutes = realDt * MinutesPerSecond;
            if (minutes <= 0f) return 0f;
            Time = Time.AddMinutes(minutes);
            Save.playSeconds += realDt;
            AfterTimeMoved();
            _autosave -= realDt;
            if (_autosave <= 0f)
            {
                _autosave = 300f;
                if (!Root.Ui.BlocksGame && Settings.autosave) SaveNow(true);
            }
            if (Sandbox && Save.sandbox.constructionEveryHour)
            {
                _constructionTimer += minutes;
                if (_constructionTimer >= 60f) { _constructionTimer = 0f; BuildMore(); }
            }
            return minutes;
        }

        void AfterTimeMoved()
        {
            if (Time.day != _lastDay)
            {
                _lastDay = Time.day;
                var ctx = NewsContextNow();
                ctx.playerCrimes = Save.crime.reports;
                Save.news.Refresh(ctx);
                var bills = Save.wallet.IssueMonthlyBills(Time, 0, true);
                if (bills.Count > 0) Save.phone.Notify(PhoneApp.Bank, new LocText("New bills", "Facturi noi"), new LocText($"{bills.Count} bills arrived. Pay them at a bank or the post office.", $"Au sosit {bills.Count} facturi. Plătește-le la bancă sau la poștă."), Time);
                int overdue = 0;
                foreach (var b in Save.wallet.bills) if (!b.paid && Time.day - b.dueDay == 10) overdue++;
                if (overdue > 0)
                {
                    Save.wallet.bills.Add(new Bill { id = "penalty_" + Time.day, type = BillType.Fine, amount = 50 * overdue, dueDay = Time.day + 14, description = new LocText("Late payment penalties", "Penalități de întârziere") });
                    Save.phone.Notify(PhoneApp.Bank, new LocText("Penalties", "Penalități"), new LocText("Some bills are 10 days overdue. Penalties were added.", "Unele facturi au 10 zile întârziere. S-au adăugat penalități."), Time);
                }
            }
            _lastHour = Time.HourInt;
        }

        /// <summary>Sandbox option: more construction every game hour.</summary>
        void BuildMore()
        {
            Save.loginNumber++;
            var events = ConstructionPlanner.OnLogin(Save.construction, Save.loginNumber, City.plots, Save.seed, 2);
            if (events.Count == 0) return;
            World.SetConstruction(Save.construction);
            var ctx = NewsContextNow();
            ctx.construction = events;
            Save.news.Refresh(ctx);
            Toast(new LocText("New construction in the city!", "Construcții noi în oraș!"));
        }

        public override void SkipTime(float minutes)
        {
            if (minutes <= 0f) return;
            // Hunger and tiredness keep going while time is skipped (at rest).
            Save.needs.Tick(minutes, 0.15f, 0f);
            Time = Time.AddMinutes(minutes);
            AfterTimeMoved();
        }

        protected override WeatherState ComputeWeather()
        {
            if (Sandbox && Save.sandbox.weather >= 0)
            {
                var day = WeatherModel.ForDay(Save.seed, Time.day);
                float temp = Mathf.Lerp(day.minTemp, day.maxTemp, 0.6f);
                var k = (WeatherKind)Mathf.Clamp(Save.sandbox.weather, 0, 8);
                if (k == WeatherKind.Snow || k == WeatherKind.Blizzard) temp = Mathf.Min(temp, -2f);
                var w = WeatherModel.StateOf(k, temp);
                if (k == WeatherKind.Snow || k == WeatherKind.Blizzard) w.snowCover = Mathf.Max(w.snowCover, 0.8f);
                return w;
            }
            if (Save.mode == GameMode.Story && Story != null && Save.story.Chapter != null && Save.story.Chapter.weather.HasValue)
            {
                var day = WeatherModel.ForDay(Save.seed, Time.day);
                var k = Save.story.Chapter.weather.Value;
                float temp = k == WeatherKind.Snow || k == WeatherKind.Blizzard ? -4f : Mathf.Lerp(day.minTemp, day.maxTemp, 0.6f);
                var w = WeatherModel.StateOf(k, temp);
                if (k == WeatherKind.Snow || k == WeatherKind.Blizzard) w.snowCover = Mathf.Max(w.snowCover, 0.85f);
                return w;
            }
            return base.ComputeWeather();
        }

        public override void SaveNow(bool quiet)
        {
            if (Player == null) return;
            var p = Player.Position;
            Save.time = Time;
            Save.position = new V3(p.x, 0f, p.z);
            Save.yaw = Player.YawRadians;
            Save.vehicle = OwnCar != null ? OwnCar.Model.id : Save.vehicle;
            if (SaveSystem.Save(Save, out string error))
            {
                if (!quiet) Toast(new LocText("Game saved.", "Joc salvat."), Ui.Good);
            }
            else Toast(new LocText("Could not save: " + error, "Nu s-a putut salva: " + error), Ui.Bad);
        }

        public override void End()
        {
            if (Host != null) Host.GameAction -= HandleGameAction;
            base.End();
        }
    }
}
