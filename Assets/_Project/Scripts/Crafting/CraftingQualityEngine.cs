// =====================================================================================
// CraftingQualityEngine.cs — генерация случайного качества, редкости и характеристик
// создаваемых на крафт-станциях предметов в зависимости от Интеллекта (INT) игрока.
// =====================================================================================
// Интеграция:
//   • Использует детерминированный генератор вариаций ProjectC.Items.Variation (ItemVariationGenerator)
//     и паттерн кузнеца (BlacksmithUpgradeEngine).
//   • Чем выше эффективный INT игрока (StatsServer.GetEffectiveStat(Intelligence)), тем выше:
//     1) шанс выковать более редкий тир (Необычный / Редкий / Эпический / Легендарный),
//     2) количество случайных аффиксов-модификаторов,
//     3) мультипликатор силы характеристик и итоговое качество (Quality 1..100%).
// =====================================================================================

using System;
using System.Collections.Generic;
using UnityEngine;
using ProjectC.Items;
using ProjectC.Items.Variation;
using ProjectC.Equipment;
using ProjectC.Quests;

namespace ProjectC.Crafting
{
    /// <summary>
    /// Сводка шансов редкости и бонусов мастерства при заданном значении Интеллекта (INT).
    /// Используется и сервером при ролле, и клиентским UI (CraftingWindow) для отображения прогноза.
    /// </summary>
    public struct CraftingIntQualityForecast
    {
        public float effectiveInt;
        public int intTier;
        public float speedBonusPercent;
        public float statPowerBonusPercent;
        public int minQuality;
        public int maxQuality;
        public int minAffixes;
        public int maxAffixes;
        public float chanceCommonPercent;
        public float chanceUncommonPercent;
        public float chanceRarePercent;
        public float chanceEpicPercent;
        public float chanceLegendaryPercent;
    }

    public static class CraftingQualityEngine
    {
        public static readonly string[] TierIds = { "common", "uncommon", "rare", "epic", "legendary" };
        public static readonly string[] TierNames = { "Обычный", "Необычный", "Редкий", "Эпический", "Легендарный" };
        public static readonly string[] TierColors = { "#B8C0CC", "#52C48A", "#4FA3FF", "#B36BFF", "#FFB020" };

        /// <summary>
        /// Вычислить прогноз влияния Интеллекта (INT) на скорость крафта, шансы редкости и качество предметов.
        /// </summary>
        public static CraftingIntQualityForecast CalculateForecast(float effectiveInt, int intTier = -1, float moduleSpeedBonus = 0f)
        {
            float clampedInt = Mathf.Max(1f, effectiveInt);
            if (intTier < 0)
                intTier = Mathf.Max(0, Mathf.FloorToInt((clampedInt - 10f) / 5f));

            float overBase = Mathf.Max(0f, clampedInt - 10f);
            float speedBonus = Mathf.Clamp(overBase * 0.01f, 0f, 1.0f) + Mathf.Max(0f, moduleSpeedBonus);
            float statPowerBonus = Mathf.Clamp(overBase * 0.015f, 0f, 1.20f);

            GetAdjustedTierWeights(clampedInt, out int wCommon, out int wUncommon, out int wRare, out int wEpic, out int wLegendary);
            float totalW = Mathf.Max(1f, wCommon + wUncommon + wRare + wEpic + wLegendary);

            int minAff = clampedInt >= 30f ? 2 : 1;
            int maxAff = clampedInt >= 50f ? 4 : (clampedInt >= 25f ? 3 : 2);

            int minQ = Mathf.Clamp(12 + Mathf.RoundToInt(overBase * 0.9f), 10, 78);
            int maxQ = Mathf.Clamp(45 + Mathf.RoundToInt(overBase * 1.4f), 45, 100);

            return new CraftingIntQualityForecast
            {
                effectiveInt = clampedInt,
                intTier = intTier,
                speedBonusPercent = speedBonus * 100f,
                statPowerBonusPercent = statPowerBonus * 100f,
                minQuality = minQ,
                maxQuality = maxQ,
                minAffixes = minAff,
                maxAffixes = maxAff + 2, // с учётом extraRolls редких тиров
                chanceCommonPercent = (wCommon / totalW) * 100f,
                chanceUncommonPercent = (wUncommon / totalW) * 100f,
                chanceRarePercent = (wRare / totalW) * 100f,
                chanceEpicPercent = (wEpic / totalW) * 100f,
                chanceLegendaryPercent = (wLegendary / totalW) * 100f
            };
        }

