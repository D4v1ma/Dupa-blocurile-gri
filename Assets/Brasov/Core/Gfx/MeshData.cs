using System;
using System.Collections.Generic;

namespace Brasov.Gfx
{
    /// <summary>
    /// Material slots understood by the runtime material library. A material id is a slot plus a
    /// variant (tint or colour index) so geometry can be split into sub-meshes without knowing
    /// anything about shaders.
    /// </summary>
    public enum MatSlot
    {
        Plaster, PanelConcrete, Brick, Stone, Concrete, ModernFacade, Metal, DarkMetal, Wood, PaintedWood,
        RoofTiles, RoofMetal, RoofFlat, Glass, GlassLit, Frame, Door, Awning, Sign, Shutter,
        Asphalt, Sidewalk, Curb, Cobble, Pavers, LaneMarking, Gravel, RailSteel, Sleepers, Water, Grass,
        Bark, Leaves, Needles, Rock, Snow, Dirt,
        CarPaint, CarGlass, Chrome, Tire, Plastic, HeadLight, TailLight, Interior,
        Emissive, LampGlow, Cloth, Skin, Hair, Rubber,
        FacadeOld, FacadeBaroque, FacadePanel, FacadeModern, FacadeOffice, FacadeVilla, FacadeIndustrial, FacadeShop, FacadeHotel,
        Scaffold, SafetyNet, Fence, Tarp, BillboardAd, Fabric, Gold, BlackChurchStone, Count,
    }

    public static class MatId
    {
        public const int VariantBits = 6;
        public const int MaxVariants = 1 << VariantBits;
        public static int Make(MatSlot slot, int variant = 0) => ((int)slot << VariantBits) | (variant & (MaxVariants - 1));
        public static MatSlot Slot(int id) => (MatSlot)(id >> VariantBits);
        public static int Variant(int id) => id & (MaxVariants - 1);
    }

    public struct V4
    {
        public float x, y, z, w;
        public V4(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
    }

    /// <summary>Position, yaw and scale used to place geometry.</summary>
    public struct Xform
    {
        public V3 pos;
        public float yaw;
        public V3 scale;

        public Xform(V3 pos, float yaw = 0f, float uniformScale = 1f)
        {
            this.pos = pos; this.yaw = yaw; scale = new V3(uniformScale, uniformScale, uniformScale);
        }

        public Xform(V3 pos, float yaw, V3 scale) { this.pos = pos; this.yaw = yaw; this.scale = scale; }

        public static readonly Xform Identity = new Xform(V3.Zero, 0f, 1f);

        public V3 Point(V3 p) => V3.Scale(p, scale).RotateY(yaw) + pos;
        public V3 Dir(V3 d)
        {
            // Normals under non-uniform scale: divide by scale, then renormalise.
            var s = new V3(d.x / (scale.x == 0 ? 1 : scale.x), d.y / (scale.y == 0 ? 1 : scale.y), d.z / (scale.z == 0 ? 1 : scale.z));
            return s.RotateY(yaw).Normalized;
        }
    }

    /// <summary>
    /// Engine-independent mesh: positions, normals, uvs, tangents and one index list per material id.
    /// Built on worker threads and turned into a UnityEngine.Mesh on the main thread.
    /// Winding follows Unity (clockwise front faces). Quad corners are given as seen from the front:
    /// a = bottom-left, b = bottom-right, c = top-right, d = top-left.
    /// </summary>
    public sealed class MeshData
    {
        public readonly List<V3> v;
        public readonly List<V3> n;
        public readonly List<V2> uv;
        public List<V4> tangents;
        public readonly SortedDictionary<int, List<int>> sub = new SortedDictionary<int, List<int>>();
        public string name;

        public MeshData(int capacity = 256)
        {
            v = new List<V3>(capacity);
            n = new List<V3>(capacity);
            uv = new List<V2>(capacity);
        }

        public int VertexCount => v.Count;
        public bool IsEmpty => v.Count == 0;

        public int TriangleCount
        {
            get { int c = 0; foreach (var kv in sub) c += kv.Value.Count / 3; return c; }
        }

