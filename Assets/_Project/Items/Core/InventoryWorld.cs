// =====================================================================================
// InventoryWorld.cs — серверный POCO singleton инвентаря (Project C: The Clouds)
// =====================================================================================
// Документация:
//   • docs/dev/INVENTORY_V2_REFACTOR.md — Phase 1 (Core POCO)
//
// Назначение: бизнес-логика инвентаря. НЕ MonoBehaviour, НЕ NetworkBehaviour.
// Создаётся через InventoryWorld.CreateAndInitialize() в InventoryServer.OnNetworkSpawn.
// Содержит:
//   • ItemDatabase  (Dictionary<int, ItemData>) — id → definition, заполняется из Resources/Items/
//   • Per-player state (Dictionary<ulong, InventoryData>) — id игрока → его инвентарь
//   • Операции TryPickup / TryDrop / TryMove / TryUse (возвращают InventoryResultDto)
//   • BuildSnapshot(clientId, locationId) — проекция в DTO для клиента
//
// Анти-чит:
//   • TryPickup проверяет Vector3.Distance(worldPos, playerPos) <= PICKUP_RANGE_M (5м).
//   • TryDrop проверяет, что предмет действительно в инвентаре клиента (ownership).
//   • rate limit — на сервере (см. InventoryServer.CheckRateLimit).
//
// Persistence:
//   • В текущей версии НЕ персистится между сессиями (TODO: PlayerPrefs/Repository).
//   • Когда будет — добавить IPlayerDataRepository (как Trade).
// =====================================================================================
using System.Collections.Generic;
using ProjectC.Core;
using ProjectC.Items.Dto;
using Unity.Profiling;
using UnityEngine;
namespace ProjectC.Items
{
    /// <summary>
    /// Серверный singleton бизнес-логики инвентаря.
    /// Аналог ContractWorld / TradeWorld в v2-архитектуре подсистемы Trade.
    /// </summary>
    public class InventoryWorld
    {
        private static readonly ProfilerMarker _registerItemsMarker = new("ProjectC.Startup.Items.RegisterAll");

        // ===========================================================
        // Singleton
        // ===========================================================
        public static InventoryWorld Instance { get; private set; }
        /// <summary>
        /// Repository для persistence (T-X0). Может быть null (legacy / no-save mode) —
        /// в этом случае Save/Load no-op.
        /// </summary>
        private IInventoryRepository _repository;
        public static InventoryWorld CreateAndInitialize()
        {
            if (Instance != null) return Instance;
            Instance = new InventoryWorld();
            Instance.RegisterAllItems();
            Debug.Log($"[InventoryWorld] Created (no repository). Items registered: {Instance._itemDatabase.Count}");
            return Instance;
        }
        /// <summary>
        /// T-X0: Create with persistence repository. Repository.Save/Load вызываются
        /// на каждом Add/Remove (fire-and-forget, no debounce — per §H).
        /// </summary>
        public static InventoryWorld CreateAndInitialize(IInventoryRepository repository)
        {
            if (Instance != null)
            {
                // Replace singleton if exists (testing convenience).
                Instance._repository = repository;
                return Instance;
            }
            Instance = new InventoryWorld();
            Instance._repository = repository;
            Instance.RegisterAllItems();
            Debug.Log($"[InventoryWorld] Created with {repository?.GetType().Name ?? "null"}. Items registered: {Instance._itemDatabase.Count}");
            return Instance;
        }
        public static void Shutdown()
        {
            if (Instance == null) return;
            // T-X0: save all dirty players before shutdown.
            if (Instance._repository != null)
            {
                foreach (var kvp in Instance._playerInventories)
                {
                    Instance._repository.Save(kvp.Key, kvp.Value);
                }
            }
            Instance._playerInventories.Clear();
            Instance._itemDatabase.Clear();
            Instance._repository = null;
            Instance = null;
        }
        /// <summary>Public accessor for tests / debug.</summary>
        public IInventoryRepository Repository => _repository;
        /// <summary>
        /// T-X0: Load persisted inventory for player (on connect). Replaces in-memory
        /// state if file exists. Безопасно вызывать несколько раз — идемпотентно.
        /// T-IE: фильтрует items с id которых нет в текущем ItemRegistry (старые сохранёнки
        /// могут иметь невалидные id после реимпорта).
        /// </summary>
        public void LoadPlayer(ulong clientId)
        {
            if (_repository == null) return;
            ProjectC.Companions.CompanionInstanceWorld.LoadPlayer(clientId);
            ProjectC.Companions.CompanionBonusService.Invalidate(clientId);
            var loaded = _repository.Load(clientId);
            // T-IE: clean up invalid itemIds (импортер мог изменить ID при реимпорте).
            int before = loaded.TotalCount;
            CleanInvalidItems(loaded);
            int after = loaded.TotalCount;
            if (before != after)
            {
                Debug.LogWarning($"[InventoryWorld] LoadPlayer client={clientId}: очищено {before - after} невалидных items (id отсутствует в БД)");
                // Save обратно
                _repository.Save(clientId, loaded);
            }
            bool repairedLegacyKeys = RepairLegacyKeySlots(clientId, ref loaded);
            // T-INV-STACK01: старые сейвы хранили каждый предмет отдельным слотом.
            // Склеиваем одинаковые id в стеки (по maxStack предмета).
            bool consolidated = false;
            foreach (ItemType type in ItemTypes)
            {
                if (type == ItemType.Key) continue;
                if (loaded.ConsolidateStacks(type, GetMaxStack)) consolidated = true;
            }
            if (loaded.TotalCount > 0)
            {
                _playerInventories[clientId] = loaded;
                if (repairedLegacyKeys || consolidated)
                    SavePlayer(clientId);
                if (Debug.isDebugBuild) Debug.Log($"[InventoryWorld] Loaded inventory for client {clientId}: {loaded.TotalCount} slots / {loaded.TotalItemQuantity} items (consolidated={consolidated})");
            }
        }

        /// <summary>
        /// Мигрировать старые Key-слоты с instanceId=0 после загрузки persistence.
        /// Старый квестовый grant оставлял именно такой слот и не передавал KeyRodInstance.
        /// </summary>
        private bool RepairLegacyKeySlots(ulong clientId, ref InventoryData data)
        {
            if (!ProjectC.Ship.Key.KeyRodInstanceWorld.IsInitialized || data.KeySlotCount == 0)
                return false;

            bool changed = false;
            var attemptedItemIds = new HashSet<int>();
            for (int i = 0; i < data.KeySlotCount; i++)
            {
                var slot = data.GetKeySlotAt(i);
                if (slot.itemId <= 0) continue;

                // Persistence migration: the ship may have received a new unique key
                // ItemData while the old inventory slot still contains the old itemId.
                if (slot.instanceId > 0)
                {
                    var instance = ProjectC.Ship.Key.KeyRodInstanceWorld.GetInstance(slot.instanceId);
                    if (instance != null && instance.itemId > 0 && instance.itemId != slot.itemId
                        && data.SetKeySlotItemIdForInstance(slot.instanceId, instance.itemId))
                    {
                        changed = true;
                        Debug.Log($"[InventoryWorld] Migrated key slot itemId: client={clientId} " +
                                  $"instanceId={slot.instanceId} {slot.itemId} → {instance.itemId}");
                    }
                    continue;
                }

                if (!attemptedItemIds.Add(slot.itemId))
                    continue;

                if (ProjectC.Ship.Key.KeyRodInstanceWorld.TryClaimOrFindInstanceForItem(
                        clientId, slot.itemId, out int instanceId, out string reason)
                    && data.SetKeySlotInstanceIdForItem(slot.itemId, instanceId))
                {
                    changed = true;
                    Debug.Log($"[InventoryWorld] Repaired legacy key slot: client={clientId} itemId={slot.itemId} instanceId={instanceId}");
                }
                else if (Debug.isDebugBuild)
                {
                    Debug.LogWarning($"[InventoryWorld] Could not repair legacy key slot: client={clientId} itemId={slot.itemId} reason={reason}");
                }
            }
            return changed;
        }

