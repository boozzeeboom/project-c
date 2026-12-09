using UnityEngine;
using UnityEngine.Splines;
using Unity.Mathematics;
using System.Collections.Generic;
using ProjectC.Player;
using ProjectC.Ship;
using Unity.Profiling;

namespace ProjectC.Core
{
    /// <summary>
    /// Central wind manager — single source of truth for wind direction/speed.
    /// Receives wind updates from server via ServerWeatherController.
    /// All cloud systems (NearCloudRenderer, DistantCloudManager, StormController) read from here.
    ///
    /// Также управляет SplineWindZone — централизованный round-robin процессинг
    /// вместо FixedUpdate на каждой зоне.
    /// </summary>
    public class WindManager : MonoBehaviour
    {
        public static WindManager Instance { get; private set; }

        [Header("Current Wind State")]
        public Vector3 CurrentWindDirection = Vector3.right;
        public float CurrentWindSpeed = 0f;

        [Header("Interpolation")]
        [SerializeField] private float _interpolationSpeed = 0.5f;

        [Header("Debug")]
        [SerializeField] private bool _logWindChanges = true;

        [Header("Влияние на геймплей (множители)")]
        [Tooltip("Глобальный множитель силы ветра, действующей на корабли (ShipController). 1 = как задано на корабле, 0 = ветер не влияет на корабли.")]
        [SerializeField] private float _shipWindMultiplier = 1f;
        [Tooltip("Глобальный множитель сноса ветром для персонажей (NetworkPlayer). 1 = базовый снос, 0 = персонажей ветром не сносит.")]
        [SerializeField] private float _characterWindMultiplier = 1f;

        /// <summary>Глобальный множитель влияния ветра на корабли (настраивается в инспекторе WindManager).</summary>
        public float ShipWindMultiplier => _shipWindMultiplier;
        /// <summary>Глобальный множитель влияния ветра на персонажей (настраивается в инспекторе WindManager).</summary>
        public float CharacterWindMultiplier => _characterWindMultiplier;

        // ============================================================
        // Spline Wind Zone Processing
        // ============================================================

        [Header("Сплайновые Ветровые Коридоры")]
        [Tooltip("Сколько зон детектить за один FixedUpdate (1 = round-robin).")]
        [Min(1)]
        [SerializeField] private int _splineZonesPerFrame = 1;

        [Tooltip("Шаг детекции: зона пересчитывается раз в N FixedUpdate (5 = ~10 Гц).")]
        [Min(1)]
        [SerializeField] private int _splineDetectionStep = 5;

        // Состояние каждой зоны (кэш кораблей + счётчик троттлинга)
        private readonly Dictionary<SplineWindZone, ZoneRuntimeState> _zoneStates = new();

        // Снапшот кораблей (переиспользуемый массив)
        private ShipController[] _shipSnapshot = System.Array.Empty<ShipController>();

        // Round-robin индекс
        private int _nextZoneIndex;
        private int _lastDetectRenderFrame = -1;

        // T-PERF20: раздельная атрибуция двух частей FixedUpdate без Deep Profile.
        private static readonly ProfilerMarker s_PerfDetect = new("Wind.Spline.Detect");
        private static readonly ProfilerMarker s_PerfNearest = new("Wind.Spline.NearestMiss");
        private static readonly ProfilerMarker s_PerfSplineBuild = new("Wind.Spline.BuildQueryCache");
        private static readonly ProfilerMarker s_PerfApply = new("Wind.Spline.Apply");

        private struct CachedShipEntry
        {
            public ShipController ship;
            public SplineWindZone.ShipSplineEntry spline;
        }

        private struct NearestSample
        {
            public bool valid;
            public float3 position, nearest;
            public float distance, splineT;
        }

        private sealed class CachedQuerySpline : ISpline
        {
            private readonly Spline _source;
            private readonly (BezierCurve Curve, float Length)[] _curves;
            private readonly float _length;

            public CachedQuerySpline(Spline source)
            {
                _source = source;
                Count = source.Count;
                Closed = source.Closed;
                _length = source.GetLength();
                _curves = new (BezierCurve, float)[Count - (Closed ? 0 : 1)];
                for (int index = 0; index < _curves.Length; index++)
                    _curves[index] = (source.GetCurve(index), source.GetCurveLength(index));
            }

            public int Count { get; }
            public bool Closed { get; }
            public BezierKnot this[int index] => _source[index];
            public float GetLength() => _length;
            public BezierCurve GetCurve(int index) => index < _curves.Length ? _curves[index].Curve : _source.GetCurve(index);
            public float GetCurveLength(int index) => index < _curves.Length ? _curves[index].Length : _source.GetCurveLength(index);
            public float GetCurveInterpolation(int index, float distance) => _source.GetCurveInterpolation(index, distance);
            public float3 GetCurveUpVector(int index, float splineT) => _source.GetCurveUpVector(index, splineT);
            public IEnumerator<BezierKnot> GetEnumerator() => _source.GetEnumerator();
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }

