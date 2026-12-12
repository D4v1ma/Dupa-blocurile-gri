using System.Collections.Generic;
using Brasov.Content;
using Brasov.Sim;
using Brasov.World;
using UnityEngine;

namespace Brasov.Game
{
    /// <summary>
    /// People walking on the sidewalks near the player: more in the old town and at rush hour, fewer at night
    /// and in the rain. They step aside for the player, jump away from cars, can be talked to and run when
    /// something bad happens (dark content).
    /// </summary>
    public sealed class PedestrianSystem
    {
        public sealed class Ped
        {
            public GameObject go;
            public CharacterPuppet puppet;
            public Appearance look;
            public int from, to;
            public bool rightSide;
            public float t, segLength, speed, baseSpeed, wait, flee, knocked, groundY, groundTimer, talkCooldown;
            public V2 a, b;
            public int seed;
            public bool phone;
            public Vector3 Position => go.transform.position;
        }

        readonly GameSession _s;
        readonly RoadGraph _graph;
        readonly List<Ped> _peds = new List<Ped>();
        readonly Stack<Ped> _pool = new Stack<Ped>();
        readonly List<int> _candidates = new List<int>();
        readonly Rng _rng;
        float _spawnTimer, _density = 1f;
        const int MaxPeds = 34;
        const float SpawnMin = 45f, SpawnMax = 150f, Despawn = 190f;

        public int Count => _peds.Count;
        public IReadOnlyList<Ped> All => _peds;

        public PedestrianSystem(GameSession s)
        {
            _s = s;
            _graph = GameRoot.I.WalkGraph;
            _rng = new Rng(s.Save != null ? s.Save.seed * 17 + 3 : 3);
        }

        public void ApplySettings(GameSettings s)
        {
            float sandbox = _s.Mode == GameMode.Sandbox ? _s.Save.sandbox.pedestrians : 1f;
            _density = Mathf.Clamp(s.detail * sandbox, 0f, 2f);
        }

        float Activity()
        {
            float h = _s.Time.Hour;
            float f = h < 5f ? 0.12f : h < 7f ? 0.35f : h < 9f ? 0.9f : h < 12f ? 0.8f : h < 19f ? 1f : h < 22f ? 0.65f : 0.25f;
            if (_s.Weather.rain > 0.3f) f *= 0.55f;
            if (_s.Weather.temperature < -8f) f *= 0.7f;
            var d = BrasovMap.DistrictAt(_s.Player.MapPos);
            if (d == null) f *= 0.2f;
            else f *= Mathf.Lerp(0.5f, 1.3f, d.density);
            return f;
        }

        // ------------------------------------------------------------------ queries

        /// <summary>The closest pedestrian within a radius (for talking or pickpocketing).</summary>
        public Ped Nearest(Vector3 p, float radius)
        {
            Ped best = null;
            float bd = radius * radius;
            foreach (var ped in _peds)
            {
                if (ped.knocked > 0f) continue;
                float d = (ped.Position - p).sqrMagnitude;
                if (d < bd) { bd = d; best = ped; }
            }
            return best;
        }

        /// <summary>Possible witnesses.</summary>
        public int CountNear(Vector3 p, float radius)
        {
            int n = 0;
            float r2 = radius * radius;
            foreach (var ped in _peds) if ((ped.Position - p).sqrMagnitude < r2 && ped.knocked <= 0f) n++;
            return n;
        }

        /// <summary>Everybody nearby runs away from a point.</summary>
        public void Panic(Vector3 p, float radius, float seconds = 8f)
        {
            float r2 = radius * radius;
            foreach (var ped in _peds) if ((ped.Position - p).sqrMagnitude < r2) { ped.flee = seconds; ped.wait = 0f; }
        }

        public void Clear()
        {
            foreach (var p in _peds) if (p.go != null) Object.Destroy(p.go);
            foreach (var p in _pool) if (p.go != null) Object.Destroy(p.go);
            _peds.Clear();
            _pool.Clear();
        }

