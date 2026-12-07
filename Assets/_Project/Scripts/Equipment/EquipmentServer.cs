// Project C: Character Progression — T-P09
// EquipmentServer: NetworkBehaviour RPC hub для equip/unequip. Scene-placed в BootstrapScene.
// Design: docs/Character/05_CLOTHING_AND_MODULES.md §4, docs/Character/08_ROADMAP.md T-P09
//
// Pattern: копия GatheringServer (T-G03) + InventoryServer для RPC hub + rate limit.
//
// RPCs (client→server):
//   - RequestEquipRpc(int itemId, EquipSlot slot) — RequestEquip
//   - RequestUnequipRpc(EquipSlot slot)            — RequestUnequip
// Server→client (TargetRPCs через NetworkPlayer):
//   - ReceiveEquipResultTargetRpc(EquipResultDto result)   — T-P10 stub
//   - ReceiveEquipmentSnapshotTargetRpc(EquipmentSnapshotDto snapshot) — T-P10 stub
// Stub: используем reflection для null-safe call (T-P10 NMC auto-spawn + actual RPCs).
//
// Cross-NetworkObject deps:
//   - EquipmentWorld (T-P09, same script)             — primary
//   - InventoryWorld (existing)                       — item ownership check
//   - StatsServer.Instance (T-P05)                    — RecomputeAndSendSnapshot после equip
//   - SkillsWorld (T-P13)                             — skill requirements (null-safe в T-P09)

using System;
using System.Collections.Generic;
using ProjectC.Equipment.Dto;
using ProjectC.Player;
using Unity.Netcode;
using UnityEngine;

namespace ProjectC.Equipment
{
    public class EquipmentServer : NetworkBehaviour
    {
        public static EquipmentServer Instance { get; private set; }

        [Header("Rate limit")]
        [Tooltip("Max equip/unequip ops per second per client. Anti-spam.")]
        [SerializeField, Min(1)] private int _maxOpsPerSec = 5;

        // Rate limit state: clientId → next allowed time
        private readonly Dictionary<ulong, float> _nextAllowedTimePerClient = new Dictionary<ulong, float>();

        private EquipmentWorld _world;

        public override void OnNetworkSpawn()
        {
            if (!IsServer) return;
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[EquipmentServer] Duplicate instance detected, replacing.");
            }
            Instance = this;
            _world = new EquipmentWorld();

            // Persistence: load the saved equipment state and push the initial snapshot on connect.
            if (NetworkManager.Singleton != null)
            {
                NetworkManager.Singleton.OnClientConnectedCallback += HandleClientConnectedForPersistence;
            }

            // SESSION 2: auto-register ClothingItemData/ModuleItemData assets в InventoryWorld._itemDatabase.
            // Раньше .asset'ы в Resources/Items/Clothing и /Modules НЕ попадали в _itemDatabase автоматически
            // (только из Resources/Items/Items_* которые ItemData не ClothingItemData). Вручную регистрируем.
            RegisterEquipmentAssets();

            if (Debug.isDebugBuild)
            {
                Debug.Log($"[EquipmentServer] OnNetworkSpawn — IsServer=true, rateLimit={_maxOpsPerSec}ops/sec");
            }
        }

