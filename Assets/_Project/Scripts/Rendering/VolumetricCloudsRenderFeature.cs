// VolumetricCloudsRenderFeature.cs — CLOUD_system 3.0 TUNING
// URP ScriptableRendererFeature (RenderGraph API).
// All tuning parameters exposed in inspector.

using System.Collections.Generic;
using Clouds = ProjectC.Rendering.VolumetricCloudsRenderFeature;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using ProjectC.Core;
using ProjectC.World.Clouds;
using ProjectC.World.FloatingOrigin;
using ProjectC.World.FloatingOrigin.Network;

namespace ProjectC.Rendering
{
    /// <summary>
    /// Per-layer cloud configuration. Each layer has independent bounds,
    /// density, coverage threshold, and Ghibli color ramps.
    /// </summary>
    [System.Serializable]
    public struct CloudLayerDef
    {
        [Header("Bounds")]
        [Tooltip("Нижняя граница слоя в метрах от нуля исходной сцены.")]
        [Range(100f, 10000f)] public float BottomY;
        [Tooltip("Верхняя граница слоя в метрах от нуля исходной сцены. Должна быть > BottomY.")]
        [Range(200f, 10000f)] public float TopY;

        [Header("Density")]
        [Tooltip("Множитель плотности для этого слоя.")]
        [Range(0.1f, 10f)] public float DensityMultiplier;
        [Tooltip("Порог coverage: ниже = дырка, выше = облако. Нижние слои — меньше порог (плотнее).")]
        [Range(0.1f, 0.9f)] public float CoverageThreshold;

        [Header("Day Ramp")]
        [ColorUsage(false, false)] public Color DayRampTop;
        [ColorUsage(false, false)] public Color DayRampMid;
        [ColorUsage(false, false)] public Color DayRampBot;

        [Header("Sunset Ramp")]
        [ColorUsage(false, false)] public Color SunsetRampTop;
        [ColorUsage(false, false)] public Color SunsetRampMid;
        [ColorUsage(false, false)] public Color SunsetRampBot;
    }

    [DisallowMultipleRendererFeature("Volumetric Clouds")]
    [SupportedOnRenderer(typeof(UniversalRendererData))]
    public sealed class VolumetricCloudsRenderFeature : ScriptableRendererFeature
    {
        public Texture3D CloudNoise3D;

        [Header("Cloud Layers")]
        [Tooltip("Сколько слоёв активно (1–4). Неактивные слои игнорируются.")]
        [Range(1, 4)] public int ActiveLayerCount = 4;
        public CloudLayerDef Layer0 = new CloudLayerDef
        {
            BottomY = 700f, TopY = 1500f,
            DensityMultiplier = 1.5f, CoverageThreshold = 0.35f,
            DayRampTop = Color.white, DayRampMid = new Color(0.7f, 0.75f, 0.8f), DayRampBot = new Color(0.4f, 0.45f, 0.55f),
            SunsetRampTop = Color.white, SunsetRampMid = new Color(0.9f, 0.55f, 0.45f), SunsetRampBot = new Color(0.5f, 0.2f, 0.2f)
        };
        public CloudLayerDef Layer1 = new CloudLayerDef
        {
            BottomY = 1000f, TopY = 2800f,
            DensityMultiplier = 1f, CoverageThreshold = 0.5f,
            DayRampTop = Color.white, DayRampMid = new Color(0.831f, 0.902f, 0.945f), DayRampBot = new Color(0.663f, 0.8f, 0.89f),
            SunsetRampTop = Color.white, SunsetRampMid = new Color(1f, 0.714f, 0.757f), SunsetRampBot = new Color(0.804f, 0.361f, 0.361f)
        };
        public CloudLayerDef Layer2 = new CloudLayerDef
        {
            BottomY = 2200f, TopY = 4800f,
            DensityMultiplier = 1.0f, CoverageThreshold = 0.45f,
            DayRampTop = Color.white, DayRampMid = new Color(0.88f, 0.92f, 0.96f), DayRampBot = new Color(0.75f, 0.82f, 0.9f),
            SunsetRampTop = Color.white, SunsetRampMid = new Color(1f, 0.8f, 0.75f), SunsetRampBot = new Color(0.85f, 0.55f, 0.45f)
        };
        public CloudLayerDef Layer3 = new CloudLayerDef
        {
            BottomY = 4000f, TopY = 7200f,
            DensityMultiplier = 0.5f, CoverageThreshold = 0.65f,
            DayRampTop = Color.white, DayRampMid = new Color(0.9f, 0.93f, 0.97f), DayRampBot = new Color(0.8f, 0.85f, 0.92f),
            SunsetRampTop = Color.white, SunsetRampMid = new Color(1f, 0.85f, 0.8f), SunsetRampBot = new Color(0.9f, 0.65f, 0.55f)
        };

        [Header("Raymarch")]
        [Range(8, 128)] public int RaymarchSteps = 48;
        [Range(500f, 20000f)] public float MaxRayDistance = 5000f;

        [Header("Density (Global)")]
        [Range(0.001f, 0.5f)] public float LightAbsorption = 0.05f;
        [Range(0.1f, 5f)] public float Opacity = 1f;
        [Range(0.1f, 5f)] public float ColorIntensity = 1f;

        [Header("Shape")]
        [Range(0.01f, 1.5f)] public float HeightEdgeSoftness = 0.3f;
        [Tooltip("World units per 3D-noise tile (128 texels).")]
        [Range(256f, 4096f)] public float NoiseTileSize = 1024f;
        [Tooltip("World scale of the 2D coverage FBM.")]
        [Range(0.0001f, 0.01f)] public float CoverageScale = 0.0008f;
        [Tooltip("Distance over which clouds fade in front of scene geometry. 0=off.")]
        [Range(0f, 1000f)] public float DepthFadeDistance = 200f;
        [Tooltip("Bitmask: bit=1 → layer uses unique noise pattern. 0 → all layers share noise (beautiful uniform look).")]
        public int LayerNoiseMask = 0;
        [Tooltip("Debug pass density multiplier — raise to see faint upper layers.")]
        [Range(0.001f, 0.05f)] public float DebugDensityScale = 0.005f;