        /// <summary>T-IE: удалить из InventoryData все itemId, которых нет в _itemDatabase.</summary>
        private void CleanInvalidItems(InventoryData data)
        {
            // _itemDatabase сейчас null возможен при LoadPlayer до RegisterAllItems
            // (Order: InventoryServer.OnNetworkSpawn → CreateAndInitialize → LoadPlayer).
            // В этом случае — не чистим, вернём всё как есть.
            if (_itemDatabase.Count == 0) return;
            foreach (ItemType type in ItemTypes)
            {
                var ids = data.GetIdsForType(type);
                if (ids == null) continue;
                // T-KEY-09: GetIdsForType(Key) возвращает копию — правим через Key API.
                if (type == ItemType.Key)
                {
                    for (int i = data.KeySlotCount - 1; i >= 0; i--)
                    {
                        if (!_itemDatabase.ContainsKey(data.GetKeySlotAt(i).itemId))
                            data.RemoveKeySlotAt(i);
                    }
                    continue;
                }
                for (int i = ids.Count - 1; i >= 0; i--)
                {
                    if (!_itemDatabase.ContainsKey(ids[i]))
                        data.RemoveQuantityAt(type, i, int.MaxValue);
                }
            }
        }
        /// <summary>Save single player. Public для QuestServer.TurnInQuest flow (T-Q16) и shutdown.</summary>
        public void SavePlayer(ulong clientId)
        {
            if (_repository == null) return;
            if (!_playerInventories.TryGetValue(clientId, out var inv)) return;
            _repository.Save(clientId, inv);
        }
        // ===========================================================
        // State
        // ===========================================================
        // T-E04: default 1000 чтобы обменник (Unpack 100шт за раз) работал.
        // T-E04: сделано конфигурируемым — InventoryServer.maxSlots передаётся
        // через ConfigureMaxSlots() в OnNetworkSpawn (см. InventoryServer.cs).
        private const int DEFAULT_MAX_SLOTS = 1000;
        private int _maxSlots = DEFAULT_MAX_SLOTS;
        /// <summary>Текущий лимит слотов (конфигурируется через InventoryServer.maxSlots в инспекторе).</summary>
        public int MaxSlots => _maxSlots;
        /// <summary>Установить лимит слотов. Вызывается из InventoryServer после CreateAndInitialize().</summary>
        public void ConfigureMaxSlots(int maxSlots)
        {
            _maxSlots = maxSlots > 0 ? maxSlots : DEFAULT_MAX_SLOTS;
            Debug.Log($"[InventoryWorld] MaxSlots = {_maxSlots}");
        }
        private const int MAX_STACK_DEFAULT = 1;
        private const float PICKUP_RANGE_M = 5f;
        // itemId → definition (ItemData SO из Resources/Items/)
        private readonly Dictionary<int, ItemData> _itemDatabase = new Dictionary<int, ItemData>();
        // clientId → инвентарь (ИСПОЛЬЗУЕМ существующий InventoryData — не дублируем)
        // Pitfall: InventoryData хранит List<int> ids. Для нашего v2 DTO с quantity
        // расширим в Phase 2: добавим List<int> quantities параллельно.
        // Сейчас — каждый id = 1 юнит (как в существующем NetworkInventory).
        private readonly Dictionary<ulong, InventoryData> _playerInventories = new Dictionary<ulong, InventoryData>();
        // ===========================================================
        // Public API — item database
        // ===========================================================
        public void RegisterItem(int id, ItemData def)
        {
            if (def == null) return;
            _itemDatabase[id] = def;
        }
        public ItemData GetItemDefinition(int id)
        {
            return _itemDatabase.TryGetValue(id, out var d) ? d : null;
        }
        /// <summary>R2: найти id для ItemData (по reference equality). -1 если не найден.</summary>
        public int GetItemId(ItemData item)
        {
            if (item == null) return -1;
            foreach (var kvp in _itemDatabase)
                if (kvp.Value == item) return kvp.Key;
            return -1;
        }
        /// <summary>R2: зарегистрирован ли уже этот ItemData (по reference equality).</summary>
        public bool IsItemRegistered(ItemData item)
        {
            return GetItemId(item) >= 0;
        }
        /// <summary>R2: зарегистрировать предмет если ещё нет. Возвращает id (существующий или новый).</summary>
        public int RegisterIfMissing(ItemData item)
        {
            if (item == null) return -1;
            int existing = GetItemId(item);
            if (existing >= 0) return existing;
            // R2-fix: следующий свободный ID вместо Count+1
            int newId = 1;
            while (_itemDatabase.ContainsKey(newId)) newId++;
            RegisterItem(newId, item);
            return newId;
        }
        /// <summary>Количество зарегистрированных ItemData.</summary>
        public int GetItemCount() => _itemDatabase.Count;
        /// <summary>Итерация по всем зарегистрированным предметам (id → ItemData).</summary>
        public System.Collections.Generic.IEnumerable<System.Collections.Generic.KeyValuePair<int, ItemData>> GetAllItems()
        {
            foreach (var kvp in _itemDatabase)
                yield return kvp;
        }
        /// <summary>
        /// Получить itemId для ItemData (если нет в базе — регистрирует автоматически).
        /// Используется в PickupItem.Start() и NetworkChestContainer.RequestOpenChestServerRpc.
        /// </summary>
        public int GetOrRegisterItemId(ItemData item)
        {
            if (item == null) return -1;
            // R2-fix: поиск по reference (один SO-инстанс)
            foreach (var kvp in _itemDatabase)
            {
                if (kvp.Value == item) return kvp.Key;
            }
            // R2-fix: поиск по itemName (разные инстансы одного предмета на сцене)
            string itemName = item.itemName;
            if (!string.IsNullOrEmpty(itemName) && itemName.EndsWith("(Clone)"))
                itemName = itemName.Substring(0, itemName.Length - 7).TrimEnd();
            foreach (var kvp in _itemDatabase)
            {
                if (kvp.Value != null && kvp.Value.itemName == itemName)
                    return kvp.Key;
            }
            // R2-fix: следующий свободный ID, а не Count+1 (может коллидировать)
            int newId = 1;
            while (_itemDatabase.ContainsKey(newId)) newId++;
            RegisterItem(newId, item);
            if (ProjectC.Core.ProjectLog.Verbose)
                Debug.Log($"[InventoryWorld] Авто-регистрация: ID {newId} - {item.itemName}");
            return newId;
        }
        // ===========================================================
        // Public API — per-player inventory
        // ===========================================================
        public InventoryData GetOrCreate(ulong clientId)
        {
            if (!_playerInventories.TryGetValue(clientId, out var data))
            {
                data = new InventoryData(true);
                _playerInventories[clientId] = data;
            }
            return data;
        }
        public bool Has(ulong clientId) => _playerInventories.ContainsKey(clientId);
        /// <summary>
        /// Ship Key Subsystem: проверить, есть ли у игрока предмет с указанным itemId
        /// в любом из ItemType-слотов. Серверный single source of truth — клиент НЕ
        /// может подделать наличие ключа, потому что инвентарь хранится на сервере.
        /// Используется из ShipKeyServer для авторизации board'а.
        /// </summary>
        /// <param name="clientId">id игрока</param>
        /// <param name="itemId">id предмета (из InventoryWorld._itemDatabase)</param>
        /// <returns>true если itemId найден хотя бы в одном слоте</returns>
        public bool HasItem(ulong clientId, int itemId)
        {
            if (itemId <= 0) return false;
            if (!_playerInventories.TryGetValue(clientId, out var data)) return false;
            return data.CountOfItem(itemId) > 0;
        }
        // === MetaRequirement extensions (2026-06-06, R2-META-REQ-001) ===
        // Обобщение для системы MetaRequirement: AND/OR/N-из-M логика.
        // Все методы — server-side, используются MetaRequirementRegistry при авторизации.
        // Backward compatible с HasItem (старый код ShipKeyServer продолжает работать).
        /// <summary>True если у игрока ЕСТЬ ВСЕ itemId из списка. Дубликаты игнорируются (HashSet).</summary>
        public bool HasAllItems(ulong clientId, int[] itemIds)
        {
            if (itemIds == null || itemIds.Length == 0) return true; // пустой = trivially satisfied
            if (!_playerInventories.TryGetValue(clientId, out var data)) return false;
            // Соберём уникальные requested id'ы
            var requested = new HashSet<int>();
            for (int i = 0; i < itemIds.Length; i++) requested.Add(itemIds[i]);
            // Пройдём по всем слотам игрока
            foreach (ItemType type in ItemTypes)
            {
                var ids = data.GetIdsForType(type);
                if (ids == null) continue;
                for (int i = 0; i < ids.Count; i++)
                {
                    requested.Remove(ids[i]);
                    if (requested.Count == 0) return true;
                }
            }
            return requested.Count == 0;
        }
        /// <summary>True если у игрока ЕСТЬ ХОТЯ БЫ ОДИН itemId из списка. Пустой список → false.</summary>
        public bool HasAnyItem(ulong clientId, int[] itemIds)
        {
            if (itemIds == null || itemIds.Length == 0) return false;
            if (!_playerInventories.TryGetValue(clientId, out var data)) return false;
            foreach (ItemType type in ItemTypes)
            {
                var ids = data.GetIdsForType(type);
                if (ids == null) continue;
                for (int i = 0; i < ids.Count; i++)
                {
                    for (int j = 0; j < itemIds.Length; j++)
                    {
                        if (ids[i] == itemIds[j]) return true;
                    }
                }
            }
            return false;
        }
        /// <summary>Cколько ШТУК указанного itemId есть у игрока (с учётом стаков, T-INV-STACK01).</summary>
        public int CountOf(ulong clientId, int itemId)
        {
            if (itemId <= 0) return 0;
            if (!_playerInventories.TryGetValue(clientId, out var data)) return 0;
            return data.CountOfItem(itemId);
        }

