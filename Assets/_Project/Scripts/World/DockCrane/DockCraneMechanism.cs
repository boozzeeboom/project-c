// DockCraneMechanism.cs (T-DOCKCRANE01) — погрузочный доковый кран.
// Базa катается по рельсам, платформа поворачивается, стрела качается,
// телескоп выдвигается, тележка едет по вылету, крюк опускается и поднимает
// ящик. Цикл периодический: подхват у причала — перенос — сброс — возврат.
// Пивоты создаются сборщиком префаба по маркерам из Blender, поэтому
// трансформы FBX (-90°X, scale 100) не участвуют в анимации.

using System;
using UnityEngine;

namespace ProjectC.World.DockCrane
{
    [DisallowMultipleComponent]
    public sealed class DockCraneMechanism : MonoBehaviour
    {
        [Header("Узлы (заполняет сборщик префаба)")]
        [SerializeField] private Transform _carriageRoot;
        [SerializeField] private Transform _slewRoot;
        [SerializeField] private Transform _boomRoot;
        [SerializeField] private Transform _telescopeRoot;
        [SerializeField] private Transform _trolleyRoot;
        [SerializeField] private Transform _cableRoot;
        [SerializeField] private Transform _hookRoot;

        [Header("Груз")]
        [SerializeField] private Transform _dockTopCrate;
        [SerializeField] private Renderer[] _dockTopRenderers;
        [SerializeField] private Transform _carryCrate;
        [SerializeField] private Renderer[] _carryRenderers;

        [Header("Цикл")]
        [Tooltip("Полный цикл погрузки, секунды.")]
        [Min(16f)] [SerializeField] private float _cycleSeconds = 42f;

        [SerializeField] private bool _running = true;

        [Tooltip("Общий множитель скорости (F11 / события).")]
        [Range(0f, 2f)] [SerializeField] private float _speedMultiplier = 1f;

        [Header("Ход механизмов")]
        [Tooltip("Ход базы по рельсам от центра, метры.")]
        [Min(0f)] [SerializeField] private float _carriageTravel = 6f;

        [Tooltip("Максимальный угол поворота платформы, градусы.")]
        [Min(0f)] [SerializeField] private float _slewAngle = 128f;

        [Tooltip("Выдвижение телескопической секции, метры.")]
        [Min(0f)] [SerializeField] private float _extendTravel = 2.6f;

        [Tooltip("Положение тележки у причала относительно маркера, метры (минус — к основанию стрелы).")]
        [SerializeField] private float _trolleyPickOffset = -1.32f;

        [Tooltip("Положение тележки у борта относительно маркера, метры (плюс — к концу стрелы).")]
        [SerializeField] private float _trolleyPlaceOffset = 3.2f;

        [Tooltip("Качание стрелы вокруг запечённого угла, градусы (плюс — вверх).")]
        [SerializeField] private float _luffDelta = 4f;

        [Header("Крюк")]
        [Tooltip("Длина троса, когда крюк поднят, метры.")]
        [Min(0.5f)] [SerializeField] private float _cableUpLength = 2.2f;

        [Tooltip("Верх ящика, который ставится на причал, метры от земли.")]
        [SerializeField] private float _crateDownTopY = 3.0f;

        [Tooltip("Высота крюкового блока до крепления ящика, метры.")]
        [Min(0f)] [SerializeField] private float _hookBlockHeight = 0.8f;

        [Tooltip("Ограничение длины троса, метры.")]
        [Min(1f)] [SerializeField] private float _maxCableLength = 9f;

        private readonly float[] _hoistTimes = { 0f, 0.08f, 0.18f, 0.24f, 0.34f, 0.46f, 0.58f, 0.64f, 0.72f, 1f };
        private readonly float[] _hoistValues = { 1f, 1f, 0f, 0f, 1f, 1f, 0f, 0f, 1f, 1f };

        private readonly float[] _yawTimes = { 0f, 0.34f, 0.48f, 0.72f, 0.86f, 1f };
        private readonly float[] _yawValues = { 0f, 0f, 1f, 1f, 0f, 0f };

        private readonly float[] _extTimes = { 0f, 0.34f, 0.48f, 0.72f, 0.86f, 1f };
        private readonly float[] _extValues = { 0f, 0f, 1f, 1f, 0f, 0f };

        private readonly float[] _trolleyTimes = { 0f, 0.34f, 0.48f, 0.72f, 0.86f, 1f };
        private readonly float[] _trolleyValues = { 0f, 0f, 1f, 1f, 0f, 0f };

        private readonly float[] _carriageTimes = { 0f, 0.34f, 0.50f, 0.72f, 0.90f, 1f };
        private readonly float[] _carriageValues = { 0f, 0f, 1f, 1f, 0f, 0f };

        private readonly float[] _luffTimes = { 0f, 0.34f, 0.46f, 0.72f, 0.84f, 1f };
        private readonly float[] _luffValues = { 1f, 1f, -1f, -1f, 1f, 1f };

