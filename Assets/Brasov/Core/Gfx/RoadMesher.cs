using System;
using System.Collections.Generic;
using Brasov.World;

namespace Brasov.Gfx
{
    /// <summary>The world is cut into square chunks for meshing, streaming and culling.</summary>
    public static class ChunkGrid
    {
        public const float Size = 256f;
        /// <summary>Chunks per side (7168 m / 256 m).</summary>
        public const int Count = 28;
        public const int Total = Count * Count;

        public static int Cx(float x) => Mathx.Clamp((int)Math.Floor((x - BrasovMap.MinX) / Size), 0, Count - 1);
        public static int Cy(float y) => Mathx.Clamp((int)Math.Floor((y - BrasovMap.MinY) / Size), 0, Count - 1);
        public static int Key(int cx, int cy) => cy * Count + cx;
        public static int KeyAt(V2 p) => Key(Cx(p.x), Cy(p.y));
        public static int X(int key) => key % Count;
        public static int Y(int key) => key / Count;
        public static V3 Origin(int key) => new V3(BrasovMap.MinX + X(key) * Size, 0f, BrasovMap.MinY + Y(key) * Size);
        public static V2 Center(int key) => new V2(BrasovMap.MinX + (X(key) + 0.5f) * Size, BrasovMap.MinY + (Y(key) + 0.5f) * Size);

        /// <summary>Distance from a point to the nearest point of a chunk (0 inside it).</summary>
        public static float Distance(int key, V2 p)
        {
            V2 c = Center(key);
            float dx = Math.Max(0f, Math.Abs(p.x - c.x) - Size * 0.5f), dy = Math.Max(0f, Math.Abs(p.y - c.y) - Size * 0.5f);
            return Mathx.Sqrt(dx * dx + dy * dy);
        }
    }

    /// <summary>Road geometry of one chunk, with vertices relative to <see cref="origin"/>.</summary>
    public sealed class RoadChunk
    {
        public readonly int key;
        public readonly V3 origin;
        /// <summary>Road surfaces, sidewalks, plazas, rail beds and runway paint: drawn at any distance.</summary>
        public readonly MeshData surface;
        /// <summary>Lane markings, crosswalks, rails and overhead wires: only drawn up close.</summary>
        public readonly MeshData detail;

        public RoadChunk(int key)
        {
            this.key = key;
            origin = ChunkGrid.Origin(key);
            surface = new MeshData(2048) { name = "roads_" + key };
            detail = new MeshData(1024) { name = "roaddetail_" + key };
        }
    }

    public struct Crosswalk
    {
        public V2 pos;
        /// <summary>Heading of the road at the crossing (pedestrians walk across it).</summary>
        public float yaw;
        /// <summary>Half the carriageway width.</summary>
        public float halfLength;
        public int road;
        public bool lights;
    }

    public sealed class RoadMeshResult
    {
        public readonly Dictionary<int, RoadChunk> chunks = new Dictionary<int, RoadChunk>();
        public readonly List<Crosswalk> crosswalks = new List<Crosswalk>();
        public int vertexCount;
    }

    /// <summary>
    /// Meshes the road network: carriageways per road class, raised sidewalks with granite curbs, lane markings
    /// that stop at junctions, zebra crossings and stop lines, double-track railway with ballast, sleepers, rails and
    /// overhead wires, the airport runway with its markings, and the paved plazas. Everything is cut into
    /// 256 m chunks with vertices relative to each chunk's origin.
    /// </summary>
    public sealed class RoadMesher
    {
        // ------------------------------------------------------------------ constants

        const float CurbH = 0.15f;
        const float CurbW = 0.16f;
        const float SkirtDepth = 0.45f;
        const float MarkLift = 0.005f;

        const int FL = 1;   // sidewalk/shoulder on the left
        const int FR = 2;   // sidewalk/shoulder on the right
        const int FJ = 4;   // inside a junction marking zone (no lane markings)
        const int FP = 8;   // inside a plaza (no carriageway)
        const int FX = 16;  // rail: level crossing (no track bed)

        static readonly int MAsphalt = MatId.Make(MatSlot.Asphalt, 0);
        static readonly int MAsphaltWorn = MatId.Make(MatSlot.Asphalt, 1);
        static readonly int MRunway = MatId.Make(MatSlot.Asphalt, 2);
        static readonly int MShoulder = MatId.Make(MatSlot.Asphalt, 3);
        static readonly int MCobble = MatId.Make(MatSlot.Cobble, 0);
        static readonly int MPavers = MatId.Make(MatSlot.Pavers, 0);
        static readonly int MPlazaPavers = MatId.Make(MatSlot.Pavers, 1);
        static readonly int MSidewalk = MatId.Make(MatSlot.Sidewalk, 0);
        static readonly int MSidewalkOld = MatId.Make(MatSlot.Sidewalk, 1);
        static readonly int MSidewalkWorn = MatId.Make(MatSlot.Sidewalk, 2);
        static readonly int MCurb = MatId.Make(MatSlot.Curb, 0);
        static readonly int MGravel = MatId.Make(MatSlot.Gravel, 0);
        static readonly int MBallast = MatId.Make(MatSlot.Gravel, 1);
        static readonly int MDirt = MatId.Make(MatSlot.Dirt, 0);
        static readonly int MConcrete = MatId.Make(MatSlot.Concrete, 0);
        static readonly int MWater = MatId.Make(MatSlot.Water, 0);
        static readonly int MPaint = MatId.Make(MatSlot.LaneMarking, 0);
        static readonly int MRail = MatId.Make(MatSlot.RailSteel, 0);
        static readonly int MSleepers = MatId.Make(MatSlot.Sleepers, 0);
        static readonly int MWire = MatId.Make(MatSlot.DarkMetal, 0);
        static readonly int MPole = MatId.Make(MatSlot.Metal, 1);

        // ------------------------------------------------------------------ types

        struct ClassInfo
        {
            public int surface, band;
            public bool curb;
            public float tile, bandTile;
            public int rank;
        }

        static ClassInfo Info(RoadClass c)
        {
            var i = new ClassInfo
            {
                band = -1,
                tile = TextureSynth.TileMeters(TexId.Asphalt),
                bandTile = TextureSynth.TileMeters(TexId.Sidewalk),
            };
            switch (c)
            {
                case RoadClass.Highway: i.surface = MAsphalt; i.rank = 8; break;
                case RoadClass.Boulevard: i.surface = MAsphalt; i.band = MSidewalk; i.curb = true; i.rank = 7; break;
                case RoadClass.Street: i.surface = MAsphalt; i.band = MSidewalk; i.curb = true; i.rank = 5; break;
                case RoadClass.OldTownStreet:
                    i.surface = MCobble; i.tile = TextureSynth.TileMeters(TexId.Cobble);
                    i.band = MSidewalkOld; i.curb = true; i.rank = 4; break;
                case RoadClass.Pedestrian: i.surface = MPavers; i.tile = TextureSynth.TileMeters(TexId.Pavers); i.rank = 3; break;
                case RoadClass.Alley: i.surface = MAsphaltWorn; i.band = MSidewalkWorn; i.curb = true; i.rank = 2; break;
                case RoadClass.MountainRoad:
                    i.surface = MAsphalt; i.band = MGravel; i.bandTile = TextureSynth.TileMeters(TexId.Gravel); i.rank = 6; break;
                case RoadClass.Trail: i.surface = MDirt; i.tile = TextureSynth.TileMeters(TexId.Dirt); i.rank = 0; break;
                case RoadClass.Narrow: i.surface = MCobble; i.tile = TextureSynth.TileMeters(TexId.Cobble); i.rank = 1; break;
                case RoadClass.Runway: i.surface = MRunway; i.band = MShoulder; i.bandTile = i.tile; i.rank = 9; break;
                case RoadClass.Rail: i.surface = MBallast; i.tile = TextureSynth.TileMeters(TexId.Gravel); i.rank = 0; break;
            }
            return i;
        }