        [Header("Clouds v4 — Lighting (T-CLOUD43)")]
        [Tooltip("Переключает освещение cloudscape v4. Выключение возвращает вариант 3.0.")]
        public bool CloudLightingV4 = true;
        [Tooltip("0 = освещение 3.0, 1 = освещение v4. Промежуточные значения смешивают обе модели.")]
        [Range(0f, 1f)] public float LightingV4Strength = 0.65f;

        [Header("Clouds v4 — Shape (T-CLOUD44)")]
        [Tooltip("Купола coverage, перистый низ и разделение шума слоёв. Выключение возвращает форму 3.0.")]
        public bool CloudShapeV4 = true;
        [Tooltip("0 = форма 3.0, 1 = форма v4. Промежуточные значения смешивают обе модели.")]
        [Range(0f, 1f)] public float ShapeV4Strength = 0.65f;

        [Header("Clouds v4 — Detail (T-CLOUD45)")]
        [Tooltip("Двухстадийная эрозия краёв и умеренный remap резкости. Выключение возвращает плотность T-CLOUD44.")]
        public bool CloudDetailV4 = true;
        [Tooltip("0 = без эрозии, 1 = полная сила деталей v4. Начальное значение снижено против шиммера.")]
        [Range(0f, 1f)] public float DetailV4Strength = 0.55f;

        [Header("Clouds v4 — Stability (T-CLOUD46)")]
        [Tooltip("MIP по размеру пикселя в мире и джиттер луча. Без валидной temporal-истории рисунок статичен.")]
        public bool CloudStableV4 = true;
        [Tooltip("0 = mip 0 и центр шага, 1 = полный footprint LOD и джиттер.")]
        [Range(0f, 1f)] public float StableV4Strength = 0.65f;

        [Header("Quality")]
        [Tooltip("T-CLOUD47: raymarch в 0.5 разрешения и отдельный depth-aware composite.")]
        public bool HalfResRender = true;
        [Tooltip("Отбрасывает low-res сэмплы на противоположной стороне края геометрии.")]
        public bool DepthAwareUpscale = true;
        [Tooltip("Допустимый относительный перепад eye-depth; меньше = резче край.")]
        [Range(0.001f, 0.2f)] public float DepthUpscaleSigma = 0.03f;
        [Tooltip("T-CLOUD48: temporal reprojection против шиммера; 0 = только текущий кадр.")]
        [Range(0f, 0.98f)] public float TemporalBlend = 0.85f;
        [Tooltip("T-CLOUD48: сброс истории при скачке позиции камеры больше значения (телепорт, респавн).")]
        [Range(10f, 1000f)] public float TemporalTeleportResetDistance = 100f;
        [Tooltip("История цвета и глубины облака отдельна для каждой камеры. При выключении история не выделяется.")]
        public bool TemporalReprojection = true;
        [Tooltip("Использовать назначенную blue-noise текстуру для дизеринга. Фаза меняется только при валидной истории.")]
        public bool BlueNoiseDither = true;
        public Texture2D BlueNoiseTexture;

        [Header("Clouds v4 — Shadows (T-CLOUD49)")]
        [Tooltip("Sun-space карта пропускания: self-shadowing слоёв и лучи между облаками. Геометрию мира не затемняет.")]
        public bool CloudShadowsV4 = true;
        [Tooltip("Разрешение карты теней по каждой оси.")]
        [Range(256, 2048)] public int ShadowMapResolution = 1024;
        [Tooltip("Сторона sun-space области вокруг камеры, метры.")]
        [Range(1024f, 32768f)] public float ShadowAreaSize = 8192f;
        [Tooltip("Шаги интегрирования плотности вдоль луча солнца.")]
        [Range(16, 128)] public int ShadowMarchSteps = 48;
        [Tooltip("0 = без теней, 1 = полное пропускание применяется к прямому солнечному свету.")]
        [Range(0f, 1f)] public float ShadowV4Strength = 0.65f;

        [Header("Wind")]
        [Range(0f, 5f)] public float WindSpeedMultiplier = 1f;

        [Header("Debug")]
        public bool DebugDensityDirect = false;
        [Tooltip("0 = all layers. Bit 0 = layer0, bit1 = layer1, …")]
        public int DebugLayerMask = 0;

        [Header("Phase 2.2: Local Density")]
        [Tooltip("Используется singleton LocalDensityBuffer.Instance (не требует ручного назначения).")]
        [Range(0f, 2f)] public float LocalDensityInfluence = 1f;

        [Header("Phase 2.2B: Displacement (Variant B)")]
        [Tooltip("Множитель силы displacement. Применимо только когда LocalDensityBuffer.Mode = Displacement.")]
        [Range(0f, 1000f)] public float DisplacementStrength = 150f;

        [Header("Material")]
        public Material OverrideMaterial;
        [Tooltip("Ссылка на hidden shader (обязательна для inclusion в билд). Fallback: Shader.Find.")]
        [SerializeField] private Shader _cloudsShader;

        /// <summary>
        /// T-EDITOR-SCENEVIEW-COMFORT: рисовать облака в Scene view редактора.
        /// В билде и в Play Mode флаг не используется — облака всегда включены.
        /// </summary>
        public static bool SceneViewCloudsEnabled = true;

        [System.NonSerialized] private Material _runtimeMaterial;
        [System.NonSerialized] private Material _materialSource;
        private VolumetricCloudsPass _pass;
        private int _windFrame = -1;
        private Vector3 _windOffset;

