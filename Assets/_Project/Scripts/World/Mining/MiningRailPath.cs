using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.World.Mining
{
    /// <summary>
    /// T-MINE-GEN01: ломаная рельсового пути для вагонеток.
    /// Точки задаются массивом waypoints или дочерними объектами "Waypoint*".
    /// Путь считается в мировых координатах и едет вместе с корнем сцены
    /// при Floating Origin (ребейз двигает корень целиком).
    /// </summary>
    [DisallowMultipleComponent]
    public class MiningRailPath : MonoBehaviour
    {
        [Header("Точки пути")]
        [Tooltip("Если пусто — берутся дочерние объекты с именем Waypoint*.")]
        [SerializeField] private Transform[] waypoints = new Transform[0];

        [Tooltip("Замкнутый путь: после последней точки идёт сегмент обратно к первой.")]
        [SerializeField] private bool closedLoop;

        private readonly List<Transform> _autoPoints = new List<Transform>(8);
        private Transform[] _points = new Transform[0];
        private float[] _cumulative = new float[0];
        private float _totalLength;
        private bool _built;

        public bool ClosedLoop => closedLoop;
        public float TotalLength { get { EnsureBuilt(); return _totalLength; } }
        public int PointCount { get { EnsureBuilt(); return _points.Length; } }
        public Transform[] Waypoints => waypoints;

        private void Awake()
        {
            Rebuild();
        }

        /// <summary>Пересобрать кэш сегментов (после перемещения точек).</summary>
        public void Rebuild()
        {
            _points = ResolvePoints();
            _cumulative = new float[_points.Length];
            _totalLength = 0f;

            for (int i = 1; i < _points.Length; i++)
            {
                _totalLength += Vector3.Distance(_points[i - 1].position, _points[i].position);
                _cumulative[i] = _totalLength;
            }

            if (closedLoop && _points.Length > 1)
                _totalLength += Vector3.Distance(_points[_points.Length - 1].position, _points[0].position);

            _built = true;
        }

        /// <summary>Точка пути по пройденной дистанции; forward — направление сегмента.</summary>
        public Vector3 Sample(float distance, out Vector3 forward)
        {
            EnsureBuilt();
            if (_points.Length < 2)
            {
                forward = transform.forward;
                return transform.position;
            }

            float d = closedLoop && _totalLength > 0.01f
                ? Mathf.Repeat(distance, _totalLength)
                : Mathf.Clamp(distance, 0f, _totalLength);

            for (int i = 1; i < _points.Length; i++)
            {
                if (d > _cumulative[i] && i < _points.Length - 1)
                    continue;

                Vector3 a = _points[i - 1].position;
                Vector3 b = _points[i].position;
                float segStart = _cumulative[i - 1];
                float segLen = _cumulative[i] - segStart;
                float t = segLen > 0.0001f ? Mathf.Clamp01((d - segStart) / segLen) : 0f;
                forward = (b - a).sqrMagnitude > 0.0001f ? (b - a).normalized : transform.forward;
                return Vector3.Lerp(a, b, t);
            }

            if (closedLoop && _points.Length > 1)
            {
                Vector3 a = _points[_points.Length - 1].position;
                Vector3 b = _points[0].position;
                float segLen = _totalLength - _cumulative[_points.Length - 1];
                float t = segLen > 0.0001f ? Mathf.Clamp01((d - _cumulative[_points.Length - 1]) / segLen) : 0f;
                forward = (b - a).sqrMagnitude > 0.0001f ? (b - a).normalized : transform.forward;
                return Vector3.Lerp(a, b, t);
            }

            forward = (_points[_points.Length - 1].position - _points[_points.Length - 2].position).normalized;
            return _points[_points.Length - 1].position;
        }

        private Transform[] ResolvePoints()
        {
            if (waypoints != null && waypoints.Length >= 2)
                return waypoints;

            _autoPoints.Clear();
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform child = transform.GetChild(i);
                if (child.name.StartsWith("Waypoint"))
                    _autoPoints.Add(child);
            }

            return _autoPoints.ToArray();
        }

        private void EnsureBuilt()
        {
            if (!_built || _points == null || _points.Length == 0)
                Rebuild();
        }
    }
}
