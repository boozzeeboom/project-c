// Project C: Audio Mix Routing (T-SOUND09)
// Единая точка доступа к общему микшеру проекта. Микшер лежит в Resources,
// поэтому ссылку не нужно тянуть через сцены и префабы.
using ProjectC.Core;
using ProjectC.UI;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Audio;

namespace ProjectC.Audio
{
    public enum AudioChannel
    {
        Master = 0,
        Music = 1,
        Sfx = 2,
        Voice = 3,
        Ui = 4,
    }

    /// <summary>
    /// Общий микшер (Master → Music/SFX/Voice/UI) и перевод линейных 0…1
    /// в децибелы. Все системы берут группу отсюда, а не из прямых ссылок.
    /// </summary>
    public static class AudioMixRouting
    {
        public const string MixerResourcePath = "Audio/ProjectMixer";
        public const string MusicParameter = "MusicVolume";
        public const string SfxParameter = "SfxVolume";
        public const string VoiceParameter = "VoiceVolume";
        public const string UiParameter = "UiVolume";

        private const float SilenceDb = -80f;

        private static AudioMixer _mixer;
        private static AudioMixerGroup _music;
        private static AudioMixerGroup _sfx;
        private static AudioMixerGroup _voice;
        private static AudioMixerGroup _ui;
        private static bool _loaded;
        private static bool _missingLogged;

        public static bool Ready => Load();

        public static AudioMixerGroup GetGroup(AudioChannel channel)
        {
            if (!Load()) return null;
            switch (channel)
            {
                case AudioChannel.Music: return _music;
                case AudioChannel.Sfx: return _sfx;
                case AudioChannel.Voice: return _voice;
                case AudioChannel.Ui: return _ui;
                default: return null;
            }
        }

        /// <summary>Назначить источник каналу. Повторный вызов на тот же канал ничего не делает.</summary>
        public static void Apply(AudioSource source, AudioChannel channel)
        {
            if (source == null || channel == AudioChannel.Master) return;
            AudioMixerGroup group = GetGroup(channel);
            if (group != null && source.outputAudioMixerGroup != group)
            {
                source.outputAudioMixerGroup = group;
            }
        }

        public static void SetChannelVolume(AudioChannel channel, float linear01)
        {
            if (!Load()) return;
            string parameter = ParameterName(channel);
            if (string.IsNullOrEmpty(parameter)) return;

            if (!_mixer.SetFloat(parameter, LinearToDecibels(linear01)))
            {
                if (!_missingLogged)
                {
                    _missingLogged = true;
                    Debug.LogWarning("[AudioMix] Параметр микшера не найден: " + parameter +
                                     " (" + MixerResourcePath + ")");
                }
            }
        }

        public static float LinearToDecibels(float linear01)
        {
            float value = Mathf.Clamp01(linear01);
            if (value <= 0.0001f) return SilenceDb;
            return Mathf.Clamp(20f * Mathf.Log10(value), SilenceDb, 20f);
        }

        private static string ParameterName(AudioChannel channel)
        {
            switch (channel)
            {
                case AudioChannel.Music: return MusicParameter;
                case AudioChannel.Sfx: return SfxParameter;
                case AudioChannel.Voice: return VoiceParameter;
                case AudioChannel.Ui: return UiParameter;
                default: return null;
            }
        }

        private static bool Load()
        {
            if (_loaded) return _mixer != null;
            _loaded = true;

            _mixer = Resources.Load<AudioMixer>(MixerResourcePath);
            if (_mixer == null)
            {
                Debug.LogWarning("[AudioMix] Микшер не найден в Resources: " + MixerResourcePath);
                return false;
            }

            _music = FindGroup("Master/Music");
            _sfx = FindGroup("Master/SFX");
            _voice = FindGroup("Master/Voice");
            _ui = FindGroup("Master/UI");
            return true;
        }

        private static AudioMixerGroup FindGroup(string path)
        {
            AudioMixerGroup[] groups = _mixer.FindMatchingGroups(path);
            return groups != null && groups.Length > 0 ? groups[0] : null;
        }
    }

