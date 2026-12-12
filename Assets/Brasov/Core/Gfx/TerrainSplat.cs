using System;
using System.Threading.Tasks;
using Brasov.World;

namespace Brasov.Gfx
{
    /// <summary>Ground textures blended on the terrain.</summary>
    public enum GroundLayer
    {
        Grass = 0,
        ForestFloor = 1,
        Rock = 2,
        Dirt = 3,
        /// <summary>Worn urban ground between blocks: packed earth, gravel and tired grass.</summary>
        Urban = 4,
        Snow = 5,
    }

    /// <summary>
    /// Terrain texture weights for the whole map. The snow-free weights are computed once; snow is applied when
    /// a terrain tile is filled, so a change in the weather only needs a cheap refill.
    /// </summary>
    public sealed class SplatMap
    {
        public const int Layers = 6;

        /// <summary>Texels per side for the whole map.</summary>
        public readonly int res;
        /// <summary>Metres per texel.</summary>
        public readonly float texel;
        readonly byte[] _w;
        readonly byte[] _snowMask;
        /// <summary>Where grass grows (0..255): meadows and verges, never on roads, paving, water or under buildings.</summary>
        readonly byte[] _grass;
        readonly HeightField _hf;

        SplatMap(int res, HeightField hf)
        {
            this.res = res;
            texel = BrasovMap.Size / res;
            _hf = hf;
            _w = new byte[res * res * Layers];
            _snowMask = new byte[res * res];
            _grass = new byte[res * res];
        }

        public static TexId LayerTexture(GroundLayer l)
        {
            switch (l)
            {
                case GroundLayer.Grass: return TexId.Grass;
                case GroundLayer.ForestFloor: return TexId.ForestFloor;
                case GroundLayer.Rock: return TexId.Rock;
                case GroundLayer.Dirt: return TexId.Dirt;
                case GroundLayer.Urban: return TexId.Gravel;
                default: return TexId.Snow;
            }
        }

        /// <summary>Flat colour of each layer, used by the minimap and distant terrain.</summary>
        public static ColorF LayerColor(GroundLayer l)
        {
            switch (l)
            {
                case GroundLayer.Grass: return ColorF.FromHex("7E9A55");
                case GroundLayer.ForestFloor: return ColorF.FromHex("4E5A34");
                case GroundLayer.Rock: return ColorF.FromHex("8C877E");
                case GroundLayer.Dirt: return ColorF.FromHex("7A6248");
                case GroundLayer.Urban: return ColorF.FromHex("8E8A74");
                default: return ColorF.FromHex("EEF2F6");
            }
        }

        public float X(int i) => BrasovMap.MinX + (i + 0.5f) * texel;
        public float Y(int j) => BrasovMap.MinY + (j + 0.5f) * texel;