        private Vector3 _carriageBase;
        private Quaternion _slewBaseRotation;
        private Quaternion _boomBaseRotation;
        private Vector3 _telescopeBase;
        private Vector3 _trolleyBase;
        private Vector3 _boomDirectionLocal;
        private Vector3 _telescopeDirectionLocal;
        private Vector3 _trolleyDirectionLocal;
        private Vector3 _luffAxisLocal;
        private float _cableBaseLength = 5f;
        private float _time;
        private bool _cached;
        private bool _pickupDone;
        private bool _releaseDone;
        private bool _dockRestored;
        private bool _outStarted;
        private bool _outStopped;
        private bool _backStarted;
        private bool _backStopped;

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

        public float CarriageActivity { get; private set; }
        public float HoistActivity { get; private set; }
        public float SlewActivity { get; private set; }

        public event Action Pickup;
        public event Action Release;
        public event Action CarriageStart;
        public event Action CarriageStop;
        public event Action CycleStart;

        private void Awake()
        {
            CacheBindings();
            SetDockCrateVisible(true);
            SetCarryCrateVisible(false);
            Sample(0f, false);
        }

        private void OnEnable()
        {
            if (_cached) Sample(_time / Mathf.Max(1f, _cycleSeconds), false);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            float scaled = _running ? dt * _speedMultiplier : 0f;
            float previous = _time;
            _time = Mathf.Repeat(_time + scaled, Mathf.Max(1f, _cycleSeconds));
            if (scaled > 0f && _time < previous)
            {
                ResetCycleFlags();
                CycleStart?.Invoke();
            }

            Sample(_time / Mathf.Max(1f, _cycleSeconds), true);
        }

        private void ResetCycleFlags()
        {
            _pickupDone = false;
            _releaseDone = false;
            _dockRestored = false;
            _outStarted = false;
            _outStopped = false;
            _backStarted = false;
            _backStopped = false;
        }

        private void Sample(float phase, bool fireEvents)
        {
            if (!_cached) return;
            float p = Mathf.Repeat(phase, 1f);

            float hoist = Curve(p, _hoistTimes, _hoistValues);
            float yaw01 = Curve(p, _yawTimes, _yawValues);
            float ext01 = Curve(p, _extTimes, _extValues);
            float trolley01 = Curve(p, _trolleyTimes, _trolleyValues);
            float carriage01 = Curve(p, _carriageTimes, _carriageValues);
            float luff = Curve(p, _luffTimes, _luffValues) * _luffDelta;

            float yaw = yaw01 * _slewAngle;
            _carriageRoot.localPosition = _carriageBase + Vector3.right * (carriage01 * _carriageTravel);
            _slewRoot.localRotation = _slewBaseRotation * Quaternion.AngleAxis(yaw, Vector3.up);
            _boomRoot.localRotation = _boomBaseRotation * Quaternion.AngleAxis(luff, _luffAxisLocal);
            _telescopeRoot.localPosition = _telescopeBase + _telescopeDirectionLocal * (ext01 * _extendTravel);
            float trolleyOffset = Mathf.Lerp(_trolleyPickOffset, _trolleyPlaceOffset, trolley01);
            _trolleyRoot.localPosition = _trolleyBase + _trolleyDirectionLocal * trolleyOffset;

            _cableRoot.rotation = Quaternion.Euler(0f, yaw, 0f);

            float tipY = _cableRoot.position.y;
            float cableLower = Mathf.Clamp(tipY - (_crateDownTopY + _hookBlockHeight),
                                           1.2f, _maxCableLength);
            float cableLength = Mathf.Lerp(cableLower, _cableUpLength, hoist);
            float stretch = Mathf.Max(0.25f, cableLength / Mathf.Max(0.5f, _cableBaseLength));
            _cableRoot.localScale = new Vector3(1f, stretch, 1f);
            _hookRoot.position = _cableRoot.position + Vector3.down * cableLength;
            _hookRoot.rotation = Quaternion.Euler(0f, yaw, 0f);

            CarriageActivity = Mathf.Abs(carriage01);
            HoistActivity = 1f - Mathf.Abs(hoist - 0.5f) * 2f;
            SlewActivity = Mathf.Abs(yaw01 - 0.5f) * 2f;

            if (!fireEvents) return;

            if (!_pickupDone && p >= 0.225f)
            {
                _pickupDone = true;
                SetDockCrateVisible(false);
                SetCarryCrateVisible(true);
                Pickup?.Invoke();
            }

            if (!_releaseDone && p >= 0.625f)
            {
                _releaseDone = true;
                SetCarryCrateVisible(false);
                Release?.Invoke();
            }

            if (!_dockRestored && p >= 0.94f)
            {
                _dockRestored = true;
                SetDockCrateVisible(true);
            }

            if (!_outStarted && p >= 0.335f)
            {
                _outStarted = true;
                CarriageStart?.Invoke();
            }
            if (!_outStopped && p >= 0.50f)
            {
                _outStopped = true;
                CarriageStop?.Invoke();
            }
            if (!_backStarted && p >= 0.715f)
            {
                _backStarted = true;
                CarriageStart?.Invoke();
            }
            if (!_backStopped && p >= 0.90f)
            {
                _backStopped = true;
                CarriageStop?.Invoke();
            }
        }

