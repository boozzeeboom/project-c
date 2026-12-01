// VolumetricCloudsRenderFeature.cs — CLOUD_system 3.0 TUNING
// URP ScriptableRendererFeature (RenderGraph API).
// All tuning parameters exposed in inspector.
// Shader global-only uniforms set via Shader.SetGlobal* (NOT mat.Set*)
// to avoid material-slot shadowing issues.

using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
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
        [Tooltip("MIP по угловому footprint и статический джиттер. Покадровый шум отложен до temporal.")]
        public bool CloudStableV4 = true;
        [Tooltip("0 = mip 0 и центр шага, 1 = полный footprint LOD и статический джиттер.")]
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
        public bool TemporalReprojection = true;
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

        private Material _material;
        private RTHandle _cloudHistoryA, _cloudHistoryB;
        private VolumetricCloudsPass _pass;
        private int _historyIdx;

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
        private static readonly int TemporalBlendId     = Shader.PropertyToID("_TemporalBlend");
        private static readonly int LightingV4StrengthId = Shader.PropertyToID("_CloudLightingV4Strength");
        private static readonly int ShapeV4StrengthId = Shader.PropertyToID("_CloudShapeV4Strength");
        private static readonly int DetailV4StrengthId = Shader.PropertyToID("_CloudDetailV4Strength");
        private static readonly int StableV4StrengthId = Shader.PropertyToID("_CloudStableV4Strength");
        private static readonly int NoiseMaxLodId = Shader.PropertyToID("_CloudNoiseMaxLod");
        private static readonly int PixelAngleId = Shader.PropertyToID("_CloudPixelAngle");
        private static readonly int WindOffsetId        = Shader.PropertyToID("_WindOffset");
        private static readonly int SunDirectionId      = Shader.PropertyToID("_SunDirection");
        internal static readonly int BlueNoiseTexId      = Shader.PropertyToID("_BlueNoiseTex");
        internal static readonly int CloudHistoryRTId    = Shader.PropertyToID("_CloudHistoryRT");
        internal static readonly int PrevViewProjId      = Shader.PropertyToID("_PrevViewProj");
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

        private Matrix4x4 _prevViewProj = Matrix4x4.identity;
        // T-CLOUD48: история валидна только если прошлый кадр реально записал
        // history-RT (temporal был включён) и с тех пор не было ребейза/телепорта.
        private bool _historyValid;
        private Vector3 _lastHistoryCamPos;
        private Vector3 _lastRebaseOffset;
        private int _lastRebaseFrame = -1;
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
            if (_material != null && _material.shader != null) return _material;
            if (OverrideMaterial != null) { _material = OverrideMaterial; return _material; }
            Shader shader = _cloudsShader != null ? _cloudsShader : Shader.Find("Hidden/ProjectC/VolumetricClouds");
            if (shader == null) { Debug.LogError("[VolumetricClouds] Shader not found."); return null; }
            _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            return _material;
        }

        public override void Create()
        {
            _pass = new VolumetricCloudsPass();
            EnsureLayerDefaults();
            _historyValid = false;
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (renderingData.cameraData.cameraType == CameraType.Preview) return;
            Material mat = GetOrCreateMaterial();
            if (mat == null) return;

            Camera cam = renderingData.cameraData.camera;

            // T-CLOUD48: точки сброса истории. F8/F9/авторебейз меняют кумулятивный
            // сдвиг или номер фрейма — старая история ссылается на мир до сдвига.
            // Сброс ДО ApplyProperties: материал на этом кадре получит TemporalBlend=0.
            Vector3 rebaseOffset = GlobalMotionControlledRebaseSlice.CumulativeRebaseOffset;
            int rebaseFrame = GlobalMotionControlledRebaseSlice.CumulativeRebaseFrame;
            if (rebaseOffset != _lastRebaseOffset || rebaseFrame != _lastRebaseFrame)
            {
                _historyValid = false;
                _lastRebaseOffset = rebaseOffset;
                _lastRebaseFrame = rebaseFrame;
            }
            Vector3 camPos = cam.transform.position;
            if (_historyValid &&
                (camPos - _lastHistoryCamPos).sqrMagnitude > TemporalTeleportResetDistance * TemporalTeleportResetDistance)
            {
                _historyValid = false;
            }
            _lastHistoryCamPos = camPos;

            ApplyProperties(mat, cam, rebaseOffset);

            // History-RT того же размера, что cloudRT: при HalfResRender — 0.5 по обеим осям.
            int hw = Mathf.Max(1, cam.pixelWidth);
            int hh = Mathf.Max(1, cam.pixelHeight);
            if (HalfResRender) { hw = Mathf.Max(1, hw / 2); hh = Mathf.Max(1, hh / 2); }
            bool reallocated = EnsureHistoryRT(ref _cloudHistoryA, hw, hh, "_CloudHistoryA");
            reallocated |= EnsureHistoryRT(ref _cloudHistoryB, hw, hh, "_CloudHistoryB");
            // Свежесозданная текстура содержит мусор — историю нельзя использовать.
            if (reallocated) _historyValid = false;

            RTHandle readHandle = _historyIdx == 0 ? _cloudHistoryA : _cloudHistoryB;
            RTHandle writeHandle = _historyIdx == 0 ? _cloudHistoryB : _cloudHistoryA;
            _historyIdx ^= 1;

            _pass.Setup(mat, HalfResRender, TemporalReprojection,
                DebugDensityDirect, readHandle, writeHandle,
                ShadowsActive(GetSunDirection()), ShadowMapResolution);
            renderer.EnqueuePass(_pass);
        }

        private static Vector3 GetSunDirection()
        {
            return RenderSettings.sun != null ? RenderSettings.sun.transform.forward : new Vector3(0.3f, 0.7f, -0.6f).normalized;
        }

        private bool ShadowsActive(Vector3 sunDir)
        {
            // Тот же знак, что у light march: _SunDirection направлен к солнцу.
            return CloudShadowsV4 && ShadowV4Strength > 0f && sunDir.y > 0.02f;
        }

        /// <summary>true если RT был создан заново или перевыделен под новый размер.</summary>
        private static bool EnsureHistoryRT(ref RTHandle handle, int w, int h, string name)
        {
            if (handle != null && handle.rt != null && handle.rt.width == w && handle.rt.height == h) return false;
            handle?.Release();
            var rt = new RenderTexture(w, h, 0, RenderTextureFormat.ARGBHalf)
            { name = name, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            rt.Create();
            handle = RTHandles.Alloc(rt, true);
            return true;
        }

        private static readonly Vector4[] _boundsCache = new Vector4[4];
        private static readonly Vector4[] _dayTopCache = new Vector4[4];
        private static readonly Vector4[] _dayMidCache = new Vector4[4];
        private static readonly Vector4[] _dayBotCache = new Vector4[4];
        private static readonly Vector4[] _sunTopCache = new Vector4[4];
        private static readonly Vector4[] _sunMidCache = new Vector4[4];
        private static readonly Vector4[] _sunBotCache = new Vector4[4];

        private void ApplyProperties(Material mat, Camera camera, Vector3 rebaseOffset)
        {
            EnsureLayerDefaults();

            // ── Collect active layers ──
            CloudLayerDef[] layers = { Layer0, Layer1, Layer2, Layer3 };
            int count = Mathf.Clamp(ActiveLayerCount, 1, 4);
            // T-FO09T: инспектор хранит authored-высоты исходного мира, а камера
            // и raymarch работают в rebased world space. Не мутируем настройки
            // слоёв: переводим только runtime-копии границ.
            float globalBottom = float.MaxValue, globalTop = float.MinValue;
            for (int i = 0; i < count; i++)
            {
                var l = layers[i];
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

            mat.SetFloat(CloudBottomYId, globalBottom);
            mat.SetFloat(CloudTopYId, globalTop);
            mat.SetVector(CloudRebaseOffsetId, rebaseOffset);
            mat.SetInt(RaymarchStepsId, RaymarchSteps);
            mat.SetFloat(MaxRayDistanceId, MaxRayDistance);
            mat.SetFloat(HeightEdgeId, HeightEdgeSoftness);
            mat.SetFloat(CoverageScaleId, CoverageScale);

            mat.SetFloat(DepthFadeId, DepthFadeDistance);
            mat.SetInt(LayerNoiseMaskId, LayerNoiseMask);
            mat.SetFloat(DebugDensityScaleId, DebugDensityScale);
            mat.SetFloat(TemporalBlendId, (TemporalReprojection && _historyValid) ? TemporalBlend : 0f);
            mat.SetFloat(LightingV4StrengthId, CloudLightingV4 ? LightingV4Strength : 0f);
            mat.SetFloat(ShapeV4StrengthId, CloudShapeV4 ? ShapeV4Strength : 0f);
            mat.SetFloat(DetailV4StrengthId, CloudDetailV4 ? DetailV4Strength : 0f);
            mat.SetFloat(StableV4StrengthId, CloudStableV4 ? StableV4Strength : 0f);
            mat.SetFloat(DepthAwareUpscaleId, DepthAwareUpscale ? 1f : 0f);
            mat.SetFloat(DepthUpscaleSigmaId, DepthUpscaleSigma);
            mat.SetFloat(NoiseMaxLodId, CloudNoise3D != null ? Mathf.Log(CloudNoise3D.width, 2f) : 0f);
            // В half-res footprint одного raymarch-пикселя вдвое больше.
            float raymarchHeight = camera.pixelHeight * (HalfResRender && !DebugDensityDirect ? 0.5f : 1f);
            mat.SetFloat(PixelAngleId, 2f * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * 0.5f)
                / Mathf.Max(raymarchHeight, 1f));

            // Layer arrays
            mat.SetVectorArray(LayerBoundsId, _boundsCache);
            mat.SetVectorArray(LayerDayTopId, _dayTopCache);
            mat.SetVectorArray(LayerDayMidId, _dayMidCache);
            mat.SetVectorArray(LayerDayBotId, _dayBotCache);
            mat.SetVectorArray(LayerSunsetTopId, _sunTopCache);
            mat.SetVectorArray(LayerSunsetMidId, _sunMidCache);
            mat.SetVectorArray(LayerSunsetBotId, _sunBotCache);
            mat.SetInt(LayerCountId, count);
            mat.SetInt(DebugLayerMaskId, DebugLayerMask);

            Shader.SetGlobalFloat(NoiseTileSizeId, NoiseTileSize);
            Shader.SetGlobalFloat(LightAbsorptionId, LightAbsorption);
            Shader.SetGlobalFloat(CloudOpacityId, Opacity);
            Shader.SetGlobalFloat(CloudColorIntensityId, ColorIntensity);

            if (CloudNoise3D != null)
                mat.SetTexture(CloudNoise3DId, CloudNoise3D);

            // Phase 2.2: LocalDensityBuffer → shader (via mat.Set* — now in Properties)
            var ld = LocalDensityBuffer.Instance;
            if (ld != null)
            {
                var rt = ld.GetDensityRT();
                if (rt != null)
                {
                    bool isDisp = ld.BufferMode == LocalDensityBuffer.Mode.Displacement;

                    if (isDisp)
                    {
                        mat.SetTexture(LocalDisplacementRTId, rt);
                        mat.SetVector(LocalDisplacementCenterId, ld.Center);
                        mat.SetFloat(LocalDisplacementSizeId, ld.Resolution * ld.TexelSize);
                        mat.SetFloat(LocalDisplacementStrengthId, DisplacementStrength);
                    }
                    else
                    {
                        mat.SetTexture(LocalDensityRTId, rt);
                        mat.SetVector(LocalDensityCenterId, ld.Center);
                        mat.SetFloat(LocalDensitySizeId, ld.Resolution * ld.TexelSize);
                        mat.SetFloat(LocalDensityInfluenceId, LocalDensityInfluence);
                    }

                    // Keyword via LocalKeyword (local multi_compile)
                    if (mat.shader != null)
                    {
                        var kwDisp = new LocalKeyword(mat.shader, "_LOCALDENSITY_DISPLACEMENT");
                        mat.SetKeyword(kwDisp, isDisp);
                    }

                    if (!_loggedOnce)
                    {
                        _loggedOnce = true;
                    }
                }
                else if (!_loggedOnce)
                {
                    _loggedOnce = true;
                    Debug.LogWarning("[VolClouds] LocalDensity RT is NULL!");
                }
            }
            else if (!_loggedOnce)
            {
                _loggedOnce = true;
                Debug.LogWarning("[VolClouds] LocalDensityBuffer.Instance is NULL!");
            }

            Vector3 windDir = Vector3.right; float windSpeed = 1f;
            if (WindManager.Instance != null)
            { windDir = WindManager.Instance.CurrentWindDirection.normalized; windSpeed = Mathf.Max(WindManager.Instance.CurrentWindSpeed, 0.1f); }
            float windMult = WindSpeedMultiplier * 0.05f;
            Vector4 windOffset;
            if (OverrideMaterial != null)
                windOffset = (Vector4)(windDir * windSpeed * Time.time * windMult);
            else
            { windOffset = mat.GetVector(WindOffsetId); windOffset += (Vector4)(windDir * windSpeed * Time.deltaTime * windMult); }
            mat.SetVector(WindOffsetId, windOffset);

            Vector3 sunDir = GetSunDirection();
            mat.SetVector(SunDirectionId, sunDir);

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
                Vector3 c = camera.transform.position;
                float cx = Mathf.Round(Vector3.Dot(c, shadowRight) / texel) * texel;
                float cy = Mathf.Round(Vector3.Dot(c, shadowUp) / texel) * texel;
                float cz = Vector3.Dot(c, towardSun);
                shadowOrigin = shadowRight * cx + shadowUp * cy + towardSun * cz;
                shadowStrength = ShadowV4Strength;
            }
            mat.SetVector(CloudShadowOriginId, shadowOrigin);
            mat.SetVector(CloudShadowRightId, shadowRight);
            mat.SetVector(CloudShadowUpId, shadowUp);
            mat.SetVector(CloudShadowParamsId,
                new Vector4(ShadowAreaSize, 1f / Mathf.Max(1f, ShadowAreaSize), shadowStrength, ShadowMarchSteps));

            if (BlueNoiseTexture != null) mat.SetTexture(BlueNoiseTexId, BlueNoiseTexture);
            if (mat.shader != null)
            { var kw = new LocalKeyword(mat.shader, "_BLUE_NOISE_ON"); mat.SetKeyword(kw, BlueNoiseDither && BlueNoiseTexture != null); }

            Matrix4x4 proj = GL.GetGPUProjectionMatrix(camera.projectionMatrix, false);
            Matrix4x4 view = camera.worldToCameraMatrix;
            if (_historyValid) mat.SetMatrix(PrevViewProjId, _prevViewProj);
            _prevViewProj = proj * view;
            // Текущий кадр пишет history → следующий может её использовать.
            _historyValid = TemporalReprojection && TemporalBlend > 0f;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_material != null) { Object.DestroyImmediate(_material); _material = null; }
                if (_cloudHistoryA != null) { _cloudHistoryA.Release(); _cloudHistoryA = null; }
                if (_cloudHistoryB != null) { _cloudHistoryB.Release(); _cloudHistoryB = null; }
            }
        }
    }

    internal sealed class VolumetricCloudsPass : ScriptableRenderPass
    {
        private const string PassName = "VolumetricClouds";
        private Material _material;
        private bool _halfRes, _temporal, _debugDirect;
        private bool _shadows;
        private int _shadowResolution;
        private RTHandle _historyRead, _historyWrite;

        private class PassData
        {
            public Material Material;
            public TextureHandle CloudRT, HistoryRead, ShadowRT;
            public Vector4 TargetSize, LowResSize;
            public Matrix4x4 ViewToWorld, InvProjection;
        }

        public VolumetricCloudsPass()
        {
            renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
            profilingSampler = new ProfilingSampler(PassName);
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public void Setup(Material material, bool halfRes, bool temporal,
            bool debugDirect, RTHandle historyRead, RTHandle historyWrite,
            bool shadows, int shadowResolution)
        {
            _material = material; _halfRes = halfRes; _temporal = temporal;
            _debugDirect = debugDirect;
            _historyRead = historyRead; _historyWrite = historyWrite;
            _shadows = shadows; _shadowResolution = shadowResolution;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (_material == null) return;
            var resourceData = frameData.Get<UniversalResourceData>();
            var colorTarget = resourceData.activeColorTexture;
            if (!colorTarget.IsValid()) return;
            var cameraData = frameData.Get<UniversalCameraData>();
            var cam = cameraData.camera;
            Matrix4x4 viewToWorld = cam.cameraToWorldMatrix;
            Matrix4x4 invProj = GL.GetGPUProjectionMatrix(cam.projectionMatrix, false).inverse;

            // DEBUG: Pass 0 (B&W) straight to camera
            if (_debugDirect)
            {
                int cw = Mathf.Max(1, cam.pixelWidth), ch = Mathf.Max(1, cam.pixelHeight);
                Vector4 fs = new Vector4(cw, ch, 1f / cw, 1f / ch);
                using (var builder = renderGraph.AddRasterRenderPass<PassData>("VolumetricClouds_Debug", out var d, profilingSampler))
                {
                    d.Material = _material; d.TargetSize = fs; d.ViewToWorld = viewToWorld; d.InvProjection = invProj;
                    builder.SetRenderAttachment(colorTarget, 0, AccessFlags.ReadWrite);
                    builder.AllowPassCulling(false); builder.AllowGlobalStateModification(true);
                    builder.SetRenderFunc(static (PassData p, RasterGraphContext ctx) =>
                    {
                        ctx.cmd.SetGlobalVector(VolumetricCloudsRenderFeature.CloudTargetSizeId, p.TargetSize);
                        ctx.cmd.SetGlobalMatrix(VolumetricCloudsRenderFeature.ViewToWorldId, p.ViewToWorld);
                        ctx.cmd.SetGlobalMatrix(VolumetricCloudsRenderFeature.InvProjectionId, p.InvProjection);
                        ctx.cmd.DrawProcedural(Matrix4x4.identity, p.Material, 0, MeshTopology.Triangles, 3, 1);
                    });
                }
                return;
            }

            // T-CLOUD47: raymarch в отдельную full/half-res текстуру,
            // затем полноразмерный depth-aware composite.
            // T-CLOUD48: между ними temporal reprojection с clamp-фильтром истории.
            int fullW = Mathf.Max(1, cam.pixelWidth), fullH = Mathf.Max(1, cam.pixelHeight);
            float renderScale = _halfRes ? 0.5f : 1f;
            int cloudW = Mathf.Max(1, Mathf.RoundToInt(fullW * renderScale));
            int cloudH = Mathf.Max(1, Mathf.RoundToInt(fullH * renderScale));
            Vector4 fullSize = new Vector4(fullW, fullH, 1f / fullW, 1f / fullH);
            Vector4 cloudSize = new Vector4(cloudW, cloudH, 1f / cloudW, 1f / cloudH);
            var depthTarget = resourceData.cameraDepthTexture;

            var cloudDesc = new TextureDesc(cloudW, cloudH)
            {
                name = _halfRes ? "CloudRT_Half" : "CloudRT_Full",
                colorFormat = GraphicsFormat.R16G16B16A16_SFloat,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                clearBuffer = true,
                clearColor = Color.clear
            };
            TextureHandle cloudRT = renderGraph.CreateTexture(cloudDesc);

            // T-CLOUD49: sun-space карта пропускания до raymarch — облачные
            // тени и лучи. R16F, пересчёт каждый кадр, истории нет (FO-safe).
            TextureHandle shadowRT = TextureHandle.nullHandle;
            if (_shadows)
            {
                int res = Mathf.Clamp(_shadowResolution, 256, 2048);
                var shadowDesc = new TextureDesc(res, res)
                {
                    name = "CloudShadowRT",
                    colorFormat = GraphicsFormat.R16_SFloat,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    clearBuffer = true,
                    clearColor = Color.white
                };
                shadowRT = renderGraph.CreateTexture(shadowDesc);
                using (var builder = renderGraph.AddRasterRenderPass<PassData>("VolumetricClouds_Shadow", out var sd, profilingSampler))
                {
                    sd.Material = _material;
                    sd.TargetSize = new Vector4(res, res, 1f / res, 1f / res);
                    builder.SetRenderAttachment(shadowRT, 0, AccessFlags.Write);
                    builder.AllowPassCulling(false); builder.AllowGlobalStateModification(true);
                    builder.SetRenderFunc(static (PassData p, RasterGraphContext ctx) =>
                    {
                        ctx.cmd.SetGlobalVector(VolumetricCloudsRenderFeature.CloudTargetSizeId, p.TargetSize);
                        ctx.cmd.DrawProcedural(Matrix4x4.identity, p.Material, 4, MeshTopology.Triangles, 3, 1);
                    });
                }
            }

            using (var builder = renderGraph.AddRasterRenderPass<PassData>("VolumetricClouds_Raymarch", out var pd, profilingSampler))
            {
                pd.Material = _material; pd.TargetSize = cloudSize; pd.ViewToWorld = viewToWorld; pd.InvProjection = invProj;
                pd.ShadowRT = shadowRT;
                builder.SetRenderAttachment(cloudRT, 0, AccessFlags.Write);
                if (depthTarget.IsValid()) builder.UseTexture(depthTarget, AccessFlags.Read);
                if (shadowRT.IsValid()) builder.UseTexture(shadowRT, AccessFlags.Read);
                builder.AllowPassCulling(false); builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (PassData p, RasterGraphContext ctx) =>
                {
                    ctx.cmd.SetGlobalVector(VolumetricCloudsRenderFeature.CloudTargetSizeId, p.TargetSize);
                    ctx.cmd.SetGlobalMatrix(VolumetricCloudsRenderFeature.ViewToWorldId, p.ViewToWorld);
                    ctx.cmd.SetGlobalMatrix(VolumetricCloudsRenderFeature.InvProjectionId, p.InvProjection);
                    if (p.ShadowRT.IsValid())
                        ctx.cmd.SetGlobalTexture(VolumetricCloudsRenderFeature.CloudShadowRTId, p.ShadowRT);
                    ctx.cmd.DrawProcedural(Matrix4x4.identity, p.Material, 1, MeshTopology.Triangles, 3, 1);
                });
            }

            // T-CLOUD48: temporal history — читает cloudRT и прошлую историю,
            // пишет новую (ping-pong RTHandle, импортированные в граф).
            // Composite ниже читает именно historyWrite.
            TextureHandle compositeSource = cloudRT;
            if (_temporal && _historyRead != null && _historyWrite != null)
            {
                TextureHandle historyRead = renderGraph.ImportTexture(_historyRead);
                TextureHandle historyWrite = renderGraph.ImportTexture(_historyWrite);
                compositeSource = historyWrite;
                using (var builder = renderGraph.AddRasterRenderPass<PassData>("VolumetricClouds_History", out var hd, profilingSampler))
                {
                    hd.Material = _material; hd.CloudRT = cloudRT;
                    hd.HistoryRead = historyRead;
                    hd.TargetSize = cloudSize;
                    builder.UseTexture(cloudRT, AccessFlags.Read);
                    builder.UseTexture(historyRead, AccessFlags.Read);
                    builder.SetRenderAttachment(historyWrite, 0, AccessFlags.Write);
                    if (depthTarget.IsValid()) builder.UseTexture(depthTarget, AccessFlags.Read);
                    builder.AllowPassCulling(false); builder.AllowGlobalStateModification(true);
                    builder.SetRenderFunc(static (PassData p, RasterGraphContext ctx) =>
                    {
                        ctx.cmd.SetGlobalTexture(VolumetricCloudsRenderFeature.CloudRTId, p.CloudRT);
                        ctx.cmd.SetGlobalTexture(VolumetricCloudsRenderFeature.CloudHistoryRTId, p.HistoryRead);
                        ctx.cmd.SetGlobalVector(VolumetricCloudsRenderFeature.CloudTargetSizeId, p.TargetSize);
                        ctx.cmd.DrawProcedural(Matrix4x4.identity, p.Material, 3, MeshTopology.Triangles, 3, 1);
                    });
                }
            }

            using (var builder = renderGraph.AddRasterRenderPass<PassData>("VolumetricClouds_Composite", out var pd, profilingSampler))
            {
                pd.Material = _material; pd.CloudRT = compositeSource;
                pd.TargetSize = fullSize; pd.LowResSize = cloudSize;
                builder.SetRenderAttachment(colorTarget, 0, AccessFlags.ReadWrite);
                builder.UseTexture(compositeSource, AccessFlags.Read);
                if (depthTarget.IsValid()) builder.UseTexture(depthTarget, AccessFlags.Read);
                builder.AllowPassCulling(false); builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (PassData p, RasterGraphContext ctx) =>
                {
                    ctx.cmd.SetGlobalTexture(VolumetricCloudsRenderFeature.CloudRTId, p.CloudRT);
                    ctx.cmd.SetGlobalVector(VolumetricCloudsRenderFeature.CloudTargetSizeId, p.TargetSize);
                    ctx.cmd.SetGlobalVector(VolumetricCloudsRenderFeature.CloudLowResSizeId, p.LowResSize);
                    ctx.cmd.DrawProcedural(Matrix4x4.identity, p.Material, 2, MeshTopology.Triangles, 3, 1);
                });
            }
        }
    }
}