        // Shader property IDs
        private static readonly int CloudNoise3DId      = Shader.PropertyToID("_CloudNoise3D");
        private static readonly int CloudBottomYId      = Shader.PropertyToID("_CloudBottomY");
        private static readonly int CloudTopYId         = Shader.PropertyToID("_CloudTopY");
        private static readonly int CloudRebaseOffsetId = Shader.PropertyToID("_CloudRebaseOffset");
        private static readonly int RaymarchStepsId     = Shader.PropertyToID("_RaymarchSteps");
        private static readonly int MaxRayDistanceId    = Shader.PropertyToID("_MaxRayDistance");
        private static readonly int LightAbsorptionId   = Shader.PropertyToID("_LightAbsorption");
        private static readonly int HeightEdgeId        = Shader.PropertyToID("_HeightEdgeSoftness");
        private static readonly int NoiseTileSizeId     = Shader.PropertyToID("_NoiseTileSize");
        private static readonly int CoverageScaleId     = Shader.PropertyToID("_CoverageScale");
        private static readonly int DepthFadeId         = Shader.PropertyToID("_DepthFadeDistance");
        internal static readonly int TemporalBlendId     = Shader.PropertyToID("_TemporalBlend");
        private static readonly int LightingV4StrengthId = Shader.PropertyToID("_CloudLightingV4Strength");
        private static readonly int ShapeV4StrengthId = Shader.PropertyToID("_CloudShapeV4Strength");
        private static readonly int DetailV4StrengthId = Shader.PropertyToID("_CloudDetailV4Strength");
        private static readonly int StableV4StrengthId = Shader.PropertyToID("_CloudStableV4Strength");
        private static readonly int NoiseMaxLodId = Shader.PropertyToID("_CloudNoiseMaxLod");
        private static readonly int PixelAngleId = Shader.PropertyToID("_CloudPixelAngle");
        private static readonly int WindOffsetId        = Shader.PropertyToID("_WindOffset");
        private static readonly int SunDirectionId      = Shader.PropertyToID("_SunDirection");
        internal static readonly int BlueNoiseTexId      = Shader.PropertyToID("_BlueNoiseTex");
        private static readonly int BlueNoiseTexelSizeId = Shader.PropertyToID("_BlueNoiseTex_TexelSize");
        internal static readonly int CloudHistoryRTId    = Shader.PropertyToID("_CloudHistoryRT");
        internal static readonly int PrevViewProjId      = Shader.PropertyToID("_PrevViewProj");
        internal static readonly int PrevCameraPositionId = Shader.PropertyToID("_CloudPrevCameraPosition");
        internal static readonly int CoverageMapId       = Shader.PropertyToID("_CloudCoverageMap");
        internal static readonly int GeometryRTId        = Shader.PropertyToID("_CloudGeometryRT");
        internal static readonly int PrevGeometryRTId    = Shader.PropertyToID("_CloudPrevGeometryRT");
        internal static readonly int JitterPhaseId       = Shader.PropertyToID("_CloudJitterPhase");
        internal static readonly int HalfResId           = Shader.PropertyToID("_CloudHalfRes");
        internal static readonly int CloudRTId           = Shader.PropertyToID("_CloudRT");
        internal static readonly int CloudShadowRTId     = Shader.PropertyToID("_CloudShadowRT");
        private static readonly int CloudShadowOriginId  = Shader.PropertyToID("_CloudShadowOrigin");
        private static readonly int CloudShadowRightId   = Shader.PropertyToID("_CloudShadowRight");
        private static readonly int CloudShadowUpId      = Shader.PropertyToID("_CloudShadowUp");
        private static readonly int CloudShadowParamsId  = Shader.PropertyToID("_CloudShadowParams");
        internal static readonly int LayerNoiseMaskId    = Shader.PropertyToID("_LayerNoiseMask");
        internal static readonly int DebugDensityScaleId = Shader.PropertyToID("_DebugDensityScale");
        internal static readonly int CloudOpacityId      = Shader.PropertyToID("_CloudOpacity");
        internal static readonly int CloudColorIntensityId = Shader.PropertyToID("_CloudColorIntensity");
        internal static readonly int CloudTargetSizeId   = Shader.PropertyToID("_CloudTargetSize");
        internal static readonly int CloudLowResSizeId   = Shader.PropertyToID("_CloudLowResSize");
        internal static readonly int DepthAwareUpscaleId = Shader.PropertyToID("_CloudDepthAwareUpscale");
        internal static readonly int DepthUpscaleSigmaId = Shader.PropertyToID("_CloudDepthUpscaleSigma");
        internal static readonly int ViewToWorldId       = Shader.PropertyToID("_Cloud_ViewToWorld");
        internal static readonly int InvProjectionId     = Shader.PropertyToID("_Cloud_InvProj");
        internal static readonly int LocalDensityRTId     = Shader.PropertyToID("_LocalDensityRT");
        internal static readonly int LocalDensityCenterId = Shader.PropertyToID("_LocalDensityCenter");
        internal static readonly int LocalDensitySizeId   = Shader.PropertyToID("_LocalDensitySize");
        internal static readonly int LocalDensityInfluenceId = Shader.PropertyToID("_LocalDensityInfluence");
        internal static readonly int LocalDisplacementRTId     = Shader.PropertyToID("_LocalDisplacementRT");
        internal static readonly int LocalDisplacementCenterId = Shader.PropertyToID("_LocalDisplacementCenter");
        internal static readonly int LocalDisplacementSizeId   = Shader.PropertyToID("_LocalDisplacementSize");
        internal static readonly int LocalDisplacementStrengthId = Shader.PropertyToID("_LocalDisplacementStrength");

        // Multi-layer arrays
        private static readonly int LayerBoundsId       = Shader.PropertyToID("_LayerBounds");
        private static readonly int LayerDayTopId       = Shader.PropertyToID("_LayerDayTop");
        private static readonly int LayerDayMidId       = Shader.PropertyToID("_LayerDayMid");
        private static readonly int LayerDayBotId       = Shader.PropertyToID("_LayerDayBot");
        private static readonly int LayerSunsetTopId    = Shader.PropertyToID("_LayerSunsetTop");
        private static readonly int LayerSunsetMidId    = Shader.PropertyToID("_LayerSunsetMid");
        private static readonly int LayerSunsetBotId    = Shader.PropertyToID("_LayerSunsetBot");
        private static readonly int LayerCountId        = Shader.PropertyToID("_LayerCount");
        private static readonly int DebugLayerMaskId    = Shader.PropertyToID("_DebugLayerMask");

        private bool _loggedOnce;

