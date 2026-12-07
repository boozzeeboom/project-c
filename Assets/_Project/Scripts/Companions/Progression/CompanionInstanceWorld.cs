using System;
using System.Collections.Generic;
using System.IO;
using ProjectC.Items;
using UnityEngine;

namespace ProjectC.Companions
{
    /// <summary>
    /// T-COMP03: серверный экземпляр скрафченного компаньона. instanceId кладётся
    /// в слот инвентаря (ItemType.Tech) и переживает drop/pickup, поэтому у каждого
    /// предмета свои статы и внешний вид.
    /// </summary>
    public sealed class CompanionInstance
    {
        public int instanceId;
        public ulong ownerClientId;
        public int itemId;
        public string archetypeKey;
        public CompanionRarity rarity;
        public int quality;
        public long seed;
        public string displayName;
        public CompanionBonusSet bonuses;
        public int hueShiftDeg;
        public int accentHueShiftDeg;
        public int scaleBps = 10000;
        public int glowBps = 10000;
        public int paintVariant;
        public int audioPitchBps = 10000;
        public long createdUnix;
    }

    [Serializable]
    public class CompanionInstanceSaveEntry
    {
        public int instanceId;
        public int itemId;
        public string archetypeKey;
        public int rarity;
        public int quality;
        public long seed;
        public string displayName;
        public int hueShiftDeg;
        public int accentHueShiftDeg;
        public int scaleBps;
        public int glowBps;
        public int paintVariant;
        public int audioPitchBps;
        public long createdUnix;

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
        public int hullRepairHundredths;
        public int hullMaxBps;
        public int shipArmor;
        public int shipSpeedBps;
        public int fuelEfficiencyBps;
        public int cargoCapacity;
        public int companionPowerBps;
    }

    [Serializable]
    public class CompanionInstanceSaveData
    {
        public int schemaVersion = 1;
        public ulong clientId;
        public long savedAtUnix;
        public List<CompanionInstanceSaveEntry> instances = new List<CompanionInstanceSaveEntry>();
    }

    /// <summary>
    /// T-COMP03: глобальный реестр инстансов (сервер) + per-player JSON-персистентность.
    /// Файл: Application.persistentDataPath/companions_&lt;clientId&gt;.json.
    /// </summary>
    public static class CompanionInstanceWorld
    {
        private static readonly Dictionary<int, CompanionInstance> _byId = new Dictionary<int, CompanionInstance>();
        private static readonly HashSet<ulong> _loadedPlayers = new HashSet<ulong>();
        private static int _nextId = 1;
        private static int _counter;

        public static int Count => _byId.Count;

        public static void EnsureInitialized()
        {
            if (_nextId < 1) _nextId = 1;
        }

        public static CompanionInstance CreateCrafted(
            ulong clientId,
            CompanionArchetype archetype,
            int itemId,
            long seed,
            float effectiveInt)
        {
            EnsureInitialized();
            if (archetype == null) return null;

            var result = CompanionVariationGenerator.Roll(archetype, seed, effectiveInt, itemId);
            var instance = FromResult(clientId, itemId, result);
            _byId[instance.instanceId] = instance;

            CompanionBonusService.Invalidate(clientId);
            SavePlayer(clientId);

            if (Debug.isDebugBuild)
                Debug.Log($"[Companions] Crafted {instance.displayName} instanceId={instance.instanceId} owner={clientId}");
            return instance;
        }

        public static CompanionInstance FromResult(ulong clientId, int itemId, CompanionVariationResult result)
        {
            var instance = new CompanionInstance
            {
                instanceId = AllocateId(),
                ownerClientId = clientId,
                itemId = itemId,
                archetypeKey = result.archetypeKey ?? "",
                rarity = result.rarity,
                quality = result.quality,
                seed = result.seed,
                displayName = result.displayName ?? "",
                bonuses = result.bonuses,
                hueShiftDeg = result.hueShiftDeg,
                accentHueShiftDeg = result.accentHueShiftDeg,
                scaleBps = result.scaleBps,
                glowBps = result.glowBps,
                paintVariant = result.paintVariant,
                audioPitchBps = result.audioPitchBps,
                createdUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            };
            return instance;
        }

        public static bool TryGet(int instanceId, out CompanionInstance instance)
        {
            return _byId.TryGetValue(instanceId, out instance) && instance != null;
        }

