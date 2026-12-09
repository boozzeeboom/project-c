// T-NS-AV01: NpcProximityZone — две зоны вокруг NPC-корабля для расхождения.
// T-NS-BZ06: ZoneShape (Sphere | Box) — дизайнер выбирает форму avoidance-зоны.
//
// Sphere: awarenessRadius + avoidanceRadius (как раньше).
// Box:    awarenessRadius (сфера «кого я знаю») + avoidancePadding вокруг коллайдера.
//
// Паттерн: OuterCommZone (Docking/Zones/OuterCommZone.cs).

using System.Collections.Generic;
using ProjectC.PeacefulShip.Network; // NpcShipZoneRegistry, NpcBuildZoneRegistry
using UnityEngine;

namespace ProjectC.PeacefulShip.Stations
{
    public enum ZoneShape : byte { Sphere, Box }

    public class NpcProximityZone : MonoBehaviour
    {
        // ── Zone shape ──
        [Header("Zone Shape")]
        [Tooltip("Sphere: две сферы (awareness + avoidance радиусы).\nBox: awareness-сфера + avoidance-бокс вокруг коллайдера.")]
        [SerializeField] private ZoneShape zoneShape = ZoneShape.Sphere;

        // ── Sphere params ──
        [Header("Sphere (used when ZoneShape = Sphere)")]
        [Tooltip("Большая зона связи: в её радиусе корабль 'знает' о других NPC-кораблях.")]
        [Min(1f)] [SerializeField] private float awarenessRadius = 400f;

        [Tooltip("Малая зона расхождения: пересечение с чужой малой зоной запускает манёвр.")]
        [Min(1f)] [SerializeField] private float avoidanceRadius = 120f;

        // ── Box params ──
        [Header("Box (used when ZoneShape = Box)")]
        [Tooltip("Отступ от коллайдера корабля для avoidance-зоны. Аналог avoidanceRadius, но для бокса.")]
        [Min(1f)] [SerializeField] private float avoidancePadding = 20f;

        // ── Shared ──
        [Header("Hysteresis (shared)")]
        [Tooltip("Гистерезис выхода: clear-зона = avoidance-зона * этот множитель.")]
        [Range(1f, 3f)] [SerializeField] private float clearHysteresis = 1.5f;

        [Header("Buildings clear")]
        [Tooltip("T-NS-AVOID4: гистерезис выхода из building-конфликта (× avoidance extent). " +
                 "Отдельно от корабельного: clear-порог ×1.5 для гигантов (300 м) в городе недостижим " +
                 "и даёт вечную петлю Avoiding↔Cruising.")]
        [Range(1f, 2f)] [SerializeField] private float buildClearHysteresis = 1.2f;

        [Header("Buildings")]
        [Tooltip("Учитывать NpcProximityZoneBuilds (здания/препятствия) при поиске конфликтов.")]
        [SerializeField] private bool considerBuildings = true;

        [Header("Debug")]
        [SerializeField] private bool drawGizmos = true;
        [SerializeField] private bool verboseBuildLogging = false;

        // ── Public accessors ──
        public ZoneShape Shape => zoneShape;
        public float AwarenessRadius => awarenessRadius;
        public bool ConsiderBuildings => considerBuildings;

        /// <summary>Effective avoidance extent (sphere: radius, box: padding).</summary>
        public float AvoidanceExtent => zoneShape == ZoneShape.Sphere ? avoidanceRadius : avoidancePadding;

        /// <summary>Effective clear extent — avoidance extent × hysteresis.</summary>
        public float ClearExtent => AvoidanceExtent * clearHysteresis;

        /// <summary>T-NS-AVOID4: достижимый clear extent для зданий (× buildClearHysteresis).</summary>
        public float BuildClearExtent => AvoidanceExtent * buildClearHysteresis;

        // Legacy accessor (kept for backward compat in NpcShipController.IsClearOfConflict path)
        public float AvoidanceRadius => avoidanceRadius;
        public float ClearRadius => avoidanceRadius * clearHysteresis;

        private NpcShipController _self;
        private Collider _shipCollider;

