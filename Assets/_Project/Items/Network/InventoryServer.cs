// =====================================================================================
// InventoryServer.cs — server-authoritative RPC hub для инвентаря (Project C: The Clouds)
// =====================================================================================
// Документация:
//   • docs/dev/INVENTORY_V2_REFACTOR.md — Phase 2 (Network hub)
//
// Назначение: NetworkBehaviour, размещается на [InventoryServer] GameObject в BootstrapScene
// (рядом с [ContractServer] и [MarketServer]). Сервер — single source of truth для инвентаря.
// Клиенты шлют RPC сюда, сервер валидирует, мутирует InventoryWorld, шлёт snapshot+result обратно.
//
// Паттерн скопирован с ContractServer (ProjectC.Trade.Network).
//   • [Rpc(SendTo.Server, RequireOwnership = true)] — все мутации
//   • [Rpc(SendTo.Owner)] через NetworkPlayer — delivery snapshot/result
//   • Rate limit per-client (защита от спама RPC)
//
// MIGRATION NOTE: этот файл ЗАМЕНЯЕТ старый Assets/_Project/Scripts/Core/NetworkInventory.cs.
// Старый остаётся жить ещё 1-2 сессии как safety net (parallel-stack pattern, см.
// unity-v2-subsystem-migration §3). Финальное удаление — в cleanup-сессии.
//
// LEGACY CALLERS (которые надо адаптировать в Phase 2):
//   • Assets/_Project/Scripts/World/Chest/NetworkChestContainer.cs:224
//     — `playerObject.GetComponent<NetworkInventory>()` → `playerObject.GetComponent<InventoryServer>()`
//   • Assets/_Project/Scripts/Core/NetworkInventory.cs:202-228
//     — статические RegisterItem/GetItemId → переехали в InventoryWorld
// =====================================================================================
using System;
using System.Collections.Generic;
using ProjectC.Items.Client;
using ProjectC.Items.Dto;
using Unity.Netcode;
using UnityEngine;
namespace ProjectC.Items.Network
{
    [DisallowMultipleComponent]
    public class InventoryServer : NetworkBehaviour
    {
        public static InventoryServer Instance { get; private set; }
        [Header("Settings")]
        [SerializeField] private int maxSlots = 32;
        [SerializeField] private int maxOpsPerMinute = 60;   // rate limit per-client
        [Header("Drop (Phase 10)")]
        [Tooltip("Prefab PickupItem для server-spawn при drop. Должен иметь NetworkObject + PickupItem компоненты. Регистрируется в NetworkManager.NetworkConfig.Prefabs.")]
        [SerializeField] private GameObject _dropPickupPrefab;
        // ============================================================
        // Server-side state
        // ============================================================
        // Per-client rate-limit timestamps (для RPC spam protection)
        private readonly Dictionary<ulong, List<float>> _opTimestamps = new Dictionary<ulong, List<float>>();
        // Локальный кэш ItemData (на клиенте нужен для UI — отображать icon, name)
        // На сервере дублирует InventoryWorld._itemDatabase.
        private readonly Dictionary<int, ItemData> _itemCache = new Dictionary<int, ItemData>();
        // ============================================================
        // Public read-only API (для клиентского UI через InventoryClientState)
        // ============================================================
        /// <summary>Получить ItemData из локального кэша (для UI: icon, name, maxStack).</summary>
        public ItemData GetCachedDefinition(int itemId)
        {
            if (_itemCache.TryGetValue(itemId, out var d)) return d;
            // Fallback: запросим у World (на случай если кэш пуст)
            return InventoryWorld.Instance?.GetItemDefinition(itemId);
        }
        // ============================================================
        // Server APIs (legacy — вызывается из NetworkChestContainer, и т.д.)
        // ============================================================
        /// <summary>
        /// Добавить предмет напрямую на сервере. Используется NetworkChestContainer после открытия сундука.
        /// </summary>
        public bool AddItem(ulong clientId, int itemId, ItemType itemType)
        {
            if (!IsServer) return false;
            if (InventoryWorld.Instance == null) return false;
            var result = itemType == ItemType.Key
                ? InventoryWorld.Instance.AddKeyItemDirect(clientId, itemId)
                : InventoryWorld.Instance.AddItemDirect(clientId, itemId, itemType);
            if (result.IsSuccess)
            {
                // Отправим snapshot клиенту
                SendSnapshot(clientId, null);
            }
            return result.IsSuccess;
        }

