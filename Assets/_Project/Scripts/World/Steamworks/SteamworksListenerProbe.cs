using UnityEngine;

namespace ProjectC.World.Steamworks
{
    /// <summary>
    /// T-PERF40: точка, от которой считается близость района Steamworks (ухо игрока).
    /// Слушатель ставится на камеру игрока WorldAmbienceDirector, поэтому его позиция
    /// совпадает с камерой. Если слушателя ещё нет (меню/загрузка), берётся первая
    /// геймплейная камера. Поиск — раз в секунду, позиция — свежая каждый кадр
    /// (Floating Origin сдвигает и камеру, и дома одинаково).
    /// </summary>
    internal static class SteamworksListenerProbe
    {
        private const float RescanInterval = 1f;

        private static AudioListener _listener;
        private static Camera _camera;
        private static float _timer;

        public static void Invalidate()
        {
            _listener = null;
            _camera = null;
            _timer = 0f;
        }

        public static bool TryGetPosition(out Vector3 position)
        {
            _timer -= Time.unscaledDeltaTime;
            if (_timer <= 0f || (_listener == null && _camera == null))
            {
                _timer = RescanInterval;
                Rescan();
            }

            if (_listener != null)
            {
                position = _listener.transform.position;
                return true;
            }
            if (_camera != null)
            {
                position = _camera.transform.position;
                return true;
            }

            position = default;
            return false;
        }

        private static void Rescan()
        {
            _listener = Object.FindAnyObjectByType<AudioListener>();
            if (_listener != null)
            {
                _camera = null;
                return;
            }

            _camera = null;
            var cameras = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None);
            for (int i = 0; i < cameras.Length; i++)
            {
                var cam = cameras[i];
                if (cam == null || !cam.isActiveAndEnabled) continue;
                if (cam.cameraType != CameraType.Game) continue;
                if (cam.targetTexture != null || cam.farClipPlane < 50f) continue;
                _camera = cam;
                return;
            }
        }
    }
}
