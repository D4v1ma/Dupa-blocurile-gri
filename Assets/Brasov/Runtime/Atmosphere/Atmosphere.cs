using System;
using Brasov;
using Brasov.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace Brasov.Game
{
    /// <summary>
    /// Sun, moon, sky, ambient light, fog, clouds, rain, snow, wind and lightning for one moment of game time.
    /// The sun follows its real path over Brașov (45.65°N); the weather comes from <see cref="WeatherModel"/>.
    /// </summary>
    public sealed class Atmosphere : MonoBehaviour
    {
        public Light Sun { get; private set; }
        public float Night { get; private set; }
        public float Daylight { get; private set; }
        public float Wetness { get; private set; }
        public float SnowCover { get; private set; }
        public Vector3 Wind { get; private set; }
        public WeatherState Weather { get; private set; }
        /// <summary>Raised when lightning strikes, with the delay of the thunder in seconds.</summary>
        public event Action<float> Lightning;

        MaterialLibrary _lib;
        Material _sky;
        ReflectionProbe _probe;
        ParticleSystem _rain, _snow;
        Material _rainMat, _snowMat;
        Texture2D _rainTex, _snowTex;
        float _flash, _flashLight, _probeTimer, _windAngle, _gust, _cloudX, _cloudY;
        bool _reflections = true;
        int _probeRenderId = -1;
        float _snowSmooth = -1f, _wetSmooth = -1f;

        public void Init(MaterialLibrary lib, GameSettings s)
        {
            _lib = lib;
            var sunGo = new GameObject("Sun");
            sunGo.transform.SetParent(transform, false);
            Sun = sunGo.AddComponent<Light>();
            Sun.type = LightType.Directional;
            Sun.shadows = LightShadows.Soft;
            Sun.shadowBias = 0.04f;
            Sun.shadowNormalBias = 0.35f;
            Sun.renderMode = LightRenderMode.ForcePixel;
            RenderSettings.sun = Sun;

            _sky = lib.SkyMaterial;
            if (_sky != null) RenderSettings.skybox = _sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = 1f;

            var probeGo = new GameObject("SkyReflection");
            probeGo.transform.SetParent(transform, false);
            _probe = probeGo.AddComponent<ReflectionProbe>();
            _probe.mode = ReflectionProbeMode.Realtime;
            _probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            _probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            _probe.resolution = 128;
            _probe.size = new Vector3(6000f, 3000f, 6000f);
            _probe.boxProjection = false;
            _probe.hdr = true;
            _probe.importance = 0;
            _probe.nearClipPlane = 1f;
            _probe.farClipPlane = 2500f;
            _probe.shadowDistance = 0f;
            _probe.clearFlags = ReflectionProbeClearFlags.Skybox;

            _rainTex = StreakTexture();
            _snowTex = FlakeTexture();
            if (lib.ParticleMaterial != null)
            {
                _rainMat = new Material(lib.ParticleMaterial) { name = "Rain", mainTexture = _rainTex };
                _snowMat = new Material(lib.ParticleMaterial) { name = "Snow", mainTexture = _snowTex };
                _rain = MakePrecipitation("Rain", _rainMat, true);
                _snow = MakePrecipitation("Snow", _snowMat, false);
            }
            ApplySettings(s);
        }

        public void ApplySettings(GameSettings s)
        {
            _reflections = s == null || s.reflections;
            if (_probe != null)
            {
                _probe.enabled = _reflections;
                _probe.resolution = s != null && s.preset >= QualityPreset.High ? 256 : 128;
                _probe.cullingMask = s != null && s.preset >= QualityPreset.Ultra ? ~0 : ~(1 << 2);
            }
            if (Sun != null)
            {
                Sun.shadows = s == null || s.shadows > 0 ? (s != null && s.shadows <= 1 ? LightShadows.Hard : LightShadows.Soft) : LightShadows.None;
                Sun.shadowResolution = s == null ? LightShadowResolution.High :
                    s.shadows >= 4 ? LightShadowResolution.VeryHigh : s.shadows >= 3 ? LightShadowResolution.High : s.shadows >= 2 ? LightShadowResolution.Medium : LightShadowResolution.Low;
            }
        }

        ParticleSystem MakePrecipitation(string name, Material mat, bool rain)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = rain ? 9000 : 7000;
            main.startLifetime = rain ? 1.7f : 9f;
            main.startSpeed = 0f;
            main.startSize = rain ? new ParticleSystem.MinMaxCurve(0.025f, 0.035f) : new ParticleSystem.MinMaxCurve(0.035f, 0.075f);
            main.startColor = rain ? new Color(0.75f, 0.8f, 0.88f, 0.42f) : new Color(1f, 1f, 1f, 0.95f);
            main.gravityModifier = 0f;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = rain ? new Vector3(46f, 1f, 46f) : new Vector3(54f, 1f, 54f);
            shape.position = new Vector3(0f, rain ? 16f : 13f, 0f);
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0f);
            vel.y = new ParticleSystem.MinMaxCurve(rain ? -11f : -1.3f);
            vel.z = new ParticleSystem.MinMaxCurve(0f);
            if (!rain)
            {
                var noise = ps.noise;
                noise.enabled = true;
                noise.strength = 0.6f;
                noise.frequency = 0.35f;
                noise.scrollSpeed = 0.3f;
                noise.quality = ParticleSystemNoiseQuality.Low;
            }
            var col = ps.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.World;
            col.mode = ParticleSystemCollisionMode.Collision3D;
            col.quality = ParticleSystemCollisionQuality.Low;
            col.lifetimeLoss = 1f;
            col.radiusScale = 0.5f;
            col.collidesWith = ~(1 << 2);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            if (rain)
            {
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0.055f;
                r.lengthScale = 1.2f;
            }
            else r.renderMode = ParticleSystemRenderMode.Billboard;
            return ps;
        }

        static Texture2D StreakTexture()
        {
            var t = new Texture2D(8, 64, TextureFormat.RGBA32, false) { name = "RainStreak", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[8 * 64];
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 8; x++)
                {
                    float fx = 1f - Mathf.Abs((x + 0.5f) / 8f - 0.5f) * 2f;
                    float fy = Mathf.Sin(Mathf.PI * (y + 0.5f) / 64f);
                    px[y * 8 + x] = new Color(1f, 1f, 1f, fx * fx * fy);
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            return t;
        }

        static Texture2D FlakeTexture()
        {
            const int s = 32;
            var t = new Texture2D(s, s, TextureFormat.RGBA32, true) { name = "SnowFlake", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float dx = (x + 0.5f) / s - 0.5f, dy = (y + 0.5f) / s - 0.5f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
                    float a = Mathf.Clamp01(1f - d);
                    px[y * s + x] = new Color(1f, 1f, 1f, a * a * (3f - 2f * a));
                }
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        /// <summary>Advances the sky and weather to <paramref name="time"/> for a camera at <paramref name="cam"/>.</summary>
        public void Tick(GameTime time, WeatherState w, Vector3 cam, float dt, bool indoors = false)
        {
            Weather = w;
            int doy = time.DayOfYear;
            float solar = Astronomy.SolarHour(doy, time.Hour);
            Astronomy.SunPosition(doy, solar, out float elev, out float azim);
            var sunDir = DirectionFrom(elev, azim);
            // The moon is roughly opposite the sun, offset by its phase.
            float phase = Astronomy.MoonPhase(time.day);
            float moonHour = solar + 12f + (phase - 0.5f) * 24f;
            Astronomy.SunPosition(doy, Mathf.Repeat(moonHour, 24f), out float mElev, out float mAzim);
            var moonDir = DirectionFrom(mElev * 0.9f, mAzim);
            float moonLight = 1f - Mathf.Abs(phase - 0.5f) * 2f;

            float sinE = Mathf.Sin(elev);
            Daylight = Mathf.Clamp01(Mathf.SmoothStep(0f, 1f, (sinE + 0.1f) / 0.28f));
            Night = 1f - Mathf.Clamp01((sinE + 0.12f) / 0.16f);
            float cloud = Mathf.Clamp01(w.cloudCover);
            float overcast = Mathf.Clamp01((cloud - 0.45f) / 0.5f);
            float golden = Mathf.Clamp01(1f - Mathf.Abs(sinE - 0.05f) / 0.22f) * (1f - overcast * 0.8f);

            // Lightning.
            if (w.lightning > 0f && UnityEngine.Random.value < w.lightning * dt * 0.35f)
            {
                _flash = UnityEngine.Random.Range(1.6f, 3.2f);
                _flashLight = _flash;
                Lightning?.Invoke(UnityEngine.Random.Range(0.8f, 6f));
            }
            _flash = Mathf.Max(0f, _flash - dt * 9f);
            _flashLight = Mathf.Max(0f, _flashLight - dt * 6f);
            float flicker = _flash > 0f ? (Mathf.PerlinNoise(Time.time * 30f, 0.3f) > 0.4f ? 1f : 0.3f) : 0f;

            // Sun / moon light.
            bool useMoon = Daylight < 0.02f;
            var lightDir = useMoon ? moonDir : sunDir;
            if (lightDir.y < 0.06f) lightDir = new Vector3(lightDir.x, 0.06f, lightDir.z).normalized;
            Sun.transform.rotation = Quaternion.LookRotation(-lightDir);
            var sunWarm = new Color(1f, 0.52f, 0.25f);
            var sunNoon = new Color(1f, 0.96f, 0.9f);
            var sunCol = Color.Lerp(sunWarm, sunNoon, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(sinE / 0.45f)));
            float direct = Mathf.Clamp01((sinE + 0.02f) / 0.15f) * Mathf.Lerp(1.35f, 0.25f, overcast) * (1f - w.fog * 0.6f);
            if (useMoon)
            {
                Sun.color = new Color(0.62f, 0.72f, 1f);
                Sun.intensity = Mathf.Lerp(0.03f, 0.16f, moonLight) * Mathf.Clamp01(mElev * 6f) * (1f - overcast * 0.8f) + _flashLight * 0.8f * flicker;
                Sun.shadowStrength = 0.5f * (1f - overcast);
            }
            else
            {
                Sun.color = Color.Lerp(sunCol, new Color(0.85f, 0.88f, 0.95f), overcast * 0.7f);
                Sun.intensity = direct + _flashLight * 0.8f * flicker;
                Sun.shadowStrength = Mathf.Lerp(0.92f, 0.35f, overcast);
            }

            // Sky colours (sRGB, converted by Unity). Day blue, golden hours, night with orange city glow, grey when overcast.
            Color zenithDay = new Color(0.22f, 0.43f, 0.76f), horizonDay = new Color(0.68f, 0.79f, 0.9f);
            Color zenithDusk = new Color(0.17f, 0.25f, 0.48f), horizonDusk = new Color(1f, 0.6f, 0.36f);
            Color zenithNight = new Color(0.012f, 0.018f, 0.04f), horizonNight = new Color(0.1f, 0.085f, 0.08f);
            Color grey = Color.Lerp(new Color(0.06f, 0.06f, 0.07f), new Color(0.62f, 0.64f, 0.67f), Daylight);
            Color zenith = Color.Lerp(Color.Lerp(zenithNight, zenithDusk, Mathf.Clamp01(Daylight * 3f)), zenithDay, Mathf.Clamp01((Daylight - 0.3f) / 0.7f));
            Color horizon = Color.Lerp(Color.Lerp(horizonNight, horizonDusk, Mathf.Clamp01(Daylight * 2.5f)), horizonDay, Mathf.Clamp01((Daylight - 0.25f) / 0.6f));
            horizon = Color.Lerp(horizon, horizonDusk, golden * 0.65f);
            zenith = Color.Lerp(zenith, grey * 0.85f, overcast);
            horizon = Color.Lerp(horizon, grey, overcast);
            var fogCol = Color.Lerp(horizon, grey, Mathf.Clamp01(w.fog + w.rain * 0.6f + w.snow * 0.5f));
            float fogAmount = Mathf.Clamp01(w.fog * 1.2f + w.rain * 0.35f + w.snow * 0.5f);
            zenith = Color.Lerp(zenith, fogCol, fogAmount * 0.6f);
            horizon = Color.Lerp(horizon, fogCol, fogAmount);

            _windAngle += (Mathf.PerlinNoise(Time.time * 0.01f, 3.1f) - 0.5f) * dt * 0.2f;
            _gust = Mathf.PerlinNoise(Time.time * 0.25f, 7.7f);
            float windStrength = 0.3f + w.wind * 3.2f;
            Wind = new Vector3(Mathf.Sin(_windAngle + 0.8f), 0f, Mathf.Cos(_windAngle + 0.8f)) * windStrength;
            _cloudX += Wind.x * dt * 0.0012f;
            _cloudY += Wind.z * dt * 0.0012f;

            if (_sky != null)
            {
                _sky.SetColor("_ZenithColor", zenith);
                _sky.SetColor("_HorizonColor", horizon);
                _sky.SetColor("_GroundColor", Color.Lerp(horizon, new Color(0.18f, 0.18f, 0.2f), 0.5f) * Mathf.Lerp(0.1f, 1f, Daylight));
                _sky.SetColor("_SunColor", Color.Lerp(sunCol, Color.white, 0.2f) * (1f - overcast * 0.85f));
                _sky.SetVector("_SunDir", sunDir);
                _sky.SetVector("_MoonDir", moonDir);
                _sky.SetColor("_MoonColor", new Color(0.82f, 0.86f, 1f) * (0.35f + moonLight * 0.65f));
                var lit = Color.Lerp(Color.Lerp(new Color(0.08f, 0.08f, 0.1f), new Color(1f, 0.72f, 0.55f), Mathf.Clamp01(Daylight * 3f)), Color.white, Mathf.Clamp01((Daylight - 0.35f) / 0.5f));
                lit = Color.Lerp(lit, grey * 1.05f, overcast * 0.7f);
                _sky.SetColor("_CloudLit", lit);
                _sky.SetColor("_CloudShade", Color.Lerp(lit * 0.55f, grey * 0.7f, overcast));
                _sky.SetFloat("_CloudCover", Mathf.Lerp(0.15f, 1f, cloud));
                _sky.SetFloat("_CloudDensity", Mathf.Lerp(0.7f, 1f, overcast));
                _sky.SetVector("_CloudOffset", new Vector4(_cloudX, _cloudY, _cloudX * 1.6f, _cloudY * 1.6f));
                _sky.SetFloat("_StarIntensity", Night * (1f - cloud) * 1.2f);
                _sky.SetFloat("_Flash", _flash * flicker);
            }

            // Ambient light: sky above, horizon around, ground bounce below; the city glows orange at night.
            var cityGlow = new Color(0.07f, 0.045f, 0.025f) * Night;
            RenderSettings.ambientSkyColor = zenith * Mathf.Lerp(0.25f, 1.05f, Daylight) + cityGlow * 0.5f + Color.white * (_flashLight * 0.4f * flicker);
            RenderSettings.ambientEquatorColor = horizon * Mathf.Lerp(0.3f, 0.85f, Daylight) + cityGlow;
            RenderSettings.ambientGroundColor = new Color(0.22f, 0.2f, 0.18f) * Mathf.Lerp(0.08f, 0.55f, Daylight) + cityGlow * 0.6f + (SnowCover > 0.3f ? new Color(0.1f, 0.1f, 0.12f) * Daylight : Color.clear);
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.fogColor = fogCol * Mathf.Lerp(0.35f, 0.92f, Daylight) + cityGlow;
            float morningMist = Mathf.Clamp01(1f - Mathf.Abs(time.Hour - 7f) / 2.5f) * (w.cloudCover < 0.5f ? 0.25f : 0.1f);
            RenderSettings.fogDensity = 0.00014f + w.fog * 0.0075f + w.rain * 0.0007f + w.snow * 0.0016f + morningMist * 0.0005f + overcast * 0.00015f;

            // Wet and snowy surfaces change slowly.
            float wetTarget = Mathf.Max(w.wetness, w.rain);
            if (_wetSmooth < 0f) _wetSmooth = wetTarget;
            _wetSmooth = Mathf.MoveTowards(_wetSmooth, wetTarget, dt * (wetTarget > _wetSmooth ? 0.08f : 0.01f));
            if (_snowSmooth < 0f) _snowSmooth = w.snowCover;
            _snowSmooth = Mathf.MoveTowards(_snowSmooth, w.snowCover, dt * 0.01f);
            Wetness = _wetSmooth * (1f - _snowSmooth * 0.7f);
            SnowCover = _snowSmooth;
            _lib?.SetWeather(Wetness, SnowCover, Night, Wind, windStrength * 0.6f, _gust);

            // Rain and snow fall around the camera (not inside buildings or cars).
            UpdatePrecipitation(_rain, indoors ? 0f : w.rain, 5200f, cam);
            UpdatePrecipitation(_snow, indoors ? 0f : w.snow, 3600f, cam);

            if (_probe != null && _reflections)
            {
                _probe.transform.position = cam + Vector3.up * 2f;
                _probeTimer -= dt;
                if (_probeTimer <= 0f && (_probeRenderId < 0 || _probe.IsFinishedRendering(_probeRenderId)))
                {
                    _probeRenderId = _probe.RenderProbe();
                    _probeTimer = 1.5f;
                }
            }
        }

        void UpdatePrecipitation(ParticleSystem ps, float amount, float maxRate, Vector3 cam)
        {
            if (ps == null) return;
            ps.transform.position = cam;
            var em = ps.emission;
            em.rateOverTime = amount * maxRate;
            var vel = ps.velocityOverLifetime;
            vel.x = new ParticleSystem.MinMaxCurve(Wind.x * 0.8f);
            vel.z = new ParticleSystem.MinMaxCurve(Wind.z * 0.8f);
            if (amount > 0.01f) { if (!ps.isPlaying) ps.Play(); }
            else if (ps.isPlaying) ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }

        /// <summary>Unity direction toward a body at elevation/azimuth (radians, azimuth clockwise from north).</summary>
        public static Vector3 DirectionFrom(float elevation, float azimuth)
        {
            float c = Mathf.Cos(elevation);
            return new Vector3(Mathf.Sin(azimuth) * c, Mathf.Sin(elevation), Mathf.Cos(azimuth) * c);
        }

        void OnDestroy()
        {
            if (_rainMat != null) Destroy(_rainMat);
            if (_snowMat != null) Destroy(_snowMat);
            if (_rainTex != null) Destroy(_rainTex);
            if (_snowTex != null) Destroy(_snowTex);
        }
    }
}
