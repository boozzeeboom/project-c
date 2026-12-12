// T-UI22 S1: единый провайдер reduced-motion для всего UI.
//
// Источник правды — SettingsManager.ReduceMotion (тумблер уже есть в EscMenu →
// «Геймплей», ui.esc_menu.label.reduce_motion; раньше он кормил только камеру и ветер,
// а UI жил на отдельном мёртвом ключе CnMotion, который никто не выставлял).
// Этот класс — мост: читает SettingsManager и зеркалит значение в исторический
// PlayerPrefs-ключ CN, чтобы существующие читатели ключа (CnMotion, Dialog, Market,
// Repair) заработали без переписывания каждого окна.
using ProjectC.Core;
using UnityEngine;

namespace ProjectC.UI
{
    /// <summary>Reduced-motion для UI: один флаг на все окна, тосты и анимации.</summary>
    public static class UiMotion
    {
        // Исторический ключ CnMotion (CnMotion.cs) — зеркалится сюда из SettingsManager.
        private const string CnReducedMotionKey = "ProjectC.CloudyNavigator.ReducedMotion";

        static UiMotion()
        {
            SettingsManager.OnReduceMotionChanged += Mirror;
        }

        /// <summary>Уменьшенное движение включено (EscMenu → Геймплей → «Уменьшенное движение»).</summary>
        public static bool Reduced
        {
            get
            {
                bool value = SettingsManager.ReduceMotion;

                // Зеркало для потребителей, читающих старый ключ напрямую (CnMotion и др.):
                // подтягиваем при рассинхроне И при отсутствии ключа (дефолт GetInt тут нельзя —
                // он маскирует отсутствующий ключ под нужное значение, зеркало не пишется).
                int wanted = value ? 1 : 0;
                if (!PlayerPrefs.HasKey(CnReducedMotionKey) || PlayerPrefs.GetInt(CnReducedMotionKey, wanted) != wanted)
                    PlayerPrefs.SetInt(CnReducedMotionKey, wanted);

                return value;
            }
        }

        /// <summary>Выставить флаг (тот же путь, что тумблер EscMenu).</summary>
        public static void SetReduced(bool value)
        {
            SettingsManager.SetReduceMotion(value);
        }

        private static void Mirror(bool value)
        {
            PlayerPrefs.SetInt(CnReducedMotionKey, value ? 1 : 0);
        }
    }
}