        /// <summary>
        /// R2: гарантировать что все ClothingItemData/ModuleItemData/WeaponItemData
        /// зарегистрированы в InventoryWorld._itemDatabase.
        /// Использует публичный API (RegisterIfMissing) вместо reflection-хака.
        /// ItemRegistry — основной источник; эта подгрузка — страховка если ItemRegistry не полон.
        /// </summary>
        private void RegisterEquipmentAssets()
        {
            try
            {
                var inv = ProjectC.Items.InventoryWorld.Instance;
                if (inv == null) return;

                int registered = 0;
                var equipFolders = new[] {
                    "Items/Clothing",
                    "Items/Modules",
                    "Items/Equipment",
                    "Items/Weapons",
                };
                foreach (var folder in equipFolders)
                {
                    // ClothingItemData
                    foreach (var c in Resources.LoadAll<ProjectC.Equipment.ClothingItemData>(folder))
                    {
                        if (c == null) continue;
                        if (inv.RegisterIfMissing(c) >= 0) registered++;
                    }
                    // ModuleItemData
                    foreach (var m in Resources.LoadAll<ProjectC.Equipment.ModuleItemData>(folder))
                    {
                        if (m == null) continue;
                        if (inv.RegisterIfMissing(m) >= 0) registered++;
                    }
                    // WeaponItemData
                    foreach (var w in Resources.LoadAll<ProjectC.Equipment.WeaponItemData>(folder))
                    {
                        if (w == null) continue;
                        if (inv.RegisterIfMissing(w) >= 0) registered++;
                    }
                }
                if (Debug.isDebugBuild && registered > 0)
                {
                    Debug.Log($"[EquipmentServer] Registered {registered} equipment assets (R2: public API)");
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[EquipmentServer] RegisterEquipmentAssets failed: {ex.Message}");
            }
        }

        private void HandleClientConnectedForPersistence(ulong clientId)
        {
            if (!IsServer) return;

            bool loaded = ProjectC.Stats.StatsServer.Instance != null
                && ProjectC.Stats.StatsServer.Instance.LoadEquipmentForPlayer(clientId);

            if (Debug.isDebugBuild)
            {
                Debug.Log($"[EquipmentServer] Equipment persistence load: client={clientId}, loaded={loaded}");
            }

            SendEquipmentSnapshotToOwner(clientId);
        }

        public override void OnNetworkDespawn()
        {
            if (!IsServer) return;
            EquipmentWorld.Reset();
            if (Instance == this) Instance = null;
            if (NetworkManager.Singleton != null)
            {
                NetworkManager.Singleton.OnClientConnectedCallback -= HandleClientConnectedForPersistence;
            }
        }

        // === Rate limit ===

        private bool RateLimit(ulong clientId)
        {
            float now = Time.unscaledTime;
            if (_nextAllowedTimePerClient.TryGetValue(clientId, out var next) && now < next)
            {
                if (Debug.isDebugBuild)
                {
                    Debug.Log($"[EquipmentServer] Rate limit hit for client {clientId}, retry in {next - now:F2}s");
                }
                return false;
            }
            _nextAllowedTimePerClient[clientId] = now + 1f / _maxOpsPerSec;
            return true;
        }

        /// <summary>
        /// R2: itemId снапшота может не совпадать с ключом базы предметов (старые сейвы, миграции).
        /// Как и в unequip, при промахе ищем подходящий предмет по слоту — для одежды и модулей.
        /// </summary>
        private static int ResolveEquippedDefinitionId(ProjectC.Items.InventoryWorld inv, int itemId, EquipSlot slot)
        {
            if (inv == null || inv.GetItemDefinition(itemId) != null) return itemId;
            foreach (var kvp in inv.GetAllItems())
            {
                if (kvp.Value is ProjectC.Equipment.ClothingItemData c && c.slot == slot) return kvp.Key;
                if (kvp.Value is ProjectC.Equipment.ModuleItemData m && m.slot == slot) return kvp.Key;
            }
            return itemId;
        }

        // === Client → Server RPCs ===

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestEquipRpc(int itemId, EquipSlot slot, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!RateLimit(clientId))
            {
                SendEquipResult(clientId, EquipResultDto.Denied("Слишком быстро"));
                return;
            }

            if (!_world.TryEquip(clientId, itemId, slot, out var reason))
            {
                SendEquipResult(clientId, EquipResultDto.Denied(reason));
                return;
            }

            // SESSION 2 refactor: equip = move from inventory to equipment slot.
            // Без RemoveItems item дублировался бы в инвентаре (плохо).
            var inv = ProjectC.Items.InventoryWorld.Instance;
            if (inv != null)
            {
                // R2: resolve correctId через публичный API если itemId не в базе
                int correctId = itemId;
                if (inv.GetItemDefinition(itemId) == null)
                {
                    foreach (var kvp in inv.GetAllItems())
                    {
                        if (kvp.Value is ProjectC.Equipment.ClothingItemData c && c.slot == slot) { correctId = kvp.Key; break; }
                        else if (kvp.Value is ProjectC.Equipment.ModuleItemData m && m.slot == slot) { correctId = kvp.Key; break; }
                    }
                }
                var result = inv.RemoveItems(clientId, correctId, ProjectC.Items.ItemType.Equipment, 1);
                if (Debug.isDebugBuild)
                {
                    Debug.Log($"[EquipmentServer] Equip → RemoveItems: client={clientId} origId={itemId} correctId={correctId} code={result.code} msg={result.message}");
                }
            }

            ProjectC.Stats.StatsServer.Instance?.SaveCharacter(clientId);
            SendEquipResult(clientId, EquipResultDto.Equipped(itemId, slot));
            // Recompute effective stats (after equip) — StatsServer T-P05 hook
            TriggerStatsRecompute(clientId);
            SendEquipmentSnapshotToOwner(clientId);
        }

