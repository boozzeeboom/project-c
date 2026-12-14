using System.Collections.Generic;
using ProjectC.Player;
using ProjectC.Trade.Core; // T-CARGO-01: ShipClass живёт здесь (перенесён из ProjectC.Player)
using UnityEngine;

namespace ProjectC.Trade.Core
{
    /// <summary>
    /// Server-side данные о грузе корабля. POCO.
    ///
    /// T-ECON06: персистентность и кэш TradeWorld ключуются стабильным economy-ключом корабля
    /// (GUID инстанса сцены, см. ShipController.ResolveEconomyKey) — НЕ NetworkObjectId:
    /// сдвиг сетевых id при правке сцены не должен пересаживать груз на другой hull.
    /// shipNetworkObjectId здесь — только текущий сетевой алиас для подписчиков/DTO.
    ///
    /// Хранится в <see cref="Repository.IPlayerDataRepository"/> под строковым stableKey.
    /// </summary>
    public class CargoData
    {
        /// <summary>T-ECON06: текущий сетевой id (обновляется TradeWorld при спавне/резолве; 0 = корабль сейчас не заспавнен).</summary>
        public ulong shipNetworkObjectId { get; internal set; }
        /// <summary>T-ECON06: стабильный ключ персистентности (GUID инстанса или санитизированный fallback).</summary>
        public readonly string stableKey;
        public readonly ShipClass shipClass;
        private readonly List<WarehouseEntry> _items = new List<WarehouseEntry>();

        // T-CARGO-06: если override установлен (из ShipCargoRegistry) — TryAdd
        // использует его вместо статического ShipClassLimits.Get(shipClass).
        private ShipClassLimits.Limits? _limitsOverride;

        public void SetLimitsOverride(ShipClassLimits.Limits limits)
        {
            _limitsOverride = limits;
        }

        public void ClearLimitsOverride()
        {
            _limitsOverride = null;
        }

        public IReadOnlyList<WarehouseEntry> Items => _items;

        public CargoData(ulong shipNetworkObjectId, ShipClass shipClass)
            : this(shipNetworkObjectId, shipClass, null)
        {
        }

        /// <summary>T-ECON06: создание по стабильному ключу (корабль может быть не заспавнен — netId=0).</summary>
        public CargoData(ulong shipNetworkObjectId, ShipClass shipClass, string stableKey)
        {
            this.shipNetworkObjectId = shipNetworkObjectId;
            this.shipClass = shipClass;
            this.stableKey = stableKey;
        }

        /// <summary>
        /// Quantity of ordinary cargo only. Receipt cargo is intentionally excluded
        /// so generic trade/exchange/delivery operations cannot consume it.
        /// </summary>
        public int GetQuantity(string itemId)
        {
            int total = 0;
            for (int i = 0; i < _items.Count; i++)
            {
                var entry = _items[i];
                if (!entry.IsContractOwned && entry.itemId == itemId)
                    total += entry.quantity;
            }
            return total;
        }

        public int GetContractOwnedQuantity(string itemId, string contractId, ulong ownerPlayerId)
        {
            int total = 0;
            for (int i = 0; i < _items.Count; i++)
            {
                var entry = _items[i];
                if (entry.IsContractOwned
                    && entry.itemId == itemId
                    && entry.contractId == contractId
                    && entry.contractOwnerPlayerId == ownerPlayerId)
                {
                    total += entry.quantity;
                }
            }
            return total;
        }

