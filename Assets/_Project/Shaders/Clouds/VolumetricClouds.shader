// VolumetricClouds.shader — CLOUD_system 3.0 TUNING
// NO hardcoded values. All parameters via Shader.SetGlobal* uniforms.
// Pass 0: B&W density (debug)
// Pass 1: Raymarch + depth-test → full/half-res cloudRT
// Pass 2: Full-res depth-aware composite → colorTarget (T-CLOUD47)
// T-CLOUD43 lighting adapted from Fishypants/cloudscape (MIT).
// Copyright (c) 2026 Michael Cook. Full notice:
// docs/world/CLOUD_system/research/CLOUDSCAPE_LICENSE.txt

Shader "Hidden/ProjectC/VolumetricClouds"
{
    Properties
    {
        _CloudBottomY ("Cloud Bottom Y", Float) = 800.0
        _CloudTopY ("Cloud Top Y", Float) = 7000.0
        _RaymarchSteps ("Raymarch Steps", Int) = 48
        _MaxRayDistance ("Max Ray Distance", Float) = 5000.0
        _HeightEdgeSoftness ("Height Edge Softness", Range(0.01, 1.5)) = 0.3
        _CoverageScale ("Coverage Scale", Float) = 0.0008
        _DepthFadeDistance ("Depth Fade Distance", Range(10, 2000)) = 200
        [HideInInspector] _BlueNoiseTex ("Blue Noise", 2D) = "black" {}
        [HideInInspector] _WindOffset ("Wind Offset", Vector) = (0, 0, 0, 0)
        [HideInInspector] _CloudRebaseOffset ("Cloud Rebase Offset", Vector) = (0, 0, 0, 0)
        [HideInInspector] _LocalDensityRT ("Local Density", 3D) = "" {}
        [HideInInspector] _LocalDensityCenter ("LD Center", Vector) = (0,0,0,0)
        [HideInInspector] _LocalDensitySize ("LD Size", Float) = 1920
        [HideInInspector] _LocalDensityInfluence ("LD Influence", Float) = 1
        [HideInInspector] _LocalDisplacementRT ("Local Displacement", 3D) = "" {}
        [HideInInspector] _LocalDisplacementCenter ("LDisp Center", Vector) = (0,0,0,0)
        [HideInInspector] _LocalDisplacementSize ("LDisp Size", Float) = 1920
        [HideInInspector] _LocalDisplacementStrength ("LDisp Strength", Float) = 300

        // NOTE (T-CLOUD38): storm uniforms (_StormDensityMult, _StormNoiseScale, …)
        // deliberately NOT declared in Properties — only in HLSLINCLUDE below.
        // If they live in Properties, `new Material(shader)` copies their defaults
        // into material properties, which SHADOW Shader.SetGlobal* from
        // StormCellDirector → runtime tweaking stops working. Globals-only fixes it.
    }

    SubShader
    {
        Cull Off
        ZWrite Off
        ZTest Always   // manual depth test via SampleSceneDepth in fragment

        HLSLINCLUDE
        #pragma target 5.0
        #pragma exclude_renderers gles

        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Assets/_Project/Shaders/Clouds/CloudNoise.hlsl"
        #include "Assets/_Project/Shaders/Clouds/CloudCommon.hlsl"

        // === Material properties (in Properties, set via mat.Set*) ===
        float _CloudBottomY, _CloudTopY;   // global min/max for RaySlabIntersection
        int _RaymarchSteps;
        float _MaxRayDistance;
        float _HeightEdgeSoftness;
        float _CoverageScale;
        float _DepthFadeDistance;
        float4 _WindOffset;
        float4 _CloudRebaseOffset;

        // === Multi-layer arrays (max 4 layers) ===
        float4 _LayerBounds[4];          // x=bottom, y=top, z=coverageThreshold, w=densityMult
        float4 _LayerDayTop[4];
        float4 _LayerDayMid[4];
        float4 _LayerDayBot[4];
        float4 _LayerSunsetTop[4];
        float4 _LayerSunsetMid[4];
        float4 _LayerSunsetBot[4];
        int _LayerCount;
        int _DebugLayerMask; // bit 0=layer0, bit1=layer1, … 0 = all
        int _LayerNoiseMask; // bit=0 → shared noise, bit=1 → independent noise per layer
        float _DebugDensityScale; // debug pass multiplier

        // === Global-only ===
        float _NoiseTileSize;
        float _LightAbsorption;
        float _CloudOpacity;
        float _CloudColorIntensity;
        float _CloudLightingV4Strength;
        float _CloudShapeV4Strength;
        float _CloudDetailV4Strength;
        float _CloudStableV4Strength;
        float _CloudNoiseMaxLod;
        float _CloudPixelAngle;
        float3 _SunDirection;

        TEXTURE3D(_CloudNoise3D);
        SAMPLER(sampler_CloudNoise3D);

        // === Phase 2.2: LocalDensityBuffer ===
        TEXTURE3D(_LocalDensityRT);
        SAMPLER(sampler_LocalDensityRT);
        float3 _LocalDensityCenter;
        float _LocalDensitySize;
        float _LocalDensityInfluence;

        // === Variant B: Displacement ===
        TEXTURE3D(_LocalDisplacementRT);
        SAMPLER(sampler_LocalDisplacementRT);
        float3 _LocalDisplacementCenter;
        float  _LocalDisplacementSize;
        float  _LocalDisplacementStrength;

        TEXTURE2D(_BlueNoiseTex);
        SAMPLER(sampler_BlueNoiseTex);
        float4 _BlueNoiseTex_TexelSize;

        // === Storm Cells (Phase 2.4) ===
        float4 _StormCellPos[8];
        float4 _StormCellParams[8];
        int _StormCellCount;
        float _StormDensityMult;
        float4 _StormColorDark;
        float4 _StormColorLight;
        float _StormEdgeSoftness;
        float _StormVerticalPeak;
        float _StormNoiseScale;
        float _StormNoiseStrength;
        int _StormNoiseOctaves;
        float _StormNoiseSpeed;
        float _StormClusterContrast;
        float _StormVerticalNoiseStr;   // vertical noise modulation strength (0–1)
        float _StormVerticalWarp;       // extra Y-axis warp multiplier (0–3)
        float _StormAnvil;              // 0 = cylinder, 1 = wide anvil cap (T-CLOUD60)
        float _StormTwist;              // horizontal twist over height, radians (T-CLOUD60)
        float _StormBaseDarkness;       // 1 = no darkening at the base (T-CLOUD60)
        float4 _StormFlashPos;          // xyz strike position, w = flash strength
        float _StormFlashRadius;
        float4 _StormFlashColor;

        float4 _CloudTargetSize;
        float4 _CloudLowResSize;
        float _CloudDepthAwareUpscale;
        float _CloudDepthUpscaleSigma;
        float _CloudHalfRes;
        float _CloudJitterPhase;
        TEXTURE2D(_CloudCoverageMap);
        SAMPLER(sampler_CloudCoverageMap);
        TEXTURE2D(_CloudGeometryRT);
        TEXTURE2D(_CloudPrevGeometryRT);
        float4x4 _Cloud_ViewToWorld;
        float4x4 _Cloud_InvProj;
        // T-CLOUD48: temporal reprojection
        float _TemporalBlend;
        float4x4 _PrevViewProj;
        TEXTURE2D(_CloudRT);
        SAMPLER(sampler_CloudRT);
        TEXTURE2D(_CloudHistoryRT);
        SAMPLER(sampler_CloudHistoryRT);
        // T-CLOUD49: sun-space карта пропускания (R16F).
        // Params: x=сторона области, y=1/сторона, z=strength (0 = off), w=шаги марша.
        TEXTURE2D(_CloudShadowRT);
        SAMPLER(sampler_CloudShadowRT);
        float3 _CloudShadowOrigin;
        float3 _CloudShadowRight;
        float3 _CloudShadowUp;
        float4 _CloudShadowParams;

        struct Attributes { uint vertexID : SV_VertexID; };
        struct Varyings { float4 positionCS : SV_POSITION; };

        Varyings vert(Attributes IN)
        {
            Varyings OUT;
            OUT.positionCS = GetFullScreenTriangleVertexPosition(IN.vertexID);
            return OUT;
        }

        float2 CloudClipOrientation(float2 position)
        {
        #if UNITY_UV_STARTS_AT_TOP
            position.y = -position.y;
        #endif
            position.y *= _ProjectionParams.x;
            return position;
        }

        void GetCloudRay(float2 uv, out float3 rayOrigin, out float3 rayDir)
        {
            float2 ndc = CloudClipOrientation(uv * 2.0 - 1.0);
            float4 clipRay = float4(ndc, 1.0, 1.0);
            float4 viewRay = mul(_Cloud_InvProj, clipRay);
            viewRay.xyz /= viewRay.w;
            rayOrigin = _WorldSpaceCameraPos;
            if (unity_OrthoParams.w > 0.5)
            {
                rayOrigin += mul((float3x3)_Cloud_ViewToWorld, float3(viewRay.xy, 0));
                viewRay.xyz = float3(0, 0, -1);
            }
            rayDir = normalize(mul((float3x3)_Cloud_ViewToWorld, viewRay.xyz));
        }

        // T-CLOUD46: один тексель 128³ shape-текстуры занимает
        // _NoiseTileSize/128 м. MIP выбирается из мирового footprint пикселя.
        float CloudNoiseLod(float rayDistance)
        {
            float footprint = lerp(max(rayDistance, 1.0), 1.0, unity_OrthoParams.w) * _CloudPixelAngle;
            float lod = log2(max(footprint * 128.0 / max(_NoiseTileSize, 1.0), 1e-4));
            return clamp(lod, 0.0, _CloudNoiseMaxLod) * _CloudStableV4Strength;
        }

        float CloudStepJitter(float2 pixelPosition, float rayLength)
        {
            float ign = frac(52.9829189 * frac(dot(pixelPosition,
                float2(0.06711056, 0.00583715))));
        #if defined(_BLUE_NOISE_ON)
            uint2 noiseSize = max((uint2)_BlueNoiseTex_TexelSize.zw, 1u);
            ign = LOAD_TEXTURE2D(_BlueNoiseTex, (uint2)pixelPosition % noiseSize).r;
        #endif
            // На длинных лучах джиттер раньше выключали (0.5) — и шаг марча
            // давал жёсткие горизонтальные «этажи» на штормах (T-CLOUD64).
            // Оставляем не меньше трети: полосы превращаются в мелкий шум,
            // который усредняет история.
            float farFade = 1.0 - smoothstep(2000.0, 10000.0, rayLength);
            float jitterAmount = _CloudStableV4Strength * lerp(0.35, 1.0, farFade);
            return lerp(0.5, ign, jitterAmount);
        }

        float2 CloudRayUv(float2 pixelPosition)
        {
            // T-CLOUD54: без покадрового смещения луча. Джиттер статический.
            return pixelPosition * _CloudTargetSize.zw;
        }

        float CloudEyeCos(float3 rayDir)
        {
            return max(dot(rayDir, -mul((float3x3)_Cloud_ViewToWorld, float3(0,0,1))), 1e-4);
        }

        // T-CLOUD64: попадает ли луч в какую-нибудь штормовую ячейку.
        // Нужно, чтобы марчить штормовые лучи вдвое плотнее: при 29 шагах по
        // столбу 4 км шаг 150–350 м и в кадре видны горизонтальные «этажи»
        // (проверено CPU-рендером камеры; при ~48+ шагах полосы уходят).
        bool StormRayHit(float3 rayOrigin, float3 rayDir, float tMin, float tMax)
        {
            for (int i = 0; i < _StormCellCount; i++)
            {
                float3 c = _StormCellPos[i].xyz;
                float radius = _StormCellParams[i].x * 1.6;
                float bottom = _StormCellParams[i].y;
                float top = _StormCellParams[i].z;

                // Интервал, где луч внутри слоя ячейки по Y.
                float t0 = tMin, t1 = tMax;
                if (abs(rayDir.y) > 1e-5)
                {
                    float ta = (bottom - rayOrigin.y) / rayDir.y;
                    float tb = (top - rayOrigin.y) / rayDir.y;
                    t0 = max(tMin, min(ta, tb));
                    t1 = min(tMax, max(ta, tb));
                }
                if (t1 <= t0) continue;

                // Минимальное расстояние до оси ячейки в этом интервале.
                float2 d2 = rayDir.xz;
                float len2 = max(dot(d2, d2), 1e-6);
                float tClose = clamp(dot(c.xz - rayOrigin.xz, d2) / len2, t0, t1);
                float3 p = rayOrigin + rayDir * tClose;
                if (length(p.xz - c.xz) < radius) return true;
            }
            return false;
        }

        float CloudSceneDepthCode(float2 uv, out float eyeDepth)
        {
            float rawDepth = SampleSceneDepth(uv);
            if (unity_OrthoParams.w > 0.5)
            {
            #if UNITY_REVERSED_Z
                rawDepth = 1.0 - rawDepth;
            #endif
                eyeDepth = lerp(_ProjectionParams.y, _ProjectionParams.z, rawDepth);
                return rawDepth < 0.99999 ? log2(1.0 + eyeDepth) : 24.0;
            }
            eyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
            return Linear01Depth(rawDepth, _ZBufferParams) < 0.999 ? log2(1.0 + eyeDepth) : 24.0;
        }

        float CloudCoverageBake(float2 mapUv)
        {
            float v = 0.0; float amp = 0.5; float freq = 1.0; float norm = 0.0;
            [unroll(4)] for (int i = 0; i < 4; i++)
            {
                float period = 16.0 * freq;
                v += amp * Perlin3D(float3(mapUv.x * period, 7.31, mapUv.y * period), 4242u + (uint)i, (uint)period);
                norm += amp; amp *= 0.5; freq *= 2.0;
            }
            return v / norm * 0.5 + 0.5;
        }

        float CloudCoverageAt(float3 worldPos)
        {
            float2 authoredXZ = worldPos.xz - _CloudRebaseOffset.xz;
            float2 mapUv = (authoredXZ * _CoverageScale + _WindOffset.xz * 0.25) / 16.0;
            return SAMPLE_TEXTURE2D_LOD(_CloudCoverageMap, sampler_CloudCoverageMap, mapUv, 0).r;
        }

        float SampleLocalDensity(float3 worldPos)
        {
            float halfSize = _LocalDensitySize * 0.5;
            float3 delta = worldPos - _LocalDensityCenter;
            // Clamp to toroidal window — prevent echo repeats across the world
            if (abs(delta.x) > halfSize || abs(delta.y) > halfSize || abs(delta.z) > halfSize)
                return 0;
            float3 uvw = delta / _LocalDensitySize + 0.5;
            return SAMPLE_TEXTURE3D_LOD(_LocalDensityRT, sampler_LocalDensityRT, uvw, 0).r;
        }

        float3 SampleLocalDisplacement(float3 worldPos)
        {
            float3 offset = (worldPos - _LocalDisplacementCenter) / max(_LocalDisplacementSize, 1.0);
            float3 margins = 0.5 - abs(offset);
            float margin = min(margins.x, min(margins.y, margins.z));
            if (margin <= 0.0) return 0.0;
            float3 field = SAMPLE_TEXTURE3D_LOD(_LocalDisplacementRT, sampler_LinearClamp, offset + 0.5, 0).rgb;
            return field * smoothstep(0.0, 0.02, margin);
        }

        // Blend GhibliRamp across active layers by height-fade weight at this Y.
        float3 ComputeLayerColor(float y, float rampBlend)
        {
            float3 color = 0;
            float totalWeight = 0;
            for (int l = 0; l < _LayerCount; l++)
            {
                float4 b = _LayerBounds[l];
                float hFade = HeightProfileSimple(y, b.x, b.y, _HeightEdgeSoftness);
                if (hFade < 0.001) continue;
                float h01 = saturate((y - b.x) / max(b.y - b.x, 1e-4));
                float3 ramp = GhibliRamp(h01, rampBlend,
                    _LayerDayTop[l].rgb, _LayerDayMid[l].rgb, _LayerDayBot[l].rgb,
                    _LayerSunsetTop[l].rgb, _LayerSunsetMid[l].rgb, _LayerSunsetBot[l].rgb);
                color += ramp * hFade;
                totalWeight += hFade;
            }
            return totalWeight > 0.001 ? color / totalWeight : 0;
        }

        // Per-layer 3D noise shape. T-CLOUD44 разделяет слои постепенно,
        // сохраняя LayerNoiseMask и возможность вернуть общий силуэт v3.
        float LayerNoiseShape(float3 samplePos, int layerIndex, float height01, float noiseLod)
        {
            int useOwnNoise = (_LayerNoiseMask >> layerIndex) & 1;
            float legacySeed = useOwnNoise ? ((float)(layerIndex) * 137.0 + 1.0) : 0.0;
            float v4Seed = (float)(layerIndex) * 137.0 + 1.0;
            float seed = lerp(legacySeed, v4Seed, _CloudShapeV4Strength);
            float3 layerPos = samplePos + float3(seed, seed * 1.7, seed * 0.3);
            float3 uvw = frac(layerPos / _NoiseTileSize);
            float4 noise = SAMPLE_TEXTURE3D_LOD(_CloudNoise3D, sampler_CloudNoise3D, uvw, noiseLod);

            // Переворачиваем только Worley-детали у основания, а не базовый Perlin.
            // Иначе менялась бы вся масса облака вместо появления перистого низа.
            float wispyWeight = (1.0 - saturate(height01 * 8.0)) * _CloudShapeV4Strength;
            float noiseA = lerp(noise.a, 1.0 - noise.a, wispyWeight);
            float noiseG = lerp(noise.g, 1.0 - noise.g, wispyWeight);
            float noiseB = lerp(noise.b, 1.0 - noise.b, wispyWeight);
            float s = noise.r * lerp(0.5, 1.0, noiseA) + (noiseG + noiseB) * 0.15;
            return saturate(s);
        }

        // T-CLOUD45: mid → fine эрозия по каналам существующей 128³ текстуры.
        // Light march получает только mid; fine и резкость нужны лучу камеры.
        float LayerDensityDetailV4(float baseDensity, float3 samplePos, int layerIndex,
                                   float height01, float noiseLod, bool allowFineDetail)
        {
            if (_CloudDetailV4Strength <= 0.001 || baseDensity <= 0.003)
                return baseDensity;

            float seed = (float)(layerIndex + 1) * 53.0;
            float3 detailPos = samplePos + float3(seed, seed * 0.7, seed * 1.3);
            float midLod = min(noiseLod + 2.0 * _CloudStableV4Strength, _CloudNoiseMaxLod);
            float4 midTex = SAMPLE_TEXTURE3D_LOD(_CloudNoise3D, sampler_CloudNoise3D,
                frac(detailPos / max(_NoiseTileSize * 0.25, 1.0)), midLod);
            float mid = dot(midTex.gba, float3(0.5, 0.3, 0.2));
            mid = lerp(mid, 1.0 - mid, saturate(height01 * 8.0));
            float midAmount = _CloudDetailV4Strength * lerp(0.30, 0.18, height01);
            float eroded = CloudRemap(baseDensity, mid * midAmount, 1.0, 0.0, 1.0);
            if (eroded <= 0.003)
                return 0.0;
            if (!allowFineDetail)
                return eroded;

            float fineLod = min(noiseLod + 4.0 * _CloudStableV4Strength, _CloudNoiseMaxLod);
            float4 fineTex = SAMPLE_TEXTURE3D_LOD(_CloudNoise3D, sampler_CloudNoise3D,
                frac(detailPos / max(_NoiseTileSize * 0.0625, 1.0)), fineLod);
            float fine = dot(fineTex.gba, float3(0.25, 0.35, 0.4));
            eroded = CloudRemap(eroded, fine * _CloudDetailV4Strength * 0.10, 1.0, 0.0, 1.0);

            // Консервативный remap: обрезаем слабый ореол, но не повышаем
            // пространственную частоту контура до заметного шиммера.
            float sharpnessWidth = lerp(1.0, 0.65, _CloudDetailV4Strength);
            return saturate((eroded - _CloudDetailV4Strength * 0.015) / sharpnessWidth);
        }

        // ---------------------------------------------------------------------------
        // T-CLOUD64: шум шторма — billow (abs-сумма), как в исходной форме.
        //
        // Проверка на CPU-рендере камеры (Temp/StormDbg/march_*.png): жёсткие
        // горизонтальные «этажи» в кадре даёт ШАГ МАРЧА, а не форма — при 29
        // шагах они есть, при 96 исчезают. Поэтому форма возвращена к billow
        // (чёткие кучевые доли), а полосы гасятся джиттером выборки
        // (CloudStepJitter, T-CLOUD64).
        //
        // Perf: Perlin = 8 точек решётки на октаву; ранние гейты по высоте,
        // радиусу и профилю отсекают сэмплы вне ячейки.
        // ---------------------------------------------------------------------------

        // Детерминированный 0..1 из seed ячейки — разброс параметров формы.
        float StormHash01(float x)
        {
            return frac(sin(x * 12.9898 + 78.233) * 43758.5453);
        }

        // Одна октава abs(Perlin) — чёткие кучевые доли.
        float StormBillow(float3 pos, float freq, uint seed)
        {
            return abs(Perlin3D_noPeriod(pos * freq, seed));
        }

        // Multi-octave billow. Non-integer lacunarity (2.3) keeps octave
        // harmonics from aligning into a visible lattice.
        float StormBillowFbm(float3 pos, float baseScale, uint seed)
        {
            float val = 0; float amp = 1.0; float norm = 0;
            float freq = 1.0 / max(baseScale, 0.001);
            for (int o = 0; o < _StormNoiseOctaves; o++)
            {
                val += StormBillow(pos, freq, seed + (uint)(o * 73));
                norm += amp;
                amp *= 0.5;
                freq *= 2.3;
            }
            return val / max(norm, 0.001);
        }

        // 3D domain warp using procedural Perlin (not texture).
        // Returns a 3D offset vector that breaks radial symmetry.
        float3 StormWarp3D(float3 pos, float scale, float strength)
        {
            float invScale = 1.0 / max(scale, 0.001);
            float wx = Perlin3D_noPeriod(pos * invScale, 42u);
            float wy = Perlin3D_noPeriod((pos + float3(0, 137, 0)) * invScale, 99u);
            float wz = Perlin3D_noPeriod((pos + float3(0, 0, 271)) * invScale, 156u);
            // T-CLOUD62: изотропный варп. Множитель 0.35 по Y сплющивал шум
            // в горизонтальные блины (плоские доли вместо кучевых).
            return float3(wx, wy, wz) * strength;
        }

        // ---------------------------------------------------------------------------
        // StormDensity — storm cloud density (T-CLOUD64).
        //
        // Pipeline per cell (cheap gates FIRST — noise only inside the cell):
        //   1. Envelope (XZ) — мягкий обрез, силуэт даёт шум
        //   2. Vertical profile — асимметричный пик + мягкие кромки
        //   3. Per-cell seed → yaw / пик / наковальня / масштаб / twist
        //   4. Изотропный domain warp (3D Perlin) + twist по высоте
        //   5. Billow-форма (abs) — чёткие кучевые доли
        //   6. Fine cauliflower — эрозия кромки, ядро плотное
        //   7. Far LOD — на дистанции гаснет только мелкая октава
        //
        // No pre-baked texture, no frac(), no tiling.
        // ---------------------------------------------------------------------------
        float StormDensity(float3 worldPos, out float3 stormColor, out float stormHeight01)
        {
            float totalDensity = 0;
            float3 blendedColor = 0;
            float colorWeight = 0;
            float heightWeight = 0;
            stormHeight01 = 0.5;

            float3 noiseWind = _WindOffset.xyz * _StormNoiseSpeed;
            float3 authoredPos = worldPos - _CloudRebaseOffset.xyz;

            // T-CLOUD61/63: дальний LOD. При HalfRes + 29 шагах марча на 4–9 км
            // шаг луча по столбу 150–350 м, поэтому структура мельче ~2 шагов
            // алиасится. С 2 км гасим эрозию и огрубляем кластеры, но силуэт
            // остаётся шумовым — иначе все ячейки сходятся в одну «бочку».
            float stormFar01 = saturate((length(worldPos - _WorldSpaceCameraPos) - 2000.0) / 6000.0);

            for (int i = 0; i < _StormCellCount; i++)
            {
                float3 cellPos = _StormCellPos[i].xyz;
                float intensity = _StormCellPos[i].w;
                float radius = _StormCellParams[i].x;
                float bottomY = _StormCellParams[i].y;
                float topY = _StormCellParams[i].z;
                float cellSeed = _StormCellParams[i].w;

                // ── Height gate ──
                if (worldPos.y < bottomY || worldPos.y > topY) continue;

                float hRange = max(topY - bottomY, 1.0);
                float h01 = saturate((worldPos.y - bottomY) / hRange);

                // ── T-CLOUD62: individuality per cell ──
                // Форма, профиль и наковальня раньше были общими для всех ячеек,
                // поэтому три шторма рядом выглядели копиями. Теперь yaw,
                // положение пика, наковальня, масштаб кластеров и twist
                // выводятся из seed ячейки (приходит из C# в Params.w).
                float rndYaw   = StormHash01(cellSeed + 1.7) * 6.2831853;
                float rndPeak  = (StormHash01(cellSeed + 9.1) - 0.5) * 0.26;
                float rndAnvil = 0.65 + StormHash01(cellSeed + 4.3) * 0.8;
                float rndScale = 0.78 + StormHash01(cellSeed + 6.9) * 0.6;
                float rndTwist = 0.55 + StormHash01(cellSeed + 3.3) * 1.0;
                float3 cellOff = float3(StormHash01(cellSeed + 11.1),
                                        StormHash01(cellSeed + 12.7),
                                        StormHash01(cellSeed + 13.3)) * 600.0;

                // ── 1. Envelope — мягкий обрез; силуэт теперь даёт FBM ──
                float anvilAmt = _StormAnvil * rndAnvil;
                float sideFlare = 1.0 + anvilAmt * h01 * h01 * 1.15;
                float radiusAtH = radius * sideFlare;
                float distXZ = length(worldPos.xz - cellPos.xz);
                float envelope = 1.0 - smoothstep(radiusAtH * 0.75, radiusAtH * 1.35, distXZ);
                if (envelope < 0.001) continue;

                // ── 2. Vertical profile ──
                // Soft edge fades: _StormEdgeSoftness controls fade fraction (0.01–0.5 → 1%–50% of height)
                float vFadeFrac = _StormEdgeSoftness;
                float vFadeBot = hRange * vFadeFrac * 0.8;
                float vFadeTop = hRange * vFadeFrac;
                float vEdgeBot = smoothstep(bottomY, bottomY + vFadeBot, worldPos.y);
                float vEdgeTop = 1.0 - smoothstep(topY - vFadeTop, topY, worldPos.y);
                float vSoftEdge = vEdgeBot * vEdgeTop;
                if (vSoftEdge < 0.001) continue;

                // Asymmetric dome; пик гуляет по высоте от ячейки к ячейке.
                float peakPos = saturate(_StormVerticalPeak + rndPeak);
                float vPeak = saturate(1.0 - abs(h01 - peakPos)
                              / max(h01 > peakPos ? (1.0 - peakPos) : peakPos, 0.05));
                vPeak = lerp(0.3, 1.0, vPeak * vPeak);

                // ── Шумовой домен ячейки: свой поворот по Y ──
                float2 relXZ = authoredPos.xz - cellPos.xz;
                float yawCos = cos(rndYaw);
                float yawSin = sin(rndYaw);
                float2 rotXZ = float2(relXZ.x * yawCos - relXZ.y * yawSin,
                                      relXZ.x * yawSin + relXZ.y * yawCos);
                float3 noisePos = float3(cellPos.x + rotXZ.x, authoredPos.y,
                                         cellPos.z + rotXZ.y) + cellOff;

                // Vertical noise — низкочастотная мода, вытянутая по XZ
                // (частота по Y ×0.12, волна ≈5.5 км), амплитуда ±22%.
                float vNoise = Perlin3D_noPeriod(noisePos * float3(1.0, 0.12, 1.0) * 0.0015,
                                                 500u + (uint)(i * 37));
                float vMod = lerp(1.0, 0.78 + vNoise * 0.22, _StormVerticalNoiseStr);
                float vProfile = saturate(vSoftEdge * vPeak * vMod);
                if (vProfile < 0.001 || vProfile * envelope * intensity * _StormDensityMult <= 0.002) continue;

                // ── 3. Procedural domain warp (3D, изотропный) ──
                float clusterScale = max(radius * 0.25, _StormNoiseScale * rndScale);
                float warpScale = clusterScale * 2.5;
                float warpStrength = clusterScale * _StormNoiseStrength * 1.5;
                float3 warpOff = StormWarp3D(noisePos + noiseWind, warpScale, warpStrength);
                // Все три оси варпатся одинаково: горизонтальный варп складывал
                // шум в простыни. _StormVerticalWarp теперь только добавляет Y.
                warpOff.y *= (1.0 + _StormVerticalWarp);

                // T-CLOUD60: twist the mass around the cell axis by height.
                float twist = _StormTwist * rndTwist * (h01 - 0.35);
                float twistCos = cos(twist);
                float twistSin = sin(twist);
                float3 rel = noisePos - cellPos;
                float3 relTwisted = float3(
                    rel.x * twistCos - rel.z * twistSin,
                    rel.y,
                    rel.x * twistSin + rel.z * twistCos);
                // Наковальню даёт расширение envelope (radiusAtH), а не растяжение
                // шума: растяжение по XZ делало дыры в массе плоскими «полками».
                float3 clusterPos = cellPos + relTwisted + warpOff + noiseWind;

                // ── 4. Billow-форма (T-CLOUD64) ──
                float bigClusters = StormBillowFbm(clusterPos, clusterScale,
                                                   1000u + (uint)(i * 211));
                float shape = smoothstep(0.25 - _StormClusterContrast * 0.8,
                                         0.25 + _StormClusterContrast * 0.8, bigClusters);

                // Наковальня — широкая шапка у вершины (плотность, не плита).
                float anvilBand = smoothstep(0.68, 0.84, h01) * (1.0 - smoothstep(0.9, 1.0, h01));
                float anvil = anvilBand * anvilAmt * (0.35 + 0.65 * bigClusters);
                float vProfileAnvil = saturate(vProfile + anvil * vEdgeBot * saturate(vMod) * 0.9);
                float cellShape = saturate(shape + anvil);
                if (cellShape < 0.01) continue;

                // ── 5. Мелкая капуста; на дистанции октава крупнее и слабее ──
                float fineScale = clusterScale * lerp(0.22, 0.55, stormFar01);
                float fine = StormBillowFbm(clusterPos + float3(31.7, 17.3, 7.1),
                                            fineScale, 2000u + (uint)(i * 137));
                float inner = lerp(0.55 + 0.45 * smoothstep(0.25, 0.75, fine),
                                   1.0, stormFar01);

                float cellDensity = cellShape * inner * envelope * vProfileAnvil
                                  * intensity * _StormDensityMult;

                if (cellDensity > 0.002)
                {
                    totalDensity += cellDensity;

                    // T-CLOUD60: lit tops, dark heavy base, lighter thin edges.
                    float topLit = smoothstep(0.35, 0.95, h01);
                    float rim = 1.0 - saturate(cellDensity * 1.4);
                    float3 cellColor = lerp(_StormColorDark.rgb, _StormColorLight.rgb,
                        saturate(topLit * 0.9 + rim * 0.25));
                    cellColor *= lerp(_StormBaseDarkness, 1.0, smoothstep(0.0, 0.55, h01));

                    blendedColor += cellColor * cellDensity;
                    colorWeight += cellDensity;
                    heightWeight += h01 * cellDensity;
                }
            }

            stormColor = colorWeight > 0.001 ? blendedColor / colorWeight : _StormColorDark.rgb;
            stormHeight01 = colorWeight > 0.001 ? heightWeight / colorWeight : 0.5;
            return totalDensity;
        }

        // Density + blended color per step. Returns density; outputs blended layer color.
        float CloudDensity(float3 worldPos, float3 cameraPos, float rampBlend,
                           float noiseLod, bool allowFineDetail, bool applyWake, out float4 layerStyle)
        {
            float coverageNoise = CloudCoverageAt(worldPos);
        #if defined(_LOCALDENSITY_DISPLACEMENT)
            // Save original position for storm — displacement should NOT punch holes
            // through storm clouds (they're dense cores, not scattered wisps).
            float3 stormPos = worldPos;

            if (applyWake && _LocalDisplacementStrength > 0.0)
            {
                float3 disp = SampleLocalDisplacement(worldPos);
                disp.y *= 0.15;
                worldPos += disp * _LocalDisplacementStrength;
            }
        #else
            float3 stormPos = worldPos;
        #endif

            float3 samplePos = CameraRelativePosition(worldPos - _CloudRebaseOffset.xyz,
                cameraPos - _CloudRebaseOffset.xyz, _NoiseTileSize);
            samplePos += _WindOffset.xyz;

            float totalDensity = 0;
            float3 blendedColor = 0;
            float colorWeight = 0;
            float blendedHeight = 0;

            for (int l = 0; l < _LayerCount; l++)
            {
                // Debug layer mask: 0 = all, else bit-select
                if (_DebugLayerMask != 0 && ((_DebugLayerMask >> l) & 1) == 0) continue;

                float4 b = _LayerBounds[l];
                float hFade = HeightProfileSimple(worldPos.y, b.x, b.y, _HeightEdgeSoftness);
                if (hFade < 0.001) continue;

                float h01 = saturate((worldPos.y - b.x) / max(b.y - b.x, 1e-4));
                float shape = LayerNoiseShape(samplePos, l, h01, noiseLod);

                // T-CLOUD44: coverage сужается кверху — купол вместо экструдированного слоя.
                // Нижний слой с низким порогом остаётся плотным, верхние получают просветы.
                float dome = lerp(1.0, 0.5, h01 * h01);
                float coverageDome = lerp(1.0, dome, _CloudShapeV4Strength);
                float layerCov = smoothstep(b.z, b.z + 0.15, coverageNoise * coverageDome);
                float normalizedDensity = LayerDensityDetailV4(
                    shape * hFade * layerCov, samplePos, l, h01, noiseLod, allowFineDetail);
                float ld = normalizedDensity * b.w;
                totalDensity += ld;

                // Blend color by per-layer density contribution
                float3 ramp = GhibliRamp(h01, rampBlend,
                    _LayerDayTop[l].rgb, _LayerDayMid[l].rgb, _LayerDayBot[l].rgb,
                    _LayerSunsetTop[l].rgb, _LayerSunsetMid[l].rgb, _LayerSunsetBot[l].rgb);
                blendedColor += ramp * ld;
                blendedHeight += h01 * ld;
                colorWeight += ld;
            }

            layerStyle = colorWeight > 0.001 ? float4(blendedColor, blendedHeight) / colorWeight : 0;

        #if !defined(_LOCALDENSITY_DISPLACEMENT)
            if (applyWake && _LocalDensityInfluence > 0.0)
                totalDensity = max(0.0, totalDensity - SampleLocalDensity(worldPos) * _LocalDensityInfluence);
        #endif

            // Phase 2.4: Storm cell density injection (uses ORIGINAL position — no displacement)
            float3 stormColor;
            float stormHeight01;
            float stormD = StormDensity(stormPos, stormColor, stormHeight01);
            if (stormD > 0.001)
            {
                totalDensity += stormD;
                float stormWeight = stormD / max(totalDensity, 0.001);
                layerStyle = lerp(layerStyle, float4(stormColor, stormHeight01), stormWeight);
            }

            return totalDensity;
        }
        ENDHLSL

        // ============================================================
        // Pass 0 — B&W density (debug)
        // ============================================================
        Pass
        {
            Name "VolumetricClouds_BW"
            Blend One Zero
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ _LOCALDENSITY_DISPLACEMENT
            float4 frag(Varyings IN) : SV_Target
            {
                float2 uv = IN.positionCS.xy * _CloudTargetSize.zw;
                float3 rayDir, rayOrigin;
                GetCloudRay(uv, rayOrigin, rayDir);
                float tMin, tMax;
                if (!RaySlabIntersection(rayOrigin, rayDir, _CloudBottomY, _CloudTopY, _MaxRayDistance, tMin, tMax))
                    return float4(0,0,0,0);
                float stepSize = (tMax - tMin) / (float)_RaymarchSteps;
                float totalDensity = 0.0;
                float rampBlend = saturate(_SunDirection.y * 2.0);
                float jitter = CloudStepJitter(IN.positionCS.xy, tMax - tMin);
                [loop] for (int i = 0; i < _RaymarchSteps; i++)
                {
                    float t = tMin + ((float)i + jitter) * stepSize;
                    if (t > tMax) break;
                    float4 layerStyle;
                    totalDensity += CloudDensity(rayOrigin + rayDir * t, rayOrigin,
                        rampBlend, CloudNoiseLod(t), true, true, layerStyle) * stepSize;
                }
                float d = saturate(totalDensity * _DebugDensityScale);
                return float4(d.xxx, d);
            }
            ENDHLSL
        }

        // ============================================================
        // Pass 1 — Full raymarch + depth-test + per-layer color
        // ============================================================
        Pass
        {
            Name "VolumetricClouds_Color"
            Blend Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ _BLUE_NOISE_ON
            #pragma multi_compile_local _ _LOCALDENSITY_DISPLACEMENT

            #define LIGHT_STEPS 6

            // T-CLOUD43: адаптация освещения Fishypants/cloudscape (MIT).
            // HG в проекте не содержит 1/(4π), поэтому сохраняем его масштаб,
            // а extinction для powder переводим из метров в километры.
            float CloudPhaseV4(float cosTheta, float octaveScale)
            {
                return HG_DualLobe(cosTheta, 0.82 * octaveScale, -0.25 * octaveScale, 0.72);
            }

            float CloudCreaseV4(float density, float height01)
            {
                float depthExponent = clamp(CloudRemap(height01, 0.3, 0.85, 0.5, 2.0), 0.5, 2.0);
                float depthP = 0.05 + pow(saturate(density * 1.5), depthExponent);
                float verticalBase = clamp(CloudRemap(height01, 0.07, 0.14, 0.1, 1.0), 0.1, 1.0);
                float verticalP = pow(verticalBase, 0.8);
                return saturate(depthP * verticalP * 1.6);
            }

            struct CloudRayOutput
            {
                float4 color : SV_Target0;
                float2 geometry : SV_Target1;
            };

            CloudRayOutput frag(Varyings IN)
            {
                float2 uv = CloudRayUv(IN.positionCS.xy);
                float3 rayDir, rayOrigin;
                GetCloudRay(uv, rayOrigin, rayDir);
                float eyeCos = CloudEyeCos(rayDir);
                float sceneEyeDepth;
                CloudRayOutput result;
                result.color = 0;
                result.geometry = float2(0, CloudSceneDepthCode(uv, sceneEyeDepth));

                float tMin, tMax;
                if (!RaySlabIntersection(rayOrigin, rayDir, _CloudBottomY, _CloudTopY, _MaxRayDistance, tMin, tMax))
                    return result;
                if (result.geometry.y < 24.0)
                    tMax = min(tMax, sceneEyeDepth / eyeCos);
                if (tMax <= tMin) return result;

                float span = tMax - tMin;
                float nearBias = 0.8 * saturate((span - 1500.0) / 6000.0);
                // T-CLOUD64: штормовые лучи марчатся плотнее (×2), обычные — как раньше.
                int raySteps = _StormCellCount > 0 && StormRayHit(rayOrigin, rayDir, tMin, tMax)
                    ? min(_RaymarchSteps * 2, 96) : _RaymarchSteps;
                float invSteps = rcp((float)raySteps);
                float segmentStart = tMin;

                float rampBlend = saturate(_SunDirection.y * 2.0);
                float4 accumulated = float4(0, 0, 0, 0);
                float weightedDepth = 0.0;
                float jitter = CloudStepJitter(IN.positionCS.xy, tMax - tMin);
                float cosTheta = dot(rayDir, _SunDirection);
                float hg = HG(cosTheta, 0.7);
                float silver = SilverLining(cosTheta, 0.3);
                float3 phaseV4 = float3(CloudPhaseV4(cosTheta, 1.0),
                    0.5 * CloudPhaseV4(cosTheta, 0.5), 0.25 * CloudPhaseV4(cosTheta, 0.25));

                [loop] for (int i = 0; i < raySteps && accumulated.a < 0.99; i++)
                {
                    float end01 = (i + 1.0) * invSteps;
                    float segmentEnd = tMin + span * lerp(end01, end01 * end01, nearBias);
                    float stepSize = segmentEnd - segmentStart;
                    float t = segmentStart + jitter * stepSize;
                    segmentStart = segmentEnd;

                    float3 samplePos = rayOrigin + rayDir * t;
                    float noiseLod = CloudNoiseLod(t);
                    float4 layerStyle;
                    float density = CloudDensity(samplePos, rayOrigin, rampBlend, noiseLod, true, true, layerStyle);

                    if (density > 0.001)
                    {
                        float lightStepSize = min(stepSize * 3.0, 200.0);
                        float3 cloudColor = layerStyle.rgb;
                        float opticalDepth = 0.0;
                        for (int j = 0; j < LIGHT_STEPS; j++)
                        {
                            float3 lightPos = samplePos + _SunDirection * ((float)j + 0.5) * lightStepSize;
                            float4 unusedStyle;
                            float lightDensity = CloudDensity(lightPos, rayOrigin, rampBlend, noiseLod, false, true, unusedStyle);
                            opticalDepth += lightDensity * lightStepSize * _LightAbsorption * 0.5;
                            // T-CLOUD55: потолок 9.21 насыщался уже на первом шаге
                            // в плотном слое — весь объём получал одинаковую
                            // освещённость. 40 сохраняет разницу между краем и ядром.
                            if (opticalDepth >= 40.0) break;
                        }
                        // T-CLOUD49: пропускание солнца из sun-space карты.
                        // Только прямой свет: ambient и silver не затемняем.
                        float cloudShadow = 1.0;
                        if (_CloudShadowParams.z > 0.001)
                        {
                            float3 shadowRel = samplePos - _CloudShadowOrigin;
                            float2 shadowUv = float2(dot(shadowRel, _CloudShadowRight), dot(shadowRel, _CloudShadowUp))
                                * _CloudShadowParams.y + 0.5;
                            if (all(shadowUv >= 0.0) && all(shadowUv <= 1.0))
                            {
                                float2 margin = min(shadowUv, 1.0 - shadowUv);
                                float edgeWeight = smoothstep(0.0, 0.06, min(margin.x, margin.y));
                                cloudShadow = lerp(1.0, SAMPLE_TEXTURE2D_LOD(_CloudShadowRT, sampler_CloudShadowRT, shadowUv, 0).r, edgeWeight);
                            }
                        }
                        float shadowFactor = lerp(1.0, cloudShadow, _CloudShadowParams.z);

                        // T-CLOUD55: мягкое многократное рассеяние вместо чистого
                        // exp(-tau). Чистый закон Бера делает ядро непрозрачным, а
                        // ambient 0.25 * ColorIntensity(5) сам по себе выбивает
                        // облако в белый — градиент исчезает.
                        // T-CLOUD55c: 0.06 почти не гасило свет — весь объём получал
                        // одинаковую яркость, и цветовой градиент исчезал в белом.
                        float sunVisibility = exp(-opticalDepth * 0.16);
                        // Ambient — явно холодный, чтобы тень читалась цветом, а не
                        // только яркостью (раньше skyTint был почти белым).
                        float3 skyTint = lerp(float3(0.36, 0.40, 0.62),
                            float3(0.52, 0.64, 0.95), saturate(_SunDirection.y * 2.0));
                        float surfaceAO = 0.30 + 0.70 * (1.0 - accumulated.a);
                        float heightAO = lerp(0.55, 1.0, saturate(layerStyle.a));
                        // T-CLOUD55: собственный вертикальный градиент массы.
                        // Без него ramp почти белый и облако читается пятном.
                        float3 albedo = cloudColor * lerp(0.55, 1.0, saturate(layerStyle.a));
                        // Холодный ambient держит низ облака синим, а не серым.
                        float3 ambient = albedo * skyTint * (0.26 * surfaceAO * heightAO);
                        // Тёплый прямой свет против прохладной тени — это и даёт
                        // цветовой градиент, а не только яркостный.
                        float3 sunTint = lerp(float3(1.0, 0.60, 0.34),
                            float3(1.0, 0.96, 0.88), saturate(_SunDirection.y * 2.0));

                        float ms = MultiScatterApprox(sunVisibility, 0.5);
                        float3 rim = cloudColor * (silver * sunVisibility * (1.0 - accumulated.a));
                        float3 lighting = (albedo * sunTint * hg * ms * sunVisibility * shadowFactor + ambient + rim) * _CloudColorIntensity;

                        if (_CloudLightingV4Strength > 0.001)
                        {
                            float halfVisibility = sqrt(max(sunVisibility, 1e-4));
                            // T-CLOUD55: три фазы складываются с весами 1 / 0.5 / 0.25.
                            // Без деления на сумму весов пик втрое ярче нормы и при
                            // ColorIntensity 5 выбивает облако в белый.
                            float beer = dot(phaseV4, float3(max(sunVisibility, 1e-4), halfVisibility, sqrt(halfVisibility))) * (1.0 / 1.75);

                            float powderWeight = 0.6 * saturate(0.5 - 0.5 * cosTheta) + 0.2;
                            float extinctionPerKm = density * _LightAbsorption * 1000.0;
                            float powder = lerp(1.0, 1.0 - exp(-extinctionPerKm * 0.15), powderWeight);

                            float crease = CloudCreaseV4(density, layerStyle.a);
                            float3 lightingV4 = (albedo * sunTint * beer * powder * crease * shadowFactor + ambient + rim) * _CloudColorIntensity;
                            lighting = lerp(lighting, lightingV4, _CloudLightingV4Strength);
                        }

                        // T-CLOUD60: lightning flash lights the storm from inside.
                        if (_StormFlashPos.w > 0.001)
                        {
                            float3 flashDelta = samplePos - _StormFlashPos.xyz;
                            float flashDist2 = dot(flashDelta, flashDelta);
                            float flashRadius2 = max(_StormFlashRadius * _StormFlashRadius, 1.0);
                            float flashAtten = 1.0 / (1.0 + flashDist2 / flashRadius2);
                            lighting += _StormFlashColor.rgb * (_StormFlashPos.w * flashAtten * 6.0);
                        }

                        // T-CLOUD55: мягкий rolloff держит яркость ниже клиппинга,
                        // иначе градиент съедается тональной компрессией URP.
                        lighting /= 1.0 + lighting * 0.45;

                        float stepTransmittance = BeerLambert(density, stepSize, _LightAbsorption * _CloudOpacity);
                        float weight = (1.0 - accumulated.a) * (1.0 - stepTransmittance);
                        accumulated += float4(lighting, 1.0) * weight;
                        weightedDepth += t * weight;
                    }
                }

                // Post-loop depth fade: cloud opacity scales with how much cloud is in front of geometry
                float cloudThickness = tMax - tMin;
                float depthFade = saturate(cloudThickness / max(_DepthFadeDistance, 1e-4));
                result.color = accumulated * depthFade;
                if (result.color.a > 0.001)
                    result.geometry.x = min(65000.0, weightedDepth * eyeCos / accumulated.a);
                return result;
            }
            ENDHLSL
        }

        // ============================================================
        // Pass 2 — T-CLOUD47: full-res depth-aware upscale
        // ============================================================
        Pass
        {
            Name "VolumetricClouds_Composite"
            // cloudRT содержит premultiplied RGB и исходную alpha.
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            half4 frag(Varyings IN) : SV_Target
            {
                float2 uv = IN.positionCS.xy * _CloudTargetSize.zw;
                if (_CloudHalfRes < 0.5 || _CloudDepthAwareUpscale < 0.5)
                    return half4(SAMPLE_TEXTURE2D(_CloudRT, sampler_CloudRT, uv));

                float2 coord = uv * _CloudLowResSize.xy - 0.5;
                float2 baseTexel = floor(coord);
                float2 f = frac(coord);
                float centerEyeDepth;
                float centerCode = CloudSceneDepthCode(uv, centerEyeDepth);
                float weightSum = 0.0;
                float4 cloud = 0.0;
                float4 fallback = 0.0;
                float bestDelta = 1e9;
                [unroll] for (uint index = 0u; index < 4u; index++)
                {
                    float2 corner = float2(index & 1u, index >> 1u);
                    float2 sampleUv = (baseTexel + corner + 0.5) * _CloudLowResSize.zw;
                    float2 depths = SAMPLE_TEXTURE2D_LOD(_CloudGeometryRT, sampler_PointClamp, sampleUv, 0).rg;
                    float4 sampleColor = SAMPLE_TEXTURE2D_LOD(_CloudRT, sampler_PointClamp, sampleUv, 0);
                    float delta = abs(depths.y - centerCode);
                    float2 spatial = lerp(1.0 - f, f, corner);
                    float weight = spatial.x * spatial.y * exp2(-delta / max(_CloudDepthUpscaleSigma, 1e-4));
                    cloud += sampleColor * weight;
                    weightSum += weight;
                    if (delta < bestDelta)
                    {
                        bestDelta = delta;
                        fallback = depths.x > centerEyeDepth && centerCode < 24.0 ? 0.0 : sampleColor;
                    }
                }

                if (weightSum > 1e-5)
                    return half4(cloud / weightSum);

                return half4(fallback);
            }
            ENDHLSL
        }

        // ============================================================
        // Pass 3 — T-CLOUD48: temporal reprojection с neighborhood clamp
        // ============================================================
        Pass
        {
            Name "VolumetricClouds_History"
            Blend One Zero
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            float4 frag(Varyings IN) : SV_Target
            {
                float2 uv = IN.positionCS.xy * _CloudTargetSize.zw;
                float4 current = SAMPLE_TEXTURE2D(_CloudRT, sampler_CloudRT, uv);
                // История невалидна (первый кадр, ребейз, телепорт): C# ставит blend=0.
                if (_TemporalBlend <= 0.0) return current;

                float2 depths = SAMPLE_TEXTURE2D_LOD(_CloudGeometryRT, sampler_PointClamp, uv, 0).rg;
                if (depths.x <= 0.0) return current;
                float3 rayDir, rayOrigin;
                GetCloudRay(uv, rayOrigin, rayDir);
                float3 worldPos = rayOrigin + rayDir * (depths.x / CloudEyeCos(rayDir));
                float4 prevClip = mul(_PrevViewProj, float4(worldPos, 1.0));
                if (prevClip.w <= 0.0) return current;
                float2 prevUv = CloudClipOrientation(prevClip.xy / prevClip.w) * 0.5 + 0.5;
                if (prevUv.x < 0.0 || prevUv.x > 1.0 || prevUv.y < 0.0 || prevUv.y > 1.0)
                    return current;

                float2 prevDepths = SAMPLE_TEXTURE2D_LOD(_CloudPrevGeometryRT, sampler_PointClamp, prevUv, 0).rg;
                if (prevDepths.x <= 0.0 || abs(depths.y - prevDepths.y) > 0.6) return current;
                float predictedDepth = prevClip.w;
                if (unity_OrthoParams.w > 0.5)
                {
                    float orthoDepth = prevClip.z / prevClip.w;
                #if UNITY_REVERSED_Z
                    orthoDepth = 1.0 - orthoDepth;
                #else
                    orthoDepth = (orthoDepth - UNITY_NEAR_CLIP_VALUE) / (1.0 - UNITY_NEAR_CLIP_VALUE);
                #endif
                    predictedDepth = lerp(_ProjectionParams.y, _ProjectionParams.z, orthoDepth);
                }
                // Допуск растёт с дистанцией: на 20 км ошибка в сотни метров —
                // это ещё та же облачная масса, а не другой объект.
                float depthError = abs(predictedDepth - prevDepths.x) / max(250.0, predictedDepth * 0.01);
                float confidence = 1.0 - smoothstep(0.10, 0.40, depthError);
                float4 history = SAMPLE_TEXTURE2D_LOD(_CloudHistoryRT, sampler_CloudHistoryRT, prevUv, 0);
                // Дальним облакам разрешаем больший разброс alpha, иначе
                // джиттер стабильности каждый кадр сбрасывает историю.
                float alphaTolerance = lerp(0.12, 0.30, saturate(depths.x / 6000.0));
                confidence *= 1.0 - smoothstep(alphaTolerance, alphaTolerance + 0.43,
                    abs(current.a - history.a));

                // 3×3 neighborhood clamp текущего кадра — режет ghosting при движении.
                float4 mn = current, mx = current;
                [unroll] for (int y = -1; y <= 1; y++)
                {
                    [unroll] for (int x = -1; x <= 1; x++)
                    {
                        float2 offset = float2((float)x, (float)y) * _CloudTargetSize.zw;
                        float4 s = SAMPLE_TEXTURE2D(_CloudRT, sampler_CloudRT, uv + offset);
                        mn = min(mn, s);
                        mx = max(mx, s);
                    }
                }
                float4 clampedHistory = clamp(history, mn, mx);
                return lerp(current, clampedHistory, _TemporalBlend * confidence);
            }
            ENDHLSL
        }

        // ============================================================
        // Pass 4 — T-CLOUD49: sun-space карта пропускания (R16F)
        // ============================================================
        Pass
        {
            Name "VolumetricClouds_Shadow"
            Blend One Zero
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ _LOCALDENSITY_DISPLACEMENT

            float frag(Varyings IN) : SV_Target
            {
                float2 uv = IN.positionCS.xy * _CloudTargetSize.zw;
                float2 centered = uv - 0.5;
                // Точка на плоскости, перпендикулярной солнцу, вокруг камеры.
                float3 origin = _CloudShadowOrigin
                    + _CloudShadowRight * (centered.x * _CloudShadowParams.x)
                    + _CloudShadowUp * (centered.y * _CloudShadowParams.x);
                float3 rayDir = normalize(_SunDirection);

                float tMin, tMax;
                if (!RaySlabIntersection(origin, rayDir, _CloudBottomY, _CloudTopY, _MaxRayDistance, tMin, tMax))
                    return 1.0; // вне облачных слоёв — полное пропускание

                float rampBlend = saturate(_SunDirection.y * 2.0);
                int steps = max(1, (int)_CloudShadowParams.w);
                float stepSize = (tMax - tMin) / steps;
                float opticalDepth = 0.0;

                // Базовая форма без fine-деталей: тень крупная и стабильная.
                [loop] for (int i = 0; i < steps; i++)
                {
                    float t = tMin + ((float)i + 0.5) * stepSize;
                    float4 unusedStyle;
                    float d = CloudDensity(origin + rayDir * t, origin, rampBlend, 0.0, false, false, unusedStyle);
                    opticalDepth += d * stepSize * _LightAbsorption * 0.5;
                    if (opticalDepth >= 17.33) return 0.0;
                }

                // Та же шкала, что у light march: половинное поглощение.
                return exp(-opticalDepth);
            }
            ENDHLSL
        }

        Pass
        {
            Name "VolumetricClouds_CoverageBake"
            Blend Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float frag(Varyings input) : SV_Target
            {
                return CloudCoverageBake(input.positionCS.xy * _CloudTargetSize.zw);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
