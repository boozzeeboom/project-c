// WaterStorageAudio.cs (T-WST01) — ближний звук накопителей воды.
// Три пространственные петли (насосы, вода, низкий гул резервуаров) и четыре
// акцента (шипение клапана, стук трубы, скрип и лязг заслонок). Дальность
// линейная: у сооружения слышно вблизи, к 40–55 м звук уходит в фон.

using ProjectC.Audio;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.World.WaterStorage
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(WaterStorageMechanism))]
    public sealed class WaterStorageAudio : MonoBehaviour
    {
        private const string ResourceFolder = "Audio/Machines/WaterStorage/";

        [Header("Петли")]
        [SerializeField] private AudioClip _pumpHumLoop;
        [SerializeField] private AudioClip _waterTrickleLoop;
        [SerializeField] private AudioClip _reservoirRumbleLoop;

        [Header("Акценты")]
        [SerializeField] private AudioClip _valveHiss;
        [SerializeField] private AudioClip _pipeKnock;
        [SerializeField] private AudioClip _damperCreak;
        [SerializeField] private AudioClip _damperClank;

        [Header("Источники (создаются, если пусто)")]
        [SerializeField] private AudioSource _pumpSource;
        [SerializeField] private AudioSource _waterSource;
        [SerializeField] private AudioSource _rumbleSource;
        [SerializeField] private AudioSource _hissSource;
        [SerializeField] private AudioSource _knockSource;
        [SerializeField] private AudioSource _creakSource;
        [SerializeField] private AudioSource _clankSource;

        [Header("Громкость (F11)")]
        [Range(0f, 1f)] [SerializeField] private float _pumpVolume = 0.55f;
        [Range(0f, 1f)] [SerializeField] private float _waterVolume = 0.30f;
        [Range(0f, 1f)] [SerializeField] private float _rumbleVolume = 0.26f;
        [Range(0f, 1f)] [SerializeField] private float _hissVolume = 0.45f;
        [Range(0f, 1f)] [SerializeField] private float _knockVolume = 0.42f;
        [Range(0f, 1f)] [SerializeField] private float _creakVolume = 0.42f;
        [Range(0f, 1f)] [SerializeField] private float _clankVolume = 0.52f;

        [Header("Акценты по времени")]
        [Tooltip("Интервал случайного шипения клапана, секунды.")]
        [SerializeField] private Vector2 _hissInterval = new Vector2(18f, 42f);

        [Tooltip("Интервал случайного стука трубы, секунды.")]
        [SerializeField] private Vector2 _knockInterval = new Vector2(9f, 24f);

        [Tooltip("Не чаще одного скрипа/лязга заслонки в этот интервал, секунды.")]
        [Min(0f)] [SerializeField] private float _damperMinInterval = 1.1f;

        private WaterStorageMechanism _mechanism;
        private float _nextHiss;
        private float _nextKnock;
        private float _lastDamper;
        private bool _subscribed;

        // T-SOUND17: реестр живых накопителей и общий множитель из F11 («Город»).
        private static readonly HashSet<WaterStorageAudio> Live = new HashSet<WaterStorageAudio>();
        private static float _globalVolume = 1f;
        private float _masterVolume = 1f;

        public float MasterVolume
        {
            get => _masterVolume;
            set
            {
                _masterVolume = Mathf.Max(0f, value);
                ApplyVolumes();
            }
        }

        /// <summary>T-SOUND17: общий множитель громкости водонакопителей из F11.</summary>
        public static float GlobalVolume
        {
            get => _globalVolume;
            set
            {
                float clamped = Mathf.Max(0f, value);
                if (Mathf.Approximately(clamped, _globalVolume)) return;
                _globalVolume = clamped;
                foreach (var audio in Live)
                    if (audio != null) audio.ApplyVolumes();
            }
        }

        public static int LiveCount => Live.Count;

        private float EffectiveVolume => _masterVolume * _globalVolume;

        private void ApplyVolumes()
        {
            if (_pumpSource != null) _pumpSource.volume = Mathf.Clamp01(_pumpVolume * EffectiveVolume);
            if (_waterSource != null) _waterSource.volume = Mathf.Clamp01(_waterVolume * EffectiveVolume);
            if (_rumbleSource != null) _rumbleSource.volume = Mathf.Clamp01(_rumbleVolume * EffectiveVolume);
            if (_hissSource != null) _hissSource.volume = Mathf.Clamp01(_hissVolume * EffectiveVolume);
            if (_knockSource != null) _knockSource.volume = Mathf.Clamp01(_knockVolume * EffectiveVolume);
            if (_creakSource != null) _creakSource.volume = Mathf.Clamp01(_creakVolume * EffectiveVolume);
            if (_clankSource != null) _clankSource.volume = Mathf.Clamp01(_clankVolume * EffectiveVolume);
        }

        public bool HasAllClips => _pumpHumLoop != null && _waterTrickleLoop != null &&
                                   _reservoirRumbleLoop != null && _valveHiss != null &&
                                   _pipeKnock != null && _damperCreak != null && _damperClank != null;

        public bool HasAllSources => _pumpSource != null && _waterSource != null &&
                                     _rumbleSource != null && _hissSource != null &&
                                     _knockSource != null && _creakSource != null && _clankSource != null;

        private void Awake()
        {
            _mechanism = GetComponent<WaterStorageMechanism>();

            if (_pumpSource == null) _pumpSource = CreateSource("Loop_Pumps", new Vector3(0f, 2.2f, -3.5f), 4f, 46f, true);
            if (_waterSource == null) _waterSource = CreateSource("Loop_Water", new Vector3(-2.5f, 7.8f, -2.5f), 3f, 40f, true);
            if (_rumbleSource == null) _rumbleSource = CreateSource("Loop_Reservoirs", new Vector3(4.3f, 6.9f, 4.3f), 5f, 55f, true);
            if (_hissSource == null) _hissSource = CreateSource("OneShot_ValveHiss", new Vector3(0f, 5.0f, 8.4f), 3f, 38f, false);
            if (_knockSource == null) _knockSource = CreateSource("OneShot_PipeKnock", new Vector3(0f, 2.6f, -3.0f), 2f, 32f, false);
            if (_creakSource == null) _creakSource = CreateSource("OneShot_DamperCreak", new Vector3(0f, 2.9f, 8.8f), 2f, 34f, false);
            if (_clankSource == null) _clankSource = CreateSource("OneShot_DamperClank", new Vector3(0f, 4.4f, 8.8f), 2f, 36f, false);

            ApplyClip(_pumpSource, _pumpHumLoop, true);
            ApplyClip(_waterSource, _waterTrickleLoop, true);
            ApplyClip(_rumbleSource, _reservoirRumbleLoop, true);
            ApplyClip(_hissSource, _valveHiss, false);
            ApplyClip(_knockSource, _pipeKnock, false);
            ApplyClip(_creakSource, _damperCreak, false);
            ApplyClip(_clankSource, _damperClank, false);
        }

        private void OnEnable()
        {
            Live.Add(this);
            StationAudioDirector.Register(this, transform,
                new[] { _pumpSource, _waterSource, _rumbleSource, _hissSource, _knockSource, _creakSource, _clankSource });
            if (_mechanism != null && !_subscribed)
            {
                _mechanism.DamperCreak += HandleDamperCreak;
                _mechanism.DamperClosed += HandleDamperClosed;
                _subscribed = true;
            }
        }

        private void OnDisable()
        {
            Live.Remove(this);
            StationAudioDirector.Unregister(this);
            if (_mechanism != null && _subscribed)
            {
                _mechanism.DamperCreak -= HandleDamperCreak;
                _mechanism.DamperClosed -= HandleDamperClosed;
                _subscribed = false;
            }
        }

        private void Start()
        {
            StartLoop(_pumpSource, _pumpVolume);
            StartLoop(_waterSource, _waterVolume);
            StartLoop(_rumbleSource, _rumbleVolume);
            // T-PERF64: дистанционный гейт — дальние петли не тратят голоса FMOD.
            StationAudioDirector.Register(this, transform,
                new[] { _pumpSource, _waterSource, _rumbleSource, _hissSource, _knockSource, _creakSource, _clankSource });
            _nextHiss = Time.time + Random.Range(_hissInterval.x, _hissInterval.y);
            _nextKnock = Time.time + Random.Range(_knockInterval.x, _knockInterval.y);
        }

        private void Update()
        {
            if (Time.time >= _nextHiss)
            {
                _nextHiss = Time.time + Random.Range(_hissInterval.x, _hissInterval.y);
                PlayRandom(_hissSource, _hissVolume, 0.94f, 1.04f);
            }

            if (Time.time >= _nextKnock)
            {
                _nextKnock = Time.time + Random.Range(_knockInterval.x, _knockInterval.y);
                PlayRandom(_knockSource, _knockVolume, 0.92f, 1.02f);
            }
        }

        private void HandleDamperCreak(int index)
        {
            if (Time.time - _lastDamper < _damperMinInterval) return;
            _lastDamper = Time.time;
            PlayRandom(_creakSource, _creakVolume, 0.9f, 1.04f);
        }

        private void HandleDamperClosed(int index)
        {
            if (Time.time - _lastDamper < _damperMinInterval) return;
            _lastDamper = Time.time;
            PlayRandom(_clankSource, _clankVolume, 0.94f, 1.03f);
        }

        private void PlayRandom(AudioSource source, float volume, float pitchMin, float pitchMax)
        {
            if (source == null || source.clip == null || !source.enabled) return;
            source.volume = Mathf.Clamp01(volume * EffectiveVolume);
            source.pitch = Random.Range(pitchMin, pitchMax);
            source.Play();
        }

        private void StartLoop(AudioSource source, float volume)
        {
            if (source == null || source.clip == null || !source.enabled) return;
            source.volume = Mathf.Clamp01(volume * EffectiveVolume);
            source.time = Random.value * Mathf.Max(0.01f, source.clip.length - 0.05f);
            source.Play();
        }

        private AudioSource CreateSource(string sourceName, Vector3 localPosition, float minDistance,
                                         float maxDistance, bool loop)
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

        /// <summary>Сборщик префаба: явно привязывает клипы и источники.</summary>
        public void Bind(AudioClip pumpHum, AudioClip waterTrickle, AudioClip rumble,
                         AudioClip hiss, AudioClip knock, AudioClip creak, AudioClip clank,
                         AudioSource pumpSource, AudioSource waterSource, AudioSource rumbleSource,
                         AudioSource hissSource, AudioSource knockSource,
                         AudioSource creakSource, AudioSource clankSource)
        {
            _pumpHumLoop = pumpHum;
            _waterTrickleLoop = waterTrickle;
            _reservoirRumbleLoop = rumble;
            _valveHiss = hiss;
            _pipeKnock = knock;
            _damperCreak = creak;
            _damperClank = clank;
            _pumpSource = pumpSource;
            _waterSource = waterSource;
            _rumbleSource = rumbleSource;
            _hissSource = hissSource;
            _knockSource = knockSource;
            _creakSource = creakSource;
            _clankSource = clankSource;
        }

        /// <summary>Ресурсная папка клипов — для сборщика и валидации.</summary>
        public static string ClipsResourceFolder => ResourceFolder;
    }
}