        /// <summary>T-INV-STACK01: maxStack предмета (1 = non-stackable / предмет не найден).</summary>
        public int GetMaxStack(int itemId)
        {
            if (itemId > 0 && _itemDatabase.TryGetValue(itemId, out var def) && def != null)
                return Mathf.Max(1, def.maxStack);
            return MAX_STACK_DEFAULT;
        }

        /// <summary>
        /// T-INV-STACK01: есть ли место для добавления quantity шт.
        /// Если есть неполный стек — место есть даже при полном лимите слотов.
        /// </summary>
        private bool HasRoomForAdd(InventoryData data, int itemId, ItemType itemType, int quantity, int maxStack)
        {
            if (data.TotalCount < _maxSlots) return true;
            if (itemType == ItemType.Key) return false;
            return maxStack > 1 && data.CanMergeIntoExisting(itemType, itemId, maxStack);
        }
        /// <summary>Массив itemId, которых НЕТ у игрока. Используется для генерации reason в toast'е.
        /// Дубликаты входного списка → выходной список может быть короче (только уникальные missing).</summary>
        public int[] GetMissingItems(ulong clientId, int[] itemIds)
        {
            if (itemIds == null || itemIds.Length == 0) return System.Array.Empty<int>();
            var missing = new System.Collections.Generic.List<int>();
            var seen = new HashSet<int>();
            for (int i = 0; i < itemIds.Length; i++)
            {
                if (itemIds[i] <= 0) continue;
                if (!seen.Add(itemIds[i])) continue; // уже проверяли
                if (!HasItem(clientId, itemIds[i])) missing.Add(itemIds[i]);
            }
            return missing.ToArray();
        }
        // ===========================================================
        // Operations — TryPickup
        // ===========================================================
        public InventoryResultDto TryPickup(
            ulong clientId,
            int itemId,
            ItemType itemType,
            Vector3 worldPos,
            Vector3 playerPos,
            int instanceId = 0,
            int quantity = 1)
        {
            // Валидация: предмет существует
            if (!_itemDatabase.ContainsKey(itemId))
                return Fail(InventoryResultCode.ItemNotFound, $"Предмет ID={itemId} не найден", itemId, -1);
            // Валидация: дистанция (анти-чит)
            float dist = Vector3.Distance(worldPos, playerPos);
            if (dist > PICKUP_RANGE_M)
                return Fail(InventoryResultCode.NotInZone,
                    $"Слишком далеко ({dist:F1}м, порог {PICKUP_RANGE_M:F1}м)", itemId, -1);
            // T-INV-STACK01: количество (для подбора выброшенного стека)
            if (quantity < 1) quantity = 1;
            int maxStack = GetMaxStack(itemId);
            // Валидация: место в инвентаре (долив в существующий стек не требует слота)
            var data = GetOrCreate(clientId);
            if (!HasRoomForAdd(data, itemId, itemType, quantity, maxStack))
                return Fail(InventoryResultCode.InventoryFull,
                    $"Инвентарь полон ({data.TotalCount}/{_maxSlots})", itemId, -1);
                        // T-KEY-09: для Key-предметов — защита от дубликата, реактивация Lost instance
            if (itemType == ItemType.Key)
            {
                // P1-fix: проверяем что у игрока ещё нет ключа с таким itemId
                // (persistence мог восстановить ключ, а scene-placed PickupItem всё ещё на полу)
                var existingKeyIds = data.GetIdsForType(ItemType.Key);
                if (existingKeyIds != null && existingKeyIds.Contains(itemId))
                {
                    return Fail(InventoryResultCode.InventoryFull,
                        $"Ключ (ID={itemId}) уже есть в инвентаре", itemId, -1);
                }

                // Если instanceId уже есть (scene-placed binding) — проверяем дубликат
                if (instanceId > 0 && data.HasKeyInstance(instanceId))
                {
                    return Fail(InventoryResultCode.ItemNotFound,
                        $"Ключ (instanceId={instanceId}) уже есть в инвентаре", itemId, -1);
                }

                // Если instanceId=0 (drop-нутый ключ без scene-placed binding) —
                // ищем существующий Lost-instance и реактивируем его
                if (instanceId <= 0)
                {
                    try
                    {
                        var allInsts = ProjectC.Ship.Key.KeyRodInstanceWorld.GetAllInstances()
                            as System.Collections.Generic.IReadOnlyList<ProjectC.Ship.Key.KeyRodInstance>;
                        if (allInsts != null)
                        {
                            foreach (var lost in allInsts)
                            {
                                if (lost.itemId == itemId
                                    && lost.state == ProjectC.Ship.Key.KeyRodInstanceState.Lost
                                    && lost.ownerPlayerId == ProjectC.Ship.Key.KeyRodInstance.OWNER_NONE)
                                {
                                    bool stateUpdated = ProjectC.Ship.Key.KeyRodInstanceWorld.UpdateState(
                                        lost.instanceId, ProjectC.Ship.Key.KeyRodInstanceState.Active);
                                    bool transferred = ProjectC.Ship.Key.KeyRodInstanceWorld.TransferInstance(
                                        lost.instanceId, lost.ownerPlayerId, clientId);
                                    if (stateUpdated && transferred)
                                    {
                                        instanceId = lost.instanceId;
                                        Debug.Log($"[InventoryWorld] Re-activated Lost KeyRodInstance: " +
                                                  $"instanceId={lost.instanceId}, itemId={itemId}, shipId={lost.registeredShipId}");
                                        break;
                                    }
                                }
                            }
                        }
                    }
                    catch (System.Exception ex)
                    {
                        Debug.LogWarning($"[InventoryWorld] FindLostInstance error: {ex.Message}");
                    }

                    // P1-refactor: поиск Active instance с owner=NONE (ключ в мире, создан ShipController)
                    if (instanceId <= 0)
                    {
                        var allActive = ProjectC.Ship.Key.KeyRodInstanceWorld.GetAllInstances();
                        foreach (var worldKey in allActive)
                        {
                            if (worldKey.itemId == itemId
                                && worldKey.state == ProjectC.Ship.Key.KeyRodInstanceState.Active
                                && worldKey.ownerPlayerId == ProjectC.Ship.Key.KeyRodInstance.OWNER_NONE)
                            {
                                bool transferred = ProjectC.Ship.Key.KeyRodInstanceWorld.TransferInstance(
                                    worldKey.instanceId, worldKey.ownerPlayerId, clientId);
                                if (transferred)
                                {
                                    instanceId = worldKey.instanceId;
                                    Debug.Log($"[InventoryWorld] Claimed world KeyRodInstance: instanceId={worldKey.instanceId}, itemId={itemId}, shipId={worldKey.registeredShipId}");
                                    break;
                                }
                            }
                        }
                    }

                    // Всё ещё нет instanceId — создаём новый (fallback, крайне редко)
                    if (instanceId <= 0)
                    {
                        try
                        {
                            // T-KEY-09 fix: поиск существующего Active instance чтобы не создать дубль
                            int newInstId = ProjectC.Ship.Key.KeyRodInstanceWorld.FindActiveKeyInstance(clientId, itemId);
                            if (newInstId <= 0)
                            {
                                // P1-fix: ищем shipId из любого существующего instance с таким itemId
                                // (чтобы не потерять привязку ключ→корабль при повреждённом persistence)
                                ulong fallbackShipId = 0;
                                var allExisting = ProjectC.Ship.Key.KeyRodInstanceWorld.GetAllInstances();
                                foreach (var existing in allExisting)
                                {
                                    if (existing.itemId == itemId && existing.registeredShipId != 0)
                                    {
                                        fallbackShipId = existing.registeredShipId;
                                        break;
                                    }
                                }
                                newInstId = ProjectC.Ship.Key.KeyRodInstanceWorld.CreateInstance(itemId, fallbackShipId, clientId);
                            }
                            if (newInstId > 0)
                            {
                                instanceId = newInstId;
                                Debug.LogWarning($"[InventoryWorld] Created new KeyRodInstance (no ship): " +
                                                  $"itemId={itemId}, instanceId={newInstId}, owner={clientId}");
                            }
                        }
                        catch (System.Exception ex2)
                        {
                            Debug.LogWarning($"[InventoryWorld] CreateInstance FAILED: {ex2.Message}");
                        }
                    }
                }
            }

            // OK: добавляем (для Key — с правильным instanceId)            // OK: добавляем
            // T-KEY-09: для Key используем AddKeyItem чтобы instanceId попал в слот
            if (itemType == ItemType.Key && instanceId > 0)
            {
                data.AddKeyItem(itemId, instanceId);
            }
            else if (instanceId > 0 && _itemDatabase.TryGetValue(itemId, out var instDef)
                     && instDef is ProjectC.Companions.CompanionItemData)
            {
                // T-COMP03: скрафченный компаньон — сохраняем instanceId в Tech-слоте,
                // чтобы статы/внешний вид пережили drop и повторный pickup.
                if (!ProjectC.Companions.CompanionInstanceWorld.TryGet(instanceId, out _))
                {
                    return Fail(InventoryResultCode.ItemNotFound,
                        $"Компаньон instanceId={instanceId} не найден", itemId, -1);
                }
                ProjectC.Companions.CompanionInstanceWorld.Transfer(instanceId, clientId);
                data.AddItem(itemType, itemId, quantity, maxStack, instanceId);
            }
            else
            {
                // T-INV-STACK01: доливаем в существующий стек (до maxStack).
                data.AddItem(itemType, itemId, quantity, maxStack);
            }
            Debug.Log($"[InventoryWorld] Player {clientId} picked up ID={itemId} ({itemType}) x{quantity}. Slots: {data.TotalCount}");
            // T-X0: persist + publish event
            SavePlayer(clientId);
            PublishItemAdded(clientId, itemId, itemType, count: quantity);
            if (instanceId > 0)
                ProjectC.Companions.CompanionBonusService.Invalidate(clientId);
            return Ok($"Подобран предмет", itemId, -1, quantity);
        }
        // ============================================================
        // Operations — TryDrop (Phase 10)
        // ============================================================
        // Drop: убрать предмет из инвентаря. PickupItem в мире спавнит InventoryServer
        // (не InventoryWorld — последний не имеет NetworkObject спавна).
        private const float DROP_RANGE_M = 3f;
        public InventoryResultDto TryDrop(ulong clientId, int slotIndex, int quantity, Vector3 worldPos, Vector3 playerPos)
        {
            if (slotIndex < 0 || slotIndex >= _maxSlots)
                return Fail(InventoryResultCode.InvalidSlot, $"Слот {slotIndex} вне диапазона", -1, slotIndex);
            if (quantity <= 0)
                return Fail(InventoryResultCode.NotEnoughQuantity, "Quantity должен быть > 0", -1, slotIndex);
            var data = GetOrCreate(clientId);
            // Convert slotIndex → (itemId, itemType) using snapshot order
            // (тот же порядок что в BuildSnapshot — иначе UI/server разойдутся)
            int currentSlot = 0;
            int foundItemId = -1;
            ItemType foundType = ItemType.Resources;
            List<int> foundList = null;
            int indexInList = -1;
            foreach (ItemType type in ItemTypes)
            {
                var ids = data.GetIdsForType(type);
                if (ids == null) continue;
                if (currentSlot + ids.Count <= slotIndex)
                {
                    currentSlot += ids.Count;
                    continue;
                }
                // slotIndex внутри этого списка
                indexInList = slotIndex - currentSlot;
                if (indexInList < 0 || indexInList >= ids.Count) continue;  // safety
                foundItemId = ids[indexInList];
                foundType = type;
                foundList = ids;
                break;
            }
            if (foundItemId < 0 || foundList == null)
                return Fail(InventoryResultCode.InvalidSlot, $"Слот {slotIndex} пуст", -1, slotIndex);
            // Anti-cheat: distance check (3м от player)
            float dist = Vector3.Distance(worldPos, playerPos);
            if (dist > DROP_RANGE_M)
                return Fail(InventoryResultCode.NotInZone,
                    $"Drop: distance {dist:F1}м > {DROP_RANGE_M}м (анти-чит)", foundItemId, slotIndex);
            // T-KEY-02: для Key-предметов синхронизируем удаление из _keySlots
            // T-KEY-05: перед удалением захватываем instanceId для KeyRodInstanceWorld
            int droppedKeyInstanceId = -1;
            int droppedCompanionInstanceId = foundType == ItemType.Tech
                ? data.GetInstanceIdAt(foundType, indexInList)
                : 0;
            int droppedQuantity = 1;
            if (foundType == ItemType.Key)
            {
                droppedKeyInstanceId = data.GetKeySlotAt(indexInList).instanceId;
                // RemoveKeySlotAt удаляет из обеих параллельных структур (_keyIds + _keySlots).
                // Не нужно вызывать foundList.RemoveAt — _keyIds уже обновлён.
                data.RemoveKeySlotAt(indexInList);
            }
            else
            {
                // T-INV-STACK01: списываем quantity из стека (опустевший стек удаляется).
                droppedQuantity = data.RemoveQuantityAt(foundType, indexInList, quantity);
                if (droppedQuantity <= 0)
                    return Fail(InventoryResultCode.NotEnoughQuantity, "В стеке нет предметов", foundItemId, slotIndex);
            }
                        // T-KEY-09: прямой вызов KeyRodInstanceWorld (без reflection)
            if (droppedKeyInstanceId > 0)
            {
                ProjectC.Ship.Key.KeyRodInstanceWorld.TransferInstance(droppedKeyInstanceId, clientId,
                    ProjectC.Ship.Key.KeyRodInstance.OWNER_NONE);
                ProjectC.Ship.Key.KeyRodInstanceWorld.UpdateState(droppedKeyInstanceId,
                    ProjectC.Ship.Key.KeyRodInstanceState.Lost);
                Debug.Log($"[InventoryWorld] Key dropped: instanceId={droppedKeyInstanceId}, " +
                          $"TransferInstance(client={clientId}, NONE) + UpdateState(Lost)");
            }
                        // Log для verify
            if (foundList.Count == 0)
                Debug.Log($"[InventoryWorld] Player {clientId} dropped last {foundType} ID={foundItemId} x{droppedQuantity} at {worldPos}");
            else
                Debug.Log($"[InventoryWorld] Player {clientId} dropped {foundType} ID={foundItemId} x{droppedQuantity} at {worldPos} (still has {foundList.Count} slots of this type)");
            // T-X0: persist + publish event
            SavePlayer(clientId);
            PublishItemRemoved(clientId, foundItemId, foundType, count: droppedQuantity);
            if (droppedCompanionInstanceId > 0)
                ProjectC.Companions.CompanionBonusService.Invalidate(clientId);
            return Ok($"Dropped {foundType} ID={foundItemId}", foundItemId, slotIndex, droppedQuantity,
                droppedCompanionInstanceId);
        }

