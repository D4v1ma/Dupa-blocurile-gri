// Minimal compile-time stand-in for the parts of com.unity.postprocessing (Post Processing Stack v2, 3.x)
// used by the game. Only used by RuntimeCheckPostFx.csproj; inside Unity the real package is referenced.
using System;
using System.Collections.Generic;

namespace UnityEngine.Rendering.PostProcessing
{
    public sealed class PostProcessResources : ScriptableObject { }

    public class ParameterOverride { public bool overrideState; }
    public class ParameterOverride<T> : ParameterOverride
    {
        public T value;
        public void Override(T x) { overrideState = true; value = x; }
    }
    public sealed class FloatParameter : ParameterOverride<float> { }
    public sealed class IntParameter : ParameterOverride<int> { }
    public sealed class BoolParameter : ParameterOverride<bool> { }
    public sealed class ColorParameter : ParameterOverride<Color> { }
    public sealed class Vector2Parameter : ParameterOverride<Vector2> { }
    public sealed class Vector4Parameter : ParameterOverride<Vector4> { }
    public sealed class TextureParameter : ParameterOverride<Texture> { }

    public class PostProcessEffectSettings : ScriptableObject
    {
        public bool active = true;
        public BoolParameter enabled = new BoolParameter();
    }

    public enum GradingMode { LowDefinitionRange, HighDefinitionRange, External }
    public enum Tonemapper { None, Neutral, ACES, Custom }
    public sealed class GradingModeParameter : ParameterOverride<GradingMode> { }
    public sealed class TonemapperParameter : ParameterOverride<Tonemapper> { }
    public sealed class ColorGrading : PostProcessEffectSettings
    {
        public GradingModeParameter gradingMode = new GradingModeParameter();
        public TonemapperParameter tonemapper = new TonemapperParameter();
        public FloatParameter postExposure = new FloatParameter();
        public FloatParameter temperature = new FloatParameter();
        public FloatParameter tint = new FloatParameter();
        public ColorParameter colorFilter = new ColorParameter();
        public FloatParameter hueShift = new FloatParameter();
        public FloatParameter saturation = new FloatParameter();
        public FloatParameter contrast = new FloatParameter();
        public Vector4Parameter lift = new Vector4Parameter();
        public Vector4Parameter gamma = new Vector4Parameter();
        public Vector4Parameter gain = new Vector4Parameter();
    }

    public sealed class Bloom : PostProcessEffectSettings
    {
        public FloatParameter intensity = new FloatParameter();
        public FloatParameter threshold = new FloatParameter();
        public FloatParameter softKnee = new FloatParameter();
        public FloatParameter clamp = new FloatParameter();
        public FloatParameter diffusion = new FloatParameter();
        public FloatParameter anamorphicRatio = new FloatParameter();
        public ColorParameter color = new ColorParameter();
        public BoolParameter fastMode = new BoolParameter();
        public TextureParameter dirtTexture = new TextureParameter();
        public FloatParameter dirtIntensity = new FloatParameter();
    }

    public enum AmbientOcclusionMode { ScalableAmbientObscurance, MultiScaleVolumetricObscurance }
    public enum AmbientOcclusionQuality { Lowest, Low, Medium, High, Ultra }
    public sealed class AmbientOcclusionModeParameter : ParameterOverride<AmbientOcclusionMode> { }
    public sealed class AmbientOcclusionQualityParameter : ParameterOverride<AmbientOcclusionQuality> { }
    public sealed class AmbientOcclusion : PostProcessEffectSettings
    {
        public AmbientOcclusionModeParameter mode = new AmbientOcclusionModeParameter();
        public FloatParameter intensity = new FloatParameter();
        public ColorParameter color = new ColorParameter();
        public BoolParameter ambientOnly = new BoolParameter();
        public FloatParameter thicknessModifier = new FloatParameter();
        public FloatParameter directLightingStrength = new FloatParameter();
        public FloatParameter radius = new FloatParameter();
        public AmbientOcclusionQualityParameter quality = new AmbientOcclusionQualityParameter();
    }

    public enum EyeAdaptation { Progressive, Fixed }
    public sealed class EyeAdaptationParameter : ParameterOverride<EyeAdaptation> { }
    public sealed class AutoExposure : PostProcessEffectSettings
    {
        public Vector2Parameter filtering = new Vector2Parameter();
        public FloatParameter minLuminance = new FloatParameter();
        public FloatParameter maxLuminance = new FloatParameter();
        public FloatParameter keyValue = new FloatParameter();
        public EyeAdaptationParameter eyeAdaptation = new EyeAdaptationParameter();
        public FloatParameter speedUp = new FloatParameter();
        public FloatParameter speedDown = new FloatParameter();
    }