        public static List<CompanionInstance> GetForPlayer(ulong clientId)
        {
            var list = new List<CompanionInstance>();
            foreach (var kv in _byId)
                if (kv.Value != null && kv.Value.ownerClientId == clientId)
                    list.Add(kv.Value);
            return list;
        }

        /// <summary>Активные компаньоны в порядке слотов инвентаря (до maxCount).</summary>
        public static List<CompanionInstance> GetInventoryInstances(ulong clientId, int maxCount)
        {
            var list = new List<CompanionInstance>();
            var inv = InventoryWorld.Instance;
            if (inv == null || maxCount <= 0) return list;

            var data = inv.GetOrCreate(clientId);
            var ids = data.GetInstanceIdsForType(ItemType.Tech);
            if (ids == null) return list;

            for (int i = 0; i < ids.Count && list.Count < maxCount; i++)
            {
                int instanceId = ids[i];
                if (instanceId <= 0) continue;
                if (!TryGet(instanceId, out var instance) || instance == null) continue;
                if (instance.ownerClientId != clientId) continue;
                if (instance.itemId > 0 && !(inv.GetItemDefinition(instance.itemId) is CompanionItemData))
                    continue;
                list.Add(instance);
            }
            return list;
        }

        /// <summary>Передать инстанс другому владельцу (pickup после drop/передачи).</summary>
        public static bool Transfer(int instanceId, ulong newOwnerClientId)
        {
            if (!_byId.TryGetValue(instanceId, out var instance) || instance == null) return false;
            if (instance.ownerClientId == newOwnerClientId) return true;

            ulong oldOwner = instance.ownerClientId;
            instance.ownerClientId = newOwnerClientId;
            CompanionBonusService.Invalidate(oldOwner);
            CompanionBonusService.Invalidate(newOwnerClientId);
            SavePlayer(oldOwner);
            SavePlayer(newOwnerClientId);
            return true;
        }

        public static void InvalidateOwner(int instanceId, ulong clientId)
        {
            if (instanceId > 0 && _byId.TryGetValue(instanceId, out var instance) && instance != null)
                instance.ownerClientId = clientId;
        }

        // ============================================================
        // Persistence
        // ============================================================

        private static string PathFor(ulong clientId)
        {
            return Path.Combine(Application.persistentDataPath, $"companions_{clientId}.json");
        }

        public static void LoadPlayer(ulong clientId)
        {
            if (_loadedPlayers.Contains(clientId)) return;
            _loadedPlayers.Add(clientId);

            // При переподключении в том же процессе — перечитываем файл.
            var stale = new List<int>();
            foreach (var kv in _byId)
                if (kv.Value != null && kv.Value.ownerClientId == clientId)
                    stale.Add(kv.Key);
            for (int i = 0; i < stale.Count; i++) _byId.Remove(stale[i]);

            string path = PathFor(clientId);
            if (!File.Exists(path))
            {
                CompanionBonusService.Invalidate(clientId);
                return;
            }

            try
            {
                string json = File.ReadAllText(path);
                var data = JsonUtility.FromJson<CompanionInstanceSaveData>(json);
                if (data?.instances != null)
                {
                    for (int i = 0; i < data.instances.Count; i++)
                    {
                        var instance = FromSave(data.instances[i], clientId);
                        if (instance == null) continue;
                        _byId[instance.instanceId] = instance;
                        if (instance.instanceId >= _nextId) _nextId = instance.instanceId + 1;
                    }
                }
                if (Debug.isDebugBuild)
                    Debug.Log($"[Companions] Loaded {data?.instances?.Count ?? 0} instances for client {clientId}");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Companions] Load failed for client {clientId}: {ex.Message}");
            }

            CompanionBonusService.Invalidate(clientId);
        }

