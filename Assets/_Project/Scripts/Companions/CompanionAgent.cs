using Unity.Netcode;
using UnityEngine;

namespace ProjectC.Companions
{
    /// <summary>
    /// T-COMP01: база для локального компаньона, привязанного к владельцу.
    /// Спавнится CompanionInventoryBinder только у владельца инвентаря; состояние
    /// "есть компаньон / нет" берётся из серверного snapshot'а инвентаря.
    /// </summary>
    public abstract class CompanionAgent : MonoBehaviour
    {
        [Header("Follow")]
        [Tooltip("Дистанция следования от игрока (м).")]
        [Min(0.5f)] [SerializeField] protected float _followDistance = 3.2f;
        [Tooltip("Боковой сдвиг точки следования (м, +вправо).")]
        [SerializeField] protected float _sideOffset = 1.1f;
        [Tooltip("Радиус прибытия (м).")]
        [Min(0.05f)] [SerializeField] protected float _stopDistance = 0.7f;
        [Tooltip("Максимальная скорость (м/с).")]
        [Min(0.5f)] [SerializeField] protected float _maxSpeed = 8f;
        [Tooltip("Ускорение/торможение (м/с²).")]
        [Min(0.5f)] [SerializeField] protected float _acceleration = 18f;
        [Tooltip("Телепорт к игроку, если отстал дальше этого расстояния (м).")]
        [Min(5f)] [SerializeField] protected float _teleportDistance = 45f;
        [Tooltip("Поворот к цели (1/с).")]
        [Min(0.5f)] [SerializeField] protected float _turnSpeed = 10f;

        [Header("World")]
        [Tooltip("Слои поверхности, по которой ходит/над которой парит компаньон.")]
        [SerializeField] protected LayerMask _groundMask = ~0;
        [Tooltip("Слои препятствий для объезда.")]
        [SerializeField] protected LayerMask _obstacleMask = ~0;

        [Header("Debug")]
        [SerializeField] protected bool _debugLog;

        protected Transform _target;
        protected CompanionItemData _definition;
        protected float _speed;
        protected float _lastTeleportTime = -999f;
        protected Vector3 _ownerVelocity;

        private Vector3 _lastOwnerPosition;
        private bool _hasLastOwnerPosition;

        public float CurrentSpeed => _speed;
        public Transform Target => _target;
        public abstract CompanionKind Kind { get; }
        protected virtual float TeleportCooldown => 1.5f;

        /// <summary>Инициализация из предмета-компаньона. Вызывается binder'ом.</summary>
        public void Initialize(Transform owner, CompanionItemData definition)
        {
            _target = owner;
            _definition = definition;
            ApplyDefinition(definition);
            TeleportNearOwner();
            if (_debugLog)
                Debug.Log($"[Companion] Spawned {name} ({Kind}) owner={owner?.name}", this);
        }

        /// <summary>
        /// T-SOC-50: «Командование спутником» — спутник быстрее, держится ближе и точнее.
        /// Вызывается binder'ом после Initialize.
        /// </summary>
        public void ApplyOwnerSkillBoost(float powerMult)
        {
            if (powerMult <= 1f) return;
            float clamped = Mathf.Clamp(powerMult, 1f, 2f);
            _maxSpeed *= clamped;
            _acceleration *= clamped;
            _followDistance *= Mathf.Lerp(1f, 0.85f, clamped - 1f);
            _stopDistance *= Mathf.Lerp(1f, 0.85f, clamped - 1f);
        }

        /// <summary>
        /// T-COMP03: бонус «Проворство спутника» от редкости/качества.
        /// Небольшой прирост скорости и точности следования, без изменения роли.
        /// </summary>
        public void ApplyVariationPower(int powerBps)
        {
            if (powerBps <= 0) return;
            float mult = 1f + Mathf.Clamp(powerBps / 10000f, 0f, 0.60f);
            _maxSpeed *= mult;
            _acceleration *= mult;
            _followDistance *= Mathf.Lerp(1f, 0.9f, mult - 1f);
            _stopDistance *= Mathf.Lerp(1f, 0.9f, mult - 1f);
        }

