// VeilFactoryWorldConfig.cs (T-VEIL01)
// Настройки процедурной раскладки заводов VEIL на террейне WorldScene_0_0.
// Ассет лежит в Resources и грузится спавнером лениво; если его нет — берутся
// дефолты из самого класса.

using UnityEngine;

namespace ProjectC.World.VeilFactory
{
    [CreateAssetMenu(menuName = "ProjectC/World/Veil Factory World Config",
        fileName = "VeilFactoryWorldConfig")]
    public sealed class VeilFactoryWorldConfig : ScriptableObject
    {
        /// <summary>
        /// Версия набора дефолтов. Меняйте при правке значений ниже: Sync
        /// перезальёт устаревший ассет новыми дефолтами.
        /// </summary>
        public const int CurrentConfigVersion = 7; // T-WATER04: minGroundY + прибрежный режим

        [HideInInspector] public int configVersion;

        [Header("Сид и раскладка")]
        [Tooltip("Один сид — одна и та же раскладка у всех клиентов.")]
        public int seed = 20261207;

        [Tooltip("Шаг грубого скана террейна, м. Низина ищется по сетке этого шага.")]
        [Range(400f, 4000f)] public float scanCellSize = 1000f;

        [Tooltip("Минимальная дистанция между заводами, м.")]
        [Min(1000f)] public float minSiteSpacing = 6000f;

        [Tooltip("Шанс, что подходящая низина станет заводом.")]
        [Range(0.05f, 1f)] public float siteChance = 0.6f;

        [Header("Низины")]
        [Tooltip("Выше этой высоты (Y мира) завод не ставим — только низменности.")]
        public float maxGroundY = 1150f;

        [Tooltip("T-WATER04: ниже этой высоты (м мира, authored) завод не ставим — выше моря с запасом.")]
        public float minGroundY = 650f;

        [Tooltip("T-WATER04: уровень моря, м мира (authored); для береговой пробы сканера.")]
        public float seaLevelY = 450f;

        [Tooltip("T-WATER04: режим прибрежного уступа — максимум соседей ниже minGroundY.")]
        public int maxDroppedNeighbours = 3;

        [Tooltip("T-WATER04: режим B — минимум соседей с подъёмом >= minBasinDepth.")]
        public int coastalMinRisingNeighbours = 3;

        [Tooltip("T-WATER04: режим прибрежного уступа включён (иначе только закрытые чаши).")]
        public bool enableCoastalBench = true;

        [Tooltip("T-WATER04: береговая проба сканера, м — во все стороны ещё суша.")]
        public float shoreProbeDistance = 200f;

        [Tooltip("Насколько дно низины ниже соседей по грубой сетке, м.")]
        [Min(10f)] public float minBasinDepth = 70f;

        [Tooltip("Какую долю minBasinDepth обязан дать даже худший из 8 соседей. " +
                 "1 = закрытая чаша со всех сторон, 0.45 = допустима одна открытая сторона.")]
        [Range(0f, 1f)] public float basinEdgeAllowance = 0.45f;

        [Tooltip("Максимальный уклон под пятном завода (перепад / диаметр).")]
        [Range(0.01f, 0.35f)] public float maxSlope = 0.16f;

        [Tooltip("Радиус пятна завода для проверки уклона и коллайдеров, м.")]
        [Min(10f)] public float siteRadius = 50f;

        [Tooltip("Насколько утопить плиту завода в грунт, м.")]
        public float sink = 0.55f;

        [Tooltip("Строить бетонный цоколь под пятном: закрывает рельеф, " +
                 "который иначе прорезал бы фасад на склоне. Материал — BasePad префаба.")]
        public bool foundationSkirt = true;

        [Header("Стриминг (LOD)")]
        [Tooltip("Ближе этого расстояния префаб грузится и ставится в мир.")]
        public float activationDistance = 1200f;

        [Tooltip("Дальше этого — уничтожается и выгружается из памяти.")]
        public float deactivationDistance = 1700f;

        [Tooltip("Сколько заводов одновременно может быть живо.")]
        [Min(1)] public int maxActive = 3;

        [Tooltip("Как часто пересчитываются дистанции, с.")]
        [Range(0.1f, 2f)] public float checkInterval = 0.5f;

        [Tooltip("Пауза перед Resources.UnloadUnusedAssets после последнего выгруза, с.")]
        [Range(5f, 120f)] public float unloadDelay = 30f;

        [Header("Префабы в Resources")]
        public string resourceFolder = "World/VeilFactories";

        public string[] prefabNames =
        {
            "VeilFactory_Mega_01",
            "VeilFactory_B_01",
            "VeilFactory_C_01",
            "VeilFactory_D_01",
        };

        [Header("Прочее")]
        [Tooltip("Тени от заводов. Выкл — принудительно глушим тени у инстанса.")]
        public bool castShadows = true;

        [Tooltip("Дальше этой дистанции дым труб не рисуется, м.")]
        [Min(50f)] public float smokeVisibleDistance = 900f;

        [Tooltip("Ближе этой дистанции дым включается снова (гистерезис), м.")]
        [Min(20f)] public float smokeResumeDistance = 780f;

        [Tooltip("Логировать скан и загрузки.")]
        public bool verbose;
    }
}
