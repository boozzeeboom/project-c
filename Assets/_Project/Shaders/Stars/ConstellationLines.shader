// Project C: Day/Night — T-CONST01
// Линии созвездий: прорисовка по _Reveal, бегущий блик и мягкие края.
// UV0.x — прогресс вдоль отрезка (0..1), UV0.y — поперёк (0..1);
// UV1.xy — окно появления отрезка в глобальном _Reveal (0..1).

Shader "Project C/Stars/ConstellationLines"
{
    Properties
    {
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _Intensity ("Intensity", Float) = 1.25
        _Visibility ("Visibility", Range(0, 1)) = 1
        _Reveal ("Reveal", Range(0, 1)) = 0
        _ShimmerSpeed ("Shimmer Speed", Float) = 1.4
        _ShimmerStrength ("Shimmer Strength", Range(0, 2)) = 0.85
        _HorizonCutY ("Horizon Cut (sin altitude)", Float) = -0.026
        _HorizonFadeY ("Horizon Fade (sin delta)", Float) = 0.12
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+101"
            "IgnoreProjector" = "True"
        }
        LOD 100

        Pass
        {
            Blend SrcAlpha One
            ZWrite Off
            ZTest LEqual
            Cull Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 reveal : TEXCOORD1;
            };

            fixed4 _Color;
            float _Intensity;
            float _Visibility;
            float _Reveal;
            float _ShimmerSpeed;
            float _ShimmerStrength;
            float _HorizonCutY;
            float _HorizonFadeY;

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.reveal = v.uv2;

                float3 worldDir = normalize(mul((float3x3)unity_ObjectToWorld, v.vertex.xyz));
                float horizon = smoothstep(_HorizonCutY, _HorizonCutY + max(_HorizonFadeY, 0.0001), worldDir.y);

                o.color = v.color;
                o.color.a *= horizon * _Visibility * _Color.a;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float span = max(0.0001, i.reveal.y - i.reveal.x);
                float local = saturate((_Reveal - i.reveal.x) / span);

                // Мягкая голова прорисовки: линия появляется слева направо.
                float draw = 1.0 - smoothstep(local - 0.035, local + 0.035, i.uv.x);
                draw *= smoothstep(0.0, 0.045, local);

                float edge = smoothstep(0.0, 0.22, i.uv.y) * (1.0 - smoothstep(0.78, 1.0, i.uv.y));
                float shimmer = pow(saturate(0.5 + 0.5 * sin((i.uv.x * 6.5 - _Time.y * _ShimmerSpeed) * 3.1415926)), 8.0);

                float alpha = i.color.a * draw * edge * (0.62 + shimmer * _ShimmerStrength);
                float3 rgb = i.color.rgb * _Intensity * (1.0 + shimmer * 1.45);
                return fixed4(rgb, saturate(alpha));
            }
            ENDCG
        }
    }

    FallBack Off
}
