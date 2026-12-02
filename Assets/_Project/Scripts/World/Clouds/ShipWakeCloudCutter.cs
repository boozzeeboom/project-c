// ShipWakeCloudCutter.cs — Phase 2.2 (T-CLOUD02)
// Demo: ship cuts clouds via LocalDensityBuffer.SplatDensity.
// Uses singleton Instance (no inspector assignment needed).
// Speed measured via position delta (no hasChanged flag).

using UnityEngine;
using ProjectC.World.FloatingOrigin.Network;

namespace ProjectC.World.Clouds
{
    /// <summary>
    /// Демо-компонент: корабль «режет» локальное облачное поле.
    /// В Density сохраняется конус сплатов; в Displacement источник движется
    /// за кормой, а уже оставленный след переносится ветром и затухает.
    /// </summary>
    public class ShipWakeCloudCutter : MonoBehaviour
    {
        [Header("Target")]
        [Tooltip("Transform корабля. Если null — использует свой transform.")]
        public Transform ShipTransform;

        [Header("Splat")]
        [Tooltip("Базовый радиус в метрах. Для displacement ограничивает ширину и длину нового следа.")]
        [Range(10f, 300f)] public float CutRadius = 50f;
        [Range(0f, 1f)] public float CutAmount = 1.0f;
        [Range(1f, 30f)] public float MinSpeed = 5f;
        [Tooltip("Интервал сплатов Density; в Displacement — время сглаживания скорости корабля.")]
        [Range(0.05f, 1f)] public float SplatInterval = 0.1f;

        [Header("Wake Cone")]
        [Tooltip("Число сегментов конуса Density; в Displacement — максимум сплатов на пройденном за кадр отрезке.")]
        [Range(4, 32)] public int ConeSegments = 16;
        [Tooltip("Шаг в радиусах; в Displacement ограничен половиной радиуса, чтобы не было разрывов.")]
        [Range(0.2f, 2f)] public float ConeSpacing = 0.35f;
        [Tooltip("Рост радиуса по сегментам Density; в Displacement расширяет источник за кормой не более чем на 50%.")]
        [Range(0f, 1f)] public float ConeRadiusGrowth = 0.2f;

        private Vector3 _lastPos;
        private Vector3 _lastFramePos;
        private Vector3 _wakeVelocity;
        private int _lastRebaseFrame;
        private float _timer;

        private void OnEnable()
        {
            if (ShipTransform == null)
                ShipTransform = transform;
            ResetMotion(ShipTransform.position, GlobalMotionControlledRebaseSlice.CumulativeRebaseFrame);
        }

        private void Start()
        {
            // Point LocalDensityBuffer window at the LOCAL PLAYER ship (not camera).
            // T-CLOUD51: раньше окно перехватывал первый инициализировавшийся
            // корабль, включая NPC — его кильватер деформировал облака по всему
            // экрану. Если локального игрока нет, окно следует за Camera.main.
            var ld = LocalDensityBuffer.Instance;
            if (ld != null && ld.FollowTarget == null && ShipTransform.root.CompareTag("Player"))
            {
                ld.FollowTarget = ShipTransform;
                Debug.Log($"[ShipWakeCloudCutter] LocalDensityBuffer.FollowTarget → {ShipTransform.name}");
            }
        }

        private void Update()
        {
            var ld = LocalDensityBuffer.Instance;
            Vector3 pos = ShipTransform.position;
            int rebaseFrame = GlobalMotionControlledRebaseSlice.CumulativeRebaseFrame;
            if (ld == null || rebaseFrame != _lastRebaseFrame)
            {
                ResetMotion(pos, rebaseFrame);
                return;
            }

            if (ld.BufferMode == LocalDensityBuffer.Mode.Displacement)
            {
                EmitDisplacement(ld, pos);
                return;
            }

            _timer += Time.deltaTime;
            if (_timer < SplatInterval) return;
            _timer = 0f;

            Vector3 delta = pos - _lastPos;
            float speed = delta.magnitude / Mathf.Max(SplatInterval, 0.001f);
            _lastPos = pos;

            if (speed < MinSpeed) return;
            if (delta.sqrMagnitude < 0.0001f) return;

            Vector3 dir = delta.normalized;

            // Wake cone: splats start AT the ship, extend backward in movement direction
            int count = Mathf.Max(4, ConeSegments);
            float step = CutRadius * Mathf.Max(0.1f, ConeSpacing);
            for (int i = 0; i < count; i++)
            {
                Vector3 p = pos - dir * (step * i);
                float r = CutRadius * (1f + ConeRadiusGrowth * i);
                ld.SplatDensity(p, r, CutAmount);
            }
        }

        private void ResetMotion(Vector3 position, int rebaseFrame)
        {
            _lastPos = _lastFramePos = position;
            _lastRebaseFrame = rebaseFrame;
            _wakeVelocity = Vector3.zero;
            _timer = 0f;
        }

        private void OnDrawGizmosSelected()
        {
            if (!Application.isPlaying) return;
            var buffer = LocalDensityBuffer.Instance;
            if (buffer == null || buffer.BufferMode != LocalDensityBuffer.Mode.Density) return;
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null && keyboard.spaceKey.isPressed)
                buffer.SplatDensity(transform.position, CutRadius, CutAmount);
        }

        private void EmitDisplacement(LocalDensityBuffer buffer, Vector3 position)
        {
            float windowSize = buffer.Resolution * buffer.TexelSize;
            float lengthLimit = Mathf.Min(4f * CutRadius, windowSize * 0.125f);
            float radius = Mathf.Min(CutRadius * (1f + 0.5f * Mathf.Clamp01(ConeRadiusGrowth)),
                Mathf.Min(buffer.MaxSplatRadius, lengthLimit * 0.375f));
            Vector3 travel = position - _lastFramePos;
            _lastFramePos = position;
            float sweepLimit = lengthLimit - 2f * radius;
            if (radius < 1f || travel.sqrMagnitude > sweepLimit * sweepLimit)
            {
                ResetMotion(position, _lastRebaseFrame);
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            float responseTime = Mathf.Max(0.001f, SplatInterval);
            _wakeVelocity = (_wakeVelocity * responseTime + travel) / (responseTime + dt);
            if (_wakeVelocity.sqrMagnitude < Mathf.Max(0.0001f, MinSpeed * MinSpeed) || CutAmount <= 0f ||
                Vector3.Dot(_wakeVelocity, travel) < 0f) return;

            Vector3 stern = position - _wakeVelocity.normalized * radius;
            float spacing = radius * Mathf.Clamp(ConeSpacing, 0.2f, 0.5f);
            int count = Mathf.Clamp(Mathf.CeilToInt(travel.magnitude / spacing), 1, Mathf.Clamp(ConeSegments, 1, 32));
            const float pushPerSecond = 3f;
            float sampleOffsetAmount = -pushPerSecond * CutAmount * Mathf.Min(dt, 0.1f) / count;
            for (int index = 0; index < count; index++)
            {
                float fraction = (index + 0.5f) / count;
                buffer.SplatDensity(stern - travel * fraction, radius, sampleOffsetAmount);
            }
        }
    }
}
