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

        private void LateUpdate()
        {
            var cameraTransform = ActiveCamera != null ? ActiveCamera : ResolveFallback();
            if (cameraTransform == null)
                return;

            if (keepVertical)
            {
                Quaternion facing = cameraTransform.rotation;
                if (transform.rotation != facing) transform.rotation = facing;
            }
            else
            {
                transform.LookAt(cameraTransform);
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