        /// <summary>Computes the snow-free weights. Takes roughly a second at 2048; safe on a worker thread.</summary>
        public static SplatMap Build(CityLayout city, int res)
        {
            var sm = new SplatMap(res, city.heights);
            var terrain = city.terrain;
            var hf = city.heights;
            var noise = new Noise(city.seed * 13 + 5);
            float[] road = RoadDistance(city, res, sm.texel);
            var parks = city.grounds.FindAll(g => g.material == GroundMaterial.Grass);
            V2 lake = BrasovMap.LakeNoua;
            float lakeR = BrasovMap.LakeRadius;

            Parallel.For(0, res, j =>
            {
                float y = sm.Y(j);
                var w = new float[Layers];
                for (int i = 0; i < res; i++)
                {
                    float x = sm.X(i);
                    float h = hf.Sample(x, y);
                    float slope = hf.Slope(x, y);
                    float urban = terrain.UrbanWeight(x, y);
                    float forest = terrain.ForestDensity(x, y, h);
                    float n1 = noise.Fbm(x / 45f, y / 45f, 3);
                    float n2 = noise.Fbm(x / 11f + 17f, y / 11f - 5f, 2);
                    var p = new V2(x, y);

                    for (int k = 0; k < Layers; k++) w[k] = 0f;
                    w[(int)GroundLayer.Grass] = 1f;

                    // Farmland on the plain north of the city: ploughed strips between meadows.
                    float plain = (1f - urban) * (1f - forest) * (1f - Mathx.SmoothStep(60f, 160f, h)) * (1f - Mathx.SmoothStep(0.12f, 0.25f, slope));
                    float field = terrain.FieldPattern(x, y);
                    float plough = field < 0.3f ? 0.9f : field < 0.42f ? 0.45f : 0f;
                    Over(w, GroundLayer.Dirt, plain * plough);

                    // Patches of bare earth in meadows, more on the steeper bits.
                    Over(w, GroundLayer.Dirt, Mathx.Clamp01((n2 - 0.25f) * 1.6f) * 0.5f * (1f - urban));

                    // Urban ground between the blocks, but parks stay green.
                    float urb = urban * Mathx.Clamp01(0.55f + 0.6f * n1);
                    foreach (var g in parks)
                        if (Mathx.PointInPolygon(p, g.polygon)) { urb *= 0.15f; break; }
                    Over(w, GroundLayer.Urban, urb * 0.85f);

                    // Verges: trodden earth along roads and paths.
                    float rd = road[j * res + i];
                    Over(w, GroundLayer.Dirt, (1f - Mathx.SmoothStep(0.3f, 4f, rd)) * 0.6f);

                    // Lake shore.
                    float dl = V2.Distance(p, lake) / lakeR;
                    if (dl < 1.3f) Over(w, GroundLayer.Dirt, 1f - Mathx.SmoothStep(0.95f, 1.3f, dl));

                    // Forest floor under the trees.
                    Over(w, GroundLayer.ForestFloor, Mathx.Clamp01(forest * 1.15f));

                    // Rock on steep slopes and on the bare summits.
                    float rock = Mathx.SmoothStep(0.62f, 1.05f, slope + n1 * 0.12f);
                    rock = Math.Max(rock, Mathx.SmoothStep(1180f, 1330f, h + n1 * 40f) * 0.7f);
                    Over(w, GroundLayer.Rock, rock);

                    int o = (j * res + i) * Layers;
                    for (int k = 0; k < Layers; k++) sm._w[o + k] = (byte)Math.Round(Mathx.Clamp01(w[k]) * 255f);

                    // Grass blades: on grassy ground, off roads and their verges, thin under trees, none on steep slopes.
                    float grass = w[(int)GroundLayer.Grass] + w[(int)GroundLayer.Urban] * 0.25f;
                    grass *= Mathx.SmoothStep(0.8f, 2.4f, rd);
                    grass *= 1f - Mathx.SmoothStep(0.45f, 0.8f, slope);
                    grass *= 1f - forest * 0.55f;
                    grass *= 0.75f + 0.25f * Mathx.Clamp01(n2 + 0.5f);
                    if (dl < 1.05f) grass = 0f;
                    sm._grass[j * res + i] = (byte)Math.Round(Mathx.Clamp01(grass) * 255f);

                    // Snow settles on flat ground, less under dense trees, none on steep rock.
                    float snow = (1f - Mathx.SmoothStep(0.7f, 1.2f, slope)) * (1f - 0.45f * forest);
                    sm._snowMask[j * res + i] = (byte)Math.Round(Mathx.Clamp01(snow) * 255f);
                }
            });
            sm.ClearGrass(city);
            return sm;
        }

        /// <summary>No grass on paved squares, water and building footprints.</summary>
        void ClearGrass(CityLayout city)
        {
            foreach (var g in city.grounds)
            {
                if (g.material == GroundMaterial.Grass || g.polygon == null || g.polygon.Count < 3) continue;
                float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                foreach (var v in g.polygon) { x0 = Math.Min(x0, v.x); y0 = Math.Min(y0, v.y); x1 = Math.Max(x1, v.x); y1 = Math.Max(y1, v.y); }
                ForTexels(x0 - 1f, y0 - 1f, x1 + 1f, y1 + 1f, (i, j, p) => { if (Mathx.PointInPolygon(p, g.polygon)) _grass[j * res + i] = 0; });
            }
            foreach (var b in city.buildings)
            {
                var box = b.box.Expanded(0.6f);
                float r = box.BoundingRadius;
                ForTexels(box.center.x - r, box.center.y - r, box.center.x + r, box.center.y + r, (i, j, p) => { if (box.Contains(p)) _grass[j * res + i] = 0; });
            }
        }

