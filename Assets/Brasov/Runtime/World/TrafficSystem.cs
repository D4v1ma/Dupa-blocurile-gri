using System.Collections.Generic;
using Brasov.Gfx;
using Brasov.World;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>
    /// Cars and buses driving on the right along the street graph around the player. Traffic cars are kinematic
    /// (cheap, smooth); they follow the car ahead, slow for bends, stop at red lights and for the player, and
    /// buses stop at the RATBV stops they pass. A car hit hard becomes a normal physics object.
    /// </summary>
    public sealed class TrafficSystem
    {
        sealed class Car
        {
            public VehicleController v;
            public int from, to;
            public float t, segLength, speed, cruise;
            public V2 a, b;
            public float stopTimer, blockedTimer, honkTimer;
            public bool bus;
            public int lastStop = -1;
        }

        readonly GameSession _s;
        readonly RoadGraph _graph;
        readonly List<Car> _cars = new List<Car>();
        readonly Dictionary<string, Stack<VehicleController>> _pool = new Dictionary<string, Stack<VehicleController>>();
        readonly List<int> _candidates = new List<int>();
        readonly int[] _lightAt;
        readonly int[] _stopAt;
        readonly Rng _rng;
        readonly System.Random _paintRng = new System.Random(77);
        float _spawnTimer, _density = 1f;
        int _maxCars = 26;

        const float SpawnMin = 140f, SpawnMax = 380f, Despawn = 470f;

        public int Count => _cars.Count;

        public TrafficSystem(GameSession s)
        {
            _s = s;
            _graph = GameRoot.I.CarGraph;
            _rng = new Rng(s.Save != null ? s.Save.seed * 31 + 7 : 7);
            // Traffic lights and bus stops near graph nodes.
            _lightAt = new int[_graph.Count];
            _stopAt = new int[_graph.Count];
            for (int i = 0; i < _graph.Count; i++) { _lightAt[i] = -1; _stopAt[i] = -1; }
            var lights = s.City.trafficLightJunctions;
            var tmp = new List<int>();
            for (int j = 0; j < lights.Count; j++)
            {
                _graph.NodesWithin(lights[j], 16f, tmp);
                foreach (int n in tmp) _lightAt[n] = j;
            }
            var stops = BrasovMap.BusStops;
            for (int j = 0; j < stops.Count; j++)
            {
                _graph.NodesWithin(stops[j].position, 14f, tmp);
                foreach (int n in tmp) _stopAt[n] = j;
            }
        }

        public void ApplySettings(GameSettings s)
        {
            float sandbox = _s.Mode == Brasov.Sim.GameMode.Sandbox ? _s.Save.sandbox.traffic : 1f;
            _density = Mathf.Clamp(s.detail * sandbox, 0f, 2f);
        }

        /// <summary>How busy the streets are at this hour (rush hours, quiet nights).</summary>
        float TimeFactor()
        {
            float h = _s.Time.Hour;
            float f;
            if (h < 5f) f = 0.25f;
            else if (h < 7f) f = 0.5f + (h - 5f) * 0.25f;
            else if (h < 9f) f = 1.2f;
            else if (h < 16f) f = 0.9f;
            else if (h < 19f) f = 1.25f;
            else if (h < 22f) f = 0.7f;
            else f = 0.4f;
            if (_s.Time.IsWeekend) f *= 0.8f;
            if (_s.Weather.snow > 0.5f) f *= 0.7f;
            return f;
        }

        // ------------------------------------------------------------------ public

        public IEnumerable<VehicleController> Cars { get { foreach (var c in _cars) yield return c.v; } }

        public VehicleController Nearest(Vector3 p, float radius)
        {
            VehicleController best = null;
            float bd = radius;
            foreach (var c in _cars)
            {
                float d = Vector3.Distance(c.v.transform.position, p) - c.v.Width * 0.5f;
                if (d < bd) { bd = d; best = c.v; }
            }
            return best;
        }

        /// <summary>The player (or police) takes a traffic car: it leaves traffic control.</summary>
        public void Release(VehicleController v)
        {
            for (int i = 0; i < _cars.Count; i++)
                if (_cars[i].v == v)
                {
                    _cars.RemoveAt(i);
                    v.Traffic = false;
                    v.SetKinematic(false);
                    return;
                }
        }

        /// <summary>A traffic car was hit hard: it becomes a physics object and is left on the street.</summary>
        public void OnTrafficCarHit(VehicleController v)
        {
            Release(v);
            v.Abandoned = true;
            v.HornOn = false;
            if (!_s.Vehicles.Contains(v)) _s.Vehicles.Add(v);
        }

        public void Clear()
        {
            foreach (var c in _cars) if (c.v != null) Object.Destroy(c.v.gameObject);
            _cars.Clear();
            foreach (var st in _pool.Values) while (st.Count > 0) { var v = st.Pop(); if (v != null) Object.Destroy(v.gameObject); }
            _pool.Clear();
        }

        // ------------------------------------------------------------------ update

        public void Tick(float dt)
        {
            _spawnTimer -= dt;
            if (_spawnTimer <= 0f)
            {
                _spawnTimer = 0.4f;
                Despawning();
                int want = Mathf.RoundToInt(_maxCars * _density * TimeFactor());
                if (_cars.Count < want) TrySpawn();
            }
            var night = _s.World.Atmosphere != null ? _s.World.Atmosphere.Night : 0f;
            foreach (var c in _cars) c.v.LightsOn = night > 0.45f || _s.Weather.fog > 0.5f;
        }

        void Despawning()
        {
            var p = _s.Player.Position;
            var cam = GameRoot.I.Rig.Cam;
            for (int i = _cars.Count - 1; i >= 0; i--)
            {
                var c = _cars[i];
                if (c.v == null) { _cars.RemoveAt(i); continue; }
                float d = Vector3.Distance(c.v.transform.position, p);
                if (d > Despawn || (d > 220f && !Visible(cam, c.v.transform.position)))
                {
                    _cars.RemoveAt(i);
                    ReturnToPool(c.v);
                }
            }
        }

        static bool Visible(Camera cam, Vector3 p)
        {
            var vp = cam.WorldToViewportPoint(p);
            return vp.z > 0f && vp.x > -0.2f && vp.x < 1.2f && vp.y > -0.2f && vp.y < 1.2f;
        }

        void TrySpawn()
        {
            var p = _s.Player.MapPos;
            _graph.NodesWithin(p, SpawnMax, _candidates);
            if (_candidates.Count == 0) return;
            var cam = GameRoot.I.Rig.Cam;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                int n = _candidates[_rng.Range(0, _candidates.Count)];
                var np = _graph.pos[n];
                float d = V2.Distance(np, p);
                if (d < SpawnMin) continue;
                var world = new Vector3(np.x, _s.World.GroundHeight(np.x, np.y), np.y);
                if (d < 260f && Visible(cam, world)) continue;
                int next = _graph.Next(n, -1, _rng);
                if (next < 0) continue;
                var road = _graph.RoadOf(n);
                if (!road.AllowsCars) continue;
                // Keep a gap to other cars.
                bool free = true;
                foreach (var other in _cars)
                    if ((other.v.transform.position - world).sqrMagnitude < 18f * 18f) { free = false; break; }
                if (!free) continue;

                bool bus = _stopAt[n] >= 0 && _rng.Chance(0.35f) && (road.cls == RoadClass.Boulevard || road.cls == RoadClass.Street);
                var model = bus ? VehicleCatalog.Get("bus") : PickModel();
                var paint = model.paint ?? VehicleCatalog.RandomPaint(_paintRng);
                var v = FromPool(model, paint);
                var car = new Car { v = v, from = n, to = next, bus = bus };
                car.cruise = CruiseSpeed(road) * _rng.Range(0.85f, 1.1f) * (bus ? 0.8f : 1f);
                car.speed = car.cruise * 0.6f;
                SetSegment(car);
                var pos = Position(car, out var rot);
                v.Place(pos, rot);
                _cars.Add(car);
                return;
            }
        }

        VehicleModel PickModel()
        {
            float r = _rng.Value;
            if (r < 0.04f) return VehicleCatalog.Get("taxi");
            if (r < 0.07f) return VehicleCatalog.Get("courier_van");
            if (r < 0.09f) return VehicleCatalog.Get("truck");
            if (r < 0.1f && _s.Time.Hour > 5f && _s.Time.Hour < 10f) return VehicleCatalog.Get("garbage");
            if (r < 0.12f) return VehicleCatalog.Get("furgon");
            if (r < 0.15f) return VehicleCatalog.Get("rabla");
            return VehicleCatalog.ForBody((VehicleBody)_rng.Range(0, VehicleMesher.BodyCount));
        }

        static float CruiseSpeed(RoadPath r)
        {
            switch (r.cls)
            {
                case RoadClass.Highway: return 80f / 3.6f;
                case RoadClass.Boulevard: return 50f / 3.6f;
                case RoadClass.Street: return 40f / 3.6f;
                case RoadClass.OldTownStreet: return 22f / 3.6f;
                case RoadClass.Alley: return 18f / 3.6f;
                case RoadClass.MountainRoad: return 38f / 3.6f;
                default: return 30f / 3.6f;
            }
        }

        VehicleController FromPool(VehicleModel model, Color paint)
        {
            VehicleController v = null;
            if (_pool.TryGetValue(model.id, out var st))
                while (st.Count > 0 && v == null) v = st.Pop();
            // Pooled cars keep their old paint: the pool is varied enough.
            if (v != null) v.gameObject.SetActive(true);
            else v = VehicleController.Create(model, paint, Vector3.zero, Quaternion.identity, _s.ActorRoot);
            v.Traffic = true;
            v.Abandoned = false;
            v.Repair();
            v.Driver = null;
            v.Body.isKinematic = true;
            return v;
        }

        void ReturnToPool(VehicleController v)
        {
            if (v == null) return;
            v.HornOn = false;
            v.SirenOn = false;
            v.gameObject.SetActive(false);
            if (!_pool.TryGetValue(v.Model.id, out var st)) _pool[v.Model.id] = st = new Stack<VehicleController>();
            if (st.Count < 4) st.Push(v);
            else Object.Destroy(v.gameObject);
        }

        void SetSegment(Car c)
        {
            var dir = (_graph.pos[c.to] - _graph.pos[c.from]).Normalized;
            if (dir.SqrLength < 1e-4f) dir = new V2(0, 1);
            c.a = _graph.LanePoint(c.from, dir);
            c.b = _graph.LanePoint(c.to, dir);
            c.segLength = Mathf.Max(0.5f, V2.Distance(c.a, c.b));
            c.t = 0f;
        }

        Vector3 Position(Car c, out Quaternion rot)
        {
            var p = V2.Lerp(c.a, c.b, c.t);
            var dir = (c.b - c.a).Normalized;
            float half = c.v.Length * 0.4f;
            var front = p + dir * half;
            var back = p - dir * half;
            float hf = _s.World.GroundHeight(front.x, front.y);
            float hb = _s.World.GroundHeight(back.x, back.y);
            float y = (hf + hb) * 0.5f + 0.06f;
            var fwd = new Vector3(dir.x, (hf - hb) / Mathf.Max(0.1f, half * 2f), dir.y);
            rot = Quaternion.LookRotation(fwd.sqrMagnitude > 1e-4f ? fwd : Vector3.forward);
            return new Vector3(p.x, y, p.y);
        }

        public void FixedTick(float dt)
        {
            if (dt <= 0f) return;
            var player = _s.Player;
            var playerPos = player.Position;

            foreach (var c in _cars)
            {
                if (c.v == null) continue;
                var pos = c.v.transform.position;
                var fwd = c.v.transform.forward;
                float target = c.cruise;

                // Bends: slow down for the angle to the next segment.
                int peek = _graph.Degree(c.to) == 2 ? (_graph.Neighbour(c.to, 0) == c.from ? _graph.Neighbour(c.to, 1) : _graph.Neighbour(c.to, 0)) : -1;
                if (peek >= 0)
                {
                    var d0 = (_graph.pos[c.to] - _graph.pos[c.from]).Normalized;
                    var d1 = (_graph.pos[peek] - _graph.pos[c.to]).Normalized;
                    float bend = 1f - Mathf.Clamp01(V2.Dot(d0, d1));
                    target = Mathf.Min(target, Mathf.Lerp(c.cruise, 4f, bend * 2.2f));
                }
                else if (_graph.Degree(c.to) > 2) target = Mathf.Min(target, 7f); // junction

                // Red light ahead (two phases: east-west and north-south, 28 s each, 3 s all red).
                int light = _lightAt[c.to];
                if (light >= 0 && _lightAt[c.from] != light)
                {
                    var d = (_graph.pos[c.to] - _graph.pos[c.from]).Normalized;
                    int group = Mathf.Abs(d.x) > Mathf.Abs(d.y) ? 0 : 1;
                    float cycle = Mathf.Repeat(Time.time + light * 7.3f, 62f);
                    int green = cycle < 28f ? 0 : cycle < 31f ? -1 : cycle < 59f ? 1 : -1;
                    if (green != group)
                    {
                        float remain = (1f - c.t) * c.segLength;
                        target = Mathf.Min(target, Mathf.Max(0f, (remain - 2f) * 0.9f));
                    }
                }

                // Bus stops.
                int stop = _stopAt[c.to];
                if (c.bus && stop >= 0 && stop != c.lastStop)
                {
                    float remain = (1f - c.t) * c.segLength;
                    target = Mathf.Min(target, Mathf.Max(0f, remain * 0.8f));
                    if (remain < 1.5f && c.speed < 0.5f)
                    {
                        c.lastStop = stop;
                        c.stopTimer = 8f;
                    }
                }
                if (c.stopTimer > 0f) { c.stopTimer -= dt; target = 0f; }

                // Car following and the player.
                float gap = 30f;
                foreach (var o in _cars)
                {
                    if (o == c || o.v == null) continue;
                    var to = o.v.transform.position - pos;
                    float ahead = Vector3.Dot(to, fwd);
                    if (ahead <= 0f || ahead > 30f) continue;
                    float side = Mathf.Abs(Vector3.Dot(to, c.v.transform.right));
                    if (side > 2.4f) continue;
                    float g = ahead - (c.v.Length + o.v.Length) * 0.5f;
                    if (g < gap) gap = g;
                }
                {
                    var to = playerPos - pos;
                    float ahead = Vector3.Dot(to, fwd);
                    float side = Mathf.Abs(Vector3.Dot(to, c.v.transform.right));
                    float half = player.InVehicle ? player.Vehicle.Length * 0.5f : 0.5f;
                    if (ahead > 0f && ahead < 30f && side < (player.InVehicle ? 2.4f : 1.8f))
                    {
                        float g = ahead - c.v.Length * 0.5f - half;
                        if (g < gap) gap = g;
                        if (g < 6f) c.blockedTimer += dt; else c.blockedTimer = 0f;
                    }
                    else c.blockedTimer = 0f;
                }
                if (gap < 30f) target = Mathf.Min(target, Mathf.Max(0f, (gap - 3f) * 0.75f));

                // Honk at someone blocking the road for a while.
                c.honkTimer -= dt;
                c.v.HornOn = c.blockedTimer > 4f && c.honkTimer > -0.6f && c.honkTimer < 0f;
                if (c.honkTimer < -0.6f) c.honkTimer = c.blockedTimer > 4f ? 3f : 0f;

                float accel = target > c.speed ? 2.0f : 6.5f;
                c.speed = Mathf.MoveTowards(c.speed, target, accel * dt);
                c.v.SetInputs(target > c.speed + 0.1f ? 0.6f : 0f, target < c.speed - 0.3f ? 1f : 0f, 0f, false);

                c.t += c.speed * dt / c.segLength;
                int guard = 0;
                while (c.t >= 1f && guard++ < 4)
                {
                    float over = (c.t - 1f) * c.segLength;
                    int next = _graph.Next(c.to, c.from, _rng);
                    if (next < 0) next = c.from; // dead end: U-turn
                    c.from = c.to;
                    c.to = next;
                    SetSegment(c);
                    c.t = over / c.segLength;
                }
                var p = Position(c, out var rot);
                c.v.MoveKinematic(p, rot, dt);
            }
        }
    }
}
