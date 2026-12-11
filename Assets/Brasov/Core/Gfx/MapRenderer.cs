using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Brasov.World;

namespace Brasov.Gfx
{
    /// <summary>
    /// Renders the city map used by the HUD minimap and the phone's map app: hill-shaded terrain, water, parks and
    /// plazas, roads by class with casings, the railway and building footprints. Labels and icons are drawn by the UI.
    /// Output is RGBA32 with rows bottom-up (row 0 is the southern edge), covering the whole world.
    /// </summary>
    public static class MapRenderer
    {
        static readonly ColorF CGrass = ColorF.FromHex("D2E5B8");
        static readonly ColorF CForest = ColorF.FromHex("A9CB8E");
        static readonly ColorF CRock = ColorF.FromHex("D6D1C7");
        static readonly ColorF CDirt = ColorF.FromHex("E2E0C2");
        static readonly ColorF CUrban = ColorF.FromHex("ECE8E0");
        static readonly ColorF CSnow = ColorF.FromHex("F8FAFC");
        static readonly ColorF CWater = ColorF.FromHex("A7CBEA");
        static readonly ColorF CWaterEdge = ColorF.FromHex("8DB6DC");
        static readonly ColorF CPark = ColorF.FromHex("C3E2A6");
        static readonly ColorF CPlaza = ColorF.FromHex("F4EADB");
        static readonly ColorF CParking = ColorF.FromHex("E2E0DC");
        static readonly ColorF CBuilding = ColorF.FromHex("DAD5CD");
        static readonly ColorF CBuildingOld = ColorF.FromHex("E3D3C0");
        static readonly ColorF CBuildingEdge = ColorF.FromHex("BDB6AB");
        static readonly ColorF CLandmark = ColorF.FromHex("D2B48C");
        static readonly ColorF CLandmarkEdge = ColorF.FromHex("A88A62");
        static readonly ColorF CCasing = ColorF.FromHex("BEB8AE");
        static readonly ColorF CRail = ColorF.FromHex("8F8B85");

        public static V2 WorldToUv(V2 p) => new V2((p.x - BrasovMap.MinX) / BrasovMap.Size, (p.y - BrasovMap.MinY) / BrasovMap.Size);
        public static V2 UvToWorld(V2 uv) => new V2(BrasovMap.MinX + uv.x * BrasovMap.Size, BrasovMap.MinY + uv.y * BrasovMap.Size);

        static ColorF RoadColor(RoadClass c)
        {
            switch (c)
            {
                case RoadClass.Highway: return ColorF.FromHex("F6C66E");
                case RoadClass.Boulevard: return ColorF.FromHex("FCE29B");
                case RoadClass.MountainRoad: return ColorF.FromHex("FFF4D6");
                case RoadClass.Pedestrian: return ColorF.FromHex("F3EDE3");
                case RoadClass.Runway: return ColorF.FromHex("BFBCB6");
                case RoadClass.Trail: return ColorF.FromHex("A3876A");
                default: return new ColorF(1f, 1f, 1f);
            }
        }

        static int DrawOrder(RoadClass c)
        {
            switch (c)
            {
                case RoadClass.Trail: return 0;
                case RoadClass.Narrow: return 1;
                case RoadClass.Alley: return 2;
                case RoadClass.Pedestrian: return 3;
                case RoadClass.OldTownStreet: return 4;
                case RoadClass.Street: return 5;
                case RoadClass.MountainRoad: return 6;
                case RoadClass.Boulevard: return 7;
                case RoadClass.Highway: return 8;
                case RoadClass.Runway: return 9;
                default: return 10;
            }
        }

        sealed class Canvas
        {
            public readonly int size;
            public readonly float px; // metres per pixel
            public readonly float[] c;

            public Canvas(int size)
            {
                this.size = size;
                px = BrasovMap.Size / size;
                c = new float[size * size * 3];
            }