        private class ZoneRuntimeState
        {
            // T-PERF19: записи только пересоздаются и последовательно обходятся,
            // поэтому список дешевле Dictionary и не тратит время на хеширование.
            public List<CachedShipEntry> entries;
            public int frameCounter;
            public Bounds worldBounds;       // AABB сплайна + corridorRadius (мировой), для предфильтра
            public bool boundsValid;
            public float boundsRadius;
            public Matrix4x4 boundsTransform;
            public Spline querySpline;
            public NearestSample[] samples = System.Array.Empty<NearestSample>();

            private CachedQuerySpline _cachedQuerySpline;

            public float GetNearestPoint(float3 localPosition, out float3 nearest, out float splineT)
            {
                if (querySpline.Count < 2)
                    return SplineUtility.GetNearestPoint(querySpline, localPosition, out nearest, out splineT);

                if (_cachedQuerySpline == null)
                {
                    using (s_PerfSplineBuild.Auto())
                        _cachedQuerySpline = new CachedQuerySpline(querySpline);
                }

                return SplineUtility.GetNearestPoint(_cachedQuerySpline, localPosition, out nearest, out splineT);
            }

            public void InvalidateQuerySpline()
            {
                _cachedQuerySpline = null;
                querySpline = null;
            }
        }

        // T-FO09L: сдвиг кэшированных world-AABB сплайн-зон вместе с миром.
        // entries пересчитываются каждый detect (Clear) — их трогать не надо.
        public int ApplyRebaseTranslation(Vector3 translation)
        {
            int zones = 0;
            foreach (var kv in _zoneStates)
            {
                var state = kv.Value;
                if (state == null || !state.boundsValid) continue;
                Bounds bounds = state.worldBounds;
                bounds.center += translation;
                state.worldBounds = bounds;
                zones++;
            }
            return zones;
        }




        // ============================================================
        // Interpolation State
        // ============================================================

        private Vector3 _targetDirection;
        private float _targetSpeed;
        private Vector3 _lastLoggedDirection;
        private float _lastLoggedSpeed;

        public event System.Action<Vector3, float> OnWindUpdated;

        private Vector3 _lastDirBeforeEvent = Vector3.right;
        private float _lastSpeedBeforeEvent = 0f;

        // ============================================================
        // Unity Lifecycle
        // ============================================================

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            _targetDirection = CurrentWindDirection;
            _targetSpeed = CurrentWindSpeed;
            _lastLoggedDirection = CurrentWindDirection;
            _lastLoggedSpeed = CurrentWindSpeed;
        }

        private void OnEnable()
        {
            if (Instance == this) Spline.Changed += OnSplineChanged;
        }

        private void OnDisable()
        {
            Spline.Changed -= OnSplineChanged;
            _zoneStates.Clear();
        }

        internal void ForgetZone(SplineWindZone zone) => _zoneStates.Remove(zone);

        private void OnSplineChanged(Spline spline, int knotIndex, SplineModification modification)
        {
            foreach (var state in _zoneStates.Values)
                if (ReferenceEquals(state.querySpline, spline)) state.InvalidateQuerySpline();
        }

        private void Update()
        {
            using var _ = ProjectCPerfCounters.WindUpdate.Auto();
            if (!float.IsNaN(_targetSpeed) && !float.IsInfinity(_targetSpeed))
            {
                CurrentWindSpeed = Mathf.Lerp(CurrentWindSpeed, _targetSpeed, _interpolationSpeed * Time.deltaTime);
            }

            if (!float.IsNaN(_targetDirection.x) && !float.IsInfinity(_targetDirection.x))
            {
                CurrentWindDirection = Vector3.Lerp(CurrentWindDirection, _targetDirection, _interpolationSpeed * Time.deltaTime);
            }

            if (CurrentWindSpeed < 1f)
                CurrentWindSpeed = 1f;

            if (_logWindChanges &&
                (CurrentWindDirection != _lastLoggedDirection || Mathf.Abs(CurrentWindSpeed - _lastLoggedSpeed) > 0.5f))
            {
                Debug.Log($"[WindManager] Wind: dir={CurrentWindDirection.normalized}, speed={CurrentWindSpeed:F1}");
                _lastLoggedDirection = CurrentWindDirection;
                _lastLoggedSpeed = CurrentWindSpeed;
            }

            if (OnWindUpdated != null &&
                (CurrentWindDirection != _lastDirBeforeEvent || Mathf.Abs(CurrentWindSpeed - _lastSpeedBeforeEvent) > 0.1f))
            {
                _lastDirBeforeEvent = CurrentWindDirection;
                _lastSpeedBeforeEvent = CurrentWindSpeed;
                OnWindUpdated(CurrentWindDirection, CurrentWindSpeed);
            }
        }

