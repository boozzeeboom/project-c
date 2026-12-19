#ifndef PROJECTC_CABLE_RIBBON_INCLUDED
#define PROJECTC_CABLE_RIBBON_INCLUDED

// Лента троса: в меше лежит только осевая линия и касательная, всё остальное
// (ширина, разворот к камере, качание, минимальная экранная ширина) — в вершинном шейдере.
// Данные меша:
//   POSITION  — осевая линия (локальные координаты сети)
//   NORMAL    — касательная к тросу
//   TEXCOORD0 — (x: длина дуги в метрах, y: ±1 сторона ленты)
//   TEXCOORD1 — (x: фаза качания 0..1, y: вес качания 0..1)
//   TEXCOORD2 — (x: половина толщины в метрах, без ограничения 0.5 м)
//   COLOR     — rgb: оттенок, a: фолбэк половины толщины / 0.25 м (старые меши без UV2)
// T-WIRE01

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

TEXTURE2D(_MainTex);
SAMPLER(sampler_MainTex);

CBUFFER_START(UnityPerMaterial)
    float4 _BaseColor;
    float4 _WindDirection;
    float _StrandStrength;
    float _StrandTiling;
    float _Roughness;
    float _MinPixelWidth;
    float _SwayAmplitude;
    float _WindSpeed;
    float _AmbientBoost;
CBUFFER_END

#define CABLE_HALF_THICKNESS_SCALE 0.25

struct CableAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    float2 uv0        : TEXCOORD0;
    float2 uv1        : TEXCOORD1;
    float2 uv2        : TEXCOORD2;
    float4 color      : COLOR;
};

struct CableVaryings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    float3 normalWS   : TEXCOORD1;
    float2 uv0        : TEXCOORD2;
    float4 color      : TEXCOORD3;
    float  fogCoord   : TEXCOORD4;
};

CableVaryings CableVertex(CableAttributes v)
{
    CableVaryings o = (CableVaryings)0;

    float3 centerOS = v.positionOS.xyz;
    float3 tangentOS = normalize(v.normalOS + float3(0.0, 1e-5, 0.0));

    float3 cameraOS = TransformWorldToObject(_WorldSpaceCameraPos.xyz);
    float3 viewOS = cameraOS - centerOS;
    float viewLen = max(length(viewOS), 1e-4);
    viewOS /= viewLen;

    // Сторона ленты: перпендикуляр к тросу и к направлению на камеру.
    float3 side = cross(tangentOS, viewOS);
    float sideLen = length(side);
    side = sideLen > 1e-5
        ? side / sideLen
        : normalize(cross(tangentOS, float3(0.0, 1.0, 0.0)) + float3(1e-4, 0.0, 0.0));

    // Качание: обе стороны смещаются одинаково, у якорей вес 0 — концы стоят.
    float phase = v.uv1.x * 6.2831853;
    float weight = v.uv1.y;
    float windTime = _Time.y * _WindSpeed;
    float sway = sin(windTime + phase) * 0.7 + sin(windTime * 2.17 + phase * 3.11) * 0.3;
    float3 windOS = normalize(TransformWorldToObjectDir(_WindDirection.xyz) + float3(1e-5, 0.0, 0.0));
    centerOS += windOS * (sway * _SwayAmplitude * weight);
    centerOS.y += sin(windTime * 1.31 + phase * 2.0) * (_SwayAmplitude * 0.18 * weight);

    // Минимальная экранная ширина: тоньше ~1.5 px при MSAA off начинает мерцать.
    float3 centerWS = TransformObjectToWorld(centerOS);
    float dist = distance(centerWS, _WorldSpaceCameraPos.xyz);
    float worldPerPixel = unity_OrthoParams.w > 0.5
        ? (2.0 * unity_OrthoParams.y / max(_ScreenParams.y, 1.0))
        : (2.0 * dist / max(unity_CameraProjection[1][1] * _ScreenParams.y, 1e-3));
    float storedHalfThickness = v.uv2.x > 1e-6
        ? v.uv2.x
        : v.color.a * CABLE_HALF_THICKNESS_SCALE;
    float halfWidth = max(storedHalfThickness, _MinPixelWidth * 0.5 * worldPerPixel);

    centerOS += side * (v.uv0.y * halfWidth);

    o.positionWS = TransformObjectToWorld(centerOS);
    o.positionCS = TransformWorldToHClip(o.positionWS);
    o.fogCoord = ComputeFogFactor(o.positionCS.z);

    // Фейковая круглая нормаль: c — поперечная координата [-1..1].
    float c = v.uv0.y;
    float3 fakeNormalOS = normalize(side * c + viewOS * sqrt(saturate(1.0 - c * c)));
    o.normalWS = TransformObjectToWorldNormal(fakeNormalOS);

    o.uv0 = v.uv0;
    o.color = v.color;
    return o;
}

half4 CableFragment(CableVaryings i)
{
    half3 albedo = _BaseColor.rgb * i.color.rgb;

    half strand = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex,
        float2(i.uv0.x * _StrandTiling, i.uv0.y * 0.5 + 0.5)).r;
    albedo *= lerp(1.0, strand, _StrandStrength);

    // Лёгкое затемнение к силуэту — лента читается как круглое сечение.
    float c = i.uv0.y;
    albedo *= 1.0 - 0.25 * c * c;

    half3 normalWS = normalize(i.normalWS);
    half3 ambient = SampleSH(normalWS) * _AmbientBoost;

    Light mainLight = GetMainLight();
    half ndl = saturate(dot(normalWS, mainLight.direction));
    half3 lit = albedo * (ambient + mainLight.color * ndl);

    half3 viewWS = SafeNormalize(_WorldSpaceCameraPos.xyz - i.positionWS);
    half3 halfWS = SafeNormalize(mainLight.direction + viewWS);
    half gloss = pow(saturate(dot(normalWS, halfWS)), lerp(8.0, 96.0, 1.0 - _Roughness));
    lit += mainLight.color * (gloss * (1.0 - _Roughness) * 0.6);

    lit = MixFog(lit, i.fogCoord);
    return half4(lit, 1.0);
}

#endif