        /// <summary>
        /// Веса тиров редкости с учётом Интеллекта игрока.
        /// Чем выше INT, тем сильнее смещается распределение от Common к Uncommon/Rare/Epic/Legendary.
        /// </summary>
        public static void GetAdjustedTierWeights(
            float effectiveInt,
            out int wCommon,
            out int wUncommon,
            out int wRare,
            out int wEpic,
            out int wLegendary)
        {
            float over = Mathf.Max(0f, effectiveInt - 10f);
            wCommon    = Mathf.Max(8,  Mathf.RoundToInt(62f - over * 1.05f));
            wUncommon  = Mathf.Clamp(Mathf.RoundToInt(24f + over * 0.45f), 18, 42);
            wRare      = Mathf.Clamp(Mathf.RoundToInt(9f  + over * 0.55f), 8,  38);
            wEpic      = Mathf.Clamp(Mathf.RoundToInt(4f  + over * 0.38f), 3,  30);
            wLegendary = Mathf.Clamp(Mathf.RoundToInt(1f  + over * 0.25f), 1,  22);
        }

        /// <summary>
        /// Сгенерировать случайный экземпляр создаваемого предмета с учётом INT мастера.
        /// Возвращает полный ItemVariationResult (с редкостью, качеством, модификаторами и итоговыми статами).
        /// </summary>
        public static ItemVariationResult GenerateCraftedItemResult(
            ItemData item,
            int itemId,
            float effectiveInt,
            long seed)
        {
            ItemVariationBaseStats baseStats = ItemVariationProfileFactory.CaptureBaseStats(item);
            if (baseStats.price <= 0)
                baseStats.price = ItemVariationProfileFactory.EstimateBasePrice(item);
            if (baseStats.weightMilli <= 0)
                baseStats.weightMilli = Mathf.Max(50, Mathf.RoundToInt((item != null ? item.weightKg : 0.1f) * 1000f));
            if (baseStats.durability <= 0)
                baseStats.durability = item is WeaponItemData || item is ClothingItemData ? 40 : 25;

            var profile = BuildCraftingVariationProfile(item, itemId, effectiveInt, baseStats);
            int luckBps = Mathf.Clamp(Mathf.RoundToInt(Mathf.Max(0f, effectiveInt - 10f) * 250f), 0, 25000);

            if (!ItemVariationGenerator.TryRoll(profile, baseStats, seed, out var result, out _, luckBps))
            {
                result = new ItemVariationResult
                {
                    schemaVersion = ItemVariationProfile.CurrentSchemaVersion,
                    profileId = profile.profileId,
                    baseItemId = itemId,
                    baseItemName = profile.baseItemName,
                    seed = seed,
                    luckBps = luckBps,
                    tierIndex = 0,
                    tierId = "common",
                    tierName = "Обычный",
                    tierColorHex = "#B8C0CC",
                    baseStats = baseStats,
                    finalStats = baseStats
                };
            }

            ApplyCraftMasteryBoosts(item, result.tierIndex, effectiveInt, baseStats, ref result.finalStats, out int finalPrice, out int quality);

            string baseCleanName = item != null && !string.IsNullOrEmpty(item.itemName) ? item.itemName : $"Item #{itemId}";
            int tIdx = Mathf.Clamp(result.tierIndex, 0, TierNames.Length - 1);
            string rarityName = TierNames[tIdx];
            string rarityColor = TierColors[tIdx];

            result.baseItemId = itemId;
            result.baseItemName = baseCleanName;
            result.tierIndex = tIdx;
            result.tierId = TierIds[tIdx];
            result.tierName = rarityName;
            result.tierColorHex = rarityColor;
            result.quality = Mathf.Max(result.quality, quality);
            result.finalPrice = finalPrice;
            result.finalStats.price = finalPrice;

            // Формируем выразительное имя созданного предмета с редкостью и качеством
            string affixPart = ExtractAffixSummary(profile, result);
            if (!string.IsNullOrEmpty(affixPart))
                result.displayName = $"{baseCleanName} [{rarityName} • {affixPart} • Кач. {result.quality}%]";
            else
                result.displayName = $"{baseCleanName} [{rarityName} • Кач. {result.quality}%]";

            return result;
        }

