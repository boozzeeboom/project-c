// CommTowerWorldConfig.cs (T-COMMT10)
// Настройки генеративной раскладки башен связи на возвышенностях террейна.
// Ассет лежит в Resources и грузится спавнером лениво; без ассета берутся
// дефолты из класса.

using UnityEngine;

namespace ProjectC.World.CommTowers
{
    [CreateAssetMenu(menuName = "ProjectC/World/Comm Tower World Config",
        fileName = "CommTowerWorldConfig")]
    public sealed class CommTowerWorldConfig : ScriptableObject
    {
        /// <summary>Версия дефолтов. Меняйте при правке значений ниже.</summary>
        public const int CurrentConfigVersion = 3; // T-WATER04: minPeakY выше моря

        [HideInInspector] public int configVersion;

        [Header("Сид и раскладка")]
        [Tooltip("Один сид — одна и та же раскладка у всех клиентов.")]
        public int seed = 20261207;

        [Tooltip("Шаг грубого скана террейна, м. Пик ищется по сетке этого шага.")]
        [Range(300f, 1600f)] public float scanCellSize = 500f;

        [Tooltip("Максимальное число башен в мире.")]
        [Range(1, 160)] public int maxTowers = 80;

        [Tooltip("Минимальная дистанция между башнями, м.")]
        [Min(600f)] public float minSiteSpacing = 1200f;

        [Tooltip("Шанс, что подходящий пик станет башней.")]
        [Range(0.05f, 1f)] public float siteChance = 0.95f;

        [Header("Возвышенности")]
        [Tooltip("Ниже этой высоты (Y мира) башню не ставим. T-WATER04: выше моря (было 350 — подводные «пики»).")]
        public float minPeakY = 650f;

        [Tooltip("Минимальное превышение пика над кольцом окружения, м.")]
        [Min(20f)] public float minProminence = 60f;

        [Tooltip("Радиус локального максимума, в ячейках скана.")]
        [Range(1, 4)] public int peakWindow = 2;

        [Tooltip("Радиус кольца проминенции, в ячейках скана.")]
        [Range(2, 6)] public int prominenceRadiusCells = 3;

        [Tooltip("Радиус пятна башни для проверки уклона и коллайдеров, м.")]
        [Min(12f)] public float siteRadius = 34f;

        [Tooltip("Максимальный уклон под пятном (перепад / диаметр).")]
        [Range(0.02f, 0.5f)] public float maxSlope = 0.30f;

        [Tooltip("Насколько утопить базу башни в грунт, м.")]
        public float sink = 1.4f;

        [Tooltip("Строить бетонный цоколь под пятном, чтобы рельеф не прорезал базу.")]
        public bool foundationSkirt = true;

        [Header("Префабы в Resources")]
        public string resourceFolder = "World/CommTowers";

        public string[] prefabNames =
        {
            "CTW_CommTower_01", "CTW_CommTower_02", "CTW_CommTower_03",
            "CTW_CommTower_04", "CTW_CommTower_05", "CTW_CommTower_06",
            "CTW_CommTower_07", "CTW_CommTower_08", "CTW_CommTower_09",
            "CTW_CommTower_10",
        };

        [Header("Прочее")]
        [Tooltip("Как часто пересчитываются дистанции ламп/звука, с.")]
        [Range(0.1f, 2f)] public float checkInterval = 0.5f;

        [Tooltip("Логировать скан и постановку башен.")]
        public bool verbose;

        /// <summary>
        /// Переносит ассет на актуальные дефолты после правки раскладки.
        /// Вызывается спавнером и editor-превью; в редакторе помечает ассет грязным.
        /// </summary>
        public void EnsureVersion()
        {
            if (configVersion == CurrentConfigVersion) return;
            configVersion = CurrentConfigVersion;
            scanCellSize = 500f;
            maxTowers = 80;
            minSiteSpacing = 1200f;
            siteChance = 0.95f;
            minPeakY = 650f; // T-WATER04
            minProminence = 60f;
            peakWindow = 2;
            prominenceRadiusCells = 3;
            siteRadius = 34f;
            maxSlope = 0.30f;
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(this);
#endif
        }
    }
}
