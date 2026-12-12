using System.Collections.Generic;
using Brasov;
using Brasov.Gfx;
using UnityEngine;
using UnityEngine.Rendering;

namespace Brasov.Game
{
    /// <summary>Conversions between the engine-independent core types and Unity types.</summary>
    public static class UnityConvert
    {
        public static Vector3 ToUnity(this V3 v) => new Vector3(v.x, v.y, v.z);
        public static Vector2 ToUnity(this V2 v) => new Vector2(v.x, v.y);
        /// <summary>A map point (x east, y north) at a height, in Unity space (x, height, z = north).</summary>
        public static Vector3 ToWorld(this V2 p, float height) => new Vector3(p.x, height, p.y);
        public static V2 ToMap(this Vector3 v) => new V2(v.x, v.z);
        public static V3 ToV3(this Vector3 v) => new V3(v.x, v.y, v.z);
        public static Color ToUnity(this ColorF c) => new Color(c.r, c.g, c.b, c.a);
        /// <summary>Core yaw (radians, clockwise from north) as a Unity rotation.</summary>
        public static Quaternion YawRotation(float radians) => Quaternion.Euler(0f, radians * Mathf.Rad2Deg, 0f);
        /// <summary>Yaw in radians (clockwise from north) of a Unity forward vector.</summary>
        public static float YawOf(Vector3 forward) => Mathf.Atan2(forward.x, forward.z);
    }

    /// <summary>
    /// A <see cref="MeshData"/> converted to Unity arrays. <see cref="From"/> runs on worker threads (no engine calls);
    /// <see cref="ToMesh"/> runs on the main thread and is cheap.
    /// </summary>
    public sealed class MeshArrays
    {
        public string name;
        public Vector3[] vertices;
        public Vector3[] normals;
        public Vector2[] uv;
        public Vector4[] tangents;
        public int[][] triangles;
        public int[] materials;
        public Bounds bounds;

        public int VertexCount => vertices?.Length ?? 0;
        public bool IsEmpty => vertices == null || vertices.Length == 0;

        public static MeshArrays From(MeshData m, bool tangents = true)
        {
            var a = new MeshArrays { name = m.name ?? "mesh" };
            int n = m.v.Count;
            a.vertices = new Vector3[n];
            a.normals = new Vector3[n];
            a.uv = new Vector2[n];
            var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var max = -min;
            for (int i = 0; i < n; i++)
            {
                var p = m.v[i];
                var v = new Vector3(p.x, p.y, p.z);
                a.vertices[i] = v;
                min = Vector3.Min(min, v);
                max = Vector3.Max(max, v);
                var q = m.n[i];
                a.normals[i] = new Vector3(q.x, q.y, q.z);
                var t = m.uv[i];
                a.uv[i] = new Vector2(t.x, t.y);
            }
            a.bounds = n > 0 ? new Bounds((min + max) * 0.5f, max - min) : new Bounds();
            a.triangles = new int[m.sub.Count][];
            a.materials = new int[m.sub.Count];
            int s = 0;
            foreach (var kv in m.sub)
            {
                a.materials[s] = kv.Key;
                a.triangles[s] = kv.Value.ToArray();
                s++;
            }
            if (tangents && n > 0)
            {
                if (m.tangents != null && m.tangents.Count == n)
                {
                    a.tangents = new Vector4[n];
                    for (int i = 0; i < n; i++) { var t = m.tangents[i]; a.tangents[i] = new Vector4(t.x, t.y, t.z, t.w); }
                }
                else a.tangents = ComputeTangents(a.vertices, a.normals, a.uv, a.triangles);
            }
            return a;
        }

