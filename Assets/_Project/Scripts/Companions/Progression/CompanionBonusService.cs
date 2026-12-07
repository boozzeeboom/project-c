using System.Collections.Generic;
using UnityEngine;

namespace ProjectC.Companions
{
    /// <summary>
    /// T-COMP03: агрегат бонусов активных компаньонов игрока.
    /// Сервер — источник истины; клиент считает тот же агрегат из snapshot DTO.
    ///
    /// «Активные» = компаньоны, лежащие в инвентаре, в порядке слотов.
    /// Лимит: 2 базовых + бонус социального навыка «Дрессировка».
    /// </summary>
    public static class CompanionBonusService
    {
        private const int BaseActiveLimit = 2;

        private static readonly Dictionary<ulong, CompanionBonusSet> _cache = new Dictionary<ulong, CompanionBonusSet>();

        public static void Invalidate(ulong clientId)
        {
            _cache.Remove(clientId);
        }

        public static void InvalidateAll()
        {
            _cache.Clear();
        }

        public static CompanionBonusSet GetPlayerBonuses(ulong clientId)
        {
            if (_cache.TryGetValue(clientId, out var cached)) return cached;

            var bonuses = new CompanionBonusSet();
            var active = GetActiveInstances(clientId);
            for (int i = 0; i < active.Count; i++)
            {
                if (active[i] != null)
                    bonuses.Add(active[i].bonuses);
            }

            _cache[clientId] = bonuses;
            return bonuses;
        }

        public static CompanionBonusSet GetShipBonuses(ulong clientId)
        {
            // Корабль получает те же активные бонусы; отдельные поля (hullRepair и т.п.)
            // выключены у персонажа сами по себе.
            return GetPlayerBonuses(clientId);
        }

        public static List<CompanionInstance> GetActiveInstances(ulong clientId)
        {
            int limit = GetActiveLimit(clientId);
            // Берём всех, затем приоритизируем по редкости/качеству — иначе легендарка
            // в дальнем слоте проигрывала бы обычному в первом.
            var list = CompanionInstanceWorld.GetInventoryInstances(clientId, int.MaxValue);
            // Приоритет: редкость, затем качество, затем порядок в инвентаре.
            list.Sort((a, b) =>
            {
                int cmp = b.rarity.CompareTo(a.rarity);
                if (cmp != 0) return cmp;
                cmp = b.quality.CompareTo(a.quality);
                if (cmp != 0) return cmp;
                return a.instanceId.CompareTo(b.instanceId);
            });
            if (list.Count > limit) list.RemoveRange(limit, list.Count - limit);
            return list;
        }

        public static int GetActiveLimit(ulong clientId)
        {
            int socialBonus = 0;
            try
            {
                socialBonus = ProjectC.Skills.SocialSkillService.GetProfile(clientId).CompanionCapacityBonus;
            }
            catch
            {
                socialBonus = 0;
            }
            return Mathf.Max(1, BaseActiveLimit + socialBonus);
        }

        /// <summary>Развёрнутое описание для UI/тоста (пункт меню/отладка).</summary>
        public static string BuildSummary(ulong clientId, bool includeShip)
        {
            var bonuses = GetPlayerBonuses(clientId);
            return bonuses.BuildSummary(includeShip, includeCompanionPower: true);
        }
    }
}
