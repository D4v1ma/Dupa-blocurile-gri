using System;
using System.Collections.Generic;

namespace Brasov
{
    /// <summary>
    /// Small, fast, deterministic random generator (PCG32). Same sequence on every platform,
    /// which matters because the city, the news and the online server must agree.
    /// </summary>
    public sealed class Rng
    {
        ulong _state;
        const ulong Inc = 1442695040888963407UL;

        public Rng(ulong seed)
        {
            _state = 0;
            NextUInt();
            _state += seed;
            NextUInt();
        }

        public Rng(int seed) : this((ulong)(uint)seed * 0x9E3779B97F4A7C15UL + 0x632BE59BD9B4E019UL) { }

        public uint NextUInt()
        {
            ulong old = _state;
            _state = old * 6364136223846793005UL + Inc;
            uint xorshifted = (uint)(((old >> 18) ^ old) >> 27);
            int rot = (int)(old >> 59);
            return (xorshifted >> rot) | (xorshifted << ((-rot) & 31));
        }

        /// <summary>Uniform float in [0, 1).</summary>
        public float Value => (NextUInt() >> 8) * (1f / 16777216f);

        public double NextDouble() => NextUInt() * (1.0 / 4294967296.0);

        /// <summary>Uniform float in [min, max).</summary>
        public float Range(float min, float max) => min + (max - min) * Value;

        /// <summary>Uniform int in [min, maxExclusive).</summary>
        public int Range(int min, int maxExclusive)
        {
            if (maxExclusive <= min) return min;
            return min + (int)(NextUInt() % (uint)(maxExclusive - min));
        }

        public bool Chance(float probability) => Value < probability;

        public T Pick<T>(IList<T> list) => list[Range(0, list.Count)];

        public T Pick<T>(params T[] items) => items[Range(0, items.Length)];

        /// <summary>Picks an index using relative weights.</summary>
        public int PickWeighted(IList<float> weights)
        {
            float total = 0;
            for (int i = 0; i < weights.Count; i++) total += Math.Max(0, weights[i]);
            if (total <= 0) return 0;
            float r = Value * total;
            for (int i = 0; i < weights.Count; i++)
            {
                r -= Math.Max(0, weights[i]);
                if (r <= 0) return i;
            }
            return weights.Count - 1;
        }

        public void Shuffle<T>(IList<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = Range(0, i + 1);
                T tmp = list[i]; list[i] = list[j]; list[j] = tmp;
            }
        }

        /// <summary>Normally distributed value (Box-Muller).</summary>
        public float Gaussian(float mean = 0f, float stdDev = 1f)
        {
            double u1 = 1.0 - NextDouble();
            double u2 = NextDouble();
            double n = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Sin(2.0 * Math.PI * u2);
            return mean + stdDev * (float)n;
        }

        public V2 InsideCircle(float radius)
        {
            float a = Value * Mathx.TAU;
            float r = radius * (float)Math.Sqrt(Value);
            return new V2((float)Math.Cos(a) * r, (float)Math.Sin(a) * r);
        }

        public int NextSeed() => (int)NextUInt();

        // ---------------- Stateless hashing helpers ----------------

        public static uint Hash(uint x)
        {
            x ^= x >> 16; x *= 0x7feb352dU;
            x ^= x >> 15; x *= 0x846ca68bU;
            x ^= x >> 16;
            return x;
        }

        public static uint Hash(int a, int b) => Hash((uint)a * 0x8da6b343U ^ Hash((uint)b * 0xd8163841U));
        public static uint Hash(int a, int b, int c) => Hash((uint)a * 0x8da6b343U ^ Hash((uint)b * 0xd8163841U ^ Hash((uint)c * 0xcb1ab31fU)));

        /// <summary>Deterministic float in [0,1) from integer coordinates.</summary>
        public static float Hash01(int a, int b) => (Hash(a, b) >> 8) * (1f / 16777216f);
        public static float Hash01(int a, int b, int c) => (Hash(a, b, c) >> 8) * (1f / 16777216f);

        /// <summary>Stable 32 bit hash of a string (FNV-1a), independent of .NET's randomized string hashing.</summary>
        public static int StableHash(string s)
        {
            unchecked
            {
                uint h = 2166136261;
                foreach (char c in s ?? "") { h ^= c; h *= 16777619; }
                return (int)h;
            }
        }
    }
}