        protected virtual void ApplyDefinition(CompanionItemData definition)
        {
            if (definition == null) return;
            if (definition.followDistance > 0f) _followDistance = definition.followDistance;
            _sideOffset = definition.sideOffset;
            if (definition.stopDistance > 0f) _stopDistance = definition.stopDistance;
            if (definition.maxSpeed > 0f) _maxSpeed = definition.maxSpeed;
            if (definition.acceleration > 0f) _acceleration = definition.acceleration;
            if (definition.teleportDistance > 0f) _teleportDistance = definition.teleportDistance;
        }

        protected virtual void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_target == null)
            {
                var binder = CompanionInventoryBinder.Local;
                if (binder != null)
                {
                    _target = binder.transform;
                }
                else if (NetworkManager.Singleton != null &&
                         NetworkManager.Singleton.LocalClient != null &&
                         NetworkManager.Singleton.LocalClient.PlayerObject != null)
                {
                    _target = NetworkManager.Singleton.LocalClient.PlayerObject.transform;
                }
                else
                {
                    _speed = Mathf.MoveTowards(_speed, 0f, 4f * dt);
                    return;
                }
            }

            Vector3 ownerPos = _target.position;
            Vector3 delta = transform.position - ownerPos;
            float horizontal = new Vector3(delta.x, 0f, delta.z).magnitude;
            if ((horizontal > _teleportDistance || Mathf.Abs(delta.y) > _teleportDistance) &&
                Time.time - _lastTeleportTime > TeleportCooldown)
            {
                TeleportNearOwner();
                return;
            }

            _ownerVelocity = ComputeOwnerVelocity(dt);
            Simulate(dt);
        }

        protected abstract void Simulate(float dt);

        /// <summary>
        /// Скорость владельца в мировых координатах. Нужна как feed-forward:
        /// без неё компаньон при беге отстаёт на несколько метров, потому что
        /// его скорость — только догоняющая составляющая до точки следования.
        /// </summary>
        private Vector3 ComputeOwnerVelocity(float dt)
        {
            if (_target == null || !_hasLastOwnerPosition)
            {
                _lastOwnerPosition = _target != null ? _target.position : transform.position;
                _hasLastOwnerPosition = true;
                return Vector3.zero;
            }

            Vector3 velocity = (_target.position - _lastOwnerPosition) / dt;
            _lastOwnerPosition = _target.position;
            return Vector3.ClampMagnitude(velocity, Mathf.Max(_maxSpeed * 2f, 10f));
        }

        protected virtual Vector3 GetFollowPoint()
        {
            if (_target == null) return transform.position;
            Vector3 forward = _target.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            else forward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            return _target.position - forward * _followDistance + right * _sideOffset;
        }

        protected virtual Vector3 GetSpawnPosition()
        {
            Vector3 point = GetFollowPoint();
            if (CompanionPhysics.ProbeGround(point, 4f, 40f, _groundMask, transform, out RaycastHit hit))
                point.y = hit.point.y + 0.03f;
            else
                point.y = _target != null ? _target.position.y : point.y;
            return point;
        }

        protected void TeleportNearOwner()
        {
            if (_target == null) return;
            transform.position = GetSpawnPosition();
            Vector3 forward = _target.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
            _lastTeleportTime = Time.time;
            _speed = 0f;
            _ownerVelocity = Vector3.zero;
            _lastOwnerPosition = _target.position;
            _hasLastOwnerPosition = true;
        }

        protected void Face(Vector3 moveDirection, Vector3 up, float dt)
        {
            Vector3 look = moveDirection;
            look.y = 0f;
            if (look.sqrMagnitude < 0.001f)
                look = Vector3.ProjectOnPlane(transform.forward, up);
            if (look.sqrMagnitude < 0.001f) return;

            Quaternion aligned = Quaternion.FromToRotation(Vector3.up, up) *
                                 Quaternion.LookRotation(look.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, aligned,
                1f - Mathf.Exp(-_turnSpeed * dt));
        }
    }
}
