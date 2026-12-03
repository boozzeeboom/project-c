using System.Collections.Generic;
using ProjectC.Combat;
using ProjectC.Customisation;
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

        private const string VoiceMaleFolder = "Audio/Player/Voices/Male";
        private const string VoiceFemaleFolder = "Audio/Player/Voices/Female";
        private const string SfxFolder = "Audio/Player/Sfx";
        private const string BreathMaleFolder = "Audio/Player/Breath/Male";
        private const string BreathFemaleFolder = "Audio/Player/Breath/Female";

        private static readonly ProfilerMarker _voiceMaleBankMarker = new("Audio.Player.LoadVoiceBankM");
        private static readonly ProfilerMarker _voiceFemaleBankMarker = new("Audio.Player.LoadVoiceBankF");
        private static readonly ProfilerMarker _sfxBankMarker = new("Audio.Player.LoadSfxBank");
        private static readonly ProfilerMarker _breathMaleBankMarker = new("Audio.Player.LoadBreathBankM");
        private static readonly ProfilerMarker _breathFemaleBankMarker = new("Audio.Player.LoadBreathBankF");

        [Header("Громкость")]
        [Tooltip("Усилие: прыжок, приземление, удар")]
        [SerializeField, Range(0f, 1f)] private float _effortVolume = 0.42f;

        [Tooltip("Голос урона, смерти и респавна")]
        [SerializeField, Range(0f, 1f)] private float _damageVoiceVolume = 0.5f;

        [Tooltip("Физика: свист прыжка, удар тела, замах, попадание")]
        [SerializeField, Range(0f, 1f)] private float _sfxVolume = 0.45f;

        [Tooltip("Дыхание: вдох/выдох на бегу и в покое")]
        [SerializeField, Range(0f, 1f)] private float _breathVolume = 0.18f;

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

        private sealed class VocalSet
        {
            public AudioClip[] Jump = System.Array.Empty<AudioClip>();
            public AudioClip[] Land = System.Array.Empty<AudioClip>();
            public AudioClip[] Attack = System.Array.Empty<AudioClip>();
            public AudioClip[] Hurt = System.Array.Empty<AudioClip>();
            public AudioClip[] Death = System.Array.Empty<AudioClip>();
            public AudioClip[] Respawn = System.Array.Empty<AudioClip>();
            public AudioClip[] BreathIn = System.Array.Empty<AudioClip>();
            public AudioClip[] BreathOut = System.Array.Empty<AudioClip>();

            public int VoiceCount => Jump.Length + Land.Length + Attack.Length +
                                     Hurt.Length + Death.Length + Respawn.Length;
            public int BreathCount => BreathIn.Length + BreathOut.Length;
        }

        private readonly VocalSet _male = new VocalSet();
        private readonly VocalSet _female = new VocalSet();
        private VocalSet _activeVoices;
        private CharacterCustomisationApplier _customisation;
        private CharacterBodyType _bodyType;
        private bool _bodyTypeKnown;

        private AudioClip[] _whooshClips = System.Array.Empty<AudioClip>();
        private AudioClip[] _thudClips = System.Array.Empty<AudioClip>();
        private AudioClip[] _swingLightClips = System.Array.Empty<AudioClip>();
        private AudioClip[] _swingHeavyClips = System.Array.Empty<AudioClip>();
        private AudioClip[] _hitFleshClips = System.Array.Empty<AudioClip>();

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

        /// <summary>T-SOUND16: усилие — прыжок, приземление, удар.</summary>
        public float EffortVolume
        {
            get => _effortVolume;
            set => _effortVolume = Mathf.Clamp01(value);
        }

        /// <summary>T-SOUND16: голос урона, смерти и респавна.</summary>
        public float DamageVoiceVolume
        {
            get => _damageVoiceVolume;
            set => _damageVoiceVolume = Mathf.Clamp01(value);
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

        public int VoiceClipCount => _activeVoices != null ? _activeVoices.VoiceCount : 0;

        public int SfxClipCount =>
            _whooshClips.Length + _thudClips.Length + _swingLightClips.Length +
            _swingHeavyClips.Length + _hitFleshClips.Length;

        public int BreathClipCount => _activeVoices != null ? _activeVoices.BreathCount : 0;

        public CharacterBodyType ActiveBodyType => _bodyType;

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
            _activeVoices = _male;
        }

        private void Start()
        {
            _nextRunBreath = Time.time + Random.Range(_runBreathMin, _runBreathMax);
            _nextIdleSigh = Time.time + Random.Range(_idleSighMin, _idleSighMax);
            RefreshBodyType();
            TrySubscribeHp();
            StartCoroutine(BuildBanks());
        }

        private System.Collections.IEnumerator BuildBanks()
        {
            yield return null;
            if (this == null) yield break;
            using (_voiceMaleBankMarker.Auto())
                BuildVoiceBank(Resources.LoadAll<AudioClip>(VoiceMaleFolder), _male);

            yield return null;
            if (this == null) yield break;
            using (_voiceFemaleBankMarker.Auto())
                BuildVoiceBank(Resources.LoadAll<AudioClip>(VoiceFemaleFolder), _female);

            yield return null;
            if (this == null) yield break;
            using (_breathMaleBankMarker.Auto())
                BuildBreathBank(Resources.LoadAll<AudioClip>(BreathMaleFolder), _male);

            yield return null;
            if (this == null) yield break;
            using (_breathFemaleBankMarker.Auto())
                BuildBreathBank(Resources.LoadAll<AudioClip>(BreathFemaleFolder), _female);

            yield return null;
            if (this == null) yield break;
            using (_sfxBankMarker.Auto()) BuildSfxBank(Resources.LoadAll<AudioClip>(SfxFolder));

            _ready = true;
            RefreshBodyType();
        }

        private void Update()
        {
            if (!_subscribed) TrySubscribeHp();
            RefreshBodyType();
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

        /// <summary>
        /// T-SOUND15: выбрать мужской/женский банк по телу персонажа. Опрос дешёвый,
        /// зато ловит и смену в меню, и поздний снапшот кастомизации, и swap на респавне.
        /// </summary>
        private void RefreshBodyType()
        {
            if (_customisation == null && !TryGetComponent(out _customisation)) return;

            CharacterBodyType type = _customisation.CurrentBodyType;
            if (_bodyTypeKnown && type == _bodyType && _activeVoices != null) return;

            _bodyType = type;
            _bodyTypeKnown = true;
            _activeVoices = type == CharacterBodyType.Female ? _female : _male;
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
            PlayVoice(_activeVoices.Jump, ref _lastJump, _effortVolume * _masterVolume * 0.75f, 0.98f, 1.02f);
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
                float scale = kind == AttackSoundKind.Heavy ? 1f : 0.85f;
                PlayVoice(_activeVoices.Attack, ref _lastAttack, _effortVolume * _masterVolume * scale, 0.97f, 1.03f);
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
                    PlayVoice(_activeVoices.Land, ref _lastLand, _effortVolume * _masterVolume * 0.7f, 0.96f, 1.0f);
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
                PlayBreath(Random.value < 0.65f ? _activeVoices.BreathOut : _activeVoices.BreathIn, 0.85f);
                _nextIdleSigh = Time.time + Random.Range(_idleSighMin, _idleSighMax);
                return;
            }

            if (speed > 0.2f || Time.time < _nextIdleSigh) return;
            _nextIdleSigh = Time.time + Random.Range(_idleSighMin, _idleSighMax);
            PlayBreath(_activeVoices.BreathOut, 0.55f);
        }

        private void PlayBreath(AudioClip[] bank, float scale)
        {
            if (_breathSource == null || bank.Length == 0) return;
            AudioClip clip = Pick(bank, ref _lastBreath);
            if (clip == null) return;

            _breathSource.pitch = Random.Range(0.97f, 1.03f);
            _breathSource.PlayOneShot(clip, Mathf.Clamp01(_breathVolume * _masterVolume * scale));
        }

        private void PlayHurt(int damage)
        {
            if (Time.time < _nextHurtTime) return;
            _nextHurtTime = Time.time + 0.35f;

            float scale = Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(damage / 40f));
            PlayVoice(_activeVoices.Hurt, ref _lastHurt, _damageVoiceVolume * _masterVolume * scale, 0.96f, 1.02f);
            PlaySfx(_hitFleshClips, ref _lastHit, _sfxVolume * _masterVolume * 0.8f, 0.88f, 1f);
        }

        private void PlayDeath()
        {
            if (_dead) return;
            _dead = true;
            PlayVoice(_activeVoices.Death, ref _lastDeath, _damageVoiceVolume * _masterVolume, 0.95f, 1f);
            PlaySfx(_thudClips, ref _lastThud, _sfxVolume * _masterVolume, 0.82f, 0.95f);
        }

        private void PlayRespawn()
        {
            _dead = false;
            _airTime = 0f;
            _wasGrounded = true;
            _nextRunBreath = Time.time + Random.Range(_runBreathMin, _runBreathMax);
            _nextIdleSigh = Time.time + Random.Range(_idleSighMin, _idleSighMax);
            PlayVoice(_activeVoices.Respawn, ref _lastRespawn, _damageVoiceVolume * _masterVolume * 0.8f, 0.98f, 1.02f);
            PlayBreath(_activeVoices.BreathIn, 0.9f);
        }

        private void PlayVoice(AudioClip[] bank, ref AudioClip last, float volume, float pitchMin, float pitchMax)
        {
            Play(_voiceSource, bank, ref last, volume, pitchMin, pitchMax);
        }

        /// <summary>T-SOUND16: ручная прослушка из F11 — без кулдаунов и без учёта смерти.</summary>
        public enum PreviewKind
        {
            Jump = 0,
            Land = 1,
            Attack = 2,
            Hurt = 3,
            Death = 4,
            Respawn = 5,
            BreathIn = 6,
            BreathOut = 7,
        }

        public void Preview(PreviewKind kind)
        {
            if (!_ready || _activeVoices == null) return;

            switch (kind)
            {
                case PreviewKind.Jump:
                    PlaySfx(_whooshClips, ref _lastWhoosh, _sfxVolume * _masterVolume * 0.8f, 0.95f, 1.05f);
                    PlayVoice(_activeVoices.Jump, ref _lastJump, _effortVolume * _masterVolume * 0.75f, 0.98f, 1.02f);
                    break;
                case PreviewKind.Land:
                    PlaySfx(_thudClips, ref _lastThud, _sfxVolume * _masterVolume * 0.7f, 0.9f, 1.02f);
                    PlayVoice(_activeVoices.Land, ref _lastLand, _effortVolume * _masterVolume * 0.7f, 0.96f, 1.0f);
                    break;
                case PreviewKind.Attack:
                    PlaySfx(_swingLightClips, ref _lastSwing, _sfxVolume * _masterVolume * 0.8f, 0.92f, 1.06f);
                    PlayVoice(_activeVoices.Attack, ref _lastAttack, _effortVolume * _masterVolume * 0.85f, 0.97f, 1.03f);
                    break;
                case PreviewKind.Hurt:
                    PlaySfx(_hitFleshClips, ref _lastHit, _sfxVolume * _masterVolume * 0.8f, 0.88f, 1f);
                    PlayVoice(_activeVoices.Hurt, ref _lastHurt, _damageVoiceVolume * _masterVolume, 0.96f, 1.02f);
                    break;
                case PreviewKind.Death:
                    PlayVoice(_activeVoices.Death, ref _lastDeath, _damageVoiceVolume * _masterVolume, 0.95f, 1f);
                    break;
                case PreviewKind.Respawn:
                    PlayVoice(_activeVoices.Respawn, ref _lastRespawn, _damageVoiceVolume * _masterVolume * 0.8f, 0.98f, 1.02f);
                    break;
                case PreviewKind.BreathIn:
                    PlayBreath(_activeVoices.BreathIn, 1f);
                    break;
                case PreviewKind.BreathOut:
                    PlayBreath(_activeVoices.BreathOut, 1f);
                    break;
            }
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

        private static void BuildVoiceBank(AudioClip[] clips, VocalSet set)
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

            set.Jump = jump.ToArray();
            set.Land = land.ToArray();
            set.Attack = attack.ToArray();
            set.Hurt = hurt.ToArray();
            set.Death = death.ToArray();
            set.Respawn = respawn.ToArray();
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

        private static void BuildBreathBank(AudioClip[] clips, VocalSet set)
        {
            var inhale = new List<AudioClip>(4);
            var exhale = new List<AudioClip>(4);

            Split(clips, "Ply_B_In_", inhale);
            Split(clips, "Ply_B_Out_", exhale);

            set.BreathIn = inhale.ToArray();
            set.BreathOut = exhale.ToArray();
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
