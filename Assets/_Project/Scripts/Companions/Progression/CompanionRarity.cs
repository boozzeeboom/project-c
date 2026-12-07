using UnityEngine;

namespace ProjectC.Companions
{
    /// <summary>
    /// T-COMP03: тиры редкости компаньонов. Порядок совпадает с CraftingQualityEngine
    /// (Common..Legendary), чтобы UI/тосты/крафт использовали одну шкалу.
    /// </summary>
    public enum CompanionRarity : byte
    {
        Common = 0,
        Uncommon = 1,
        Rare = 2,
        Epic = 3,
        Legendary = 4,
    }

    public static class CompanionRarityInfo
    {
        public static readonly string[] Names =
        {
            "Обычный", "Необычный", "Редкий", "Эпический", "Легендарный",
        };

        public static readonly string[] TierIds =
        {
            "common", "uncommon", "rare", "epic", "legendary",
        };

        public static readonly string[] Colors =
        {
            "#B8C0CC", "#52C48A", "#4FA3FF", "#B36BFF", "#FFB020",
        };

        public static CompanionRarity Clamp(int tierIndex)
        {
            if (tierIndex <= 0) return CompanionRarity.Common;
            if (tierIndex >= 4) return CompanionRarity.Legendary;
            return (CompanionRarity)tierIndex;
        }

        public static string GetName(CompanionRarity rarity)
        {
            int i = Mathf.Clamp((int)rarity, 0, Names.Length - 1);
            return Names[i];
        }

        public static string GetTierId(CompanionRarity rarity)
        {
            int i = Mathf.Clamp((int)rarity, 0, TierIds.Length - 1);
            return TierIds[i];
        }

        public static string GetColorHex(CompanionRarity rarity)
        {
            int i = Mathf.Clamp((int)rarity, 0, Colors.Length - 1);
            return Colors[i];
        }

        public static Color GetColor(CompanionRarity rarity)
        {
            return ColorUtility.TryParseHtmlString(GetColorHex(rarity), out var c)
                ? c
                : Color.white;
        }
    }
}