        public bool TryAdd(string itemId, int quantity, TradeItemDefinitionResolver resolver, out string failReason)
        {
            failReason = null;
            if (string.IsNullOrEmpty(itemId) || quantity <= 0) { failReason = "invalid_args"; return false; }

            // T-CARGO-06: лимиты = _limitsOverride (если установлен TradeWorld) или
            // статический fallback по shipClass. Установка через SetLimitsOverride().
            var limits = _limitsOverride ?? ShipClassLimits.Get(shipClass);
            int itemSlots = resolver.GetSlots(itemId);
            float itemWeight = resolver.GetWeight(itemId);
            float itemVolume = resolver.GetVolume(itemId);

            float newWeight = ComputeTotalWeight(resolver) + itemWeight * quantity;
            float newVolume = ComputeTotalVolume(resolver) + itemVolume * quantity;
            int newSlots = ComputeTotalSlots(resolver) + itemSlots * quantity;

            if (newWeight > limits.maxWeight) { failReason = "cargo_max_weight"; return false; }
            if (newVolume > limits.maxVolume) { failReason = "cargo_max_volume"; return false; }
            if (newSlots > limits.maxSlots) { failReason = "cargo_max_slots"; return false; }

            int idx = -1;
            for (int i = 0; i < _items.Count; i++)
            {
                if (!_items[i].IsContractOwned && _items[i].itemId == itemId)
                {
                    idx = i;
                    break;
                }
            }
            if (idx >= 0)
            {
                var e = _items[idx];
                e.quantity += quantity;
                _items[idx] = e;
            }
            else
            {
                _items.Add(new WarehouseEntry(itemId, quantity));
            }
            return true;
        }

        /// <summary>
        /// Add cargo owned by one exact Receipt contract. It is stored as a
        /// separate entry even when ordinary cargo has the same itemId.
        /// </summary>
        public bool TryAddContractOwned(
            string itemId,
            int quantity,
            string contractId,
            ulong ownerPlayerId,
            TradeItemDefinitionResolver resolver,
            out string failReason)
        {
            failReason = null;
            if (string.IsNullOrEmpty(itemId)
                || quantity <= 0
                || string.IsNullOrEmpty(contractId))
            {
                failReason = "invalid_args";
                return false;
            }

            var limits = _limitsOverride ?? ShipClassLimits.Get(shipClass);
            int itemSlots = resolver.GetSlots(itemId);
            float itemWeight = resolver.GetWeight(itemId);
            float itemVolume = resolver.GetVolume(itemId);
            float newWeight = ComputeTotalWeight(resolver) + itemWeight * quantity;
            float newVolume = ComputeTotalVolume(resolver) + itemVolume * quantity;
            int newSlots = ComputeTotalSlots(resolver) + itemSlots * quantity;

            if (newWeight > limits.maxWeight) { failReason = "cargo_max_weight"; return false; }
            if (newVolume > limits.maxVolume) { failReason = "cargo_max_volume"; return false; }
            if (newSlots > limits.maxSlots) { failReason = "cargo_max_slots"; return false; }

            int idx = -1;
            for (int i = 0; i < _items.Count; i++)
            {
                var entry = _items[i];
                if (entry.IsContractOwned
                    && entry.itemId == itemId
                    && entry.contractId == contractId
                    && entry.contractOwnerPlayerId == ownerPlayerId)
                {
                    idx = i;
                    break;
                }
            }

            if (idx >= 0)
            {
                var entry = _items[idx];
                entry.quantity += quantity;
                _items[idx] = entry;
            }
            else
            {
                _items.Add(new WarehouseEntry(itemId, quantity, contractId, ownerPlayerId));
            }
            return true;
        }

        public bool TryRemove(string itemId, int quantity, out string failReason)
        {
            failReason = null;
            if (string.IsNullOrEmpty(itemId) || quantity <= 0) { failReason = "invalid_args"; return false; }
            int idx = -1;
            for (int i = 0; i < _items.Count; i++)
            {
                if (!_items[i].IsContractOwned && _items[i].itemId == itemId)
                {
                    idx = i;
                    break;
                }
            }
            if (idx < 0) { failReason = "item_not_in_cargo"; return false; }
            if (_items[idx].quantity < quantity) { failReason = "insufficient_quantity"; return false; }

            var e = _items[idx];
            e.quantity -= quantity;
            if (e.quantity <= 0) _items.RemoveAt(idx);
            else _items[idx] = e;
            return true;
        }

