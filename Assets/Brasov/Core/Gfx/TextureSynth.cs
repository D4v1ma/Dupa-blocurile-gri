using System;
using System.Threading.Tasks;

namespace Brasov.Gfx
{
    public enum TexId
    {
        Plaster, PanelConcrete, Brick, Stone, Concrete, RoofTiles, RoofMetal, RoofFlat,
        Asphalt, Sidewalk, Cobble, Pavers, Grass, ForestFloor, Rock, Snow, Dirt, Gravel,
        Wood, Bark, Leaves, Needles, Metal, Fabric, Water, Tire, ModernPanel, BlackChurch,
        FacadeOld, FacadeBaroque, FacadePanel, FacadeModern, FacadeOffice, FacadeVilla, FacadeIndustrial, FacadeShop, FacadeHotel,
        Sleepers,
        Count,
    }

    /// <summary>Pixel data for one physically based material. Rows start at the bottom (Unity convention).</summary>
    public sealed class TexData
    {
        public TexId id;
        public int size;
        /// <summary>RGBA32, sRGB.</summary>
        public byte[] albedo;
        /// <summary>RGBA32, linear: tangent-space normal in RGB, A = 1 (works with RG and AG unpacking).</summary>
        public byte[] normal;
        /// <summary>RGBA32, linear: R metallic, G occlusion, B detail mask, A smoothness (HDRP mask map layout).</summary>
        public byte[] mask;
        /// <summary>RGBA32 sRGB emissive (lit windows) or null.</summary>
        public byte[] emissive;
        /// <summary>Real-world size of one tile in metres.</summary>
        public float tileMeters;
        public float normalStrength = 1f;
    }

    /// <summary>
    /// Procedural, tileable PBR textures for every surface in the game, generated in parallel at load time.
    /// No external art assets are needed.
    /// </summary>
    public static class TextureSynth
    {
        public static float TileMeters(TexId id)
        {
            switch (id)
            {
                case TexId.Plaster: return 4f;
                case TexId.PanelConcrete: return 6f;
                case TexId.Brick: return 2f;
                case TexId.Stone: return 3f;
                case TexId.Concrete: return 4f;
                case TexId.RoofTiles: return 3f;
                case TexId.RoofMetal: return 3f;
                case TexId.RoofFlat: return 6f;
                case TexId.Asphalt: return 8f;
                case TexId.Sidewalk: return 3.2f;
                case TexId.Cobble: return 2.5f;
                case TexId.Pavers: return 2.4f;
                case TexId.Grass: return 5f;
                case TexId.ForestFloor: return 6f;
                case TexId.Rock: return 12f;
                case TexId.Snow: return 8f;
                case TexId.Dirt: return 6f;
                case TexId.Gravel: return 3f;
                case TexId.Wood: return 2f;
                case TexId.Bark: return 1.5f;
                case TexId.Leaves: return 1.5f;
                case TexId.Needles: return 1.5f;
                case TexId.Metal: return 2f;
                case TexId.Fabric: return 0.5f;
                case TexId.Water: return 14f;
                case TexId.Tire: return 1f;
                case TexId.ModernPanel: return 4f;
                case TexId.BlackChurch: return 4f;
                case TexId.Sleepers: return 2.4f;
                default: return 1f; // facades are mapped per bay/floor, not metres
            }
        }

        public static bool IsFacade(TexId id) => id >= TexId.FacadeOld && id <= TexId.FacadeHotel;

        // ------------------------------------------------------------------ canvas

        sealed class Canvas
        {
            public readonly int s;
            public readonly float[] h;
            public readonly ColorF[] c;
            public readonly float[] smooth;
            public readonly float[] metal;
            public ColorF[] emit;
            public float normalStrength = 2f;
            public float aoStrength = 2.5f;

            public Canvas(int size)
            {
                s = size;
                h = new float[size * size];
                c = new ColorF[size * size];
                smooth = new float[size * size];
                metal = new float[size * size];
            }
        }

        delegate void PixelFn(float u, float v, int x, int y, out float height, out ColorF color, out float smoothness, out float metallic);

        static void Fill(Canvas cv, PixelFn fn)
        {
            int s = cv.s;
            Parallel.For(0, s, y =>
            {
                float v = (y + 0.5f) / s;
                for (int x = 0; x < s; x++)
                {
                    float u = (x + 0.5f) / s;
                    fn(u, v, x, y, out float hh, out ColorF col, out float sm, out float me);
                    int i = y * s + x;
                    cv.h[i] = hh; cv.c[i] = col; cv.smooth[i] = sm; cv.metal[i] = me;
                }
            });
        }

        static byte B(float v) => (byte)Mathx.Clamp((int)(v * 255f + 0.5f), 0, 255);

