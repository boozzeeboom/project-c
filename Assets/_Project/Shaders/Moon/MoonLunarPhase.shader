// Project C: Day/Night — T-MOON01 (rev.2)
// Луна как небесное тело, а не как объект сцены.
//
// Почему так:
//   - Opaque-объект на 0.85*far стоял ПЕРЕД дальними горами и перекрывал их;
//   - яркость 0.9 в LDR-пайплайне (URP HDR off, threshold bloom 0.32) давала
//     гигантский ореол bloom вместо читаемого диска.
//
// Теперь проход тегирован LightMode = "MoonSky" и рисуется
// MoonSkyRenderFeature ПОСЛЕ пост-обработки (AfterRenderingPostProcessing):
// bloom/тонмаппинг/цветокоррекция фазы его не трогают, диск остаётся резким.
// Окклюзия — ручная: по _CameraDepthTexture отбрасываем пиксели, где уже есть
// непрозрачная геометрия (горы, игрок). Небо и облака глубину не пишут,
// поэтому луна остаётся видимой над ними.

Shader "Project C/Moon/MoonLunarPhase"
{
    Properties
    {
        _MoonColor ("Moon Base Color", Color) = (0.92, 0.92, 0.86, 1.0)
        _ShadowColor ("Shadow Color", Color) = (0.055, 0.06, 0.08, 1.0)
        _CraterScale ("Crater Scale", Float) = 8.0
        _CraterContrast ("Crater Contrast", Float) = 0.3
        _MoonPhase ("Moon Phase (0-1)", Range(0, 1)) = 0.5
        _LitFraction ("Lit Fraction", Range(0, 1)) = 0.5
        _SunDirection ("Sun Direction (world, observer to sun)", Vector) = (0, 1, 0, 0)
        _RimPower ("Rim Power", Float) = 3.0
        _RimIntensity ("Rim Intensity", Range(0, 1)) = 0.12
        _DiscBrightness ("Disc Brightness", Range(0, 1)) = 0.95
        _MoonVisibility ("Visibility", Range(0, 1)) = 1.0
        _SkyDepthThreshold ("Sky Depth Threshold", Range(0.9, 1.0)) = 0.9995
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+150"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }
        LOD 200

        Pass
        {
            Name "MoonSky"
            Tags { "LightMode" = "MoonSky" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 screenPos : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
                float3 viewDir : TEXCOORD2;
                float2 uv : TEXCOORD3;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _MoonColor;
                float4 _ShadowColor;
                float _CraterScale;
                float _CraterContrast;
                float _MoonPhase;
                float _LitFraction;
                float4 _SunDirection;
                float _RimPower;
                float _RimIntensity;
                float _DiscBrightness;
                float _MoonVisibility;
                float _SkyDepthThreshold;
            CBUFFER_END

            // Ставится MoonSkyRenderFeature: 1 — _CameraDepthTexture валиден.
            float _MoonSkyDepthEnabled;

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

            Varyings vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs positions = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = positions.positionCS;
                o.screenPos = ComputeScreenPos(positions.positionCS);
                o.worldNormal = GetVertexNormalInputs(v.normalOS).normalWS;
                o.viewDir = GetWorldSpaceViewDir(positions.positionWS);
                o.uv = v.uv;
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                // Небесный объект рисуется только там, где нет непрозрачной геометрии.
                // В reversed-Z дальняя плоскость = 0, LinearEyeDepth(очищенная глубина) = far.
                if (_MoonSkyDepthEnabled > 0.5)
                {
                    float2 screenUV = i.screenPos.xy / max(i.screenPos.w, 1e-5);
                    float sceneEye = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                    clip(sceneEye - _ProjectionParams.z * _SkyDepthThreshold);
                }

                float3 n = normalize(i.worldNormal);
                float3 view = normalize(i.viewDir);
                float3 lightDir = normalize(_SunDirection.xyz);

                // Терминатор считается от реального направления на солнце:
                // фаза на диске всегда совпадает с положением луны на небе.
                float ndl = dot(n, lightDir);
                float litMask = smoothstep(-0.06, 0.06, ndl);

                float craterNoiseValue = craterNoise(i.uv * _CraterScale);
                float litCrater = lerp(1.0, 0.72 + craterNoiseValue * _CraterContrast, 0.85);
                float3 litColor = _MoonColor.rgb * litCrater;
                float3 shadowColor = _ShadowColor.rgb * (0.85 + craterNoiseValue * 0.15);

                float rim = pow(saturate(1.0 - dot(view, n)), _RimPower) * _RimIntensity;
                rim *= litMask;

                float3 moonCol = lerp(shadowColor, litColor, litMask);
                moonCol += rim * _MoonColor.rgb * (0.35 + 0.65 * _LitFraction);
                moonCol *= _DiscBrightness;

                return float4(moonCol, saturate(_MoonVisibility));
            }
            ENDHLSL
        }
    }

    FallBack Off
}
