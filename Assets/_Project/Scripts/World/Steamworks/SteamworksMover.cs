using UnityEngine;

namespace ProjectC.World.Steamworks
{
    /// <summary>
    /// T-STEAM50: вращение/качание/ход движимой части здания.
    /// Ось задаётся в локальном пространстве объекта; базовая поза кэшируется
    /// в Awake, поэтому нет накопления ошибки и всё безопасно для Floating Origin.
    /// T-PERF40: своего Update больше нет — позу выставляет SteamworksMotionDirector
    /// одним проходом и только для частей ближе порога (7 234 вызова Update были
    /// 6.2 мс кадра и столько же в перепросчёте габаритов рендереров).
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
        private Vector3 _normAxis = Vector3.up;
        private Transform _transform;
        private bool _cached;

        /// <summary>Близко к игроку — директор анимирует; далеко — часть стоит в базовой позе.</summary>
        internal bool IsNear { get; private set; }
        internal bool IsVeryNear { get; set; }
        internal int LiveIndex { get; set; } = -1;
        internal int NearIndex { get; set; } = -1;
        internal Transform CachedTransform => _transform != null ? _transform : (_transform = transform);

        private void Awake()
        {
            CacheBasePose();
        }

        private void OnEnable()
        {
            CacheBasePose();
            Apply(0f);
            SteamworksMotionDirector.Register(this);
        }

        private void OnDisable()
        {
            SteamworksMotionDirector.Unregister(this);
        }

        /// <summary>Вызов директора: смена режима близости с гистерезисом.</summary>
        internal void SetNear(bool near)
        {
            if (IsNear == near) return;
            IsNear = near;
            if (!near) Apply(0f);
        }

        /// <summary>Вызов директора: один кадр анимации (абсолютное время, пропуски кадров безопасны).</summary>
        internal void TickFromDirector(float time, float unscaledTime)
        {
            Apply(_useUnscaledTime ? unscaledTime : time);
        }

        /// <summary>Настройка из Editor-сборщика префаба.</summary>
        public void Bind(MotionMode mode, Vector3 localAxis, float speed,
                         float amplitude, float frequency, float phase)
        {
            _mode = mode;
            _axis = localAxis.sqrMagnitude > 0.0001f ? localAxis.normalized : Vector3.up;
            _normAxis = _axis;
            _speed = speed;
            _amplitude = amplitude;
            _frequency = frequency;
            _phase = phase;
        }

        private void CacheBasePose()
        {
            _transform = transform;
            _baseRotation = _transform.localRotation;
            _basePosition = _transform.localPosition;
            _normAxis = _axis.sqrMagnitude > 0.0001f ? _axis.normalized : Vector3.up;
            _cached = true;
        }

        private void Apply(float time)
        {
            if (!_cached) CacheBasePose();

            switch (_mode)
            {
                case MotionMode.Spin:
                    _transform.localRotation = _baseRotation * Quaternion.AngleAxis(_speed * time, _normAxis);
                    break;

                case MotionMode.Swing:
                {
                    float angle = _amplitude * Mathf.Sin(2f * Mathf.PI * _frequency * time + _phase);
                    _transform.localRotation = _baseRotation * Quaternion.AngleAxis(angle, _normAxis);
                    break;
                }

                case MotionMode.Slide:
                {
                    float offset = _amplitude * Mathf.Sin(2f * Mathf.PI * _frequency * time + _phase);
                    _transform.localPosition = _basePosition + _normAxis * offset;
                    break;
                }
            }
        }
    }
}
