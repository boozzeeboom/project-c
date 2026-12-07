// T-WTRP01 — visual-only water ribbon for the water purifier outlets.
// Unlit, transparent, double-sided, no depth write. The UV.y is scrolled by
// _Time to read as falling water; no particles, colliders or gameplay.
Shader "ProjectC/WaterRibbon"
{
    Properties
    {
        _Color ("Water Color", Color) = (0.42, 0.68, 0.66, 1)
        _FoamColor ("Foam Color", Color) = (0.86, 0.96, 0.94, 1)
        _Alpha ("Alpha", Range(0, 1)) = 0.72
        _FlowSpeed ("Flow Speed", Float) = 2.4
        _StreakScale ("Streak Scale", Float) = 9
        _EdgeSoftness ("Edge Softness", Range(0.01, 0.5)) = 0.18
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "WaterRibbon"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _FoamColor;
                float _Alpha;
                float _FlowSpeed;
                float _StreakScale;
                float _EdgeSoftness;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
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
                float time = _Time.y * _FlowSpeed;
                float2 uv = input.uv;
                float2 q = float2(uv.x * 2.2, uv.y * _StreakScale - time);

                float n1 = ValueNoise(q * 1.7);
                float n2 = ValueNoise(q * 3.1 + 11.3);
                float streak = saturate(n1 * 0.62 + n2 * 0.38);
                streak = smoothstep(0.30, 0.86, streak);

                float edge = smoothstep(0.0, _EdgeSoftness, uv.x) *
                             (1.0 - smoothstep(1.0 - _EdgeSoftness, 1.0, uv.x));
                float topFade = smoothstep(0.0, 0.035, uv.y);
                float bottomFade = 1.0 - smoothstep(0.93, 1.0, uv.y);
                float alpha = _Alpha * edge * topFade * bottomFade * (0.55 + 0.45 * streak);

                float3 color = lerp(_Color.rgb, _FoamColor.rgb, streak * 0.62);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
