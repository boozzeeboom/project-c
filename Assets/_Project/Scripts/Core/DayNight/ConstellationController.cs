// Project C: Day/Night — T-CONST01
// ConstellationController: ночное небо на куполе вокруг камеры.
//
// Что изменилось относительно старой версии:
//   - один меш на все звёзды и один меш на все линии (было 100+ LineRenderer);
//   - радиус купола адаптируется к camera.farClipPlane (старый 900 000 был за дальней плоскостью);
//   - звёзды рисуются шейдером (круглые, с температурой цвета и мерцанием), а не квадратами;
//   - линии созвездий появляются только при навыке social_stargazer;
//   - появление линий анимировано «прорисовкой» + бегущим бликом.
//
// Купол всегда стоит в позиции камеры и не участвует в Floating Origin:
// мировые координаты не кэшируются, купол — DontDestroyOnLoad.

using System;
using System.Collections.Generic;
using ProjectC.Skills;
using ProjectC.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectC.Core
{
    [DisallowMultipleComponent]
    public class ConstellationController : MonoBehaviour
    {
        [Header("Data")]
        public ConstellationData constellationData;

        [Header("Materials")]
        [Tooltip("Материал звёзд (шейдер Project C/Stars/Stars). Если пуст — создаётся из Shader.Find.")]
        public Material starMaterial;

        [Tooltip("Материал линий созвездий (шейдер Project C/Stars/ConstellationLines).")]
        public Material constellationLineMaterial;

        [Header("Sky Dome")]
        [Tooltip("Радиус купола как доля camera.farClipPlane. Купол обязан быть ближе дальней плоскости.")]
        [Range(0.4f, 0.95f)]
        public float skyDomeRadiusFactor = 0.85f;

        [Tooltip("Страховочный радиус, если у камеры нет валидного farClipPlane.")]
        [Min(10f)]
        public float fallbackSkyDomeRadius = 5000f;

        [Tooltip("Скорость вращения неба. 1 = полный оборот за 24 игровых часа.")]
        [Min(0f)]
        public float rotationSpeedMultiplier = 1f;

        [Tooltip("Смещение начального угла неба, градусы.")]
        public float rotationOffsetDegrees = 0f;

        [Tooltip("Наклон оси вращения неба, градусы. 0 — звёзды кружат вокруг вертикали; 25-45 — восход/закат созвездий.")]
        [Range(0f, 80f)]
        public float skyTiltDegrees = 0f;

        [Header("Stars")]
        [Tooltip("Базовый угловой размер звезды, градусы (диаметр).")]
        [Range(0.02f, 2f)]
        public float baseStarAngularSizeDeg = 0.18f;

        [Tooltip("Добавка углового размера за единицу звёздной величины.")]
        [Range(0f, 0.5f)]
        public float starSizePerMagnitudeDeg = 0.075f;

        [Range(0f, 1f)]
        public float twinkleAmount = 0.32f;

        [Min(0f)]
        public float twinkleSpeed = 2.1f;

        [Tooltip("Ниже этой высоты звёзды гаснут (градусы над горизонтом).")]
        [Range(-12f, 12f)]
        public float horizonCutDegrees = -1.5f;

        [Tooltip("Ширина полосы затухания у горизонта, градусы.")]
        [Range(0.5f, 30f)]
        public float horizonFadeDegrees = 7f;

        [Header("Constellations")]
        [Tooltip("Навык, открывающий линии созвездий.")]
        public string stargazerSkillId = "social_stargazer";

        [Tooltip("Если выключено — линии видны всем (отладочный режим).")]
        public bool requireStargazerSkill = true;

        [Tooltip("Отладочный показ линий без навыка.")]
        public bool showConstellationLines = false;

        [Tooltip("Угловая ширина линий созвездий, градусы.")]
        [Range(0.01f, 0.5f)]
        public float lineAngularWidthDeg = 0.075f;

        [Tooltip("Длительность анимации появления линий, секунды.")]
        [Range(0.5f, 12f)]
        public float revealDurationSeconds = 3.2f;

        [Tooltip("Длительность исчезновения линий, секунды.")]
        [Range(0.1f, 4f)]
        public float hideDurationSeconds = 0.8f;

        [Header("Day/Night")]
        [Tooltip("Игнорировать время суток (отладка).")]
        public bool forceFullVisibility = false;

        [Range(0f, 24f)] public float nightStartHour = 21f;
        [Range(0f, 24f)] public float nightEndHour = 5f;
        [Range(0f, 6f)] public float twilightDurationHours = 1.5f;

        [Tooltip("Скорость сглаживания перехода видимости звёзд.")]
        [Min(0.1f)]
        public float visibilityLerpSpeed = 4f;

        [Header("Debug")]
        public bool showDebugGizmos = false;
        public bool logBuildStats = false;

        // ======================== Runtime state ========================

        public sealed class ConstellationView
        {
            public ConstellationData.Constellation Data;
            public string DisplayName;
            public Vector3 LocalCenterDirection;
            public float LookRadiusDegrees;
            public int StarCount;
        }

        public event Action<bool> OnStargazerSightChanged;

        public bool IsInitialized => _isInitialized;
        public bool StargazerActive => _stargazerActive;
        public float SkyVisibility => _starVisibility;
        public float LineReveal => _reveal;
        public IReadOnlyList<ConstellationView> Constellations => _views;

        private GameObject _skyDomeObject;
        private GameObject _lineObject;
        private MeshFilter _starMeshFilter;
        private MeshRenderer _starMeshRenderer;
        private MeshFilter _lineMeshFilter;
        private MeshRenderer _lineMeshRenderer;

        private Mesh _starMesh;
        private Mesh _lineMesh;
        private Material _runtimeStarMaterial;
        private Material _runtimeLineMaterial;

        private readonly List<ConstellationView> _views = new List<ConstellationView>();

        private Camera _camera;
        private float _currentRadius = -1f;
        private float _serverTimeOfDay = 12f;
        private float _starVisibility;
        private float _externalVisibility;
        private float _externalVisibilityTimestamp = -1000f;
        private float _reveal;
        private float _revealSpeedSeconds = 3.2f;
        private bool _stargazerActive;
        private bool _isInitialized;
        private bool _dataErrorLogged;

        private SkillsClientState _skills;

        private const float EARTH_ROTATION_DEGREES_PER_GAME_HOUR = 15f;

        private static readonly int VisibilityId = Shader.PropertyToID("_Visibility");
        private static readonly int HorizonCutYId = Shader.PropertyToID("_HorizonCutY");
        private static readonly int HorizonFadeYId = Shader.PropertyToID("_HorizonFadeY");
        private static readonly int TwinkleAmountId = Shader.PropertyToID("_TwinkleAmount");
        private static readonly int TwinkleSpeedId = Shader.PropertyToID("_TwinkleSpeed");
        private static readonly int RevealId = Shader.PropertyToID("_Reveal");

        // ======================== Lifecycle ========================

        private void Awake()
        {
            // Купол переживает загрузку WorldScene_*; позицию каждый кадр задаёт камера.
            DontDestroyOnLoad(gameObject);
        }

        private void OnEnable()
        {
            SubscribeServerTime();
            Initialize();
        }

        private void Start()
        {
            SubscribeServerTime();
            Initialize();
        }

        private void OnDisable()
        {
            UnsubscribeServerTime();
        }

        private void OnDestroy()
        {
            UnsubscribeServerTime();
            UnsubscribeSkills();
            Cleanup();
        }

        private void SubscribeServerTime()
        {
            if (ServerWeatherController.Instance == null) return;
            ServerWeatherController.Instance.OnTimeOfDayChanged -= OnServerTimeChanged;
            ServerWeatherController.Instance.OnTimeOfDayChanged += OnServerTimeChanged;
            SetServerTimeOfDay(ServerWeatherController.Instance.TimeOfDay);
        }

        private void UnsubscribeServerTime()
        {
            if (ServerWeatherController.Instance == null) return;
            ServerWeatherController.Instance.OnTimeOfDayChanged -= OnServerTimeChanged;
        }

        private void OnServerTimeChanged(float time)
        {
            SetServerTimeOfDay(time);
        }

        // ======================== Initialization ========================

        private void Initialize()
        {
            if (_isInitialized) return;

            if (constellationData == null || constellationData.constellations == null)
            {
                if (!_dataErrorLogged)
                {
                    Debug.LogError("[ConstellationController] ConstellationData не назначена — небо не построено.");
                    _dataErrorLogged = true;
                }
                return;
            }

            _dataErrorLogged = false;
            BuildConstellationViews();
            CreateDomeObjects();
            _starMesh = BuildStarMesh();
            _lineMesh = BuildLineMesh();
            _starMeshFilter.sharedMesh = _starMesh;
            _lineMeshFilter.sharedMesh = _lineMesh;
            SetupMaterials();

            _starVisibility = forceFullVisibility ? 1f : CalculateStarVisibility(CurrentTimeOfDay);
            _stargazerActive = false;
            _reveal = 0f;
            _revealSpeedSeconds = revealDurationSeconds;
            EnsureSkillsSubscription();
            ApplyMaterialState();
            UpdateRendererStates();

            _isInitialized = true;

            if (logBuildStats || Debug.isDebugBuild)
            {
                Debug.Log($"[ConstellationController] Купол построен: звёзд {GetTotalStarCount()}, " +
                          $"созвездий {_views.Count}, линий {(_lineMesh != null ? _lineMesh.vertexCount / 4 : 0)}.");
            }
        }

        private void CreateDomeObjects()
        {
            _skyDomeObject = new GameObject("SkyDome_Stars");
            _skyDomeObject.layer = LayerMask.NameToLayer("Ignore Raycast");
            DontDestroyOnLoad(_skyDomeObject);

            _starMeshFilter = _skyDomeObject.AddComponent<MeshFilter>();
            _starMeshRenderer = _skyDomeObject.AddComponent<MeshRenderer>();
            ConfigureRenderer(_starMeshRenderer, 32767);

            _lineObject = new GameObject("SkyDome_ConstellationLines");
            _lineObject.layer = _skyDomeObject.layer;
            _lineObject.transform.SetParent(_skyDomeObject.transform, false);

            _lineMeshFilter = _lineObject.AddComponent<MeshFilter>();
            _lineMeshRenderer = _lineObject.AddComponent<MeshRenderer>();
            ConfigureRenderer(_lineMeshRenderer, 32766);
            _lineMeshRenderer.enabled = false;
        }

        private static void ConfigureRenderer(MeshRenderer renderer, int sortingOrder)
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.sortingOrder = sortingOrder;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }

        private void SetupMaterials()
        {
            if (starMaterial != null)
            {
                _runtimeStarMaterial = new Material(starMaterial) { name = "SkyDomeStars (Runtime)" };
            }
            else
            {
                Shader starShader = Shader.Find("Project C/Stars/Stars");
                if (starShader != null)
                    _runtimeStarMaterial = new Material(starShader) { name = "SkyDomeStars (Runtime)" };
            }

            if (_runtimeStarMaterial != null)
            {
                _runtimeStarMaterial.renderQueue = 3000;
                _starMeshRenderer.sharedMaterial = _runtimeStarMaterial;
            }
            else
            {
                Debug.LogError("[ConstellationController] Не найден шейдер звёзд Project C/Stars/Stars.");
            }

            if (constellationLineMaterial != null)
            {
                _runtimeLineMaterial = new Material(constellationLineMaterial) { name = "ConstellationLines (Runtime)" };
            }
            else
            {
                Shader lineShader = Shader.Find("Project C/Stars/ConstellationLines");
                if (lineShader == null) lineShader = Shader.Find("Sprites/Default");
                if (lineShader != null)
                    _runtimeLineMaterial = new Material(lineShader) { name = "ConstellationLines (Runtime)" };
            }

            if (_runtimeLineMaterial != null)
            {
                _runtimeLineMaterial.renderQueue = 3001;
                _lineMeshRenderer.sharedMaterial = _runtimeLineMaterial;
            }
            else
            {
                Debug.LogError("[ConstellationController] Не найден шейдер линий созвездий.");
            }
        }

        // ======================== Per-frame ========================

        private void Update()
        {
            Initialize();
            if (!_isInitialized) return;

            EnsureSkillsSubscription();

            Camera cam = ResolveCamera();
            if (cam == null) return;

            UpdateVisibility();
            UpdateReveal();
            ApplyMaterialState();
            UpdateRendererStates();
        }

        private void LateUpdate()
        {
            // Купол следует за камерой после её движения — иначе на скорости виден параллакс неба.
            if (!_isInitialized) return;
            Camera cam = ResolveCamera();
            if (cam != null)
                UpdateSkyDomeTransform(cam);
        }

        private Camera ResolveCamera()
        {
            if (_camera != null && _camera.isActiveAndEnabled) return _camera;

            _camera = Camera.main;
            if (_camera != null) return _camera;

            Camera[] cameras = Camera.allCameras;
            for (int i = 0; i < cameras.Length; i++)
            {
                Camera c = cameras[i];
                if (c != null && c.isActiveAndEnabled && c.cameraType == CameraType.Game)
                {
                    _camera = c;
                    break;
                }
            }
            return _camera;
        }

        private void UpdateSkyDomeTransform(Camera cam)
        {
            if (_skyDomeObject == null) return;

            _skyDomeObject.transform.position = cam.transform.position;

            float far = cam.farClipPlane;
            float radius = far > 0.01f ? far * skyDomeRadiusFactor : fallbackSkyDomeRadius;
            radius = Mathf.Clamp(radius, 5f, 500000f);

            if (_currentRadius < 0f || Mathf.Abs(radius - _currentRadius) > _currentRadius * 0.01f)
            {
                _currentRadius = radius;
                _skyDomeObject.transform.localScale = Vector3.one * radius;
            }

            float angle = rotationOffsetDegrees + CurrentTimeOfDay * EARTH_ROTATION_DEGREES_PER_GAME_HOUR * rotationSpeedMultiplier;
            Vector3 axis = skyTiltDegrees > 0.01f
                ? Quaternion.Euler(skyTiltDegrees, 0f, 0f) * Vector3.up
                : Vector3.up;
            _skyDomeObject.transform.rotation = Quaternion.AngleAxis(angle, axis.normalized);
        }

        private float CurrentTimeOfDay
        {
            get
            {
                if (ServerWeatherController.Instance != null)
                    return ServerWeatherController.Instance.TimeOfDay;
                return _serverTimeOfDay;
            }
        }

        private void UpdateVisibility()
        {
            float target;
            if (forceFullVisibility)
            {
                target = 1f;
            }
            else if (Time.time - _externalVisibilityTimestamp <= 0.5f)
            {
                // DayNightController уже посчитал видимость по фазе дня (учитывает погоду/фазу).
                target = _externalVisibility;
            }
            else
            {
                target = CalculateStarVisibility(CurrentTimeOfDay);
            }

            _starVisibility = Mathf.MoveTowards(_starVisibility, target, Time.deltaTime * visibilityLerpSpeed);
        }

        private void UpdateReveal()
        {
            float target = _stargazerActive ? 1f : 0f;
            if (Mathf.Approximately(_reveal, target)) return;

            float speed = 1f / Mathf.Max(0.05f, _revealSpeedSeconds);
            _reveal = Mathf.MoveTowards(_reveal, target, Time.deltaTime * speed);
        }

        private void ApplyMaterialState()
        {
            float cutY = Mathf.Sin(horizonCutDegrees * Mathf.Deg2Rad);
            float fadeTopY = Mathf.Sin((horizonCutDegrees + horizonFadeDegrees) * Mathf.Deg2Rad);
            float fadeY = Mathf.Max(0.0001f, fadeTopY - cutY);

            if (_runtimeStarMaterial != null)
            {
                _runtimeStarMaterial.SetFloat(VisibilityId, _starVisibility);
                _runtimeStarMaterial.SetFloat(HorizonCutYId, cutY);
                _runtimeStarMaterial.SetFloat(HorizonFadeYId, fadeY);
                _runtimeStarMaterial.SetFloat(TwinkleAmountId, twinkleAmount);
                _runtimeStarMaterial.SetFloat(TwinkleSpeedId, twinkleSpeed);
            }

            if (_runtimeLineMaterial != null)
            {
                _runtimeLineMaterial.SetFloat(VisibilityId, _starVisibility);
                _runtimeLineMaterial.SetFloat(HorizonCutYId, cutY);
                _runtimeLineMaterial.SetFloat(HorizonFadeYId, fadeY);
                _runtimeLineMaterial.SetFloat(RevealId, _reveal);
            }
        }

        private void UpdateRendererStates()
        {
            if (_starMeshRenderer != null)
                _starMeshRenderer.enabled = _starVisibility > 0.01f;

            if (_lineMeshRenderer != null)
                _lineMeshRenderer.enabled = _starVisibility > 0.01f && _reveal > 0.001f;
        }

        // ======================== Skills ========================

        private void EnsureSkillsSubscription()
        {
            SkillsClientState instance = SkillsClientState.Instance;
            if (instance != _skills)
            {
                UnsubscribeSkills();
                _skills = instance;
                if (_skills != null)
                    _skills.OnSkillsUpdated += OnSkillsUpdated;
            }

            bool learned = !requireStargazerSkill
                           || showConstellationLines
                           || (_skills != null && _skills.CurrentSkills.Contains(stargazerSkillId))
                           // T-SOC-50: любой навык с effect constellation_sight тоже открывает линии.
                           || ProjectC.Skills.SocialSkillService.GetLocalProfile().HasConstellationSight;
            SetStargazerActive(learned);
        }

        private void UnsubscribeSkills()
        {
            if (_skills != null)
                _skills.OnSkillsUpdated -= OnSkillsUpdated;
            _skills = null;
        }

        private void OnSkillsUpdated(HashSet<string> learnedSkills)
        {
            EnsureSkillsSubscription();
        }

        private void SetStargazerActive(bool active)
        {
            if (_stargazerActive == active) return;

            _stargazerActive = active;
            _revealSpeedSeconds = active ? revealDurationSeconds : hideDurationSeconds;
            OnStargazerSightChanged?.Invoke(active);
        }

        // ======================== Public API ========================

        /// <summary>Время суток от сервера (0..24).</summary>
        public void SetServerTimeOfDay(float time)
        {
            _serverTimeOfDay = Mathf.Repeat(time, 24f);
        }

        /// <summary>Видимость звезд 0..1 из DayNightController (с учётом фазы/погоды).</summary>
        public void SetStarVisibilityFactor(float visibility)
        {
            _externalVisibility = Mathf.Clamp01(visibility);
            _externalVisibilityTimestamp = Time.time;
        }

        /// <summary>Ручной расчёт видимости по времени суток (Editor-тест / отладка).</summary>
        public void SetStarVisibility(float timeOfDay)
        {
            SetServerTimeOfDay(timeOfDay);
            _externalVisibilityTimestamp = -1000f;
            _starVisibility = CalculateStarVisibility(_serverTimeOfDay);
        }

        /// <summary>Отладочно показать/скрыть линии без навыка.</summary>
        public void SetConstellationLinesVisible(bool visible)
        {
            showConstellationLines = visible;
            EnsureSkillsSubscription();
        }

        /// <summary>Совместимость со старым API: ширина в мировых единицах старого купола.</summary>
        public void SetConstellationLineWidth(float width)
        {
            lineAngularWidthDeg = Mathf.Clamp(width * 0.00007f, 0.01f, 0.5f);
            if (_isInitialized)
                RebuildLineMesh();
        }

        public void RebuildSkyDome()
        {
            Cleanup();
            Initialize();
        }

        public void RebuildLineMesh()
        {
            if (!_isInitialized) return;

            Mesh old = _lineMesh;
            _lineMesh = BuildLineMesh();
            if (_lineMeshFilter != null)
                _lineMeshFilter.sharedMesh = _lineMesh;
            DestroyRuntimeAsset(old);
        }

        /// <summary>Созвездие в центре взгляда (только при активном «Звёздочёте»).</summary>
        public bool TryGetLookedAtConstellation(Camera cam, out ConstellationView view, out float focus01, float paddingDeg = 4f)
        {
            view = null;
            focus01 = 0f;

            if (!_stargazerActive || !_isInitialized || _skyDomeObject == null || _views.Count == 0)
                return false;
            if (_starVisibility < 0.08f || cam == null)
                return false;

            Vector3 forward = cam.transform.forward;
            float bestAngle = float.MaxValue;

            for (int i = 0; i < _views.Count; i++)
            {
                ConstellationView candidate = _views[i];
                Vector3 dir = GetWorldDirection(candidate.LocalCenterDirection);
                if (dir.y < -0.04f) continue;

                float angle = Vector3.Angle(forward, dir);
                float limit = Mathf.Max(candidate.LookRadiusDegrees, paddingDeg);
                if (angle > limit) continue;

                if (angle < bestAngle)
                {
                    bestAngle = angle;
                    view = candidate;
                }
            }

            if (view == null) return false;

            float limitForFocus = Mathf.Max(view.LookRadiusDegrees, paddingDeg);
            focus01 = 1f - Mathf.Clamp01(bestAngle / Mathf.Max(1f, limitForFocus));
            return true;
        }

        public bool TryGetLookedAtConstellation(out ConstellationView view, float paddingDeg = 4f)
        {
            return TryGetLookedAtConstellation(ResolveCamera(), out view, out _, paddingDeg);
        }

        public float GetBearingDegrees(ConstellationView view)
        {
            if (view == null) return 0f;
            return WorldNorth.GetHeadingDegrees(GetWorldDirection(view.LocalCenterDirection));
        }

        public float GetAltitudeDegrees(ConstellationView view)
        {
            if (view == null) return 0f;
            Vector3 dir = GetWorldDirection(view.LocalCenterDirection);
            return Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg;
        }

        private Vector3 GetWorldDirection(Vector3 localDirection)
        {
            if (_skyDomeObject == null) return localDirection.normalized;
            return (_skyDomeObject.transform.rotation * localDirection).normalized;
        }

        // ======================== Mesh building ========================

        private void BuildConstellationViews()
        {
            _views.Clear();
            if (constellationData == null || constellationData.constellations == null) return;

            foreach (ConstellationData.Constellation c in constellationData.constellations)
            {
                if (c == null || c.stars == null || c.stars.Length == 0) continue;
                if (c.linePairs == null || c.linePairs.Length < 2) continue;
                if (string.IsNullOrEmpty(c.constellationName) || c.constellationName.StartsWith("Background")) continue;

                Vector3 sum = Vector3.zero;
                int validStars = 0;
                for (int i = 0; i < c.stars.Length; i++)
                {
                    if (c.stars[i] == null) continue;
                    Vector3 dir = SphericalToDirection(c.stars[i].sphericalPosition.x, c.stars[i].sphericalPosition.y);
                    if (!IsFinite(dir)) continue;
                    sum += dir;
                    validStars++;
                }
                if (validStars == 0) continue;

                Vector3 center = sum.sqrMagnitude > 0.0001f ? sum.normalized : Vector3.up;
                float maxAngle = 0f;
                for (int i = 0; i < c.stars.Length; i++)
                {
                    if (c.stars[i] == null) continue;
                    Vector3 dir = SphericalToDirection(c.stars[i].sphericalPosition.x, c.stars[i].sphericalPosition.y);
                    if (!IsFinite(dir)) continue;
                    maxAngle = Mathf.Max(maxAngle, Vector3.Angle(center, dir));
                }

                _views.Add(new ConstellationView
                {
                    Data = c,
                    DisplayName = constellationData.GetDisplayName(c),
                    LocalCenterDirection = center,
                    LookRadiusDegrees = Mathf.Clamp(Mathf.Max(c.lookRadiusDegrees, maxAngle * 0.72f), 4f, 22f),
                    StarCount = validStars,
                });
            }
        }

        private Mesh BuildStarMesh()
        {
            List<Vector3> vertices = new List<Vector3>(GetTotalStarCount() * 4);
            List<Color> colors = new List<Color>(GetTotalStarCount() * 4);
            List<Vector2> uvs = new List<Vector2>(GetTotalStarCount() * 4);
            List<Vector2> uvs2 = new List<Vector2>(GetTotalStarCount() * 4);
            List<int> indices = new List<int>(GetTotalStarCount() * 6);

            int starIndex = 0;
            foreach (ConstellationData.Constellation constellation in constellationData.constellations)
            {
                if (constellation == null || constellation.stars == null) continue;

                foreach (ConstellationData.Star star in constellation.stars)
                {
                    if (star == null) continue;

                    Vector3 dir = SphericalToDirection(star.sphericalPosition.x, star.sphericalPosition.y);
                    if (!IsFinite(dir)) continue;

                    float angularSize = baseStarAngularSizeDeg +
                                        Mathf.Max(0f, 2f - star.magnitude) * starSizePerMagnitudeDeg;
                    float half = Mathf.Max(0.0002f, Mathf.Tan(angularSize * 0.5f * Mathf.Deg2Rad));

                    Vector3 right = Vector3.Cross(Vector3.up, dir);
                    if (right.sqrMagnitude < 0.0001f)
                        right = Vector3.Cross(Vector3.forward, dir);
                    right.Normalize();
                    Vector3 up = Vector3.Cross(dir, right).normalized;

                    Vector3 center = dir;
                    int baseIndex = vertices.Count;

                    vertices.Add(center - right * half - up * half);
                    vertices.Add(center + right * half - up * half);
                    vertices.Add(center + right * half + up * half);
                    vertices.Add(center - right * half + up * half);

                    uvs.Add(new Vector2(-1f, -1f));
                    uvs.Add(new Vector2(1f, -1f));
                    uvs.Add(new Vector2(1f, 1f));
                    uvs.Add(new Vector2(-1f, 1f));

                    float seed = Hash01(starIndex);
                    Vector2 seedAndMag = new Vector2(seed, Mathf.Clamp01(star.magnitude / 6f));
                    uvs2.Add(seedAndMag);
                    uvs2.Add(seedAndMag);
                    uvs2.Add(seedAndMag);
                    uvs2.Add(seedAndMag);

                    Color tint = TemperatureToColor(star.temperature);
                    float brightness = Mathf.Clamp(1.08f - (star.magnitude - 0.1f) * 0.115f, 0.22f, 1f);
                    Color vertexColor = new Color(
                        Mathf.Clamp01(tint.r * (0.75f + brightness * 0.35f)),
                        Mathf.Clamp01(tint.g * (0.75f + brightness * 0.35f)),
                        Mathf.Clamp01(tint.b * (0.75f + brightness * 0.35f)),
                        Mathf.Clamp01(0.55f + brightness * 0.45f));

                    colors.Add(vertexColor);
                    colors.Add(vertexColor);
                    colors.Add(vertexColor);
                    colors.Add(vertexColor);

                    indices.Add(baseIndex + 0);
                    indices.Add(baseIndex + 1);
                    indices.Add(baseIndex + 2);
                    indices.Add(baseIndex + 0);
                    indices.Add(baseIndex + 2);
                    indices.Add(baseIndex + 3);

                    starIndex++;
                }
            }

            Mesh mesh = new Mesh { name = "SkyDomeStars" };
            if (vertices.Count > 65000)
                mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uvs);
            mesh.SetUVs(1, uvs2);
            mesh.SetIndices(indices, MeshTopology.Triangles, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2.1f);
            mesh.UploadMeshData(false);
            return mesh;
        }

        private Mesh BuildLineMesh()
        {
            List<Vector3> vertices = new List<Vector3>(256);
            List<Color> colors = new List<Color>(256);
            List<Vector2> uvs = new List<Vector2>(256);
            List<Vector2> uvs2 = new List<Vector2>(256);
            List<int> indices = new List<int>(384);

            int lineConstellationCount = 0;
            foreach (ConstellationData.Constellation c in constellationData.constellations)
                if (HasLineSegments(c)) lineConstellationCount++;

            if (lineConstellationCount == 0)
                return new Mesh { name = "SkyDomeConstellationLinesEmpty" };

            float halfWidth = Mathf.Max(0.00002f, Mathf.Tan(lineAngularWidthDeg * 0.5f * Mathf.Deg2Rad) * 1.02f);
            float constellationSpan = 0.92f / lineConstellationCount;
            int lineIndex = 0;

            foreach (ConstellationData.Constellation constellation in constellationData.constellations)
            {
                if (!HasLineSegments(constellation)) continue;

                int segmentCount = constellation.linePairs.Length / 2;
                float constellationStart = lineIndex * constellationSpan;
                float constellationEnd = Mathf.Min(1f, constellationStart + constellationSpan * 1.35f);
                Color lineColor = ResolveLineColor(constellation, lineIndex, segmentCount);

                for (int s = 0; s < segmentCount; s++)
                {
                    int starA = constellation.linePairs[s * 2];
                    int starB = constellation.linePairs[s * 2 + 1];
                    if (starA < 0 || starB < 0 || starA >= constellation.stars.Length || starB >= constellation.stars.Length)
                        continue;

                    ConstellationData.Star a = constellation.stars[starA];
                    ConstellationData.Star b = constellation.stars[starB];
                    if (a == null || b == null) continue;

                    Vector3 dirA = SphericalToDirection(a.sphericalPosition.x, a.sphericalPosition.y);
                    Vector3 dirB = SphericalToDirection(b.sphericalPosition.x, b.sphericalPosition.y);
                    if (!IsFinite(dirA) || !IsFinite(dirB)) continue;

                    Vector3 pA = dirA * 1.002f;
                    Vector3 pB = dirB * 1.002f;
                    Vector3 seg = pB - pA;
                    if (seg.sqrMagnitude < 0.000001f) continue;

                    Vector3 mid = (pA + pB).normalized;
                    Vector3 side = Vector3.Cross(seg, mid);
                    if (side.sqrMagnitude < 0.000001f)
                        side = Vector3.Cross(seg, Vector3.up);
                    side = side.normalized * halfWidth;

                    int baseIndex = vertices.Count;
                    vertices.Add(pA + side);
                    vertices.Add(pA - side);
                    vertices.Add(pB - side);
                    vertices.Add(pB + side);

                    uvs.Add(new Vector2(0f, 0f));
                    uvs.Add(new Vector2(0f, 1f));
                    uvs.Add(new Vector2(1f, 1f));
                    uvs.Add(new Vector2(1f, 0f));

                    float segStart = constellationStart +
                                     (constellationEnd - constellationStart) * (s / (float)segmentCount);
                    float segEnd = constellationStart +
                                   (constellationEnd - constellationStart) * ((s + 1f) / segmentCount);
                    Vector2 reveal = new Vector2(Mathf.Clamp01(segStart), Mathf.Clamp01(segEnd));
                    uvs2.Add(reveal);
                    uvs2.Add(reveal);
                    uvs2.Add(reveal);
                    uvs2.Add(reveal);

                    colors.Add(lineColor);
                    colors.Add(lineColor);
                    colors.Add(lineColor);
                    colors.Add(lineColor);

                    indices.Add(baseIndex + 0);
                    indices.Add(baseIndex + 1);
                    indices.Add(baseIndex + 2);
                    indices.Add(baseIndex + 0);
                    indices.Add(baseIndex + 2);
                    indices.Add(baseIndex + 3);
                }

                lineIndex++;
            }

            Mesh mesh = new Mesh { name = "SkyDomeConstellationLines" };
            if (vertices.Count > 65000)
                mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uvs);
            mesh.SetUVs(1, uvs2);
            mesh.SetIndices(indices, MeshTopology.Triangles, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2.1f);
            mesh.UploadMeshData(false);
            return mesh;
        }

        private static bool HasLineSegments(ConstellationData.Constellation c)
        {
            return c != null && c.stars != null && c.stars.Length > 0 &&
                   c.linePairs != null && c.linePairs.Length >= 2;
        }

        private static Color ResolveLineColor(ConstellationData.Constellation c, int index, int segmentCount)
        {
            Color color;
            if (c.lineColor.a > 0.01f)
            {
                color = c.lineColor;
            }
            else
            {
                float hue = Mathf.Repeat(0.52f + index * 0.037f, 1f);
                color = Color.HSVToRGB(hue, 0.34f, 1f);
                color.a = 0.58f;
            }

            // Чем больше созвездие, тем плотнее линии; alpha слегка варьируется, чтобы небо не выглядело «сеткой».
            color.a *= Mathf.Clamp(1.08f - segmentCount * 0.012f, 0.62f, 1f);
            return color;
        }

        // ======================== Cleanup ========================

        private void Cleanup()
        {
            if (_skyDomeObject != null)
            {
                DestroyRuntimeAsset(_skyDomeObject);
                _skyDomeObject = null;
            }

            _lineObject = null;
            _starMeshFilter = null;
            _starMeshRenderer = null;
            _lineMeshFilter = null;
            _lineMeshRenderer = null;

            DestroyRuntimeAsset(_starMesh);
            DestroyRuntimeAsset(_lineMesh);
            DestroyRuntimeAsset(_runtimeStarMaterial);
            DestroyRuntimeAsset(_runtimeLineMaterial);
            _starMesh = null;
            _lineMesh = null;
            _runtimeStarMaterial = null;
            _runtimeLineMaterial = null;

            _views.Clear();
            _isInitialized = false;
            _currentRadius = -1f;
        }

        private static void DestroyRuntimeAsset(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying)
                Destroy(obj);
            else
                DestroyImmediate(obj);
        }

        // ======================== Helpers ========================

        private int GetTotalStarCount()
        {
            if (constellationData == null || constellationData.constellations == null) return 0;

            int count = 0;
            foreach (ConstellationData.Constellation c in constellationData.constellations)
                if (c != null && c.stars != null) count += c.stars.Length;
            return count;
        }

        private float CalculateStarVisibility(float timeOfDay)
        {
            float t = Mathf.Repeat(timeOfDay, 24f);
            float twilight = Mathf.Max(0.01f, twilightDurationHours);

            if (t >= nightStartHour || t < nightEndHour)
                return 1f;

            if (t >= nightStartHour - twilight && t < nightStartHour)
            {
                float elapsed = t - (nightStartHour - twilight);
                return Mathf.InverseLerp(0f, twilight, elapsed) * 0.72f;
            }

            if (t >= nightEndHour && t < nightEndHour + twilight)
            {
                float elapsed = t - nightEndHour;
                return 1f - Mathf.InverseLerp(0f, twilight, elapsed);
            }

            return 0f;
        }

        private static Vector3 SphericalToDirection(float azimuthDeg, float altitudeDeg)
        {
            float az = azimuthDeg * Mathf.Deg2Rad;
            float alt = Mathf.Clamp(altitudeDeg, -89.9f, 89.9f) * Mathf.Deg2Rad;
            float cosAlt = Mathf.Cos(alt);
            return new Vector3(
                cosAlt * Mathf.Cos(az),
                Mathf.Sin(alt),
                cosAlt * Mathf.Sin(az)).normalized;
        }

        private static bool IsFinite(Vector3 v)
        {
            return !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsNaN(v.z) &&
                   !float.IsInfinity(v.x) && !float.IsInfinity(v.y) && !float.IsInfinity(v.z);
        }

        private static float Hash01(int value)
        {
            float x = Mathf.Sin(value * 12.9898f + 78.233f) * 43758.5453f;
            return x - Mathf.Floor(x);
        }

        /// <summary>Приближение цвета чёрного тела (Tanner Helland), затем лёгкая десатурация к белому.</summary>
        private static Color TemperatureToColor(float kelvin)
        {
            if (kelvin < 1000f) return Color.white;

            float temp = Mathf.Clamp(kelvin, 1000f, 40000f) / 100f;
            float r, g, b;

            if (temp <= 66f)
            {
                r = 255f;
                g = 99.4708025861f * Mathf.Log(temp) - 161.1195681661f;
                b = temp <= 19f ? 0f : 138.5177312231f * Mathf.Log(temp - 10f) - 305.0447927307f;
            }
            else
            {
                r = 329.698727446f * Mathf.Pow(temp - 60f, -0.1332047592f);
                g = 288.1221695283f * Mathf.Pow(temp - 60f, -0.0755148492f);
                b = 255f;
            }

            Color color = new Color(
                Mathf.Clamp01(r / 255f),
                Mathf.Clamp01(g / 255f),
                Mathf.Clamp01(b / 255f));
            return Color.Lerp(color, Color.white, 0.22f);
        }

        private void OnDrawGizmosSelected()
        {
            if (!showDebugGizmos) return;

            Camera cam = Camera.main;
            Vector3 center = cam != null ? cam.transform.position : transform.position;
            float radius = cam != null && cam.farClipPlane > 0.01f
                ? cam.farClipPlane * skyDomeRadiusFactor
                : fallbackSkyDomeRadius;

            Gizmos.color = new Color(0.5f, 0.7f, 1f, 0.65f);
            Gizmos.DrawWireSphere(center, radius);
        }
    }
}