        public bool TryRemoveContractOwned(
            string itemId,
            int quantity,
            string contractId,
            ulong ownerPlayerId,
            out string failReason)
        {
            failReason = null;
            if (string.IsNullOrEmpty(itemId)
                || quantity <= 0
                || string.IsNullOrEmpty(contractId))
            {
                failReason = "invalid_args";
                return false;
            }

            int idx = -1;
            for (int i = 0; i < _items.Count; i++)
            {
                var entry = _items[i];
                if (entry.IsContractOwned
                    && entry.itemId == itemId
                    && entry.contractId == contractId
                    && entry.contractOwnerPlayerId == ownerPlayerId)
                {
                    idx = i;
                    break;
                }
            }

            if (idx < 0) { failReason = "contract_cargo_missing"; return false; }
            if (_items[idx].quantity < quantity) { failReason = "insufficient_quantity"; return false; }

            var ownedEntry = _items[idx];
            ownedEntry.quantity -= quantity;
            if (ownedEntry.quantity <= 0) _items.RemoveAt(idx);
            else _items[idx] = ownedEntry;
            return true;
        }

        public float ComputeTotalWeight(TradeItemDefinitionResolver resolver)
        {
            float t = 0;
            for (int i = 0; i < _items.Count; i++)
                t += resolver.GetWeight(_items[i].itemId) * _items[i].quantity;
            return t;
        }

        public float ComputeTotalVolume(TradeItemDefinitionResolver resolver)
        {
            float t = 0;
            for (int i = 0; i < _items.Count; i++)
                t += resolver.GetVolume(_items[i].itemId) * _items[i].quantity;
            return t;
        }

        public int ComputeTotalSlots(TradeItemDefinitionResolver resolver)
        {
            int t = 0;
            for (int i = 0; i < _items.Count; i++)
                t += resolver.GetSlots(_items[i].itemId) * _items[i].quantity;
            return t;
        }

        public void LoadFrom(List<WarehouseEntry> items)
        {
            _items.Clear();
            if (items == null) return;
            for (int i = 0; i < items.Count; i++)
                if (!string.IsNullOrEmpty(items[i].itemId) && items[i].quantity > 0)
                    _items.Add(items[i]);
        }

        public List<WarehouseEntry> SaveToList()
        {
            var list = new List<WarehouseEntry>(_items.Count);
            for (int i = 0; i < _items.Count; i++)
                if (_items[i].quantity > 0) list.Add(_items[i]);
            return list;
        }

        public void Clear() => _items.Clear();
    }

    /// <summary>
    /// Лимиты корабля по классу. Копия значений из CargoSystem, чтобы серверная
    /// логика не зависела от MonoBehaviour-компонента.
    /// T-CARGO-03: penaltyFactor перенесён сюда из CargoSystem.cs:49-52,
    /// чтобы GetSpeedPenalty жил в TradeWorld, а не в удаляемом legacy-коде.
    /// </summary>
    public static class ShipClassLimits
    {
        public struct Limits
        {
            public int maxSlots;
            public float maxWeight;
            public float maxVolume;
            public float penaltyFactor; // T-CARGO-03: для GetSpeedPenalty
        }

        public static Limits Get(ShipClass cls)
        {
            switch (cls)
            {
                case ShipClass.Light:   return new Limits { maxSlots = 48,  maxWeight = 400f,  maxVolume = 3f,  penaltyFactor = 0.05f }; // T-ECON02 лестница §10
                case ShipClass.Medium:  return new Limits { maxSlots = 140, maxWeight = 1200f, maxVolume = 8f,  penaltyFactor = 0.08f };
                case ShipClass.HeavyI:  return new Limits { maxSlots = 360, maxWeight = 3500f, maxVolume = 24f, penaltyFactor = 0.10f };
                case ShipClass.HeavyII: return new Limits { maxSlots = 720, maxWeight = 7000f, maxVolume = 48f, penaltyFactor = 0.12f };
                default: return new Limits { maxSlots = 48, maxWeight = 400f, maxVolume = 3f, penaltyFactor = 0.05f };
            }
        }
    }
}
