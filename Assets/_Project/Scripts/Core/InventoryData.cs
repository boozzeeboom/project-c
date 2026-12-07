using System;
using System.Collections.Generic;
using Unity.Netcode;

namespace ProjectC.Items
{
    /// <summary>
    /// (T-KEY-02, R2-SHIP-KEY-003) Слот на один предмет с возможностью
    /// хранения instanceId. Для обычных предметов (Resources/Food/...)
    /// используется только itemId (instanceId = 0). Для Key-предметов
    /// instanceId > 0 привязывает к KeyRodInstance.
    /// </summary>
    [Serializable]
    public struct InventorySlot : INetworkSerializable
    {
        public int itemId;
        public int instanceId;  // 0 = non-instance item (обычный предмет)

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref itemId);
            serializer.SerializeValue(ref instanceId);
        }
    }

    /// <summary>
    /// Network-serializable структура для передачи инвентаря.
    /// Формат: список стеков (itemId + quantity) для каждого типа.
    ///
    /// R2-001: Реализует INetworkSerializable для надёжной синхронизации.
    /// T-KEY-02: добавлена поддержка ItemType.Key с InventorySlot (instance-id слой).
    /// T-INV-STACK01 (2026-12-07): параллельные списки количеств — реальные стаки.
    ///   _xxxIds[i] + _xxxQtys[i] = один стек (слот). Key — всегда 1 шт. (уникальный instance).
    /// </summary>
    [Serializable]
    public struct InventoryData : INetworkSerializable
    {
        // 8 списков стеков для каждого типа предмета (ItemType.Resources..Tech, 0..7)
        private List<int> _resourceIds;
        private List<int> _equipmentIds;
        private List<int> _foodIds;
        private List<int> _fuelIds;
        private List<int> _antigravIds;
        private List<int> _meziyIds;
        private List<int> _medicalIds;
        private List<int> _techIds;

        // T-COMP03: instanceId для Tech-слотов (компаньоны). 0 = обычный тех-предмет.
        // Параллелен _techIds; остальные типы пока instance-id не используют
        // (кроме Key, у которого отдельный _keySlots).
        private List<int> _techInstanceIds;

        // T-INV-STACK01: количества, параллельные _xxxIds (1..maxStack).
        private List<int> _resourceQtys;
        private List<int> _equipmentQtys;
        private List<int> _foodQtys;
        private List<int> _fuelQtys;
        private List<int> _antigravQtys;
        private List<int> _meziyQtys;
        private List<int> _medicalQtys;
        private List<int> _techQtys;

        // T-KEY-02: for ItemType.Key (=8) — parallel lists
        // _keyIds: List<int> itemIds (для backward compat с HasItem/HasAllItems/CountOf)
        // _keySlots: List<InventorySlot> full data (itemId + instanceId)
        private List<int> _keyIds;
        private List<InventorySlot> _keySlots;

        public InventoryData(bool initialize = true)
        {
            if (initialize)
            {
                _resourceIds = new List<int>();
                _equipmentIds = new List<int>();
                _foodIds = new List<int>();
                _fuelIds = new List<int>();
                _antigravIds = new List<int>();
                _meziyIds = new List<int>();
                _medicalIds = new List<int>();
                _techIds = new List<int>();
                _techInstanceIds = new List<int>();
                _resourceQtys = new List<int>();
                _equipmentQtys = new List<int>();
                _foodQtys = new List<int>();
                _fuelQtys = new List<int>();
                _antigravQtys = new List<int>();
                _meziyQtys = new List<int>();
                _medicalQtys = new List<int>();
                _techQtys = new List<int>();
                _keyIds = new List<int>();
                _keySlots = new List<InventorySlot>();
            }
            else
            {
                _resourceIds = null;
                _equipmentIds = null;
                _foodIds = null;
                _fuelIds = null;
                _antigravIds = null;
                _meziyIds = null;
                _medicalIds = null;
                _techIds = null;
                _techInstanceIds = null;
                _resourceQtys = null;
                _equipmentQtys = null;
                _foodQtys = null;
                _fuelQtys = null;
                _antigravQtys = null;
                _meziyQtys = null;
                _medicalQtys = null;
                _techQtys = null;
                _keyIds = null;
                _keySlots = null;
            }
        }

        // ============================================================
        // Доступ к спискам
        // ============================================================

        /// <summary>
        /// Получить список ID стеков для типа предмета.
        /// Для ItemType.Key возвращает itemIds из _keyIds (parallel к _keySlots).
        /// Для всех остальных — существующий List&lt;int&gt; (это ссылка на хранилище!).
        /// </summary>
        public List<int> GetIdsForType(ItemType type)
        {
            // T-KEY-09: Key-тип возвращает itemId из _keySlots (сериализуется).
            if (type == ItemType.Key)
            {
                if (_keySlots == null || _keySlots.Count == 0) return null;
                // ReSharper disable once HeapView.ObjectAllocation.Possible
                var result = new List<int>(_keySlots.Count);
                for (int i = 0; i < _keySlots.Count; i++)
                    result.Add(_keySlots[i].itemId);
                return result;
            }

            return type switch
            {
                ItemType.Resources => _resourceIds,
                ItemType.Equipment => _equipmentIds,
                ItemType.Food => _foodIds,
                ItemType.Fuel => _fuelIds,
                ItemType.Antigrav => _antigravIds,
                ItemType.Meziy => _meziyIds,
                ItemType.Medical => _medicalIds,
                ItemType.Tech => _techIds,
                _ => new List<int>()
            };
        }

        /// <summary>
        /// Список количеств, параллельный GetIdsForType(type). Для Key возвращает null
        /// (ключи не стакаются — всегда 1 шт.).
        /// </summary>
        public List<int> GetQuantitiesForType(ItemType type)
        {
            return type switch
            {
                ItemType.Resources => _resourceQtys,
                ItemType.Equipment => _equipmentQtys,
                ItemType.Food => _foodQtys,
                ItemType.Fuel => _fuelQtys,
                ItemType.Antigrav => _antigravQtys,
                ItemType.Meziy => _meziyQtys,
                ItemType.Medical => _medicalQtys,
                ItemType.Tech => _techQtys,
                _ => null
            };
        }

        /// <summary>T-COMP03: параллельный список instanceId для Tech-слотов (компаньоны).</summary>
        public List<int> GetInstanceIdsForType(ItemType type)
        {
            return type == ItemType.Tech ? _techInstanceIds : null;
        }

        /// <summary>instanceId слота (0 = обычный предмет). Для Key — из _keySlots.</summary>
        public int GetInstanceIdAt(ItemType type, int index)
        {
            if (type == ItemType.Key)
                return (index >= 0 && index < KeySlotCount) ? GetKeySlotAt(index).instanceId : 0;
            var list = GetInstanceIdsForType(type);
            if (list == null || index < 0 || index >= list.Count) return 0;
            return list[index];
        }

        public void SetInstanceIdAt(ItemType type, int index, int instanceId)
        {
            if (type == ItemType.Key) return; // ключи через AddKeyItem/RemoveKeySlotAt
            var list = GetInstanceIdsForType(type);
            if (list == null) return;
            EnsureInstanceListInSync(type);
            if (index < 0 || index >= list.Count) return;
            list[index] = instanceId;
        }

        /// <summary>Количество в стеке по индексу. Для невалидного индекса — 0.</summary>
        public int GetQuantityAt(ItemType type, int index)
        {
            if (type == ItemType.Key)
                return (index >= 0 && index < KeySlotCount) ? 1 : 0;

            var ids = GetIdsForType(type);
            var qtys = GetQuantitiesForType(type);
            if (ids == null || qtys == null) return 0;
            if (index < 0 || index >= ids.Count) return 0;
            // Миграция/неконсистентность: если qtys короче — считаем 1 шт.
            if (index >= qtys.Count) return 1;
            return qtys[index] < 1 ? 1 : qtys[index];
        }

        /// <summary>Число занятых слотов этого типа.</summary>
        public int GetSlotCountForType(ItemType type)
        {
            if (type == ItemType.Key) return KeySlotCount;
            return GetIdsForType(type)?.Count ?? 0;
        }

        /// <summary>Есть ли место, чтобы долить предмет в существующий стек (без нового слота).</summary>
        public bool CanMergeIntoExisting(ItemType type, int itemId, int maxStack)
        {
            if (type == ItemType.Key || maxStack <= 1) return false;
            var ids = GetIdsForType(type);
            if (ids == null) return false;
            for (int i = 0; i < ids.Count; i++)
            {
                if (ids[i] == itemId && GetQuantityAt(type, i) < maxStack)
                    return true;
            }
            return false;
        }

        // ============================================================
        // Добавление
        // ============================================================

        /// <summary>
        /// Добавить предмет по типу и ID.
        /// T-INV-STACK01: quantity доливается в существующие стеки (до maxStack),
        /// остаток создаёт новые стеки. maxStack &lt;= 1 = non-stackable.
        /// Для ItemType.Key quantity игнорируется (всегда 1 шт., уникальный instanceId).
        /// </summary>
        public void AddItem(ItemType type, int itemId, int quantity = 1, int maxStack = 1, int instanceId = 0)
        {
            if (itemId <= 0) return;
            if (quantity < 1) quantity = 1;

            if (type == ItemType.Key)
            {
                if (_keyIds == null) _keyIds = new List<int>();
                if (_keySlots == null) _keySlots = new List<InventorySlot>();
                _keyIds.Add(itemId);
                _keySlots.Add(new InventorySlot { itemId = itemId, instanceId = 0 });
                return;
            }

            var ids = GetIdsForType(type);
            var qtys = GetQuantitiesForType(type);
            if (ids == null || qtys == null) return;
            EnsureQuantityListInSync(ids, qtys);
            EnsureInstanceListInSync(type);

            int remaining = quantity;
            if (maxStack > 1)
            {
                // 1) Доливаем в существующие неполные стеки (первый подходящий).
                for (int i = 0; i < ids.Count && remaining > 0; i++)
                {
                    if (ids[i] != itemId) continue;
                    int have = qtys[i];
                    if (have >= maxStack) continue;
                    int add = Math.Min(maxStack - have, remaining);
                    qtys[i] = have + add;
                    remaining -= add;
                    break; // один стак за операцию — дальше создаём новые
                }
            }

            // 2) Остаток — новыми стеками.
            while (remaining > 0)
            {
                int chunk = maxStack > 1 ? Math.Min(maxStack, remaining) : 1;
                ids.Add(itemId);
                qtys.Add(chunk);
                if (type == ItemType.Tech) _techInstanceIds.Add(0);
                remaining -= chunk;
            }

            if (instanceId > 0 && type == ItemType.Tech && ids.Count > 0)
                _techInstanceIds[ids.Count - 1] = instanceId;
        }

        /// <summary>Добавить Key с instanceId. Поддерживает обе параллельные структуры.</summary>
        public void AddKeyItem(int itemId, int instanceId)
        {
            if (_keyIds == null) _keyIds = new List<int>();
            if (_keySlots == null) _keySlots = new List<InventorySlot>();
            _keyIds.Add(itemId);
            _keySlots.Add(new InventorySlot { itemId = itemId, instanceId = instanceId });
        }

        // ============================================================
        // Удаление / изменение количеств
        // ============================================================

        /// <summary>
        /// Уменьшить количество в стеке. Возвращает фактически снятое количество.
        /// Опустевший стек удаляется. Для Key удаляет слот целиком (1 шт.).
        /// </summary>
        public int RemoveQuantityAt(ItemType type, int index, int amount)
        {
            if (amount <= 0) return 0;

            if (type == ItemType.Key)
            {
                if (index < 0 || index >= KeySlotCount) return 0;
                RemoveKeySlotAt(index);
                return 1;
            }

            var ids = GetIdsForType(type);
            var qtys = GetQuantitiesForType(type);
            if (ids == null || qtys == null) return 0;
            if (index < 0 || index >= ids.Count) return 0;
            EnsureQuantityListInSync(ids, qtys);
            EnsureInstanceListInSync(type);

            int have = qtys[index];
            int removed = Math.Min(have, amount);
            int left = have - removed;
            if (left <= 0)
            {
                ids.RemoveAt(index);
                qtys.RemoveAt(index);
                if (type == ItemType.Tech && _techInstanceIds != null && index < _techInstanceIds.Count)
                    _techInstanceIds.RemoveAt(index);
            }
            else
            {
                qtys[index] = left;
            }
            return removed;
        }

        /// <summary>
        /// Разделить стек: снять amount из index и вернуть новый стек в конец списка того же типа.
        /// Возвращает true при успехе. Ключи не делятся.
        /// </summary>
        public bool SplitStack(ItemType type, int index, int amount)        {
            if (type == ItemType.Key) return false;
            if (amount <= 0) return false;

            var ids = GetIdsForType(type);
            var qtys = GetQuantitiesForType(type);
            if (ids == null || qtys == null) return false;
            if (index < 0 || index >= ids.Count) return false;
            EnsureQuantityListInSync(ids, qtys);

            int have = qtys[index];
            if (have <= 1) return false;
            if (amount >= have) return false; // в исходном стеке должна остаться хотя бы 1 шт.

            int itemId = ids[index];
            qtys[index] = have - amount;
            ids.Add(itemId);
            qtys.Add(amount);
            if (type == ItemType.Tech) _techInstanceIds.Add(0);
            return true;
        }

        /// <summary>
        /// T-INV-STACK01 (миграция): склеить неполные стеки одного itemId.
        /// Нужно для старых сейвов, где каждый предмет лежал отдельным слотом по 1 шт.
        /// Возвращает true, если что-то изменилось.
        /// </summary>
        public bool ConsolidateStacks(ItemType type, System.Func<int, int> maxStackForItem)
        {
            if (type == ItemType.Key || maxStackForItem == null) return false;
            var ids = GetIdsForType(type);
            var qtys = GetQuantitiesForType(type);
            if (ids == null || qtys == null) return false;
            EnsureQuantityListInSync(ids, qtys);
            EnsureInstanceListInSync(type);

            bool changed = false;
            for (int i = 0; i < ids.Count; i++)
            {
                int maxStack = Math.Max(1, maxStackForItem(ids[i]));
                if (maxStack <= 1) continue;
                if (qtys[i] >= maxStack) continue;

                for (int j = i + 1; j < ids.Count && qtys[i] < maxStack; )
                {
                    if (ids[j] != ids[i]) { j++; continue; }
                    // T-COMP03: уникальные компаньоны не склеиваем.
                    if (type == ItemType.Tech && GetInstanceIdAt(type, j) > 0) { j++; continue; }
                    int add = Math.Min(maxStack - qtys[i], qtys[j]);
                    qtys[i] += add;
                    qtys[j] -= add;
                    changed = true;
                    if (qtys[j] <= 0)
                    {
                        ids.RemoveAt(j);
                        qtys.RemoveAt(j);
                        if (type == ItemType.Tech && _techInstanceIds != null && j < _techInstanceIds.Count)
                            _techInstanceIds.RemoveAt(j);
                    }
                    else
                    {
                        j++;
                    }
                }
            }
            return changed;
        }

        // ============================================================
        // T-KEY-02: Key-specific API (instance-id слой)
        // ============================================================

        /// <summary>Получить InventorySlot для Key по индексу. index: позиция в _keySlots.</summary>
        public InventorySlot GetKeySlotAt(int index)
        {
            if (_keySlots == null || index < 0 || index >= _keySlots.Count)
                return new InventorySlot { itemId = -1, instanceId = 0 };
            return _keySlots[index];
        }

        /// <summary>Количество Key-слотов.</summary>
        public int KeySlotCount => _keySlots?.Count ?? 0;

        /// <summary>Удалить Key slot по индексу (из обеих параллельных структур).</summary>
        public void RemoveKeySlotAt(int index)
        {
            if (_keySlots == null || _keyIds == null) return;
            if (index < 0 || index >= _keySlots.Count) return;
            _keySlots.RemoveAt(index);
            _keyIds.RemoveAt(index);
        }

        /// <summary>Удалить один Key slot с указанным instanceId. Возвращает true если найден.</summary>
        public bool RemoveKeyByInstanceId(int instanceId)
        {
            if (_keySlots == null) return false;
            for (int i = 0; i < _keySlots.Count; i++)
            {
                if (_keySlots[i].instanceId == instanceId)
                {
                    RemoveKeySlotAt(i);
                    return true;
                }
            }
            return false;
        }

        /// <summary>Найти instanceId Key слотов для указанного itemId.</summary>
        public List<int> GetKeyInstanceIdsForItem(int itemId)
        {
            var result = new List<int>();
            if (_keySlots == null) return result;
            for (int i = 0; i < _keySlots.Count; i++)
            {
                if (_keySlots[i].itemId == itemId)
                    result.Add(_keySlots[i].instanceId);
            }
            return result;
        }

        /// <summary>True если есть Key slot с указанным instanceId.</summary>
        public bool HasKeyInstance(int instanceId)
        {
            if (_keySlots == null) return false;
            for (int i = 0; i < _keySlots.Count; i++)
            {
                if (_keySlots[i].instanceId == instanceId) return true;
            }
            return false;
        }

        /// <summary>T-KEY-07: установить instanceId в последний Key-слот (после pickup).
        /// Вызывается из InventoryServer.RequestPickupRpc после AddItem + TransferInstance.</summary>
        public void SetLastKeySlotInstanceId(int instanceId)
        {
            if (instanceId <= 0) return;
            if (_keySlots == null || _keySlots.Count == 0) return;
            var slot = _keySlots[_keySlots.Count - 1];
            if (slot.instanceId != instanceId)
            {
                slot.instanceId = instanceId;
                _keySlots[_keySlots.Count - 1] = slot;
            }
        }

        /// <summary>Исправить legacy Key-слот без instanceId, не создавая дубликат предмета.</summary>
        public bool SetKeySlotInstanceIdForItem(int itemId, int instanceId)
        {
            if (itemId <= 0 || instanceId <= 0 || _keySlots == null) return false;
            for (int i = 0; i < _keySlots.Count; i++)
            {
                var slot = _keySlots[i];
                if (slot.itemId != itemId || slot.instanceId > 0) continue;
                slot.instanceId = instanceId;
                _keySlots[i] = slot;
                return true;
            }
            return false;
        }

        /// <summary>Синхронизировать itemId слота с мигрировавшим KeyRodInstance.</summary>
        public bool SetKeySlotItemIdForInstance(int instanceId, int itemId)
        {
            if (instanceId <= 0 || itemId <= 0 || _keySlots == null) return false;
            for (int i = 0; i < _keySlots.Count; i++)
            {
                var slot = _keySlots[i];
                if (slot.instanceId != instanceId) continue;
                slot.itemId = itemId;
                _keySlots[i] = slot;
                if (_keyIds != null && i < _keyIds.Count)
                    _keyIds[i] = itemId;
                return true;
            }
            return false;
        }

        /// <summary>Получить instanceId для всех Key-слотов (для persistence).</summary>
        public List<int> GetKeyInstanceIds()
        {
            var result = new List<int>();
            if (_keySlots == null) return result;
            for (int i = 0; i < _keySlots.Count; i++)
                result.Add(_keySlots[i].instanceId);
            return result;
        }

        // ============================================================
        // Сводные значения
        // ============================================================

        /// <summary>
        /// Общее количество ЗАНЯТЫХ СЛОТОВ (лимит maxSlots считается по слотам/стекам,
        /// а не по штукам — стек ×50 занимает 1 слот).
        /// </summary>
        public int TotalCount
        {
            get
            {
                int count = 0;
                if (_resourceIds != null) count += _resourceIds.Count;
                if (_equipmentIds != null) count += _equipmentIds.Count;
                if (_foodIds != null) count += _foodIds.Count;
                if (_fuelIds != null) count += _fuelIds.Count;
                if (_antigravIds != null) count += _antigravIds.Count;
                if (_meziyIds != null) count += _meziyIds.Count;
                if (_medicalIds != null) count += _medicalIds.Count;
                if (_techIds != null) count += _techIds.Count;
                if (_keySlots != null) count += _keySlots.Count;
                return count;
            }
        }

        /// <summary>Суммарное количество штук (с учётом стаков). Для логов/фазы веса.</summary>
        public int TotalItemQuantity
        {
            get
            {
                int count = 0;
                foreach (ItemType type in Enum.GetValues(typeof(ItemType)))
                {
                    if (type == ItemType.Key) { count += KeySlotCount; continue; }
                    var ids = GetIdsForType(type);
                    if (ids == null) continue;
                    for (int i = 0; i < ids.Count; i++) count += GetQuantityAt(type, i);
                }
                return count;
            }
        }

        /// <summary>Суммарное количество конкретного itemId во всех стеках.</summary>
        public int CountOfItem(int itemId)
        {
            if (itemId <= 0) return 0;
            int total = 0;
            foreach (ItemType type in Enum.GetValues(typeof(ItemType)))
            {
                if (type == ItemType.Key)
                {
                    if (_keySlots == null) continue;
                    for (int i = 0; i < _keySlots.Count; i++)
                        if (_keySlots[i].itemId == itemId) total++;
                    continue;
                }
                var ids = GetIdsForType(type);
                if (ids == null) continue;
                for (int i = 0; i < ids.Count; i++)
                    if (ids[i] == itemId) total += GetQuantityAt(type, i);
            }
            return total;
        }

        // ============================================================
        // Внутренние хелперы
        // ============================================================

        /// <summary>Гарантирует, что список количеств не короче списка id (миграция старых сейвов).</summary>
        private static void EnsureQuantityListInSync(List<int> ids, List<int> qtys)
        {
            while (qtys.Count < ids.Count) qtys.Add(1);
            if (qtys.Count > ids.Count) qtys.RemoveRange(ids.Count, qtys.Count - ids.Count);
            for (int i = 0; i < qtys.Count; i++)
                if (qtys[i] < 1) qtys[i] = 1;
        }

        // ==================== INetworkSerializable ====================

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            // Serialize each list individually (Resources..Tech are backward compat)
            SerializeIntList(serializer, ref _resourceIds);
            SerializeIntList(serializer, ref _equipmentIds);
            SerializeIntList(serializer, ref _foodIds);
            SerializeIntList(serializer, ref _fuelIds);
            SerializeIntList(serializer, ref _antigravIds);
            SerializeIntList(serializer, ref _meziyIds);
            SerializeIntList(serializer, ref _medicalIds);
            SerializeIntList(serializer, ref _techIds);

            // T-INV-STACK01: количества стеков (параллельно спискам выше).
            SerializeIntList(serializer, ref _resourceQtys);
            SerializeIntList(serializer, ref _equipmentQtys);
            SerializeIntList(serializer, ref _foodQtys);
            SerializeIntList(serializer, ref _fuelQtys);
            SerializeIntList(serializer, ref _antigravQtys);
            SerializeIntList(serializer, ref _meziyQtys);
            SerializeIntList(serializer, ref _medicalQtys);
            SerializeIntList(serializer, ref _techQtys);

            // T-COMP03: instanceId Tech-слотов (компаньоны).
            SerializeIntList(serializer, ref _techInstanceIds);

            // T-KEY-02: Key slots (InventorySlot[])
            SerializeSlotList(serializer, ref _keySlots);

            if (serializer.IsReader)
            {
                // Миграция: привести пары id/qty к одинаковой длине.
                SyncAllQuantityLists();
            }
        }

        private void SyncAllQuantityLists()
        {
            SyncPair(_resourceIds, _resourceQtys);
            SyncPair(_equipmentIds, _equipmentQtys);
            SyncPair(_foodIds, _foodQtys);
            SyncPair(_fuelIds, _fuelQtys);
            SyncPair(_antigravIds, _antigravQtys);
            SyncPair(_meziyIds, _meziyQtys);
            SyncPair(_medicalIds, _medicalQtys);
            SyncPair(_techIds, _techQtys);
            if (_techInstanceIds == null) _techInstanceIds = new List<int>();
            while (_techInstanceIds.Count < (_techIds?.Count ?? 0)) _techInstanceIds.Add(0);
            while (_techInstanceIds.Count > (_techIds?.Count ?? 0)) _techInstanceIds.RemoveAt(_techInstanceIds.Count - 1);
        }

        private void EnsureInstanceListInSync(ItemType type)
        {
            if (type != ItemType.Tech) return;
            if (_techInstanceIds == null) _techInstanceIds = new List<int>();
            int count = _techIds?.Count ?? 0;
            while (_techInstanceIds.Count < count) _techInstanceIds.Add(0);
            while (_techInstanceIds.Count > count) _techInstanceIds.RemoveAt(_techInstanceIds.Count - 1);
        }

        private static void SyncPair(List<int> ids, List<int> qtys)
        {
            ids ??= new List<int>();
            qtys ??= new List<int>();
            EnsureQuantityListInSync(ids, qtys);
        }

        private static void SerializeIntList<T>(BufferSerializer<T> serializer, ref List<int> list) where T : IReaderWriter
        {
            if (serializer.IsReader)
            {
                int count = 0;
                serializer.SerializeValue(ref count);
                if (count > 0)
                {
                    list = new List<int>(count);
                    for (int i = 0; i < count; i++)
                    {
                        int id = 0;
                        serializer.SerializeValue(ref id);
                        list.Add(id);
                    }
                }
                else
                {
                    list = new List<int>();
                }
            }
            else
            {
                int count = list != null ? list.Count : 0;
                serializer.SerializeValue(ref count);
                if (count > 0 && list != null)
                {
                    for (int i = 0; i < count; i++)
                    {
                        int id = list[i];
                        serializer.SerializeValue(ref id);
                    }
                }
            }
        }

        /// <summary>T-KEY-02: serialization for InventorySlot list (Key items).</summary>
        private static void SerializeSlotList<T>(BufferSerializer<T> serializer, ref List<InventorySlot> list) where T : IReaderWriter
        {
            if (serializer.IsReader)
            {
                int count = 0;
                serializer.SerializeValue(ref count);
                if (count > 0)
                {
                    list = new List<InventorySlot>(count);
                    for (int i = 0; i < count; i++)
                    {
                        var slot = new InventorySlot();
                        slot.NetworkSerialize(serializer);
                        list.Add(slot);
                    }
                }
                else
                {
                    list = new List<InventorySlot>();
                }
            }
            else
            {
                int count = list != null ? list.Count : 0;
                serializer.SerializeValue(ref count);
                if (count > 0 && list != null)
                {
                    for (int i = 0; i < count; i++)
                    {
                        var slot = list[i];
                        slot.NetworkSerialize(serializer);
                    }
                }
            }
        }
    }
}
