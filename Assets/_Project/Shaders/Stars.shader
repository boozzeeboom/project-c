// Project C: Day/Night — T-CONST01
// Круглые звёзды с температурой цвета, мерцанием и затуханием у горизонта.
// Меш звёзд строится в ConstellationController: quad на звезду, UV0 = локальные [-1..1],
// UV1.x = фаза мерцания, UV1.y = звёздная величина.

Shader "Project C/Stars/Stars"
{
    Properties
    {
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _Intensity ("Intensity", Float) = 1.35
        _TwinkleSpeed ("Twinkle Speed", Float) = 2.1
        _TwinkleAmount ("Twinkle Amount", Range(0, 1)) = 0.32
        _CorePower ("Core Power", Float) = 2.4
        _Visibility ("Visibility", Range(0, 1)) = 1
        _HorizonCutY ("Horizon Cut (sin altitude)", Float) = -0.026
        _HorizonFadeY ("Horizon Fade (sin delta)", Float) = 0.12
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+100"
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
                float seed : TEXCOORD1;
            };

            fixed4 _Color;
            float _Intensity;
            float _TwinkleSpeed;
            float _TwinkleAmount;
            float _CorePower;
            float _Visibility;
            float _HorizonCutY;
            float _HorizonFadeY;

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.seed = v.uv2.x;

                // Затухание у горизонта считается в мире: купол может быть наклонён,
                // поэтому звёзды восходят и заходят вместе с вращением неба.
                float3 worldDir = normalize(mul((float3x3)unity_ObjectToWorld, v.vertex.xyz));
                float horizon = smoothstep(_HorizonCutY, _HorizonCutY + max(_HorizonFadeY, 0.0001), worldDir.y);

                o.color = v.color;
                o.color.a *= horizon * _Visibility * _Color.a;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float d = length(i.uv);
                float disc = saturate(1.0 - d);
                float core = pow(disc, _CorePower);
                float halo = pow(disc, 1.35) * 0.38;

                float twinkle = 1.0 - _TwinkleAmount
                    + _TwinkleAmount * sin(_Time.y * _TwinkleSpeed * (0.65 + i.seed * 0.9) + i.seed * 6.2831853);

                float alpha = (core + halo) * i.color.a * saturate(twinkle);
                float3 rgb = i.color.rgb * _Color.rgb * _Intensity * (0.72 + core * 0.85);
                return fixed4(rgb, saturate(alpha));
            }
            ENDCG
        }
    }

    FallBack Off
}
