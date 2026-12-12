using System;
using System.Collections;
using System.Collections.Generic;
using Brasov.Content;
using Brasov.Gfx;
using Brasov.Jobs;
using Brasov.Sim;
using Brasov.World;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>
    /// A running game: story, sandbox or online. Holds the player, the world systems (traffic, people, markers,
    /// interactions) and the life systems (jobs, phone, story, crime). Local and online sessions differ in who
    /// owns time and money; everything else is shared here.
    /// </summary>
    public abstract class GameSession
    {
        protected GameRoot Root => GameRoot.I;
        public CityLayout City => Root.City;
        public CityWorld World => Root.World;
        public GameSettings Settings => Root.Settings;

        public abstract GameMode Mode { get; }
        public bool Online => Mode == GameMode.Online;
        /// <summary>The player's data (for online sessions a local mirror of the server profile).</summary>
        public SaveGame Save { get; protected set; }
        public GameHost Host { get; protected set; }
        public GameTime Time { get; protected set; }
        public WeatherState Weather { get; protected set; }
        /// <summary>Set by <see cref="Load"/> when the session cannot start (refused connection, broken save).</summary>
        public LocText? LoadError { get; protected set; }
        /// <summary>The optional 18+ content: chosen per save, and the global setting works as a master switch.</summary>
        public virtual bool Dark => Save != null && Save.darkContent && Settings.darkContent;
        public virtual bool Paused => Root.Ui.PausesGame;
        public virtual bool CanSave => false;
        public virtual float MinutesPerSecond => GameTime.DefaultMinutesPerSecond;
        public string PlayerName => Save != null && !string.IsNullOrEmpty(Save.playerName) ? Save.playerName : Loc.T("Player", "Jucător");

        public Transform SessionRoot { get; private set; }
        public Transform ActorRoot { get; private set; }
        public PlayerController Player { get; protected set; }
        public MarkerSystem Markers { get; private set; }
        public TrafficSystem Traffic { get; private set; }
        public PedestrianSystem People { get; private set; }
        public InteractionSystem Interactions { get; private set; }
        public JobRunner Jobs { get; private set; }
        public PhoneSystem Phone { get; private set; }
        public StoryDirector Story { get; protected set; }
        public CrimeSystem Crime { get; protected set; }
        /// <summary>Vehicles that are not traffic: the player's own car, job vehicles, stolen or abandoned cars.</summary>
        public readonly List<VehicleController> Vehicles = new List<VehicleController>();
        public VehicleController OwnCar { get; protected set; }
        public bool DebugOverlay;
        /// <summary>Cutscene-like moments (dialogue, sleeping): no player control.</summary>
        public bool InputLocked;

        float _snowCheck, _cleanup, _fade, _fadeTarget, _hurtFlash;
        float _lastSnow = -1f;
        int _seasonDay = int.MinValue;
        Coroutine _snowRoutine;

        // ------------------------------------------------------------------ lifecycle

        /// <summary>Prepares the session behind the loading screen.</summary>
        public abstract IEnumerator Load(Action<float, LocText> progress);

        /// <summary>Shared part of loading: construction, season, player, systems. Call from <see cref="Load"/>.</summary>
        protected IEnumerator LoadWorld(IList<NewBuildingRecord> construction, Vector3 spawn, float yawDegrees, Action<float, LocText> progress)
        {
            SessionRoot = new GameObject("Session_" + Mode).transform;
            ActorRoot = new GameObject("Actors").transform;
            ActorRoot.SetParent(SessionRoot, false);

            progress?.Invoke(0.55f, new LocText("New buildings are going up…", "Se ridică blocuri noi…"));
            World.ClearConstruction();
            World.SetConstruction(construction);
            World.UpdateSeasonal(Time);
            Weather = ComputeWeather();
            _seasonDay = Time.day;
            yield return null;

            progress?.Invoke(0.62f, new LocText("Checking the weather on Tâmpa…", "Se verifică vremea pe Tâmpa…"));
            yield return World.RefreshSnow(Weather);
            _lastSnow = Weather.snowCover;

            progress?.Invoke(0.75f, new LocText("Finding a parking spot…", "Se caută un loc de parcare…"));
            var p = new V2(spawn.x, spawn.z);
            var ground = new Vector3(spawn.x, World.SurfaceHeight(spawn.x, spawn.z) + 0.1f, spawn.z);
            Player = PlayerController.Create(this, Save.appearance, ground, yawDegrees, ActorRoot);

            Markers = new MarkerSystem(this);
            Traffic = new TrafficSystem(this);
            People = new PedestrianSystem(this);
            Interactions = new InteractionSystem(this);
            Jobs = new JobRunner(this);
            Phone = new PhoneSystem(this);
            CreateModeSystems();
            ApplySettings(Settings);

            // Let the streets around the spawn point stream in before the curtain rises.
            progress?.Invoke(0.85f, new LocText("Opening the shutters…", "Se ridică obloanele…"));
            Root.Rig.Follow(Player.transform);
            Root.Rig.SetYaw(yawDegrees);
            float t = 0f;
            while (t < 2.5f)
            {
                t += UnityEngine.Time.unscaledDeltaTime;
                World.Atmosphere.Tick(Time, Weather, Root.Rig.Cam.transform.position, 0.016f);
                World.Tick(Player.Position, Root.Rig.Cam, 0.25f);
                progress?.Invoke(0.85f + 0.15f * Mathf.Clamp01(t / 2.5f), new LocText("Opening the shutters…", "Se ridică obloanele…"));
                yield return null;
            }
        }

        /// <summary>Story director, crime system and other mode-specific parts.</summary>
        protected virtual void CreateModeSystems()
        {
            if (Dark) Crime = new CrimeSystem(this);
        }

        /// <summary>Called once the loading screen is gone.</summary>
        public virtual void Begin()
        {
            _fade = 1f;
            _fadeTarget = 0f;
            Root.Rig.Follow(Player.transform);
            RegisterHome();
            Phone.Begin();
            Story?.Begin();
            Crime?.Begin();
            Jobs.Begin();
        }

        public virtual void End()
        {
            try
            {
                Jobs?.End();
                Traffic?.Clear();
                People?.Clear();
                Markers?.Clear();
                Crime?.End();
                Story?.End();
                Phone?.End();
            }
            catch (Exception e) { Debug.LogException(e); }
            foreach (var v in Vehicles) if (v != null) UnityEngine.Object.Destroy(v.gameObject);
            Vehicles.Clear();
            if (SessionRoot != null) UnityEngine.Object.Destroy(SessionRoot.gameObject);
            Root.Audio?.Ringing(false);
        }

        public virtual void ApplySettings(GameSettings s)
        {
            Traffic?.ApplySettings(s);
            People?.ApplySettings(s);
        }

        // ------------------------------------------------------------------ time and weather

        /// <summary>Advances the clock; returns the game minutes that passed.</summary>
        protected abstract float AdvanceClock(float realDt);

        protected virtual WeatherState ComputeWeather() => WeatherModel.At(Save != null ? Save.seed : GameRoot.CitySeed, Time);

        /// <summary>Moves time forward (sleeping, bus rides, jail). Local sessions only.</summary>
        public virtual void SkipTime(float minutes) { }

        // ------------------------------------------------------------------ frame

        public virtual void Tick(float dt)
        {
            var input = Root.Input;
            bool paused = Paused;
            bool controls = !Root.Ui.BlocksGame && !InputLocked;
            float minutes = paused ? 0f : AdvanceClock(dt);
            Weather = ComputeWeather();

            var cam = Root.Rig.Cam;
            World.Atmosphere.Tick(Time, Weather, cam.transform.position, paused ? 0f : dt, false);
            World.Tick(Player.Position, cam, dt);

            if (!paused)
            {
                Player.Tick(input, controls, dt);
                if (controls) Root.Rig.Look(input.Look, input.Zoom);
                Markers.Tick(dt);
                Traffic.Tick(dt);
                People.Tick(dt);
                Interactions.Tick(input, controls);
                Jobs.Tick(dt, minutes);
                Phone.Tick(dt, minutes);
                Story?.Tick(dt);
                Crime?.Tick(dt, minutes);
                TickNeeds(minutes);
                TickVehicles(dt);
                RescueFromBelowGround(dt);
                if (controls) HandleKeys(input);
            }
            TickSeasons(dt);
            UpdateAmbience(dt);
            _fade = Mathf.MoveTowards(_fade, _fadeTarget, dt * 1.6f);
            _hurtFlash = Mathf.MoveTowards(_hurtFlash, 0f, dt);
        }

        float _rescueCooldown;

        /// <summary>
        /// Safety net: whatever went wrong (a gap between colliders, a car pushed through a slope), nobody keeps falling
        /// under the city. Puts the player, or the car they drive, back on the surface.
        /// </summary>
        void RescueFromBelowGround(float dt)
        {
            _rescueCooldown -= dt;
            if (_rescueCooldown > 0f || Player == null) return;
            var p = Player.Position;
            float ground = World.GroundHeight(p.x, p.z);
            if (p.y > ground - 6f) return;
            _rescueCooldown = 2f;
            var safe = World.Snap(new V2(p.x, p.z), 0.4f);
            if (Player.InVehicle)
            {
                var v = Player.Vehicle;
                v.Place(safe + Vector3.up * 0.6f, Quaternion.Euler(0f, v.transform.eulerAngles.y, 0f));
            }
            else Player.Teleport(safe, Player.YawDegrees);
            Debug.LogWarning($"[Brasov] The player was {ground - p.y:0} m under the ground at ({p.x:0}, {p.z:0}); moved back up.");
        }

        public virtual void FixedTick(float dt)
        {
            if (Paused) return;
            Traffic?.FixedTick(dt);
            Crime?.FixedTick(dt);
        }

        public virtual void LateTick(float dt) { }

        protected virtual void HandleKeys(InputService input)
        {
            if (input.PhonePressed) Root.Ui.Push(new PhoneScreen(this));
            else if (input.MapPressed) Root.Ui.Push(new MapScreen(this));
            else if (input.InventoryPressed) Root.Ui.Push(new InventoryScreen(this));
            else if (input.EmotePressed && !Player.InVehicle) Root.Ui.Push(new EmoteScreen(this));
            if (input.CameraPressed) Root.Rig.ToggleFirstPerson();
            if (input.DebugPressed) DebugOverlay = !DebugOverlay;
            if (input.QuickSavePressed && CanSave) SaveNow(false);
            if (input.VehiclePressed) ToggleVehicle();
        }

        /// <summary>F: get out, or get into the nearest car we are allowed to use (own, job, or any car with dark content on).</summary>
        public void ToggleVehicle()
        {
            if (Player.InVehicle)
            {
                if (!Player.ExitVehicle()) Toast(new LocText("Slow down before getting out.", "Încetinește înainte să cobori."));
                return;
            }
            var pos = Player.Position;
            VehicleController best = null;
            float bestD = 4.5f;
            foreach (var v in Vehicles)
            {
                if (v == null || v.Driver != null) continue;
                float d = Vector3.Distance(v.transform.position, pos) - v.Width * 0.5f;
                if (d < bestD) { bestD = d; best = v; }
            }
            if (best != null)
            {
                if (best.OwnedBy == null && !best.JobVehicle && !Dark)
                {
                    Toast(new LocText("This is not your car.", "Nu e mașina ta."));
                    return;
                }
                if (best.OwnedBy == null && !best.JobVehicle && !best.Stolen && Crime != null) Crime.OnCarTaken(best, false);
                Player.EnterVehicle(best);
                return;
            }
            if (Dark && Crime != null)
            {
                // Traffic cars (carjacking) and parked cars (theft) are only possible with dark content.
                var t = Traffic.Nearest(pos, 4f);
                if (t != null && t.SpeedKmh < 12f)
                {
                    Traffic.Release(t);
                    t.Stolen = true;
                    Vehicles.Add(t);
                    Crime.OnCarTaken(t, true);
                    Player.EnterVehicle(t);
                    return;
                }
                if (World.Props.TakeParkedCar(pos, 5f, out var cp, out var yaw, out int body, out var paint))
                {
                    var model = VehicleCatalog.ForBody((VehicleBody)body);
                    var v = VehicleController.Create(model, paint, cp + Vector3.up * 0.05f, Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f), ActorRoot);
                    v.Stolen = true;
                    v.Abandoned = true;
                    Vehicles.Add(v);
                    Crime.OnCarTaken(v, false);
                    Player.EnterVehicle(v);
                }
            }
        }

        /// <summary>Spawns a car at a road-side spot near a point (own car delivery, job vehicles).</summary>
        public VehicleController SpawnVehicle(VehicleModel model, Color paint, V2 near, bool ownCar = false)
        {
            var spot = ParkingSpot(near, out float yawDeg);
            var v = VehicleController.Create(model, paint, spot, Quaternion.Euler(0f, yawDeg, 0f), ActorRoot);
            Vehicles.Add(v);
            if (ownCar)
            {
                if (OwnCar != null && OwnCar != v && OwnCar.Driver == null)
                {
                    Vehicles.Remove(OwnCar);
                    UnityEngine.Object.Destroy(OwnCar.gameObject);
                }
                OwnCar = v;
                v.OwnedBy = model.id;
            }
            return v;
        }

        /// <summary>A free spot at the side of the nearest street.</summary>
        public Vector3 ParkingSpot(V2 near, out float yawDeg)
        {
            var graph = Root.CarGraph;
            int n = graph.Nearest(near, 300f);
            yawDeg = 0f;
            if (n < 0) return World.Snap(near, 0.3f);
            int nb = graph.Degree(n) > 0 ? graph.Neighbour(n, 0) : n;
            var dir = (graph.pos[nb] - graph.pos[n]).Normalized;
            if (dir.SqrLength < 0.01f) dir = new V2(0, 1);
            var road = graph.RoadOf(n);
            var right = new V2(dir.y, -dir.x);
            for (int attempt = 0; attempt < 6; attempt++)
            {
                var p = graph.pos[n] + right * (road.halfWidth - 1.1f) + dir * (attempt * 6f);
                var world = World.Snap(p, 0.35f);
                if (!Physics.CheckBox(world + Vector3.up * 1.0f, new Vector3(1.1f, 0.7f, 2.6f), Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.y)), ~((1 << Layers.Player) | (1 << Layers.IgnoreRaycast)), QueryTriggerInteraction.Ignore))
                {
                    yawDeg = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
                    return world;
                }
            }
            yawDeg = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
            return World.Snap(graph.pos[n] + right * (road.halfWidth - 1.1f), 0.35f);
        }

        void TickVehicles(float dt)
        {
            _cleanup -= dt;
            if (_cleanup > 0f) return;
            _cleanup = 2f;
            var pos = Player.Position;
            for (int i = Vehicles.Count - 1; i >= 0; i--)
            {
                var v = Vehicles[i];
                if (v == null) { Vehicles.RemoveAt(i); continue; }
                if (v.Driver != null || v == OwnCar || v.JobVehicle && Jobs.JobCar == v) continue;
                // Abandoned cars disappear once far away.
                if (Vector3.Distance(v.transform.position, pos) > 420f)
                {
                    Vehicles.RemoveAt(i);
                    UnityEngine.Object.Destroy(v.gameObject);
                }
            }
        }

        // ------------------------------------------------------------------ needs and health

        public float SpeedFactor => Save != null ? Save.needs.SpeedFactor : 1f;

        protected virtual void TickNeeds(float minutes)
        {
            if (Save == null || minutes <= 0f) return;
            var needs = Save.needs;
            float cold = 0f;
            if (!Player.InVehicle && Weather.temperature < 2f)
            {
                cold = Mathf.Clamp01((2f - Weather.temperature) / 14f);
                if (Items.Has("geaca")) cold *= 0.25f;
            }
            needs.Tick(minutes, Player.Activity, cold);
            if (needs.Dead) Collapse(new LocText("You collapsed from exhaustion.", "Ai leșinat de epuizare."));
        }

        /// <summary>Damage from falls, crashes or fights.</summary>
        public void Hurt(float amount, LocText reason)
        {
            if (Save == null || amount <= 0f) return;
            Save.needs.health = Mathf.Max(0f, Save.needs.health - amount);
            _hurtFlash = Mathf.Clamp01(_hurtFlash + amount / 30f);
            Root.Input.Rumble(Settings, 0.6f, 0.8f, 0.25f);
            if (Save.needs.health <= 0f) Collapse(reason);
        }

        /// <summary>Health reached zero: wake up in hospital (with a bill).</summary>
        protected virtual void Collapse(LocText reason)
        {
            if (Player.InVehicle) Player.ExitVehicle(true);
            var hospital = BrasovMap.Landmark("hospital");
            var pos = hospital != null ? hospital.position : Player.MapPos;
            Teleport(pos, 0f);
            Save.needs.health = 55f;
            Save.needs.energy = Mathf.Max(Save.needs.energy, 45f);
            Save.needs.hunger = Mathf.Max(Save.needs.hunger, 40f);
            SkipTime(6f * 60f);
            long bill = Online ? 0 : 350;
            if (bill > 0)
                Save.wallet.bills.Add(new Bill { id = "hospital_" + Time.day, type = BillType.Hospital, amount = bill, dueDay = Time.day + 14, description = new LocText("County hospital", "Spitalul Județean") });
            Root.Ui.Push(new MessageScreen(new LocText("County Emergency Hospital", "Spitalul Clinic Județean de Urgență"),
                LocText.Concat(reason, new LocText(" You woke up six hours later. The doctors say you need food and sleep.", " Te-ai trezit după șase ore. Medicii spun că ai nevoie de mâncare și somn."))));
            AddPlayerNews(PlayerEventKind.Hospitalized, reason);
        }

        public void Teleport(V2 p, float yawDegrees)
        {
            var pos = new Vector3(p.x, World.SurfaceHeight(p.x, p.y) + 0.15f, p.y);
            Player.Teleport(pos, yawDegrees);
            Root.Rig.SetYaw(yawDegrees);
            Root.Rig.Post.Cut();
        }

        // ------------------------------------------------------------------ world queries

        public GroundLayer GroundLayerAt(Vector3 pos)
        {
            float snow = World.Atmosphere != null ? World.Atmosphere.SnowCover : 0f;
            if (Physics.Raycast(pos + Vector3.up * 0.6f, Vector3.down, out var hit, 2f, Layers.Ground, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider is TerrainCollider && World.Splat != null)
                    return World.Splat.Dominant(pos.x, pos.z, Weather.snowCover, TerrainBuilder.SnowLine(Weather.temperature, Weather.snowCover));
                return snow > 0.45f ? GroundLayer.Snow : GroundLayer.Urban;
            }
            return GroundLayer.Grass;
        }

        public string DistrictName(V2 p) => BrasovMap.DistrictNameAt(p);

        void TickSeasons(float dt)
        {
            if (Time.day != _seasonDay)
            {
                _seasonDay = Time.day;
                World.UpdateSeasonal(Time);
            }
            _snowCheck -= dt;
            if (_snowCheck <= 0f)
            {
                _snowCheck = 20f;
                if (Mathf.Abs(Weather.snowCover - _lastSnow) > 0.12f)
                {
                    _lastSnow = Weather.snowCover;
                    if (_snowRoutine != null) Root.StopCoroutine(_snowRoutine);
                    _snowRoutine = Root.StartCoroutine(World.RefreshSnow(Weather));
                }
            }
        }

        void UpdateAmbience(float dt)
        {
            var p = Player.MapPos;
            var d = BrasovMap.DistrictAt(p);
            float city = d == null ? 0.15f : d.density;
            Root.Audio.SetAmbience(Weather.rain, Weather.wind, city, World.Atmosphere.Daylight, Player.InVehicle ? 0.6f : 0f, dt);
        }

        // ------------------------------------------------------------------ economy (local; online overrides)

        public virtual long Cash => Save.wallet.cash;
        public virtual long Bank => Save.wallet.bank;
        public long Money => Cash + Bank;
        public virtual Inventory Items => Save.inventory;
        public virtual JobProgress JobState => Save.jobs;
        public virtual ICollection<string> Qualifications => Save.qualifications;
        public virtual bool CleanRecord => Save.crime.CleanRecord(Time.day);
        public bool InfiniteMoney => Mode == GameMode.Sandbox && Save.sandbox.infiniteMoney;

        /// <summary>Pays for goods or a service. False (with a message) when there is not enough money.</summary>
        public virtual bool Spend(long amount, LocText what, MoneyCategory category, bool card = true)
        {
            if (amount <= 0) return true;
            if (InfiniteMoney) return true;
            if (!Save.wallet.Pay(amount, what, category, Time, card))
            {
                Root.Audio.Error();
                Toast(new LocText("Not enough money.", "Nu ai destui bani."), Ui.Bad);
                return false;
            }
            Root.Audio.Cash();
            return true;
        }

        public virtual void Earn(long amount, LocText what, MoneyCategory category, bool toBank = false)
        {
            if (amount <= 0) return;
            Save.wallet.Earn(amount, what, category, Time, toBank);
            Root.Audio.Cash();
        }

        public virtual bool BuyItem(ItemDef item, int count = 1, bool card = true)
        {
            if (item == null || count <= 0) return false;
            if (!item.legal && !Dark) return false;
            if (!Spend((long)item.price * count, item.name, item.category == ItemCategory.Food || item.category == ItemCategory.Drink ? MoneyCategory.Food : MoneyCategory.Shopping, card)) return false;
            Items.Add(item.id, count);
            Toast(LocText.Concat(new LocText("Bought: ", "Ai cumpărat: "), item.name));
            ReportStory(new StoryEvent { kind = StoryEventKind.ItemBought, target = item.id, amount = count });
            return true;
        }

        /// <summary>Eats, drinks or uses an item from the inventory.</summary>
        public virtual bool UseItem(ItemDef item)
        {
            if (item == null || !Items.Has(item.id)) return false;
            if (item.category == ItemCategory.Document || item.category == ItemCategory.Tool) return false;
            Items.Remove(item.id);
            Save.needs.Apply(item);
            Toast(LocText.Concat(new LocText("Used: ", "Ai folosit: "), item.name));
            return true;
        }

        public virtual bool Hire(JobDef job, out LocText reason)
        {
            bool ok = JobState.Hire(job, Qualifications, CleanRecord, Dark, out reason);
            if (ok)
            {
                ReportStory(StoryEvent.Of(StoryEventKind.JobTaken, job.id));
                AddPlayerNews(PlayerEventKind.NewJob, job.title);
                if (!job.IsGig) Save.phone.AddContact("boss_" + job.id);
            }
            return ok;
        }

        public virtual void QuitJob()
        {
            Jobs.EndShift(true);
            JobState.Quit();
        }

        public virtual bool TakeCourse(Qualifications.Course course, out LocText reason)
        {
            reason = default;
            if (Qualifications.Contains(course.id)) { reason = new LocText("You already have this qualification.", "Ai deja această calificare."); return false; }
            if (!string.IsNullOrEmpty(course.requires) && !Qualifications.Contains(course.requires))
            {
                var req = Brasov.Sim.Qualifications.Get(course.requires);
                reason = LocText.Concat(new LocText("First you need: ", "Întâi ai nevoie de: "), req != null ? req.name : new LocText(course.requires, course.requires));
                return false;
            }
            if (!Spend(course.cost, course.name, MoneyCategory.Education)) { reason = new LocText("Not enough money.", "Nu ai destui bani."); return false; }
            Qualifications.Add(course.id);
            SkipTime(Mathf.Min(course.hours, 8) * 60f);
            reason = LocText.Concat(new LocText("New qualification: ", "Calificare nouă: "), course.name);
            return true;
        }

        /// <summary>Reports a finished job task; the result comes back through <see cref="JobRunner.OnTaskResult"/>.</summary>
        public virtual void TaskCompleted(JobDef job, JobTask task, int offerId, float quality, float km, bool late)
        {
            var rng = new Rng((int)Rng.Hash(Save.seed, Time.day, task.index + 1));
            var result = JobState.CompleteTask(job, task, quality, km, late, Time, Weather, rng);
            if (result.pay > 0) Earn(result.pay + result.tips, job.title, MoneyCategory.Salary, !job.IsGig);
            Jobs.OnTaskResult(result);
        }

        /// <summary>A crime happened (dark content). Local sessions handle it in <see cref="CrimeSystem"/>; online also tells the server.</summary>
        public virtual void CrimeCommitted(CrimeDef def, CrimeOutcome outcome, V2 pos) { }

        public virtual void PayBill(Bill bill)
        {
            if (bill == null || bill.paid) return;
            if (InfiniteMoney) bill.paid = true;
            else if (!Save.wallet.PayBill(bill, Time)) { Root.Audio.Error(); Toast(new LocText("Not enough money in the bank.", "Nu ai destui bani în cont."), Ui.Bad); return; }
            Root.Audio.Cash();
            ReportStory(StoryEvent.Of(StoryEventKind.BillPaid, bill.type.ToString()));
        }

        // ------------------------------------------------------------------ services (places, phone, crime)

        /// <summary>Sleeping or resting: time passes (local only) and energy comes back.</summary>
        public void Rest(float hours, float quality, LocText wakeUp)
        {
            Root.StartCoroutine(RestRoutine(hours, quality, wakeUp));
        }

        IEnumerator RestRoutine(float hours, float quality, LocText wakeUp)
        {
            InputLocked = true;
            FadeOut();
            yield return new WaitForSecondsRealtime(0.8f);
            SkipTime(hours * 60f);
            Save.needs.Sleep(hours, quality);
            ReportStory(StoryEvent.Of(StoryEventKind.Slept, null, Mathf.RoundToInt(hours)));
            if (CanSave) SaveNow(true);
            yield return new WaitForSecondsRealtime(0.5f);
            FadeIn();
            InputLocked = false;
            Root.Ui.Banner(wakeUp.Value, Time.Clock, 3f);
        }

        /// <summary>A trip by bus, taxi or cable car: fade out, move, time passes, fade in.</summary>
        public void Travel(V2 destination, float minutes, LocText arrival)
        {
            Root.StartCoroutine(TravelRoutine(destination, minutes, arrival));
        }

        IEnumerator TravelRoutine(V2 destination, float minutes, LocText arrival)
        {
            InputLocked = true;
            FadeOut();
            yield return new WaitForSecondsRealtime(0.7f);
            if (Player.InVehicle) Player.ExitVehicle(true);
            Teleport(destination, Player.YawDegrees);
            SkipTime(minutes);
            // Let the destination stream in behind the black screen.
            float t = 0f;
            while (t < 1.2f)
            {
                t += UnityEngine.Time.unscaledDeltaTime;
                World.Tick(Player.Position, Root.Rig.Cam, 0.25f);
                yield return null;
            }
            FadeIn();
            InputLocked = false;
            if (!arrival.IsEmpty) Root.Ui.Banner(arrival.Value, Time.Clock, 3f);
        }

        public virtual void Deposit(long amount)
        {
            amount = Math.Min(amount, Save.wallet.cash);
            if (amount <= 0) return;
            Save.wallet.Deposit(amount, Time);
            Root.Audio.Cash();
        }

        public virtual void Withdraw(long amount)
        {
            if (amount <= 0) return;
            if (Save.wallet.bank < amount) { Toast(new LocText("Not enough money in the account.", "Nu ai destui bani în cont."), Ui.Bad); return; }
            Save.wallet.Withdraw(amount, Time);
            Root.Audio.Cash();
        }

        /// <summary>A new set of clothes picked by the shop assistant.</summary>
        public void NewOutfit()
        {
            var look = Save.appearance.Clone();
            var r = new Rng((int)Rng.Hash(Save.seed, Time.day, (int)Time.minute));
            look.topColor = r.Range(0, Appearance.ClothColors.Length);
            look.bottomColor = r.Range(0, Appearance.ClothColors.Length);
            look.shoeColor = r.Range(0, Appearance.ClothColors.Length);
            look.topStyle = r.Range(0, 3);
            Save.appearance = look;
            Player.SetLook(look);
            Toast(new LocText("Looking good!", "Arăți bine!"), Ui.Good);
        }

        /// <summary>Betting shop (dark content, local only).</summary>
        public void Bet(int stake, float odds, float chance)
        {
            if (!Dark || Online) return;
            if (!Spend(stake, new LocText("Bet", "Pariu"), MoneyCategory.Crime, false)) return;
            var r = new Rng((int)Rng.Hash(Save.seed, Time.day, (int)(Time.minute * 10f)));
            if (r.Value < chance)
            {
                long win = Mathf.RoundToInt(stake * odds);
                Earn(win, new LocText("Winning bet", "Pariu câștigat"), MoneyCategory.Crime);
                Toast(new LocText($"FC Brașov won! +{win} lei", $"FC Brașov a câștigat! +{win} lei"), Ui.Good);
            }
            else Toast(new LocText("FC Brașov lost 0–2. The money is gone.", "FC Brașov a pierdut cu 0–2. Banii s-au dus."), Ui.Bad);
        }

        /// <summary>Car dealer: buys a car (or brings an owned one) and parks it outside.</summary>
        public virtual void BuyVehicle(VehicleModel model, V2 near)
        {
            bool owned = Save.ownedVehicles.Contains(model.id);
            if (!owned)
            {
                if (!Spend(model.price, model.name, MoneyCategory.Vehicle)) return;
                Save.ownedVehicles.Add(model.id);
                AddPlayerNews(PlayerEventKind.BoughtCar, model.name, model.price);
            }
            Save.vehicle = model.id;
            var paint = model.paint ?? VehicleCatalog.RandomPaint(new System.Random(Save.seed + Save.ownedVehicles.Count));
            SpawnVehicle(model, paint, near, true);
            Toast(new LocText("Your " + model.name + " is parked outside.", model.name + " te așteaptă afară."), Ui.Good);
        }

        /// <summary>Real estate agency: buys a flat in one of the new blocks.</summary>
        public virtual void BuyHome(NewBuildingRecord record, long price)
        {
            if (!Spend(price, new LocText("Apartment " + record.project, "Apartament " + record.project), MoneyCategory.Housing)) return;
            Save.home = "plot:" + record.plotId;
            AddPlayerNews(PlayerEventKind.BoughtHome, new LocText(record.project, record.project), (int)price);
            RegisterHome();
            Toast(new LocText("Congratulations, you own a home! It's marked on the map.", "Felicitări, ai o casă! E marcată pe hartă."), Ui.Good);
        }

        /// <summary>Resolves story places plus the player's own home ("plot:N" for a flat in a new block).</summary>
        public bool ResolvePlace(string id, out V2 pos)
        {
            pos = V2.Zero;
            if (string.IsNullOrEmpty(id)) return false;
            if (id.StartsWith("plot:", StringComparison.Ordinal) && int.TryParse(id.Substring(5), out int plotId))
            {
                var plot = ConstructionPlanner.FindPlot(City.plots, plotId);
                if (plot == null) return false;
                // The entrance: the middle of the long side facing south.
                pos = plot.box.center;
                return true;
            }
            return StoryCatalog.TryResolvePlace(id, City, out pos);
        }

        InteractionSystem.Interactable _home;
        Marker _homeMarker;

        /// <summary>The front door of home: sleep, shower, cook, save.</summary>
        protected void RegisterHome()
        {
            if (_home != null) Interactions.Unregister(_home);
            if (_homeMarker != null) Markers.Remove(_homeMarker);
            if (!ResolvePlace(Save.home, out var p)) return;
            var poi = new PoiSpec { id = Save.home, name = new LocText("Home", "Acasă"), type = PoiType.Home, pos = p };
            var door = World.Snap(p, 1f);
            _home = Interactions.Register(door, 5f, new LocText("Home", "Acasă"), () => Interactions.OpenPoi(poi), this);
            _homeMarker = Markers.Add(p, MarkerKind.Home, new LocText("Home", "Acasă"), Ui.Good, 4f, false, false, this, -10);
        }

        /// <summary>Hit a pedestrian with a car.</summary>
        public virtual void OnPedestrianHit(PedestrianSystem.Ped ped, float speed)
        {
            Hurt(0f, default);
            if (Dark && Crime != null)
            {
                Save.crime.wanted = Mathf.Min(CrimeState.MaxStars, Mathf.Max(Save.crime.wanted, 0) + (speed > 12f ? 2 : 1));
                Toast(new LocText("You hit someone! The police are coming.", "Ai lovit pe cineva! Vine poliția."), Ui.Bad);
            }
            else
            {
                long fine = speed > 12f ? 1500 : 600;
                Save.wallet.bills.Add(new Bill { id = "fine_" + Time.day + "_" + (int)Time.minute, type = BillType.Fine, amount = fine, dueDay = Time.day + 15, description = new LocText("Traffic police fine", "Amendă de la Poliția Rutieră") });
                Toast(new LocText($"You hit a pedestrian. They'll be fine, but you got a {fine} lei fine.", $"Ai lovit un pieton. Va fi bine, dar ai primit o amendă de {fine} lei."), Ui.Bad);
            }
        }

        /// <summary>The next task of a shift (local: generated; online: from the server's job board).</summary>
        public virtual JobTask NextJobTask(JobDef job, int index, V2 from, out int offerId)
        {
            offerId = -1;
            var buildings = World.ConstructionBuildings();
            return JobTaskGenerator.Generate(job, City, from, Save.seed + Time.day * 101, index, buildings);
        }

        /// <summary>Closes the shift and pays the end-of-shift bonus.</summary>
        public virtual ShiftSummary FinishShift(JobDef job)
        {
            var summary = JobState.EndShift(job, Time);
            if (summary.bonus > 0) Earn(summary.bonus, LocText.Concat(job.title, new LocText(" bonus", " bonus")), MoneyCategory.Salary, true);
            if (summary.promoted) AddPlayerNews(PlayerEventKind.Promotion, summary.newRank != null ? summary.newRank.title : job.title);
            if (JobState.totalShifts > 0 && JobState.totalShifts % 10 == 0) AddPlayerNews(PlayerEventKind.ShiftMilestone, job.title, JobState.totalShifts);
            return summary;
        }

        /// <summary>The player sent a text (online: also delivered to other players).</summary>
        public virtual void OnPlayerMessage(string to, string text) { }

        /// <summary>Applies an arrest: fine, confiscation, hours in custody.</summary>
        public virtual ArrestResult ArrestPlayer()
        {
            var r = Save.crime.Arrest(Save.wallet, Save.inventory, Time);
            SkipTime(r.jailHours * 60f);
            return r;
        }

        /// <summary>Game actions from dialogue ("offer:courier", "mark:sites", "taxi:call"...).</summary>
        public virtual void HandleGameAction(string action)
        {
            if (string.IsNullOrEmpty(action)) return;
            if (Phone != null && Phone.HandleAction(action)) return;
            if (Crime != null && Crime.HandleAction(action)) return;
            var parts = action.Split(':');
            string arg = parts.Length > 1 ? parts[1] : "";
            switch (parts[0])
            {
                case "offer":
                {
                    var job = JobCatalog.Get(arg);
                    if (job == null) return;
                    bool ok = Hire(job, out var reason);
                    Toast(reason, ok ? Ui.Good : Ui.Bad);
                    if (ok) Markers.SetWaypoint(JobTaskGenerator.Workplace(job, City));
                    return;
                }
                case "mark":
                    if (arg == "shop")
                    {
                        PoiSpec best = null;
                        float bd = float.MaxValue;
                        foreach (var poi in City.pois)
                        {
                            if (poi.type != PoiType.Shop && poi.type != PoiType.Supermarket && poi.type != PoiType.NonStop) continue;
                            float d = V2.SqrDistance(poi.pos, Player.MapPos);
                            if (d < bd) { bd = d; best = poi; }
                        }
                        if (best != null) Markers.SetWaypoint(best.pos);
                    }
                    else if (arg == "sites")
                    {
                        foreach (var r in Save.construction)
                        {
                            if (r.Finished) continue;
                            var plot = ConstructionPlanner.FindPlot(City.plots, r.plotId);
                            if (plot != null) { Markers.SetWaypoint(plot.box.center); break; }
                        }
                    }
                    return;
                case "place":
                case "landmark":
                    if (ResolvePlace(arg, out var p)) Markers.SetWaypoint(p);
                    return;
                case "site":
                    if (int.TryParse(arg, out int plotId))
                    {
                        var plot = ConstructionPlanner.FindPlot(City.plots, plotId);
                        if (plot != null) Markers.SetWaypoint(plot.box.center);
                    }
                    return;
            }
        }

        // ------------------------------------------------------------------ story, news, dialogue

        public void ReportStory(StoryEvent e) => Story?.Report(e);

        public virtual void AddPlayerNews(PlayerEventKind kind, LocText detail, int amount = 0)
        {
            if (Save == null) return;
            var ctx = NewsContextNow();
            var item = NewsGenerator.FromPlayerEvent(new PlayerEvent { kind = kind, detail = detail, amount = amount, hasWhere = true, where = Player != null ? Player.MapPos : V2.Zero }, ctx);
            if (item != null) Save.news.Add(new[] { item });
        }

        public NewsContext NewsContextNow() => new NewsContext
        {
            seed = Save.seed, now = Time, loginNumber = Save.loginNumber, darkContent = Dark, playerName = PlayerName,
            records = Save.construction, online = Online,
        };

        /// <summary>Runs a conversation (face to face or on the phone).</summary>
        public DialogueScreen StartDialogue(DialogueTree tree, Vector3? npcHead = null, Action onEnd = null)
        {
            if (tree == null) return null;
            var screen = new DialogueScreen(this, tree, npcHead, onEnd);
            Root.Ui.Push(screen);
            return screen;
        }

        // ------------------------------------------------------------------ saving

        /// <summary>Writes the save (quietly for autosaves).</summary>
        public virtual void SaveNow(bool quiet) { }

        public virtual void OpenPause() => Root.Ui.Push(new PauseScreen(this));

        // ------------------------------------------------------------------ messages

        public void Toast(LocText text, Color? color = null) => Root.Ui.Toast(text, color);

        public void FadeOut() => _fadeTarget = 1f;
        public void FadeIn() => _fadeTarget = 0f;

        // ------------------------------------------------------------------ drawing

        public virtual void DrawHud() => Hud.Draw(this);

        /// <summary>Drawn above every screen: fades, damage flash, debug numbers.</summary>
        public virtual void DrawOverlay()
        {
            if (_hurtFlash > 0.01f) Ui.Rect(new Rect(0, 0, Ui.W, Ui.H), new Color(0.6f, 0f, 0f, _hurtFlash * 0.35f));
            if (_fade > 0.001f) Ui.Rect(new Rect(0, 0, Ui.W, Ui.H), new Color(0f, 0f, 0f, _fade));
            if (DebugOverlay) Hud.DrawDebug(this);
        }
    }
}