        private static string ExtractAffixSummary(ItemVariationProfile profile, ItemVariationResult result)
        {
            if (profile == null || profile.modifiers == null || result == null || result.rolls == null || result.rolls.Count == 0)
                return "";
            var names = new List<string>();
            for (int i = 0; i < result.rolls.Count; i++)
            {
                int mIdx = result.rolls[i].modifierIndex;
                if (mIdx < 0 || mIdx >= profile.modifiers.Count) continue;
                string aName = profile.modifiers[mIdx]?.affixName;
                if (!string.IsNullOrEmpty(aName) && !names.Contains(aName))
                {
                    names.Add(aName);
                    if (names.Count >= 2) break;
                }
            }
            return names.Count > 0 ? string.Join(", ", names) : "";
        }

        private static ItemVariationProfile BuildCraftingVariationProfile(
            ItemData item,
            int itemId,
            float effectiveInt,
            ItemVariationBaseStats baseStats)
        {
            GetAdjustedTierWeights(effectiveInt, out int wCommon, out int wUncommon, out int wRare, out int wEpic, out int wLegendary);
            float overInt = Mathf.Max(0f, effectiveInt - 10f);
            int intScaleBps = Mathf.Clamp(Mathf.RoundToInt(overInt * 120f), 0, 8000);
            int intQualityBonus = Mathf.Clamp(Mathf.RoundToInt(overInt * 0.6f), 0, 25);

            int minRolls = effectiveInt >= 30f ? 2 : 1;
            int maxRolls = effectiveInt >= 50f ? 4 : (effectiveInt >= 25f ? 3 : 2);

            var profile = new ItemVariationProfile
            {
                schemaVersion = ItemVariationProfile.CurrentSchemaVersion,
                profileId = $"craft_var_{itemId}",
                displayName = item != null ? item.itemName : $"Item #{itemId}",
                baseItemId = itemId,
                baseItemName = item != null ? item.itemName : $"Item #{itemId}",
                seedSalt = (itemId * 613) ^ 0x5F3759DF,
                nameStyle = ItemVariationNameStyle.BaseWithAffixList,
                minRolls = minRolls,
                maxRolls = maxRolls,
                baseStats = baseStats,
                tiers = new List<ItemVariationTier>
                {
                    new ItemVariationTier
                    {
                        tierId = "common",
                        displayName = "Обычный",
                        colorHex = "#B8C0CC",
                        weight = wCommon,
                        extraRolls = 0,
                        valueMultiplierBps = 10000 + intScaleBps / 2,
                        priceMultiplierBps = 10000 + intScaleBps / 3,
                        qualityBase = Mathf.Clamp(15 + intQualityBonus, 10, 60)
                    },
                    new ItemVariationTier
                    {
                        tierId = "uncommon",
                        displayName = "Необычный",
                        colorHex = "#52C48A",
                        weight = wUncommon,
                        extraRolls = 1,
                        valueMultiplierBps = 11500 + intScaleBps,
                        priceMultiplierBps = 13000 + intScaleBps / 2,
                        qualityBase = Mathf.Clamp(35 + intQualityBonus, 25, 78)
                    },
                    new ItemVariationTier
                    {
                        tierId = "rare",
                        displayName = "Редкий",
                        colorHex = "#4FA3FF",
                        weight = wRare,
                        extraRolls = 1,
                        valueMultiplierBps = 13500 + intScaleBps,
                        priceMultiplierBps = 17000 + intScaleBps,
                        qualityBase = Mathf.Clamp(58 + intQualityBonus, 45, 88)
                    },
                    new ItemVariationTier
                    {
                        tierId = "epic",
                        displayName = "Эпический",
                        colorHex = "#B36BFF",
                        weight = wEpic,
                        extraRolls = 2,
                        valueMultiplierBps = 16000 + intScaleBps,
                        priceMultiplierBps = 23000 + intScaleBps,
                        qualityBase = Mathf.Clamp(76 + intQualityBonus, 65, 95)
                    },
                    new ItemVariationTier
                    {
                        tierId = "legendary",
                        displayName = "Легендарный",
                        colorHex = "#FFB020",
                        weight = wLegendary,
                        extraRolls = 3,
                        valueMultiplierBps = 19500 + intScaleBps,
                        priceMultiplierBps = 31000 + intScaleBps,
                        qualityBase = Mathf.Clamp(90 + intQualityBonus / 2, 85, 99)
                    }
                },
                modifiers = BuildCraftingModifiers(item)
            };

            return profile;
        }