    public enum ScreenSpaceReflectionPreset { Lower, Low, Medium, High, Higher, Ultra, Overkill, Custom }
    public enum ScreenSpaceReflectionResolution { Downsampled, FullSize, Supersampled }
    public sealed class ScreenSpaceReflectionPresetParameter : ParameterOverride<ScreenSpaceReflectionPreset> { }
    public sealed class ScreenSpaceReflectionResolutionParameter : ParameterOverride<ScreenSpaceReflectionResolution> { }
    public sealed class ScreenSpaceReflections : PostProcessEffectSettings
    {
        public ScreenSpaceReflectionPresetParameter preset = new ScreenSpaceReflectionPresetParameter();
        public IntParameter maximumIterationCount = new IntParameter();
        public ScreenSpaceReflectionResolutionParameter resolution = new ScreenSpaceReflectionResolutionParameter();
        public FloatParameter thickness = new FloatParameter();
        public FloatParameter maximumMarchDistance = new FloatParameter();
        public FloatParameter distanceFade = new FloatParameter();
        public FloatParameter vignette = new FloatParameter();
    }

    public sealed class MotionBlur : PostProcessEffectSettings
    {
        public FloatParameter shutterAngle = new FloatParameter();
        public IntParameter sampleCount = new IntParameter();
    }

    public enum VignetteMode { Classic, Masked }
    public sealed class VignetteModeParameter : ParameterOverride<VignetteMode> { }
    public sealed class Vignette : PostProcessEffectSettings
    {
        public VignetteModeParameter mode = new VignetteModeParameter();
        public ColorParameter color = new ColorParameter();
        public Vector2Parameter center = new Vector2Parameter();
        public FloatParameter intensity = new FloatParameter();
        public FloatParameter smoothness = new FloatParameter();
        public FloatParameter roundness = new FloatParameter();
        public BoolParameter rounded = new BoolParameter();
    }

    public sealed class Grain : PostProcessEffectSettings
    {
        public BoolParameter colored = new BoolParameter();
        public FloatParameter intensity = new FloatParameter();
        public FloatParameter size = new FloatParameter();
        public FloatParameter lumContrib = new FloatParameter();
    }

    public sealed class ChromaticAberration : PostProcessEffectSettings
    {
        public TextureParameter spectralLut = new TextureParameter();
        public FloatParameter intensity = new FloatParameter();
        public BoolParameter fastMode = new BoolParameter();
    }

    public enum KernelSize { Small, Medium, Large, VeryLarge }
    public sealed class KernelSizeParameter : ParameterOverride<KernelSize> { }
    public sealed class DepthOfField : PostProcessEffectSettings
    {
        public FloatParameter focusDistance = new FloatParameter();
        public FloatParameter aperture = new FloatParameter();
        public FloatParameter focalLength = new FloatParameter();
        public KernelSizeParameter kernelSize = new KernelSizeParameter();
    }

    public sealed class PostProcessProfile : ScriptableObject
    {
        public List<PostProcessEffectSettings> settings = new List<PostProcessEffectSettings>();
        public T AddSettings<T>() where T : PostProcessEffectSettings => null;
        public bool TryGetSettings<T>(out T outSetting) where T : PostProcessEffectSettings { outSetting = null; return false; }
        public bool HasSettings<T>() where T : PostProcessEffectSettings => false;
    }

    public sealed class PostProcessVolume : MonoBehaviour
    {
        public PostProcessProfile sharedProfile;
        public bool isGlobal;
        public float blendDistance;
        public float weight = 1f;
        public float priority;
        public PostProcessProfile profile { get; set; }
    }

    [Serializable] public sealed class TemporalAntialiasing { public float jitterSpread = 0.75f; public float sharpness = 0.25f; public float stationaryBlending = 0.95f; public float motionBlending = 0.85f; }
    [Serializable] public sealed class SubpixelMorphologicalAntialiasing { public enum Quality { Low, Medium, High } public Quality quality = Quality.High; }
    [Serializable] public sealed class FastApproximateAntialiasing { public bool fastMode; public bool keepAlpha; }
    [Serializable] public sealed class Fog { public bool enabled = true; public bool excludeSkybox = true; }

    public sealed class PostProcessLayer : MonoBehaviour
    {
        public enum Antialiasing { None, FastApproximateAntialiasing, SubpixelMorphologicalAntialiasing, TemporalAntialiasing }
        public Transform volumeTrigger;
        public LayerMask volumeLayer;
        public bool stopNaNPropagation = true;
        public bool finalBlitToCameraTarget;
        public Antialiasing antialiasingMode;
        public TemporalAntialiasing temporalAntialiasing = new TemporalAntialiasing();
        public SubpixelMorphologicalAntialiasing subpixelMorphologicalAntialiasing = new SubpixelMorphologicalAntialiasing();
        public FastApproximateAntialiasing fastApproximateAntialiasing = new FastApproximateAntialiasing();
        public Fog fog = new Fog();
        public void Init(PostProcessResources resources) { }
        public void ResetHistory() { }
    }
}
