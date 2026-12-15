// SatelliteDishAudio.cs (T-SATD01) — ближний звук коммуникационной тарелки.
// Три пространственные петли (сервоприводы, машинный зал, пар) и четыре
// акцента (лязг редуктора, сброс пара, радиопомехи, скрип конструкции).
// Дальности рассчитаны на сооружение высотой ~246 м: у основания и у
// поворотного узла слышно отчётливо, к 120–170 м звук уходит в фон.

using ProjectC.Audio;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.World.Communications
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SatelliteDishMechanism))]
    public sealed class SatelliteDishAudio : MonoBehaviour
    {
        private const string ResourceFolder = "Audio/Machines/SatelliteDish/";

        [Header("Клипы")]
        [SerializeField] private AudioClip _servoLoop;
        [SerializeField] private AudioClip _machineryLoop;
        [SerializeField] private AudioClip _steamLoop;
        [SerializeField] private AudioClip _gearClank;
        [SerializeField] private AudioClip _steamVent;
        [SerializeField] private AudioClip _radioStatic;
        [SerializeField] private AudioClip _structureCreak;

        [Header("Источники (создаются, если пусто)")]
        [SerializeField] private AudioSource _servoSource;
        [SerializeField] private AudioSource _machinerySource;
        [SerializeField] private AudioSource _steamSource;
        [SerializeField] private AudioSource _gearSource;
        [SerializeField] private AudioSource _ventSource;
        [SerializeField] private AudioSource _radioSource;
        [SerializeField] private AudioSource _creakSource;

        [Header("Громкость (F11)")]
        [Range(0f, 1f)] [SerializeField] private float _servoVolume = 0.55f;
        [Range(0f, 1f)] [SerializeField] private float _machineryVolume = 0.48f;
        [Range(0f, 1f)] [SerializeField] private float _steamVolume = 0.30f;
        [Range(0f, 1f)] [SerializeField] private float _gearVolume = 0.62f;
        [Range(0f, 1f)] [SerializeField] private float _ventVolume = 0.52f;
        [Range(0f, 1f)] [SerializeField] private float _radioVolume = 0.36f;
        [Range(0f, 1f)] [SerializeField] private float _creakVolume = 0.42f;

        [Header("Акценты")]
        [Tooltip("Не чаще одного лязга редуктора в этот интервал, секунды.")]
        [Min(0f)] [SerializeField] private float _gearMinInterval = 3.5f;
        [Tooltip("Не чаще одного сброса пара/скрипа в этот интервал, секунды.")]
        [Min(0f)] [SerializeField] private float _ventMinInterval = 4.5f;
        [Tooltip("Случайный скрип конструкции, интервал в секундах.")]
        [SerializeField] private Vector2 _creakInterval = new Vector2(34f, 72f);

        private SatelliteDishMechanism _mechanism;
        private float _lastGear;
        private float _lastVent;
        private float _nextCreak;
        private int _ventAlternate;
        private bool _subscribed;

        // T-SOUND17: реестр живых тарелок и общий множитель из F11 («Город»).
        private static readonly HashSet<SatelliteDishAudio> Live = new HashSet<SatelliteDishAudio>();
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

        /// <summary>T-SOUND17: общий множитель громкости тарелки спутника из F11.</summary>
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
            if (_servoSource != null) _servoSource.volume = Mathf.Clamp01(_servoVolume * EffectiveVolume);
            if (_machinerySource != null) _machinerySource.volume = Mathf.Clamp01(_machineryVolume * EffectiveVolume);
            if (_steamSource != null) _steamSource.volume = Mathf.Clamp01(_steamVolume * EffectiveVolume);
        }

        public bool HasAllClips => _servoLoop != null && _machineryLoop != null && _steamLoop != null &&
                                   _gearClank != null && _steamVent != null && _radioStatic != null &&
                                   _structureCreak != null;

        public bool HasAllSources => _servoSource != null && _machinerySource != null &&
                                     _steamSource != null && _gearSource != null && _ventSource != null &&
                                     _radioSource != null && _creakSource != null;

        private void Awake()
        {
            _mechanism = GetComponent<SatelliteDishMechanism>();

            if (_servoSource == null) _servoSource = CreateLoop("Loop_Servo", new Vector3(0f, 196f, 0f), 10f, 150f);
            if (_machinerySource == null) _machinerySource = CreateLoop("Loop_Machinery", new Vector3(0f, 88f, 0f), 12f, 170f);
            if (_steamSource == null) _steamSource = CreateLoop("Loop_Steam", new Vector3(0f, 32f, 0f), 8f, 110f);
            if (_gearSource == null) _gearSource = CreateOneShot("OneShot_GearClank", new Vector3(0f, 186f, 0f), 6f, 120f);
            if (_ventSource == null) _ventSource = CreateOneShot("OneShot_SteamVent", new Vector3(0f, 36f, 0f), 6f, 110f);
            if (_radioSource == null) _radioSource = CreateOneShot("OneShot_Radio", new Vector3(0f, 120f, 0f), 4f, 80f);
            if (_creakSource == null) _creakSource = CreateOneShot("OneShot_Creak", new Vector3(0f, 214f, 0f), 8f, 140f);

            ApplyClip(_servoSource, _servoLoop, true);
            ApplyClip(_machinerySource, _machineryLoop, true);
            ApplyClip(_steamSource, _steamLoop, true);
            ApplyClip(_gearSource, _gearClank, false);
            ApplyClip(_ventSource, _steamVent, false);
            ApplyClip(_radioSource, _radioStatic, false);
            ApplyClip(_creakSource, _structureCreak, false);
        }

        private void OnEnable()
        {
            Live.Add(this);
            StationAudioDirector.Register(this, transform,
                new[] { _servoSource, _machinerySource, _steamSource, _gearSource, _ventSource, _radioSource, _creakSource });
            if (_mechanism != null && !_subscribed)
            {
                _mechanism.DirectionReversed += HandleDirectionReversed;
                _mechanism.ElevationLimitReached += HandleElevationLimit;
                _mechanism.TransmissionPulse += HandleTransmission;
                _subscribed = true;
            }
        }

        private void OnDisable()
        {
            Live.Remove(this);
            StationAudioDirector.Unregister(this);
            if (_mechanism != null && _subscribed)
            {
                _mechanism.DirectionReversed -= HandleDirectionReversed;
                _mechanism.ElevationLimitReached -= HandleElevationLimit;
                _mechanism.TransmissionPulse -= HandleTransmission;
                _subscribed = false;
            }
        }

        private void Start()
        {
            StartLoop(_servoSource);
            StartLoop(_machinerySource);
            StartLoop(_steamSource);
            // T-PERF64: дистанционный гейт — дальние петли не тратят голоса FMOD.
            StationAudioDirector.Register(this, transform,
                new[] { _servoSource, _machinerySource, _steamSource, _gearSource, _ventSource, _radioSource, _creakSource });
            _nextCreak = Time.time + Random.Range(_creakInterval.x, _creakInterval.y);
        }

        private void Update()
        {
            if (_mechanism != null && !_mechanism.Running) return;
            if (Time.time < _nextCreak) return;
            _nextCreak = Time.time + Random.Range(_creakInterval.x, _creakInterval.y);
            PlayOneShot(_creakSource, _creakVolume, 0.82f, 1.02f);
        }

        private void HandleDirectionReversed()
        {
            if (Time.time - _lastGear < _gearMinInterval) return;
            _lastGear = Time.time;
            PlayOneShot(_gearSource, _gearVolume, 0.88f, 1.05f);
        }

        private void HandleElevationLimit(float elevation)
        {
            if (Time.time - _lastVent < _ventMinInterval) return;
            _lastVent = Time.time;

            if ((_ventAlternate++ & 1) == 0)
                PlayOneShot(_ventSource, _ventVolume, 0.90f, 1.04f);
            else
                PlayOneShot(_creakSource, _creakVolume, 0.76f, 0.94f);
        }

        private void HandleTransmission()
        {
            PlayOneShot(_radioSource, _radioVolume, 0.94f, 1.08f);
        }

        private void PlayOneShot(AudioSource source, float volume, float pitchMin, float pitchMax)
        {
            if (source == null || source.clip == null || !source.enabled) return;
            source.volume = Mathf.Clamp01(volume * EffectiveVolume);
            source.pitch = Random.Range(pitchMin, pitchMax);
            source.Play();
        }

        private AudioSource CreateLoop(string sourceName, Vector3 localPosition, float minDistance, float maxDistance)
        {
            return CreateSource(sourceName, localPosition, minDistance, maxDistance, true);
        }

        private AudioSource CreateOneShot(string sourceName, Vector3 localPosition, float minDistance, float maxDistance)
        {
            return CreateSource(sourceName, localPosition, minDistance, maxDistance, false);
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

        private void StartLoop(AudioSource source)
        {
            if (source == null || source.clip == null || !source.enabled) return;
            source.volume = Mathf.Clamp01(VolumeFor(source) * EffectiveVolume);
            source.time = Random.value * Mathf.Max(0.01f, source.clip.length - 0.05f);
            source.Play();
        }

        private float VolumeFor(AudioSource source)
        {
            if (source == _servoSource) return _servoVolume;
            if (source == _machinerySource) return _machineryVolume;
            if (source == _steamSource) return _steamVolume;
            if (source == _gearSource) return _gearVolume;
            if (source == _ventSource) return _ventVolume;
            if (source == _radioSource) return _radioVolume;
            if (source == _creakSource) return _creakVolume;
            return 0.4f;
        }

        /// <summary>Сборщик префаба: явно привязывает клипы и источники.</summary>
        public void Bind(AudioClip servo, AudioClip machinery, AudioClip steam, AudioClip gear,
                         AudioClip vent, AudioClip radio, AudioClip creak,
                         AudioSource servoSource, AudioSource machinerySource, AudioSource steamSource,
                         AudioSource gearSource, AudioSource ventSource, AudioSource radioSource,
                         AudioSource creakSource)
        {
            _servoLoop = servo;
            _machineryLoop = machinery;
            _steamLoop = steam;
            _gearClank = gear;
            _steamVent = vent;
            _radioStatic = radio;
            _structureCreak = creak;
            _servoSource = servoSource;
            _machinerySource = machinerySource;
            _steamSource = steamSource;
            _gearSource = gearSource;
            _ventSource = ventSource;
            _radioSource = radioSource;
            _creakSource = creakSource;
        }

        public static string ClipsResourceFolder => ResourceFolder;
    }
}