        // ============================================================
        // Operations — TrySplit (T-INV-STACK01)
        // ============================================================
        /// <summary>
        /// Отделить amount штук из стека в НОВЫЙ слот того же типа (Shift/Ctrl+ЛКМ в UI).
        /// В исходном стеке должна остаться хотя бы 1 шт.; ключи не делятся.
        /// </summary>
        public InventoryResultDto TrySplit(ulong clientId, int slotIndex, int amount)
        {
            if (slotIndex < 0 || slotIndex >= _maxSlots)
                return Fail(InventoryResultCode.InvalidSlot, $"Слот {slotIndex} вне диапазона", -1, slotIndex);
            if (amount <= 0)
                return Fail(InventoryResultCode.NotEnoughQuantity, "Amount должен быть > 0", -1, slotIndex);

            var data = GetOrCreate(clientId);
            int currentSlot = 0;
            ItemType foundType = ItemType.Resources;
            int indexInList = -1;
            bool found = false;
            foreach (ItemType type in ItemTypes)
            {
                var ids = data.GetIdsForType(type);
                if (ids == null) continue;
                if (currentSlot + ids.Count <= slotIndex)
                {
                    currentSlot += ids.Count;
                    continue;
                }
                indexInList = slotIndex - currentSlot;
                if (indexInList >= 0 && indexInList < ids.Count) { foundType = type; found = true; }
                break;
            }
            if (!found)
                return Fail(InventoryResultCode.InvalidSlot, $"Слот {slotIndex} пуст", -1, slotIndex);
            if (foundType == ItemType.Key)
                return Fail(InventoryResultCode.InternalError, "Ключи нельзя делить", -1, slotIndex);

            int itemId = data.GetIdsForType(foundType)[indexInList];
            int have = data.GetQuantityAt(foundType, indexInList);
            if (have <= 1)
                return Fail(InventoryResultCode.NotEnoughQuantity, $"В стеке 1 шт. — делить нечего", itemId, slotIndex);
            if (amount >= have)
                return Fail(InventoryResultCode.NotEnoughQuantity, $"Нельзя отделить всё ({amount}/{have})", itemId, slotIndex);
            if (data.TotalCount >= _maxSlots)
                return Fail(InventoryResultCode.InventoryFull, $"Нет свободного слота ({data.TotalCount}/{_maxSlots})", itemId, slotIndex);

            if (!data.SplitStack(foundType, indexInList, amount))
                return Fail(InventoryResultCode.InternalError, "Split failed", itemId, slotIndex);

            SavePlayer(clientId);
            Debug.Log($"[InventoryWorld] Player {clientId} split {foundType} ID={itemId}: {have} → {have - amount} + {amount}");
            return Ok($"Разделено: {amount} шт.", itemId, slotIndex, amount);
        }
        // ===========================================================
        // Operations — TryMove (TODO)
        // ===========================================================
        public InventoryResultDto TryMove(ulong clientId, int fromSlot, int toSlot)
        {
            return Fail(InventoryResultCode.InternalError, "Move пока не реализован (TODO Phase 2)", -1, -1);
        }
        // ===========================================================
        // Operations — TryUse (TODO — когда появятся use-эффекты)
        // ===========================================================
        public InventoryResultDto TryUse(ulong clientId, int slotIndex)
        {
            return Fail(InventoryResultCode.InternalError, "Use пока не реализован (TODO)", -1, slotIndex);
        }
        // ===========================================================
        // Server-side helpers (для NetworkChestContainer и т.п.)
        // ===========================================================
        /// <summary>
        /// Выдать уникальный ключ корабля. Ключ нельзя добавлять как обычный itemId:
        /// сначала должен быть найден/создан и передан игроку KeyRodInstance.
        /// Также исправляет legacy-слот с instanceId=0, оставшийся от старой выдачи.
        /// </summary>
        public InventoryResultDto AddKeyItemDirect(ulong clientId, int itemId)
        {
            if (!_itemDatabase.TryGetValue(itemId, out var definition) || definition == null)
                return Fail(InventoryResultCode.ItemNotFound, $"ID={itemId}", itemId, -1);
            if (definition.itemType != ItemType.Key)
                return Fail(InventoryResultCode.ItemNotFound, $"ID={itemId} не является ключом", itemId, -1);

            var data = GetOrCreate(clientId);
            if (data.TotalCount >= _maxSlots)
                return Fail(InventoryResultCode.InventoryFull,
                    $"Инвентарь полон ({data.TotalCount}/{_maxSlots})", itemId, -1);

            for (int i = 0; i < data.KeySlotCount; i++)
            {
                var slot = data.GetKeySlotAt(i);
                if (slot.itemId == itemId && slot.instanceId > 0)
                    return Fail(InventoryResultCode.InventoryFull,
                        $"Ключ ID={itemId} уже есть в инвентаре", itemId, -1);
            }

            if (!ProjectC.Ship.Key.KeyRodInstanceWorld.TryClaimOrFindInstanceForItem(
                    clientId, itemId, out int instanceId, out string reason))
            {
                return Fail(InventoryResultCode.InternalError, reason, itemId, -1);
            }

            return AddItemDirect(clientId, itemId, instanceId, ItemType.Key);
        }

