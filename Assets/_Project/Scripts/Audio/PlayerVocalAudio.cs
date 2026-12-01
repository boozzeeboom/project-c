using System.Collections.Generic;
using ProjectC.Combat;
using ProjectC.Network;
using ProjectC.Player;
using Unity.Profiling;
using UnityEngine;
using Random = UnityEngine.Random;

namespace ProjectC.Audio
{
    /// <summary>
    /// T-SOUND14: звуки персонажа — прыжок, приземление, дыхание, удары, получение урона,
    /// смерть и респавн. Всё локально у владельца, кроме урона/смерти: они приходят из
    /// реплицированного HP и слышны рядом с любым игроком.
    ///
    /// Банк грузится кадрами (Voices → Sfx → Breath), как требует
    /// docs/world/sound/12_AUDIO_PERFORMANCE.md: не концентрировать загрузку и создание
    /// пула в одном кадре, не вызывать LoadAudioData впервые в PlayOneShot.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerVocalAudio : MonoBehaviour
    {
        public enum AttackSoundKind
        {
            Light = 0,
            Heavy = 1,
            Ranged = 2,
        }

        private const string VoiceFolder = "Audio/Player/Voices";
        private const string SfxFolder = "Audio/Player/Sfx";
        private const string BreathFolder = "Audio/Player/Breath";

        private static readonly ProfilerMarker _voiceBankMarker = new("Audio.Player.LoadVoiceBank");
        private static readonly ProfilerMarker _sfxBankMarker = new("Audio.Player.LoadSfxBank");
        private static readonly ProfilerMarker _breathBankMarker = new("Audio.Player.LoadBreathBank");

        [Header("Громкость")]
        [Tooltip("Голос: прыжок, удар, урон, смерть")]
        [SerializeField, Range(0f, 1f)] private float _voiceVolume = 0.55f;

        [Tooltip("Физика: свист прыжка, удар тела, замах, попадание")]
        [SerializeField, Range(0f, 1f)] private float _sfxVolume = 0.5f;

        [Tooltip("Дыхание: вдох/выдох на бегу и в покое")]
        [SerializeField, Range(0f, 1f)] private float _breathVolume = 0.3f;

        [Tooltip("Мастер-множитель компонента")]
        [SerializeField, Range(0f, 1f)] private float _masterVolume = 1f;

        [Header("Дыхание")]
        [Tooltip("Скорость, выше которой персонаж считается бегущим (м/с)")]
        [SerializeField] private float _runSpeedThreshold = 3.5f;

        [SerializeField] private float _runBreathMin = 2.4f;
        [SerializeField] private float _runBreathMax = 4.2f;
        [SerializeField] private float _idleSighMin = 16f;
        [SerializeField] private float _idleSighMax = 34f;

        [Header("Приземление")]
        [Tooltip("Минимальное время в воздухе для звука тела (с)")]
        [SerializeField] private float _landThudAirTime = 0.15f;

        [Tooltip("Минимальное время в воздухе для голосового «уф» (с)")]
        [SerializeField] private float _landVoiceAirTime = 0.45f;

        private AudioSource _voiceSource;
        private AudioSource _sfxSource;
        private AudioSource _breathSource;

        private CharacterController _controller;
        private NetworkPlayer _player;
        private PlayerTarget _target;
        private bool _subscribed;
        private bool _ready;
        private bool _dead;
        private bool _hasValidHp;
        private int _lastHp;

        private AudioClip[] _jumpClips = System.Array.Empty<AudioClip>();
        private AudioClip[] _landClips = System.Array.Empty<AudioClip>();
        private AudioClip[] _attackClips = System.Array.Empty<AudioClip>();
        private AudioClip[] _hurtClips = System.Array.Empty<AudioClip>();
        private AudioClip[] _deathClips = System.Array.Empty<AudioClip>();
        private AudioClip[] _respawnClips = System.Array.Empty<AudioClip>();

        private AudioClip[] _whooshClips = System.Array.Empty<AudioClip>();
        private AudioClip[] _thudClips = System.Array.Empty<AudioClip>();
        private AudioClip[] _swingLightClips = System.Array.Empty<AudioClip>();
        private AudioClip[] _swingHeavyClips = System.Array.Empty<AudioClip>();
        private AudioClip[] _hitFleshClips = System.Array.Empty<AudioClip>();

        private AudioClip[] _breathInClips = System.Array.Empty<AudioClip>();
        private AudioClip[] _breathOutClips = System.Array.Empty<AudioClip>();

        private AudioClip _lastJump;
        private AudioClip _lastLand;
        private AudioClip _lastAttack;
        private AudioClip _lastHurt;
        private AudioClip _lastDeath;
        private AudioClip _lastRespawn;
        private AudioClip _lastWhoosh;
        private AudioClip _lastThud;
        private AudioClip _lastSwing;
        private AudioClip _lastHit;
        private AudioClip _lastBreath;

        private bool _wasGrounded = true;
        private float _airTime;
        private float _nextRunBreath;
        private float _nextIdleSigh;
        private float _nextHurtTime;
        private Vector3 _lastPosition;

        public float VoiceVolume
        {
            get => _voiceVolume;
            set => _voiceVolume = Mathf.Clamp01(value);
        }

        public float SfxVolume
        {
            get => _sfxVolume;
            set => _sfxVolume = Mathf.Clamp01(value);
        }

        public float BreathVolume
        {
            get => _breathVolume;
            set => _breathVolume = Mathf.Clamp01(value);
        }

        public float Master
        {
            get => _masterVolume;
            set => _masterVolume = Mathf.Clamp01(value);
        }

        public int VoiceClipCount =>
            _jumpClips.Length + _landClips.Length + _attackClips.Length +
            _hurtClips.Length + _deathClips.Length + _respawnClips.Length;

        public int SfxClipCount =>
            _whooshClips.Length + _thudClips.Length + _swingLightClips.Length +
            _swingHeavyClips.Length + _hitFleshClips.Length;

        public int BreathClipCount => _breathInClips.Length + _breathOutClips.Length;

        private bool IsLocallyControlled
        {
            get
            {
                if (_player == null) return true;
                return _player.IsSpawned && _player.IsOwner;
            }
        }

        private void Awake()
        {
            if (GetComponent<NetworkPlayerSpawner>() != null)
            {
                enabled = false;
                return;
            }

            _controller = GetComponent<CharacterController>();
            _player = GetComponent<NetworkPlayer>();
            _lastPosition = transform.position;

            _voiceSource = CreateSource("PlayerVoice", AudioChannel.Voice);
            _sfxSource = CreateSource("PlayerSfx", AudioChannel.Sfx);
            _breathSource = CreateSource("PlayerBreath", AudioChannel.Voice);
        }

        private void Start()
        {
            _nextRunBreath = Time.time + Random.Range(_runBreathMin, _runBreathMax);
            _nextIdleSigh = Time.time + Random.Range(_idleSighMin, _idleSighMax);
            TrySubscribeHp();
            StartCoroutine(BuildBanks());
        }

        private System.Collections.IEnumerator BuildBanks()
        {
            yield return null;
            if (this == null) yield break;
            using (_voiceBankMarker.Auto()) BuildVoiceBank(Resources.LoadAll<AudioClip>(VoiceFolder));

            yield return null;
            if (this == null) yield break;
            using (_sfxBankMarker.Auto()) BuildSfxBank(Resources.LoadAll<AudioClip>(SfxFolder));

            yield return null;
            if (this == null) yield break;
            using (_breathBankMarker.Auto()) BuildBreathBank(Resources.LoadAll<AudioClip>(BreathFolder));

            _ready = true;
        }

        private void Update()
        {
            if (!_subscribed) TrySubscribeHp();
            if (!_ready || _dead || !IsLocallyControlled) return;

            float dt = Time.deltaTime;
            UpdateGrounding(dt);
            UpdateBreathing(dt);
            _lastPosition = transform.position;
        }

        private void OnDisable()
        {
            if (_target != null && _subscribed)
            {
                _target.HpChanged -= HandleHpChanged;
                _subscribed = false;
            }
        }

        private void TrySubscribeHp()
        {
            if (_subscribed) return;
            if (_target == null)
            {
                if (!TryGetComponent(out _target)) return;
            }
            _target.HpChanged += HandleHpChanged;
            _subscribed = true;
            int hp = _target.GetCurrentHp();
            if (hp > 0)
            {
                _lastHp = hp;
                _hasValidHp = true;
            }
        }

        private void HandleHpChanged(int previous, int current)
        {
            if (!_hasValidHp)
            {
                if (current <= 0) return;
                _hasValidHp = true;
                _lastHp = current;
                return;
            }

            if (current < _lastHp)
            {
                int damage = _lastHp - current;
                _lastHp = current;
                if (current <= 0) PlayDeath();
                else if (!_dead) PlayHurt(damage);
                return;
            }

            if (current > _lastHp)
            {
                bool respawn = _dead || previous <= 0;
                _lastHp = current;
                if (respawn) PlayRespawn();
            }
        }

        /// <summary>Прыжок владельца: короткий свист и усилие.</summary>
        public void NotifyJump()
        {
            if (!_ready || _dead) return;

            PlaySfx(_whooshClips, ref _lastWhoosh, _sfxVolume * _masterVolume * 0.8f, 0.95f, 1.05f);
            PlayVoice(_jumpClips, ref _lastJump, _voiceVolume * _masterVolume * 0.9f, 0.95f, 1.08f);
        }

        /// <summary>Активирован удар/навык владельца. Ranged/Throw — только голос, без замаха.</summary>
        public void NotifyAttack(AttackSoundKind kind)
        {
            if (!_ready || _dead) return;

            if (kind != AttackSoundKind.Ranged)
            {
                AudioClip[] bank = kind == AttackSoundKind.Heavy ? _swingHeavyClips : _swingLightClips;
                float scale = kind == AttackSoundKind.Heavy ? 1f : 0.8f;
                PlaySfx(bank, ref _lastSwing, _sfxVolume * _masterVolume * scale, 0.92f, 1.06f);
            }

            if (Random.value < 0.85f)
            {
                float scale = kind == AttackSoundKind.Heavy ? 1f : 0.9f;
                PlayVoice(_attackClips, ref _lastAttack, _voiceVolume * _masterVolume * scale, 0.94f, 1.07f);
            }
        }

        private void UpdateGrounding(float dt)
        {
            if (_controller == null)
            {
                _airTime = 0f;
                return;
            }

            if (!_controller.enabled)
            {
                _wasGrounded = true;
                _airTime = 0f;
                return;
            }

            bool grounded = _controller.isGrounded;
            if (grounded && !_wasGrounded)
            {
                if (_airTime >= _landThudAirTime)
                    PlaySfx(_thudClips, ref _lastThud, _sfxVolume * _masterVolume * 0.7f, 0.9f, 1.02f);
                if (_airTime >= _landVoiceAirTime)
                    PlayVoice(_landClips, ref _lastLand, _voiceVolume * _masterVolume * 0.8f, 0.92f, 1.02f);
            }

            if (!grounded) _airTime += dt;
            else _airTime = 0f;
            _wasGrounded = grounded;
        }

        private void UpdateBreathing(float dt)
        {
            Vector3 delta = transform.position - _lastPosition;
            delta.y = 0f;
            float speed = dt > 0.0001f ? delta.magnitude / dt : 0f;

            if (speed > _runSpeedThreshold)
            {
                if (Time.time < _nextRunBreath) return;
                _nextRunBreath = Time.time + Random.Range(_runBreathMin, _runBreathMax);
                PlayBreath(Random.value < 0.65f ? _breathOutClips : _breathInClips, 1f);
                _nextIdleSigh = Time.time + Random.Range(_idleSighMin, _idleSighMax);
                return;
            }

            if (speed > 0.2f || Time.time < _nextIdleSigh) return;
            _nextIdleSigh = Time.time + Random.Range(_idleSighMin, _idleSighMax);
            PlayBreath(_breathOutClips, 0.7f);
        }

        private void PlayBreath(AudioClip[] bank, float scale)
        {
            if (_breathSource == null || bank.Length == 0) return;
            AudioClip clip = Pick(bank, ref _lastBreath);
            if (clip == null) return;

            _breathSource.pitch = Random.Range(0.94f, 1.05f);
            _breathSource.PlayOneShot(clip, Mathf.Clamp01(_breathVolume * _masterVolume * scale));
        }

        private void PlayHurt(int damage)
        {
            if (Time.time < _nextHurtTime) return;
            _nextHurtTime = Time.time + 0.35f;

            float scale = Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(damage / 40f));
            PlayVoice(_hurtClips, ref _lastHurt, _voiceVolume * _masterVolume * scale, 0.9f, 1.02f);
            PlaySfx(_hitFleshClips, ref _lastHit, _sfxVolume * _masterVolume * 0.8f, 0.88f, 1f);
        }

