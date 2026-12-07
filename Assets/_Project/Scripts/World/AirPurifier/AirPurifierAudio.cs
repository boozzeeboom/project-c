// AirPurifierAudio.cs (T-AIRP01) — ближний звук воздухоочистителя.
// Три пространственные петли (приём, фильтры, турбины) и два акцента
// (хлопок заслонки, сброс давления). Дальность линейная: у машины слышно
// гул вблизи и он уходит в фон на 40–55 м. Микшер — общий SFX проекта.

using ProjectC.Audio;
using UnityEngine;

namespace ProjectC.World.AirPurifier
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(AirPurifierMechanism))]
    public sealed class AirPurifierAudio : MonoBehaviour
    {
        private const string ResourceFolder = "Audio/Machines/AirPurifier/";

        [Header("Клипы")]
        [SerializeField] private AudioClip _intakeLoop;
        [SerializeField] private AudioClip _filterLoop;
        [SerializeField] private AudioClip _turbineLoop;
        [SerializeField] private AudioClip _damperClank;
        [SerializeField] private AudioClip _ventRelease;

        [Header("Источники (создаются, если пусто)")]
        [SerializeField] private AudioSource _intakeSource;
        [SerializeField] private AudioSource _filterSource;
        [SerializeField] private AudioSource _turbineSource;
        [SerializeField] private AudioSource _damperSource;
        [SerializeField] private AudioSource _ventSource;

        [Header("Громкость (F11)")]
        [Range(0f, 1f)] [SerializeField] private float _intakeVolume = 0.55f;
        [Range(0f, 1f)] [SerializeField] private float _filterVolume = 0.28f;
        [Range(0f, 1f)] [SerializeField] private float _turbineVolume = 0.45f;
        [Range(0f, 1f)] [SerializeField] private float _damperVolume = 0.55f;
        [Range(0f, 1f)] [SerializeField] private float _ventVolume = 0.45f;

        [Header("Акценты")]
        [Tooltip("Интервал случайного сброса давления, секунды.")]
        [SerializeField] private Vector2 _ventInterval = new Vector2(14f, 30f);
        [Tooltip("Не чаще одного хлопка заслонки в этот интервал, секунды.")]
        [Min(0f)] [SerializeField] private float _damperMinInterval = 1.2f;

        private AirPurifierMechanism _mechanism;
        private float _nextVent;
        private float _lastDamper;
        private bool _subscribed;

        public float MasterVolume { get; set; } = 1f;
        public bool HasAllClips => _intakeLoop != null && _filterLoop != null && _turbineLoop != null &&
                                   _damperClank != null && _ventRelease != null;
        public bool HasAllSources => _intakeSource != null && _filterSource != null && _turbineSource != null &&
                                     _damperSource != null && _ventSource != null;

        private void Awake()
        {
            _mechanism = GetComponent<AirPurifierMechanism>();
            if (_intakeSource == null) _intakeSource = CreateLoop("Loop_Intake", new Vector3(0f, 1.6f, 0f), 4f, 46f);
            if (_filterSource == null) _filterSource = CreateLoop("Loop_Filters", new Vector3(0f, 6.2f, 0f), 3f, 40f);
            if (_turbineSource == null) _turbineSource = CreateLoop("Loop_Turbines", new Vector3(0f, 12.4f, 0.6f), 5f, 58f);
            if (_damperSource == null) _damperSource = CreateOneShot("OneShot_Damper", new Vector3(0f, 2.3f, -5.6f), 2f, 32f);
            if (_ventSource == null) _ventSource = CreateOneShot("OneShot_Vent", new Vector3(0f, 15.6f, 2.0f), 4f, 48f);

            ApplyClip(_intakeSource, _intakeLoop, true);
            ApplyClip(_filterSource, _filterLoop, true);
            ApplyClip(_turbineSource, _turbineLoop, true);
            ApplyClip(_damperSource, _damperClank, false);
            ApplyClip(_ventSource, _ventRelease, false);
            if (_damperSource != null) _damperSource.volume = _damperVolume * MasterVolume;
            if (_ventSource != null) _ventSource.volume = _ventVolume * MasterVolume;
        }

        private void OnEnable()
        {
            if (_mechanism != null && !_subscribed)
            {
                _mechanism.DamperClosed += HandleDamperClosed;
                _subscribed = true;
            }
        }

        private void OnDisable()
        {
            if (_mechanism != null && _subscribed)
            {
                _mechanism.DamperClosed -= HandleDamperClosed;
                _subscribed = false;
            }
        }

        private void Start()
        {
            StartLoop(_intakeSource);
            StartLoop(_filterSource);
            StartLoop(_turbineSource);
            _nextVent = Time.time + Random.Range(_ventInterval.x, _ventInterval.y);
        }

        private void Update()
        {
            if (_mechanism != null && !_mechanism.Running) return;
            if (Time.time < _nextVent) return;
            _nextVent = Time.time + Random.Range(_ventInterval.x, _ventInterval.y);
            if (_ventSource != null && _ventSource.clip != null)
                _ventSource.Play();
        }

        private void HandleDamperClosed(int index)
        {
            if (_damperSource == null || _damperSource.clip == null) return;
            if (Time.time - _lastDamper < _damperMinInterval) return;
            _lastDamper = Time.time;
            _damperSource.pitch = Random.Range(0.94f, 1.06f);
            _damperSource.Play();
        }

        private AudioSource CreateLoop(string sourceName, Vector3 localPosition, float minDistance, float maxDistance)
        {
            return CreateSource(sourceName, localPosition, minDistance, maxDistance, true);
        }

        private AudioSource CreateOneShot(string sourceName, Vector3 localPosition, float minDistance, float maxDistance)
        {
            return CreateSource(sourceName, localPosition, minDistance, maxDistance, false);
        }

        private AudioSource CreateSource(string sourceName, Vector3 localPosition, float minDistance, float maxDistance, bool loop)
        {
            var go = new GameObject(sourceName);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPosition;
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = Mathf.Max(1f, minDistance);
            source.maxDistance = Mathf.Max(source.minDistance + 1f, maxDistance);
            AudioMixRouting.Apply(source, AudioChannel.Sfx);
            return source;
        }

        private static void ApplyClip(AudioSource source, AudioClip clip, bool loop)
        {
            if (source == null) return;
            source.clip = clip;
            source.loop = loop;
            source.playOnAwake = false;
        }

        private void StartLoop(AudioSource source)
        {
            if (source == null || source.clip == null) return;
            source.volume = VolumeFor(source) * MasterVolume;
            source.time = Random.value * Mathf.Max(0.01f, source.clip.length - 0.05f);
            source.Play();
        }

        private float VolumeFor(AudioSource source)
        {
            if (source == _intakeSource) return _intakeVolume;
            if (source == _filterSource) return _filterVolume;
            if (source == _turbineSource) return _turbineVolume;
            if (source == _damperSource) return _damperVolume;
            if (source == _ventSource) return _ventVolume;
            return 0.4f;
        }

        /// <summary>Сборщик префаба: явно привязывает клипы и источники.</summary>
        public void Bind(AudioClip intake, AudioClip filter, AudioClip turbine, AudioClip damper,
                         AudioClip vent, AudioSource intakeSource, AudioSource filterSource,
                         AudioSource turbineSource, AudioSource damperSource, AudioSource ventSource)
        {
            _intakeLoop = intake;
            _filterLoop = filter;
            _turbineLoop = turbine;
            _damperClank = damper;
            _ventRelease = vent;
            _intakeSource = intakeSource;
            _filterSource = filterSource;
            _turbineSource = turbineSource;
            _damperSource = damperSource;
            _ventSource = ventSource;
        }

        /// <summary>Ресурсная папка клипов — для сборщика и валидации.</summary>
        public static string ClipsResourceFolder => ResourceFolder;
    }
}
