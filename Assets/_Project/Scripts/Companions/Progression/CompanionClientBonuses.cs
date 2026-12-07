using System.Collections.Generic;
using ProjectC.Items.Dto;
using UnityEngine;

namespace ProjectC.Companions
{
    /// <summary>
    /// T-COMP03: клиентский агрегат бонусов из последнего InventorySnapshotDto.
    /// Нужен для локальной скорости бега/UI; сервер считает свои значения сам.
    /// </summary>
    public static class CompanionClientBonuses
    {
        public static CompanionBonusSet Current { get; private set; }

        /// <summary>
        /// Пересчитать агрегат по тем же правилам, что сервер: только компаньоны,
        /// лежащие в инвентаре, в порядке слотов, до лимита 2 + «Дрессировка».
        /// </summary>
        public static void Rebuild(InventorySnapshotDto snapshot)
        {
            var bonuses = new CompanionBonusSet();
            if (snapshot.items == null || snapshot.companions == null)
            {
                Current = bonuses;
                return;
            }

            int socialBonus = ProjectC.Skills.SocialSkillService.GetLocalProfile().CompanionCapacityBonus;
            int limit = Mathf.Max(1, 2 + socialBonus);

            var byInstance = new Dictionary<int, CompanionInstanceDto>(snapshot.companions.Length);
            for (int i = 0; i < snapshot.companions.Length; i++)
            {
                var dto = snapshot.companions[i];
                if (dto.instanceId > 0)
                    byInstance[dto.instanceId] = dto;
            }

            var candidates = new List<CompanionInstanceDto>(limit);
            var seen = new HashSet<int>();
            for (int i = 0; i < snapshot.items.Length; i++)
            {
                var item = snapshot.items[i];
                if (item.quantity <= 0 || item.instanceId <= 0) continue;
                if (!byInstance.TryGetValue(item.instanceId, out var dto)) continue;
                if (!seen.Add(dto.instanceId)) continue;
                candidates.Add(dto);
            }

            // Те же правила, что на сервере: редкость → качество → instanceId.
            candidates.Sort((a, b) =>
            {
                int cmp = b.rarity.CompareTo(a.rarity);
                if (cmp != 0) return cmp;
                cmp = b.quality.CompareTo(a.quality);
                if (cmp != 0) return cmp;
                return a.instanceId.CompareTo(b.instanceId);
            });
            for (int i = 0; i < candidates.Count && i < limit; i++)
            {
                bonuses.Add(candidates[i].ToBonusSet());
            }
            Current = bonuses;
        }

        public static void Clear()
        {
            Current = default;
        }
    }
}
