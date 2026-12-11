using System;
using System.Collections.Generic;

namespace Brasov
{
    /// <summary>
    /// Engine independent 2D vector. In the world "x" is east and "y" is north (Unity world Z).
    /// The Core assembly has no UnityEngine reference so it can run on the dedicated server and in tests.
    /// </summary>
    [Serializable]
    public struct V2 : IEquatable<V2>
    {
        public float x, y;

        public V2(float x, float y) { this.x = x; this.y = y; }

        public static readonly V2 Zero = new V2(0, 0);
        public static readonly V2 One = new V2(1, 1);
        public static readonly V2 Up = new V2(0, 1);
        public static readonly V2 Right = new V2(1, 0);

        public float Length => (float)Math.Sqrt(x * x + y * y);
        public float SqrLength => x * x + y * y;

        public V2 Normalized
        {
            get
            {
                float l = Length;
                return l > 1e-6f ? new V2(x / l, y / l) : Zero;
            }
        }

        /// <summary>Perpendicular rotated 90 degrees counter-clockwise (left of the direction).</summary>
        public V2 Perp => new V2(-y, x);

        public static V2 operator +(V2 a, V2 b) => new V2(a.x + b.x, a.y + b.y);
        public static V2 operator -(V2 a, V2 b) => new V2(a.x - b.x, a.y - b.y);
        public static V2 operator -(V2 a) => new V2(-a.x, -a.y);
        public static V2 operator *(V2 a, float s) => new V2(a.x * s, a.y * s);
        public static V2 operator *(float s, V2 a) => new V2(a.x * s, a.y * s);
        public static V2 operator /(V2 a, float s) => new V2(a.x / s, a.y / s);
        public static bool operator ==(V2 a, V2 b) => a.x == b.x && a.y == b.y;
        public static bool operator !=(V2 a, V2 b) => !(a == b);

        public static float Dot(V2 a, V2 b) => a.x * b.x + a.y * b.y;
        public static float Cross(V2 a, V2 b) => a.x * b.y - a.y * b.x;
        public static float Distance(V2 a, V2 b) => (a - b).Length;
        public static float SqrDistance(V2 a, V2 b) => (a - b).SqrLength;
        public static V2 Lerp(V2 a, V2 b, float t) => new V2(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t);

        /// <summary>Rotates counter-clockwise by radians.</summary>
        public V2 Rotate(float radians)
        {
            float c = (float)Math.Cos(radians), s = (float)Math.Sin(radians);
            return new V2(x * c - y * s, x * s + y * c);
        }

        /// <summary>Heading in radians measured from +y (north) clockwise, matching Unity yaw.</summary>
        public float Heading => (float)Math.Atan2(x, y);

        public static V2 FromHeading(float radians) => new V2((float)Math.Sin(radians), (float)Math.Cos(radians));

        public bool Equals(V2 other) => x == other.x && y == other.y;
        public override bool Equals(object obj) => obj is V2 o && Equals(o);
        public override int GetHashCode() => x.GetHashCode() * 397 ^ y.GetHashCode();
        public override string ToString() => $"({x:0.##}, {y:0.##})";
    }

    /// <summary>Engine independent 3D vector (Unity convention: y up).</summary>
    [Serializable]
    public struct V3 : IEquatable<V3>
    {
        public float x, y, z;

        public V3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }

        public static readonly V3 Zero = new V3(0, 0, 0);
        public static readonly V3 One = new V3(1, 1, 1);
        public static readonly V3 Up = new V3(0, 1, 0);
        public static readonly V3 Forward = new V3(0, 0, 1);
        public static readonly V3 Right = new V3(1, 0, 0);

        public float Length => (float)Math.Sqrt(x * x + y * y + z * z);
        public float SqrLength => x * x + y * y + z * z;

        public V3 Normalized
        {
            get
            {
                float l = Length;
                return l > 1e-7f ? new V3(x / l, y / l, z / l) : Zero;
            }
        }

        public V2 XZ => new V2(x, z);

        public static V3 operator +(V3 a, V3 b) => new V3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static V3 operator -(V3 a, V3 b) => new V3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static V3 operator -(V3 a) => new V3(-a.x, -a.y, -a.z);
        public static V3 operator *(V3 a, float s) => new V3(a.x * s, a.y * s, a.z * s);
        public static V3 operator *(float s, V3 a) => new V3(a.x * s, a.y * s, a.z * s);
        public static V3 operator /(V3 a, float s) => new V3(a.x / s, a.y / s, a.z / s);
        public static bool operator ==(V3 a, V3 b) => a.x == b.x && a.y == b.y && a.z == b.z;
        public static bool operator !=(V3 a, V3 b) => !(a == b);

