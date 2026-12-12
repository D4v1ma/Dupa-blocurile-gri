using System;
using System.Collections.Generic;

namespace Brasov.World
{
    /// <summary>
    /// The street network as a graph: nodes every ~10 m along each road centre line, links between consecutive
    /// nodes and junction links where two roads touch. Used for GPS routes, traffic and pedestrians.
    /// Pure data, safe to build and query on a worker thread (queries are read-only).
    /// </summary>
    public sealed class RoadGraph
    {
        public const float Spacing = 10f;

        /// <summary>Node positions on the map.</summary>
        public readonly List<V2> pos = new List<V2>();
        /// <summary>Road (index into <see cref="CityLayout.roads"/>) each node belongs to.</summary>
        public readonly List<int> road = new List<int>();
        /// <summary>Neighbours of each node (compact adjacency).</summary>
        int[] _first, _count, _links;
        readonly SpatialHash<int> _hash = new SpatialHash<int>(32f);
        readonly CityLayout _city;

        public bool CarsOnly { get; private set; }
        public int Count => pos.Count;
        public CityLayout City => _city;

        RoadGraph(CityLayout city) { _city = city; }

        public int Degree(int n) => _count[n];
        public int Neighbour(int n, int k) => _links[_first[n] + k];
        public RoadPath RoadOf(int n) => _city.roads[road[n]];

        /// <summary>Builds the graph for cars (no footpaths, trails or rails) or for people on foot (no highways, rails, runway).</summary>
        public static RoadGraph Build(CityLayout city, bool carsOnly)
        {
            var g = new RoadGraph(city) { CarsOnly = carsOnly };
            var adj = new List<List<int>>();
            var roadNodes = new List<int>[city.roads.Count];

            for (int ri = 0; ri < city.roads.Count; ri++)
            {
                var r = city.roads[ri];
                if (!Usable(r, carsOnly) || r.pts.Count < 2) continue;
                var list = new List<int>();
                roadNodes[ri] = list;
                float len = Mathx.PolylineLength(r.pts);
                int n = Math.Max(1, (int)Math.Round(len / Spacing));
                for (int k = 0; k <= n; k++)
                {
                    var p = Mathx.PointAlong(r.pts, len * k / n, out _);
                    int id = g.pos.Count;
                    g.pos.Add(p);
                    g.road.Add(ri);
                    adj.Add(new List<int>(4));
                    g._hash.Insert(p, 0f, id);
                    if (list.Count > 0)
                    {
                        int prev = list[list.Count - 1];
                        adj[prev].Add(id);
                        adj[id].Add(prev);
                    }
                    list.Add(id);
                }
            }

            // Junctions: link each node to the nearest node of every other road that passes close by.
            for (int id = 0; id < g.pos.Count; id++)
            {
                var p = g.pos[id];
                var ra = city.roads[g.road[id]];
                float reachA = Math.Max(9f, ra.halfWidth + 6f);
                var best = new Dictionary<int, (int node, float d)>();
                foreach (int other in g._hash.Query(p, reachA + 12f))
                {
                    int rb = g.road[other];
                    if (rb == g.road[id]) continue;
                    float reach = Math.Max(reachA, city.roads[rb].halfWidth + 6f);
                    float d = V2.Distance(p, g.pos[other]);
                    if (d > reach) continue;
                    if (!best.TryGetValue(rb, out var cur) || d < cur.d) best[rb] = (other, d);
                }
                foreach (var kv in best)
                {
                    int o = kv.Value.node;
                    if (!adj[id].Contains(o)) adj[id].Add(o);
                    if (!adj[o].Contains(id)) adj[o].Add(id);
                }
            }

            int total = 0;
            foreach (var a in adj) total += a.Count;
            g._first = new int[adj.Count];
            g._count = new int[adj.Count];
            g._links = new int[total];
            int at = 0;
            for (int i = 0; i < adj.Count; i++)
            {
                g._first[i] = at;
                g._count[i] = adj[i].Count;
                foreach (int x in adj[i]) g._links[at++] = x;
            }
            return g;
        }

        static bool Usable(RoadPath r, bool carsOnly)
        {
            if (carsOnly) return r.AllowsCars;
            return r.cls != RoadClass.Rail && r.cls != RoadClass.Runway && r.cls != RoadClass.Highway;
        }

        /// <summary>Closest node to a point, or -1 when nothing is within <paramref name="maxDistance"/>.</summary>
        public int Nearest(V2 p, float maxDistance = 250f)
        {
            int best = -1;
            float bd = maxDistance * maxDistance;
            for (float r = 40f; ; r = Math.Min(r * 2f, maxDistance))
            {
                foreach (int id in _hash.Query(p, r))
                {
                    float d = V2.SqrDistance(p, pos[id]);
                    if (d < bd) { bd = d; best = id; }
                }
                if (best >= 0 || r >= maxDistance) return best;
            }
        }

        /// <summary>All nodes within a radius (unordered).</summary>
        public void NodesWithin(V2 p, float radius, List<int> result)
        {
            result.Clear();
            float r2 = radius * radius;
            foreach (int id in _hash.Query(p, radius))
                if (V2.SqrDistance(p, pos[id]) <= r2) result.Add(id);
        }