            public float WX(int i) => BrasovMap.MinX + (i + 0.5f) * px;
            public float WY(int j) => BrasovMap.MinY + (j + 0.5f) * px;
            public int PI(float x) => (int)Math.Floor((x - BrasovMap.MinX) / px);
            public int PJ(float y) => (int)Math.Floor((y - BrasovMap.MinY) / px);

            public void Blend(int i, int j, ColorF col, float a)
            {
                if (a <= 0f || i < 0 || j < 0 || i >= size || j >= size) return;
                if (a > 1f) a = 1f;
                int o = (j * size + i) * 3;
                c[o] += (col.r - c[o]) * a;
                c[o + 1] += (col.g - c[o + 1]) * a;
                c[o + 2] += (col.b - c[o + 2]) * a;
            }

            /// <summary>Anti-aliased capsule from a to b with a half width in pixels.</summary>
            public void Segment(V2 a, V2 b, float halfPx, ColorF col)
            {
                float m = (halfPx + 1.5f) * px;
                int i0 = Math.Max(0, PI(Math.Min(a.x, b.x) - m)), i1 = Math.Min(size - 1, PI(Math.Max(a.x, b.x) + m));
                int j0 = Math.Max(0, PJ(Math.Min(a.y, b.y) - m)), j1 = Math.Min(size - 1, PJ(Math.Max(a.y, b.y) + m));
                for (int j = j0; j <= j1; j++)
                {
                    float y = WY(j);
                    for (int i = i0; i <= i1; i++)
                    {
                        float d = Mathx.DistancePointSegment(new V2(WX(i), y), a, b, out _) / px;
                        float cov = halfPx + 0.5f - d;
                        if (cov > 0f) Blend(i, j, col, cov);
                    }
                }
            }

            public void Polyline(IList<V2> pts, float halfPx, ColorF col)
            {
                for (int k = 0; k < pts.Count - 1; k++) Segment(pts[k], pts[k + 1], halfPx, col);
            }

            public void Polygon(IList<V2> poly, ColorF col, float alpha = 1f, float shrinkPx = 0f)
            {
                Mathx.PolygonBounds(poly, out V2 mn, out V2 mx);
                int i0 = Math.Max(0, PI(mn.x) - 1), i1 = Math.Min(size - 1, PI(mx.x) + 1);
                int j0 = Math.Max(0, PJ(mn.y) - 1), j1 = Math.Min(size - 1, PJ(mx.y) + 1);
                for (int j = j0; j <= j1; j++)
                {
                    float y = WY(j);
                    for (int i = i0; i <= i1; i++)
                    {
                        var p = new V2(WX(i), y);
                        float d = EdgeDistance(p, poly) / px;
                        bool inside = Mathx.PointInPolygon(p, poly);
                        float sd = inside ? -d : d;
                        float cov = 0.5f - (sd + shrinkPx);
                        if (cov > 0f) Blend(i, j, col, Math.Min(1f, cov) * alpha);
                    }
                }
            }

            public void Box(in Obb2 box, ColorF col, float shrinkPx = 0f)
            {
                float rad = box.BoundingRadius + 2f * px;
                int i0 = Math.Max(0, PI(box.center.x - rad)), i1 = Math.Min(size - 1, PI(box.center.x + rad));
                int j0 = Math.Max(0, PJ(box.center.y - rad)), j1 = Math.Min(size - 1, PJ(box.center.y + rad));
                for (int j = j0; j <= j1; j++)
                {
                    float y = WY(j);
                    for (int i = i0; i <= i1; i++)
                    {
                        V2 l = box.ToLocal(new V2(WX(i), y));
                        float d = Math.Max(Math.Abs(l.x) - box.hw, Math.Abs(l.y) - box.hd) / px;
                        float cov = 0.5f - (d + shrinkPx);
                        if (cov > 0f) Blend(i, j, col, cov);
                    }
                }
            }