        private void PlayDeath()
        {
            if (_dead) return;
            _dead = true;
            PlayVoice(_deathClips, ref _lastDeath, _voiceVolume * _masterVolume, 0.9f, 1f);
            PlaySfx(_thudClips, ref _lastThud, _sfxVolume * _masterVolume, 0.82f, 0.95f);
        }

        private void PlayRespawn()
        {
            _dead = false;
            _airTime = 0f;
            _wasGrounded = true;
            _nextRunBreath = Time.time + Random.Range(_runBreathMin, _runBreathMax);
            _nextIdleSigh = Time.time + Random.Range(_idleSighMin, _idleSighMax);
            PlayVoice(_respawnClips, ref _lastRespawn, _voiceVolume * _masterVolume * 0.9f, 0.96f, 1.04f);
            PlayBreath(_breathInClips, 0.9f);
        }

        private void PlayVoice(AudioClip[] bank, ref AudioClip last, float volume, float pitchMin, float pitchMax)
        {
            Play(_voiceSource, bank, ref last, volume, pitchMin, pitchMax);
        }

        private void PlaySfx(AudioClip[] bank, ref AudioClip last, float volume, float pitchMin, float pitchMax)
        {
            Play(_sfxSource, bank, ref last, volume, pitchMin, pitchMax);
        }

