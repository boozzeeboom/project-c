// StormLightning.shader — T-CLOUD60
// Additive ribbon shader for procedural lightning LineRenderers.
// uv.x runs along the bolt, uv.y across the ribbon (LineRenderer Stretch mode).
// Lives in Resources so Shader.Find("ProjectC/StormLightning") works in builds.

Shader "ProjectC/StormLightning"
{
    Properties
    {
        [HDR] _Tint ("Tint (HDR)", Color) = (1, 1, 1, 1)
        _Intensity ("Intensity", Float) = 1
        _Softness ("Edge Softness", Range(0.01, 0.5)) = 0.35
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+10"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Blend One One
        ZWrite Off
        Cull Off
        ZTest LEqual

        Pass
        {
            Name "StormLightning"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float _Intensity;
                float _Softness;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float edge = smoothstep(0.0, _Softness, input.uv.y)
                           * smoothstep(0.0, _Softness, 1.0 - input.uv.y);
                float tips = smoothstep(0.0, 0.04, input.uv.x)
                           * smoothstep(0.0, 0.06, 1.0 - input.uv.x);
                float3 color = input.color.rgb * _Tint.rgb * _Intensity;
                return half4(color * edge * tips * input.color.a, 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
