using System;
using UnityEngine;

namespace ProjectC.Companions
{
    [Serializable]
    public struct CompanionStatWeight
    {
        public CompanionStatId stat;
        [Min(1)] public int weight;
    }

    /// <summary>
    /// T-COMP03: архетип компаньона. 20 базовых архетипов (10 летающих, 10 наземных)
    /// задают роль, визуал, тир рецепта и профиль характеристик. Конкретный
    /// скрафченный компаньон получает случайную редкость, качество, набор бонусов
    /// и окрас от CompanionVariationGenerator.
    /// </summary>
    [CreateAssetMenu(fileName = "CompanionArchetype_", menuName = "Project C/Companions/Archetype", order = 30)]
    public class CompanionArchetype : ScriptableObject
    {
        [Header("Identity")]
        [Tooltip("Стабильный ключ (Comp_Fly_01 и т.п.). Используется в сейвах и сетевом DTO.")]
        public string archetypeKey;
        public string displayName;
        [TextArea(2, 5)] public string description;
        public CompanionKind kind;
        [Tooltip("Порядок в каталоге/UI.")]
        public int sortOrder;

        [Header("Content")]
        [Tooltip("Предмет-компаньон и его префаб. Базовый образец, от которого считается вариация.")]
        public CompanionItemData companionItem;
        [Tooltip("Цвета-основа; вариация сдвигает оттенок и масштаб.")]
        public Color hullColor = new Color(0.62f, 0.66f, 0.72f, 1f);
        public Color accentColor = new Color(0.95f, 0.42f, 0.08f, 1f);
        public Color glowColor = new Color(0.25f, 1.35f, 2.4f, 1f);

        [Header("Crafting")]
        [Tooltip("Тир рецепта 1..5. Он же гарантированный минимум редкости крафта.")]
        [Range(1, 5)] public int recipeTier = 1;
        [Tooltip("Базовое время крафта (сек); станция умножает на свой craftSpeedMultiplier.")]
        [Min(1f)] public float craftSeconds = 24f;
        [Tooltip("Требуемый тир Интеллекта для рецепта.")]
        [Min(0)] public int requiredIntelligenceTier;

        [Header("Stat Profile")]
        [Tooltip("Веса выбора характеристик. Первые две (по весу) гарантируются в ролле.")]
        public CompanionStatWeight[] statWeights = Array.Empty<CompanionStatWeight>();

        public CompanionItemData Item => companionItem;
        public int TierIndex => Mathf.Clamp(recipeTier - 1, 0, 4);

        public int GetWeight(CompanionStatId stat)
        {
            if (statWeights == null) return 0;
            for (int i = 0; i < statWeights.Length; i++)
                if (statWeights[i].stat == stat)
                    return Mathf.Max(0, statWeights[i].weight);
            return 0;
        }

        public void GetSignatureStats(out CompanionStatId first, out CompanionStatId second)
        {
            first = CompanionStatId.MaxHealth;
            second = CompanionStatId.MoveSpeed;
            if (statWeights == null || statWeights.Length == 0) return;

            int best = -1, best2 = -1;
            for (int i = 0; i < statWeights.Length; i++)
            {
                int w = statWeights[i].weight;
                if (w <= 0) continue;
                if (best < 0 || w > statWeights[best].weight)
                {
                    best2 = best;
                    best = i;
                }
                else if (best2 < 0 || w > statWeights[best2].weight)
                {
                    best2 = i;
                }
            }
            if (best >= 0) first = statWeights[best].stat;
            if (best2 >= 0) second = statWeights[best2].stat;
        }
    }
}