        private void FixedUpdate()
        {
            ProcessSplineWindZones();
        }

        // ============================================================
        // Public API
        // ============================================================

        /// <summary>
        /// Called by ServerWeatherController via ClientRpc
        /// </summary>
        public void ApplyWindUpdate(Vector3 direction, float speed)
        {
            if (float.IsNaN(speed) || float.IsInfinity(speed))
            {
                Debug.LogWarning("[WindManager] Rejected NaN/Infinity wind speed from server");
                return;
            }

            speed = Mathf.Clamp(speed, 0f, 100f);

            _targetDirection = direction.normalized;
            _targetSpeed = speed;
        }

        // ============================================================
        // Spline Wind Zone: Centralised Round-Robin Processing
        // ============================================================

        private void ProcessSplineWindZones()
        {
            var zones = SplineWindZone.AllZones;
            int zoneCount = zones.Count;
            if (zoneCount == 0)
                return;

            var ships = SplineWindZone.AllShips;
            int shipCount = ships.Count;
            if (shipCount == 0)
            {
                foreach (var kv in _zoneStates)
                    kv.Value.entries.Clear();
                return;
            }

            // Всегда применяем силы из кэша — дёшево
            using (s_PerfApply.Auto())
                ApplyAllCachedForces(zones);

            // T-PERF41: при нескольких подшагах FixedUpdate за один рендер-кадр (4.4×)
            // детекцию зоны выполняем не более одного раза за рендер-кадр.
            int renderFrame = Time.frameCount;
            if (_lastDetectRenderFrame == renderFrame)
                return;
            _lastDetectRenderFrame = renderFrame;

            // Round-robin + per-zone throttling: детекция раз в _splineDetectionStep
            int processed = 0;
            int attempts = 0;
            while (processed < _splineZonesPerFrame && attempts < zoneCount)
            {
                attempts++;
                _nextZoneIndex = (_nextZoneIndex + 1) % zoneCount;
                var zone = zones[_nextZoneIndex];
                if (zone == null || zone.windData == null || zone.SplineContainer == null || zone.SplineContainer.Spline == null)
                    continue;

                // Per-zone throttling
                if (!_zoneStates.TryGetValue(zone, out var state))
                {
                    state = new ZoneRuntimeState
                    {
                        entries = new List<CachedShipEntry>(shipCount),
                        frameCounter = 0,
                        boundsValid = false
                    };
                    _zoneStates[zone] = state;
                }


                state.frameCounter++;
                if (state.frameCounter < _splineDetectionStep)
                    continue;  // skip — ещё не пора детектить

                state.frameCounter = 0;

                // Снапшот кораблей только когда нужна детекция
                if (_shipSnapshot.Length < shipCount)
                    _shipSnapshot = new ShipController[shipCount];
                lock (ships)
                {
                    ships.CopyTo(_shipSnapshot);
                }

                using (s_PerfDetect.Auto())
                    DetectShipsInZone(zone, shipCount, ref state);
                processed++;
            }
        }


