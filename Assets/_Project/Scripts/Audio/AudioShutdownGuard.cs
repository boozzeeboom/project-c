// Project C: T-SOUND16 — без прыжка громкости при выходе из Play Mode.
using UnityEngine;

namespace ProjectC.Audio
{
    /// <summary>
    /// В редакторе при выходе из Play Mode Unity возвращает параметры микшера
    /// к значениям ассета (0 дБ), а громкость и паузу слушателя — к значениям сцены.
    /// Ещё звучащие источники на последнем буфере прыгают вверх по громкости.
    ///
    /// Одной паузы мало: teardown снимает её раньше, чем останавливается звуковой
    /// поток. Поэтому при выходе мы ещё и останавливаем все источники — тогда
    /// восстановленный 0 дБ нечего усиливать, и хвост реверберации не слышен.
    /// В редакторе это ловится на ExitingPlayMode, до teardown; в билде — на quitting.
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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void ClearStalePause()
        {
            // Вторая страховка на случай, если SubsystemRegistration не выполнился
            // (Enter Play Mode Options без перезагрузки домена).
            if (AudioListener.pause) AudioListener.pause = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            if (_subscribed) return;
            _subscribed = true;
            Application.quitting += Silence;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
#endif
        }

#if UNITY_EDITOR
        private static void OnPlayModeStateChanged(UnityEditor.PlayModeStateChange state)
        {
            // ExitingPlayMode приходит до уничтожения объектов и до возврата
            // громкостей микшера и слушателя к значениям ассета и сцены.
            if (state == UnityEditor.PlayModeStateChange.ExitingPlayMode) Silence();
        }
#endif

        private static void Silence()
        {
            AudioListener.pause = true;
            AudioListener.volume = 0f;

            // Главное: прекратить подачу данных в микшер. Иначе восстановленные
            // 0 дБ каналов усиливают уже отправленный хвост.
            AudioSource[] sources = Object.FindObjectsByType<AudioSource>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < sources.Length; i++)
            {
                if (sources[i] != null) sources[i].Stop();
            }
        }
    }
}
