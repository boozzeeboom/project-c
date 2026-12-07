// SatelliteDishMechanism.cs (T-SATD01) — наведение большой спутниковой тарелки.
// База вращается по Y (азимут), чаша качается по возвышению. Цель считается
// от времени суток: медленный суточный дрейф + периодическое сканирование с
// реверсом направления. Пивоты приходят из Blender/FBX, поэтому оси берутся
// из родительских трансформов, а не из сериализованных локальных осей.

using System;
using System.Collections.Generic;
using ProjectC.Core;
using UnityEngine;

namespace ProjectC.World.Communications
{
    [DisallowMultipleComponent]
    public sealed class SatelliteDishMechanism : MonoBehaviour
    {
        public enum SpinAxis { Up = 0, Right = 1, Forward = 2 }

        [Serializable]
        public sealed class SpinUnit
        {
            [Tooltip("Меш вращающейся детали. Ориджин должен быть на оси (из FBX).")]
            public Transform target;

            [Tooltip("Ось вращения в пространстве корня префаба.")]
            public SpinAxis axis = SpinAxis.Up;

            [Tooltip("Обороты в минуту. Отрицательное значение — обратное вращение.")]
            public float rpm = 60f;

            [Tooltip("Сдвиг фазы 0..1, чтобы соседние детали не выглядели синхронными.")]
            [Range(0f, 1f)] public float phase = 0f;
        }

        [Header("Азимут (база по Y)")]
        [SerializeField] private Transform _yawBase;
        [Tooltip("Базовый азимут, градусы. 0 — направление +Z корня префаба.")]
        [SerializeField] private float _baseAzimuth = 0f;
        [Tooltip("Полуразмах сканирования по азимуту, градусы.")]
        [Range(0f, 170f)] [SerializeField] private float _azimuthSweep = 65f;
        [Tooltip("Период полного прохода сканирования (туда-обратно), секунды.")]
        [Min(20f)] [SerializeField] private float _scanPeriodSeconds = 210f;
        [Tooltip("Суточный дрейф азимута, градусов за игровой час. 15 = полный оборот за сутки.")]
        [Range(0f, 30f)] [SerializeField] private float _degreesPerHour = 15f;
        [Min(0.05f)] [SerializeField] private float _yawSpeed = 2.2f;

        [Header("Возвышение (чаша)")]
        [SerializeField] private Transform _dish;
        [Tooltip("Маркер на оси чаши (облучатель). По нему определяется знак качания.")]
        [SerializeField] private Transform _aimMarker;
        [Tooltip("Угол чаши в позе модели, градусы над горизонтом.")]
        [Range(-10f, 90f)] [SerializeField] private float _baseElevation = 34f;
        [Tooltip("Нижняя граница наведения — к горизонту.")]
        [Range(-10f, 90f)] [SerializeField] private float _horizonElevation = 6f;
        [Tooltip("Верхняя граница наведения — в небо.")]
        [Range(0f, 90f)] [SerializeField] private float _skyElevation = 80f;
        [Tooltip("Центр качания ночью, градусы.")]
        [Range(0f, 90f)] [SerializeField] private float _nightElevation = 28f;
        [Tooltip("Центр качания днём, градусы.")]
        [Range(0f, 90f)] [SerializeField] private float _dayElevation = 56f;
        [Tooltip("Дополнительный размах качания чаши, градусы.")]
        [Range(0f, 40f)] [SerializeField] private float _elevationSweep = 18f;
        [Min(0.05f)] [SerializeField] private float _elevationSpeed = 1.1f;

        [Header("Вращатели")]
        [SerializeField] private List<SpinUnit> _spinners = new List<SpinUnit>();

        [Header("Время суток")]
        [SerializeField] private bool _useDayNightClock = true;
        [Tooltip("Резервные часы, если DayNightController ещё не создан.")]
        [Range(0f, 24f)] [SerializeField] private float _fallbackHour = 12f;
        [Min(0f)] [SerializeField] private float _fallbackHoursPerSecond = 0.02f;

        [Header("Передача данных")]
        [Tooltip("Интервал случайных сеансов связи, секунды.")]
        [SerializeField] private Vector2 _transmissionInterval = new Vector2(14f, 34f);

        [Header("Работа")]
        [SerializeField] private bool _running = true;
        [Range(0f, 2f)] [SerializeField] private float _speedMultiplier = 1f;

        private Quaternion _yawBaseLocal;
        private Quaternion _dishLocal;
        private Quaternion[] _spinBaseLocals;
        private Vector3[] _spinLocalAxes;
        private float[] _spinAngles;
        private float _azimuth;
        private float _pitch;
        private float _elevationSign = 1f;
        private float _time;
        private float _hour;
        private int _lastScanDirection;
        private bool _elevationLimitLatched;
        private float _nextTransmission;
        private bool _initialized;

