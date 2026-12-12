using UnityEngine;
#if BRASOV_PPV2
using UnityEngine.Rendering.PostProcessing;
// Post Processing v2 3.6.0 (the version for Unity 6.7) marks PostProcessLayer, PostProcessVolume and
// PostProcessProfile obsolete because the package is deprecated. It still works with the Built-in Render Pipeline.
#pragma warning disable CS0618
#endif

namespace Brasov.Game
{
    /// <summary>
    /// Camera post-processing: ACES tonemapping and grading, bloom, ambient occlusion, screen-space reflections,
    /// eye adaptation, motion blur, vignette, grain and anti-aliasing (Post Processing Stack v2).
    /// Without the package the game still runs, with plain HDR output and MSAA where possible.
    /// </summary>
    public sealed class PostFx
    {
        public bool Available { get; private set; }

#if BRASOV_PPV2
        PostProcessLayer _layer;
        PostProcessVolume _volume;
        PostProcessProfile _profile;
        ColorGrading _grading;
        Bloom _bloom;
        AmbientOcclusion _ao;
        ScreenSpaceReflections _ssr;
        AutoExposure _exposure;
        MotionBlur _motion;
        Vignette _vignette;
        Grain _grain;
#endif
        Camera _camera;
        float _weatherSaturation, _weatherContrast, _nightBlue, _damage;

        /// <summary>
        /// Adds post-processing to a camera. The camera's GameObject must be inactive so the layer can be given its
        /// resources before it wakes up; it is activated by the caller.
        /// </summary>
        public void Attach(Camera cam, GameSettings s)
        {
            _camera = cam;
#if BRASOV_PPV2
            var resources = RenderAssets.PostResources;
            if (resources == null)
            {
                Debug.LogWarning("[Brasov] Post Processing resources not found; run Brasov ▸ Setup Project. Post effects are off.");
                return;
            }
            _layer = cam.gameObject.AddComponent<PostProcessLayer>();
            _layer.Init(resources);
            _layer.volumeTrigger = cam.transform;
            _layer.volumeLayer = 1 << cam.gameObject.layer;
            _layer.stopNaNPropagation = true;

            _profile = ScriptableObject.CreateInstance<PostProcessProfile>();
            _profile.name = "BrasovPost";
            _grading = _profile.AddSettings<ColorGrading>();
            _grading.enabled.Override(true);
            _grading.gradingMode.Override(GradingMode.HighDefinitionRange);
            _grading.tonemapper.Override(Tonemapper.ACES);
            _grading.postExposure.Override(0f);
            _grading.saturation.Override(4f);
            _grading.contrast.Override(6f);
            _grading.temperature.Override(0f);

            _bloom = _profile.AddSettings<Bloom>();
            _bloom.intensity.Override(0.9f);
            _bloom.threshold.Override(1.05f);
            _bloom.softKnee.Override(0.6f);
            _bloom.diffusion.Override(7f);
            _bloom.clamp.Override(40f);

            _ao = _profile.AddSettings<AmbientOcclusion>();
            _ao.mode.Override(AmbientOcclusionMode.MultiScaleVolumetricObscurance);
            _ao.intensity.Override(0.75f);
            _ao.thicknessModifier.Override(1.4f);
            _ao.color.Override(Color.black);

            _ssr = _profile.AddSettings<ScreenSpaceReflections>();
            _ssr.preset.Override(ScreenSpaceReflectionPreset.Medium);
            _ssr.maximumMarchDistance.Override(150f);
            _ssr.distanceFade.Override(0.4f);
            _ssr.vignette.Override(0.3f);

            _exposure = _profile.AddSettings<AutoExposure>();
            _exposure.filtering.Override(new Vector2(55f, 95f));
            _exposure.minLuminance.Override(-3.5f);
            _exposure.maxLuminance.Override(2.5f);
            _exposure.keyValue.Override(1f);
            _exposure.eyeAdaptation.Override(EyeAdaptation.Progressive);
            _exposure.speedUp.Override(2.5f);
            _exposure.speedDown.Override(1.2f);

            _motion = _profile.AddSettings<MotionBlur>();
            _motion.shutterAngle.Override(160f);
            _motion.sampleCount.Override(8);

            _vignette = _profile.AddSettings<Vignette>();
            _vignette.intensity.Override(0.22f);
            _vignette.smoothness.Override(0.45f);
            _vignette.color.Override(Color.black);

            _grain = _profile.AddSettings<Grain>();
            _grain.intensity.Override(0.18f);
            _grain.size.Override(0.9f);
            _grain.colored.Override(false);

            var go = new GameObject("PostVolume");
            go.layer = cam.gameObject.layer;
            go.transform.SetParent(cam.transform, false);
            _volume = go.AddComponent<PostProcessVolume>();
            _volume.isGlobal = true;
            _volume.priority = 10f;
            _volume.sharedProfile = _profile;
            Available = true;
#endif
            Apply(s);
        }