        static bool CrosswalkClass(RoadClass c) => c == RoadClass.Boulevard || c == RoadClass.Street || c == RoadClass.OldTownStreet;

        /// <summary>A centre line with arc length, smooth tangents and heights.</summary>
        sealed class Path
        {
            public readonly List<V2> p;
            public readonly float[] h;
            public readonly float[] cum;
            readonly V2[] _tan;

            public float Length => cum[cum.Length - 1];

            public Path(List<V2> pts, float[] heights)
            {
                p = pts;
                h = heights;
                int n = pts.Count;
                cum = new float[Math.Max(1, n)];
                for (int i = 1; i < n; i++) cum[i] = cum[i - 1] + V2.Distance(pts[i - 1], pts[i]);
                _tan = new V2[Math.Max(1, n)];
                for (int i = 0; i < n; i++)
                {
                    V2 a = i > 0 ? (pts[i] - pts[i - 1]).Normalized : V2.Zero;
                    V2 b = i < n - 1 ? (pts[i + 1] - pts[i]).Normalized : V2.Zero;
                    V2 t = a + b;
                    _tan[i] = t.SqrLength > 1e-8f ? t.Normalized : (i > 0 ? _tan[i - 1] : V2.Up);
                }
            }

            public int Segment(float s)
            {
                int lo = 0, hi = cum.Length - 2;
                if (hi <= 0) return 0;
                while (lo < hi)
                {
                    int mid = (lo + hi + 1) >> 1;
                    if (cum[mid] <= s) lo = mid; else hi = mid - 1;
                }
                return lo;
            }

            public void Eval(float s, out V2 pos, out V2 dir, out float y)
            {
                if (p.Count < 2) { pos = p.Count > 0 ? p[0] : V2.Zero; dir = V2.Up; y = h.Length > 0 ? h[0] : 0f; return; }
                s = Mathx.Clamp(s, 0f, Length);
                int k = Segment(s);
                float len = cum[k + 1] - cum[k];
                float t = len > 1e-6f ? (s - cum[k]) / len : 0f;
                pos = V2.Lerp(p[k], p[k + 1], t);
                V2 d = V2.Lerp(_tan[k], _tan[k + 1], t);
                dir = d.SqrLength > 1e-8f ? d.Normalized : (p[k + 1] - p[k]).Normalized;
                if (dir.SqrLength < 0.5f) dir = V2.Up;
                y = Mathx.Lerp(h[k], h[k + 1], t);
            }
        }

        /// <summary>Cross sections along one road.</summary>
        sealed class Stations
        {
            public readonly List<float> s = new List<float>();
            public readonly List<V2> p = new List<V2>();
            public readonly List<V2> dir = new List<V2>();
            public readonly List<V2> left = new List<V2>();
            public readonly List<float> y = new List<float>();
            public readonly List<int> f = new List<int>();
            public int Count => s.Count;
        }

        sealed class Junction
        {
            public V2 p;
            /// <summary>Core radius: where the carriageways overlap.</summary>
            public float r;
            /// <summary>Marking radius: lane lines stop here (room for the crosswalk and stop line).</summary>
            public float rm;
            public bool lights;
            public readonly List<(int road, float s)> arms = new List<(int road, float s)>();
        }

        struct LineSpec
        {
            public float off, width, dash, gap;
            public LineSpec(float off, float width, float dash = 0f, float gap = 0f) { this.off = off; this.width = width; this.dash = dash; this.gap = gap; }
        }

        // ------------------------------------------------------------------ state

        readonly CityLayout _city;
        readonly HeightField _hf;
        readonly RoadMeshResult _res = new RoadMeshResult();
        SpatialHash<(int road, int seg)> _segs;
        readonly SpatialHash<int> _jhash = new SpatialHash<int>(32f);
        readonly List<Junction> _junctions = new List<Junction>();
        readonly List<GroundArea> _plazas = new List<GroundArea>();
        readonly List<(V2 min, V2 max)> _plazaBounds = new List<(V2 min, V2 max)>();
        Path[] _paths;
        Stations[] _st;
        ClassInfo[] _info;
        float[] _lift;
        bool _drape;

        RoadMesher(CityLayout city)
        {
            _city = city;
            _hf = city.heights;
        }

        /// <summary>Builds every road chunk. Pure computation: safe to run on a worker thread.</summary>
        public static RoadMeshResult Build(CityLayout city)
        {
            var rm = new RoadMesher(city);
            rm.Prepare();
            for (int r = 0; r < city.roads.Count; r++) rm.MeshRoad(r);
            rm.MeshCrosswalks();
            rm.MeshPlazas();
            rm.Finish();
            return rm._res;
        }

        RoadChunk Chunk(int key)
        {
            if (!_res.chunks.TryGetValue(key, out var c)) { c = new RoadChunk(key); _res.chunks[key] = c; }
            return c;
        }

        void Finish()
        {
            int verts = 0;
            foreach (var c in _res.chunks.Values)
            {
                c.surface.Translate(-c.origin);
                c.detail.Translate(-c.origin);
                c.surface.ComputeTangents();
                c.detail.ComputeTangents();
                verts += c.surface.v.Count + c.detail.v.Count;
            }
            _res.vertexCount = verts;
        }

        // ------------------------------------------------------------------ preparation

        void Prepare()
        {
            var roads = _city.roads;
            int n = roads.Count;
            _paths = new Path[n];
            _st = new Stations[n];
            _info = new ClassInfo[n];
            _lift = new float[n];
            var pts = new List<V2>[n];
            var hs = new float[n][];

            _segs = new SpatialHash<(int road, int seg)>(32f);
            for (int r = 0; r < n; r++)
            {
                var rd = roads[r];
                pts[r] = new List<V2>(rd.pts);
                hs[r] = rd.heights != null && rd.heights.Length == rd.pts.Count ? (float[])rd.heights.Clone() : SampleHeights(rd.pts);
                _info[r] = Info(rd.cls);
                _lift[r] = rd.cls == RoadClass.Trail ? 0.09f : 0.02f + 0.0045f * _info[r].rank + 0.0012f * (r % 3);
                IndexRoad(r, rd.pts, rd.OuterHalfWidth);
            }

            // Dead ends that stop just short of another road are extended to its centre line so the carriageways join.
            for (int r = 0; r < n; r++)
            {
                var cls = roads[r].cls;
                if (cls == RoadClass.Rail || cls == RoadClass.Runway || cls == RoadClass.Trail || pts[r].Count < 2) continue;
                for (int end = 0; end < 2; end++)
                {
                    var list = pts[r];
                    int last = list.Count - 1;
                    V2 e = end == 0 ? list[0] : list[last];
                    V2 dirOut = end == 0 ? (list[0] - list[1]).Normalized : (list[last] - list[last - 1]).Normalized;
                    if (!NearestOtherRoad(e, r, roads, out int r2, out V2 cp, out float d, out float h2)) continue;
                    if (d < 0.3f || d > roads[r2].OuterHalfWidth + 4f) continue;
                    if (V2.Dot(cp - e, dirOut) < 0.5f * d) continue;
                    var oldH = hs[r];
                    var newH = new float[oldH.Length + 1];
                    if (end == 0)
                    {
                        list.Insert(0, cp);
                        newH[0] = h2;
                        Array.Copy(oldH, 0, newH, 1, oldH.Length);
                    }
                    else
                    {
                        list.Add(cp);
                        Array.Copy(oldH, newH, oldH.Length);
                        newH[newH.Length - 1] = h2;
                    }
                    hs[r] = newH;
                }
            }

            _segs = new SpatialHash<(int road, int seg)>(32f);
            for (int r = 0; r < n; r++)
            {
                _paths[r] = new Path(pts[r], hs[r]);
                IndexRoad(r, pts[r], roads[r].OuterHalfWidth);
            }

            foreach (var g in _city.grounds)
            {
                if (g.material == GroundMaterial.Grass || g.material == GroundMaterial.Water || g.polygon.Count < 3) continue;
                _plazas.Add(g);
                Mathx.PolygonBounds(g.polygon, out V2 mn, out V2 mx);
                _plazaBounds.Add((mn, mx));
            }

            var lights = new HashSet<long>();
            foreach (var p in _city.trafficLightJunctions) lights.Add(Quant(p));
            foreach (var p in _city.intersections)
            {
                var best = new Dictionary<int, (float d, float s)>();
                foreach (var (r, k) in _segs.Query(p, 1f))
                {
                    var cls = roads[r].cls;
                    if (cls == RoadClass.Rail || cls == RoadClass.Runway || cls == RoadClass.Trail) continue;
                    var path = _paths[r];
                    float d = Mathx.DistancePointSegment(p, path.p[k], path.p[k + 1], out float t);
                    if (d > roads[r].halfWidth + 3.5f) continue;
                    float s = path.cum[k] + t * (path.cum[k + 1] - path.cum[k]);
                    if (!best.TryGetValue(r, out var cur) || d < cur.d) best[r] = (d, s);
                }
                if (best.Count < 2) continue;
                var j = new Junction { p = p, lights = lights.Contains(Quant(p)) };
                float rad = 0f;
                foreach (var kv in best)
                {
                    j.arms.Add((kv.Key, kv.Value.s));
                    rad = Math.Max(rad, roads[kv.Key].OuterHalfWidth);
                }
                j.r = rad + 1.2f;
                j.rm = j.r + 6.5f;
                _jhash.Insert(p, j.rm, _junctions.Count);
                _junctions.Add(j);
            }
        }

