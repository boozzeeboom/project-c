using UnityEngine;

namespace ProjectC.World.Snow
{
    /// <summary>Единые ID глобальных параметров снега для C# и шейдера.</summary>
    public static class SnowShaderIds
    {
        public static readonly int Enabled = Shader.PropertyToID("_ProjectCSnowEnabled");
        public static readonly int Coverage = Shader.PropertyToID("_ProjectCSnowCoverage");
        public static readonly int FlatThreshold = Shader.PropertyToID("_ProjectCSnowFlatThreshold");
        public static readonly int SteepThreshold = Shader.PropertyToID("_ProjectCSnowSteepThreshold");
        public static readonly int EdgeSoftness = Shader.PropertyToID("_ProjectCSnowEdgeSoftness");
        public static readonly int DriftStrength = Shader.PropertyToID("_ProjectCSnowDriftStrength");
        public static readonly int DriftScale = Shader.PropertyToID("_ProjectCSnowDriftScale");
        public static readonly int WindInfluence = Shader.PropertyToID("_ProjectCSnowWindInfluence");
        public static readonly int Sparkle = Shader.PropertyToID("_ProjectCSnowSparkle");
        public static readonly int Blend = Shader.PropertyToID("_ProjectCSnowBlend");
        public static readonly int MaxDistance = Shader.PropertyToID("_ProjectCSnowMaxDistance");
        public static readonly int SnowColor = Shader.PropertyToID("_ProjectCSnowColor");
        public static readonly int ShadowTint = Shader.PropertyToID("_ProjectCSnowShadowTint");
        public static readonly int Wind = Shader.PropertyToID("_ProjectCSnowWind");
        public static readonly int NoiseOrigin = Shader.PropertyToID("_ProjectCSnowNoiseOrigin");
        public static readonly int NoiseTexture = Shader.PropertyToID("_ProjectCSnowNoiseTex");
        public static readonly int NoiseReady = Shader.PropertyToID("_ProjectCSnowNoiseReady");
        public static readonly int Temperature = Shader.PropertyToID("_ProjectCSnowTemperature");
        public static readonly int SourceTexture = Shader.PropertyToID("_ProjectCSnowSource");
        public static readonly int OcclusionTexture = Shader.PropertyToID("_ProjectCSnowOcclusionTex");
        public static readonly int OcclusionRect = Shader.PropertyToID("_ProjectCSnowOcclusionRect");
        public static readonly int OcclusionHeights = Shader.PropertyToID("_ProjectCSnowOcclusionHeights");
        public static readonly int OcclusionReady = Shader.PropertyToID("_ProjectCSnowOcclusionReady");
        public static readonly int OcclusionBias = Shader.PropertyToID("_ProjectCSnowOcclusionBias");
        public static readonly int OcclusionStrength = Shader.PropertyToID("_ProjectCSnowOcclusionStrength");
    }
}
