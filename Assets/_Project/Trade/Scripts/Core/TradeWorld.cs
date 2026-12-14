using System;
using System.Collections.Generic;
using ProjectC.Player;
using ProjectC.Trade.Config;
using ProjectC.Trade.Repository;
using ProjectC.Trade.Service;
using UnityEngine;

namespace ProjectC.Trade.Core
{
    /// <summary>
    /// Серверный singleton, держащий всё runtime-состояние торговли:
    ///   • Markets (locationId → MarketState)
    ///   • NPC-трейдеры
    ///   • Активные события
    ///   • Связь с IPlayerDataRepository для warehouse/cargo/credits
    ///
    /// Не NetworkBehaviour. Не MonoBehaviour. НЕ сериализуется в сцену.
    /// Создаётся в <see cref="Network.MarketServer.OnNetworkSpawn"/> на сервере.
    ///
    /// Все мутации — здесь. Клиент получает только снепшоты.
    /// </summary>
    public class TradeWorld
    {
        public static TradeWorld Instance { get; private set; }

        public IPlayerDataRepository Repository { get; private set; }
        public TradeItemDefinitionResolver Resolver { get; private set; }

        private readonly Dictionary<string, MarketState> _markets = new Dictionary<string, MarketState>();
        // T-X1: renamed NPCTrader → MarketTrader (M9 cleanup). _npcTraders list name kept for source compat.
        private readonly List<MarketTrader> _npcTraders = new List<MarketTrader>();
        private readonly List<MarketEvent> _activeEvents = new List<MarketEvent>();

        private bool _marketDirty;

        public IReadOnlyDictionary<string, MarketState> Markets => _markets;
        public IReadOnlyList<MarketTrader> NpcTraders => _npcTraders;
        public IReadOnlyList<MarketEvent> ActiveEvents => _activeEvents;

        public bool IsInitialized { get; private set; }

        // Не перезаписываем сохранение после corruption/future-schema rejection.
        private bool _persistenceWriteBlocked;

        // ========================================================
        // T-CARGO-03: События для подписчиков (ShipController, UI)
        // ========================================================
        // OnCargoChanged вызывается при ЛЮБОЙ мутации cargo корабля:
        //   • TryLoadToShip / TryUnloadFromShip (явные операции игрока)
        //   • GetOrLoadCargo (первая загрузка из репозитория)
        //   • InvalidateCargo (явная инвалидация)
        // Подписчики (ShipController) используют это для обновления NetworkVariable.
        // ========================================================
        public event Action<ulong> OnCargoChanged;

        /// <summary>
        /// T-CARGO-UI-02: Публичный доступ для внешних систем (ShipCargoServer),
        /// которые мутируют CargoData напрямую. Вызывает OnCargoChanged →
        /// ShipController.UpdateTelemetryState → NetworkVariable sync → UI.
        /// </summary>
        public void NotifyCargoChanged(ulong shipNetworkObjectId)
        {
            OnCargoChanged?.Invoke(shipNetworkObjectId);
        }

        // ========================================================
        // T-CARGO-NPC-01: Server-only NPC trader API.
        // ========================================================
        // Отдельные методы (не перегрузки TryBuy/TrySell), потому что:
        //   1. NPC не имеет warehouse на этой станции — товар идёт market.stock ↔ cargo.
        //   2. useUnlimitedCredits=true скипает проверку кредитов (PlayerPrefsRepository
        //      клампит к 0 и не любит Infinity; см. D33 в T_CARGO_NPC_01_DESIGN_2026-07-03.md).
        //   3. Минимальный surface change — существующий TryBuy/TrySell контракт НЕ ломается.
        //   4. Symmetric: TryNpcBuy (market.stock → cargo) + TryNpcSell (cargo → market.stock).
        // ========================================================
        // Проверка доступа к рынку (T-CARGO-NPC-01 fix #4, 2026-07-03):
        //   - Для ИГРОКА: MarketServer.RequestBuyRpc → MarketZone.IsPlayerInZone(clientId)
        //     (радиус Zone.TradeRadius, обычно ~50м).
        //   - Для NPC: MarketZone не используется (NPC не имеет clientId).
        //     Доступ гарантируется FSM-инвариантом: NpcShipController.NavTick вызывает
        //     RunDwellCargoTrade ТОЛЬКО из блока CurrentMode == Docked, где
        //     ShipController.IsDocked == true (т.е. NPC физически на паде станции).
        //     Доп. guard ниже — defense-in-depth на случай прямого вызова из неправильного места.
        // ========================================================

        /// <summary>
        /// Server-only: проверить, что NPC-корабль реально docked на станции с этим locationId.
        /// Использует ShipController.IsDocked (физический контакт с падом) + lookup станции
        /// через DockingZoneRegistry (станция docked-корабля == станция с этим locationId).
        /// Returns: true если NPC на паде станции с этим locationId.
        /// </summary>
        public static bool IsNpcDockedAtStation(ulong npcShipNetworkObjectId, string locationId)
        {
            if (npcShipNetworkObjectId == 0 || string.IsNullOrEmpty(locationId)) return false;
            var nm = Unity.Netcode.NetworkManager.Singleton;
            if (nm == null || nm.SpawnManager == null) return false;
            if (!nm.SpawnManager.SpawnedObjects.TryGetValue(npcShipNetworkObjectId, out var no)) return false;
            if (no == null) return false;
            var ship = no.GetComponent<Player.ShipController>();
            if (ship == null || !ship.IsDocked) return false;
            // Смотрим станцию docked-корабля
            var station = Docking.Network.DockingZoneRegistry.GetByLocation(locationId);
            if (station == null) return false;
            // ship.transform.position в радиусе станции (ShipDockRadius) — здесь простая
            // distance-check, потому что у нас уже есть IsDocked (физический контакт с падом).
            // Если IsDocked == true, NPC на паде. Доп. distance-check для over-engineering-safety.
            // Reuse static const (если есть) или hardcode 100m (типичный max радиус станции).
            const float kMaxStationRadiusM = 200f; // 2× типичного ShipDockRadius
            float distSq = (ship.transform.position - station.transform.position).sqrMagnitude;
            return distSq <= kMaxStationRadiusM * kMaxStationRadiusM;
        }

        /// <summary>
        /// NPC-курьер покупает qty единиц itemId с рынка locationId в cargo своего корабля.
        /// Товар списывается с market.availableStock и кладётся в cargo напрямую
        /// (минуя warehouse, которого у NPC нет). credits не списываются.
        /// Returns: TradeResult (как TryBuy), но с npcClientId подставленным в result-структуру.
        /// </summary>
        public TradeResult TryNpcBuy(
            ulong npcClientId,
            string locationId,
            string itemId,
            int quantity,
            ulong npcShipNetworkObjectId,
            ShipClass shipClass,
            bool useUnlimitedCredits)
        {
            return RepositoryTransactionScope.Execute(
                Repository,
                () => TryNpcBuyCore(npcClientId, locationId, itemId, quantity, npcShipNetworkObjectId, shipClass, useUnlimitedCredits));
        }

        private TradeResult TryNpcBuyCore(
            ulong npcClientId,
            string locationId,
            string itemId,
            int quantity,
            ulong npcShipNetworkObjectId,
            ShipClass shipClass,
            bool useUnlimitedCredits)
        {
            // 1. Валидация (аналогично TryBuy)
            if (string.IsNullOrEmpty(itemId) || quantity <= 0)
                return TradeResult.Fail(TradeResultCode.InvalidArgs, "invalid_args", 0f, null, null);
            if (string.IsNullOrEmpty(locationId))
                return TradeResult.Fail(TradeResultCode.NotInZone, "no_location", 0f, null, null);
            if (npcShipNetworkObjectId == 0)
                return TradeResult.Fail(TradeResultCode.InvalidArgs, "invalid_args_npc_ship_id", 0f, null, null);
            if (!MarketExists(locationId))
                return TradeResult.Fail(TradeResultCode.MarketNotFound, $"market '{locationId}' not found", 0f, null, null);
            if (npcClientId == 0)
                return TradeResult.Fail(TradeResultCode.InvalidArgs, "npcClientId==0 reserved for server", 0f, null, null);

            // T-CARGO-NPC-01 fix #4 (2026-07-03): defense-in-depth — проверить что NPC
            // физически docked на станции с этим locationId. FSM должна это гарантировать
            // (RunDwellCargoTrade вызывается только из Docked-блока), но на случай
            // будущих изменений — явный guard. Стоит ~0.01ms.
            if (!IsNpcDockedAtStation(npcShipNetworkObjectId, locationId))
                return TradeResult.Fail(TradeResultCode.NotInZone, $"npc {npcShipNetworkObjectId} not docked at station '{locationId}'", 0f, null, null);

            var market = GetMarket(locationId);
            if (market == null)
                return TradeResult.Fail(TradeResultCode.MarketNotFound, $"market '{locationId}' lost after check", 0f, null, null);
            // T-MCN02 P13: tradeMode enforced и на NPC-путях (раньше только allowBuy).
            if (market.config != null && market.config.tradeMode == MarketTradeMode.SellOnly)
                return TradeResult.Fail(TradeResultCode.NotAllowed, "market is sell-only", 0f, null, null);
            var item = market.GetItem(itemId);
            if (item == null || item.config == null)
                return TradeResult.Fail(TradeResultCode.ItemNotInMarket, "item not in market", 0f, null, null);
            if (!item.config.allowBuy)
                return TradeResult.Fail(TradeResultCode.ItemBuyDisabled, "buy disabled", 0f, null, null);

            // 2. Stock check
            item.RecalculatePrice();
            if (item.currentPrice <= 0f)
                return TradeResult.Fail(TradeResultCode.PriceInvalid, "price=0", 0f, null, null);
            if (item.availableStock < quantity)
                return TradeResult.Fail(TradeResultCode.InsufficientStock, "stock", 0f, null, null);

            // 3. Credits check — скипаем если useUnlimitedCredits
            //    Иначе — стандартная проверка через Repository (для будущей экономики NPC).
            float totalCost = item.currentPrice * quantity;
            if (!useUnlimitedCredits)
            {
                float currentCredits = Repository.GetCredits(npcClientId);
                if (currentCredits < totalCost)
                    return TradeResult.Fail(TradeResultCode.InsufficientCredits,
                        $"need {totalCost:F0}, have {currentCredits:F0}", currentCredits, null, null);
                if (!Repository.TryModifyCredits(npcClientId, -totalCost, out _, out var credFail))
                    return TradeResult.Fail(TradeResultCode.InsufficientCredits, credFail, currentCredits, null, null);
            }

            // 4. Cargo NPC-корабля
            var cargo = GetOrLoadCargo(npcShipNetworkObjectId, shipClass);
            if (cargo == null)
                return TradeResult.Fail(TradeResultCode.InvalidArgs, "cargo=null (npc ship not registered?)", 0f, null, null);

            // 5. Pre-check cargo limits (force-register через NetworkManager если ещё не в реестре)
            // T-ECON02: кредиты уже списаны выше — при отказе груза возвращаем оборотку, иначе она сгорает молча.
            if (TryCheckEffectiveCargoLimits(npcShipNetworkObjectId, cargo, itemId, quantity, out var effFail))
            {
                if (!useUnlimitedCredits) Repository.TryModifyCredits(npcClientId, totalCost, out _, out _);
                return TradeResult.Fail(MapCargoFail(effFail), effFail, 0f, null, cargo);
            }

            if (!cargo.TryAdd(itemId, quantity, Resolver, out var cargoFail))
            {
                if (!useUnlimitedCredits) Repository.TryModifyCredits(npcClientId, totalCost, out _, out _);
                return TradeResult.Fail(MapCargoFail(cargoFail), cargoFail, 0f, null, cargo);
            }

            // 6. Commit: stock update + price formula + persist cargo
            item.availableStock -= quantity;
            PriceFormula.ApplyBuy(item, quantity, market.PriceFloorRatio, market.PriceCeilingRatio);
            SaveCargo(npcShipNetworkObjectId, cargo.SaveToList());
            SaveAll();

            OnCargoChanged?.Invoke(npcShipNetworkObjectId);
            Debug.Log($"[TradeWorld] NPC_BUY npc={npcClientId:X} loc={locationId} ship={npcShipNetworkObjectId} item={itemId} qty={quantity} cost={totalCost:F0} (unlimited={useUnlimitedCredits})");
            return TradeResult.Ok(useUnlimitedCredits ? float.PositiveInfinity : Repository.GetCredits(npcClientId),
                item.availableStock, null, cargo);
        }

