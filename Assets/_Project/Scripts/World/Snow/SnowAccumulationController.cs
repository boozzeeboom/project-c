using ProjectC.Core;
using ProjectC.World.FloatingOrigin.Network;
using UnityEngine;

namespace ProjectC.World.Snow
{
    /// <summary>
    /// T-SNOW01: лёгкий рантайм-контроллер накопления снега.
    /// Читает температуру и календарь ServerWeatherController, сглаживает покрытие
    /// и раздаёт глобальные параметры шейдеру SnowOverlay.
    /// </summary>
    [DefaultExecutionOrder(500)]
    public sealed class SnowAccumulationController : MonoBehaviour
    {
        private const string SettingsResourcePath = "ProjectC/Snow/SnowSettings";
        private const int NoiseSize = 256;

        public static SnowAccumulationController Instance { get; private set; }
        public static bool IsActive { get; private set; }

        private static bool _runtimeEnabled = true;
        private static bool _runtimeOcclusionEnabled = true;
        private static bool _hasCoverageOverride;
        private static float _coverageOverride;

        private SnowSettings _settings;
        private ServerWeatherController _weather;
        private readonly SnowOcclusionMap _occlusion = new SnowOcclusionMap();
        private Camera _camera;
        private Texture2D _noiseTexture;
        private bool _subscribed;
        private bool _hasTemperature;
        private bool _coverageInitialized;

        private float _coverage;
        private float _targetCoverage;
        private float _temperature = 20f;
        private int _month = 1;
        private int _lastRebaseFrame = int.MinValue;
        private float _nextWeatherFind;
        private float _nextPush;
        private float _nextCameraFind;
        private Vector3 _noiseOrigin;
        private Vector4 _lastOcclusionRect;
        private bool _occlusionWasReady;
        private Vector3 _lastCameraPosition;
        private bool _hasCameraPosition;

        public float CurrentCoverage => _coverage;
        public float CurrentTargetCoverage => _targetCoverage;
        public float CurrentTemperature => _temperature;
        public bool SnowEnabled => _runtimeEnabled && _settings != null && _settings.enabled;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (Instance != null) return;

            SnowSettings settings = Resources.Load<SnowSettings>(SettingsResourcePath);
            if (settings == null)
            {
                Debug.LogWarning($"[Snow] Settings not found at Resources/{SettingsResourcePath}; snow disabled.");
                return;
            }

            if (!settings.enabled || !settings.autoBootstrap) return;

            var go = new GameObject("[SnowAccumulation]");
            go.hideFlags = HideFlags.DontSave;
            DontDestroyOnLoad(go);
            var controller = go.AddComponent<SnowAccumulationController>();
            controller.Initialize(settings);
        }

        public void Initialize(SnowSettings settings)
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            if (settings == null)
                settings = SnowSettings.CreateRuntimeDefault();

            _settings = settings;
            _runtimeEnabled = settings.enabled;
            Instance = this;

            if (_noiseTexture == null)
            {
                _noiseTexture = CreateNoiseTexture(NoiseSize);
                if (_noiseTexture != null)
                {
                    Shader.SetGlobalTexture(SnowShaderIds.NoiseTexture, _noiseTexture);
                    Shader.SetGlobalFloat(SnowShaderIds.NoiseReady, 1f);
                }
            }

