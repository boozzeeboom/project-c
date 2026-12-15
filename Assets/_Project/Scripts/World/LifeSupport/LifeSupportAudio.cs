// LifeSupportAudio.cs (T-LIFE50) — ближний звук сооружения.
// Две бесшовные петли (основной агрегат + пар/вода/вентиляция) и случайные
// одноразовые акценты (клапан, сброс пара, скрип, храповик). Все источники
// пространственные, линейный спад: слышно у сооружения, не через полкарты.

using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.World.LifeSupport
{
    [DisallowMultipleComponent]
    public sealed class LifeSupportAudio : MonoBehaviour
    {
        [Header("Петли")]
        [SerializeField] private AudioClip _primaryLoop;
        [SerializeField] private AudioClip _secondaryLoop;

        [Header("Акценты")]
        [SerializeField] private AudioClip[] _accentClips;

        [Header("Источники")]
        [SerializeField] private AudioSource _primarySource;
        [SerializeField] private AudioSource _secondarySource;
        [SerializeField] private AudioSource _accentSource;

        [Header("Настройка")]
        [Range(0f, 1f)] [SerializeField] private float _primaryVolume = 0.45f;
        [Range(0f, 1f)] [SerializeField] private float _secondaryVolume = 0.26f;
        [Range(0f, 1f)] [SerializeField] private float _accentVolume = 0.34f;
        [SerializeField] private Vector2 _accentInterval = new Vector2(14f, 30f);
        [Tooltip("Максимальная дистанция слушателя, на которой играет акцент.")]
        [Min(4f)] [SerializeField] private float _accentRange = 32f;
        [Tooltip("Секунды плавного входа петель.")]
        [Min(0f)] [SerializeField] private float _fadeIn = 2.5f;

        private float _primaryTarget;
        private float _secondaryTarget;
        private float _fade;
        private float _nextAccent;
        private Transform _listener;
        private bool _started;

        // T-SOUND17: реестр живых сооружений и общий множитель из F11 («Город»).
        private static readonly HashSet<LifeSupportAudio> Live = new HashSet<LifeSupportAudio>();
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

        /// <summary>T-SOUND17: общий множитель громкости жизнеобеспечения из F11.</summary>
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
            if (_primarySource != null)
                _primarySource.volume = Mathf.Clamp01(_primaryTarget * _fade * EffectiveVolume);
            if (_secondarySource != null)
                _secondarySource.volume = Mathf.Clamp01(_secondaryTarget * _fade * EffectiveVolume);
        }

        public bool HasAllClips =>
            _primaryLoop != null && _secondaryLoop != null &&
            _accentClips != null && _accentClips.Length > 0;

        public bool HasAllSources =>
            _primarySource != null && _secondarySource != null && _accentSource != null;

        public void Bind(AudioClip primary, AudioClip secondary, AudioClip[] accents,
                         AudioSource primarySource, AudioSource secondarySource,
                         AudioSource accentSource, float primaryVolume,
                         float secondaryVolume, float accentVolume,
                         Vector2 accentInterval, float accentRange)
        {
            _primaryLoop = primary;
            _secondaryLoop = secondary;
            _accentClips = accents;
            _primarySource = primarySource;
            _secondarySource = secondarySource;
            _accentSource = accentSource;
            _primaryVolume = primaryVolume;
            _secondaryVolume = secondaryVolume;
            _accentVolume = accentVolume;
            _accentInterval = accentInterval;
            _accentRange = accentRange;
            _started = false;
        }

        private void OnEnable()
        {
            Live.Add(this);
            ResolveSources();
            _primaryTarget = _primaryVolume;
            _secondaryTarget = _secondaryVolume;
            _fade = 0f;
            _nextAccent = Random.Range(_accentInterval.x, _accentInterval.y);
            StartLoops();
            // T-PERF64: дистанционный гейт — дальние петли не тратят голоса FMOD.
            StationAudioDirector.Register(this, transform,
                new[] { _primarySource, _secondarySource, _accentSource });
        }

        private void OnDisable()
        {
            Live.Remove(this);
            StationAudioDirector.Unregister(this);
        }

        private void StartLoops()
        {
            if (_started) return;
            _started = true;
            if (_primarySource != null && _primaryLoop != null)
            {
                _primarySource.clip = _primaryLoop;
                _primarySource.loop = true;
                _primarySource.volume = 0f;
                _primarySource.Play();
            }
            if (_secondarySource != null && _secondaryLoop != null)
            {
                _secondarySource.clip = _secondaryLoop;
                _secondarySource.loop = true;
                _secondarySource.volume = 0f;
                _secondarySource.Play();
            }
        }

        private void ResolveSources()
        {
            Transform audioRoot = transform.Find("Audio");
            if (_primarySource == null && audioRoot != null)
                _primarySource = FindSource(audioRoot, "Audio_Loop_Primary");
            if (_secondarySource == null && audioRoot != null)
                _secondarySource = FindSource(audioRoot, "Audio_Loop_Secondary");
            if (_accentSource == null && audioRoot != null)
                _accentSource = FindSource(audioRoot, "Audio_Accent");
        }

        private static AudioSource FindSource(Transform root, string name)
        {
            var all = root.GetComponentsInChildren<AudioSource>(true);
            for (int i = 0; i < all.Length; i++)
                if (all[i].name == name) return all[i];
            return null;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _fade = Mathf.MoveTowards(_fade, 1f, dt / Mathf.Max(0.1f, _fadeIn));
            if (_primarySource != null)
                _primarySource.volume = Mathf.Clamp01(_primaryTarget * _fade * EffectiveVolume);
            if (_secondarySource != null)
                _secondarySource.volume = Mathf.Clamp01(_secondaryTarget * _fade * EffectiveVolume);

            _nextAccent -= dt;
            if (_nextAccent > 0f) return;
            _nextAccent = Random.Range(_accentInterval.x, _accentInterval.y);

            if (_accentSource == null || _accentClips == null || _accentClips.Length == 0 || !_accentSource.enabled)
                return;
            if (!WithinAccentRange()) return;

            AudioClip clip = _accentClips[Random.Range(0, _accentClips.Length)];
            if (clip == null) return;
            _accentSource.pitch = Random.Range(0.94f, 1.06f);
            _accentSource.PlayOneShot(clip, Mathf.Clamp01(_accentVolume * EffectiveVolume));
        }

        private bool WithinAccentRange()
        {
            if (_listener == null)
            {
                var l = Object.FindAnyObjectByType<AudioListener>();
                if (l != null) _listener = l.transform;
                else if (Camera.main != null) _listener = Camera.main.transform;
            }
            if (_listener == null) return true;
            return (_listener.position - transform.position).sqrMagnitude <=
                   _accentRange * _accentRange;
        }
    }
}
