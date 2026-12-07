using UnityEngine;

namespace ProjectC.World.Mining
{
    /// <summary>
    /// T-MINE-GEN01: движение вагонетки по MiningRailPath.
    /// Вагонетка — кинематический Rigidbody: NetworkPlayer переносит игрока,
    /// стоящего на полу вагонетки (moving-platform carry).
    /// </summary>
    [DisallowMultipleComponent]
    public class MiningCartMover : MonoBehaviour
    {
        public enum TravelMode
        {
            PingPong,
            Loop,
        }

        [Header("Путь")]
        [SerializeField] private MiningRailPath path;
        [SerializeField] private TravelMode mode = TravelMode.PingPong;
        [SerializeField] private float startOffset;

        [Header("Движение")]
        [SerializeField, Min(0.05f)] private float speed = 1.8f;
        [SerializeField, Min(0.01f)] private float wheelRadius = 0.22f;
        [SerializeField] private Transform[] wheelPivots = new Transform[0];

        private float _distance;
        private int _direction = 1;
        private bool _ready;

        public MiningRailPath Path
        {
            get => path;
            set => path = value;
        }

        private void Awake()
        {
            if (path == null)
                path = GetComponentInParent<MiningRailPath>();
        }

        private void Start()
        {
            if (path == null)
            {
                Debug.LogWarning("[MiningCartMover] Не найден MiningRailPath. Вагонетка стоит.", this);
                return;
            }

            path.Rebuild();
            _distance = Mathf.Clamp(startOffset, 0f, path.TotalLength);
            ApplyPose(0f);
            _ready = true;
        }

        private void Update()
        {
            if (!_ready || path == null)
                return;

            float length = path.TotalLength;
            if (length <= 0.01f)
                return;

            float step = speed * Time.deltaTime;
            _distance += step * _direction;

            if (mode == TravelMode.Loop)
            {
                _distance = Mathf.Repeat(_distance, length);
            }
            else
            {
                if (_distance > length)
                {
                    _distance = length - (_distance - length);
                    _direction = -1;
                }
                else if (_distance < 0f)
                {
                    _distance = -_distance;
                    _direction = 1;
                }
            }

            ApplyPose(step * _direction);
        }

        private void ApplyPose(float travelled)
        {
            Vector3 position = path.Sample(_distance, out Vector3 forward);
            transform.position = position;

            Vector3 dir = forward * _direction;
            if (dir.sqrMagnitude > 0.0001f)
            {
                // Модель вагонетки смотрит в +X, LookRotation наводит +Z.
                transform.rotation = Quaternion.LookRotation(dir, Vector3.up) * Quaternion.Euler(0f, -90f, 0f);
            }

            if (wheelPivots == null || travelled == 0f || wheelRadius <= 0.0001f)
                return;

            float degrees = travelled / wheelRadius * Mathf.Rad2Deg;
            for (int i = 0; i < wheelPivots.Length; i++)
            {
                if (wheelPivots[i] != null)
                    wheelPivots[i].Rotate(Vector3.forward, degrees, Space.Self);
            }
        }
    }
}