            public void Disc(V2 center, float radius, ColorF col, float shrinkPx = 0f)
            {
                float rad = radius + 2f * px;
                int i0 = Math.Max(0, PI(center.x - rad)), i1 = Math.Min(size - 1, PI(center.x + rad));
                int j0 = Math.Max(0, PJ(center.y - rad)), j1 = Math.Min(size - 1, PJ(center.y + rad));
                for (int j = j0; j <= j1; j++)
                {
                    float y = WY(j);
                    for (int i = i0; i <= i1; i++)
                    {
                        float d = (V2.Distance(new V2(WX(i), y), center) - radius) / px;
                        float cov = 0.5f - (d + shrinkPx);
                        if (cov > 0f) Blend(i, j, col, cov);
                    }
                }
            }

            static float EdgeDistance(V2 p, IList<V2> poly)
            {
                float best = float.MaxValue;
                for (int k = 0; k < poly.Count; k++)
                {
                    float d = Mathx.DistancePointSegment(p, poly[k], poly[(k + 1) % poly.Count], out _);
                    if (d < best) best = d;
                }
                return best;
            }
        }

        /// <summary>
        /// Renders the map. <paramref name="snowAmount"/>/<paramref name="snowLineY"/> tint snowy ground white
        /// (pass 0 and float.MaxValue for a snow-free map).
        /// </summary>
        public static byte[] Render(CityLayout city, SplatMap splat, int size, float snowAmount = 0f, float snowLineY = float.MaxValue)
        {
            var cv = new Canvas(size);
            var hf = city.heights;
            var terrain = city.terrain;

            // Hill-shaded ground, light from the north-west.
            var light = new V3(-0.55f, 0.72f, 0.42f).Normalized;
            Parallel.For(0, size, j =>
            {
                float y = cv.WY(j);
                int sj = Mathx.Clamp((int)((y - BrasovMap.MinY) / splat.texel), 0, splat.res - 1);
                for (int i = 0; i < size; i++)
                {
                    float x = cv.WX(i);
                    int si = Mathx.Clamp((int)((x - BrasovMap.MinX) / splat.texel), 0, splat.res - 1);
                    float wg = splat.Weight(si, sj, GroundLayer.Grass), wf = splat.Weight(si, sj, GroundLayer.ForestFloor);
                    float wr = splat.Weight(si, sj, GroundLayer.Rock), wd = splat.Weight(si, sj, GroundLayer.Dirt);
                    float wu = splat.Weight(si, sj, GroundLayer.Urban);
                    float sum = Math.Max(1e-3f, wg + wf + wr + wd + wu);
                    var col = (CGrass * wg + CForest * wf + CRock * wr + CDirt * wd + CUrban * wu) * (1f / sum);
                    col = ColorF.Lerp(col, CUrban, Mathx.Clamp01(terrain.UrbanWeight(x, y) * 0.8f));
                    if (snowLineY < float.MaxValue || snowAmount > 0f)
                        col = ColorF.Lerp(col, CSnow, splat.SnowAt(x, y, snowAmount, snowLineY));
                    V3 n = hf.Normal(x, y);
                    float shade = Mathx.Clamp(1f + 0.85f * (V3.Dot(n, light) - light.y), 0.66f, 1.15f);
                    int o = (j * size + i) * 3;
                    cv.c[o] = col.r * shade;
                    cv.c[o + 1] = col.g * shade;
                    cv.c[o + 2] = col.b * shade;
                }
            });

            // Grounds: parks, plazas, parking and the lake.
            foreach (var g in city.grounds)
            {
                if (g.polygon.Count < 3) continue;
                switch (g.material)
                {
                    case GroundMaterial.Water:
                        cv.Polygon(g.polygon, CWaterEdge);
                        cv.Polygon(g.polygon, CWater, 1f, 1.2f);
                        break;
                    case GroundMaterial.Grass: cv.Polygon(g.polygon, CPark, 0.85f); break;
                    case GroundMaterial.Concrete: cv.Polygon(g.polygon, CParking); break;
                    default: cv.Polygon(g.polygon, CPlaza); break;
                }
            }

            // Roads: casings first, then fills from minor to major so main roads sit on top.
            var order = new List<RoadPath>(city.roads);
            order.Sort((a, b) => DrawOrder(a.cls).CompareTo(DrawOrder(b.cls)));
            float px = cv.px;
            foreach (var r in order)
            {
                if (r.cls == RoadClass.Rail || r.cls == RoadClass.Trail) continue;
                float half = Math.Max(0.55f, (r.halfWidth + r.sidewalk * 0.5f) / px);
                cv.Polyline(r.pts, half + 0.8f, CCasing);
            }
            foreach (var r in order)
            {
                if (r.cls == RoadClass.Rail) continue;
                if (r.cls == RoadClass.Trail)
                {
                    foreach (var dash in Dashes(r.pts, 9f, 6f)) cv.Polyline(dash, 0.6f, RoadColor(r.cls));
                    continue;
                }
                float half = Math.Max(0.55f, (r.halfWidth + r.sidewalk * 0.5f) / px);
                cv.Polyline(r.pts, half, RoadColor(r.cls));
            }
            foreach (var r in city.roads)
            {
                if (r.cls != RoadClass.Rail) continue;
                cv.Polyline(r.pts, Math.Max(1.1f, r.halfWidth / px), CRail);
                foreach (var dash in Dashes(r.pts, 14f, 14f)) cv.Polyline(dash, Math.Max(0.45f, r.halfWidth * 0.4f / px), new ColorF(1f, 1f, 1f));
            }

            // Buildings with a thin outline; old town houses are warmer.
            foreach (var b in city.buildings)
            {
                bool old = b.style == BuildingStyle.SaxonHouse || b.style == BuildingStyle.BaroqueHouse || b.style == BuildingStyle.ScheiHouse;
                cv.Box(b.box, CBuildingEdge);
                cv.Box(b.box, old ? CBuildingOld : CBuilding, 0.9f);
            }
            foreach (var l in BrasovMap.Landmarks)
            {
                if (!LandmarkMesher.HasGeometry(l.type)) continue;
                float rad = LandmarkMesher.FootprintRadius(l.type) * 0.55f;
                if (rad <= 1f) continue;
                cv.Disc(l.position, rad, CLandmarkEdge);
                cv.Disc(l.position, rad, CLandmark, 1f);
            }

            var rgba = new byte[size * size * 4];
            for (int k = 0, o = 0; k < size * size; k++, o += 4)
            {
                rgba[o] = ToByte(cv.c[k * 3]);
                rgba[o + 1] = ToByte(cv.c[k * 3 + 1]);
                rgba[o + 2] = ToByte(cv.c[k * 3 + 2]);
                rgba[o + 3] = 255;
            }
            return rgba;
        }

        static byte ToByte(float v) => (byte)Math.Round(Mathx.Clamp01(v) * 255f);

        /// <summary>Cuts a polyline into dashes of the given length separated by gaps.</summary>
        static List<List<V2>> Dashes(IList<V2> pts, float dash, float gap)
        {
            var result = new List<List<V2>>();
            float cycle = dash + gap, s = 0f;
            List<V2> cur = null;
            for (int k = 0; k < pts.Count - 1; k++)
            {
                V2 a = pts[k], b = pts[k + 1];
                float len = V2.Distance(a, b);
                if (len < 1e-4f) continue;
                float t = 0f;
                while (t < len)
                {
                    float phase = (s + t) % cycle;
                    bool on = phase < dash;
                    float next = on ? dash - phase : cycle - phase;
                    float t2 = Math.Min(len, t + next);
                    V2 pa = V2.Lerp(a, b, t / len), pb = V2.Lerp(a, b, t2 / len);
                    if (on)
                    {
                        if (cur == null) { cur = new List<V2> { pa }; result.Add(cur); }
                        cur.Add(pb);
                    }
                    else cur = null;
                    t = t2 + 1e-4f;
                }
                s += len;
            }
            return result;
        }
    }
}
