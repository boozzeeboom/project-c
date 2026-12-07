// WindTurbineMechanism.cs (T-WINDMILL01) — движимые части ветряной мельницы.
// Ротор вращается вокруг оси вала (самая тонкая ось bounds меша), анемометр —
// вокруг вертикали. Пивоты приходят из Blender/FBX, поэтому префаб не требует
// пересборки осей. По образцу T-AIRP01 не используем Animator/AnimatorController:
// в MMO это дешевле и позволяет менять обороты без пересборки клипов.

using System;
using UnityEngine;

namespace ProjectC.World.WindTurbine
{
    [DisallowMultipleComponent]
    public sealed class WindTurbineMechanism : MonoBehaviour
    {
        public enum SpinAxis { X = 0, Y = 1, Z = 2 }

        [Serializable]
        public sealed class RotorUnit
        {
            [Tooltip("Меш ротора. Ориджин должен быть на оси вращения (из FBX).")]
            public Transform rotor;

            [Tooltip("Ось вращения в локальном пространстве ротора (fallback).")]
            public SpinAxis axis = SpinAxis.Y;

            [Tooltip("Обороты в минуту. Отрицательное значение — обратное вращение.")]
            public float rpm = 9.5f;

            [Tooltip("Секунды разгона от 0 до рабочих оборотов при включении.")]
            [Min(0f)] public float spinUpSeconds = 12f;

            [Tooltip("Сдвиг фазы 0..1, чтобы соседние мельницы не выглядели синхронными.")]
            [Range(0f, 1f)] public float phase = 0f;
        }

        [Serializable]
        public sealed class AnemometerUnit
        {
            [Tooltip("Меш анемометра. Ориджин — на вертикальной оси (из FBX).")]
            public Transform spinner;

            [Tooltip("Ось вращения в локальном пространстве анемометра.")]
            public SpinAxis axis = SpinAxis.Z;

            [Tooltip("Обороты в минуту.")]
            public float rpm = 120f;

            [Range(0f, 1f)] public float phase = 0f;
        }

        [Header("Ротор")]
        [SerializeField] private RotorUnit _rotor = new RotorUnit();

        [Header("Анемометр")]
        [SerializeField] private AnemometerUnit _anemometer = new AnemometerUnit();

        [Header("Работа")]
        [SerializeField] private bool _running = true;

        [Tooltip("Общий множитель скорости вращения (F11 / события).")]
        [Range(0f, 2f)] [SerializeField] private float _speedMultiplier = 1f;

        private Quaternion _rotorBaseRotation;
        private Vector3 _rotorAxis;
        private float _rotorAngle;
        private Quaternion _anemoBaseRotation;
        private Vector3 _anemoAxis;
        private float _anemoAngle;
        private float _spinRamp;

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

        public float CurrentRpm =>
            _rotor != null ? Mathf.Abs(_rotor.rpm) * _speedMultiplier * _spinRamp : 0f;

        public Transform Rotor => _rotor?.rotor;
        public Transform Anemometer => _anemometer?.spinner;

        private void Awake()
        {
            Cache();
        }

        private void OnValidate()
        {
            if (!Application.isPlaying) Cache();
        }

        /// <summary>Считать базовые повороты и оси после импорта FBX или правки префаба.</summary>
        public void Cache()
        {
            if (_rotor != null && _rotor.rotor != null)
            {
                _rotorBaseRotation = _rotor.rotor.localRotation;
                _rotorAxis = ResolveRotorAxis(_rotor.rotor, _rotor.axis);
                _rotorAngle = ResolvePhase(_rotor.rotor, _rotor.phase) * 360f;
            }

            if (_anemometer != null && _anemometer.spinner != null)
            {
                _anemoBaseRotation = _anemometer.spinner.localRotation;
                _anemoAxis = Axis(_anemometer.axis);
                _anemoAngle = ResolvePhase(_anemometer.spinner, _anemometer.phase) * 360f;
            }
        }

        /// <summary>
        /// Явная фаза из инспектора важнее. Если она 0, фаза выводится из позиции
        /// инстанса: ряд мельниц не должен крутиться синхронно.
        /// </summary>
        private static float ResolvePhase(Transform part, float configured)
        {
            if (configured > 0.0001f) return configured;
            if (part == null) return 0f;
            Vector3 p = part.position;
            return Mathf.Repeat(Mathf.Abs(p.x * 0.173f + p.z * 0.311f + p.y * 0.071f), 1f);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            float spinUp = _rotor != null ? Mathf.Max(0.5f, _rotor.spinUpSeconds) : 0.5f;
            _spinRamp = _running
                ? Mathf.MoveTowards(_spinRamp, 1f, dt / spinUp)
                : Mathf.MoveTowards(_spinRamp, 0f, dt * 0.35f);

            float scaled = dt * _speedMultiplier * _spinRamp;
            if (scaled <= 0.0001f) return;

            if (_rotor != null && _rotor.rotor != null)
            {
                _rotorAngle = Mathf.Repeat(_rotorAngle + _rotor.rpm * 6f * scaled, 360f);
                _rotor.rotor.localRotation =
                    _rotorBaseRotation * Quaternion.AngleAxis(_rotorAngle, _rotorAxis);
            }

            if (_anemometer != null && _anemometer.spinner != null)
            {
                _anemoAngle = Mathf.Repeat(_anemoAngle + _anemometer.rpm * 6f * dt, 360f);
                _anemometer.spinner.localRotation =
                    _anemoBaseRotation * Quaternion.AngleAxis(_anemoAngle, _anemoAxis);
            }
        }

        /// <summary>
        /// Ось ротора — самая тонкая ось bounds меша. FBX приходит с локальным
        /// поворотом -90° X и масштабом 100, поэтому доверять сериализованной оси
        /// можно только как fallback.
        /// </summary>
        private static Vector3 ResolveRotorAxis(Transform rotor, SpinAxis fallback)
        {
            var renderer = rotor.GetComponent<Renderer>();
            if (renderer != null)
            {
                Vector3 size = renderer.localBounds.size;
                if (size.x < size.y && size.x < size.z) return Vector3.right;
                if (size.z < size.x && size.z < size.y) return Vector3.forward;
                if (size.y < size.x && size.y < size.z) return Vector3.up;
            }
            return Axis(fallback);
        }

        private static Vector3 Axis(SpinAxis axis)
        {
            switch (axis)
            {
                case SpinAxis.X: return Vector3.right;
                case SpinAxis.Z: return Vector3.forward;
                default: return Vector3.up;
            }
        }

        /// <summary>Сборщик префаба (Editor) и внешние системы наполняют части явно.</summary>
        public void Bind(RotorUnit rotor, AnemometerUnit anemometer)
        {
            _rotor = rotor ?? new RotorUnit();
            _anemometer = anemometer ?? new AnemometerUnit();
            Cache();
        }
    }
}
