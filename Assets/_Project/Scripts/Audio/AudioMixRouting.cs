// Project C: Audio Mix Routing (T-SOUND09)
// Единая точка доступа к общему микшеру проекта. Микшер лежит в Resources,
// поэтому ссылку не нужно тянуть через сцены и префабы.
using ProjectC.Core;
using ProjectC.UI;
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

        private float _nextScan;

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
            if (Time.unscaledTime < _nextScan) return;
            _nextScan = Time.unscaledTime + ScanInterval;
            Scan();
        }

        private void Scan()
        {
            if (!AudioMixRouting.Ready) return;

            RouteAll<DistantMusicDirector>(AudioChannel.Music);
            RouteAll<WorldSfxPool>(AudioChannel.Sfx);
            RouteAll<ShipFlyoverAudio>(AudioChannel.Sfx);
            RouteAll<ShipAntiGravityAudio>(AudioChannel.Sfx);
            RouteAll<AmbientZone>(AudioChannel.Sfx);
            RouteAll<AmbientBed>(AudioChannel.Sfx);
            RouteAll<FootstepAudioController>(AudioChannel.Sfx);
            RouteAll<PortDispatcher>(AudioChannel.Voice);
            RouteUi();
            RouteRemainingToSfx();
        }

        private static void RouteAll<T>(AudioChannel channel) where T : Component
        {
            T[] owners = Object.FindObjectsByType<T>(FindObjectsInactive.Include);
            for (int i = 0; i < owners.Length; i++)
            {
                T owner = owners[i];
                if (owner == null) continue;
                RouteChildren(owner.transform, channel);
            }
        }

        private static void RouteUi()
        {
            UIManager ui = UIManager.Instance;
            if (ui == null)
            {
                ui = Object.FindAnyObjectByType<UIManager>(FindObjectsInactive.Include);
            }
            if (ui == null) return;
            RouteChildren(ui.transform, AudioChannel.Ui);
        }

        private static void RouteChildren(Transform root, AudioChannel channel)
        {
            AudioSource[] sources = root.GetComponentsInChildren<AudioSource>(true);
            for (int i = 0; i < sources.Length; i++)
            {
                AudioMixRouting.Apply(sources[i], channel);
            }
        }

        /// <summary>
        /// Всё, что не опознано выше (быт домов, будущие системы), уходит в эффекты:
        /// ни один источник не должен остаться вне микшера.
        /// </summary>
        private static void RouteRemainingToSfx()
        {
            AudioSource[] sources = Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include);
            for (int i = 0; i < sources.Length; i++)
            {
                AudioSource source = sources[i];
                if (source == null || source.outputAudioMixerGroup != null) continue;
                AudioMixRouting.Apply(source, AudioChannel.Sfx);
            }
        }
    }
}
