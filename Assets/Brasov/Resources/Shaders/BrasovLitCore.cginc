// Shared body of Brasov/Lit and Brasov/Lit Cutout (built-in render pipeline, surface shaders).
// Weather comes from global properties set every frame by the runtime:
//   _BrasovWetness 0..1  rain soaked surfaces, puddles on flat ground
//   _BrasovSnow    0..1  snow cover on faces that look up
//   _BrasovNight   0..1  lights that only glow at night
//   _BrasovWind    xyz = wind direction * strength, w = gust factor
//   _BrasovNoise   tiling RGBA noise texture (R large blobs, G fine grain)
#ifndef BRASOV_LIT_CORE_INCLUDED
#define BRASOV_LIT_CORE_INCLUDED

sampler2D _MainTex;
sampler2D _BumpMap;
sampler2D _MaskMap;
sampler2D _EmissionMap;
sampler2D _BrasovNoise;

half4 _Color;
half4 _EmissionColor;
half _BumpScale;
half _Metallic;
half _Glossiness;
half _OcclusionStrength;
half _NightOnly;
half _WetSmoothness;
half _Porosity;
half _SnowCover;
half _WindAmount;

UNITY_INSTANCING_BUFFER_START(BrasovInstance)
    UNITY_DEFINE_INSTANCED_PROP(half4, _InstanceTint)
UNITY_INSTANCING_BUFFER_END(BrasovInstance)

half _BrasovWetness;
half _BrasovSnow;
half _BrasovNight;
float4 _BrasovWind;

struct Input
{
    float2 uv_MainTex;
    float3 worldPos;
    float3 worldNormal;
    INTERNAL_DATA
};

void BrasovVert(inout appdata_full v)
{
    if (_WindAmount > 0.001)
    {
        // Sway grows with height above the pivot (tree trunks stay planted).
        float3 root = mul(unity_ObjectToWorld, float4(0, 0, 0, 1)).xyz;
        float h = max(0.0, v.vertex.y);
        float phase = dot(root.xz, float2(0.13, 0.17)) + _Time.y * 1.6;
        float sway = sin(phase) * 0.65 + sin(phase * 2.7 + v.vertex.x * 0.8) * 0.2;
        float3 offs = _BrasovWind.xyz * (sway * (0.4 + _BrasovWind.w) * h * h * 0.004 * _WindAmount);
        v.vertex.xyz += mul((float3x3)unity_WorldToObject, offs);
    }
}

void BrasovSurf(Input IN, inout SurfaceOutputStandard o)
{
    half4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color * UNITY_ACCESS_INSTANCED_PROP(BrasovInstance, _InstanceTint);
    half3 n = UnpackNormal(tex2D(_BumpMap, IN.uv_MainTex));
    n.xy *= _BumpScale;
    n = normalize(n);
    half4 m = tex2D(_MaskMap, IN.uv_MainTex);
    half metallic = m.r * _Metallic;
    half smooth = m.a * _Glossiness;
    half occlusion = lerp(1.0, m.g, _OcclusionStrength);

    float3 wn = normalize(WorldNormalVector(IN, n));
    half blobs = tex2D(_BrasovNoise, IN.worldPos.xz * 0.043).r;
    half grain = tex2D(_BrasovNoise, IN.worldPos.xz * 0.31).g;
    half3 albedo = c.rgb;

    // Rain: porous materials darken and every surface gets glossier; flat ground collects puddles.
    half up = saturate(wn.y);
    half wet = _BrasovWetness * lerp(0.55, 1.0, up);
    albedo *= lerp(1.0, 1.0 - _Porosity * 0.55, wet);
    smooth = lerp(smooth, max(smooth, _WetSmoothness), wet);
    half puddle = saturate((_BrasovWetness * 0.75 - blobs) * 6.0) * saturate((up - 0.96) * 40.0) * step(0.2, _Porosity);
    albedo *= lerp(1.0, 0.8, puddle);
    smooth = lerp(smooth, 0.97, puddle);
    n = normalize(lerp(n, half3(0, 0, 1), puddle));

    // Snow settles on faces that look up, thinning out on slopes and in patches.
    half snowBase = _BrasovSnow * _SnowCover;
    half facing = saturate((wn.y - 0.42 + (blobs - 0.5) * 0.35) * 3.2);
    half snow = saturate(facing * snowBase * 1.5 - grain * 0.3 * (1.0 - snowBase));
    albedo = lerp(albedo, half3(0.86, 0.88, 0.92), snow);
    smooth = lerp(smooth, 0.3 + grain * 0.15, snow);
    metallic = lerp(metallic, 0.0, snow);
    n = normalize(lerp(n, half3(0, 0, 1), snow * 0.8));

    o.Albedo = albedo;
    o.Normal = n;
    o.Metallic = metallic;
    o.Smoothness = saturate(smooth);
    o.Occlusion = occlusion;
    half glow = lerp(1.0, _BrasovNight, _NightOnly);
    o.Emission = tex2D(_EmissionMap, IN.uv_MainTex).rgb * _EmissionColor.rgb * glow * (1.0 - snow);
    o.Alpha = c.a;
}

#endif