        /// <summary>
        /// Unity does NOT run field initializers for new fields on existing
        /// ScriptableObject assets (deserialization uses default(T)).
        /// This method fills hardcoded defaults when bounds are zero.
        /// </summary>
        private void EnsureLayerDefaults()
        {
            if (Layer0.BottomY < 1f && Layer0.TopY < 1f)
            {
                Layer0 = new CloudLayerDef {
                    BottomY = 700f, TopY = 1500f, DensityMultiplier = 1.5f, CoverageThreshold = 0.35f,
                    DayRampTop = Color.white, DayRampMid = new Color(0.7f, 0.75f, 0.8f), DayRampBot = new Color(0.4f, 0.45f, 0.55f),
                    SunsetRampTop = Color.white, SunsetRampMid = new Color(0.9f, 0.55f, 0.45f), SunsetRampBot = new Color(0.5f, 0.2f, 0.2f)
                };
            }
            if (Layer1.BottomY < 1f && Layer1.TopY < 1f)
            {
                Layer1 = new CloudLayerDef {
                    BottomY = 1000f, TopY = 2800f, DensityMultiplier = 1f, CoverageThreshold = 0.5f,
                    DayRampTop = Color.white, DayRampMid = new Color(0.831f, 0.902f, 0.945f), DayRampBot = new Color(0.663f, 0.8f, 0.89f),
                    SunsetRampTop = Color.white, SunsetRampMid = new Color(1f, 0.714f, 0.757f), SunsetRampBot = new Color(0.804f, 0.361f, 0.361f)
                };
            }
            if (Layer2.BottomY < 1f && Layer2.TopY < 1f)
            {
                Layer2 = new CloudLayerDef {
                    BottomY = 2200f, TopY = 4800f, DensityMultiplier = 1.0f, CoverageThreshold = 0.45f,
                    DayRampTop = Color.white, DayRampMid = new Color(0.88f, 0.92f, 0.96f), DayRampBot = new Color(0.75f, 0.82f, 0.9f),
                    SunsetRampTop = Color.white, SunsetRampMid = new Color(1f, 0.8f, 0.75f), SunsetRampBot = new Color(0.85f, 0.55f, 0.45f)
                };
            }
            if (Layer3.BottomY < 1f && Layer3.TopY < 1f)
            {
                Layer3 = new CloudLayerDef {
                    BottomY = 4000f, TopY = 7200f, DensityMultiplier = 0.5f, CoverageThreshold = 0.65f,
                    DayRampTop = Color.white, DayRampMid = new Color(0.9f, 0.93f, 0.97f), DayRampBot = new Color(0.8f, 0.85f, 0.92f),
                    SunsetRampTop = Color.white, SunsetRampMid = new Color(1f, 0.85f, 0.8f), SunsetRampBot = new Color(0.9f, 0.65f, 0.55f)
                };
            }
        }

        public Material GetOrCreateMaterial()
        {
            if (_runtimeMaterial != null && _materialSource == OverrideMaterial && _runtimeMaterial.shader != null &&
                (OverrideMaterial == null || _runtimeMaterial.shader == OverrideMaterial.shader)) return _runtimeMaterial;
            Shader shader = OverrideMaterial != null ? OverrideMaterial.shader :
                (_cloudsShader != null ? _cloudsShader : Shader.Find("Hidden/ProjectC/VolumetricClouds"));
            if (shader == null) { Debug.LogError("[VolumetricClouds] Shader not found."); return null; }
            _pass?.ReleaseResources();
            CoreUtils.Destroy(_runtimeMaterial);
            _materialSource = OverrideMaterial;
            _runtimeMaterial = OverrideMaterial != null ? new Material(OverrideMaterial) : new Material(shader);
            _runtimeMaterial.hideFlags = HideFlags.HideAndDontSave;
            return _runtimeMaterial;
        }

        public override void Create()
        {
            Dispose(true);
            _pass = new VolumetricCloudsPass(this);
            EnsureLayerDefaults();
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (renderingData.cameraData.cameraType != CameraType.Preview)
                renderer.EnqueuePass(_pass);
        }

        internal static Vector3 GetSunDirection()
        {
            var sun = RenderSettings.sun;
            return sun != null ? -sun.transform.forward : new Vector3(0.3f, 0.7f, -0.6f).normalized;
        }

        internal bool ShadowsActive(Vector3 sunDir)
        {
            return CloudShadowsV4 && ShadowV4Strength > 0f && sunDir.y > 0.02f;
        }

        private readonly CloudLayerDef[] _layers = new CloudLayerDef[4];
        private static readonly Vector4[] _boundsCache = new Vector4[4];
        private static readonly Vector4[] _dayTopCache = new Vector4[4];
        private static readonly Vector4[] _dayMidCache = new Vector4[4];
        private static readonly Vector4[] _dayBotCache = new Vector4[4];
        private static readonly Vector4[] _sunTopCache = new Vector4[4];
        private static readonly Vector4[] _sunMidCache = new Vector4[4];
        private static readonly Vector4[] _sunBotCache = new Vector4[4];

