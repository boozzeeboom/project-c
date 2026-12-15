// DockCraneAudio.cs (T-DOCKCRANE01) — ближний звук докового крана.
// Пять пространственных петель (дизель, лебёдка, гидравлика, пар, рельсы)
// и шесть акцентов (гудок, тормоз, удар ящика, цепь, сброс пара, рында).
// Громкость петель слегка следует за механизмом: лебёдка — при подъёме,
// рельсы — при движении базы. Дальность линейная, слышно у крана.

using ProjectC.Audio;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.World.DockCrane
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(DockCraneMechanism))]
    public sealed class DockCraneAudio : MonoBehaviour
    {
        private const string ResourceFolder = "Audio/Machines/DockCrane/";

        [Header("Клипы")]
        [SerializeField] private AudioClip _dieselLoop;
        [SerializeField] private AudioClip _winchLoop;
        [SerializeField] private AudioClip _hydraulicLoop;
        [SerializeField] private AudioClip _steamLoop;
        [SerializeField] private AudioClip _railLoop;
        [SerializeField] private AudioClip _horn;
        [SerializeField] private AudioClip _brakeClank;
        [SerializeField] private AudioClip _crateImpact;
        [SerializeField] private AudioClip _chainRattle;
        [SerializeField] private AudioClip _steamRelease;
        [SerializeField] private AudioClip _bell;

        [Header("Источники (создаются, если пусто)")]
        [SerializeField] private AudioSource _dieselSource;
        [SerializeField] private AudioSource _winchSource;
        [SerializeField] private AudioSource _hydraulicSource;
        [SerializeField] private AudioSource _steamSource;
        [SerializeField] private AudioSource _railSource;
        [SerializeField] private AudioSource _hornSource;
        [SerializeField] private AudioSource _brakeSource;
        [SerializeField] private AudioSource _impactSource;
        [SerializeField] private AudioSource _chainSource;
        [SerializeField] private AudioSource _steamReleaseSource;
        [SerializeField] private AudioSource _bellSource;

        [Header("Громкость (F11)")]
        [Range(0f, 1f)] [SerializeField] private float _dieselVolume = 0.50f;
        [Range(0f, 1f)] [SerializeField] private float _winchVolume = 0.30f;
        [Range(0f, 1f)] [SerializeField] private float _hydraulicVolume = 0.20f;
        [Range(0f, 1f)] [SerializeField] private float _steamVolume = 0.18f;
        [Range(0f, 1f)] [SerializeField] private float _railVolume = 0.10f;
        [Range(0f, 1f)] [SerializeField] private float _hornVolume = 0.55f;
        [Range(0f, 1f)] [SerializeField] private float _brakeVolume = 0.45f;
        [Range(0f, 1f)] [SerializeField] private float _impactVolume = 0.55f;
        [Range(0f, 1f)] [SerializeField] private float _chainVolume = 0.42f;
        [Range(0f, 1f)] [SerializeField] private float _steamReleaseVolume = 0.40f;
        [Range(0f, 1f)] [SerializeField] private float _bellVolume = 0.38f;

        [Header("Акценты")]
        [SerializeField] private Vector2 _hornInterval = new Vector2(26f, 46f);
        [SerializeField] private Vector2 _steamInterval = new Vector2(14f, 26f);
        [SerializeField] private Vector2 _chainInterval = new Vector2(7f, 16f);
        [SerializeField] private Vector2 _bellInterval = new Vector2(38f, 62f);

        [Tooltip("Секунды плавного входа петель.")]
        [Min(0f)] [SerializeField] private float _loopFadeIn = 2.4f;

        private DockCraneMechanism _mechanism;
        private Transform _listener;
        private float _nextHorn;
        private float _nextSteam;
        private float _nextChain;
        private float _nextBell;
        private bool _subscribed;
        private bool _started;

        // T-SOUND17: реестр живых кранов и общий множитель из F11 («Город»).
        private static readonly HashSet<DockCraneAudio> Live = new HashSet<DockCraneAudio>();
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

        /// <summary>T-SOUND17: общий множитель громкости доковых кранов из F11.</summary>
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
            UpdateLoopVolumes();
        }

        public bool HasAllClips =>
            _dieselLoop != null && _winchLoop != null && _hydraulicLoop != null &&
            _steamLoop != null && _railLoop != null && _horn != null &&
            _brakeClank != null && _crateImpact != null && _chainRattle != null &&
            _steamRelease != null && _bell != null;

        public bool HasAllSources =>
            _dieselSource != null && _winchSource != null && _hydraulicSource != null &&
            _steamSource != null && _railSource != null && _hornSource != null &&
            _brakeSource != null && _impactSource != null && _chainSource != null &&
            _steamReleaseSource != null && _bellSource != null;

        public static string ClipsResourceFolder => ResourceFolder;

        private void Awake()
        {
            _mechanism = GetComponent<DockCraneMechanism>();

            if (_dieselSource == null)
                _dieselSource = CreateSource("Loop_Diesel", new Vector3(-2.3f, 3.4f, 0.0f), true, 5f, 62f);
            if (_winchSource == null)
                _winchSource = CreateSource("Loop_Winch", new Vector3(0.0f, 7.4f, 0.0f), true, 4f, 44f);
            if (_hydraulicSource == null)
                _hydraulicSource = CreateSource("Loop_Hydraulic", new Vector3(2.7f, 3.4f, 1.7f), true, 3f, 38f);
            if (_steamSource == null)
                _steamSource = CreateSource("Loop_Steam", new Vector3(-3.4f, 5.3f, 0.9f), true, 4f, 48f);
            if (_railSource == null)
                _railSource = CreateSource("Loop_Rail", new Vector3(0.0f, 1.1f, 0.0f), true, 4f, 54f);

            if (_hornSource == null)
                _hornSource = CreateSource("OneShot_Horn", new Vector3(0.0f, 6.8f, 0.3f), false, 6f, 110f);
            if (_brakeSource == null)
                _brakeSource = CreateSource("OneShot_Brake", new Vector3(-3.0f, 1.4f, 3.0f), false, 3f, 42f);
            if (_impactSource == null)
                _impactSource = CreateSource("OneShot_Crate", new Vector3(0.0f, 2.0f, -4.0f), false, 3f, 46f);
            if (_chainSource == null)
                _chainSource = CreateSource("OneShot_Chain", new Vector3(0.0f, 7.0f, 0.0f), false, 3f, 40f);
            if (_steamReleaseSource == null)
                _steamReleaseSource = CreateSource("OneShot_Steam", new Vector3(-3.4f, 5.2f, 0.9f), false, 4f, 56f);
            if (_bellSource == null)
                _bellSource = CreateSource("OneShot_Bell", new Vector3(0.0f, 6.2f, 0.6f), false, 5f, 72f);

            ApplyClip(_dieselSource, _dieselLoop, true);
            ApplyClip(_winchSource, _winchLoop, true);
            ApplyClip(_hydraulicSource, _hydraulicLoop, true);
            ApplyClip(_steamSource, _steamLoop, true);
            ApplyClip(_railSource, _railLoop, true);
            ApplyClip(_hornSource, _horn, false);
            ApplyClip(_brakeSource, _brakeClank, false);
            ApplyClip(_impactSource, _crateImpact, false);
            ApplyClip(_chainSource, _chainRattle, false);
            ApplyClip(_steamReleaseSource, _steamRelease, false);
            ApplyClip(_bellSource, _bell, false);

            AudioMixRouting.Apply(_dieselSource, AudioChannel.Sfx);
            AudioMixRouting.Apply(_winchSource, AudioChannel.Sfx);
            AudioMixRouting.Apply(_hydraulicSource, AudioChannel.Sfx);
            AudioMixRouting.Apply(_steamSource, AudioChannel.Sfx);
            AudioMixRouting.Apply(_railSource, AudioChannel.Sfx);
            AudioMixRouting.Apply(_hornSource, AudioChannel.Sfx);
            AudioMixRouting.Apply(_brakeSource, AudioChannel.Sfx);
            AudioMixRouting.Apply(_impactSource, AudioChannel.Sfx);
            AudioMixRouting.Apply(_chainSource, AudioChannel.Sfx);
            AudioMixRouting.Apply(_steamReleaseSource, AudioChannel.Sfx);
            AudioMixRouting.Apply(_bellSource, AudioChannel.Sfx);
        }

        private void Start()
        {
            _listener = FindListener();
            StartLoops();
            // T-PERF64: дистанционный гейт — дальние петли не тратят голоса FMOD.
            StationAudioDirector.Register(this, transform,
                new[] { _dieselSource, _winchSource, _hydraulicSource, _steamSource, _railSource, _hornSource, _brakeSource, _impactSource, _chainSource, _steamReleaseSource, _bellSource });
            _nextHorn = Time.time + Random.Range(_hornInterval.x, _hornInterval.y);
            _nextSteam = Time.time + Random.Range(_steamInterval.x, _steamInterval.y);
            _nextChain = Time.time + Random.Range(_chainInterval.x, _chainInterval.y);
            _nextBell = Time.time + Random.Range(_bellInterval.x, _bellInterval.y);
            _started = true;
        }

        private void OnEnable()
        {
            Live.Add(this);
            StationAudioDirector.Register(this, transform,
                new[] { _dieselSource, _winchSource, _hydraulicSource, _steamSource, _railSource, _hornSource, _brakeSource, _impactSource, _chainSource, _steamReleaseSource, _bellSource });
            if (_mechanism != null && !_subscribed)
            {
                _mechanism.Pickup += HandlePickup;
                _mechanism.Release += HandleRelease;
                _mechanism.CarriageStart += HandleCarriageStart;
                _mechanism.CarriageStop += HandleCarriageStop;
                _mechanism.CycleStart += HandleCycleStart;
                _subscribed = true;
            }
            if (_started) StartLoops();
        }

        private void OnDisable()
        {
            Live.Remove(this);
            StationAudioDirector.Unregister(this);
            if (_mechanism != null && _subscribed)
            {
                _mechanism.Pickup -= HandlePickup;
                _mechanism.Release -= HandleRelease;
                _mechanism.CarriageStart -= HandleCarriageStart;
                _mechanism.CarriageStop -= HandleCarriageStop;
                _mechanism.CycleStart -= HandleCycleStart;
                _subscribed = false;
            }
            StopLoops();
        }

        private void Update()
        {
            UpdateLoopVolumes();

            if (Time.time >= _nextHorn)
            {
                _nextHorn = Time.time + Random.Range(_hornInterval.x, _hornInterval.y);
                PlayOneShot(_hornSource, _hornVolume, 0.94f, 1.02f);
            }

            if (Time.time >= _nextSteam)
            {
                _nextSteam = Time.time + Random.Range(_steamInterval.x, _steamInterval.y);
                PlayOneShot(_steamReleaseSource, _steamReleaseVolume, 0.92f, 1.04f);
            }

            if (Time.time >= _nextChain)
            {
                _nextChain = Time.time + Random.Range(_chainInterval.x, _chainInterval.y);
                PlayOneShot(_chainSource, _chainVolume * 0.55f, 0.90f, 1.08f);
            }

            if (Time.time >= _nextBell)
            {
                _nextBell = Time.time + Random.Range(_bellInterval.x, _bellInterval.y);
                PlayOneShot(_bellSource, _bellVolume, 0.96f, 1.03f);
            }
        }

        private void UpdateLoopVolumes()
        {
            if (_mechanism == null) return;
            SetVolume(_dieselSource, _dieselVolume);
            SetVolume(_winchSource, _winchVolume * (0.55f + 0.45f * _mechanism.HoistActivity));
            SetVolume(_hydraulicSource, _hydraulicVolume * (0.60f + 0.40f * _mechanism.SlewActivity));
            SetVolume(_steamSource, _steamVolume);
            SetVolume(_railSource, _railVolume * (0.35f + 0.65f * _mechanism.CarriageActivity));
        }

        private void HandlePickup()
        {
            PlayOneShot(_impactSource, _impactVolume * 0.55f, 0.94f, 1.03f);
            PlayOneShot(_chainSource, _chainVolume, 0.92f, 1.06f);
        }

        private void HandleRelease()
        {
            PlayOneShot(_impactSource, _impactVolume, 0.96f, 1.02f);
        }

        private void HandleCarriageStart()
        {
            PlayOneShot(_brakeSource, _brakeVolume * 0.75f, 0.94f, 1.04f);
        }

        private void HandleCarriageStop()
        {
            PlayOneShot(_brakeSource, _brakeVolume, 0.90f, 1.02f);
        }

        private void HandleCycleStart()
        {
            PlayOneShot(_bellSource, _bellVolume * 0.75f, 1.0f, 1.0f);
        }

        private void PlayOneShot(AudioSource source, float volume, float pitchMin, float pitchMax)
        {
            if (source == null || source.clip == null) return;
            if (!IsAudible(source)) return;
            source.pitch = Random.Range(pitchMin, pitchMax);
            source.volume = Mathf.Clamp01(volume * EffectiveVolume * Random.Range(0.82f, 1.0f));
            source.Play();
        }

        private void StartLoops()
        {
            StartLoop(_dieselSource, _dieselVolume);
            StartLoop(_winchSource, _winchVolume * 0.7f);
            StartLoop(_hydraulicSource, _hydraulicVolume * 0.7f);
            StartLoop(_steamSource, _steamVolume);
            StartLoop(_railSource, _railVolume * 0.4f);
        }

        private void StopLoops()
        {
            if (_dieselSource != null) _dieselSource.Stop();
            if (_winchSource != null) _winchSource.Stop();
            if (_hydraulicSource != null) _hydraulicSource.Stop();
            if (_steamSource != null) _steamSource.Stop();
            if (_railSource != null) _railSource.Stop();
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

        // T-SOUND17: цель fade-in идёт от базовой громкости через EffectiveVolume,
        // чтобы F11-множитель действовал и пока петля ещё входит. Модуляцию
        // активности при этом держит UpdateLoopVolumes каждый кадр.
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

        private void SetVolume(AudioSource source, float linear)
        {
            if (source == null || !source.isPlaying) return;
            source.volume = Mathf.Clamp01(linear * EffectiveVolume);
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
        public void Bind(AudioClip diesel, AudioClip winch, AudioClip hydraulic,
                         AudioClip steam, AudioClip rail, AudioClip horn, AudioClip brake,
                         AudioClip impact, AudioClip chain, AudioClip steamRelease, AudioClip bell,
                         AudioSource dieselSource, AudioSource winchSource, AudioSource hydraulicSource,
                         AudioSource steamSource, AudioSource railSource, AudioSource hornSource,
                         AudioSource brakeSource, AudioSource impactSource, AudioSource chainSource,
                         AudioSource steamReleaseSource, AudioSource bellSource)
        {
            _dieselLoop = diesel;
            _winchLoop = winch;
            _hydraulicLoop = hydraulic;
            _steamLoop = steam;
            _railLoop = rail;
            _horn = horn;
            _brakeClank = brake;
            _crateImpact = impact;
            _chainRattle = chain;
            _steamRelease = steamRelease;
            _bell = bell;
            _dieselSource = dieselSource;
            _winchSource = winchSource;
            _hydraulicSource = hydraulicSource;
            _steamSource = steamSource;
            _railSource = railSource;
            _hornSource = hornSource;
            _brakeSource = brakeSource;
            _impactSource = impactSource;
            _chainSource = chainSource;
            _steamReleaseSource = steamReleaseSource;
            _bellSource = bellSource;
        }
    }
}