        public static float Dot(V3 a, V3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static V3 Cross(V3 a, V3 b) => new V3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        public static float Distance(V3 a, V3 b) => (a - b).Length;
        public static V3 Lerp(V3 a, V3 b, float t) => new V3(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t);
        public static V3 Scale(V3 a, V3 b) => new V3(a.x * b.x, a.y * b.y, a.z * b.z);

        /// <summary>Rotates around the Y axis by a yaw (radians, clockwise when seen from above, like Unity).</summary>
        public V3 RotateY(float yaw)
        {
            float c = (float)Math.Cos(yaw), s = (float)Math.Sin(yaw);
            return new V3(x * c + z * s, y, -x * s + z * c);
        }

        public static V3 FromXZ(V2 p, float y) => new V3(p.x, y, p.y);

        public bool Equals(V3 other) => x == other.x && y == other.y && z == other.z;
        public override bool Equals(object obj) => obj is V3 o && Equals(o);
        public override int GetHashCode() => (x.GetHashCode() * 397 ^ y.GetHashCode()) * 397 ^ z.GetHashCode();
        public override string ToString() => $"({x:0.##}, {y:0.##}, {z:0.##})";
    }

    /// <summary>RGBA colour with float channels in gamma (sRGB) space unless stated otherwise.</summary>
    [Serializable]
    public struct ColorF
    {
        public float r, g, b, a;
        public ColorF(float r, float g, float b, float a = 1f) { this.r = r; this.g = g; this.b = b; this.a = a; }

        public static ColorF FromHex(string hex)
        {
            hex = hex.TrimStart('#');
            uint v = Convert.ToUInt32(hex, 16);
            if (hex.Length == 6)
                return new ColorF(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f, 1f);
            return new ColorF(((v >> 24) & 255) / 255f, ((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f);
        }

        public static ColorF Lerp(ColorF a, ColorF b, float t) =>
            new ColorF(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, a.a + (b.a - a.a) * t);

        public ColorF Mul(float s) => new ColorF(r * s, g * s, b * s, a);
        public ColorF WithAlpha(float alpha) => new ColorF(r, g, b, alpha);

        public static ColorF operator *(ColorF c, float s) => new ColorF(c.r * s, c.g * s, c.b * s, c.a);
        public static ColorF operator *(ColorF a, ColorF b) => new ColorF(a.r * b.r, a.g * b.g, a.b * b.b, a.a * b.a);
        public static ColorF operator +(ColorF a, ColorF b) => new ColorF(a.r + b.r, a.g + b.g, a.b + b.b, a.a + b.a);

        public static readonly ColorF White = new ColorF(1, 1, 1);
        public static readonly ColorF Black = new ColorF(0, 0, 0);
        public static readonly ColorF Grey = new ColorF(0.5f, 0.5f, 0.5f);
    }

    public static class Mathx
    {
        public const float PI = (float)Math.PI;
        public const float TAU = (float)(Math.PI * 2.0);
        public const float Deg2Rad = PI / 180f;
        public const float Rad2Deg = 180f / PI;

        public static float Clamp(float v, float min, float max) => v < min ? min : (v > max ? max : v);
        public static int Clamp(int v, int min, int max) => v < min ? min : (v > max ? max : v);
        public static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
        public static float Lerp(float a, float b, float t) => a + (b - a) * t;
        public static float LerpClamped(float a, float b, float t) => a + (b - a) * Clamp01(t);
        public static float InverseLerp(float a, float b, float v) => Math.Abs(b - a) < 1e-9f ? 0f : Clamp01((v - a) / (b - a));
        public static float Remap(float v, float a0, float a1, float b0, float b1) => Lerp(b0, b1, InverseLerp(a0, a1, v));
        public static float SmoothStep(float e0, float e1, float x)
        {
            float t = Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }
        public static float Smoother(float t) { t = Clamp01(t); return t * t * t * (t * (t * 6f - 15f) + 10f); }
        public static float Frac(float v) => v - (float)Math.Floor(v);
        public static int FloorToInt(float v) => (int)Math.Floor(v);
        public static int RoundToInt(float v) => (int)Math.Round(v);
        public static float Sqrt(float v) => (float)Math.Sqrt(v);
        public static float Sin(float v) => (float)Math.Sin(v);
        public static float Cos(float v) => (float)Math.Cos(v);
        public static float Atan2(float y, float x) => (float)Math.Atan2(y, x);
        public static float Tan(float v) => (float)Math.Tan(v);
        public static float Asin(float v) => (float)Math.Asin(v);
        public static float Acos(float v) => (float)Math.Acos(v);
        public static float Pow(float v, float p) => (float)Math.Pow(v, p);
        public static float Abs(float v) => v < 0 ? -v : v;
        public static float Sign(float v) => v < 0 ? -1f : 1f;
        public static float Min(float a, float b) => a < b ? a : b;
        public static float Max(float a, float b) => a > b ? a : b;
        public static float Exp(float v) => (float)Math.Exp(v);

        /// <summary>Wraps an angle in radians into [-PI, PI].</summary>
        public static float WrapAngle(float a)
        {
            while (a > PI) a -= TAU;
            while (a < -PI) a += TAU;
            return a;
        }

        public static float MoveTowards(float current, float target, float maxDelta)
        {
            if (Math.Abs(target - current) <= maxDelta) return target;
            return current + Math.Sign(target - current) * maxDelta;
        }

        /// <summary>Distance from point p to segment ab, plus the parameter t of the closest point.</summary>
        public static float DistancePointSegment(V2 p, V2 a, V2 b, out float t)
        {
            V2 ab = b - a;
            float len2 = ab.SqrLength;
            t = len2 < 1e-9f ? 0f : Clamp01(V2.Dot(p - a, ab) / len2);
            V2 c = a + ab * t;
            return V2.Distance(p, c);
        }

        public static bool SegmentsIntersect(V2 p1, V2 p2, V2 q1, V2 q2, out V2 hit)
        {
            hit = V2.Zero;
            V2 r = p2 - p1, s = q2 - q1;
            float den = V2.Cross(r, s);
            if (Math.Abs(den) < 1e-9f) return false;
            float t = V2.Cross(q1 - p1, s) / den;
            float u = V2.Cross(q1 - p1, r) / den;
            if (t < 0 || t > 1 || u < 0 || u > 1) return false;
            hit = p1 + r * t;
            return true;
        }

        public static bool PointInPolygon(V2 p, IList<V2> poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                V2 a = poly[i], b = poly[j];
                if (((a.y > p.y) != (b.y > p.y)) && (p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y + 1e-12f) + a.x))
                    inside = !inside;
            }
            return inside;
        }

