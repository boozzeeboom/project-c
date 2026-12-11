// Project C: Settings Manager (T-ESC02)
// Статический Singleton. Хранит настройки, читает/пишет PlayerPrefs,
// применяет к QualitySettings/Screen/AudioListener при старте.
using System;
using Unity.Profiling;
using UnityEngine;

namespace ProjectC.Core
{
    /// <summary>
    /// Централизованное хранилище настроек игры.
    /// PlayerPrefs — persistent storage. ApplyAll() вызывается при старте.
    /// </summary>
    public static class SettingsManager
    {
        private static readonly ProfilerMarker _applySettingsMarker = new("ProjectC.Startup.Settings.ApplySaved");
        private static readonly ProfilerMarker _qualityMarker = new("ProjectC.Startup.Settings.SetQuality");
        private static readonly ProfilerMarker _fullscreenMarker = new("ProjectC.Startup.Settings.SetFullscreen");
        private static readonly ProfilerMarker _resolutionMarker = new("ProjectC.Startup.Settings.SetResolution");

        private const string KEY_MOUSE_SENSITIVITY = "Settings.MouseSensitivity";
        private const string KEY_INVERT_Y = "Settings.InvertY";
        private const string KEY_CAMERA_ZOOM_SENSITIVITY = "Settings.CameraZoomSensitivity";
        private const string KEY_MASTER_VOLUME = "Settings.MasterVolume";
        private const string KEY_MUSIC_VOLUME = "Settings.MusicVolume";
        private const string KEY_SFX_VOLUME = "Settings.SfxVolume";
        private const string KEY_VOICE_VOLUME = "Settings.VoiceVolume";
        private const string KEY_UI_VOLUME = "Settings.UiVolume";
        private const string KEY_AUDIO_MIX_REVISION = "Settings.AudioMixRevision";
        private const int AudioMixRevision = 4; // T-SOUND04: микшер стал ~20 дБ тише
        private const string KEY_SUBTITLES = "Settings.Subtitles";
        private const string KEY_QUALITY_LEVEL = "Settings.QualityLevel";
        private const string KEY_VIEW_DISTANCE = "Settings.ViewDistance"; // T-LOD01
        private const string KEY_FULLSCREEN = "Settings.Fullscreen";
        private const string KEY_VSYNC = "Settings.VSync";
        private const string KEY_ANTI_ALIASING = "Settings.AntiAliasing";
        private const string KEY_RESOLUTION = "Settings.Resolution";
        private const string KEY_LOCALE = "Settings.Locale";
        private const string KEY_DEPTH_OF_FIELD = "Settings.DepthOfField";
        private const string KEY_EDGE_DETECTION = "Settings.EdgeDetection";
        private const string KEY_TEMPERATURE_FILTER = "Settings.TemperatureFilter";
        private const string KEY_SHIP_CAMERA_SHAKE = "Settings.ShipCameraShake";
        private const string KEY_REDUCE_MOTION = "Settings.ReduceMotion";

#pragma warning disable CS0414
        private static bool _initialized = false;
#pragma warning restore CS0414

        // ===== Свойства =====

        public static float MouseSensitivity { get; private set; } = 3f;
        public static bool InvertY { get; private set; } = false;
        public static float CameraZoomSensitivity { get; private set; } = 3f;
        public static float MasterVolume { get; private set; } = 1f;
        /// <summary>T-SOUND18: пользователь уже сохранял общую громкость — билд-профиль её не перебивает.</summary>
        public static bool HasSavedMasterVolume => PlayerPrefs.HasKey(KEY_MASTER_VOLUME);
        public static float MusicVolume { get; private set; } = 1f;
        public static float SfxVolume { get; private set; } = 1f;
        public static float VoiceVolume { get; private set; } = 1f;
        public static float UiVolume { get; private set; } = 1f;
        public static bool Subtitles { get; private set; } = false;
        public static int QualityLevel { get; private set; } = 2; // Medium by default
        public static ViewDistance ViewDistance { get; private set; } = ViewDistance.Medium; // T-LOD01
        public static bool Fullscreen { get; private set; } = true;
        public static bool VSync { get; private set; } = true;
        public static int AntiAliasing { get; private set; } = 0; // Off
        public static string Locale { get; private set; } = "ru";
        public static bool DepthOfField { get; private set; } = true;
        public static bool EdgeDetection { get; private set; } = true;
        public static bool TemperatureFilter { get; private set; } = true;
        public static float ShipCameraShake { get; private set; } = 0.7f;
        public static bool ReduceMotion { get; private set; } = false;

