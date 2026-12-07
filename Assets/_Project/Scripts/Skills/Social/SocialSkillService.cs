// Project C: Social Skills — T-SOC-50
// SocialSkillService: единая точка расчёта социальных бонусов.
//
// Данные живут в SkillNodeConfig.effects (Type.PassiveEffect, stringParam = SocialSkillEffectId),
// поэтому дизайнер может менять величину грейда в инспекторе без правок кода.
// Сервис суммирует эффекты всех изученных навыков и кэширует профиль по версии
// состояния навыков (SkillsWorld.LearnVersion / SkillsClientState.Version).

using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.Skills
{
    public static class SocialSkillService
    {
        private struct CacheEntry
        {
            public int Version;
            public SocialSkillProfile Profile;
        }

        private static readonly Dictionary<ulong, CacheEntry> _serverCache = new Dictionary<ulong, CacheEntry>(8);
        private static readonly List<SkillNodeConfig> _serverBuffer = new List<SkillNodeConfig>(64);

        private static bool _localCacheValid;
        private static int _localCacheVersion = -1;
        private static SocialSkillProfile _localCache;
        private static readonly List<SkillNodeConfig> _localBuffer = new List<SkillNodeConfig>(64);

        // ============================================================
        // Public API
        // ============================================================

        /// <summary>Серверный профиль игрока. clientId == 0 → пустой профиль.</summary>
        public static SocialSkillProfile GetProfile(ulong clientId)
        {
            var world = SkillsWorld.Instance;
            if (world == null || clientId == 0) return SocialSkillProfile.Default;

            int version = world.LearnVersion;
            if (_serverCache.TryGetValue(clientId, out var cached) && cached.Version == version)
                return cached.Profile;

            world.CollectLearnedSkillConfigs(clientId, _serverBuffer);
            var profile = BuildProfile(_serverBuffer);
            _serverCache[clientId] = new CacheEntry { Version = version, Profile = profile };
            return profile;
        }

        /// <summary>Клиентский профиль локального игрока (для UI и клиентских подсистем).</summary>
        public static SocialSkillProfile GetLocalProfile()
        {
            var state = SkillsClientState.Instance;
            if (state == null) return SocialSkillProfile.Default;

            if (_localCacheValid && _localCacheVersion == state.Version) return _localCache;

            state.CollectLearnedSkillConfigs(_localBuffer);
            _localCache = BuildProfile(_localBuffer);
            _localCacheVersion = state.Version;
            _localCacheValid = true;
            return _localCache;
        }

        /// <summary>Сбросить кэши (вызывается при реконнекте/смене мира).</summary>
        public static void ResetCaches()
        {
            _serverCache.Clear();
            _localCacheValid = false;
            _localCacheVersion = -1;
        }

        /// <summary>Собрать профиль из произвольного набора конфигов (используется тестами/валидацией).</summary>
        public static SocialSkillProfile BuildProfile(IReadOnlyList<SkillNodeConfig> configs)
        {
            float dialogXp = 0f, questXp = 0f, knowledgeXp = 0f, repGain = 0f;
            float buyDiscount = 0f, sellBonus = 0f, bulkDiscount = 0f, contractReward = 0f;
            float craftInt = 0f, craftSpeed = 0f, craftRefund = 0f;
            float miningYield = 0f, miningSpeed = 0f, miningRare = 0f;
            float shipSpeed = 0f, fuelSave = 0f, stormResist = 0f, repairDiscount = 0f, altitude = 0f;
            float commRange = 0f, dockWindow = 0f, companionPower = 0f;
            float respawnHp = 0f, knowledgeProt = 0f;
            int scannerDetail = 0, companionCapacity = 0;
            bool emergencyRefuel = false, constellation = false;

            if (configs != null)
            {
                for (int i = 0; i < configs.Count; i++)
                {
                    var skill = configs[i];
                    if (skill == null || skill.effects == null) continue;
                    for (int e = 0; e < skill.effects.Length; e++)
                    {
                        var eff = skill.effects[e];
                        if (eff.type != SkillEffect.Type.PassiveEffect) continue;
                        string id = eff.stringParam;
                        if (string.IsNullOrEmpty(id)) continue;
                        float v = eff.floatValue;

                        switch (id)
                        {
                            case SocialSkillEffectId.DialogXp: dialogXp += v; break;
                            case SocialSkillEffectId.LegacyDialogXp: dialogXp += 0.25f; break;
                            case SocialSkillEffectId.QuestXp: questXp += v; break;
                            case SocialSkillEffectId.KnowledgeXp: knowledgeXp += v; break;
                            case SocialSkillEffectId.TradeRepGain: repGain += v; break;

                            case SocialSkillEffectId.TradeBuyDiscount: buyDiscount += v; break;
                            case SocialSkillEffectId.TradeSellBonus: sellBonus += v; break;
                            case SocialSkillEffectId.TradeBulkDiscount: bulkDiscount += v; break;
                            case SocialSkillEffectId.ContractReward: contractReward += v; break;

                            case SocialSkillEffectId.CraftIntBonus: craftInt += v; break;
                            case SocialSkillEffectId.CraftSpeed: craftSpeed += v; break;
                            case SocialSkillEffectId.CraftRefund: craftRefund += v; break;

                            case SocialSkillEffectId.MiningYield: miningYield += v; break;
                            case SocialSkillEffectId.MiningSpeed: miningSpeed += v; break;
                            case SocialSkillEffectId.MiningRare: miningRare += v; break;

                            case SocialSkillEffectId.ShipSpeed: shipSpeed += v; break;
                            case SocialSkillEffectId.FuelEfficiency: fuelSave += v; break;
                            case SocialSkillEffectId.StormResist: stormResist += v; break;
                            case SocialSkillEffectId.RepairDiscount: repairDiscount += v; break;
                            case SocialSkillEffectId.AltitudeTolerance: altitude += v; break;

                            case SocialSkillEffectId.CommRange: commRange += v; break;
                            case SocialSkillEffectId.ScannerDetail: scannerDetail += Mathf.RoundToInt(v); break;
                            case SocialSkillEffectId.DockWindow: dockWindow += v; break;
                            case SocialSkillEffectId.EmergencyRefuel: emergencyRefuel |= v > 0f; break;

                            case SocialSkillEffectId.CompanionCapacity: companionCapacity += Mathf.RoundToInt(v); break;
                            case SocialSkillEffectId.CompanionPower: companionPower += v; break;

                            case SocialSkillEffectId.RespawnHp: respawnHp += v; break;
                            case SocialSkillEffectId.KnowledgeLossProt: knowledgeProt += v; break;
                            case SocialSkillEffectId.ConstellationSight: constellation |= v > 0f; break;
                        }
                    }
                }
            }

            return new SocialSkillProfile
            {
                DialogXpMult = 1f + Mathf.Clamp(dialogXp, 0f, 1.5f),
                QuestXpMult = 1f + Mathf.Clamp(questXp, 0f, 1f),
                KnowledgeXpMult = 1f + Mathf.Clamp(knowledgeXp, 0f, 1.5f),

                TradeBuyMult = Mathf.Clamp(1f - buyDiscount, 0.55f, 1f),
                TradeSellMult = 1f + Mathf.Clamp(sellBonus, 0f, 0.40f),
                TradeRepMult = Mathf.Max(0.2f, 1f + repGain),
                BulkBuyDiscount = Mathf.Clamp(bulkDiscount, 0f, 0.20f),
                ContractRewardMult = 1f + Mathf.Clamp(contractReward, 0f, 0.50f),

                CraftIntBonus = Mathf.Clamp(craftInt, 0f, 40f),
                CraftSpeedMult = 1f + Mathf.Clamp(craftSpeed, 0f, 0.50f),
                CraftRefundChance = Mathf.Clamp(craftRefund, 0f, 0.50f),

                MiningYieldChance = Mathf.Clamp(miningYield, 0f, 0.60f),
                MiningSpeedMult = 1f + Mathf.Clamp(miningSpeed, 0f, 0.50f),
                MiningRareChance = Mathf.Clamp(miningRare, 0f, 0.30f),

                ShipSpeedMult = 1f + Mathf.Clamp(shipSpeed, 0f, 0.25f),
                FuelConsumptionMult = Mathf.Clamp(1f - fuelSave, 0.60f, 1f),
                StormResist = Mathf.Clamp(stormResist, 0f, 0.70f),
                RepairCostMult = Mathf.Clamp(1f - repairDiscount, 0.50f, 1f),
                AltitudeTolerance = Mathf.Clamp(altitude, 0f, 0.60f),

                CommRangeMult = Mathf.Clamp(1f + commRange, 1f, 2.50f),
                ScannerDetail = Mathf.Clamp(scannerDetail, 0, 3),
                DockWindowMult = 1f + Mathf.Clamp(dockWindow, 0f, 1f),
                EmergencyRefuelReady = emergencyRefuel,

                CompanionCapacityBonus = Mathf.Clamp(companionCapacity, 0, 3),
                CompanionPowerMult = 1f + Mathf.Clamp(companionPower, 0f, 0.50f),

                RespawnHpBonus = Mathf.Clamp(respawnHp, 0f, 0.50f),
                KnowledgeLossProtection = Mathf.Clamp(knowledgeProt, 0f, 0.80f),
                HasConstellationSight = constellation,
            };
        }

        // ============================================================
        // UI helpers
        // ============================================================

        /// <summary>Человекочитаемое описание эффекта навыка для дерева навыков/тултипов.</summary>
        public static string DescribeEffect(string effectId, float value)
        {
            float pct = value * 100f;
            switch (effectId)
            {
                case SocialSkillEffectId.DialogXp:
                case SocialSkillEffectId.LegacyDialogXp: return $"+{pct:F0}% опыта за диалоги";
                case SocialSkillEffectId.QuestXp: return $"+{pct:F0}% опыта за квесты";
                case SocialSkillEffectId.KnowledgeXp: return $"+{pct:F0}% опыта за открытие знаний";
                case SocialSkillEffectId.TradeRepGain:
                    return pct >= 0f ? $"+{pct:F0}% к росту отношения" : $"{pct:F0}% к росту отношения";
                case SocialSkillEffectId.TradeBuyDiscount: return $"-{pct:F0}% к цене покупки";
                case SocialSkillEffectId.TradeSellBonus: return $"+{pct:F0}% к цене продажи";
                case SocialSkillEffectId.TradeBulkDiscount: return $"до -{pct:F0}% за крупную партию";
                case SocialSkillEffectId.ContractReward: return $"+{pct:F0}% к награде контрактов";
                case SocialSkillEffectId.CraftIntBonus: return $"+{value:F0} INT при ролле качества крафта";
                case SocialSkillEffectId.CraftSpeed: return $"+{pct:F0}% к скорости крафта";
                case SocialSkillEffectId.CraftRefund: return $"{pct:F0}% вернуть ингредиент";
                case SocialSkillEffectId.MiningYield: return $"+{pct:F0}% шанс лишней единицы добычи";
                case SocialSkillEffectId.MiningSpeed: return $"+{pct:F0}% к скорости добычи";
                case SocialSkillEffectId.MiningRare: return $"{pct:F0}% шанс редкой жилы";
                case SocialSkillEffectId.ShipSpeed: return $"+{pct:F0}% к скорости корабля";
                case SocialSkillEffectId.FuelEfficiency: return $"-{pct:F0}% к расходу топлива";
                case SocialSkillEffectId.StormResist: return $"-{pct:F0}% турбулентности и шторма";
                case SocialSkillEffectId.RepairDiscount: return $"-{pct:F0}% к стоимости ремонта";
                case SocialSkillEffectId.AltitudeTolerance: return $"-{pct:F0}% штрафа высотного коридора";
                case SocialSkillEffectId.CommRange: return $"+{pct:F0}% к радиусу связи и сканера";
                case SocialSkillEffectId.ScannerDetail: return $"+{value:F0} к качеству сигнала";
                case SocialSkillEffectId.DockWindow: return $"+{pct:F0}% к окну посадки";
                case SocialSkillEffectId.EmergencyRefuel: return "аварийная дозаправка при пустом баке";
                case SocialSkillEffectId.CompanionCapacity: return $"+{value:F0} активный компаньон";
                case SocialSkillEffectId.CompanionPower: return $"+{pct:F0}% к скорости и дальности спутника";
                case SocialSkillEffectId.RespawnHp: return $"+{pct:F0}% HP после смерти";
                case SocialSkillEffectId.KnowledgeLossProt: return $"-{pct:F0}% шанса потери знаний при смерти";
                case SocialSkillEffectId.ConstellationSight: return "видны линии созвездий";
                case SocialSkillEffectId.LegacyRecruitNpc: return "умеет вербовать спутников";
                default: return null;
            }
        }
    }
}
