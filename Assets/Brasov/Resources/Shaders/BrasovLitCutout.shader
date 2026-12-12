// Brasov/Lit with alpha testing, for leaves, needles, fences and nets. Double-sided by default.
Shader "Brasov/Lit Cutout"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _InstanceTint ("Instance tint (per instance, linear)", Color) = (1,1,1,1)
        _MainTex ("Albedo (A = coverage)", 2D) = "white" {}
        [Normal] _BumpMap ("Normal map", 2D) = "bump" {}
        _BumpScale ("Normal strength", Float) = 1
        _MaskMap ("Mask (R metallic, G occlusion, A smoothness)", 2D) = "white" {}
        _Metallic ("Metallic", Range(0,1)) = 0
        _Glossiness ("Smoothness", Range(0,1)) = 0.5
        _OcclusionStrength ("Occlusion", Range(0,1)) = 1
        _EmissionMap ("Emission", 2D) = "white" {}
        [HDR] _EmissionColor ("Emission colour", Color) = (0,0,0,1)
        _NightOnly ("Emission only at night", Range(0,1)) = 0
        _WetSmoothness ("Smoothness when wet", Range(0,1)) = 0.6
        _Porosity ("Darkening when wet", Range(0,1)) = 0.2
        _SnowCover ("Takes snow", Range(0,1)) = 0
        _WindAmount ("Wind sway", Range(0,2)) = 0
        _Cutoff ("Alpha cutoff", Range(0,1)) = 0.5
        _OffsetFactor ("Depth offset factor", Float) = 0
        _OffsetUnits ("Depth offset units", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" "IgnoreProjector"="True" }
        LOD 300
        Cull [_Cull]
        Offset [_OffsetFactor], [_OffsetUnits]

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert alphatest:_Cutoff exclude_path:prepass nolightmap nodynlightmap nodirlightmap nometa
        #pragma target 3.0
        #include "BrasovLitCore.cginc"

        void vert(inout appdata_full v) { BrasovVert(v); }
        void surf(Input IN, inout SurfaceOutputStandard o) { BrasovSurf(IN, o); }
        ENDCG
    }
    FallBack "Legacy Shaders/Transparent/Cutout/Diffuse"
}
