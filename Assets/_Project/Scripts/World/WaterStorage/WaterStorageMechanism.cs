// WaterStorageMechanism.cs (T-WST01) — движимые заслонки накопителей воды.
// Четыре фронтальные и две тыльные заслонки нижнего яруса качаются на верхнем
// шарнире. Пивоты приходят из Blender/FBX (верхняя кромка панели), поэтому
// префаб не требует пересборки пивотов в Unity.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.World.WaterStorage
{
    [DisallowMultipleComponent]
    public sealed class WaterStorageMechanism : MonoBehaviour
    {
        public enum HingeAxis { X = 0, Y = 1, Z = 2 }

        [Serializable]
        public sealed class DamperUnit
        {
            [Tooltip("Меш заслонки. Ориджин должен быть на шарнире (из FBX).")]
            public Transform damper;

            [Tooltip("Ось шарнира в локальном пространстве заслонки.")]
            public HingeAxis hingeAxis = HingeAxis.X;

            [Tooltip("Угол полностью открытой заслонки (градусы, со знаком).")]
            public float openAngle = 52f;

            [Tooltip("Угол закрытой заслонки (градусы, обычно 0).")]
            public float closedAngle = 0f;

            [Tooltip("Полный цикл «открыть-закрыть», секунды.")]
            [Min(8f)] public float cycleSeconds = 38f;

            [Tooltip("Сдвиг фазы 0..1; 0 = в начале цикла заслонка закрыта.")]
            [Range(0f, 1f)] public float phase = 0f;
        }

        [Header("Заслонки нижнего яруса")]
        [SerializeField] private List<DamperUnit> _dampers = new List<DamperUnit>();

        [Header("Работа")]
        [SerializeField] private bool _running = true;

        [Tooltip("Общий множитель скорости качания (F11 / события).")]
        [Range(0f, 2f)] [SerializeField] private float _speedMultiplier = 1f;

        private Quaternion[] _baseRotations;
        private Vector3[] _axes;
        private float[] _openAngles;
        private float[] _prevOpen;
        private bool[] _wasClosed;
        private bool[] _wasCreaking;
        private float _time;

        /// <summary>Индекс заслонки, только что дошедшей до закрытого положения.</summary>
        public event Action<int> DamperClosed;

        /// <summary>Индекс заслонки, начавшей открываться (скрип металла).</summary>
        public event Action<int> DamperCreak;

        public int DamperCount => _dampers.Count;
        public IReadOnlyList<DamperUnit> Dampers => _dampers;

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
            int count = _dampers.Count;
            _baseRotations = new Quaternion[count];
            _axes = new Vector3[count];
            _openAngles = new float[count];
            _prevOpen = new float[count];
            _wasClosed = new bool[count];
            _wasCreaking = new bool[count];

            for (int i = 0; i < count; i++)
            {
                DamperUnit unit = _dampers[i];
                Transform damper = unit?.damper;
                if (damper == null) continue;

                _baseRotations[i] = damper.localRotation;
                _axes[i] = ResolveHingeAxis(damper, unit.hingeAxis);
                _openAngles[i] = ResolveOpenAngle(damper, _axes[i], unit.openAngle);
                _prevOpen[i] = EvaluateOpen(unit, 0f);
                _wasClosed[i] = true;
                _wasCreaking[i] = true;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_running)
                _time += dt * _speedMultiplier;

            for (int i = 0; i < _dampers.Count; i++)
            {
                DamperUnit unit = _dampers[i];
                Transform damper = unit?.damper;
                if (damper == null) continue;

                float open01 = EvaluateOpen(unit, _time);
                float angle = Mathf.Lerp(unit.closedAngle, _openAngles[i], open01);
                damper.localRotation = _baseRotations[i] * Quaternion.AngleAxis(angle, _axes[i]);

                if (!_wasCreaking[i] && open01 > 0.12f && _prevOpen[i] <= 0.12f)
                {
                    _wasCreaking[i] = true;
                    DamperCreak?.Invoke(i);
                }

                bool closed = open01 <= 0.015f;
                if (closed && !_wasClosed[i])
                {
                    _wasClosed[i] = true;
                    _wasCreaking[i] = false;
                    DamperClosed?.Invoke(i);
                }
                else if (!closed)
                {
                    _wasClosed[i] = false;
                    if (open01 <= 0.05f) _wasCreaking[i] = false;
                }

                _prevOpen[i] = open01;
            }
        }

        private static float EvaluateOpen(DamperUnit unit, float time)
        {
            float cycle = Mathf.Max(8f, unit.cycleSeconds);
            float t = Mathf.Repeat(time / cycle + unit.phase, 1f);
            float wave = 0.5f - 0.5f * Mathf.Cos(t * Mathf.PI * 2f);
            return Mathf.SmoothStep(0f, 1f, wave);
        }

        /// <summary>
        /// FBX приходит с локальным поворотом -90° X и масштабом 100: доверять
        /// сериализованной оси нельзя. Шарнир заслонки — её самая длинная
        /// горизонтальная ось (X или Y) по объединённым границам мешей.
        /// </summary>
        private static Vector3 ResolveHingeAxis(Transform damper, HingeAxis fallback)
        {
            if (TryGetLocalBounds(damper, out Bounds bounds))
            {
                Vector3 size = bounds.size;
                if (size.x >= size.y && size.x >= size.z) return Vector3.right;
                if (size.y >= size.x && size.y >= size.z) return Vector3.up;
            }
            return Axis(fallback);
        }

        /// <summary>
        /// Знак раскрытия: пробуем повернуть заслонку и смотрим, уходит ли её
        /// центр от корпуса. Работает при любых осях FBX и зеркалах.
        /// </summary>
        private float ResolveOpenAngle(Transform damper, Vector3 axis, float openAngle)
        {
            if (!TryGetLocalBounds(damper, out Bounds bounds)) return openAngle;

            Vector3 center = bounds.center;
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

        private static bool TryGetLocalBounds(Transform damper, out Bounds bounds)
        {
            bounds = default;
            var renderers = damper.GetComponentsInChildren<Renderer>(true);
            bool hasBounds = false;
            Matrix4x4 toDamper = damper.worldToLocalMatrix;

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null) continue;
                Bounds local = renderer.localBounds;
                Matrix4x4 matrix = toDamper * renderer.transform.localToWorldMatrix;
                Vector3 center = matrix.MultiplyPoint3x4(local.center);
                Vector3 extents = local.extents;

                Vector3 axisX = matrix.MultiplyVector(Vector3.right) * extents.x;
                Vector3 axisY = matrix.MultiplyVector(Vector3.up) * extents.y;
                Vector3 axisZ = matrix.MultiplyVector(Vector3.forward) * extents.z;
                Vector3 extent = new Vector3(
                    Mathf.Abs(axisX.x) + Mathf.Abs(axisY.x) + Mathf.Abs(axisZ.x),
                    Mathf.Abs(axisX.y) + Mathf.Abs(axisY.y) + Mathf.Abs(axisZ.y),
                    Mathf.Abs(axisX.z) + Mathf.Abs(axisY.z) + Mathf.Abs(axisZ.z));

                if (!hasBounds)
                {
                    bounds = new Bounds(center, extent * 2f);
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(center - extent);
                    bounds.Encapsulate(center + extent);
                }
            }

            return hasBounds;
        }

        private static Vector3 Axis(HingeAxis axis)
        {
            switch (axis)
            {
                case HingeAxis.X: return Vector3.right;
                case HingeAxis.Y: return Vector3.up;
                default: return Vector3.forward;
            }
        }

        /// <summary>Сборщик префаба (Editor) и внешние системы наполняют список явно.</summary>
        public void Bind(List<DamperUnit> dampers)
        {
            _dampers = dampers ?? new List<DamperUnit>();
            Awake();
        }
    }
}
