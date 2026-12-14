using System;
using System.Collections.Generic;
using ProjectC.Trade.Config;
using ProjectC.Trade.Core;
using UnityEngine;

namespace ProjectC.Trade
{
    /// <summary>
    /// Тип контракта (GDD_25 секция 6.1)
    /// </summary>
    public enum ContractType
    {
        Standard,   // Стандартная доставка, фиксированная награда
        Urgent,     // Срочная доставка, таймер ×0.5, награда ×1.5
        Receipt     // "Под расписку" — товар бесплатно, не доставил = долг ×1.5
    }

    /// <summary>
    /// Состояние контракта
    /// </summary>
    public enum ContractState
    {
        Pending,    // Ожидает принятия
        Active,     // Активен, выполняется
        Completed,  // Успешно завершён
        Failed      // Провален (таймер истёк или отменён)
    }

    /// <summary>
    /// Уровень долга игрока (GDD_25 секция 6.2)
    /// </summary>
    public enum DebtLevel
    {
        None,           // 0 CR — нет долга
        Warning,        // 1-100 CR — предупреждение
        Restricted,     // 100-500 CR — ограничение контрактов
        Hunted,         // 500-1000 CR — патруль НП преследует
        Bounty,         // 1000+ CR — ордер на арест
        Headhunt        // 5000+ CR — наёмные охотники
    }

    /// <summary>
    /// Данные контракта на доставку груза.
    /// GDD_25 секция 6: Контрактная Система.
    /// Сессия 7: ContractSystem.
    /// </summary>
    [Serializable]
    public class ContractData
    {
        // === Идентификация ===
        [Tooltip("Уникальный ID контракта: contract_{fromLocation}_{itemId}_{index}")]
        public string contractId;

        [Tooltip("Тип контракта")]
        public ContractType type;

        [Tooltip("Текущее состояние")]
        public ContractState state = ContractState.Pending;

        // === Груз и маршрут ===
        [Tooltip("ID товара (TradeItemDefinition.itemId)")]
        public string itemId;

        [Tooltip("Количество единиц товара")]
        public int quantity;

        [Tooltip("ID локации отправления (primium, secundus, tertius, quartus)")]
        public string fromLocationId;

        [Tooltip("ID локации назначения")]
        public string toLocationId;

        // === Награда и стоимость ===
        [Tooltip("Награда за выполнение (вычисляется)")]
        public float reward;

        [Tooltip("Стоимость груза (basePrice × quantity) — для расписки")]
        public float cargoValue;

        // === Таймер (реальное время в секундах) ===
        [Tooltip("Лимит времени в секундах (0 = без лимита)")]
        public float timeLimit;

        [Tooltip("Оставшееся время в секундах")]
        public float timeRemaining;

        // === Игрок ===
        [Tooltip("ID игрока, принявшего контракт (0 = свободен)")]
        public ulong assignedPlayerId;

        /// <summary>
        /// UTC ticks момента перехода в Completed/Failed.
        /// Ноль означает legacy snapshot без terminal timestamp.
        /// </summary>
        public long terminalAtUtcTicks;

        // === Расписка (для типа Receipt) ===
        [Tooltip("Это контракт «под расписку»?")]
        public bool isReceiptContract;

        // === Receipt cargo ownership ===
        // Cargo is materialized into a player-owned ship only after the separate
        // ReceiveCargo operation succeeds. These fields are persisted so a
        // disconnect/reload cannot silently turn issued cargo into ordinary cargo.
        [Tooltip("Сколько contract-owned receipt cargo сейчас выдано в физический cargo")]
        public int receiptCargoIssuedQuantity;

        [Tooltip("Стабильный economy-ключ корабля (T-ECON06), в котором находится receipt cargo. Не NetworkObjectId.")]
        public string receiptCargoShipKey = "";

        [Tooltip("Класс корабля, в котором находится receipt cargo")]
        public ShipClass receiptCargoShipClass = ShipClass.Light;

        [Tooltip("Неиспользованный receipt cargo возвращён в абстрактный резерв контракта")]
        public bool receiptCargoReturnedToReserve;

        // ==================== МЕТОДЫ ====================