        // T-PERF06/6: переиспользуемый буфер broadphase — QueryNearby больше не аллоцирует
        // (замер 13-47-22: 26,4 КБ/кадр на `new List` в реестре).
        private readonly List<NpcShipController> _candidates = new List<NpcShipController>(16);
        private readonly List<TrafficContact> _traffic = new List<TrafficContact>(8);
        private static readonly float[] CourseAngles = { 0f, 25f, -25f, 55f, -55f, 85f, -85f };
        private static readonly float[] SpeedScales = { 1f, 0.7f, 0.4f, 0f };

        private struct TrafficContact {
            public ulong Id;
            public Vector3 Offset, Velocity, BoxExtents;
            public float Radius;

            public float TimeToContact(Vector3 course, float horizon) {
                Vector3 closing = course - Velocity;
                float approach = Vector3.Dot(Offset, closing);
                float speedSqr = closing.sqrMagnitude;
                if (speedSqr < 0.0001f) return horizon;
                if (Radius > 0f) {
                    if (approach <= 0f) return horizon;
                    float gap = Offset.sqrMagnitude - Radius * Radius;
                    if (gap <= 0f) return 0f;
                    float discriminant = approach * approach - speedSqr * gap;
                    if (discriminant <= 0f) return horizon;
                    return Mathf.Min(horizon, gap / (approach + Mathf.Sqrt(discriminant)));
                }
                var envelope = new Bounds(Offset, BoxExtents * 2f);
                if (envelope.Contains(Vector3.zero)) return approach > 0f ? 0f : horizon;
                float speed = Mathf.Sqrt(speedSqr);
                return envelope.IntersectRay(new Ray(Vector3.zero, closing / speed), out float enter)
                    ? Mathf.Min(horizon, enter / speed) : horizon;
            }
        }

        private void Awake()
        {
            _self = GetComponent<NpcShipController>();
            if (_self == null)
                Debug.LogError($"[NpcProximityZone:{gameObject.name}] no NpcShipController on root!", this);
            _shipCollider = FindLargestCollider();
        }

        private Collider FindLargestCollider()
        {
            var all = GetComponentsInChildren<Collider>();
            Collider best = null;
            float bestVol = 0f;
            foreach (var c in all)
            {
                if (c.isTrigger) continue;
                var sz = c.bounds.size;
                float vol = sz.x * sz.y * sz.z;
                if (vol > bestVol) { bestVol = vol; best = c; }
            }
            return best;
        }

        // ══════════════════════════════════════════════════════════
        // Shape-aware geometry
        // ══════════════════════════════════════════════════════════

        /// <summary>Padded bounds around ship collider (box mode only).</summary>
        public Bounds GetAvoidanceBounds()
        {
            Bounds b = GetShipBounds();
            b.Expand(2f * avoidancePadding);
            return b;
        }

        /// <summary>T-NS-DEPART4: мировые bounds корпуса (крупнейший коллайдер) без отступов.</summary>
        public Bounds GetShipBounds()
        {
            return _shipCollider != null ? _shipCollider.bounds : new Bounds(transform.position, Vector3.zero);
        }

        /// <summary>Padded bounds for clear check (box mode, with hysteresis).</summary>
        private Bounds GetClearBounds()
        {
            Bounds b = GetShipBounds();
            b.Expand(2f * ClearExtent);
            return b;
        }

        /// <summary>Closest point on MY avoidance zone to a world position.</summary>
        public Vector3 ClosestPoint(Vector3 worldPos)
        {
            if (zoneShape == ZoneShape.Sphere)
            {
                Vector3 toPos = worldPos - transform.position;
                float dist = toPos.magnitude;
                if (dist <= avoidanceRadius) return worldPos;
                return transform.position + toPos.normalized * avoidanceRadius;
            }
            return GetAvoidanceBounds().ClosestPoint(worldPos);
        }

        /// <summary>Closest point on MY clear zone (with hysteresis).</summary>
        private Vector3 ClosestClearPoint(Vector3 worldPos)
        {
            if (zoneShape == ZoneShape.Sphere)
            {
                float r = ClearExtent;
                Vector3 toPos = worldPos - transform.position;
                float dist = toPos.magnitude;
                if (dist <= r) return worldPos;
                return transform.position + toPos.normalized * r;
            }
            return GetClearBounds().ClosestPoint(worldPos);
        }

        /// <summary>True если avoidance-зоны пересекаются (без гистерезиса).</summary>
        public bool AvoidanceIntersects(NpcProximityZone other)
        {
            return IntersectsWith(other, false);
        }