        // ===== События =====

        public static event Action<float> OnMouseSensitivityChanged;
        public static event Action<bool> OnInvertYChanged;
        public static event Action<float> OnCameraZoomSensitivityChanged;
        public static event Action<float> OnMasterVolumeChanged;
        public static event Action<float> OnMusicVolumeChanged;
        public static event Action<float> OnSfxVolumeChanged;
        public static event Action<float> OnVoiceVolumeChanged;
        public static event Action<float> OnUiVolumeChanged;
        public static event Action<bool> OnSubtitlesChanged;
        public static event Action<bool> OnDepthOfFieldChanged;
        public static event Action<bool> OnEdgeDetectionChanged;
        public static event Action<bool> OnTemperatureFilterChanged;
        public static event Action<float> OnShipCameraShakeChanged;
        public static event Action<bool> OnReduceMotionChanged;
        public static event Action<ViewDistance> OnViewDistanceChanged; // T-LOD01
        public static event Action<int> OnQualityLevelChanged; // T-LOD01: апplier возвращает lodBias/shadowDistance пресета

        // ===== Init =====

        static SettingsManager()
        {
            Load();
        }

        /// <summary>Применить все настройки к движку. Вызвать при старте игры.</summary>
        public static void ApplyAll()
        {
            using var sample = _applySettingsMarker.Auto();
            Debug.Log("[SettingsManager] ApplyAll");

            QualitySettings.SetQualityLevel(QualityLevel, applyExpensiveChanges: true);
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            QualitySettings.antiAliasing = AntiAliasing;
            Screen.fullScreenMode = Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            AudioListener.volume = MasterVolume;

            _initialized = true;
        }

        // ===== Setters (сохраняют в PlayerPrefs + применяют при необходимости) =====

        public static void SetMouseSensitivity(float value)
        {
            value = Mathf.Clamp(value, 0.1f, 10f);
            if (Mathf.Approximately(MouseSensitivity, value)) return;
            MouseSensitivity = value;
            PlayerPrefs.SetFloat(KEY_MOUSE_SENSITIVITY, value);
            PlayerPrefs.Save();
            OnMouseSensitivityChanged?.Invoke(value);
        }

        public static void SetInvertY(bool value)
        {
            if (InvertY == value) return;
            InvertY = value;
            PlayerPrefs.SetInt(KEY_INVERT_Y, value ? 1 : 0);
            PlayerPrefs.Save();
            OnInvertYChanged?.Invoke(value);
        }

        public static void SetCameraZoomSensitivity(float value)
        {
            value = Mathf.Clamp(value, 0.5f, 15f);
            if (Mathf.Approximately(CameraZoomSensitivity, value)) return;
            CameraZoomSensitivity = value;
            PlayerPrefs.SetFloat(KEY_CAMERA_ZOOM_SENSITIVITY, value);
            PlayerPrefs.Save();
            OnCameraZoomSensitivityChanged?.Invoke(value);
        }

        public static void SetMasterVolume(float value)
        {
            value = Mathf.Clamp01(value);
            if (Mathf.Approximately(MasterVolume, value)) return;
            MasterVolume = value;
            AudioListener.volume = value;
            PlayerPrefs.SetFloat(KEY_MASTER_VOLUME, value);
            PlayerPrefs.Save();
            OnMasterVolumeChanged?.Invoke(value);
        }

