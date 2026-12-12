using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Brasov;
using Brasov.Gfx;
using Brasov.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace Brasov.Game
{
    /// <summary>
    /// Draws the forests, park trees, street lamps, benches, bins, bus stops and parked cars with GPU instancing,
    /// in 64 m cells with distance LODs. Colour varies per tree and per car; deciduous trees turn in autumn and are
    /// bare in winter. Physics colliders exist only for props near the player.
    /// </summary>
    public sealed class PropRenderer
    {
        const float Cell = 64f;
        const int Batch = 1023;

        sealed class Kind
        {
            public PropType type;
            public int variant;
            public Mesh[] lods;
            public Material[][] mats;
            public int[][] slots;
            public float[] lodDist;
            public bool tree, deciduous;
        }

        sealed class CellData
        {
            public Bounds bounds;
            public readonly List<int> kinds = new List<int>();
            public readonly List<Matrix4x4[]> matrices = new List<Matrix4x4[]>();
            public readonly List<Vector4[]> tints = new List<Vector4[]>();
            public readonly List<PropSpec> colliders = new List<PropSpec>();
        }

        sealed class Buffer
        {
            public readonly Matrix4x4[] m = new Matrix4x4[Batch];
            public readonly Vector4[] t = new Vector4[Batch];
            public int n;
        }

        readonly List<Kind> _kinds = new List<Kind>();
        readonly Dictionary<long, CellData> _cells = new Dictionary<long, CellData>();
        readonly List<CellData> _cellList = new List<CellData>();
        Buffer[][] _buffers;
        readonly Plane[] _planes = new Plane[6];
        MaterialPropertyBlock _block;
        static readonly int TintId = Shader.PropertyToID("_InstanceTint");

        float _density = 1f, _viewDistance = 2200f;
        bool _leaves = true;
        Color _leafTint = Color.white;
        int _layer;

        // Colliders near the player.
        Transform _colliderRoot;
        readonly Dictionary<long, List<GameObject>> _activeColliders = new Dictionary<long, List<GameObject>>();
        readonly Stack<GameObject> _capsulePool = new Stack<GameObject>();
        readonly Stack<GameObject> _boxPool = new Stack<GameObject>();
        long _colliderCenter = long.MinValue;

        public int InstanceCount { get; private set; }
        public int DrawnLastFrame { get; private set; }

        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;
        static long KeyAt(Vector3 p) => Key(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.z / Cell));

        public IEnumerator Build(CityLayout city, MaterialLibrary lib, Transform root, int layer, Action<float> progress)
        {
            _layer = layer;
            _block = new MaterialPropertyBlock();
            _colliderRoot = new GameObject("PropColliders").transform;
            _colliderRoot.SetParent(root, false);

            // Meshes for every type, variant and LOD, built in parallel.
            var specs = new List<(PropType t, int v)>();
            var kindIndex = new Dictionary<int, int>();
            foreach (PropType t in Enum.GetValues(typeof(PropType)))
                for (int v = 0; v < PropMesher.Variants(t); v++)
                {
                    kindIndex[(int)t * 64 + v] = specs.Count;
                    specs.Add((t, v));
                }
            var arrays = new MeshArrays[specs.Count][];
            var meshTask = Task.Run(() => Parallel.For(0, specs.Count, i =>
            {
                var (t, v) = specs[i];
                int lods = PropMesher.Lods(t);
                var a = new MeshArrays[lods];
                for (int l = 0; l < lods; l++) a[l] = MeshArrays.From(PropMesher.Build(t, v, l));
                arrays[i] = a;
            }));

            // Instances sorted into cells; within a cell, instances are shuffled so a density cut keeps an even spread.
            var cellTask = Task.Run(() =>
            {
                var tmp = new Dictionary<long, Dictionary<int, List<(Matrix4x4 m, Vector4 tint, float r)>>>();
                var rng = new System.Random(city.seed * 13 + 5);
                int count = 0;
                foreach (var p in city.props)
                {
                    int variants = PropMesher.Variants(p.type);
                    int v = ((p.variant % variants) + variants) % variants;
                    int k = kindIndex[(int)p.type * 64 + v];
                    var pos = new Vector3(p.pos.x, p.y, p.pos.y);
                    float s = p.scale > 0f ? p.scale : 1f;
                    var m = Matrix4x4.TRS(pos, Quaternion.Euler(0f, p.yaw * Mathf.Rad2Deg, 0f), new Vector3(s, s, s));
                    Vector4 tint = Vector4.one;
                    if (p.IsTree)
                    {
                        float hue = (float)rng.NextDouble();
                        tint = new Vector4(0.86f + hue * 0.22f, 0.9f + (float)rng.NextDouble() * 0.15f, 0.82f + (1f - hue) * 0.2f, 1f);
                    }
                    else if (p.type == PropType.ParkedCar)
                    {
                        var c = Palette.Car(rng.Next(16)).ToUnity().linear;
                        tint = new Vector4(c.r, c.g, c.b, 1f) * 1.2f;
                        tint.w = 1f;
                    }
                    long key = KeyAt(pos);
                    if (!tmp.TryGetValue(key, out var byKind)) tmp[key] = byKind = new Dictionary<int, List<(Matrix4x4, Vector4, float)>>();
                    if (!byKind.TryGetValue(k, out var list)) byKind[k] = list = new List<(Matrix4x4, Vector4, float)>();
                    list.Add((m, tint, (float)rng.NextDouble()));
                    count++;
                }
                var cells = new Dictionary<long, CellData>();
                foreach (var kv in tmp)
                {
                    var cd = new CellData();
                    var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                    var max = -min;
                    foreach (var kk in kv.Value)
                    {
                        kk.Value.Sort((a, b) => a.r.CompareTo(b.r));
                        var mats = new Matrix4x4[kk.Value.Count];
                        var tints = new Vector4[kk.Value.Count];
                        for (int i = 0; i < mats.Length; i++)
                        {
                            mats[i] = kk.Value[i].m;
                            tints[i] = kk.Value[i].tint;
                            Vector3 pos = mats[i].GetColumn(3);
                            min = Vector3.Min(min, pos);
                            max = Vector3.Max(max, pos);
                        }
                        cd.kinds.Add(kk.Key);
                        cd.matrices.Add(mats);
                        cd.tints.Add(tints);
                    }
                    // Generous bounds: trees are up to ~35 m tall.
                    min.y -= 2f; max.y += 38f;
                    min.x -= 8f; min.z -= 8f; max.x += 8f; max.z += 8f;
                    cd.bounds.SetMinMax(min, max);
                    cells[kv.Key] = cd;
                }
                foreach (var p in city.props)
                {
                    if (p.type == PropType.Bush || p.type == PropType.Playground) continue;
                    var pos = new Vector3(p.pos.x, p.y, p.pos.y);
                    if (cells.TryGetValue(KeyAt(pos), out var cd)) cd.colliders.Add(p);
                }
                return (cells, count);
            });

            while (!meshTask.IsCompleted || !cellTask.IsCompleted) { progress?.Invoke(0.3f); yield return null; }
            if (meshTask.IsFaulted) throw meshTask.Exception.GetBaseException();
            if (cellTask.IsFaulted) throw cellTask.Exception.GetBaseException();

            for (int i = 0; i < specs.Count; i++)
            {
                var (t, v) = specs[i];
                var kind = new Kind
                {
                    type = t, variant = v, tree = t <= PropType.Bush,
                    deciduous = t == PropType.TreeBeech || t == PropType.TreeLinden || t == PropType.TreeBirch || t == PropType.Bush,
                };
                int lods = arrays[i].Length;
                kind.lods = new Mesh[lods];
                kind.mats = new Material[lods][];
                kind.slots = new int[lods][];
                kind.lodDist = new float[lods];
                for (int l = 0; l < lods; l++)
                {
                    var a = arrays[i][l];
                    kind.lods[l] = a.IsEmpty ? null : a.ToMesh();
                    kind.mats[l] = a.Materials(lib);
                    kind.slots[l] = new int[a.materials.Length];
                    for (int s = 0; s < a.materials.Length; s++)
                    {
                        kind.slots[l][s] = (int)MatId.Slot(a.materials[s]);
                        if (t == PropType.ParkedCar && MatId.Slot(a.materials[s]) == MatSlot.CarPaint)
                            kind.mats[l][s] = lib.Tinted(a.materials[s], Color.white);
                    }
                    kind.lodDist[l] = PropMesher.LodDistance(t, l);
                }
                _kinds.Add(kind);
                if (i % 8 == 7) { progress?.Invoke(0.3f + 0.6f * i / specs.Count); yield return null; }
            }
            var (cellsResult, total) = cellTask.Result;
            foreach (var kv in cellsResult) { _cells[kv.Key] = kv.Value; _cellList.Add(kv.Value); }
            InstanceCount = total;
            _buffers = new Buffer[_kinds.Count][];
            for (int k = 0; k < _kinds.Count; k++)
            {
                _buffers[k] = new Buffer[_kinds[k].lods.Length];
                for (int l = 0; l < _buffers[k].Length; l++) _buffers[k][l] = new Buffer();
            }
            progress?.Invoke(1f);
        }

        public void ApplySettings(GameSettings s)
        {
            _density = Mathf.Clamp(s?.detail ?? 1f, 0.15f, 1f);
            _viewDistance = s?.viewDistance ?? 2200f;
        }

        /// <summary>Leaves come out in April, turn in October and fall in late November.</summary>
        public void SetSeason(int month, int dayOfMonth)
        {
            _leaves = !(month == 12 || month <= 3 || (month == 11 && dayOfMonth > 20));
            if (month == 4) _leafTint = new Color(0.85f, 1.1f, 0.7f);
            else if (month == 10) _leafTint = new Color(1.35f, 0.9f, 0.45f);
            else if (month == 11) _leafTint = new Color(1.25f, 0.7f, 0.35f);
            else if (month == 9) _leafTint = new Color(1.08f, 1f, 0.75f);
            else _leafTint = Color.white;
        }

        /// <summary>Issues the instanced draws for this frame.</summary>
        public void Draw(Camera cam)
        {
            if (cam == null || _buffers == null) return;
            GeometryUtility.CalculateFrustumPlanes(cam, _planes);
            var cp = cam.transform.position;
            float shadowDist = QualitySettings.shadowDistance;
            float maxDist = Mathf.Min(_viewDistance, cam.farClipPlane);
            DrawnLastFrame = 0;
            foreach (var cell in _cellList)
            {
                float d = Mathf.Sqrt(cell.bounds.SqrDistance(cp));
                if (d > maxDist) continue;
                if (!GeometryUtility.TestPlanesAABB(_planes, cell.bounds)) continue;
                for (int i = 0; i < cell.kinds.Count; i++)
                {
                    int k = cell.kinds[i];
                    var kind = _kinds[k];
                    int lod = -1;
                    for (int l = 0; l < kind.lodDist.Length; l++) if (d < kind.lodDist[l]) { lod = l; break; }
                    if (lod < 0) continue;
                    var mats = cell.matrices[i];
                    var tints = cell.tints[i];
                    // Far away, thin the forest out a little more.
                    float density = kind.tree ? _density * (lod == 2 ? Mathf.Lerp(1f, 0.6f, d / maxDist) : 1f) : 1f;
                    int n = Mathf.Max(1, Mathf.CeilToInt(mats.Length * density));
                    var buf = _buffers[k][lod];
                    for (int j = 0; j < n; j++)
                    {
                        buf.m[buf.n] = mats[j];
                        buf.t[buf.n] = tints[j];
                        buf.n++;
                        if (buf.n == Batch) Flush(k, lod, shadowDist, d);
                    }
                }
            }
            for (int k = 0; k < _buffers.Length; k++)
                for (int l = 0; l < _buffers[k].Length; l++)
                    if (_buffers[k][l].n > 0) Flush(k, l, shadowDist, 0f);
        }

        void Flush(int k, int lod, float shadowDist, float d)
        {
            var kind = _kinds[k];
            var buf = _buffers[k][lod];
            var mesh = kind.lods[lod];
            if (mesh != null)
            {
                bool shadows = lod < 2 && (lod == 0 || d < shadowDist);
                var mode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                var mats = kind.mats[lod];
                for (int s = 0; s < mats.Length && s < mesh.subMeshCount; s++)
                {
                    var slot = (MatSlot)kind.slots[lod][s];
                    bool leaves = slot == MatSlot.Leaves || slot == MatSlot.Needles;
                    if (leaves && kind.deciduous && !_leaves) continue;
                    MaterialPropertyBlock block = null;
                    if (leaves || slot == MatSlot.CarPaint)
                    {
                        block = _block;
                        if (leaves && kind.deciduous && _leafTint != Color.white)
                        {
                            for (int i = 0; i < buf.n; i++)
                            {
                                var t = buf.t[i];
                                buf.t[i] = new Vector4(t.x * _leafTint.r, t.y * _leafTint.g, t.z * _leafTint.b, 1f);
                            }
                            block.SetVectorArray(TintId, buf.t);
                            for (int i = 0; i < buf.n; i++)
                            {
                                var t = buf.t[i];
                                buf.t[i] = new Vector4(t.x / _leafTint.r, t.y / _leafTint.g, t.z / _leafTint.b, 1f);
                            }
                        }
                        else block.SetVectorArray(TintId, buf.t);
                    }
                    Graphics.DrawMeshInstanced(mesh, s, mats[s], buf.m, buf.n, block, mode, true, _layer);
                }
                DrawnLastFrame += buf.n;
            }
            buf.n = 0;
        }

        /// <summary>Keeps colliders for props in the 3 x 3 cells around the player.</summary>
        public void UpdateColliders(Vector3 focus)
        {
            long center = KeyAt(focus);
            if (center == _colliderCenter) return;
            _colliderCenter = center;
            int cx = Mathf.FloorToInt(focus.x / Cell), cz = Mathf.FloorToInt(focus.z / Cell);
            var wanted = new HashSet<long>();
            for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++) wanted.Add(Key(cx + x, cz + z));
            var drop = new List<long>();
            foreach (var kv in _activeColliders) if (!wanted.Contains(kv.Key)) drop.Add(kv.Key);
            foreach (var key in drop)
            {
                foreach (var go in _activeColliders[key])
                {
                    go.SetActive(false);
                    (go.GetComponent<CapsuleCollider>() != null ? _capsulePool : _boxPool).Push(go);
                }
                _activeColliders.Remove(key);
            }
            foreach (var key in wanted)
            {
                if (_activeColliders.ContainsKey(key) || !_cells.TryGetValue(key, out var cell)) continue;
                var list = new List<GameObject>(cell.colliders.Count);
                foreach (var p in cell.colliders) list.Add(MakeCollider(p));
                _activeColliders[key] = list;
            }
        }

        GameObject Take(bool capsule)
        {
            var pool = capsule ? _capsulePool : _boxPool;
            GameObject go;
            if (pool.Count > 0) go = pool.Pop();
            else
            {
                go = new GameObject(capsule ? "PropCapsule" : "PropBox");
                go.transform.SetParent(_colliderRoot, false);
                go.layer = _layer;
                if (capsule) go.AddComponent<CapsuleCollider>(); else go.AddComponent<BoxCollider>();
            }
            go.SetActive(true);
            return go;
        }

        GameObject MakeCollider(PropSpec p)
        {
            var pos = new Vector3(p.pos.x, p.y, p.pos.y);
            var rot = Quaternion.Euler(0f, p.yaw * Mathf.Rad2Deg, 0f);
            float s = p.scale > 0f ? p.scale : 1f;
            bool capsule;
            float radius = 0.2f, height = 4f;
            Vector3 size = Vector3.one, center = Vector3.zero;
            switch (p.type)
            {
                case PropType.TreeSpruce: case PropType.TreeBeech: case PropType.TreeLinden: case PropType.TreeBirch:
                    capsule = true; radius = 0.32f * s; height = 9f * s; break;
                case PropType.LampModern: case PropType.LampOld: capsule = true; radius = 0.14f; height = p.type == PropType.LampOld ? 4f : 9f; break;
                case PropType.TrafficLight: capsule = true; radius = 0.12f; height = 4f; break;
                case PropType.PowerPole: capsule = true; radius = 0.2f; height = 10f; break;
                case PropType.Bin: capsule = true; radius = 0.3f; height = 1.1f; break;
                case PropType.Billboard: capsule = true; radius = 0.3f; height = 8f; break;
                case PropType.SkiLift: capsule = false; size = new Vector3(1.6f, 12f, 1.6f); break;
                case PropType.Bench: capsule = false; size = new Vector3(1.8f, 0.9f, 0.65f); break;
                case PropType.BusStop: capsule = false; size = new Vector3(4f, 2.6f, 0.25f); center = new Vector3(0f, 0f, -0.75f); break;
                case PropType.Container: capsule = false; size = new Vector3(1.4f, 1.4f, 1.15f); break;
                case PropType.Fountain: capsule = false; size = new Vector3(6f, 1f, 6f); break;
                case PropType.Statue: capsule = false; size = new Vector3(1.6f, 4.5f, 1.6f); break;
                case PropType.Rock: capsule = false; size = new Vector3(2.8f + p.variant * 0.6f, 1.6f, 2.2f); break;
                case PropType.ParkedCar:
                {
                    var spec = VehicleMesher.Spec((VehicleBody)(((p.variant % VehicleMesher.BodyCount) + VehicleMesher.BodyCount) % VehicleMesher.BodyCount));
                    capsule = false; size = new Vector3(spec.width, spec.height, spec.length);
                    break;
                }
                default: capsule = false; size = new Vector3(1f, 1f, 1f); break;
            }
            var go = Take(capsule);
            go.transform.SetPositionAndRotation(pos, rot);
            if (capsule)
            {
                var c = go.GetComponent<CapsuleCollider>();
                c.radius = radius;
                c.height = height;
                c.direction = 1;
                c.center = new Vector3(0f, height * 0.5f, 0f);
            }
            else
            {
                var b = go.GetComponent<BoxCollider>();
                b.size = size;
                b.center = center + new Vector3(0f, size.y * 0.5f, 0f);
            }
            return go;
        }

        /// <summary>Nearest prop of a type within a radius (bus stops for passengers, bins for the street sweeper).</summary>
        public bool FindNearest(PropType type, Vector3 from, float radius, out Vector3 pos, out float yaw)
        {
            pos = default; yaw = 0f;
            float best = radius * radius;
            bool found = false;
            int cx = Mathf.FloorToInt(from.x / Cell), cz = Mathf.FloorToInt(from.z / Cell), r = Mathf.CeilToInt(radius / Cell);
            for (int x = cx - r; x <= cx + r; x++)
                for (int z = cz - r; z <= cz + r; z++)
                {
                    if (!_cells.TryGetValue(Key(x, z), out var cell)) continue;
                    foreach (var p in cell.colliders)
                    {
                        if (p.type != type) continue;
                        var q = new Vector3(p.pos.x, p.y, p.pos.y);
                        float d2 = (q - from).sqrMagnitude;
                        if (d2 < best) { best = d2; pos = q; yaw = p.yaw; found = true; }
                    }
                }
            return found;
        }

        /// <summary>
        /// Removes the nearest parked car from the instanced props so a real, drivable car can take its place.
        /// Returns its position, heading (radians), body variant and paint colour.
        /// </summary>
        public bool TakeParkedCar(Vector3 from, float radius, out Vector3 pos, out float yaw, out int body, out Color paint)
        {
            body = 0;
            paint = Color.white;
            if (!FindNearest(PropType.ParkedCar, from, radius, out pos, out yaw)) return false;
            long key = KeyAt(pos);
            if (!_cells.TryGetValue(key, out var cell)) return false;
            var at = pos;
            int ci = cell.colliders.FindIndex(p => p.type == PropType.ParkedCar && Mathf.Abs(p.pos.x - at.x) < 0.05f && Mathf.Abs(p.pos.y - at.z) < 0.05f);
            if (ci >= 0) cell.colliders.RemoveAt(ci);
            for (int k = 0; k < cell.kinds.Count; k++)
            {
                var kind = _kinds[cell.kinds[k]];
                if (kind.type != PropType.ParkedCar) continue;
                var mats = cell.matrices[k];
                for (int i = 0; i < mats.Length; i++)
                {
                    Vector3 p = mats[i].GetColumn(3);
                    if (new Vector2(p.x - pos.x, p.z - pos.z).sqrMagnitude > 0.04f) continue;
                    var t = cell.tints[k][i] / 1.2f;
                    paint = new Color(t.x, t.y, t.z, 1f).gamma;
                    body = kind.variant % VehicleMesher.BodyCount;
                    cell.matrices[k] = RemoveAt(mats, i);
                    cell.tints[k] = RemoveAt(cell.tints[k], i);
                    InstanceCount--;
                    k = cell.kinds.Count;
                    break;
                }
            }
            if (_activeColliders.TryGetValue(key, out var list))
            {
                foreach (var go in list)
                {
                    go.SetActive(false);
                    (go.GetComponent<CapsuleCollider>() != null ? _capsulePool : _boxPool).Push(go);
                }
                _activeColliders.Remove(key);
                _colliderCenter = long.MinValue;
            }
            return true;
        }

        static T[] RemoveAt<T>(T[] a, int index)
        {
            var r = new T[a.Length - 1];
            if (index > 0) Array.Copy(a, 0, r, 0, index);
            if (index < a.Length - 1) Array.Copy(a, index + 1, r, index, a.Length - index - 1);
            return r;
        }

        public void Destroy()
        {
            foreach (var k in _kinds)
                foreach (var m in k.lods) if (m != null) UnityEngine.Object.Destroy(m);
            _kinds.Clear();
            _cells.Clear();
            _cellList.Clear();
            _activeColliders.Clear();
            if (_colliderRoot != null) UnityEngine.Object.Destroy(_colliderRoot.gameObject);
        }
    }
}