        internal void ApplyProperties(MaterialPropertyBlock properties, Vector3 cameraPosition, float pixelAngle,
            Vector3 rebaseOffset, Vector3 sunDir)
        {
            _layers[0] = Layer0; _layers[1] = Layer1; _layers[2] = Layer2; _layers[3] = Layer3;
            int count = Mathf.Clamp(ActiveLayerCount, 1, 4);
            // T-FO09T: инспектор хранит authored-высоты исходного мира, а камера
            // и raymarch работают в rebased world space. Не мутируем настройки
            // слоёв: переводим только runtime-копии границ.
            float globalBottom = float.MaxValue, globalTop = float.MinValue;
            for (int i = 0; i < count; i++)
            {
                var l = _layers[i];
                float runtimeBottom = WorldAltitude.ToRuntimeY(l.BottomY);
                float runtimeTop = WorldAltitude.ToRuntimeY(l.TopY);
                globalBottom = Mathf.Min(globalBottom, runtimeBottom);
                globalTop    = Mathf.Max(globalTop, runtimeTop);
                _boundsCache[i]  = new Vector4(runtimeBottom, runtimeTop, l.CoverageThreshold, l.DensityMultiplier);
                _dayTopCache[i]  = l.DayRampTop;
                _dayMidCache[i]  = l.DayRampMid;
                _dayBotCache[i]  = l.DayRampBot;
                _sunTopCache[i]  = l.SunsetRampTop;
                _sunMidCache[i]  = l.SunsetRampMid;
                _sunBotCache[i]  = l.SunsetRampBot;
            }

            properties.SetFloat(CloudBottomYId, globalBottom);
            properties.SetFloat(CloudTopYId, globalTop);
            properties.SetVector(CloudRebaseOffsetId, rebaseOffset);
            properties.SetInt(RaymarchStepsId, RaymarchSteps);
            properties.SetFloat(MaxRayDistanceId, MaxRayDistance);
            properties.SetFloat(HeightEdgeId, HeightEdgeSoftness);
            properties.SetFloat(CoverageScaleId, CoverageScale);

            properties.SetFloat(DepthFadeId, DepthFadeDistance);
            properties.SetInt(LayerNoiseMaskId, LayerNoiseMask);
            properties.SetFloat(DebugDensityScaleId, DebugDensityScale);
            properties.SetFloat(LightingV4StrengthId, CloudLightingV4 ? LightingV4Strength : 0f);
            properties.SetFloat(ShapeV4StrengthId, CloudShapeV4 ? ShapeV4Strength : 0f);
            properties.SetFloat(DetailV4StrengthId, CloudDetailV4 ? DetailV4Strength : 0f);
            properties.SetFloat(StableV4StrengthId, CloudStableV4 ? StableV4Strength : 0f);
            properties.SetFloat(PixelAngleId, pixelAngle);

            // Layer arrays
            properties.SetVectorArray(LayerBoundsId, _boundsCache);
            properties.SetVectorArray(LayerDayTopId, _dayTopCache);
            properties.SetVectorArray(LayerDayMidId, _dayMidCache);
            properties.SetVectorArray(LayerDayBotId, _dayBotCache);
            properties.SetVectorArray(LayerSunsetTopId, _sunTopCache);
            properties.SetVectorArray(LayerSunsetMidId, _sunMidCache);
            properties.SetVectorArray(LayerSunsetBotId, _sunBotCache);
            properties.SetInt(LayerCountId, count);
            properties.SetInt(DebugLayerMaskId, DebugLayerMask);

            properties.SetFloat(NoiseTileSizeId, NoiseTileSize);
            properties.SetFloat(LightAbsorptionId, LightAbsorption);
            properties.SetFloat(CloudOpacityId, Opacity);
            properties.SetFloat(CloudColorIntensityId, ColorIntensity);

            properties.SetVector(WindOffsetId, _windOffset);
            properties.SetVector(SunDirectionId, sunDir);

            // T-CLOUD49: sun-space базис карты теней. Строится от текущей
            // rebased-позиции камеры каждый кадр, карта не хранит историю —
            // F8/F9/авторебейз не оставляют устаревших данных по построению.
            Vector3 shadowOrigin = Vector3.zero;
            Vector3 shadowRight = Vector3.right, shadowUp = Vector3.up;
            float shadowStrength = 0f;
            if (ShadowsActive(sunDir))
            {
                Vector3 towardSun = sunDir.normalized;
                shadowRight = Vector3.Cross(Vector3.up, towardSun).normalized;
                if (shadowRight.sqrMagnitude < 1e-6f) shadowRight = Vector3.right;
                shadowUp = Vector3.Cross(towardSun, shadowRight).normalized;
                // Тексельный снэп центра в sun-space — карта не дрожит при движении.
                float texel = ShadowAreaSize / Mathf.Max(1, ShadowMapResolution);
                Vector3 c = cameraPosition;
                float cx = Mathf.Round(Vector3.Dot(c, shadowRight) / texel) * texel;
                float cy = Mathf.Round(Vector3.Dot(c, shadowUp) / texel) * texel;
                float cz = Vector3.Dot(c, towardSun);
                shadowOrigin = shadowRight * cx + shadowUp * cy + towardSun * cz;
                shadowStrength = ShadowV4Strength;
            }
            properties.SetVector(CloudShadowOriginId, shadowOrigin);
            properties.SetVector(CloudShadowRightId, shadowRight);
            properties.SetVector(CloudShadowUpId, shadowUp);
            properties.SetVector(CloudShadowParamsId,
                new Vector4(ShadowAreaSize, 1f / Mathf.Max(1f, ShadowAreaSize), shadowStrength, ShadowMarchSteps));
        }

        internal struct SourceTextures
        {
            public Texture3D Noise;
            public Texture2D BlueNoise;
            public RenderTexture Local;
            public bool Displacement;
            public Vector3 Center;
            public float Size, Strength;

            public void Bind(MaterialPropertyBlock properties)
            {
                properties.SetTexture(CloudNoise3DId, Noise);
                properties.SetFloat(NoiseMaxLodId, Noise.mipmapCount - 1);
                if (BlueNoise != null)
                {
                    properties.SetTexture(BlueNoiseTexId, BlueNoise);
                    properties.SetVector(BlueNoiseTexelSizeId, new Vector4(1f / BlueNoise.width, 1f / BlueNoise.height,
                        BlueNoise.width, BlueNoise.height));
                }
                if (Local != null)
                {
                    properties.SetTexture(Displacement ? LocalDisplacementRTId : LocalDensityRTId, Local);
                    properties.SetVector(Displacement ? LocalDisplacementCenterId : LocalDensityCenterId, Center);
                    properties.SetFloat(Displacement ? LocalDisplacementSizeId : LocalDensitySizeId, Size);
                }
                properties.SetFloat(LocalDisplacementStrengthId, Local != null && Displacement ? Strength : 0f);
                properties.SetFloat(LocalDensityInfluenceId, Local != null && !Displacement ? Strength : 0f);
            }
        }