        // T-SOUND09: канальные ползунки микшера (Music/SFX/Voice/UI).
        // Сама громкость в AudioMixer применяется в ProjectC.Audio.AudioMixRouting.
        public static void SetMusicVolume(float value)
        {
            value = Mathf.Clamp01(value);
            if (Mathf.Approximately(MusicVolume, value)) return;
            MusicVolume = value;
            PlayerPrefs.SetFloat(KEY_MUSIC_VOLUME, value);
            PlayerPrefs.Save();
            OnMusicVolumeChanged?.Invoke(value);
        }

        public static void SetSfxVolume(float value)
        {
            value = Mathf.Clamp01(value);
            if (Mathf.Approximately(SfxVolume, value)) return;
            SfxVolume = value;
            PlayerPrefs.SetFloat(KEY_SFX_VOLUME, value);
            PlayerPrefs.Save();
            OnSfxVolumeChanged?.Invoke(value);
        }

        public static void SetVoiceVolume(float value)
        {
            value = Mathf.Clamp01(value);
            if (Mathf.Approximately(VoiceVolume, value)) return;
            VoiceVolume = value;
            PlayerPrefs.SetFloat(KEY_VOICE_VOLUME, value);
            PlayerPrefs.Save();
            OnVoiceVolumeChanged?.Invoke(value);
        }

        public static void SetUiVolume(float value)
        {
            value = Mathf.Clamp01(value);
            if (Mathf.Approximately(UiVolume, value)) return;
            UiVolume = value;
            PlayerPrefs.SetFloat(KEY_UI_VOLUME, value);
            PlayerPrefs.Save();
            OnUiVolumeChanged?.Invoke(value);
        }

        public static void SetSubtitles(bool value)
        {
            if (Subtitles == value) return;
            Subtitles = value;
            PlayerPrefs.SetInt(KEY_SUBTITLES, value ? 1 : 0);
            PlayerPrefs.Save();
            OnSubtitlesChanged?.Invoke(value);
        }

        public static void SetQualityLevel(int index)
        {
            if (QualityLevel == index) return;
            using var sample = _qualityMarker.Auto();
            QualityLevel = index;
            QualitySettings.SetQualityLevel(index, applyExpensiveChanges: true);
            PlayerPrefs.SetInt(KEY_QUALITY_LEVEL, index);
            PlayerPrefs.Save();
            OnQualityLevelChanged?.Invoke(index); // T-LOD01
        }

        /// <summary>Дальность прорисовки (T-LOD01). Применение — ViewDistanceApplier; Ultra в UI не предлагается.</summary>
        public static void SetViewDistance(ViewDistance value)
        {
            if (ViewDistance == value) return;
            ViewDistance = value;
            PlayerPrefs.SetInt(KEY_VIEW_DISTANCE, (int)value);
            PlayerPrefs.Save();
            Debug.Log($"[SettingsManager] ViewDistance → {value}");
            OnViewDistanceChanged?.Invoke(value);
        }

        public static void SetFullscreen(bool value)
        {
            if (Fullscreen == value) return;
            using var sample = _fullscreenMarker.Auto();
            Fullscreen = value;
            Screen.fullScreenMode = value ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            PlayerPrefs.SetInt(KEY_FULLSCREEN, value ? 1 : 0);
            PlayerPrefs.Save();
        }

        public static void SetVSync(bool value)
        {
            if (VSync == value) return;
            VSync = value;
            QualitySettings.vSyncCount = value ? 1 : 0;
            PlayerPrefs.SetInt(KEY_VSYNC, value ? 1 : 0);
            PlayerPrefs.Save();
        }

        public static void SetAntiAliasing(int value)
        {
            if (AntiAliasing == value) return;
            AntiAliasing = value;
            QualitySettings.antiAliasing = value;
            PlayerPrefs.SetInt(KEY_ANTI_ALIASING, value);
            PlayerPrefs.Save();
        }

