using System.Collections.Generic;
using ProjectC.Items.Variation;
using UnityEngine;

namespace ProjectC.Companions
{
    [System.Serializable]
    public struct CompanionStatRoll
    {
        public CompanionStatId stat;
        public int value;
    }

    /// <summary>
    /// T-COMP03: результат ролла конкретного компаньона. seed + архетип + INT
    /// дают воспроизводимый результат (сервер и клиент считают одинаково).
    /// </summary>
    public sealed class CompanionVariationResult
    {
        public string archetypeKey;
        public int itemId;
        public CompanionRarity rarity;
        public int quality;
        public long seed;
        public string displayName;
        public CompanionBonusSet bonuses;
        public List<CompanionStatRoll> rolls = new List<CompanionStatRoll>();

        // Внешний вид и звук — уникальны для каждого инстанса.
        public int hueShiftDeg;
        public int accentHueShiftDeg;
        public int scaleBps = 10000;
        public int glowBps = 10000;
        public int paintVariant;
        public int audioPitchBps = 10000;
    }

    /// <summary>
    /// T-COMP03: генератор вариаций компаньона по материалу-редкости и характеристикам.
    ///
    /// Логика:
    ///   1) редкость роллится весами, зависящими от тира рецепта и INT игрока;
    ///   2) качество 20..100 зависит от редкости, INT и удачи;
    ///   3) 2..6 бонусов: два «подписных» стата архетипа гарантированы, остальные — по весам;
    ///   4) значения растут с редкостью и качеством;
    ///   5) внешний вид (оттенок, масштаб, свечение, окрас, питч звука) уникален по seed.
    /// </summary>
    public static class CompanionVariationGenerator
    {
        private static readonly int[][] BaseWeights =
        {
            new[] { 62, 24, 9, 4, 1 },
            new[] { 0, 50, 30, 15, 5 },
            new[] { 0, 0, 52, 32, 16 },
            new[] { 0, 0, 0, 58, 42 },
            new[] { 0, 0, 0, 0, 100 },
        };

        private static readonly string[] CommonEpithets =
        { "Серийный", "Рабочий", "Полевой", "Резервный", "Учебный", "Патрульный" };
        private static readonly string[] UncommonEpithets =
        { "Отлаженный", "Манёвренный", "Усиленный", "Точный", "Сторожевой", "Складской" };
        private static readonly string[] RareEpithets =
        { "Резонансный", "Штурмовой", "Дальний", "Холодный", "Штормовой", "Калиброванный" };
        private static readonly string[] EpicEpithets =
        { "Хрустальный", "Гравитационный", "Неутомимый", "Пиковый", "Аварийный", "Мерцающий" };
        private static readonly string[] LegendaryEpithets =
        { "Абсолютный", "Легендарный", "Небесный", "Первый", "Совершенный", "Звёздный" };

        public static CompanionVariationResult Roll(
            CompanionArchetype archetype,
            long seed,
            float effectiveInt,
            int itemId = 0)
        {
            var result = new CompanionVariationResult
            {
                archetypeKey = archetype != null ? archetype.archetypeKey : "",
                itemId = itemId,
                seed = seed,
            };

            ulong mixedSeed = VariationSeed.Derive(seed,
                archetype != null ? archetype.archetypeKey : "companion", 0x434F4D50);
            var rng = new DeterministicRandom(mixedSeed);

            int minTier = archetype != null ? archetype.TierIndex : 0;
            result.rarity = RollRarity(minTier, effectiveInt, ref rng);
            int tier = (int)result.rarity;

            int intId = Mathf.Max(0, Mathf.FloorToInt((Mathf.Max(1f, effectiveInt) - 10f) * 0.5f));
            result.quality = Mathf.Clamp(
                24 + tier * 14 + Mathf.Min(18, intId) + rng.NextIntInclusive(0, 10),
                20, 100);

            int rollCount = Mathf.Clamp(2 + tier + (result.quality >= 72 ? 1 : 0) + (effectiveInt >= 30f ? 1 : 0), 2, 6);
            result.rolls = RollStats(archetype, tier, result.quality, rollCount, ref rng);

            result.bonuses = new CompanionBonusSet();
            for (int i = 0; i < result.rolls.Count; i++)
                result.bonuses.Add(result.rolls[i].stat, result.rolls[i].value);

            result.hueShiftDeg = rng.NextIntInclusive(-48, 48);
            result.accentHueShiftDeg = rng.NextIntInclusive(-38, 38);
            result.scaleBps = rng.NextIntInclusive(9200, 11100);
            result.glowBps = rng.NextIntInclusive(7600, 14400);
            result.paintVariant = rng.NextInt(0, 8);
            result.audioPitchBps = rng.NextIntInclusive(9300, 10900);

            string epithet = PickEpithet(result.rarity, ref rng);
            string baseName = archetype != null && !string.IsNullOrEmpty(archetype.displayName)
                ? archetype.displayName
                : "Компаньон";
            result.displayName =
                $"{baseName} · {epithet} [{CompanionRarityInfo.GetName(result.rarity)} • Кач. {result.quality}%]";

            return result;
        }

