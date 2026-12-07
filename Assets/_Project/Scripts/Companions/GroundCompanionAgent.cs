using UnityEngine;

namespace ProjectC.Companions
{
    /// <summary>
    /// T-COMP01: гусеничный компаньон. Едет по поверхности: прижимается к земле
    /// лучом вниз, выравнивается по нормали, ограничивает уклон/ступеньки,
    /// объезжает препятствия скольжением по нормали. Физика не используется.
    /// </summary>
    public class GroundCompanionAgent : CompanionAgent
    {
        [Header("Surface")]
        [Tooltip("Максимальный уклон, который компаньон ещё берёт (градусы).")]
        [Range(5f, 80f)] [SerializeField] private float _maxSlopeAngle = 45f;
        [Tooltip("Максимальная высота ступеньки (м).")]
        [Min(0.05f)] [SerializeField] private float _stepHeight = 0.45f;
        [Tooltip("Отступ корня от поверхности (м).")]
        [Min(0f)] [SerializeField] private float _groundOffset = 0.03f;
        [Tooltip("Луч вверх от корня при поиске земли (м).")]
        [Min(0.1f)] [SerializeField] private float _groundProbeUp = 0.8f;
        [Tooltip("Луч вниз от корня при поиске земли (м).")]
        [Min(0.5f)] [SerializeField] private float _groundProbeDown = 2.4f;
        [Tooltip("Гравитация при потере поверхности (м/с²).")]
        [SerializeField] private float _gravity = -24f;

        [Header("Obstacles")]
        [Tooltip("Радиус корпуса для объезда препятствий (м).")]
        [Min(0.05f)] [SerializeField] private float _obstacleRadius = 0.45f;
        [Tooltip("Высота центра корпуса для spherecast (м).")]
        [Min(0.05f)] [SerializeField] private float _bodyCenterY = 0.35f;

        private Vector3 _velocity;

        public override CompanionKind Kind => CompanionKind.Ground;

        protected override void ApplyDefinition(CompanionItemData definition)
        {
            base.ApplyDefinition(definition);
            if (definition != null && definition.groundOffset >= 0f)
                _groundOffset = definition.groundOffset;
        }

        protected override Vector3 GetSpawnPosition()
        {
            Vector3 point = GetFollowPoint();
            if (CompanionPhysics.ProbeGround(point, 3f, 50f, _groundMask, transform, out RaycastHit hit))
                point.y = hit.point.y + _groundOffset;
            else if (_target != null)
                point.y = _target.position.y + _groundOffset;
            return point;
        }

        protected override void Simulate(float dt)
        {
            Vector3 follow = GetFollowPoint();
            Vector3 to = follow - transform.position;
            to.y = 0f;
            float distance = to.magnitude;

            float desiredSpeed = 0f;
            if (distance > _stopDistance)
                desiredSpeed = Mathf.Min(_maxSpeed, 1.2f + (distance - _stopDistance) * 2.2f);

            Vector3 desiredVelocity = distance > 0.001f ? to / distance * desiredSpeed : Vector3.zero;
            desiredVelocity = Vector3.ClampMagnitude(
                desiredVelocity + new Vector3(_ownerVelocity.x, 0f, _ownerVelocity.z), _maxSpeed);
            Vector3 planar = new Vector3(_velocity.x, 0f, _velocity.z);
            planar = Vector3.MoveTowards(planar, desiredVelocity, _acceleration * dt);

            if (!CompanionPhysics.ProbeGround(transform.position, _groundProbeUp, _groundProbeDown,
                    _groundMask, transform, out RaycastHit ground))
            {
                _velocity.y += _gravity * dt;
                transform.position += new Vector3(planar.x, _velocity.y, planar.z) * dt;
                _velocity = new Vector3(planar.x, _velocity.y, planar.z);
                _speed = planar.magnitude;
                if (planar.sqrMagnitude > 0.04f) Face(planar, Vector3.up, dt);
                return;
            }

            Vector3 normal = ground.normal;
            Vector3 tangent = Vector3.ProjectOnPlane(planar, normal);

            float slopeAngle = Vector3.Angle(normal, Vector3.up);
            if (slopeAngle > _maxSlopeAngle)
            {
                Vector3 uphill = Vector3.ProjectOnPlane(Vector3.up, normal).normalized;
                float uphillAmount = Vector3.Dot(tangent, uphill);
                if (uphillAmount > 0f) tangent -= uphill * uphillAmount;
            }

            Vector3 step = tangent * dt;
            if (step.sqrMagnitude > 0.000001f)
            {
                Vector3 direction = step.normalized;
                Vector3 origin = transform.position + Vector3.up * _bodyCenterY;
                if (CompanionPhysics.SphereCast(origin, _obstacleRadius, direction,
                        step.magnitude + 0.12f, _obstacleMask, transform, out RaycastHit obstacle))
                {
                    step = Vector3.ProjectOnPlane(step, obstacle.normal);
                }
            }

            Vector3 newPosition = transform.position + step;
            bool hasGroundAhead = CompanionPhysics.ProbeGround(newPosition, _groundProbeUp,
                _groundProbeDown, _groundMask, transform, out RaycastHit ahead);

            if (hasGroundAhead)
            {
                float stepUp = ahead.point.y - ground.point.y;
                if (stepUp > _stepHeight)
                {
                    newPosition = transform.position;
                    tangent = Vector3.zero;
                }
                else
                {
                    newPosition.y = ahead.point.y + _groundOffset;
                }
            }
            else
            {
                newPosition.y = transform.position.y;
            }

            transform.position = newPosition;
            _velocity = new Vector3(tangent.x, 0f, tangent.z);
            _speed = _velocity.magnitude;

            Face(tangent.sqrMagnitude > 0.001f ? tangent : transform.forward,
                hasGroundAhead ? ahead.normal : normal, dt);
        }
    }
}
