// WindStreak.shader (T-WIND04) — unlit лента для визуала ветра.
// Меш строится в рантайме (WindVisualStreaks), шейдер только рисует
// мягкую по краям полосу цвета вершины. Без освещения, без теней.
Shader "ProjectC/VFX/WindStreak"
{
    Properties
    {
        _Tint ("Tint", Color) = (0.82, 0.9, 1, 1)
        _Opacity ("Opacity", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+20"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "WindStreak"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float _Opacity;
            CBUFFER_END

            Varyings vert (Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                OUT.color = IN.color;
                return OUT;
            }

            half4 frag (Varyings IN) : SV_Target
            {
                // Мягкий край поперёк ленты и сужение к хвосту и голове.
                half across = 1.0h - abs(IN.uv.y * 2.0h - 1.0h);
                half along = sin(IN.uv.x * 3.14159265h);
                half alpha = IN.color.a * _Tint.a * _Opacity * across * across * along;
                clip(alpha - 0.003h);
                return half4(IN.color.rgb * _Tint.rgb, alpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
