using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace ProjectC.Companions
{
    /// <summary>
    /// T-COMP02: анимация визуала компаньона.
    /// Работает в двух режимах:
    ///  * legacy — массивы роторов/колёс, заданные в префабе v1;
    ///  * auto — по именам пивотов FBX-модели (Rotor_AZ_1, Wheel_AX_LF, Leg_AX_3,
    ///    Wing_AY_L1, Tendril_AX_2, Antenna_AX_1, Arm_AX_L, Jaw_AX, Tail_AY,
    ///    Turret_AZ, Core_AX, Orbit_AZ_1, BobRoot). Суффикс _AX/_AY/_AZ задаёт
    ///    ось вращения в локальном пространстве пивота.
    /// </summary>
    public class CompanionVisualMotion : MonoBehaviour
    {
        [Header("Legacy (v1 prefabs)")]
        [SerializeField] private Transform[] _rotors;
        [SerializeField] private float _rotorIdleSpeed = 120f;
        [SerializeField] private float _rotorFlySpeed = 1100f;
        [SerializeField] private Transform[] _wheels;
        [Tooltip("Радиус колеса (м) — для пересчёта скорости в угловую.")]
        [SerializeField] private float _wheelRadius = 0.17f;
        [SerializeField] private float _wheelSpeedScale = 1f;

        [Header("Bob")]
        [SerializeField] private Transform _bobRoot;
        [SerializeField] private float _bobAmplitude = 0.03f;
        [SerializeField] private float _bobSpeed = 2f;

        [Header("Eye glow")]
        [SerializeField] private Renderer _eyeRenderer;
        [SerializeField] private Color _eyeColor = new Color(0.2f, 0.9f, 1f, 1f);
        [SerializeField] private float _eyePulseSpeed = 2.6f;
        [Range(0f, 2f)] [SerializeField] private float _eyePulseMin = 0.55f;
        [Range(0f, 8f)] [SerializeField] private float _eyePulseMax = 2.4f;

        [Header("Auto-discovery (v2 FBX)")]
        [SerializeField] private bool _autoDiscover = true;
        [Tooltip("Скорость вращения роторов на холостом ходу (град/с).")]
        [SerializeField] private float _autoRotorIdle = 140f;
        [Tooltip("Скорость вращения роторов в полёте (град/с).")]
        [SerializeField] private float _autoRotorFly = 1250f;
        [Tooltip("Радиус колёс для авто-деталей (м).")]
        [SerializeField] private float _autoWheelRadius = 0.11f;

        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        // Blender добавляет уникальные суффиксы (.001, .002) к одноимённым
        // пивотам разных моделей в одной сцене — учитываем их.
        private static readonly Regex PartRegex = new Regex(
            "^(Rotor|Orbit|Wheel|Leg|Wing|Arm|Tendril|Antenna|Jaw|Tail|Turret|Core|BobRoot)(?:_A([XYZ]))?(?:_[A-Za-z0-9]+)?(?:\\.\\d+)?$",
            RegexOptions.Compiled);

        private enum PartMotion { Spin, Sway }

        private struct Part
        {
            public Transform T;
            public Vector3 Axis;
            public PartMotion Motion;
            public float SpinIdle;
            public float SpinFly;
            public float Amplitude;
            public float Frequency;
            public float Phase;
            public Quaternion Base;
        }

        private readonly List<Part> _parts = new List<Part>(32);
        private readonly List<Renderer> _eyes = new List<Renderer>(4);
        private CompanionAgent _agent;
        private MaterialPropertyBlock _mpb;
        private Vector3 _bobBase;
        private Vector3 _bobLocalUp = Vector3.up;
        private bool _bobBaseCaptured;
        private float _autoBobAmplitude = 0.025f;
        private float _autoBobSpeed = 1.6f;
        private int _legIndex;
        private bool _discovered;

        /// <summary>Число найденных анимируемых узлов (для валидации контента).</summary>
        public int DiscoveredPartCount => _parts.Count;

        private void Awake()
        {
            _agent = GetComponentInParent<CompanionAgent>();
            _mpb = new MaterialPropertyBlock();
            if (_bobRoot != null)
            {
                CaptureBobBase(_bobRoot);
            }

            if (_eyeRenderer != null) _eyes.Add(_eyeRenderer);
            if (_autoDiscover) DiscoverParts();
        }

        /// <summary>
        /// Запоминает базу боба и локальное направление «вверх» её родителя:
        /// корень FBX из Blender повёрнут на 270° по X, поэтому локальный up
        /// пивота — это не Vector3.up.
        /// </summary>
        private void CaptureBobBase(Transform bob)
        {
            _bobBase = bob.localPosition;
            _bobLocalUp = bob.parent != null
                ? bob.parent.InverseTransformDirection(Vector3.up).normalized
                : Vector3.up;
            _bobBaseCaptured = true;
        }

        private void DiscoverParts()
        {
            if (_discovered) return;
            _discovered = true;

            var transforms = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                Transform t = transforms[i];
                if (t == transform) continue;
                Match m = PartRegex.Match(t.name);
                if (!m.Success) continue;

                string type = m.Groups[1].Value;
                Vector3 axis = ParseAxis(type, m.Groups[2].Value);

                if (type == "BobRoot")
                {
                    if (_bobRoot == null)
                    {
                        _bobRoot = t;
                        CaptureBobBase(t);
                    }
                    continue;
                }

                var part = new Part
                {
                    T = t,
                    Axis = axis,
                    Base = t.localRotation,
                    Phase = _parts.Count * 1.7f,
                };

                switch (type)
                {
                    case "Rotor":
                        part.Motion = PartMotion.Spin;
                        part.SpinIdle = _autoRotorIdle;
                        part.SpinFly = _autoRotorFly;
                        break;
                    case "Orbit":
                        part.Motion = PartMotion.Spin;
                        part.SpinIdle = 38f;
                        part.SpinFly = 70f;
                        break;
                    case "Turret":
                        part.Motion = PartMotion.Spin;
                        part.SpinIdle = 14f;
                        part.SpinFly = 14f;
                        break;
                    case "Core":
                        part.Motion = PartMotion.Spin;
                        part.SpinIdle = -40f;
                        part.SpinFly = -90f;
                        break;
                    case "Wheel":
                        part.Motion = PartMotion.Spin;
                        part.SpinIdle = 0f;
                        part.SpinFly = 0f;
                        break;
                    case "Leg":
                        part.Motion = PartMotion.Sway;
                        part.Amplitude = 20f;
                        part.Frequency = 4.6f;
                        part.Phase = _legIndex++ * 1.55f;
                        break;
                    case "Wing":
                        part.Motion = PartMotion.Sway;
                        part.Amplitude = 26f;
                        part.Frequency = 9.5f;
                        break;
                    case "Arm":
                        part.Motion = PartMotion.Sway;
                        part.Amplitude = 7f;
                        part.Frequency = 1.1f;
                        break;
                    case "Tendril":
                        part.Motion = PartMotion.Sway;
                        part.Amplitude = 9f;
                        part.Frequency = 1.35f;
                        break;
                    case "Antenna":
                        part.Motion = PartMotion.Sway;
                        part.Amplitude = 6f;
                        part.Frequency = 2.2f;
                        break;
                    case "Jaw":
                        part.Motion = PartMotion.Sway;
                        part.Amplitude = 5f;
                        part.Frequency = 0.8f;
                        break;
                    case "Tail":
                        part.Motion = PartMotion.Sway;
                        part.Amplitude = 9f;
                        part.Frequency = 2.4f;
                        break;
                    default:
                        continue;
                }

                _parts.Add(part);
            }

            var renderers = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                var mat = renderers[i].sharedMaterial;
                if (mat == null) continue;
                if (mat.name.IndexOf("Eye", System.StringComparison.OrdinalIgnoreCase) >= 0 &&
                    !_eyes.Contains(renderers[i]))
                {
                    _eyes.Add(renderers[i]);
                }
            }
        }

        private static Vector3 ParseAxis(string type, string axisGroup)
        {
            if (!string.IsNullOrEmpty(axisGroup))
            {
                switch (axisGroup[0])
                {
                    case 'X': return Vector3.right;
                    case 'Y': return Vector3.up;
                    case 'Z': return Vector3.forward;
                }
            }

            switch (type)
            {
                case "Wheel":
                case "Leg":
                case "Arm":
                case "Tendril":
                case "Antenna":
                case "Jaw":
                    return Vector3.right;
                case "Wing":
                case "Tail":
                    return Vector3.up;
                default:
                    return Vector3.forward;
            }
        }

        private void Update()
        {
            if (_agent == null) _agent = GetComponentInParent<CompanionAgent>();

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            bool flying = _agent != null && _agent.Kind == CompanionKind.Flying;
            float speed = _agent != null ? _agent.CurrentSpeed : 0f;

            for (int i = 0; i < _parts.Count; i++)
            {
                Part part = _parts[i];
                if (part.T == null) continue;

                if (part.Motion == PartMotion.Spin)
                {
                    float degPerSecond;
                    if (part.SpinIdle == 0f && part.SpinFly == 0f)
                    {
                        degPerSecond = speed / Mathf.Max(0.03f, _autoWheelRadius) * Mathf.Rad2Deg;
                    }
                    else
                    {
                        float t = Mathf.Clamp01(speed / 6f);
                        degPerSecond = Mathf.Lerp(part.SpinIdle, part.SpinFly, flying ? t : 0.25f);
                    }
                    part.T.Rotate(part.Axis, degPerSecond * dt, Space.Self);
                }
                else
                {
                    float scale = 1f;
                    if (part.Amplitude >= 15f) scale = Mathf.Clamp01(0.25f + speed / 3.5f);
                    float angle = Mathf.Sin(Time.time * part.Frequency + part.Phase) *
                                  part.Amplitude * scale;
                    part.T.localRotation = part.Base * Quaternion.AngleAxis(angle, part.Axis);
                }
            }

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
                float amplitude = flying ? (_autoDiscover ? _autoBobAmplitude : _bobAmplitude) : 0f;
                float bobSpeed = _autoDiscover ? _autoBobSpeed : _bobSpeed;
                _bobRoot.localPosition = _bobBase +
                    _bobLocalUp * (Mathf.Sin(Time.time * bobSpeed) * amplitude);
            }

            if (_eyes.Count > 0)
            {
                float pulse = Mathf.Lerp(_eyePulseMin, _eyePulseMax,
                    0.5f + 0.5f * Mathf.Sin(Time.time * _eyePulseSpeed));
                Color glow = _eyeColor * pulse;
                for (int i = 0; i < _eyes.Count; i++)
                {
                    Renderer eye = _eyes[i];
                    if (eye == null) continue;
                    eye.GetPropertyBlock(_mpb);
                    _mpb.SetColor(EmissionColorId, glow);
                    eye.SetPropertyBlock(_mpb);
                }
            }
        }
    }
}
