// Project C: Social Skills — T-SOC-50
// Состояние социальных бонусов игрока, собранное из всех изученных навыков.
//
// Контракт: все множители в структуре уже финальные (применяй как есть).
// Сервер строит профиль через SocialSkillService.GetProfile(clientId),
// клиент — через SocialSkillService.GetLocalProfile().

namespace ProjectC.Skills
{
    public struct SocialSkillProfile
    {
        // === Общение / знания ===
        public float DialogXpMult;          // 1.0 = без бонуса
        public float QuestXpMult;
        public float KnowledgeXpMult;

        // === Торговля ===
        public float TradeBuyMult;          // множитель цены покупки (<1 = скидка)
        public float TradeSellMult;         // множитель цены продажи (>1 = надбавка)
        public float TradeRepMult;          // множитель прироста отношения
        public float BulkBuyDiscount;       // 0..0.20 — доп. скидка на крупную партию
        public float ContractRewardMult;

        // === Крафт ===
        public float CraftIntBonus;         // плоский INT к роллу качества
        public float CraftSpeedMult;
        public float CraftRefundChance;     // 0..0.5

        // === Добыча ===
        public float MiningYieldChance;     // 0..0.6 — шанс +1
        public float MiningSpeedMult;
        public float MiningRareChance;      // 0..0.3 — шанс редкой жилы

        // === Пилотирование ===
        public float ShipSpeedMult;
        public float FuelConsumptionMult;   // <1 = экономнее
        public float StormResist;           // 0..0.7
        public float RepairCostMult;        // <1 = дешевле
        public float AltitudeTolerance;     // 0..0.6

        // === Связь / стыковка ===
        public float CommRangeMult;
        public int ScannerDetail;           // ступени качества сигнала
        public float DockWindowMult;
        public bool EmergencyRefuelReady;

        // === Компаньоны ===
        public int CompanionCapacityBonus;
        public float CompanionPowerMult;

        // === Выживание ===
        public float RespawnHpBonus;        // 0..0.5
        public float KnowledgeLossProtection; // 0..0.8
        public bool HasConstellationSight;

        public static SocialSkillProfile Default => new SocialSkillProfile
        {
            DialogXpMult = 1f,
            QuestXpMult = 1f,
            KnowledgeXpMult = 1f,
            TradeBuyMult = 1f,
            TradeSellMult = 1f,
            TradeRepMult = 1f,
            BulkBuyDiscount = 0f,
            ContractRewardMult = 1f,
            CraftIntBonus = 0f,
            CraftSpeedMult = 1f,
            CraftRefundChance = 0f,
            MiningYieldChance = 0f,
            MiningSpeedMult = 1f,
            MiningRareChance = 0f,
            ShipSpeedMult = 1f,
            FuelConsumptionMult = 1f,
            StormResist = 0f,
            RepairCostMult = 1f,
            AltitudeTolerance = 0f,
            CommRangeMult = 1f,
            ScannerDetail = 0,
            DockWindowMult = 1f,
            EmergencyRefuelReady = false,
            CompanionCapacityBonus = 0,
            CompanionPowerMult = 1f,
            RespawnHpBonus = 0f,
            KnowledgeLossProtection = 0f,
            HasConstellationSight = false,
        };
    }
}
