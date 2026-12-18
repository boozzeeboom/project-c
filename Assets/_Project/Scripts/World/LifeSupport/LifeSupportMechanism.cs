// LifeSupportMechanism.cs (T-LIFE50) — универсальный привод сооружений
// жизнеобеспечения: роторы (вентиляторы, маховики, шнеки, турбины), заслонки
// на шарнирах, поршни и сдвижные ворота. Все пивоты запечены в Blender,
// поэтому компонент только вращает/двигает узлы вокруг их локальных осей.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.World.LifeSupport
{
    [DisallowMultipleComponent]
    public sealed class LifeSupportMechanism : MonoBehaviour
    {
        public enum SpinAxis { X = 0, Y = 1, Z = 2 }

        [Serializable]
        public sealed class RotorUnit
        {
            [Tooltip("Меш ротора. Ориджин на оси вращения (из Blender).")]
            public Transform rotor;

            [Tooltip("Ось вращения в локальном пространстве ротора.")]
            public SpinAxis axis = SpinAxis.Z;

            [Tooltip("Обороты в минуту; отрицательное значение — обратное вращение.")]
            public float rpm = 60f;

            [Tooltip("Секунды разгона при включении.")]
            [Min(0f)] public float spinUpSeconds = 8f;

            [Tooltip("Сдвиг фазы 0..1, чтобы соседние роторы не были синхронны.")]
            [Range(0f, 1f)] public float phase;
        }

        [Serializable]
        public sealed class DamperUnit
        {
            [Tooltip("Меш заслонки. Ориджин на шарнире (из Blender).")]
            public Transform damper;

            [Tooltip("Ось шарнира в локальном пространстве заслонки.")]
            public SpinAxis hingeAxis = SpinAxis.X;

            [Tooltip("Угол открытия со знаком (градусы).")]
            public float openAngle = 62f;

            [Tooltip("Закрытое положение (обычно 0).")]
            public float closedAngle;

            [Tooltip("Полный цикл открыть-закрыть, секунды.")]
            [Min(4f)] public float cycleSeconds = 30f;

            [Range(0f, 1f)] public float phase;
        }

        [Serializable]
        public sealed class PistonUnit
        {
            [Tooltip("Шток/поршень. Ориджин в начале хода (из Blender).")]
            public Transform piston;

            [Tooltip("Ось хода в локальном пространстве поршня.")]
            public SpinAxis axis = SpinAxis.Z;

            [Tooltip("Полный ход, метры.")]
            [Min(0f)] public float travel = 0.4f;

            [Min(2f)] public float cycleSeconds = 7f;

            [Range(0f, 1f)] public float phase;
        }

        [Serializable]
        public sealed class SlideUnit
        {
            [Tooltip("Створка/ворота. Ориджин в закрытом положении (из Blender).")]
            public Transform slide;

            [Tooltip("Ось сдвига в локальном пространстве створки.")]
            public SpinAxis axis = SpinAxis.Z;

            [Tooltip("Ход открытия, метры.")]
            [Min(0f)] public float travel = 3f;

            [Min(8f)] public float cycleSeconds = 34f;

            [Range(0f, 1f)] public float phase;
        }

        [Header("Роторы")]
        [SerializeField] private List<RotorUnit> _rotors = new List<RotorUnit>();

        [Header("Заслонки")]
        [SerializeField] private List<DamperUnit> _dampers = new List<DamperUnit>();

        [Header("Поршни")]
        [SerializeField] private List<PistonUnit> _pistons = new List<PistonUnit>();

        [Header("Сдвижные створки")]
        [SerializeField] private List<SlideUnit> _slides = new List<SlideUnit>();

        [Header("Работа")]
        [SerializeField] private bool _running = true;

        [Tooltip("Общий множитель скорости (события / отладка).")]
        [Range(0f, 2f)] [SerializeField] private float _speedMultiplier = 1f;

        private float[] _rotorAngles;
        private Quaternion[] _rotorBaseRotations;
        private Vector3[] _rotorAxes;
        private Quaternion[] _damperBaseRotations;
        private Vector3[] _damperAxes;
        private float[] _damperAngles;
        private Vector3[] _pistonBases;
        private Vector3[] _pistonAxes;
        private Vector3[] _slideBases;
        private Vector3[] _slideAxes;
        private float _spinRamp;
        private float _minSpinUp;
        private float _time;
        private bool _cached;

        public bool Running { get => _running; set => _running = value; }

        public float SpeedMultiplier
        {
            get => _speedMultiplier;
            set => _speedMultiplier = Mathf.Clamp(value, 0f, 2f);
        }

        public int RotorCount => _rotors.Count;
        public int DamperCount => _dampers.Count;
        public int PistonCount => _pistons.Count;
        public int SlideCount => _slides.Count;

        public IReadOnlyList<RotorUnit> Rotors => _rotors;
        public IReadOnlyList<DamperUnit> Dampers => _dampers;
        public IReadOnlyList<PistonUnit> Pistons => _pistons;
        public IReadOnlyList<SlideUnit> Slides => _slides;

        public bool HasBindings =>
            _rotors.Count + _dampers.Count + _pistons.Count + _slides.Count > 0;

        /// <summary>Заполняется сборщиком префаба до сохранения ассета.</summary>
        public void Configure(List<RotorUnit> rotors, List<DamperUnit> dampers,
                              List<PistonUnit> pistons, List<SlideUnit> slides)
        {
            _rotors = rotors ?? new List<RotorUnit>();
            _dampers = dampers ?? new List<DamperUnit>();
            _pistons = pistons ?? new List<PistonUnit>();
            _slides = slides ?? new List<SlideUnit>();
            _cached = false;
        }

        private void Awake()
        {
            Cache();
        }

        private void Cache()
        {
            if (_cached) return;
            _cached = true;

            _minSpinUp = 8f;
            _rotorAngles = new float[_rotors.Count];
            _rotorBaseRotations = new Quaternion[_rotors.Count];
            _rotorAxes = new Vector3[_rotors.Count];
            for (int i = 0; i < _rotors.Count; i++)
            {
                Transform rotor = _rotors[i]?.rotor;
                if (rotor == null) continue;
                _rotorBaseRotations[i] = rotor.localRotation;
                _rotorAngles[i] = _rotors[i].phase * 360f;
                _rotorAxes[i] = Axis(_rotors[i].axis);
                if (_rotors[i].spinUpSeconds > 0.01f && _rotors[i].spinUpSeconds < _minSpinUp)
                    _minSpinUp = _rotors[i].spinUpSeconds;
            }

            _damperBaseRotations = new Quaternion[_dampers.Count];
            _damperAxes = new Vector3[_dampers.Count];
            _damperAngles = new float[_dampers.Count];
            for (int i = 0; i < _dampers.Count; i++)
            {
                Transform damper = _dampers[i]?.damper;
                if (damper == null) continue;
                _damperBaseRotations[i] = damper.localRotation;
                _damperAxes[i] = Axis(_dampers[i].hingeAxis);
                _damperAngles[i] = _dampers[i].openAngle;
            }

            _pistonBases = new Vector3[_pistons.Count];
            _pistonAxes = new Vector3[_pistons.Count];
            for (int i = 0; i < _pistons.Count; i++)
            {
                Transform piston = _pistons[i]?.piston;
                if (piston == null) continue;
                _pistonBases[i] = piston.localPosition;
                _pistonAxes[i] = Axis(_pistons[i].axis);
            }

            _slideBases = new Vector3[_slides.Count];
            _slideAxes = new Vector3[_slides.Count];
            for (int i = 0; i < _slides.Count; i++)
            {
                Transform slide = _slides[i]?.slide;
                if (slide == null) continue;
                _slideBases[i] = slide.localPosition;
                _slideAxes[i] = Axis(_slides[i].axis);
            }
        }

        // T-PERF70: роторы/заслонки/поршни 29 экземпляров писали трансформы каждый кадр
        // даже за пределами видимости (~42k вызовов Update в захвате). Время продолжаем
        // копить, но трансформы дальше 120 м не пишем — у границы радиуса поза догоняет
        // за один кадр, на дистанции это незаметно; без камер (dedicated) анимируем как раньше.
        private const float AnimateMaxDistance = 120f;
        private static Vector3 s_cachedCameraPosition;
        private static bool s_hasCachedCamera;
        private static float s_nextCameraCacheAt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetPerPlayStatics()
        {
            s_cachedCameraPosition = default;
            s_hasCachedCamera = false;
            s_nextCameraCacheAt = 0f;
        }

        private static bool TryGetCachedCameraPosition(out Vector3 position)
        {
            if (Time.unscaledTime >= s_nextCameraCacheAt)
            {
                s_nextCameraCacheAt = Time.unscaledTime + 0.25f;
                // Активная камера игрока (SpringArmCamera), иначе первая геймплейная камера.
                var activeCamera = ProjectC.UI.Billboard.ActiveCamera;
                if (activeCamera != null)
                {
                    s_cachedCameraPosition = activeCamera.position;
                    s_hasCachedCamera = true;
                }
                else
                {
                    var cams = ProjectC.World.GameplayCameraProvider.GameCameras;
                    s_hasCachedCamera = cams.Count > 0 && cams[0] != null;
                    if (s_hasCachedCamera) s_cachedCameraPosition = cams[0].transform.position;
                }
            }
            position = s_cachedCameraPosition;
            return s_hasCachedCamera;
        }

        private void Update()
        {
            if (!_cached) Cache();

            float dt = Time.deltaTime * _speedMultiplier;
            _time += dt;
            _spinRamp = Mathf.MoveTowards(_spinRamp, _running ? 1f : 0f,
                                          Time.deltaTime / Mathf.Max(0.1f, _minSpinUp));

            if (TryGetCachedCameraPosition(out Vector3 camPos)
                && (transform.position - camPos).sqrMagnitude > AnimateMaxDistance * AnimateMaxDistance)
                return;

            for (int i = 0; i < _rotors.Count; i++)
            {
                var unit = _rotors[i];
                if (unit?.rotor == null) continue;
                _rotorAngles[i] += unit.rpm * 6f * dt * _spinRamp;
                _rotorAngles[i] = Mathf.Repeat(_rotorAngles[i], 360f);
                unit.rotor.localRotation = _rotorBaseRotations[i] *
                    Quaternion.AngleAxis(_rotorAngles[i], _rotorAxes[i]);
            }

            for (int i = 0; i < _dampers.Count; i++)
            {
                var unit = _dampers[i];
                if (unit?.damper == null) continue;
                float t = Mathf.Repeat(_time / Mathf.Max(4f, unit.cycleSeconds) + unit.phase, 1f);
                float open = 0.5f - 0.5f * Mathf.Cos(t * Mathf.PI * 2f);
                open = Mathf.SmoothStep(0f, 1f, open);
                float angle = Mathf.Lerp(unit.closedAngle, _damperAngles[i], open);
                unit.damper.localRotation = _damperBaseRotations[i] *
                    Quaternion.AngleAxis(angle, _damperAxes[i]);
            }

            for (int i = 0; i < _pistons.Count; i++)
            {
                var unit = _pistons[i];
                if (unit?.piston == null) continue;
                float t = Mathf.Repeat(_time / Mathf.Max(2f, unit.cycleSeconds) + unit.phase, 1f);
                float stroke = 0.5f - 0.5f * Mathf.Cos(t * Mathf.PI * 2f);
                unit.piston.localPosition = _pistonBases[i] +
                    _pistonAxes[i] * (unit.travel * stroke);
            }

            for (int i = 0; i < _slides.Count; i++)
            {
                var unit = _slides[i];
                if (unit?.slide == null) continue;
                float t = Mathf.Repeat(_time / Mathf.Max(8f, unit.cycleSeconds) + unit.phase, 1f);
                float open;
                if (t < 0.30f) open = 0f;
                else if (t < 0.45f) open = Mathf.SmoothStep(0f, 1f, (t - 0.30f) / 0.15f);
                else if (t < 0.70f) open = 1f;
                else if (t < 0.85f) open = 1f - Mathf.SmoothStep(0f, 1f, (t - 0.70f) / 0.15f);
                else open = 0f;
                unit.slide.localPosition = _slideBases[i] +
                    _slideAxes[i] * (unit.travel * open);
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
    }
}