        /// <summary>Сканирование дошло до края и развернулось.</summary>
        public event Action DirectionReversed;

        /// <summary>Чаша дошла до горизонта или до верхней границы (текущий угол).</summary>
        public event Action<float> ElevationLimitReached;

        /// <summary>Периодический сеанс связи (для радиопомех/статики).</summary>
        public event Action TransmissionPulse;

        public bool Running
        {
            get => _running;
            set => _running = value;
        }

        public float SpeedMultiplier
        {
            get => _speedMultiplier;
            set => _speedMultiplier = Mathf.Clamp(value, 0f, 2f);
        }

        public float CurrentAzimuth => _azimuth;
        public float CurrentElevation => _baseElevation + _pitch;
        public float CurrentHour => _hour;
        public int SpinnerCount => _spinners.Count;
        public IReadOnlyList<SpinUnit> Spinners => _spinners;
        public Transform YawBase => _yawBase;
        public Transform Dish => _dish;

        /// <summary>Сборщик префаба: привязывает подвижные части, найденные в FBX.</summary>
        public void Bind(Transform yawBase, Transform dish, Transform aimMarker, List<SpinUnit> spinners)
        {
            _yawBase = yawBase;
            _dish = dish;
            _aimMarker = aimMarker;
            _spinners = spinners ?? new List<SpinUnit>();
        }

        private void Awake()
        {
            if (_yawBase != null) _yawBaseLocal = _yawBase.localRotation;
            if (_dish != null) _dishLocal = _dish.localRotation;
            ResolveElevationSign();

            int count = _spinners.Count;
            _spinBaseLocals = new Quaternion[count];
            _spinLocalAxes = new Vector3[count];
            _spinAngles = new float[count];
            for (int i = 0; i < count; i++)
            {
                SpinUnit unit = _spinners[i];
                if (unit?.target == null) continue;
                _spinBaseLocals[i] = unit.target.localRotation;
                _spinLocalAxes[i] = ResolveSpinAxis(unit.target, unit.axis);
                _spinAngles[i] = Mathf.Repeat(unit.phase * 360f, 360f);
            }

            _hour = ReadHour();
            _time = 0f;
            _azimuth = TargetAzimuth(_hour, 0f);
            _pitch = Mathf.Clamp(TargetElevation(_hour, 0f) - _baseElevation,
                                 _horizonElevation - _baseElevation,
                                 _skyElevation - _baseElevation);
            _lastScanDirection = 1;
            _nextTransmission = UnityEngine.Random.Range(_transmissionInterval.x, _transmissionInterval.y);
            _initialized = true;
            ApplyOrientation();
            ApplySpinners(0f);
        }

        private void Update()
        {
            if (!_initialized) return;

            float dt = Time.deltaTime;
            if (dt <= 0f || !_running) return;

            dt *= _speedMultiplier;
            _time += dt;
            _hour = ReadHour();

            float phase = _time / Mathf.Max(20f, _scanPeriodSeconds) * Mathf.PI * 2f;
            float scan = Mathf.Sin(phase);
            int direction = Mathf.Cos(phase) >= 0f ? 1 : -1;
            if (direction != _lastScanDirection)
            {
                _lastScanDirection = direction;
                DirectionReversed?.Invoke();
            }

            float targetAzimuth = TargetAzimuth(_hour, scan);
            float targetElevation = TargetElevation(_hour, _time);

            _azimuth = Mathf.MoveTowardsAngle(_azimuth, targetAzimuth, _yawSpeed * dt);
            float targetPitch = Mathf.Clamp(targetElevation - _baseElevation,
                                            _horizonElevation - _baseElevation,
                                            _skyElevation - _baseElevation);
            _pitch = Mathf.MoveTowards(_pitch, targetPitch, _elevationSpeed * dt);

            ApplyOrientation();
            ApplySpinners(dt);
            CheckElevationLimit();

            _nextTransmission -= dt;
            if (_nextTransmission <= 0f)
            {
                _nextTransmission = UnityEngine.Random.Range(_transmissionInterval.x, _transmissionInterval.y);
                TransmissionPulse?.Invoke();
            }
        }

        private float ReadHour()
        {
            if (_useDayNightClock)
            {
                DayNightController dayNight = DayNightController.Instance;
                if (dayNight != null) return Mathf.Repeat(dayNight.ServerTimeOfDay, 24f);

                ServerWeatherController weather = ServerWeatherController.Instance;
                if (weather != null) return Mathf.Repeat(weather.TimeOfDay, 24f);
            }

            _fallbackHour = Mathf.Repeat(_fallbackHour + Time.deltaTime * _fallbackHoursPerSecond, 24f);
            return _fallbackHour;
        }

