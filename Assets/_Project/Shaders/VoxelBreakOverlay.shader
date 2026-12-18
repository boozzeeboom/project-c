// T-VOX35: оверлей разрушаемого блока шахты — контур граней + заливка по прогрессу.
// Подключается по имени через Shader.Find (как остальные ProjectC-шейдеры).
Shader "ProjectC/VoxelMine/BreakOverlay"
{
    Properties
    {
        _OutlineColor ("Outline Color", Color) = (1.0, 0.72, 0.25, 1.0)
        _FillColor ("Fill Color", Color) = (1.0, 0.45, 0.15, 1.0)
        _BlockedColor ("Blocked Color", Color) = (1.0, 0.18, 0.12, 1.0)
        _Progress ("Progress", Range(0.0, 1.0)) = 0.0
        _Blocked ("Blocked", Range(0.0, 1.0)) = 0.0
        _EdgeWidth ("Edge Width", Range(0.005, 0.2)) = 0.035
        _HitLocal ("Hit Local (0..1 cube)", Vector) = (0.5, 0.5, 0.5, 0.0)
        _FillRadial ("Fill From Hit Point", Range(0.0, 1.0)) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+50"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "BreakOverlay"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _OutlineColor;
                float4 _FillColor;
                float4 _BlockedColor;
                float _Progress;
                float _Blocked;
                float _EdgeWidth;
                float4 _HitLocal;
                float _FillRadial;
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
                float3 positionOS : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.positionOS = input.positionOS.xyz;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float progress = saturate(_Progress);
                float blocked = saturate(_Blocked);

                // UV примитива Cube: 0..1 на каждую грань -> контур по краям грани.
                float2 edgeDist = min(input.uv, 1.0 - input.uv);
                float minEdge = min(edgeDist.x, edgeDist.y);
                float edgeMask = 1.0 - smoothstep(_EdgeWidth * 0.5, _EdgeWidth, minEdge);

                float3 pos01 = saturate(input.positionOS + 0.5);
                float active = step(0.001, progress);

                // Вертикальная заливка снизу вверх (стены/боковые грани).
                float height = pos01.y;
                float verticalFill = step(height, progress) * active;
                float verticalRidge = (1.0 - smoothstep(0.0, _EdgeWidth, abs(height - progress))) * active;

                // T-VOX35b: на горизонтальных гранях (верх/низ) вертикаль не читается —
                // заливка расходится от точки удара по плоскости грани.
                float radialDist = distance(pos01, _HitLocal.xyz);
                float radialRadius = progress * 1.5;
                float radialFill = step(radialDist, radialRadius) * active;
                float radialRidge = (1.0 - smoothstep(0.0, _EdgeWidth * 1.6, abs(radialDist - radialRadius))) * active;

                float radialMode = saturate(_FillRadial);
                float fillMask = lerp(verticalFill, radialFill, radialMode);
                float ridge = lerp(verticalRidge, radialRidge, radialMode);

                float3 outline = lerp(_OutlineColor.rgb, _BlockedColor.rgb, blocked);
                float contourAlpha = edgeMask * (0.55 + 0.35 * progress) * (1.0 - blocked * 0.25);

                float fillAlpha = (fillMask * 0.28 + ridge * 0.55) * (1.0 - blocked);
                float alpha = saturate(max(contourAlpha, fillAlpha));
                float3 color = lerp(outline, _FillColor.rgb, saturate(fillMask * 0.6 + ridge));

                return half4(color, alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