        public static void SetLocale(string code)
        {
            if (Locale == code) return;
            Locale = code;
            PlayerPrefs.SetString(KEY_LOCALE, code);
            PlayerPrefs.Save();
        }

        public static void SetResolution(int width, int height, FullScreenMode mode)
        {
            using var sample = _resolutionMarker.Auto();
            Screen.SetResolution(width, height, mode);
            PlayerPrefs.SetString(KEY_RESOLUTION, $"{width}x{height}");
            PlayerPrefs.Save();
        }

        public static void SetDepthOfField(bool value)
        {
            if (DepthOfField == value) return;
            DepthOfField = value;
            PlayerPrefs.SetInt(KEY_DEPTH_OF_FIELD, value ? 1 : 0);
            PlayerPrefs.Save();
            OnDepthOfFieldChanged?.Invoke(value);
        }

        public static void SetEdgeDetection(bool value)
        {
            if (EdgeDetection == value) return;
            EdgeDetection = value;
            PlayerPrefs.SetInt(KEY_EDGE_DETECTION, value ? 1 : 0);
            PlayerPrefs.Save();
            OnEdgeDetectionChanged?.Invoke(value);
        }

        public static void SetTemperatureFilter(bool value)
        {
            if (TemperatureFilter == value) return;
            TemperatureFilter = value;
            PlayerPrefs.SetInt(KEY_TEMPERATURE_FILTER, value ? 1 : 0);
            PlayerPrefs.Save();
            OnTemperatureFilterChanged?.Invoke(value);
        }

        public static void SetShipCameraShake(float value)
        {
            value = Mathf.Clamp01(value);
            if (Mathf.Approximately(ShipCameraShake, value)) return;
            ShipCameraShake = value;
            PlayerPrefs.SetFloat(KEY_SHIP_CAMERA_SHAKE, value);
            PlayerPrefs.Save();
            OnShipCameraShakeChanged?.Invoke(value);
        }

        public static void SetReduceMotion(bool value)
        {
            if (ReduceMotion == value) return;
            ReduceMotion = value;
            PlayerPrefs.SetInt(KEY_REDUCE_MOTION, value ? 1 : 0);
            PlayerPrefs.Save();
            OnReduceMotionChanged?.Invoke(value);
        }

        // ===== Load from PlayerPrefs =====

