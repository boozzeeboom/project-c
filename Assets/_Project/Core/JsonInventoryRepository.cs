// T-X0: IInventoryRepository + JsonInventoryRepository.
// См. docs/NPC_quests/09_OPEN_QUESTIONS.md §D1 (inventory persistence — fix BEFORE quest rewards).
//
// T-X0 scope: per-client JSON file в Application.persistentDataPath/inventory_<clientId>.json.
// Save on every AddItemDirect / TryRemove (T-Q14). Load on player connect.
//
// Реюз Repository pattern из Trade (ProjectC.Trade.Repository.IPlayerDataRepository):
// но Trade.PlayerPrefsRepository — единый монолитный store. Здесь — отдельный per-client
// JSON file, потому что inventory data небольшой (~1-5 KB), не хочется весь PlayerPrefs
// перезаписывать на каждое изменение.

using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using ProjectC.Items;

namespace ProjectC.Core
{
    /// <summary>
    /// Repository для character inventory persistence. Один файл на clientId.
    /// </summary>
    public interface IInventoryRepository
    {
        /// <summary>Load persisted inventory for clientId. Returns default (empty) InventoryData if file not found.</summary>
        InventoryData Load(ulong clientId);

        /// <summary>Save inventory for clientId. Fire-and-forget (не debounce, per §H).</summary>
        void Save(ulong clientId, InventoryData inventory);

        /// <summary>Delete saved file (e.g. на admin reset).</summary>
        void Delete(ulong clientId);
    }

    /// <summary>
    /// Plain DTO для JSON serialization. JsonUtility не сериализует private fields
    /// InventoryData, поэтому создаём посредника с public lists.
    /// T-KEY-07: + keyIds / keyInstanceIds (для ItemType.Key persistence).
    /// </summary>
    [Serializable]
    public class InventorySaveData
    {
        public ulong clientId;
        public long savedAtUnix;

        // 8 list'ов, parallel to InventoryData._xxxIds (ItemType.Resources..Tech)
        public List<int> resourceIds = new List<int>();
        public List<int> equipmentIds = new List<int>();
        public List<int> foodIds = new List<int>();
        public List<int> fuelIds = new List<int>();
        public List<int> antigravIds = new List<int>();
        public List<int> meziyIds = new List<int>();
        public List<int> medicalIds = new List<int>();
        public List<int> techIds = new List<int>();
        // T-COMP03: instanceId Tech-слотов (скрафченные компаньоны).
        public List<int> techInstanceIds = new List<int>();

        // T-INV-STACK01: количества стеков, параллельные *Ids. Старые сейвы без полей —
        // каждый id читается как 1 шт. (Migration в ConvertToInventoryData).
        public List<int> resourceQtys = new List<int>();
        public List<int> equipmentQtys = new List<int>();
        public List<int> foodQtys = new List<int>();
        public List<int> fuelQtys = new List<int>();
        public List<int> antigravQtys = new List<int>();
        public List<int> meziyQtys = new List<int>();
        public List<int> medicalQtys = new List<int>();
        public List<int> techQtys = new List<int>();

        // T-KEY-07: Key-specific (ItemType.Key = 8), parallel lists
        public List<int> keyIds = new List<int>();
        public List<int> keyInstanceIds = new List<int>();
    }

    /// <summary>
    /// Default impl: пишет JSON файлы в Application.persistentDataPath/inventory_<clientId>.json.
    /// File-locking per clientId (lock объект) — для thread-safety на случай concurrent saves.
    /// </summary>
    public class JsonInventoryRepository : IInventoryRepository
    {
        private readonly object _ioLock = new object();

        private string GetPath(ulong clientId)
        {
            return Path.Combine(Application.persistentDataPath, $"inventory_{clientId}.json");
        }

        public InventoryData Load(ulong clientId)
        {
            var path = GetPath(clientId);
            lock (_ioLock)
            {
                if (!File.Exists(path)) return new InventoryData(initialize: true);
                try
                {
                    var json = File.ReadAllText(path);
                    var dto = JsonUtility.FromJson<InventorySaveData>(json);
                    if (dto == null) return new InventoryData(initialize: true);
                    return ConvertToInventoryData(dto);
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[JsonInventoryRepository] Load failed for client {clientId}: {ex.Message}. Returning empty inventory.");
                    return new InventoryData(initialize: true);
                }
            }
        }

        public void Save(ulong clientId, InventoryData inventory)
        {
            var path = GetPath(clientId);
            var dto = ConvertToSaveData(clientId, inventory);
            lock (_ioLock)
            {
                try
                {
                    var json = JsonUtility.ToJson(dto, prettyPrint: false);
                    File.WriteAllText(path, json);
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[JsonInventoryRepository] Save failed for client {clientId}: {ex.Message}");
                }
            }
        }

        public void Delete(ulong clientId)
        {
            var path = GetPath(clientId);
            lock (_ioLock)
            {
                if (File.Exists(path))
                {
                    try { File.Delete(path); }
                    catch (Exception ex) { Debug.LogError($"[JsonInventoryRepository] Delete failed: {ex.Message}"); }
                }
            }
        }

        // ============ Converters ============