        private static List<ItemVariationModifier> BuildCraftingModifiers(ItemData item)
        {
            var list = new List<ItemVariationModifier>
            {
                new ItemVariationModifier
                {
                    affixId = "craft_durability",
                    affixName = "Надёжный",
                    isSuffix = false,
                    stat = ItemStatId.Durability,
                    flatMin = 10,
                    flatMax = 35,
                    weight = 110,
                    unique = true
                },
                new ItemVariationModifier
                {
                    affixId = "craft_light",
                    affixName = "Облегчённый",
                    isSuffix = true,
                    stat = ItemStatId.Weight,
                    percentMinBps = -2200,
                    percentMaxBps = -800,
                    weight = 95,
                    unique = true
                },
                new ItemVariationModifier
                {
                    affixId = "craft_value",
                    affixName = "Мастерский",
                    isSuffix = false,
                    stat = ItemStatId.Price,
                    percentMinBps = 1000,
                    percentMaxBps = 3000,
                    weight = 90,
                    unique = true
                },
                new ItemVariationModifier
                {
                    affixId = "craft_int",
                    affixName = "Резонансный",
                    isSuffix = false,
                    stat = ItemStatId.IntelligenceBonus,
                    flatMin = 150,
                    flatMax = 550,
                    weight = 95,
                    unique = true
                },
                new ItemVariationModifier
                {
                    affixId = "craft_str",
                    affixName = "Силовой",
                    isSuffix = false,
                    stat = ItemStatId.StrengthBonus,
                    flatMin = 150,
                    flatMax = 550,
                    weight = 90,
                    unique = true
                },
                new ItemVariationModifier
                {
                    affixId = "craft_dex",
                    affixName = "Сбалансированный",
                    isSuffix = false,
                    stat = ItemStatId.DexterityBonus,
                    flatMin = 150,
                    flatMax = 550,
                    weight = 90,
                    unique = true
                }
            };

            if (item is WeaponItemData)
            {
                list.Add(new ItemVariationModifier
                {
                    affixId = "craft_wpn_dmg",
                    affixName = "Закалённый",
                    isSuffix = false,
                    stat = ItemStatId.Damage,
                    flatMin = 1,
                    flatMax = 5,
                    percentMinBps = 1000,
                    percentMaxBps = 3000,
                    weight = 160,
                    unique = true
                });
                list.Add(new ItemVariationModifier
                {
                    affixId = "craft_wpn_crit",
                    affixName = "Калиброванный",
                    isSuffix = false,
                    stat = ItemStatId.CritChance,
                    flatMin = 2,
                    flatMax = 8,
                    weight = 140,
                    unique = true
                });
                list.Add(new ItemVariationModifier
                {
                    affixId = "craft_wpn_range",
                    affixName = "Дальнобойный",
                    isSuffix = true,
                    stat = ItemStatId.Range,
                    percentMinBps = 800,
                    percentMaxBps = 2200,
                    weight = 100,
                    minTierIndex = 1,
                    unique = true
                });
            }
            else if (item is ClothingItemData)
            {
                list.Add(new ItemVariationModifier
                {
                    affixId = "craft_arm_def",
                    affixName = "Бронированный",
                    isSuffix = false,
                    stat = ItemStatId.Armor,
                    flatMin = 1,
                    flatMax = 6,
                    percentMinBps = 1000,
                    percentMaxBps = 2500,
                    weight = 160,
                    unique = true
                });
                list.Add(new ItemVariationModifier
                {
                    affixId = "craft_arm_speed",
                    affixName = "Стремительный",
                    isSuffix = true,
                    stat = ItemStatId.MoveSpeed,
                    flatMin = 2,
                    flatMax = 8,
                    weight = 115,
                    minTierIndex = 1,
                    unique = true
                });
            }

            return list;
        }