        /// <summary>
        /// Добавить предмет напрямую на сервере (для сундуков, квестов, и т.д.).
        /// НЕ вызывается на клиенте — защита через InventoryServer.IsServer.
        /// Для ItemType.Key автоматически используется уникальный key-aware путь.
        /// </summary>
        public InventoryResultDto AddItemDirect(ulong clientId, int itemId, ItemType itemType)
        {
            if (itemType == ItemType.Key
                || (_itemDatabase.TryGetValue(itemId, out var definition) && definition != null
                    && definition.itemType == ItemType.Key))
            {
                return AddKeyItemDirect(clientId, itemId);
            }

            // T-IE DIAG: точное состояние при попытке добавить (даже при fail)
            if (ProjectC.Core.ProjectLog.Verbose) Debug.Log($"[InventoryWorld] AddItemDirect: client={clientId} itemId={itemType}({itemId}) dbHasItem={_itemDatabase.ContainsKey(itemId)} have={GetOrCreate(clientId).TotalCount}/{_maxSlots}");
            if (!_itemDatabase.ContainsKey(itemId))
                return Fail(InventoryResultCode.ItemNotFound, $"ID={itemId}", itemId, -1);
            var data = GetOrCreate(clientId);
            int maxStack = GetMaxStack(itemId);
            if (!HasRoomForAdd(data, itemId, itemType, 1, maxStack))
                return Fail(InventoryResultCode.InventoryFull,
                    $"Инвентарь полон ({data.TotalCount}/{_maxSlots})", itemId, -1);
            // T-INV-STACK01: доливаем в существующий стек (до maxStack).
            data.AddItem(itemType, itemId, 1, maxStack);
            // T-X0: persist + publish event
            SavePlayer(clientId);
            PublishItemAdded(clientId, itemId, itemType, count: 1);
            return Ok($"+{_itemDatabase[itemId].itemName}", itemId, -1);
        }
        // ============================================================
        // T-KEY-02: AddItemDirect с instanceId (для Key-предметов)
        // ============================================================
        /// <summary>Добавить предмет с instanceId (для KeyRodInstance предметов).
        /// Обычные предметы используют AddItemDirect без instanceId (instanceId=0).</summary>
        public InventoryResultDto AddItemDirect(ulong clientId, int itemId, int instanceId, ItemType itemType)
        {
            Debug.Log($"[InventoryWorld] AddItemDirect (with instanceId): client={clientId} itemId={itemId} instanceId={instanceId} type={itemType}");
            if (!_itemDatabase.ContainsKey(itemId))
                return Fail(InventoryResultCode.ItemNotFound, $"ID={itemId}", itemId, -1);

            if (itemType == ItemType.Key)
            {
                if (instanceId <= 0)
                    return Fail(InventoryResultCode.InternalError, "Для ключа требуется instanceId > 0", itemId, -1);
                var keyInstance = ProjectC.Ship.Key.KeyRodInstanceWorld.GetInstance(instanceId);
                if (keyInstance == null || keyInstance.itemId != itemId
                    || !ProjectC.Ship.Key.KeyRodInstanceWorld.IsOwnerOfInstance(clientId, instanceId))
                {
                    return Fail(InventoryResultCode.NoPermission,
                        $"Экземпляр ключа instanceId={instanceId} не принадлежит игроку {clientId}", itemId, -1);
                }
            }

            var data = GetOrCreate(clientId);
            if (data.TotalCount >= _maxSlots)
                return Fail(InventoryResultCode.InventoryFull,
                    $"Инвентарь полон ({data.TotalCount}/{_maxSlots})", itemId, -1);

            if (itemType == ItemType.Key)
            {
                if (data.HasKeyInstance(instanceId))
                    return Fail(InventoryResultCode.InventoryFull,
                        $"Ключ instanceId={instanceId} уже есть в инвентаре", itemId, -1);

                bool repairedLegacySlot = false;
                for (int i = 0; i < data.KeySlotCount; i++)
                {
                    var slot = data.GetKeySlotAt(i);
                    if (slot.itemId != itemId) continue;
                    if (slot.instanceId > 0)
                        return Fail(InventoryResultCode.InventoryFull,
                            $"Ключ ID={itemId} уже есть в инвентаре", itemId, -1);
                    repairedLegacySlot = data.SetKeySlotInstanceIdForItem(itemId, instanceId);
                    break;
                }
                if (!repairedLegacySlot)
                    data.AddKeyItem(itemId, instanceId);
            }
            else
            {
                // T-COMP03: не-Key экземпляры (компаньоны) хранят instanceId в Tech-слоте.
                if (instanceId > 0 && !(_itemDatabase.TryGetValue(itemId, out var instDef)
                                         && instDef is ProjectC.Companions.CompanionItemData))
                {
                    return Fail(InventoryResultCode.InternalError,
                        $"instanceId применим только к компаньонам (itemId={itemId})", itemId, -1);
                }
                if (instanceId > 0)
                    ProjectC.Companions.CompanionInstanceWorld.Transfer(instanceId, clientId);
                // T-INV-STACK01: доливаем в существующий стек (до maxStack).
                data.AddItem(itemType, itemId, 1, GetMaxStack(itemId), instanceId);
            }
            SavePlayer(clientId);
            PublishItemAdded(clientId, itemId, itemType, count: 1);
            if (instanceId > 0)
                ProjectC.Companions.CompanionBonusService.Invalidate(clientId);
            return Ok($"+{_itemDatabase[itemId].itemName}", itemId, -1);
        }
        // ============================================================
        // T-KEY-02: Key-specific lookup methods
        // ============================================================
        /// <summary>True если у игрока есть Key slot с указанным instanceId.</summary>
        public bool HasKeyInstance(ulong clientId, int instanceId)
        {
            if (instanceId <= 0) return false;
            if (!_playerInventories.TryGetValue(clientId, out var data)) return false;
            return data.HasKeyInstance(instanceId);
        }
        /// <summary>T-KEY-07: после успешного pickup Key-предмета обновить instanceId в слоте.
        /// Вызывается из InventoryServer.RequestPickupRpc.</summary>
        public void UpdateKeySlotInstanceId(ulong clientId, int instanceId)
        {
            if (instanceId <= 0) return;
            if (!_playerInventories.TryGetValue(clientId, out var data)) return;
            data.SetLastKeySlotInstanceId(instanceId);
        }
        /// <summary>Пары (instanceId, registeredShipId) для всех KeyRodInstance в инвентаре клиента.
        /// Используется для UI "Мои корабли" (см. 22_SHIP_TELEMETRY_PLAN.md).</summary>
        public System.Collections.Generic.List<(int instanceId, ulong shipNetworkObjectId)> GetMyShips(ulong clientId)
        {
            var result = new System.Collections.Generic.List<(int, ulong)>();
            if (!_playerInventories.TryGetValue(clientId, out var data)) return result;
            // Итерируем по Key-слотам
            int count = data.KeySlotCount;
            for (int i = 0; i < count; i++)
            {
                var slot = data.GetKeySlotAt(i);
                if (slot.instanceId <= 0) continue;  // non-instance item
                // Ищем ship через KeyRodInstanceWorld
                if (ProjectC.Ship.Key.KeyRodInstanceWorld.IsInitialized)
                {
                    var inst = ProjectC.Ship.Key.KeyRodInstanceWorld.GetInstance(slot.instanceId);
                    if (inst != null && inst.state == ProjectC.Ship.Key.KeyRodInstanceState.Active)
                    {
                        result.Add((slot.instanceId, inst.registeredShipId));
                    }
                }
            }
            return result;
        }
        // ============================================================
        // T-Q14: RemoveItems — удалить N штук предмета (для quest turn-in, dialogue TakeItem, etc.)
        // ============================================================
        /// <summary>
        /// T-Q14: удалить N штук предмета itemId (типа itemType) из инвентаря игрока.
        /// Используется для quest turn-in (QuestServer), dialogue TakeItem (T-Q15), и любого
        /// server-side сценария "забрать предмет". НЕ вызывается на клиенте — защита через InventoryServer.IsServer.
        /// </summary>
        /// <returns>Ok если удалено, Fail если itemId не найден или недостаточно count.</returns>
        public InventoryResultDto RemoveItems(ulong clientId, int itemId, ItemType itemType, int count)
        {
            if (count <= 0)
                return Fail(InventoryResultCode.NotEnoughQuantity, $"count={count} должен быть >0", itemId, -1);
            if (!_itemDatabase.ContainsKey(itemId))
                return Fail(InventoryResultCode.ItemNotFound, $"ID={itemId}", itemId, -1);
            var data = GetOrCreate(clientId);
            var ids = data.GetIdsForType(itemType);
            if (ids == null)
                return Fail(InventoryResultCode.ItemNotOwned, $"Нет предметов типа {itemType}", itemId, -1);
            if (itemType == ItemType.Key)
            {
                // Ключи — по 1 шт.; ищем слоты с этим itemId.
                int availableKeys = data.CountOfItem(itemId);
                if (availableKeys < count)
                    return Fail(InventoryResultCode.NotEnoughQuantity,
                        $"Недостаточно: have={availableKeys} need={count}", itemId, -1);
                int removedKeys = 0;
                for (int i = data.KeySlotCount - 1; i >= 0 && removedKeys < count; i--)
                {
                    if (data.GetKeySlotAt(i).itemId == itemId) { data.RemoveKeySlotAt(i); removedKeys++; }
                }
                SavePlayer(clientId);
                PublishItemRemoved(clientId, itemId, itemType, count: removedKeys);
                return Ok($"-{removedKeys}x {_itemDatabase[itemId].itemName}", itemId, -1, removedKeys);
            }

            // T-INV-STACK01: считаем штуки с учётом количеств.
            int available = data.CountOfItem(itemId);
            if (available < count)
                return Fail(InventoryResultCode.NotEnoughQuantity,
                    $"Недостаточно: have={available} need={count}", itemId, -1);
            // Удаляем с конца (сохраняем более ранние стеки).
            int removed = 0;
            for (int i = ids.Count - 1; i >= 0 && removed < count; i--)
            {
                if (ids[i] != itemId) continue;
                int take = count - removed;
                removed += data.RemoveQuantityAt(itemType, i, take);
            }
            // T-X0: persist + publish event (один event на count, не на каждый item).
            SavePlayer(clientId);
            PublishItemRemoved(clientId, itemId, itemType, count: removed);
            if (itemType == ItemType.Tech)
                ProjectC.Companions.CompanionBonusService.Invalidate(clientId);
            Debug.Log($"[InventoryWorld] Player {clientId} removed {removed}x ID={itemId} ({itemType}). Slots left: {ids.Count}");
            return Ok($"-{removed}x {_itemDatabase[itemId].itemName}", itemId, -1, removed);
        }
        // ============================================================
        // T-X0: Event publishing helpers
        // ============================================================
        private void PublishItemAdded(ulong clientId, int itemId, ItemType itemType, int count)
        {
            if (_itemDatabase.TryGetValue(itemId, out var def) && def != null)
            {
                // Def has `itemName` but no Trade itemId string. TradeItemId остаётся пустым — T-Q06 cross-link опционален.
                WorldEventBus.Publish(new ItemAddedEvent
                {
                    PlayerId = clientId,
                    TimestampUnix = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                    ItemId = itemId,
                    Count = count,
                    TradeItemId = ""  // T-Q06: lookup via ItemData → TradeItemDefinition mapping
                });

                // T-CRAFT-REV01: автоматическое открытие знаний (рецептов/навыков/и др.) при подборе или получении предмета
                bool anyKnowledgeUnlocked = false;
                if (def.unlocksKnowledgeOnPickup != null && def.unlocksKnowledgeOnPickup.Length > 0 &&
                    ProjectC.Knowledge.KnowledgeManager.Instance != null)
                {
                    if (ProjectC.Knowledge.KnowledgeManager.Instance.UnlockAll(clientId, def.unlocksKnowledgeOnPickup) > 0)
                        anyKnowledgeUnlocked = true;
                }
                if (ProjectC.Crafting.CraftingWorld.IsInitialized &&
                    ProjectC.Crafting.CraftingWorld.TryUnlockRecipesByItem(clientId, def) > 0)
                {
                    anyKnowledgeUnlocked = true;
                    ProjectC.Quests.QuestWorld.Instance?.SavePlayer(clientId);
                    ProjectC.Crafting.CraftingServer.Instance?.SendRecipeKnowledgeToClient(clientId);
                }
                if (anyKnowledgeUnlocked && Debug.isDebugBuild)
                {
                    Debug.Log($"[InventoryWorld] Item '{def.itemName}' unlocked recipe/knowledge for client {clientId}");
                }
            }
        }
        private void PublishItemRemoved(ulong clientId, int itemId, ItemType itemType, int count)
        {
            WorldEventBus.Publish(new ItemRemovedEvent
            {
                PlayerId = clientId,
                TimestampUnix = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                ItemId = itemId,
                Count = count,
                TradeItemId = ""
            });
        }
        // ===========================================================
        // Snapshot — проекция для клиента
        // ===========================================================
        private static readonly ItemType[] ItemTypes = (ItemType[])System.Enum.GetValues(typeof(ItemType));

