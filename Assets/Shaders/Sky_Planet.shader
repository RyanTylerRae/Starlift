// A planet far beyond the level: lit by a fixed sun direction and never touched by scene fog.
Shader "Starlift/Sky_Planet"
{
    Properties
    {
        _ColorA ("Color A", Color) = (0.25, 0.4, 0.65, 1)
        _ColorB ("Color B", Color) = (0.1, 0.2, 0.4, 1)
        _NightColor ("Night Color", Color) = (0.01, 0.02, 0.05, 1)
        [HDR] _RimColor ("Atmosphere Color", Color) = (0.4, 0.7, 1.2, 1)
        _RimPower ("Atmosphere Falloff", Range(1, 12)) = 4
        _NoiseScale ("Surface Scale", Vector) = (2, 7, 2, 0)
        _SunDirection ("Direction To Sun (world)", Vector) = (-1, 0.5, 0, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }

        Pass
        {
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _ColorA;
                float4 _ColorB;
                float4 _NightColor;
                float4 _RimColor;
                float _RimPower;
                float4 _NoiseScale;
                float4 _SunDirection;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
            };

            float Hash(float3 p)
            {
                p = frac(p * float3(443.8975, 397.2973, 491.1871));
                p += dot(p, p.yxz + 19.19);
                return frac((p.x + p.y) * p.z);
            }

            float ValueNoise(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(
                    lerp(lerp(Hash(i + float3(0,0,0)), Hash(i + float3(1,0,0)), f.x),
                         lerp(Hash(i + float3(0,1,0)), Hash(i + float3(1,1,0)), f.x), f.y),
                    lerp(lerp(Hash(i + float3(0,0,1)), Hash(i + float3(1,0,1)), f.x),
                         lerp(Hash(i + float3(0,1,1)), Hash(i + float3(1,1,1)), f.x), f.y),
                    f.z);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionOS = IN.positionOS.xyz * 2.0;
                OUT.positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(OUT.positionWS);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 normal = normalize(IN.normalWS);
                float3 view = normalize(GetCameraPositionWS() - IN.positionWS);
                float3 p = normalize(IN.positionOS) * _NoiseScale.xyz + 11.0;

                float noise = ValueNoise(p) * 0.55 + ValueNoise(p * 2.3) * 0.3 + ValueNoise(p * 5.1) * 0.15;
                float3 surface = lerp(_ColorB.rgb, _ColorA.rgb, smoothstep(0.3, 0.7, noise));

                float sun = dot(normal, normalize(_SunDirection.xyz));
                float day = smoothstep(-0.12, 0.65, sun);
                float rim = pow(1.0 - saturate(dot(normal, view)), _RimPower);

                float3 color = lerp(_NightColor.rgb, surface, day);
                color += _RimColor.rgb * rim * (0.06 + smoothstep(-0.35, 0.4, sun));
                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