        private static void ApplyCraftMasteryBoosts(
            ItemData item,
            int rarityTierIndex,
            float effectiveInt,
            ItemVariationBaseStats baseStats,
            ref ItemVariationBaseStats finalStats,
            out int finalPrice,
            out int quality)
        {
            int r = Mathf.Clamp(rarityTierIndex, 0, 4); // 0=Common..4=Legendary
            float overInt = Mathf.Max(0f, effectiveInt - 10f);
            int intBonusStep = Mathf.FloorToInt(overInt / 8f); // +1 ступень каждые 8 ед. INT сверх 10

            // Прочность всегда растёт от редкости и INT
            int durGain = 8 + r * 14 + intBonusStep * 5;
            finalStats.durability = Mathf.Max(finalStats.durability, baseStats.durability + durGain);

            // Оружие: гарантированный рост урона и крита от редкости и INT
            if (item is WeaponItemData || baseStats.damage > 0)
            {
                int dmgGain = Mathf.Max(1, r * 2 + intBonusStep);
                finalStats.damage = Mathf.Max(finalStats.damage, baseStats.damage + dmgGain);
                int critGain = r * 2 + Mathf.FloorToInt(overInt / 10f);
                finalStats.critChance = Mathf.Max(finalStats.critChance, baseStats.critChance + critGain);
            }

            // Одежда и броня: гарантированный рост защиты и статов
            if (item is ClothingItemData || baseStats.armor > 0)
            {
                int armorGain = Mathf.Max(1, r * 2 + intBonusStep);
                finalStats.armor = Mathf.Max(finalStats.armor, baseStats.armor + armorGain);
            }

            // Бонус профильных характеристик (в milli-единицах: 1000 = +1.0)
            int statBoostMilli = (r + 1) * 120 + Mathf.RoundToInt(overInt * 12f);
            if (item is ClothingItemData || item is ModuleItemData)
            {
                finalStats.intelligenceMilli = Mathf.Max(finalStats.intelligenceMilli, baseStats.intelligenceMilli + statBoostMilli);
                if (r >= 1)
                    finalStats.strengthMilli = Mathf.Max(finalStats.strengthMilli, baseStats.strengthMilli + statBoostMilli / 2);
                if (r >= 2)
                    finalStats.dexterityMilli = Mathf.Max(finalStats.dexterityMilli, baseStats.dexterityMilli + statBoostMilli / 2);
            }
            else if (item is WeaponItemData && r >= 1)
            {
                finalStats.strengthMilli = Mathf.Max(finalStats.strengthMilli, baseStats.strengthMilli + statBoostMilli / 2);
                finalStats.dexterityMilli = Mathf.Max(finalStats.dexterityMilli, baseStats.dexterityMilli + statBoostMilli / 2);
            }

            float priceFactor = 1.10f + r * 0.35f + Mathf.Clamp(overInt * 0.01f, 0f, 0.50f);
            finalPrice = Mathf.Max(baseStats.price + 10 * (r + 1), Mathf.RoundToInt(baseStats.price * priceFactor));
            quality = Mathf.Clamp(18 + r * 18 + Mathf.RoundToInt(overInt * 0.7f), 10, 100);
        }

        /// <summary>
        /// Сформировать строку итоговых характеристик созданного предмета для UI и тоста.
        /// </summary>
        public static string BuildCraftStatsSummary(ItemVariationResult result)
        {
            if (result == null) return "";
            string diff = BlacksmithUpgradeEngine.BuildUpgradeDiffSummary(result.baseStats, result.finalStats);
            string header = $"Редкость: {result.tierName} • Качество: {result.quality}%";
            return string.IsNullOrEmpty(diff) ? header : $"{header}  |  {diff}";
        }
    }
}