        /// <summary>
        /// NPC-курьер продаёт qty единиц itemId из cargo своего корабля на рынок locationId.
        /// Товар списывается из cargo и добавляется в market.availableStock.
        /// credits НЕ начисляются (useUnlimitedCredits=true → кошелёк бесполезен).
        /// Returns: TradeResult.
        /// </summary>
        public TradeResult TryNpcSell(
            ulong npcClientId,
            string locationId,
            string itemId,
            int quantity,
            ulong npcShipNetworkObjectId,
            ShipClass shipClass,
            bool useUnlimitedCredits)
        {
            return RepositoryTransactionScope.Execute(
                Repository,
                () => TryNpcSellCore(npcClientId, locationId, itemId, quantity, npcShipNetworkObjectId, shipClass, useUnlimitedCredits));
        }

        private TradeResult TryNpcSellCore(
            ulong npcClientId,
            string locationId,
            string itemId,
            int quantity,
            ulong npcShipNetworkObjectId,
            ShipClass shipClass,
            bool useUnlimitedCredits)
        {
            // 1. Валидация
            if (string.IsNullOrEmpty(itemId) || quantity <= 0)
                return TradeResult.Fail(TradeResultCode.InvalidArgs, "invalid_args", 0f, null, null);
            if (string.IsNullOrEmpty(locationId))
                return TradeResult.Fail(TradeResultCode.NotInZone, "no_location", 0f, null, null);
            if (npcShipNetworkObjectId == 0)
                return TradeResult.Fail(TradeResultCode.InvalidArgs, "invalid_args_npc_ship_id", 0f, null, null);
            if (!MarketExists(locationId))
                return TradeResult.Fail(TradeResultCode.MarketNotFound, $"market '{locationId}' not found", 0f, null, null);
            if (npcClientId == 0)
                return TradeResult.Fail(TradeResultCode.InvalidArgs, "npcClientId==0 reserved for server", 0f, null, null);

            // T-CARGO-NPC-01 fix #4 (2026-07-03): см. TryNpcBuy — defense-in-depth.
            if (!IsNpcDockedAtStation(npcShipNetworkObjectId, locationId))
                return TradeResult.Fail(TradeResultCode.NotInZone, $"npc {npcShipNetworkObjectId} not docked at station '{locationId}'", 0f, null, null);

            var market = GetMarket(locationId);
            if (market == null)
                return TradeResult.Fail(TradeResultCode.MarketNotFound, $"market '{locationId}' lost after check", 0f, null, null);
            // T-MCN02 P13: tradeMode enforced и на NPC-путях (раньше только allowSell).
            if (market.config != null && market.config.tradeMode == MarketTradeMode.BuyOnly)
                return TradeResult.Fail(TradeResultCode.NotAllowed, "market is buy-only", 0f, null, null);
            var item = market.GetItem(itemId);
            // T-ECON02: buyAnyItem-рынки (Примум/дороги) принимают любой товар по глобальной цене скупки;
            // листингованная позиция при этом накапливает сток (см. шаг 4).
            bool useGlobal = false; float globalPrice = -1f;
            if (market.config != null && market.config.buyAnyItem && market.config.globalBuyPriceConfig != null)
            {
                globalPrice = market.config.globalBuyPriceConfig.GetBuyPrice(itemId);
                useGlobal = globalPrice >= 0f;
            }
            if (!useGlobal)
            {
                if (item == null || item.config == null)
                    return TradeResult.Fail(TradeResultCode.ItemNotInMarket, "item not in market", 0f, null, null);
                if (!item.config.allowSell)
                    return TradeResult.Fail(TradeResultCode.ItemSellDisabled, "sell disabled", 0f, null, null);
            }

            // 2. Cargo remove
            var cargo = GetOrLoadCargo(npcShipNetworkObjectId, shipClass);
            if (cargo == null)
                return TradeResult.Fail(TradeResultCode.InvalidArgs, "cargo=null (npc ship not registered?)", 0f, null, null);

            if (!cargo.TryRemove(itemId, quantity, out var cargoFail))
                return TradeResult.Fail(MapCargoFail(cargoFail), cargoFail, 0f, null, cargo);

            // 3. Market update + price formula. Цена фиксируется ДО ApplySell (как у игрока) —
            //    раньше бралась уже просевшая цена × жёсткие 0.8, что ломало экономику Примума (12×).
            if (item != null) item.RecalculatePrice(market.PriceFloorRatio, market.PriceCeilingRatio);
            float priceBefore = useGlobal ? globalPrice : (item != null ? item.currentPrice : 0f);
            if (priceBefore <= 0f)
            {
                // откат cargo
                cargo.TryAdd(itemId, quantity, Resolver, out _);
                return TradeResult.Fail(TradeResultCode.PriceInvalid, "price=0", 0f, null, cargo);
            }

            // 4. Stock update + price formula + persist
            if (item != null)
            {
                item.availableStock += quantity;
                PriceFormula.ApplySell(item, quantity, market.PriceFloorRatio, market.PriceCeilingRatio);
            }
            SaveCargo(npcShipNetworkObjectId, cargo.SaveToList());
            SaveAll();

            // 5. Credits — комиссия рынка та же, что у игрока; при unlimited кошелёк не трогаем.
            float sellCommission = market.config != null ? market.config.sellCommission : 0.8f;
            float revenue = priceBefore * quantity * sellCommission;
            if (!useUnlimitedCredits)
            {
                Repository.TryModifyCredits(npcClientId, revenue, out _, out _);
            }

            OnCargoChanged?.Invoke(npcShipNetworkObjectId);
            Debug.Log($"[TradeWorld] NPC_SELL npc={npcClientId:X} loc={locationId} ship={npcShipNetworkObjectId} item={itemId} qty={quantity} revenue={revenue:F0} (unlimited={useUnlimitedCredits})");
            return TradeResult.Ok(useUnlimitedCredits ? float.PositiveInfinity : Repository.GetCredits(npcClientId),
                item.availableStock, null, cargo);
        }

        // ========================================================
        // INITIALIZATION
        // ========================================================

        public static TradeWorld CreateAndInitialize(
            IEnumerable<MarketConfig> configs,
            IPlayerDataRepository repository,
            TradeItemDefinitionResolver resolver,
            bool initDefaultTraders = true,
            bool initDefaultEvents = true)
        {
            var w = new TradeWorld();
            w.Initialize(configs, repository, resolver, initDefaultTraders, initDefaultEvents);
            Instance = w;
            return w;
        }

        public void Initialize(
            IEnumerable<MarketConfig> configs,
            IPlayerDataRepository repository,
            TradeItemDefinitionResolver resolver,
            bool initDefaultTraders = true,
            bool initDefaultEvents = true)
        {
            if (IsInitialized)
            {
                Debug.LogWarning("[TradeWorld] уже инициализирован, повторная инициализация игнорируется");
                return;
            }

            Repository = repository ?? throw new ArgumentNullException(nameof(repository));
            Resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));