        public List<int> Tris(int mat)
        {
            if (!sub.TryGetValue(mat, out var list)) { list = new List<int>(64); sub[mat] = list; }
            return list;
        }

        public void Clear()
        {
            v.Clear(); n.Clear(); uv.Clear(); tangents = null; sub.Clear();
        }

        public int Vert(V3 p, V3 normal, V2 t)
        {
            v.Add(p); n.Add(normal); uv.Add(t);
            return v.Count - 1;
        }

        public void Tri(int mat, int a, int b, int c)
        {
            var t = Tris(mat);
            t.Add(a); t.Add(b); t.Add(c);
        }

        public static V3 FaceNormal(V3 a, V3 b, V3 d) => V3.Cross(d - a, b - a).Normalized;

        public void Quad(int mat, V3 a, V3 b, V3 c, V3 d, V2 ua, V2 ub, V2 uc, V2 ud)
        {
            var nn = FaceNormal(a, b, d);
            if (nn.SqrLength < 1e-12f) nn = FaceNormal(a, c, d);
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            n.Add(nn); n.Add(nn); n.Add(nn); n.Add(nn);
            uv.Add(ua); uv.Add(ub); uv.Add(uc); uv.Add(ud);
            var t = Tris(mat);
            t.Add(i); t.Add(i + 3); t.Add(i + 2);
            t.Add(i); t.Add(i + 2); t.Add(i + 1);
        }

        /// <summary>Quad with UVs in metres divided by <paramref name="uvScale"/>, measured along a→b and a→d, offset by (u0, v0).</summary>
        public void QuadUV(int mat, V3 a, V3 b, V3 c, V3 d, float uvScale, float u0 = 0f, float v0 = 0f)
        {
            float w = V3.Distance(a, b) / uvScale, h = V3.Distance(a, d) / uvScale;
            float wt = V3.Distance(d, c) / uvScale;
            Quad(mat, a, b, c, d, new V2(u0, v0), new V2(u0 + w, v0), new V2(u0 + wt, v0 + h), new V2(u0, v0 + h));
        }

        /// <summary>Quad mapped in world space: walls by (along, height), floors by (x, z).</summary>
        public void QuadWorld(int mat, V3 a, V3 b, V3 c, V3 d, float uvScale)
        {
            var nn = FaceNormal(a, b, d);
            Quad(mat, a, b, c, d, WorldUV(a, nn, uvScale), WorldUV(b, nn, uvScale), WorldUV(c, nn, uvScale), WorldUV(d, nn, uvScale));
        }

        public static V2 WorldUV(V3 p, V3 normal, float s)
        {
            float ax = Math.Abs(normal.x), ay = Math.Abs(normal.y), az = Math.Abs(normal.z);
            if (ay >= ax && ay >= az) return new V2(p.x / s, p.z / s);
            if (ax >= az) return new V2((normal.x > 0 ? -p.z : p.z) / s, p.y / s);
            return new V2((normal.z > 0 ? p.x : -p.x) / s, p.y / s);
        }

        /// <summary>Quad that faces <paramref name="outward"/> whatever order the corners come in.</summary>
        public void QuadFacing(int mat, V3 a, V3 b, V3 c, V3 d, V3 outward, float uvScale = 1f)
        {
            var nrm = FaceNormal(a, b, d);
            if (V3.Dot(nrm, outward) < 0) QuadUV(mat, b, a, d, c, uvScale);
            else QuadUV(mat, a, b, c, d, uvScale);
        }

        /// <summary>Triangle that faces <paramref name="outward"/>, with world-projected UVs.</summary>
        public void TriFacing(int mat, V3 a, V3 b, V3 c, V3 outward, float uvScale = 1f)
        {
            var nrm = V3.Cross(b - a, c - a).Normalized;
            if (V3.Dot(nrm, outward) < 0) { var t = b; b = c; c = t; nrm = -nrm; }
            int i0 = Vert(a, nrm, WorldUV(a, nrm, uvScale));
            int i1 = Vert(b, nrm, WorldUV(b, nrm, uvScale));
            int i2 = Vert(c, nrm, WorldUV(c, nrm, uvScale));
            Tri(mat, i0, i1, i2);
        }

