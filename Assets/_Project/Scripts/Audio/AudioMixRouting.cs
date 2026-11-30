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
    /// Разводит уже созданные источники звука по группам микшера. Сканирует
    /// системы, а не каждый источник: новые источники внутри них подхватываются
    /// со следующим проходом (раз в 2.5 с), поэтому порядок инициализации не важен.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AudioMixRouter : MonoBehaviour
    {
        private const float ScanInterval = 2.5f;
        private static readonly ProfilerMarker ScanStageMarker = new("Audio.Mixer.RouteStage");

        private float _nextScan;
        private int _scanStage = -1;
        private readonly List<AudioSource> _childSources = new();
        private AudioSource[] _remainingSources;
        private int _remainingIndex;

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
            if (_scanStage < 0)
            {
                if (Time.unscaledTime < _nextScan) return;
                _nextScan = Time.unscaledTime + ScanInterval;
                if (!AudioMixRouting.Ready) return;
                _scanStage = 0;
            }

            using var marker = ScanStageMarker.Auto();
            switch (_scanStage++)
            {
                case 0: RouteAll<DistantMusicDirector>(AudioChannel.Music); break;
                case 1: RouteAll<WorldSfxPool>(AudioChannel.Sfx); break;
                case 2: RouteAll<ShipFlyoverAudio>(AudioChannel.Sfx); break;
                case 3: RouteAll<ShipAntiGravityAudio>(AudioChannel.Sfx); break;
                case 4: RouteAll<AmbientZone>(AudioChannel.Sfx); break;
                case 5: RouteAll<AmbientBed>(AudioChannel.Sfx); break;
                case 6: RouteAll<FootstepAudioController>(AudioChannel.Sfx); break;
                case 7: RouteAll<PortDispatcher>(AudioChannel.Voice); break;
                case 8: RouteUi(); break;
                case 9:
                    _remainingSources = Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                    _remainingIndex = 0;
                    break;
                default:
                    _scanStage = RouteRemainingToSfx() ? -1 : 10;
                    break;
            }
        }

        private void RouteAll<T>(AudioChannel channel) where T : Component
        {
            T[] owners = Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < owners.Length; i++)
            {
                T owner = owners[i];
                if (owner == null) continue;
                RouteChildren(owner.transform, channel);
            }
        }

        private void RouteUi()
        {
            UIManager ui = UIManager.Instance;
            if (ui == null)
            {
                ui = Object.FindAnyObjectByType<UIManager>(FindObjectsInactive.Include);
            }
            if (ui == null) return;
            RouteChildren(ui.transform, AudioChannel.Ui);
        }

        private void RouteChildren(Transform root, AudioChannel channel)
        {
            root.GetComponentsInChildren(true, _childSources);
            for (int i = 0; i < _childSources.Count; i++)
            {
                AudioMixRouting.Apply(_childSources[i], channel);
            }
            _childSources.Clear();
        }

        /// <summary>
        /// Всё, что не опознано выше (быт домов, будущие системы), уходит в эффекты:
        /// ни один источник не должен остаться вне микшера.
        /// </summary>
        private bool RouteRemainingToSfx()
        {
            int end = Mathf.Min(_remainingIndex + 128, _remainingSources.Length);
            for (; _remainingIndex < end; _remainingIndex++)
            {
                AudioSource source = _remainingSources[_remainingIndex];
                if (source == null || source.outputAudioMixerGroup != null) continue;
                AudioMixRouting.Apply(source, AudioChannel.Sfx);
            }
            if (end < _remainingSources.Length) return false;
            _remainingSources = null;
            return true;
        }
    }
}
