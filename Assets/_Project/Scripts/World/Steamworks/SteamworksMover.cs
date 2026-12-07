using UnityEngine;

namespace ProjectC.World.Steamworks
{
    /// <summary>
    /// T-STEAM50: вращение/качание/ход движимой части здания.
    /// Ось задаётся в локальном пространстве объекта; базовая поза кэшируется
    /// в Awake, поэтому нет накопления ошибки и всё безопасно для Floating Origin.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SteamworksMover : MonoBehaviour
    {
        public enum MotionMode
        {
            Spin = 0,
            Swing = 1,
            Slide = 2,
        }

        [Header("Движение")]
        [SerializeField] private MotionMode _mode = MotionMode.Spin;
        [SerializeField] private Vector3 _axis = Vector3.up;

        [Tooltip("Скорость вращения, градусы/сек (Spin).")]
        [SerializeField] private float _speed = 60f;

        [Tooltip("Амплитуда: градусы (Swing) или метры (Slide).")]
        [SerializeField] private float _amplitude = 10f;

        [Tooltip("Частота качания/хода, Гц.")]
        [SerializeField] private float _frequency = 0.25f;

        [SerializeField] private float _phase = 0f;
        [SerializeField] private bool _useUnscaledTime = false;

        private Quaternion _baseRotation;
        private Vector3 _basePosition;
        private bool _cached;

        private void Awake()
        {
            CacheBasePose();
        }

        private void OnEnable()
        {
            CacheBasePose();
            Apply(0f);
        }

        private void Update()
        {
            Apply(_useUnscaledTime ? Time.unscaledTime : Time.time);
        }

        /// <summary>Настройка из Editor-сборщика префаба.</summary>
        public void Bind(MotionMode mode, Vector3 localAxis, float speed,
                         float amplitude, float frequency, float phase)
        {
            _mode = mode;
            _axis = localAxis.sqrMagnitude > 0.0001f ? localAxis.normalized : Vector3.up;
            _speed = speed;
            _amplitude = amplitude;
            _frequency = frequency;
            _phase = phase;
        }

        private void CacheBasePose()
        {
            _baseRotation = transform.localRotation;
            _basePosition = transform.localPosition;
            _cached = true;
        }

        private void Apply(float time)
        {
            if (!_cached) CacheBasePose();
            Vector3 axis = _axis.sqrMagnitude > 0.0001f ? _axis.normalized : Vector3.up;

            switch (_mode)
            {
                case MotionMode.Spin:
                    transform.localRotation = _baseRotation * Quaternion.AngleAxis(_speed * time, axis);
                    break;

                case MotionMode.Swing:
                {
                    float angle = _amplitude * Mathf.Sin(2f * Mathf.PI * _frequency * time + _phase);
                    transform.localRotation = _baseRotation * Quaternion.AngleAxis(angle, axis);
                    break;
                }

                case MotionMode.Slide:
                {
                    float offset = _amplitude * Mathf.Sin(2f * Mathf.PI * _frequency * time + _phase);
                    transform.localPosition = _basePosition + axis * offset;
                    break;
                }
            }
        }
    }
}