        void IndexRoad(int r, List<V2> pts, float outer)
        {
            float m = outer + 1f;
            for (int k = 0; k < pts.Count - 1; k++)
            {
                V2 a = pts[k], b = pts[k + 1];
                _segs.InsertBox(new V2(Math.Min(a.x, b.x) - m, Math.Min(a.y, b.y) - m), new V2(Math.Max(a.x, b.x) + m, Math.Max(a.y, b.y) + m), (r, k));
            }
        }

        static long Quant(V2 p) => ((long)Math.Round(p.x * 4f) << 32) ^ (uint)(int)Math.Round(p.y * 4f);

        float[] SampleHeights(List<V2> pts)
        {
            var h = new float[pts.Count];
            for (int i = 0; i < h.Length; i++) h[i] = _hf.Sample(pts[i]);
            return h;
        }

        bool NearestOtherRoad(V2 e, int self, List<RoadPath> roads, out int road, out V2 cp, out float dist, out float height)
        {
            road = -1; cp = e; dist = float.MaxValue; height = 0f;
            foreach (var (r, k) in _segs.Query(e, 1f))
            {
                if (r == self) continue;
                var rd = roads[r];
                if (rd.cls == RoadClass.Rail || rd.cls == RoadClass.Runway || rd.cls == RoadClass.Trail) continue;
                float d = Mathx.DistancePointSegment(e, rd.pts[k], rd.pts[k + 1], out float t);
                if (d >= dist) continue;
                dist = d;
                road = r;
                cp = V2.Lerp(rd.pts[k], rd.pts[k + 1], t);
                height = rd.heights != null && rd.heights.Length == rd.pts.Count ? Mathx.Lerp(rd.heights[k], rd.heights[k + 1], t) : _hf.Sample(cp);
            }
            return road >= 0;
        }

        // ------------------------------------------------------------------ queries

        bool InPlaza(V2 p)
        {
            for (int i = 0; i < _plazas.Count; i++)
            {
                var (mn, mx) = _plazaBounds[i];
                if (p.x < mn.x || p.y < mn.y || p.x > mx.x || p.y > mx.y) continue;
                if (Mathx.PointInPolygon(p, _plazas[i].polygon)) return true;
            }
            return false;
        }

        bool InMarkZone(V2 p)
        {
            foreach (int j in _jhash.Query(p, 0.5f))
            {
                var J = _junctions[j];
                if (V2.SqrDistance(p, J.p) < J.rm * J.rm) return true;
            }
            return false;
        }

        bool InJunctionCore(V2 p)
        {
            foreach (int j in _jhash.Query(p, 0.5f))
            {
                var J = _junctions[j];
                if (V2.SqrDistance(p, J.p) < J.r * J.r) return true;
            }
            return false;
        }

        /// <summary>True when a sidewalk/shoulder point of road <paramref name="r"/> must give way to another road.</summary>
        bool BandBlocked(V2 q, int r, in ClassInfo info)
        {
            if (InPlaza(q)) return true;
            var roads = _city.roads;
            foreach (var (r2, k) in _segs.Query(q, 0.5f))
            {
                if (r2 == r) continue;
                var o = roads[r2];
                if (o.cls == RoadClass.Trail || o.cls == RoadClass.Narrow || o.cls == RoadClass.Rail) continue;
                var p2 = _paths[r2];
                float d = Mathx.DistancePointSegment(q, p2.p[k], p2.p[k + 1], out _);
                // Inside another carriageway: the sidewalk opens up for the crossing road.
                if (d < o.halfWidth + 0.15f) return true;
                // Corner squares belong to the more important road's sidewalk.
                var i2 = _info[r2];
                if (info.curb && i2.curb && o.sidewalk > 0.05f && d < o.OuterHalfWidth - 0.05f && (i2.rank > info.rank || (i2.rank == info.rank && r2 < r)))
                    return true;
            }
            return false;
        }

        /// <summary>For rails: is this point under a road (level crossing)?</summary>
        bool UnderRoad(V2 p)
        {
            var roads = _city.roads;
            foreach (var (r2, k) in _segs.Query(p, 0.5f))
            {
                var o = roads[r2];
                if (o.cls == RoadClass.Rail || o.cls == RoadClass.Trail || o.cls == RoadClass.Runway) continue;
                var p2 = _paths[r2];
                if (Mathx.DistancePointSegment(p, p2.p[k], p2.p[k + 1], out _) < o.OuterHalfWidth + 0.6f) return true;
            }
            return false;
        }

        int Flags(int r, float s)
        {
            var rd = _city.roads[r];
            _paths[r].Eval(s, out V2 p, out V2 dir, out _);
            if (rd.cls == RoadClass.Rail) return UnderRoad(p) ? FX : 0;
            int f = 0;
            if (InPlaza(p)) f |= FP;
            if (InMarkZone(p)) f |= FJ;
            var info = _info[r];
            if (info.band >= 0 && rd.sidewalk > 0.05f)
            {
                V2 left = dir.Perp;
                float mid = rd.halfWidth + rd.sidewalk * 0.5f;
                if (!BandBlocked(p + left * mid, r, info)) f |= FL;
                if (!BandBlocked(p - left * mid, r, info)) f |= FR;
            }
            return f;
        }

        // ------------------------------------------------------------------ stations