        public static void SavePlayer(ulong clientId)
        {
            if (!Application.isPlaying) return;
            try
            {
                var data = new CompanionInstanceSaveData
                {
                    clientId = clientId,
                    savedAtUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                };
                foreach (var kv in _byId)
                {
                    if (kv.Value == null || kv.Value.ownerClientId != clientId) continue;
                    data.instances.Add(ToSave(kv.Value));
                }
                File.WriteAllText(PathFor(clientId), JsonUtility.ToJson(data));
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Companions] Save failed for client {clientId}: {ex.Message}");
            }
        }

        public static void SaveAll()
        {
            var owners = new HashSet<ulong>();
            foreach (var kv in _byId)
                if (kv.Value != null) owners.Add(kv.Value.ownerClientId);
            foreach (ulong owner in owners) SavePlayer(owner);
        }

        public static void Clear()
        {
            _byId.Clear();
            _loadedPlayers.Clear();
            _nextId = 1;
            _counter = 0;
        }

        private static int AllocateId()
        {
            int id = _nextId++;
            while (_byId.ContainsKey(id)) id = _nextId++;
            if (id <= 0) id = ++_counter;
            return id;
        }

        private static CompanionInstanceSaveEntry ToSave(CompanionInstance i)
        {
            return new CompanionInstanceSaveEntry
            {
                instanceId = i.instanceId,
                itemId = i.itemId,
                archetypeKey = i.archetypeKey ?? "",
                rarity = (int)i.rarity,
                quality = i.quality,
                seed = i.seed,
                displayName = i.displayName ?? "",
                hueShiftDeg = i.hueShiftDeg,
                accentHueShiftDeg = i.accentHueShiftDeg,
                scaleBps = i.scaleBps,
                glowBps = i.glowBps,
                paintVariant = i.paintVariant,
                audioPitchBps = i.audioPitchBps,
                createdUnix = i.createdUnix,
                maxHealth = i.bonuses.maxHealth,
                healthRegenHundredths = i.bonuses.healthRegenHundredths,
                moveSpeedBps = i.bonuses.moveSpeedBps,
                armor = i.bonuses.armor,
                strength = i.bonuses.strength,
                dexterity = i.bonuses.dexterity,
                intelligence = i.bonuses.intelligence,
                craftSpeedBps = i.bonuses.craftSpeedBps,
                lootChanceBps = i.bonuses.lootChanceBps,
                damageBps = i.bonuses.damageBps,
                hullRepairHundredths = i.bonuses.hullRepairHundredths,
                hullMaxBps = i.bonuses.hullMaxBps,
                shipArmor = i.bonuses.shipArmor,
                shipSpeedBps = i.bonuses.shipSpeedBps,
                fuelEfficiencyBps = i.bonuses.fuelEfficiencyBps,
                cargoCapacity = i.bonuses.cargoCapacity,
                companionPowerBps = i.bonuses.companionPowerBps,
            };
        }

        private static CompanionInstance FromSave(CompanionInstanceSaveEntry e, ulong owner)
        {
            if (e == null || e.instanceId <= 0) return null;
            return new CompanionInstance
            {
                instanceId = e.instanceId,
                ownerClientId = owner,
                itemId = e.itemId,
                archetypeKey = e.archetypeKey ?? "",
                rarity = CompanionRarityInfo.Clamp(e.rarity),
                quality = Mathf.Clamp(e.quality, 1, 100),
                seed = e.seed,
                displayName = e.displayName ?? "",
                bonuses = new CompanionBonusSet
                {
                    maxHealth = e.maxHealth,
                    healthRegenHundredths = e.healthRegenHundredths,
                    moveSpeedBps = e.moveSpeedBps,
                    armor = e.armor,
                    strength = e.strength,
                    dexterity = e.dexterity,
                    intelligence = e.intelligence,
                    craftSpeedBps = e.craftSpeedBps,
                    lootChanceBps = e.lootChanceBps,
                    damageBps = e.damageBps,
                    hullRepairHundredths = e.hullRepairHundredths,
                    hullMaxBps = e.hullMaxBps,
                    shipArmor = e.shipArmor,
                    shipSpeedBps = e.shipSpeedBps,
                    fuelEfficiencyBps = e.fuelEfficiencyBps,
                    cargoCapacity = e.cargoCapacity,
                    companionPowerBps = e.companionPowerBps,
                },
                hueShiftDeg = e.hueShiftDeg,
                accentHueShiftDeg = e.accentHueShiftDeg,
                scaleBps = e.scaleBps <= 0 ? 10000 : e.scaleBps,
                glowBps = e.glowBps <= 0 ? 10000 : e.glowBps,
                paintVariant = e.paintVariant,
                audioPitchBps = e.audioPitchBps <= 0 ? 10000 : e.audioPitchBps,
                createdUnix = e.createdUnix,
            };
        }
    }
}