        private void DetectShipsInZone(SplineWindZone zone, int shipCount, ref ZoneRuntimeState state)
        {
            state.entries.Clear();

            var spline = zone.SplineContainer.Spline;
            Transform splineTransform = zone.SplineContainer.transform;
            float radius = zone.corridorRadius;
            var windData = zone.windData;
            var directionMode = zone.directionMode;
            bool reverse = zone.reverseDirection;

            // Lazy precompute AABB расширенный на corridorRadius
            if (!ReferenceEquals(state.querySpline, spline))
            {
                state.InvalidateQuerySpline();
                state.querySpline = spline;
                System.Array.Clear(state.samples, 0, state.samples.Length);
                state.boundsValid = false;
            }
            Matrix4x4 worldMatrix = splineTransform.localToWorldMatrix;
            if (!state.boundsValid || state.boundsRadius != radius || !state.boundsTransform.Equals(worldMatrix))
            {
                state.worldBounds = ComputeSplineWorldBounds(spline, splineTransform);
                state.worldBounds.Expand(radius * 2f);
                state.boundsTransform = worldMatrix;
                state.boundsRadius = radius;
                state.boundsValid = true;
            }

            for (int i = 0; i < shipCount; i++)
            {
                var ship = _shipSnapshot[i];
                if (ship == null)
                    continue;

                Vector3 worldPos = ship.transform.position;

                // AABB pre-filter: отсекаем корабли далеко от сплайна до вызова GetNearestPoint
                if (!state.worldBounds.Contains(worldPos))
                    continue;

                float3 localPos = splineTransform.InverseTransformPoint(worldPos);


                if (i >= state.samples.Length)
                    System.Array.Resize(ref state.samples, Mathf.NextPowerOfTwo(shipCount));
                ref NearestSample sample = ref state.samples[i];
                if (!sample.valid || !math.all(sample.position == localPos))
                {
                    // T-PERF41: строгая Δ-граница по неравенству треугольника.
                    // Если с прошлого замера корабль сдвинулся на moved и sample.distance - moved > radius,
                    // он математически гарантированно вне коридора radius — вызывать дорогой
                    // SplineUtility.GetNearestPoint (1.16 мс/кадр, пик 8.03 мс) не нужно.
                    float moved = sample.valid ? math.distance(sample.position, localPos) : float.PositiveInfinity;
                    if (sample.valid && sample.distance - moved > radius)
                    {
                        sample.distance -= moved;
                        sample.position = localPos;
                        continue;
                    }
                    if (!sample.valid || moved >= 0.25f)
                    {
                        using (s_PerfNearest.Auto())
                            sample.distance = state.GetNearestPoint(localPos, out sample.nearest, out sample.splineT);
                        sample.position = localPos;
                        sample.valid = true;
                    }
                }
                float distance = sample.distance;
                float3 nearestLocal = sample.nearest;
                float t = sample.splineT;

                if (distance > radius)
                    continue;

                Vector3 nearestWorld = splineTransform.TransformPoint(nearestLocal);

                Vector3 direction;
                if (directionMode == SplineWindDirectionMode.AlongSpline)
                {
                    float3 localTangent = SplineUtility.EvaluateTangent(spline, t);
                    direction = splineTransform.TransformDirection(localTangent).normalized;
                }
                else
                {
                    direction = windData.windDirection.normalized;
                }

                if (reverse)
                    direction = -direction;

                state.entries.Add(new CachedShipEntry
                {
                    ship = ship,
                    spline = new SplineWindZone.ShipSplineEntry
                    {
                        splineT = t,
                        distance = distance,
                        direction = direction,
                        nearestPoint = nearestWorld
                    }
                });

                // HUD: имя зоны
                SplineWindZone.SetZoneDisplayName(ship, windData.displayName);
            }
        }

        private void ApplyAllCachedForces(System.Collections.Generic.List<SplineWindZone> zones)
        {
            foreach (var zone in zones)
            {
                if (zone == null || zone.windData == null)
                    continue;

                if (!_zoneStates.TryGetValue(zone, out var state) || state.entries.Count == 0)
                    continue;

                var windData = zone.windData;
                float forceMagnitude = zone.ComputeForceMagnitude(Vector3.zero);
                float radius = zone.corridorRadius;
                float centering = zone.centeringStrength;

                for (int i = 0; i < state.entries.Count; i++)
                {
                    var cached = state.entries[i];
                    var ship = cached.ship;
                    if (ship == null)
                        continue;

                    var entry = cached.spline;
                    bool needsPosition = windData.profile == WindProfile.Shear
                        || (centering > 0f && entry.distance > 0.01f);
                    Vector3 shipPosition = needsPosition ? ship.transform.position : Vector3.zero;

                    // Shear: пересчёт с высотой
                    float magnitude = forceMagnitude;
                    if (windData.profile == WindProfile.Shear)
                    {
                        magnitude = windData.windForce + shipPosition.y * windData.shearGradient;
                    }

                    Vector3 force = entry.direction * magnitude;

                    // Центрирующая сила
                    if (centering > 0f && entry.distance > 0.01f)
                    {
                        float edgeT = entry.distance / radius;
                        float strength = centering * edgeT * edgeT;
                        Vector3 toCenter = (entry.nearestPoint - shipPosition).normalized;
                        force += toCenter * (strength * windData.windForce);
                    }

                    if (force.sqrMagnitude > 0.001f)
                    {
                        ship.ApplyExternalForce(force);
                    }
                }
            }
        }

        // ============================================================
        // Helpers
        // ============================================================

        private static Bounds ComputeSplineWorldBounds(Spline spline, Transform transform)
        {
            if (spline.Count == 0)
                return new Bounds(transform.position, Vector3.zero);

            float3 firstKnot = spline[0].Position;
            Bounds b = new Bounds(transform.TransformPoint(firstKnot), Vector3.zero);
            for (int i = 1; i < spline.Count; i++)
                b.Encapsulate(transform.TransformPoint(spline[i].Position));
            return b;
        }
    }
}