        private void CacheBindings()
        {
            if (_cached || _carriageRoot == null || _slewRoot == null || _boomRoot == null ||
                _telescopeRoot == null || _trolleyRoot == null || _cableRoot == null || _hookRoot == null)
                return;

            _carriageBase = _carriageRoot.localPosition;
            _slewBaseRotation = _slewRoot.localRotation;
            _boomBaseRotation = _boomRoot.localRotation;
            _telescopeBase = _telescopeRoot.localPosition;
            _trolleyBase = _extRootLocal();

            Vector3 boomDirectionWorld = _telescopeRoot.position - _boomRoot.position;
            if (boomDirectionWorld.sqrMagnitude < 0.0001f)
                boomDirectionWorld = _boomRoot.forward;
            boomDirectionWorld.Normalize();

            _boomDirectionLocal = _boomRoot.InverseTransformDirection(boomDirectionWorld);
            _telescopeDirectionLocal = _boomDirectionLocal;
            _trolleyDirectionLocal = _telescopeRoot.InverseTransformDirection(boomDirectionWorld);
            _luffAxisLocal = Vector3.Cross(_boomDirectionLocal, Vector3.up);
            if (_luffAxisLocal.sqrMagnitude < 0.0001f)
                _luffAxisLocal = Vector3.right;
            _luffAxisLocal.Normalize();

            _cableBaseLength = Mathf.Max(0.5f, Vector3.Distance(_cableRoot.position, _hookRoot.position));
            _cached = true;
        }

        private Vector3 _extRootLocal()
        {
            return _telescopeRoot.InverseTransformPoint(_trolleyRoot.position);
        }

        private void SetDockCrateVisible(bool visible)
        {
            if (_dockTopRenderers == null) return;
            for (int i = 0; i < _dockTopRenderers.Length; i++)
            {
                if (_dockTopRenderers[i] != null)
                    _dockTopRenderers[i].enabled = visible;
            }
        }

        private void SetCarryCrateVisible(bool visible)
        {
            if (_carryRenderers == null) return;
            for (int i = 0; i < _carryRenderers.Length; i++)
            {
                if (_carryRenderers[i] != null)
                    _carryRenderers[i].enabled = visible;
            }
        }

        private static float Curve(float t, float[] times, float[] values)
        {
            if (t <= times[0]) return values[0];
            int last = times.Length - 1;
            if (t >= times[last]) return values[last];

            for (int i = 1; i <= last; i++)
            {
                if (t > times[i]) continue;
                float span = Mathf.Max(0.0001f, times[i] - times[i - 1]);
                float k = Mathf.Clamp01((t - times[i - 1]) / span);
                k = k * k * (3f - 2f * k);
                return Mathf.Lerp(values[i - 1], values[i], k);
            }
            return values[last];
        }

        /// <summary>Сборщик префаба: явно связывает узлы и включает нужный ящик.</summary>
        public void Bind(Transform carriageRoot, Transform slewRoot, Transform boomRoot,
                         Transform telescopeRoot, Transform trolleyRoot, Transform cableRoot,
                         Transform hookRoot, Transform dockTopCrate, Transform carryCrate)
        {
            _carriageRoot = carriageRoot;
            _slewRoot = slewRoot;
            _boomRoot = boomRoot;
            _telescopeRoot = telescopeRoot;
            _trolleyRoot = trolleyRoot;
            _cableRoot = cableRoot;
            _hookRoot = hookRoot;
            _dockTopCrate = dockTopCrate;
            _carryCrate = carryCrate;
            _dockTopRenderers = dockTopCrate != null
                ? dockTopCrate.GetComponentsInChildren<Renderer>(true)
                : Array.Empty<Renderer>();
            _carryRenderers = carryCrate != null
                ? carryCrate.GetComponentsInChildren<Renderer>(true)
                : Array.Empty<Renderer>();
            CacheBindings();
            SetDockCrateVisible(true);
            SetCarryCrateVisible(false);
        }

        /// <summary>Поза для превью префаба в редакторе (0..1 фазы цикла).</summary>
        public void SamplePose(float phase01)
        {
            CacheBindings();
            if (!_cached) return;
            _time = Mathf.Repeat(phase01, 1f) * Mathf.Max(1f, _cycleSeconds);
            Sample(phase01, false);
            SetDockCrateVisible(true);
            SetCarryCrateVisible(false);
        }

        public bool HasBindings =>
            _carriageRoot != null && _slewRoot != null && _boomRoot != null &&
            _telescopeRoot != null && _trolleyRoot != null && _cableRoot != null &&
            _hookRoot != null && _dockTopCrate != null && _carryCrate != null;
    }
}
