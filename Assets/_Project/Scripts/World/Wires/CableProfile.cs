using UnityEngine;

namespace ProjectC.World.Wires
{
    /// <summary>
    /// Профиль одного класса тросов: сечение, провис, тесселяция, пучок и материал.
    /// Ассеты лежат в Assets/_Project/Data/World/Wires (T-WIRE01).
    /// </summary>
    [CreateAssetMenu(menuName = "ProjectC/Wires/Cable Profile", fileName = "CableProfile")]
    public sealed class CableProfile : ScriptableObject
    {
        [Header("Материал")]
        [Tooltip("Обязателен: материал шейдера ProjectC/CableRibbon.")]
        public Material BodyMaterial;

        [Header("Сечение")]
        [Min(0.002f)] public float Thickness = 0.035f;
        [Tooltip("Провис как доля длины пролёта: верёвка 0.06–0.10, кабель 0.03–0.05, провод 0.02–0.04.")]
        [Range(0f, 0.4f)] public float SagRatio = 0.05f;
        [Tooltip("Разброс провиса между отдельными тросами (±доля).")]
        [Range(0f, 0.8f)] public float SagJitter = 0.3f;

        [Header("Тесселяция")]
        [Tooltip("Сегментов на метр длины пролёта.")]
        [Min(0.05f)] public float SegmentsPerMeter = 0.4f;
        public int MinSegments = 4;
        public int MaxSegments = 48;

        [Header("Пучок")]
        [Tooltip("Сколько тросов прокладывать параллельно в одном пролёте.")]
        public int BundleCount = 1;
        [Tooltip("Радиус разброса пучка, метры.")]
        [Min(0f)] public float BundleSpread = 0f;
        [Tooltip("Скрутка пучка: витков на метр длины пролёта. Больше — сильнее закрутка и хаотичность, 0 = без скрутки.")]
        [Min(0f)] public float BundleTwist = 0f;

        [Header("Вид")]
        [Tooltip("Базовый оттенок, уходит в цвет вершин (вариативность бесплатно).")]
        public Color Tint = Color.white;
        [Range(0f, 0.6f)] public float TintVariation = 0.15f;
        [Tooltip("Отступ точки крепления от поверхности, метры.")]
        [Min(0f)] public float AnchorOffset = 0.03f;

        [Header("Электрика")]
        [Tooltip("По пролётам этого профиля бьют короткие разряды и слышен тихий треск. " +
                 "Для верёвок и такелажа выключено.")]
        public bool Sparks;
    }
}
