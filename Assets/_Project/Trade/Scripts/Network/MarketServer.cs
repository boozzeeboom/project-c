using System; // T-MCN02 P9: Array в EnforceSnapshotBudget
using System.Collections.Generic;
using ProjectC.Items.Network;
using ProjectC.Player;
using ProjectC.Ship.Key;
using ProjectC.Trade.Config;
using ProjectC.Trade.Core;
using ProjectC.Trade.Dto;
using ProjectC.Trade.Repository;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectC.Trade.Network
{
    /// <summary>
    /// Главный сетевой компонент торговли. NetworkBehaviour, ставится
    /// в Bootstrap сцене рядом с NetworkManager. DontDestroyOnLoad.
    ///
    /// Ответственности:
    ///   • При OnNetworkSpawn (на сервере) — инициализировать TradeWorld.
    ///   • Принимать RPC от клиентов (buy/sell/load/unload/subscribe).
    ///   • Валидировать позицию (игрок в MarketZone с нужным locationId).
    ///   • Делегировать операции в TradeWorld.
    ///   • Слать обновления (snapshot + trade result) клиентам.
    ///   • Бродкастить market updates на каждый тик.
    ///
    /// Связи:
    ///   • <see cref="MarketTimeService"/> — вызывает TradeWorld.MarketTick
    ///     и уведомляет MarketServer о необходимости бродкаста.
    ///   • <see cref="MarketZoneRegistry"/> — для проверки позиции игрока
    ///     и получения списка nearby ships.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public class MarketServer : NetworkBehaviour
    {
        public static MarketServer Instance { get; private set; }

        [Header("Setup")]
        [Tooltip("База данных всех TradeItemDefinition'ов (для резолвера)")]
        [SerializeField] private TradeDatabase tradeDatabase;

        [Tooltip("Все MarketConfig'и, которые нужно подключить к TradeWorld")]
        [SerializeField] private List<MarketConfig> marketConfigs = new List<MarketConfig>();

        [Header("Behavior")]
        [Tooltip("Использовать PlayerPrefsRepository (host) — по умолчанию")]
        [SerializeField] private bool useFileRepository = false;

        [Tooltip("Использовать отдельный root для файлов репозитория (если useFileRepository)")]
        [SerializeField] private string fileRepoRoot = "";

        [Header("Rate Limiting")]
        [Tooltip("Макс операций в минуту на клиента (0 = без лимита)")]
        [SerializeField] private int maxOpsPerMinute = 30;

        // === Runtime ===
        private IPlayerDataRepository _repository;
        private DatabaseResolver _resolver;
        private MarketTimeService _timeService;

        // Per-client rate limiting
        private readonly Dictionary<ulong, List<float>> _opTimestamps = new Dictionary<ulong, List<float>>();
        private bool _registrySessionAcquired;

        // FIX (2026-06-04): Какой корабль клиент сейчас выбрал в UI.
        // Нужен, чтобы включить cargo этого корабля в MarketSnapshotDto.cargo
        // (см. FIX в MarketSnapshotDto). Без этого UI видел cargo только из
        // TradeResultDto.updatedCargoSnapshot, что давало stale-данные.
        // Хранится по (clientId, locationId), т.к. в разных зонах могут быть
        // разные наборы кораблей и разные выборы.
        private readonly Dictionary<string, ulong> _clientSelectedShip = new Dictionary<string, ulong>();
        private string SelectedShipKey(ulong clientId, string locationId)
            => $"{clientId}:{MarketConfigCollector.NormalizeLocationId(locationId)}";

        // T-ADM-10: админ-экономика. Бесконечные деньги = сервер держит баланс
        // на потолке; сами операции торговли не меняются (флаг живёт только здесь).
        public const float AdminInfiniteCreditsValue = 999999999f;
        private readonly HashSet<ulong> _adminInfiniteCredits = new HashSet<ulong>();
        private readonly List<ulong> _adminStaleClients = new List<ulong>();
        private float _adminCreditsTimer;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (Instance == null) Instance = this;

            if (!IsServer)
            {
                enabled = false;
                return;
            }

            MarketZoneRegistry.AcquireServerSession(this);
            _registrySessionAcquired = true;

            // 1. Repository
            _repository = useFileRepository
                ? new ServerFileRepository(string.IsNullOrEmpty(fileRepoRoot) ? null : fileRepoRoot)
                : new PlayerPrefsRepository();

            // 2. Resolver
            _resolver = new DatabaseResolver(tradeDatabase);

            // 3. TradeWorld — авто-сбор MarketConfig из сцен + fallback на ручной список
            var sceneConfigs = MarketConfigCollector.CollectFromLoadedScenes();
            var mergedConfigs = MarketConfigCollector.MergeWithManualList(sceneConfigs, marketConfigs);
            TradeWorld.CreateAndInitialize(mergedConfigs, _repository, _resolver);

            // T-ECON07: WorldScene_* стримитятся аддитивно ПОСЛЕ спавна (ClientSceneLoader) —
            // MarketZone'ы новых сцен на момент one-shot сбора выше ещё не существовали, их
            // рынки дособираем по мере загрузки (зоны регистрируются в реестре сами, OnEnable).
            SceneManager.sceneLoaded += HandleSceneLoaded;

            // 4. TimeService — найти или создать
            _timeService = MarketTimeService.Instance;
            if (_timeService == null)
            {
                var go = new GameObject("[MarketTimeService]");
                _timeService = go.AddComponent<MarketTimeService>();
            }
            _timeService.OnServerStarted();
            _timeService.onMarketTick.AddListener(BroadcastSnapshotsToAll);

            // 5. Force-collect первый снепшот
            BroadcastSnapshotsToAll();
            Debug.Log($"[MarketServer] инициализирован: markets={mergedConfigs?.Count ?? 0} (scene={sceneConfigs.Count}, manual={marketConfigs?.Count ?? 0}), repository={_repository.GetType().Name}");
        }

        public override void OnNetworkDespawn()
        {
            base.OnNetworkDespawn();
            if (IsServer)
            {
                SceneManager.sceneLoaded -= HandleSceneLoaded; // T-ECON07
                if (_timeService != null) _timeService.onMarketTick.RemoveListener(BroadcastSnapshotsToAll);
                if (TradeWorld.Instance != null) TradeWorld.Instance.Shutdown();
            }
            if (_registrySessionAcquired)
            {
                MarketZoneRegistry.ReleaseServerSession(this);
                _registrySessionAcquired = false;
            }
            if (Instance == this) Instance = null;
        }

        // ========================================================
        // CLIENT → SERVER RPCs
        // ========================================================

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestBuyRpc(string locationId, string itemId, int quantity, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!CheckRateLimit(clientId, TradeOp.Buy, locationId, itemId, quantity, 0)) return;
            if (!ValidateInZone(clientId, locationId, out var zone))
            {
                SendTradeResultToOwner(clientId, TradeResultDto_Fail(TradeResultCode.NotInZone, TradeOp.Buy, locationId, itemId, quantity, 0, clientId, 0));
                return;
            }
            var r = TradeWorld.Instance.TryBuy(clientId, locationId, itemId, quantity);
            var dto = BuildTradeResultDto(r, TradeOp.Buy, locationId, itemId, quantity, 0, clientId);
            SendTradeResultToOwner(clientId, dto);
            if (r.IsSuccess)
            {
                SendSnapshotToClient(clientId, zone);
                ProjectC.Core.WorldEventBus.Publish(new ProjectC.Core.MarketTradedEvent
                {
                    PlayerId = clientId,
                    Op = "buy",
                    ItemId = 0,
                    Quantity = quantity,
                    NewCredits = Mathf.RoundToInt(dto.newCredits),
                    TimestampUnix = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds()
                });
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestSellRpc(string locationId, string itemId, int quantity, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!CheckRateLimit(clientId, TradeOp.Sell, locationId, itemId, quantity, 0)) return;
            if (!ValidateInZone(clientId, locationId, out var zone))
            {
                SendTradeResultToOwner(clientId, TradeResultDto_Fail(TradeResultCode.NotInZone, TradeOp.Sell, locationId, itemId, quantity, 0, clientId, 0));
                return;
            }
            var r = TradeWorld.Instance.TrySell(clientId, locationId, itemId, quantity);
            var dto = BuildTradeResultDto(r, TradeOp.Sell, locationId, itemId, quantity, 0, clientId);
            SendTradeResultToOwner(clientId, dto);
            if (r.IsSuccess)
            {
                SendSnapshotToClient(clientId, zone);
                ProjectC.Core.WorldEventBus.Publish(new ProjectC.Core.MarketTradedEvent
                {
                    PlayerId = clientId,
                    Op = "sell",
                    ItemId = 0,
                    Quantity = quantity,
                    NewCredits = Mathf.RoundToInt(dto.newCredits),
                    TimestampUnix = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds()
                });
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestLoadToShipRpc(string locationId, string itemId, int quantity, ulong shipNetworkObjectId, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!CheckRateLimit(clientId, TradeOp.LoadToShip, locationId, itemId, quantity, shipNetworkObjectId)) return;
            if (!ValidateInZone(clientId, locationId, out var zone))
            {
                SendTradeResultToOwner(clientId, TradeResultDto_Fail(TradeResultCode.NotInZone, TradeOp.LoadToShip, locationId, itemId, quantity, shipNetworkObjectId, clientId, 0));
                return;
            }
            if (!zone.IsShipInZone(shipNetworkObjectId))
            {
                SendTradeResultToOwner(clientId, TradeResultDto_Fail(TradeResultCode.ShipNotInZone, TradeOp.LoadToShip, locationId, itemId, quantity, shipNetworkObjectId, clientId, 0));
                return;
            }
            // P5: ownership guard — только владелец может грузить на корабль
            if (!KeyRodInstanceWorld.IsOwnerOfShip(clientId, shipNetworkObjectId))
            {
                SendTradeResultToOwner(clientId, TradeResultDto_Fail(TradeResultCode.NotOwner, TradeOp.LoadToShip, locationId, itemId, quantity, shipNetworkObjectId, clientId, 0));
                return;
            }
            var shipClass = ResolveShipClass(shipNetworkObjectId);
            var r = TradeWorld.Instance.TryLoadToShip(clientId, locationId, itemId, quantity, shipNetworkObjectId, shipClass);
            var dto = BuildTradeResultDto(r, TradeOp.LoadToShip, locationId, itemId, quantity, shipNetworkObjectId, clientId);
            SendTradeResultToOwner(clientId, dto);
            if (r.IsSuccess) SendSnapshotToClient(clientId, zone);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestUnloadFromShipRpc(string locationId, string itemId, int quantity, ulong shipNetworkObjectId, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (!CheckRateLimit(clientId, TradeOp.UnloadFromShip, locationId, itemId, quantity, shipNetworkObjectId)) return;
            if (!ValidateInZone(clientId, locationId, out var zone))
            {
                SendTradeResultToOwner(clientId, TradeResultDto_Fail(TradeResultCode.NotInZone, TradeOp.UnloadFromShip, locationId, itemId, quantity, shipNetworkObjectId, clientId, 0));
                return;
            }
            if (!zone.IsShipInZone(shipNetworkObjectId))
            {
                SendTradeResultToOwner(clientId, TradeResultDto_Fail(TradeResultCode.ShipNotInZone, TradeOp.UnloadFromShip, locationId, itemId, quantity, shipNetworkObjectId, clientId, 0));
                return;
            }
            // P5: ownership guard — только владелец может разгружать корабль
            if (!KeyRodInstanceWorld.IsOwnerOfShip(clientId, shipNetworkObjectId))
            {
                SendTradeResultToOwner(clientId, TradeResultDto_Fail(TradeResultCode.NotOwner, TradeOp.UnloadFromShip, locationId, itemId, quantity, shipNetworkObjectId, clientId, 0));
                return;
            }
            var shipClass = ResolveShipClass(shipNetworkObjectId);
            var r = TradeWorld.Instance.TryUnloadFromShip(clientId, locationId, itemId, quantity, shipNetworkObjectId, shipClass);
            var dto = BuildTradeResultDto(r, TradeOp.UnloadFromShip, locationId, itemId, quantity, shipNetworkObjectId, clientId);
            SendTradeResultToOwner(clientId, dto);
            if (r.IsSuccess) SendSnapshotToClient(clientId, zone);
        }

        // FIX (2026-06-04): Клиент сообщает, какой корабль сейчас выбран в UI
        // (ship-selector или дефолтный). Сервер кладёт это в _clientSelectedShip
        // и включает cargo этого корабля в следующий snapshot. Без этого UI не
        // знал реальный cargo (получал только updatedCargoSnapshot после Load/Unload).
        //
        // FIX (2026-06-05): Дополнительно сразу шлём новый snapshot — safety net
        // для случая, когда в зону только что вошёл новый корабль (не было в
        // предыдущем snapshot, client-кэш MarketClientState.CurrentShipCargos
        // для него пуст). После смены выбора клиент мгновенно увидит cargo
        // нового корабля без ожидания 5-минутного тика.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void SetSelectedShipRpc(string locationId, ulong shipNetworkObjectId, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            if (string.IsNullOrEmpty(locationId)) return;
            var zone = MarketZoneRegistry.Get(locationId);
            if (zone == null) return;
            if (shipNetworkObjectId == 0)
            {
                _clientSelectedShip.Remove(SelectedShipKey(clientId, locationId));
                SendSnapshotToClient(clientId, zone);
                return;
            }
            // Доп. валидация: корабль должен быть в той же зоне
            if (!zone.IsShipInZone(shipNetworkObjectId)) return;
            _clientSelectedShip[SelectedShipKey(clientId, locationId)] = shipNetworkObjectId;
            SendSnapshotToClient(clientId, zone);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void SubscribeMarketRpc(string locationId, RpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;
            var zone = MarketZoneRegistry.Get(locationId);
            if (zone == null)
            {
                Debug.LogWarning($"[MarketServer] Subscribe from {clientId} rejected: zone '{locationId}' not found in registry");
                return;
            }
            if (!zone.IsPlayerInZone(clientId))
            {
                Debug.LogWarning($"[MarketServer] Subscribe from {clientId} rejected: player not in zone '{locationId}'. PlayersInZone count={zone.PlayersInZone.Count}");
                return;
            }
            Debug.Log($"[MarketServer] Subscribe OK from {clientId} for zone '{locationId}' → sending snapshot");
            SendSnapshotToClient(clientId, zone);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestSetTimeMultiplierRpc(float multiplier, RpcParams rpcParams = default)
        {
            if (_timeService == null) return;
            // T-MCN02 P8: глобальный множитель времени рынка меняет только хост-клиент
            // (раньше — любой владелец, InvokePermission=Owner пропускал любого игрока).
            if (rpcParams.Receive.SenderClientId != NetworkManager.LocalClientId)
            {
                Debug.LogWarning($"[MarketServer] time multiplier rejected: sender {rpcParams.Receive.SenderClientId} is not host");
                return;
            }
            _timeService.MarketTimeMultiplier = multiplier;
            Debug.Log($"[MarketServer] time multiplier set to {multiplier:F2} by client {rpcParams.Receive.SenderClientId}");
            // Бродкастнуть всем обновлённый time info
            BroadcastSnapshotsToAll();
        }

        // ========================================================
        // SERVER → CLIENT RPCs
        // ========================================================


        // ========================================================
        // BROADCAST HELPERS
        // ========================================================

        // T-ECON07: сцена загрузилась (аддитивно, после спавна) — дособрать рынки её зон.
        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!IsServer) return;
            EnsureMarketsFromLoadedScenes(scene.name, pushSnapshots: true);
        }

        /// <summary>
        /// T-ECON07: пересобрать конфиги из загруженных сцен и зарегистрировать в TradeWorld
        /// отсутствующие рынки (RegisterMarket сам отсекает дубли). Возвращает число добавленных.
        /// pushSnapshots=true: после досборки разослать снимки — игроки в уже зарегистрированных
        /// зонах до этого молча не получали снимок (GetMarket == null → return).
        /// </summary>
        private int EnsureMarketsFromLoadedScenes(string loadedSceneName, bool pushSnapshots)
        {
            var tw = TradeWorld.Instance;
            if (tw == null) return 0;

            var sceneConfigs = MarketConfigCollector.CollectFromLoadedScenes();
            int added = tw.RegisterMarkets(sceneConfigs);

            if (added > 0)
            {
                Debug.Log($"[MarketServer] T-ECON07: сцена '{loadedSceneName ?? "—"}' — дособрано рынков: {added} (всего markets={tw.Markets.Count})");
                if (pushSnapshots) BroadcastSnapshotsToAll();
            }
            return added;
        }

        private void BroadcastSnapshotsToAll()
        {
            if (!IsServer) return;
            var tw = TradeWorld.Instance;
            if (tw == null) return;

            foreach (var kv in MarketZoneRegistry.All)
            {
                var zone = kv.Value;
                foreach (var clientId in zone.PlayersInZone)
                {
                    SendSnapshotToClient(clientId, zone);
                }
            }
        }

        public void PushPlayerSnapshot(ulong clientId)
        {
            if (!IsServer) return;
            if (TradeWorld.Instance == null) return;

            // Игрок может быть в нескольких зонах (если они overlap) — выбираем первую
            // где он есть. Если ни в одной — пропускаем (UI не ждёт snapshot от Exchange).
            foreach (var kv in MarketZoneRegistry.All)
            {
                var zone = kv.Value;
                if (zone.IsPlayerInZone(clientId))
                {
                    SendSnapshotToClient(clientId, zone);
                    return;
                }
            }
        }

        private void SendSnapshotToClient(ulong clientId, MarketZone zone)
        {
            if (TradeWorld.Instance == null) return;

            var market = TradeWorld.Instance.GetMarket(zone.LocationId);
            if (market == null)
            {
                // T-ECON07 safety-net: зона в реестре есть, а рынок не дособран (пропущен
                // sceneLoaded / зона заспавнена рантаймом). Один повторный сбор без бродкаста —
                // снимок этому клиенту отправит текущий вызов.
                EnsureMarketsFromLoadedScenes(null, pushSnapshots: false);
                market = TradeWorld.Instance.GetMarket(zone.LocationId);
                if (market == null) return;
            }

            var itemDtos = BuildItemPriceDtos(clientId, market);
            Debug.Log($"[MarketServer] SendSnapshotToClient: client={clientId} loc={zone.LocationId} items={itemDtos.Length}");

            // FIX (2026-06-04): вычислить cargo выбранного клиентом корабля (см. FIX в DTO).
            // Если клиент ещё не прислал SetSelectedShipRpc, fallback на первый корабль в зоне
            // (старое поведение UI: дефолтный корабль — ships[0]).
            ulong selectedShipId = 0;
            _clientSelectedShip.TryGetValue(SelectedShipKey(clientId, zone.LocationId), out selectedShipId);
            var ships = zone.BuildNearbyShipsDtos();
            if (selectedShipId == 0 && ships.Count > 0) selectedShipId = ships[0].shipNetworkObjectId;
            WarehouseEntryDto[] cargoDtos = null;
            if (selectedShipId != 0)
            {
                var shipClass = ResolveShipClass(selectedShipId);
                var cargo = TradeWorld.Instance.GetOrLoadCargo(selectedShipId, shipClass);
                if (cargo != null) cargoDtos = BuildCargoDtos(cargo.SaveToList());
            }

            // FIX (2026-06-05): cargo ВСЕХ кораблей в зоне (см. ShipCargoDto + DTO).
            // Раньше клиент знал cargo только выбранного корабля и ждал следующего
            // snapshot (тик раз в ~5 мин) при переключении — отсюда баг: при
            // switch ship_light → ship_medium → ship_light второй ship_light
            // показывал stale/пустой cargo. Теперь клиент получает cargo ВСЕХ
            // nearby ships, кэширует в MarketClientState.CurrentShipCargos и
            // переключает мгновенно (без roundtrip). Сервер — single source of
            // truth (TradeWorld._cargoCache[shipId], persistent в PlayerPrefs).
            var shipCargosList = new List<ShipCargoDto>(ships.Count);
            for (int i = 0; i < ships.Count; i++)
            {
                var shipDto = ships[i];
                var shipCls = ResolveShipClass(shipDto.shipNetworkObjectId);
                var shipCargo = TradeWorld.Instance.GetOrLoadCargo(shipDto.shipNetworkObjectId, shipCls);
                shipCargosList.Add(new ShipCargoDto
                {
                    shipNetworkObjectId = shipDto.shipNetworkObjectId,
                    cargo = BuildCargoDtos(shipCargo != null ? shipCargo.SaveToList() : new List<WarehouseEntry>())
                });
            }

            // T-MCN02 P11: фракция-владелец рынка (пусто при нейтральном).
            byte factionWireId = 0;
            string factionDisplayName = null;
            float factionReputation = 0f;
            int factionDiscountPercent = 0;
            int factionWire = market.config != null ? market.config.factionWireId : 0;
            if (factionWire > 0 && factionWire <= byte.MaxValue && ProjectC.Quests.QuestWorld.Instance != null)
            {
                factionWireId = (byte)factionWire;
                factionReputation = ProjectC.Quests.QuestWorld.Instance.GetReputationExact(clientId, factionWire);
                var factors = ProjectC.Quests.MerchantPriceResolver.ResolveFactionFactors(factionReputation, true);
                factionDiscountPercent = Mathf.RoundToInt((factors.buyFactor - 1f) * 100f);
                var catalog = ProjectC.Knowledge.FactionCatalog.Instance ?? new ProjectC.Knowledge.FactionCatalog();
                var def = catalog.GetByWireId(factionWire);
                factionDisplayName = def != null ? def.displayName : null;
            }

            var snapshot = new MarketSnapshotDto
            {
                locationId = zone.LocationId,
                displayName = zone.DisplayName,
                items = itemDtos,
                marketVersion = market.ComputeVersion(),
                warehouse = BuildWarehouseDtos(TradeWorld.Instance.GetWarehouseSnapshot(clientId, zone.LocationId)),
                credits = TradeWorld.Instance.Repository.GetCredits(clientId),
                warehouseMaxWeight = Warehouse.DEFAULT_MAX_WEIGHT,
                warehouseMaxVolume = Warehouse.DEFAULT_MAX_VOLUME,
                warehouseMaxTypes = Warehouse.DEFAULT_MAX_ITEM_TYPES,
                nearbyShips = ships.ToArray(),
                cargo = cargoDtos,
                shipCargos = shipCargosList.ToArray(),
                marketTimeMultiplier = _timeService != null ? _timeService.MarketTimeMultiplier : 1f,
                secondsUntilNextTick = _timeService != null ? _timeService.SecondsUntilNextTick : 0f,
                tradeMode = market.config != null ? (byte)market.config.tradeMode : (byte)ProjectC.Trade.Config.MarketTradeMode.BuyAndSell,
                factionWireId = factionWireId,
                factionDisplayName = factionDisplayName,
                factionReputation = factionReputation,
                factionDiscountPercent = factionDiscountPercent
            };

            // T-MCN02 P9+P13: бюджет RPC 64КБ — обрезка хвостов до сериализации (см. EnforceSnapshotBudget).
            snapshot.truncated = EnforceSnapshotBudget(clientId, zone.LocationId, selectedShipId, ref snapshot);

            // Выбираем целевого NetworkPlayer, чтобы SendTo.Owner попал именно ему
            var target = FindNetworkPlayer(clientId);
            if (target == null) return;
            target.ReceiveMarketSnapshotTargetRpc(snapshot);
        }

        // T-MCN02 P9: бюджет RPC 64КБ. Полный снимок рынка (товары + склад + cargo ВСЕХ кораблей
        // зоны) при больших конфигах не влезал бы в лимит — OverflowException ронял бы отправку
        // целиком (как у Миры в T-DCN01 P6). Режем хвосты по приоритету: cargo чужих кораблей →
        // товары → склад → cargo выбранного корабля (последний рубеж). Обычные рынки не режутся.
        private const int SnapshotBudgetBytes = 46000;

        private static int StrBytes(string s) => s != null ? s.Length * 2 + 8 : 8;

        private static int EstimateEntry(WarehouseEntryDto e)
            => 24 + StrBytes(e.itemId) + StrBytes(e.displayName);

        private static int EstimateSnapshotBytes(MarketSnapshotDto s)
        {
            int est = 256 + StrBytes(s.locationId) + StrBytes(s.displayName) + StrBytes(s.factionDisplayName);
            if (s.items != null)
                foreach (var it in s.items) est += 40 + StrBytes(it.itemId) + StrBytes(it.displayName);
            if (s.warehouse != null)
                foreach (var e in s.warehouse) est += EstimateEntry(e);
            if (s.nearbyShips != null)
                foreach (var sh in s.nearbyShips) est += 96 + StrBytes(sh.displayName) + StrBytes(sh.shipClassName);
            if (s.cargo != null)
                foreach (var e in s.cargo) est += EstimateEntry(e);
            if (s.shipCargos != null)
                foreach (var sc in s.shipCargos)
                {
                    est += 16;
                    if (sc.cargo != null)
                        foreach (var e in sc.cargo) est += EstimateEntry(e);
                }
            return est;
        }

        private static bool EnforceSnapshotBudget(ulong clientId, string locationId, ulong selectedShipId, ref MarketSnapshotDto snapshot)
        {
            int est = EstimateSnapshotBytes(snapshot);
            if (est <= SnapshotBudgetBytes) return false;

            int trimmedItems = 0, trimmedWarehouse = 0, trimmedCargo = 0;

            // T-MCN02 P13 (E2E): сначала бесплатная обрезка — snapshot.cargo является дубликатом
            // shipCargos[selected] и клиентом не используется, пока корабль есть в shipCargos.
            while (est > SnapshotBudgetBytes && snapshot.cargo != null && snapshot.cargo.Length > 0)
            {
                est -= EstimateEntry(snapshot.cargo[snapshot.cargo.Length - 1]);
                var trimmed0 = new WarehouseEntryDto[snapshot.cargo.Length - 1];
                Array.Copy(snapshot.cargo, trimmed0, trimmed0.Length);
                snapshot.cargo = trimmed0;
                trimmedCargo++;
            }

            // 1. Cargo кораблей, кроме выбранного — самая тяжёлая и наименее нужная часть.
            bool progress = true;
            while (est > SnapshotBudgetBytes && progress)
            {
                progress = false;
                if (snapshot.shipCargos == null) break;
                int bestIdx = -1, bestLen = 0;
                for (int i = 0; i < snapshot.shipCargos.Length; i++)
                {
                    var sc = snapshot.shipCargos[i];
                    if (sc.shipNetworkObjectId == selectedShipId) continue;
                    int len = sc.cargo != null ? sc.cargo.Length : 0;
                    if (len > bestLen) { bestLen = len; bestIdx = i; }
                }
                if (bestIdx >= 0 && bestLen > 0)
                {
                    var cargo = snapshot.shipCargos[bestIdx].cargo;
                    est -= EstimateEntry(cargo[cargo.Length - 1]);
                    var trimmed = new WarehouseEntryDto[cargo.Length - 1];
                    Array.Copy(cargo, trimmed, trimmed.Length);
                    snapshot.shipCargos[bestIdx].cargo = trimmed;
                    trimmedCargo++;
                    progress = true;
                }
            }

            // 2. Хвост товаров рынка.
            while (est > SnapshotBudgetBytes && snapshot.items != null && snapshot.items.Length > 1)
            {
                var last = snapshot.items[snapshot.items.Length - 1];
                est -= 40 + StrBytes(last.itemId) + StrBytes(last.displayName);
                var trimmed = new ItemPriceDto[snapshot.items.Length - 1];
                Array.Copy(snapshot.items, trimmed, trimmed.Length);
                snapshot.items = trimmed;
                trimmedItems++;
            }

            // 3. Хвост склада игрока.
            while (est > SnapshotBudgetBytes && snapshot.warehouse != null && snapshot.warehouse.Length > 1)
            {
                est -= EstimateEntry(snapshot.warehouse[snapshot.warehouse.Length - 1]);
                var trimmed = new WarehouseEntryDto[snapshot.warehouse.Length - 1];
                Array.Copy(snapshot.warehouse, trimmed, trimmed.Length);
                snapshot.warehouse = trimmed;
                trimmedWarehouse++;
            }

            // 4. Последний рубеж: cargo ВЫБРАННОГО корабля внутри shipCargos (дубль snapshot.cargo
            // уже обрезан первым шагом; здесь режется то, что UI реально использует).
            while (est > SnapshotBudgetBytes && snapshot.shipCargos != null)
            {
                int selIdx = -1;
                for (int i = 0; i < snapshot.shipCargos.Length; i++)
                    if (snapshot.shipCargos[i].shipNetworkObjectId == selectedShipId) { selIdx = i; break; }
                if (selIdx < 0) break;
                var selCargo = snapshot.shipCargos[selIdx].cargo;
                if (selCargo == null || selCargo.Length == 0) break;
                est -= EstimateEntry(selCargo[selCargo.Length - 1]);
                var trimmed4 = new WarehouseEntryDto[selCargo.Length - 1];
                Array.Copy(selCargo, trimmed4, trimmed4.Length);
                snapshot.shipCargos[selIdx].cargo = trimmed4;
                trimmedCargo++;
            }

            // 5. Целиком последние корабли (кроме выбранного) — вместе с их ShipSummary.
            while (est > SnapshotBudgetBytes && snapshot.shipCargos != null && snapshot.shipCargos.Length > 1)
            {
                int idx = -1;
                for (int i = snapshot.shipCargos.Length - 1; i >= 0; i--)
                    if (snapshot.shipCargos[i].shipNetworkObjectId != selectedShipId) { idx = i; break; }
                if (idx < 0) break;
                est -= 16;
                if (snapshot.shipCargos[idx].cargo != null)
                    foreach (var e in snapshot.shipCargos[idx].cargo) est -= EstimateEntry(e);
                if (snapshot.nearbyShips != null && idx < snapshot.nearbyShips.Length)
                {
                    var sh = snapshot.nearbyShips[idx];
                    est -= 96 + StrBytes(sh.displayName) + StrBytes(sh.shipClassName);
                    var shipsCopy = new ShipSummaryDto[snapshot.nearbyShips.Length - 1];
                    Array.Copy(snapshot.nearbyShips, 0, shipsCopy, 0, idx);
                    Array.Copy(snapshot.nearbyShips, idx + 1, shipsCopy, idx, shipsCopy.Length - idx);
                    snapshot.nearbyShips = shipsCopy;
                }
                var cargosCopy = new ShipCargoDto[snapshot.shipCargos.Length - 1];
                Array.Copy(snapshot.shipCargos, 0, cargosCopy, 0, idx);
                Array.Copy(snapshot.shipCargos, idx + 1, cargosCopy, idx, cargosCopy.Length - idx);
                snapshot.shipCargos = cargosCopy;
                trimmedCargo++;
            }

            if (est > SnapshotBudgetBytes)
            {
                // T-MCN02 P13: честный лог — оценка всё ещё выше бюджета (дальше резать нечего).
                Debug.LogError($"[MarketServer] T-MCN02: снимок рынка '{locationId}' для client={clientId} всё ещё " +
                    $"превышает бюджет после обрезки (оценка {est} байт > {SnapshotBudgetBytes}): " +
                    $"товары -{trimmedItems}, склад -{trimmedWarehouse}, cargo -{trimmedCargo}.");
            }
            else
            {
                Debug.LogWarning($"[MarketServer] T-MCN02: снимок рынка '{locationId}' для client={clientId} обрезан " +
                    $"под лимит RPC 64КБ (оценка {est} байт): товары -{trimmedItems}, склад -{trimmedWarehouse}, cargo -{trimmedCargo}. " +
                    "Непоказанные позиции в UI недоступны до следующего полного снимка.");
            }
            return trimmedItems + trimmedWarehouse + trimmedCargo > 0;
        }

        private void SendTradeResultToOwner(ulong clientId, TradeResultDto dto)
        {
            var target = FindNetworkPlayer(clientId);
            if (target == null) return;
            target.ReceiveTradeResultTargetRpc(dto);
        }

        // ========================================================
        // DTO BUILDERS
        // ========================================================

        // T-MCN02 P13: снимок per-client — эффективные цены считаем здесь (комиссии + соцпрофиль +
        // фракционные факторы с sell-клампом TradeWorld), клиент показывает честное превью.
        private ItemPriceDto[] BuildItemPriceDtos(ulong clientId, MarketState market)
        {
            var list = new List<ItemPriceDto>(market.Items.Count);
            var tw = TradeWorld.Instance;
            (float buyFactor, float sellFactor) factors = tw != null ? tw.ComputeFactionFactors(clientId, market) : (1f, 1f);
            var profile = ProjectC.Skills.SocialSkillService.GetProfile(clientId);
            float buyCommission = market.config != null ? market.config.buyCommission : 1f;
            float sellCommission = market.config != null ? market.config.sellCommission : 0.8f;
            // T-ECON16: семантика ровно как TrySellCore — buyAnyItem работает только с
            // не-null глобал-конфигом, а цена продажи берётся из него, не из currentPrice
            // листинга (Примум: скупка 0.18×V против продажи накопленного 10.8×V; дороги: 0.30×V).
            bool isBuyAnyItem = market.config != null && market.config.buyAnyItem && market.config.globalBuyPriceConfig != null;
            foreach (var kv in market.Items)
            {
                var s = kv.Value;
                if (s == null || s.config == null) continue;
                float sellBasePrice = s.currentPrice;
                bool allowSell = s.config.allowSell;
                if (isBuyAnyItem)
                {
                    float globalPrice = market.config.globalBuyPriceConfig.GetBuyPrice(kv.Key);
                    if (globalPrice >= 0f)
                    {
                        sellBasePrice = globalPrice;
                        allowSell = true;
                    }
                    else
                    {
                        // TrySellCore по такой позиции отказывает ItemNotInMarket ('no global buy price') —
                        // не обещаем ни цену, ни кнопку Sell.
                        sellBasePrice = 0f;
                        allowSell = false;
                    }
                }
                list.Add(new ItemPriceDto
                {
                    itemId = kv.Key,
                    displayName = _resolver.GetDisplayName(kv.Key),
                    currentPrice = s.currentPrice,
                    availableStock = s.availableStock,
                    version = s.version,
                    allowBuy = s.config.allowBuy,
                    allowSell = allowSell,
                    effectiveBuyPrice = s.currentPrice * buyCommission * profile.TradeBuyMult * factors.buyFactor,
                    effectiveSellPrice = sellBasePrice * sellCommission * profile.TradeSellMult * factors.sellFactor
                });
            }
            return list.ToArray();
        }

        private WarehouseEntryDto[] BuildWarehouseDtos(List<WarehouseEntry> entries)
        {
            return BuildEntryDtos(entries, includeContractOwnership: false);
        }

        private WarehouseEntryDto[] BuildCargoDtos(List<WarehouseEntry> entries)
        {
            return BuildEntryDtos(entries, includeContractOwnership: true);
        }

        private WarehouseEntryDto[] BuildEntryDtos(List<WarehouseEntry> entries, bool includeContractOwnership)
        {
            if (entries == null || entries.Count == 0) return null;
            var list = new List<WarehouseEntryDto>(entries.Count);
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].quantity <= 0) continue;
                list.Add(new WarehouseEntryDto
                {
                    itemId = entries[i].itemId,
                    displayName = _resolver.GetDisplayName(entries[i].itemId),
                    quantity = entries[i].quantity,
                    isContractOwned = includeContractOwnership && entries[i].IsContractOwned
                });
            }
            return list.Count > 0 ? list.ToArray() : null;
        }

        private TradeResultDto BuildTradeResultDto(TradeResult r, TradeOp op, string locationId, string itemId, int quantity, ulong shipNetworkObjectId, ulong clientId)
        {
            var dto = new TradeResultDto
            {
                code = r.code,
                op = op,
                locationId = locationId,
                itemId = itemId,
                quantity = quantity,
                newCredits = r.newCredits,
                newStock = r.newMarketStock,
                shipNetworkObjectId = shipNetworkObjectId
            };
            if (r.updatedWarehouse != null)
                dto.updatedWarehouseSnapshot = BuildWarehouseDtos(r.updatedWarehouse.SaveToList());
            if (r.updatedCargo != null)
                dto.updatedCargoSnapshot = BuildCargoDtos(r.updatedCargo.SaveToList());
            return dto;
        }

        private TradeResultDto TradeResultDto_Fail(TradeResultCode code, TradeOp op, string loc, string item, int qty, ulong shipId, ulong clientId, int stock)
        {
            return new TradeResultDto
            {
                code = code,
                op = op,
                locationId = loc,
                itemId = item,
                quantity = qty,
                newCredits = TradeWorld.Instance != null ? TradeWorld.Instance.Repository.GetCredits(clientId) : 0f,
                newStock = stock,
                shipNetworkObjectId = shipId
            };
        }

        // ========================================================
        // UTILS
        // ========================================================

        private bool ValidateInZone(ulong clientId, string locationId, out MarketZone zone)
        {
            zone = MarketZoneRegistry.Get(locationId);
            if (zone == null) return false;
            return zone.IsPlayerInZone(clientId);
        }

        private bool CheckRateLimit(ulong clientId, TradeOp op, string locationId, string itemId, int quantity, ulong shipNetworkObjectId)
        {
            if (maxOpsPerMinute <= 0) return true;
            float now = Time.realtimeSinceStartup;
            if (!_opTimestamps.TryGetValue(clientId, out var list))
            {
                list = new List<float>();
                _opTimestamps[clientId] = list;
            }

            // Очистить старые timestamps.
            list.RemoveAll(t => (now - t) > 60f);
            if (list.Count >= maxOpsPerMinute)
            {
                // Не отбрасываем RPC молча: клиент получает тот же result-path,
                // что и обычная ошибка торговой операции.
                SendTradeResultToOwner(clientId,
                    TradeResultDto_Fail(TradeResultCode.RateLimited, op, locationId, itemId,
                        quantity, shipNetworkObjectId, clientId, 0));
                return false;
            }

            list.Add(now);
            return true;
        }

        // ========================================================
        // T-ADM-10: АДМИН-ЭКОНОМИКА (серверная сторона)
        // ========================================================

        /// <summary>Сервер: установить точный баланс кредитов игроку + обновить UI.</summary>
        public bool AdminSetCredits(ulong clientId, float amount)
        {
            if (!IsServer) return false;
            var world = TradeWorld.Instance;
            var repo = world != null ? world.Repository : null;
            if (repo == null)
            {
                Debug.LogWarning("[MarketServer][Admin] нет TradeWorld.Repository");
                return false;
            }

            float clamped = Mathf.Max(0f, amount);
            if (!repo.SetCredits(clientId, clamped))
            {
                Debug.LogWarning($"[MarketServer][Admin] SetCredits({clamped}) не удался для {clientId}");
                return false;
            }
            Debug.Log($"[MarketServer][Admin] credits client={clientId} → {clamped:F0}");
            PushPlayerSnapshot(clientId);
            if (InventoryServer.Instance != null) InventoryServer.Instance.PushSnapshot(clientId);
            return true;
        }

        /// <summary>Сервер: вкл/выкл режим бесконечных кредитов для игрока.</summary>
        public bool AdminSetInfiniteCredits(ulong clientId, bool enabled)
        {
            if (!IsServer) return false;
            if (!enabled)
            {
                _adminInfiniteCredits.Remove(clientId);
                Debug.Log($"[MarketServer][Admin] infinite credits OFF для {clientId}");
                return true;
            }

            _adminInfiniteCredits.Add(clientId);
            RefillInfiniteCredits(clientId);
            Debug.Log($"[MarketServer][Admin] infinite credits ON для {clientId}");
            return true;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestAdminSetCreditsRpc(float amount, RpcParams rpcParams = default)
        {
            if (!IsServer) return;
            AdminSetCredits(rpcParams.Receive.SenderClientId, amount);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestAdminInfiniteCreditsRpc(bool enabled, RpcParams rpcParams = default)
        {
            if (!IsServer) return;
            AdminSetInfiniteCredits(rpcParams.Receive.SenderClientId, enabled);
        }

        /// <summary>Раз в секунду возвращает баланс к потолку (после покупок/списаний).</summary>
        private void Update()
        {
            if (!IsServer || _adminInfiniteCredits.Count == 0) return;
            _adminCreditsTimer += Time.unscaledDeltaTime;
            if (_adminCreditsTimer < 1f) return;
            _adminCreditsTimer = 0f;

            var nm = NetworkManager.Singleton;
            _adminStaleClients.Clear();
            foreach (var clientId in _adminInfiniteCredits)
            {
                if (nm == null || !nm.ConnectedClients.ContainsKey(clientId))
                {
                    _adminStaleClients.Add(clientId);
                    continue;
                }
                RefillInfiniteCredits(clientId);
            }
            for (int i = 0; i < _adminStaleClients.Count; i++)
                _adminInfiniteCredits.Remove(_adminStaleClients[i]);
        }

        private void RefillInfiniteCredits(ulong clientId)
        {
            var world = TradeWorld.Instance;
            var repo = world != null ? world.Repository : null;
            if (repo == null) return;
            if (repo.GetCredits(clientId) >= AdminInfiniteCreditsValue) return;
            if (!repo.SetCredits(clientId, AdminInfiniteCreditsValue)) return;
            PushPlayerSnapshot(clientId);
            if (InventoryServer.Instance != null) InventoryServer.Instance.PushSnapshot(clientId);
        }

        private static ShipClass ResolveShipClass(ulong shipNetworkObjectId)
        {
            if (NetworkManager.Singleton == null || NetworkManager.Singleton.SpawnManager == null) return ShipClass.Light;
            if (!NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(shipNetworkObjectId, out var no)) return ShipClass.Light;
            // T-CARGO-05: было cargo != null ? cargo.shipClass : Light (через CargoSystem).
            // Теперь через ShipClassMappingConfig (FlightClass → CargoClass).
            var sc = no.GetComponent<ShipController>();
            if (sc == null) return ShipClass.Light;
            return ProjectC.Ship.ShipClassMappingConfig.Default.Resolve(sc.ShipFlightClass) ?? ShipClass.Light;
        }

        private static NetworkPlayer FindNetworkPlayer(ulong clientId)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null) return null;
            if (!nm.ConnectedClients.TryGetValue(clientId, out var client)) return null;
            return client.PlayerObject?.GetComponent<NetworkPlayer>();
        }

        // ========================================================
        // CONTEXT MENU (debug)
        // ========================================================

        [ContextMenu("DEBUG: Force tick")]
        public void DebugForceTick()
        {
            if (!IsServer) return;
            if (TradeWorld.Instance == null) return;
            TradeWorld.Instance.MarketTick(60f);
            BroadcastSnapshotsToAll();
        }

        [ContextMenu("DEBUG: Set multiplier to 10x")]
        public void DebugSetMultiplier10x()
        {
            if (!IsServer) return;
            if (_timeService != null) _timeService.MarketTimeMultiplier = 10f;
        }

        [ContextMenu("DEBUG: Set multiplier to 0.1x")]
        public void DebugSetMultiplier01x()
        {
            if (!IsServer) return;
            if (_timeService != null) _timeService.MarketTimeMultiplier = 0.1f;
        }
    }
}