        private static void Play(AudioSource source, AudioClip[] bank, ref AudioClip last,
            float volume, float pitchMin, float pitchMax)
        {
            if (source == null || bank.Length == 0) return;
            AudioClip clip = Pick(bank, ref last);
            if (clip == null) return;

            float gain = Mathf.Clamp01(volume);
            if (gain <= 0.001f) return;
            source.pitch = Random.Range(pitchMin, pitchMax);
            source.PlayOneShot(clip, gain);
        }

        private static AudioClip Pick(AudioClip[] bank, ref AudioClip last)
        {
            if (bank == null || bank.Length == 0) return null;
            if (bank.Length == 1) return bank[0];

            for (int attempt = 0; attempt < 6; attempt++)
            {
                AudioClip candidate = bank[Random.Range(0, bank.Length)];
                if (candidate == null || candidate == last) continue;
                last = candidate;
                return candidate;
            }

            AudioClip fallback = bank[Random.Range(0, bank.Length)];
            last = fallback;
            return fallback;
        }

        private AudioSource CreateSource(string name, AudioChannel channel)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 1.15f, 0f);

            var source = go.AddComponent<AudioSource>();
            AudioMixRouting.Apply(source, channel);
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 2f;
            source.maxDistance = 40f;
            source.volume = 1f;
            source.priority = 48;
            return source;
        }

        private void BuildVoiceBank(AudioClip[] clips)
        {
            var jump = new List<AudioClip>(4);
            var land = new List<AudioClip>(4);
            var attack = new List<AudioClip>(8);
            var hurt = new List<AudioClip>(8);
            var death = new List<AudioClip>(4);
            var respawn = new List<AudioClip>(4);

            Split(clips, "Ply_V_Jump_", jump);
            Split(clips, "Ply_V_Land_", land);
            Split(clips, "Ply_V_Attack_", attack);
            Split(clips, "Ply_V_Hurt_", hurt);
            Split(clips, "Ply_V_Death_", death);
            Split(clips, "Ply_V_Respawn_", respawn);

            _jumpClips = jump.ToArray();
            _landClips = land.ToArray();
            _attackClips = attack.ToArray();
            _hurtClips = hurt.ToArray();
            _deathClips = death.ToArray();
            _respawnClips = respawn.ToArray();
        }

        private void BuildSfxBank(AudioClip[] clips)
        {
            var whoosh = new List<AudioClip>(4);
            var thud = new List<AudioClip>(4);
            var swingLight = new List<AudioClip>(6);
            var swingHeavy = new List<AudioClip>(6);
            var hit = new List<AudioClip>(6);

            Split(clips, "Ply_S_JumpWhoosh_", whoosh);
            Split(clips, "Ply_S_LandThud_", thud);
            Split(clips, "Ply_S_SwingLight_", swingLight);
            Split(clips, "Ply_S_SwingHeavy_", swingHeavy);
            Split(clips, "Ply_S_HitFlesh_", hit);

            _whooshClips = whoosh.ToArray();
            _thudClips = thud.ToArray();
            _swingLightClips = swingLight.ToArray();
            _swingHeavyClips = swingHeavy.ToArray();
            _hitFleshClips = hit.ToArray();
        }

        private void BuildBreathBank(AudioClip[] clips)
        {
            var inhale = new List<AudioClip>(4);
            var exhale = new List<AudioClip>(4);

            Split(clips, "Ply_B_In_", inhale);
            Split(clips, "Ply_B_Out_", exhale);

            _breathInClips = inhale.ToArray();
            _breathOutClips = exhale.ToArray();
        }

        private static void Split(AudioClip[] clips, string prefix, List<AudioClip> destination)
        {
            if (clips == null) return;
            for (int i = 0; i < clips.Length; i++)
            {
                AudioClip clip = clips[i];
                if (clip != null && clip.name.StartsWith(prefix, System.StringComparison.Ordinal))
                    destination.Add(clip);
            }
        }
    }
}