        internal SourceTextures CaptureSources(Material material, int frame)
        {
            if (_windFrame != frame)
            {
                _windFrame = frame;
                var wind = WindManager.Instance;
                Vector3 velocity = wind != null
                    ? wind.CurrentWindDirection.normalized * Mathf.Max(wind.CurrentWindSpeed, 0.1f) : Vector3.right;
                _windOffset += velocity * (WindSpeedMultiplier * 0.05f * Time.deltaTime);
            }
            var local = LocalDensityBuffer.Instance;
            var sources = new SourceTextures { Noise = CloudNoise3D, BlueNoise = BlueNoiseTexture };
            if (sources.Noise == null && OverrideMaterial != null && OverrideMaterial.HasProperty(CloudNoise3DId))
                sources.Noise = OverrideMaterial.GetTexture(CloudNoise3DId) as Texture3D;
            if (local != null)
            {
                var texture = local.GetDensityRT();
                sources.Local = texture != null && texture.IsCreated() ? texture : null;
                sources.Displacement = local.BufferMode == LocalDensityBuffer.Mode.Displacement;
                sources.Center = local.Center;
                sources.Size = local.Resolution * local.TexelSize;
                sources.Strength = sources.Displacement
                    ? (local.HasDisplacement ? DisplacementStrength : 0f) : LocalDensityInfluence;
            }
            if (!_loggedOnce)
            {
                _loggedOnce = true;
                if (sources.Local == null) Debug.LogWarning("[VolClouds] Local density buffer unavailable.");
            }
            material.SetKeyword(new LocalKeyword(material.shader, "_LOCALDENSITY_DISPLACEMENT"),
                sources.Noise != null && sources.Local != null && sources.Displacement);
            material.SetKeyword(new LocalKeyword(material.shader, "_BLUE_NOISE_ON"),
                sources.Noise != null && BlueNoiseDither && sources.BlueNoise != null);
            return sources;
        }

        protected override void Dispose(bool disposing)
        {
            if (!disposing) return;
            _pass?.ReleaseResources();
            _pass = null;
            CoreUtils.Destroy(_runtimeMaterial);
            _runtimeMaterial = null;
            _materialSource = null;
        }
    }

    internal sealed class VolumetricCloudsPass : ScriptableRenderPass
    {
        private enum Stage { Debug = 0, Color = 1, Composite = 2, Temporal = 3, Shadow = 4, CoverageBake = 5 }
        private static readonly ProfilingSampler[] StageSamplers =
        {
            new("VolumetricClouds_Debug"), new("VolumetricClouds_Raymarch"), new("VolumetricClouds_Composite"),
            new("VolumetricClouds_History"), new("VolumetricClouds_Shadow"), new("VolumetricClouds_CoverageBake")
        };
        private const int CoverageSize = 512;
        private const int HistoryIdleFrames = 64;
        private readonly Clouds _feature;
        private readonly Dictionary<Camera, CameraHistory> _histories = new();
        private readonly List<Camera> _expired = new();
        private RTHandle _coverage;
        private bool _coverageReady;

        private struct CameraSample
        {
            public int Frame, Width, Height, RebaseFrame;
            public bool HalfRes;
            public Vector3 Position, RebaseOffset;
            public Quaternion Rotation;
            public Matrix4x4 ViewProjection, Lens;
        }

        private sealed class CameraHistory
        {
            public readonly RTHandle[] Color = new RTHandle[2], Geometry = new RTHandle[2];
            public int WriteIndex;
            public CameraSample Last = new CameraSample { Frame = -1 };

            public bool CanReuse(in CameraSample current, float cutDistance) =>
                Last.Frame >= 0 && current.Frame == Last.Frame + 1 &&
                current.Width == Last.Width && current.Height == Last.Height && current.HalfRes == Last.HalfRes &&
                current.RebaseFrame == Last.RebaseFrame && current.RebaseOffset == Last.RebaseOffset &&
                (current.Position - Last.Position).sqrMagnitude <= cutDistance * cutDistance &&
                Quaternion.Angle(current.Rotation, Last.Rotation) < 45f && current.Lens == Last.Lens;

            public void EnsureSize(int width, int height)
            {
                bool changed = EnsureTarget(ref Color[0], width, height, GraphicsFormat.R16G16B16A16_SFloat,
                    FilterMode.Bilinear, TextureWrapMode.Clamp, "_CloudHistoryA");
                changed |= EnsureTarget(ref Color[1], width, height, GraphicsFormat.R16G16B16A16_SFloat,
                    FilterMode.Bilinear, TextureWrapMode.Clamp, "_CloudHistoryB");
                changed |= EnsureTarget(ref Geometry[0], width, height, GraphicsFormat.R16G16_SFloat,
                    FilterMode.Point, TextureWrapMode.Clamp, "_CloudGeometryA");
                changed |= EnsureTarget(ref Geometry[1], width, height, GraphicsFormat.R16G16_SFloat,
                    FilterMode.Point, TextureWrapMode.Clamp, "_CloudGeometryB");
                if (changed) Last.Frame = -1;
            }

            public void Release()
            {
                foreach (var handle in Color) handle?.Release();
                foreach (var handle in Geometry) handle?.Release();
            }
        }

        private static bool EnsureTarget(ref RTHandle handle, int width, int height, GraphicsFormat format,
            FilterMode filter, TextureWrapMode wrap, string name)
        {
            var previous = handle?.rt;
            if (previous != null && previous.IsCreated() && previous.width == width && previous.height == height)
                return false;
            handle?.Release();
            var target = new RenderTexture(new RenderTextureDescriptor(width, height, format, 0))
            { name = name, filterMode = filter, wrapMode = wrap, hideFlags = HideFlags.HideAndDontSave };
            target.Create();
            handle = RTHandles.Alloc(target, true);
            return true;
        }

        private void PruneHistories(int frame, bool temporal)
        {
            foreach (var entry in _histories)
                if (!temporal || entry.Key == null || frame - entry.Value.Last.Frame > HistoryIdleFrames || frame < entry.Value.Last.Frame)
                    _expired.Add(entry.Key);
            foreach (var camera in _expired)
            {
                _histories[camera].Release();
                _histories.Remove(camera);
            }
            _expired.Clear();
        }

        public void ReleaseResources()
        {
            PruneHistories(0, false);
            _coverage?.Release();
            _coverage = null;
            _coverageReady = false;
        }

        private struct FrameBindings
        {
            public CameraSample Camera;
            public Clouds.SourceTextures Sources;
            public Matrix4x4 ViewToWorld, InvProjection, PrevViewProjection;
            public Vector3 PrevPosition, SunDirection;
            public Vector4 CloudSize;
            public float PixelAngle, Blend, DepthSigma;
            public int Phase;
            public bool DepthAware;
        }

        private sealed class PassData
        {
            public readonly MaterialPropertyBlock Properties = new();
            public Material Material;
            public Stage StageIndex;
            public FrameBindings Frame;
            public Vector4 TargetSize;
            public TextureHandle Coverage, Shadow, Depth, Color, Geometry, PrevColor, PrevGeometry;
            public CameraHistory History;
            public VolumetricCloudsPass BakeOwner;

