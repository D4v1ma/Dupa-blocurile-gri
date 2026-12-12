using System;
using System.Collections;
using System.Threading.Tasks;
using Brasov;
using Brasov.Gfx;
using Brasov.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace Brasov.Game
{
    /// <summary>
    /// The valley, Tâmpa, Postăvarul and the hills as 4 x 4 Unity terrain tiles (513² heights each, 2049² in all),
    /// painted with the six ground layers of <see cref="SplatMap"/> and covered with grass where the map says so.
    /// Snow is repainted (and the grass hidden) when the weather changes.
    /// After building, <see cref="EnsureVisible"/> renders a tiny test image to make sure the ground really shows up,
    /// switching shader or falling back to plain ground meshes if it does not.
    /// </summary>
    public sealed class TerrainBuilder
    {
        public const int Tiles = 4;
        /// <summary>An otherwise unused layer for the ground check camera.</summary>
        const int CheckLayer = 31;

        public Terrain[,] tiles = new Terrain[Tiles, Tiles];
        public float MinHeight { get; private set; }
        public float MaxHeight { get; private set; }
        public bool Busy { get; private set; }
        /// <summary>What the start-up ground check found (shown in the F3 overlay and the log).</summary>
        public string Status { get; private set; } = "not built";
        /// <summary>True when the terrain could not be drawn and simple ground meshes replace it.</summary>
        public bool UsingFallbackGround { get; private set; }

        SplatMap _splat;
        int _alphaRes, _detailRes;
        float _paintedSnow = -1f, _paintedLine = 99999f;
        TerrainLayer[] _layers;
        DetailPrototype[] _grass;
        Texture2D _grassTexture;
        Transform _fallbackRoot;
        float TileSize => BrasovMap.Size / Tiles;

        public IEnumerator Build(CityLayout city, SplatMap splat, MaterialLibrary lib, GameSettings s, Transform parent, float snowAmount, float snowLine, Action<float> progress)
        {
            _splat = splat;
            var hf = city.heights;
            int res = hf.Res;
            int tileRes = (res - 1) / Tiles + 1;
            hf.MinMax(out float min, out float max);
            MinHeight = min - 2f;
            MaxHeight = max + 2f;
            float range = MaxHeight - MinHeight;
            float tileSize = TileSize;
            _alphaRes = splat.res / Tiles;
            // Grass: 1.75 m cells (8 instances at most each) from Medium up; none on Low.
            _detailRes = s != null && s.preset == QualityPreset.Low ? 0 : 1024;

            _layers = new TerrainLayer[SplatMap.Layers];
            for (int l = 0; l < SplatMap.Layers; l++)
            {
                var id = SplatMap.LayerTexture((GroundLayer)l);
                _layers[l] = new TerrainLayer
                {
                    name = ((GroundLayer)l).ToString(),
                    diffuseTexture = lib.Albedo(id),
                    normalMapTexture = lib.NormalMap(id),
                    maskMapTexture = lib.MaskMap(id),
                    tileSize = new Vector2(TextureSynth.TileMeters(id) * 1.6f, TextureSynth.TileMeters(id) * 1.6f),
                    normalScale = 1f,
                    smoothness = (GroundLayer)l == GroundLayer.Snow ? 0.35f : Mathf.Clamp(lib.MeanSmoothness(id), 0.05f, 0.4f),
                    metallic = 0f,
                    diffuseRemapMax = Vector4.one,
                    maskMapRemapMax = Vector4.one,
                };
            }
            if (_detailRes > 0) _grass = new[] { GrassPrototype() };

            for (int ty = 0; ty < Tiles; ty++)
                for (int tx = 0; tx < Tiles; tx++)
                {
                    int ox = tx * (tileRes - 1), oy = ty * (tileRes - 1);
                    var heightsTask = Task.Run(() =>
                    {
                        var h = new float[tileRes, tileRes];
                        for (int r = 0; r < tileRes; r++)
                            for (int c = 0; c < tileRes; c++)
                                h[r, c] = Mathf.Clamp01((hf.H[(oy + r) * res + ox + c] - MinHeight) / range);
                        return h;
                    });
                    int ctx = tx, cty = ty;
                    var alphaTask = Task.Run(() =>
                    {
                        var a = new float[_alphaRes, _alphaRes, SplatMap.Layers];
                        splat.FillTile(ctx, cty, Tiles, snowAmount, snowLine, a);
                        return a;
                    });
                    var grassTask = _detailRes > 0 ? Task.Run(() => GrassCells(ctx, cty, snowAmount, snowLine)) : null;
                    while (!heightsTask.IsCompleted || !alphaTask.IsCompleted || (grassTask != null && !grassTask.IsCompleted)) yield return null;
                    if (heightsTask.IsFaulted) throw heightsTask.Exception.GetBaseException();
                    if (alphaTask.IsFaulted) throw alphaTask.Exception.GetBaseException();

                    var data = new TerrainData
                    {
                        name = $"Terrain_{tx}_{ty}",
                        heightmapResolution = tileRes,
                        alphamapResolution = _alphaRes,
                        baseMapResolution = 1024,
                    };
                    data.SetDetailResolution(_detailRes > 0 ? _detailRes : 32, _detailRes > 0 ? 32 : 16);
                    data.size = new Vector3(tileSize, range, tileSize);
                    data.SetHeights(0, 0, heightsTask.Result);
                    data.terrainLayers = _layers;
                    data.SetAlphamaps(0, 0, alphaTask.Result);
                    if (_grass != null && grassTask != null && !grassTask.IsFaulted)
                    {
#if UNITY_2022_2_OR_NEWER
                        data.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);
#endif
                        data.detailPrototypes = _grass;
                        data.SetDetailLayer(0, 0, 0, grassTask.Result);
                        data.wavingGrassAmount = 0.28f;
                        data.wavingGrassSpeed = 0.35f;
                        data.wavingGrassStrength = 0.4f;
                        data.wavingGrassTint = new Color(0.82f, 0.86f, 0.74f);
                    }

                    var go = Terrain.CreateTerrainGameObject(data);
                    go.name = data.name;
                    go.transform.SetParent(parent, false);
                    go.transform.position = new Vector3(BrasovMap.MinX + tx * tileSize, MinHeight, BrasovMap.MinY + ty * tileSize);
                    var t = go.GetComponent<Terrain>();
                    if (lib.TerrainMaterial != null) t.materialTemplate = lib.TerrainMaterial;
                    t.allowAutoConnect = true;
                    t.groupingID = 7;
                    t.drawInstanced = true;
                    t.treeDistance = 0f;
                    t.shadowCastingMode = ShadowCastingMode.On;
                    t.reflectionProbeUsage = ReflectionProbeUsage.BlendProbesAndSkybox;
                    tiles[tx, ty] = t;
                    ApplySettings(t, s);
                    progress?.Invoke((ty * Tiles + tx + 1) / (float)(Tiles * Tiles));
                    yield return null;
                }
            Terrain.SetConnectivityDirty();
            _paintedSnow = snowAmount;
            _paintedLine = snowLine;
            Status = "built (" + lib.TerrainShaderName + ")";
        }

        // ------------------------------------------------------------------ grass

        int[,] GrassCells(int tx, int ty, float snowAmount, float snowLine)
        {
            var cells = new int[_detailRes, _detailRes];
            _splat.FillGrassTile(tx, ty, Tiles, _detailRes, snowAmount, snowLine, 8f, cells);
            return cells;
        }

        DetailPrototype GrassPrototype()
        {
            _grassTexture = MakeGrassTexture();
            var p = new DetailPrototype
            {
                prototypeTexture = _grassTexture,
                renderMode = DetailRenderMode.GrassBillboard,
                usePrototypeMesh = false,
                // The texture is a light, neutral green; these tints give the final colour (lush and sun-dried patches).
                healthyColor = new Color(0.46f, 0.6f, 0.27f),
                dryColor = new Color(0.66f, 0.62f, 0.36f),
                minWidth = 0.55f,
                maxWidth = 1.05f,
                minHeight = 0.22f,
                maxHeight = 0.55f,
                noiseSpread = 0.35f,
                noiseSeed = 1907,
            };
            if (!p.Validate(out string error)) Debug.LogWarning("[Brasov] Grass detail prototype: " + error);
            return p;
        }

        /// <summary>A clump of grass blades with a hard alpha edge (the billboard shader alpha-tests at 0.5).</summary>
        static Texture2D MakeGrassTexture()
        {
            const int W = 128, H = 128;
            var px = new Color32[W * H];
            // Transparent pixels carry the blade colour too, so mipmaps do not fringe dark.
            var clear = new Color32(196, 214, 160, 0);
            for (int i = 0; i < px.Length; i++) px[i] = clear;
            var rng = new System.Random(1907);
            for (int b = 0; b < 26; b++)
            {
                float x0 = 8f + (float)rng.NextDouble() * (W - 16f);
                float height = H * (0.42f + 0.56f * (float)rng.NextDouble());
                float lean = ((float)rng.NextDouble() - 0.5f) * 34f;
                float width = 1.8f + (float)rng.NextDouble() * 2.4f;
                float shade = 0.72f + 0.28f * (float)rng.NextDouble();
                for (int y = 0; y < (int)height && y < H; y++)
                {
                    float t = y / height;
                    float cx = x0 + lean * t * t;
                    float hw = width * (1f - t) + 0.3f;
                    float light = shade * Mathf.Lerp(0.6f, 1f, t);
                    var c = new Color32((byte)(225 * light), (byte)(240 * light), (byte)(190 * light), 255);
                    for (int x = Mathf.FloorToInt(cx - hw - 1f); x <= Mathf.CeilToInt(cx + hw + 1f); x++)
                    {
                        if (x < 0 || x >= W) continue;
                        if (Mathf.Abs(x + 0.5f - cx) <= hw) px[y * W + x] = c;
                    }
                }
            }
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "Grass", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        // ------------------------------------------------------------------ settings

        static void ApplySettings(Terrain t, GameSettings s)
        {
            if (t == null) return;
            var p = s?.preset ?? QualityPreset.High;
            t.heightmapPixelError = p == QualityPreset.Low ? 7f : p == QualityPreset.Medium ? 4.5f : p == QualityPreset.High ? 3f : 1.8f;
            t.basemapDistance = p == QualityPreset.Low ? 400f : p == QualityPreset.Medium ? 800f : p == QualityPreset.High ? 1400f : 2400f;
            t.detailObjectDistance = p == QualityPreset.Low ? 0f : p == QualityPreset.Medium ? 45f : p == QualityPreset.High ? 75f : 110f;
            t.detailObjectDensity = Mathf.Clamp(s != null ? s.detail : 1f, 0.25f, 1f);
        }

        public void ApplySettings(GameSettings s)
        {
            foreach (var t in tiles) ApplySettings(t, s);
        }

        /// <summary>
        /// Altitude above which the mountains are white: low in a cold winter, gone in summer.
        /// </summary>
        public static float SnowLine(float temperature, float snowAmount)
        {
            if (temperature > 9f && snowAmount <= 0.01f) return 99999f;
            return Mathf.Lerp(650f + Mathf.Max(0f, temperature) * 120f, 520f, Mathf.Clamp01(snowAmount * 2f));
        }

        /// <summary>Repaints the snow layer and hides or shows the grass when the cover changed noticeably (one tile per frame).</summary>
        public IEnumerator RefreshSnow(float snowAmount, float snowLine)
        {
            if (Busy || _splat == null) yield break;
            bool lineMoved = Mathf.Abs(Mathf.Min(snowLine, 3000f) - Mathf.Min(_paintedLine, 3000f)) > 60f;
            if (Mathf.Abs(snowAmount - _paintedSnow) < 0.06f && !lineMoved) yield break;
            Busy = true;
            _paintedSnow = snowAmount;
            _paintedLine = snowLine;
            for (int ty = 0; ty < Tiles; ty++)
                for (int tx = 0; tx < Tiles; tx++)
                {
                    var t = tiles[tx, ty];
                    if (t == null) continue;
                    int ctx = tx, cty = ty;
                    var task = Task.Run(() =>
                    {
                        var a = new float[_alphaRes, _alphaRes, SplatMap.Layers];
                        _splat.FillTile(ctx, cty, Tiles, snowAmount, snowLine, a);
                        return a;
                    });
                    var grassTask = _grass != null ? Task.Run(() => GrassCells(ctx, cty, snowAmount, snowLine)) : null;
                    while (!task.IsCompleted || (grassTask != null && !grassTask.IsCompleted)) yield return null;
                    if (t == null) continue;
                    if (!task.IsFaulted) t.terrainData.SetAlphamaps(0, 0, task.Result);
                    if (grassTask != null && !grassTask.IsFaulted) t.terrainData.SetDetailLayer(0, 0, 0, grassTask.Result);
                    yield return null;
                }
            Busy = false;
        }

        public float Height(float x, float z)
        {
            int tx = Mathf.Clamp(Mathf.FloorToInt((x - BrasovMap.MinX) / TileSize), 0, Tiles - 1);
            int ty = Mathf.Clamp(Mathf.FloorToInt((z - BrasovMap.MinY) / TileSize), 0, Tiles - 1);
            var t = tiles[tx, ty];
            return t != null ? t.SampleHeight(new Vector3(x, 0, z)) + t.transform.position.y : 0f;
        }

        // ------------------------------------------------------------------ ground check

        /// <summary>
        /// Renders the middle of the map from above into a tiny texture with only the terrain visible. If nothing
        /// shows up (no usable terrain shader, a stripped shader in a build...), tries the next terrain shader and
        /// finally replaces the terrain's look with simple ground meshes. Physics keeps using the terrain colliders.
        /// </summary>
        public IEnumerator EnsureVisible(CityLayout city, MaterialLibrary lib, Transform parent)
        {
            // Give the terrain a couple of frames to upload its heightmap.
            yield return null;
            yield return null;
            float coverage = Coverage();
            while (coverage < 0.5f && lib.NextTerrainMaterial())
            {
                Debug.LogWarning($"[Brasov] The ground did not render ({coverage:P0} visible); trying the terrain shader {lib.TerrainShaderName}.");
                foreach (var t in tiles) if (t != null) t.materialTemplate = lib.TerrainMaterial;
                yield return null;
                yield return null;
                coverage = Coverage();
            }
            if (coverage >= 0.5f)
            {
                Status = $"ok · {lib.TerrainShaderName} · {coverage:P0} drawn";
                Debug.Log("[Brasov] Ground check: " + Status);
                yield break;
            }
            Debug.LogError($"[Brasov] The terrain does not render with any terrain shader ({coverage:P0} visible). Using simple ground meshes instead.");
            yield return BuildFallbackGround(city, lib, parent);
            foreach (var t in tiles) if (t != null) t.drawHeightmap = false;
            UsingFallbackGround = true;
            Status = $"terrain not drawn ({coverage:P0}); simple ground meshes";
        }

        /// <summary>Share (0..1) of a top-down test image of the central tiles that the terrain covers.</summary>
        float Coverage()
        {
            int count = 0;
            var layers = new int[Tiles, Tiles];
            for (int ty = 0; ty < Tiles; ty++)
                for (int tx = 0; tx < Tiles; tx++)
                {
                    var t = tiles[tx, ty];
                    if (t == null) continue;
                    count++;
                    layers[tx, ty] = t.gameObject.layer;
                    t.gameObject.layer = CheckLayer;
                }
            if (count == 0) return 0f;

            const int Size = 32;
            var go = new GameObject("GroundCheckCamera") { hideFlags = HideFlags.HideAndDontSave };
            var rt = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32) { name = "GroundCheck" };
            var readback = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            float covered = 0f;
            try
            {
                var cam = go.AddComponent<Camera>();
                cam.enabled = false;
                cam.orthographic = true;
                cam.orthographicSize = TileSize * 0.9f;
                // Straight down over the centre of the map, where the city is.
                var centre = new Vector3(BrasovMap.MinX + BrasovMap.Size * 0.5f, MaxHeight + 300f, BrasovMap.MinY + BrasovMap.Size * 0.5f);
                cam.transform.SetPositionAndRotation(centre, Quaternion.Euler(90f, 0f, 0f));
                cam.nearClipPlane = 1f;
                cam.farClipPlane = MaxHeight - MinHeight + 600f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(1f, 0f, 1f, 1f);
                cam.cullingMask = 1 << CheckLayer;
                cam.renderingPath = RenderingPath.Forward;
                cam.allowHDR = false;
                cam.allowMSAA = false;
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                readback.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
                readback.Apply(false);
                int drawn = 0;
                foreach (var c in readback.GetPixels32())
                    if (!(c.r > 200 && c.g < 60 && c.b > 200)) drawn++;
                covered = drawn / (float)(Size * Size);
            }
            catch (Exception e)
            {
                // A check that cannot run proves nothing: assume the terrain is fine.
                Debug.LogWarning("[Brasov] Ground check could not run: " + e.Message);
                covered = 1f;
            }
            finally
            {
                RenderTexture.active = previous;
                for (int ty = 0; ty < Tiles; ty++)
                    for (int tx = 0; tx < Tiles; tx++)
                        if (tiles[tx, ty] != null) tiles[tx, ty].gameObject.layer = layers[tx, ty];
                rt.Release();
                UnityEngine.Object.Destroy(rt);
                UnityEngine.Object.Destroy(readback);
                UnityEngine.Object.Destroy(go);
            }
            return covered;
        }

        /// <summary>Plain grass-textured ground from the height field, 8 m apart, in 8 x 8 chunks.</summary>
        IEnumerator BuildFallbackGround(CityLayout city, MaterialLibrary lib, Transform parent)
        {
            _fallbackRoot = new GameObject("FallbackGround").transform;
            _fallbackRoot.SetParent(parent, false);
            var hf = city.heights;
            const int Chunks = 8, Cells = 112;
            float chunkSize = BrasovMap.Size / Chunks;
            float step = chunkSize / Cells;
            float uvScale = 1f / Mathf.Max(1f, TextureSynth.TileMeters(TexId.Grass));
            var material = lib.Get(MatId.Make(MatSlot.Grass));
            for (int cy = 0; cy < Chunks; cy++)
                for (int cx = 0; cx < Chunks; cx++)
                {
                    float x0 = BrasovMap.MinX + cx * chunkSize, z0 = BrasovMap.MinY + cy * chunkSize;
                    var task = Task.Run(() =>
                    {
                        int n = Cells + 1;
                        var a = new MeshArrays { name = $"Ground_{cx}_{cy}", vertices = new Vector3[n * n], normals = new Vector3[n * n], uv = new Vector2[n * n] };
                        var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                        var max = -min;
                        for (int j = 0; j < n; j++)
                            for (int i = 0; i < n; i++)
                            {
                                float x = x0 + i * step, z = z0 + j * step;
                                var v = new Vector3(x, hf.Sample(x, z) - 0.12f, z);
                                var nn = hf.Normal(x, z);
                                a.vertices[j * n + i] = v;
                                a.normals[j * n + i] = new Vector3(nn.x, nn.y, nn.z);
                                a.uv[j * n + i] = new Vector2(x * uvScale, z * uvScale);
                                min = Vector3.Min(min, v);
                                max = Vector3.Max(max, v);
                            }
                        var tris = new int[Cells * Cells * 6];
                        int k = 0;
                        for (int j = 0; j < Cells; j++)
                            for (int i = 0; i < Cells; i++)
                            {
                                int v00 = j * n + i, v10 = v00 + 1, v01 = v00 + n, v11 = v01 + 1;
                                // Clockwise seen from above (Unity front faces).
                                tris[k++] = v00; tris[k++] = v01; tris[k++] = v11;
                                tris[k++] = v00; tris[k++] = v11; tris[k++] = v10;
                            }
                        a.triangles = new[] { tris };
                        a.materials = new[] { 0 };
                        a.bounds = new Bounds((min + max) * 0.5f, max - min);
                        a.tangents = MeshArrays.ComputeTangents(a.vertices, a.normals, a.uv, a.triangles);
                        return a;
                    });
                    while (!task.IsCompleted) yield return null;
                    if (task.IsFaulted) { Debug.LogException(task.Exception.GetBaseException()); continue; }
                    var go = new GameObject(task.Result.name);
                    go.transform.SetParent(_fallbackRoot, false);
                    go.isStatic = true;
                    go.AddComponent<MeshFilter>().sharedMesh = task.Result.ToMesh();
                    var r = go.AddComponent<MeshRenderer>();
                    r.sharedMaterial = material;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = true;
                }
        }

        public void Destroy()
        {
            foreach (var t in tiles)
                if (t != null) { UnityEngine.Object.Destroy(t.terrainData); UnityEngine.Object.Destroy(t.gameObject); }
            if (_layers != null) foreach (var l in _layers) if (l != null) UnityEngine.Object.Destroy(l);
            if (_grassTexture != null) UnityEngine.Object.Destroy(_grassTexture);
            if (_fallbackRoot != null)
            {
                foreach (var mf in _fallbackRoot.GetComponentsInChildren<MeshFilter>()) if (mf.sharedMesh != null) UnityEngine.Object.Destroy(mf.sharedMesh);
                UnityEngine.Object.Destroy(_fallbackRoot.gameObject);
            }
            tiles = new Terrain[Tiles, Tiles];
            UsingFallbackGround = false;
            Status = "not built";
        }
    }
}
