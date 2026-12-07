// VeilFactoryMechanism.cs (T-VEIL01) — движимые части завода VEIL.
// Три горизонтальных турбины на крыше, два вентилятора градирен и два
// вентилятора технологических башен вращаются вокруг собственных осей.
// Оси приходят из Blender-пивотов; FBX даёт локальный поворот -90° X и
// масштаб 100, поэтому ось определяется по самой тонкой оси localBounds.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.World.VeilFactory
{
    [DisallowMultipleComponent]
    public sealed class VeilFactoryMechanism : MonoBehaviour
    {
        public enum SpinAxis { X = 0, Y = 1, Z = 2 }

        [Serializable]
        public sealed class RotorUnit
        {
            [Tooltip("Меш ротора. Ориджин должен быть на оси вращения (из FBX).")]
            public Transform rotor;

            [Tooltip("Ось вращения в локальном пространстве ротора (fallback).")]
            public SpinAxis axis = SpinAxis.Z;

            [Tooltip("Обороты в минуту. Отрицательное значение — обратное вращение.")]
            public float rpm = 20f;

            [Tooltip("Секунды разгона от 0 до рабочих оборотов при включении.")]
            [Min(0f)] public float spinUpSeconds = 12f;

            [Tooltip("Сдвиг фазы 0..1, чтобы соседние роторы не выглядели синхронными.")]
            [Range(0f, 1f)] public float phase = 0f;
        }

        [Header("Роторы турбин и вентиляторов")]
        [SerializeField] private List<RotorUnit> _rotors = new List<RotorUnit>();

        [Header("Работа")]
        [SerializeField] private bool _running = true;

        [Tooltip("Общий множитель скорости вращения (F11 / события).")]
        [Range(0f, 2f)] [SerializeField] private float _speedMultiplier = 1f;

        private float[] _angles;
        private Quaternion[] _baseRotations;
        private Vector3[] _axes;
        private float _spinRamp;
        private float _minSpinUp = 12f;

        public int RotorCount => _rotors.Count;
        public IReadOnlyList<RotorUnit> Rotors => _rotors;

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

        private void Awake()
        {
            int count = _rotors.Count;
            _angles = new float[count];
            _baseRotations = new Quaternion[count];
            _axes = new Vector3[count];

            for (int i = 0; i < count; i++)
            {
                RotorUnit unit = _rotors[i];
                Transform rotor = unit?.rotor;
                if (rotor == null) continue;

                _baseRotations[i] = rotor.localRotation;
                _angles[i] = unit.phase * 360f;
                _axes[i] = ResolveAxis(rotor, unit.axis);
                if (unit.spinUpSeconds > 0.01f && unit.spinUpSeconds < _minSpinUp)
                    _minSpinUp = unit.spinUpSeconds;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_running)
                _spinRamp = Mathf.MoveTowards(_spinRamp, 1f, dt / Mathf.Max(0.5f, _minSpinUp));
            else
                _spinRamp = Mathf.MoveTowards(_spinRamp, 0f, dt * 0.35f);

            float scaled = dt * _speedMultiplier * _spinRamp;
            if (scaled <= 0.0001f) return;

            for (int i = 0; i < _rotors.Count; i++)
            {
                RotorUnit unit = _rotors[i];
                Transform rotor = unit?.rotor;
                if (rotor == null) continue;

                float degrees = unit.rpm * 6f * scaled;
                _angles[i] = Mathf.Repeat(_angles[i] + degrees, 360f);
                rotor.localRotation = _baseRotations[i] * Quaternion.AngleAxis(_angles[i], _axes[i]);
            }
        }

        /// <summary>
        /// FBX приходит с локальным поворотом -90° X и масштабом 100: доверять
        /// сериализованной оси нельзя. Ось — самая тонкая ось локальных bounds.
        /// </summary>
        private static Vector3 ResolveAxis(Transform rotor, SpinAxis fallback)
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

        private static Vector3 Axis(SpinAxis axis)
        {
            switch (axis)
            {
                case SpinAxis.X: return Vector3.right;
                case SpinAxis.Y: return Vector3.up;
                default: return Vector3.forward;
            }
        }

        /// <summary>Сборщик префаба: явно привязывает роторы и их обороты.</summary>
        public void Bind(List<RotorUnit> rotors)
        {
            _rotors = rotors ?? new List<RotorUnit>();
        }
    }
}
