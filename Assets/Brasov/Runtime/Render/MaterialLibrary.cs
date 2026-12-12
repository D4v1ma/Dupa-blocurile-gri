using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Brasov;
using Brasov.Gfx;
using UnityEngine;
using UnityEngine.Rendering;

namespace Brasov.Game
{
    /// <summary>
    /// Owns every texture and material of the city. Textures come from <see cref="TextureSynth"/> (generated on worker
    /// threads, compressed on upload); materials are made on demand per material id (slot + palette variant).
    /// In the built-in pipeline the game's own Brasov/Lit shaders add rain, puddles, snow, night lights and wind;
    /// with URP or HDRP active the standard Lit shaders of those pipelines are used instead.
    /// </summary>
    public sealed class MaterialLibrary : IDisposable
    {
        public enum Pipeline { BuiltIn, Universal, HighDefinition }

        sealed class TexSet
        {
            public Texture2D albedo, normal, mask, emissive;
            public float meanMetal, meanSmooth, normalStrength = 1f;
        }

        public Pipeline pipeline { get; private set; }
        public bool Ready { get; private set; }
        public int TextureSize { get; private set; }
        public Texture2D NoiseTexture => _noise;
        public Texture2D SignAtlasTexture => _signAtlas;
        public Material SkyMaterial { get; private set; }
        public Material ParticleMaterial { get; private set; }
        /// <summary>
        /// Material for the Unity terrain tiles. Always set explicitly: a terrain created from script has no material,
        /// and depending on the Unity version and build such a terrain can render invisible.
        /// </summary>
        public Material TerrainMaterial { get; private set; }
        public string TerrainShaderName => TerrainMaterial != null ? TerrainMaterial.shader.name : "none";
        int _terrainShaderIndex = -1;

        readonly TexSet[] _tex = new TexSet[(int)TexId.Count];
        readonly Dictionary<int, Material> _mats = new Dictionary<int, Material>();
        readonly Dictionary<long, Material> _tinted = new Dictionary<long, Material>();
        readonly Dictionary<int, Material> _lightsOff = new Dictionary<int, Material>();
        readonly List<Material> _wettable = new List<Material>();
        Texture2D _noise, _signAtlas, _flatNormal;
        Shader _lit, _litCutout, _standard, _pipelineLit;

        static readonly int IdColor = Shader.PropertyToID("_Color");
        static readonly int IdMainTex = Shader.PropertyToID("_MainTex");
        static readonly int IdBump = Shader.PropertyToID("_BumpMap");
        static readonly int IdBumpScale = Shader.PropertyToID("_BumpScale");
        static readonly int IdMask = Shader.PropertyToID("_MaskMap");
        static readonly int IdMetallic = Shader.PropertyToID("_Metallic");
        static readonly int IdGloss = Shader.PropertyToID("_Glossiness");
        static readonly int IdOcclusion = Shader.PropertyToID("_OcclusionStrength");
        static readonly int IdEmissionMap = Shader.PropertyToID("_EmissionMap");
        static readonly int IdEmissionColor = Shader.PropertyToID("_EmissionColor");
        static readonly int IdNightOnly = Shader.PropertyToID("_NightOnly");
        static readonly int IdWetSmooth = Shader.PropertyToID("_WetSmoothness");
        static readonly int IdPorosity = Shader.PropertyToID("_Porosity");
        static readonly int IdSnowCover = Shader.PropertyToID("_SnowCover");
        static readonly int IdWind = Shader.PropertyToID("_WindAmount");
        static readonly int IdCutoff = Shader.PropertyToID("_Cutoff");
        static readonly int IdCull = Shader.PropertyToID("_Cull");
        static readonly int IdOffsetFactor = Shader.PropertyToID("_OffsetFactor");
        static readonly int IdOffsetUnits = Shader.PropertyToID("_OffsetUnits");

        public static readonly int GlobalWetness = Shader.PropertyToID("_BrasovWetness");
        public static readonly int GlobalSnow = Shader.PropertyToID("_BrasovSnow");
        public static readonly int GlobalNight = Shader.PropertyToID("_BrasovNight");
        public static readonly int GlobalWind = Shader.PropertyToID("_BrasovWind");
        public static readonly int GlobalNoise = Shader.PropertyToID("_BrasovNoise");