        private static InventorySaveData ConvertToSaveData(ulong clientId, InventoryData inv)
        {
            var dto = new InventorySaveData
            {
                clientId = clientId,
                savedAtUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            };
            // InventoryData exposes GetIdsForType(ItemType). For each ItemType, copy list.
            foreach (ItemType t in System.Enum.GetValues(typeof(ItemType)))
            {
                var ids = inv.GetIdsForType(t);
                if (ids == null) continue;
                var qtys = inv.GetQuantitiesForType(t);
                switch (t)
                {
                    case ItemType.Resources: dto.resourceIds.AddRange(ids); AddQtys(dto.resourceQtys, qtys, ids.Count); break;
                    case ItemType.Equipment: dto.equipmentIds.AddRange(ids); AddQtys(dto.equipmentQtys, qtys, ids.Count); break;
                    case ItemType.Food: dto.foodIds.AddRange(ids); AddQtys(dto.foodQtys, qtys, ids.Count); break;
                    case ItemType.Fuel: dto.fuelIds.AddRange(ids); AddQtys(dto.fuelQtys, qtys, ids.Count); break;
                    case ItemType.Antigrav: dto.antigravIds.AddRange(ids); AddQtys(dto.antigravQtys, qtys, ids.Count); break;
                    case ItemType.Meziy: dto.meziyIds.AddRange(ids); AddQtys(dto.meziyQtys, qtys, ids.Count); break;
                    case ItemType.Medical: dto.medicalIds.AddRange(ids); AddQtys(dto.medicalQtys, qtys, ids.Count); break;
                    case ItemType.Tech:
                    {
                        dto.techIds.AddRange(ids);
                        AddQtys(dto.techQtys, qtys, ids.Count);
                        var instIds = inv.GetInstanceIdsForType(ItemType.Tech);
                        for (int i = 0; i < ids.Count; i++)
                            dto.techInstanceIds.Add(instIds != null && i < instIds.Count ? instIds[i] : 0);
                        break;
                    }
                    case ItemType.Key:
                        dto.keyIds.AddRange(ids);
                        dto.keyInstanceIds.AddRange(inv.GetKeyInstanceIds());
                        break;
                }
            }
            return dto;
        }

        /// <summary>T-INV-STACK01: копируем количества (при отсутствии — 1 шт.).</summary>
        private static void AddQtys(List<int> target, List<int> qtys, int idsCount)
        {
            for (int i = 0; i < idsCount; i++)
                target.Add(qtys != null && i < qtys.Count && qtys[i] > 0 ? qtys[i] : 1);
        }

        private static InventoryData ConvertToInventoryData(InventorySaveData dto)
        {
            var inv = new InventoryData(initialize: true);
            if (dto.resourceIds != null) AddStacks(inv, ItemType.Resources, dto.resourceIds, dto.resourceQtys);
            if (dto.equipmentIds != null) AddStacks(inv, ItemType.Equipment, dto.equipmentIds, dto.equipmentQtys);
            if (dto.foodIds != null) AddStacks(inv, ItemType.Food, dto.foodIds, dto.foodQtys);
            if (dto.fuelIds != null) AddStacks(inv, ItemType.Fuel, dto.fuelIds, dto.fuelQtys);
            if (dto.antigravIds != null) AddStacks(inv, ItemType.Antigrav, dto.antigravIds, dto.antigravQtys);
            if (dto.meziyIds != null) AddStacks(inv, ItemType.Meziy, dto.meziyIds, dto.meziyQtys);
            if (dto.medicalIds != null) AddStacks(inv, ItemType.Medical, dto.medicalIds, dto.medicalQtys);
            if (dto.techIds != null) AddStacks(inv, ItemType.Tech, dto.techIds, dto.techQtys);
            // T-COMP03: восстановить instanceId Tech-слотов (если сейв старый — нули).
            if (dto.techIds != null && dto.techInstanceIds != null)
            {
                int n = System.Math.Min(dto.techIds.Count, dto.techInstanceIds.Count);
                for (int i = 0; i < n; i++)
                {
                    if (dto.techInstanceIds[i] > 0)
                        inv.SetInstanceIdAt(ItemType.Tech, i, dto.techInstanceIds[i]);
                }
            }
            // T-KEY-07: Key type — параллельные keyIds + keyInstanceIds
            if (dto.keyIds != null && dto.keyInstanceIds != null)
            {
                int n = System.Math.Min(dto.keyIds.Count, dto.keyInstanceIds.Count);
                for (int i = 0; i < n; i++)
                    inv.AddKeyItem(dto.keyIds[i], dto.keyInstanceIds[i]);
            }
            return inv;
        }

        /// <summary>
        /// T-INV-STACK01: восстановить стеки. Каждый id — отдельный стек (порядок сохраняется),
        /// количество из параллельного списка; старые сейвы без qtys → 1 шт.
        /// </summary>
        private static void AddStacks(InventoryData inv, ItemType type, List<int> ids, List<int> qtys)
        {
            for (int i = 0; i < ids.Count; i++)
            {
                int qty = qtys != null && i < qtys.Count && qtys[i] > 0 ? qtys[i] : 1;
                // maxStack = qty: каждый id — уже готовый стек, склеивать при загрузке не нужно.
                inv.AddItem(type, ids[i], qty, qty);
            }
        }
    }
}