        /// <summary>
        /// T-CN-EQUIP03: надеть предмет с заменой за одну серверную операцию — двойной клик по предмету
        /// в багаже Cloudy Navigator или дроп на занятый слот. Прежний предмет возвращается в багаж.
        /// Отдельный RPC нужен потому, что пара RequestUnequipRpc + RequestEquipRpc упирается в лимит
        /// 5 операций/с, и второй запрос сервер отверг бы как «Слишком быстро».
        /// </summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestEquipReplacingRpc(int itemId, EquipSlot slot, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!RateLimit(clientId))
            {
                SendEquipResult(clientId, EquipResultDto.Denied("Слишком быстро"));
                return;
            }

            if (!_world.TryEquipReplacing(clientId, itemId, slot, out int previousItemId, out var reason))
            {
                SendEquipResult(clientId, EquipResultDto.Denied(reason));
                return;
            }

            var inv = ProjectC.Items.InventoryWorld.Instance;
            if (inv != null)
            {
                // Сначала возвращаем прежний предмет в багаж: если места нет, слот откатывается и игрок
                // ничего не теряет. Новый предмет ещё не списан — он лежит в багаже.
                if (previousItemId > 0)
                {
                    int prevCorrectId = ResolveEquippedDefinitionId(inv, previousItemId, slot);
                    var added = inv.AddItemDirect(clientId, prevCorrectId, ProjectC.Items.ItemType.Equipment);
                    if (added.code != (byte)ProjectC.Items.Dto.InventoryResultCode.Ok)
                    {
                        var rollback = _world.GetOrCreateEquipment(clientId);
                        rollback.SetItem(slot, previousItemId);
                        _world.SetEquipment(clientId, rollback);
                        SendEquipResult(clientId, EquipResultDto.Denied(added.message));
                        return;
                    }
                    if (Debug.isDebugBuild)
                    {
                        Debug.Log($"[EquipmentServer] Replace → AddItemDirect: client={clientId} origId={previousItemId} correctId={prevCorrectId}");
                    }
                }

                int correctId = ResolveEquippedDefinitionId(inv, itemId, slot);
                var result = inv.RemoveItems(clientId, correctId, ProjectC.Items.ItemType.Equipment, 1);
                if (Debug.isDebugBuild)
                {
                    Debug.Log($"[EquipmentServer] Replace → RemoveItems: client={clientId} origId={itemId} correctId={correctId} code={result.code} msg={result.message}");
                }
            }

            ProjectC.Stats.StatsServer.Instance?.SaveCharacter(clientId);
            SendEquipResult(clientId, EquipResultDto.Equipped(itemId, slot));
            TriggerStatsRecompute(clientId);
            SendEquipmentSnapshotToOwner(clientId);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestUnequipRpc(EquipSlot slot, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!RateLimit(clientId))
            {
                SendEquipResult(clientId, EquipResultDto.Denied("Слишком быстро"));
                return;
            }

            // Capture itemId BEFORE clearing slot.
            var equip = _world.GetEquipment(clientId);
            int idx = ProjectC.Equipment.EquipmentData.SlotToIndex(slot);
            int itemId = (idx >= 0 && idx < equip.slotItemIds.Length && equip.slotOccupied[idx] == 1) ? equip.slotItemIds[idx] : 0;

            if (!_world.TryUnequip(clientId, slot, out var reason))
            {
                SendEquipResult(clientId, EquipResultDto.Denied(reason));
                return;
            }

