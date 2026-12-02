using ProjectC.Player;
using ProjectC.Ship;
using ProjectC.Ship.Network;
using UnityEngine;

namespace ProjectC.Audio
{
    /// <summary>
    /// T-ALT03: локальная звуковая обратная связь пилота по высотному коридору.
    /// Компонент живёт на камере владельца, читает только телеметрию и не влияет
    /// на физику или сеть. Голос — ship AI, тревога/скрежет — SFX.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShipAltitudeAudio : MonoBehaviour
    {
        private const string BankResourceRoot = "Audio/Ship/Altitude/EN";
        private const float WarningCooldown = 8f;
        private const float TurbulenceRepeatCooldown = 6f;
        private const float TurbulenceRepeatThreshold = 0.5f;

        [Header("Громкости (F11)")]
        [Range(0f, 1f)] [SerializeField] private float _voiceVolume = 0.9f;
        [Range(0f, 1f)] [SerializeField] private float _sfxVolume = 0.9f;
        [Range(0f, 1f)] [SerializeField] private float _grindVolume = 0.6f;

        private AudioSource _voice;
        private AudioSource _alarm;
        private AudioSource _grind;

        private AudioClip[] _warnLowClips;
        private AudioClip[] _warnHighClips;
        private AudioClip[] _turbulenceClips;
        private AudioClip[] _overloadClips;
        private AudioClip[] _grindClips;

        private NetworkPlayer _player;
        private bool _bankLoaded;
        private bool _hasTelemetry;
        private AltitudeStatus _lastStatus;
        private float _nextWarnLow;
        private float _nextWarnHigh;
        private float _nextTurbulence;
        private float _nextOverload;
        private int _lastWarnLowClip = -1;
        private int _lastWarnHighClip = -1;
        private int _lastTurbulenceClip = -1;
        private int _lastOverloadClip = -1;
        private int _lastGrindClip = -1;
        private float _grindLevel;
        private float _grindTarget;
        private float _grindPitch = 0.9f;
        private float _grindPitchTarget = 0.9f;

        public float VoiceVolume
        {
            get => _voiceVolume;
            set
            {
                _voiceVolume = Mathf.Clamp01(value);
                if (_voice != null) _voice.volume = _voiceVolume;
            }
        }

        public float SfxVolume
        {
            get => _sfxVolume;
            set
            {
                _sfxVolume = Mathf.Clamp01(value);
                if (_alarm != null) _alarm.volume = _sfxVolume;
            }
        }

        public float GrindVolume
        {
            get => _grindVolume;
            set => _grindVolume = Mathf.Clamp01(value);
        }

        public int LoadedClipCount { get; private set; }
        public bool IsGrindActive => _grind != null && _grind.isPlaying && _grindLevel > 0.01f;

        public string StatusText
        {
            get
            {
                if (_player == null || !_player.IsInShip || _player.CurrentShip == null)
                    return "нет корабля";

                ShipTelemetryState telemetry = _player.CurrentShip.TelemetryState;
                if (!telemetry.hasAltitudeCorridor) return "нет коридора";

                switch ((AltitudeStatus)telemetry.altitudeStatus)
                {
                    case AltitudeStatus.WarningLower: return "WarningLower";
                    case AltitudeStatus.WarningUpper: return "WarningUpper";
                    case AltitudeStatus.DangerLower: return "DangerLower";
                    case AltitudeStatus.DangerUpper: return "DangerUpper";
                    default: return "Safe";
                }
            }
        }

        private void Awake()
        {
            // Активируется только Bind() для локального владельца камеры.
            enabled = false;
        }

        /// <summary>Вызывается NetworkPlayer.SpawnCamera после создания камеры владельца.</summary>
        public void Bind(NetworkPlayer player)
        {
            if (player == null || !player.IsOwner)
            {
                _player = null;
                enabled = false;
                return;
            }

            _player = player;
            EnsureBankLoaded();
            EnsureSources();
            ApplySourceVolumes();
            _hasTelemetry = false;
            enabled = true;
        }

        private void OnDisable()
        {
            SilenceNow();
        }

        private void Update()
        {
            if (_player == null || !_player.IsOwner) return;

            ShipController ship = _player.CurrentShip;
            if (ship == null || !_player.IsInShip)
            {
                SilenceNow();
                return;
            }

            ShipTelemetryState telemetry = ship.TelemetryState;
            if (!telemetry.hasAltitudeCorridor || telemetry.lastUpdateServerTime <= 0d || ship.IsDocked)
            {
                SilenceNow();
                return;
            }

            AltitudeStatus status = telemetry.altitudeStatus <= (byte)AltitudeStatus.DangerUpper
                ? (AltitudeStatus)telemetry.altitudeStatus
                : AltitudeStatus.Safe;
            float severity = telemetry.altitudeSeverity * (1f / 255f);
            bool lowerLifted = telemetry.altitudeLowerUnlimited;
            bool upperLifted = telemetry.altitudeUpperUnlimited;
            float now = Time.unscaledTime;

            bool entered = !_hasTelemetry || status != _lastStatus;
            _hasTelemetry = true;
            _lastStatus = status;

            if (entered)
            {
                HandleStatusEntered(status, lowerLifted, upperLifted, now);
            }
            else if (status == AltitudeStatus.DangerLower && !lowerLifted &&
                     severity > TurbulenceRepeatThreshold && now >= _nextTurbulence)
            {
                PlayRandom(_alarm, _turbulenceClips, ref _lastTurbulenceClip);
                _nextTurbulence = now + TurbulenceRepeatCooldown;
            }

            UpdateGrind(status, severity, upperLifted);
        }

        private void HandleStatusEntered(AltitudeStatus status, bool lowerLifted, bool upperLifted, float now)
        {
            switch (status)
            {
                case AltitudeStatus.WarningLower:
                    if (!lowerLifted && now >= _nextWarnLow)
                    {
                        PlayRandom(_voice, _warnLowClips, ref _lastWarnLowClip);
                        _nextWarnLow = now + WarningCooldown;
                    }
                    break;

                case AltitudeStatus.WarningUpper:
                    if (!upperLifted && now >= _nextWarnHigh)
                    {
                        PlayRandom(_voice, _warnHighClips, ref _lastWarnHighClip);
                        _nextWarnHigh = now + WarningCooldown;
                    }
                    break;

                case AltitudeStatus.DangerLower:
                    if (!lowerLifted)
                    {
                        PlayRandom(_alarm, _turbulenceClips, ref _lastTurbulenceClip);
                        _nextTurbulence = now + TurbulenceRepeatCooldown;
                    }
                    break;

                case AltitudeStatus.DangerUpper:
                    if (!upperLifted && now >= _nextOverload)
                    {
                        PlayRandom(_alarm, _overloadClips, ref _lastOverloadClip);
                        _nextOverload = now + WarningCooldown;
                    }
                    break;
            }
        }

        private void UpdateGrind(AltitudeStatus status, float severity, bool upperLifted)
        {
            if (_grind == null) return;

            bool wantGrind = status == AltitudeStatus.DangerUpper && !upperLifted && _grindVolume > 0.0001f;
            if (wantGrind)
            {
                if (!_grind.isPlaying)
                {
                    _grind.volume = 0f;
                    _grind.pitch = 0.9f;
                    _grindLevel = 0f;
                    _grindPitch = 0.9f;
                    _grind.clip = PickGrindClip();
                    if (_grind.clip != null) _grind.Play();
                }

                _grindTarget = _grindVolume * Mathf.Lerp(0.35f, 1f, severity);
                _grindPitchTarget = Mathf.Lerp(0.88f, 1.12f, severity);
            }
            else
            {
                _grindTarget = 0f;
            }

            float smoothing = 1f - Mathf.Exp(-4f * Time.unscaledDeltaTime);
            _grindLevel = Mathf.Lerp(_grindLevel, _grindTarget, smoothing);
            _grindPitch = Mathf.Lerp(_grindPitch, _grindPitchTarget, smoothing);

            if (!wantGrind && _grindLevel <= 0.002f)
            {
                _grindLevel = 0f;
                if (_grind.isPlaying) _grind.Stop();
            }

            _grind.volume = _grindLevel;
            _grind.pitch = _grindPitch;
        }

        private AudioClip PickGrindClip()
        {
            if (_grindClips == null || _grindClips.Length == 0) return null;
            int index = _grindClips.Length == 1 ? 0 : Random.Range(0, _grindClips.Length);
            if (_grindClips.Length > 1 && index == _lastGrindClip)
                index = (index + 1) % _grindClips.Length;
            _lastGrindClip = index;
            return _grindClips[index];
        }

        private void EnsureBankLoaded()
        {
            if (_bankLoaded) return;
            _bankLoaded = true;

            _warnLowClips = LoadClips("Ship_Alt_WarnLow_", 3);
            _warnHighClips = LoadClips("Ship_Alt_WarnHigh_", 3);
            _turbulenceClips = LoadClips("Ship_Alt_Turbulence_", 3);
            _overloadClips = LoadClips("Ship_Alt_Overload_", 3);
            _grindClips = LoadClips("Ship_Alt_Grind_Loop_", 2);

            LoadedClipCount = CountClips(_warnLowClips) + CountClips(_warnHighClips) +
                              CountClips(_turbulenceClips) + CountClips(_overloadClips) +
                              CountClips(_grindClips);

            if (LoadedClipCount == 0)
                Debug.LogWarning("[ShipAltitudeAudio] Банк не найден: Resources/" + BankResourceRoot, this);
        }

        private static AudioClip[] LoadClips(string prefix, int count)
        {
            var clips = new AudioClip[count];
            for (int i = 0; i < count; i++)
            {
                string name = prefix + (i + 1).ToString("D2");
                clips[i] = Resources.Load<AudioClip>(BankResourceRoot + "/" + name);
            }
            return clips;
        }

        private static int CountClips(AudioClip[] clips)
        {
            int count = 0;
            if (clips == null) return count;
            for (int i = 0; i < clips.Length; i++)
                if (clips[i] != null) count++;
            return count;
        }

        private void EnsureSources()
        {
            if (_voice != null) return;

            _voice = CreateSource("ShipAltitude_Voice", AudioChannel.Voice, false);
            _alarm = CreateSource("ShipAltitude_Alarm", AudioChannel.Sfx, false);
            _grind = CreateSource("ShipAltitude_Grind", AudioChannel.Sfx, true);
        }

        private AudioSource CreateSource(string sourceName, AudioChannel channel, bool loop)
        {
            var sourceObject = new GameObject(sourceName);
            sourceObject.transform.SetParent(transform, false);
            var source = sourceObject.AddComponent<AudioSource>();
            AudioMixRouting.Apply(source, channel);
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0f;
            source.dopplerLevel = 0f;
            source.volume = 1f;
            source.clip = null;
            return source;
        }

        private void ApplySourceVolumes()
        {
            if (_voice != null) _voice.volume = _voiceVolume;
            if (_alarm != null) _alarm.volume = _sfxVolume;
            if (_grind != null) _grind.volume = _grindLevel;
        }

        private static void PlayRandom(AudioSource source, AudioClip[] clips, ref int lastIndex)
        {
            if (source == null || clips == null || clips.Length == 0) return;

            int index = clips.Length == 1 ? 0 : Random.Range(0, clips.Length);
            if (clips.Length > 1 && index == lastIndex)
                index = (index + 1) % clips.Length;

            lastIndex = index;
            AudioClip clip = clips[index];
            if (clip == null) return;

            source.Stop();
            source.PlayOneShot(clip);
        }

        private void SilenceNow()
        {
            _hasTelemetry = false;
            if (_voice != null && _voice.isPlaying) _voice.Stop();
            if (_alarm != null && _alarm.isPlaying) _alarm.Stop();
            if (_grind != null)
            {
                if (_grind.isPlaying) _grind.Stop();
                _grindLevel = 0f;
                _grindTarget = 0f;
            }
        }
    }
}
