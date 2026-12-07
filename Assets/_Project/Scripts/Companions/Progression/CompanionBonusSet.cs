using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace ProjectC.Companions
{
    /// <summary>
    /// T-COMP03: суммируемые бонусы компаньонов. Поля — канонические единицы
    /// (см. CompanionStatId). Один и тот же набор используется сервером,
    /// клиентским UI и сетевым DTO.
    /// </summary>
    [System.Serializable]
    public struct CompanionBonusSet
    {
        // --- персонаж ---
        public int maxHealth;
        public int healthRegenHundredths;
        public int moveSpeedBps;
        public int armor;
        public int strength;
        public int dexterity;
        public int intelligence;
        public int craftSpeedBps;
        public int lootChanceBps;
        public int damageBps;

        // --- корабль ---
        public int hullRepairHundredths;
        public int hullMaxBps;
        public int shipArmor;
        public int shipSpeedBps;
        public int fuelEfficiencyBps;
        public int cargoCapacity;

        // --- сам спутник ---
        public int companionPowerBps;

        public float MaxHealth => maxHealth;
        public float HealthRegenPerSecond => healthRegenHundredths / 100f;
        public float MoveSpeedMult => 1f + moveSpeedBps / 10000f;
        public float CraftSpeedMult => 1f + craftSpeedBps / 10000f;
        public float LootChance01 => Mathf.Clamp01(lootChanceBps / 10000f);
        public float DamageMult => 1f + damageBps / 10000f;
        public float HullRepairPerSecond => hullRepairHundredths / 100f;
        public float HullMaxMult => 1f + hullMaxBps / 10000f;
        public float ShipSpeedMult => 1f + shipSpeedBps / 10000f;
        public float FuelConsumptionMult => 1f - Mathf.Clamp(fuelEfficiencyBps / 10000f, 0f, 0.75f);
        public float CompanionPowerMult => 1f + companionPowerBps / 10000f;

        public void Add(CompanionStatId stat, int value)
        {
            if (value == 0) return;
            switch (stat)
            {
                case CompanionStatId.MaxHealth: maxHealth += value; break;
                case CompanionStatId.HealthRegen: healthRegenHundredths += value; break;
                case CompanionStatId.MoveSpeed: moveSpeedBps += value; break;
                case CompanionStatId.Armor: armor += value; break;
                case CompanionStatId.Strength: strength += value; break;
                case CompanionStatId.Dexterity: dexterity += value; break;
                case CompanionStatId.Intelligence: intelligence += value; break;
                case CompanionStatId.CraftSpeed: craftSpeedBps += value; break;
                case CompanionStatId.LootChance: lootChanceBps += value; break;
                case CompanionStatId.Damage: damageBps += value; break;
                case CompanionStatId.HullRepair: hullRepairHundredths += value; break;
                case CompanionStatId.HullMax: hullMaxBps += value; break;
                case CompanionStatId.ShipArmor: shipArmor += value; break;
                case CompanionStatId.ShipSpeed: shipSpeedBps += value; break;
                case CompanionStatId.FuelEfficiency: fuelEfficiencyBps += value; break;
                case CompanionStatId.CargoCapacity: cargoCapacity += value; break;
                case CompanionStatId.CompanionPower: companionPowerBps += value; break;
            }
        }

        public int Get(CompanionStatId stat)
        {
            switch (stat)
            {
                case CompanionStatId.MaxHealth: return maxHealth;
                case CompanionStatId.HealthRegen: return healthRegenHundredths;
                case CompanionStatId.MoveSpeed: return moveSpeedBps;
                case CompanionStatId.Armor: return armor;
                case CompanionStatId.Strength: return strength;
                case CompanionStatId.Dexterity: return dexterity;
                case CompanionStatId.Intelligence: return intelligence;
                case CompanionStatId.CraftSpeed: return craftSpeedBps;
                case CompanionStatId.LootChance: return lootChanceBps;
                case CompanionStatId.Damage: return damageBps;
                case CompanionStatId.HullRepair: return hullRepairHundredths;
                case CompanionStatId.HullMax: return hullMaxBps;
                case CompanionStatId.ShipArmor: return shipArmor;
                case CompanionStatId.ShipSpeed: return shipSpeedBps;
                case CompanionStatId.FuelEfficiency: return fuelEfficiencyBps;
                case CompanionStatId.CargoCapacity: return cargoCapacity;
                case CompanionStatId.CompanionPower: return companionPowerBps;
                default: return 0;
            }
        }

        public void Add(CompanionBonusSet other)
        {
            maxHealth += other.maxHealth;
            healthRegenHundredths += other.healthRegenHundredths;
            moveSpeedBps += other.moveSpeedBps;
            armor += other.armor;
            strength += other.strength;
            dexterity += other.dexterity;
            intelligence += other.intelligence;
            craftSpeedBps += other.craftSpeedBps;
            lootChanceBps += other.lootChanceBps;
            damageBps += other.damageBps;
            hullRepairHundredths += other.hullRepairHundredths;
            hullMaxBps += other.hullMaxBps;
            shipArmor += other.shipArmor;
            shipSpeedBps += other.shipSpeedBps;
            fuelEfficiencyBps += other.fuelEfficiencyBps;
            cargoCapacity += other.cargoCapacity;
            companionPowerBps += other.companionPowerBps;
        }

        /// <summary>Стабильный отпечаток для обнаружения изменения агрегата.</summary>
        public int ComputeSignature()
        {
            unchecked
            {
                int h = 17;
                h = h * 31 + maxHealth;
                h = h * 31 + healthRegenHundredths;
                h = h * 31 + moveSpeedBps;
                h = h * 31 + armor;
                h = h * 31 + strength;
                h = h * 31 + dexterity;
                h = h * 31 + intelligence;
                h = h * 31 + craftSpeedBps;
                h = h * 31 + lootChanceBps;
                h = h * 31 + damageBps;
                h = h * 31 + hullRepairHundredths;
                h = h * 31 + hullMaxBps;
                h = h * 31 + shipArmor;
                h = h * 31 + shipSpeedBps;
                h = h * 31 + fuelEfficiencyBps;
                h = h * 31 + cargoCapacity;
                h = h * 31 + companionPowerBps;
                return h;
            }
        }

        public List<string> BuildLines(bool includeShip, bool includeCompanionPower = false)
        {
            var lines = new List<string>(10);
            Append(lines, CompanionStatId.MaxHealth, maxHealth);
            Append(lines, CompanionStatId.HealthRegen, healthRegenHundredths);
            Append(lines, CompanionStatId.MoveSpeed, moveSpeedBps);
            Append(lines, CompanionStatId.Armor, armor);
            Append(lines, CompanionStatId.Strength, strength);
            Append(lines, CompanionStatId.Dexterity, dexterity);
            Append(lines, CompanionStatId.Intelligence, intelligence);
            Append(lines, CompanionStatId.CraftSpeed, craftSpeedBps);
            Append(lines, CompanionStatId.LootChance, lootChanceBps);
            Append(lines, CompanionStatId.Damage, damageBps);

            if (includeShip)
            {
                Append(lines, CompanionStatId.HullRepair, hullRepairHundredths);
                Append(lines, CompanionStatId.HullMax, hullMaxBps);
                Append(lines, CompanionStatId.ShipArmor, shipArmor);
                Append(lines, CompanionStatId.ShipSpeed, shipSpeedBps);
                Append(lines, CompanionStatId.FuelEfficiency, fuelEfficiencyBps);
                Append(lines, CompanionStatId.CargoCapacity, cargoCapacity);
            }
            if (includeCompanionPower)
                Append(lines, CompanionStatId.CompanionPower, companionPowerBps);
            return lines;
        }

        public string BuildSummary(bool includeShip, bool includeCompanionPower = false)
        {
            var lines = BuildLines(includeShip, includeCompanionPower);
            if (lines.Count == 0) return "";
            var sb = new StringBuilder();
            for (int i = 0; i < lines.Count; i++)
            {
                if (i > 0) sb.Append(" • ");
                sb.Append(lines[i]);
            }
            return sb.ToString();
        }

        private static void Append(List<string> lines, CompanionStatId stat, int value)
        {
            if (value == 0) return;
            lines.Add(CompanionStatCatalog.Describe(stat, value));
        }
    }
}
