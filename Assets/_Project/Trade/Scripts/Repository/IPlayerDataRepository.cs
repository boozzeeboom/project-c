using System;
using System.Collections.Generic;
using ProjectC.Trade.Core;
using ProjectC.Trade.Dto;

namespace ProjectC.Trade.Repository
{
    /// <summary>
    /// Результат попытки загрузки snapshot persistence.
    /// Loaded и ValidEmptySave означают валидный snapshot; остальные значения
    /// требуют отдельной политики и не должны трактоваться как пустой save.
    /// </summary>
    public enum RepositoryLoadStatus
    {
        NoSaveFound,
        Loaded,
        ValidEmptySave,
        CorruptSave,
        UnsupportedSchema
    }

    /// <summary>
    /// Интерфейс хранилища постоянных данных игрока и его кораблей.
    /// Реализации:
    ///   • <see cref="PlayerPrefsRepository"/> — по умолчанию (host-only, single-process).
    ///   • <see cref="ServerFileRepository"/> — P1, JSON-файлы (для dedicated server).
    ///
    /// Ключи:
    ///   credits:{clientId}                                 — общие кредиты
    ///   warehouse:{clientId}:{locationId}                  — склад
    ///   cargo:{shipKey}                                    — груз корабля (T-ECON06: стабильный
    ///                                                        economy-ключ, НЕ NetworkObjectId)
    /// </summary>
    public interface IPlayerDataRepository
    {
        /// <summary>
        /// Acquires the process-wide player-economy transaction lock.
        /// The scope serializes compound domain mutations; it does not make
        /// multiple files/keys crash-atomically committed.
        /// </summary>
        IDisposable AcquireTransactionLock();

        // --- Credits ---
        float GetCredits(ulong clientId);
        bool SetCredits(ulong clientId, float credits);
        /// <summary>T-ECON02: есть ли сохранённый аккаунт кредитов (отличает «никогда не было» от баланса 1000 по умолчанию) — для сида бюджетов NPC.</summary>
        bool HasSavedCredits(ulong clientId);
        bool TryModifyCredits(ulong clientId, float delta, out float newCredits, out string failReason);

        // --- Warehouse (привязан к локации) ---
        bool TryGetWarehouse(ulong clientId, string locationId, out List<WarehouseEntry> items);
        bool SetWarehouse(ulong clientId, string locationId, List<WarehouseEntry> items);

        // --- Cargo (T-ECON06: привязан к стабильному economy-ключу корабля, не к NetworkObjectId) ---
        bool TryGetCargo(string shipKey, out List<WarehouseEntry> items);
        bool SetCargo(string shipKey, List<WarehouseEntry> items);

        // --- Contracts (T-Q?? persistence) ---
        RepositoryLoadStatus TryLoadContracts(out ContractSaveData data);
        bool SaveContracts(ContractSaveData data);

        // --- Markets (runtime state persistence) ---
        RepositoryLoadStatus TryLoadMarkets(out MarketSaveData data);
        bool SaveMarkets(MarketSaveData data);
    }
}