        void ForTexels(float x0, float y0, float x1, float y1, Action<int, int, V2> visit)
        {
            int i0 = Math.Max(0, (int)((x0 - BrasovMap.MinX) / texel)), i1 = Math.Min(res - 1, (int)((x1 - BrasovMap.MinX) / texel));
            int j0 = Math.Max(0, (int)((y0 - BrasovMap.MinY) / texel)), j1 = Math.Min(res - 1, (int)((y1 - BrasovMap.MinY) / texel));
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                    visit(i, j, new V2(X(i), Y(j)));
        }

        /// <summary>Grass density (0..1) at a world point, before snow.</summary>
        public float GrassAt(float x, float y)
        {
            int i = Mathx.Clamp((int)((x - BrasovMap.MinX) / texel), 0, res - 1);
            int j = Mathx.Clamp((int)((y - BrasovMap.MinY) / texel), 0, res - 1);
            return _grass[j * res + i] / 255f;
        }

        /// <summary>
        /// Fills the grass detail layer of one terrain tile: instances per detail cell, [row (north), column (east)],
        /// size <paramref name="detailRes"/>, matching Unity's TerrainData.SetDetailLayer. Snow hides the grass.
        /// </summary>
        public void FillGrassTile(int tx, int ty, int tilesPerSide, int detailRes, float snowAmount, float snowLineY, float maxPerCell, int[,] dst)
        {
            float tileMeters = BrasovMap.Size / tilesPerSide;
            float cell = tileMeters / detailRes;
            for (int r = 0; r < detailRes; r++)
            {
                float y = BrasovMap.MinY + ty * tileMeters + (r + 0.5f) * cell;
                int j = Mathx.Clamp((int)((y - BrasovMap.MinY) / texel), 0, res - 1);
                for (int c = 0; c < detailRes; c++)
                {
                    float x = BrasovMap.MinX + tx * tileMeters + (c + 0.5f) * cell;
                    int i = Mathx.Clamp((int)((x - BrasovMap.MinX) / texel), 0, res - 1);
                    float d = _grass[j * res + i] / 255f;
                    if (d > 0f && (snowAmount > 0f || snowLineY < 5000f))
                        d *= 1f - Mathx.SmoothStep(0.2f, 0.5f, Snow(i, j, _hf.Sample(x, y), snowAmount, snowLineY));
                    // Dither so thin grass thins out evenly instead of in bands.
                    uint hsh = (uint)(c * 73856093) ^ (uint)(r * 19349663) ^ (uint)(tx * 83492791 + ty * 2654435761u);
                    hsh ^= hsh >> 13; hsh *= 0x5bd1e995; hsh ^= hsh >> 15;
                    float jitter = (hsh & 0xffff) / 65535f;
                    dst[r, c] = d <= 0.02f ? 0 : (int)(d * maxPerCell + jitter);
                }
            }
        }

        static void Over(float[] w, GroundLayer layer, float c)
        {
            c = Mathx.Clamp01(c);
            if (c <= 0f) return;
            for (int k = 0; k < w.Length; k++) w[k] *= 1f - c;
            w[(int)layer] += c;
        }

        /// <summary>Distance in metres from each texel centre to the nearest road edge (capped).</summary>
        static float[] RoadDistance(CityLayout city, int res, float texel)
        {
            const float Reach = 6f;
            var d = new float[res * res];
            for (int i = 0; i < d.Length; i++) d[i] = 99f;
            foreach (var r in city.roads)
            {
                float outer = r.OuterHalfWidth;
                if (r.cls == RoadClass.Rail) outer += 1f;
                float m = outer + Reach;
                for (int k = 0; k < r.pts.Count - 1; k++)
                {
                    V2 a = r.pts[k], b = r.pts[k + 1];
                    int i0 = Math.Max(0, (int)((Math.Min(a.x, b.x) - m - BrasovMap.MinX) / texel));
                    int i1 = Math.Min(res - 1, (int)((Math.Max(a.x, b.x) + m - BrasovMap.MinX) / texel));
                    int j0 = Math.Max(0, (int)((Math.Min(a.y, b.y) - m - BrasovMap.MinY) / texel));
                    int j1 = Math.Min(res - 1, (int)((Math.Max(a.y, b.y) + m - BrasovMap.MinY) / texel));
                    for (int j = j0; j <= j1; j++)
                    {
                        float y = BrasovMap.MinY + (j + 0.5f) * texel;
                        for (int i = i0; i <= i1; i++)
                        {
                            float x = BrasovMap.MinX + (i + 0.5f) * texel;
                            float dist = Mathx.DistancePointSegment(new V2(x, y), a, b, out _) - outer;
                            int idx = j * res + i;
                            if (dist < d[idx]) d[idx] = dist;
                        }
                    }
                }
            }
            return d;
        }

