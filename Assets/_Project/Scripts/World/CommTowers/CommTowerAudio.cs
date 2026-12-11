// CommTowerAudio.cs (T-COMMT10) — ближний звук башни связи.
// Три пространственные петли (гул электрики, дизель-генератор, сервоприводы
// тарелки) и четыре акцента (щелчок реле, сигнал горна, сброс пара, скрип мачты).
// Дальности 60-120 м: у основания слышно отчётливо, с 200 м звук уходит в фон.

using ProjectC.Audio;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.World.CommTowers
{
    [DisallowMultipleComponent]
    public sealed class CommTowerAudio : MonoBehaviour
    {
        private const string ResourceFolder = "Audio/Machines/CommTowers/";

        [Header("Петли")]
        [SerializeField] private AudioClip _humLoop;
        [SerializeField] private AudioClip _dieselLoop;
        [SerializeField] private AudioClip _servoLoop;

        [Header("Акценты")]
        [SerializeField] private AudioClip _relayClack;
        [SerializeField] private AudioClip _hornPing;
        [SerializeField] private AudioClip _steamHiss;
        [SerializeField] private AudioClip _mastCreak;
        [SerializeField] private AudioClip _radioStatic;

        [Header("Источники (создаются, если пусто)")]
        [SerializeField] private AudioSource _humSource;
        [SerializeField] private AudioSource _dieselSource;
        [SerializeField] private AudioSource _servoSource;
        [SerializeField] private AudioSource _relaySource;
        [SerializeField] private AudioSource _hornSource;
        [SerializeField] private AudioSource _steamSource;
        [SerializeField] private AudioSource _creakSource;
        [SerializeField] private AudioSource _radioSource;

        [Header("Громкость (F11)")]
        [Range(0f, 1f)] [SerializeField] private float _humVolume = 0.38f;
        [Range(0f, 1f)] [SerializeField] private float _dieselVolume = 0.34f;
        [Range(0f, 1f)] [SerializeField] private float _servoVolume = 0.30f;
        [Range(0f, 1f)] [SerializeField] private float _relayVolume = 0.62f;
        [Range(0f, 1f)] [SerializeField] private float _hornVolume = 0.55f;
        [Range(0f, 1f)] [SerializeField] private float _steamVolume = 0.42f;
        [Range(0f, 1f)] [SerializeField] private float _creakVolume = 0.34f;
        [Range(0f, 1f)] [SerializeField] private float _radioVolume = 0.28f;

        [Header("Интервалы акцентов, с")]
        [SerializeField] private Vector2 _relayInterval = new Vector2(7f, 16f);
        [SerializeField] private Vector2 _hornInterval = new Vector2(24f, 52f);
        [SerializeField] private Vector2 _steamInterval = new Vector2(18f, 40f);
        [SerializeField] private Vector2 _creakInterval = new Vector2(38f, 80f);
        [SerializeField] private Vector2 _radioInterval = new Vector2(34f, 76f);

        [Header("Слышимость")]
        [Tooltip("Дальше этой дистанции акценты не планируются, м.")]
        [Min(40f)] [SerializeField] private float _accentDistance = 260f;

        // T-SOUND17: реестр живых башен и общий множитель из F11 («Город»).
        private static readonly HashSet<CommTowerAudio> Live = new HashSet<CommTowerAudio>();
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

        /// <summary>T-SOUND17: общий множитель громкости башен связи из F11.</summary>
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
            if (_humSource != null) _humSource.volume = Mathf.Clamp01(_humVolume * EffectiveVolume);
            if (_dieselSource != null) _dieselSource.volume = Mathf.Clamp01(_dieselVolume * EffectiveVolume);
            if (_servoSource != null) _servoSource.volume = Mathf.Clamp01(_servoVolume * EffectiveVolume);
        }

        private Camera _camera;
        private float _nextRelay;
        private float _nextHorn;
        private float _nextSteam;
        private float _nextCreak;
        private float _nextRadio;
        private float _nextAudibleCheck;
        private bool _audible;
        private bool _loopsPlaying;
        private bool _started;

        public bool HasAllClips => _humLoop != null && _relayClack != null &&
                                   _hornPing != null && _steamHiss != null &&
                                   _mastCreak != null && _radioStatic != null;

        public bool HasAllSources => _humSource != null && _dieselSource != null &&
                                     _servoSource != null && _relaySource != null &&
                                     _hornSource != null && _steamSource != null &&
                                     _creakSource != null && _radioSource != null;

        private void Awake()
        {
            if (_humSource == null) _humSource = CreateSource("Loop_Hum", new Vector3(0f, 10f, 0f), 8f, 120f, true);
            if (_dieselSource == null) _dieselSource = CreateSource("Loop_Diesel", new Vector3(0f, 14f, 0f), 10f, 110f, true);
            if (_servoSource == null) _servoSource = CreateSource("Loop_Servo", new Vector3(0f, 55f, 0f), 8f, 100f, true);
            if (_relaySource == null) _relaySource = CreateSource("OneShot_Relay", new Vector3(0f, 9f, 0f), 5f, 70f, false);
            if (_hornSource == null) _hornSource = CreateSource("OneShot_Horn", new Vector3(0f, 40f, 0f), 8f, 130f, false);
            if (_steamSource == null) _steamSource = CreateSource("OneShot_Steam", new Vector3(0f, 24f, 0f), 6f, 90f, false);
            if (_creakSource == null) _creakSource = CreateSource("OneShot_Creak", new Vector3(0f, 70f, 0f), 8f, 110f, false);
            if (_radioSource == null) _radioSource = CreateSource("OneShot_Radio", new Vector3(0f, 48f, 0f), 6f, 100f, false);

            ApplyClip(_humSource, _humLoop, true);
            ApplyClip(_dieselSource, _dieselLoop, true);
            ApplyClip(_servoSource, _servoLoop, true);
            ApplyClip(_relaySource, _relayClack, false);
            ApplyClip(_hornSource, _hornPing, false);
            ApplyClip(_steamSource, _steamHiss, false);
            ApplyClip(_creakSource, _mastCreak, false);
            ApplyClip(_radioSource, _radioStatic, false);
        }

        private void OnEnable()
        {
            Live.Add(this);
        }

        private void OnDisable()
        {
            Live.Remove(this);
        }

        private void Start()
        {
            _started = true;
            _nextAudibleCheck = Time.time + ((int)EntityId.ToULong(GetEntityId()) & 15) * 0.03f;
            SetLoopsActive(false);

            _nextRelay = Time.time + Random.Range(_relayInterval.x, _relayInterval.y);
            _nextHorn = Time.time + Random.Range(_hornInterval.x, _hornInterval.y);
            _nextSteam = Time.time + Random.Range(_steamInterval.x, _steamInterval.y);
            _nextCreak = Time.time + Random.Range(_creakInterval.x, _creakInterval.y);
            _nextRadio = Time.time + Random.Range(_radioInterval.x, _radioInterval.y);
        }

        private void Update()
        {
            if (!_started) return;
            if (Time.time >= _nextAudibleCheck)
            {
                _nextAudibleCheck = Time.time + 0.5f;
                _audible = CheckAudible();
                if (_audible != _loopsPlaying) SetLoopsActive(_audible);
            }
            if (!_audible) return;

            if (Time.time >= _nextRelay)
            {
                _nextRelay = Time.time + Random.Range(_relayInterval.x, _relayInterval.y);
                PlayOneShot(_relaySource, _relayVolume, 0.88f, 1.06f);
                if (Random.value < 0.35f)
                    PlayOneShot(_relaySource, _relayVolume, 1.10f, 1.28f);
            }

            if (Time.time >= _nextHorn)
            {
                _nextHorn = Time.time + Random.Range(_hornInterval.x, _hornInterval.y);
                PlayOneShot(_hornSource, _hornVolume, 0.94f, 1.05f);
            }

            if (Time.time >= _nextSteam)
            {
                _nextSteam = Time.time + Random.Range(_steamInterval.x, _steamInterval.y);
                PlayOneShot(_steamSource, _steamVolume, 0.90f, 1.06f);
            }

            if (Time.time >= _nextCreak)
            {
                _nextCreak = Time.time + Random.Range(_creakInterval.x, _creakInterval.y);
                PlayOneShot(_creakSource, _creakVolume, 0.86f, 1.02f);
            }

            if (Time.time >= _nextRadio)
            {
                _nextRadio = Time.time + Random.Range(_radioInterval.x, _radioInterval.y);
                PlayOneShot(_radioSource, _radioVolume, 0.92f, 1.04f);
            }
        }

        private bool CheckAudible()
        {
            float limit = _loopsPlaying ? _accentDistance + 40f : _accentDistance;
            if (ProjectC.World.Steamworks.SteamworksListenerProbe.TryGetPosition(out Vector3 listenerPos))
            {
                return (listenerPos - transform.position).sqrMagnitude <= limit * limit;
            }
            if (_camera == null || !_camera.isActiveAndEnabled) _camera = Camera.main;
            if (_camera == null) return true;
            float sqr = (_camera.transform.position - transform.position).sqrMagnitude;
            return sqr <= limit * limit;
        }

        private void SetLoopsActive(bool active)
        {
            _loopsPlaying = active;
            SetLoopSourceActive(_humSource, _humVolume, active);
            SetLoopSourceActive(_dieselSource, _dieselVolume, active);
            SetLoopSourceActive(_servoSource, _servoVolume, active);
        }

        private void SetLoopSourceActive(AudioSource source, float volume, bool active)
        {
            if (source == null) return;
            source.enabled = active;
            if (active) StartLoop(source, volume);
            else source.Stop();
        }

        private void PlayOneShot(AudioSource source, float volume, float pitchMin, float pitchMax)
        {
            if (source == null || source.clip == null) return;
            source.volume = Mathf.Clamp01(volume * EffectiveVolume);
            source.pitch = Random.Range(pitchMin, pitchMax);
            source.Play();
        }

        private void StartLoop(AudioSource source, float volume)
        {
            if (source == null || source.clip == null) return;
            source.volume = Mathf.Clamp01(volume * EffectiveVolume);
            source.pitch = Random.Range(0.94f, 1.06f);
            source.time = Random.value * Mathf.Max(0.01f, source.clip.length - 0.05f);
            source.Play();
        }

        private static void ApplyClip(AudioSource source, AudioClip clip, bool loop)
        {
            if (source == null) return;
            source.clip = clip;
            source.loop = loop;
            source.playOnAwake = false;
        }

        private AudioSource CreateSource(string sourceName, Vector3 localPosition,
                                         float minDistance, float maxDistance, bool loop)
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

        /// <summary>Сборщик префаба: явно привязывает клипы и источники.</summary>
        public void Bind(AudioClip hum, AudioClip diesel, AudioClip servo,
                         AudioClip relay, AudioClip horn, AudioClip steam, AudioClip creak,
                         AudioClip radio,
                         AudioSource humSource, AudioSource dieselSource, AudioSource servoSource,
                         AudioSource relaySource, AudioSource hornSource, AudioSource steamSource,
                         AudioSource creakSource, AudioSource radioSource)
        {
            _humLoop = hum;
            _dieselLoop = diesel;
            _servoLoop = servo;
            _relayClack = relay;
            _hornPing = horn;
            _steamHiss = steam;
            _mastCreak = creak;
            _radioStatic = radio;
            _humSource = humSource;
            _dieselSource = dieselSource;
            _servoSource = servoSource;
            _relaySource = relaySource;
            _hornSource = hornSource;
            _steamSource = steamSource;
            _creakSource = creakSource;
            _radioSource = radioSource;
        }

        public static string ClipsResourceFolder => ResourceFolder;
    }
}