        // T-MCN02 P8: параметр npReputation удалён — он всегда передавался как 0 (мёртвый бонус);
        // формула награды при этом байт-в-байт прежняя, поведение не меняется.
        public static ContractData CreateConfigured(
            ContractType type,
            string itemId,
            int quantity,
            string fromLocationId,
            string toLocationId,
            float itemBasePrice,
            float distanceKm,
            float rewardMultiplier,
            float timeLimitSeconds,
            bool isReceiptContract,
            // T-CON01: цена покупки единицы груза в точке отправления (для Standard/Urgent —
            // награда считается от неё, чтобы контракт окупал закупку; cargoValue/Receipt — от itemBasePrice).
            float deliveryUnitPrice = -1f)
        {
            fromLocationId = MarketConfigCollector.NormalizeLocationId(fromLocationId);
            toLocationId = MarketConfigCollector.NormalizeLocationId(toLocationId);

            var contract = new ContractData
            {
                contractId = $"contract_{fromLocationId}_{itemId}_{UnityEngine.Random.Range(1000, 9999)}",
                type = type,
                state = ContractState.Pending,
                itemId = itemId,
                quantity = quantity,
                fromLocationId = fromLocationId,
                toLocationId = toLocationId,
                assignedPlayerId = 0,
                isReceiptContract = isReceiptContract
            };

            contract.cargoValue = itemBasePrice * quantity;
            if (isReceiptContract)
            {
                // T-CON01: Receipt — легаси-формула без изменений (груз бесплатный, база — канонический V).
                float baseReward = contract.cargoValue * 0.3f;
                float distanceMultiplier = 1.0f + (distanceKm / 100f) * 0.5f;

                contract.reward = baseReward
                    * distanceMultiplier
                    * Mathf.Max(0f, rewardMultiplier);
            }
            else
            {
                // T-CON01: Standard/Urgent покупают груз у продуцента — награда обязана окупать
                // закупку: originPrice × qty × (1.25 + 0.75×dist/100) × rewardMult
                // (3 км ≈1.27× цены закупки, 30 км ≈1.48×, 100 км ≈2.0×).
                float unitPrice = deliveryUnitPrice >= 0f ? deliveryUnitPrice : itemBasePrice;
                float purchaseCost = unitPrice * quantity;
                float distanceFactor = 1.25f + (Mathf.Max(0f, distanceKm) / 100f) * 0.75f;

                contract.reward = purchaseCost * distanceFactor * Mathf.Max(0f, rewardMultiplier);
            }
            contract.timeLimit = Mathf.Max(0f, timeLimitSeconds);
            contract.timeRemaining = contract.timeLimit;

            return contract;
        }


        /// <summary>
        /// Активировать контракт (принят игроком)
        /// </summary>
        public void Activate(ulong playerId)
        {
            assignedPlayerId = playerId;
            state = ContractState.Active;
            receiptCargoIssuedQuantity = 0;
            receiptCargoShipKey = string.Empty; // T-ECON06
            receiptCargoShipClass = ShipClass.Light;
            receiptCargoReturnedToReserve = false;
            // Таймер уже установлен в Create()
        }

        /// <summary>
        /// Обновить таймер (вызывается каждый кадр или тик)
        /// </summary>
        public void TickTimer(float deltaTime)
        {
            if (state != ContractState.Active) return;
            if (timeLimit <= 0f) return; // Без лимита

            timeRemaining -= deltaTime;
            if (timeRemaining <= 0f)
            {
                timeRemaining = 0f;
                state = ContractState.Failed;
                MarkTerminal();
            }
        }

        /// <summary>
        /// Завершить контракт успешно
        /// </summary>
        public void Complete()
        {
            state = ContractState.Completed;
            MarkTerminal();
        }

        /// <summary>
        /// Провалить контракт
        /// </summary>
        public void Fail()
        {
            state = ContractState.Failed;
            MarkTerminal();
        }

        private void MarkTerminal()
        {
            terminalAtUtcTicks = DateTime.UtcNow.Ticks;
        }

        /// <summary>
        /// Получить отображаемое имя типа контракта
        /// </summary>
        public string GetTypeDisplayName(ContractCatalog catalog = null)
        {
            if (catalog != null
                && catalog.TryGetContractType(type, out var definition)
                && definition != null
                && !string.IsNullOrWhiteSpace(definition.displayNameFallback))
            {
                return definition.displayNameFallback;
            }

            return type.ToString();
        }

        /// <summary>
        /// Получить цвет типа контракта для UI
        /// </summary>
        public Color GetTypeColor(ContractCatalog catalog = null)
        {
            if (catalog != null
                && catalog.TryGetContractType(type, out var definition)
                && definition != null)
            {
                return definition.uiColor;
            }

            return Color.white;
        }

        /// <summary>
        /// Получить оставшееся время в читаемом формате
        /// </summary>
        public string GetTimeRemainingString()
        {
            if (timeLimit <= 0f) return "∞";
            int minutes = Mathf.FloorToInt(timeRemaining / 60f);
            int seconds = Mathf.FloorToInt(timeRemaining % 60f);
            return $"{minutes}:{seconds:D2}";
        }

        /// <summary>
        /// Процент оставшегося времени (0-1)
        /// </summary>
        public float GetTimePercent()
        {
            if (timeLimit <= 0f) return 1f;
            return timeRemaining / timeLimit;
        }
    }
}
