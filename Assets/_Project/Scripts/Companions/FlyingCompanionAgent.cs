using UnityEngine;

namespace ProjectC.Companions
{
    /// <summary>
    /// T-COMP01: летающий компаньон. Парит над игроком, объезжает препятствия,
    /// не ныряет в землю и кренится в поворотах. Физика не используется.
    /// </summary>
    public class FlyingCompanionAgent : CompanionAgent
    {
        [Header("Hover")]
        [Tooltip("Высота парения над игроком (м).")]
        [Min(0f)] [SerializeField] private float _heightOffset = 1.6f;
        [Tooltip("Минимальный зазор до земли (м).")]
        [Min(0.2f)] [SerializeField] private float _groundClearance = 0.9f;

        [Header("Obstacles / flight look")]
        [Tooltip("Радиус корпуса для объезда препятствий (м).")]
        [Min(0.05f)] [SerializeField] private float _bodyRadius = 0.4f;
        [Range(0f, 35f)] [SerializeField] private float _bankAmount = 22f;
        [Range(0f, 20f)] [SerializeField] private float _pitchAmount = 10f;

        private Vector3 _velocity;
        private float _bank;
        private float _pitch;

        public override CompanionKind Kind => CompanionKind.Flying;

        protected override void ApplyDefinition(CompanionItemData definition)
        {
            base.ApplyDefinition(definition);
            if (definition != null && definition.heightOffset > 0f)
                _heightOffset = definition.heightOffset;
        }

        protected override Vector3 GetFollowPoint()
        {
            Vector3 point = base.GetFollowPoint();
            if (_target != null) point.y = _target.position.y + _heightOffset;
            return point;
        }

        protected override Vector3 GetSpawnPosition()
        {
            Vector3 point = GetFollowPoint();
            if (CompanionPhysics.ProbeGround(point, 6f, 60f, _groundMask, transform, out RaycastHit hit))
                point.y = Mathf.Max(point.y, hit.point.y + _groundClearance);
            return point;
        }

        protected override void Simulate(float dt)
        {
            Vector3 follow = GetFollowPoint();
            Vector3 to = follow - transform.position;
            float distance = to.magnitude;

            float desiredSpeed = 0f;
            if (distance > _stopDistance)
            {
                desiredSpeed = Mathf.Min(_maxSpeed,
                    Mathf.Sqrt(2f * _acceleration * Mathf.Max(0f, distance - _stopDistance)) + 1.5f);
            }
            Vector3 desiredVelocity = distance > 0.001f ? to / distance * desiredSpeed : Vector3.zero;
            desiredVelocity = Vector3.ClampMagnitude(desiredVelocity + _ownerVelocity, _maxSpeed);
            _velocity = Vector3.MoveTowards(_velocity, desiredVelocity, _acceleration * dt);

            Vector3 step = _velocity * dt;
            if (step.sqrMagnitude > 0.000001f)
            {
                float stepLength = step.magnitude;
                Vector3 direction = step / stepLength;
                if (CompanionPhysics.SphereCast(transform.position, _bodyRadius, direction,
                        stepLength + 0.12f, _obstacleMask, transform, out RaycastHit hit))
                {
                    Vector3 slide = Vector3.ProjectOnPlane(_velocity, hit.normal);
                    Vector3 away = transform.position - hit.point;
                    away.y = 0f;
                    if (away.sqrMagnitude < 0.0001f) away = Vector3.Cross(hit.normal, Vector3.up);
                    // Отталкивание ограничено: раньше шаг превращался в скорость
                    // (step / dt) и умножал толчок до десятков м/с.
                    _velocity = slide + away.normalized *
                        Mathf.Min(2.5f, _acceleration * 0.15f);
                    step = _velocity * dt;
                }
            }

            transform.position += step;

            if (CompanionPhysics.ProbeGround(transform.position, 4f, 12f, _groundMask, transform,
                    out RaycastHit ground))
            {
                float minY = ground.point.y + _groundClearance;
                if (transform.position.y < minY)
                {
                    Vector3 p = transform.position;
                    p.y = minY;
                    transform.position = p;
                    if (_velocity.y < 0f) _velocity.y = 0f;
                }
            }

            _speed = _velocity.magnitude;

            Vector3 look = _velocity.sqrMagnitude > 0.04f
                ? _velocity
                : (_target != null ? _target.position - transform.position : transform.forward);
            look.y = 0f;
            if (look.sqrMagnitude < 0.001f) look = transform.forward;

            Quaternion yaw = Quaternion.LookRotation(look.normalized, Vector3.up);
            Vector3 localVelocity = transform.InverseTransformDirection(_velocity);
            float targetBank = Mathf.Clamp(-localVelocity.x * 2.4f, -_bankAmount, _bankAmount);
            float targetPitch = Mathf.Clamp(localVelocity.z * 1.1f, -_pitchAmount, _pitchAmount);
            _bank = Mathf.LerpAngle(_bank, targetBank, 1f - Mathf.Exp(-4f * dt));
            _pitch = Mathf.LerpAngle(_pitch, targetPitch, 1f - Mathf.Exp(-4f * dt));

            Quaternion targetRotation = yaw * Quaternion.Euler(_pitch, 0f, _bank);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation,
                1f - Mathf.Exp(-_turnSpeed * dt));
        }
    }
}