        private static CompanionRarity RollRarity(int minTier, float effectiveInt, ref DeterministicRandom rng)
        {
            minTier = Mathf.Clamp(minTier, 0, 4);
            int[] weights = new int[5];
            System.Array.Copy(BaseWeights[minTier], weights, 5);

            // INT сдвигает распределение вверх, но не отменяет минимальный тир рецепта.
            int shift = Mathf.Clamp(Mathf.FloorToInt((Mathf.Max(1f, effectiveInt) - 10f) / 4f), 0, 8);
            for (int i = 4; i > minTier; i--)
            {
                int move = weights[i - 1] * shift / 24;
                weights[i - 1] -= move;
                weights[i] += move;
            }

            int total = 0;
            for (int i = 0; i < 5; i++) total += Mathf.Max(0, weights[i]);
            if (total <= 0) return CompanionRarityInfo.Clamp(minTier);

            int roll = rng.NextInt(0, total);
            int acc = 0;
            for (int i = 0; i < 5; i++)
            {
                acc += Mathf.Max(0, weights[i]);
                if (roll < acc) return (CompanionRarity)i;
            }
            return (CompanionRarity)4;
        }

        private static List<CompanionStatRoll> RollStats(
            CompanionArchetype archetype,
            int tier,
            int quality,
            int count,
            ref DeterministicRandom rng)
        {
            var chosen = new List<CompanionStatId>(count);
            var rolls = new List<CompanionStatRoll>(count);

            CompanionStatId sig1, sig2;
            if (archetype != null)
                archetype.GetSignatureStats(out sig1, out sig2);
            else
            {
                sig1 = CompanionStatId.MaxHealth;
                sig2 = CompanionStatId.MoveSpeed;
            }

            if (!chosen.Contains(sig1)) chosen.Add(sig1);
            if (chosen.Count < count && !chosen.Contains(sig2)) chosen.Add(sig2);

            while (chosen.Count < count)
            {
                CompanionStatId picked = PickWeightedStat(archetype, chosen, ref rng);
                if (picked == CompanionStatId.MaxHealth && chosen.Contains(picked))
                    break; // страховка от бесконечного цикла
                if (!chosen.Contains(picked)) chosen.Add(picked);
                else
                {
                    // Все статы уже выбраны — добиваем первым доступным.
                    bool added = false;
                    for (int s = 0; s <= (int)CompanionStatId.CompanionPower; s++)
                    {
                        var candidate = (CompanionStatId)s;
                        if (chosen.Contains(candidate)) continue;
                        chosen.Add(candidate);
                        added = true;
                        break;
                    }
                    if (!added) break;
                }
            }

            float qualityFactor = 0.80f + quality / 250f;
            for (int i = 0; i < chosen.Count; i++)
            {
                int value = RollValue(chosen[i], tier, qualityFactor, ref rng);
                rolls.Add(new CompanionStatRoll { stat = chosen[i], value = value });
            }
            return rolls;
        }