        /// <summary>Applies the graphics settings (called on start and whenever settings change).</summary>
        public void Apply(GameSettings s)
        {
            if (_camera == null || s == null) return;
            _camera.allowHDR = true;
            bool deferred = _camera.actualRenderingPath == RenderingPath.DeferredShading;
#if BRASOV_PPV2
            if (Available)
            {
                _camera.allowMSAA = false;
                switch (s.antiAliasing)
                {
                    case AntiAliasing.FXAA: _layer.antialiasingMode = PostProcessLayer.Antialiasing.FastApproximateAntialiasing; break;
                    case AntiAliasing.SMAA:
                        _layer.antialiasingMode = PostProcessLayer.Antialiasing.SubpixelMorphologicalAntialiasing;
                        _layer.subpixelMorphologicalAntialiasing.quality = SubpixelMorphologicalAntialiasing.Quality.High;
                        break;
                    case AntiAliasing.TAA:
                        _layer.antialiasingMode = PostProcessLayer.Antialiasing.TemporalAntialiasing;
                        _layer.temporalAntialiasing.sharpness = 0.35f;
                        break;
                    default: _layer.antialiasingMode = PostProcessLayer.Antialiasing.None; break;
                }
                _ao.enabled.Override(s.ambientOcclusion);
                _ao.mode.Override(s.preset == QualityPreset.Low ? AmbientOcclusionMode.ScalableAmbientObscurance : AmbientOcclusionMode.MultiScaleVolumetricObscurance);
                // Screen-space reflections need the deferred path.
                _ssr.enabled.Override(s.reflections && deferred);
                _ssr.preset.Override(s.preset >= QualityPreset.Ultra ? ScreenSpaceReflectionPreset.High : ScreenSpaceReflectionPreset.Medium);
                _bloom.enabled.Override(s.bloom);
                _bloom.fastMode.Override(s.preset == QualityPreset.Low);
                _motion.enabled.Override(s.motionBlur);
                _exposure.enabled.Override(s.autoExposure);
                _grain.enabled.Override(s.filmGrain);
                _vignette.enabled.Override(true);
                _grading.postExposure.Override(s.brightness * 1.5f);
                return;
            }
#endif
            _camera.allowMSAA = !deferred && s.antiAliasing != AntiAliasing.Off;
            QualitySettings.antiAliasing = _camera.allowMSAA ? 4 : 0;
        }

        /// <summary>Per-frame mood: greyer and flatter in bad weather, a little cooler at night, red when hurt.</summary>
        public void SetMood(float cloudiness, float night, float hurt)
        {
            _weatherSaturation = Mathf.Lerp(_weatherSaturation, -18f * cloudiness, 0.05f);
            _weatherContrast = Mathf.Lerp(_weatherContrast, -6f * cloudiness, 0.05f);
            _nightBlue = Mathf.Lerp(_nightBlue, night, 0.05f);
            _damage = Mathf.Lerp(_damage, hurt, 0.1f);
#if BRASOV_PPV2
            if (!Available) return;
            _grading.saturation.Override(4f + _weatherSaturation - _damage * 40f);
            _grading.contrast.Override(6f + _weatherContrast);
            _grading.temperature.Override(-12f * _nightBlue + 3f * (1f - cloudiness) * (1f - _nightBlue));
            _vignette.intensity.Override(0.22f + _damage * 0.3f);
            _vignette.color.Override(Color.Lerp(Color.black, new Color(0.45f, 0f, 0f), _damage));
#endif
        }

        /// <summary>Call after a camera cut so temporal effects do not smear.</summary>
        public void Cut()
        {
#if BRASOV_PPV2
            if (Available) _layer.ResetHistory();
#endif
        }
    }
}
