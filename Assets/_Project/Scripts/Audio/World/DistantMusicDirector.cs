using ProjectC.Player;
using Unity.Netcode;
using UnityEngine;

namespace ProjectC.Audio
{
    /// <summary>
    /// T-SOUND07: музыка главного меню и «дальняя» музыка мира.
    ///
    /// Меню играет полноценные треки (по умолчанию Zenith Silence intro целиком),
    /// мир — редкие тихие треки с низким срезом (AudioLowPass) и паузами между ними,
    /// плюс редкий хоровой всплеск «Аааа» как акцент. Всё управляется одной ручкой
    /// MusicVolume (ползунок «Музыка» в F11).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DistantMusicDirector : MonoBehaviour
    {
        private const string MenuFolder = "Audio/Music/Menu";
        private const string WorldFolder = "Audio/Music/World";
        private const string ChoirFolder = "Audio/Music/Choir";

        [Header("Громкость: меню и мир отдельно")]
        [SerializeField, Range(0f, 1f)] private float _menuVolume = 0.30f;
        [SerializeField, Range(0f, 1f)] private float _worldVolume = 0.35f;
        [SerializeField, Range(0f, 1.5f)] private float _menuGain = 0.45f;
        [SerializeField, Range(0f, 1.5f)] private float _worldGain = 0.6f;
        [SerializeField, Range(0f, 1.5f)] private float _choirGain = 0.45f;

        [Header("Плейлист")]
        [SerializeField] private float _fadeIn = 4f;
        [SerializeField] private float _fadeOut = 6f;
        [SerializeField] private float _menuGap = 8f;
        [SerializeField] private Vector2 _worldGap = new Vector2(25f, 70f);
        [SerializeField, Range(500f, 22000f)] private float _worldLowPassHz = 2400f;
        [SerializeField] private float _modeFade = 2.5f;

        [Header("Хоровой всплеск")]
        [SerializeField] private Vector2 _choirGap = new Vector2(90f, 180f);
        [SerializeField] private float _choirFadeIn = 7f;
        [SerializeField] private float _choirFadeOut = 9f;

        private AudioSource _source;
        private AudioSource _choir;
        private AudioLowPassFilter _lowPass;

        private AudioClip[] _menuClips = System.Array.Empty<AudioClip>();
        private AudioClip[] _worldClips = System.Array.Empty<AudioClip>();
        private AudioClip _choirClip;
        private AudioClip _lastMenuClip;
        private AudioClip _lastWorldClip;

        private bool _inWorld;
        private bool _switchPending;
        private bool _switchTarget;
        private float _modeHold = 1f;
        private float _nextModeCheck;
        private float _gapUntil;
        private float _nextChoir;

        /// <summary>0…1 — громкость трека главного меню (ползунок F11).</summary>
        public float MenuVolume
        {
            get => _menuVolume;
            set
            {
                _menuVolume = Mathf.Clamp01(value);
                ApplyVolume();
            }
        }

        /// <summary>0…1 — громкость дальней музыки мира (ползунок F11).</summary>
        public float WorldVolume
        {
            get => _worldVolume;
            set
            {
                _worldVolume = Mathf.Clamp01(value);
                ApplyVolume();
            }
        }

        public bool InWorld => _inWorld;
        public int MenuClipCount => _menuClips.Length;
        public int WorldClipCount => _worldClips.Length;
        public bool HasChoirClip => _choirClip != null;

        public void Initialize()
        {
            _menuClips = LoadBank(MenuFolder);
            _worldClips = LoadBank(WorldFolder);
            AudioClip[] choir = LoadBank(ChoirFolder);
            _choirClip = choir.Length > 0 ? choir[0] : null;

            _source = CreateSource("Music", true, out _lowPass);
            _choir = CreateSource("ChoirSwell", false, out _);

            _inWorld = HasLocalPlayer();
            _nextModeCheck = Time.unscaledTime + 0.5f;
            _gapUntil = Time.unscaledTime;
            _nextChoir = Time.unscaledTime + Random.Range(_choirGap.x, _choirGap.y);
            _modeHold = 0f;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            float now = Time.unscaledTime;

            if (now >= _nextModeCheck)
            {
                _nextModeCheck = now + 0.5f;
                bool inWorld = HasLocalPlayer();
                if (inWorld != _inWorld && !_switchPending)
                {
                    _switchPending = true;
                    _switchTarget = inWorld;
                }
            }

            if (_switchPending)
            {
                _modeHold = Mathf.MoveTowards(_modeHold, 0f, dt / Mathf.Max(0.1f, _modeFade));
                ApplyVolume();
                if (_modeHold <= 0.0001f)
                {
                    StopAll();
                    _inWorld = _switchTarget;
                    _switchPending = false;
                    _gapUntil = now + 0.3f;
                    if (_lowPass != null)
                        _lowPass.cutoffFrequency = _inWorld ? _worldLowPassHz : 22000f;
                    _nextChoir = now + Random.Range(_choirGap.x, _choirGap.y);
                }
                TickChoir(now, dt);
                return;
            }

            if (_modeHold < 1f) _modeHold = Mathf.MoveTowards(_modeHold, 1f, dt / Mathf.Max(0.1f, _modeFade));

            TickMusic(now);
            TickChoir(now, dt);
        }

        private void TickMusic(float now)
        {
            if (_source == null) return;

            if (!_source.isPlaying)
            {
                if (now >= _gapUntil) StartNextTrack(now);
                ApplyVolume();
                return;
            }

            // Конец трека: плавно гасим последние секунды, чтобы не было щелчка.
            AudioClip clip = _source.clip;
            if (clip != null && clip.length - _source.time <= 0.05f)
            {
                _source.Stop();
                float gap = _inWorld ? Random.Range(_worldGap.x, _worldGap.y) : _menuGap;
                _gapUntil = now + Mathf.Max(0f, gap);
                ApplyVolume();
                return;
            }

            ApplyVolume();
        }

        private void StartNextTrack(float now)
        {
            AudioClip clip = _inWorld
                ? Pick(_worldClips, ref _lastWorldClip)
                : Pick(_menuClips, ref _lastMenuClip);
            if (clip == null) return;

            _source.clip = clip;
            _source.volume = 0f;
            _source.Play();
            ApplyVolume();
        }

        private void TickChoir(float now, float dt)
        {
            if (_choir == null || _choirClip == null) return;

            if (!_inWorld || _switchPending)
            {
                if (_choir.isPlaying) _choir.Stop();
                return;
            }

            if (!_choir.isPlaying)
            {
                if (now >= _nextChoir)
                {
                    _choir.clip = _choirClip;
                    _choir.volume = 0f;
                    _choir.Play();
                    _nextChoir = now + _choirClip.length + Random.Range(_choirGap.x, _choirGap.y);
                }
                return;
            }

            float t = _choir.time;
            float remaining = _choir.clip != null ? _choir.clip.length - t : 0f;
            float env = Mathf.Min(1f, t / Mathf.Max(0.1f, _choirFadeIn));
            env *= Mathf.Min(1f, remaining / Mathf.Max(0.1f, _choirFadeOut));
            _choir.volume = env * _choirGain * _worldVolume * _modeHold;
        }

        private void ApplyVolume()
        {
            if (_source == null) return;

            float gain = _inWorld ? _worldGain : _menuGain;
            float env = 1f;
            if (_source.isPlaying && _source.clip != null)
            {
                float t = _source.time;
                float remaining = _source.clip.length - t;
                env = Mathf.Min(1f, t / Mathf.Max(0.1f, _fadeIn));
                env *= Mathf.Min(1f, remaining / Mathf.Max(0.1f, _fadeOut));
            }
            float volume = _inWorld ? _worldVolume : _menuVolume;
            _source.volume = Mathf.Clamp01(env * _modeHold * gain * volume);
        }

        private void StopAll()
        {
            if (_source != null) _source.Stop();
            if (_choir != null) _choir.Stop();
        }

        private void OnDestroy()
        {
            StopAll();
        }

        private static AudioClip Pick(AudioClip[] bank, ref AudioClip last)
        {
            if (bank == null || bank.Length == 0) return null;
            if (bank.Length == 1) return bank[0];

            AudioClip picked = null;
            for (int guard = 0; guard < 8; guard++)
            {
                picked = bank[Random.Range(0, bank.Length)];
                if (picked != null && picked != last) break;
            }
            last = picked;
            return picked;
        }

        private static AudioClip[] LoadBank(string folder)
        {
            AudioClip[] clips = Resources.LoadAll<AudioClip>(folder);
            if (clips == null || clips.Length == 0) return System.Array.Empty<AudioClip>();

            var list = new System.Collections.Generic.List<AudioClip>(clips.Length);
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null) list.Add(clips[i]);
            }
            return list.ToArray();
        }

        private AudioSource CreateSource(string objectName, bool withFilter, out AudioLowPassFilter filter)
        {
            var go = new GameObject(objectName);
            go.transform.SetParent(transform, false);

            var source = go.AddComponent<AudioSource>();
            AudioMixRouting.Apply(source, AudioChannel.Music);
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 0f;
            source.dopplerLevel = 0f;
            source.bypassListenerEffects = false;
            source.volume = 0f;

            filter = null;
            if (withFilter)
            {
                filter = go.AddComponent<AudioLowPassFilter>();
                filter.cutoffFrequency = 22000f;
                filter.lowpassResonanceQ = 0.7f;
            }
            return source;
        }

        private static bool HasLocalPlayer()
        {
            var network = NetworkManager.Singleton;
            if (network == null || !network.IsClient || !network.IsListening) return false;
            var playerObject = network.SpawnManager?.GetLocalPlayerObject();
            return playerObject != null && playerObject.TryGetComponent<NetworkPlayer>(out var player)
                && player.IsSpawned && player.IsOwner && player.gameObject.activeInHierarchy;
        }
    }
}