        /// <summary>Flat polygon in an arbitrary plane given by origin + u/v axes, facing <paramref name="normal"/>.</summary>
        public void PlanarPolygon(int mat, IList<V2> poly, V3 origin, V3 uAxis, V3 vAxis, V3 normal, float uvScale = 1f)
        {
            var idx = Triangulate(poly);
            if (idx == null) return;
            int start = v.Count;
            foreach (var p in poly) Vert(origin + uAxis * p.x + vAxis * p.y, normal, new V2(p.x / uvScale, p.y / uvScale));
            // Triangulate emits triangles clockwise in (u, v); whether that faces +normal depends on the axes' handedness.
            bool flip = V3.Dot(V3.Cross(vAxis, uAxis), normal) < 0;
            var t = Tris(mat);
            for (int i = 0; i < idx.Count; i += 3)
            {
                if (!flip) { t.Add(start + idx[i]); t.Add(start + idx[i + 1]); t.Add(start + idx[i + 2]); }
                else { t.Add(start + idx[i]); t.Add(start + idx[i + 2]); t.Add(start + idx[i + 1]); }
            }
        }

        /// <summary>Double-sided quad (two faces).</summary>
        public void QuadDouble(int mat, V3 a, V3 b, V3 c, V3 d, float uvScale)
        {
            QuadUV(mat, a, b, c, d, uvScale);
            QuadUV(mat, b, a, d, c, uvScale);
        }

        /// <summary>Axis-aligned (in local yaw frame) box. center is the centre of the bottom face.</summary>
        public void Box(int mat, V3 bottomCenter, V3 size, float yaw = 0f, float uvScale = 1f, bool bottom = false, bool top = true)
        {
            float hx = size.x * 0.5f, hz = size.z * 0.5f, h = size.y;
            V3 P(float x, float y, float z) => new V3(x, y, z).RotateY(yaw) + bottomCenter;
            V3 p000 = P(-hx, 0, -hz), p100 = P(hx, 0, -hz), p110 = P(hx, h, -hz), p010 = P(-hx, h, -hz);
            V3 p001 = P(-hx, 0, hz), p101 = P(hx, 0, hz), p111 = P(hx, h, hz), p011 = P(-hx, h, hz);
            QuadUV(mat, p000, p100, p110, p010, uvScale);            // -z (back of local frame)
            QuadUV(mat, p101, p001, p011, p111, uvScale);            // +z
            QuadUV(mat, p001, p000, p010, p011, uvScale);            // -x
            QuadUV(mat, p100, p101, p111, p110, uvScale);            // +x
            if (top) QuadUV(mat, p010, p110, p111, p011, uvScale);   // top
            if (bottom) QuadUV(mat, p001, p101, p100, p000, uvScale);
        }

        /// <summary>Box between two y levels with a given local frame (right, forward) and half sizes.</summary>
        public void OrientedBox(int mat, V3 center, V3 right, V3 up, V3 fwd, float hx, float hy, float hz, float uvScale = 1f)
        {
            V3 P(float x, float y, float z) => center + right * x + up * y + fwd * z;
            V3 p000 = P(-hx, -hy, -hz), p100 = P(hx, -hy, -hz), p110 = P(hx, hy, -hz), p010 = P(-hx, hy, -hz);
            V3 p001 = P(-hx, -hy, hz), p101 = P(hx, -hy, hz), p111 = P(hx, hy, hz), p011 = P(-hx, hy, hz);
            QuadUV(mat, p000, p100, p110, p010, uvScale);
            QuadUV(mat, p101, p001, p011, p111, uvScale);
            QuadUV(mat, p001, p000, p010, p011, uvScale);
            QuadUV(mat, p100, p101, p111, p110, uvScale);
            QuadUV(mat, p010, p110, p111, p011, uvScale);
            QuadUV(mat, p001, p101, p100, p000, uvScale);
        }

