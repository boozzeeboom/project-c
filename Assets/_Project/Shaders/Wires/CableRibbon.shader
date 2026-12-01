// CableRibbon.shader — ProjectC/CableRibbon
// Тросы/кабели/проводка: лента из 2 треугольников на сегмент, разворот к камере,
// провис запечён в меш, качание и минимальная экранная ширина — в вершинном шейдере.
// Никакой физики и коллайдеров: только визуал. T-WIRE01.
// SPEC: docs/world/wiresandcabbles/README.md

Shader "ProjectC/CableRibbon"
{
    Properties
    {
        [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        [NoScaleOffset] _MainTex("Strand (R)", 2D) = "white" {}
        _StrandStrength("Strand Contrast", Range(0.0, 1.0)) = 0.35
        _StrandTiling("Strand Tiles / m", Float) = 2.0
        _Roughness("Roughness", Range(0.05, 1.0)) = 0.7
        _MinPixelWidth("Min Width (px)", Range(0.5, 6.0)) = 1.6
        _SwayAmplitude("Sway Amplitude (m)", Range(0.0, 1.0)) = 0.08
        _WindSpeed("Sway Speed", Range(0.0, 6.0)) = 1.1
        _WindDirection("Wind Direction (world)", Vector) = (1.0, 0.15, 0.35, 0.0)
        _AmbientBoost("Ambient Boost", Range(0.0, 2.0)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "UniversalMaterialType" = "Lit"
            "IgnoreProjector" = "True"
        }
        LOD 100

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend Off
            ZWrite On
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex CablePassVertex
            #pragma fragment CablePassFragment
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "CableRibbon.hlsl"

            CableVaryings CablePassVertex(CableAttributes v)
            {
                return CableVertex(v);
            }

            half4 CablePassFragment(CableVaryings i) : SV_Target
            {
                return CableFragment(i);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask 0
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex CableDepthVertex
            #pragma fragment CableDepthFragment
            #include "CableRibbon.hlsl"

            CableVaryings CableDepthVertex(CableAttributes v)
            {
                return CableVertex(v);
            }

            half4 CableDepthFragment(CableVaryings i) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }

    FallBack Off
}