        /// <summary>Small talk with a random passer-by: weather, prices, traffic, the news.</summary>
        public DialogueTree SmallTalk(Ped ped)
        {
            var r = new Rng(ped.seed + _s.Time.day);
            var b = new DialogueBuilder("smalltalk_" + ped.seed);
            string sp = "passerby";
            b.Line("player", "Good day!", "Bună ziua!");
            int topic = r.Range(0, 7);
            var w = _s.Weather;
            switch (topic)
            {
                case 0:
                    if (w.snowCover > 0.3f) b.Line(sp, "Good day. Mind the ice on the sidewalk, the cleaners haven't been through yet.", "Bună ziua. Atenție la gheață pe trotuar, n-au trecut încă cei de la salubrizare.");
                    else if (w.rain > 0.2f) b.Line(sp, "Not much good about it, with this rain. I forgot my umbrella again.", "Nu prea e bună, cu ploaia asta. Iar mi-am uitat umbrela.");
                    else b.Line(sp, "Good day! Lovely weather, you can see all the way to Postăvarul.", "Bună ziua! Ce vreme frumoasă, se vede până pe Postăvarul.");
                    break;
                case 1: b.Line(sp, "Have you seen the prices at the market? Burduf cheese went up again.", "Ați văzut prețurile la piață? S-a scumpit iar brânza de burduf."); break;
                case 2: b.Line(sp, "They're building again behind the blocks. Where are we supposed to park now?", "Iar se construiește în spatele blocurilor. Unde să mai parcăm acum?"); break;
                case 3: b.Line(sp, "The 4 bus was late again. Twenty minutes in the cold!", "Autobuzul 4 iar a întârziat. Douăzeci de minute în frig!"); break;
                case 4: b.Line(sp, "Have you been up on Tâmpa lately? The view from the cable car is worth every leu.", "Ați urcat pe Tâmpa în ultima vreme? Priveliștea de la telecabină merită fiecare leu."); break;
                case 5: b.Line(sp, "My grandson works in IT now. Ten hours a day at the screen, poor boy.", "Nepotul meu lucrează acum în IT. Zece ore pe zi în fața ecranului, săracul."); break;
                default: b.Line(sp, "Sorry, I'm in a hurry, I'll miss my bus.", "Scuzați, mă grăbesc, pierd autobuzul."); break;
            }
            b.Opt("Have a nice day!", "O zi bună!", null);
            b.Opt("Where is the nearest shop?", "Unde e cel mai apropiat magazin?", "dir");
            b.Node("dir", sp, "Just down the street, you can't miss it. I'll show you on the map.", "Imediat pe stradă, nu aveți cum să-l ratați. Vă arăt pe hartă.").Do("mark:shop").End();
            return b.Build();
        }

        // ------------------------------------------------------------------ update

        public void Tick(float dt)
        {
            _spawnTimer -= dt;
            if (_spawnTimer <= 0f)
            {
                _spawnTimer = 0.35f;
                Despawning();
                int want = Mathf.RoundToInt(MaxPeds * _density * Activity());
                if (_peds.Count < want) TrySpawn();
            }
            var player = _s.Player;
            var playerPos = player.Position;
            var playerVel = player.InVehicle ? player.Vehicle.Velocity : Vector3.zero;
            foreach (var p in _peds) Move(p, dt, playerPos, playerVel, player.InVehicle);
        }

        void Despawning()
        {
            var pp = _s.Player.Position;
            for (int i = _peds.Count - 1; i >= 0; i--)
            {
                var p = _peds[i];
                if ((p.Position - pp).sqrMagnitude > Despawn * Despawn)
                {
                    _peds.RemoveAt(i);
                    p.go.SetActive(false);
                    if (_pool.Count < 16) _pool.Push(p); else Object.Destroy(p.go);
                }
            }
        }

        void TrySpawn()
        {
            var pp = _s.Player.MapPos;
            _graph.NodesWithin(pp, SpawnMax, _candidates);
            if (_candidates.Count == 0) return;
            for (int attempt = 0; attempt < 5; attempt++)
            {
                int n = _candidates[_rng.Range(0, _candidates.Count)];
                if (V2.Distance(_graph.pos[n], pp) < SpawnMin) continue;
                int next = _graph.Next(n, -1, _rng);
                if (next < 0) continue;
                var road = _graph.RoadOf(n);
                if (road.cls == RoadClass.MountainRoad && _rng.Chance(0.7f)) continue;
                var ped = _pool.Count > 0 ? _pool.Pop() : null;
                int seed = (int)_rng.NextUInt();
                if (ped == null)
                {
                    ped = new Ped();
                    var look = Appearance.Random(new Rng(seed));
                    ped.look = look;
                    ped.go = new GameObject("Pedestrian");
                    ped.go.layer = Layers.Npc;
                    ped.go.transform.SetParent(_s.ActorRoot, false);
                    var col = ped.go.AddComponent<CapsuleCollider>();
                    col.isTrigger = true;
                    col.height = 1.7f;
                    col.radius = 0.35f;
                    col.center = new Vector3(0f, 0.85f, 0f);
                    var rb = ped.go.AddComponent<Rigidbody>();
                    rb.isKinematic = true;
                    ped.go.AddComponent<PedTrigger>().Init(this, ped);
                    ped.puppet = CharacterPuppet.Create(look, ped.go.transform, Layers.Npc, 1);
                }
                ped.go.SetActive(true);
                ped.seed = seed;
                ped.from = n;
                ped.to = next;
                ped.rightSide = _rng.Chance(0.5f);
                ped.baseSpeed = _rng.Range(1.05f, 1.55f) * (ped.look.gender == 0 ? 1.03f : 0.98f);
                ped.speed = ped.baseSpeed;
                ped.wait = 0f;
                ped.flee = 0f;
                ped.knocked = 0f;
                ped.phone = _rng.Chance(0.12f);
                ped.puppet.OnPhone = ped.phone;
                ped.puppet.CurrentPose = CharacterPuppet.Pose.Stand;
                SetSegment(ped);
                ped.t = _rng.Value;
                var pos2 = V2.Lerp(ped.a, ped.b, ped.t);
                ped.groundY = _s.World.SurfaceHeight(pos2.x, pos2.y);
                ped.go.transform.position = new Vector3(pos2.x, ped.groundY, pos2.y);
                _peds.Add(ped);
                return;
            }
        }

