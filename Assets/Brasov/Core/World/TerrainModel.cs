using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Brasov.World
{
    /// <summary>
    /// Analytic height model of Brașov's geography: Tâmpa's cliff over the old town, the hills around
    /// the city, the Postăvarul massif in the south with the Poiana Brașov plateau, and the flat Bârsa
    /// plain to the north. City districts are gently flattened. All functions are thread safe.
    /// </summary>
    public sealed class TerrainModel
    {
        readonly Noise _n1, _n2, _n3;
        readonly float[] _smooth;
        readonly List<HillDef> _hills;
        readonly float[] _urban;
        readonly float[] _roadRef;
        public const int UrbanRes = 448;
        public const int RoadRefRes = 896;

        public static readonly List<V2[]> SkiSlopes = new List<V2[]>
        {
            new[] { new V2(-1460, -3540), new V2(-1320, -3780), new V2(-1180, -3930) },
            new[] { new V2(-1360, -3410), new V2(-1210, -3650), new V2(-1120, -3900) },
            new[] { new V2(-1660, -3590), new V2(-1460, -3790), new V2(-1220, -3960) },
        };

        public TerrainModel(int seed)
        {
            _n1 = new Noise(seed);
            _n2 = new Noise(seed * 31 + 7);
            _n3 = new Noise(seed * 131 + 3);
            _hills = BrasovMap.Hills;
            _urban = new float[UrbanRes * UrbanRes];
            BuildUrbanGrid();
            _smooth = new float[UrbanRes * UrbanRes];
            BuildSmoothGrid();
            _roadRef = new float[RoadRefRes * RoadRefRes];
            BuildRoadReference();
        }

        // ------------------------------------------------------------------ urban weight

        static float StyleWeight(DistrictStyle s)
        {
            switch (s)
            {
                case DistrictStyle.OldTown:
                case DistrictStyle.NewCenter:
                case DistrictStyle.Blocks:
                case DistrictStyle.ModernResidential:
                case DistrictStyle.Industrial:
                case DistrictStyle.Airport: return 1f;
                case DistrictStyle.Suburban: return 0.8f;
                case DistrictStyle.Resort: return 0.5f;
                case DistrictStyle.Schei: return 0.45f;
                default: return 0f;
            }
        }

        void BuildUrbanGrid()
        {
            var districts = BrasovMap.Districts;
            float cell = BrasovMap.Size / UrbanRes;
            Parallel.For(0, UrbanRes, j =>
            {
                for (int i = 0; i < UrbanRes; i++)
                {
                    var p = new V2(BrasovMap.MinX + (i + 0.5f) * cell, BrasovMap.MinY + (j + 0.5f) * cell);
                    float w = 0;
                    foreach (var d in districts)
                    {
                        float sw = StyleWeight(d.style);
                        if (sw <= w) continue;
                        float sd = Mathx.SignedDistanceToPolygon(p, d.polygon);
                        float k = sw * Mathx.SmoothStep(130f, -40f, sd);
                        if (k > w) w = k;
                    }
                    _urban[j * UrbanRes + i] = w;
                }
            });
        }

        public float UrbanWeight(float x, float y) => SampleGrid(_urban, UrbanRes, x, y);

        /// <summary>
        /// Natural height blurred over a few hundred metres: districts are flattened toward this, so a town on a
        /// plateau or in a valley stays where it is instead of being pulled down to the plain.
        /// </summary>
        void BuildSmoothGrid()
        {
            float cell = BrasovMap.Size / UrbanRes;
            var raw = new float[UrbanRes * UrbanRes];
            Parallel.For(0, UrbanRes, j =>
            {
                for (int i = 0; i < UrbanRes; i++)
                    raw[j * UrbanRes + i] = NaturalHeight(BrasovMap.MinX + (i + 0.5f) * cell, BrasovMap.MinY + (j + 0.5f) * cell);
            });
            var tmp = new float[UrbanRes * UrbanRes];
            BoxBlur(raw, tmp, UrbanRes, 6);
            BoxBlur(tmp, _smooth, UrbanRes, 6);
        }

        public float SmoothHeight(float x, float y) => SampleGrid(_smooth, UrbanRes, x, y);

        static float SampleGrid(float[] g, int res, float x, float y)
        {
            float cell = BrasovMap.Size / res;
            float fx = (x - BrasovMap.MinX) / cell - 0.5f, fy = (y - BrasovMap.MinY) / cell - 0.5f;
            int x0 = Mathx.Clamp((int)Math.Floor(fx), 0, res - 1), y0 = Mathx.Clamp((int)Math.Floor(fy), 0, res - 1);
            int x1 = Math.Min(x0 + 1, res - 1), y1 = Math.Min(y0 + 1, res - 1);
            float tx = Mathx.Clamp01(fx - x0), ty = Mathx.Clamp01(fy - y0);
            float a = g[y0 * res + x0], b = g[y0 * res + x1], c = g[y1 * res + x0], d = g[y1 * res + x1];
            return Mathx.Lerp(Mathx.Lerp(a, b, tx), Mathx.Lerp(c, d, tx), ty);
        }

        // ------------------------------------------------------------------ heights

        /// <summary>The low plain with its gentle undulations and northward slope.</summary>
        public float PlainHeight(float x, float y)
        {
            float h = 2f + _n1.Fbm(x / 900f, y / 900f, 3) * 6f;
            h -= Mathx.Clamp(y, -600f, 3072f) * 0.0095f;
            h -= Math.Max(0f, -x - 1100f) * 0.006f;
            return h;
        }

        float HillsHeight(float x, float y)
        {
            float sum = 0;
            var p = new V2(x, y);
            foreach (var hill in _hills)
            {
                V2 d = p - hill.center;
                if (Math.Abs(d.x) > hill.radiusAlong * 1.8f && Math.Abs(d.y) > hill.radiusAlong * 1.8f) continue;
                V2 ax = V2.FromHeading(hill.axis);
                V2 ac = new V2(ax.y, -ax.x);
                float a = V2.Dot(d, ax) / hill.radiusAlong;
                float c = V2.Dot(d, ac) / hill.radiusAcross;
                float r = Mathx.Sqrt(a * a + c * c);
                if (!float.IsNaN(hill.steepSide))
                {
                    float s = V2.Dot(d.Normalized, V2.FromHeading(hill.steepSide));
                    r *= 1f + 0.38f * Math.Max(0f, s);
                }
                if (r > 1.75f) continue;
                float bell = Mathx.Exp(-r * r * 2.1f) * (1f - Mathx.SmoothStep(1.25f, 1.75f, r));
                float rough = 0.82f + 0.36f * _n2.Ridged(x / 330f, y / 330f, 3);
                sum += hill.height * bell * rough;
            }
            return sum;
        }

        float MassifHeight(float x, float y)
        {
            float d = BrasovMap.MountainFront(x) - y;
            if (d < -220f) return 0f;
            float m = 470f * Mathx.SmoothStep(-120f, 1500f, d) + 690f * Mathx.SmoothStep(1650f, 2700f, d);
            float ridged = _n3.Ridged(x / 620f, y / 620f, 4);
            m += (ridged - 0.45f) * 150f * Mathx.SmoothStep(0f, 650f, d);
            m += _n1.Fbm(x / 260f, y / 260f, 3) * 25f * Mathx.SmoothStep(-50f, 300f, d);
            return Math.Max(0f, m);
        }

        public float NaturalHeight(float x, float y)
        {
            float plain = PlainHeight(x, y);
            float h = plain + HillsHeight(x, y) + MassifHeight(x, y);
            // Poiana Brașov plateau.
            float dp = V2.Distance(new V2(x, y), BrasovMap.PoianaCenter);
            if (dp < BrasovMap.PoianaRadius * 1.25f)
            {
                float w = 1f - Mathx.SmoothStep(BrasovMap.PoianaRadius * 0.55f, BrasovMap.PoianaRadius * 1.2f, dp);
                float plateau = BrasovMap.PoianaHeight + _n2.Fbm(x / 300f, y / 300f, 2) * 6f;
                h = Mathx.Lerp(h, plateau, w);
            }
            return h;
        }

        /// <summary>Natural height with city districts flattened.</summary>
        public float BaseHeight(float x, float y)
        {
            float natural = NaturalHeight(x, y);
            float w = UrbanWeight(x, y);
            if (w <= 0.001f) return natural;
            float smooth = SmoothHeight(x, y);
            float target = smooth + (natural - smooth) * 0.18f;
            return Mathx.Lerp(natural, target, w);
        }

        // ------------------------------------------------------------------ road reference

        void BuildRoadReference()
        {
            int res = RoadRefRes;
            float cell = BrasovMap.Size / res;
            var raw = new float[res * res];
            Parallel.For(0, res, j =>
            {
                for (int i = 0; i < res; i++)
                    raw[j * res + i] = BaseHeight(BrasovMap.MinX + (i + 0.5f) * cell, BrasovMap.MinY + (j + 0.5f) * cell);
            });
            var tmp = new float[res * res];
            BoxBlur(raw, tmp, res, 5);
            BoxBlur(tmp, _roadRef, res, 5);
        }

        static void BoxBlur(float[] src, float[] dst, int res, int radius)
        {
            var mid = new float[res * res];
            Parallel.For(0, res, j =>
            {
                for (int i = 0; i < res; i++)
                {
                    float s = 0; int n = 0;
                    for (int k = -radius; k <= radius; k++)
                    {
                        int ii = i + k;
                        if (ii < 0 || ii >= res) continue;
                        s += src[j * res + ii]; n++;
                    }
                    mid[j * res + i] = s / n;
                }
            });
            Parallel.For(0, res, j =>
            {
                for (int i = 0; i < res; i++)
                {
                    float s = 0; int n = 0;
                    for (int k = -radius; k <= radius; k++)
                    {
                        int jj = j + k;
                        if (jj < 0 || jj >= res) continue;
                        s += mid[jj * res + i]; n++;
                    }
                    dst[j * res + i] = s / n;
                }
            });
        }

        /// <summary>Smoothed height used for road surfaces (so crossing roads always agree).</summary>
        public float RoadReferenceHeight(float x, float y) => SampleGrid(_roadRef, RoadRefRes, x, y);

        public void ComputeRoadHeights(RoadPath road)
        {
            int n = road.pts.Count;
            road.heights = new float[n];
            if (road.cls == RoadClass.Runway)
            {
                float avg = 0;
                for (int i = 0; i < n; i++) avg += RoadReferenceHeight(road.pts[i].x, road.pts[i].y);
                avg /= Math.Max(1, n);
                for (int i = 0; i < n; i++) road.heights[i] = avg;
                return;
            }
            for (int i = 0; i < n; i++)
            {
                var p = road.pts[i];
                road.heights[i] = road.cls == RoadClass.Trail ? BaseHeight(p.x, p.y) : RoadReferenceHeight(p.x, p.y);
            }
            if (road.cls == RoadClass.Rail)
            {
                // Railways need very gentle gradients: heavy smoothing along the line.
                var tmp = (float[])road.heights.Clone();
                for (int i = 0; i < n; i++)
                {
                    float s = 0; int c = 0;
                    for (int k = -12; k <= 12; k++) { int ii = i + k; if (ii < 0 || ii >= n) continue; s += tmp[ii]; c++; }
                    road.heights[i] = s / c;
                }
            }
        }

        // ------------------------------------------------------------------ vegetation

        public float ForestDensity(float x, float y, float height)
        {
            var p = new V2(x, y);
            float f = 0;
            foreach (var hill in _hills)
            {
                V2 d = p - hill.center;
                V2 ax = V2.FromHeading(hill.axis);
                V2 ac = new V2(ax.y, -ax.x);
                float a = V2.Dot(d, ax) / hill.radiusAlong, c = V2.Dot(d, ac) / hill.radiusAcross;
                float r = Mathx.Sqrt(a * a + c * c);
                if (r < 1.2f) f = Math.Max(f, hill.forest * Mathx.SmoothStep(1.2f, 0.75f, r));
            }
            float front = BrasovMap.MountainFront(x) - y;
            f = Math.Max(f, Mathx.SmoothStep(-60f, 140f, front));

            // Tree line around 1700 m above sea level.
            f *= 1f - Mathx.SmoothStep(1060f, 1180f, height);

            // Poiana: open meadows in the middle of the plateau.
            float dp = V2.Distance(p, BrasovMap.PoianaCenter);
            if (dp < BrasovMap.PoianaRadius) f *= Mathx.SmoothStep(BrasovMap.PoianaRadius * 0.35f, BrasovMap.PoianaRadius * 0.95f, dp);

            // Ski slopes are cleared.
            foreach (var s in SkiSlopes)
            {
                for (int i = 1; i < s.Length; i++)
                {
                    float ds = Mathx.DistancePointSegment(p, s[i - 1], s[i], out _);
                    if (ds < 45f) f *= Mathx.SmoothStep(22f, 45f, ds);
                }
            }

            // Patchy edges.
            float patch = 0.72f + 0.55f * _n2.Fbm(x / 180f, y / 180f, 3);
            f *= Mathx.Clamp01(patch);
            f *= 1f - Mathx.Clamp01(UrbanWeight(x, y) * 1.3f);
            return Mathx.Clamp01(f);
        }

        /// <summary>Agricultural strip pattern for the plain (0..1 index for crop type).</summary>
        public float FieldPattern(float x, float y)
        {
            float stripe = (float)Math.Floor((x * 0.8f + y * 0.6f) / 38f);
            return Rng.Hash01((int)stripe, (int)Math.Floor((y * 0.8f - x * 0.6f) / 260f), 77);
        }
    }

    /// <summary>
    /// Baked height map covering the whole world, sampled bilinearly. Row-major: index = j * Res + i,
    /// i along x (east), j along y (north).
    /// </summary>
    public sealed class HeightField
    {
        public readonly int Res;
        public readonly float[] H;
        public readonly float Step;

        public HeightField(int res)
        {
            Res = res;
            H = new float[res * res];
            Step = BrasovMap.Size / (res - 1);
        }

        public float X(int i) => BrasovMap.MinX + i * Step;
        public float Y(int j) => BrasovMap.MinY + j * Step;

        public float Sample(float x, float y)
        {
            float fx = (x - BrasovMap.MinX) / Step, fy = (y - BrasovMap.MinY) / Step;
            int x0 = Mathx.Clamp((int)Math.Floor(fx), 0, Res - 2), y0 = Mathx.Clamp((int)Math.Floor(fy), 0, Res - 2);
            float tx = Mathx.Clamp01(fx - x0), ty = Mathx.Clamp01(fy - y0);
            float a = H[y0 * Res + x0], b = H[y0 * Res + x0 + 1], c = H[(y0 + 1) * Res + x0], d = H[(y0 + 1) * Res + x0 + 1];
            return Mathx.Lerp(Mathx.Lerp(a, b, tx), Mathx.Lerp(c, d, tx), ty);
        }

        public float Sample(V2 p) => Sample(p.x, p.y);

        /// <summary>Approximate slope as rise over run (0 = flat, 1 = 45°).</summary>
        public float Slope(float x, float y)
        {
            float e = Step;
            float dx = (Sample(x + e, y) - Sample(x - e, y)) / (2 * e);
            float dy = (Sample(x, y + e) - Sample(x, y - e)) / (2 * e);
            return Mathx.Sqrt(dx * dx + dy * dy);
        }

        public V3 Normal(float x, float y)
        {
            float e = Step;
            float dx = Sample(x + e, y) - Sample(x - e, y);
            float dy = Sample(x, y + e) - Sample(x, y - e);
            return new V3(-dx, 2 * e, -dy).Normalized;
        }

        public void MinMax(out float min, out float max)
        {
            min = float.MaxValue; max = float.MinValue;
            foreach (float v in H) { if (v < min) min = v; if (v > max) max = v; }
        }

        /// <summary>Fills the map from the terrain model and carves roads and the lake into it.</summary>
        public void Bake(TerrainModel model, IList<RoadPath> roads)
        {
            int res = Res;
            Parallel.For(0, res, j =>
            {
                float y = Y(j);
                for (int i = 0; i < res; i++) H[j * res + i] = model.BaseHeight(X(i), y);
            });
            CarveRoads(roads);
            CarveLake();
        }

        sealed class SegRef { public RoadPath road; public int k; }

        /// <summary>
        /// Flat band kept beside roads and plazas before blending into the natural ground. It grows with the
        /// grid step so that no terrain triangle touching a road or plaza is lifted above its surface.
        /// </summary>
        public float FlatMargin => Math.Max(0.8f, Step * 1.45f);

        /// <summary>Trails are draped over the ground instead, so they keep a narrow carve.</summary>
        float RoadFlat(RoadClass c) => c == RoadClass.Trail ? 0.8f : FlatMargin;

        void CarveRoads(IList<RoadPath> roads)
        {
            const float cell = 32f;
            int gw = (int)Math.Ceiling(BrasovMap.Size / cell) + 1;
            var grid = new List<SegRef>[gw * gw];
            foreach (var r in roads)
            {
                if (r.heights == null || r.pts.Count < 2) continue;
                float reach = r.OuterHalfWidth + RoadFlat(r.cls) + Shoulder(r.cls);
                for (int k = 0; k < r.pts.Count - 1; k++)
                {
                    V2 a = r.pts[k], b = r.pts[k + 1];
                    int x0 = (int)((Math.Min(a.x, b.x) - reach - BrasovMap.MinX) / cell), x1 = (int)((Math.Max(a.x, b.x) + reach - BrasovMap.MinX) / cell);
                    int y0 = (int)((Math.Min(a.y, b.y) - reach - BrasovMap.MinY) / cell), y1 = (int)((Math.Max(a.y, b.y) + reach - BrasovMap.MinY) / cell);
                    for (int gy = Math.Max(0, y0); gy <= Math.Min(gw - 1, y1); gy++)
                        for (int gx = Math.Max(0, x0); gx <= Math.Min(gw - 1, x1); gx++)
                        {
                            ref var list = ref grid[gy * gw + gx];
                            if (list == null) list = new List<SegRef>(4);
                            list.Add(new SegRef { road = r, k = k });
                        }
                }
            }

            int res = Res;
            Parallel.For(0, res, j =>
            {
                float y = Y(j);
                for (int i = 0; i < res; i++)
                {
                    float x = X(i);
                    int gx = (int)((x - BrasovMap.MinX) / cell), gy = (int)((y - BrasovMap.MinY) / cell);
                    if (gx < 0 || gy < 0 || gx >= gw || gy >= gw) continue;
                    var list = grid[gy * gw + gx];
                    if (list == null) continue;
                    float bestW = 0, bestH = 0, bestD = float.MaxValue;
                    var p = new V2(x, y);
                    foreach (var s in list)
                    {
                        var r = s.road;
                        float d = Mathx.DistancePointSegment(p, r.pts[s.k], r.pts[s.k + 1], out float t);
                        float inner = r.OuterHalfWidth + RoadFlat(r.cls);
                        float outer = inner + Shoulder(r.cls);
                        if (d > outer) continue;
                        float w = d <= inner ? 1f : 1f - Mathx.SmoothStep(inner, outer, d);
                        float rh = Mathx.Lerp(r.heights[s.k], r.heights[s.k + 1], t) - 0.06f;
                        if (w > bestW + 1e-4f || (Math.Abs(w - bestW) < 1e-4f && d < bestD))
                        {
                            bestW = w; bestH = rh; bestD = d;
                        }
                    }
                    if (bestW > 0)
                    {
                        int idx = j * res + i;
                        H[idx] = Mathx.Lerp(H[idx], bestH, bestW);
                    }
                }
            });
        }

        static float Shoulder(RoadClass c)
        {
            switch (c)
            {
                case RoadClass.Trail: return 2.5f;
                case RoadClass.Narrow: return 1.5f;
                case RoadClass.Runway: return 30f;
                case RoadClass.Rail: return 8f;
                case RoadClass.MountainRoad: return 9f;
                case RoadClass.Boulevard: return 12f;
                default: return 8f;
            }
        }

        void CarveLake()
        {
            V2 c = BrasovMap.LakeNoua;
            float r = BrasovMap.LakeRadius;
            int res = Res;
            int i0 = Math.Max(0, (int)((c.x - r * 1.6f - BrasovMap.MinX) / Step)), i1 = Math.Min(res - 1, (int)((c.x + r * 1.6f - BrasovMap.MinX) / Step) + 1);
            int j0 = Math.Max(0, (int)((c.y - r * 1.6f - BrasovMap.MinY) / Step)), j1 = Math.Min(res - 1, (int)((c.y + r * 1.6f - BrasovMap.MinY) / Step) + 1);
            float rim = Sample(c.x + r * 1.5f, c.y);
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    float d = V2.Distance(new V2(X(i), Y(j)), c) / r;
                    if (d > 1.5f) continue;
                    float depth = Mathx.Lerp(-3.5f, 0f, Mathx.SmoothStep(0.55f, 1.05f, d));
                    float target = rim - 0.8f + depth;
                    float w = 1f - Mathx.SmoothStep(1.05f, 1.5f, d);
                    int idx = j * res + i;
                    H[idx] = Mathx.Lerp(H[idx], Math.Min(H[idx], target), w);
                }
        }

        public float LakeWaterLevel() => Sample(BrasovMap.LakeNoua.x + BrasovMap.LakeRadius * 1.5f, BrasovMap.LakeNoua.y) - 1.1f;

        /// <summary>Lowers the terrain under a building footprint so floors never intersect the ground.</summary>
        public void CarveFootprint(in Obb2 box, float floorY, float margin)
        {
            var big = box.Expanded(margin);
            float rad = big.BoundingRadius;
            int i0 = Math.Max(0, (int)((box.center.x - rad - BrasovMap.MinX) / Step)), i1 = Math.Min(Res - 1, (int)((box.center.x + rad - BrasovMap.MinX) / Step) + 1);
            int j0 = Math.Max(0, (int)((box.center.y - rad - BrasovMap.MinY) / Step)), j1 = Math.Min(Res - 1, (int)((box.center.y + rad - BrasovMap.MinY) / Step) + 1);
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    var p = new V2(X(i), Y(j));
                    if (!big.Contains(p)) continue;
                    int idx = j * Res + i;
                    if (H[idx] > floorY - 0.12f) H[idx] = floorY - 0.12f;
                }
        }

        /// <summary>How strongly <see cref="FlattenObb"/> pulls a point to the flat height (1 inside, 0 far away).</summary>
        public float FlattenWeight(in Obb2 box, V2 p, float blend)
        {
            float flat = FlatMargin;
            var local = box.ToLocal(p);
            float dx = Math.Max(0f, Math.Abs(local.x) - box.hw), dy = Math.Max(0f, Math.Abs(local.y) - box.hd);
            float d = Mathx.Sqrt(dx * dx + dy * dy);
            if (d <= flat) return 1f;
            if (d >= flat + blend || blend <= 0f) return 0f;
            return 1f - Mathx.SmoothStep(flat, flat + blend, d);
        }

        /// <summary>Flattens an area to a given height (used for plazas and landmark plinths).</summary>
        public void FlattenObb(in Obb2 box, float y, float blend)
        {
            float flat = FlatMargin;
            var big = box.Expanded(blend + flat);
            float rad = big.BoundingRadius;
            int i0 = Math.Max(0, (int)((box.center.x - rad - BrasovMap.MinX) / Step)), i1 = Math.Min(Res - 1, (int)((box.center.x + rad - BrasovMap.MinX) / Step) + 1);
            int j0 = Math.Max(0, (int)((box.center.y - rad - BrasovMap.MinY) / Step)), j1 = Math.Min(Res - 1, (int)((box.center.y + rad - BrasovMap.MinY) / Step) + 1);
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    float w = FlattenWeight(box, new V2(X(i), Y(j)), blend);
                    if (w <= 0f) continue;
                    int idx = j * Res + i;
                    H[idx] = Mathx.Lerp(H[idx], y, w);
                }
        }
    }
}