        public MaterialLibrary()
        {
            var rp = GraphicsSettings.currentRenderPipeline;
            string rpName = rp != null ? rp.GetType().Name : "";
            pipeline = rp == null ? Pipeline.BuiltIn : rpName.Contains("HD") ? Pipeline.HighDefinition : Pipeline.Universal;
            _lit = FindShader("Brasov/Lit");
            _litCutout = FindShader("Brasov/Lit Cutout");
            _standard = Shader.Find("Standard");
            if (pipeline == Pipeline.Universal) _pipelineLit = Shader.Find("Universal Render Pipeline/Lit");
            else if (pipeline == Pipeline.HighDefinition) _pipelineLit = Shader.Find("HDRP/Lit");
            if (pipeline != Pipeline.BuiltIn && _pipelineLit == null) pipeline = Pipeline.BuiltIn;
            if (_lit == null || _litCutout == null)
                Debug.LogWarning("[Brasov] Brasov/Lit shaders are missing or failed to compile; using Standard without weather effects.");
        }

        static Shader FindShader(string name)
        {
            var s = Shader.Find(name);
            if (s == null || !s.isSupported) return null;
#if UNITY_EDITOR
            if (UnityEditor.ShaderUtil.ShaderHasError(s)) return null;
#endif
            return s;
        }

        bool UseBrasovShaders => pipeline == Pipeline.BuiltIn && _lit != null && _litCutout != null;
        /// <summary>True when the game's own weather-aware Brasov/Lit shaders run (false: plain Standard or pipeline Lit).</summary>
        public bool CustomShaders => UseBrasovShaders;

        /// <summary>Generates and uploads every texture. <paramref name="progress"/> gets 0..1.</summary>
        public IEnumerator Load(int size, int seed, Action<float> progress)
        {
            TextureSize = size;
            _flatNormal = SolidTexture(new Color(0.5f, 0.5f, 1f, 1f), true, "FlatNormal");
            int count = (int)TexId.Count;
            var data = new TexData[count];
            var noiseTask = Task.Run(() => MakeNoise(512, seed));
            var gen = Task.Run(() => Parallel.For(0, count, i => data[i] = TextureSynth.Generate((TexId)i, size, seed)));
            while (!gen.IsCompleted)
            {
                int done = 0;
                for (int i = 0; i < count; i++) if (data[i] != null) done++;
                progress?.Invoke(0.7f * done / count);
                yield return null;
            }
            if (gen.IsFaulted) throw gen.Exception.GetBaseException();
            while (!noiseTask.IsCompleted) yield return null;
            _noise = new Texture2D(512, 512, TextureFormat.RGBA32, true, true) { name = "BrasovNoise", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear };
            _noise.SetPixelData(noiseTask.Result, 0);
            _noise.Apply(true, true);
            Shader.SetGlobalTexture(GlobalNoise, _noise);

            bool compress = size >= 256 && SystemInfo.SupportsTextureFormat(TextureFormat.DXT5);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < count; i++)
            {
                var d = data[i];
                var set = new TexSet { normalStrength = d.normalStrength };
                string n = ((TexId)i).ToString();
                set.albedo = Upload(d.albedo, size, false, compress, n + "_Albedo");
                set.normal = Upload(d.normal, size, true, compress, n + "_Normal");
                set.mask = Upload(d.mask, size, true, compress, n + "_Mask");
                if (d.emissive != null) set.emissive = Upload(d.emissive, size, false, compress, n + "_Emission");
                MaskMeans(d.mask, out set.meanMetal, out set.meanSmooth);
                _tex[i] = set;
                data[i] = null;
                if (sw.ElapsedMilliseconds > 25) { progress?.Invoke(0.7f + 0.3f * (i + 1) / count); yield return null; sw.Restart(); }
            }
            CreateSpecialMaterials();
            NextTerrainMaterial();
            Ready = true;
            progress?.Invoke(1f);
        }

        static void MaskMeans(byte[] mask, out float metal, out float smooth)
        {
            long r = 0, a = 0;
            int px = mask.Length / 4, step = Math.Max(1, px / 4096);
            int n = 0;
            for (int p = 0; p < px; p += step) { r += mask[p * 4]; a += mask[p * 4 + 3]; n++; }
            metal = r / (255f * n);
            smooth = a / (255f * n);
        }

