using UnityEngine;

namespace ProjectC.UI
{
    /// <summary>
    /// Билборд — всегда смотрит на активную камеру.
    ///
    /// Использование:
    ///   1. Повесить на любой GameObject (TextMeshPro, World Space Canvas, спрайт).
    ///   2. Активная камера выставляется автоматически через
    ///      ThirdPersonCamera.InitializeCamera() → Billboard.ActiveCamera.
    ///   3. Если ActiveCamera не задан — падает на Camera.main (для редактора/тестов).
    ///
    /// Без кода: Billboard сам найдёт MainCamera если ничего не задано.
    /// С камерой от 3L: ThirdPersonCamera сам выставляет Billboard.ActiveCamera при инициализации.
    /// </summary>
    public class Billboard : MonoBehaviour
    {
        [Header("Настройки")]
        [Tooltip("Сохранять вертикальную ориентацию (не переворачивать текст вверх ногами).")]
        public bool keepVertical = true;

        // ======================================================================
        // Статика — активная камера для всех Billboard'ов в сцене.
        // Выставляется ThirdPersonCamera.InitializeCamera() или вручную.
        // ======================================================================
        public static Transform ActiveCamera { get; set; }

        private static int _fallbackFrame = -1;
        private static Transform _fallbackCamera;

        private const float MaxActiveDistanceSqr = 75f * 75f;
        private Transform _transform;
        private bool _isNear = true;

        private void LateUpdate()
        {
            var cameraTransform = ActiveCamera != null ? ActiveCamera : ResolveFallback();
            if (cameraTransform == null)
                return;

            if (_transform == null) _transform = transform;

            // T-PERF41: не вращать каждый кадр далёкие неймплейты (> 75 м), чтобы 143 билборда
            // не будили TransformChangeSystem / UpdateAllRenderers по всей карте.
            if ((((int)EntityId.ToULong(GetEntityId()) + Time.frameCount) & 7) == 0)
            {
                _isNear = (_transform.position - cameraTransform.position).sqrMagnitude <= MaxActiveDistanceSqr;
            }
            if (!_isNear)
                return;

            if (keepVertical)
            {
                Quaternion facing = cameraTransform.rotation;
                if (_transform.rotation != facing) _transform.rotation = facing;
            }
            else
            {
                _transform.LookAt(cameraTransform);
            }
        }

        private static Transform ResolveFallback()
        {
            if (_fallbackFrame != Time.frameCount)
            {
                _fallbackFrame = Time.frameCount;
                var main = Camera.main;
                _fallbackCamera = main != null ? main.transform : null;
            }
            return _fallbackCamera;
        }
    }
}