        /// <summary>Vertical cylinder or cone frustum with smooth sides.</summary>
        public void Cylinder(int mat, V3 basePos, float radius, float height, int segments, bool capTop = true, float radiusTop = -1f, bool capBottom = false, float uvScale = 1f)
        {
            if (radiusTop < 0) radiusTop = radius;
            int start = v.Count;
            float slope = (radius - radiusTop) / Math.Max(height, 1e-4f);
            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathx.TAU;
                float s = Mathx.Sin(a), c = Mathx.Cos(a);
                var nrm = new V3(s, slope, c).Normalized;
                float u = i / (float)segments * Mathx.TAU * radius / uvScale;
                Vert(basePos + new V3(s * radius, 0, c * radius), nrm, new V2(u, 0));
                Vert(basePos + new V3(s * radiusTop, height, c * radiusTop), nrm, new V2(u, height / uvScale));
            }
            var t = Tris(mat);
            for (int i = 0; i < segments; i++)
            {
                int i0 = start + i * 2;
                t.Add(i0); t.Add(i0 + 3); t.Add(i0 + 1);
                t.Add(i0); t.Add(i0 + 2); t.Add(i0 + 3);
            }
            if (capTop && radiusTop > 0) Disc(mat, basePos + new V3(0, height, 0), radiusTop, segments, true, uvScale);
            if (capBottom && radius > 0) Disc(mat, basePos, radius, segments, false, uvScale);
        }

        public void Disc(int mat, V3 center, float radius, int segments, bool up, float uvScale = 1f)
        {
            var nrm = up ? V3.Up : -V3.Up;
            int c = Vert(center, nrm, new V2(center.x / uvScale, center.z / uvScale));
            int first = v.Count;
            for (int i = 0; i < segments; i++)
            {
                float a = i / (float)segments * Mathx.TAU;
                var p = center + new V3(Mathx.Sin(a) * radius, 0, Mathx.Cos(a) * radius);
                Vert(p, nrm, new V2(p.x / uvScale, p.z / uvScale));
            }
            var t = Tris(mat);
            for (int i = 0; i < segments; i++)
            {
                int a = first + i, b = first + (i + 1) % segments;
                if (up) { t.Add(c); t.Add(a); t.Add(b); }
                else { t.Add(c); t.Add(b); t.Add(a); }
            }
        }

        /// <summary>Cylinder between two arbitrary points (poles, limbs, cables).</summary>
        public void Tube(int mat, V3 a, V3 b, float ra, float rb, int segments, bool caps = false, float uvScale = 1f)
        {
            V3 axis = b - a;
            float len = axis.Length;
            if (len < 1e-5f) return;
            V3 dir = axis / len;
            V3 refV = Math.Abs(dir.y) < 0.95f ? V3.Up : V3.Right;
            V3 u = V3.Cross(refV, dir).Normalized;
            V3 w = V3.Cross(dir, u);
            int start = v.Count;
            float slope = (ra - rb) / len;
            for (int i = 0; i <= segments; i++)
            {
                float ang = i / (float)segments * Mathx.TAU;
                V3 radial = u * Mathx.Cos(ang) + w * Mathx.Sin(ang);
                V3 nrm = (radial + dir * slope).Normalized;
                float uu = i / (float)segments * Mathx.TAU * ra / uvScale;
                Vert(a + radial * ra, nrm, new V2(uu, 0));
                Vert(b + radial * rb, nrm, new V2(uu, len / uvScale));
            }
            var t = Tris(mat);
            for (int i = 0; i < segments; i++)
            {
                int i0 = start + i * 2;
                t.Add(i0); t.Add(i0 + 3); t.Add(i0 + 1);
                t.Add(i0); t.Add(i0 + 2); t.Add(i0 + 3);
            }
            if (caps)
            {
                CapAt(mat, b, dir, u, w, rb, segments);
                CapAt(mat, a, -dir, w, u, ra, segments);
            }
        }

