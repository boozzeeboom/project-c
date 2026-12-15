// WaterPurifierAudio.cs (T-WTRP01) — ближний звук водоочистителя.
// Четыре пространственные петли (вода, фильтры, турбины, пар) и три акцента
// (клапан, сброс пара, хлопок заслонки). Дальность линейная: у сооружения
// слышен гул вблизи, к 40–70 м он уходит в фон. Микшер — общий SFX проекта.

using ProjectC.Audio;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.World.WaterPurifier
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(WaterPurifierMechanism))]
    public sealed class WaterPurifierAudio : MonoBehaviour
    {
        private const string ResourceFolder = "Audio/Machines/WaterPurifier/";

        [Header("Клипы")]
        [SerializeField] private AudioClip _waterLoop;
        [SerializeField] private AudioClip _filterLoop;
        [SerializeField] private AudioClip _turbineLoop;
        [SerializeField] private AudioClip _steamLoop;
        [SerializeField] private AudioClip[] _valveClanks;
        [SerializeField] private AudioClip _steamRelease;
        [SerializeField] private AudioClip _damperSlap;

        [Header("Источники (создаются, если пусто)")]
        [SerializeField] private AudioSource _waterSource;
        [SerializeField] private AudioSource _filterSource;
        [SerializeField] private AudioSource _turbineSource;
        [SerializeField] private AudioSource _steamSource;
        [SerializeField] private AudioSource _valveSource;
        [SerializeField] private AudioSource _steamReleaseSource;
        [SerializeField] private AudioSource _damperSource;

        [Header("Громкость (F11)")]
        [Range(0f, 1f)] [SerializeField] private float _waterVolume = 0.55f;
        [Range(0f, 1f)] [SerializeField] private float _filterVolume = 0.30f;
        [Range(0f, 1f)] [SerializeField] private float _turbineVolume = 0.42f;
        [Range(0f, 1f)] [SerializeField] private float _steamVolume = 0.24f;
        [Range(0f, 1f)] [SerializeField] private float _valveVolume = 0.48f;
        [Range(0f, 1f)] [SerializeField] private float _steamReleaseVolume = 0.40f;
        [Range(0f, 1f)] [SerializeField] private float _damperVolume = 0.55f;

        [Header("Акценты")]
        [Tooltip("Интервал случайного клапана, секунды.")]
        [SerializeField] private Vector2 _valveInterval = new Vector2(11f, 24f);

        [Tooltip("Интервал случайного сброса пара, секунды.")]
        [SerializeField] private Vector2 _steamInterval = new Vector2(18f, 36f);

        [Tooltip("Не чаще одного хлопка заслонки в этот интервал, секунды.")]
        [Min(0f)] [SerializeField] private float _damperMinInterval = 1.6f;

        [Tooltip("Секунды плавного входа петель, чтобы не было щелчка на старте.")]
        [Min(0f)] [SerializeField] private float _loopFadeIn = 2.0f;

        private WaterPurifierMechanism _mechanism;
        private Transform _listener;
        private float _nextValve;
        private float _nextSteam;
        private float _lastDamper;
        private bool _subscribed;
        private bool _started;

        // T-SOUND17: реестр живых очистителей и общий множитель из F11 («Город»).
        private static readonly HashSet<WaterPurifierAudio> Live = new HashSet<WaterPurifierAudio>();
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

        /// <summary>T-SOUND17: общий множитель громкости водоочистителей из F11.</summary>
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
            SetLoopVolume(_waterSource, _waterVolume);
            SetLoopVolume(_filterSource, _filterVolume);
            SetLoopVolume(_turbineSource, _turbineVolume);
            SetLoopVolume(_steamSource, _steamVolume);
        }

        private void SetLoopVolume(AudioSource source, float volume)
        {
            if (source != null) source.volume = Mathf.Clamp01(volume * EffectiveVolume);
        }

        public bool HasAllClips =>
            _waterLoop != null && _filterLoop != null && _turbineLoop != null &&
            _steamLoop != null && _valveClanks != null && _valveClanks.Length >= 2 &&
            _steamRelease != null && _damperSlap != null;

        public bool HasAllSources =>
            _waterSource != null && _filterSource != null && _turbineSource != null &&
            _steamSource != null && _valveSource != null && _steamReleaseSource != null &&
            _damperSource != null;

        public static string ClipsResourceFolder => ResourceFolder;

        private void Awake()
        {
            _mechanism = GetComponent<WaterPurifierMechanism>();

            if (_waterSource == null)
                _waterSource = CreateSource("Loop_Water", new Vector3(-9.0f, 1.2f, 0f), true, 5f, 44f);
            if (_filterSource == null)
                _filterSource = CreateSource("Loop_Filters", new Vector3(-7.2f, 3.2f, 0f), true, 4f, 38f);
            if (_turbineSource == null)
                _turbineSource = CreateSource("Loop_Turbines", new Vector3(0f, 19.2f, -1.5f), true, 8f, 70f);
            if (_steamSource == null)
                _steamSource = CreateSource("Loop_Steam", new Vector3(0f, 16.4f, -1.5f), true, 5f, 55f);
            if (_valveSource == null)
                _valveSource = CreateSource("OneShot_Valve", new Vector3(-8.8f, 2.0f, 0f), false, 2f, 32f);
            if (_steamReleaseSource == null)
                _steamReleaseSource = CreateSource("OneShot_Steam", new Vector3(7.2f, 11.2f, -2.6f), false, 4f, 48f);
            if (_damperSource == null)
                _damperSource = CreateSource("OneShot_Damper", new Vector3(0f, 7.8f, 8.3f), false, 3f, 36f);

            ApplyClip(_waterSource, _waterLoop, true);
            ApplyClip(_filterSource, _filterLoop, true);
            ApplyClip(_turbineSource, _turbineLoop, true);
            ApplyClip(_steamSource, _steamLoop, true);
            ApplyClip(_steamReleaseSource, _steamRelease, false);
            ApplyClip(_damperSource, _damperSlap, false);

            AudioMixRouting.Apply(_waterSource, AudioChannel.Sfx);
            AudioMixRouting.Apply(_filterSource, AudioChannel.Sfx);
            AudioMixRouting.Apply(_turbineSource, AudioChannel.Sfx);
            AudioMixRouting.Apply(_steamSource, AudioChannel.Sfx);
            AudioMixRouting.Apply(_valveSource, AudioChannel.Sfx);
            AudioMixRouting.Apply(_steamReleaseSource, AudioChannel.Sfx);
            AudioMixRouting.Apply(_damperSource, AudioChannel.Sfx);
        }

        private void Start()
        {
            _listener = FindListener();
            StartLoops();
            // T-PERF64: дистанционный гейт — дальние петли не тратят голоса FMOD.
            StationAudioDirector.Register(this, transform,
                new[] { _waterSource, _filterSource, _turbineSource, _steamSource, _valveSource, _steamReleaseSource, _damperSource });
            _nextValve = Time.time + Random.Range(_valveInterval.x, _valveInterval.y);
            _nextSteam = Time.time + Random.Range(_steamInterval.x, _steamInterval.y);
            _started = true;
        }

        private void OnEnable()
        {
            Live.Add(this);
            StationAudioDirector.Register(this, transform,
                new[] { _waterSource, _filterSource, _turbineSource, _steamSource, _valveSource, _steamReleaseSource, _damperSource });
            if (_mechanism != null && !_subscribed)
            {
                _mechanism.DamperClosed += HandleDamperClosed;
                _subscribed = true;
            }
            if (_started)
                StartLoops();
        }

        private void OnDisable()
        {
            Live.Remove(this);
            StationAudioDirector.Unregister(this);
            if (_mechanism != null && _subscribed)
            {
                _mechanism.DamperClosed -= HandleDamperClosed;
                _subscribed = false;
            }
            StopLoops();
        }

        private void Update()
        {
            if (Time.time >= _nextValve)
            {
                _nextValve = Time.time + Random.Range(_valveInterval.x, _valveInterval.y);
                PlayValveAccent();
            }

            if (Time.time >= _nextSteam)
            {
                _nextSteam = Time.time + Random.Range(_steamInterval.x, _steamInterval.y);
                PlaySteamAccent();
            }
        }

        private void HandleDamperClosed(int index)
        {
            if (_damperSource == null || _damperSource.clip == null) return;
            if (Time.time - _lastDamper < _damperMinInterval) return;
            if (!IsAudible(_damperSource)) return;
            _lastDamper = Time.time;
            _damperSource.pitch = Random.Range(0.90f, 1.06f);
            _damperSource.volume = Mathf.Clamp01(_damperVolume * EffectiveVolume) * Random.Range(0.82f, 1.0f);
            _damperSource.Play();
        }

        private void PlayValveAccent()
        {
            if (_valveSource == null || _valveClanks == null || _valveClanks.Length == 0) return;
            if (!IsAudible(_valveSource)) return;
            AudioClip clip = _valveClanks[Random.Range(0, _valveClanks.Length)];
            if (clip == null) return;
            _valveSource.clip = clip;
            _valveSource.pitch = Random.Range(0.92f, 1.08f);
            _valveSource.volume = Mathf.Clamp01(_valveVolume * EffectiveVolume) * Random.Range(0.70f, 1.0f);
            _valveSource.Play();
        }

        private void PlaySteamAccent()
        {
            if (_steamReleaseSource == null || _steamReleaseSource.clip == null) return;
            if (!IsAudible(_steamReleaseSource)) return;
            _steamReleaseSource.pitch = Random.Range(0.94f, 1.05f);
            _steamReleaseSource.volume = Mathf.Clamp01(_steamReleaseVolume * EffectiveVolume) * Random.Range(0.75f, 1.0f);
            _steamReleaseSource.Play();
        }

        private void StartLoops()
        {
            StartLoop(_waterSource, _waterVolume);
            StartLoop(_filterSource, _filterVolume);
            StartLoop(_turbineSource, _turbineVolume);
            StartLoop(_steamSource, _steamVolume);
        }

        private void StopLoops()
        {
            if (_waterSource != null) _waterSource.Stop();
            if (_filterSource != null) _filterSource.Stop();
            if (_turbineSource != null) _turbineSource.Stop();
            if (_steamSource != null) _steamSource.Stop();
        }

        private void StartLoop(AudioSource source, float volume)
        {
            if (source == null || source.clip == null || !source.enabled) return;
            float target = Mathf.Clamp01(volume * EffectiveVolume);
            source.volume = _loopFadeIn > 0.05f ? 0f : target;
            source.time = Random.value * Mathf.Max(0.01f, source.clip.length - 0.08f);
            source.Play();
            if (_loopFadeIn > 0.05f && target > 0.001f)
                StartCoroutine(FadeIn(source, volume, _loopFadeIn));
        }

        // T-SOUND17: цель fade-in пересчитывается каждый кадр, чтобы F11-множитель
        // действовал и пока петля ещё входит.
        private System.Collections.IEnumerator FadeIn(AudioSource source, float baseVolume, float seconds)
        {
            float elapsed = 0f;
            while (elapsed < seconds && source != null)
            {
                elapsed += Time.deltaTime;
                float target = Mathf.Clamp01(baseVolume * EffectiveVolume);
                source.volume = Mathf.Lerp(0f, target, Mathf.Clamp01(elapsed / seconds));
                yield return null;
            }
            if (source != null) source.volume = Mathf.Clamp01(baseVolume * EffectiveVolume);
        }

        private bool IsAudible(AudioSource source)
        {
            if (source == null || !source.enabled) return false; // T-PERF65: гейт директора выключил источник
            if (_listener == null) return true;
            float maxDistance = Mathf.Max(source.minDistance + 1f, source.maxDistance);
            return (source.transform.position - _listener.position).sqrMagnitude <= maxDistance * maxDistance;
        }

        private static Transform FindListener()
        {
            var listener = Object.FindAnyObjectByType<AudioListener>();
            return listener != null ? listener.transform : null;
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
        public void Bind(AudioClip water, AudioClip filter, AudioClip turbine, AudioClip steam,
                         AudioClip[] valveClanks, AudioClip steamRelease, AudioClip damperSlap,
                         AudioSource waterSource, AudioSource filterSource, AudioSource turbineSource,
                         AudioSource steamSource, AudioSource valveSource,
                         AudioSource steamReleaseSource, AudioSource damperSource)
        {
            _waterLoop = water;
            _filterLoop = filter;
            _turbineLoop = turbine;
            _steamLoop = steam;
            _valveClanks = valveClanks;
            _steamRelease = steamRelease;
            _damperSlap = damperSlap;
            _waterSource = waterSource;
            _filterSource = filterSource;
            _turbineSource = turbineSource;
            _steamSource = steamSource;
            _valveSource = valveSource;
            _steamReleaseSource = steamReleaseSource;
            _damperSource = damperSource;
        }
    }
}
