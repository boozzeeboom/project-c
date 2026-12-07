using UnityEngine;

namespace ProjectC.Companions
{
    /// <summary>
    /// T-COMP01: процедурная анимация визуала компаньона — вращение роторов,
    /// колёс, парение и пульсация "глаза". Работает и на префабе-пикапе (без
    /// агента — только idle-анимация), и на активном компаньоне (берёт скорость
    /// у CompanionAgent).
    /// </summary>
    public class CompanionVisualMotion : MonoBehaviour
    {
        [Header("Rotors (flying)")]
        [SerializeField] private Transform[] _rotors;
        [SerializeField] private float _rotorIdleSpeed = 120f;
        [SerializeField] private float _rotorFlySpeed = 1100f;

        [Header("Wheels (ground)")]
        [SerializeField] private Transform[] _wheels;
        [Tooltip("Радиус колеса (м) — для пересчёта скорости в угловую.")]
        [SerializeField] private float _wheelRadius = 0.17f;
        [SerializeField] private float _wheelSpeedScale = 1f;

        [Header("Bob")]
        [SerializeField] private Transform _bobRoot;
        [SerializeField] private float _bobAmplitude = 0.035f;
        [SerializeField] private float _bobSpeed = 2f;

        [Header("Eye glow")]
        [SerializeField] private Renderer _eyeRenderer;
        [SerializeField] private Color _eyeColor = new Color(0.2f, 0.9f, 1f, 1f);
        [SerializeField] private float _eyePulseSpeed = 2.6f;
        [Range(0f, 2f)] [SerializeField] private float _eyePulseMin = 0.55f;
        [Range(0f, 8f)] [SerializeField] private float _eyePulseMax = 2.4f;

        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private CompanionAgent _agent;
        private MaterialPropertyBlock _mpb;
        private Vector3 _bobBase;
        private bool _bobBaseCaptured;

        private void Awake()
        {
            _agent = GetComponentInParent<CompanionAgent>();
            _mpb = new MaterialPropertyBlock();
            if (_bobRoot != null)
            {
                _bobBase = _bobRoot.localPosition;
                _bobBaseCaptured = true;
            }
        }

        private void Update()
        {
            if (_agent == null) _agent = GetComponentInParent<CompanionAgent>();

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            bool flying = _agent != null && _agent.Kind == CompanionKind.Flying;
            float speed = _agent != null ? _agent.CurrentSpeed : 0f;

            if (_rotors != null)
            {
                float rotorSpeed = flying ? Mathf.Lerp(_rotorIdleSpeed, _rotorFlySpeed,
                    Mathf.Clamp01(speed / 6f)) : _rotorIdleSpeed;
                for (int i = 0; i < _rotors.Length; i++)
                {
                    if (_rotors[i] != null) _rotors[i].Rotate(0f, rotorSpeed * dt, 0f, Space.Self);
                }
            }

            if (_wheels != null && _wheelRadius > 0.001f)
            {
                float angular = speed / _wheelRadius * Mathf.Rad2Deg * _wheelSpeedScale;
                for (int i = 0; i < _wheels.Length; i++)
                {
                    if (_wheels[i] != null) _wheels[i].Rotate(0f, angular * dt, 0f, Space.Self);
                }
            }

            if (_bobRoot != null && _bobBaseCaptured)
            {
                float amplitude = flying ? _bobAmplitude : 0f;
                _bobRoot.localPosition = _bobBase +
                    Vector3.up * (Mathf.Sin(Time.time * _bobSpeed) * amplitude);
            }

            if (_eyeRenderer != null)
            {
                float pulse = Mathf.Lerp(_eyePulseMin, _eyePulseMax,
                    0.5f + 0.5f * Mathf.Sin(Time.time * _eyePulseSpeed));
                _eyeRenderer.GetPropertyBlock(_mpb);
                _mpb.SetColor(EmissionColorId, _eyeColor * pulse);
                _eyeRenderer.SetPropertyBlock(_mpb);
            }
        }
    }
}