        void CapAt(int mat, V3 c, V3 nrm, V3 u, V3 w, float r, int segments)
        {
            int ci = Vert(c, nrm, new V2(0.5f, 0.5f));
            int first = v.Count;
            for (int i = 0; i < segments; i++)
            {
                float ang = i / (float)segments * Mathx.TAU;
                Vert(c + (u * Mathx.Cos(ang) + w * Mathx.Sin(ang)) * r, nrm, new V2(0.5f + 0.5f * Mathx.Cos(ang), 0.5f + 0.5f * Mathx.Sin(ang)));
            }
            var t = Tris(mat);
            for (int i = 0; i < segments; i++)
            {
                t.Add(ci); t.Add(first + i); t.Add(first + (i + 1) % segments);
            }
        }

        /// <summary>UV ellipsoid with smooth normals. Optional noise displacement for organic shapes.</summary>
        public void Sphere(int mat, V3 center, V3 radii, int rings, int segments, Func<V3, float> displace = null, float uvScale = 1f)
        {
            int start = v.Count;
            for (int r = 0; r <= rings; r++)
            {
                float phi = r / (float)rings * Mathx.PI;
                float sy = Mathx.Cos(phi), sr = Mathx.Sin(phi);
                for (int s = 0; s <= segments; s++)
                {
                    float th = s / (float)segments * Mathx.TAU;
                    var dir = new V3(Mathx.Sin(th) * sr, sy, Mathx.Cos(th) * sr);
                    float k = displace != null ? displace(dir) : 1f;
                    var p = center + new V3(dir.x * radii.x, dir.y * radii.y, dir.z * radii.z) * k;
                    var nrm = new V3(dir.x / radii.x, dir.y / radii.y, dir.z / radii.z).Normalized;
                    Vert(p, nrm, new V2(s / (float)segments * Mathx.TAU * radii.x / uvScale, (1f - r / (float)rings) * Mathx.PI * radii.y / uvScale));
                }
            }
            var t = Tris(mat);
            int row = segments + 1;
            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < segments; s++)
                {
                    int a = start + r * row + s, b = a + 1, c = a + row, d = c + 1;
                    if (r != 0) { t.Add(a); t.Add(c); t.Add(b); }
                    if (r != rings - 1) { t.Add(b); t.Add(c); t.Add(d); }
                }
            }
        }

        /// <summary>Low-poly icosphere-like blob (octahedron subdivided once) - cheap tree crowns and rocks.</summary>
        public void Blob(int mat, V3 center, V3 radii, int seed, float roughness, float uvScale = 1f, int subdivisions = 1)
        {
            var verts = new List<V3>
            {
                new V3(1, 0, 0), new V3(-1, 0, 0), new V3(0, 1, 0), new V3(0, -1, 0), new V3(0, 0, 1), new V3(0, 0, -1),
            };
            var faces = new List<int> { 2, 4, 0, 2, 0, 5, 2, 5, 1, 2, 1, 4, 3, 0, 4, 3, 5, 0, 3, 1, 5, 3, 4, 1 };
            for (int s = 0; s < subdivisions; s++)
            {
                var mid = new Dictionary<long, int>();
                var nf = new List<int>(faces.Count * 4);
                int Mid(int i, int j)
                {
                    long key = i < j ? ((long)i << 32) | (uint)j : ((long)j << 32) | (uint)i;
                    if (mid.TryGetValue(key, out int m)) return m;
                    verts.Add((verts[i] + verts[j]).Normalized);
                    mid[key] = verts.Count - 1;
                    return verts.Count - 1;
                }
                for (int f = 0; f < faces.Count; f += 3)
                {
                    int a = faces[f], b = faces[f + 1], c = faces[f + 2];
                    int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    nf.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                faces = nf;
            }
            int start = v.Count;
            for (int i = 0; i < verts.Count; i++)
            {
                var d = verts[i];
                float k = 1f + (Rng.Hash01(seed, i) - 0.5f) * 2f * roughness;
                var p = center + new V3(d.x * radii.x, d.y * radii.y, d.z * radii.z) * k;
                var nrm = new V3(d.x / radii.x, d.y / radii.y, d.z / radii.z).Normalized;
                Vert(p, nrm, new V2((d.x + d.z) * radii.x / uvScale, d.y * radii.y / uvScale));
            }
            var t = Tris(mat);
            // The octahedron faces above are already clockwise seen from outside (front-facing in Unity).
            for (int f = 0; f < faces.Count; f += 3)
            {
                t.Add(start + faces[f]); t.Add(start + faces[f + 1]); t.Add(start + faces[f + 2]);
            }
        }

        /// <summary>Prism from a polygon (any winding) between y0 and y1.</summary>
        public void Extrude(int mat, IList<V2> poly, float y0, float y1, bool capTop, int capMat = -1, float uvScale = 1f)
        {
            bool ccw = Mathx.PolygonArea(poly) > 0; // positive = counter-clockwise in (x, north)
            int cnt = poly.Count;
            float u = 0;
            for (int i = 0; i < cnt; i++)
            {
                V2 p0 = poly[i], p1 = poly[(i + 1) % cnt];
                if (!ccw) { var tmp = p0; p0 = p1; p1 = tmp; }
                float len = V2.Distance(p0, p1);
                // Seen from outside a counter-clockwise polygon the edge p0->p1 runs left-to-right.
                var a = V3.FromXZ(p0, y0); var b = V3.FromXZ(p1, y0); var c = V3.FromXZ(p1, y1); var d = V3.FromXZ(p0, y1);
                Quad(mat, a, b, c, d, new V2(u / uvScale, y0 / uvScale), new V2((u + len) / uvScale, y0 / uvScale), new V2((u + len) / uvScale, y1 / uvScale), new V2(u / uvScale, y1 / uvScale));
                u += len;
            }
            if (capTop) Polygon(capMat >= 0 ? capMat : mat, poly, y1, true, uvScale);
        }

        /// <summary>Flat polygon (ear clipping), facing up or down. UVs in world space.</summary>
        public void Polygon(int mat, IList<V2> poly, float y, bool up, float uvScale = 1f, Func<V2, float> heightAt = null)
        {
            var idx = Triangulate(poly);
            if (idx == null) return;
            int start = v.Count;
            var nrm = up ? V3.Up : -V3.Up;
            foreach (var p in poly)
            {
                float py = heightAt != null ? heightAt(p) : y;
                Vert(new V3(p.x, py, p.y), nrm, new V2(p.x / uvScale, p.y / uvScale));
            }
            var t = Tris(mat);
            for (int i = 0; i < idx.Count; i += 3)
            {
                // Triangulate returns triangles that are clockwise seen from above (front-facing upwards in Unity).
                if (up) { t.Add(start + idx[i]); t.Add(start + idx[i + 1]); t.Add(start + idx[i + 2]); }
                else { t.Add(start + idx[i]); t.Add(start + idx[i + 2]); t.Add(start + idx[i + 1]); }
            }
        }

        /// <summary>
        /// Ear-clipping triangulation. Returns triangle indices wound clockwise in (x, north) space, which is
        /// front-facing when viewed from above in Unity.
        /// </summary>
        public static List<int> Triangulate(IList<V2> poly)
        {
            int n = poly.Count;
            if (n < 3) return null;
            var idx = new List<int>(n);
            bool ccw = Mathx.PolygonArea(poly) > 0;
            for (int i = 0; i < n; i++) idx.Add(ccw ? i : n - 1 - i);
            var result = new List<int>((n - 2) * 3);
            int guard = 0;
            while (idx.Count > 3 && guard++ < n * n)
            {
                bool clipped = false;
                for (int i = 0; i < idx.Count; i++)
                {
                    int i0 = idx[(i + idx.Count - 1) % idx.Count], i1 = idx[i], i2 = idx[(i + 1) % idx.Count];
                    V2 a = poly[i0], b = poly[i1], c = poly[i2];
                    if (V2.Cross(b - a, c - b) <= 1e-7f) continue; // reflex
                    bool inside = false;
                    for (int k = 0; k < idx.Count; k++)
                    {
                        int ik = idx[k];
                        if (ik == i0 || ik == i1 || ik == i2) continue;
                        if (PointInTri(poly[ik], a, b, c)) { inside = true; break; }
                    }
                    if (inside) continue;
                    // The ear (i0, i1, i2) is counter-clockwise; emit it clockwise for Unity.
                    result.Add(i0); result.Add(i2); result.Add(i1);
                    idx.RemoveAt(i);
                    clipped = true;
                    break;
                }
                if (!clipped) break;
            }
            if (idx.Count == 3) { result.Add(idx[0]); result.Add(idx[2]); result.Add(idx[1]); }
            return result;
        }

        static bool PointInTri(V2 p, V2 a, V2 b, V2 c)
        {
            float d1 = V2.Cross(b - a, p - a), d2 = V2.Cross(c - b, p - b), d3 = V2.Cross(a - c, p - c);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }

        /// <summary>Ribbon between two polylines (roads, rails, curbs). Both lists must have the same length.</summary>
        public void Strip(int mat, IList<V3> left, IList<V3> right, IList<float> vCoord, float uLeft, float uRight)
        {
            int start = v.Count;
            for (int i = 0; i < left.Count; i++)
            {
                V3 along = i + 1 < left.Count ? left[i + 1] - left[i] : left[i] - left[i - 1];
                V3 across = right[i] - left[i];
                var nrm = V3.Cross(along, across).Normalized;
                if (nrm.y < 0) nrm = -nrm;
                Vert(left[i], nrm, new V2(uLeft, vCoord[i]));
                Vert(right[i], nrm, new V2(uRight, vCoord[i]));
            }
            var t = Tris(mat);
            for (int i = 0; i < left.Count - 1; i++)
            {
                int a = start + i * 2, b = a + 1, c = a + 2, d = a + 3;
                // left -> right across, increasing index forward; seen from above clockwise is a, c, d / a, d, b.
                if (IsClockwiseFromAbove(left[i], left[i + 1], right[i + 1]))
                {
                    t.Add(a); t.Add(c); t.Add(d);
                    t.Add(a); t.Add(d); t.Add(b);
                }
                else
                {
                    t.Add(a); t.Add(d); t.Add(c);
                    t.Add(a); t.Add(b); t.Add(d);
                }
            }
        }

        /// <summary>In Unity (left-handed, y up) a triangle is front-facing from above when its XZ winding is clockwise.</summary>
        public static bool IsClockwiseFromAbove(V3 a, V3 b, V3 c)
        {
            // Cross in (x, z) treating z as "up" on the page: negative = clockwise.
            float cross = (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x);
            return cross < 0;
        }

        public void Append(MeshData other, Xform x, int matOverride = -1)
        {
            int start = v.Count;
            bool identityScale = x.scale.x == 1 && x.scale.y == 1 && x.scale.z == 1;
            bool mirrored = x.scale.x * x.scale.y * x.scale.z < 0;
            for (int i = 0; i < other.v.Count; i++)
            {
                v.Add(x.Point(other.v[i]));
                n.Add(identityScale ? other.n[i].RotateY(x.yaw) : x.Dir(other.n[i]));
                uv.Add(other.uv[i]);
            }
            foreach (var kv in other.sub)
            {
                var t = Tris(matOverride >= 0 ? matOverride : kv.Key);
                var src = kv.Value;
                for (int i = 0; i < src.Count; i += 3)
                {
                    if (mirrored) { t.Add(src[i] + start); t.Add(src[i + 2] + start); t.Add(src[i + 1] + start); }
                    else { t.Add(src[i] + start); t.Add(src[i + 1] + start); t.Add(src[i + 2] + start); }
                }
            }
        }

        public void Append(MeshData other) => Append(other, Xform.Identity);

        /// <summary>Replaces every sub-mesh material id with another (e.g. paint colours).</summary>
        public void RemapMaterial(int from, int to)
        {
            if (!sub.TryGetValue(from, out var list) || from == to) return;
            sub.Remove(from);
            Tris(to).AddRange(list);
        }

        public void Translate(V3 d)
        {
            for (int i = 0; i < v.Count; i++) v[i] = v[i] + d;
        }

        public void Bounds(out V3 min, out V3 max)
        {
            min = new V3(float.MaxValue, float.MaxValue, float.MaxValue);
            max = new V3(float.MinValue, float.MinValue, float.MinValue);
            foreach (var p in v)
            {
                if (p.x < min.x) min.x = p.x; if (p.y < min.y) min.y = p.y; if (p.z < min.z) min.z = p.z;
                if (p.x > max.x) max.x = p.x; if (p.y > max.y) max.y = p.y; if (p.z > max.z) max.z = p.z;
            }
            if (v.Count == 0) { min = max = V3.Zero; }
        }

        /// <summary>Per-vertex tangents (needed for normal maps). Safe to call from worker threads.</summary>
        public void ComputeTangents()
        {
            int count = v.Count;
            var tan1 = new V3[count];
            var tan2 = new V3[count];
            foreach (var kv in sub)
            {
                var t = kv.Value;
                for (int i = 0; i < t.Count; i += 3)
                {
                    int i1 = t[i], i2 = t[i + 1], i3 = t[i + 2];
                    V3 v1 = v[i1], v2 = v[i2], v3 = v[i3];
                    V2 w1 = uv[i1], w2 = uv[i2], w3 = uv[i3];
                    float x1 = v2.x - v1.x, x2 = v3.x - v1.x, y1 = v2.y - v1.y, y2 = v3.y - v1.y, z1 = v2.z - v1.z, z2 = v3.z - v1.z;
                    float s1 = w2.x - w1.x, s2 = w3.x - w1.x, t1 = w2.y - w1.y, t2 = w3.y - w1.y;
                    float div = s1 * t2 - s2 * t1;
                    float r = Math.Abs(div) < 1e-12f ? 0f : 1f / div;
                    var sdir = new V3((t2 * x1 - t1 * x2) * r, (t2 * y1 - t1 * y2) * r, (t2 * z1 - t1 * z2) * r);
                    var tdir = new V3((s1 * x2 - s2 * x1) * r, (s1 * y2 - s2 * y1) * r, (s1 * z2 - s2 * z1) * r);
                    tan1[i1] += sdir; tan1[i2] += sdir; tan1[i3] += sdir;
                    tan2[i1] += tdir; tan2[i2] += tdir; tan2[i3] += tdir;
                }
            }
            tangents = new List<V4>(count);
            for (int i = 0; i < count; i++)
            {
                V3 nn = n[i], tt = tan1[i];
                V3 tg = (tt - nn * V3.Dot(nn, tt));
                if (tg.SqrLength < 1e-12f)
                {
                    tg = V3.Cross(nn, Math.Abs(nn.y) < 0.99f ? V3.Up : V3.Right);
                }
                tg = tg.Normalized;
                // Unity reconstructs the bitangent as cross(normal, tangent) * w, pointing towards +v.
                float w = V3.Dot(V3.Cross(nn, tt), tan2[i]) < 0f ? -1f : 1f;
                tangents.Add(new V4(tg.x, tg.y, tg.z, w));
            }
        }

        /// <summary>Removes sub-meshes with no triangles.</summary>
        /// <summary>Drops zero-area triangles and empty material groups (vertices are kept).</summary>
        public void Compact()
        {
            var empty = new List<int>();
            foreach (var kv in sub)
            {
                var t = kv.Value;
                int w = 0;
                for (int i = 0; i + 2 < t.Count; i += 3)
                {
                    V3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                    if (V3.Cross(b - a, c - a).SqrLength < 1e-14f) continue;
                    t[w++] = t[i]; t[w++] = t[i + 1]; t[w++] = t[i + 2];
                }
                if (w < t.Count) t.RemoveRange(w, t.Count - w);
                if (t.Count == 0) empty.Add(kv.Key);
            }
            foreach (var k in empty) sub.Remove(k);
        }
    }
}
