using System;

namespace Brasov
{
    /// <summary>
    /// Gradient (Perlin) and cellular (Worley) noise. Supports optional tiling periods so that
    /// generated textures repeat seamlessly. Thread safe (immutable after construction).
    /// </summary>
    public sealed class Noise
    {
        readonly int[] _perm = new int[512];
        readonly int _seed;

        public Noise(int seed)
        {
            _seed = seed;
            var rng = new Rng(seed);
            var p = new int[256];
            for (int i = 0; i < 256; i++) p[i] = i;
            rng.Shuffle(p);
            for (int i = 0; i < 512; i++) _perm[i] = p[i & 255];
        }

        static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

        static float Grad(int hash, float x, float y)
        {
            switch (hash & 7)
            {
                case 0: return x + y;
                case 1: return -x + y;
                case 2: return x - y;
                case 3: return -x - y;
                case 4: return x;
                case 5: return -x;
                case 6: return y;
                default: return -y;
            }
        }

        /// <summary>Perlin noise in roughly [-1, 1]. Period &lt;= 0 means no tiling.</summary>
        public float Perlin(float x, float y, int periodX = 0, int periodY = 0)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
            float xf = x - xi, yf = y - yi;
            int x0 = xi, x1 = xi + 1, y0 = yi, y1 = yi + 1;
            if (periodX > 0) { x0 = Mod(x0, periodX); x1 = Mod(x1, periodX); }
            if (periodY > 0) { y0 = Mod(y0, periodY); y1 = Mod(y1, periodY); }
            x0 &= 255; x1 &= 255; y0 &= 255; y1 &= 255;
            int aa = _perm[_perm[x0] + y0], ab = _perm[_perm[x0] + y1];
            int ba = _perm[_perm[x1] + y0], bb = _perm[_perm[x1] + y1];
            float u = Fade(xf), v = Fade(yf);
            float l1 = Mathx.Lerp(Grad(aa, xf, yf), Grad(ba, xf - 1, yf), u);
            float l2 = Mathx.Lerp(Grad(ab, xf, yf - 1), Grad(bb, xf - 1, yf - 1), u);
            return Mathx.Lerp(l1, l2, v) * 0.7071f * 1.41f;
        }

        static int Mod(int a, int m) { int r = a % m; return r < 0 ? r + m : r; }

        /// <summary>Fractal Brownian motion, result roughly in [-1, 1].</summary>
        public float Fbm(float x, float y, int octaves, float lacunarity = 2f, float gain = 0.5f, int period = 0)
        {
            float sum = 0, amp = 1, norm = 0, freq = 1;
            for (int i = 0; i < octaves; i++)
            {
                int p = period > 0 ? (int)(period * freq) : 0;
                sum += Perlin(x * freq + i * 17.13f * (period > 0 ? 0 : 1), y * freq + i * 31.7f * (period > 0 ? 0 : 1), p, p) * amp;
                norm += amp;
                amp *= gain;
                freq *= lacunarity;
            }
            return sum / norm;
        }

        /// <summary>Ridged multifractal noise in [0, 1]; good for mountain crests and cracks.</summary>
        public float Ridged(float x, float y, int octaves, float lacunarity = 2f, float gain = 0.5f)
        {
            float sum = 0, amp = 0.5f, freq = 1, prev = 1, norm = 0;
            for (int i = 0; i < octaves; i++)
            {
                float n = 1f - Math.Abs(Perlin(x * freq + i * 11.1f, y * freq + i * 7.3f));
                n *= n;
                sum += n * amp * prev;
                norm += amp;
                prev = n;
                amp *= gain;
                freq *= lacunarity;
            }
            return Mathx.Clamp01(sum / norm);
        }

        /// <summary>
        /// Worley (cellular) noise. Returns F1 and F2 distances (in cell units) and a stable id of the nearest cell.
        /// Period &gt; 0 makes it tile.
        /// </summary>
        public void Worley(float x, float y, int period, out float f1, out float f2, out int cellId)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
            f1 = f2 = 99f;
            cellId = 0;
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int cx = xi + dx, cy = yi + dy;
                    int hx = period > 0 ? Mod(cx, period) : cx;
                    int hy = period > 0 ? Mod(cy, period) : cy;
                    float px = cx + Rng.Hash01(hx, hy, _seed);
                    float py = cy + Rng.Hash01(hy, hx, _seed ^ 0x5bd1e995);
                    float ddx = px - x, ddy = py - y;
                    float d = (float)Math.Sqrt(ddx * ddx + ddy * ddy);
                    if (d < f1) { f2 = f1; f1 = d; cellId = (int)Rng.Hash(hx, hy, _seed); }
                    else if (d < f2) f2 = d;
                }
            }
        }

        /// <summary>Cheap smooth value noise in [0,1].</summary>
        public float Value(float x, float y)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
            float xf = x - xi, yf = y - yi;
            float a = Rng.Hash01(xi, yi, _seed), b = Rng.Hash01(xi + 1, yi, _seed);
            float c = Rng.Hash01(xi, yi + 1, _seed), d = Rng.Hash01(xi + 1, yi + 1, _seed);
            float u = Fade(xf), v = Fade(yf);
            return Mathx.Lerp(Mathx.Lerp(a, b, u), Mathx.Lerp(c, d, u), v);
        }
    }
}