        // ============================================================
        // T-ADM-10: выдача предметов из админ-панели
        // ============================================================
        /// <summary>
        /// Серверная выдача N штук предмета игроку (админ-панель).
        /// itemId &lt;= 0 → резолв по assetName (экипировка вне ItemRegistry,
        /// id у неё появляется только в runtime-базе InventoryWorld).
        /// Тип берём из определения, а не из запроса клиента.
        /// </summary>
        public string AdminGiveItem(ulong clientId, int itemId, string assetName, int count)
        {
            if (!IsServer) return "not server";
            var world = InventoryWorld.Instance;
            if (world == null) return "InventoryWorld нет";

            ItemData definition = itemId > 0 ? world.GetItemDefinition(itemId) : null;
            int resolvedId = itemId;
            if (definition == null && !string.IsNullOrEmpty(assetName))
            {
                foreach (var kv in world.GetAllItems())
                {
                    if (kv.Value != null && kv.Value.name == assetName)
                    {
                        definition = kv.Value;
                        resolvedId = kv.Key;
                        break;
                    }
                }
            }
            if (definition == null && !string.IsNullOrEmpty(assetName))
            {
                // Equipment assets регистрируются EquipmentServer'ом; если он ещё не успел
                // (порядок OnNetworkSpawn) — грузим по имени ассета из известных папок.
                var folders = new[] { "Items/Equipment", "Items/Weapons", "Items/Clothing", "Items/Modules" };
                for (int i = 0; i < folders.Length && definition == null; i++)
                {
                    var loaded = Resources.Load<ItemData>(folders[i] + "/" + assetName);
                    if (loaded == null) continue;
                    definition = loaded;
                    resolvedId = world.RegisterIfMissing(loaded);
                }
            }
            if (definition == null)
                return $"предмет не найден (id={itemId}, asset='{assetName}')";

            count = Mathf.Clamp(count, 1, 500);
            if (definition.itemType == ItemType.Key) count = 1;

            int granted = 0;
            string lastError = null;
            for (int i = 0; i < count; i++)
            {
                var result = definition.itemType == ItemType.Key
                    ? world.AddKeyItemDirect(clientId, resolvedId)
                    : world.AddItemDirect(clientId, resolvedId, definition.itemType);
                if (!result.IsSuccess)
                {
                    lastError = result.message;
                    break;
                }
                granted++;
            }

            if (granted > 0) SendSnapshot(clientId, null);
            if (granted == 0)
                return $"ошибка: {lastError ?? "unknown"}";
            string suffix = lastError != null ? $" (стоп: {lastError})" : string.Empty;
            return $"+{granted}×{definition.itemName}{suffix}";
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestAdminGiveItemRpc(int itemId, string assetName, int count, RpcParams rpcParams = default)
        {
            if (!IsServer) return;
            ulong clientId = rpcParams.Receive.SenderClientId;
            string report = AdminGiveItem(clientId, itemId, assetName, count);
            Debug.Log($"[InventoryServer][Admin] give: client={clientId} {report}");
        }

        // ============================================================
        // CLIENT RPCs — RequestXxx
        // ============================================================
        /// <summary>Клиент хочет подобрать предмет в мире. Только Owner.
        /// T-KEY-05: instanceId для Key-предметов (0 для обычных).
        /// T-INV-STACK01: quantity — сколько шт. подбирается (дропнутый стек).</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestPickupRpc(int itemId, byte typeByte, int instanceId, Vector3 worldPos, int quantity, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!CheckRateLimit(clientId)) return;
            // T-KEY-08: guard дубликата по instanceId (у разных кораблей может быть одинаковый itemId,
            // но instanceId — уникальный).
            if (instanceId > 0 && (ItemType)typeByte == ItemType.Key)
            {
                if (InventoryWorld.Instance.HasKeyInstance(clientId, instanceId))
                {
                    SendResult(clientId, FailResult(InventoryResultCode.ItemNotFound));
                    return;
                }
            }
            // Найти игрока для distance validation
            var nm = NetworkManager.Singleton;
            if (nm == null) { SendResult(clientId, FailResult(InventoryResultCode.InternalError)); return; }
            var playerObj = nm.SpawnManager.GetPlayerNetworkObject(clientId);
            if (playerObj == null) { SendResult(clientId, FailResult(InventoryResultCode.NoPermission)); return; }
            Vector3 playerPos = playerObj.transform.position;
            var result = InventoryWorld.Instance.TryPickup(clientId, itemId, (ItemType)typeByte, worldPos, playerPos, instanceId, quantity);
            if (result.IsSuccess)
                {
                // T-KEY-05: если Key-предмет с instanceId — передаём владение игроку
                if (instanceId > 0 && (ItemType)typeByte == ItemType.Key)
                {
                    // T-KEY-07: обновляем instanceId в слоте инвентаря (чтобы UI знал, какой это корабль)
                    InventoryWorld.Instance.UpdateKeySlotInstanceId(clientId, instanceId);
                                        // T-KEY-09: прямой вызов (без reflection)
                                        if (ProjectC.Ship.Key.KeyRodInstanceWorld.IsInitialized)
                                        {
                                            // T-KEY-09 fix: UpdateState(Active) перед TransferInstance —
                                            // TransferInstance проверяет state == Active (строки 308-312).
                                            ProjectC.Ship.Key.KeyRodInstanceWorld.UpdateState(instanceId,
                                                ProjectC.Ship.Key.KeyRodInstanceState.Active);
                                            bool ok = ProjectC.Ship.Key.KeyRodInstanceWorld.TransferInstance(instanceId,
                                                System.UInt64.MaxValue /* OWNER_NONE */, clientId);
                        if (ok)
                        {
                            Debug.Log($"[InventoryServer] Pickup Key: TransferInstance(id={instanceId}, NONE→{clientId})");
                        }
                        else
                        {
                            Debug.LogWarning($"[InventoryServer] Pickup Key: TransferInstance FAILED for instanceId={instanceId}");
                        }
                    }
                }
                SendSnapshot(clientId, null);
            }
            SendResult(clientId, result);
        }
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestDropRpc(int slotIndex, int quantity, Vector3 worldPos, Vector3 playerPos, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!CheckRateLimit(clientId)) return;
            var result = InventoryWorld.Instance.TryDrop(clientId, slotIndex, quantity, worldPos, playerPos);
            if (result.IsSuccess)
            {
                // Spawn PickupItem в мире (server-side)
                if (_dropPickupPrefab == null)
                {
                    Debug.LogError("[InventoryServer] CRITICAL: dropPickupPrefab не задан! Drop не создаёт PickupItem в мире.");
                }
                else
                {
                    var itemData = InventoryWorld.Instance.GetItemDefinition(result.itemId);
                    if (itemData == null)
                    {
                        Debug.LogError($"[InventoryServer] Drop: itemData for id={result.itemId} not found");
                    }
                    else
                    {
                        var go = Instantiate(_dropPickupPrefab, worldPos, Quaternion.identity);
                        var pickup = go.GetComponent<ProjectC.Items.PickupItem>();
                        if (pickup != null)
                        {
                            int dropQty = result.quantity > 0 ? result.quantity : 1;
                            // SetItemData (itemData + auto-register itemId на клиенте через GetOrRegisterItemId)
                            pickup.itemData = itemData;
                            pickup.itemId = InventoryWorld.Instance.GetOrRegisterItemId(itemData);
                            pickup.quantity = dropQty;   // T-INV-STACK01: дропнутый стек подбирается целиком
                            pickup.instanceId = result.instanceId; // T-COMP03: сохраняем уникального компаньона
                            var netState = go.GetComponent<ProjectC.Items.Network.PickupItemNetworkState>();
                            if (netState != null)
                            {
                                netState.ItemId.Value = pickup.itemId;
                                netState.ItemName.Value = itemData.itemName;
                                netState.Quantity.Value = dropQty;
                                netState.InstanceId.Value = result.instanceId;
                            }
                            // T-ITEM-VIS01: создаём визуал сразу, не дожидаясь Start,
                            // чтобы дроп не оставался пустым при любом порядке инициализации.
                            pickup.EnsureVisualFromItemData();
                        }
                        var netObj = go.GetComponent<Unity.Netcode.NetworkObject>();
                        if (netObj != null)
                        {
                            netObj.Spawn(destroyWithScene: true);
                            Debug.Log($"[InventoryServer] Dropped PickupItem at {worldPos}: id={result.itemId} type={itemData.itemType} netObjId={netObj.NetworkObjectId}");
                        }
                        else
                        {
                            Debug.LogError("[InventoryServer] Drop: prefab missing NetworkObject!");
                            Destroy(go);
                        }
                    }
                }
                SendSnapshot(clientId, null);
            }
            SendResult(clientId, result);
        }
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestMoveRpc(int fromSlot, int toSlot, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!CheckRateLimit(clientId)) return;
            var result = InventoryWorld.Instance.TryMove(clientId, fromSlot, toSlot);
            if (result.IsSuccess) SendSnapshot(clientId, null);
            SendResult(clientId, result);
        }

        /// <summary>
        /// T-INV-STACK01: разделить стек — отделить amount шт. в новый слот.
        /// Вызывается из InventoryTab по Shift+ЛКМ (половина) / Ctrl+ЛКМ (1 шт.).
        /// </summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestSplitRpc(int slotIndex, int amount, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!CheckRateLimit(clientId)) return;
            var result = InventoryWorld.Instance.TrySplit(clientId, slotIndex, amount);
            if (result.IsSuccess) SendSnapshot(clientId, null);
            SendResult(clientId, result);
        }
        // ============================================================
        // T-Q14: TryRemove (server-side helper) + RequestRemoveRpc (client-initiated)
        // ============================================================
        /// <summary>
        /// T-Q14: удалить N штук предмета напрямую на сервере. Используется для quest turn-in
        /// (QuestServer.RequestTurnInQuestRpc → QuestWorld.TryTurnIn → InventoryServer.TryRemove),
        /// dialogue TakeItem (T-Q15: DialogueAction.TakeItem → QuestServer → InventoryServer.TryRemove),
        /// и любого server-side сценария "забрать предмет".
        /// НЕ вызывается на клиенте — защита через IsServer.
        /// </summary>
        public bool TryRemove(ulong clientId, int itemId, ItemType itemType, int count)
        {
            if (!IsServer) return false;
            if (InventoryWorld.Instance == null) return false;
            var result = InventoryWorld.Instance.RemoveItems(clientId, itemId, itemType, count);
            if (result.IsSuccess)
            {
                // Отправим snapshot клиенту
                SendSnapshot(clientId, null);
            }
            return result.IsSuccess;
        }
        /// <summary>
        /// T-Q14: client-initiated removal. На будущее — для dialogue option "Сдать предмет" (T-Q15+).
        /// Сейчас основной path — server-side TryRemove.
        /// </summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestRemoveRpc(int itemId, byte typeByte, int count, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!CheckRateLimit(clientId)) return;
            var result = InventoryWorld.Instance.RemoveItems(clientId, itemId, (ItemType)typeByte, count);
            if (result.IsSuccess) SendSnapshot(clientId, null);
            SendResult(clientId, result);
        }
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestUseRpc(int slotIndex, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!CheckRateLimit(clientId)) return;
            var result = InventoryWorld.Instance.TryUse(clientId, slotIndex);
            SendResult(clientId, result);
        }
        /// <summary>Клиент просит переслать полный snapshot (для refresh / re-spawn).</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestRefreshRpc(RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            SendSnapshot(clientId, null);
        }
        // ============================================================
        // DELIVERY — найти NetworkPlayer и отправить TargetRpc
        // ============================================================
        private void SendSnapshot(ulong clientId, string locationId)
        {
            if (!IsServer) return;
            var nm = NetworkManager.Singleton;
            if (nm == null) return;
            var playerObj = nm.SpawnManager.GetPlayerNetworkObject(clientId);
            if (playerObj == null)
            {
                Debug.LogWarning($"[InventoryServer] SendSnapshot: no NetworkObject for client {clientId}");
                return;
            }
            var networkPlayer = playerObj.GetComponent<ProjectC.Player.NetworkPlayer>();
            if (networkPlayer == null)
            {
                Debug.LogWarning($"[InventoryServer] SendSnapshot: no NetworkPlayer component on playerObject for client {clientId}");
                return;
            }
            var snap = InventoryWorld.Instance.BuildSnapshot(clientId, locationId);
            networkPlayer.ReceiveInventorySnapshotTargetRpc(snap);
        }
        /// <summary>T-Q21/M11: public helper для QuestServer (GiveCredits → push refreshed snapshot).</summary>
        public void PushSnapshot(ulong clientId)
        {
            SendSnapshot(clientId, null);
        }
        private void SendResult(ulong clientId, InventoryResultDto result)
        {
            if (!IsServer) return;
            var nm = NetworkManager.Singleton;
            if (nm == null) return;
            var playerObj = nm.SpawnManager.GetPlayerNetworkObject(clientId);
            if (playerObj == null) return;
            var networkPlayer = playerObj.GetComponent<ProjectC.Player.NetworkPlayer>();
            if (networkPlayer == null) return;
            networkPlayer.ReceiveInventoryResultTargetRpc(result);
        }
        // ============================================================
        // Rate limit
        // ============================================================
        private bool CheckRateLimit(ulong clientId)
        {
            if (maxOpsPerMinute <= 0) return true;
            float now = Time.realtimeSinceStartup;
            if (!_opTimestamps.TryGetValue(clientId, out var list))
            {
                list = new List<float>();
                _opTimestamps[clientId] = list;
            }
            // Удаляем записи старше 60 сек
            list.RemoveAll(t => (now - t) > 60f);
            if (list.Count >= maxOpsPerMinute)
            {
                SendResult(clientId, FailResult(InventoryResultCode.RateLimited));
                return false;
            }
            list.Add(now);
            return true;
        }
        private static InventoryResultDto FailResult(InventoryResultCode code)
            => new InventoryResultDto
            {
                code = (byte)code,
                message = InventoryClientState.LocalizeResultCode(code),
                itemId = -1,
                slotIndex = -1,
                newCredits = -1f,
            };
        // ============================================================
        // Lifecycle
        // ============================================================
        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (IsServer && InventoryWorld.Instance == null)
            {
                // T-X0: instantiate repository. Default = JsonInventoryRepository (per-file JSON).
                // Альтернатива (test): new InMemoryInventoryRepository() — out of scope T-X0.
                var repository = new ProjectC.Core.JsonInventoryRepository();
                InventoryWorld.CreateAndInitialize(repository);
                // T-KEY-PERSIST: инициализируем KeyRodInstanceWorld с репозиторием
                if (!ProjectC.Ship.Key.KeyRodInstanceWorld.IsInitialized)
                {
                    var krRepo = new ProjectC.Ship.Key.JsonKeyRodInstanceRepository();
                    ProjectC.Ship.Key.KeyRodInstanceWorld.CreateAndInitialize(krRepo);
                    Debug.Log($"[InventoryServer] KeyRodInstanceWorld initialized with JsonKeyRodInstanceRepository");
                }
                // T-E04: применить лимит слотов из инспектора (по умолчанию 1000).
                InventoryWorld.Instance.ConfigureMaxSlots(maxSlots);
                // T-X0: hook client connect → load persisted inventory.
                if (NetworkManager != null)
                {
                    NetworkManager.OnClientConnectedCallback += HandleClientConnectedServer;
                }
            }
            // R2-fix: Кэш ItemData заполняем из ItemRegistry (единый источник ID).
            // ItemRegistry accessible на обеих сторонах (Resources SO), гарантирует
            // что itemId в снапшоте совпадает с ID в клиентском кэше.
            _itemCache.Clear();
            var registry = Resources.Load<ProjectC.Items.ItemRegistry>("ItemRegistry");
            if (registry == null)
                registry = Resources.Load<ProjectC.Items.ItemRegistry>("Items/Data/ItemRegistry");
            if (registry != null)
            {
                registry.EnsureLoaded();
                foreach (var entry in registry.GetEntries())
                {
                    if (entry.item != null)
                        _itemCache[entry.id] = entry.item;
                }
            }
            // Fallback: если ItemRegistry недоступен — грузим из Resources/Items/
            if (_itemCache.Count == 0)
            {
                var allItems = Resources.LoadAll<ItemData>("Items");
                int id = 1;
                foreach (var item in allItems)
                {
                    if (item != null) _itemCache[id++] = item;
                }
            }
            if (Instance == null) Instance = this;
            Debug.Log($"[InventoryServer] OnNetworkSpawn. IsServer={IsServer}, _itemCache={_itemCache.Count}, repo={InventoryWorld.Instance?.Repository?.GetType().Name ?? "null"}");
        }
        public override void OnNetworkDespawn()
        {
            base.OnNetworkDespawn();
            if (NetworkManager != null)
            {
                NetworkManager.OnClientConnectedCallback -= HandleClientConnectedServer;
            }
            if (Instance == this) Instance = null;
            _opTimestamps.Clear();
        }
        /// <summary>
        /// T-X0: load persisted inventory when client connects. Safe если файл
        /// не существует (новый игрок) — LoadPlayer no-op.
        /// </summary>
        private void HandleClientConnectedServer(ulong clientId)
        {
            if (!IsServer) return;
            if (InventoryWorld.Instance == null) return;
            InventoryWorld.Instance.LoadPlayer(clientId);
            if (Debug.isDebugBuild) Debug.Log($"[InventoryServer] HandleClientConnectedServer({clientId}) — inventory loaded");
        }
    }
}
