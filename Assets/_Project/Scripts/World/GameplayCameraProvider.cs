// Project C: T-PERF64 — единый кэш геймплейных камер для всех visibility/shadow бюджетов.
using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.World
{
    /// <summary>
    /// Один опрос на все бюджеты не чаще 1 Гц через нативный `Camera.allCameras`
    /// (без сканирования сцены `FindObjectsByType`). Раньше Shadow/City/Door/Visibility
    /// каждый звал FindObjectsByType<Camera> со своим таймером от нуля — спайк 30–60 мс
    /// раз в секунду в одном кадре. Директоры фильтруют список под себя локально.
    /// Критерии базового списка общие: активна, Game, без RenderTexture, far ≥ 50
    /// (отсекает AtmosphereCamera меню и парковочную камеру Bootstrap по far).
    /// </summary>
    public static class GameplayCameraProvider
    {
        private static readonly List<Camera> Cache = new List<Camera>();
        private static float _nextRefreshAt;

        public static IReadOnlyList<Camera> GameCameras
        {
            get
            {
                RefreshIfNeeded();
                return Cache;
            }
        }

        public static void Invalidate() => _nextRefreshAt = 0f;

        private static void RefreshIfNeeded()
        {
            float now = Time.unscaledTime;
            // T-PERF65: троттлинг по времени независимо от пустоты кэша (иначе на безкамерном
            // сервере каждый вызов = Camera.allCameras).
            if (now < _nextRefreshAt) return;
            _nextRefreshAt = now + 1f;

            Cache.Clear();
            var all = Camera.allCameras;
            for (int i = 0; i < all.Length; i++)
            {
                var cam = all[i];
                if (cam == null || !cam.isActiveAndEnabled) continue;
                if (cam.cameraType != CameraType.Game) continue;
                if (cam.targetTexture != null) continue;
                if (cam.farClipPlane < 50f) continue;
                Cache.Add(cam);
            }
        }
    }
}
