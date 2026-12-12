using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Brasov;
using Brasov.Content;
using Brasov.Gfx;
using Brasov.Sim;
using Brasov.World;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_6000_3_OR_NEWER
using MeshHandle = UnityEngine.EntityId;
#else
using MeshHandle = System.Int32;
#endif

namespace Brasov.Game
{
    /// <summary>
    /// The playable city in the scene: terrain, roads, plazas and the lake, every building (simple far meshes for the
    /// whole city, detailed meshes streamed in around the camera), landmarks, trees and props, shop signs, street lamps
    /// and the new buildings that go up between logins.
    /// </summary>
    public sealed class CityWorld : MonoBehaviour
    {
        public CityLayout City { get; private set; }
        public MaterialLibrary Materials { get; private set; }
        public SplatMap Splat { get; private set; }
        public TerrainBuilder Terrain { get; } = new TerrainBuilder();
        public PropRenderer Props { get; } = new PropRenderer();
        public CityLights Lights { get; private set; }
        public Atmosphere Atmosphere { get; private set; }
        public Texture2D MapTexture { get; private set; }
        public bool Ready { get; private set; }
        public int Seed => City?.seed ?? 0;

        sealed class BuildingChunk
        {
            public int key;
            public Vector3 origin;
            public readonly List<BuildingSpec> buildings = new List<BuildingSpec>();
            public GameObject lod1, lod0, colliders;
            public Mesh lod1Mesh, lod0Mesh;
            public Task<MeshArrays> lod0Task;
            public int version, lod0Version = -1, taskVersion;
        }

        sealed class RoadView
        {
            public MeshRenderer surface, detail;
        }

        readonly Dictionary<int, BuildingChunk> _chunks = new Dictionary<int, BuildingChunk>();
        readonly Dictionary<int, RoadView> _roads = new Dictionary<int, RoadView>();
        readonly Dictionary<int, SignSpec> _signs = new Dictionary<int, SignSpec>();
        readonly Dictionary<int, BuildingSpec> _construction = new Dictionary<int, BuildingSpec>();
        readonly Dictionary<int, NewBuildingRecord> _records = new Dictionary<int, NewBuildingRecord>();
        readonly HashSet<int> _hidden = new HashSet<int>();
        readonly List<int> _dirty = new List<int>();
        readonly List<GameObject> _landmarks = new List<GameObject>();
        GameObject _market;
        SignAtlas _atlas;
        Transform _buildingRoot, _roadRoot, _landmarkRoot;
        float _lod0Distance = 420f, _detailDistance = 380f, _streamTimer;
        GameSettings _settings;

        public const int NewBuildingIdBase = 100000;

