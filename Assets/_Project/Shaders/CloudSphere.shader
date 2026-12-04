// CloudSphere.shader — T-CLOUD55
// Непрозрачные облака-сферы слоя Lower (NearCloudRenderer, CloudMaterial).
// URP Lit давал белый albedo и ровную заливку; здесь — вертикальный
// градиент свет/тень, тёплый свет и прохладная тень, крупный шум.
Shader "ProjectC/CloudSphere"
{
    Properties
    {
        _LightColor  ("Lit Color (Top)", Color) = (1.0, 0.97, 0.92, 1)
        _ShadowColor ("Shadow Color (Bottom)", Color) = (0.45, 0.55, 0.75, 1)
        _GradientCurve ("Gradient Curve", Range(0.5, 4)) = 1.6
        _Ambient ("Ambient", Range(0, 1)) = 0.35

        _NoiseTex ("Noise", 2D) = "gray" {}
        _NoiseScale ("Noise World Scale", Float) = 0.004
        _NoiseStrength ("Noise Strength", Range(0, 0.6)) = 0.22

        _RimColor ("Rim Color", Color) = (1.0, 0.86, 0.68, 1)
        _RimPower ("Rim Power", Range(1, 8)) = 4
        _RimIntensity ("Rim Intensity", Range(0, 1)) = 0.4
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        ZWrite On
        Cull Back

        Pass
        {
            Name "CloudSphereForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _LightColor;
                half4 _ShadowColor;
                half _GradientCurve;
                half _Ambient;
                float4 _NoiseTex_ST;
                half _NoiseScale;
                half _NoiseStrength;
                half4 _RimColor;
                half _RimPower;
                half _RimIntensity;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = pos.positionCS;
                output.positionWS = pos.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                float3 normalWS = normalize(input.normalWS);
                float3 viewDir = normalize(GetWorldSpaceViewDir(input.positionWS));
                Light mainLight = GetMainLight();
                float3 lightDir = normalize(mainLight.direction);

                // Вертикальный градиент: низ холодный и тёмный, верх тёплый и светлый.
                half top = saturate(normalWS.y * 0.5 + 0.5);
                half heightT = pow(top, _GradientCurve);
                half3 albedo = lerp(_ShadowColor.rgb, _LightColor.rgb, heightT);

                // Крупный шум по мировым координатам ломает ровную сферу.
                float2 noiseUv = input.positionWS.xz * _NoiseScale
                    + input.positionWS.y * _NoiseScale * 0.37;
                half noise = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, noiseUv).r;
                noise = lerp(1.0, noise, _NoiseStrength);

                half ndl = dot(normalWS, lightDir);
                half wrapped = saturate((ndl + 0.5) / 1.5);
                half3 lit = albedo * (0.55 + 0.45 * wrapped) * noise;
                half3 ambient = _ShadowColor.rgb * _Ambient * (0.4 + 0.6 * top);

                half rim = pow(1.0 - saturate(dot(normalWS, viewDir)), _RimPower);
                half3 rimLight = _RimColor.rgb * rim * _RimIntensity * saturate(ndl + 0.25);

                return half4(lit * mainLight.color + ambient + rimLight, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "CloudSphereDepth"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex vertDepth
            #pragma fragment fragDepth
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A { float4 positionOS : POSITION; };
            float4 vertDepth(A input) : SV_POSITION { return TransformObjectToHClip(input.positionOS.xyz); }
            half4 fragDepth() : SV_Target { return 0; }
            ENDHLSL
        }
    }
    FallBack Off
}