        /// <summary>Snow-free weight of one layer at a texel (0..1).</summary>
        public float Weight(int i, int j, GroundLayer layer) => _w[(j * res + i) * Layers + (int)layer] / 255f;

        /// <summary>Snow cover (0..1) at a world point for the given weather, as used when filling tiles.</summary>
        public float SnowAt(float x, float y, float snowAmount, float snowLineY)
        {
            int i = Mathx.Clamp((int)((x - BrasovMap.MinX) / texel), 0, res - 1);
            int j = Mathx.Clamp((int)((y - BrasovMap.MinY) / texel), 0, res - 1);
            return Snow(i, j, _hf.Sample(x, y), snowAmount, snowLineY);
        }

        float Snow(int i, int j, float h, float snowAmount, float snowLineY)
        {
            float s = Mathx.Clamp01(snowAmount + Mathx.SmoothStep(snowLineY - 140f, snowLineY + 60f, h));
            return s * (_snowMask[j * res + i] / 255f);
        }

        /// <summary>The dominant layer at a world point (footstep sounds, tyre grip, grass placement).</summary>
        public GroundLayer Dominant(float x, float y, float snowAmount, float snowLineY)
        {
            int i = Mathx.Clamp((int)((x - BrasovMap.MinX) / texel), 0, res - 1);
            int j = Mathx.Clamp((int)((y - BrasovMap.MinY) / texel), 0, res - 1);
            float snow = Snow(i, j, _hf.Sample(x, y), snowAmount, snowLineY);
            if (snow > 0.5f) return GroundLayer.Snow;
            int o = (j * res + i) * Layers, best = 0;
            for (int k = 1; k < Layers - 1; k++) if (_w[o + k] > _w[o + best]) best = k;
            return (GroundLayer)best;
        }

        /// <summary>
        /// Fills the alphamap of one terrain tile. <paramref name="dst"/> is [row (north), column (east), layer] with
        /// size res / tilesPerSide, matching Unity's TerrainData.SetAlphamaps.
        /// </summary>
        public void FillTile(int tx, int ty, int tilesPerSide, float snowAmount, float snowLineY, float[,,] dst)
        {
            int tileRes = res / tilesPerSide;
            for (int r = 0; r < tileRes; r++)
            {
                int j = ty * tileRes + r;
                float y = Y(j);
                for (int c = 0; c < tileRes; c++)
                {
                    int i = tx * tileRes + c;
                    float snow = snowAmount <= 0f && snowLineY > 5000f ? 0f : Snow(i, j, _hf.Sample(X(i), y), snowAmount, snowLineY);
                    int o = (j * res + i) * Layers;
                    float keep = (1f - snow) / 255f;
                    for (int k = 0; k < Layers - 1; k++) dst[r, c, k] = _w[o + k] * keep;
                    dst[r, c, Layers - 1] = snow;
                }
            }
        }

        /// <summary>Blended ground colour at a texel, used by the map renderer.</summary>
        public ColorF Color(int i, int j, float snowAmount, float snowLineY)
        {
            int o = (j * res + i) * Layers;
            var c = new ColorF(0, 0, 0);
            for (int k = 0; k < Layers - 1; k++) c = c + LayerColor((GroundLayer)k) * (_w[o + k] / 255f);
            float snow = snowAmount <= 0f && snowLineY > 5000f ? 0f : Snow(i, j, _hf.Sample(X(i), Y(j)), snowAmount, snowLineY);
            return ColorF.Lerp(c, LayerColor(GroundLayer.Snow), snow);
        }
    }
}
