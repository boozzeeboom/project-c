// VeilFactoryAudio.cs (T-VEIL01) — ближний звук завода VEIL.
// Шесть пространственных петель (генераторы, турбины, трубы, градирни,
// выхлоп, электрика) и четыре группы акцентов (клапаны, реле, стон металла,
// сброс пара). Дальность линейная: у сооружения слышен низкий гул, к 80–120 м
// он уходит в фон. Микшер — общий SFX проекта.

using ProjectC.Audio;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.World.VeilFactory
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(VeilFactoryMechanism))]
    public sealed class VeilFactoryAudio : MonoBehaviour
    {
        public const string ClipsResourceFolder = "Audio/Machines/VeilFactory/";

        [Header("Петли")]
        [SerializeField] private AudioClip _generatorLoop;
        [SerializeField] private AudioClip _turbineLoop;
        [SerializeField] private AudioClip _pipesLoop;
        [SerializeField] private AudioClip _coolingLoop;
        [SerializeField] private AudioClip _stacksLoop;
        [SerializeField] private AudioClip _electricalLoop;

        [Header("Акценты")]
        [SerializeField] private AudioClip[] _valveClanks;
        [SerializeField] private AudioClip[] _relayClicks;
        [SerializeField] private AudioClip[] _metalGroans;
        [SerializeField] private AudioClip _steamRelease;

        [Header("Источники (создаются, если пусто)")]
        [SerializeField] private AudioSource _generatorSource;
        [SerializeField] private AudioSource _turbineSource;
        [SerializeField] private AudioSource _pipesSource;
        [SerializeField] private AudioSource _coolingSource;
        [SerializeField] private AudioSource _stacksSource;
        [SerializeField] private AudioSource _electricalSource;
        [SerializeField] private AudioSource _valveSource;
        [SerializeField] private AudioSource _relaySource;
        [SerializeField] private AudioSource _groanSource;
        [SerializeField] private AudioSource _steamSource;

        [Header("Громкость (F11)")]
        [Range(0f, 1f)] [SerializeField] private float _generatorVolume = 0.42f;
        [Range(0f, 1f)] [SerializeField] private float _turbineVolume = 0.50f;
        [Range(0f, 1f)] [SerializeField] private float _pipesVolume = 0.46f;
        [Range(0f, 1f)] [SerializeField] private float _coolingVolume = 0.36f;
        [Range(0f, 1f)] [SerializeField] private float _stacksVolume = 0.30f;
        [Range(0f, 1f)] [SerializeField] private float _electricalVolume = 0.26f;
        [Range(0f, 1f)] [SerializeField] private float _valveVolume = 0.44f;
        [Range(0f, 1f)] [SerializeField] private float _relayVolume = 0.32f;
        [Range(0f, 1f)] [SerializeField] private float _groanVolume = 0.34f;
        [Range(0f, 1f)] [SerializeField] private float _steamVolume = 0.38f;

        [Header("Акценты — интервалы, секунды")]
        [SerializeField] private Vector2 _valveInterval = new Vector2(9f, 21f);
        [SerializeField] private Vector2 _relayInterval = new Vector2(6f, 15f);
        [SerializeField] private Vector2 _groanInterval = new Vector2(19f, 42f);
        [SerializeField] private Vector2 _steamInterval = new Vector2(16f, 38f);

        [Tooltip("Секунды плавного входа петель, чтобы не было щелчка на старте.")]
        [Min(0f)] [SerializeField] private float _loopFadeIn = 2.5f;

        private Transform _listener;
        private float _nextValve;
        private float _nextRelay;
        private float _nextGroan;
        private float _nextSteam;
        private bool _started;

        // T-SOUND17: реестр живых заводов и общий множитель из F11 («Город»).
        private static readonly HashSet<VeilFactoryAudio> Live = new HashSet<VeilFactoryAudio>();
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

        /// <summary>T-SOUND17: общий множитель громкости заводов VEIL из F11.</summary>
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
            SetLoopVolume(_generatorSource, _generatorVolume);
            SetLoopVolume(_turbineSource, _turbineVolume);
            SetLoopVolume(_pipesSource, _pipesVolume);
            SetLoopVolume(_coolingSource, _coolingVolume);
            SetLoopVolume(_stacksSource, _stacksVolume);
            SetLoopVolume(_electricalSource, _electricalVolume);
        }

        private void SetLoopVolume(AudioSource source, float volume)
        {
            if (source != null) source.volume = Mathf.Clamp01(volume * EffectiveVolume);
        }

        public bool HasAllClips =>
            _generatorLoop != null && _turbineLoop != null && _pipesLoop != null &&
            _coolingLoop != null && _stacksLoop != null && _electricalLoop != null &&
            _valveClanks != null && _valveClanks.Length >= 2 &&
            _relayClicks != null && _relayClicks.Length >= 1 &&
            _metalGroans != null && _metalGroans.Length >= 1 &&
            _steamRelease != null;

        public bool HasAllSources =>
            _generatorSource != null && _turbineSource != null && _pipesSource != null &&
            _coolingSource != null && _stacksSource != null && _electricalSource != null &&
            _valveSource != null && _relaySource != null && _groanSource != null &&
            _steamSource != null;

        private void Awake()
        {
            if (_generatorSource == null)
                _generatorSource = CreateSource("Loop_Generators", new Vector3(0f, 7f, -2f), true, 10f, 95f);
            if (_turbineSource == null)
                _turbineSource = CreateSource("Loop_Turbines", new Vector3(0f, 60f, 0f), true, 14f, 120f);
            if (_pipesSource == null)
                _pipesSource = CreateSource("Loop_PipeYard", new Vector3(0f, 7f, 17f), true, 6f, 58f);
            if (_coolingSource == null)
                _coolingSource = CreateSource("Loop_Cooling", new Vector3(0f, 24f, -14f), true, 10f, 88f);
            if (_stacksSource == null)
                _stacksSource = CreateSource("Loop_Stacks", new Vector3(0f, 38f, -11f), true, 10f, 82f);
            if (_electricalSource == null)
                _electricalSource = CreateSource("Loop_Electrical", new Vector3(-24.5f, 3f, 6f), true, 3f, 42f);
            if (_valveSource == null)
                _valveSource = CreateSource("OneShot_Valve", new Vector3(-16f, 3f, 14f), false, 2f, 40f);
            if (_relaySource == null)
                _relaySource = CreateSource("OneShot_Relay", new Vector3(-24.5f, 3f, 6f), false, 2f, 34f);
            if (_groanSource == null)
                _groanSource = CreateSource("OneShot_MetalGroan", new Vector3(0f, 24f, 0f), false, 5f, 60f);
            if (_steamSource == null)
                _steamSource = CreateSource("OneShot_Steam", new Vector3(-20f, 46f, -14f), false, 4f, 62f);

            AudioMixRouting.Apply(_generatorSource, AudioChannel.Sfx);
            AudioMixRouting.Apply(_turbineSource, AudioChannel.Sfx);
            AudioMixRouting.Apply(_pipesSource, AudioChannel.Sfx);
            AudioMixRouting.Apply(_coolingSource, AudioChannel.Sfx);
            AudioMixRouting.Apply(_stacksSource, AudioChannel.Sfx);
            AudioMixRouting.Apply(_electricalSource, AudioChannel.Sfx);
            AudioMixRouting.Apply(_valveSource, AudioChannel.Sfx);
            AudioMixRouting.Apply(_relaySource, AudioChannel.Sfx);
            AudioMixRouting.Apply(_groanSource, AudioChannel.Sfx);
            AudioMixRouting.Apply(_steamSource, AudioChannel.Sfx);
        }

        private void Start()
        {
            _listener = FindListener();
            StartLoops();
            // T-PERF64: дистанционный гейт — дальние петли не тратят голоса FMOD.
            StationAudioDirector.Register(this, transform,
                new[] { _generatorSource, _turbineSource, _pipesSource, _coolingSource, _stacksSource, _electricalSource, _valveSource, _relaySource, _groanSource, _steamSource });
            _nextValve = Time.time + Random.Range(_valveInterval.x, _valveInterval.y);
            _nextRelay = Time.time + Random.Range(_relayInterval.x, _relayInterval.y);
            _nextGroan = Time.time + Random.Range(_groanInterval.x, _groanInterval.y);
            _nextSteam = Time.time + Random.Range(_steamInterval.x, _steamInterval.y);
            _started = true;
        }

        private void OnEnable()
        {
            Live.Add(this);
            StationAudioDirector.Register(this, transform,
                new[] { _generatorSource, _turbineSource, _pipesSource, _coolingSource, _stacksSource, _electricalSource, _valveSource, _relaySource, _groanSource, _steamSource });
            if (_started) StartLoops();
        }

        private void OnDisable()
        {
            Live.Remove(this);
            StationAudioDirector.Unregister(this);
            StopLoop(_generatorSource);
            StopLoop(_turbineSource);
            StopLoop(_pipesSource);
            StopLoop(_coolingSource);
            StopLoop(_stacksSource);
            StopLoop(_electricalSource);
        }

        private void Update()
        {
            if (Time.time >= _nextValve)
            {
                _nextValve = Time.time + Random.Range(_valveInterval.x, _valveInterval.y);
                PlayRandom(_valveSource, _valveClanks, _valveVolume, 0.88f, 1.10f);
            }
            if (Time.time >= _nextRelay)
            {
                _nextRelay = Time.time + Random.Range(_relayInterval.x, _relayInterval.y);
                PlayRandom(_relaySource, _relayClicks, _relayVolume, 0.94f, 1.06f);
            }
            if (Time.time >= _nextGroan)
            {
                _nextGroan = Time.time + Random.Range(_groanInterval.x, _groanInterval.y);
                PlayRandom(_groanSource, _metalGroans, _groanVolume, 0.86f, 0.98f);
            }
            if (Time.time >= _nextSteam)
            {
                _nextSteam = Time.time + Random.Range(_steamInterval.x, _steamInterval.y);
                PlayOneShot(_steamSource, _steamRelease, _steamVolume, 0.92f, 1.05f);
            }
        }

        private void PlayRandom(AudioSource source, AudioClip[] clips, float volume,
            float pitchMin, float pitchMax)
        {
            if (source == null || clips == null || clips.Length == 0) return;
            if (!IsAudible(source)) return;
            AudioClip clip = clips[Random.Range(0, clips.Length)];
            PlayOneShot(source, clip, volume, pitchMin, pitchMax);
        }

        private void PlayOneShot(AudioSource source, AudioClip clip, float volume,
            float pitchMin, float pitchMax)
        {
            if (source == null || clip == null || !source.enabled) return;
            if (!IsAudible(source)) return;
            source.clip = clip;
            source.pitch = Random.Range(pitchMin, pitchMax);
            source.volume = Mathf.Clamp01(volume * EffectiveVolume);
            source.Play();
        }

        private void StartLoops()
        {
            StartLoop(_generatorSource, _generatorLoop, _generatorVolume);
            StartLoop(_turbineSource, _turbineLoop, _turbineVolume);
            StartLoop(_pipesSource, _pipesLoop, _pipesVolume);
            StartLoop(_coolingSource, _coolingLoop, _coolingVolume);
            StartLoop(_stacksSource, _stacksLoop, _stacksVolume);
            StartLoop(_electricalSource, _electricalLoop, _electricalVolume);
        }

        private void StartLoop(AudioSource source, AudioClip clip, float volume)
        {
            if (source == null || clip == null || !source.enabled) return;
            source.clip = clip;
            source.loop = true;
            float target = Mathf.Clamp01(volume * EffectiveVolume);
            source.volume = _loopFadeIn > 0.05f ? 0f : target;
            source.time = Random.value * Mathf.Max(0.01f, clip.length - 0.08f);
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

        private static void StopLoop(AudioSource source)
        {
            if (source != null) source.Stop();
        }

        private bool IsAudible(AudioSource source)
        {
            if (source == null || !source.enabled) return false; // T-PERF65: гейт директора выключил источник
            if (_listener == null) return true;
            float maxDistance = Mathf.Max(source.minDistance + 1f, source.maxDistance);
            return (source.transform.position - _listener.position).sqrMagnitude
                   <= maxDistance * maxDistance;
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

        /// <summary>Сборщик префаба: явно привязывает клипы и источники.</summary>
        public void Bind(
            AudioClip generatorLoop, AudioClip turbineLoop, AudioClip pipesLoop,
            AudioClip coolingLoop, AudioClip stacksLoop, AudioClip electricalLoop,
            AudioClip[] valveClanks, AudioClip[] relayClicks, AudioClip[] metalGroans,
            AudioClip steamRelease,
            AudioSource generatorSource, AudioSource turbineSource, AudioSource pipesSource,
            AudioSource coolingSource, AudioSource stacksSource, AudioSource electricalSource,
            AudioSource valveSource, AudioSource relaySource, AudioSource groanSource,
            AudioSource steamSource)
        {
            _generatorLoop = generatorLoop;
            _turbineLoop = turbineLoop;
            _pipesLoop = pipesLoop;
            _coolingLoop = coolingLoop;
            _stacksLoop = stacksLoop;
            _electricalLoop = electricalLoop;
            _valveClanks = valveClanks;
            _relayClicks = relayClicks;
            _metalGroans = metalGroans;
            _steamRelease = steamRelease;
            _generatorSource = generatorSource;
            _turbineSource = turbineSource;
            _pipesSource = pipesSource;
            _coolingSource = coolingSource;
            _stacksSource = stacksSource;
            _electricalSource = electricalSource;
            _valveSource = valveSource;
            _relaySource = relaySource;
            _groanSource = groanSource;
            _steamSource = steamSource;
        }
    }
}
