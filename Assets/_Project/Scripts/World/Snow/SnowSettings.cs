using UnityEngine;

namespace ProjectC.World.Snow
{
    /// <summary>
    /// Настройки процедурного снега. Ассет лежит в Resources/ProjectC/Snow,
    /// чтобы клиент мог подхватить его без правок сцен.
    /// </summary>
    [CreateAssetMenu(fileName = "SnowSettings", menuName = "ProjectC/Snow/Snow Settings")]
    public sealed class SnowSettings : ScriptableObject
    {
        [Header("Мастер")]
        [Tooltip("Главный выключатель. Выкл — контроллер не создаётся, проход не ставится.")]
        public bool enabled = true;

        [Tooltip("Автоматически создавать рантайм-контроллер при старте игры.")]
        public bool autoBootstrap = true;

        [Header("Температура -> снег")]
        [Tooltip("Температура, при которой снег начинает накапливаться. При плюсовой температуре снега нет.")]
        public float freezePointC = 0f;

        [Tooltip("Насколько ниже нуля должна упасть температура, чтобы покрытие стало максимальным.")]
        [Min(0.1f)] public float fullCoverageSpanC = 10f;

        [Tooltip("Максимальное покрытие поверхностей (0..1). Не 1, чтобы снег не был абсолютно плоским.")]
        [Range(0f, 1f)] public float maxCoverage = 0.9f;

        [Tooltip("Сколько секунд снег накапливается от нуля до максимума.")]
        [Min(0.1f)] public float accumulationSeconds = 90f;

        [Tooltip("Сколько секунд снег тает от максимума до нуля при плюсовой температуре.")]
        [Min(0.1f)] public float meltSeconds = 45f;

        [Tooltip("Влияние календарного месяца: зима удерживает снег дольше, лето — меньше. 0 = только температура.")]
        [Range(0f, 1f)] public float calendarInfluence = 0.25f;

        [Header("Перекрытия (крыши, навесы)")]
        [Tooltip("Не давать снегу ложиться под крышами и навесами. Высотная карта строится по коллайдерам.")]
        public bool occlusionEnabled = true;

        [Tooltip("Разрешение карты перекрытий. 128 при окне 640 м — примерно 5 м на ячейку.")]
        [Range(32, 256)] public int occlusionResolution = 128;

        [Tooltip("Размер окна карты перекрытий вокруг камеры, метры.")]
        [Range(100f, 2000f)] public float occlusionWindowMeters = 640f;

        [Tooltip("Перестроение карты при смещении камеры на столько метров.")]
        [Range(10f, 400f)] public float occlusionMoveThresholdMeters = 80f;

        [Tooltip("Бюджет raycast-проб на кадр, мс. Карта строится постепенно, без пика в одном кадре.")]
        [Range(0.1f, 8f)] public float occlusionRayBudgetMs = 1f;

        [Tooltip("Порог высоты перекрытия над поверхностью, метры.")]
        [Range(0.2f, 5f)] public float occlusionBias = 1f;

        [Tooltip("Сила окклюзии: 1 — под перекрытием снега нет, 0 — окклюзия не влияет.")]
        [Range(0f, 1f)] public float occlusionStrength = 1f;

        [Tooltip("Считать рельеф террейна перекрытием (пещеры, террасы).")]
        public bool occlusionIncludeTerrain = true;

        [Header("Поверхность")]
        [Tooltip("Порог нормали Y, с которого снег ложится при нулевом покрытии (1 = строго горизонтально).")]
        [Range(0.2f, 1f)] public float flatThreshold = 0.88f;

        [Tooltip("Порог нормали Y при полном покрытии. Ниже — снег залезает на более крутые склоны и стены.")]
        [Range(0.2f, 1f)] public float steepThreshold = 0.45f;

        [Tooltip("Мягкость края снега. Больше — более размытая граница.")]
        [Range(0.001f, 0.4f)] public float edgeSoftness = 0.12f;

        [Tooltip("Сила процедурных сугробов/пятен. 0 = ровное покрытие.")]
        [Range(0f, 1f)] public float driftStrength = 0.7f;

        [Tooltip("Масштаб пятен сугробов в мировом пространстве (1/м).")]
        [Min(0.0001f)] public float driftScale = 0.08f;

        [Tooltip("Влияние направления ветра на форму сугробов.")]
        [Range(0f, 1f)] public float windInfluence = 0.35f;

        [Tooltip("Слабый блеск крупинок снега на близких поверхностях.")]
        [Range(0f, 1f)] public float sparkleStrength = 0.15f;

        [Tooltip("Насколько сильно снег перекрывает исходный цвет поверхности.")]
        [Range(0f, 1f)] public float blendStrength = 0.92f;

        [Tooltip("Дальность, после которой снег плавно гаснет, чтобы не мерцал на горизонте.")]
        [Min(10f)] public float maxDistance = 900f;

        [ColorUsage(false, false)] public Color snowColor = new Color(0.91f, 0.94f, 0.98f, 1f);

        [ColorUsage(false, false)] public Color shadowTint = new Color(0.72f, 0.80f, 0.93f, 1f);

        [Header("Обновление")]
        [Tooltip("Частота обновления глобальных параметров шейдера (Гц). Накопление считается каждый кадр.")]
        [Range(1f, 30f)] public float updateHz = 10f;

        [Header("Отладка")]
        [Tooltip("Ручное покрытие поверх температуры — только для проверки визуала.")]
        public bool debugOverrideCoverage;

        [Range(0f, 1f)] public float debugCoverage;

        public static SnowSettings CreateRuntimeDefault()
        {
            var settings = CreateInstance<SnowSettings>();
            settings.name = "SnowSettings (runtime default)";
            settings.hideFlags = HideFlags.DontSave;
            return settings;
        }
    }
}