            private void Bind(int id, TextureHandle texture)
            {
                if (!texture.IsValid()) return;
                RTHandle handle = texture;
                if (handle.rt != null) Properties.SetTexture(id, handle.rt);
            }

            public void Draw(RasterGraphContext context)
            {
                Properties.SetVector(Clouds.CloudTargetSizeId, TargetSize);
                if (StageIndex != Stage.CoverageBake)
                {
                    Properties.SetVector(Clouds.CloudLowResSizeId, Frame.CloudSize);
                    Properties.SetMatrix(Clouds.ViewToWorldId, Frame.ViewToWorld);
                    Properties.SetMatrix(Clouds.InvProjectionId, Frame.InvProjection);
                    Properties.SetFloat(Clouds.HalfResId, Frame.Camera.HalfRes ? 1f : 0f);
                    Properties.SetFloat(Clouds.JitterPhaseId, Frame.Phase);
                    if (StageIndex == Stage.Color || StageIndex == Stage.Shadow || StageIndex == Stage.Debug)
                        Frame.Sources.Bind(Properties);
                    Bind(Clouds.CoverageMapId, Coverage);
                    Bind(Clouds.CloudShadowRTId, Shadow);
                    Bind(CameraDepthId, Depth);
                    Bind(Clouds.CloudRTId, Color);
                    Bind(Clouds.GeometryRTId, Geometry);
                    if (StageIndex == Stage.Temporal)
                    {
                        Bind(Clouds.CloudHistoryRTId, PrevColor);
                        Bind(Clouds.PrevGeometryRTId, PrevGeometry);
                        Properties.SetFloat(Clouds.TemporalBlendId, Frame.Blend);
                        Properties.SetMatrix(Clouds.PrevViewProjId, Frame.PrevViewProjection);
                        Properties.SetVector(Clouds.PrevCameraPositionId, Frame.PrevPosition);
                    }
                    if (StageIndex == Stage.Composite)
                    {
                        Properties.SetFloat(Clouds.DepthAwareUpscaleId, Frame.DepthAware ? 1f : 0f);
                        Properties.SetFloat(Clouds.DepthUpscaleSigmaId, Frame.DepthSigma);
                    }
                }
                context.cmd.DrawProcedural(Matrix4x4.identity, Material, (int)StageIndex, MeshTopology.Triangles, 3, 1, Properties);
                if (BakeOwner != null) BakeOwner._coverageReady = true;
                if (History != null)
                {
                    History.Last = Frame.Camera;
                    History.WriteIndex ^= 1;
                }
            }
        }

        private static readonly int CameraDepthId = Shader.PropertyToID("_CameraDepthTexture");

