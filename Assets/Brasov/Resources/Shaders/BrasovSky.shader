// Procedural sky for the built-in pipeline: colour gradient driven by the time of day, sun and moon discs,
// two layers of drifting clouds lit by the sun, stars at night and a lightning flash term.
// All colours are set from script (SkySystem) in linear space.
Shader "Brasov/Sky"
{
    Properties
    {
        _NoiseTex ("Noise", 2D) = "gray" {}
        _ZenithColor ("Zenith", Color) = (0.15, 0.3, 0.65, 1)
        _HorizonColor ("Horizon", Color) = (0.6, 0.7, 0.85, 1)
        _GroundColor ("Below horizon", Color) = (0.25, 0.25, 0.27, 1)
        _SunColor ("Sun", Color) = (1, 0.95, 0.85, 1)
        _SunDir ("Sun direction", Vector) = (0, 0.7, 0.7, 0)
        _MoonDir ("Moon direction", Vector) = (0, -0.7, 0.7, 0)
        _MoonColor ("Moon", Color) = (0.8, 0.85, 1, 1)
        _CloudLit ("Cloud lit", Color) = (1, 1, 1, 1)
        _CloudShade ("Cloud shade", Color) = (0.55, 0.58, 0.65, 1)
        _CloudCover ("Cloud cover", Range(0,1)) = 0.4
        _CloudDensity ("Cloud density", Range(0,1)) = 0.9
        _CloudOffset ("Cloud offset", Vector) = (0, 0, 0, 0)
        _StarIntensity ("Stars", Range(0,4)) = 0
        _Flash ("Lightning flash", Range(0,4)) = 0
        _Exposure ("Exposure", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _NoiseTex;
            float4 _ZenithColor, _HorizonColor, _GroundColor, _SunColor, _MoonColor, _CloudLit, _CloudShade;
            float4 _SunDir, _MoonDir, _CloudOffset;
            float _CloudCover, _CloudDensity, _StarIntensity, _Flash, _Exposure;

            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }

            float Hash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float Clouds(float2 uv, float cover)
            {
                float n = tex2D(_NoiseTex, uv * 0.35).r * 0.55
                        + tex2D(_NoiseTex, uv * 1.1 + 0.37).g * 0.3
                        + tex2D(_NoiseTex, uv * 3.3 + 0.71).b * 0.15;
                return saturate((n - (1.0 - cover) * 0.85) / 0.22);
            }

            float4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float h = d.y;
                float3 sun = normalize(_SunDir.xyz);
                float3 moon = normalize(_MoonDir.xyz);

                // Sky gradient with a bright band at the horizon.
                float t = pow(saturate(h), 0.42);
                float3 col = lerp(_HorizonColor.rgb, _ZenithColor.rgb, t);
                col = lerp(col, _GroundColor.rgb, saturate(-h * 5.0));

                // Glow around the sun (Mie-like forward scattering).
                float sd = dot(d, sun);
                float sunUp = saturate(sun.y * 4.0 + 0.3);
                col += _SunColor.rgb * (pow(saturate(sd), 6.0) * 0.18 + pow(saturate(sd), 90.0) * 0.7) * sunUp;

                // Stars and moon are hidden by clouds below.
                float cloud = 0.0;
                float3 cloudCol = 0;
                if (h > 0.0)
                {
                    float2 uv = d.xz / (h + 0.12) * 0.55;
                    float c1 = Clouds(uv + _CloudOffset.xy, _CloudCover);
                    float c2 = Clouds(uv * 0.6 + _CloudOffset.zw + 3.1, _CloudCover * 0.8) * 0.6;
                    cloud = saturate(c1 + c2 * (1.0 - c1)) * saturate(h * 7.0) * _CloudDensity;
                    float thick = saturate(c1 * 1.2);
                    float toward = saturate(sd * 0.5 + 0.5);
                    cloudCol = lerp(_CloudShade.rgb, _CloudLit.rgb, saturate(toward * (1.0 - thick * 0.6) + 0.15));
                    cloudCol += _SunColor.rgb * pow(saturate(sd), 12.0) * (1.0 - thick) * 0.6 * sunUp;
                }

                float night = saturate(_StarIntensity);
                if (_StarIntensity > 0.001 && h > 0.0)
                {
                    float3 cell = floor(d * 380.0);
                    float star = Hash(cell);
                    float twinkle = 0.75 + 0.25 * sin(_Time.y * (2.0 + star * 5.0) + star * 40.0);
                    col += step(0.9965, star) * (star - 0.9965) * 285.0 * twinkle * _StarIntensity * saturate(h * 6.0);
                }

                float md = dot(d, moon);
                float moonDisc = smoothstep(0.99955, 0.99972, md);
                col += _MoonColor.rgb * (moonDisc * 2.2 + pow(saturate(md), 400.0) * 0.08) * saturate(moon.y * 8.0 + 0.2);

                float sunDisc = smoothstep(0.99986, 0.99993, sd);
                col += _SunColor.rgb * sunDisc * 18.0 * saturate(sun.y * 20.0 + 0.5);

                col = lerp(col, cloudCol, cloud);
                col += _Flash * float3(0.75, 0.8, 1.0) * (0.35 + cloud);
                return float4(col * _Exposure, 1.0);
            }
            ENDCG
        }
    }
    FallBack Off
}
