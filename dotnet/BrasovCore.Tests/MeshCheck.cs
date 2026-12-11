using Brasov;
using Brasov.Gfx;

namespace Brasov.Tests
{
    /// <summary>Shared mesh sanity checks.</summary>
    public static class MeshCheck
    {
        /// <summary>
        /// Counts triangles whose winding disagrees with their vertex normals. Unity treats clockwise triangles as
        /// front faces, which for (p0, p1, p2) means Cross(p1 - p0, p2 - p0) points at the viewer.
        /// </summary>
        public static int BadWinding(MeshData m, out int triangles)
        {
            int bad = 0;
            triangles = 0;
            foreach (var kv in m.sub)
            {
                var t = kv.Value;
                for (int i = 0; i + 2 < t.Count; i += 3)
                {
                    triangles++;
                    V3 p0 = m.v[t[i]], p1 = m.v[t[i + 1]], p2 = m.v[t[i + 2]];
                    V3 c = V3.Cross(p1 - p0, p2 - p0);
                    if (c.Length < 1e-9f) continue;
                    V3 ns = m.n[t[i]] + m.n[t[i + 1]] + m.n[t[i + 2]];
                    if (V3.Dot(c, ns) <= 0f) bad++;
                }
            }
            return bad;
        }

        public static bool HasNaN(MeshData m)
        {
            foreach (var p in m.v) if (float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsNaN(p.z)) return true;
            foreach (var n in m.n) if (float.IsNaN(n.x) || float.IsNaN(n.y) || float.IsNaN(n.z)) return true;
            return false;
        }

        public static bool IndicesValid(MeshData m)
        {
            foreach (var kv in m.sub)
                foreach (int i in kv.Value)
                    if (i < 0 || i >= m.v.Count) return false;
            return m.v.Count == m.n.Count && m.v.Count == m.uv.Count;
        }
    }
}
