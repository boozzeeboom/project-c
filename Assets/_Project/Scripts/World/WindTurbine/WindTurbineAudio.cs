// WindTurbineAudio.cs (T-WINDMILL01) — ближний звук ветряной мельницы.
// Три пространственные петли (ротор, генератор, электрика) и случайные
// акценты (скрип шестерён, стон металла, щелчок реле). Дальность линейная:
// у машины слышно гул и лопасти вблизи, к 40–75 м звук уходит в фон.

using ProjectC.Audio;
using UnityEngine;

namespace ProjectC.World.WindTurbine
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(WindTurbineMechanism))]
    public sealed class WindTurbineAudio : MonoBehaviour
    {
        public const string ClipsResourceFolder = "Audio/Machines/WindTurbine/";

        [Header("Петли")]
        [SerializeField] private AudioClip _rotorLoop;
        [SerializeField] private AudioClip _generatorLoop;
        [SerializeField] private AudioClip _electricalLoop;

        [Header("Акценты")]
        [SerializeField] private AudioClip[] _gearCreaks;
        [SerializeField] private AudioClip[] _metalGroans;
        [SerializeField] private AudioClip[] _relayClicks;

        [Header("Источники (создаются, если пусто)")]
        [SerializeField] private AudioSource _rotorSource;
        [SerializeField] private AudioSource _generatorSource;
        [SerializeField] private AudioSource _electricalSource;
        [SerializeField] private AudioSource _gearSource;
        [SerializeField] private AudioSource _groanSource;
        [SerializeField] private AudioSource _relaySource;

        [Header("Громкость (F11)")]
        [Range(0f, 1f)] [SerializeField] private float _rotorVolume = 0.50f;
        [Range(0f, 1f)] [SerializeField] private float _generatorVolume = 0.34f;
        [Range(0f, 1f)] [SerializeField] private float _electricalVolume = 0.16f;
        [Range(0f, 1f)] [SerializeField] private float _gearVolume = 0.46f;
        [Range(0f, 1f)] [SerializeField] private float _groanVolume = 0.40f;
        [Range(0f, 1f)] [SerializeField] private float _relayVolume = 0.30f;

        [Header("Интервалы акцентов, секунды")]
        [SerializeField] private Vector2 _gearInterval = new Vector2(8f, 18f);
        [SerializeField] private Vector2 _groanInterval = new Vector2(15f, 32f);
        [SerializeField] private Vector2 _relayInterval = new Vector2(10f, 24f);

        private WindTurbineMechanism _mechanism;
        private float _nextGear;
        private float _nextGroan;
        private float _nextRelay;

        public float MasterVolume { get; set; } = 1f;

        public bool HasAllClips =>
            _rotorLoop != null && _generatorLoop != null && _electricalLoop != null &&
            _gearCreaks != null && _gearCreaks.Length > 0 &&
            _metalGroans != null && _metalGroans.Length > 0 &&
            _relayClicks != null && _relayClicks.Length > 0;

        public bool HasAllSources =>
            _rotorSource != null && _generatorSource != null && _electricalSource != null &&
            _gearSource != null && _groanSource != null && _relaySource != null;

        private void Awake()
        {
            _mechanism = GetComponent<WindTurbineMechanism>();
            if (!HasAllSources) CreateMissingSources();
            ApplyClips();
            ApplyVolumes();
        }

        private void Start()
        {
            StartLoop(_rotorSource);
            StartLoop(_generatorSource);
            StartLoop(_electricalSource);
            _nextGear = Time.time + Random.Range(_gearInterval.x, _gearInterval.y);
            _nextGroan = Time.time + Random.Range(_groanInterval.x, _groanInterval.y);
            _nextRelay = Time.time + Random.Range(_relayInterval.x, _relayInterval.y);
        }

        private void Update()
        {
            if (_mechanism != null && !_mechanism.Running) return;

            if (Time.time >= _nextGear)
            {
                _nextGear = Time.time + Random.Range(_gearInterval.x, _gearInterval.y);
                PlayRandom(_gearSource, _gearCreaks, _gearVolume);
            }

            if (Time.time >= _nextGroan)
            {
                _nextGroan = Time.time + Random.Range(_groanInterval.x, _groanInterval.y);
                PlayRandom(_groanSource, _metalGroans, _groanVolume);
            }

            if (Time.time >= _nextRelay)
            {
                _nextRelay = Time.time + Random.Range(_relayInterval.x, _relayInterval.y);
                PlayRandom(_relaySource, _relayClicks, _relayVolume);
            }
        }

        private void CreateMissingSources()
        {
            if (_rotorSource == null)
                _rotorSource = CreateSource("Loop_Rotor", new Vector3(0f, 23.9f, 10.9f), true, 6f, 75f);
            if (_generatorSource == null)
                _generatorSource = CreateSource("Loop_Generator", new Vector3(0f, 4.2f, -6.6f), true, 5f, 48f);
            if (_electricalSource == null)
                _electricalSource = CreateSource("Loop_Electrical", new Vector3(7.1f, 2.2f, -5.2f), true, 3f, 30f);
            if (_gearSource == null)
                _gearSource = CreateSource("OneShot_Gear", new Vector3(0f, 23.4f, 6.2f), false, 4f, 40f);
            if (_groanSource == null)
                _groanSource = CreateSource("OneShot_Groan", new Vector3(0f, 10f, 0f), false, 5f, 38f);
            if (_relaySource == null)
                _relaySource = CreateSource("OneShot_Relay", new Vector3(7.1f, 2.0f, -5.2f), false, 2f, 22f);
        }

        private void ApplyClips()
        {
            ApplyClip(_rotorSource, _rotorLoop, true);
            ApplyClip(_generatorSource, _generatorLoop, true);
            ApplyClip(_electricalSource, _electricalLoop, true);
            ApplyClip(_gearSource, First(_gearCreaks), false);
            ApplyClip(_groanSource, First(_metalGroans), false);
            ApplyClip(_relaySource, First(_relayClicks), false);
        }

        private void ApplyVolumes()
        {
            if (_rotorSource != null) _rotorSource.volume = _rotorVolume * MasterVolume;
            if (_generatorSource != null) _generatorSource.volume = _generatorVolume * MasterVolume;
            if (_electricalSource != null) _electricalSource.volume = _electricalVolume * MasterVolume;
            if (_gearSource != null) _gearSource.volume = _gearVolume * MasterVolume;
            if (_groanSource != null) _groanSource.volume = _groanVolume * MasterVolume;
            if (_relaySource != null) _relaySource.volume = _relayVolume * MasterVolume;
        }

        private static void StartLoop(AudioSource source)
        {
            if (source == null || source.clip == null) return;
            source.time = Random.Range(0f, Mathf.Max(0.01f, source.clip.length - 0.05f));
            source.Play();
        }

        private static void PlayRandom(AudioSource source, AudioClip[] clips, float volume)
        {
            if (source == null || clips == null || clips.Length == 0) return;
            AudioClip clip = clips[Random.Range(0, clips.Length)];
            if (clip == null) return;
            source.clip = clip;
            source.volume = volume;
            source.pitch = Random.Range(0.94f, 1.06f);
            source.Play();
        }

        private static void ApplyClip(AudioSource source, AudioClip clip, bool loop)
        {
            if (source == null) return;
            source.clip = clip;
            source.loop = loop;
        }

        private static AudioClip First(AudioClip[] clips)
        {
            return clips != null && clips.Length > 0 ? clips[0] : null;
        }

        private AudioSource CreateSource(string sourceName, Vector3 localPosition, bool loop,
            float minDistance, float maxDistance)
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

        /// <summary>Сборщик префаба (Editor) наполняет ссылки явно.</summary>
        public void Bind(AudioClip rotorLoop, AudioClip generatorLoop, AudioClip electricalLoop,
            AudioClip[] gearCreaks, AudioClip[] metalGroans, AudioClip[] relayClicks,
            AudioSource rotorSource, AudioSource generatorSource, AudioSource electricalSource,
            AudioSource gearSource, AudioSource groanSource, AudioSource relaySource)
        {
            _rotorLoop = rotorLoop;
            _generatorLoop = generatorLoop;
            _electricalLoop = electricalLoop;
            _gearCreaks = gearCreaks;
            _metalGroans = metalGroans;
            _relayClicks = relayClicks;
            _rotorSource = rotorSource;
            _generatorSource = generatorSource;
            _electricalSource = electricalSource;
            _gearSource = gearSource;
            _groanSource = groanSource;
            _relaySource = relaySource;
            ApplyClips();
            ApplyVolumes();
        }
    }
}