        static TexData Finish(Canvas cv, TexId id)
        {
            int s = cv.s;
            var td = new TexData { id = id, size = s, tileMeters = TileMeters(id), normalStrength = 1f };
            td.albedo = new byte[s * s * 4];
            td.normal = new byte[s * s * 4];
            td.mask = new byte[s * s * 4];
            var blur = BoxBlur(cv.h, s, Math.Max(2, s / 48));
            float k = cv.normalStrength * s / 256f;
            Parallel.For(0, s, y =>
            {
                int yu = (y + 1) % s, yd = (y + s - 1) % s;
                for (int x = 0; x < s; x++)
                {
                    int xr = (x + 1) % s, xl = (x + s - 1) % s;
                    int i = y * s + x;
                    float dx = (cv.h[y * s + xr] - cv.h[y * s + xl]) * k;
                    float dy = (cv.h[yu * s + x] - cv.h[yd * s + x]) * k;
                    float nz = 1f / Mathx.Sqrt(dx * dx + dy * dy + 1f);
                    float nx = -dx * nz, ny = -dy * nz;
                    int o = i * 4;
                    var col = cv.c[i];
                    td.albedo[o] = B(col.r); td.albedo[o + 1] = B(col.g); td.albedo[o + 2] = B(col.b); td.albedo[o + 3] = 255;
                    td.normal[o] = B(nx * 0.5f + 0.5f); td.normal[o + 1] = B(ny * 0.5f + 0.5f); td.normal[o + 2] = B(nz * 0.5f + 0.5f); td.normal[o + 3] = 255;
                    float cavity = blur[i] - cv.h[i];
                    float ao = Mathx.Clamp01(1f - Math.Max(0f, cavity) * cv.aoStrength);
                    td.mask[o] = B(cv.metal[i]); td.mask[o + 1] = B(ao); td.mask[o + 2] = 0; td.mask[o + 3] = B(cv.smooth[i]);
                }
            });
            if (cv.emit != null)
            {
                td.emissive = new byte[s * s * 4];
                for (int i = 0; i < s * s; i++)
                {
                    var e = cv.emit[i];
                    td.emissive[i * 4] = B(e.r); td.emissive[i * 4 + 1] = B(e.g); td.emissive[i * 4 + 2] = B(e.b); td.emissive[i * 4 + 3] = 255;
                }
            }
            return td;
        }

        static float[] BoxBlur(float[] src, int s, int r)
        {
            var tmp = new float[src.Length];
            var dst = new float[src.Length];
            float inv = 1f / (2 * r + 1);
            Parallel.For(0, s, y =>
            {
                float acc = 0;
                for (int k = -r; k <= r; k++) acc += src[y * s + ((k % s) + s) % s];
                for (int x = 0; x < s; x++)
                {
                    tmp[y * s + x] = acc * inv;
                    acc += src[y * s + (x + r + 1) % s] - src[y * s + ((x - r) % s + s) % s];
                }
            });
            Parallel.For(0, s, x =>
            {
                float acc = 0;
                for (int k = -r; k <= r; k++) acc += tmp[(((k % s) + s) % s) * s + x];
                for (int y = 0; y < s; y++)
                {
                    dst[y * s + x] = acc * inv;
                    acc += tmp[((y + r + 1) % s) * s + x] - tmp[(((y - r) % s + s) % s) * s + x];
                }
            });
            return dst;
        }

        static ColorF Hex(string h) => ColorF.FromHex(h);
        static ColorF Mix(ColorF a, ColorF b, float t) => ColorF.Lerp(a, b, Mathx.Clamp01(t));

        // ------------------------------------------------------------------ public entry

        public static TexData Generate(TexId id, int size, int seed = 1907)
        {
            var cv = new Canvas(size);
            var nz = new Noise(seed + (int)id * 101);
            switch (id)
            {
                case TexId.Plaster: Plaster(cv, nz); break;
                case TexId.PanelConcrete: Panel(cv, nz); break;
                case TexId.ModernPanel: ModernPanel(cv, nz); break;
                case TexId.Brick: Brick(cv, nz); break;
                case TexId.Stone: Stone(cv, nz, false); break;
                case TexId.BlackChurch: Stone(cv, nz, true); break;
                case TexId.Concrete: Concrete(cv, nz); break;
                case TexId.RoofTiles: RoofTiles(cv, nz); break;
                case TexId.RoofMetal: RoofMetal(cv, nz); break;
                case TexId.RoofFlat: RoofFlat(cv, nz); break;
                case TexId.Asphalt: Asphalt(cv, nz); break;
                case TexId.Sidewalk: Sidewalk(cv, nz); break;
                case TexId.Cobble: Cobble(cv, nz); break;
                case TexId.Pavers: Pavers(cv, nz); break;
                case TexId.Grass: Grass(cv, nz); break;
                case TexId.ForestFloor: ForestFloor(cv, nz); break;
                case TexId.Rock: Rock(cv, nz); break;
                case TexId.Snow: Snow(cv, nz); break;
                case TexId.Dirt: Dirt(cv, nz); break;
                case TexId.Gravel: Gravel(cv, nz); break;
                case TexId.Wood: Wood(cv, nz); break;
                case TexId.Bark: Bark(cv, nz); break;
                case TexId.Leaves: Leaves(cv, nz, false); break;
                case TexId.Needles: Leaves(cv, nz, true); break;
                case TexId.Metal: Metal(cv, nz); break;
                case TexId.Fabric: Fabric(cv, nz); break;
                case TexId.Water: Water(cv, nz); break;
                case TexId.Tire: Tire(cv, nz); break;
                case TexId.Sleepers: Sleepers(cv, nz); break;
                default:
                    if (IsFacade(id)) Facade(cv, nz, id, seed);
                    else Concrete(cv, nz);
                    break;
            }
            return Finish(cv, id);
        }

        // Tileable fbm helper: u, v in [0,1), base frequency f (integer for tiling).
        static float T(Noise n, float u, float v, int f, int oct = 4, float gain = 0.5f) => n.Fbm(u * f, v * f, oct, 2f, gain, f);

        // ------------------------------------------------------------------ walls