        /// <summary>Builds everything. Progress goes from 0 to 1 with a description of the step.</summary>
        public IEnumerator Build(CityLayout city, MaterialLibrary lib, GameSettings s, IList<NewBuildingRecord> construction, GameTime time, Action<float, LocText> progress)
        {
            City = city;
            Materials = lib;
            _settings = s;
            ApplyDistances(s);
            var weather = WeatherModel.At(city.seed, time);

            // Sky first, so the loading camera sees something nice.
            Atmosphere = new GameObject("Atmosphere").AddComponent<Atmosphere>();
            Atmosphere.transform.SetParent(transform, false);
            Atmosphere.Init(lib, s);
            Lights = new GameObject("CityLights").AddComponent<CityLights>();
            Lights.transform.SetParent(transform, false);
            Lights.ApplySettings(s);

            progress?.Invoke(0f, new LocText("Painting the ground…", "Se pictează solul…"));
            int splatRes = s != null && s.preset <= QualityPreset.Medium ? 1024 : 2048;
            var splatTask = Task.Run(() => SplatMap.Build(city, splatRes));
            while (!splatTask.IsCompleted) yield return null;
            if (splatTask.IsFaulted) throw splatTask.Exception.GetBaseException();
            Splat = splatTask.Result;

            progress?.Invoke(0.05f, new LocText("Raising Tâmpa and Postăvarul…", "Se ridică Tâmpa și Postăvarul…"));
            var terrainRoot = new GameObject("Terrain").transform;
            terrainRoot.SetParent(transform, false);
            float snowLine = TerrainBuilder.SnowLine(weather.temperature, weather.snowCover);
            yield return Terrain.Build(city, Splat, lib, s, terrainRoot, weather.snowCover, snowLine, p => progress?.Invoke(0.05f + p * 0.15f, new LocText("Raising Tâmpa and Postăvarul…", "Se ridică Tâmpa și Postăvarul…")));
            // Make sure the ground really shows up on this machine (shader, build stripping...).
            yield return Terrain.EnsureVisible(city, lib, terrainRoot);

            // Construction records become buildings; plots they replace (old garages) disappear.
            foreach (var r in construction ?? new List<NewBuildingRecord>()) ApplyRecord(r, false);

            progress?.Invoke(0.2f, new LocText("Paving the streets…", "Se asfaltează străzile…"));
            _roadRoot = new GameObject("Roads").transform;
            _roadRoot.SetParent(transform, false);
            var roadTask = Task.Run(() =>
            {
                var res = RoadMesher.Build(city);
                var list = new List<(int key, Vector3 origin, MeshArrays surface, MeshArrays detail)>();
                foreach (var kv in res.chunks)
                {
                    var c = kv.Value;
                    list.Add((c.key, c.origin.ToUnity(), c.surface.IsEmpty ? null : MeshArrays.From(c.surface), c.detail.IsEmpty ? null : MeshArrays.From(c.detail)));
                }
                return list;
            });
            while (!roadTask.IsCompleted) yield return null;
            if (roadTask.IsFaulted) throw roadTask.Exception.GetBaseException();
            var bakeList = new List<(MeshCollider col, MeshHandle meshId)>();
            int ri = 0;
            foreach (var (key, origin, surface, detail) in roadTask.Result)
            {
                var view = new RoadView();
                if (surface != null)
                {
                    var mesh = surface.ToMesh();
                    var go = SceneUtil.MeshObject("Road_" + key, _roadRoot, mesh, surface.Materials(lib), ShadowCastingMode.Off);
                    go.transform.position = origin;
                    go.isStatic = true;
                    view.surface = go.GetComponent<MeshRenderer>();
                    var col = go.AddComponent<MeshCollider>();
                    bakeList.Add((col, HandleOf(mesh)));
                }
                if (detail != null)
                {
                    var go = SceneUtil.MeshObject("RoadDetail_" + key, _roadRoot, detail.ToMesh(), detail.Materials(lib), ShadowCastingMode.Off);
                    go.transform.position = origin;
                    view.detail = go.GetComponent<MeshRenderer>();
                }
                _roads[key] = view;
                if (++ri % 24 == 0) { progress?.Invoke(0.2f + 0.08f * ri / roadTask.Result.Count, new LocText("Paving the streets…", "Se asfaltează străzile…")); yield return null; }
            }
            // Cook road colliders on worker threads, then assign (cheap once cooked).
            var ids = new MeshHandle[bakeList.Count];
            for (int i = 0; i < ids.Length; i++) ids[i] = bakeList[i].meshId;
            var bake = Task.Run(() => Parallel.For(0, ids.Length, i => Physics.BakeMesh(ids[i], false)));
            while (!bake.IsCompleted) yield return null;
            for (int i = 0; i < bakeList.Count; i++)
            {
                var mf = bakeList[i].col.GetComponent<MeshFilter>();
                bakeList[i].col.sharedMesh = mf.sharedMesh;
            }

            progress?.Invoke(0.3f, new LocText("Hanging the shop signs…", "Se agață firmele…"));
            _atlas = new SignAtlas(4096, 256, 64);
            var landmarkTask = Task.Run(() =>
            {
                AssignSigns(city);
                var list = new List<(LandmarkDef def, MeshArrays mesh)>();
                foreach (var l in BrasovMap.Landmarks)
                {
                    if (!LandmarkMesher.HasGeometry(l.type)) continue;
                    var m = LandmarkMesher.Build(l, city.heights, new V3(l.position.x, 0, l.position.y), _atlas);
                    if (!m.IsEmpty) list.Add((l, MeshArrays.From(m)));
                }
                return list;
            });
            while (!landmarkTask.IsCompleted) yield return null;
            if (landmarkTask.IsFaulted) throw landmarkTask.Exception.GetBaseException();
            lib.SetSignAtlas(_atlas.rgba, _atlas.size);

            progress?.Invoke(0.36f, new LocText("Restoring the landmarks…", "Se restaurează monumentele…"));
            _landmarkRoot = new GameObject("Landmarks").transform;
            _landmarkRoot.SetParent(transform, false);
            var lmBake = new List<(MeshCollider col, MeshHandle id)>();
            foreach (var (def, arrays) in landmarkTask.Result)
            {
                var mesh = arrays.ToMesh();
                var go = SceneUtil.MeshObject("Landmark_" + def.id, _landmarkRoot, mesh, arrays.Materials(lib));
                go.transform.position = new Vector3(def.position.x, 0f, def.position.y);
                var col = go.AddComponent<MeshCollider>();
                lmBake.Add((col, HandleOf(mesh)));
                _landmarks.Add(go);
                yield return null;
            }
            var lmIds = new MeshHandle[lmBake.Count];
            for (int i = 0; i < lmIds.Length; i++) lmIds[i] = lmBake[i].id;
            var lmTask = Task.Run(() => Parallel.For(0, lmIds.Length, i => Physics.BakeMesh(lmIds[i], false)));
            while (!lmTask.IsCompleted) yield return null;
            foreach (var (col, _) in lmBake) col.sharedMesh = col.GetComponent<MeshFilter>().sharedMesh;
            UpdateSeasonal(time);

            progress?.Invoke(0.4f, new LocText("Building the blocks…", "Se construiesc blocurile…"));
            _buildingRoot = new GameObject("Buildings").transform;
            _buildingRoot.SetParent(transform, false);
            foreach (var b in city.buildings) AddToChunk(b);
            foreach (var b in _construction.Values) AddToChunk(b);
            var keys = new List<int>(_chunks.Keys);
            var lod1Task = Task.Run(() =>
            {
                var result = new Dictionary<int, MeshArrays>();
                var arr = new MeshArrays[keys.Count];
                Parallel.For(0, keys.Count, i => arr[i] = BuildLod1(_chunks[keys[i]]));
                for (int i = 0; i < keys.Count; i++) result[keys[i]] = arr[i];
                return result;
            });
            while (!lod1Task.IsCompleted) yield return null;
            if (lod1Task.IsFaulted) throw lod1Task.Exception.GetBaseException();
            int ci = 0;
            foreach (var kv in lod1Task.Result)
            {
                var chunk = _chunks[kv.Key];
                SetLod1(chunk, kv.Value);
                BuildColliders(chunk);
                if (++ci % 16 == 0) { progress?.Invoke(0.4f + 0.15f * ci / keys.Count, new LocText("Building the blocks…", "Se construiesc blocurile…")); yield return null; }
            }

            progress?.Invoke(0.55f, new LocText("Planting the forests…", "Se plantează pădurile…"));
            yield return Props.Build(city, lib, transform, 0, p => progress?.Invoke(0.55f + p * 0.3f, new LocText("Planting the forests…", "Se plantează pădurile…")));
            Props.ApplySettings(s);
            Props.SetSeason(time.Month, time.DayOfMonth);
            foreach (var p in city.props)
            {
                if (p.type != PropType.LampModern && p.type != PropType.LampOld) continue;
                var off = PropMesher.LampLightOffset(p.type).RotateY(p.yaw);
                Lights.Add(new Vector3(p.pos.x + off.x, p.y + off.y, p.pos.y + off.z), p.type == PropType.LampOld);
            }

            progress?.Invoke(0.86f, new LocText("Drawing the map…", "Se desenează harta…"));
            var mapTask = Task.Run(() => MapRenderer.Render(city, Splat, 2048, weather.snowCover, snowLine));
            while (!mapTask.IsCompleted) yield return null;
            if (!mapTask.IsFaulted)
            {
                MapTexture = new Texture2D(2048, 2048, TextureFormat.RGBA32, true, false) { name = "CityMap", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
                MapTexture.SetPixelData(mapTask.Result, 0);
                MapTexture.Apply(true, true);
            }
            Ready = true;
            progress?.Invoke(1f, new LocText("Ready", "Gata"));
        }

        void ApplyDistances(GameSettings s)
        {
            var p = s?.preset ?? QualityPreset.High;
            _lod0Distance = p == QualityPreset.Low ? 230f : p == QualityPreset.Medium ? 320f : p == QualityPreset.High ? 430f : 600f;
            _detailDistance = p == QualityPreset.Low ? 200f : p == QualityPreset.Medium ? 300f : 420f;
        }

        public void ApplySettings(GameSettings s)
        {
            _settings = s;
            ApplyDistances(s);
            Props.ApplySettings(s);
            Terrain.ApplySettings(s);
            Lights?.ApplySettings(s);
            Atmosphere?.ApplySettings(s);
        }

        static bool WantsSign(PoiType t)
        {
            switch (t)
            {
                case PoiType.Home: case PoiType.BusStop: case PoiType.Church: case PoiType.CableCarTop: case PoiType.ConstructionSite:
                case PoiType.Factory: case PoiType.Warehouse: case PoiType.School: case PoiType.University: case PoiType.Airport:
                    return false;
                default: return true;
            }
        }

        static readonly string[] GenericShops =
        {
            "ALIMENTARA", "FARMACIE", "COAFOR", "BRUTĂRIE", "FLORĂRIE", "CROITORIE", "MAGAZIN MIXT", "AMANET", "PIZZERIE",
            "PATISERIE", "NON STOP", "PAPETĂRIE", "OPTICĂ", "PET SHOP", "TUTUN ȘI PRESĂ", "SECOND HAND", "ELECTRICE", "FIERĂRIE",
            "COVRIGĂRIE", "ATELIER CHEI", "CASA DE SCHIMB", "LOTO", "PIESE AUTO", "MĂCELĂRIE", "VINOTECĂ", "CAFENEA",
        };

        void AssignSigns(CityLayout city)
        {
            var pois = city.pois;
            foreach (var b in city.buildings)
            {
                if (_atlas.Full) break;
                if (b.poiIndex >= 0 && b.poiIndex < pois.Count && WantsSign(pois[b.poiIndex].type))
                {
                    var poi = pois[b.poiIndex];
                    var sign = _atlas.Add(poi.name.ro, SignAtlas.StyleFor(poi.type, b.seed));
                    if (sign.has) _signs[b.id] = sign;
                }
                else if (b.groundShops)
                {
                    string text = GenericShops[(b.seed & 0x7fffffff) % GenericShops.Length];
                    var type = text == "FARMACIE" ? PoiType.Pharmacy : text == "BRUTĂRIE" || text == "PATISERIE" || text == "COVRIGĂRIE" ? PoiType.Bakery :
                               text == "NON STOP" ? PoiType.NonStop : text == "CAFENEA" ? PoiType.Cafe : PoiType.Shop;
                    var sign = _atlas.Add(text, SignAtlas.StyleFor(type, b.seed));
                    if (sign.has) _signs[b.id] = sign;
                }
            }
        }

        // ------------------------------------------------------------------ construction

        /// <summary>Turns a construction record into a building (or updates it). Returns the affected chunk key.</summary>
        int ApplyRecord(NewBuildingRecord r, bool live)
        {
            var plot = ConstructionPlanner.FindPlot(City.plots, r.plotId);
            if (plot == null) return -1;
            _records[r.plotId] = r;
            if (plot.replacesBuilding >= 0)
            {
                if (_hidden.Add(plot.replacesBuilding) && live)
                {
                    var old = City.Building(plot.replacesBuilding);
                    if (old != null) MarkDirty(ChunkGrid.KeyAt(old.box.center));
                }
            }
            var spec = r.ToSpec(plot, NewBuildingIdBase + r.plotId);
            CityGenerator.ComputeBase(City.heights, spec);
            int key = ChunkGrid.KeyAt(spec.box.center);
            if (_construction.TryGetValue(r.plotId, out var existing))
            {
                if (_chunks.TryGetValue(key, out var ch)) ch.buildings.Remove(existing);
            }
            _construction[r.plotId] = spec;
            if (live)
            {
                AddToChunk(spec);
                MarkDirty(key);
            }
            return key;
        }

        /// <summary>Applies new or changed construction records (from a login or the server) and rebuilds what changed.</summary>
        public void SetConstruction(IList<NewBuildingRecord> records)
        {
            if (City == null || records == null) return;
            foreach (var r in records)
            {
                if (_records.TryGetValue(r.plotId, out var old) && old.stage == r.stage && old.style == r.style && old.floors == r.floors && old.seed == r.seed) continue;
                ApplyRecord(r, true);
            }
        }

        public BuildingSpec ConstructionBuilding(int plotId) => _construction.TryGetValue(plotId, out var b) ? b : null;

        /// <summary>All construction buildings currently in the world (for job tasks and the map).</summary>
        public List<BuildingSpec> ConstructionBuildings() => new List<BuildingSpec>(_construction.Values);

        /// <summary>Removes every construction record: back to the base city (when a session ends).</summary>
        public void ClearConstruction()
        {
            if (City == null) return;
            foreach (var spec in _construction.Values)
            {
                int key = ChunkGrid.KeyAt(spec.box.center);
                if (_chunks.TryGetValue(key, out var ch)) ch.buildings.Remove(spec);
                MarkDirty(key);
            }
            foreach (int id in _hidden)
            {
                var b = City.Building(id);
                if (b != null) MarkDirty(ChunkGrid.KeyAt(b.box.center));
            }
            _construction.Clear();
            _records.Clear();
            _hidden.Clear();
        }

        void MarkDirty(int key)
        {
            if (key >= 0 && !_dirty.Contains(key)) _dirty.Add(key);
        }

        void AddToChunk(BuildingSpec b)
        {
            int key = ChunkGrid.KeyAt(b.box.center);
            if (!_chunks.TryGetValue(key, out var c))
            {
                c = new BuildingChunk { key = key, origin = ChunkGrid.Origin(key).ToUnity() };
                _chunks[key] = c;
            }
            if (!c.buildings.Contains(b)) c.buildings.Add(b);
        }

        bool Visible(BuildingSpec b) => !_hidden.Contains(b.id);

        MeshArrays BuildLod1(BuildingChunk c)
        {
            var m = new MeshData(4096) { name = "lod1_" + c.key };
            var origin = c.origin.ToV3();
            foreach (var b in c.buildings) if (Visible(b)) BuildingMesher.Lod1(b, origin, m);
            return m.IsEmpty ? null : MeshArrays.From(m);
        }

        MeshArrays BuildLod0(BuildingChunk c, List<BuildingSpec> snapshot)
        {
            var m = new MeshData(65536) { name = "lod0_" + c.key };
            var origin = c.origin.ToV3();
            foreach (var b in snapshot)
            {
                _signs.TryGetValue(b.id, out var sign);
                BuildingMesher.Lod0(b, origin, sign, m);
            }
            return m.IsEmpty ? null : MeshArrays.From(m);
        }

        void SetLod1(BuildingChunk c, MeshArrays arrays)
        {
            if (arrays == null)
            {
                if (c.lod1 != null) c.lod1.SetActive(false);
                return;
            }
            if (c.lod1 == null)
            {
                c.lod1Mesh = arrays.ToMesh();
                c.lod1 = SceneUtil.MeshObject("Blocks_" + c.key, _buildingRoot, c.lod1Mesh, arrays.Materials(Materials));
                c.lod1.transform.position = c.origin;
            }
            else
            {
                arrays.ToMesh(c.lod1Mesh);
                c.lod1.GetComponent<MeshRenderer>().sharedMaterials = arrays.Materials(Materials);
                c.lod1.SetActive(true);
            }
            c.lod1.GetComponent<MeshRenderer>().enabled = c.lod0 == null || !c.lod0.activeSelf;
        }

        void BuildColliders(BuildingChunk c)
        {
            if (c.colliders != null) Destroy(c.colliders);
            c.colliders = new GameObject("BlockColliders_" + c.key);
            c.colliders.transform.SetParent(_buildingRoot, false);
            c.colliders.isStatic = true;
            foreach (var b in c.buildings)
            {
                if (!Visible(b)) continue;
                var go = new GameObject("b" + b.id);
                go.transform.SetParent(c.colliders.transform, false);
                float wall = b.isNew && b.stage < 3 ? Mathf.Max(3f, b.WallHeight * b.stage / 3f) : b.Height;
                float bottom = b.minY;
                float top = b.baseY + wall;
                go.transform.SetPositionAndRotation(new Vector3(b.box.center.x, (bottom + top) * 0.5f, b.box.center.y), UnityConvert.YawRotation(b.box.yaw));
                var box = go.AddComponent<BoxCollider>();
                box.size = new Vector3(b.box.hw * 2f, Mathf.Max(1f, top - bottom), b.box.hd * 2f);
            }
        }

        // ------------------------------------------------------------------ streaming

        /// <summary>Per-frame update: detailed buildings near the focus, road details, props, lights, rebuilds.</summary>
        public void Tick(Vector3 focus, Camera cam, float dt)
        {
            if (!Ready) return;
            Props.Draw(cam);
            Props.UpdateColliders(focus);
            Lights.Tick(cam != null ? cam.transform.position : focus, Atmosphere != null ? Atmosphere.Night : 0f, dt);

            if (_dirty.Count > 0)
            {
                int key = _dirty[0];
                _dirty.RemoveAt(0);
                if (_chunks.TryGetValue(key, out var c))
                {
                    c.version++;
                    SetLod1(c, BuildLod1(c));
                    BuildColliders(c);
                }
            }

            _streamTimer -= dt;
            if (_streamTimer > 0f) return;
            _streamTimer = 0.2f;
            var f2 = new V2(focus.x, focus.z);
            int started = 0;
            foreach (var c in _chunks.Values)
            {
                float d = ChunkGrid.Distance(c.key, f2);
                bool want = d < _lod0Distance;
                bool drop = d > _lod0Distance + 80f;
                if (c.lod0Task != null && c.lod0Task.IsCompleted)
                {
                    var task = c.lod0Task;
                    c.lod0Task = null;
                    if (!task.IsFaulted && task.Result != null && !drop)
                    {
                        var arrays = task.Result;
                        if (c.lod0 == null)
                        {
                            c.lod0Mesh = arrays.ToMesh();
                            c.lod0 = SceneUtil.MeshObject("BlocksDetail_" + c.key, _buildingRoot, c.lod0Mesh, arrays.Materials(Materials));
                            c.lod0.transform.position = c.origin;
                        }
                        else
                        {
                            arrays.ToMesh(c.lod0Mesh);
                            c.lod0.GetComponent<MeshRenderer>().sharedMaterials = arrays.Materials(Materials);
                        }
                        c.lod0.SetActive(true);
                        c.lod0Version = c.taskVersion;
                        if (c.lod1 != null) c.lod1.GetComponent<MeshRenderer>().enabled = false;
                    }
                    else if (task.IsFaulted) Debug.LogException(task.Exception.GetBaseException());
                }
                bool stale = c.lod0 != null && c.lod0Version != c.version;
                if (want && (c.lod0 == null || stale) && c.lod0Task == null && started < 2)
                {
                    var snapshot = new List<BuildingSpec>();
                    foreach (var b in c.buildings) if (Visible(b)) snapshot.Add(b);
                    var chunk = c;
                    c.taskVersion = c.version;
                    c.lod0Task = Task.Run(() => BuildLod0(chunk, snapshot));
                    started++;
                }
                else if (drop && c.lod0 != null)
                {
                    Destroy(c.lod0);
                    Destroy(c.lod0Mesh);
                    c.lod0 = null;
                    c.lod0Mesh = null;
                    if (c.lod1 != null) c.lod1.GetComponent<MeshRenderer>().enabled = true;
                }
            }
            foreach (var kv in _roads)
            {
                if (kv.Value.detail == null) continue;
                bool near = ChunkGrid.Distance(kv.Key, f2) < _detailDistance;
                if (kv.Value.detail.enabled != near) kv.Value.detail.enabled = near;
            }
        }

        /// <summary>Snow on the terrain, leaves on the trees, the Christmas market.</summary>
        public void UpdateSeasonal(GameTime time)
        {
            if (City == null) return;
            Props.SetSeason(time.Month, time.DayOfMonth);
            bool market = CityCalendar.ChristmasMarketOpen(time.Date);
            if (market && _market == null)
            {
                var square = BrasovMap.Landmarks.Find(l => l.id == "council_square");
                if (square != null)
                {
                    var origin = new V3(square.position.x, 0, square.position.y);
                    var data = LandmarkMesher.ChristmasMarket(square.position, square.yaw, City.heights, origin);
                    if (!data.IsEmpty)
                    {
                        var arrays = MeshArrays.From(data);
                        _market = SceneUtil.MeshObject("ChristmasMarket", _landmarkRoot != null ? _landmarkRoot : transform, arrays.ToMesh(), arrays.Materials(Materials));
                        _market.transform.position = origin.ToUnity();
                    }
                }
            }
            else if (!market && _market != null)
            {
                Destroy(_market);
                _market = null;
            }
        }

        public IEnumerator RefreshSnow(WeatherState w) => Terrain.RefreshSnow(w.snowCover, TerrainBuilder.SnowLine(w.temperature, w.snowCover));

        // ------------------------------------------------------------------ queries

        /// <summary>Ground height at a map point (terrain, roads and roofs ignored).</summary>
        /// <summary>The handle Physics.BakeMesh takes: an EntityId from Unity 6.3 (GetInstanceID is an error from 6.5).</summary>
        static MeshHandle HandleOf(Mesh mesh)
        {
#if UNITY_6000_3_OR_NEWER
            return mesh.GetEntityId();
#else
            return mesh.GetInstanceID();
#endif
        }

        public float GroundHeight(float x, float z) => City != null ? City.heights.Sample(x, z) : 0f;

        /// <summary>Highest walkable surface below a point (roads, sidewalks, plazas or terrain).</summary>
        public float SurfaceHeight(float x, float z, float fromY = 2000f)
        {
            if (Physics.Raycast(new Vector3(x, fromY, z), Vector3.down, out var hit, 4000f, Layers.Ground, QueryTriggerInteraction.Ignore)) return hit.point.y;
            return GroundHeight(x, z);
        }

        public Vector3 Snap(V2 p, float lift = 0.05f) => new Vector3(p.x, SurfaceHeight(p.x, p.y) + lift, p.y);

        public void Teardown()
        {
            Ready = false;
            Terrain.Destroy();
            Props.Destroy();
            foreach (var c in _chunks.Values)
            {
                if (c.lod1Mesh != null) Destroy(c.lod1Mesh);
                if (c.lod0Mesh != null) Destroy(c.lod0Mesh);
            }
            _chunks.Clear();
            _roads.Clear();
            if (MapTexture != null) Destroy(MapTexture);
            Destroy(gameObject);
        }
    }
}