        /// <summary>
        /// Keeps only the centre-line vertices needed to stay within a few centimetres of the smoothed road,
        /// so long straight stretches become long quads.
        /// </summary>
        static List<float> SimplifiedStations(Path path, float tolL, float tolH, float maxLen)
        {
            var s = new List<float> { 0f };
            int n = path.p.Count, anchor = 0;
            for (int i = 1; i < n - 1; i++)
            {
                int next = i + 1;
                float len = path.cum[next] - path.cum[anchor];
                bool ok = len <= maxLen && len > 1e-4f;
                if (ok)
                {
                    V2 A = path.p[anchor], B = path.p[next];
                    float hA = path.h[anchor], hB = path.h[next];
                    for (int j = anchor + 1; j < next; j++)
                    {
                        float d = Mathx.DistancePointSegment(path.p[j], A, B, out _);
                        float hl = Mathx.Lerp(hA, hB, (path.cum[j] - path.cum[anchor]) / len);
                        if (d > tolL || Math.Abs(path.h[j] - hl) > tolH) { ok = false; break; }
                    }
                }
                if (!ok) { s.Add(path.cum[i]); anchor = i; }
            }
            s.Add(path.Length);
            return s;
        }

        Stations BuildStations(int r)
        {
            var rd = _city.roads[r];
            var path = _paths[r];
            float L = path.Length;

            // Geometry stations.
            List<float> geo;
            if (rd.cls == RoadClass.Trail)
            {
                geo = new List<float>();
                int n = Math.Max(1, (int)Math.Ceiling(L / 2f));
                for (int i = 0; i <= n; i++) geo.Add(L * i / n);
            }
            else geo = SimplifiedStations(path, 0.03f, 0.012f, rd.cls == RoadClass.Rail ? 24f : 30f);

            // Flags are sampled every 2 m so that short features (a side street crossing a sidewalk) are not missed.
            var fs = new List<float>();
            int fn = Math.Max(1, (int)Math.Ceiling(L / 2f));
            for (int i = 0; i <= fn; i++) fs.Add(L * i / fn);
            var ff = new int[fs.Count];
            for (int i = 0; i < fs.Count; i++) ff[i] = Flags(r, fs[i]);

            var all = new List<(float s, bool exact)>(geo.Count + 16);
            foreach (float s in geo) all.Add((s, false));
            for (int i = 0; i < fs.Count - 1; i++)
            {
                int diff = ff[i] ^ ff[i + 1];
                if (diff == 0) continue;
                for (int bit = 1; bit <= FX; bit <<= 1)
                {
                    if ((diff & bit) == 0) continue;
                    float lo = fs[i], hi = fs[i + 1];
                    bool loVal = (ff[i] & bit) != 0;
                    for (int it = 0; it < 6; it++)
                    {
                        float mid = (lo + hi) * 0.5f;
                        if (((Flags(r, mid) & bit) != 0) == loVal) lo = mid; else hi = mid;
                    }
                    all.Add(((lo + hi) * 0.5f, true));
                }
            }
            all.Sort((a, b) => a.s.CompareTo(b.s));

            var final = new List<float>(all.Count);
            var exactFlags = new List<bool>(all.Count);
            foreach (var (s, exact) in all)
            {
                int last = final.Count - 1;
                if (last >= 0 && s - final[last] < 0.05f)
                {
                    // Keep transitions exact; road ends stay where they are.
                    if (exact && !exactFlags[last] && last > 0) { final[last] = s; exactFlags[last] = true; }
                    continue;
                }
                final.Add(s);
                exactFlags.Add(exact);
            }
            if (final.Count < 2) { final.Clear(); final.Add(0f); final.Add(L); }
            final[final.Count - 1] = Math.Max(final[final.Count - 1], L);

            var st = new Stations();
            foreach (float s in final)
            {
                path.Eval(s, out V2 p, out V2 dir, out float y);
                st.s.Add(s);
                st.p.Add(p);
                st.dir.Add(dir);
                st.left.Add(dir.Perp);
                st.y.Add(y);
            }
            // Flags belong to the intervals between cross sections (sampled at their middle).
            for (int i = 0; i < st.Count - 1; i++) st.f.Add(Flags(r, (st.s[i] + st.s[i + 1]) * 0.5f));
            return st;
        }

        /// <summary>Station ranges (a, b) whose intervals a..b-1 all satisfy the predicate.</summary>
        static List<(int a, int b)> Runs(Stations st, Func<int, bool> pred)
        {
            var runs = new List<(int a, int b)>();
            int start = -1;
            int n = st.Count - 1;
            for (int i = 0; i <= n; i++)
            {
                bool ok = i < n && pred(i);
                if (ok && start < 0) start = i;
                else if (!ok && start >= 0) { runs.Add((start, i)); start = -1; }
            }
            return runs;
        }

        /// <summary>Splits a run into pieces that fall into one chunk each (by segment midpoint).</summary>
        static List<(int key, int a, int b)> Spans(Stations st, int a, int b)
        {
            var spans = new List<(int key, int a, int b)>();
            int curKey = -1, curStart = a;
            for (int i = a; i < b; i++)
            {
                int key = ChunkGrid.KeyAt((st.p[i] + st.p[i + 1]) * 0.5f);
                if (key != curKey)
                {
                    if (curKey >= 0) spans.Add((curKey, curStart, i));
                    curKey = key;
                    curStart = i;
                }
            }
            if (curKey >= 0) spans.Add((curKey, curStart, b));
            return spans;
        }