            _markets.Clear();
            if (configs != null)
            {
                foreach (var cfg in configs)
                {
                    if (cfg == null || string.IsNullOrEmpty(cfg.locationId)) continue;
                    var key = MarketConfigCollector.NormalizeLocationId(cfg.locationId);
                    if (_markets.ContainsKey(key))
                    {
                        Debug.LogWarning($"[TradeWorld] дубликат locationId: {cfg.locationId}, пропускаю");
                        continue;
                    }
                    var state = new MarketState(key, cfg);
                    state.Initialize();
                    _markets[key] = state;
                }
            }

            _npcTraders.Clear();
            if (initDefaultTraders) InitDefaultNPCTraders();

            _activeEvents.Clear();
            if (initDefaultEvents) InitDefaultMarketEvents();

            // Load persisted runtime state (overlays saved fields on config-initialized markets/events)
            LoadAll();

            IsInitialized = true;
            Debug.Log($"[TradeWorld] инициализирован: markets={_markets.Count}, npcTraders={_npcTraders.Count}, events={_activeEvents.Count}");
        }

        public void Shutdown()
        {
            SaveAll();
            _markets.Clear();
            _npcTraders.Clear();
            _activeEvents.Clear();
            _persistenceWriteBlocked = false;
            if (Instance == this) Instance = null;
            IsInitialized = false;
        }

        // ========================================================
        // PERSISTENCE
        // ========================================================

        /// <summary>
        /// Save all runtime market state (stock, demand/supply, events) to repository.
        /// Called after every mutation (buy/sell/npc/event) and on shutdown.
        /// </summary>
        public bool SaveAll()
        {
            return RepositoryTransactionScope.Execute(Repository, SaveAllCore);
        }

        private bool SaveAllCore()
        {
            if (Repository == null || _persistenceWriteBlocked || _markets.Count == 0) return false;

            var dto = new Dto.MarketSaveData();

            foreach (var kv in _markets)
            {
                var m = kv.Value;
                if (m == null || m.Items.Count == 0) continue;

                var locEntry = new Dto.MarketLocationSaveEntry { locationId = m.locationId };
                foreach (var ikv in m.Items)
                {
                    var item = ikv.Value;
                    if (item == null) continue;
                    locEntry.items.Add(new Dto.MarketItemSaveEntry
                    {
                        itemId = item.ItemId,
                        availableStock = item.availableStock,
                        demandFactor = item.demandFactor,
                        supplyFactor = item.supplyFactor,
                        eventMultiplier = item.eventMultiplier,
                        version = item.version,
                    });
                }
                dto.markets.Add(locEntry);
            }

            foreach (var evt in _activeEvents)
            {
                if (evt == null) continue;
                dto.events.Add(new Dto.MarketEventSaveEntry
                {
                    eventId = evt.eventId,
                    isActive = evt.isActive,
                    remainingSeconds = evt.remainingSeconds,
                    cooldownRemaining = evt.cooldownRemaining,
                    startTimeUnscaled = evt.startTimeUnscaled,
                });
            }

            return Repository.SaveMarkets(dto);
        }

        /// <summary>
        /// Load persisted market state and overlay on config-initialized markets/events.
        /// Called once at end of Initialize(), after markets are created from MarketConfig.
        ///
        /// Strategy: markets already have items from config; we overlay saved runtime fields
        /// (availableStock, demandFactor, supplyFactor, eventMultiplier, version) on matching
        /// itemId. Items not in config are ignored. Events are matched by eventId.
        /// </summary>
        private void LoadAll()
        {
            if (!TryLoadPersistedMarkets(out var dto, out var loadStatus)) return;

            int loadedItems = 0;

            // Overlay market item state
            if (dto.markets != null)
            {
                foreach (var locEntry in dto.markets)
                {
                    if (string.IsNullOrEmpty(locEntry.locationId)) continue;
                    var market = GetMarket(locEntry.locationId);
                    if (market == null) continue;
                    loadedItems += OverlayMarketItems(market, locEntry.items);
                }
            }

            // Overlay event state
            if (dto.events != null)
            {
                foreach (var evtEntry in dto.events)
                {
                    if (string.IsNullOrEmpty(evtEntry.eventId)) continue;
                    for (int i = 0; i < _activeEvents.Count; i++)
                    {
                        var evt = _activeEvents[i];
                        if (evt == null || evt.eventId != evtEntry.eventId) continue;

                        evt.isActive = evtEntry.isActive;
                        evt.remainingSeconds = evtEntry.remainingSeconds;
                        evt.cooldownRemaining = evtEntry.cooldownRemaining;
                        evt.startTimeUnscaled = evtEntry.startTimeUnscaled;

                        // If event was active when saved, re-apply its effect to markets
                        if (evt.isActive)
                        {
                            foreach (var market in _markets.Values)
                                evt.ApplyToMarket(market);
                        }
                        break;
                    }
                }
            }

            Debug.Log($"[TradeWorld] Loaded markets from repository: status={loadStatus}, items={loadedItems}, events={dto.events?.Count ?? 0}");
        }

        // T-ECON07: чтение персист-снапшота с той же семантикой отказов, что была в LoadAll
        // (NoSaveFound — тихо мимо; corrupt/unsupported/null dto — блокируем запись, чтобы не
        // затереть хороший сейв мусором). Выделено из LoadAll для досборки рынков (RegisterMarket).
        private bool TryLoadPersistedMarkets(out Dto.MarketSaveData dto, out RepositoryLoadStatus loadStatus)
        {
            dto = null;
            loadStatus = RepositoryLoadStatus.NoSaveFound;
            if (Repository == null) return false;

            loadStatus = Repository.TryLoadMarkets(out dto);
            if (loadStatus == RepositoryLoadStatus.NoSaveFound)
                return false;

            if (loadStatus == RepositoryLoadStatus.CorruptSave
                || loadStatus == RepositoryLoadStatus.UnsupportedSchema)
            {
                _persistenceWriteBlocked = true;
                Debug.LogError($"[TradeWorld] markets snapshot rejected: {loadStatus}");
                return false;
            }

            if (dto == null)
            {
                _persistenceWriteBlocked = true;
                Debug.LogError("[TradeWorld] repository returned a successful market load status with null data");
                return false;
            }

            return true;
        }

        // T-ECON07: оверлей сохранённого состояния на позиции одного рынка (тело цикла из LoadAll).
        private static int OverlayMarketItems(MarketState market, List<Dto.MarketItemSaveEntry> items)
        {
            int loaded = 0;
            if (market == null || items == null) return 0;

            foreach (var itemEntry in items)
            {
                if (string.IsNullOrEmpty(itemEntry.itemId)) continue;
                var item = market.GetItem(itemEntry.itemId);
                if (item == null) continue; // item not in config — ignore

                item.availableStock = itemEntry.availableStock;
                item.demandFactor = itemEntry.demandFactor;
                item.supplyFactor = itemEntry.supplyFactor;
                item.eventMultiplier = itemEntry.eventMultiplier;
                item.version = itemEntry.version;
                item.RecalculatePrice(market.PriceFloorRatio, market.PriceCeilingRatio);
                loaded++;
            }
            return loaded;
        }

        private void InitDefaultNPCTraders()
        {
            // T-ECON02: ghost-трейдеры отключены. Прежние 4 дефолта были мёртвы (пустые рынки
            // Secundus/Tertius/Quartus, несуществующий latex_roll_v01), а сам механизм телепорт-
            // перекидывания стока мимо кораблей/бюджетов дублирует NPC-флот PeacefulShip.
            // Класс MarketTrader и ExecuteTrade оставлены для возможного будущего использования.
        }

        private void InitDefaultMarketEvents()
        {
            _activeEvents.Add(new MarketEvent
            {
                eventId = "mesium_rush_001",
                displayName = "Мезиевая лихорадка",
                displayIcon = "🔥",
                affectedItemId = "mesium_canister_v01",
                affectedLocations = new[] { "ALL" },
                demandMultiplier = 1.4f,
                supplyMultiplier = 1.0f,
                durationSeconds = 1800f,       // 30 мин
                cooldownSeconds = 7200f,        // 2 часа
                triggerType = TriggerType.DemandThreshold,
                triggerValue = 0.8f,
                isActive = false,
                cooldownRemaining = 0
            });
        }

        // ========================================================
        // MARKET ACCESS
        // ========================================================

        public MarketState GetMarket(string locationId)
        {
            var key = MarketConfigCollector.NormalizeLocationId(locationId);
            if (string.IsNullOrEmpty(key)) return null;
            _markets.TryGetValue(key, out var m);
            return m;
        }

        public bool MarketExists(string locationId)
        {
            var key = MarketConfigCollector.NormalizeLocationId(locationId);
            return !string.IsNullOrEmpty(key) && _markets.ContainsKey(key);
        }

        /// <summary>
        /// T-ECON07: досборка одного рынка ПОСЛЕ Initialize — для сцен, догруженных аддитивно
        /// уже после спавна MarketServer (WorldScene_* стримит ClientSceneLoader; MarketZone'ы
        /// новой сцены регистрируются сами, а конфигов в TradeWorld ещё нет → MarketNotFound).
        /// Рынок проходит тот же путь, что стартовые в Initialize: MarketState.Initialize →
        /// персист-оверлей сохранённых стоков/факторов этой локации → активные события.
        /// Дубликат по locationId — no-op (false): существующее состояние не сбрасывается.
        /// Выгрузка сцены рынок НЕ удаляет: сток/цены живут в TradeWorld и персисте, повторный
        /// вход в сцену состояние сохраняет. Вызывает MarketServer (sceneLoaded / safety-net).
        /// </summary>
        public bool RegisterMarket(MarketConfig cfg)
        {
            return cfg != null && RegisterMarkets(new[] { cfg }) > 0;
        }

        /// <summary>
        /// T-ECON07: батч-вариант <see cref="RegisterMarket"/> — персист-снапшот читается один раз
        /// на весь батч (не на рынок). Возвращает число реально добавленных рынков.
        /// </summary>
        public int RegisterMarkets(IEnumerable<MarketConfig> configs)
        {
            if (!IsInitialized || configs == null) return 0;

            // Ничего отсутствующего — не читаем персист и не шумим (sceneLoaded стреляет на каждую сцену).
            bool anyMissing = false;
            foreach (var cfg in configs)
            {
                if (cfg == null || string.IsNullOrEmpty(cfg.locationId)) continue;
                if (!_markets.ContainsKey(MarketConfigCollector.NormalizeLocationId(cfg.locationId))) { anyMissing = true; break; }
            }
            if (!anyMissing) return 0;

            Dto.MarketSaveData persisted = null;
            if (TryLoadPersistedMarkets(out var dto, out _)) persisted = dto;

            int added = 0;
            foreach (var cfg in configs)
                if (RegisterMarketCore(cfg, persisted)) added++;
            return added;
        }

        private bool RegisterMarketCore(MarketConfig cfg, Dto.MarketSaveData persisted)
        {
            if (cfg == null || string.IsNullOrEmpty(cfg.locationId)) return false;
            var key = MarketConfigCollector.NormalizeLocationId(cfg.locationId);
            if (_markets.ContainsKey(key)) return false;

            var state = new MarketState(key, cfg);
            state.Initialize();
            _markets[key] = state;

            // Персист-оверлей только этой локации (аналог LoadAll без событий).
            if (persisted != null && persisted.markets != null)
            {
                foreach (var locEntry in persisted.markets)
                {
                    if (string.IsNullOrEmpty(locEntry.locationId)) continue;
                    if (MarketConfigCollector.NormalizeLocationId(locEntry.locationId) != key) continue;
                    int loaded = OverlayMarketItems(state, locEntry.items);
                    Debug.Log($"[TradeWorld] T-ECON07: рынок '{key}' — персист-оверлей позиций: {loaded}");
                    break;
                }
            }

            // Активные события — как re-apply в LoadAll для стартовых рынков.
            foreach (var evt in _activeEvents)
            {
                if (evt != null && evt.isActive) evt.ApplyToMarket(state);
            }

            Debug.Log($"[TradeWorld] T-ECON07: рынок '{key}' дособран после инициализации (markets={_markets.Count})");
            return true;
        }

        // ========================================================
        // TRADE OPERATIONS
        // ========================================================

        /// <summary>
        /// Купить товар у рынка. Товар попадает на склад игрока на этой локации.
        /// </summary>
        // T-MCN02 P11: факторы цен фракции-владельца рынка. wireId 0/вне 1..255 или нет QuestWorld —
        // нейтрально (1,1): поведение прежних рынков байт-в-байт.
        private (float buyFactor, float sellFactor) GetFactionFactors(ulong clientId, MarketState market)
        {
            int wire = GetFactionWire(market);
            if (wire == 0) return (1f, 1f);
            var qw = ProjectC.Quests.QuestWorld.Instance;
            if (qw == null) return (1f, 1f);
            float rep = qw.GetReputationExact(clientId, wire);
            return ProjectC.Quests.MerchantPriceResolver.ResolveFactionFactors(rep, true);
        }

        // T-MCN02 P13 (E2E-ревью): инвариант «продажа 1 шт дешевле покупки 1 шт» на том же рынке
        // и профиле игрока. Кривые NPC-торговцев без клампа инвертировали спред зоны
        // (скидка покупки до ×0.25 при премии продажи до ×1.30 — флип-арбитраж); у NPC от этого
        // защищает кап ResolveSellPrice, у зона-рынков его не было. Кламп только для фракционных
        // рынков (wire>0): нейтральные рынки не трогаем (их спред задают лишь комиссии конфига).
        public (float buyFactor, float sellFactor) ComputeFactionFactors(ulong clientId, MarketState market)
        {
            var raw = GetFactionFactors(clientId, market);
            int wire = GetFactionWire(market);
            if (wire == 0 || market == null || market.config == null) return raw;

            var profile = ProjectC.Skills.SocialSkillService.GetProfile(clientId);
            float sellCommission = market.config.sellCommission;
            if (sellCommission <= 0f || profile.TradeSellMult <= 0f) return (raw.buyFactor, 0f);
            float maxBulk = Mathf.Clamp01(profile.BulkBuyDiscount);
            float maxSellFactor = market.config.buyCommission * profile.TradeBuyMult * raw.buyFactor
                * (1f - maxBulk) * 0.99f / (sellCommission * profile.TradeSellMult);
            return (raw.buyFactor, Mathf.Min(raw.sellFactor, Mathf.Max(0f, maxSellFactor)));
        }

        private static int GetFactionWire(MarketState market)
        {
            int wire = market != null && market.config != null ? market.config.factionWireId : 0;
            return wire > 0 && wire <= byte.MaxValue ? wire : 0;
        }

        public TradeResult TryBuy(ulong clientId, string locationId, string itemId, int quantity)
        {
            return RepositoryTransactionScope.Execute(
                Repository,
                () => TryBuyCore(clientId, locationId, itemId, quantity));
        }

        private TradeResult TryBuyCore(ulong clientId, string locationId, string itemId, int quantity)
        {
            // 1. Базовая валидация
            if (string.IsNullOrEmpty(itemId) || quantity <= 0)
                return TradeResult.Fail(TradeResultCode.InvalidArgs, "invalid_args", Repository.GetCredits(clientId), null, null);
            if (string.IsNullOrEmpty(locationId))
                return TradeResult.Fail(TradeResultCode.NotInZone, "no_location", Repository.GetCredits(clientId), null, null);
            if (!MarketExists(locationId))
                return TradeResult.Fail(TradeResultCode.MarketNotFound, $"market '{locationId}' not found", Repository.GetCredits(clientId), null, null);

            var market = GetMarket(locationId);
            if (market == null)
                return TradeResult.Fail(TradeResultCode.MarketNotFound, "market lost after check", Repository.GetCredits(clientId), null, null);

            // Режим SellOnly — покупка запрещена
            if (market.config != null && market.config.tradeMode == MarketTradeMode.SellOnly)
                return TradeResult.Fail(TradeResultCode.NotAllowed, "market is sell-only", Repository.GetCredits(clientId), null, null);

            var item = market.GetItem(itemId);
            if (item == null || item.config == null)
                return TradeResult.Fail(TradeResultCode.ItemNotInMarket, "item not in market", Repository.GetCredits(clientId), null, null);
            if (!item.config.allowBuy)
                return TradeResult.Fail(TradeResultCode.ItemBuyDisabled, "buy disabled", Repository.GetCredits(clientId), null, null);

            // 2. Пересчёт цены и валидация
            item.RecalculatePrice();
            if (item.currentPrice <= 0f)
                return TradeResult.Fail(TradeResultCode.PriceInvalid, "price=0", Repository.GetCredits(clientId), null, null);
            if (item.availableStock < quantity)
                return TradeResult.Fail(TradeResultCode.InsufficientStock, "stock", Repository.GetCredits(clientId), null, null);

            // 3. Проверка и списание кредитов (с учётом buyCommission)
            // T-SOC-50: социальные навыки (Торг/Убеждение/Гильдия/Опт) снижают цену покупки.
            var socialBuy = ProjectC.Skills.SocialSkillService.GetProfile(clientId);
            float bulkDiscount = quantity >= 10
                ? socialBuy.BulkBuyDiscount * Mathf.Clamp01((quantity - 10) / 40f)
                : 0f;
            var factionFactors = ComputeFactionFactors(clientId, market); // T-MCN02 P11+P13 (sell-кламп)
            float totalCost = item.currentPrice * quantity
                * (market.config != null ? market.config.buyCommission : 1f)
                * socialBuy.TradeBuyMult
                * (1f - bulkDiscount)
                * factionFactors.buyFactor;
            float currentCredits = Repository.GetCredits(clientId);
            if (currentCredits < totalCost)
                return TradeResult.Fail(TradeResultCode.InsufficientCredits, $"need {totalCost:F0}, have {currentCredits:F0}", currentCredits, null, null);

            // 4. Склад
            var warehouse = GetOrLoadWarehouse(clientId, locationId);
            if (!warehouse.TryAdd(itemId, quantity, Resolver, out var whFail))
            {
                return TradeResult.Fail(MapWarehouseFail(whFail), whFail, currentCredits, warehouse, null);
            }

            // 5. Списание
            if (!Repository.TryModifyCredits(clientId, -totalCost, out var newCredits, out var credFail))
            {
                // откатить склад
                warehouse.TryRemove(itemId, quantity, out _);
                return TradeResult.Fail(TradeResultCode.InsufficientCredits, credFail, currentCredits, warehouse, null);
            }

            // 6. Обновление рынка
            item.availableStock -= quantity;
            PriceFormula.ApplyBuy(item, quantity, market.PriceFloorRatio, market.PriceCeilingRatio);
            Repository.SetWarehouse(clientId, locationId, warehouse.SaveToList());
            bool saved = SaveAll();

            // T-MCN02 P11+P13: покупка начисляет репутацию фракции-владельца (как NPC-торговля),
            // но только после успешной записи торгового сейва (E2E-ревью: без гейта rep мог
            // начислиться при провале персиста).
            int factionWire = GetFactionWire(market);
            if (saved && factionWire > 0 && ProjectC.Quests.QuestWorld.Instance != null)
                ProjectC.Quests.QuestWorld.Instance.ApplyFactionTradeReputation(clientId, factionWire, Mathf.RoundToInt(totalCost));

            Debug.Log($"[TradeWorld] BUY client={clientId} loc={locationId} item={itemId} qty={quantity} cost={totalCost:F0} newCredits={newCredits:F0}");
            return TradeResult.Ok(newCredits, item.availableStock, warehouse, null);
        }

        /// <summary>
        /// Продать товар со склада на рынок. Получить кредиты.
        /// </summary>
        public TradeResult TrySell(ulong clientId, string locationId, string itemId, int quantity)
        {
            return RepositoryTransactionScope.Execute(
                Repository,
                () => TrySellCore(clientId, locationId, itemId, quantity));
        }

        private TradeResult TrySellCore(ulong clientId, string locationId, string itemId, int quantity)
        {
            if (string.IsNullOrEmpty(itemId) || quantity <= 0)
                return TradeResult.Fail(TradeResultCode.InvalidArgs, "invalid_args", Repository.GetCredits(clientId), null, null);
            if (string.IsNullOrEmpty(locationId))
                return TradeResult.Fail(TradeResultCode.NotInZone, "no_location", Repository.GetCredits(clientId), null, null);
            if (!MarketExists(locationId))
                return TradeResult.Fail(TradeResultCode.MarketNotFound, $"market '{locationId}' not found", Repository.GetCredits(clientId), null, null);

            var market = GetMarket(locationId);
            if (market == null)
                return TradeResult.Fail(TradeResultCode.MarketNotFound, "market lost after check", Repository.GetCredits(clientId), null, null);

            // Режим BuyOnly — продажа запрещена
            if (market.config != null && market.config.tradeMode == MarketTradeMode.BuyOnly)
                return TradeResult.Fail(TradeResultCode.NotAllowed, "market is buy-only", Repository.GetCredits(clientId), null, null);

            // buyAnyItem: принимать любой товар по глобальной цене
            bool isBuyAnyItem = market.config != null && market.config.buyAnyItem && market.config.globalBuyPriceConfig != null;
            MarketItemState item = null;
            float sellPrice;

            if (isBuyAnyItem)
            {
                // Ищем цену в глобальном конфиге
                float globalPrice = market.config.globalBuyPriceConfig.GetBuyPrice(itemId);
                if (globalPrice < 0f)
                    return TradeResult.Fail(TradeResultCode.ItemNotInMarket, $"no global buy price for '{itemId}'", Repository.GetCredits(clientId), null, null);
                sellPrice = globalPrice;
                // T-ECON02: листингованная позиция накапливает сток от продажи —
                // Примум продаёт именно накопленное; раньше item оставался null и сток не рос.
                item = market.GetItem(itemId);
            }
            else
            {
                item = market.GetItem(itemId);
                if (item == null || item.config == null)
                    return TradeResult.Fail(TradeResultCode.ItemNotInMarket, "item not in market", Repository.GetCredits(clientId), null, null);
                if (!item.config.allowSell)
                    return TradeResult.Fail(TradeResultCode.ItemSellDisabled, "sell disabled", Repository.GetCredits(clientId), null, null);
                item.RecalculatePrice();
                if (item.currentPrice <= 0f)
                    return TradeResult.Fail(TradeResultCode.PriceInvalid, "price=0", Repository.GetCredits(clientId), null, null);
                sellPrice = item.currentPrice;
            }

            var warehouse = GetOrLoadWarehouse(clientId, locationId);
            if (!warehouse.TryRemove(itemId, quantity, out var whFail))
            {
                return TradeResult.Fail(MapWarehouseFail(whFail), whFail, Repository.GetCredits(clientId), warehouse, null);
            }

            // Комиссия из MarketConfig (дефолт 0.8)
            float commission = market.config != null ? market.config.sellCommission : 0.8f;
            // T-SOC-50: Оценка товара/Торг/Гильдия/Чёрный рынок повышают цену продажи.
            var socialSell = ProjectC.Skills.SocialSkillService.GetProfile(clientId);
            float revenue = sellPrice * quantity * commission * socialSell.TradeSellMult
                * ComputeFactionFactors(clientId, market).sellFactor; // T-MCN02 P11+P13 (sell-кламп)
            Repository.TryModifyCredits(clientId, revenue, out var newCredits, out _);

            if (item != null)
            {
                PriceFormula.ApplySell(item, quantity, market.PriceFloorRatio, market.PriceCeilingRatio);
            }
            Repository.SetWarehouse(clientId, locationId, warehouse.SaveToList());
            SaveAll();

            Debug.Log($"[TradeWorld] SELL client={clientId} loc={locationId} item={itemId} qty={quantity} revenue={revenue:F0} newCredits={newCredits:F0} buyAnyItem={isBuyAnyItem}");
            return TradeResult.Ok(newCredits, item != null ? item.availableStock : 0, warehouse, null);
        }

        /// <summary>
        /// Переместить товар со склада в трюм корабля.
        /// </summary>
        public TradeResult TryLoadToShip(ulong clientId, string locationId, string itemId, int quantity, ulong shipNetworkObjectId, ShipClass shipClass)
        {
            return RepositoryTransactionScope.Execute(
                Repository,
                () => TryLoadToShipCore(clientId, locationId, itemId, quantity, shipNetworkObjectId, shipClass));
        }

        private TradeResult TryLoadToShipCore(ulong clientId, string locationId, string itemId, int quantity, ulong shipNetworkObjectId, ShipClass shipClass)
        {
            if (string.IsNullOrEmpty(itemId) || quantity <= 0 || shipNetworkObjectId == 0)
                return TradeResult.Fail(TradeResultCode.InvalidArgs, "invalid_args", Repository.GetCredits(clientId), null, null);
            if (string.IsNullOrEmpty(locationId))
                return TradeResult.Fail(TradeResultCode.NotInZone, "no_location", Repository.GetCredits(clientId), null, null);

            var warehouse = GetOrLoadWarehouse(clientId, locationId);
            var cargo = GetOrLoadCargo(shipNetworkObjectId, shipClass);

            if (!warehouse.TryRemove(itemId, quantity, out var whFail))
                return TradeResult.Fail(MapWarehouseFail(whFail), whFail, Repository.GetCredits(clientId), warehouse, cargo);

            // T-CARGO-06: pre-check через ShipCargoRegistry (per-instance лимиты с модулями).
            // Если корабль не зарегистрирован — fallback на cargo.TryAdd (статический).
            // Pre-check также устанавливает _limitsOverride на cargo, чтобы
            // cargo.TryAdd использовал effective лимиты, а не статический fallback.
            if (TryCheckEffectiveCargoLimits(shipNetworkObjectId, cargo, itemId, quantity, out var effFail))
            {
                // откатить склад
                warehouse.TryAdd(itemId, quantity, Resolver, out _);
                return TradeResult.Fail(MapCargoFail(effFail), effFail, Repository.GetCredits(clientId), warehouse, cargo);
            }

            if (!cargo.TryAdd(itemId, quantity, Resolver, out var cargoFail))
            {
                // откатить склад
                warehouse.TryAdd(itemId, quantity, Resolver, out _);
                return TradeResult.Fail(MapCargoFail(cargoFail), cargoFail, Repository.GetCredits(clientId), warehouse, cargo);
            }

            Repository.SetWarehouse(clientId, locationId, warehouse.SaveToList());
            SaveCargo(shipNetworkObjectId, cargo.SaveToList());

            OnCargoChanged?.Invoke(shipNetworkObjectId);
            Debug.Log($"[TradeWorld] LOAD client={clientId} loc={locationId} ship={shipNetworkObjectId} item={itemId} qty={quantity}");
            return TradeResult.Ok(Repository.GetCredits(clientId), 0, warehouse, cargo);
        }

        /// <summary>
        /// T-CARGO-06: Pre-check через ShipCargoRegistry.
        /// Если корабль зарегистрирован (есть в ShipCargoRegistry) — используем
        /// per-instance лимиты с учётом модулей. Иначе return false (= cargo.TryAdd
        /// сам проверит статический fallback).
        ///
        /// FIX (T-CARGO-06-race): NGO не гарантирует порядок OnNetworkSpawn — клиент
        /// может вызвать TryLoadToShip RPC раньше, чем у сервера отработает
        /// ShipController.OnNetworkSpawn (race). Поэтому перед использованием
        /// registry — пробуем force-register через NetworkManager.SpawnManager.
        ///
        /// T-SHIP-FIX11: public — та же проверка нужна серверным вызывающим вне
        /// TryLoadToShip (ShipCargoServer.RequestStoreToCargoRpc). При непроходе
        /// возвращает true + failReason; попутно ставит limitsOverride на cargo.
        /// </summary>
        public bool TryCheckEffectiveCargoLimits(ulong shipNetworkObjectId, CargoData cargo, string itemId, int quantity, out string failReason)
        {
            failReason = null;
            // Force-register корабля если он заспавнен, но ещё не в реестре
            TryForceRegisterFromNetworkManager(shipNetworkObjectId);
            var effLimits = ProjectC.Ship.ShipCargoRegistry.GetEffectiveLimits(shipNetworkObjectId);
            if (effLimits == null) return false; // корабль не зарегистрирован, пусть cargo.TryAdd fallback'нет

            if (Resolver == null) return false; // нечем посчитать вес/объём

            // MARKET-ID-REFACTOR fix: если effective limits совпадают с Light-дефолтом
            // (префаб не настроен), а shipClass тяжелее — игнорируем, используем статику.
            var staticLimits = ShipClassLimits.Get(cargo.shipClass);
            var eff = effLimits.Value;
            if (cargo.shipClass != ShipClass.Light &&
                eff.maxSlots <= 4 && eff.maxWeight <= 101f && eff.maxVolume <= 4f)
            {
                // Префаб не настроен — fallback на статические лимиты
                eff.maxSlots = staticLimits.maxSlots;
                eff.maxWeight = staticLimits.maxWeight;
                eff.maxVolume = staticLimits.maxVolume;
                eff.penaltyFactor = staticLimits.penaltyFactor;
            }

            // T-COMP03: компаньон пилота добавляет слоты трюма.
            ulong pilotId = ResolveShipPilotClientId(shipNetworkObjectId);
            if (pilotId != 0)
                eff.maxSlots += ProjectC.Companions.CompanionBonusService.GetShipBonuses(pilotId).cargoCapacity;

            int itemSlots = Resolver.GetSlots(itemId);
            float itemWeight = Resolver.GetWeight(itemId);
            float itemVolume = Resolver.GetVolume(itemId);

            float newWeight = cargo.ComputeTotalWeight(Resolver) + itemWeight * quantity;
            float newVolume = cargo.ComputeTotalVolume(Resolver) + itemVolume * quantity;
            int newSlots = cargo.ComputeTotalSlots(Resolver) + itemSlots * quantity;

            if (newWeight > eff.maxWeight) { failReason = "cargo_max_weight"; return true; }
            if (newVolume > eff.maxVolume) { failReason = "cargo_max_volume"; return true; }
            if (newSlots > eff.maxSlots) { failReason = "cargo_max_slots"; return true; }

            // Check passed — устанавливаем effective лимиты на cargo, чтобы
            // cargo.TryAdd (сразу после pre-check) использовал их вместо статики.
            cargo.SetLimitsOverride(new ShipClassLimits.Limits
            {
                maxSlots = eff.maxSlots,
                maxWeight = eff.maxWeight,
                maxVolume = eff.maxVolume,
                penaltyFactor = eff.penaltyFactor,
            });
            return false;
        }

        /// <summary>
        /// T-CARGO-06-race: если корабль уже заспавнен, но ещё не зарегистрирован
        /// в ShipCargoRegistry (race между OnNetworkSpawn и RPC TryLoadToShip) —
        /// находим его через NetworkManager.SpawnManager и регистрируем.
        /// </summary>
        private static void TryForceRegisterFromNetworkManager(ulong shipNetworkObjectId)
        {
            if (ProjectC.Ship.ShipCargoRegistry.Get(shipNetworkObjectId) != null) return;

            var nm = Unity.Netcode.NetworkManager.Singleton;
            if (nm == null || nm.SpawnManager == null) return;
            if (!nm.SpawnManager.SpawnedObjects.TryGetValue(shipNetworkObjectId, out var no)) return;

            var sc = no != null ? no.GetComponent<ProjectC.Player.ShipController>() : null;
            if (sc != null)
            {
                ProjectC.Ship.ShipCargoRegistry.Register(sc);
            }
        }

        /// <summary>T-COMP03: пилот корабля (0, если корабль не найден/без пилота).</summary>
        private static ulong ResolveShipPilotClientId(ulong shipNetworkObjectId)
        {
            var nm = Unity.Netcode.NetworkManager.Singleton;
            if (nm == null || nm.SpawnManager == null) return 0;
            if (!nm.SpawnManager.SpawnedObjects.TryGetValue(shipNetworkObjectId, out var no) || no == null) return 0;
            var sc = no.GetComponent<ProjectC.Player.ShipController>();
            return sc != null ? sc.GetPrimaryPilotClientId() : 0;
        }

        /// <summary>
        /// Переместить товар из трюма корабля на склад.
        /// </summary>
        public TradeResult TryUnloadFromShip(ulong clientId, string locationId, string itemId, int quantity, ulong shipNetworkObjectId, ShipClass shipClass)
        {
            return RepositoryTransactionScope.Execute(
                Repository,
                () => TryUnloadFromShipCore(clientId, locationId, itemId, quantity, shipNetworkObjectId, shipClass));
        }

        private TradeResult TryUnloadFromShipCore(ulong clientId, string locationId, string itemId, int quantity, ulong shipNetworkObjectId, ShipClass shipClass)
        {
            if (string.IsNullOrEmpty(itemId) || quantity <= 0 || shipNetworkObjectId == 0)
                return TradeResult.Fail(TradeResultCode.InvalidArgs, "invalid_args", Repository.GetCredits(clientId), null, null);
            if (string.IsNullOrEmpty(locationId))
                return TradeResult.Fail(TradeResultCode.NotInZone, "no_location", Repository.GetCredits(clientId), null, null);

            var warehouse = GetOrLoadWarehouse(clientId, locationId);
            var cargo = GetOrLoadCargo(shipNetworkObjectId, shipClass);

            if (!cargo.TryRemove(itemId, quantity, out var cargoFail))
                return TradeResult.Fail(MapCargoFail(cargoFail), cargoFail, Repository.GetCredits(clientId), warehouse, cargo);

            if (!warehouse.TryAdd(itemId, quantity, Resolver, out var whFail))
            {
                cargo.TryAdd(itemId, quantity, Resolver, out _);
                return TradeResult.Fail(MapWarehouseFail(whFail), whFail, Repository.GetCredits(clientId), warehouse, cargo);
            }

            Repository.SetWarehouse(clientId, locationId, warehouse.SaveToList());
            SaveCargo(shipNetworkObjectId, cargo.SaveToList());

            OnCargoChanged?.Invoke(shipNetworkObjectId);
            Debug.Log($"[TradeWorld] UNLOAD client={clientId} loc={locationId} ship={shipNetworkObjectId} item={itemId} qty={quantity}");
            return TradeResult.Ok(Repository.GetCredits(clientId), 0, warehouse, cargo);
        }

        /// <summary>
        /// Атомарно списать груз, необходимый для завершения delivery-контракта.
        /// Источник выбирается сервером: сначала трюм указанного корабля, затем
        /// склад игрока в целевой локации. Если суммарного количества недостаточно,
        /// ни один контейнер не изменяется.
        /// </summary>
        public bool TryConsumeDeliveryCargo(
            ulong clientId,
            string locationId,
            ulong shipNetworkObjectId,
            ShipClass shipClass,
            string itemId,
            int quantity,
            out string failReason)
        {
            string localFailReason = null;
            bool result = RepositoryTransactionScope.Execute(
                Repository,
                () => TryConsumeDeliveryCargoCore(
                    clientId,
                    locationId,
                    shipNetworkObjectId,
                    shipClass,
                    itemId,
                    quantity,
                    out localFailReason));
            failReason = localFailReason;
            return result;
        }

        private bool TryConsumeDeliveryCargoCore(
            ulong clientId,
            string locationId,
            ulong shipNetworkObjectId,
            ShipClass shipClass,
            string itemId,
            int quantity,
            out string failReason)
        {
            failReason = null;
            if (string.IsNullOrEmpty(locationId) || string.IsNullOrEmpty(itemId) || quantity <= 0)
            {
                failReason = "invalid_args";
                return false;
            }

            var warehouse = GetOrLoadWarehouse(clientId, locationId);
            var cargo = shipNetworkObjectId != 0
                ? GetOrLoadCargo(shipNetworkObjectId, shipClass)
                : null;
            if (warehouse == null)
            {
                failReason = "cargo_missing";
                return false;
            }

            int cargoQuantity = cargo != null ? cargo.GetQuantity(itemId) : 0;
            int warehouseQuantity = warehouse.GetQuantity(itemId);
            if (cargoQuantity + warehouseQuantity < quantity)
            {
                failReason = "cargo_missing";
                return false;
            }

            int fromCargo = Mathf.Min(cargoQuantity, quantity);
            int fromWarehouse = quantity - fromCargo;
            var cargoBefore = cargo != null ? cargo.SaveToList() : null;
            var warehouseBefore = warehouse.SaveToList();

            if (fromCargo > 0 && (cargo == null || !cargo.TryRemove(itemId, fromCargo, out _)))
            {
                failReason = "cargo_missing";
                return false;
            }

            if (fromWarehouse > 0 && !warehouse.TryRemove(itemId, fromWarehouse, out _))
            {
                if (cargo != null) cargo.LoadFrom(cargoBefore);
                failReason = "cargo_missing";
                return false;
            }

            try
            {
                if (fromCargo > 0 && !SaveCargo(shipNetworkObjectId, cargo.SaveToList()))
                    throw new System.InvalidOperationException("cargo persistence failed");
                if (fromWarehouse > 0 && !Repository.SetWarehouse(clientId, locationId, warehouse.SaveToList()))
                    throw new System.InvalidOperationException("warehouse persistence failed");
            }
            catch (System.Exception ex)
            {
                // Компенсирующее восстановление — не оставляем частично списанный
                // cargo/warehouse при ошибке persistence.
                if (cargo != null) cargo.LoadFrom(cargoBefore);
                warehouse.LoadFrom(warehouseBefore);
                bool rollbackOk = true;
                try
                {
                    if (fromCargo > 0 && !SaveCargo(shipNetworkObjectId, cargoBefore))
                        rollbackOk = false;
                    if (fromWarehouse > 0 && !Repository.SetWarehouse(clientId, locationId, warehouseBefore))
                        rollbackOk = false;
                }
                catch (System.Exception rollbackEx)
                {
                    rollbackOk = false;
                    Debug.LogError($"[TradeWorld] DELIVERY_CARGO rollback failed: {rollbackEx.Message}");
                }
                if (!rollbackOk)
                    Debug.LogError("[TradeWorld] DELIVERY_CARGO rollback reported persistence failure");

                Debug.LogError($"[TradeWorld] DELIVERY_CARGO persistence failed: {ex.Message}");
                failReason = "persistence_error";
                return false;
            }

            if (fromCargo > 0)
                OnCargoChanged?.Invoke(shipNetworkObjectId);

            Debug.Log($"[TradeWorld] DELIVERY_CARGO client={clientId} loc={locationId} ship={shipNetworkObjectId} item={itemId} qty={quantity} fromCargo={fromCargo} fromWarehouse={fromWarehouse}");
            return true;
        }

        // ========================================================
        // T-CARGO-04: Повреждение груза при столкновении
        // ========================================================
        // Параметры передаются снаружи (из ShipController → ShipCollisionDamageConfig),
        // чтобы TradeWorld не зависел от ProjectC.Ship.
        //   • dangerous: roll leakChance → удалить leakPercentOfStack от количества
        //   • fragile:   roll fragileChance → логировать повреждение (пока без мутации)
        // Возвращает (leaked, damaged) — сколько единиц потеряно / сколько помялось.
        // ========================================================
        public struct CollisionDamageParams
        {
            public float impactEnergy;
            public float impactEnergyThreshold;
            public float leakChancePerDangerous;
            public float leakPercentOfStack;
            public float fragileChancePerItem;
            public bool verboseLogging;
        }

        public void TryDamageCargo(ulong shipNetworkObjectId, ShipClass shipClass, CollisionDamageParams p,
            out int leakedAmount, out int damagedAmount, out bool processed)
        {
            leakedAmount = 0;
            damagedAmount = 0;
            processed = false;

            if (shipNetworkObjectId == 0 || Resolver == null) return;
            if (p.impactEnergy < p.impactEnergyThreshold) return; // мелкое столкновение — игнор

            var cargo = GetOrLoadCargo(shipNetworkObjectId, shipClass);
            if (cargo == null) return;

            processed = true;
            var items = cargo.Items;
            // Снимем копию списка, т.к. TryRemove мутирует _items
            var snapshot = new System.Collections.Generic.List<WarehouseEntry>(items.Count);
            for (int i = 0; i < items.Count; i++) snapshot.Add(items[i]);

            for (int i = 0; i < snapshot.Count; i++)
            {
                var entry = snapshot[i];
                if (string.IsNullOrEmpty(entry.itemId) || entry.quantity <= 0) continue;
                if (!Resolver.TryGet(entry.itemId, out var def) || def == null) continue;

                if (def.isDangerous && UnityEngine.Random.value < p.leakChancePerDangerous)
                {
                    int lost = Mathf.Max(1, Mathf.CeilToInt(entry.quantity * p.leakPercentOfStack));
                    int actual = Mathf.Min(lost, entry.quantity);
                    if (cargo.TryRemove(entry.itemId, actual, out _))
                    {
                        leakedAmount += actual;
                        if (p.verboseLogging)
                            Debug.LogWarning($"[TradeWorld] LEAK shipId={shipNetworkObjectId} item={def.itemId} qty={entry.quantity} lost={actual}");
                    }
                }

                if (def.isFragile && UnityEngine.Random.value < p.fragileChancePerItem)
                {
                    damagedAmount++;
                    if (p.verboseLogging)
                        Debug.LogWarning($"[TradeWorld] FRAGILE shipId={shipNetworkObjectId} item={def.itemId} qty={entry.quantity} (status=damaged TBD)");
                }
            }

            if (leakedAmount > 0)
            {
                SaveCargo(shipNetworkObjectId, cargo.SaveToList());
                OnCargoChanged?.Invoke(shipNetworkObjectId);
                Debug.Log($"[TradeWorld] DAMAGE shipId={shipNetworkObjectId} energy={p.impactEnergy:F1} leaked={leakedAmount} damaged={damagedAmount}");
            }
            else if (damagedAmount > 0 && p.verboseLogging)
            {
                Debug.Log($"[TradeWorld] DAMAGE shipId={shipNetworkObjectId} energy={p.impactEnergy:F1} (no leak, {damagedAmount} fragile marked)");
            }
        }

        private static TradeResultCode MapWarehouseFail(string s)
        {
            return s switch
            {
                "warehouse_max_weight" => TradeResultCode.WarehouseFullWeight,
                "warehouse_max_volume" => TradeResultCode.WarehouseFullVolume,
                "warehouse_max_types" => TradeResultCode.WarehouseFullTypes,
                "item_not_in_warehouse" => TradeResultCode.ItemNotInWarehouse,
                "insufficient_quantity" => TradeResultCode.ItemNotInWarehouse,
                _ => TradeResultCode.InvalidArgs
            };
        }

        private static TradeResultCode MapCargoFail(string s)
        {
            return s switch
            {
                "cargo_max_weight" => TradeResultCode.CargoFullWeight,
                "cargo_max_volume" => TradeResultCode.CargoFullVolume,
                "cargo_max_slots" => TradeResultCode.CargoFullSlots,
                "item_not_in_cargo" => TradeResultCode.ItemNotInCargo,
                "insufficient_quantity" => TradeResultCode.ItemNotInCargo,
                _ => TradeResultCode.InvalidArgs
            };
        }

        // ========================================================
        // WAREHOUSE / CARGO LOADING
        // ========================================================

        private readonly Dictionary<string, Warehouse> _warehouseCache = new Dictionary<string, Warehouse>();

        public Warehouse GetOrLoadWarehouse(ulong clientId, string locationId)
        {
            locationId = MarketConfigCollector.NormalizeLocationId(locationId);
            if (string.IsNullOrEmpty(locationId)) return null;
            string key = $"{clientId}:{locationId}";
            if (_warehouseCache.TryGetValue(key, out var w)) return w;

            var wh = new Warehouse(clientId, locationId);
            if (Repository.TryGetWarehouse(clientId, locationId, out var items))
                wh.LoadFrom(items);
            _warehouseCache[key] = wh;
            return wh;
        }

        public void InvalidateWarehouse(ulong clientId, string locationId)
        {
            locationId = MarketConfigCollector.NormalizeLocationId(locationId);
            if (string.IsNullOrEmpty(locationId)) return;
            string key = $"{clientId}:{locationId}";
            _warehouseCache.Remove(key);
        }

        // T-ECON06: кэш и персистентность груза ключуются СТАБИЛЬНЫМ economy-ключом корабля
        // (GUID инстанса сцены), а не NetworkObjectId — сдвиг сетевых id при правке сцены
        // не должен пересаживать груз на другой hull. netId остаётся только границей API/DTO/событий.
        private readonly Dictionary<string, CargoData> _cargoCache = new Dictionary<string, CargoData>();
        private readonly Dictionary<ulong, string> _shipKeyByNetId = new Dictionary<ulong, string>();
        private readonly Dictionary<string, ulong> _netIdOwnerByKey = new Dictionary<string, ulong>();
        private readonly HashSet<string> _duplicateKeyWarnings = new HashSet<string>();

        /// <summary>
        /// T-ECON06: стабильный ключ корабля по его текущему сетевому id. GUID инстанса сцены
        /// (ShipController.ResolveEconomyKey); корабль не заспавнен/не найден — некэшируемый
        /// fallback `net_{id}` (уникален, но не стабилен: персистентные операции обязаны идти
        /// по заспавненным кораблям). Дубль GUID между кораблями — LogError один раз на ключ
        /// и fallback на net-ключ для второго корабля (валидатор эдитора — гейт на уровне сцены).
        /// </summary>
        public string ResolveStableShipKey(ulong shipNetworkObjectId)
        {
            if (shipNetworkObjectId == 0) return null;
            if (_shipKeyByNetId.TryGetValue(shipNetworkObjectId, out var cached)) return cached;

            string key = null;
            var nm = Unity.Netcode.NetworkManager.Singleton;
            if (nm != null && nm.SpawnManager != null
                && nm.SpawnManager.SpawnedObjects.TryGetValue(shipNetworkObjectId, out var no) && no != null)
            {
                var sc = no.GetComponent<ProjectC.Player.ShipController>();
                if (sc != null) key = sc.ResolveEconomyKey();
            }

            if (string.IsNullOrEmpty(key))
                return $"net_{shipNetworkObjectId}";

            if (_netIdOwnerByKey.TryGetValue(key, out var owner) && owner != shipNetworkObjectId)
            {
                if (_duplicateKeyWarnings.Add(key))
                    Debug.LogError($"[TradeWorld] T-ECON06: duplicate economy key '{key}' on ships netId={owner} and netId={shipNetworkObjectId} — second ship falls back to net key. Run ProjectC/Trade/Ship Economy GUID/Validate.");
                return $"net_{shipNetworkObjectId}";
            }

            _netIdOwnerByKey[key] = shipNetworkObjectId;
            _shipKeyByNetId[shipNetworkObjectId] = key;
            return key;
        }

        /// <summary>T-ECON06: найти заспавненный корабль по стабильному ключу (расписки контрактов, уведомления).</summary>
        public bool TryFindShipNetworkIdByStableKey(string stableKey, out ulong shipNetworkObjectId)
        {
            shipNetworkObjectId = 0;
            if (string.IsNullOrEmpty(stableKey)) return false;
            var nm = Unity.Netcode.NetworkManager.Singleton;
            if (nm == null || nm.SpawnManager == null) return false;

            foreach (var kv in nm.SpawnManager.SpawnedObjects)
            {
                var sc = kv.Value != null ? kv.Value.GetComponent<ProjectC.Player.ShipController>() : null;
                if (sc == null) continue;
                if (string.Equals(sc.ResolveEconomyKey(), stableKey, StringComparison.Ordinal))
                {
                    shipNetworkObjectId = kv.Key;
                    return true;
                }
            }
            return false;
        }

        /// <summary>T-ECON06: Уведомить подписчиков о грузе по стабильному ключу (если корабль заспавнен).</summary>
        public void NotifyCargoChangedByKey(string stableKey)
        {
            if (TryFindShipNetworkIdByStableKey(stableKey, out var netId))
                NotifyCargoChanged(netId);
        }

        private CargoData GetOrLoadCargoInternal(string stableKey, ulong shipNetworkObjectId, ShipClass shipClass, out bool loadedFromRepo)
        {
            loadedFromRepo = false;
            if (_cargoCache.TryGetValue(stableKey, out var cached))
            {
                if (shipNetworkObjectId != 0 && cached.shipNetworkObjectId != shipNetworkObjectId)
                    cached.shipNetworkObjectId = shipNetworkObjectId;
                return cached;
            }

            var cargo = new CargoData(shipNetworkObjectId, shipClass, stableKey);
            loadedFromRepo = Repository.TryGetCargo(stableKey, out var items);
            if (loadedFromRepo)
                cargo.LoadFrom(items);
            _cargoCache[stableKey] = cargo;
            return cargo;
        }

        public CargoData GetOrLoadCargo(ulong shipNetworkObjectId, ShipClass shipClass)
        {
            if (shipNetworkObjectId == 0) return null;
            string key = ResolveStableShipKey(shipNetworkObjectId);
            var cargo = GetOrLoadCargoInternal(key, shipNetworkObjectId, shipClass, out bool loadedFromRepo);

            // T-CARGO-03: уведомляем подписчиков ТОЛЬКО если из репозитория пришли данные.
            // Для нового корабля (items пуст) событие не нужно — penalty и так = 1.0.
            if (loadedFromRepo && cargo.Items.Count > 0)
                OnCargoChanged?.Invoke(shipNetworkObjectId);

            return cargo;
        }

        /// <summary>T-ECON06: груз по стабильному ключу (расписки контрактов: корабль мог быть не заспавнен).</summary>
        public CargoData GetOrLoadCargoByStableKey(string stableKey, ShipClass shipClass)
        {
            if (string.IsNullOrEmpty(stableKey)) return null;
            ulong netId = TryFindShipNetworkIdByStableKey(stableKey, out var found) ? found : 0;
            var cargo = GetOrLoadCargoInternal(stableKey, netId, shipClass, out bool loadedFromRepo);
            if (loadedFromRepo && netId != 0 && cargo.Items.Count > 0)
                OnCargoChanged?.Invoke(netId);
            return cargo;
        }

        public List<WarehouseEntry> GetCargoSnapshotByStableKey(string stableKey, ShipClass shipClass)
        {
            var c = GetOrLoadCargoByStableKey(stableKey, shipClass);
            return c != null ? c.SaveToList() : new List<WarehouseEntry>();
        }

        /// <summary>T-ECON06: persist груза по сетевому id (ключ резолвится внутри).</summary>
        public bool SaveCargo(ulong shipNetworkObjectId, List<WarehouseEntry> items)
        {
            if (shipNetworkObjectId == 0 || Repository == null) return false;
            return Repository.SetCargo(ResolveStableShipKey(shipNetworkObjectId), items);
        }

        /// <summary>T-ECON06: persist груза по стабильному ключу.</summary>
        public bool SaveCargoByStableKey(string stableKey, List<WarehouseEntry> items)
        {
            if (string.IsNullOrEmpty(stableKey) || Repository == null) return false;
            return Repository.SetCargo(stableKey, items);
        }

        public void InvalidateCargo(ulong shipNetworkObjectId)
        {
            // T-CARGO-03: уведомляем до удаления, чтобы подписчики успели
            // пересчитать penalty (= 1.0 для несуществующего корабля).
            string key = ResolveStableShipKey(shipNetworkObjectId);
            bool existed = key != null && _cargoCache.ContainsKey(key);
            if (key != null)
            {
                _cargoCache.Remove(key);
                if (_netIdOwnerByKey.TryGetValue(key, out var owner) && owner == shipNetworkObjectId)
                    _netIdOwnerByKey.Remove(key);
            }
            if (!existed)
            {
                // Корабль мог грузиться по стабильному ключу до спавна — почистить по алиасу netId.
                string foundKey = null;
                foreach (var kv in _cargoCache)
                    if (kv.Value != null && kv.Value.shipNetworkObjectId == shipNetworkObjectId) { foundKey = kv.Key; break; }
                if (foundKey != null) { _cargoCache.Remove(foundKey); existed = true; }
            }
            _shipKeyByNetId.Remove(shipNetworkObjectId);
            if (existed)
                OnCargoChanged?.Invoke(shipNetworkObjectId);
        }

        // ========================================================
        // TICK
        // ========================================================

        /// <summary>
        /// Главный тик рынка. Time-based (dt — секунды), не tick-based.
        /// </summary>
        public void MarketTick(float dtSeconds, float nowUnscaled = -1f)
        {
            RepositoryTransactionScope.Execute(
                Repository,
                () => MarketTickCore(dtSeconds, nowUnscaled));
        }

        private void MarketTickCore(float dtSeconds, float nowUnscaled = -1f)
        {
            if (nowUnscaled < 0f) nowUnscaled = Time.realtimeSinceStartup;

            // 1. NPC-трейдеры
            foreach (var t in _npcTraders)
            {
                var from = GetMarket(t.fromLocationId);
                var to = GetMarket(t.toLocationId);
                if (t.ShouldTrade(from, to)) t.ExecuteTrade(_markets);
            }

            // 2. События: проверка триггеров
            foreach (var evt in _activeEvents)
            {
                if (evt.isActive || evt.cooldownRemaining > 0f) continue;
                if (evt.triggerType == TriggerType.Random)
                {
                    if (evt.ShouldTrigger(_markets, UnityEngine.Random.value)) ActivateEvent(evt, nowUnscaled);
                }
                else
                {
                    if (evt.ShouldTrigger(_markets)) ActivateEvent(evt, nowUnscaled);
                }
            }

            // 3. Затухание demand/supply (time-based) + регенерация стока
            foreach (var market in _markets.Values)
            {
                float halfLife = market.DecayHalfLifeSeconds;
                foreach (var kv in market.Items)
                {
                    var s = kv.Value;
                    if (s == null) continue;
                    s.demandFactor = PriceFormula.DecayFactor(s.demandFactor, dtSeconds, halfLife);
                    s.supplyFactor = PriceFormula.DecayFactor(s.supplyFactor, dtSeconds, halfLife);
                    // T-ECON02: реген тика — тоже мутация; раньше терялась при крахе (dirty ставился только событиями).
                    if (PriceFormula.RegenerateStock(s, market.RegenMultiplier)) _marketDirty = true;
                    s.RecalculatePrice(market.PriceFloorRatio, market.PriceCeilingRatio);
                }
            }

            // 4. Тик событий
            foreach (var evt in _activeEvents)
            {
                bool wasActive = evt.isActive;
                evt.Tick(dtSeconds);
                if (wasActive && !evt.isActive)
                {
                    // Снять эффект со всех затронутых рынков
                    foreach (var market in _markets.Values) evt.RemoveFromMarket(market);
                    _marketDirty = true;
                }
            }

            // 5. Persist if dirty (buy/sell/npc/events mutated state)
            if (_marketDirty)
            {
                SaveAll();
                _marketDirty = false;
            }
        }

        private void ActivateEvent(MarketEvent evt, float nowUnscaled)
        {
            evt.Activate(nowUnscaled);
            foreach (var market in _markets.Values) evt.ApplyToMarket(market);
            SaveAll();
            Debug.Log($"[TradeWorld] Event started: {evt.eventId} ({evt.displayName})");
        }

        public void StartEvent(MarketEvent newEvent)
        {
            if (newEvent == null) return;
            _activeEvents.Add(newEvent);
            ActivateEvent(newEvent, Time.realtimeSinceStartup);
        }

        // ========================================================
        // SNAPSHOT
        // ========================================================

        public List<WarehouseEntry> GetWarehouseSnapshot(ulong clientId, string locationId)
        {
            if (string.IsNullOrEmpty(locationId)) return new List<WarehouseEntry>();
            var wh = GetOrLoadWarehouse(clientId, locationId);
            return wh.SaveToList();
        }

        public List<WarehouseEntry> GetCargoSnapshot(ulong shipNetworkObjectId, ShipClass shipClass)
        {
            var c = GetOrLoadCargo(shipNetworkObjectId, shipClass);
            return c != null ? c.SaveToList() : new List<WarehouseEntry>();
        }

        // ========================================================
        // T-CARGO-03: Штраф скорости от груза (для ShipController)
        // ========================================================
        // Формула перенесена из CargoSystem.GetSpeedPenalty() (удаляется в Этапе 5).
        //   speedMultiplier = 1.0 - (weight/maxWeight) * penaltyFactor
        //   перегруз: -20% за каждые 10% сверх лимита
        //   min = 0
        // penaltyFactor берётся из ShipClassLimits (CargoData.cs:138), а не хардкодится.
        // ========================================================
        public float GetSpeedPenalty(ulong shipNetworkObjectId, ShipClass shipClass)
        {
            var cargo = GetOrLoadCargo(shipNetworkObjectId, shipClass);
            if (cargo == null || Resolver == null) return 1.0f;

            // T-CARGO-06: per-instance лимиты через ShipCargoRegistry.
            // Если корабль зарегистрирован — лимиты с учётом модулей. Иначе fallback на статический.
            // T-CARGO-06-race: force-register если корабль заспавнен но не в registry.
            TryForceRegisterFromNetworkManager(shipNetworkObjectId);
            float maxWeight;
            float penaltyFactor;
            var effLimits = ProjectC.Ship.ShipCargoRegistry.GetEffectiveLimits(shipNetworkObjectId);
            if (effLimits != null)
            {
                maxWeight = effLimits.Value.maxWeight;
                penaltyFactor = effLimits.Value.penaltyFactor;
            }
            else
            {
                var staticLimits = ShipClassLimits.Get(shipClass);
                maxWeight = staticLimits.maxWeight;
                penaltyFactor = staticLimits.penaltyFactor;
            }

            float weight = cargo.ComputeTotalWeight(Resolver);
            float weightRatio = maxWeight > 0f ? weight / maxWeight : 0f;
            float speedMultiplier = 1.0f - weightRatio * penaltyFactor;

            // Перегруз: -20% за каждые полные 10% сверх лимита
            if (weightRatio > 1.0f)
            {
                float overloadPercent = (weightRatio - 1.0f) / 0.1f;
                float overloadPenalty = Mathf.Floor(overloadPercent) * 0.20f;
                speedMultiplier -= overloadPenalty;
            }

            return Mathf.Max(0f, speedMultiplier);
        }
    }
}
