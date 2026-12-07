using UnityEngine;

namespace ProjectC.Companions
{
    /// <summary>
    /// T-COMP02: VFX компаньона. Летающие получают струи/кольцо вниз,
    /// наземные — пыль из-под корпуса на ходу. Интенсивность привязана к
    /// скорости, на месте системы почти не светятся.
    /// </summary>
    public class CompanionVfx : MonoBehaviour
    {
        [SerializeField] private ParticleSystem _thrust;
        [SerializeField] private ParticleSystem _dust;
        [SerializeField] private Light _glowLight;

        [Header("Rates")]
        [SerializeField] private float _maxThrustRate = 34f;
        [SerializeField] private float _maxDustRate = 24f;
        [SerializeField] private float _glowBase = 0.35f;
        [SerializeField] private float _glowMax = 1.1f;

        private CompanionAgent _agent;
        private ParticleSystem.EmissionModule _thrustEmission;
        private ParticleSystem.EmissionModule _dustEmission;
        private bool _ready;

        public bool HasThrust => _thrust != null;
        public bool HasDust => _dust != null;

        private void Awake()
        {
            _agent = GetComponentInParent<CompanionAgent>();
            if (_thrust != null)
            {
                _thrustEmission = _thrust.emission;
                _thrust.Play();
            }
            if (_dust != null)
            {
                _dustEmission = _dust.emission;
                _dust.Play();
            }
            _ready = true;
        }

        private void Update()
        {
            if (!_ready) return;
            if (_agent == null) _agent = GetComponentInParent<CompanionAgent>();
            float speed = _agent != null ? _agent.CurrentSpeed : 0f;
            float t = Mathf.Clamp01(speed / 5.5f);

            if (_thrust != null)
            {
                _thrustEmission.rateOverTime = Mathf.Lerp(6f, _maxThrustRate, t);
            }
            if (_dust != null)
            {
                float rate = speed > 0.4f ? Mathf.Lerp(4f, _maxDustRate, t) : 0f;
                _dustEmission.rateOverTime = rate;
            }
            if (_glowLight != null)
            {
                _glowLight.intensity = Mathf.Lerp(_glowBase, _glowMax, t);
            }
        }
    }
}
