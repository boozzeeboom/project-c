using ProjectC.Audio;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.World.Steamworks
{
    /// <summary>
    /// T-STEAM50: ближний пространственный звук здания — петля механизма
    /// и редкие акценты (клапан, пар, удар). Линейный спад: у стены слышно
    /// отчётливо, на 10–20 м уходит в фон. Микшер — общий SFX проекта.
    /// T-STEAM52: громкость подчиняется шине «Быт домов» из F11.
    /// T-PERF40: своих Update больше нет. Петля играет только у домов рядом с игроком
    /// (SteamworksAudioDirector); дальние источники выключены и не грузят FMOD.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SteamworksAmbientAudio : MonoBehaviour
    {
        [Header("Клипы")]
        [SerializeField] private AudioClip _loop;
        [SerializeField] private AudioClip[] _accents = new AudioClip[0];

        [Header("Громкость")]
        [Range(0f, 1f)] [SerializeField] private float _loopVolume = 0.52f;
        [Range(0f, 1f)] [SerializeField] private float _accentVolume = 0.42f;

        [Header("Дальность")]
        [Min(1f)] [SerializeField] private float _minDistance = 3f;
        [Min(2f)] [SerializeField] private float _maxDistance = 38f;

        [Header("Акценты")]
        [SerializeField] private Vector2 _accentInterval = new Vector2(10f, 24f);

        private AudioSource _loopSource;
        private AudioSource _accentSource;
        private float _nextAccent;

        private static readonly HashSet<SteamworksAmbientAudio> Live =
            new HashSet<SteamworksAmbientAudio>();
        private static float _globalVolume = 1f;

        private float _masterVolume = 1f;
        private Transform _transform;
        private float _nearRadiusSqr;
        private float _farRadiusSqr;

        /// <summary>Петля сейчас играет (дом в радиусе слышимости).</summary>
        internal bool IsAudible { get; private set; }
        internal int DirectorLiveIndex { get; set; } = -1;
        internal int DirectorAudibleIndex { get; set; } = -1;
        internal Transform CachedTransform => _transform != null ? _transform : (_transform = transform);

        /// <summary>Радиус включения: чуть дальше слышимого хвоста петли.</summary>
        private float NearRadius => Mathf.Max(2f, _maxDistance) + 8f;

        /// <summary>Радиус выключения: гистерезис, чтобы быстрый полёт не дёргал петлю.</summary>
        private float FarRadius => NearRadius + 40f;

        /// <summary>Живые здания — для строки F11 и общего множителя.</summary>
        public static int LiveCount => Live.Count;

        /// <summary>Общий множитель «Быт домов ×» × мастер (его пишет WorldAmbienceDirector).</summary>
        public static float GlobalVolume
        {
            get => _globalVolume;
            set
            {
                float clamped = Mathf.Clamp01(value);
                if (Mathf.Approximately(clamped, _globalVolume)) return;
                _globalVolume = clamped;
                foreach (var audio in Live)
                {
                    if (audio != null && audio.IsAudible) audio.ApplyVolume();
                }
            }
        }

        public float MasterVolume
        {
            get => _masterVolume;
            set
            {
                _masterVolume = Mathf.Max(0f, value);
                ApplyVolume();
            }
        }

        public bool HasLoop => _loop != null;
        public bool HasAccents => _accents != null && _accents.Length > 0;

        private void OnEnable()
        {
            Live.Add(this);
            ApplyVolume();
        }

        private void OnDisable()
        {
            Live.Remove(this);
            SteamworksAudioDirector.Unregister(this);
        }

        private void Awake()
        {
            _transform = transform;
            CacheRadii();
            _loopSource = CreateSource("Loop", _loop, true, _loopVolume);
            _accentSource = CreateSource("Accents", null, false, _accentVolume);
            SetAudible(false);
            ApplyVolume();
        }

        private void CacheRadii()
        {
            float near = NearRadius;
            float far = FarRadius;
            _nearRadiusSqr = near * near;
            _farRadiusSqr = far * far;
        }

        private void Start()
        {
            SteamworksAudioDirector.EnsureExists();
            if (!SteamworksAudioDirector.Register(this)) SetAudible(true);
        }

        /// <summary>Вызов директора: включение/выключение петли по дистанции с гистерезисом.</summary>
        internal void UpdateAudibility(float distance)
        {
            bool want = IsAudible ? distance <= FarRadius : distance <= NearRadius;
            if (want != IsAudible) SetAudible(want);
        }

        internal bool UpdateAudibilitySqr(float distanceSqr)
        {
            if (_nearRadiusSqr <= 0f) CacheRadii();
            bool want = IsAudible ? distanceSqr <= _farRadiusSqr : distanceSqr <= _nearRadiusSqr;
            if (want != IsAudible) SetAudible(want);
            return IsAudible;
        }

        /// <summary>Вызов директора: редкие акценты, только пока дом слышно.</summary>
        internal void TickAccents(float time)
        {
            if (_accentSource == null || _accents == null || _accents.Length == 0) return;
            if (time < _nextAccent) return;

            _accentSource.clip = _accents[Random.Range(0, _accents.Length)];
            _accentSource.pitch = Random.Range(0.94f, 1.06f);
            ApplyVolume();
            _accentSource.Play();
            ScheduleAccent();
        }

        private void SetAudible(bool audible)
        {
            IsAudible = audible;
            if (_loopSource != null)
            {
                _loopSource.enabled = audible;
                if (audible)
                {
                    ApplyVolume();
                    if (_loopSource.clip != null) _loopSource.Play();
                }
                else
                {
                    _loopSource.Stop();
                }
            }

            if (_accentSource != null)
            {
                _accentSource.enabled = audible;
                if (!audible) _accentSource.Stop();
                else ScheduleAccent();
            }
        }

        private void ScheduleAccent()
        {
            _nextAccent = Time.time + Random.Range(_accentInterval.x, _accentInterval.y);
        }

        private AudioSource CreateSource(string sourceName, AudioClip clip, bool loop, float volume)
        {
            var go = new GameObject(sourceName);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.clip = clip;
            source.volume = volume * MasterVolume;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = Mathf.Max(1f, _minDistance);
            source.maxDistance = Mathf.Max(source.minDistance + 1f, _maxDistance);
            AudioMixRouting.Apply(source, AudioChannel.Sfx);
            return source;
        }

        private void ApplyVolume()
        {
            float gain = _masterVolume * _globalVolume;
            if (_loopSource != null) _loopSource.volume = _loopVolume * gain;
            if (_accentSource != null) _accentSource.volume = _accentVolume * gain;
        }

        /// <summary>Настройка из Editor-сборщика префаба.</summary>
        public void Bind(AudioClip loop, AudioClip[] accents, float minDistance, float maxDistance,
                         float loopVolume, float accentVolume)
        {
            _loop = loop;
            _accents = accents ?? new AudioClip[0];
            _minDistance = Mathf.Max(1f, minDistance);
            _maxDistance = Mathf.Max(_minDistance + 1f, maxDistance);
            _loopVolume = Mathf.Clamp01(loopVolume);
            _accentVolume = Mathf.Clamp01(accentVolume);
            CacheRadii();
        }
    }
}
