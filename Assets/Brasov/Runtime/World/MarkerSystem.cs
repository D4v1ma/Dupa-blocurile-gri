using System.Collections.Generic;
using System.Threading.Tasks;
using Brasov.World;
using UnityEngine;

namespace Brasov.Game
{
    public enum MarkerKind { Waypoint, Objective, Job, Story, Shop, Police, Player, Home, Info, Danger }

    /// <summary>A point of interest on the map, minimap and (optionally) as a light column in the world.</summary>
    public sealed class Marker
    {
        public string id;
        public V2 pos;
        public float radius = 6f;
        public Color color = Color.white;
        public LocText label;
        public MarkerKind kind;
        /// <summary>Show a light column in the world.</summary>
        public bool beacon = true;
        /// <summary>Candidate for the GPS route (the waypoint always wins).</summary>
        public bool route;
        public int priority;
        public object owner;
        internal GameObject beaconGo;
        internal float beaconY;
    }

    /// <summary>
    /// Markers, the player's waypoint and the GPS: routes along the street graph (car or foot), recomputed on a
    /// worker thread when the player strays, with the distance to the next turn for the HUD.
    /// </summary>
    public sealed class MarkerSystem
    {
        readonly GameSession _s;
        readonly List<Marker> _markers = new List<Marker>();
        Task<List<V2>> _routeTask;
        Marker _routeTarget;
        bool _routeCar;
        float _routeTimer;
        V2 _routeGoal;

        public IReadOnlyList<Marker> All => _markers;
        public Marker Waypoint { get; private set; }
        /// <summary>Current GPS route from near the player to the target (empty when none).</summary>
        public readonly List<V2> Route = new List<V2>();
        public Marker RouteTarget => _routeTarget;
        public float RouteDistance { get; private set; }
        public float NextTurnDistance { get; private set; }
        /// <summary>-1 left, 1 right, 0 straight on / arriving.</summary>
        public int NextTurn { get; private set; }

        public MarkerSystem(GameSession s) { _s = s; }

        public Marker Add(V2 pos, MarkerKind kind, LocText label, Color color, float radius = 6f, bool beacon = true, bool route = false, object owner = null, int priority = 0)
        {
            var m = new Marker { pos = pos, kind = kind, label = label, color = color, radius = radius, beacon = beacon, route = route, owner = owner, priority = priority };
            _markers.Add(m);
            return m;
        }

        public void Remove(Marker m)
        {
            if (m == null) return;
            if (m.beaconGo != null) Object.Destroy(m.beaconGo);
            _markers.Remove(m);
            if (m == Waypoint) Waypoint = null;
        }

        public void RemoveOwner(object owner)
        {
            for (int i = _markers.Count - 1; i >= 0; i--) if (_markers[i].owner == owner) Remove(_markers[i]);
        }

        public void SetWaypoint(V2 p)
        {
            if (Waypoint != null) Remove(Waypoint);
            Waypoint = Add(p, MarkerKind.Waypoint, new LocText("Waypoint", "Destinație"), new Color(0.75f, 0.45f, 1f), 12f, true, true, null, 100);
            _routeTimer = 0f;
        }

        public void ClearWaypoint()
        {
            if (Waypoint != null) Remove(Waypoint);
        }

        public void Clear()
        {
            foreach (var m in _markers) if (m.beaconGo != null) Object.Destroy(m.beaconGo);
            _markers.Clear();
            Waypoint = null;
            Route.Clear();
        }

        public bool Reached(Marker m) => m != null && V2.Distance(_s.Player.MapPos, m.pos) <= m.radius;

        // ------------------------------------------------------------------ update

        public void Tick(float dt)
        {
            if (Waypoint != null && Reached(Waypoint))
            {
                _s.Toast(new LocText("You have arrived.", "Ai ajuns la destinație."));
                Remove(Waypoint);
            }
            UpdateBeacons();
            UpdateRoute(dt);
        }

        void UpdateBeacons()
        {
            var player = _s.Player.Position;
            foreach (var m in _markers)
            {
                bool want = m.beacon && V2.Distance(m.pos, new V2(player.x, player.z)) < 900f;
                if (want && m.beaconGo == null)
                {
                    m.beaconY = _s.World.SurfaceHeight(m.pos.x, m.pos.y);
                    m.beaconGo = MakeBeacon(m);
                }
                if (m.beaconGo != null)
                {
                    if (m.beaconGo.activeSelf != want) m.beaconGo.SetActive(want);
                    m.beaconGo.transform.position = new Vector3(m.pos.x, m.beaconY, m.pos.y);
                }
            }
        }