        static int Interval(Stations st, float s)
        {
            int lo = 0, hi = st.Count - 2;
            if (hi <= 0) return 0;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) >> 1;
                if (st.s[mid] <= s) lo = mid; else hi = mid - 1;
            }
            return lo;
        }

        // ------------------------------------------------------------------ geometry helpers

        V3 At(Stations st, int i, float off, float dy)
        {
            V2 q = st.p[i] + st.left[i] * off;
            float y = st.y[i];
            if (_drape) y = Math.Max(y, _hf.Sample(q));
            return new V3(q.x, y + dy, q.y);
        }

        /// <summary>
        /// A ribbon between lateral offsets offA/offB (+ = left of the direction of travel) at heights dyA/dyB above the
        /// road. It is visible from the side given by left * side + up * upw. U runs across (uA..uB), V along the road.
        /// Each quad is split along the diagonal from the offA edge at station i to the offB edge at station i + 1.
        /// </summary>
        void Ribbon(MeshData m, int mat, Stations st, int a, int b, float offA, float dyA, float offB, float dyB,
                    float side, float upw, float uA, float uB, float vTile)
        {
            if (b <= a) return;
            int start = m.v.Count;
            float vBase = (float)Math.Floor(st.s[a] / vTile) * vTile;
            for (int i = a; i <= b; i++)
            {
                V3 pa = At(st, i, offA, dyA), pb = At(st, i, offB, dyB);
                V3 along = i < b ? At(st, i + 1, offA, dyA) - pa : pa - At(st, i - 1, offA, dyA);
                if (along.SqrLength < 1e-8f) along = V3.FromXZ(st.dir[i], 0f);
                V3 across = pb - pa;
                V3 nrm = V3.Cross(along, across).Normalized;
                V3 outward = V3.FromXZ(st.left[i] * side, upw);
                if (nrm.SqrLength < 0.5f) nrm = outward.Normalized;
                else if (V3.Dot(nrm, outward) < 0) nrm = -nrm;
                float v = (st.s[i] - vBase) / vTile;
                m.Vert(pa, nrm, new V2(uA, v));
                m.Vert(pb, nrm, new V2(uB, v));
            }
            var t = m.Tris(mat);
            for (int i = 0; i < b - a; i++)
            {
                int a0 = start + i * 2, b0 = a0 + 1, a1 = a0 + 2, b1 = a0 + 3;
                V3 c = V3.Cross(m.v[a1] - m.v[a0], m.v[b1] - m.v[a0]);
                if (c.SqrLength < 1e-12f) c = V3.Cross(m.v[b1] - m.v[a0], m.v[b0] - m.v[a0]) * -1f;
                if (V3.Dot(c, m.n[a0]) >= 0f)
                {
                    t.Add(a0); t.Add(a1); t.Add(b1);
                    t.Add(a0); t.Add(b1); t.Add(b0);
                }
                else
                {
                    t.Add(a0); t.Add(b1); t.Add(a1);
                    t.Add(a0); t.Add(b0); t.Add(b1);
                }
            }
        }

        static void Bary(V2 p, V2 a, V2 b, V2 c, out float u, out float v, out float w)
        {
            V2 e0 = b - a, e1 = c - a, e2 = p - a;
            float d00 = V2.Dot(e0, e0), d01 = V2.Dot(e0, e1), d11 = V2.Dot(e1, e1), d20 = V2.Dot(e2, e0), d21 = V2.Dot(e2, e1);
            float den = d00 * d11 - d01 * d01;
            if (Math.Abs(den) < 1e-12f) { u = 1f; v = 0f; w = 0f; return; }
            v = (d11 * d20 - d01 * d21) / den;
            w = (d00 * d21 - d01 * d20) / den;
            u = 1f - v - w;
        }

        /// <summary>
        /// Height of the carriageway exactly as <see cref="Ribbon"/> triangulated it (offA = +hw, offB = -hw) at an XZ
        /// point of interval i, so paint never sinks into a twisted quad on curved, sloping streets.
        /// </summary>
        static float SurfaceY(Stations st, int i, float hw, float lift, V2 q)
        {
            V2 a0 = st.p[i] + st.left[i] * hw, b0 = st.p[i] - st.left[i] * hw;
            V2 a1 = st.p[i + 1] + st.left[i + 1] * hw, b1 = st.p[i + 1] - st.left[i + 1] * hw;
            float y0 = st.y[i] + lift, y1 = st.y[i + 1] + lift;
            Bary(q, a0, a1, b1, out float u0, out float u1, out float u2);
            Bary(q, a0, b1, b0, out float w0, out float w1, out float w2);
            float m1 = Math.Min(u0, Math.Min(u1, u2)), m2 = Math.Min(w0, Math.Min(w1, w2));
            return m1 >= m2 ? u0 * y0 + (u1 + u2) * y1 : (w0 + w2) * y0 + w1 * y1;
        }

        /// <summary>Where the edge at lateral offset o crosses the quad diagonal of interval i (t in 0..1, or -1).</summary>
        static float DiagonalCrossing(Stations st, int i, float hw, float o)
        {
            V2 e0 = st.p[i] + st.left[i] * o, e1 = st.p[i + 1] + st.left[i + 1] * o;
            V2 a0 = st.p[i] + st.left[i] * hw, b1 = st.p[i + 1] - st.left[i + 1] * hw;
            V2 r = e1 - e0, s = b1 - a0;
            float den = V2.Cross(r, s);
            if (Math.Abs(den) < 1e-9f) return -1f;
            float t = V2.Cross(a0 - e0, s) / den, u = V2.Cross(a0 - e0, r) / den;
            return u < 0f || u > 1f || t < 0f || t > 1f ? -1f : t;
        }

        /// <summary>
        /// Paint strip on the carriageway between arc lengths s0..s1 and lateral offsets o1..o2. Vertices are placed on
        /// every cross section and every crease of the road surface, so the paint lies exactly on it.
        /// </summary>
        static void SurfaceStrip(MeshData m, int mat, Stations st, float hw, float lift, float s0, float s1, float o1, float o2, float dy)
        {
            if (st.Count < 2 || s1 - s0 < 1e-3f) return;
            s0 = Math.Max(s0, st.s[0]);
            s1 = Math.Min(s1, st.s[st.Count - 1]);
            if (s1 - s0 < 1e-3f) return;
            int i0 = Interval(st, s0), i1 = Interval(st, s1 - 1e-4f);
            var samples = new List<float> { s0, s1 };
            for (int i = i0; i <= i1; i++)
            {
                if (i > i0) samples.Add(st.s[i]);
                float span = st.s[i + 1] - st.s[i];
                for (int e = 0; e < 2; e++)
                {
                    float t = DiagonalCrossing(st, i, hw, e == 0 ? o1 : o2);
                    if (t < 0f) continue;
                    float s = st.s[i] + span * t;
                    if (s > s0 && s < s1) samples.Add(s);
                }
            }
            samples.Sort();
            var used = new List<float>(samples.Count);
            foreach (float s in samples) if (used.Count == 0 || s - used[used.Count - 1] >= 1e-3f) used.Add(s);
            int start = m.v.Count;
            foreach (float s in used)
            {
                int i = Math.Min(Math.Max(Interval(st, s), i0), i1);
                float span = st.s[i + 1] - st.s[i];
                float t = span > 1e-6f ? Mathx.Clamp01((s - st.s[i]) / span) : 0f;
                V2 pa = V2.Lerp(st.p[i] + st.left[i] * o1, st.p[i + 1] + st.left[i + 1] * o1, t);
                V2 pb = V2.Lerp(st.p[i] + st.left[i] * o2, st.p[i + 1] + st.left[i + 1] * o2, t);
                V3 along = V3.FromXZ(st.p[i + 1] - st.p[i], st.y[i + 1] - st.y[i]);
                V3 nrm = V3.Cross(along, V3.FromXZ(st.left[i], 0f)).Normalized;
                if (nrm.y < 0f) nrm = -nrm;
                if (nrm.SqrLength < 0.5f) nrm = V3.Up;
                m.Vert(new V3(pa.x, SurfaceY(st, i, hw, lift, pa) + dy, pa.y), nrm, new V2(0f, (s - s0) / 3f));
                m.Vert(new V3(pb.x, SurfaceY(st, i, hw, lift, pb) + dy, pb.y), nrm, new V2(1f, (s - s0) / 3f));
            }
            var tri = m.Tris(mat);
            for (int k = 0; k < used.Count - 1; k++)
            {
                int A0 = start + k * 2, B0 = A0 + 1, A1 = A0 + 2, B1 = A0 + 3;
                // Split along whichever diagonal follows the road surface.
                int im = Math.Min(Math.Max(Interval(st, 0.5f * (used[k] + used[k + 1])), i0), i1);
                V3 d1 = (m.v[A0] + m.v[B1]) * 0.5f, d2 = (m.v[B0] + m.v[A1]) * 0.5f;
                float e1 = Math.Abs(SurfaceY(st, im, hw, lift, d1.XZ) + dy - d1.y);
                float e2 = Math.Abs(SurfaceY(st, im, hw, lift, d2.XZ) + dy - d2.y);
                if (e1 <= e2) { AddUp(tri, m, A0, A1, B1); AddUp(tri, m, A0, B1, B0); }
                else { AddUp(tri, m, A0, A1, B0); AddUp(tri, m, B0, A1, B1); }
            }
        }

        static void AddUp(List<int> tri, MeshData m, int a, int b, int c)
        {
            if (MeshData.IsClockwiseFromAbove(m.v[a], m.v[b], m.v[c])) { tri.Add(a); tri.Add(b); tri.Add(c); }
            else { tri.Add(a); tri.Add(c); tri.Add(b); }
        }

        /// <summary>Flat upward quad of a given width from a to b (parking lines, runway digits).</summary>
        static void FlatSegment(MeshData m, int mat, V2 a, V2 b, float width, float y, float extend = 0f)
        {
            V2 d = b - a;
            float len = d.Length;
            if (len < 1e-4f) return;
            d /= len;
            a -= d * extend;
            b += d * extend;
            V2 l = d.Perp * (width * 0.5f);
            V3 p0 = V3.FromXZ(a - l, y), p1 = V3.FromXZ(a + l, y), p2 = V3.FromXZ(b + l, y), p3 = V3.FromXZ(b - l, y);
            m.QuadFacing(mat, p0, p1, p2, p3, V3.Up, 1f);
        }

        void EndCap(Stations st, int i, float dirSign, float offA, float offB, float top, int mat)
        {
            V3 a = At(st, i, offA, -SkirtDepth), b = At(st, i, offB, -SkirtDepth), c = At(st, i, offB, top), d = At(st, i, offA, top);
            var m = Chunk(ChunkGrid.KeyAt(st.p[i])).surface;
            m.QuadFacing(mat, a, b, c, d, V3.FromXZ(st.dir[i] * dirSign, 0f), 1f);
        }

        // ------------------------------------------------------------------ roads

        void MeshRoad(int r)
        {
            var rd = _city.roads[r];
            var path = _paths[r];
            if (path.p.Count < 2 || path.Length < 0.5f) return;
            if (rd.cls == RoadClass.Rail) { MeshRail(r); return; }

            var info = _info[r];
            _drape = rd.cls == RoadClass.Trail;
            var st = BuildStations(r);
            _st[r] = st;
            float hw = rd.halfWidth, sw = rd.sidewalk, lift = _lift[r];
            bool hasBand = info.band >= 0 && sw > 0.05f;

            // Carriageway.
            foreach (var (a, b) in Runs(st, i => (st.f[i] & FP) == 0))
            {
                foreach (var (key, i0, i1) in Spans(st, a, b))
                    Ribbon(Chunk(key).surface, info.surface, st, i0, i1, hw, lift, -hw, lift, 0f, 1f, hw / info.tile, -hw / info.tile, info.tile);
                EndCap(st, a, -1f, -hw, hw, lift, info.surface);
                EndCap(st, b, 1f, -hw, hw, lift, info.surface);
            }

            // Sidewalks, shoulders and edge skirts.
            for (int side = 0; side < 2; side++)
            {
                float sg = side == 0 ? 1f : -1f;
                int flag = side == 0 ? FL : FR;
                float inner = sg * hw, outer = sg * (hw + sw);
                if (hasBand)
                {
                    float top = info.curb ? lift + CurbH : lift - 0.004f;
                    foreach (var (a, b) in Runs(st, i => (st.f[i] & flag) != 0))
                    {
                        foreach (var (key, i0, i1) in Spans(st, a, b))
                        {
                            var m = Chunk(key).surface;
                            if (info.curb)
                            {
                                float curbOut = sg * (hw + CurbW);
                                Ribbon(m, MCurb, st, i0, i1, inner, top, curbOut, top, 0f, 1f, 0f, CurbW, 1f);
                                Ribbon(m, info.band, st, i0, i1, curbOut, top, outer, top, 0f, 1f, curbOut / info.bandTile, outer / info.bandTile, info.bandTile);
                                Ribbon(m, MCurb, st, i0, i1, inner, lift - 0.03f, inner, top, -sg, 0f, 0f, CurbH + 0.03f, 1f);
                                Ribbon(m, MCurb, st, i0, i1, outer, top, outer, -SkirtDepth, sg, 0f, 0f, SkirtDepth + top, 1f);
                            }
                            else
                            {
                                Ribbon(m, info.band, st, i0, i1, inner, top, outer, top, 0f, 1f, inner / info.bandTile, outer / info.bandTile, info.bandTile);
                                Ribbon(m, info.band, st, i0, i1, outer, top, outer, -SkirtDepth, sg, 0f, 0f, SkirtDepth / info.bandTile, info.bandTile);
                            }
                        }
                        int capMat = info.curb ? MCurb : info.band;
                        EndCap(st, a, -1f, inner, outer, top, capMat);
                        EndCap(st, b, 1f, inner, outer, top, capMat);
                    }
                    foreach (var (a, b) in Runs(st, i => (st.f[i] & flag) == 0 && (st.f[i] & FP) == 0))
                        foreach (var (key, i0, i1) in Spans(st, a, b))
                            Ribbon(Chunk(key).surface, info.surface, st, i0, i1, inner, lift, inner, -SkirtDepth, sg, 0f, 0f, 0.5f, info.tile);
                }
                else
                {
                    foreach (var (a, b) in Runs(st, i => (st.f[i] & FP) == 0))
                        foreach (var (key, i0, i1) in Spans(st, a, b))
                            Ribbon(Chunk(key).surface, info.surface, st, i0, i1, inner, lift, inner, -SkirtDepth, sg, 0f, 0f, 0.5f, info.tile);
                }
            }

            if (rd.cls == RoadClass.Runway) RunwayMarkings(r, st);
            else LaneMarkings(r, st);
            _drape = false;
        }

        static List<LineSpec> LineSpecs(RoadClass c, float hw)
        {
            var l = new List<LineSpec>();
            switch (c)
            {
                case RoadClass.Highway:
                    l.Add(new LineSpec(0.12f, 0.12f)); l.Add(new LineSpec(-0.12f, 0.12f));
                    l.Add(new LineSpec(hw * 0.5f, 0.15f, 6f, 12f)); l.Add(new LineSpec(-hw * 0.5f, 0.15f, 6f, 12f));
                    l.Add(new LineSpec(hw - 0.35f, 0.2f)); l.Add(new LineSpec(-(hw - 0.35f), 0.2f));
                    break;
                case RoadClass.Boulevard:
                    l.Add(new LineSpec(0.12f, 0.12f)); l.Add(new LineSpec(-0.12f, 0.12f));
                    l.Add(new LineSpec(hw * 0.5f, 0.12f, 3f, 3f)); l.Add(new LineSpec(-hw * 0.5f, 0.12f, 3f, 3f));
                    break;
                case RoadClass.Street:
                    if (hw >= 2.9f) l.Add(new LineSpec(0f, 0.12f, 3f, 3f));
                    break;
                case RoadClass.MountainRoad:
                    l.Add(new LineSpec(0f, 0.12f, 3f, 9f));
                    l.Add(new LineSpec(hw - 0.25f, 0.12f)); l.Add(new LineSpec(-(hw - 0.25f), 0.12f));
                    break;
            }
            return l;
        }

        void LaneMarkings(int r, Stations st)
        {
            var rd = _city.roads[r];
            var specs = LineSpecs(rd.cls, rd.halfWidth);
            if (specs.Count == 0) return;
            var path = _paths[r];
            float L = path.Length, hw = rd.halfWidth, lift = _lift[r];
            foreach (var sp in specs)
            {
                float h = sp.width * 0.5f;
                if (sp.dash <= 0f)
                {
                    foreach (var (a, b) in Runs(st, i => (st.f[i] & (FJ | FP)) == 0))
                        foreach (var (key, i0, i1) in Spans(st, a, b))
                            SurfaceStrip(Chunk(key).detail, MPaint, st, hw, lift, st.s[i0], st.s[i1], sp.off + h, sp.off - h, MarkLift);
                    continue;
                }
                float cycle = sp.dash + sp.gap;
                for (float s0 = cycle * 0.5f; s0 + sp.dash <= L; s0 += cycle)
                {
                    float s1 = s0 + sp.dash;
                    path.Eval(s0, out V2 p0, out _, out _);
                    path.Eval(s1, out V2 p1, out _, out _);
                    if (InMarkZone(p0) || InMarkZone(p1) || InPlaza(p0) || InPlaza(p1)) continue;
                    SurfaceStrip(Chunk(ChunkGrid.KeyAt((p0 + p1) * 0.5f)).detail, MPaint, st, hw, lift, s0, s1, sp.off + h, sp.off - h, MarkLift);
                }
            }
        }

        void MeshCrosswalks()
        {
            var roads = _city.roads;
            var placed = new Dictionary<int, List<float>>();
            foreach (var j in _junctions)
            {
                bool important = j.lights;
                if (!important)
                {
                    int main = 0;
                    foreach (var (r, _) in j.arms)
                        if (CrosswalkClass(roads[r].cls) || roads[r].cls == RoadClass.Pedestrian) main++;
                    important = main >= 2;
                }
                if (!important) continue;
                foreach (var (r, sj) in j.arms)
                {
                    var rd = roads[r];
                    var st = _st[r];
                    if (!CrosswalkClass(rd.cls) || st == null) continue;
                    var path = _paths[r];
                    float L = path.Length, hw = rd.halfWidth, lift = _lift[r];
                    float len = rd.cls == RoadClass.Boulevard ? 4f : 3f;
                    for (int sgn = -1; sgn <= 1; sgn += 2)
                    {
                        float sc = sj + sgn * (j.r + 0.6f + len * 0.5f);
                        if (sc - len * 0.5f < 0.5f || sc + len * 0.5f > L - 0.5f) continue;
                        path.Eval(sc, out V2 p, out V2 dir, out _);
                        if (InJunctionCore(p) || InPlaza(p)) continue;
                        if (!placed.TryGetValue(r, out var list)) { list = new List<float>(); placed[r] = list; }
                        bool near = false;
                        foreach (float o in list) if (Math.Abs(o - sc) < 20f) { near = true; break; }
                        if (near) continue;
                        list.Add(sc);

                        var m = Chunk(ChunkGrid.KeyAt(p)).detail;
                        int count = Math.Max(2, (int)((2f * hw - 0.6f) / 1.0f));
                        for (int k = 0; k < count; k++)
                        {
                            float off = (k - (count - 1) * 0.5f) * 1.0f;
                            SurfaceStrip(m, MPaint, st, hw, lift, sc - len * 0.5f, sc + len * 0.5f, off + 0.25f, off - 0.25f, MarkLift);
                        }
                        if (j.lights)
                        {
                            // Stop line across the lanes that approach the junction (traffic drives on the right).
                            float ss = sc + sgn * (len * 0.5f + 1.2f);
                            if (ss > 0.5f && ss < L - 0.5f)
                            {
                                float oa = sgn > 0 ? 0.2f : -(hw - 0.3f), ob = sgn > 0 ? hw - 0.3f : -0.2f;
                                SurfaceStrip(m, MPaint, st, hw, lift, ss - 0.2f, ss + 0.2f, ob, oa, MarkLift);
                            }
                        }
                        _res.crosswalks.Add(new Crosswalk { pos = p, yaw = dir.Heading, halfLength = hw, road = r, lights = j.lights });
                    }
                }
            }
        }

        // ------------------------------------------------------------------ runway

        void RunwayMarkings(int r, Stations st)
        {
            var rd = _city.roads[r];
            var path = _paths[r];
            float L = path.Length, hw = rd.halfWidth, lift = _lift[r], dy = MarkLift;
            MeshData M(V2 p) => Chunk(ChunkGrid.KeyAt(p)).surface;
            void Stripe(float a, float b, float o1, float o2)
            {
                float lo = Math.Min(a, b), hi = Math.Max(a, b);
                path.Eval((lo + hi) * 0.5f, out V2 p, out _, out _);
                SurfaceStrip(M(p), MPaint, st, hw, lift, lo, hi, o1, o2, dy);
            }

            // Edge lines.
            foreach (var (key, i0, i1) in Spans(st, 0, st.Count - 1))
            {
                SurfaceStrip(Chunk(key).surface, MPaint, st, hw, lift, st.s[i0], st.s[i1], hw - 0.4f, hw - 1.3f, dy);
                SurfaceStrip(Chunk(key).surface, MPaint, st, hw, lift, st.s[i0], st.s[i1], -(hw - 1.3f), -(hw - 0.4f), dy);
            }
            // Centre line: 30 m stripes, 20 m gaps.
            for (float s0 = 75f; s0 + 30f < L - 75f; s0 += 50f) Stripe(s0, s0 + 30f, 0.45f, -0.45f);

            V2 spanV = path.p[path.p.Count - 1] - path.p[0];
            float heading = spanV.SqrLength > 0f ? spanV.Heading : 0f;
            for (int end = 0; end < 2; end++)
            {
                float dirSign = end == 0 ? 1f : -1f;
                float S(float d) => end == 0 ? d : L - d;
                // Threshold "piano keys".
                for (int k = 0; k < 6; k++)
                    for (int sgn = -1; sgn <= 1; sgn += 2)
                    {
                        float o = sgn * (1.7f + k * 3.4f);
                        Stripe(S(6f), S(36f), o + 0.9f, o - 0.9f);
                    }
                // Touchdown zone bars at 150 m and 250 m, aiming points at 400 m.
                foreach (float dd in new[] { 150f, 250f })
                    for (int sgn = -1; sgn <= 1; sgn += 2)
                        for (int k = 0; k < 2; k++)
                        {
                            float o = sgn * (8f + k * 3f);
                            Stripe(S(dd), S(dd + 22.5f), o + 0.9f, o - 0.9f);
                        }
                for (int sgn = -1; sgn <= 1; sgn += 2) Stripe(S(400f), S(445f), sgn * 8f + 3f, sgn * 8f - 3f);

                // Designation number for aircraft landing from this end, 9 m tall digits.
                float hd = end == 0 ? heading : heading + Mathx.PI;
                int num = (int)Math.Round(Mathx.WrapAngle(hd) * Mathx.Rad2Deg / 10f);
                if (num <= 0) num += 36;
                string text = num.ToString("00");
                path.Eval(S(52f), out V2 cp, out V2 dir, out float y);
                V2 up = dir * dirSign;          // glyph "up" points away from the approaching pilot
                V2 right = -up.Perp;            // pilot's right
                const float unit = 1.5f;
                float width = StrokeFont.Measure(text) * unit;
                V2 origin = cp - right * (width * 0.5f) - up * (3f * unit);
                var m2 = M(cp);
                // The runway is level, so the digits can be flat quads.
                float yy = y + lift + dy;
                for (int ci = 0; ci < text.Length; ci++)
                {
                    V2 gOrigin = origin + right * (ci * StrokeFont.Advance * unit);
                    foreach (var stroke in StrokeFont.Glyph(text[ci]))
                        for (int k = 0; k + 1 < stroke.Length; k++)
                        {
                            V2 a = gOrigin + right * (stroke[k].x * unit) + up * (stroke[k].y * unit);
                            V2 b = gOrigin + right * (stroke[k + 1].x * unit) + up * (stroke[k + 1].y * unit);
                            FlatSegment(m2, MPaint, a, b, 0.6f * unit, yy, 0.3f * unit);
                        }
                }
            }
        }
        // ------------------------------------------------------------------ railway

        void MeshRail(int r)
        {
            var rd = _city.roads[r];
            var path = _paths[r];
            var st = BuildStations(r);
            _st[r] = st;
            float hw = rd.halfWidth, sw = rd.sidewalk;
            const float bedTop = 0.3f, bedFoot = -0.25f, sleeperTop = 0.33f, railTop = 0.49f;
            float topHalf = hw + 0.2f, footHalf = hw + sw;
            float gTile = TextureSynth.TileMeters(TexId.Gravel);
            float[] tracks = { 1.8f, -1.8f };

            var bedRuns = Runs(st, i => (st.f[i] & FX) == 0);
            foreach (var (a, b) in bedRuns)
            {
                foreach (var (key, i0, i1) in Spans(st, a, b))
                {
                    var ch = Chunk(key);
                    var m = ch.surface;
                    Ribbon(m, MBallast, st, i0, i1, topHalf, bedTop, -topHalf, bedTop, 0f, 1f, topHalf / gTile, -topHalf / gTile, gTile);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Ribbon(m, MBallast, st, i0, i1, side * topHalf, bedTop, side * footHalf, bedFoot, side, 1f, 0f, (footHalf - topHalf) / gTile, gTile);
                        Ribbon(m, MBallast, st, i0, i1, side * footHalf, bedFoot, side * footHalf, bedFoot - 0.5f, side, 0f, 0f, 0.5f / gTile, gTile);
                    }
                    foreach (float c in tracks)
                    {
                        Ribbon(m, MSleepers, st, i0, i1, c + 1.3f, sleeperTop, c - 1.3f, sleeperTop, 0f, 1f, 0f, 1f, 2.4f);
                        foreach (float rr in new[] { c + 0.7175f, c - 0.7175f })
                        {
                            var d = ch.detail;
                            Ribbon(d, MRail, st, i0, i1, rr + 0.036f, railTop, rr - 0.036f, railTop, 0f, 1f, 0f, 0.07f, 1f);
                            Ribbon(d, MRail, st, i0, i1, rr + 0.036f, sleeperTop, rr + 0.036f, railTop, 1f, 0f, 0f, 0.16f, 1f);
                            Ribbon(d, MRail, st, i0, i1, rr - 0.036f, sleeperTop, rr - 0.036f, railTop, -1f, 0f, 0f, 0.16f, 1f);
                        }
                    }
                }
                // Close the bed where it stops at a level crossing or the map edge.
                for (int e = 0; e < 2; e++)
                {
                    int i = e == 0 ? a : b;
                    float ds = e == 0 ? -1f : 1f;
                    V3 p0 = At(st, i, -footHalf, bedFoot - 0.5f), p1 = At(st, i, footHalf, bedFoot - 0.5f);
                    V3 p2 = At(st, i, topHalf, bedTop), p3 = At(st, i, -topHalf, bedTop);
                    Chunk(ChunkGrid.KeyAt(st.p[i])).surface.QuadFacing(MBallast, p0, p1, p2, p3, V3.FromXZ(st.dir[i] * ds, 0f), gTile);
                }
            }

            // Overhead line: masts every 55 m on both sides with cantilevers, contact and messenger wires.
            float L = path.Length;
            var masts = new List<float>();
            for (float s = 20f; s < L - 5f; s += 55f)
            {
                path.Eval(s, out V2 p, out _, out _);
                if (!UnderRoad(p) && !InPlaza(p)) masts.Add(s);
            }
            for (int mi = 0; mi < masts.Count; mi++)
            {
                float s = masts[mi];
                path.Eval(s, out V2 p, out V2 dir, out float y);
                V2 left = dir.Perp;
                var m = Chunk(ChunkGrid.KeyAt(p)).detail;
                for (int side = -1; side <= 1; side += 2)
                {
                    V2 mp = p + left * (side * (footHalf + 0.6f));
                    V3 bottom = V3.FromXZ(mp, y + bedFoot - 0.3f), topP = V3.FromXZ(mp, y + railTop + 7.4f);
                    m.Tube(MPole, bottom, topP, 0.16f, 0.11f, 6, true, 1f);
                    float trackC = side * 1.8f;
                    V3 armEnd = V3.FromXZ(p + left * (trackC - side * 0.4f), y + railTop + 6.6f);
                    V3 armStart = V3.FromXZ(mp, y + railTop + 6.6f);
                    m.Tube(MWire, armStart, armEnd, 0.05f, 0.05f, 4, false, 1f);
                    m.Tube(MWire, V3.FromXZ(mp, y + railTop + 5.6f), armEnd, 0.035f, 0.035f, 4, false, 1f);
                }
                if (mi + 1 >= masts.Count) continue;
                float s2 = masts[mi + 1];
                if (s2 - s > 80f) continue;
                path.Eval(s2, out V2 q, out V2 dir2, out float y2);
                path.Eval((s + s2) * 0.5f, out V2 mid, out V2 dirM, out float yM);
                foreach (float c in tracks)
                {
                    V3 a = V3.FromXZ(p + dir.Perp * c, y + railTop + 5.5f);
                    V3 b = V3.FromXZ(q + dir2.Perp * c, y2 + railTop + 5.5f);
                    m.Tube(MWire, a, b, 0.012f, 0.012f, 4, false, 1f);
                    V3 ma = V3.FromXZ(p + dir.Perp * c, y + railTop + 6.6f);
                    V3 mm = V3.FromXZ(mid + dirM.Perp * c, yM + railTop + 6.2f);
                    V3 mb = V3.FromXZ(q + dir2.Perp * c, y2 + railTop + 6.6f);
                    m.Tube(MWire, ma, mm, 0.01f, 0.01f, 4, false, 1f);
                    m.Tube(MWire, mm, mb, 0.01f, 0.01f, 4, false, 1f);
                }
            }
        }

        // ------------------------------------------------------------------ plazas

        void MeshPlazas()
        {
            foreach (var g in _city.grounds)
            {
                if (g.material == GroundMaterial.Grass || g.polygon.Count < 3) continue;
                Mathx.PolygonBounds(g.polygon, out V2 mn, out V2 mx);
                V2 c = (mn + mx) * 0.5f;
                var ch = Chunk(ChunkGrid.KeyAt(c));
                if (g.material == GroundMaterial.Water)
                {
                    ch.surface.Polygon(MWater, g.polygon, _city.lakeLevel, true, TextureSynth.TileMeters(TexId.Water));
                    continue;
                }
                int mat;
                float tile;
                switch (g.material)
                {
                    case GroundMaterial.Cobblestone: mat = MCobble; tile = TextureSynth.TileMeters(TexId.Cobble); break;
                    case GroundMaterial.Pavers: mat = MPlazaPavers; tile = TextureSynth.TileMeters(TexId.Pavers); break;
                    case GroundMaterial.Gravel: mat = MGravel; tile = TextureSynth.TileMeters(TexId.Gravel); break;
                    default: mat = MConcrete; tile = TextureSynth.TileMeters(TexId.Concrete); break;
                }
                // The terrain was flattened to (height - 0.02) under the plaza; sit just above it.
                float y = _hf.Sample(c) + 0.02f + g.lift;
                ch.surface.Extrude(MCurb, g.polygon, y - 0.6f, y, true, mat, tile);
                if (g.polygon.Count == 4 && g.id != null && g.id.Contains("parking")) ParkingLines(ch.detail, g.polygon, y + MarkLift);
            }
        }

        static void ParkingLines(MeshData m, List<V2> poly, float y)
        {
            V2 o = poly[0];
            V2 ex = poly[1] - poly[0], ey = poly[3] - poly[0];
            float W = ex.Length, D = ey.Length;
            if (W < 10f || D < 12f) return;
            V2 ra = ex / W, fa = ey / D;
            V2 P(float u, float v) => o + ra * u + fa * v;
            var rows = new List<(float d0, float d1, bool doubleRow)>();
            float d = 3f;
            rows.Add((d, d + 5f, false));
            d += 5f;
            while (true)
            {
                d += 7f; // aisle
                if (d + 10f <= D - 3f) { rows.Add((d, d + 10f, true)); d += 10f; }
                else if (d + 5f <= D - 3f) { rows.Add((d, d + 5f, false)); break; }
                else break;
            }
            foreach (var (d0, d1, dbl) in rows)
            {
                for (float u = 4f; u <= W - 4f; u += 2.5f)
                    FlatSegment(m, MPaint, P(u, d0), P(u, d1), 0.12f, y);
                if (dbl) FlatSegment(m, MPaint, P(4f, (d0 + d1) * 0.5f), P(W - 4f, (d0 + d1) * 0.5f), 0.12f, y);
            }
        }
    }
}
