using UnityEngine;

namespace ProjectC.Companions
{
    /// <summary>
    /// T-COMP02: звук компаньона — зацикленный idle/move с кроссфейдом по
    /// скорости и редкие «чириканья». Источники 3D, тихие, с ограниченной
    /// дистанцией, чтобы 20 компаньонов не забивали микс.
    /// </summary>
    public class CompanionAudio : MonoBehaviour
    {
        [Header("Clips")]
        [SerializeField] private AudioClip _idleLoop;
        [SerializeField] private AudioClip _moveLoop;
        [SerializeField] private AudioClip[] _chirps;

        [Header("Mix")]
        [Range(0f, 1f)] [SerializeField] private float _volume = 0.38f;
        [SerializeField] private float _minChirpInterval = 9f;
        [SerializeField] private float _maxChirpInterval = 18f;
        [SerializeField] private float _maxDistance = 22f;

        private CompanionAgent _agent;
        private AudioSource _loopSource;
        private AudioSource _oneShotSource;
        private float _nextChirp;
        private float _pitchOffset = 1f;

        public AudioClip IdleClip => _idleLoop;
        public AudioClip MoveClip => _moveLoop;

        private void Awake()
        {
            _agent = GetComponentInParent<CompanionAgent>();
            _loopSource = gameObject.AddComponent<AudioSource>();
            _loopSource.loop = true;
            _loopSource.playOnAwake = false;
            _loopSource.spatialBlend = 1f;
            _loopSource.rolloffMode = AudioRolloffMode.Linear;
            _loopSource.minDistance = 1.5f;
            _loopSource.maxDistance = _maxDistance;
            _loopSource.volume = _volume * 0.6f;

            _oneShotSource = gameObject.AddComponent<AudioSource>();
            _oneShotSource.playOnAwake = false;
            _oneShotSource.spatialBlend = 1f;
            _oneShotSource.rolloffMode = AudioRolloffMode.Linear;
            _oneShotSource.minDistance = 1.5f;
            _oneShotSource.maxDistance = _maxDistance;

            if (_idleLoop != null)
            {
                _loopSource.clip = _idleLoop;
                _loopSource.Play();
            }

            _nextChirp = Time.time + Random.Range(2f, 5f);
        }

        private void Update()
        {
            if (_loopSource == null) return;
            if (_agent == null) _agent = GetComponentInParent<CompanionAgent>();

            float t = _agent != null ? Mathf.Clamp01(_agent.CurrentSpeed / 5.5f) : 0f;

            if (_idleLoop != null && _moveLoop != null)
            {
                // Один источник: на ходу подменяем клип, чтобы не держать два
                // зацикленных голоса на каждого компаньона.
                AudioClip want = t > 0.35f ? _moveLoop : _idleLoop;
                if (_loopSource.clip != want)
                {
                    _loopSource.clip = want;
                    _loopSource.Play();
                }
                _loopSource.volume = Mathf.Lerp(_volume * 0.55f, _volume, t);
                _loopSource.pitch = Mathf.Lerp(0.94f, 1.08f, t) * _pitchOffset;
            }

            if (Time.time >= _nextChirp)
            {
                PlayChirp();
                _nextChirp = Time.time + Random.Range(_minChirpInterval, _maxChirpInterval);
            }
        }

        public void PlayChirp()
        {
            if (_oneShotSource == null || _chirps == null || _chirps.Length == 0) return;
            var clip = _chirps[Random.Range(0, _chirps.Length)];
            if (clip == null) return;
            _oneShotSource.pitch = Random.Range(0.92f, 1.12f) * _pitchOffset;
            _oneShotSource.PlayOneShot(clip, _volume);
        }

        /// <summary>T-COMP03: индивидуальный тембр скрафченного компаньона.</summary>
        public void SetPitchOffset(float mult)
        {
            _pitchOffset = Mathf.Clamp(mult, 0.7f, 1.35f);
        }
    }
}