            UpdateNoiseOrigin(force: true);
            _occlusion.Dispose();
            BindWeather();
            if (_hasTemperature)
                TickCoverage(0f, forceInitialize: true);
            else
            {
                _coverage = 0f;
                _targetCoverage = 0f;
                _coverageInitialized = false;
            }
            PushGlobals();
        }

        private void Start()
        {
            if (_settings != null) return;

            SnowSettings loaded = Resources.Load<SnowSettings>(SettingsResourcePath);
            Initialize(loaded != null ? loaded : SnowSettings.CreateRuntimeDefault());
        }

        private void OnDisable()
        {
            IsActive = false;
            Shader.SetGlobalFloat(SnowShaderIds.Enabled, 0f);
            Shader.SetGlobalFloat(SnowShaderIds.Coverage, 0f);
        }

        private void OnDestroy()
        {
            UnbindWeather();

            if (Instance == this)
                Instance = null;

            IsActive = false;
            Shader.SetGlobalFloat(SnowShaderIds.Enabled, 0f);
            Shader.SetGlobalFloat(SnowShaderIds.Coverage, 0f);

            if (_noiseTexture != null)
            {
                Destroy(_noiseTexture);
                _noiseTexture = null;
            }

            _occlusion.Dispose();

            if (_settings != null && (_settings.hideFlags & HideFlags.DontSave) != 0)
            {
                Destroy(_settings);
                _settings = null;
            }
        }

        private void Update()
        {
            if (_settings == null) return;

            if (_weather == null)
            {
                if (_subscribed) _subscribed = false;
                if (Time.unscaledTime >= _nextWeatherFind)
                {
                    _nextWeatherFind = Time.unscaledTime + 1f;
                    BindWeather();
                }
            }

            if (_weather != null)
            {
                _temperature = _weather.Temperature;
                _month = Mathf.Max(1, _weather.CurrentMonth);
            }

            UpdateNoiseOrigin();
            TickOcclusion();
            TickCoverage(Time.deltaTime);

            if (Time.unscaledTime >= _nextPush)
            {
                _nextPush = Time.unscaledTime + 1f / Mathf.Max(1f, _settings.updateHz);
                PushGlobals();
            }
        }

        private void BindWeather()
        {
            if (_weather != null) return;

            ServerWeatherController weather = ServerWeatherController.Instance;
            if (weather == null)
                weather = FindAnyObjectByType<ServerWeatherController>(FindObjectsInactive.Include);
            if (weather == null) return;

            _weather = weather;

            if (!_subscribed)
            {
                _weather.OnTemperatureChanged += OnTemperatureChanged;
                _weather.OnCalendarChanged += OnCalendarChanged;
                _subscribed = true;
            }

            if (_weather.CurrentMonth > 0)
            {
                OnCalendarChanged(_weather.CurrentGameTime);
                OnTemperatureChanged(_weather.Temperature);
            }
        }

        private void UnbindWeather()
        {
            if (_weather == null || !_subscribed) return;
            _weather.OnTemperatureChanged -= OnTemperatureChanged;
            _weather.OnCalendarChanged -= OnCalendarChanged;
            _subscribed = false;
        }

        private void OnTemperatureChanged(float temperature)
        {
            _temperature = temperature;
            _hasTemperature = true;
        }

        private void OnCalendarChanged(GameTimeData data)
        {
            _month = Mathf.Max(1, data.Month);
        }

        private void TickCoverage(float deltaTime, bool forceInitialize = false)
        {
            if (_settings == null) return;

            _targetCoverage = ComputeTargetCoverage();

            bool hasCoverageSource = _hasTemperature || _hasCoverageOverride || _settings.debugOverrideCoverage;
            if (!hasCoverageSource)
            {
                _coverage = 0f;
                _coverageInitialized = false;
                IsActive = false;
                return;
            }

            if (forceInitialize || !_coverageInitialized)
            {
                _coverage = _targetCoverage;
                _coverageInitialized = true;
            }
            else if (deltaTime > 0f && !Mathf.Approximately(_coverage, _targetCoverage))
            {
                float rate;
                if (_targetCoverage > _coverage)
                {
                    rate = 1f / Mathf.Max(0.1f, _settings.accumulationSeconds);
                }
                else
                {
                    float aboveFreezing = Mathf.Max(0f, _temperature - _settings.freezePointC);
                    float fastMelt = Mathf.Min(8f, 1f + aboveFreezing * 0.35f);
                    rate = (1f / Mathf.Max(0.1f, _settings.meltSeconds)) * fastMelt;
                }

                _coverage = Mathf.MoveTowards(_coverage, _targetCoverage, rate * deltaTime);
            }

            IsActive = _runtimeEnabled && _settings.enabled && _coverage > 0.001f;
        }

        private float ComputeTargetCoverage()
        {
            if (!_runtimeEnabled || _settings == null || !_settings.enabled)
                return 0f;

            if (_hasCoverageOverride)
                return Mathf.Clamp01(_coverageOverride);

            if (_settings.debugOverrideCoverage)
                return Mathf.Clamp01(_settings.debugCoverage);

            if (!_hasTemperature)
                return 0f;

            if (_temperature >= _settings.freezePointC)
                return 0f;

            float span = Mathf.Max(0.1f, _settings.fullCoverageSpanC);
            float cold = Mathf.InverseLerp(_settings.freezePointC, _settings.freezePointC - span, _temperature);
            float seasonal = SeasonalRetention(_month);
            float seasonalScale = Mathf.Lerp(1f, seasonal, Mathf.Clamp01(_settings.calendarInfluence));
            return Mathf.Clamp01(cold * _settings.maxCoverage * seasonalScale);
        }

        private float SeasonalRetention(int month1Based)
        {
            int months = 12;
            if (_weather != null && _weather.CalendarConfig != null)
                months = Mathf.Max(1, _weather.CalendarConfig.monthsPerYear);

            float phase = ((month1Based - 1) / (float)months) * Mathf.PI * 2f;
            float winter = 0.5f + 0.5f * Mathf.Cos(phase);
            return Mathf.Lerp(0.55f, 1f, winter);
        }

        private void UpdateNoiseOrigin(bool force = false)
        {
            int frame = GlobalMotionControlledRebaseSlice.CumulativeRebaseFrame;
            if (!force && frame == _lastRebaseFrame) return;

            _lastRebaseFrame = frame;
            _noiseOrigin = GlobalMotionControlledRebaseSlice.CumulativeRebaseOffset;
            _occlusion.Invalidate();
        }

        private void TickOcclusion()
        {
            if (_settings == null || !_settings.occlusionEnabled || !_runtimeOcclusionEnabled)
                return;

            // Летом карту не строим: raycast'ы нужны только когда снег вообще есть.
            if (_coverage < 0.003f && !_settings.debugOverrideCoverage)
                return;

            if (_camera == null && Time.unscaledTime >= _nextCameraFind)
            {
                _nextCameraFind = Time.unscaledTime + 1f;
                _camera = Camera.main;
            }

            if (_camera == null)
                return;

            Vector3 cameraPosition = _camera.transform.position;
            float cameraSpeed = 0f;
            if (_hasCameraPosition && Time.deltaTime > 0.0001f)
                cameraSpeed = (cameraPosition - _lastCameraPosition).magnitude / Time.deltaTime;
            _lastCameraPosition = cameraPosition;
            _hasCameraPosition = true;

            _occlusion.Tick(cameraPosition, _settings, cameraSpeed);

            Vector4 rect = _occlusion.Rect;
            bool ready = _occlusion.HasData;
            if (ready != _occlusionWasReady || rect != _lastOcclusionRect)
            {
                _occlusionWasReady = ready;
                _lastOcclusionRect = rect;
                PushGlobals();
            }
        }

        private void PushGlobals()
        {
            if (_settings == null) return;
            IsActive = _runtimeEnabled && _settings.enabled && _coverage > 0.001f;

            Shader.SetGlobalFloat(SnowShaderIds.Enabled, IsActive ? 1f : 0f);
            Shader.SetGlobalFloat(SnowShaderIds.Coverage, _coverage);
            Shader.SetGlobalFloat(SnowShaderIds.FlatThreshold, _settings.flatThreshold);
            Shader.SetGlobalFloat(SnowShaderIds.SteepThreshold, _settings.steepThreshold);
            Shader.SetGlobalFloat(SnowShaderIds.EdgeSoftness, _settings.edgeSoftness);
            Shader.SetGlobalFloat(SnowShaderIds.DriftStrength, _settings.driftStrength);
            Shader.SetGlobalFloat(SnowShaderIds.DriftScale, _settings.driftScale);
            Shader.SetGlobalFloat(SnowShaderIds.WindInfluence, _settings.windInfluence);
            Shader.SetGlobalFloat(SnowShaderIds.Sparkle, _settings.sparkleStrength);
            Shader.SetGlobalFloat(SnowShaderIds.Blend, _settings.blendStrength);
            Shader.SetGlobalFloat(SnowShaderIds.MaxDistance, _settings.maxDistance);
            Shader.SetGlobalColor(SnowShaderIds.SnowColor, _settings.snowColor);
            Shader.SetGlobalColor(SnowShaderIds.ShadowTint, _settings.shadowTint);
            Shader.SetGlobalFloat(SnowShaderIds.Temperature, _temperature);
            Shader.SetGlobalVector(SnowShaderIds.NoiseOrigin,
                new Vector4(_noiseOrigin.x, _noiseOrigin.y, _noiseOrigin.z, 0f));

            bool occlusionEnabled = _settings.occlusionEnabled && _runtimeOcclusionEnabled && _occlusion.HasData;
            if (_occlusion.Texture != null)
                Shader.SetGlobalTexture(SnowShaderIds.OcclusionTexture, _occlusion.Texture);
            Shader.SetGlobalVector(SnowShaderIds.OcclusionRect, _occlusion.Rect);
            Vector2 heights = _occlusion.HeightRange;
            Shader.SetGlobalVector(SnowShaderIds.OcclusionHeights,
                new Vector4(heights.x, heights.y, 0f, 0f));
            Shader.SetGlobalFloat(SnowShaderIds.OcclusionReady, occlusionEnabled ? 1f : 0f);
            Shader.SetGlobalFloat(SnowShaderIds.OcclusionBias, _settings.occlusionBias);
            Shader.SetGlobalFloat(SnowShaderIds.OcclusionStrength,
                occlusionEnabled ? _settings.occlusionStrength : 0f);

            Vector3 windDirection = Vector3.right;
            float windSpeed = 0f;
            if (WindManager.Instance != null)
            {
                windDirection = WindManager.Instance.CurrentWindDirection;
                windSpeed = WindManager.Instance.CurrentWindSpeed;
            }

            windDirection.y = 0f;
            if (windDirection.sqrMagnitude < 1e-4f)
                windDirection = Vector3.right;
            windDirection.Normalize();

            Shader.SetGlobalVector(SnowShaderIds.Wind,
                new Vector4(windDirection.x, windDirection.z, Mathf.Clamp01(windSpeed / 30f), 0f));
        }

        /// <summary>Рантайм-выключатель для отладки/доработки. Не меняет ассет настроек.</summary>
        public static void SetRuntimeEnabled(bool enabled)
        {
            _runtimeEnabled = enabled;
            if (Instance != null)
            {
                Instance.PushGlobals();
            }
            else
            {
                Shader.SetGlobalFloat(SnowShaderIds.Enabled, 0f);
                Shader.SetGlobalFloat(SnowShaderIds.Coverage, 0f);
            }
        }

        /// <summary>Рантайм-выключатель проверки перекрытий (крыши/интерьеры), без правки ассета.</summary>
        public static void SetOcclusionEnabled(bool enabled)
        {
            _runtimeOcclusionEnabled = enabled;
            if (!enabled)
            {
                Shader.SetGlobalFloat(SnowShaderIds.OcclusionReady, 0f);
                Shader.SetGlobalFloat(SnowShaderIds.OcclusionStrength, 0f);
            }
            else if (Instance != null)
            {
                Instance.PushGlobals();
            }
        }

        /// <summary>Ручное покрытие для проверки визуала без ожидания температуры.</summary>
        public static void SetCoverageOverride(float coverage)
        {
            _hasCoverageOverride = true;
            _coverageOverride = Mathf.Clamp01(coverage);
            if (Instance != null)
            {
                Instance.TickCoverage(0f, forceInitialize: true);
                Instance.PushGlobals();
            }
        }

        public static void ClearCoverageOverride()
        {
            _hasCoverageOverride = false;
            if (Instance != null) Instance.PushGlobals();
        }

        private static Texture2D CreateNoiseTexture(int size)
        {
            var texture = new Texture2D(size, size, TextureFormat.R8, true, true)
            {
                name = "ProjectC_SnowNoise",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 0,
                hideFlags = HideFlags.HideAndDontSave
            };

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float fx = (x + 0.5f) / size;
                    float fy = (y + 0.5f) / size;
                    float value = 0f;
                    float amplitude = 0.5f;
                    float totalAmplitude = 0f;
                    int period = 4;

                    for (int octave = 0; octave < 4; octave++)
                    {
                        value += TileableValueNoise(fx * period, fy * period, period, 1337 + octave * 71) * amplitude;
                        totalAmplitude += amplitude;
                        amplitude *= 0.5f;
                        period *= 2;
                    }

                    float normalized = Mathf.Clamp01(value / Mathf.Max(0.0001f, totalAmplitude));
                    byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(normalized * 255f), 0, 255);
                    pixels[y * size + x] = new Color32(b, b, b, 255);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        private static float TileableValueNoise(float x, float y, int period, int seed)
        {
            int x0 = Mathf.FloorToInt(x);
            int y0 = Mathf.FloorToInt(y);
            float fx = x - x0;
            float fy = y - y0;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);

            float v00 = Hash01(x0, y0, period, seed);
            float v10 = Hash01(x0 + 1, y0, period, seed);
            float v01 = Hash01(x0, y0 + 1, period, seed);
            float v11 = Hash01(x0 + 1, y0 + 1, period, seed);

            return Mathf.Lerp(Mathf.Lerp(v00, v10, fx), Mathf.Lerp(v01, v11, fx), fy);
        }

        private static float Hash01(int x, int y, int period, int seed)
        {
            x = ((x % period) + period) % period;
            y = ((y % period) + period) % period;

            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0x00FFFFFF) / 16777215f;
            }
        }
    }
}