        void SetSegment(Ped p)
        {
            var dir = (_graph.pos[p.to] - _graph.pos[p.from]).Normalized;
            if (dir.SqrLength < 1e-4f) dir = new V2(0, 1);
            p.a = _graph.SidewalkPoint(p.from, dir, p.rightSide);
            p.b = _graph.SidewalkPoint(p.to, dir, p.rightSide);
            p.segLength = Mathf.Max(0.3f, V2.Distance(p.a, p.b));
            p.t = 0f;
        }

        void Move(Ped p, float dt, Vector3 playerPos, Vector3 playerVel, bool playerDriving)
        {
            var tr = p.go.transform;
            var pos = tr.position;
            if (p.knocked > 0f)
            {
                p.knocked -= dt;
                p.puppet.CurrentPose = p.knocked > 1f ? CharacterPuppet.Pose.Lie : CharacterPuppet.Pose.Stand;
                p.puppet.Animate(0f, dt);
                return;
            }

            float target = p.baseSpeed;
            var toPlayer = playerPos - pos;
            toPlayer.y = 0f;
            float dPlayer = toPlayer.magnitude;

            // A car coming fast: jump out of the way.
            if (playerDriving && dPlayer < 9f && playerVel.magnitude > 4f && Vector3.Dot(playerVel, -toPlayer) > 0f)
            {
                var away = Vector3.Cross(Vector3.up, playerVel.normalized);
                if (Vector3.Dot(away, -toPlayer) < 0f) away = -away;
                pos += away * 5.5f * dt;
                p.puppet.Animate(5f, dt);
                tr.position = pos;
                return;
            }

            if (p.flee > 0f)
            {
                p.flee -= dt;
                target = 4.6f;
                p.puppet.OnPhone = false;
            }
            else if (p.wait > 0f)
            {
                p.wait -= dt;
                target = 0f;
            }
            else
            {
                if (!playerDriving && dPlayer < 1.3f) target = 0f; // let the player pass
                if (_rng.Chance(dt * 0.01f)) p.wait = _rng.Range(2f, 8f); // look at a shop window
            }

            p.speed = Mathf.MoveTowards(p.speed, target, dt * 3f);
            p.t += p.speed * dt / p.segLength;
            if (p.t >= 1f)
            {
                int next = _graph.Next(p.to, p.from, _rng);
                if (next < 0) next = p.from;
                p.from = p.to;
                p.to = next;
                SetSegment(p);
            }
            var q = V2.Lerp(p.a, p.b, p.t);
            p.groundTimer -= dt;
            if (p.groundTimer <= 0f)
            {
                bool near = dPlayer < 60f;
                p.groundTimer = near ? 0.15f : 0.8f;
                p.groundY = near ? _s.World.SurfaceHeight(q.x, q.y, pos.y + 2f) : _s.World.GroundHeight(q.x, q.y) + 0.15f;
            }
            var np = new Vector3(q.x, Mathf.Lerp(pos.y, p.groundY, dt * 10f), q.y);
            var move = np - pos;
            move.y = 0f;
            if (move.sqrMagnitude > 1e-6f) tr.rotation = Quaternion.RotateTowards(tr.rotation, Quaternion.LookRotation(move), 400f * dt);
            tr.position = np;
            // Far away people animate every other frame.
            if (dPlayer < 70f || (Time.frameCount & 1) == 0) p.puppet.Animate(p.speed, dPlayer < 70f ? dt : dt * 2f);
        }

        /// <summary>Hit by a vehicle.</summary>
        internal void OnHit(Ped p, VehicleController v)
        {
            if (p.knocked > 0f || v == null) return;
            float speed = v.Velocity.magnitude;
            if (speed < 3f) return;
            p.knocked = 6f;
            GameRoot.I.Audio.Impact(p.Position, Mathf.Clamp01(speed / 15f));
            Panic(p.Position, 25f);
            if (v.Driver != null && v.Driver.IsLocalPlayer) _s.OnPedestrianHit(p, speed);
        }
    }

    /// <summary>Forwards vehicle hits on a pedestrian's trigger to the system.</summary>
    sealed class PedTrigger : MonoBehaviour
    {
        PedestrianSystem _system;
        PedestrianSystem.Ped _ped;

        public void Init(PedestrianSystem system, PedestrianSystem.Ped ped)
        {
            _system = system;
            _ped = ped;
        }

        void OnTriggerEnter(Collider other)
        {
            var v = other.GetComponentInParent<VehicleController>();
            if (v != null) _system.OnHit(_ped, v);
        }
    }
}
