namespace ProjectC.Companions
{
    /// <summary>
    /// T-COMP03: характеристики, которые компаньон даёт персонажу и кораблю.
    /// Значения хранятся в канонических единицах:
    ///   • flat — целые единицы (HP, броня, STR/DEX/INT, слоты трюма);
    ///   • bps — проценты в базисных пунктах (100 = +1%, 10000 = +100%);
    ///   • hundredths — дробные в сотых (100 = 1.00/с).
    /// </summary>
    public enum CompanionStatId : byte
    {
        MaxHealth = 0,
        HealthRegen = 1,
        MoveSpeed = 2,
        Armor = 3,
        Strength = 4,
        Dexterity = 5,
        Intelligence = 6,
        CraftSpeed = 7,
        LootChance = 8,
        Damage = 9,

        HullRepair = 10,
        HullMax = 11,
        ShipArmor = 12,
        ShipSpeed = 13,
        FuelEfficiency = 14,
        CargoCapacity = 15,
        CompanionPower = 16,
    }

    public static class CompanionStatCatalog
    {
        public static string GetDisplayName(CompanionStatId stat)
        {
            switch (stat)
            {
                case CompanionStatId.MaxHealth: return "Макс. здоровье";
                case CompanionStatId.HealthRegen: return "Регенерация";
                case CompanionStatId.MoveSpeed: return "Скорость бега";
                case CompanionStatId.Armor: return "Броня персонажа";
                case CompanionStatId.Strength: return "Сила";
                case CompanionStatId.Dexterity: return "Ловкость";
                case CompanionStatId.Intelligence: return "Интеллект";
                case CompanionStatId.CraftSpeed: return "Скорость крафта";
                case CompanionStatId.LootChance: return "Шанс добычи";
                case CompanionStatId.Damage: return "Урон";
                case CompanionStatId.HullRepair: return "Авторемонт корпуса";
                case CompanionStatId.HullMax: return "Макс. корпус";
                case CompanionStatId.ShipArmor: return "Броня корабля";
                case CompanionStatId.ShipSpeed: return "Скорость корабля";
                case CompanionStatId.FuelEfficiency: return "Экономия топлива";
                case CompanionStatId.CargoCapacity: return "Слоты трюма";
                case CompanionStatId.CompanionPower: return "Проворство спутника";
                default: return stat.ToString();
            }
        }

        public static bool IsShipStat(CompanionStatId stat)
        {
            return stat >= CompanionStatId.HullRepair && stat <= CompanionStatId.CargoCapacity;
        }

        public static bool IsPercent(CompanionStatId stat)
        {
            switch (stat)
            {
                case CompanionStatId.MoveSpeed:
                case CompanionStatId.CraftSpeed:
                case CompanionStatId.LootChance:
                case CompanionStatId.Damage:
                case CompanionStatId.HullMax:
                case CompanionStatId.ShipSpeed:
                case CompanionStatId.FuelEfficiency:
                case CompanionStatId.CompanionPower:
                    return true;
                default:
                    return false;
            }
        }

        public static string Format(CompanionStatId stat, int value)
        {
            if (value == 0) return "";
            string sign = value > 0 ? "+" : "";

            switch (stat)
            {
                case CompanionStatId.HealthRegen:
                    return $"{sign}{value / 100f:0.00}/с";
                case CompanionStatId.HullRepair:
                    return $"{sign}{value / 100f:0.00} HP/с";
                case CompanionStatId.CargoCapacity:
                    return $"{sign}{value} слотов";
                default:
                    if (IsPercent(stat))
                        return $"{sign}{value / 100f:0.0}%";
                    return $"{sign}{value}";
            }
        }

        /// <summary>Полное описание одной строки для тултипа/тоста.</summary>
        public static string Describe(CompanionStatId stat, int value)
        {
            return $"{GetDisplayName(stat)} {Format(stat, value)}";
        }
    }
}