        /// <summary>A* from node to node. Returns false when the nodes are not connected.</summary>
        public bool FindPath(int from, int to, List<int> result, int maxExpanded = 200000)
        {
            result.Clear();
            if (from < 0 || to < 0) return false;
            if (from == to) { result.Add(from); return true; }
            int n = pos.Count;
            var gScore = new Dictionary<int, float> { [from] = 0f };
            var came = new Dictionary<int, int>();
            var closed = new HashSet<int>();
            var open = new MinHeap();
            var goal = pos[to];
            open.Push(from, V2.Distance(pos[from], goal));
            int expanded = 0;
            while (open.Count > 0)
            {
                int cur = open.Pop();
                if (cur == to)
                {
                    result.Add(cur);
                    while (came.TryGetValue(cur, out int prev)) { cur = prev; result.Add(cur); }
                    result.Reverse();
                    return true;
                }
                if (!closed.Add(cur)) continue;
                if (++expanded > maxExpanded) break;
                float gc = gScore[cur];
                int f = _first[cur], c = _count[cur];
                for (int k = 0; k < c; k++)
                {
                    int nb = _links[f + k];
                    if (closed.Contains(nb)) continue;
                    float step = V2.Distance(pos[cur], pos[nb]) * Cost(nb);
                    float ng = gc + step;
                    if (gScore.TryGetValue(nb, out float old) && old <= ng) continue;
                    gScore[nb] = ng;
                    came[nb] = cur;
                    open.Push(nb, ng + V2.Distance(pos[nb], goal));
                }
            }
            return false;
        }

        /// <summary>Main roads are preferred a little, like a real GPS would.</summary>
        float Cost(int node)
        {
            if (!CarsOnly) return 1f;
            switch (_city.roads[road[node]].cls)
            {
                case RoadClass.Highway: case RoadClass.Boulevard: return 0.8f;
                case RoadClass.Street: return 0.95f;
                case RoadClass.Alley: return 1.3f;
                case RoadClass.MountainRoad: return 1.1f;
                default: return 1f;
            }
        }

        /// <summary>Route between two map points as a polyline (start, road nodes, end).</summary>
        public bool Route(V2 from, V2 to, List<V2> polyline)
        {
            polyline.Clear();
            int a = Nearest(from, 400f), b = Nearest(to, 400f);
            if (a < 0 || b < 0) return false;
            var nodes = new List<int>();
            if (!FindPath(a, b, nodes)) return false;
            polyline.Add(from);
            foreach (int id in nodes) polyline.Add(pos[id]);
            polyline.Add(to);
            return true;
        }

        /// <summary>
        /// Where to go after <paramref name="node"/> when coming from <paramref name="prev"/>: keeps away from U-turns,
        /// usually stays on the same road and turns at junctions now and then. Returns -1 at a dead end.
        /// </summary>
        public int Next(int node, int prev, Rng rng)
        {
            int f = _first[node], c = _count[node];
            if (c == 0) return -1;
            V2 dir = prev >= 0 ? (pos[node] - pos[prev]).Normalized : V2.Zero;
            int best = -1;
            float bestScore = float.MinValue;
            for (int k = 0; k < c; k++)
            {
                int nb = _links[f + k];
                if (nb == prev) continue;
                var d = (pos[nb] - pos[node]).Normalized;
                float straight = prev >= 0 ? V2.Dot(dir, d) : 0f;
                if (straight < -0.5f) continue; // no sharp turns back
                float score = straight * 0.6f + (road[nb] == road[node] ? 0.7f : 0f) + rng.Value * 1.1f;
                if (score > bestScore) { bestScore = score; best = nb; }
            }
            return best >= 0 ? best : (prev >= 0 && c == 1 ? prev : -1);
        }

        /// <summary>Lane centre for driving on the right: offset from the centre line to the right of the travel direction.</summary>
        public V2 LanePoint(int node, V2 travelDir, int lane = 0)
        {
            var r = RoadOf(node);
            var right = new V2(travelDir.y, -travelDir.x);
            float lanes = r.LanesPerDirection;
            float laneWidth = r.halfWidth / lanes;
            float offset = laneWidth * (lane + 0.5f);
            if (r.cls == RoadClass.Alley || r.cls == RoadClass.MountainRoad) offset = r.halfWidth * 0.35f;
            return pos[node] + right * offset;
        }

        /// <summary>Sidewalk point for pedestrians walking along a road.</summary>
        public V2 SidewalkPoint(int node, V2 travelDir, bool rightSide)
        {
            var r = RoadOf(node);
            var right = new V2(travelDir.y, -travelDir.x);
            float offset = r.cls == RoadClass.Pedestrian || r.cls == RoadClass.Trail || r.cls == RoadClass.Narrow
                ? r.halfWidth * 0.4f
                : r.halfWidth + Math.Max(0.8f, r.sidewalk * 0.5f);
            return pos[node] + right * (rightSide ? offset : -offset);
        }

        sealed class MinHeap
        {
            readonly List<(int id, float f)> _h = new List<(int, float)>();
            public int Count => _h.Count;

            public void Push(int id, float f)
            {
                _h.Add((id, f));
                int i = _h.Count - 1;
                while (i > 0)
                {
                    int p = (i - 1) >> 1;
                    if (_h[p].f <= _h[i].f) break;
                    (_h[p], _h[i]) = (_h[i], _h[p]);
                    i = p;
                }
            }

            public int Pop()
            {
                int top = _h[0].id;
                int last = _h.Count - 1;
                _h[0] = _h[last];
                _h.RemoveAt(last);
                int i = 0;
                while (true)
                {
                    int l = i * 2 + 1, r = l + 1, m = i;
                    if (l < _h.Count && _h[l].f < _h[m].f) m = l;
                    if (r < _h.Count && _h[r].f < _h[m].f) m = r;
                    if (m == i) break;
                    (_h[m], _h[i]) = (_h[i], _h[m]);
                    i = m;
                }
                return top;
            }
        }
    }
}