        /// <summary>Signed distance to a polygon border: negative inside, positive outside.</summary>
        public static float SignedDistanceToPolygon(V2 p, IList<V2> poly)
        {
            float best = float.MaxValue;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                float d = DistancePointSegment(p, poly[j], poly[i], out _);
                if (d < best) best = d;
            }
            return PointInPolygon(p, poly) ? -best : best;
        }

        public static float PolygonArea(IList<V2> poly)
        {
            float a = 0;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                a += V2.Cross(poly[j], poly[i]);
            return Math.Abs(a) * 0.5f;
        }

        public static void PolygonBounds(IList<V2> poly, out V2 min, out V2 max)
        {
            min = new V2(float.MaxValue, float.MaxValue);
            max = new V2(float.MinValue, float.MinValue);
            foreach (var p in poly)
            {
                if (p.x < min.x) min.x = p.x;
                if (p.y < min.y) min.y = p.y;
                if (p.x > max.x) max.x = p.x;
                if (p.y > max.y) max.y = p.y;
            }
        }

        /// <summary>Catmull-Rom interpolation of a polyline, resampled so points are about 'step' metres apart.</summary>
        public static List<V2> SmoothPolyline(IList<V2> pts, float step)
        {
            var result = new List<V2>();
            if (pts.Count < 2) { result.AddRange(pts); return result; }
            for (int i = 0; i < pts.Count - 1; i++)
            {
                V2 p0 = pts[Math.Max(i - 1, 0)], p1 = pts[i], p2 = pts[i + 1], p3 = pts[Math.Min(i + 2, pts.Count - 1)];
                float segLen = V2.Distance(p1, p2);
                int n = Math.Max(1, (int)Math.Ceiling(segLen / step));
                for (int k = 0; k < n; k++)
                {
                    float t = k / (float)n;
                    result.Add(CatmullRom(p0, p1, p2, p3, t));
                }
            }
            result.Add(pts[pts.Count - 1]);
            return result;
        }

        public static V2 CatmullRom(V2 p0, V2 p1, V2 p2, V2 p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * ((2f * p1) + (-1f * p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-1f * p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        public static float PolylineLength(IList<V2> pts)
        {
            float l = 0;
            for (int i = 1; i < pts.Count; i++) l += V2.Distance(pts[i - 1], pts[i]);
            return l;
        }

        /// <summary>Point at a given distance along a polyline (clamped), with its direction.</summary>
        public static V2 PointAlong(IList<V2> pts, float distance, out V2 dir)
        {
            dir = V2.Up;
            if (pts.Count == 0) return V2.Zero;
            if (pts.Count == 1) return pts[0];
            float acc = 0;
            for (int i = 1; i < pts.Count; i++)
            {
                float seg = V2.Distance(pts[i - 1], pts[i]);
                if (acc + seg >= distance || i == pts.Count - 1)
                {
                    float t = seg > 1e-6f ? Clamp01((distance - acc) / seg) : 0f;
                    dir = (pts[i] - pts[i - 1]).Normalized;
                    return V2.Lerp(pts[i - 1], pts[i], t);
                }
                acc += seg;
            }
            return pts[pts.Count - 1];
        }
    }
}
