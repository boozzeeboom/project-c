// Project C: T-SOUND16 — без прыжка громкости при выходе из Play Mode.
using UnityEngine;

namespace ProjectC.Audio
{
    /// <summary>
    /// В редакторе при выходе из Play Mode Unity возвращает параметры микшера
    /// к значениям ассета (0 дБ), и ещё звучащие источники на последнем буфере
    /// прыгают вверх по громкости. Пауза слушателя до этой подмены глушит выход.
    /// </summary>
    internal static class AudioShutdownGuard
    {
        private static bool _subscribed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetListenerState()
        {
            // Без domain reload статика живёт между сессиями Play Mode: если прошлая
            // сессия закончилась паузой, новая стартует в тишине.
            if (AudioListener.pause) AudioListener.pause = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            if (_subscribed) return;
            _subscribed = true;
            Application.quitting += Silence;
        }

        private static void Silence()
        {
            // Сначала останавливаем рендер, потом обнуляем общую громкость:
            // так последний буфер не успевает прозвучать с восстановленными 0 дБ.
            AudioListener.pause = true;
            AudioListener.volume = 0f;
        }
    }
}
