// AirPurifierMechanism.cs (T-AIRP01) — движимые части воздухоочистителя.
// Роторы турбин вращаются вокруг собственных осей, нижние заслонки качаются
// на шарнирах. Ориджины приходят из Blender/FBX (центр ротора, верхняя кромка
// заслонки), поэтому префаб не требует пересборки пивотов в Unity.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.World.AirPurifier
{
    [DisallowMultipleComponent]
    public sealed class AirPurifierMechanism : MonoBehaviour
    {
        public enum SpinAxis { X = 0, Y = 1, Z = 2 }

        [Serializable]
        public sealed class RotorUnit
        {
            [Tooltip("Меш ротора. Ориджин должен быть на оси вращения (из FBX).")]
            public Transform rotor;

            [Tooltip("Ось вращения в локальном пространстве ротора.")]
            public SpinAxis axis = SpinAxis.Z;

            [Tooltip("Обороты в минуту. Отрицательное значение — обратное вращение.")]
            public float rpm = 420f;

            [Tooltip("Секунды разгона от 0 до рабочих оборотов при включении.")]
            [Min(0f)] public float spinUpSeconds = 6f;

            [Tooltip("Сдвиг фазы 0..1, чтобы соседние роторы не выглядели синхронными.")]
            [Range(0f, 1f)] public float phase = 0f;
        }

        [Serializable]
        public sealed class DamperUnit
        {
            [Tooltip("Меш заслонки. Ориджин — на шарнире (из FBX).")]
            public Transform damper;

            [Tooltip("Ось шарнира в локальном пространстве заслонки.")]
            public SpinAxis hingeAxis = SpinAxis.X;

            [Tooltip("Угол полностью открытой заслонки (градусы, со знаком).")]
            public float openAngle = -68f;

            [Tooltip("Угол закрытой заслонки (градусы, обычно 0).")]
            public float closedAngle = 0f;

            [Tooltip("Полный цикл «открыть-закрыть», секунды.")]
            [Min(4f)] public float cycleSeconds = 26f;

            [Tooltip("Сдвиг фазы цикла 0..1; 0 = в начале цикла заслонка закрыта.")]
            [Range(0f, 1f)] public float phase = 0f;
        }

        [Header("Роторы турбин")]
        [SerializeField] private List<RotorUnit> _rotors = new List<RotorUnit>();

        [Header("Заслонки нижнего яруса")]
        [SerializeField] private List<DamperUnit> _dampers = new List<DamperUnit>();

        [Header("Работа")]
        [SerializeField] private bool _running = true;

        [Tooltip("Общий множитель скорости вращения и качания (F11 / события).")]
        [Range(0f, 2f)] [SerializeField] private float _speedMultiplier = 1f;

        private float[] _rotorAngles;
        private Quaternion[] _rotorBaseRotations;
        private Vector3[] _rotorAxes;
        private Quaternion[] _damperBaseRotations;
        private Vector3[] _damperAxes;
        private float[] _damperOpenAngles;
        private bool[] _damperWasClosed;
        private float _spinRamp;
        private float _minSpinUp;
        private float _time;

        /// <summary>Индекс заслонки, только что дошедшей до закрытого положения.</summary>
        public event Action<int> DamperClosed;

        /// <summary>Включение/выключение механизма (поток VFX и звук могут слушать).</summary>
        public event Action<bool> RunningChanged;

        public int RotorCount => _rotors.Count;
        public int DamperCount => _dampers.Count;
        public IReadOnlyList<RotorUnit> Rotors => _rotors;
        public IReadOnlyList<DamperUnit> Dampers => _dampers;

        public bool Running
        {
            get => _running;
            set
            {
                if (_running == value) return;
                _running = value;
                RunningChanged?.Invoke(value);
            }
        }

        public float SpeedMultiplier
        {
            get => _speedMultiplier;
            set => _speedMultiplier = Mathf.Clamp(value, 0f, 2f);
        }

        private void Awake()
        {
            int rotorCount = _rotors.Count;
            _rotorAngles = new float[rotorCount];
            _rotorBaseRotations = new Quaternion[rotorCount];
            _rotorAxes = new Vector3[rotorCount];
            _minSpinUp = 6f;
            for (int i = 0; i < rotorCount; i++)
            {
                Transform rotor = _rotors[i]?.rotor;
                if (rotor == null) continue;
                _rotorBaseRotations[i] = rotor.localRotation;
                _rotorAngles[i] = _rotors[i].phase * 360f;
                _rotorAxes[i] = ResolveRotorAxis(rotor, _rotors[i].axis);
                if (_rotors[i].spinUpSeconds > 0.01f && _rotors[i].spinUpSeconds < _minSpinUp)
                    _minSpinUp = _rotors[i].spinUpSeconds;
            }

            int damperCount = _dampers.Count;
            _damperBaseRotations = new Quaternion[damperCount];
            _damperAxes = new Vector3[damperCount];
            _damperOpenAngles = new float[damperCount];
            _damperWasClosed = new bool[damperCount];
            for (int i = 0; i < damperCount; i++)
            {
                Transform damper = _dampers[i]?.damper;
                if (damper == null) continue;
                _damperBaseRotations[i] = damper.localRotation;
                _damperAxes[i] = ResolveDamperAxis(damper, _dampers[i].hingeAxis);
                _damperOpenAngles[i] = ResolveDamperOpenAngle(damper, _damperAxes[i], _dampers[i].openAngle);
                _damperWasClosed[i] = true;
            }
        }

        /// <summary>
        /// FBX приходит с локальным поворотом -90° X и масштабом 100: доверять
        /// сериализованной оси нельзя. Ось ротора — самая тонкая ось bounds меша.
        /// </summary>
        private static Vector3 ResolveRotorAxis(Transform rotor, SpinAxis fallback)
        {
            var renderer = rotor.GetComponent<Renderer>();
            if (renderer != null)
            {
                Vector3 size = renderer.localBounds.size;
                if (size.x < size.y && size.x < size.z) return Vector3.right;
                if (size.y < size.x && size.y < size.z) return Vector3.up;
                return Vector3.forward;
            }
            return Axis(fallback);
        }

        /// <summary>
        /// Шарнир заслонки — длинная горизонтальная ось её меша (X или Y).
        /// </summary>
        private static Vector3 ResolveDamperAxis(Transform damper, SpinAxis fallback)
        {
            var renderer = damper.GetComponent<Renderer>();
            if (renderer != null)
            {
                Vector3 size = renderer.localBounds.size;
                if (size.x >= size.y && size.x >= size.z) return Vector3.right;
                if (size.y >= size.x && size.y >= size.z) return Vector3.up;
            }
            return Axis(fallback);
        }

        /// <summary>
        /// Знак раскрытия: пробуем повернуть заслонку и смотрим, уходит ли её
        /// центр от корпуса. Работает при любых осях FBX и зеркалах.
        /// </summary>
        private float ResolveDamperOpenAngle(Transform damper, Vector3 axis, float openAngle)
        {
            var renderer = damper.GetComponent<Renderer>();
            if (renderer == null) return openAngle;

            Vector3 center = renderer.localBounds.center;
            Vector3 scaled = Vector3.Scale(center, damper.localScale);
            Vector3 oldWorld = damper.TransformPoint(center);
            Quaternion trialRot = damper.localRotation * Quaternion.AngleAxis(70f, axis);
            Vector3 localOffset = trialRot * scaled;
            Vector3 worldOffset = damper.parent != null
                ? damper.parent.TransformVector(localOffset)
                : localOffset;
            Vector3 trialWorld = damper.position + worldOffset;

            Vector3 outward = damper.position - transform.position;
            outward.y = 0f;
            if (outward.sqrMagnitude < 0.0001f) return openAngle;

            float dot = Vector3.Dot(trialWorld - oldWorld, outward);
            float magnitude = Mathf.Abs(openAngle);
            return dot >= 0f ? magnitude : -magnitude;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_running)
                _spinRamp = Mathf.MoveTowards(_spinRamp, 1f, dt / Mathf.Max(0.5f, _minSpinUp));
            else
                _spinRamp = Mathf.MoveTowards(_spinRamp, 0f, dt * 0.35f);

            float scaledDelta = dt * _speedMultiplier * _spinRamp;
            _time += scaledDelta;
            if (scaledDelta > 0.0001f)
                UpdateRotors(scaledDelta);

            UpdateDampers();
        }

        private void UpdateRotors(float scaledDelta)
        {
            for (int i = 0; i < _rotors.Count; i++)
            {
                RotorUnit unit = _rotors[i];
                Transform rotor = unit?.rotor;
                if (rotor == null) continue;

                float degrees = unit.rpm * 6f * scaledDelta;
                _rotorAngles[i] = Mathf.Repeat(_rotorAngles[i] + degrees, 360f);
                rotor.localRotation = _rotorBaseRotations[i] * Quaternion.AngleAxis(_rotorAngles[i], _rotorAxes[i]);
            }
        }

        private void UpdateDampers()
        {
            for (int i = 0; i < _dampers.Count; i++)
            {
                DamperUnit unit = _dampers[i];
                Transform damper = unit?.damper;
                if (damper == null) continue;

                float cycle = Mathf.Max(4f, unit.cycleSeconds);
                float t = Mathf.Repeat(_time / cycle + unit.phase, 1f);
                float wave = 0.5f - 0.5f * Mathf.Cos(t * Mathf.PI * 2f);
                float open01 = Mathf.SmoothStep(0f, 1f, wave);
                float angle = Mathf.Lerp(unit.closedAngle, _damperOpenAngles[i], open01);
                damper.localRotation = _damperBaseRotations[i] * Quaternion.AngleAxis(angle, _damperAxes[i]);

                bool closed = open01 <= 0.015f;
                if (closed && !_damperWasClosed[i])
                {
                    _damperWasClosed[i] = true;
                    DamperClosed?.Invoke(i);
                }
                else if (!closed)
                {
                    _damperWasClosed[i] = false;
                }
            }
        }

        private static Vector3 Axis(SpinAxis axis)
        {
            switch (axis)
            {
                case SpinAxis.X: return Vector3.right;
                case SpinAxis.Y: return Vector3.up;
                default: return Vector3.forward;
            }
        }

        /// <summary>Сборщик префаба (Editor) и внешние системы наполняют списки явно.</summary>
        public void Bind(List<RotorUnit> rotors, List<DamperUnit> dampers)
        {
            _rotors = rotors ?? new List<RotorUnit>();
            _dampers = dampers ?? new List<DamperUnit>();
            Awake();
        }
    }
}