        GameObject MakeBeacon(Marker m)
        {
            var mesh = BeaconMesh(m.color, Mathf.Clamp(m.radius * 0.5f, 1.2f, 6f), m.radius);
            var go = new GameObject("Beacon_" + m.kind);
            go.layer = Layers.IgnoreRaycast;
            go.transform.SetParent(_s.SessionRoot, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = _s.World.Materials.ParticleMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }

        /// <summary>A soft column of light plus a ring on the ground, coloured through vertex colours.</summary>
        static Mesh BeaconMesh(Color c, float columnRadius, float ringRadius)
        {
            const int seg = 20;
            const float height = 70f;
            var v = new List<Vector3>();
            var col = new List<Color>();
            var uv = new List<Vector2>();
            var tris = new List<int>();
            var top = new Color(c.r, c.g, c.b, 0f);
            var bottom = new Color(c.r, c.g, c.b, 0.42f);
            for (int i = 0; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                v.Add(d * columnRadius); col.Add(bottom); uv.Add(new Vector2(i / (float)seg, 0f));
                v.Add(d * columnRadius * 0.6f + Vector3.up * height); col.Add(top); uv.Add(new Vector2(i / (float)seg, 1f));
            }
            for (int i = 0; i < seg; i++)
            {
                int a = i * 2;
                tris.AddRange(new[] { a, a + 1, a + 2, a + 2, a + 1, a + 3, a + 2, a + 1, a, a + 3, a + 1, a + 2 });
            }
            int baseIdx = v.Count;
            var ringIn = new Color(c.r, c.g, c.b, 0f);
            var ringOut = new Color(c.r, c.g, c.b, 0.55f);
            for (int i = 0; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                v.Add(d * ringRadius * 0.8f + Vector3.up * 0.15f); col.Add(ringIn); uv.Add(new Vector2(0f, 0f));
                v.Add(d * ringRadius + Vector3.up * 0.15f); col.Add(ringOut); uv.Add(new Vector2(1f, 0f));
            }
            for (int i = 0; i < seg; i++)
            {
                int a = baseIdx + i * 2;
                tris.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 });
            }
            var mesh = new Mesh { name = "beacon" };
            mesh.SetVertices(v);
            mesh.SetColors(col);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        Marker PickRouteTarget()
        {
            if (Waypoint != null) return Waypoint;
            Marker best = null;
            foreach (var m in _markers)
                if (m.route && (best == null || m.priority > best.priority)) best = m;
            return best;
        }

        void UpdateRoute(float dt)
        {
            var target = PickRouteTarget();
            var here = _s.Player.MapPos;
            bool car = _s.Player.InVehicle;
            if (target == null)
            {
                _routeTarget = null;
                Route.Clear();
                RouteDistance = 0f;
                return;
            }

            if (_routeTask != null && _routeTask.IsCompleted)
            {
                if (!_routeTask.IsFaulted && _routeTask.Result != null && _routeTarget == target)
                {
                    Route.Clear();
                    Route.AddRange(_routeTask.Result);
                }
                _routeTask = null;
            }

            _routeTimer -= dt;
            bool changed = target != _routeTarget || car != _routeCar || V2.Distance(_routeGoal, target.pos) > 2f;
            bool strayed = Route.Count > 1 && DistanceToRoute(here, out _) > 40f;
            if ((changed || strayed || _routeTimer <= 0f) && _routeTask == null)
            {
                _routeTarget = target;
                _routeCar = car;
                _routeGoal = target.pos;
                _routeTimer = 8f;
                var graph = car ? GameRoot.I.CarGraph : GameRoot.I.WalkGraph;
                var from = here;
                var to = target.pos;
                if (changed) Route.Clear();
                _routeTask = Task.Run(() =>
                {
                    var list = new List<V2>();
                    return graph.Route(from, to, list) ? list : null;
                });
            }

            // Trim the part of the route already driven and work out the next turn.
            if (Route.Count > 1)
            {
                DistanceToRoute(here, out int seg);
                if (seg > 0) Route.RemoveRange(0, Mathf.Min(seg, Route.Count - 2));
                Route[0] = here;
                ComputeGuidance(target);
            }
            else
            {
                RouteDistance = V2.Distance(here, target.pos);
                NextTurn = 0;
                NextTurnDistance = RouteDistance;
            }
        }

        float DistanceToRoute(V2 p, out int segment)
        {
            float best = float.MaxValue;
            segment = 0;
            int n = Mathf.Min(Route.Count - 1, 40);
            for (int i = 0; i < n; i++)
            {
                float d = Mathx.DistancePointSegment(p, Route[i], Route[i + 1], out _);
                if (d < best) { best = d; segment = i; }
            }
            return best;
        }

        void ComputeGuidance(Marker target)
        {
            float total = 0f;
            for (int i = 0; i < Route.Count - 1; i++) total += V2.Distance(Route[i], Route[i + 1]);
            RouteDistance = total;
            NextTurn = 0;
            NextTurnDistance = total;
            float along = 0f;
            for (int i = 1; i < Route.Count - 1; i++)
            {
                along += V2.Distance(Route[i - 1], Route[i]);
                var d0 = (Route[i] - Route[i - 1]).Normalized;
                // Look a little further ahead so small kinks do not count as turns.
                int j = Mathf.Min(i + 2, Route.Count - 1);
                var d1 = (Route[j] - Route[i]).Normalized;
                float cross = V2.Cross(d0, d1);
                float dot = V2.Dot(d0, d1);
                if (dot < 0.8f && along > 5f)
                {
                    NextTurn = cross > 0f ? -1 : 1;
                    NextTurnDistance = along;
                    return;
                }
                if (along > 1500f) break;
            }
        }
    }
}