        /// <summary>Per-vertex tangents from UV gradients (Lengyel), orthogonalised against the normal.</summary>
        public static Vector4[] ComputeTangents(Vector3[] v, Vector3[] n, Vector2[] uv, int[][] tris)
        {
            int count = v.Length;
            var tan = new Vector3[count];
            var bit = new Vector3[count];
            foreach (var list in tris)
            {
                for (int i = 0; i + 2 < list.Length; i += 3)
                {
                    int i0 = list[i], i1 = list[i + 1], i2 = list[i + 2];
                    Vector3 e1 = v[i1] - v[i0], e2 = v[i2] - v[i0];
                    Vector2 d1 = uv[i1] - uv[i0], d2 = uv[i2] - uv[i0];
                    float det = d1.x * d2.y - d2.x * d1.y;
                    if (Mathf.Abs(det) < 1e-12f) continue;
                    float r = 1f / det;
                    var sdir = (e1 * d2.y - e2 * d1.y) * r;
                    var tdir = (e2 * d1.x - e1 * d2.x) * r;
                    tan[i0] += sdir; tan[i1] += sdir; tan[i2] += sdir;
                    bit[i0] += tdir; bit[i1] += tdir; bit[i2] += tdir;
                }
            }
            var result = new Vector4[count];
            for (int i = 0; i < count; i++)
            {
                var nn = n[i];
                var t = tan[i];
                t = (t - nn * Vector3.Dot(nn, t));
                if (t.sqrMagnitude < 1e-12f)
                {
                    // No usable UVs: any vector perpendicular to the normal.
                    t = Vector3.Cross(nn, Mathf.Abs(nn.y) < 0.99f ? Vector3.up : Vector3.right);
                }
                t.Normalize();
                float w = Vector3.Dot(Vector3.Cross(nn, t), bit[i]) < 0f ? -1f : 1f;
                result[i] = new Vector4(t.x, t.y, t.z, w);
            }
            return result;
        }

        public Mesh ToMesh(Mesh reuse = null)
        {
            var mesh = reuse != null ? reuse : new Mesh();
            mesh.Clear();
            mesh.name = name;
            mesh.indexFormat = VertexCount > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uv;
            if (tangents != null) mesh.tangents = tangents;
            mesh.subMeshCount = triangles.Length;
            for (int i = 0; i < triangles.Length; i++) mesh.SetTriangles(triangles[i], i, false);
            mesh.bounds = bounds;
            return mesh;
        }

        /// <summary>Materials for each sub-mesh, in order.</summary>
        public Material[] Materials(MaterialLibrary lib)
        {
            var mats = new Material[materials.Length];
            for (int i = 0; i < mats.Length; i++) mats[i] = lib.Get(materials[i]);
            return mats;
        }
    }

    /// <summary>Small helpers for building scene objects from code.</summary>
    public static class SceneUtil
    {
        public static GameObject MeshObject(string name, Transform parent, Mesh mesh, Material[] mats, ShadowCastingMode shadows = ShadowCastingMode.On, int layer = 0)
        {
            var go = new GameObject(name);
            go.layer = layer;
            if (parent != null) go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mats;
            r.shadowCastingMode = shadows;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.BlendProbesAndSkybox;
            return go;
        }

        public static void Destroy(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o);
        }

        public static void DestroyChildren(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--) Destroy(t.GetChild(i).gameObject);
        }

        static readonly List<Material> TmpMats = new List<Material>();

        /// <summary>Replaces one material on every renderer below <paramref name="root"/>.</summary>
        public static void SwapMaterial(GameObject root, Material from, Material to)
        {
            if (root == null || from == null || to == null || from == to) return;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                TmpMats.Clear();
                r.GetSharedMaterials(TmpMats);
                bool changed = false;
                for (int i = 0; i < TmpMats.Count; i++)
                    if (TmpMats[i] == from) { TmpMats[i] = to; changed = true; }
                if (changed) r.sharedMaterials = TmpMats.ToArray();
            }
        }
    }
}

namespace Brasov.Game
{
    /// <summary>Rigidbody members renamed in Unity 6 (velocity → linearVelocity, drag → linearDamping).</summary>
    public static class PhysicsCompat
    {
        public static Vector3 Velocity(this Rigidbody rb)
        {
#if UNITY_6000_0_OR_NEWER
            return rb.linearVelocity;
#else
            return rb.velocity;
#endif
        }

        public static void SetVelocity(this Rigidbody rb, Vector3 v)
        {
#if UNITY_6000_0_OR_NEWER
            rb.linearVelocity = v;
#else
            rb.velocity = v;
#endif
        }

        public static void SetDamping(this Rigidbody rb, float linear, float angular)
        {
#if UNITY_6000_0_OR_NEWER
            rb.linearDamping = linear;
            rb.angularDamping = angular;
#else
            rb.drag = linear;
            rb.angularDrag = angular;
#endif
        }
    }
}