        public VolumetricCloudsPass(Clouds feature)
        {
            _feature = feature;
            renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
            profilingSampler = new ProfilingSampler("VolumetricClouds");
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        private IRasterRenderGraphBuilder AddPass(RenderGraph graph, Stage stage, Material material,
            Vector4 size, in FrameBindings frame, out PassData data)
        {
            var sampler = StageSamplers[(int)stage];
            var builder = graph.AddRasterRenderPass<PassData>(sampler.name, out data, sampler);
            data.Material = material; data.StageIndex = stage; data.TargetSize = size; data.Frame = frame;
            data.Coverage = data.Shadow = data.Depth = data.Color = data.Geometry = data.PrevColor = data.PrevGeometry = default;
            data.History = null; data.BakeOwner = null;
            data.Properties.Clear();
            if (stage == Stage.Color || stage == Stage.Shadow || stage == Stage.Debug)
                _feature.ApplyProperties(data.Properties, frame.Camera.Position, frame.PixelAngle,
                    frame.Camera.RebaseOffset, frame.SunDirection);
            builder.SetRenderFunc(static (PassData pass, RasterGraphContext context) => pass.Draw(context));
            return builder;
        }

        private static Vector4 Size(int width, int height) => new Vector4(width, height, 1f / width, 1f / height);

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var cameraData = frameData.Get<UniversalCameraData>();
#if UNITY_EDITOR
            // Облака закрывают мир при редактировании сцены: Scene view их не рисует,
            // пока комфорт-режим включён. На игру и билд не влияет.
            if (!Application.isPlaying && cameraData.cameraType == CameraType.SceneView && !Clouds.SceneViewCloudsEnabled)
                return;
#endif
            var resources = frameData.Get<UniversalResourceData>();
            var colorTarget = resources.activeColorTexture;
            if (!colorTarget.IsValid()) return;
            Material material = _feature.GetOrCreateMaterial();
            int frameNumber = Time.frameCount;
            var sources = material != null ? _feature.CaptureSources(material, frameNumber) : default;
            if (material == null || sources.Noise == null || material.passCount <= (int)Stage.CoverageBake)
            {
                PruneHistories(frameNumber, false);
                return;
            }

            var camera = cameraData.camera;
            var descriptor = cameraData.cameraTargetDescriptor;
            int width = Mathf.Max(1, descriptor.width), height = Mathf.Max(1, descriptor.height);
            bool debug = _feature.DebugDensityDirect;
            bool halfRes = _feature.HalfResRender && !debug;
            int cloudWidth = halfRes ? (width + 1) / 2 : width, cloudHeight = halfRes ? (height + 1) / 2 : height;
            var fullSize = Size(width, height);
            var depth = resources.cameraDepthTexture;
            var view = cameraData.GetViewMatrix();
            var viewToWorld = view.inverse;
            var projection = cameraData.GetProjectionMatrix();
            var gpuProjection = GL.GetGPUProjectionMatrix(projection, false);
            var sample = new CameraSample
            {
                Frame = frameNumber, Width = width, Height = height, HalfRes = halfRes,
                Position = viewToWorld.GetColumn(3), Rotation = camera.transform.rotation,
                ViewProjection = gpuProjection * view, Lens = camera.nonJitteredProjectionMatrix,
                RebaseFrame = GlobalMotionControlledRebaseSlice.CumulativeRebaseFrame,
                RebaseOffset = GlobalMotionControlledRebaseSlice.CumulativeRebaseOffset
            };
            var frame = new FrameBindings
            {
                Camera = sample, Sources = sources, ViewToWorld = viewToWorld, InvProjection = gpuProjection.inverse,
                PrevViewProjection = sample.ViewProjection, PrevPosition = sample.Position, Phase = -1,
                SunDirection = Clouds.GetSunDirection(), CloudSize = Size(cloudWidth, cloudHeight),
                PixelAngle = 2f / (Mathf.Max(Mathf.Abs(projection.m11), 1e-5f) * cloudHeight),
                DepthAware = halfRes && _feature.DepthAwareUpscale && depth.IsValid(), DepthSigma = _feature.DepthUpscaleSigma
            };

            bool temporal = !debug && _feature.TemporalReprojection && _feature.TemporalBlend > 0f;
            PruneHistories(frameNumber, temporal);
            if (EnsureTarget(ref _coverage, CoverageSize, CoverageSize, GraphicsFormat.R8_UNorm,
                FilterMode.Bilinear, TextureWrapMode.Repeat, "_CloudCoverageMap")) _coverageReady = false;
            var coverage = renderGraph.ImportTexture(_coverage);
            if (!_coverageReady)
            {
                using var bake = AddPass(renderGraph, Stage.CoverageBake, material,
                    Size(CoverageSize, CoverageSize), frame, out var data);
                bake.SetRenderAttachment(coverage, 0, AccessFlags.WriteAll);
                bake.AllowPassCulling(false);
                data.BakeOwner = this;
            }
            if (debug)
            {
                using var pass = AddPass(renderGraph, Stage.Debug, material, fullSize, frame, out var data);
                pass.SetRenderAttachment(colorTarget, 0, AccessFlags.ReadWrite);
                pass.UseTexture(data.Coverage = coverage, AccessFlags.Read);
                if (depth.IsValid()) pass.UseTexture(data.Depth = depth, AccessFlags.Read);
                return;
            }

            var cloudDesc = new TextureDesc(cloudWidth, cloudHeight)
            {
                name = halfRes ? "CloudRT_Half" : "CloudRT_Full", colorFormat = GraphicsFormat.R16G16B16A16_SFloat,
                filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
            };
            TextureHandle cloud = renderGraph.CreateTexture(cloudDesc);
            CameraHistory history = null;
            bool valid = false;
            TextureHandle geometry;
            if (temporal)
            {
                if (!_histories.TryGetValue(camera, out history)) _histories.Add(camera, history = new CameraHistory());
                history.EnsureSize(cloudWidth, cloudHeight);
                valid = history.CanReuse(sample, _feature.TemporalTeleportResetDistance);
                if (valid)
                {
                    // T-CLOUD54: джиттер стабильности статический. Покадровая
                    // фаза двигала луч и blue-noise даже при стоянке — облака
                    // «прыгали» каждым кадром, а история не успевала это скрыть.
                    frame.Blend = _feature.TemporalBlend;
                    frame.PrevViewProjection = history.Last.ViewProjection;
                    frame.PrevPosition = history.Last.Position;
                }
                geometry = renderGraph.ImportTexture(history.Geometry[history.WriteIndex]);
            }
            else
            {
                var geometryDesc = cloudDesc;
                geometryDesc.name = "_CloudGeometryRT"; geometryDesc.colorFormat = GraphicsFormat.R16G16_SFloat;
                geometryDesc.filterMode = FilterMode.Point;
                geometry = renderGraph.CreateTexture(geometryDesc);
            }

            TextureHandle shadow = default;
            if (_feature.ShadowsActive(frame.SunDirection))
            {
                int res = Mathf.Clamp(_feature.ShadowMapResolution, 256, 2048);
                shadow = renderGraph.CreateTexture(new TextureDesc(res, res)
                {
                    name = "CloudShadowRT", colorFormat = GraphicsFormat.R16_SFloat,
                    filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
                });
                using var pass = AddPass(renderGraph, Stage.Shadow, material, Size(res, res), frame, out var data);
                pass.SetRenderAttachment(shadow, 0, AccessFlags.WriteAll);
                pass.UseTexture(data.Coverage = coverage, AccessFlags.Read);
            }
            using (var pass = AddPass(renderGraph, Stage.Color, material, frame.CloudSize, frame, out var data))
            {
                pass.SetRenderAttachment(cloud, 0, AccessFlags.WriteAll);
                pass.SetRenderAttachment(geometry, 1, AccessFlags.WriteAll);
                pass.UseTexture(data.Coverage = coverage, AccessFlags.Read);
                if (depth.IsValid()) pass.UseTexture(data.Depth = depth, AccessFlags.Read);
                if (shadow.IsValid()) pass.UseTexture(data.Shadow = shadow, AccessFlags.Read);
            }

            TextureHandle compositeSource = cloud;
            if (history != null)
            {
                int write = history.WriteIndex, read = write ^ 1;
                compositeSource = renderGraph.ImportTexture(history.Color[write]);
                var prevColor = valid ? renderGraph.ImportTexture(history.Color[read]) : cloud;
                var prevGeometry = valid ? renderGraph.ImportTexture(history.Geometry[read]) : geometry;
                using var pass = AddPass(renderGraph, Stage.Temporal, material, frame.CloudSize, frame, out var data);
                pass.SetRenderAttachment(compositeSource, 0, AccessFlags.WriteAll);
                pass.UseTexture(data.Color = cloud, AccessFlags.Read);
                pass.UseTexture(data.Geometry = geometry, AccessFlags.Read);
                data.PrevColor = prevColor;
                data.PrevGeometry = prevGeometry;
                if (valid)
                {
                    pass.UseTexture(prevColor, AccessFlags.Read);
                    pass.UseTexture(prevGeometry, AccessFlags.Read);
                }
                data.History = history;
            }
            using (var pass = AddPass(renderGraph, Stage.Composite, material, fullSize, frame, out var data))
            {
                pass.SetRenderAttachment(colorTarget, 0, AccessFlags.ReadWrite);
                pass.UseTexture(data.Color = compositeSource, AccessFlags.Read);
                if (frame.DepthAware)
                {
                    pass.UseTexture(data.Geometry = geometry, AccessFlags.Read);
                    pass.UseTexture(data.Depth = depth, AccessFlags.Read);
                }
            }
        }
    }
}
