// Project C: Day/Night — T-MOON01
// MoonController: луна на небе, привязанная к календарю и фазе.
//
// Модель:
//   - солнце задаёт положение на небе (та же дуга, что у DayNightController);
//   - луна = направление на солнце, повёрнутое на угол фазы вокруг оси суточного вращения;
//   - фаза берётся из TotalGameDays календаря, а не из отдельного таймера;
//   - фаза 0 = новолуние (луна у солнца), 0.5 = полнолуние (ровно напротив);
//   - шейдер получает направление на солнце и сам рисует терминатор,
//     поэтому вид фазы совпадает с положением луны на небе.
//
// Расстояние до луны — доля camera.farClipPlane (как у купола звёзд):
// старая дистанция 400 000 была за дальней плоскостью камеры (30 000–120 000)
// и луна не попадала в кадр. Угловой размер при этом сохраняется.
//
// rev.2: камера больше не кэшируется навсегда. В Bootstrap есть меню-камера
// (far=1000), которая живёт до спавна игрока; старый код «прилипал» к ней и
// продолжал ставить луну относительно неё, пока игровая камера смотрела из
// другой точки. Отсюда были и гигантский диск, и пропадание при взгляде вверх.

using UnityEngine;

namespace ProjectC.Core
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(1000)]
    public class MoonController : MonoBehaviour
    {
        [Header("Sky Placement")]
        [Tooltip("Доля camera.farClipPlane, на которой стоит луна. 0.85 — как у купола звёзд: сфера всегда ближе дальней плоскости.")]
        [Range(0.4f, 0.95f)]
        public float moonDistanceFactor = 0.85f;

        [Tooltip("Страховочное расстояние, если у камеры нет валидного farClipPlane.")]
        [Min(10f)]
        public float fallbackMoonDistance = 5000f;

        [Tooltip("Видимый угловой диаметр луны в градусах. 2.86° сохраняет прежний размер (20 000 при радиусе 400 000).")]
        [Min(0.01f)]
        public float moonAngularDiameterDegrees = 2.86f;

        [Header("Celestial Path")]
        [Tooltip("Рысканье солнечной дуги. Должно совпадать с DayNightController (там жёстко -30°).")]
        public float skyYawDegrees = -30f;

        [Header("Calendar & Phase")]
        [Tooltip("Длительность полного лунного цикла в игровых днях.")]
        [Min(1f)]
        public float lunarCycleGameDays = 29.5f;

        [Tooltip("Фаза луны в начале календаря: 0 = новолуние, 0.5 = полнолуние. 0.5 даёт полную луну в ночь с первого дня.")]
        [Range(0f, 1f)]
        public float moonPhaseAtCalendarEpoch = 0.5f;

        [Header("Light")]
        [Tooltip("Максимальная интенсивность лунного света в полнолуние в зените.")]
        [Min(0f)]
        public float moonLightIntensity = 0.4f;

        [Header("Visibility")]
        [Tooltip("Отладочный флаг: показывать луну даже днём и под горизонтом.")]
        public bool forceVisible = false;

        [Header("References")]
        public Light moonLight;
        public MeshRenderer moonMeshRenderer;
        public Material moonMaterial;

        private static readonly int SunDirectionId = Shader.PropertyToID("_SunDirection");
        private static readonly int MoonPhaseId = Shader.PropertyToID("_MoonPhase");
        private static readonly int LitFractionId = Shader.PropertyToID("_LitFraction");
        private static readonly int MoonVisibilityId = Shader.PropertyToID("_MoonVisibility");

        private MaterialPropertyBlock _propertyBlock;
        private Camera _camera;
        private ServerWeatherController _weather;
        private float _nextWeatherSearchTime;

        private float _moonPhase;
        private float _illuminatedFraction;
        private float _moonAltitudeDegrees;
        private float _moonAzimuthDegrees;
        private Vector3 _moonDirection = Vector3.up;
        private Vector3 _sunDirection = Vector3.up;
        private bool _phaseAllowsMoon = true;
        private float _phaseIntensityMultiplier = 1f;

        /// <summary>Фаза 0..1: 0 — новолуние, 0.25 — первая четверть, 0.5 — полнолуние, 0.75 — последняя четверть.</summary>
        public float MoonPhaseNormalized => _moonPhase;
        /// <summary>Возраст луны в игровых днях от новолуния.</summary>
        public float MoonAgeDays => _moonPhase * lunarCycleGameDays;
        /// <summary>Доля освещённого диска (0 — новолуние, 1 — полнолуние).</summary>
        public float IlluminatedFraction => _illuminatedFraction;
        public float MoonAltitudeDegrees => _moonAltitudeDegrees;
        public float MoonAzimuthDegrees => _moonAzimuthDegrees;
        public Vector3 MoonDirection => _moonDirection;
        public Vector3 SunDirection => _sunDirection;
        public bool IsAboveHorizon => _moonDirection.y > 0f;
        public bool PhaseAllowsMoon => _phaseAllowsMoon;

        public string MoonPhaseName
        {
            get
            {
                float p = _moonPhase;
                if (p < 0.0625f || p >= 0.9375f) return "Новолуние";
                if (p < 0.1875f) return "Молодая луна";
                if (p < 0.3125f) return "Первая четверть";
                if (p < 0.4375f) return "Прибывающая луна";
                if (p < 0.5625f) return "Полнолуние";
                if (p < 0.6875f) return "Убывающая луна";
                if (p < 0.8125f) return "Последняя четверть";
                return "Старая луна";
            }
        }

        private void Awake()
        {
            _propertyBlock = new MaterialPropertyBlock();
            if (moonMeshRenderer == null) moonMeshRenderer = GetComponent<MeshRenderer>();
            if (moonLight == null) moonLight = GetComponent<Light>();
        }

        private void Start()
        {
            if (moonMeshRenderer != null && moonMaterial != null)
            {
                moonMeshRenderer.sharedMaterial = moonMaterial;
            }

            Refresh();
        }

        private void LateUpdate()
        {
            Refresh();
        }

        /// <summary>
        /// Вызывается DayNightController: разрешает/запрещает луну в текущей фазе суток
        /// и передаёт множитель интенсивности из TimeOfDayPhase.
        /// </summary>
        public void SetPhaseMoonState(bool visible, float intensityMultiplier)
        {
            _phaseAllowsMoon = visible;
            _phaseIntensityMultiplier = Mathf.Max(0f, intensityMultiplier);
        }

        [ContextMenu("Force Refresh")]
        private void ForceRefresh()
        {
            Refresh();
        }

        [ContextMenu("Log Moon State")]
        private void LogMoonState()
        {
            Camera cam = ResolveCamera();
            Debug.Log($"[Moon] phase={_moonPhase:F3} ({MoonPhaseName}) alt={_moonAltitudeDegrees:F1}° az={_moonAzimuthDegrees:F1}° " +
                      $"lit={_illuminatedFraction:F2} above={IsAboveHorizon} phaseAllowed={_phaseAllowsMoon} force={forceVisible} " +
                      $"cam={(cam != null ? cam.name : "null")} far={(cam != null ? cam.farClipPlane : 0f):F0} " +
                      $"camPitch={(cam != null ? cam.transform.eulerAngles.x : 0f):F1} " +
                      $"renderer={(moonMeshRenderer != null && moonMeshRenderer.enabled)} scale={transform.localScale.x:F0} pos={transform.position}");
        }

        private void Refresh()
        {
            ApplyDayPhaseState();

            float timeOfDay = GetTimeOfDay();
            float totalDays = GetTotalGameDays();

            _moonPhase = Mathf.Repeat(totalDays / lunarCycleGameDays + moonPhaseAtCalendarEpoch, 1f);
            _sunDirection = ComputeSunDirection(timeOfDay, skyYawDegrees);

            // Ось суточного вращения неба: та же, вокруг которой солнце идёт от восхода к закату.
            Vector3 dailyAxis = Quaternion.Euler(0f, skyYawDegrees, 0f) * Vector3.right;
            _moonDirection = (Quaternion.AngleAxis(-_moonPhase * 360f, dailyAxis) * _sunDirection).normalized;

            // Угол между луной и солнцем равен фазовому углу, поэтому доля диска
            // считается геометрически и совпадает с тем, что нарисует шейдер.
            _illuminatedFraction = Mathf.Clamp01((1f - Vector3.Dot(_moonDirection, _sunDirection)) * 0.5f);
            _moonAltitudeDegrees = Mathf.Asin(Mathf.Clamp(_moonDirection.y, -1f, 1f)) * Mathf.Rad2Deg;
            _moonAzimuthDegrees = Mathf.Repeat(Mathf.Atan2(_moonDirection.x, _moonDirection.z) * Mathf.Rad2Deg, 360f);

            float darkness = ComputeDarkness(_sunDirection);
            float horizonVisibility = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.02f, 0.12f, _moonDirection.y));
            float visibility = forceVisible
                ? 1f
                : (_phaseAllowsMoon ? darkness * horizonVisibility : 0f);

            UpdateTransform(visibility);
            UpdateLight(visibility, horizonVisibility, darkness);
            UpdateMaterial(visibility);
        }

        /// <summary>
        /// Луна сама читает флаги текущей фазы суток. Это не требует ссылки на сценовый
        /// MoonController из DayNightProfile.asset (такая ссылка невозможна).
        /// </summary>
        private void ApplyDayPhaseState()
        {
            DayNightController dayNight = DayNightController.Instance;
            if (dayNight == null)
            {
                _phaseAllowsMoon = true;
                _phaseIntensityMultiplier = 1f;
                return;
            }

            if (dayNight.profile != null && !dayNight.profile.enableMoon)
            {
                _phaseAllowsMoon = false;
                _phaseIntensityMultiplier = 0f;
                return;
            }

            TimeOfDayPhase phase = dayNight.CurrentPhase;
            if (phase != null)
            {
                _phaseAllowsMoon = phase.moonVisible;
                _phaseIntensityMultiplier = Mathf.Max(0f, phase.moonIntensityMultiplier);
            }
        }

        private void UpdateTransform(float visibility)
        {
            Camera cam = ResolveCamera();
            Vector3 observer = cam != null ? cam.transform.position : Vector3.zero;
            float far = cam != null ? cam.farClipPlane : 0f;
            float distance = far > 0.01f ? far * moonDistanceFactor : fallbackMoonDistance;
            distance = Mathf.Clamp(distance, 10f, 500000f);

            transform.position = observer + _moonDirection * distance;

            // Сфера Unit Sphere имеет диаметр 1, поэтому масштаб = диаметр в метрах.
            float diameter = 2f * distance * Mathf.Tan(moonAngularDiameterDegrees * Mathf.Deg2Rad * 0.5f);
            transform.localScale = Vector3.one * Mathf.Max(0.01f, diameter);

            Vector3 forward = -_moonDirection;
            Vector3 up = Mathf.Abs(Vector3.Dot(forward, Vector3.up)) > 0.99f ? Vector3.forward : Vector3.up;
            transform.rotation = Quaternion.LookRotation(forward, up);

            // Renderer включён, пока луна видна хоть немного: по нему её находит
            // MoonSkyRenderFeature (AfterRenderingPostProcessing). Плавное
            // появление у горизонта делает _MoonVisibility в шейдере.
            if (moonMeshRenderer != null)
            {
                moonMeshRenderer.enabled = visibility > 0.01f;
            }
        }

        private void UpdateLight(float visibility, float horizonVisibility, float darkness)
        {
            if (moonLight == null) return;

            float intensity = moonLightIntensity
                * _phaseIntensityMultiplier
                * darkness
                * horizonVisibility
                * _illuminatedFraction;

            moonLight.enabled = visibility > 0.01f && intensity > 0.001f;
            moonLight.intensity = intensity;
            moonLight.transform.position = transform.position;

            Vector3 forward = -_moonDirection;
            Vector3 up = Mathf.Abs(Vector3.Dot(forward, Vector3.up)) > 0.99f ? Vector3.forward : Vector3.up;
            moonLight.transform.rotation = Quaternion.LookRotation(forward, up);
        }

        private void UpdateMaterial(float visibility)
        {
            if (moonMeshRenderer == null) return;

            if (_propertyBlock == null) _propertyBlock = new MaterialPropertyBlock();
            _propertyBlock.SetVector(SunDirectionId, new Vector4(_sunDirection.x, _sunDirection.y, _sunDirection.z, 0f));
            _propertyBlock.SetFloat(MoonPhaseId, _moonPhase);
            _propertyBlock.SetFloat(LitFractionId, _illuminatedFraction);
            _propertyBlock.SetFloat(MoonVisibilityId, Mathf.Clamp01(visibility));
            moonMeshRenderer.SetPropertyBlock(_propertyBlock);
        }

        /// <summary>Направление от наблюдателя к солнцу на ту же дугу, что строит DayNightController.</summary>
        public static Vector3 ComputeSunDirection(float hour, float yawDegrees)
        {
            float pitch = ComputeSunPitch(hour);
            return -(Quaternion.Euler(pitch, yawDegrees, 0f) * Vector3.forward);
        }

        private static float ComputeSunPitch(float hour)
        {
            hour = Mathf.Repeat(hour, 24f);
            if (hour >= 6f && hour < 20f)
            {
                return (hour - 6f) / 14f * 180f;
            }

            // Ночью продолжаем ту же дугу под горизонт, а не держим солнце на горизонте.
            float nightHour = hour >= 20f ? hour : hour + 24f;
            return 180f + (nightHour - 20f) / 10f * 180f;
        }

        private static float ComputeDarkness(Vector3 sunDirection)
        {
            float sunAltitude = Mathf.Asin(Mathf.Clamp(sunDirection.y, -1f, 1f)) * Mathf.Rad2Deg;
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(8f, -6f, sunAltitude));
        }

        private float GetTimeOfDay()
        {
            ServerWeatherController weather = ResolveWeather();
            if (weather != null) return weather.TimeOfDay;

            DayNightController dayNight = DayNightController.Instance;
            if (dayNight != null) return dayNight.ServerTimeOfDay;

            return 12f;
        }

        private float GetTotalGameDays()
        {
            ServerWeatherController weather = ResolveWeather();
            return weather != null ? weather.TotalGameDays : 0f;
        }

        private ServerWeatherController ResolveWeather()
        {
            if (_weather != null) return _weather;

            if (Time.unscaledTime < _nextWeatherSearchTime) return null;
            _nextWeatherSearchTime = Time.unscaledTime + 2f;

            _weather = ServerWeatherController.Instance;
            if (_weather == null)
            {
                // На клиенте Instance не выставлен, но компонент получает время по RPC,
                // поэтому ищем сам компонент (в том числе выключенный).
                _weather = FindAnyObjectByType<ServerWeatherController>(FindObjectsInactive.Include);
            }

            return _weather;
        }

        private Camera ResolveCamera()
        {
            // SpringArmCamera при инициализации выставляет Billboard.ActiveCamera.
            // Проверяем это КАЖДЫЙ кадр: игровая камера появляется после Bootstrap,
            // и закэшированная меню-камера (far=1000) не должна оставаться навсегда.
            Transform active = ProjectC.UI.Billboard.ActiveCamera;
            if (active != null)
            {
                Camera activeCamera = active.GetComponent<Camera>();
                if (activeCamera == null) activeCamera = active.GetComponentInChildren<Camera>();
                if (activeCamera != null && activeCamera.isActiveAndEnabled && activeCamera.cameraType == CameraType.Game)
                {
                    _camera = activeCamera;
                    return _camera;
                }
            }

            // Кэш валиден, только пока это экранная игровая камера, а не рендер в текстуру.
            if (_camera != null && _camera.isActiveAndEnabled &&
                _camera.cameraType == CameraType.Game && _camera.targetTexture == null)
            {
                return _camera;
            }

            Camera main = Camera.main;
            if (main != null && main.isActiveAndEnabled && main.cameraType == CameraType.Game)
            {
                _camera = main;
                return _camera;
            }

            // Последний фолбэк: самая дальняя активная игровая камера.
            // Меню-камера Bootstrap имеет far=1000, камера игрока — far пресета
            // дальности (30 000+), поэтому выбор по far устойчив.
            Camera best = null;
            Camera[] cameras = Camera.allCameras;
            for (int i = 0; i < cameras.Length; i++)
            {
                Camera candidate = cameras[i];
                if (candidate == null || !candidate.isActiveAndEnabled) continue;
                if (candidate.cameraType != CameraType.Game || candidate.targetTexture != null) continue;
                if (best == null || candidate.farClipPlane > best.farClipPlane) best = candidate;
            }

            _camera = best;
            return _camera;
        }
    }
}