        public static void Load()
        {
            MouseSensitivity = PlayerPrefs.GetFloat(KEY_MOUSE_SENSITIVITY, 3f);
            InvertY = PlayerPrefs.GetInt(KEY_INVERT_Y, 0) == 1;
            CameraZoomSensitivity = PlayerPrefs.GetFloat(KEY_CAMERA_ZOOM_SENSITIVITY, 3f);
            MasterVolume = PlayerPrefs.GetFloat(KEY_MASTER_VOLUME, 1f);
            MusicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KEY_MUSIC_VOLUME, 1f));
            SfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KEY_SFX_VOLUME, 1f));
            VoiceVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KEY_VOICE_VOLUME, 1f));
            UiVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KEY_UI_VOLUME, 1f));

            // T-SOUND04: до этой ревизии Unity Normalize поднимал клипы до 0 dBFS, и мастер
            // уводили в 5–10 %, чтобы слушать. Теперь уровни реальные — возвращаем 80 %.
            if (PlayerPrefs.GetInt(KEY_AUDIO_MIX_REVISION, 0) < AudioMixRevision)
            {
                if (MasterVolume < 0.5f) MasterVolume = 0.8f;
                PlayerPrefs.SetFloat(KEY_MASTER_VOLUME, MasterVolume);
                PlayerPrefs.SetInt(KEY_AUDIO_MIX_REVISION, AudioMixRevision);
                PlayerPrefs.Save();
            }
            Subtitles = PlayerPrefs.GetInt(KEY_SUBTITLES, 0) == 1;
            QualityLevel = PlayerPrefs.GetInt(KEY_QUALITY_LEVEL, 2);
            ViewDistance = (ViewDistance)Mathf.Clamp(PlayerPrefs.GetInt(KEY_VIEW_DISTANCE, (int)ViewDistance.Medium), 0, 3); // T-LOD01
            Fullscreen = PlayerPrefs.GetInt(KEY_FULLSCREEN, 1) == 1;
            VSync = PlayerPrefs.GetInt(KEY_VSYNC, 1) == 1;
            AntiAliasing = PlayerPrefs.GetInt(KEY_ANTI_ALIASING, 0);
            Locale = PlayerPrefs.GetString(KEY_LOCALE, "ru");
            DepthOfField = PlayerPrefs.GetInt(KEY_DEPTH_OF_FIELD, 1) == 1;
            EdgeDetection = PlayerPrefs.GetInt(KEY_EDGE_DETECTION, 1) == 1;
            TemperatureFilter = PlayerPrefs.GetInt(KEY_TEMPERATURE_FILTER, 1) == 1;
            ShipCameraShake = Mathf.Clamp01(PlayerPrefs.GetFloat(KEY_SHIP_CAMERA_SHAKE, 0.7f));
            ReduceMotion = PlayerPrefs.GetInt(KEY_REDUCE_MOTION, 0) == 1;

            Debug.Log($"[SettingsManager] Loaded: sens={MouseSensitivity}, invY={InvertY}, vol={MasterVolume}, " +
                      $"qual={QualityLevel}, viewDist={ViewDistance}, fs={Fullscreen}, vsync={VSync}, aa={AntiAliasing}, locale={Locale}");
        }

        public static void Save()
        {
            PlayerPrefs.SetFloat(KEY_MOUSE_SENSITIVITY, MouseSensitivity);
            PlayerPrefs.SetInt(KEY_INVERT_Y, InvertY ? 1 : 0);
            PlayerPrefs.SetFloat(KEY_CAMERA_ZOOM_SENSITIVITY, CameraZoomSensitivity);
            PlayerPrefs.SetFloat(KEY_MASTER_VOLUME, MasterVolume);
            PlayerPrefs.SetFloat(KEY_MUSIC_VOLUME, MusicVolume);
            PlayerPrefs.SetFloat(KEY_SFX_VOLUME, SfxVolume);
            PlayerPrefs.SetFloat(KEY_VOICE_VOLUME, VoiceVolume);
            PlayerPrefs.SetFloat(KEY_UI_VOLUME, UiVolume);
            PlayerPrefs.SetInt(KEY_SUBTITLES, Subtitles ? 1 : 0);
            PlayerPrefs.SetInt(KEY_QUALITY_LEVEL, QualityLevel);
            PlayerPrefs.SetInt(KEY_VIEW_DISTANCE, (int)ViewDistance); // T-LOD01
            PlayerPrefs.SetInt(KEY_FULLSCREEN, Fullscreen ? 1 : 0);
            PlayerPrefs.SetInt(KEY_VSYNC, VSync ? 1 : 0);
            PlayerPrefs.SetInt(KEY_ANTI_ALIASING, AntiAliasing);
            PlayerPrefs.SetString(KEY_LOCALE, Locale);
            PlayerPrefs.SetInt(KEY_DEPTH_OF_FIELD, DepthOfField ? 1 : 0);
            PlayerPrefs.SetInt(KEY_EDGE_DETECTION, EdgeDetection ? 1 : 0);
            PlayerPrefs.SetInt(KEY_TEMPERATURE_FILTER, TemperatureFilter ? 1 : 0);
            PlayerPrefs.SetFloat(KEY_SHIP_CAMERA_SHAKE, ShipCameraShake);
            PlayerPrefs.SetInt(KEY_REDUCE_MOTION, ReduceMotion ? 1 : 0);
            PlayerPrefs.Save();
            Debug.Log("[SettingsManager] Saved");
        }
    }
}
