using ProjectC.Audio;
using UnityEngine;

namespace ProjectC.World.Steamworks
{
    /// <summary>
    /// T-STEAM50: ближний пространственный звук здания — петля механизма
    /// и редкие акценты (клапан, пар, удар). Линейный спад: у стены слышно
    /// отчётливо, на 25–55 м уходит в фон. Микшер — общий SFX проекта.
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

        public float MasterVolume { get; set; } = 1f;
        public bool HasLoop => _loop != null;
        public bool HasAccents => _accents != null && _accents.Length > 0;

        private void Awake()
        {
            _loopSource = CreateSource("Loop", _loop, true, _loopVolume);
            _accentSource = CreateSource("Accents", null, false, _accentVolume);
        }

        private void Start()
        {
            if (_loopSource != null && _loopSource.clip != null)
            {
                _loopSource.volume = _loopVolume * MasterVolume;
                _loopSource.Play();
            }
            ScheduleAccent();
        }

        private void Update()
        {
            if (_accentSource == null || _accents == null || _accents.Length == 0) return;
            if (Time.time < _nextAccent) return;

            _accentSource.clip = _accents[Random.Range(0, _accents.Length)];
            _accentSource.pitch = Random.Range(0.94f, 1.06f);
            _accentSource.volume = _accentVolume * MasterVolume;
            _accentSource.Play();
            ScheduleAccent();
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
        }
    }
}