            // SESSION 2 refactor: unequip = return item back to inventory.
            // Без AddItemDirect item просто исчезал (плохо).
            if (itemId > 0)
            {
                var inv = ProjectC.Items.InventoryWorld.Instance;
                if (inv != null)
                {
                    // R2: resolve correctId через публичный API
                    int correctId = itemId;
                    if (inv.GetItemDefinition(itemId) == null)
                    {
                        foreach (var kvp in inv.GetAllItems())
                        {
                            if (kvp.Value is ProjectC.Equipment.ClothingItemData c && c.slot == slot) { correctId = kvp.Key; break; }
                            else if (kvp.Value is ProjectC.Equipment.ModuleItemData m && m.slot == slot) { correctId = kvp.Key; break; }
                        }
                    }
                    // SESSION 2: addItem возвращает InventoryResultDto. Проверяем успех.
                    var result = inv.AddItemDirect(clientId, correctId, ProjectC.Items.ItemType.Equipment);
                    if (Debug.isDebugBuild)
                    {
                        Debug.Log($"[EquipmentServer] Unequip → AddItemDirect: client={clientId} origId={itemId} correctId={correctId} code={result.code} msg={result.message}");
                    }
                }
                else
                {
                    Debug.LogWarning("[EquipmentServer] Unequip failed: InventoryWorld.Instance is null");
                }
            }

            ProjectC.Stats.StatsServer.Instance?.SaveCharacter(clientId);
            SendEquipResult(clientId, EquipResultDto.Unequipped(slot));
            TriggerStatsRecompute(clientId);
            SendEquipmentSnapshotToOwner(clientId);
        }

        // === Server → Client (TargetRPCs через NetworkPlayer) ===

        private void SendEquipResult(ulong clientId, EquipResultDto result)
        {
            if (NetworkManager.Singleton == null) return;
            if (!NetworkManager.Singleton.ConnectedClients.TryGetValue(clientId, out var client)) return;
            var netPlayer = client.PlayerObject?.GetComponent<NetworkPlayer>();
            if (netPlayer == null) return;

            // Stub-RPC: T-P10 NMC auto-spawn + actual RPC. В T-P09 ищем через reflection (null-safe).
            var mi = typeof(NetworkPlayer).GetMethod("ReceiveEquipResultTargetRpc");
            if (mi != null)
            {
                var defaultRpcParams = System.Activator.CreateInstance(typeof(RpcParams));
                mi.Invoke(netPlayer, new object[] { result, defaultRpcParams });
            }
            else if (Debug.isDebugBuild)
            {
                Debug.Log($"[EquipmentServer] (T-P09 stub) equip result for {clientId}: code={result.code} slot={result.slot} reason='{result.reason}'");
            }
        }

        private void SendEquipmentSnapshotToOwner(ulong clientId)
        {
            if (NetworkManager.Singleton == null) return;
            if (!NetworkManager.Singleton.ConnectedClients.TryGetValue(clientId, out var client)) return;
            var netPlayer = client.PlayerObject?.GetComponent<NetworkPlayer>();
            if (netPlayer == null) return;

            var equip = _world.GetEquipment(clientId);
            var snap = new EquipmentSnapshotDto { equip = equip };

            var mi = typeof(NetworkPlayer).GetMethod("ReceiveEquipmentSnapshotTargetRpc");
            if (mi != null)
            {
                var defaultRpcParams = System.Activator.CreateInstance(typeof(RpcParams));
                mi.Invoke(netPlayer, new object[] { snap, defaultRpcParams });
            }
            else if (Debug.isDebugBuild)
            {
                int occupied = 0;
                foreach (var _ in snap.equip.EnumerateOccupiedSlots()) occupied++;
                Debug.Log($"[EquipmentServer] (T-P09 stub) equipment snapshot for {clientId}: {occupied} slots occupied");
            }
        }

        /// <summary>
        /// Cross-NetworkObject: после equip/unequip — recompute effective stats в StatsServer.
        /// Null-safe (T-P09 standalone, StatsServer из M1 уже на месте — но reflection fallback).
        /// </summary>
        /// <summary>R5: прямой вызов StatsServer (без reflection).</summary>
        private void TriggerStatsRecompute(ulong clientId)
        {
            ProjectC.Stats.StatsServer.Instance?.RecomputeAndSendSnapshot(clientId);
        }
    }
}
