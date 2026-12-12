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
    /// painted with the six ground layers of <see cref="SplatMap"/>. Snow is repainted when the weather changes.
    /// </summary>
    public sealed class TerrainBuilder
    {
        public const int Tiles = 4;
        public Terrain[,] tiles = new Terrain[Tiles, Tiles];
        public float MinHeight { get; private set; }
        public float MaxHeight { get; private set; }
        public bool Busy { get; private set; }

        SplatMap _splat;
        int _alphaRes;
        float _paintedSnow = -1f, _paintedLine = 99999f;
        TerrainLayer[] _layers;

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
            float tileSize = BrasovMap.Size / Tiles;
            _alphaRes = splat.res / Tiles;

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
                    while (!heightsTask.IsCompleted || !alphaTask.IsCompleted) yield return null;
                    if (heightsTask.IsFaulted) throw heightsTask.Exception.GetBaseException();
                    if (alphaTask.IsFaulted) throw alphaTask.Exception.GetBaseException();

                    var data = new TerrainData
                    {
                        name = $"Terrain_{tx}_{ty}",
                        heightmapResolution = tileRes,
                        alphamapResolution = _alphaRes,
                        baseMapResolution = 1024,
                    };
                    data.SetDetailResolution(32, 16);
                    data.size = new Vector3(tileSize, range, tileSize);
                    data.SetHeights(0, 0, heightsTask.Result);
                    data.terrainLayers = _layers;
                    data.SetAlphamaps(0, 0, alphaTask.Result);

                    var go = Terrain.CreateTerrainGameObject(data);
                    go.name = data.name;
                    go.transform.SetParent(parent, false);
                    go.transform.position = new Vector3(BrasovMap.MinX + tx * tileSize, MinHeight, BrasovMap.MinY + ty * tileSize);
                    var t = go.GetComponent<Terrain>();
                    t.allowAutoConnect = true;
                    t.groupingID = 7;
                    t.drawInstanced = true;
                    t.treeDistance = 0f;
                    t.detailObjectDistance = 0f;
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
        }

        static void ApplySettings(Terrain t, GameSettings s)
        {
            if (t == null) return;
            var p = s?.preset ?? QualityPreset.High;
            t.heightmapPixelError = p == QualityPreset.Low ? 9f : p == QualityPreset.Medium ? 6f : p == QualityPreset.High ? 4f : 2.5f;
            t.basemapDistance = p == QualityPreset.Low ? 300f : p == QualityPreset.Medium ? 500f : 900f;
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

        /// <summary>Repaints the snow layer when the cover changed noticeably (one tile per frame).</summary>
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
                    while (!task.IsCompleted) yield return null;
                    if (!task.IsFaulted && t != null) t.terrainData.SetAlphamaps(0, 0, task.Result);
                    yield return null;
                }
            Busy = false;
        }

        public float Height(float x, float z)
        {
            int tx = Mathf.Clamp(Mathf.FloorToInt((x - BrasovMap.MinX) / (BrasovMap.Size / Tiles)), 0, Tiles - 1);
            int ty = Mathf.Clamp(Mathf.FloorToInt((z - BrasovMap.MinY) / (BrasovMap.Size / Tiles)), 0, Tiles - 1);
            var t = tiles[tx, ty];
            return t != null ? t.SampleHeight(new Vector3(x, 0, z)) + t.transform.position.y : 0f;
        }

        public void Destroy()
        {
            foreach (var t in tiles)
                if (t != null) { UnityEngine.Object.Destroy(t.terrainData); UnityEngine.Object.Destroy(t.gameObject); }
            if (_layers != null) foreach (var l in _layers) if (l != null) UnityEngine.Object.Destroy(l);
            tiles = new Terrain[Tiles, Tiles];
        }
    }
}