        private float TargetAzimuth(float hour, float scan)
        {
            return _baseAzimuth + (hour - 12f) * _degreesPerHour + scan * _azimuthSweep;
        }

        private float TargetElevation(float hour, float time)
        {
            float dayArc = Mathf.Clamp01(Mathf.Sin((hour - 6f) / 12f * Mathf.PI));
            float center = Mathf.Lerp(_nightElevation, _dayElevation, dayArc);
            float sweep = Mathf.Sin(time / Mathf.Max(20f, _scanPeriodSeconds) * Mathf.PI * 2f) * _elevationSweep;
            return Mathf.Clamp(center + sweep, _horizonElevation, _skyElevation);
        }

        private void ApplyOrientation()
        {
            if (_yawBase == null) return;

            Transform yawParent = _yawBase.parent;
            Quaternion yawParentRotation = yawParent != null ? yawParent.rotation : Quaternion.identity;
            Vector3 yawAxis = yawParent != null ? yawParent.up : Vector3.up;
            _yawBase.rotation = Quaternion.AngleAxis(_azimuth, yawAxis) * (yawParentRotation * _yawBaseLocal);

            if (_dish == null) return;

            Transform dishParent = _dish.parent;
            Quaternion dishParentRotation = dishParent != null ? dishParent.rotation : Quaternion.identity;
            Vector3 pitchAxis = dishParentRotation * Vector3.right;
            _dish.rotation = Quaternion.AngleAxis(_pitch * _elevationSign, pitchAxis) *
                             (dishParentRotation * _dishLocal);
        }

        /// <summary>
        /// FBX может прийти с поворотом -90 X, поэтому знак качания проверяется
        /// по маркеру облучателя: положительное возвышение должно поднимать его вверх.
        /// </summary>
        private void ResolveElevationSign()
        {
            _elevationSign = 1f;
            if (_dish == null || _aimMarker == null) return;

            Vector3 baseDirection = (_aimMarker.position - _dish.position).normalized;
            if (baseDirection.sqrMagnitude < 0.0001f) return;

            Transform parent = _dish.parent;
            Vector3 pitchAxis = parent != null ? parent.rotation * Vector3.right : Vector3.right;
            Vector3 testDirection = Quaternion.AngleAxis(1f, pitchAxis) * baseDirection;
            if (Vector3.Dot(testDirection - baseDirection, transform.up) < 0f)
                _elevationSign = -1f;
        }

        private void ApplySpinners(float dt)
        {
            for (int i = 0; i < _spinners.Count; i++)
            {
                SpinUnit unit = _spinners[i];
                if (unit?.target == null) continue;

                _spinAngles[i] = Mathf.Repeat(_spinAngles[i] + unit.rpm * 6f * dt, 360f);
                unit.target.localRotation = _spinBaseLocals[i] *
                                            Quaternion.AngleAxis(_spinAngles[i], _spinLocalAxes[i]);
            }
        }

        private Vector3 ResolveSpinAxis(Transform target, SpinAxis axis)
        {
            Vector3 worldAxis;
            switch (axis)
            {
                case SpinAxis.Right: worldAxis = transform.right; break;
                case SpinAxis.Forward: worldAxis = transform.forward; break;
                default: worldAxis = transform.up; break;
            }
            return target.InverseTransformDirection(worldAxis).normalized;
        }

        private void CheckElevationLimit()
        {
            float elevation = _baseElevation + _pitch;
            bool atLimit = elevation <= _horizonElevation + 0.6f || elevation >= _skyElevation - 0.6f;
            if (atLimit && !_elevationLimitLatched)
            {
                _elevationLimitLatched = true;
                ElevationLimitReached?.Invoke(elevation);
            }
            else if (!atLimit)
            {
                _elevationLimitLatched = false;
            }
        }

        private void OnValidate()
        {
            _scanPeriodSeconds = Mathf.Max(20f, _scanPeriodSeconds);
            _horizonElevation = Mathf.Clamp(_horizonElevation, -10f, 89f);
            _skyElevation = Mathf.Clamp(_skyElevation, _horizonElevation + 1f, 90f);
            _nightElevation = Mathf.Clamp(_nightElevation, _horizonElevation, _skyElevation);
            _dayElevation = Mathf.Clamp(_dayElevation, _horizonElevation, _skyElevation);
            _baseElevation = Mathf.Clamp(_baseElevation, _horizonElevation, _skyElevation);
        }
    }
}