        /// <summary>True если clear-зоны пересекаются (с гистерезисом).</summary>
        public bool ClearIntersects(NpcProximityZone other)
        {
            return IntersectsWith(other, true);
        }

        private bool IntersectsWith(NpcProximityZone other, bool useClear)
        {
            float myExt = useClear ? ClearExtent : AvoidanceExtent;
            float otherExt = useClear ? other.ClearExtent : other.AvoidanceExtent;

            if (zoneShape == ZoneShape.Sphere && other.zoneShape == ZoneShape.Sphere)
            {
                float d = Vector3.Distance(transform.position, other.transform.position);
                return d < myExt + otherExt;
            }
            if (zoneShape == ZoneShape.Sphere)
            {
                // My sphere vs other box
                Vector3 otherClosest = useClear ? other.ClosestClearPoint(transform.position)
                                                : other.ClosestPoint(transform.position);
                return Vector3.Distance(transform.position, otherClosest) < myExt;
            }
            if (other.zoneShape == ZoneShape.Sphere)
            {
                // My box vs other sphere
                Vector3 myClosest = useClear ? ClosestClearPoint(other.transform.position)
                                             : ClosestPoint(other.transform.position);
                return Vector3.Distance(other.transform.position, myClosest) < otherExt;
            }
            // Box vs Box: check if AABBs overlap
            Bounds a = useClear ? GetClearBounds() : GetAvoidanceBounds();
            Bounds b = useClear ? other.GetClearBounds() : other.GetAvoidanceBounds();
            return a.Intersects(b);
        }