        static Texture2D Upload(byte[] rgba, int size, bool linear, bool compress, string name)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true, linear)
            {
                name = name, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8,
            };
            t.SetPixelData(rgba, 0);
            t.Apply(true, false);
            if (compress) t.Compress(false);
            t.Apply(false, true);
            return t;
        }

        static Texture2D SolidTexture(Color c, bool linear, string name)
        {
            var t = new Texture2D(4, 4, TextureFormat.RGBA32, false, linear) { name = name };
            var px = new Color32[16];
            Color32 c32 = c;
            for (int i = 0; i < 16; i++) px[i] = c32;
            t.SetPixels32(px);
            t.Apply(false, true);
            return t;
        }

        /// <summary>Tiling RGBA noise: R large blobs, G fine grain, B medium detail, A cellular-ish.</summary>
        static byte[] MakeNoise(int size, int seed)
        {
            var n = new Noise(seed * 31 + 7);
            var px = new byte[size * size * 4];
            Parallel.For(0, size, y =>
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size, v = (float)y / size;
                    float r = n.Fbm(u * 4, v * 4, 5, 2f, 0.5f, 4) * 0.5f + 0.5f;
                    float g = n.Fbm(u * 32 + 17, v * 32 + 5, 3, 2f, 0.5f, 32) * 0.5f + 0.5f;
                    float b = n.Fbm(u * 12 + 3, v * 12 + 41, 4, 2f, 0.55f, 12) * 0.5f + 0.5f;
                    float a = 1f - Math.Abs(n.Fbm(u * 8 + 9, v * 8 + 2, 4, 2f, 0.5f, 8));
                    int o = (y * size + x) * 4;
                    px[o] = ToByte(r); px[o + 1] = ToByte(g); px[o + 2] = ToByte(b); px[o + 3] = ToByte(a);
                }
            });
            return px;
        }

        static byte ToByte(float f) => (byte)Mathf.Clamp(Mathf.RoundToInt(f * 255f), 0, 255);

        void CreateSpecialMaterials()
        {
            var sky = Shader.Find("Brasov/Sky");
            if (sky != null && sky.isSupported && pipeline == Pipeline.BuiltIn)
            {
                SkyMaterial = new Material(sky) { name = "BrasovSky" };
                SkyMaterial.SetTexture("_NoiseTex", _noise);
            }
            else
            {
                var proc = Shader.Find("Skybox/Procedural");
                if (proc != null) SkyMaterial = new Material(proc) { name = "ProceduralSky" };
            }
            var particle = Shader.Find("Brasov/Particle");
            if (particle == null) particle = Shader.Find("Legacy Shaders/Particles/Alpha Blended");
            if (particle == null) particle = Shader.Find("Sprites/Default");
            if (particle != null) ParticleMaterial = new Material(particle) { name = "BrasovParticle" };
        }

        /// <summary>Terrain shaders to try, best first, for the active pipeline.</summary>
        string[] TerrainShaderNames =>
            pipeline == Pipeline.Universal ? new[] { "Universal Render Pipeline/Terrain/Lit" } :
            pipeline == Pipeline.HighDefinition ? new[] { "HDRP/TerrainLit" } :
            new[] { "Nature/Terrain/Standard", "Nature/Terrain/Diffuse" };

        /// <summary>
        /// Switches <see cref="TerrainMaterial"/> to the next usable terrain shader (the start-up ground check calls
        /// this when the terrain does not show up). Returns false when there is none left.
        /// </summary>
        public bool NextTerrainMaterial()
        {
            var names = TerrainShaderNames;
            while (++_terrainShaderIndex < names.Length)
            {
                var shader = Shader.Find(names[_terrainShaderIndex]);
                if (shader == null || !shader.isSupported) continue;
                if (TerrainMaterial != null) UnityEngine.Object.Destroy(TerrainMaterial);
                TerrainMaterial = new Material(shader) { name = "BrasovTerrain" };
                // The standard terrain shaders take smoothness from the layers; no extra gloss on dry ground.
                if (TerrainMaterial.HasProperty("_Glossiness")) TerrainMaterial.SetFloat("_Glossiness", 0f);
                return true;
            }
            return false;
        }

        /// <summary>The shop-sign atlas built by the world builder (RGBA, sRGB, rows bottom-up).</summary>
        public void SetSignAtlas(byte[] rgba, int size)
        {
            if (_signAtlas == null || _signAtlas.width != size)
            {
                if (_signAtlas != null) UnityEngine.Object.Destroy(_signAtlas);
                _signAtlas = new Texture2D(size, size, TextureFormat.RGBA32, true, false)
                {
                    name = "SignAtlas", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 8,
                };
            }
            _signAtlas.SetPixelData(rgba, 0);
            _signAtlas.Apply(true, false);
            foreach (var kv in _mats)
            {
                var info = MaterialTable.Get(MatId.Slot(kv.Key));
                if (info.signAtlas) ApplySignTextures(kv.Value);
            }
        }

        void ApplySignTextures(Material m)
        {
            if (_signAtlas == null) return;
            SetTex(m, MainTexName, _signAtlas);
            if (UseBrasovShaders) m.SetTexture(IdEmissionMap, _signAtlas);
        }

        string MainTexName => pipeline == Pipeline.Universal ? "_BaseMap" : pipeline == Pipeline.HighDefinition ? "_BaseColorMap" : "_MainTex";

        static void SetTex(Material m, string prop, Texture t)
        {
            if (m.HasProperty(prop)) m.SetTexture(prop, t);
        }

        public Texture2D Albedo(TexId id) => _tex[(int)id]?.albedo;
        public Texture2D NormalMap(TexId id) => _tex[(int)id]?.normal;
        public Texture2D MaskMap(TexId id) => _tex[(int)id]?.mask;
        public float MeanSmoothness(TexId id) => _tex[(int)id]?.meanSmooth ?? 0.2f;

        /// <summary>The shared material for a material id (slot + variant).</summary>
        public Material Get(int matId)
        {
            if (_mats.TryGetValue(matId, out var m)) return m;
            var info = MaterialTable.Get(MatId.Slot(matId));
            var tint = MaterialTable.Tint(matId).ToUnity();
            m = Create(info, tint, MatId.Slot(matId) + "_" + MatId.Variant(matId));
            _mats[matId] = m;
            return m;
        }

        /// <summary>A material for characters and cars whose colour is chosen per instance (skin, hair, clothes, paint).</summary>
        public Material Tinted(int matId, Color tint)
        {
            Color32 c = tint;
            long key = ((long)matId << 32) | ((long)c.r << 16) | ((long)c.g << 8) | c.b;
            if (_tinted.TryGetValue(key, out var m)) return m;
            var info = MaterialTable.Get(MatId.Slot(matId));
            m = Create(info, tint, MatId.Slot(matId) + "_tint_" + ColorUtility.ToHtmlStringRGB(tint));
            _tinted[key] = m;
            return m;
        }

        /// <summary>Same material with its emission switched off (car lights when they are off).</summary>
        public Material LightsOff(int matId)
        {
            if (_lightsOff.TryGetValue(matId, out var m)) return m;
            m = new Material(Get(matId)) { name = Get(matId).name + "_off" };
            if (UseBrasovShaders) m.SetVector(IdEmissionColor, Vector4.zero);
            else if (pipeline == Pipeline.BuiltIn) { m.SetColor("_EmissionColor", Color.black); m.DisableKeyword("_EMISSION"); }
            else if (pipeline == Pipeline.Universal) { m.SetColor("_EmissionColor", Color.black); m.DisableKeyword("_EMISSION"); }
            else m.SetColor("_EmissiveColor", Color.black);
            var c = m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
            if (m.HasProperty("_Color")) m.SetColor("_Color", c * 0.55f);
            _lightsOff[matId] = m;
            return m;
        }

        Material Create(MaterialInfo info, Color tint, string name)
        {
            TexSet set = info.textured ? _tex[(int)info.texture] : null;
            if (set == null && info.textured && !Ready) set = null;
            tint.a = info.alpha <= 0f ? 1f : info.alpha;
            Material m;
            switch (pipeline)
            {
                case Pipeline.Universal: m = CreateUniversal(info, tint, set); break;
                case Pipeline.HighDefinition: m = CreateHd(info, tint, set); break;
                default: m = UseBrasovShaders && info.blend != SurfaceBlend.Transparent ? CreateBrasov(info, tint, set) : CreateStandard(info, tint, set); break;
            }
            m.name = name;
            m.enableInstancing = true;
            if (info.signAtlas) ApplySignTextures(m);
            return m;
        }

        static float Porosity(MatSlot s)
        {
            switch (s)
            {
                case MatSlot.Metal: case MatSlot.DarkMetal: case MatSlot.Glass: case MatSlot.GlassLit: case MatSlot.CarPaint: case MatSlot.CarGlass:
                case MatSlot.Chrome: case MatSlot.Plastic: case MatSlot.HeadLight: case MatSlot.TailLight: case MatSlot.Emissive: case MatSlot.LampGlow:
                case MatSlot.Gold: case MatSlot.RailSteel: case MatSlot.Sign: case MatSlot.BillboardAd: case MatSlot.Snow: case MatSlot.Water:
                case MatSlot.Skin: case MatSlot.Frame: case MatSlot.Scaffold: case MatSlot.Fence:
                    return 0f;
                case MatSlot.Asphalt: return 0.65f;
                case MatSlot.Cloth: case MatSlot.Fabric: case MatSlot.Awning: case MatSlot.Tarp: case MatSlot.Hair: return 0.6f;
                case MatSlot.Leaves: case MatSlot.Needles: case MatSlot.Grass: return 0.25f;
                default: return 0.5f;
            }
        }

        static float SnowCover(MaterialInfo info)
        {
            if (info.receivesSnow) return 1f;
            if (info.perInstanceTint || info.emission > 0f || info.blend == SurfaceBlend.Transparent) return 0f;
            switch (info.slot)
            {
                case MatSlot.Glass: case MatSlot.CarGlass: case MatSlot.Water: case MatSlot.Snow: case MatSlot.Interior: case MatSlot.Tire: case MatSlot.Rubber:
                    return 0f;
                case MatSlot.CarPaint: case MatSlot.Plastic: case MatSlot.Chrome: return 0.7f;
                default: return 0.9f;
            }
        }

        static float WindAmount(MatSlot s) => s == MatSlot.Leaves || s == MatSlot.Needles || s == MatSlot.Bark ? 1f : 0f;

        static Vector4 Hdr(ColorF c, float intensity)
        {
            var lin = c.ToUnity().linear * intensity;
            return new Vector4(lin.r, lin.g, lin.b, 1f);
        }

        Material CreateBrasov(MaterialInfo info, Color tint, TexSet set)
        {
            bool cutout = info.blend == SurfaceBlend.Cutout;
            var m = new Material(cutout ? _litCutout : _lit);
            m.SetColor(IdColor, tint);
            if (set != null)
            {
                m.SetTexture(IdMainTex, set.albedo);
                m.SetTexture(IdBump, set.normal);
                m.SetTexture(IdMask, set.mask);
                m.SetFloat(IdBumpScale, Mathf.Clamp(info.normalScale, 0f, 2f));
                bool facade = TextureSynth.IsFacade(info.texture);
                // The mask holds per-pixel metal/smoothness; scale it so the average matches the material table.
                float metalScale = set.meanMetal > 0.04f ? Mathf.Clamp(info.metallic / set.meanMetal, 0f, 2f) : 0f;
                float smoothScale = facade ? 1f : Mathf.Clamp(info.smoothness / Mathf.Max(0.05f, set.meanSmooth), 0.25f, 3f);
                m.SetFloat(IdMetallic, facade ? 1f : metalScale);
                m.SetFloat(IdGloss, smoothScale);
                m.SetFloat(IdOcclusion, 1f);
                if (set.emissive != null)
                {
                    // Facades: lit windows at night.
                    m.SetTexture(IdEmissionMap, set.emissive);
                    m.SetVector(IdEmissionColor, Hdr(ColorF.FromHex("FFE2B8"), 1.6f));
                    m.SetFloat(IdNightOnly, 1f);
                }
            }
            else
            {
                m.SetTexture(IdBump, _flatNormal);
                m.SetFloat(IdMetallic, info.metallic);
                m.SetFloat(IdGloss, info.smoothness);
                m.SetFloat(IdOcclusion, 0f);
            }
            if (info.emission > 0f)
            {
                m.SetVector(IdEmissionColor, Hdr(info.emissionColor, info.emission));
                m.SetFloat(IdNightOnly, info.emissiveAtNight ? 1f : 0f);
            }
            m.SetFloat(IdWetSmooth, Mathf.Clamp01(info.wetSmoothness));
            m.SetFloat(IdPorosity, Porosity(info.slot));
            m.SetFloat(IdSnowCover, SnowCover(info));
            m.SetFloat(IdWind, WindAmount(info.slot));
            m.SetFloat(IdCull, info.doubleSided || cutout ? (float)CullMode.Off : (float)CullMode.Back);
            if (cutout) m.SetFloat(IdCutoff, 0.5f);
            if (info.decal)
            {
                m.SetFloat(IdOffsetFactor, -1f);
                m.SetFloat(IdOffsetUnits, -2f);
                m.renderQueue = (int)RenderQueue.Geometry + 10;
            }
            return m;
        }

        Material CreateStandard(MaterialInfo info, Color tint, TexSet set)
        {
            var m = new Material(_standard);
            m.SetColor("_Color", tint);
            if (set != null)
            {
                m.SetTexture("_MainTex", set.albedo);
                m.SetTexture("_BumpMap", set.normal);
                m.SetFloat("_BumpScale", info.normalScale);
                m.EnableKeyword("_NORMALMAP");
                m.SetTexture("_MetallicGlossMap", set.mask);
                m.EnableKeyword("_METALLICGLOSSMAP");
                m.SetFloat("_GlossMapScale", TextureSynth.IsFacade(info.texture) ? 1f : Mathf.Clamp(info.smoothness / Mathf.Max(0.05f, set.meanSmooth), 0.25f, 1.5f));
                m.SetTexture("_OcclusionMap", set.mask);
                if (set.emissive != null)
                {
                    m.SetTexture("_EmissionMap", set.emissive);
                    m.SetColor("_EmissionColor", new Color(1f, 0.85f, 0.65f) * 0.4f);
                    m.EnableKeyword("_EMISSION");
                }
            }
            else
            {
                m.SetFloat("_Glossiness", info.smoothness);
                m.SetFloat("_Metallic", info.metallic);
            }
            if (info.emission > 0f)
            {
                m.SetVector("_EmissionColor", Hdr(info.emissionColor, info.emissiveAtNight ? info.emission * 0.25f : info.emission));
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            switch (info.blend)
            {
                case SurfaceBlend.Cutout:
                    m.SetFloat("_Mode", 1f);
                    m.SetOverrideTag("RenderType", "TransparentCutout");
                    m.SetFloat("_Cutoff", 0.5f);
                    m.EnableKeyword("_ALPHATEST_ON");
                    m.renderQueue = (int)RenderQueue.AlphaTest;
                    break;
                case SurfaceBlend.Transparent:
                    bool glassy = info.smoothness > 0.8f;
                    m.SetFloat("_Mode", glassy ? 3f : 2f);
                    m.SetOverrideTag("RenderType", "Transparent");
                    m.SetInt("_SrcBlend", glassy ? (int)BlendMode.One : (int)BlendMode.SrcAlpha);
                    m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                    m.SetInt("_ZWrite", 0);
                    m.EnableKeyword(glassy ? "_ALPHAPREMULTIPLY_ON" : "_ALPHABLEND_ON");
                    m.renderQueue = (int)RenderQueue.Transparent;
                    break;
            }
            return m;
        }

        Material CreateUniversal(MaterialInfo info, Color tint, TexSet set)
        {
            var m = new Material(_pipelineLit);
            m.SetColor("_BaseColor", tint);
            if (set != null)
            {
                m.SetTexture("_BaseMap", set.albedo);
                m.SetTexture("_BumpMap", set.normal);
                m.EnableKeyword("_NORMALMAP");
                m.SetTexture("_MetallicGlossMap", set.mask);
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.SetTexture("_OcclusionMap", set.mask);
                m.EnableKeyword("_OCCLUSIONMAP");
                if (set.emissive != null)
                {
                    m.SetTexture("_EmissionMap", set.emissive);
                    m.SetColor("_EmissionColor", new Color(1f, 0.85f, 0.65f) * 0.4f);
                    m.EnableKeyword("_EMISSION");
                }
            }
            m.SetFloat("_Smoothness", info.smoothness);
            m.SetFloat("_Metallic", info.metallic);
            if (info.emission > 0f)
            {
                m.SetVector("_EmissionColor", Hdr(info.emissionColor, info.emission));
                m.EnableKeyword("_EMISSION");
            }
            if (info.doubleSided) m.SetFloat("_Cull", 0f);
            if (info.blend == SurfaceBlend.Cutout)
            {
                m.SetFloat("_AlphaClip", 1f);
                m.SetFloat("_Cutoff", 0.5f);
                m.EnableKeyword("_ALPHATEST_ON");
                m.renderQueue = (int)RenderQueue.AlphaTest;
            }
            else if (info.blend == SurfaceBlend.Transparent)
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
                m.SetOverrideTag("RenderType", "Transparent");
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            return m;
        }

        Material CreateHd(MaterialInfo info, Color tint, TexSet set)
        {
            // Basic mapping only: HDRP needs its own material validation for transparency, which is done in the editor.
            var m = new Material(_pipelineLit);
            m.SetColor("_BaseColor", tint);
            if (set != null)
            {
                m.SetTexture("_BaseColorMap", set.albedo);
                m.SetTexture("_NormalMap", set.normal);
                m.EnableKeyword("_NORMALMAP");
                m.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
                m.SetTexture("_MaskMap", set.mask);
                m.EnableKeyword("_MASKMAP");
            }
            m.SetFloat("_Smoothness", info.smoothness);
            m.SetFloat("_Metallic", info.metallic);
            if (info.emission > 0f) m.SetColor("_EmissiveColor", info.emissionColor.ToUnity().linear * info.emission * 2000f);
            if (info.blend == SurfaceBlend.Cutout)
            {
                m.SetFloat("_AlphaCutoffEnable", 1f);
                m.SetFloat("_AlphaCutoff", 0.5f);
                m.EnableKeyword("_ALPHATEST_ON");
            }
            if (info.doubleSided) m.SetFloat("_DoubleSidedEnable", 1f);
            return m;
        }

        /// <summary>Pushes the weather into the shaders. Called every frame by the weather system.</summary>
        public void SetWeather(float wetness, float snow, float night, Vector3 windDir, float windStrength, float gust)
        {
            Shader.SetGlobalFloat(GlobalWetness, Mathf.Clamp01(wetness));
            Shader.SetGlobalFloat(GlobalSnow, Mathf.Clamp01(snow));
            Shader.SetGlobalFloat(GlobalNight, Mathf.Clamp01(night));
            var w = windDir.normalized * windStrength;
            Shader.SetGlobalVector(GlobalWind, new Vector4(w.x, w.y, w.z, gust));
        }

        public void Dispose()
        {
            foreach (var m in _mats.Values) if (m != null) UnityEngine.Object.Destroy(m);
            foreach (var m in _tinted.Values) if (m != null) UnityEngine.Object.Destroy(m);
            foreach (var m in _lightsOff.Values) if (m != null) UnityEngine.Object.Destroy(m);
            _mats.Clear(); _tinted.Clear(); _lightsOff.Clear(); _wettable.Clear();
            foreach (var s in _tex)
            {
                if (s == null) continue;
                UnityEngine.Object.Destroy(s.albedo); UnityEngine.Object.Destroy(s.normal); UnityEngine.Object.Destroy(s.mask);
                if (s.emissive != null) UnityEngine.Object.Destroy(s.emissive);
            }
            Array.Clear(_tex, 0, _tex.Length);
            if (_noise != null) UnityEngine.Object.Destroy(_noise);
            if (_signAtlas != null) UnityEngine.Object.Destroy(_signAtlas);
            if (_flatNormal != null) UnityEngine.Object.Destroy(_flatNormal);
            if (SkyMaterial != null) UnityEngine.Object.Destroy(SkyMaterial);
            if (ParticleMaterial != null) UnityEngine.Object.Destroy(ParticleMaterial);
            if (TerrainMaterial != null) UnityEngine.Object.Destroy(TerrainMaterial);
            Ready = false;
        }
    }
}
