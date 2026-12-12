// GlobalWaterUnlit.shader (T-WATER03) — поверхность моря: opaque unlit, процедурный шум,
// ручной exp-туман (формула Unity FogMode Exp: 1-exp(-(density*dist)^2)).
// Шум заякорен в authored-координаты: (worldPos - _RebaseOffset), как VeilRaymarchMesh.
Shader "ProjectC/GlobalWaterUnlit"
{
    Properties
    {
        _DeepColor ("Deep Color", Color) = (0.05, 0.16, 0.20, 1)
        _FoamColor ("Foam Tint", Color) = (0.35, 0.55, 0.55, 1)
        _NoiseScale ("Noise Scale", Float) = 0.004
        _FlowSpeed ("Flow Speed", Float) = 0.015
        _FogColor ("Fog Color", Color) = (0.5, 0.5, 0.5, 1)
        _FogDensity ("Fog Density", Float) = 0.0003
        _RebaseOffset ("Rebase Offset", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "GlobalWater"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _DeepColor;
                float4 _FoamColor;
                float4 _FogColor;
                float4 _RebaseOffset;
                float _NoiseScale;
                float _FlowSpeed;
                float _FogDensity;
                float _Pad;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float viewDist : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.viewDist = distance(GetCameraPositionWS(), output.positionWS);
                return output;
            }

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = (input.positionWS.xz - _RebaseOffset.xz) * _NoiseScale
                         + _Time.y * _FlowSpeed * float2(0.7, 0.3);
                float n = ValueNoise(p * 1.7) * 0.65 + ValueNoise(p * 3.9 + 11.3) * 0.35;
                n = smoothstep(0.35, 0.85, n);
                float3 col = lerp(_DeepColor.rgb, _FoamColor.rgb, n * 0.35);

                float f = _FogDensity * input.viewDist;
                float fogFactor = saturate(1.0 - exp(-f * f));
                col = lerp(col, _FogColor.rgb, fogFactor);
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
