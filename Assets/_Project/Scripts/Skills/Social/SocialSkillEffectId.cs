// Project C: Social Skills — T-SOC-50
// SocialSkillEffectId: стабильные stringParam-идентификаторы пассивных эффектов
// социальных навыков. Значение floatValue у SkillEffect.Type.PassiveEffect
// задаёт величину вклада грейда; SocialSkillService суммирует все изученные.

namespace ProjectC.Skills
{
    public static class SocialSkillEffectId
    {
        // === Общение ===
        public const string DialogXp        = "social_dialog_xp";        // +доля к INT XP за диалоги/квесты
        public const string QuestXp         = "social_quest_xp";         // +доля к INT XP за квесты
        public const string KnowledgeXp     = "social_knowledge_xp";     // +доля INT XP за открытие знаний
        public const string TradeRepGain    = "trade_rep_gain";          // +доля к приросту отношения/репутации

        // === Торговля ===
        public const string TradeBuyDiscount  = "trade_buy_discount";    // -доля к цене покупки
        public const string TradeSellBonus    = "trade_sell_bonus";      // +доля к цене продажи
        public const string TradeBulkDiscount = "trade_bulk_discount";   // -доля за крупную партию
        public const string ContractReward    = "contract_reward";       // +доля к награде контракта

        // === Крафт ===
        public const string CraftIntBonus     = "craft_int_bonus";       // +плоский INT при ролле качества
        public const string CraftSpeed        = "craft_speed";           // +доля к скорости крафта
        public const string CraftRefund       = "craft_refund";          // шанс вернуть ингредиент

        // === Добыча ===
        public const string MiningYield       = "mining_yield";          // шанс +1 к добыче
        public const string MiningSpeed       = "mining_speed";          // +доля к скорости сбора
        public const string MiningRare        = "mining_rare";           // шанс редкой жилы (+1)

        // === Пилотирование ===
        public const string ShipSpeed         = "ship_speed";            // +доля к максимальной скорости
        public const string FuelEfficiency    = "fuel_efficiency";       // -доля к расходу топлива
        public const string StormResist       = "storm_resist";          // -доля турбулентности/шторма
        public const string RepairDiscount    = "repair_discount";       // -доля к стоимости ремонта
        public const string AltitudeTolerance = "altitude_tolerance";    // -доля к штрафу высотного коридора

        // === Связь и стыковка ===
        public const string CommRange         = "comm_range";            // +доля к радиусу связи/сканера
        public const string ScannerDetail     = "scanner_detail";        // +качество сигнала (ступени)
        public const string DockWindow        = "dock_window";           // +доля к окну посадки
        public const string EmergencyRefuel   = "emergency_refuel";      // аварийная дозаправка при пустом баке

        // === Компаньоны ===
        public const string CompanionCapacity = "companion_capacity";    // +слоты активных компаньонов
        public const string CompanionPower    = "companion_power";       // +доля к скорости/дальности спутника

        // === Выживание ===
        public const string RespawnHp         = "respawn_hp";            // +доля HP после смерти
        public const string KnowledgeLossProt = "knowledge_loss_prot";   // -шанс потери знаний при смерти
        public const string ConstellationSight = "constellation_sight";  // видит линии созвездий

        // === Legacy (старые ассеты до T-SOC-50) ===
        public const string LegacyDialogXp    = "dialog_xp_10pct";
        public const string LegacyRecruitNpc  = "recruit_npc";
    }
}
