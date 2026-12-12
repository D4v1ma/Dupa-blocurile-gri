using System.Collections.Generic;
using Brasov.Content;
using Brasov.Jobs;
using Brasov.Sim;
using Brasov.World;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>
    /// The optional dark side (18+ setting): pickpocketing, stolen cars, gang jobs, the wanted level, police
    /// cars that chase the player, arrests, bribes and the chop shop. Only created when dark content is on.
    /// </summary>
    public sealed class CrimeSystem
    {
        readonly GameSession _s;
        CrimeState St => _s.Save.crime;
        readonly List<VehicleController> _police = new List<VehicleController>();
        readonly Rng _rng;
        float _spawnTimer, _arrestTimer, _seenTimer;
        bool _seen;

        // Current gang job.
        CrimeDef _job;
        V2 _jobTarget, _jobPickup;
        bool _jobPicked;
        float _jobStarted;
        Marker _jobMarker;
        int _raceCheckpoint;
        List<V2> _raceRoute;

        public int Wanted => St.wanted;
        public float Heat => St.heat;
        public bool Seen => _seen;
        public CrimeDef ActiveJob => _job;
        public IReadOnlyList<VehicleController> Police => _police;

        public CrimeSystem(GameSession s)
        {
            _s = s;
            _rng = new Rng(s.Save.seed * 31 + s.Time.day);
        }

        public void Begin() { }

        public void End()
        {
            foreach (var p in _police) if (p != null) Object.Destroy(p.gameObject);
            _police.Clear();
            CancelJob();
        }

        public void AddHeat(float amount) => St.heat = Mathf.Min(100f, St.heat + amount);

        // ------------------------------------------------------------------ crimes

        float Crowd(Vector3 pos) => Mathf.Clamp01(_s.People.CountNear(pos, 25f) / 8f);

        /// <summary>Runs the dice of a crime and applies the consequences.</summary>
        CrimeOutcome Commit(CrimeDef def, float skill)
        {
            var pos = _s.Player.Position;
            var o = St.Commit(def, _s.Time, _s.Player.MapPos, skill, Crowd(pos), _rng);
            if (o.payout > 0) _s.Earn(o.payout, def.name, MoneyCategory.Crime);
            _s.Toast(o.message, o.success ? Ui.Accent : Ui.Bad);
            if (o.witnessed) _s.People.Panic(pos, 30f);
            _s.CrimeCommitted(def, o, _s.Player.MapPos);
            if (o.success) _s.ReportStory(StoryEvent.Of(StoryEventKind.CrimeDone, def.type.ToString()));
            return o;
        }

        public void Pickpocket(PedestrianSystem.Ped ped)
        {
            var def = CrimeCatalog.Get(CrimeType.Pickpocket);
            ped.wait = 4f;
            GameRoot.I.Ui.Push(new MinigameScreen(_s, Minigame.Timing, null, 2, score =>
            {
                var o = Commit(def, score);
                if (!o.success || o.witnessed) ped.flee = 8f;
            }));
        }

        public void OnCarTaken(VehicleController v, bool carjack)
        {
            v.Stolen = true;
            var def = CrimeCatalog.Get(CrimeType.CarTheft);
            var o = St.Commit(def, _s.Time, _s.Player.MapPos, carjack ? 0.35f : 0.6f, Crowd(v.transform.position) + (carjack ? 0.5f : 0f), _rng);
            if (carjack || o.witnessed)
            {
                St.wanted = Mathf.Max(St.wanted, carjack ? 2 : 1);
                _s.People.Panic(v.transform.position, 25f);
            }
            _s.Toast(carjack ? new LocText("Carjacking! The police will be looking for this car.", "Furt de mașină cu forța! Poliția va căuta mașina asta.") : o.message, Ui.Bad);
            _s.CrimeCommitted(def, o, _s.Player.MapPos);
        }

        /// <summary>The chop shop at the Garages buys stolen cars.</summary>
        public void ChopShopActions(List<PoiAction> list)
        {
            var near = StolenCarNear(25f);
            var sec = new LocText("Garage", "Garaj");
            if (near != null)
            {
                int price = Mathf.RoundToInt(Mathf.Max(1500, near.Model.price * 0.12f) / 50f) * 50;
                list.Add(new PoiAction
                {
                    section = sec, label = new LocText("Sell the " + near.Model.name, "Vinde " + near.Model.name), detail = new LocText("No papers, no questions.", "Fără acte, fără întrebări."),
                    price = 0,
                    run = () =>
                    {
                        if (_s.Player.Vehicle == near) _s.Player.ExitVehicle(true);
                        _s.Vehicles.Remove(near);
                        Object.Destroy(near.gameObject);
                        _s.Earn(price, new LocText("Car parts", "Piese auto"), MoneyCategory.Crime);
                        St.AddRespect(GangId.Garaje, 4);
                        _s.Toast(new LocText($"Sold for {price} lei.", $"Vândută cu {price} lei."), Ui.Accent);
                        return true;
                    },
                });
            }
            foreach (var def in CrimeCatalog.Available(true, St))
            {
                if (def.type == CrimeType.Pickpocket || def.type == CrimeType.CarTheft || def.type == CrimeType.Bribe) continue;
                var d = def;
                list.Add(new PoiAction
                {
                    section = new LocText("Work for the gangs", "Treabă pentru găști"), label = def.name, detail = def.description,
                    enabled = _job == null && St.wanted == 0,
                    run = () => { StartJob(d); return true; },
                });
            }
        }

        VehicleController StolenCarNear(float radius)
        {
            var pos = _s.Player.Position;
            foreach (var v in _s.Vehicles)
                if (v != null && v.Stolen && Vector3.Distance(v.transform.position, pos) < radius) return v;
            return null;
        }

        // ------------------------------------------------------------------ gang jobs

        PoiSpec RandomPoi(params PoiType[] types)
        {
            var list = new List<PoiSpec>();
            var p = _s.Player.MapPos;
            foreach (var poi in _s.City.pois)
                if (System.Array.IndexOf(types, poi.type) >= 0 && V2.Distance(poi.pos, p) > 300f && V2.Distance(poi.pos, p) < 4000f) list.Add(poi);
            return list.Count > 0 ? list[_rng.Range(0, list.Count)] : null;
        }

        void StartJob(CrimeDef def)
        {
            CancelJob();
            PoiSpec target = null;
            _jobPicked = true;
            switch (def.type)
            {
                case CrimeType.KioskRobbery: target = RandomPoi(PoiType.NonStop, PoiType.Shop); break;
                case CrimeType.Dealing: target = RandomPoi(PoiType.Club, PoiType.Bar); break;
                case CrimeType.Racket: target = RandomPoi(PoiType.Restaurant, PoiType.Shop, PoiType.Bar); break;
                case CrimeType.Burglary: target = RandomPoi(PoiType.Home, PoiType.Office); break;
                case CrimeType.Vandalism: target = RandomPoi(PoiType.BusStop, PoiType.ConstructionSite); break;
                case CrimeType.Contraband:
                    target = RandomPoi(PoiType.Warehouse, PoiType.Factory);
                    _jobPicked = false;
                    _jobPickup = BrasovMap.Landmark("gang_garages")?.position ?? _s.Player.MapPos;
                    break;
                case CrimeType.StreetRace: StartRace(def); return;
            }
            if (target == null) { _s.Toast(new LocText("Nothing to do right now.", "Nimic de făcut acum.")); return; }
            _job = def;
            _jobTarget = target.pos;
            _jobStarted = Time.time;
            _jobMarker = _s.Markers.Add(_jobPicked ? _jobTarget : _jobPickup, MarkerKind.Danger, _jobPicked ? def.name : new LocText("Pick up the goods", "Ia marfa"), Ui.Bad, 6f, true, true, this, 60);
            _s.Toast(def.description, Ui.Accent);
        }

        void StartRace(CrimeDef def)
        {
            if (!_s.Player.InVehicle) { _s.Toast(new LocText("You need a car for a race.", "Ai nevoie de o mașină pentru cursă."), Ui.Bad); return; }
            var graph = GameRoot.I.CarGraph;
            var from = _s.Player.MapPos;
            var dest = from + new V2(_rng.Range(-1f, 1f), _rng.Range(-1f, 1f)).Normalized * 2200f;
            var route = new List<V2>();
            graph.Route(from, dest, route);
            if (route.Count < 10) { _s.Toast(new LocText("No good road for a race here.", "Nu e un drum bun de cursă aici.")); return; }
            _raceRoute = new List<V2>();
            float acc = 0f;
            for (int i = 1; i < route.Count; i++)
            {
                acc += V2.Distance(route[i - 1], route[i]);
                if (acc > 250f || i == route.Count - 1) { _raceRoute.Add(route[i]); acc = 0f; }
            }
            _job = def;
            _raceCheckpoint = 0;
            _jobStarted = Time.time;
            _jobMarker = _s.Markers.Add(_raceRoute[0], MarkerKind.Danger, new LocText("Checkpoint", "Punct de control"), Ui.Bad, 14f, true, true, this, 60);
            _s.Toast(new LocText($"Race! {_raceRoute.Count} checkpoints. Go!", $"Cursă! {_raceRoute.Count} puncte de control. Start!"), Ui.Accent);
        }

        void CancelJob()
        {
            _s.Markers.RemoveOwner(this);
            _jobMarker = null;
            _job = null;
            _raceRoute = null;
        }

        void TickJob()
        {
            if (_job == null) return;
            var p = _s.Player.MapPos;
            if (_raceRoute != null)
            {
                if (V2.Distance(p, _raceRoute[_raceCheckpoint]) < 16f)
                {
                    GameRoot.I.Audio.Success();
                    _raceCheckpoint++;
                    _s.Markers.RemoveOwner(this);
                    if (_raceCheckpoint >= _raceRoute.Count)
                    {
                        float seconds = Time.time - _jobStarted;
                        float par = _raceRoute.Count * 250f / 22f;
                        var def = _job;
                        CancelJob();
                        Commit(def, Mathf.Clamp01(par / seconds));
                        return;
                    }
                    _jobMarker = _s.Markers.Add(_raceRoute[_raceCheckpoint], MarkerKind.Danger, new LocText("Checkpoint", "Punct de control"), Ui.Bad, 14f, true, true, this, 60);
                }
                return;
            }
            if (!_jobPicked)
            {
                if (V2.Distance(p, _jobPickup) < 12f)
                {
                    _jobPicked = true;
                    _s.Items.Add("tigari_contrabanda", 10);
                    _s.Markers.RemoveOwner(this);
                    _jobMarker = _s.Markers.Add(_jobTarget, MarkerKind.Danger, new LocText("Deliver the goods", "Livrează marfa"), Ui.Bad, 8f, true, true, this, 60);
                }
                return;
            }
            if (V2.Distance(p, _jobTarget) > 10f || _s.Player.InVehicle && _job.type != CrimeType.Contraband) return;
            var d = _job;
            CancelJob();
            if (d.type == CrimeType.Contraband) _s.Items.Remove("tigari_contrabanda", 10);
            if (d.minigame == Minigame.None) { Commit(d, 0.6f); return; }
            GameRoot.I.Ui.Push(new MinigameScreen(_s, d.minigame, null, 2, score => Commit(d, score)));
        }

        // ------------------------------------------------------------------ police

        public void Tick(float dt, float minutes)
        {
            bool policeOn = _s.Mode != GameMode.Sandbox || _s.Save.sandbox.police;
            if (!policeOn || !_s.Dark) { St.wanted = 0; }
            // The 18+ content was switched off in Settings mid-game: drop the gang job too.
            if (!_s.Dark && _job != null) CancelJob();
            _seenTimer -= dt;
            if (_seenTimer <= 0f)
            {
                _seenTimer = 0.4f;
                _seen = PoliceSeesPlayer();
            }
            St.Tick(dt, minutes, _seen);
            TickJob();

            if (St.wanted > 0)
            {
                _spawnTimer -= dt;
                int want = Mathf.Min(1 + St.wanted, 4);
                if (_spawnTimer <= 0f && _police.Count < want)
                {
                    _spawnTimer = 6f;
                    SpawnPolice();
                }
            }
            else
            {
                // Units drive away and disappear once the player is no longer wanted.
                for (int i = _police.Count - 1; i >= 0; i--)
                {
                    var p = _police[i];
                    if (p == null) { _police.RemoveAt(i); continue; }
                    p.SirenOn = false;
                    p.SetInputs(0f, 1f, 0f, false);
                    if (Vector3.Distance(p.transform.position, _s.Player.Position) > 90f || !_seen) { Object.Destroy(p.gameObject); _police.RemoveAt(i); }
                }
                _arrestTimer = 0f;
                return;
            }

            // Arrest: police car stopped next to a player who isn't getting away.
            bool close = false;
            foreach (var p in _police)
                if (p != null && Vector3.Distance(p.transform.position, _s.Player.Position) < 9f) close = true;
            bool slow = !_s.Player.InVehicle || _s.Player.Vehicle.SpeedKmh < 6f;
            _arrestTimer = close && slow ? _arrestTimer + dt : Mathf.Max(0f, _arrestTimer - dt);
            if (_arrestTimer > 2.2f)
            {
                _arrestTimer = 0f;
                Stopped();
            }
        }

        bool PoliceSeesPlayer()
        {
            var eye = _s.Player.Position + Vector3.up * 1.2f;
            foreach (var p in _police)
            {
                if (p == null) continue;
                var from = p.transform.position + Vector3.up * 1.3f;
                if (Vector3.Distance(from, eye) > 75f) continue;
                if (!Physics.Linecast(from, eye, Layers.CameraBlockers & ~(1 << Layers.Vehicle), QueryTriggerInteraction.Ignore)) return true;
            }
            return false;
        }

        void SpawnPolice()
        {
            var graph = GameRoot.I.CarGraph;
            var nodes = new List<int>();
            graph.NodesWithin(_s.Player.MapPos, 220f, nodes);
            for (int attempt = 0; attempt < 8 && nodes.Count > 0; attempt++)
            {
                int n = nodes[_rng.Range(0, nodes.Count)];
                float d = V2.Distance(graph.pos[n], _s.Player.MapPos);
                if (d < 110f) continue;
                var pos = _s.World.Snap(graph.pos[n], 0.4f);
                var dir = _s.Player.Position - pos;
                dir.y = 0f;
                var v = VehicleController.Create(VehicleCatalog.Get("police"), Color.white, pos, Quaternion.LookRotation(dir), _s.ActorRoot);
                v.SirenOn = true;
                v.LightsOn = true;
                _police.Add(v);
                return;
            }
        }

        public void FixedTick(float dt)
        {
            var target = _s.Player.Position;
            foreach (var p in _police)
            {
                if (p == null || St.wanted <= 0) continue;
                var tr = p.transform;
                var to = target - tr.position;
                to.y = 0f;
                float dist = to.magnitude;
                var local = tr.InverseTransformDirection(to.normalized);
                float angle = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
                float steer = Mathf.Clamp(angle / 35f, -1f, 1f);
                float speed = p.SpeedKmh;
                float wanted = dist > 40f ? 110f : dist > 15f ? 50f : 15f;
                bool behind = Mathf.Abs(angle) > 110f && dist < 25f;
                float throttle = speed < wanted ? 1f : 0f;
                float brake = speed > wanted + 10f ? 0.6f : 0f;
                if (behind) { throttle = 0f; brake = 1f; steer = -steer; }
                if (dist < 7f) { throttle = 0f; brake = 1f; }
                p.SetInputs(throttle, brake, steer, false);
            }
        }

        /// <summary>The police caught up: a chance to talk your way out (bribe) or be arrested.</summary>
        void Stopped()
        {
            if (_s.InputLocked || GameRoot.I.Ui.Contains<DialogueScreen>()) return;
            var b = new DialogueBuilder("police_stop");
            b.Line("officer", "Police! Hands where I can see them. Papers, please.", "Poliția! Mâinile la vedere. Actele, vă rog.");
            b.Opt("(Offer 200 lei) Maybe we can sort this out here…", "(Oferă 200 de lei) Poate rezolvăm aici…", null, "crime:bribe:200");
            b.Opt("(Offer 1000 lei) For your trouble, officer…", "(Oferă 1000 de lei) Pentru deranj, domnule agent…", null, "crime:bribe:1000");
            b.Opt("(Give up) All right, all right.", "(Te predai) Bine, bine.", null, "crime:arrest");
            _s.StartDialogue(b.Build(), null, null);
        }

        public bool HandleAction(string action)
        {
            if (!action.StartsWith("crime:")) return false;
            var parts = action.Split(':');
            if (parts.Length >= 3 && parts[1] == "bribe" && long.TryParse(parts[2], out long amount))
            {
                if (_s.Money < amount) { _s.Toast(new LocText("You don't even have that much.", "Nici nu ai atâția bani."), Ui.Bad); Arrest(); return true; }
                bool ok = St.TryBribe(amount, _rng, out var reply);
                _s.Toast(reply, ok ? Ui.Accent : Ui.Bad);
                if (ok)
                {
                    _s.Spend(amount, new LocText("\"Fine\"", "\"Amendă\""), MoneyCategory.Crime, false);
                    St.wanted = 0;
                    _arrestTimer = -6f;
                }
                else Arrest();
                return true;
            }
            if (parts.Length >= 2 && parts[1] == "arrest") { Arrest(); return true; }
            return false;
        }

        public void Surrender()
        {
            St.wanted = Mathf.Max(1, St.wanted - 1);
            Arrest();
        }

        void Arrest()
        {
            if (_s.Player.InVehicle) _s.Player.ExitVehicle(true);
            if (_s.Player.Vehicle == null)
            {
                // Stolen cars go back to their owners.
                for (int i = _s.Vehicles.Count - 1; i >= 0; i--)
                {
                    var v = _s.Vehicles[i];
                    if (v != null && v.Stolen && v.Driver == null) { _s.Vehicles.RemoveAt(i); Object.Destroy(v.gameObject); }
                }
            }
            var r = _s.ArrestPlayer();
            CancelJob();
            foreach (var p in _police) if (p != null) Object.Destroy(p.gameObject);
            _police.Clear();
            var hq = BrasovMap.Landmark("police_hq");
            if (hq != null) _s.Teleport(hq.position + new V2(6f, 0f), 0f);
            GameRoot.I.Ui.Push(new MessageScreen(new LocText("Arrested", "Arestat(ă)"), LocText.Concat(r.message,
                new LocText($"\n\nFine: {r.fine} lei · {r.jailHours} hours in custody.", $"\n\nAmendă: {r.fine} lei · {r.jailHours} ore în arest."))));
            _s.AddPlayerNews(PlayerEventKind.Arrested, new LocText("a resident of Brașov", "un locuitor al Brașovului"));
        }
    }
}