        private static CompanionStatId PickWeightedStat(
            CompanionArchetype archetype,
            List<CompanionStatId> exclude,
            ref DeterministicRandom rng)
        {
            if (archetype != null && archetype.statWeights != null && archetype.statWeights.Length > 0)
            {
                int total = 0;
                for (int i = 0; i < archetype.statWeights.Length; i++)
                {
                    var w = archetype.statWeights[i];
                    if (w.weight <= 0 || exclude.Contains(w.stat)) continue;
                    total += w.weight;
                }
                if (total > 0)
                {
                    int roll = rng.NextInt(0, total);
                    int acc = 0;
                    for (int i = 0; i < archetype.statWeights.Length; i++)
                    {
                        var w = archetype.statWeights[i];
                        if (w.weight <= 0 || exclude.Contains(w.stat)) continue;
                        acc += w.weight;
                        if (roll < acc) return w.stat;
                    }
                }
            }

            // Fallback: равномерно по всем статам.
            int allCount = (int)CompanionStatId.CompanionPower + 1;
            int skip = rng.NextInt(0, allCount);
            for (int i = 0; i < allCount; i++)
            {
                var candidate = (CompanionStatId)((skip + i) % allCount);
                if (!exclude.Contains(candidate)) return candidate;
            }
            return CompanionStatId.MaxHealth;
        }

        private static int RollValue(CompanionStatId stat, int tier, float qualityFactor, ref DeterministicRandom rng)
        {
            int min, max;
            switch (stat)
            {
                case CompanionStatId.MaxHealth:
                    min = 10 + tier * 8; max = 24 + tier * 16; break;
                case CompanionStatId.HealthRegen:
                    min = 10 + tier * 14; max = 28 + tier * 32; break;
                case CompanionStatId.MoveSpeed:
                    min = 120 + tier * 90; max = 260 + tier * 130; break;
                case CompanionStatId.Armor:
                    min = 1 + tier; max = 3 + tier * 2; break;
                case CompanionStatId.Strength:
                case CompanionStatId.Dexterity:
                case CompanionStatId.Intelligence:
                    min = 1 + tier / 2; max = 2 + tier; break;
                case CompanionStatId.CraftSpeed:
                    min = 200 + tier * 140; max = 480 + tier * 240; break;
                case CompanionStatId.LootChance:
                    min = 100 + tier * 80; max = 280 + tier * 150; break;
                case CompanionStatId.Damage:
                    min = 150 + tier * 100; max = 360 + tier * 160; break;
                case CompanionStatId.HullRepair:
                    min = 8 + tier * 8; max = 22 + tier * 16; break;
                case CompanionStatId.HullMax:
                    min = 100 + tier * 90; max = 280 + tier * 180; break;
                case CompanionStatId.ShipArmor:
                    min = 2 + tier * 2; max = 5 + tier * 4; break;
                case CompanionStatId.ShipSpeed:
                    min = 100 + tier * 90; max = 280 + tier * 180; break;
                case CompanionStatId.FuelEfficiency:
                    min = 100 + tier * 80; max = 260 + tier * 150; break;
                case CompanionStatId.CargoCapacity:
                    min = 1 + tier; max = 2 + tier * 2; break;
                case CompanionStatId.CompanionPower:
                    min = 100 + tier * 90; max = 280 + tier * 180; break;
                default:
                    min = 1; max = 2; break;
            }

            int raw = rng.NextIntInclusive(min, Mathf.Max(min, max));
            int value = Mathf.RoundToInt(raw * qualityFactor);
            return Mathf.Max(1, value);
        }

        private static string PickEpithet(CompanionRarity rarity, ref DeterministicRandom rng)
        {
            string[] pool;
            switch (rarity)
            {
                case CompanionRarity.Uncommon: pool = UncommonEpithets; break;
                case CompanionRarity.Rare: pool = RareEpithets; break;
                case CompanionRarity.Epic: pool = EpicEpithets; break;
                case CompanionRarity.Legendary: pool = LegendaryEpithets; break;
                default: pool = CommonEpithets; break;
            }
            return pool[rng.NextInt(0, pool.Length)];
        }
    }
}