        /// <summary>Метрика дистанции до конфликта (меньше = ближе).</summary>
        public float DistanceToConflict(NpcProximityZone other)
        {
            if (zoneShape == ZoneShape.Sphere && other.zoneShape == ZoneShape.Sphere)
                return Vector3.Distance(transform.position, other.transform.position);

            if (zoneShape == ZoneShape.Sphere)
                return Vector3.Distance(transform.position, other.ClosestPoint(transform.position));

            if (other.zoneShape == ZoneShape.Sphere)
                return Vector3.Distance(other.transform.position, ClosestPoint(other.transform.position));

            // Box vs Box
            Bounds a = GetAvoidanceBounds();
            Bounds b = other.GetAvoidanceBounds();
            float dx = Mathf.Max(0, a.min.x - b.max.x, b.min.x - a.max.x);
            float dy = Mathf.Max(0, a.min.y - b.max.y, b.min.y - a.max.y);
            float dz = Mathf.Max(0, a.min.z - b.max.z, b.min.z - a.max.z);
            return Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        // ══════════════════════════════════════════════════════════
        // Conflict detection
        // ══════════════════════════════════════════════════════════

        /// <summary>
        /// Server-only: ближайший NPC-корабль, чья avoidance-зона пересекается с нашей.
        /// Awareness — всегда по сфере (центр-центр). Avoidance — shape-aware.
        /// T-NS-WF02: кандидаты — через spatial hash (broadphase), не полный перебор All.
        /// </summary>
        public NpcShipController FindClosestConflict(out float dist)
        {
            _traffic.Clear();
            dist = float.MaxValue;
            NpcShipController closest = null;
            Vector3 myPos = transform.position;

            NpcShipZoneRegistry.QueryNearby(myPos, awarenessRadius, _candidates);
            var candidates = _candidates;
            float awareSqr = awarenessRadius * awarenessRadius;
            bool mySphere = zoneShape == ZoneShape.Sphere;
            Bounds mine = mySphere ? new Bounds(myPos, Vector3.one * (2f * avoidanceRadius)) : GetAvoidanceBounds();
            // T-NS-DEPART5: пары вылетов под координатором (очередь + разные гейты) не
            // расходятся манёвром — Separate/Yield внутри дока и толкал корабли друг на друга.
            // Корабль на плече к гейту видит заходящих (Berthing): они сами не уклоняются.
            bool selfCoordinated = _self != null && _self.IsDepartureCoordinated;
            for (int i = 0; i < candidates.Count; i++)
            {
                var other = candidates[i];
                if (other == null || other == _self) continue;
                if (!IsAvoidable(other) && !other.IsPlayerControlled) continue;

                var oz = other.ProximityZone;
                if (oz == null) continue;

                // Awareness: always sphere (center distance).
                // T-NS-DEPART4/perf: квадрат дистанции, одна позиция на кандидата.
                Vector3 otherPos = other.transform.position;
                float centerSqr = (otherPos - myPos).sqrMagnitude;
                if (centerSqr > awareSqr) continue;

                bool spheres = mySphere && oz.zoneShape == ZoneShape.Sphere;
                if (selfCoordinated && other.IsDepartureCoordinated) continue;
                Bounds theirs = oz.zoneShape == ZoneShape.Sphere
                    ? new Bounds(otherPos, Vector3.one * (2f * oz.AvoidanceRadius)) : oz.GetAvoidanceBounds();
                const float buffer = 10f;
                _traffic.Add(new TrafficContact {
                    Id = other.NpcInstanceId,
                    Offset = theirs.center - mine.center, Velocity = other.TrafficVelocityFor(_self),
                    Radius = spheres ? avoidanceRadius + oz.avoidanceRadius + buffer : 0f,
                    BoxExtents = mine.extents + theirs.extents + Vector3.one * buffer
                });

                // Sphere-vs-sphere (основной случай): та же метрика, что IntersectsWith/
                // DistanceToConflict, без повторных чтений transform и второго sqrt.
                if (mySphere && oz.zoneShape == ZoneShape.Sphere)
                {
                    float centerDist = Mathf.Sqrt(centerSqr);
                    if (centerDist >= AvoidanceExtent + oz.AvoidanceExtent) continue;
                    if (centerDist < dist)
                    {
                        dist = centerDist;
                        closest = other;
                    }
                    continue;
                }

                // Avoidance: shape-aware intersection
                if (!oz.AvoidanceIntersects(this)) continue;

                float conflictDist = oz.DistanceToConflict(this);
                if (conflictDist < dist)
                {
                    dist = conflictDist;
                    closest = other;
                }
            }

            return closest;
        }

        internal void ChooseTrafficCourse(Vector3 origin, Vector3 preferred, float horizon, bool mayTurn,
            float previousTurn, out float turn, out float scale) {
            turn = 0f;
            scale = 1f;
            if (_traffic.Count == 0 || horizon <= 0f) return;
            float directTime = SafeSeconds(preferred, horizon);
            if (directTime >= horizon) return;
            Vector3 flat = new Vector3(preferred.x, 0f, preferred.z);
            if (flat.sqrMagnitude < 0.01f) return;
            // T-NS-DEPART6: единый контракт с AV02 — меньший NpcInstanceId в трафике только
            // тормозит (при пересечении зон его остановит AvoidYield), разворачивается больший.
            // Раньше оба корабля независимо выбирали повороты — часто в одну сторону или оба сразу.
            bool turnAllowed = mayTurn;
            if (turnAllowed && _self != null) {
                for (int i = 0; i < _traffic.Count; i++) {
                    if (_traffic[i].Id > _self.NpcInstanceId
                        && _traffic[i].TimeToContact(preferred, horizon) < horizon) { turnAllowed = false; break; }
                }
            }
            float best = 6f * (1f - directTime / horizon);
            for (int heading = 0; heading < (turnAllowed ? CourseAngles.Length : 1); heading++) {
                float angle = CourseAngles[heading];
                Vector3 rotated = Quaternion.AngleAxis(angle, Vector3.up) * flat;
                for (int index = 0; index < SpeedScales.Length; index++) {
                    float factor = SpeedScales[index];
                    if (angle == 0f && factor == 1f || angle != 0f && factor == 0f) continue;
                    float cost = (1f - factor) * 0.85f + Mathf.Abs(angle) / 120f
                        + (angle < 0f ? 0.12f : 0f) + (angle * previousTurn < 0f ? 0.25f : 0f);
                    if (cost >= best) continue;
                    Vector3 velocity = rotated * factor;
                    velocity.y = preferred.y;
                    cost += 6f * (1f - SafeSeconds(velocity, horizon) / horizon);
                    if (cost >= best) continue;
                    if (angle != 0f && !_self.IsTrafficLaneClear(origin, velocity, horizon)) continue;
                    best = cost;
                    turn = angle;
                    scale = factor;
                }
            }
        }

        internal float SafeSeconds(Vector3 velocity, float horizon, ulong except = 0) {
            float safe = horizon;
            for (int index = 0; index < _traffic.Count && safe > 0f; index++) {
                var contact = _traffic[index];
                if (contact.Id != except) safe = contact.TimeToContact(velocity, safe);
            }
            return safe;
        }

        private static bool IsAvoidable(NpcShipController c)
        {
            var m = c.CurrentMode;
            return m == NpcShipController.NavMode.Lifting
                || m == NpcShipController.NavMode.Yawing
                || m == NpcShipController.NavMode.Cruising
                || m == NpcShipController.NavMode.Avoiding
                || m == NpcShipController.NavMode.AvoidYield
                || m == NpcShipController.NavMode.Berthing
                || m == NpcShipController.NavMode.GateApproach
                || m == NpcShipController.NavMode.CorridorLeg
                // T-NS-WF02: застывший в обходе корабль — тоже препятствие (расход за хребтом).
                || m == NpcShipController.NavMode.WallFollow;
        }

        /// <summary>
        /// Server-only: ближайшая building-зона, чьи padded bounds пересекаются с нашей avoidance-зоной.
        /// </summary>
        public NpcProximityZoneBuilds FindClosestBuildConflict(out float dist)
        {
            dist = float.MaxValue;
            if (!considerBuildings) return null;

            NpcProximityZoneBuilds closest = null;
            Vector3 myPos = transform.position;
            float myAvoid = AvoidanceExtent;

            if (verboseBuildLogging)
                Debug.Log($"[NpcProximityZone:{gameObject.name}] scanning {NpcBuildZoneRegistry.All.Count} build zones...");

            // T-PERF06/6: All — IReadOnlyList, foreach боксил энумератор (~46 Б/вызов,
            // 60 вызовов и 2,7 КБ на кадр в замере 13-47-22). Индексный обход не аллоцирует.
            var allBuilds = NpcBuildZoneRegistry.All;
            for (int bi = 0; bi < allBuilds.Count; bi++)
            {
                var build = allBuilds[bi];
                if (build == null || !build.isActiveAndEnabled) continue;
                if (!build.IsIntruding(myPos, myAvoid)) continue;

                float d = Vector3.Distance(myPos, build.ClosestPoint(myPos));
                if (verboseBuildLogging)
                    Debug.Log($"[NpcProximityZone:{gameObject.name}] build conflict: {build.gameObject.name} d={d:F1}");

                if (d < dist)
                {
                    dist = d;
                    closest = build;
                }
            }

            if (verboseBuildLogging && closest != null)
                Debug.Log($"[NpcProximityZone:{gameObject.name}] → closest build: {closest.gameObject.name} dist={dist:F1}");

            return closest;
        }

        // ══════════════════════════════════════════════════════════
        // Clear check (for IsClearOfConflict in NpcShipController)
        // ══════════════════════════════════════════════════════════

        /// <summary>True если clear-зоны (с гистерезисом) больше не пересекаются.</summary>
        public bool IsClearOf(NpcProximityZone other)
        {
            return !ClearIntersects(other);
        }

        /// <summary>True если clear-зона больше не пересекается с building-зоной.</summary>
        public bool IsClearOf(NpcProximityZoneBuilds build)
        {
            return !build.IsIntruding(transform.position, BuildClearExtent);
        }

        // ══════════════════════════════════════════════════════════
        // Gizmos
        // ══════════════════════════════════════════════════════════

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            if (!drawGizmos) return;

            // Awareness: always sphere
            Gizmos.color = new Color(0.3f, 0.7f, 1f, 0.20f);
            Gizmos.DrawWireSphere(transform.position, awarenessRadius);

            if (zoneShape == ZoneShape.Sphere)
            {
                Gizmos.color = new Color(1f, 0.35f, 0.25f, 0.35f);
                Gizmos.DrawWireSphere(transform.position, avoidanceRadius);
            }
            else
            {
                if (_shipCollider == null) _shipCollider = FindLargestCollider();
                if (_shipCollider != null)
                {
                    Bounds b = GetAvoidanceBounds();
                    Gizmos.color = new Color(1f, 0.35f, 0.25f, 0.30f);
                    Gizmos.DrawWireCube(b.center, b.size);

                    // Original collider for reference
                    Gizmos.color = new Color(1f, 0.5f, 0f, 0.15f);
                    Gizmos.DrawWireCube(_shipCollider.bounds.center, _shipCollider.bounds.size);
                }
            }
        }
#endif
    }
}