        internal Dictionary<int, (byte type, int count, int total)> BuildServiceItemCounts(ulong clientId)
        {
            var grouped = new Dictionary<int, (byte type, int count, int total)>();
            var data = GetOrCreate(clientId);
            foreach (ItemType type in ItemTypes)
            {
                if (type == ItemType.Key)
                {
                    for (int index = 0; index < data.KeySlotCount; index++)
                    {
                        int keyId = data.GetKeySlotAt(index).itemId;
                        if (keyId <= 0) continue;
                        grouped.TryGetValue(keyId, out var keyGroup);
                        keyGroup.total++;
                        grouped[keyId] = keyGroup;
                    }
                    continue;
                }
                var ids = data.GetIdsForType(type);
                if (ids == null) continue;
                for (int index = 0; index < ids.Count; index++)
                {
                    int id = ids[index];
                    if (id <= 0) continue;
                    int qty = data.GetQuantityAt(type, index);
                    grouped.TryGetValue(id, out var group);
                    if (group.count == 0) group.type = (byte)type;
                    group.count += qty;
                    group.total += qty;
                    grouped[id] = group;
                }
            }
            return grouped;
        }

        public InventorySnapshotDto BuildSnapshot(ulong clientId, string locationId)
        {
            var data = GetOrCreate(clientId);
            var items = new List<InventoryItemDto>();
            var companionDtos = new List<ProjectC.Companions.CompanionInstanceDto>();
            int slotIndex = 0;
            int typeCount = 0, idsNull = 0;
            foreach (ItemType type in ItemTypes)
            {
                typeCount++;
                // T-KEY-02: для Key-предметов используем KeySlot API с instanceId
                if (type == ItemType.Key)
                {
                    int keyCount = data.KeySlotCount;
                    for (int ki = 0; ki < keyCount; ki++)
                    {
                        var slot = data.GetKeySlotAt(ki);
                        // R2-fix: itemName для Key-предметов (null крашит сериализацию)
                        string keyName = null;
                        if (_itemDatabase.TryGetValue(slot.itemId, out var keyDef))
                            keyName = keyDef.itemName;
                        items.Add(new InventoryItemDto
                        {
                            itemId     = slot.itemId,
                            type       = (byte)type,
                            quantity   = 1,
                            slotIndex  = slotIndex++,
                            instanceId = slot.instanceId,
                            itemName   = keyName ?? $"Key#{slot.itemId}",
                        });
                    }
                    if (ProjectC.Core.ProjectLog.Verbose) Debug.Log($"[InventoryWorld.BuildSnapshot] Key type: added {keyCount} slots");
                }
                else
                {
                    var ids = data.GetIdsForType(type);
                    if (ids == null) { idsNull++; continue; }
                    for (int stackIndex = 0; stackIndex < ids.Count; stackIndex++)
                    {
                        int id = ids[stackIndex];
                        // R2-fix: включаем itemName в DTO — клиент не должен гадать по кэшу
                        string name = null;
                        if (_itemDatabase.TryGetValue(id, out var def))
                            name = def.itemName;
                        int instId = data.GetInstanceIdAt(type, stackIndex);
                        var qw = ProjectC.Quests.QuestWorld.Instance;
                        if (instId <= 0 && qw != null &&
                            qw.TryGetPlayerUpgradedItem(clientId, id, out var upg) && upg != null)
                        {
                            instId = upg.instanceId;
                            if (!string.IsNullOrEmpty(upg.displayName))
                                name = upg.displayName;
                        }
                        // T-COMP03: уникальное имя и DTO скрафченного компаньона.
                        if (instId > 0 && def is ProjectC.Companions.CompanionItemData &&
                            ProjectC.Companions.CompanionInstanceWorld.TryGet(instId, out var compInst) && compInst != null)
                        {
                            if (!string.IsNullOrEmpty(compInst.displayName))
                                name = compInst.displayName;
                            companionDtos.Add(ProjectC.Companions.CompanionInstanceDto.FromInstance(compInst));
                        }
                        items.Add(new InventoryItemDto
                        {
                            itemId    = id,
                            type      = (byte)type,
                            quantity  = data.GetQuantityAt(type, stackIndex),  // T-INV-STACK01
                            slotIndex = slotIndex++,
                            instanceId = instId,
                            itemName  = name ?? $"Item#{id}",
                        });
                    }
                }
            }
            if (ProjectC.Core.ProjectLog.Verbose) Debug.Log($"[InventoryWorld.BuildSnapshot] client={clientId} types={typeCount} idsNull={idsNull} itemsBuilt={items.Count}");
            return new InventorySnapshotDto
            {
                locationId = locationId,
                items      = items.ToArray(),
                maxSlots   = _maxSlots,
                credits    = ProjectC.Trade.Core.TradeWorld.Instance?.Repository?.GetCredits(clientId) ?? 0f,
                companions = companionDtos.Count > 0 ? companionDtos.ToArray() : null,
            };
        }
        // ===========================================================
        // Initialization — register all items from Resources
        // ===========================================================
        private void RegisterAllItems()
        {
            using var sample = _registerItemsMarker.Auto();
            // T-Q26: use ItemRegistry as single source of truth (replaces dual registration).
            // Fallback: Resources/Items/ scan if ItemRegistry unavailable (e.g. tests).
            ProjectC.Items.ItemRegistry registry = null;
            if (ProjectC.Items.ItemRegistry.Instance != null)
            {
                registry = ProjectC.Items.ItemRegistry.Instance;
            }
            else
            {
                // Try to load from Resources/ItemRegistry.asset (test convenience).
                registry = Resources.Load<ProjectC.Items.ItemRegistry>("ItemRegistry");
                // T-IE: также пробуем прямой путь (импортер кладёт в Items/Data/).
                if (registry == null)
                {
                    registry = Resources.Load<ProjectC.Items.ItemRegistry>("Items/Data/ItemRegistry");
                }
                if (registry == null)
                {
                    // Полный fallback: AssetDatabase.LoadAssetAtPath
                    #if UNITY_EDITOR
                    registry = UnityEditor.AssetDatabase.LoadAssetAtPath<ProjectC.Items.ItemRegistry>(
                        "Assets/_Project/Resources/Items/Data/ItemRegistry.asset");
                    #endif
                }
                if (registry != null) ProjectC.Items.ItemRegistry.SetInstance(registry);
            }
            int registered = 0;
            if (registry != null && registry.Count > 0)
            {
                // T-Q26: use explicit ids from registry.
                foreach (var entry in registry.GetEntries())
                {
                    if (entry.item == null) continue;
                    RegisterItem(entry.id, entry.item);
                    registered++;
                }
            }
            else
            {
                // Fallback: Resources/Items/ scan (original behavior).
                var allResources = Resources.LoadAll<ItemData>("Items");
                int id = 1;
                foreach (var item in allResources)
                {
                    if (item == null) continue;
                    RegisterItem(id++, item);
                    registered++;
                }
            }
            // 2. (legacy compat) ItemData из PickupItem на сцене — в случае если
            //    не все SO лежат в Resources/Items/. Подбираем без дубликатов.
            var pickups = Object.FindObjectsByType<PickupItem>(FindObjectsInactive.Include);
            foreach (var pickup in pickups)
            {
                if (pickup == null || pickup.itemData == null) continue;
                // Не дублируем: если уже зарегистрирован (по ссылке) — skip
                bool already = false;
                foreach (var kvp in _itemDatabase)
                {
                    if (kvp.Value == pickup.itemData) { already = true; break; }
                }
                if (!already) RegisterItem(_itemDatabase.Count + 1, pickup.itemData);
            }
        }
        // ===========================================================
        // Result helpers
        // ===========================================================
        private static InventoryResultDto Ok(string message, int itemId, int slotIndex, int quantity = 1, int instanceId = 0)
            => new InventoryResultDto { code = (byte)InventoryResultCode.Ok, message = "ok", itemId = itemId, slotIndex = slotIndex, newCredits = -1f, quantity = quantity, instanceId = instanceId };
        private static InventoryResultDto Fail(InventoryResultCode code, string debugDetail, int itemId, int slotIndex)
        {
            Debug.Log($"[InventoryWorld] Fail: {code} — {debugDetail}");
            return new InventoryResultDto { code = (byte)code, message = code.ToString(), itemId = itemId, slotIndex = slotIndex, newCredits = -1f };
        }
    }
}
