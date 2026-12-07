Shader "Project C/Moon/MoonLunarPhase"
{
    Properties
    {
        _MoonColor ("Moon Base Color", Color) = (0.9, 0.9, 0.85, 1.0)
        _ShadowColor ("Shadow Color", Color) = (0.1, 0.1, 0.15, 1.0)
        _CraterScale ("Crater Scale", Float) = 8.0
        _CraterContrast ("Crater Contrast", Float) = 0.3
        _MoonPhase ("Moon Phase (0-1)", Range(0, 1)) = 0.5
        _LitFraction ("Lit Fraction", Range(0, 1)) = 0.5
        _SunDirection ("Sun Direction (world, observer to sun)", Vector) = (0, 1, 0, 0)
        _RimPower ("Rim Power", Float) = 3.0
        _RimIntensity ("Rim Intensity", Float) = 0.2
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 200

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 worldNormal : TEXCOORD0;
                float3 viewDir : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };

            fixed4 _MoonColor;
            fixed4 _ShadowColor;
            float _CraterScale;
            float _CraterContrast;
            float _MoonPhase;
            float _LitFraction;
            float4 _SunDirection;
            float _RimPower;
            float _RimIntensity;

            float hash(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }

            float noise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);

                return lerp(
                    lerp(hash(i), hash(i + float2(1.0, 0.0)), u.x),
                    lerp(hash(i + float2(0.0, 1.0)), hash(i + float2(1.0, 1.0)), u.x),
                    u.y
                );
            }

            float craterNoise(float2 p)
            {
                float n = noise(p * 2.0);
                n += noise(p * 4.0) * 0.5;
                n += noise(p * 8.0) * 0.25;
                return n;
            }

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.viewDir = normalize(_WorldSpaceCameraPos - mul(unity_ObjectToWorld, v.vertex).xyz);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // Терминатор считается от реального направления на солнце:
                // фаза на диске всегда совпадает с положением луны на небе.
                float3 n = normalize(i.worldNormal);
                float3 v = normalize(i.viewDir);
                float3 lightDir = normalize(_SunDirection.xyz);

                float ndl = dot(n, lightDir);
                float litMask = smoothstep(-0.06, 0.06, ndl);

                float craterNoiseValue = craterNoise(i.uv * _CraterScale);
                float litCrater = lerp(1.0, 0.72 + craterNoiseValue * _CraterContrast, 0.85);
                float3 litColor = _MoonColor.rgb * litCrater;
                float3 shadowColor = _ShadowColor.rgb * (0.85 + craterNoiseValue * 0.15);

                float rim = pow(saturate(1.0 - dot(v, n)), _RimPower) * _RimIntensity;
                rim *= litMask;

                float3 moonCol = lerp(shadowColor, litColor, litMask);
                moonCol += unity_AmbientSky.rgb * 0.06 * litMask;
                moonCol += rim * _MoonColor.rgb * (0.35 + 0.65 * _LitFraction);

                return fixed4(moonCol, 1.0);
            }
            ENDCG
        }
    }

    FallBack "Diffuse"
}