        static void Plaster(Canvas cv, Noise n)
        {
            cv.normalStrength = 0.9f;
            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                float grain = T(n, u, v, 64, 3) * 0.5f + 0.5f;
                float blotch = T(n, u + 0.3f, v, 4, 4) * 0.5f + 0.5f;
                float streak = T(n, u * 1f, v * 0.12f, 16, 2) * 0.5f + 0.5f; // vertical rain streaks
                h = grain * 0.6f + blotch * 0.3f;
                float dirt = Mathx.SmoothStep(0.55f, 0.85f, streak) * 0.18f + (1f - blotch) * 0.08f;
                var baseC = Hex("F2EEE6");
                c = baseC * (1f - dirt) * (0.94f + grain * 0.06f);
                sm = 0.12f + grain * 0.05f;
                me = 0;
            });
        }

        static void Panel(Canvas cv, Noise n)
        {
            // Prefabricated concrete panels of the 1970s-80s blocks: 2 x 2 panels per tile with sealed joints.
            cv.normalStrength = 2.5f;
            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                float pu = Mathx.Frac(u * 2f), pv = Mathx.Frac(v * 2f);
                float edge = Math.Min(Math.Min(pu, 1f - pu), Math.Min(pv, 1f - pv));
                float joint = Mathx.SmoothStep(0.004f, 0.012f, edge);
                float agg = T(n, u, v, 128, 2) * 0.5f + 0.5f;
                float speck = n.Value(u * 900f, v * 900f);
                int cell = (int)(u * 2f) + (int)(v * 2f) * 2;
                float panelShade = 0.92f + Rng.Hash01(cell, 7) * 0.1f;
                float stain = T(n, u, v * 0.15f, 8, 3) * 0.5f + 0.5f;
                h = joint * (0.7f + agg * 0.2f) + (speck > 0.93f ? -0.05f : 0f);
                float dark = Mathx.SmoothStep(0.5f, 0.9f, stain) * 0.25f;
                var baseC = Mix(Hex("BDB8AE"), Hex("A39E94"), agg);
                c = baseC * panelShade * (1f - dark) * (joint < 0.5f ? 0.55f : 1f);
                if (speck > 0.95f) c = c * 0.75f;
                sm = 0.1f + (1f - joint) * 0.05f;
                me = 0;
            });
        }

        static void ModernPanel(Canvas cv, Noise n)
        {
            // Fibre-cement / composite cladding of new residential projects.
            cv.normalStrength = 2f;
            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                float pu = Mathx.Frac(u * 3f), pv = Mathx.Frac(v * 2f);
                float edge = Math.Min(Math.Min(pu, 1f - pu), Math.Min(pv, 1f - pv));
                float joint = Mathx.SmoothStep(0.006f, 0.016f, edge);
                float g = T(n, u, v, 32, 3) * 0.5f + 0.5f;
                h = joint;
                c = Hex("F4F2EE") * (0.95f + g * 0.05f) * (joint < 0.5f ? 0.45f : 1f);
                sm = 0.35f;
                me = 0;
            });
        }

        static void Brick(Canvas cv, Noise n)
        {
            cv.normalStrength = 3f;
            const int rows = 32, cols = 8; // 2 m tile: 6.25 cm courses, 25 cm bricks
            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                float rv = v * rows;
                int row = (int)rv;
                float off = (row & 1) * 0.5f;
                float cu = u * cols + off;
                int col = (int)Math.Floor(cu);
                float fu = cu - col, fv = rv - row;
                float mortar = Math.Min(Math.Min(fu, 1f - fu) * 4f, Math.Min(fv, 1f - fv));
                float m = Mathx.SmoothStep(0.06f, 0.14f, mortar);
                int id = ((col % cols) + cols) % cols + row * 31;
                float tone = Rng.Hash01(id, 3);
                var brick = Mix(Hex("8E4A35"), Hex("B5694A"), tone);
                if (Rng.Hash01(id, 9) > 0.92f) brick = brick * 0.7f;
                float g = T(n, u, v, 64, 3) * 0.5f + 0.5f;
                h = m * (0.8f + g * 0.2f);
                c = m < 0.5f ? Hex("B9B2A6") * (0.8f + g * 0.2f) : brick * (0.85f + g * 0.25f);
                sm = 0.15f;
                me = 0;
            });
        }

        static void Stone(Canvas cv, Noise n, bool blackChurch)
        {
            // Ashlar blocks; the Black Church variant is soot-darkened sandstone.
            cv.normalStrength = 3f;
            const int rows = 8;
            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                float rv = v * rows;
                int row = (int)rv;
                int cols = 3 + (int)(Rng.Hash01(row, 5) * 2f);
                float off = Rng.Hash01(row, 11);
                float cu = u * cols + off * 0.999f;
                int col = (int)Math.Floor(cu);
                float fu = cu - col, fv = rv - row;
                float joint = Math.Min(Math.Min(fu, 1f - fu) * cols / (float)rows * 2f, Math.Min(fv, 1f - fv));
                float m = Mathx.SmoothStep(0.02f, 0.07f, joint);
                float g = T(n, u, v, 32, 5) * 0.5f + 0.5f;
                float pits = n.Ridged(u * 40f, v * 40f, 3);
                int id = ((col % cols) + cols) % cols + row * 17;
                float tone = Rng.Hash01(id, 13);
                ColorF stone = blackChurch ? Mix(Hex("3E3A36"), Hex("6B645A"), tone * 0.6f + g * 0.4f) : Mix(Hex("A59C8C"), Hex("C9C0AE"), tone);
                if (blackChurch)
                {
                    float soot = T(n, u, v * 0.3f, 6, 4) * 0.5f + 0.5f;
                    stone = stone * (0.6f + soot * 0.5f);
                }
                h = m * (0.75f + g * 0.25f) - pits * 0.08f;
                c = (m < 0.5f ? stone * 0.6f : stone) * (0.85f + g * 0.2f);
                sm = 0.12f + g * 0.06f;
                me = 0;
            });
        }

        static void Concrete(Canvas cv, Noise n)
        {
            cv.normalStrength = 1.2f;
            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                float g = T(n, u, v, 8, 5) * 0.5f + 0.5f;
                float fine = T(n, u, v, 128, 2) * 0.5f + 0.5f;
                float cracks = 1f - n.Ridged(u * 6f, v * 6f, 3);
                h = g * 0.4f + fine * 0.4f - Mathx.SmoothStep(0.97f, 1f, 1f - cracks) * 0.3f;
                c = Mix(Hex("9E9A93"), Hex("BDB9B1"), g) * (0.93f + fine * 0.07f);
                sm = 0.18f + fine * 0.05f;
                me = 0;
            });
        }

        // ------------------------------------------------------------------ roofs

        static void RoofTiles(Canvas cv, Noise n)
        {
            // Overlapping clay "solzi" (beaver tail) tiles typical of Saxon roofs.
            cv.normalStrength = 4f;
            const int rows = 12, cols = 16;
            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                float rv = v * rows;
                int row = (int)rv;
                float fv = rv - row;
                float cu = u * cols + (row & 1) * 0.5f;
                int col = (int)Math.Floor(cu);
                float fu = cu - col;
                // Rounded bottom edge of each tile.
                float round = Mathx.Sqrt(Math.Max(0f, 1f - (fu - 0.5f) * (fu - 0.5f) * 4f));
                float bottom = 1f - round * 0.35f;
                float inTile = fv > (1f - bottom) * 0.6f ? 1f : 0f;
                float shade = 1f - fv; // each course overlaps the next: darker at the top (under the next course)
                int id = (((col % cols) + cols) % cols) + row * 37;
                float tone = Rng.Hash01(id, 21);
                float g = T(n, u, v, 32, 3) * 0.5f + 0.5f;
                float moss = Mathx.SmoothStep(0.62f, 0.85f, T(n, u, v, 6, 4) * 0.5f + 0.5f);
                h = fv * 0.8f * inTile + g * 0.1f;
                var tile = Mix(Hex("9C4A2E"), Hex("C0663F"), tone) * (0.75f + 0.25f * (1f - shade * 0.6f));
                tile = Mix(tile, Hex("5E6B3A"), moss * 0.45f);
                c = inTile > 0 ? tile * (0.85f + g * 0.2f) : tile * 0.45f;
                sm = 0.25f + g * 0.1f;
                me = 0;
            });
        }

        static void RoofMetal(Canvas cv, Noise n)
        {
            cv.normalStrength = 2.5f;
            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                float seam = Math.Abs(Mathx.Frac(u * 6f) - 0.5f);
                float rib = Mathx.SmoothStep(0.44f, 0.5f, seam);
                float g = T(n, u, v, 16, 4) * 0.5f + 0.5f;
                float rust = Mathx.SmoothStep(0.6f, 0.9f, T(n, u, v, 8, 5) * 0.5f + 0.5f);
                h = rib + g * 0.05f;
                c = Mix(Hex("8C9196"), Hex("8A5A3C"), rust * 0.6f) * (0.9f + g * 0.15f);
                sm = Mathx.Lerp(0.55f, 0.2f, rust);
                me = Mathx.Lerp(0.85f, 0.2f, rust);
            });
        }

        static void RoofFlat(Canvas cv, Noise n)
        {
            // Bitumen membrane with gravel and puddle stains on the blocks' flat roofs.
            cv.normalStrength = 1.5f;
            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                float g = n.Value(u * 700f, v * 700f);
                float patch = T(n, u, v, 4, 4) * 0.5f + 0.5f;
                float seam = Math.Abs(Mathx.Frac(v * 6f) - 0.5f);
                float overlap = Mathx.SmoothStep(0.47f, 0.5f, seam);
                h = g * 0.3f + overlap * 0.2f;
                c = Mix(Hex("3C3B3A"), Hex("5B5853"), patch) * (0.8f + g * 0.35f);
                sm = 0.2f + (1f - patch) * 0.25f;
                me = 0;
            });
        }

        // ------------------------------------------------------------------ ground

        static void Asphalt(Canvas cv, Noise n)
        {
            cv.normalStrength = 1.4f;
            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                float stones = n.Value(u * 1100f, v * 1100f);
                float fine = T(n, u, v, 256, 2) * 0.5f + 0.5f;
                float wear = T(n, u, v, 4, 5) * 0.5f + 0.5f;
                float patch = Mathx.SmoothStep(0.58f, 0.62f, T(n, u + 0.5f, v, 3, 3) * 0.5f + 0.5f);
                float crack = n.Ridged(u * 10f, v * 10f, 4);
                float isCrack = Mathx.SmoothStep(0.93f, 0.98f, crack);
                h = stones * 0.5f + fine * 0.3f - isCrack * 0.6f;
                var baseC = Mix(Hex("2E2E2E"), Hex("4A4845"), wear * 0.7f + stones * 0.3f);
                if (patch > 0.5f) baseC = baseC * 0.78f; // newer patch
                if (stones > 0.9f) baseC = baseC * 1.35f;
                c = baseC * (1f - isCrack * 0.5f);
                sm = 0.08f + stones * 0.06f;
                me = 0;
            });
        }

        static void Sidewalk(Canvas cv, Noise n)
        {
            // 40 x 40 cm grey concrete slabs, the classic Romanian "dale".
            cv.normalStrength = 2f;
            const int cells = 8;
            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                float cu = u * cells, cvv = v * cells;
                int ix = (int)cu, iy = (int)cvv;
                float fu = cu - ix, fv = cvv - iy;
                float edge = Math.Min(Math.Min(fu, 1f - fu), Math.Min(fv, 1f - fv));
                float joint = Mathx.SmoothStep(0.01f, 0.04f, edge);
                int id = ix + iy * 17;
                float tone = Rng.Hash01(id, 2);
                float tilt = (Rng.Hash01(id, 5) - 0.5f) * 0.15f;
                float g = T(n, u, v, 64, 3) * 0.5f + 0.5f;
                bool broken = Rng.Hash01(id, 8) > 0.9f;
                float crack = broken ? Mathx.SmoothStep(0.94f, 0.99f, n.Ridged(u * 30f, v * 30f, 2)) : 0f;
                h = joint * (0.7f + tilt * fu + g * 0.15f) - crack * 0.4f;
                c = Mix(Hex("8F8C86"), Hex("ABA79F"), tone) * (0.88f + g * 0.14f) * (joint < 0.5f ? 0.6f : 1f) * (1f - crack * 0.5f);
                sm = 0.14f;
                me = 0;
            });
        }

        static void Cobble(Canvas cv, Noise n)
        {
            // Granite setts of the old town (Piața Sfatului, Strada Republicii).
            cv.normalStrength = 4f;
            const int cells = 14;
            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                n.Worley(u * cells, v * cells, cells, out float f1, out float f2, out int id);
                float edge = f2 - f1;
                float stone = Mathx.SmoothStep(0.03f, 0.18f, edge);
                float dome = Mathx.Sqrt(Mathx.Clamp01(edge * 2.5f));
                float tone = (id & 1023) / 1023f;
                float g = T(n, u, v, 64, 3) * 0.5f + 0.5f;
                h = stone * (0.5f + dome * 0.5f) + g * 0.05f;
                var col = Mix(Hex("6A6560"), Hex("8F877C"), tone);
                if (((id >> 10) & 7) == 0) col = Mix(col, Hex("7A6A5E"), 0.6f);
                c = stone > 0.3f ? col * (0.8f + g * 0.3f) : Hex("3D3A35") * (0.8f + g * 0.2f);
                sm = stone > 0.3f ? 0.32f + dome * 0.12f : 0.08f;
                me = 0;
            });
        }

        static void Pavers(Canvas cv, Noise n)
        {
            // Interlocking concrete pavers (pedestrian zones and new developments).
            cv.normalStrength = 2.5f;
            const int rows = 12, cols = 6;
            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                float rv = v * rows;
                int row = (int)rv;
                float cu = u * cols + (row & 1) * 0.5f;
                int col = (int)Math.Floor(cu);
                float fu = cu - col, fv = rv - row;
                float edge = Math.Min(Math.Min(fu, 1f - fu) * 2f, Math.Min(fv, 1f - fv));
                float joint = Mathx.SmoothStep(0.02f, 0.08f, edge);
                int id = (((col % cols) + cols) % cols) + row * 13;
                float tone = Rng.Hash01(id, 4);
                float g = T(n, u, v, 64, 3) * 0.5f + 0.5f;
                h = joint * (0.8f + g * 0.2f);
                var pc = tone > 0.8f ? Hex("9C7A63") : Mix(Hex("A39F98"), Hex("B8B2A8"), tone);
                c = pc * (0.85f + g * 0.2f) * (joint < 0.5f ? 0.55f : 1f);
                sm = 0.16f;
                me = 0;
            });
        }

        static void Grass(Canvas cv, Noise n)
        {
            cv.normalStrength = 2f;
            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                float blades = n.Value(u * 600f, v * 160f) * 0.6f + n.Value(u * 160f, v * 600f) * 0.4f;
                float patch = T(n, u, v, 4, 4) * 0.5f + 0.5f;
                float dry = Mathx.SmoothStep(0.55f, 0.8f, T(n, u + 0.37f, v, 6, 3) * 0.5f + 0.5f);
                float clover = Mathx.SmoothStep(0.7f, 0.8f, T(n, u, v, 24, 2) * 0.5f + 0.5f);
                h = blades * 0.7f + patch * 0.2f;
                var green = Mix(Hex("3F5A23"), Hex("6D8A35"), patch * 0.6f + blades * 0.4f);
                green = Mix(green, Hex("8C8A4E"), dry * 0.55f);
                green = Mix(green, Hex("3A6B2A"), clover * 0.4f);
                c = green * (0.7f + blades * 0.45f);
                sm = 0.08f + blades * 0.08f;
                me = 0;
            });
        }

        static void ForestFloor(Canvas cv, Noise n)
        {
            cv.normalStrength = 2.5f;
            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                n.Worley(u * 40f, v * 40f, 40, out float f1, out float f2, out int id);
                float leaf = Mathx.SmoothStep(0.05f, 0.2f, f2 - f1);
                float g = T(n, u, v, 8, 4) * 0.5f + 0.5f;
                float needles = n.Value(u * 900f, v * 300f);
                float tone = (id & 255) / 255f;
                h = leaf * 0.5f + g * 0.3f + needles * 0.2f;
                var leafC = Mix(Hex("5A3E22"), Hex("8A6232"), tone);
                var soil = Hex("3A2C1E");
                c = Mix(soil, leafC, leaf * (0.6f + g * 0.4f)) * (0.8f + needles * 0.3f);
                if (g > 0.68f) c = Mix(c, Hex("4E5E2A"), (g - 0.68f) * 2.5f); // moss
                sm = 0.1f;
                me = 0;
            });
        }

        static void Rock(Canvas cv, Noise n)
        {
            // Limestone and conglomerate of Tâmpa and Postăvarul.
            cv.normalStrength = 3.5f;
            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                float r = n.Ridged(u * 6f, v * 6f, 5);
                float g = T(n, u, v, 8, 6) * 0.5f + 0.5f;
                float layers = Mathx.Sin((v * 18f + g * 3f) * Mathx.PI) * 0.5f + 0.5f;
                float lichen = Mathx.SmoothStep(0.65f, 0.8f, T(n, u, v, 12, 3) * 0.5f + 0.5f);
                h = r * 0.5f + g * 0.35f + layers * 0.15f;
                var rc = Mix(Hex("7D776E"), Hex("B4AEA2"), g * 0.7f + layers * 0.3f);
                rc = Mix(rc, Hex("9AA060"), lichen * 0.3f);
                c = rc * (0.75f + r * 0.35f);
                sm = 0.18f + r * 0.1f;
                me = 0;
            });
        }

        static void Snow(Canvas cv, Noise n)
        {
            cv.normalStrength = 0.8f;
            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                float g = T(n, u, v, 8, 5) * 0.5f + 0.5f;
                float sparkle = n.Value(u * 1200f, v * 1200f);
                h = g;
                c = Mix(Hex("C9D3E0"), Hex("F7F9FC"), g * 0.8f + 0.2f);
                sm = 0.45f + (sparkle > 0.97f ? 0.4f : 0f);
                me = 0;
            });
        }

        static void Dirt(Canvas cv, Noise n)
        {
            cv.normalStrength = 2.2f;
            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                float g = T(n, u, v, 8, 6) * 0.5f + 0.5f;
                float clods = n.Value(u * 300f, v * 300f);
                float furrow = Mathx.Sin(v * 40f * Mathx.PI) * 0.5f + 0.5f;
                h = g * 0.5f + clods * 0.3f + furrow * 0.2f;
                c = Mix(Hex("4B3826"), Hex("7A5E40"), g) * (0.8f + clods * 0.3f);
                sm = 0.1f;
                me = 0;
            });
        }

        static void Gravel(Canvas cv, Noise n)
        {
            cv.normalStrength = 3f;
            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                n.Worley(u * 48f, v * 48f, 48, out float f1, out float f2, out int id);
                float stone = Mathx.SmoothStep(0.0f, 0.25f, f2 - f1);
                float tone = (id & 1023) / 1023f;
                h = stone;
                c = Mix(Hex("6F6A63"), Hex("A69F94"), tone) * (0.6f + stone * 0.5f);
                sm = 0.15f;
                me = 0;
            });
        }

        /// <summary>
        /// Concrete railway sleepers on ballast. U runs across the 2.6 m sleeper strip, V along the track (2.4 m per tile,
        /// four sleepers at the standard 0.6 m spacing). Dark rail fastenings sit where the rails cross each sleeper.
        /// </summary>
        static void Sleepers(Canvas cv, Noise n)
        {
            cv.normalStrength = 3f;
            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                n.Worley(u * 40f, v * 40f, 40, out float f1, out float f2, out int id);
                float stone = Mathx.SmoothStep(0.0f, 0.25f, f2 - f1);
                float tone = (id & 1023) / 1023f;
                // Oil and rust stains between the rails.
                float stain = Mathx.SmoothStep(0.3f, 0.0f, Math.Abs(u - 0.5f)) * (0.6f + 0.4f * (T(n, u, v, 4, 3) * 0.5f + 0.5f));
                ColorF ballast = Mix(Hex("625D56"), Hex("948C81"), tone) * (0.55f + stone * 0.45f) * (1f - stain * 0.35f);

                float sv = v * 4f;
                int k = (int)Math.Floor(sv);
                float fv = sv - k;
                float inV = Mathx.SmoothStep(0.285f, 0.305f, fv) * (1f - Mathx.SmoothStep(0.695f, 0.715f, fv));
                float inU = Mathx.SmoothStep(0.03f, 0.045f, u) * (1f - Mathx.SmoothStep(0.955f, 0.97f, u));
                float sl = inV * inU;
                float g = T(n, u, v, 8, 4) * 0.5f + 0.5f;
                ColorF concrete = Mix(Hex("8A867F"), Hex("B5B0A7"), g * 0.6f + Rng.Hash01(k, 11) * 0.4f) * (1f - stain * 0.2f);

                float railU = Math.Abs(Math.Abs(u - 0.5f) - 0.276f);
                float clip = sl * (1f - Mathx.SmoothStep(0.025f, 0.035f, railU)) * (1f - Mathx.SmoothStep(0.36f, 0.4f, Math.Abs(fv - 0.5f)));

                h = Mathx.Lerp(stone * 0.45f, 0.85f + g * 0.06f, sl) + clip * 0.08f;
                c = Mix(Mix(ballast, concrete, sl), Hex("2E2D2C"), clip);
                sm = Mathx.Lerp(Mathx.Lerp(0.12f, 0.22f, sl), 0.4f, clip);
                me = clip * 0.7f;
            });
        }

        // ------------------------------------------------------------------ materials

        static void Wood(Canvas cv, Noise n)
        {
            cv.normalStrength = 2f;
            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                int plank = (int)(v * 8f);
                float fv = v * 8f - plank;
                float gap = Mathx.SmoothStep(0.0f, 0.05f, Math.Min(fv, 1f - fv));
                float grain = Mathx.Sin((v * 90f + T(n, u, v, 4, 3) * 4f + plank * 3.1f) * Mathx.PI) * 0.5f + 0.5f;
                float tone = Rng.Hash01(plank, 3);
                h = gap * (0.8f + grain * 0.2f);
                c = Mix(Hex("6B4A2E"), Hex("9C7148"), tone * 0.5f + grain * 0.5f) * (gap < 0.5f ? 0.5f : 1f);
                sm = 0.22f;
                me = 0;
            });
        }

        static void Bark(Canvas cv, Noise n)
        {
            cv.normalStrength = 4f;
            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                float ridges = n.Ridged(u * 12f, v * 2f, 4);
                float g = T(n, u, v, 16, 3) * 0.5f + 0.5f;
                h = ridges * 0.8f + g * 0.2f;
                c = Mix(Hex("2E241C"), Hex("6A5A4A"), ridges * 0.7f + g * 0.3f);
                sm = 0.1f;
                me = 0;
            });
        }

        static void Leaves(Canvas cv, Noise n, bool needles)
        {
            // Foliage texture for solid crown meshes (no alpha cut-outs: clean in every pipeline).
            cv.normalStrength = 3f;
            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                float g = T(n, u, v, 8, 4) * 0.5f + 0.5f;
                if (needles)
                {
                    float s1 = n.Value(u * 500f, v * 60f), s2 = n.Value(u * 60f + 3f, v * 500f);
                    float tufts = Mathx.SmoothStep(0.2f, 0.8f, T(n, u, v, 16, 3) * 0.5f + 0.5f);
                    h = Math.Max(s1, s2) * 0.6f + tufts * 0.4f;
                    c = Mix(Hex("16261A"), Hex("3E5A32"), h * 0.8f + g * 0.2f);
                }
                else
                {
                    n.Worley(u * 22f, v * 22f, 22, out float f1, out float f2, out int id);
                    float leaf = Mathx.SmoothStep(0.02f, 0.3f, f2 - f1);
                    float tone = (id & 255) / 255f;
                    h = leaf * 0.7f + g * 0.3f;
                    var lc = Mix(Hex("2F4A1C"), Hex("6F8F35"), tone * 0.6f + g * 0.4f);
                    c = lc * (0.45f + leaf * 0.65f);
                }
                sm = 0.25f;
                me = 0;
            });
        }

        static void Metal(Canvas cv, Noise n)
        {
            cv.normalStrength = 0.6f;
            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                float brushed = n.Value(u * 900f, v * 12f);
                float g = T(n, u, v, 8, 4) * 0.5f + 0.5f;
                h = brushed * 0.2f;
                c = Hex("B8BCC0") * (0.85f + brushed * 0.15f) * (0.9f + g * 0.1f);
                sm = 0.55f + brushed * 0.1f - g * 0.1f;
                me = 1f;
            });
        }

        static void Fabric(Canvas cv, Noise n)
        {
            cv.normalStrength = 2f;
            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                float wu = Mathx.Sin(u * 128f * Mathx.TAU) * 0.5f + 0.5f, wv = Mathx.Sin(v * 128f * Mathx.TAU) * 0.5f + 0.5f;
                bool over = ((int)(u * 128f) + (int)(v * 128f)) % 2 == 0;
                h = over ? wu : wv;
                c = ColorF.White * (0.85f + h * 0.15f);
                sm = 0.1f;
                me = 0;
            });
        }

        static void Water(Canvas cv, Noise n)
        {
            cv.normalStrength = 1.2f;
            cv.aoStrength = 0f;
            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                float w1 = T(n, u, v, 4, 5, 0.55f) * 0.5f + 0.5f;
                float w2 = Mathx.Sin((u * 8f + v * 3f + w1 * 2f) * Mathx.TAU) * 0.5f + 0.5f;
                h = w1 * 0.7f + w2 * 0.3f;
                c = Mix(Hex("1F3A40"), Hex("2E5560"), w1);
                sm = 0.95f;
                me = 0;
            });
        }

        static void Tire(Canvas cv, Noise n)
        {
            cv.normalStrength = 3f;
            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                float tread = Math.Abs(Mathx.Frac(u * 24f + Math.Abs(v - 0.5f) * 3f) - 0.5f);
                h = Mathx.SmoothStep(0.15f, 0.25f, tread);
                c = Hex("1E1E1E") * (0.8f + h * 0.3f);
                sm = 0.25f;
                me = 0;
            });
        }

        // ------------------------------------------------------------------ facades (far LOD)

        /// <summary>
        /// Facade atlas for the simplified far-LOD buildings: 4 bays x 4 floors per tile, each cell one window
        /// with frame, reveal depth (normal map), reflective glass and a random set of lit windows (emissive).
        /// </summary>
        /// <summary>Window layout of a facade atlas cell, as fractions of one bay (width) and one floor (height).</summary>
        public struct FacadeParams
        {
            public float winW, winH, winY, frameW;
            public string wall, frame;
            public bool balcony, shutters, curtain, shop, panelJoints;
        }

        /// <summary>Shared with the building mesher so near (geometry) and far (texture) windows line up.</summary>
        public static FacadeParams FacadeLayout(TexId id)
        {
            switch (id)
            {
                case TexId.FacadeOld: return new FacadeParams { wall = "EEE7DA", winW = 0.38f, winH = 0.5f, winY = 0.26f, frameW = 0.04f, frame = "6B4E35", shutters = true };
                case TexId.FacadeBaroque: return new FacadeParams { wall = "F1EBDF", winW = 0.4f, winH = 0.52f, winY = 0.24f, frameW = 0.05f, frame = "F7F4EE" };
                case TexId.FacadePanel: return new FacadeParams { wall = "D9D4CA", winW = 0.5f, winH = 0.46f, winY = 0.3f, frameW = 0.03f, frame = "F2F2F0", balcony = true, panelJoints = true };
                case TexId.FacadeModern: return new FacadeParams { wall = "F4F2EE", winW = 0.6f, winH = 0.66f, winY = 0.1f, frameW = 0.025f, frame = "4A4D52" };
                case TexId.FacadeOffice: return new FacadeParams { wall = "8A949C", winW = 0.94f, winH = 0.76f, winY = 0.16f, frameW = 0.02f, frame = "3A3F45", curtain = true };
                case TexId.FacadeVilla: return new FacadeParams { wall = "F0E9DC", winW = 0.4f, winH = 0.5f, winY = 0.3f, frameW = 0.04f, frame = "FFFFFF" };
                case TexId.FacadeIndustrial: return new FacadeParams { wall = "A7A39B", winW = 0.7f, winH = 0.3f, winY = 0.55f, frameW = 0.03f, frame = "50555A", panelJoints = true };
                case TexId.FacadeShop: return new FacadeParams { wall = "E6E1D8", winW = 0.86f, winH = 0.7f, winY = 0.06f, frameW = 0.03f, frame = "2F3236", shop = true };
                default: return new FacadeParams { wall = "EDE6DA", winW = 0.56f, winH = 0.6f, winY = 0.2f, frameW = 0.035f, frame = "D8D2C6", balcony = true };
            }
        }

        static void Facade(Canvas cv, Noise n, TexId id, int seed)
        {
            cv.normalStrength = 5f;
            cv.emit = new ColorF[cv.s * cv.s];
            var emit = cv.emit;
            int s = cv.s;
            var L = FacadeLayout(id);
            ColorF wall = Hex(L.wall), frame = Hex(L.frame);
            float winW = L.winW, winH = L.winH, winY = L.winY, frameW = L.frameW;
            bool balcony = L.balcony, shutters = L.shutters, curtain = L.curtain, shop = L.shop, panelJoints = L.panelJoints;

            Fill(cv, (float u, float v, int x, int y, out float h, out ColorF c, out float sm, out float me) =>
            {
                float cu = u * 4f, cvv = v * 4f;
                int bx = (int)cu, by = (int)cvv;
                float fu = cu - bx, fv = cvv - by;
                float g = T(n, u, v, 32, 3) * 0.5f + 0.5f;
                float streak = T(n, u, v * 0.2f, 8, 2) * 0.5f + 0.5f;
                int cellId = bx + by * 4;
                float x0 = 0.5f - winW * 0.5f, x1 = 0.5f + winW * 0.5f, y0 = winY, y1 = winY + winH;
                bool inWin = fu > x0 && fu < x1 && fv > y0 && fv < y1;
                bool inFrame = fu > x0 - frameW && fu < x1 + frameW && fv > y0 - frameW && fv < y1 + frameW && !inWin;
                float dirt = Mathx.SmoothStep(0.6f, 0.9f, streak) * 0.15f;
                var wallC = wall * (0.92f + g * 0.08f) * (1f - dirt);
                if (panelJoints)
                {
                    float jx = Math.Min(fu, 1f - fu), jy = Math.Min(fv, 1f - fv);
                    if (jx < 0.012f || jy < 0.012f) wallC = wallC * 0.6f;
                }
                h = 0.8f + g * 0.05f;
                c = wallC;
                sm = 0.12f;
                me = 0f;
                ColorF e = ColorF.Black;
                if (inFrame)
                {
                    h = 0.85f; c = frame; sm = 0.3f;
                }
                else if (inWin)
                {
                    // Glass: sky reflection gradient, curtains/blinds behind some windows.
                    float wy = (fv - y0) / winH;
                    float reflect = 0.08f + wy * 0.06f;
                    var glass = new ColorF(reflect * 0.8f, reflect * 0.9f, reflect * 1.1f);
                    float curtainSide = Rng.Hash01(cellId, seed);
                    if (!curtain && !shop && curtainSide > 0.55f && (fu - x0) / winW < 0.3f) glass = Hex("8E7F6A") * 0.35f;
                    if (curtain)
                    {
                        float mullion = Math.Min(Math.Abs(Mathx.Frac(fu * 3f) - 0.5f), 1f);
                        if (mullion > 0.47f) { c = frame; h = 0.6f; sm = 0.4f; me = 0.8f; }
                        else { c = Hex("2E3B45") * (0.8f + wy * 0.4f); h = 0.55f; sm = 0.95f; me = 0.1f; }
                    }
                    else
                    {
                        // Window cross bar for old houses.
                        bool bar = (id == TexId.FacadeOld || id == TexId.FacadeBaroque || id == TexId.FacadeVilla) &&
                                   (Math.Abs(fu - 0.5f) < 0.012f || Math.Abs(wy - 0.62f) < 0.015f);
                        if (bar) { c = frame; h = 0.62f; sm = 0.3f; }
                        else { c = glass; h = 0.5f; sm = 0.94f; }
                    }
                    bool lit = Rng.Hash01(cellId, seed * 7 + (int)id) > (shop ? 0.2f : 0.62f);
                    if (lit)
                    {
                        float warmth = Rng.Hash01(cellId, 99);
                        e = warmth > 0.8f ? new ColorF(0.75f, 0.85f, 1f) : new ColorF(1f, 0.78f, 0.45f);
                        e = e * (0.6f + 0.4f * Rng.Hash01(cellId, 5));
                    }
                }
                else if (shutters && fv > y0 && fv < y1 && ((fu > x0 - 0.13f && fu < x0 - frameW) || (fu < x1 + 0.13f && fu > x1 + frameW)))
                {
                    float slats = Math.Abs(Mathx.Frac(fv * 60f) - 0.5f);
                    c = Hex("5E6E4E") * (0.8f + slats * 0.4f); h = 0.88f + slats * 0.04f; sm = 0.25f;
                }
                else if (balcony && fv < y0 - frameW && fv > 0.02f && fu > 0.1f && fu < 0.9f && (bx % 2 == 0))
                {
                    // Balcony parapet panels (closed balconies are everywhere on Romanian blocks).
                    float tone = Rng.Hash01(cellId, 31);
                    c = tone > 0.7f ? Hex("A9B7C2") : wallC * 0.95f;
                    h = 1f;
                }
                emit[y * s + x] = e;
            });
        }
    }
}
