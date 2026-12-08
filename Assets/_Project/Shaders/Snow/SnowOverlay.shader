// SnowOverlay.shader - T-SNOW01
// Полноэкранный слой снега по _CameraDepthTexture + _CameraNormalsTexture.
// Снег ложится на верхние грани, количество зависит от глобального покрытия.
Shader "Hidden/ProjectC/SnowOverlay"
{
    SubShader
    {
        Cull Off
        ZWrite Off
        ZTest Always
        Blend Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"

        TEXTURE2D(_ProjectCSnowSource);
        SAMPLER(sampler_ProjectCSnowSource);

        TEXTURE2D(_ProjectCSnowNoiseTex);
        SAMPLER(sampler_ProjectCSnowNoiseTex);

        TEXTURE2D(_ProjectCSnowOcclusionTex);
        SAMPLER(sampler_ProjectCSnowOcclusionTex);

        half4 _ProjectCSnowColor;
        half4 _ProjectCSnowShadowTint;

        float _ProjectCSnowEnabled;
        float _ProjectCSnowCoverage;
        float _ProjectCSnowFlatThreshold;
        float _ProjectCSnowSteepThreshold;
        float _ProjectCSnowEdgeSoftness;
        float _ProjectCSnowDriftStrength;
        float _ProjectCSnowDriftScale;
        float _ProjectCSnowWindInfluence;
        float _ProjectCSnowSparkle;
        float _ProjectCSnowBlend;
        float _ProjectCSnowMaxDistance;
        float _ProjectCSnowNoiseReady;
        float _ProjectCSnowTemperature;
        float _ProjectCSnowOcclusionReady;
        float _ProjectCSnowOcclusionBias;
        float _ProjectCSnowOcclusionStrength;
        float4 _ProjectCSnowOcclusionRect;
        float4 _ProjectCSnowOcclusionHeights;
        float4 _ProjectCSnowWind;
        float4 _ProjectCSnowNoiseOrigin;

        struct Attributes
        {
            uint vertexID : SV_VertexID;
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
        };

        Varyings vert(Attributes input)
        {
            Varyings output;
            output.positionCS = GetFullScreenTriangleVertexPosition(input.vertexID);
            return output;
        }

        float Hash21(float2 p)
        {
            p = frac(p * float2(123.34, 456.21));
            p += dot(p, p + 45.32);
            return frac(p.x * p.y);
        }

        float SampleSnowNoise(float2 uv)
        {
            if (_ProjectCSnowNoiseReady < 0.5)
                return Hash21(floor(uv * 64.0));

            return SAMPLE_TEXTURE2D(_ProjectCSnowNoiseTex, sampler_ProjectCSnowNoiseTex, uv).r;
        }

        half4 frag(Varyings input) : SV_Target
        {
            float2 uv = input.positionCS.xy * rcp(_ScreenParams.xy);
            half4 baseColor = SAMPLE_TEXTURE2D(_ProjectCSnowSource, sampler_ProjectCSnowSource, uv);

            if (_ProjectCSnowEnabled < 0.5 || _ProjectCSnowCoverage < 0.001)
                return baseColor;

            float rawDepth = SampleSceneDepth(uv);
            if (abs(rawDepth - UNITY_RAW_FAR_CLIP_VALUE) < 1e-6)
                return baseColor;

            float eyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
            float distanceFade = 1.0 - smoothstep(_ProjectCSnowMaxDistance * 0.65,
                                                  _ProjectCSnowMaxDistance, eyeDepth);
            if (distanceFade <= 0.001)
                return baseColor;

            float3 normalWS = SampleSceneNormals(uv);
            float normalLengthSq = dot(normalWS, normalWS);
            if (normalLengthSq < 0.01)
                return baseColor;
            normalWS *= rsqrt(normalLengthSq);

            float3 worldPos = ComputeWorldSpacePosition(uv, rawDepth, UNITY_MATRIX_I_VP);
            float2 noiseUV = (worldPos.xz - _ProjectCSnowNoiseOrigin.xz) * _ProjectCSnowDriftScale;
            noiseUV += _ProjectCSnowWind.xy * (_ProjectCSnowWindInfluence * 0.18);

            float drift = SampleSnowNoise(noiseUV);
            float detail = SampleSnowNoise(noiseUV * 4.13 + 17.0);
            float2 noiseGradient = float2(ddx(drift), ddy(drift));

            float up = saturate(normalWS.y);
            float threshold = lerp(_ProjectCSnowFlatThreshold, _ProjectCSnowSteepThreshold,
                                   _ProjectCSnowCoverage);
            threshold += (drift - 0.5) * (_ProjectCSnowEdgeSoftness * 0.75);

            float2 normalXZ = normalWS.xz;
            float normalXZLength = sqrt(dot(normalXZ, normalXZ));
            float2 normalXZDir = normalXZLength > 1e-4 ? normalXZ / normalXZLength : float2(0.0, 0.0);
            float leeSide = dot(normalXZDir, _ProjectCSnowWind.xy);
            threshold += leeSide * _ProjectCSnowWindInfluence * 0.06 * _ProjectCSnowCoverage;

            float softness = max(0.002, _ProjectCSnowEdgeSoftness);
            float snowMask = smoothstep(threshold, threshold + softness, up);

            float patch = lerp(0.45, 1.0, drift);
            float patchMask = lerp(1.0, patch, _ProjectCSnowDriftStrength);
            snowMask *= patchMask;
            snowMask *= smoothstep(0.001, 0.02, _ProjectCSnowCoverage);
            snowMask *= distanceFade;

            if (_ProjectCSnowOcclusionReady > 0.5 && _ProjectCSnowOcclusionStrength > 0.001)
            {
                float2 occUV = (worldPos.xz - _ProjectCSnowOcclusionRect.xy) /
                               max(1.0, _ProjectCSnowOcclusionRect.z);

                if (all(occUV > 0.0) && all(occUV < 1.0))
                {
                    float encodedHeight = SAMPLE_TEXTURE2D(_ProjectCSnowOcclusionTex,
                                                           sampler_ProjectCSnowOcclusionTex, occUV).r;
                    float occluderY = _ProjectCSnowOcclusionHeights.x +
                                      encodedHeight * _ProjectCSnowOcclusionHeights.y;
                    float covered = occluderY - worldPos.y;
                    float blocked = smoothstep(_ProjectCSnowOcclusionBias,
                                               _ProjectCSnowOcclusionBias + 0.75, covered);
                    float edge = min(min(occUV.x, 1.0 - occUV.x), min(occUV.y, 1.0 - occUV.y));
                    blocked *= smoothstep(0.0, 0.03, edge);
                    snowMask *= 1.0 - blocked * _ProjectCSnowOcclusionStrength;
                }
            }

            if (snowMask <= 0.0001)
                return baseColor;

            float relief = clamp(1.0 + (noiseGradient.x - noiseGradient.y) *
                                 _ProjectCSnowDriftStrength * 4.0, 0.70, 1.30);

            float sparkle = smoothstep(0.97, 1.0, detail) * _ProjectCSnowSparkle *
                            (1.0 - saturate(eyeDepth / 200.0));

            float luminance = saturate(dot(baseColor.rgb, half3(0.299, 0.587, 0.114)));
            half3 snowColor = _ProjectCSnowColor.rgb * lerp(0.58, 1.12, luminance);
            snowColor = lerp(snowColor, _ProjectCSnowShadowTint.rgb, (1.0 - luminance) * 0.35);
            snowColor *= relief;
            snowColor += sparkle * 0.18;

            half3 result = lerp(baseColor.rgb, snowColor,
                                saturate(snowMask * _ProjectCSnowBlend));
            return half4(result, baseColor.a);
        }
        ENDHLSL

        Pass
        {
            Name "SnowOverlay"
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            ENDHLSL
        }
    }
}