    /// <summary>
    /// Мост настроек: при старте игры и на каждое движение ползунка применяет
    /// сохранённые громкости каналов к микшеру.
    /// </summary>
    public static class AudioMixSettingsBridge
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            SettingsManager.OnMusicVolumeChanged += OnMusicVolumeChanged;
            SettingsManager.OnSfxVolumeChanged += OnSfxVolumeChanged;
            SettingsManager.OnVoiceVolumeChanged += OnVoiceVolumeChanged;
            SettingsManager.OnUiVolumeChanged += OnUiVolumeChanged;
            ApplyAll();
        }

        public static void ApplyAll()
        {
            AudioMixRouting.SetChannelVolume(AudioChannel.Music, SettingsManager.MusicVolume);
            AudioMixRouting.SetChannelVolume(AudioChannel.Sfx, SettingsManager.SfxVolume);
            AudioMixRouting.SetChannelVolume(AudioChannel.Voice, SettingsManager.VoiceVolume);
            AudioMixRouting.SetChannelVolume(AudioChannel.Ui, SettingsManager.UiVolume);
        }

        private static void OnMusicVolumeChanged(float value) => AudioMixRouting.SetChannelVolume(AudioChannel.Music, value);
        private static void OnSfxVolumeChanged(float value) => AudioMixRouting.SetChannelVolume(AudioChannel.Sfx, value);
        private static void OnVoiceVolumeChanged(float value) => AudioMixRouting.SetChannelVolume(AudioChannel.Voice, value);
        private static void OnUiVolumeChanged(float value) => AudioMixRouting.SetChannelVolume(AudioChannel.Ui, value);
    }

    /// <summary>
    /// Страховочная маршрутизация для сценовых, переподчинённых и сторонних источников.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AudioMixRouter : MonoBehaviour
    {
        private const float ScanInterval = 2.5f;
        private static readonly ProfilerMarker ScanStageMarker = new("Audio.Mixer.RouteStage");

        private float _nextScan;
        private readonly Dictionary<Transform, AudioChannel> _owners = new(512);
        private readonly HashSet<ulong> _routedSources = new(512);
        private readonly List<Transform> _path = new(16);
        private AudioSource[] _remainingSources;
        private int _remainingIndex;
        private int _lastSceneCount = -1;
        private bool _initialFullScanDone;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (Object.FindAnyObjectByType<AudioMixRouter>() != null) return;
            var go = new GameObject("[AudioMixRouter]");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<AudioMixRouter>();
        }

        private void Update()
        {
            if (_remainingSources == null)
            {
                if (Time.unscaledTime < _nextScan) return;
                _nextScan = Time.unscaledTime + ScanInterval;
                if (!AudioMixRouting.Ready) return;
                int sceneCount = UnityEngine.SceneManagement.SceneManager.sceneCount;
                if (sceneCount != _lastSceneCount)
                {
                    _lastSceneCount = sceneCount;
                    _initialFullScanDone = false;
                    _owners.Clear();
                    _routedSources.Clear();
                }
                using (ScanStageMarker.Auto())
                {
                    // T-PERF41: первый проход на новом наборе сцен охватывает и неактивные источники,
                    // последующие — только активные (Exclude), без пересборки 4 500 источников каждые 2.5 с (836 КБ GC).
                    var inactiveMode = _initialFullScanDone ? FindObjectsInactive.Exclude : FindObjectsInactive.Include;
                    _remainingSources = Object.FindObjectsByType<AudioSource>(inactiveMode, FindObjectsSortMode.None);
                    _initialFullScanDone = true;
                }
                _remainingIndex = 0;
                return;
            }

            using var marker = ScanStageMarker.Auto();
            int end = Mathf.Min(_remainingIndex + 64, _remainingSources.Length);
            for (; _remainingIndex < end; _remainingIndex++)
            {
                AudioSource source = _remainingSources[_remainingIndex];
                if (source == null) continue;
                ulong id = EntityId.ToULong(source.GetEntityId());
                if (source.outputAudioMixerGroup != null && _routedSources.Contains(id)) continue;
                AudioChannel channel = OwnerChannel(source.transform);
                if (channel != AudioChannel.Master) AudioMixRouting.Apply(source, channel);
                else if (source.outputAudioMixerGroup == null) AudioMixRouting.Apply(source, AudioChannel.Sfx);
                _routedSources.Add(id);
            }
            if (end != _remainingSources.Length) return;
            _remainingSources = null;
        }

        private AudioChannel OwnerChannel(Transform leaf)
        {
            AudioChannel channel = AudioChannel.Master;
            for (Transform node = leaf; node != null; node = node.parent)
            {
                if (_owners.TryGetValue(node, out channel)) break;
                _path.Add(node);
            }
            for (int index = _path.Count - 1; index >= 0; index--)
            {
                Transform node = _path[index];
                if (channel != AudioChannel.Ui && node.TryGetComponent(out UIManager ui) &&
                    (UIManager.Instance == null || ui == UIManager.Instance)) channel = AudioChannel.Ui;
                else if (channel < AudioChannel.Voice && node.TryGetComponent<PortDispatcher>(out _)) channel = AudioChannel.Voice;
                else if (channel < AudioChannel.Sfx && node.TryGetComponent<ShipAltitudeAudio>(out _))
                {
                    // T-ALT03: ShipAltitudeAudio сам разводит Voice/SFX-источники;
                    // не перекрываем уже назначенную группу.
                }
                else if (channel < AudioChannel.Sfx && (node.TryGetComponent<WorldSfxPool>(out _) ||
                    node.TryGetComponent<ShipFlyoverAudio>(out _) || node.TryGetComponent<ShipAntiGravityAudio>(out _) ||
                    node.TryGetComponent<AmbientZone>(out _) || node.TryGetComponent<AmbientBed>(out _) ||
                    node.TryGetComponent<FootstepAudioController>(out _))) channel = AudioChannel.Sfx;
                else if (channel == AudioChannel.Master && node.TryGetComponent<DistantMusicDirector>(out _)) channel = AudioChannel.Music;
                _owners[node] = channel;
            }
            _path.Clear();
            return channel;
        }
    }
}
