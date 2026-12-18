// Cloudy Navigator — шаг 7 плана переноса (docs/UI/full rebuild plans/Cloudy_redesign/04_PORT_RULES_AND_PLAN.md §4).
//
// ЕДИНСТВЕННОЕ место порта, откуда вызываются игровые Request*-методы. Список действий — ровно таблица
// 02_INTEGRATION_ARCHITECTURE.md §7, ни строкой больше:
//   следить/снять квест       → QuestTracker.GetOrFindInstance().Toggle(questId)   (локально, как легаси)
//   принять квест             → QuestClientState.RequestAcceptQuest(questId, "")   (как кнопка легаси, fromNpcId = "")
//   отказаться от квеста      → НЕ вызывается: сервера отказа нет, только честное сообщение Loc
//   сдать квест               → НЕ вызывается: сдача идёт через диалог с NPC (02 §7)
//   контракты                 → ContractClientState.RequestAccept / Complete / Fail / ReceiveCargo
//   изучить / забыть навык    → SkillsServer.RequestLearnSkillRpc / RequestForgetSkillRpc (публичные RPC,
//                               те же, что легаси-окно зовёт рефлексией); привязка — SkillInputService.BindSlot
//   багаж ↔ трюм              → ShipCargoServer.RequestStoreToCargoRpc / RequestRetrieveFromCargoRpc,
//                               только в триггер-зоне обменника (рынок либо консоль трюма корабля) и только
//                               кратными курсом упаковки порциями (ExchangeRateEntry.inventoryQty / warehouseQty)
//
// Окно ничего не выдумывает: вне зоны обменника перенос не выполняется и возвращается причина
// «подойди к обменнику» (решение пользователя №2), а количество и результат пишутся теми числами,
// которые получились из реального курса.
//
// Ни один файл Assets/_Project не правится: используются только публичные члены существующих систем.
using System; // T-MCN01 P2: StringComparison в OpenMarketAtContract
using ProjectC.Core;
using ProjectC.Equipment;
using ProjectC.Items.Client;
using ProjectC.Items.Network;
using ProjectC.Localization;
using ProjectC.Player;
using ProjectC.Quests.Client;
using ProjectC.Quests.UI;
using ProjectC.Skills;
using ProjectC.Trade;
using ProjectC.Trade.Client;
using ProjectC.Trade.Config;
using ProjectC.Trade.Core;
using ProjectC.Trade.Network;
using Unity.Netcode;
using UnityEngine;

namespace ProjectCCloudyNavigator.Actions
{
    /// <summary>Результат действия: ok и сообщение для строки состояния окна.</summary>
    public struct CnActionResult
    {
        public bool ok;
        public string message;

        public static CnActionResult Ok(string message) => new CnActionResult { ok = true, message = message };
        public static CnActionResult Fail(string message) => new CnActionResult { ok = false, message = message };
    }

    /// <summary>
    /// Триггер-зона обменника. Разрешён ровно один из двух входов: зона рынка (MarketZoneRegistry) либо
    /// консоль трюма корабля (InteractableManager). Вне зоны allowed = false и label = «подойди к обменнику».
    /// </summary>
    public struct CnExchangeZone
    {
        public bool allowed;
        public bool isMarket;
        public string label;
        public string marketLocationId;
        public ulong consoleShipNetworkObjectId;
    }

    /// <summary>
    /// Действия окна. Состояния не держит (кроме кэша зоны для подписи): каждый вызов читает игру заново,
    /// поэтому после нажатия и после перемещения игрока показывается актуальный результат.
    /// </summary>
    public sealed class CnActions
    {
        /// <summary>Шаг опроса зоны для подписи в доке; сами действия зону перечитывают всегда.</summary>
        private const float ZonePollInterval = 0.2f;

        /// <summary>Тот же радиус, что NetworkPlayer.pickupRange: по нему игра ищет консоль трюма.</summary>
        private const float ConsoleRange = 3f;

        private float _zoneTimer;
        private float _lastRepairRequestAt = -100f; // T-RCN02 R2 (F23): debounce повторных кликов «Починить»

        /// <summary>Последняя прочитанная зона — только для подписи; действия зовут <see cref="ReadZone"/> сами.</summary>
        public CnExchangeZone Zone { get; private set; }

        public CnActions()
        {
            Zone = ReadZone();
            _zoneTimer = ZonePollInterval;
        }

        public void Tick(float dt)
        {
            _zoneTimer -= dt;
            if (_zoneTimer > 0f) return;
            _zoneTimer = ZonePollInterval;
            Zone = ReadZone();
        }

        // ------------------------------------------------------------------ переходы в окна игры

        /// <summary>
        /// Легаси-путь к окну внешности игры (<c>CustomisationWindow</c>, T-CUS-06). Хаб теперь открывает
        /// свою панель <c>CnCustomisationPanel</c>; метод оставлен для совместимости внешних вызовов.
        /// Окно только показывается — ни одно состояние персонажа здесь не меняется.
        /// </summary>
        public CnActionResult OpenCustomisation()
        {
            var window = ProjectC.Customisation.UI.CustomisationWindow.Instance;
            if (window == null) return CnActionResult.Fail("окно внешности недоступно");

            window.Show();
            return CnActionResult.Ok("внешность");
        }

        // T-CN01: открыть окно крафта на живом столе; вне радиуса — честный отказ (сервер гейтит дистанцию)
        public CnActionResult OpenCraftingStation(ulong stationNetId, string recipeId)
        {
            var station = FindCraftStation(stationNetId);
            if (station == null) return CnActionResult.Fail("станция не загружена в этой зоне");
            var cfg = station.Config;
            var nm = NetworkManager.Singleton;
            var player = nm != null && nm.LocalClient != null ? nm.LocalClient.PlayerObject : null;
            if (player == null) return CnActionResult.Fail("подойди к столу");
            float dist = Vector3.Distance(player.transform.position, station.transform.position);
            if (dist > cfg.InteractRadius + 0.5f)
                return CnActionResult.Fail("подойди к столу «" + cfg.DisplayName + "»");
            var win = ProjectC.Crafting.UI.CraftingWindow.Instance;
            if (win == null) return CnActionResult.Fail("окно крафта недоступно");
            // CN выше крафта по sortingOrder — сначала закрыть панель навигатора
            var ui = ProjectC.UI.UIManager.Instance;
            if (ui != null && ui.IsPanelOpen(CloudyNavigatorHost.PanelName)) ui.ClosePanel(CloudyNavigatorHost.PanelName);
            win.OpenAt(stationNetId, recipeId);
            return CnActionResult.Ok("стол: " + cfg.DisplayName);
        }

        // T-CN01: метка станции на карте неба (ChartMark едет с floating origin сам)
        public CnActionResult MarkCraftingStation(ulong stationNetId)
        {
            var station = FindCraftStation(stationNetId);
            if (station == null) return CnActionResult.Fail("станция не загружена в этой зоне");
            var mm = ProjectC.World.ChartMarkManager.Instance;
            if (mm == null) return CnActionResult.Fail("карта недоступна");
            string label = station.Config.DisplayName;
            mm.AddMark(station.transform.position, ProjectC.World.ChartMarkType.Destination, label);
            // T-RCN02 R2 (F4): карта (sorting 100) под вуалью CN (200) невидима — закрываем CN первым.
            var uiClose = ProjectC.UI.UIManager.Instance;
            if (uiClose != null && uiClose.IsPanelOpen(CloudyNavigatorHost.PanelName)) uiClose.ClosePanel(CloudyNavigatorHost.PanelName);
            var chart = ProjectC.UI.Chart.ChartWindow.Instance;
            if (chart != null)
            {
                chart.FocusWorld(station.transform.position);
                chart.SetOpen(true);
            }
            return CnActionResult.Ok("метка: " + label);
        }

        // T-MCN01 P2: диплинк CN → окно рынка (образец OpenCraftingStation): честный Fail вне зоны,
        // сначала ClosePanel CN, потом MarketWindow.OpenAt (окно само подпишется на снимок).
        public CnActionResult OpenMarket(string tab, string focusItemId, string focusContractId)
        {
            var zone = ReadZone();
            if (!zone.allowed || !zone.isMarket) return CnActionResult.Fail("подойдите к рынку — здесь торговля недоступна");
            var win = ProjectC.Trade.Client.MarketWindow.Instance;
            if (win == null) return CnActionResult.Fail("окно рынка недоступно");
            // T-MCN02 P13 (M4): подписываем СВЕЖУЮ зону до OpenAt — иначе Show() окна мог
            // переподписаться на протухший снимок старой зоны и показать чужой рынок.
            MarketClientState.Instance?.RequestSubscribeMarket(zone.marketLocationId);
            ContractClientState.Instance?.RequestList(zone.marketLocationId);
            var ui = ProjectC.UI.UIManager.Instance;
            if (ui != null && ui.IsPanelOpen(CloudyNavigatorHost.PanelName)) ui.ClosePanel(CloudyNavigatorHost.PanelName);
            win.OpenAt(tab, focusItemId, focusContractId);
            return CnActionResult.Ok(zone.label);
        }

        // T-MCN01 P2: открыть рынок сразу на карточке контракта (из Журнала/главной линии).
        // Неактивный контракт берут только на рынке отправления — честный Fail с именем рынка;
        // активный виден в любом рынке (как вкладка маркета).
        public CnActionResult OpenMarketAtContract(string contractId, string fromLocationId, string fromName, bool isActive)
        {
            if (string.IsNullOrEmpty(contractId)) return CnActionResult.Fail(Messages.NoContract);
            var zone = ReadZone();
            if (!zone.allowed || !zone.isMarket) return CnActionResult.Fail("откройте рынок — карточка контракта доступна там");
            if (!isActive && !string.Equals(zone.marketLocationId, fromLocationId, StringComparison.OrdinalIgnoreCase))
                return CnActionResult.Fail("взять контракт можно на рынке «" + fromName + "»");
            return OpenMarket("contracts", null, contractId);
        }

        // T-MCN01 P3: подписка на снимок рынка текущей зоны (свежая ReadZone, не поллинг-кэш) —
        // секции CN читают снимок без открытия окна маркета.
        public CnActionResult SubscribeMarketHere()
        {
            var zone = ReadZone();
            if (!zone.allowed || !zone.isMarket) return CnActionResult.Fail("подойдите к рынку");
            MarketClientState.Instance?.RequestSubscribeMarket(zone.marketLocationId);
            return CnActionResult.Ok(zone.label);
        }

        // T-MCN01 P3: свежий список контрактов своей зоны. Раньше CN список не запрашивал никогда —
        // Журнал читал только то, что прислали после визита в маркет/P (дыра свежести).
        public CnActionResult RequestContractsHere()
        {
            var zone = ReadZone();
            if (!zone.allowed || !zone.isMarket) return CnActionResult.Fail("подойдите к рынку");
            ContractClientState.Instance?.RequestList(zone.marketLocationId);
            return CnActionResult.Ok(zone.label);
        }

        // T-MCN01 P2: метка на карте к зоне рынка (образец MarkCraftingStation) — работает и вне зоны.
        public CnActionResult MarkMarket(string locationId)
        {
            var zone = MarketZoneRegistry.Get(locationId);
            if (zone == null) return CnActionResult.Fail("рынок не загружен в этой зоне");
            var mm = ProjectC.World.ChartMarkManager.Instance;
            if (mm == null) return CnActionResult.Fail("карта недоступна");
            string label = zone.DisplayName;
            mm.AddMark(zone.transform.position, ProjectC.World.ChartMarkType.Destination, label);
            // T-RCN02 R2 (F4): закрываем CN перед картой (иначе карта под вуалью навигатора).
            var uiClose = ProjectC.UI.UIManager.Instance;
            if (uiClose != null && uiClose.IsPanelOpen(CloudyNavigatorHost.PanelName)) uiClose.ClosePanel(CloudyNavigatorHost.PanelName);
            var chart = ProjectC.UI.Chart.ChartWindow.Instance;
            if (chart != null)
            {
                chart.FocusWorld(zone.transform.position);
                chart.SetOpen(true);
            }
            return CnActionResult.Ok("метка: " + label);
        }

        // T-RCN02 R2 (F2): эффективная позиция игрока (пилот = корень корабля; нода игрока в кабине заморожена).
        private static Vector3? EffectivePlayerPosition()
        {
            var nm = NetworkManager.Singleton;
            var playerObj = nm != null && nm.LocalClient != null ? nm.LocalClient.PlayerObject : null;
            if (playerObj == null) return null;
            var np = playerObj.GetComponent<ProjectC.Player.NetworkPlayer>();
            return np != null ? np.GetEffectivePosition() : playerObj.transform.position;
        }

        // T-RCN01 P2: ремонт — живой менеджер по сцене (реестр InteractableManager покрывает только триггер-зону).
        public static ProjectC.Ship.RepairManager FindNearestRepairManager(out float distance)
        {
            distance = -1f;
            var playerPos = EffectivePlayerPosition();
            if (playerPos == null) return null;
            // T-RCN02 R2 (F24): только активные и включённые менеджеры.
            var managers = UnityEngine.Object.FindObjectsByType<ProjectC.Ship.RepairManager>(FindObjectsInactive.Exclude);
            if (managers == null) return null;
            ProjectC.Ship.RepairManager best = null;
            float bestDist = float.MaxValue;
            foreach (var m in managers)
            {
                if (m == null || !m.isActiveAndEnabled) continue;
                float d = Vector3.Distance(playerPos.Value, m.transform.position);
                if (d < bestDist) { bestDist = d; best = m; }
            }
            if (best != null) distance = bestDist;
            return best;
        }

        private static string RepairStationLabel(ProjectC.Ship.RepairManager m)
        {
            return m != null && !string.IsNullOrEmpty(m.gameObject.name) ? m.gameObject.name : "Ремонтный менеджер";
        }

        // T-RCN01 P2: диплинк CN → окно дока (образец OpenCraftingStation): живой менеджер →
        // гейт радиуса зоны дока → ClosePanel CN первым → OpenWindow с фокусами примитивами.
        public CnActionResult OpenRepairStation(int shipKeyInstanceId, string focusSlotName, string focusModuleId)
        {
            var manager = FindNearestRepairManager(out float dist);
            if (manager == null) return CnActionResult.Fail("ремонтный менеджер не загружен в этой зоне");
            var nm = NetworkManager.Singleton;
            var player = nm != null && nm.LocalClient != null ? nm.LocalClient.PlayerObject : null;
            if (player == null) return CnActionResult.Fail("подойди к ремонтному менеджеру");
            if (dist > manager.InteractionRadius + 0.5f)
                return CnActionResult.Fail("подойди к ремонтному менеджеру «" + RepairStationLabel(manager) + "»");
            if (ProjectC.Ship.UI.RepairManagerWindow.Instance == null)
                return CnActionResult.Fail("окно ремонта недоступно");
            var ui = ProjectC.UI.UIManager.Instance;
            if (ui != null && ui.IsPanelOpen(CloudyNavigatorHost.PanelName)) ui.ClosePanel(CloudyNavigatorHost.PanelName);
            manager.OpenWindow(shipKeyInstanceId, focusSlotName, focusModuleId);
            return CnActionResult.Ok("док: " + RepairStationLabel(manager));
        }

        // T-RCN01 P2: метка ближайшего дока на карте (образец MarkCraftingStation) — работает и вне радиуса.
        public CnActionResult MarkRepairStation()
        {
            var manager = FindNearestRepairManager(out float dist);
            if (manager == null) return CnActionResult.Fail("ремонтный менеджер не загружен в этой зоне");
            _ = dist;
            var mm = ProjectC.World.ChartMarkManager.Instance;
            if (mm == null) return CnActionResult.Fail("карта недоступна");
            string label = RepairStationLabel(manager);
            mm.AddMark(manager.transform.position, ProjectC.World.ChartMarkType.Destination, label);
            // T-RCN02 R2 (F4): закрываем CN перед картой (иначе карта под вуалью навигатора).
            var uiClose = ProjectC.UI.UIManager.Instance;
            if (uiClose != null && uiClose.IsPanelOpen(CloudyNavigatorHost.PanelName)) uiClose.ClosePanel(CloudyNavigatorHost.PanelName);
            var chart = ProjectC.UI.Chart.ChartWindow.Instance;
            if (chart != null)
            {
                chart.FocusWorld(manager.transform.position);
                chart.SetOpen(true);
            }
            return CnActionResult.Ok("метка: " + label);
        }

        // T-KNFACT01: метка известного завода на карте неба (образец MarkCraftingStation):
        // позиция живая из клиентского стейта знаний, дубль отсекает ChartMarkManager.AddMark.
        public CnActionResult MarkVeilFactory(string factoryId)
        {
            if (string.IsNullOrEmpty(factoryId)) return CnActionResult.Fail("неизвестный завод");
            var state = ProjectC.Knowledge.FactoryKnowledgeClientState.Instance;
            if (state == null || !state.TryGet(factoryId, out var entry))
                return CnActionResult.Fail("завод не в знаниях — подойдите к нему ближе");
            if (!state.TryGetRuntimePosition(entry, out var pos))
                return CnActionResult.Fail("позиция завода недоступна");
            var mm = ProjectC.World.ChartMarkManager.Instance;
            if (mm == null) return CnActionResult.Fail("карта недоступна");
            string label = string.IsNullOrEmpty(entry.displayName) ? factoryId : entry.displayName;
            mm.AddMark(pos, ProjectC.World.ChartMarkType.Destination, label);
            // T-RCN02 R2 (F4): закрываем CN перед картой (иначе карта под вуалью навигатора).
            var uiClose = ProjectC.UI.UIManager.Instance;
            if (uiClose != null && uiClose.IsPanelOpen(CloudyNavigatorHost.PanelName)) uiClose.ClosePanel(CloudyNavigatorHost.PanelName);
            var chart = ProjectC.UI.Chart.ChartWindow.Instance;
            if (chart != null)
            {
                chart.FocusWorld(pos);
                chart.SetOpen(true);
            }
            return CnActionResult.Ok("метка: " + label);
        }

        // T-RCN01 P2: «Починить корпус» из CN (D1 плана): одношаговое действие только у дока.
        // Сервер сам проверит ключ/IsDocked/кредиты; честный результат — «запрос отправлен»,
        // корпус секция перечитает опросом (Notify*ClientRpc — заглушки, результата клиенту нет).
        public CnActionResult RequestRepairHull(int shipKeyInstanceId, ulong shipNetworkObjectId, string shipName, int previewCost)
        {
            // T-RCN02 R2 (F23): debounce — повторный клик до обновления телеметрии не плодит RPC.
            float now = Time.unscaledTime;
            if (now - _lastRepairRequestAt < 1f)
                return CnActionResult.Fail("запрос уже отправлен — подождите секунду");

            var nm = NetworkManager.Singleton;
            if (nm == null || nm.SpawnManager == null || !nm.SpawnManager.SpawnedObjects.TryGetValue(shipNetworkObjectId, out var netObj) || netObj == null)
                return CnActionResult.Fail("корабль не найден");
            var sc = netObj.GetComponent<ProjectC.Player.ShipController>();
            if (sc == null) return CnActionResult.Fail("корабль не найден");
            if (!sc.IsDocked) return CnActionResult.Fail("корабль не в доке");

            // T-RCN02 R2 (F6): Hull на чистом клиенте всегда null (server-only) — корпус читаем из телеметрии;
            // серверный гейт полного корпуса остаётся авторитетом.
            var telemetry = sc.TelemetryState;
            int hullCur = telemetry.hullCurrent;
            int hullMax = telemetry.hullMax;
            if (sc.Hull != null) { hullCur = sc.Hull.CurrentHull; hullMax = sc.Hull.MaxHull; }
            if (hullMax > 0 && hullCur >= hullMax) return CnActionResult.Fail("корпус целый");

            // T-RCN02 R2 (F3): гейт места — в зоне дока ИЛИ корабль честно пристыкован (пады дальше радиуса NPC в сцене).
            var manager = FindNearestRepairManager(out float dist);
            bool atDock = manager != null && dist <= manager.InteractionRadius + 0.5f;
            if (!atDock && !sc.IsDocked)
                return CnActionResult.Fail(manager != null
                    ? "подойди к ремонтному менеджеру «" + RepairStationLabel(manager) + "»"
                    : "ремонтный менеджер не загружен в этой зоне");

            // T-RCN02 R2 (F5): пре-чек кредитов по тому же снимку, что читает CnDataFeed (иначе серверный отказ невидим).
            var marketState = MarketClientState.Instance;
            var marketSnap = marketState != null ? marketState.CurrentSnapshot : null;
            if (!marketSnap.HasValue)
                return CnActionResult.Fail("баланс неизвестен — откройте рынок, чтобы увидеть кредиты");
            if (marketSnap.Value.credits < previewCost)
                return CnActionResult.Fail("не хватает кредитов (нужно " + previewCost + ")");

            var server = sc.GetComponent<ProjectC.Ship.ShipModuleServer>();
            if (server == null) return CnActionResult.Fail("сервер ремонта недоступен на корабле");
            _lastRepairRequestAt = now;
            server.RequestRepairHull(shipKeyInstanceId, previewCost);
            return CnActionResult.Ok("запрос на ремонт корпуса отправлен: " + shipName);
        }

        private static ProjectC.Crafting.CraftingStation FindCraftStation(ulong stationNetId)
        {
            var list = InteractableManager.GetCraftingStations();
            if (list == null) return null;
            foreach (var s in list)
                if (s != null && s.NetworkObjectId == stationNetId) return s;
            return null;
        }

        // ------------------------------------------------------------------ зона обменника

        /// <summary>
        /// Свежая проверка зоны. Рынок — MarketZoneRegistry.LocalPlayerZone (ставится триггером рынка);
        /// консоль трюма — консоль, зарегистрированная в InteractableManager (регистрация идёт в OnTriggerEnter,
        /// поэтому найденная консоль и означает «игрок в её триггере»).
        /// </summary>
        public CnExchangeZone ReadZone()
        {
            var market = MarketZoneRegistry.LocalPlayerZone;
            if (market == null)
            {
                // T-MCN02 P13 (m8): poll LocalPlayerZone мог отстать — nearest-fallback как в MarketInteractor.
                var nm0 = NetworkManager.Singleton;
                var playerObj0 = nm0 != null && nm0.LocalClient != null ? nm0.LocalClient.PlayerObject : null;
                var np0 = playerObj0 != null ? playerObj0.GetComponent<ProjectC.Player.NetworkPlayer>() : null;
                if (np0 != null)
                {
                    var pos = np0.GetEffectivePosition();
                    float bestSqr = float.MaxValue;
                    foreach (var kv in MarketZoneRegistry.All)
                    {
                        var z = kv.Value;
                        if (z == null) continue;
                        float r = z.TradeRadius;
                        float dSqr = (z.transform.position - pos).sqrMagnitude;
                        if (dSqr <= r * r && dSqr < bestSqr) { bestSqr = dSqr; market = z; }
                    }
                }
            }
            if (market != null)
            {
                string marketName = string.IsNullOrWhiteSpace(market.DisplayName) ? market.LocationId : market.DisplayName;
                return new CnExchangeZone
                {
                    allowed = true,
                    isMarket = true,
                    marketLocationId = market.LocationId,
                    label = Messages.MarketPrefix + ": " + marketName
                };
            }

            var nm = NetworkManager.Singleton;
            var player = nm != null ? nm.LocalClient?.PlayerObject : null;
            if (player != null)
            {
                var console = InteractableManager.FindNearestShipCargoConsole(player.transform.position, ConsoleRange);
                var ship = console != null ? console.Ship : null;
                if (ship != null && ship.IsSpawned)
                {
                    return new CnExchangeZone
                    {
                        allowed = true,
                        isMarket = false,
                        consoleShipNetworkObjectId = ship.NetworkObjectId,
                        label = Messages.ConsolePrefix + ": " + console.DisplayName
                    };
                }
            }

            return new CnExchangeZone { allowed = false, label = Messages.Approach };
        }

        // ------------------------------------------------------------------ квесты

        /// <summary>Следить / снять. Локальное действие трекера — ровно то, что делает легаси.</summary>
        public CnActionResult ToggleQuest(string questId, string displayName)
        {
            if (string.IsNullOrEmpty(questId)) return CnActionResult.Fail(Messages.NoQuest);

            var tracker = QuestTracker.GetOrFindInstance();
            if (tracker == null)
                return CnActionResult.Fail(Loc.Get("ui.character.questtracker_unavailable", Messages.TrackerUnavailable));

            tracker.Toggle(questId);
            return CnActionResult.Ok(tracker.TrackedQuestId == questId
                ? Messages.Tracking + ": " + displayName
                : Messages.Untracked + ": " + displayName);
        }

        /// <summary>
        /// Принять квест. fromNpcId пустой — как в легаси CharacterWindow (OnAcceptQuestClicked/OnAcceptQuest):
        /// окно не знает, какой NPC предложил квест (в QuestProgressDto этого поля нет), и не придумывает его.
        /// </summary>
        public CnActionResult AcceptQuest(string questId, string displayName)
        {
            if (string.IsNullOrEmpty(questId)) return CnActionResult.Fail(Messages.NoQuest);

            var state = QuestClientState.Instance;
            if (state == null)
                return CnActionResult.Fail(Loc.Get("ui.system.queststate_unavailable", Messages.QuestUnavailable));

            state.RequestAcceptQuest(questId, string.Empty);
            return CnActionResult.Ok(Messages.AcceptSent + ": " + displayName);
        }

        /// <summary>Отказ от квеста: серверной части нет — окно только повторяет честное сообщение игры.</summary>
        public CnActionResult RejectQuest()
        {
            return CnActionResult.Fail(Loc.Get("ui.quest.reject_unavailable", Messages.RejectUnavailable));
        }

        // ------------------------------------------------------------------ контракты

        // T-MCN02 P13: игрок в кабине заспавненного корабля (пре-чек расписки, см. ReceiveCargo).
        private static bool IsPilotingShip()
        {
            var nm = NetworkManager.Singleton;
            var playerObj = nm != null && nm.LocalClient != null ? nm.LocalClient.PlayerObject : null;
            var player = playerObj != null ? playerObj.GetComponent<ProjectC.Player.NetworkPlayer>() : null;
            return player != null && player.IsInShip && player.CurrentShip != null && player.CurrentShip.IsSpawned;
        }

        public CnActionResult AcceptContract(string contractId, byte contractState)
        {
            if (string.IsNullOrEmpty(contractId)) return CnActionResult.Fail(Messages.NoContract);

            var state = ContractClientState.Instance;
            if (state == null) return CnActionResult.Fail(Messages.ContractUnavailable);
            if (contractState != (byte)ContractState.Pending)
                return CnActionResult.Fail(Loc.Get("ui.character.contract_unavailable", Messages.ContractUnavailable));

            // T-MCN02 P13: долг-гейт виден ДО отправки (сервер всё равно перепроверит и ответит
            // результатом — его покажет подписка окна на OnContractResult).
            if (state.CurrentSnapshot.HasValue && !state.CurrentSnapshot.Value.canAcceptContracts)
            {
                float debt = state.CurrentSnapshot.Value.debtAmount;
                return CnActionResult.Fail(string.Format(
                    Loc.Get("ui.market.contract_debt_block", "Приём ограничен долгом: {0:F0} CR"), debt));
            }

            state.RequestAccept(contractId);
            return CnActionResult.Ok(Messages.RequestSent);
        }

        public CnActionResult CompleteContract(string contractId, byte contractState)
        {
            if (string.IsNullOrEmpty(contractId)) return CnActionResult.Fail(Messages.NoContract);

            var state = ContractClientState.Instance;
            if (state == null) return CnActionResult.Fail(Messages.ContractUnavailable);
            if (contractState != (byte)ContractState.Active)
                return CnActionResult.Fail(Loc.Get("ui.character.contract_not_active", Messages.ContractNotActive));

            state.RequestComplete(contractId);
            return CnActionResult.Ok(Messages.RequestSent);
        }

        public CnActionResult FailContract(string contractId, byte contractState)
        {
            if (string.IsNullOrEmpty(contractId)) return CnActionResult.Fail(Messages.NoContract);

            var state = ContractClientState.Instance;
            if (state == null) return CnActionResult.Fail(Messages.ContractUnavailable);
            if (contractState != (byte)ContractState.Active)
                return CnActionResult.Fail(Loc.Get("ui.character.contract_not_active", Messages.ContractNotActive));

            state.RequestFail(contractId);
            return CnActionResult.Ok(Messages.RequestSent);
        }

        /// <summary>Получить груз по расписке — как в ContractsMarketTabController: только активный и невыданный.</summary>
        public CnActionResult ReceiveCargo(string contractId, byte contractState, bool isReceiptContract, bool receiptCargoIssued)
        {
            if (string.IsNullOrEmpty(contractId)) return CnActionResult.Fail(Messages.NoContract);

            var state = ContractClientState.Instance;
            if (state == null) return CnActionResult.Fail(Messages.ContractUnavailable);
            if (contractState != (byte)ContractState.Active || !isReceiptContract)
                return CnActionResult.Fail(Loc.Get("ui.character.contract_not_active", Messages.ContractNotActive));
            if (receiptCargoIssued) return CnActionResult.Fail(Messages.ReceiptIssued);

            // T-MCN02 P13 (blocker): без пилотирования корабля RequestReceiveCargo молча умирает
            // в ContractClientState (shipId=0). Честный Fail вместо «запрос отправлен».
            if (!IsPilotingShip())
                return CnActionResult.Fail(Loc.Get("ui.market.receipt_needs_ship", "Получить груз можно только из кабины своего корабля"));

            state.RequestReceiveCargo(contractId);
            return CnActionResult.Ok(Messages.RequestSent);
        }

        // ------------------------------------------------------------------ навыки

        /// <summary>
        /// Изучить навык. Клиентского враппера нет: единственный вход — публичный RPC
        /// <c>SkillsServer.RequestLearnSkillRpc</c> (<c>SendTo.Server</c>, <c>InvokePermission.Owner</c>), его же
        /// вызывает легаси-окно персонажа и дерево навыков. Сервер отвечает <c>SkillResultDto</c>, снапшот
        /// приходит событием <c>SkillsClientState.OnSkillsUpdated</c> — окно само не меняет состояние навыков.
        /// </summary>
        public CnActionResult LearnSkill(string skillId, string displayName)
        {
            if (string.IsNullOrEmpty(skillId)) return CnActionResult.Fail(Messages.NoSkill);

            var server = SkillsServer.Instance;
            if (server == null) return CnActionResult.Fail(Messages.SkillsServerUnavailable);

            server.RequestLearnSkillRpc(skillId);
            return CnActionResult.Ok(Messages.LearnSent + ": " + displayName);
        }

        /// <summary>Забыть навык — тот же путь, что у легаси: <c>SkillsServer.RequestForgetSkillRpc</c>.</summary>
        public CnActionResult ForgetSkill(string skillId, string displayName)
        {
            if (string.IsNullOrEmpty(skillId)) return CnActionResult.Fail(Messages.NoSkill);

            var server = SkillsServer.Instance;
            if (server == null) return CnActionResult.Fail(Messages.SkillsServerUnavailable);

            server.RequestForgetSkillRpc(skillId);
            return CnActionResult.Ok(Messages.ForgetSent + ": " + displayName);
        }

        /// <summary>
        /// Привязать навык к слоту ввода. Порядок ровно как <c>SkillTreeWindow.OnBindSlotClicked</c>: если навык
        /// уже стоит в ДРУГОМ слоте — сначала отвязать оттуда, потом привязать к выбранному. Действие локальное:
        /// биндинг живёт в <c>SkillInputService</c>, а не на сервере.
        /// </summary>
        public CnActionResult BindSkillSlot(byte slotValue, string skillId, string slotCode, string displayName)
        {
            if (string.IsNullOrEmpty(skillId)) return CnActionResult.Fail(Messages.NoSkill);

            var input = SkillInputService.Instance;
            if (input == null) return CnActionResult.Fail(Messages.SkillInputUnavailable);

            var target = (SkillInputSlot)slotValue;
            var old = FindBoundSlot(input, skillId);
            if (old.HasValue && old.Value != target) input.BindSlot(old.Value, string.Empty);

            input.BindSlot(target, skillId);
            return CnActionResult.Ok(Messages.Bound + ": " + displayName + " → " + slotCode);
        }

        /// <summary>Снять навык со слота: <c>BindSlot(slot, "")</c> — тот же приём, каким легаси освобождает слот.</summary>
        public CnActionResult UnbindSkillSlot(byte slotValue, string slotCode, string displayName)
        {
            var input = SkillInputService.Instance;
            if (input == null) return CnActionResult.Fail(Messages.SkillInputUnavailable);

            input.BindSlot((SkillInputSlot)slotValue, string.Empty);
            return CnActionResult.Ok(Messages.Unbound + ": " + displayName + " ← " + slotCode);
        }

        private static SkillInputSlot? FindBoundSlot(SkillInputService input, string skillId)
        {
            foreach (var pair in input.GetAllBindings())
                if (pair.Value == skillId) return pair.Key;
            return null;
        }

        // ------------------------------------------------------------------ багаж ↔ трюм

        /// <summary>Сколько полных упаковок есть у игрока по этому предмету (курс ищется по ItemData.itemName).</summary>
        public int PacksForStore(int inventoryItemId, int have)
        {
            var rate = FindStoreRate(inventoryItemId);
            if (rate == null || rate.Value.inventoryQty <= 0) return 0;
            return Mathf.Max(0, have) / rate.Value.inventoryQty;
        }

        /// <summary>Сколько полных упаковок лежит в трюме по этой строке груза (курс ищется по warehouseItemId).</summary>
        public int PacksForRetrieve(string cargoItemId, int have)
        {
            var rate = FindRetrieveRate(cargoItemId);
            if (rate == null || rate.Value.warehouseQty <= 0) return 0;
            return Mathf.Max(0, have) / rate.Value.warehouseQty;
        }

        /// <summary>Курс упаковки строкой для подсказки: «100 шт = 1 ящ.» либо пусто, если курса нет.</summary>
        public string StoreRateLabel(int inventoryItemId)
        {
            var rate = FindStoreRate(inventoryItemId);
            return rate == null ? string.Empty : FormatRate(rate.Value);
        }

        public string RetrieveRateLabel(string cargoItemId)
        {
            var rate = FindRetrieveRate(cargoItemId);
            return rate == null ? string.Empty : FormatRate(rate.Value);
        }

        /// <summary>
        /// Багаж → трюм. Порция кратна курсу; packs ≤ 0 означает «взять все полные упаковки».
        /// Вне зоны обменника не выполняется и возвращает «подойди к обменнику».
        /// </summary>
        public CnActionResult StoreToShip(ulong shipNetworkObjectId, int inventoryItemId, string displayName, int have, int packs)
        {
            var zone = ReadZone();
            if (!zone.allowed) return CnActionResult.Fail(zone.label);
            if (shipNetworkObjectId == 0) return CnActionResult.Fail(Messages.NoShip);

            var rateOpt = FindStoreRate(inventoryItemId);
            if (rateOpt == null) return CnActionResult.Fail(Messages.NoRate + ": " + displayName);
            var rate = rateOpt.Value;
            if (rate.inventoryQty <= 0) return CnActionResult.Fail(Messages.NoRate + ": " + displayName);

            int available = Mathf.Max(0, have) / rate.inventoryQty;
            if (available <= 0) return CnActionResult.Fail(Messages.NoPack(rate.inventoryQty, rate.warehouseQty));

            int take = Mathf.Clamp(packs <= 0 ? available : packs, 1, available) * rate.inventoryQty;

            var server = ShipCargoServer.Instance;
            if (server == null) return CnActionResult.Fail(Messages.CargoServerUnavailable);

            server.RequestStoreToCargoRpc(shipNetworkObjectId, inventoryItemId, take);
            return CnActionResult.Ok(Messages.Stored(take, (take / rate.inventoryQty) * rate.warehouseQty, displayName));
        }

        /// <summary>Трюм → багаж. Порция кратна курсу упаковки; вне зоны обменника недоступно.</summary>
        public CnActionResult RetrieveFromShip(ulong shipNetworkObjectId, string cargoItemId, string displayName, int have, int packs)
        {
            var zone = ReadZone();
            if (!zone.allowed) return CnActionResult.Fail(zone.label);
            if (shipNetworkObjectId == 0) return CnActionResult.Fail(Messages.NoShip);

            var rateOpt = FindRetrieveRate(cargoItemId);
            if (rateOpt == null) return CnActionResult.Fail(Messages.NoRate + ": " + displayName);
            var rate = rateOpt.Value;
            if (rate.warehouseQty <= 0) return CnActionResult.Fail(Messages.NoRate + ": " + displayName);

            int available = Mathf.Max(0, have) / rate.warehouseQty;
            if (available <= 0) return CnActionResult.Fail(Messages.NoPack(rate.warehouseQty, rate.inventoryQty));

            int take = Mathf.Clamp(packs <= 0 ? available : packs, 1, available) * rate.warehouseQty;

            var server = ShipCargoServer.Instance;
            if (server == null) return CnActionResult.Fail(Messages.CargoServerUnavailable);

            server.RequestRetrieveFromCargoRpc(shipNetworkObjectId, cargoItemId, take);
            return CnActionResult.Ok(Messages.Retrieved(take, (take / rate.warehouseQty) * rate.inventoryQty, displayName));
        }

        /// <summary>
        /// Выбросить предмет личного багажа на землю. Путь тот же, что у кнопки «БРОСИТЬ» легаси-окна:
        /// InventoryClientState.RequestDrop → InventoryServer.RequestDropRpc. Точка дропа — GetDropPoint()
        /// игрока (на корабле это верх корпуса, а не корень корабля — T-ITEM-VIS01).
        /// </summary>
        public CnActionResult DropToGround(int slotIndex, int quantity, string displayName)
        {
            if (slotIndex < 0) return CnActionResult.Fail(Messages.NothingToDrop);

            var state = InventoryClientState.Instance;
            if (state == null) return CnActionResult.Fail(Messages.InventoryUnavailable);
            if (InventoryServer.Instance == null) return CnActionResult.Fail(Messages.InventoryUnavailable);

            var nm = NetworkManager.Singleton;
            var playerObject = nm != null && nm.LocalClient != null ? nm.LocalClient.PlayerObject : null;
            var player = playerObject != null ? playerObject.GetComponent<NetworkPlayer>() : null;
            if (player == null) player = UnityEngine.Object.FindAnyObjectByType<NetworkPlayer>();
            if (player == null) return CnActionResult.Fail(Messages.PlayerUnavailable);

            int qty = Mathf.Max(1, quantity);
            Vector3 playerPos = player.transform.position;
            Vector3 dropPos = player.GetDropPoint();
            Vector3 rangeCheckPos = player.IsInShip ? dropPos : playerPos;

            state.RequestDrop(slotIndex, qty, dropPos, rangeCheckPos);
            return CnActionResult.Ok(Messages.Dropped(qty, displayName));
        }

        /// <summary>
        /// Надеть предмет из багажа. Клиентского враппера нет: единственный вход — публичный RPC
        /// <c>EquipmentServer.RequestEquipRpc</c> (<c>SendTo.Server</c>, <c>InvokePermission.Owner</c>),
        /// его же зовёт легаси-окно персонажа. Сервер переносит предмет из инвентаря в слот и присылает
        /// новый снапшот экипировки — окно само ничего не надевает.
        /// </summary>
        public CnActionResult EquipItem(int inventoryItemId, byte equipSlot, string displayName)
        {
            if (inventoryItemId <= 0 || equipSlot == 0) return CnActionResult.Fail(Messages.NothingToEquip);

            var server = EquipmentServer.Instance;
            if (server == null) return CnActionResult.Fail(Messages.EquipmentServerUnavailable);

            server.RequestEquipRpc(inventoryItemId, (EquipSlot)equipSlot);
            // Сервер снимает предмет с инвентаря, но присылает только снапшот экипировки. Просим свежий
            // снимок багажа следом: RPC одного клиента идут по порядку, поэтому предмет уже снят.
            InventoryClientState.Instance?.RequestRefresh();
            return CnActionResult.Ok(Messages.Equipped + ": " + displayName);
        }

        /// <summary>
        /// Надеть предмет с заменой (T-CN-EQUIP03): двойной клик в багаже или перетаскивание на занятый слот.
        /// Один серверный запрос <c>EquipmentServer.RequestEquipReplacingRpc</c>: прежний предмет возвращается
        /// в багаж, новый занимает слот. Пара Unequip+Equip здесь не годится — сервер отверг бы вторую
        /// операцию из-за лимита 5/с.
        /// </summary>
        public CnActionResult EquipItemReplacing(int inventoryItemId, byte equipSlot, string displayName)
        {
            if (inventoryItemId <= 0 || equipSlot == 0) return CnActionResult.Fail(Messages.NothingToEquip);

            var server = EquipmentServer.Instance;
            if (server == null) return CnActionResult.Fail(Messages.EquipmentServerUnavailable);

            bool occupied = IsSlotOccupied((EquipSlot)equipSlot);
            server.RequestEquipReplacingRpc(inventoryItemId, (EquipSlot)equipSlot);
            InventoryClientState.Instance?.RequestRefresh();
            return CnActionResult.Ok(occupied ? Messages.Replaced(displayName) : Messages.Equipped + ": " + displayName);
        }

        /// <summary>
        /// T-CN-UNEQUIP01: снять надетый предмет в багаж. Единственный серверный вход —
        /// <c>EquipmentServer.RequestUnequipRpc</c>: сервер очищает слот, возвращает предмет в инвентарь
        /// (AddItemDirect) и присылает снапшот экипировки. Снимок багажа запрашиваем следом, как при надевании.
        /// </summary>
        public CnActionResult UnequipItem(byte equipSlot, string displayName)
        {
            if (equipSlot == 0) return CnActionResult.Fail(Messages.NothingToUnequip);
            if (!IsSlotOccupied((EquipSlot)equipSlot)) return CnActionResult.Fail(Messages.SlotEmpty);

            var server = EquipmentServer.Instance;
            if (server == null) return CnActionResult.Fail(Messages.EquipmentServerUnavailable);

            server.RequestUnequipRpc((EquipSlot)equipSlot);
            InventoryClientState.Instance?.RequestRefresh();
            return CnActionResult.Ok(Messages.Unequipped + ": " + displayName);
        }

        private static bool IsSlotOccupied(EquipSlot slot)
        {
            var snapshot = EquipmentClientState.Instance?.CurrentSnapshot;
            if (snapshot == null) return false;
            var equip = snapshot.Value.equip;
            int index = EquipmentData.SlotToIndex(slot);
            return index >= 0 && equip.slotOccupied != null && index < equip.slotOccupied.Length &&
                   equip.slotOccupied[index] == 1;
        }

        // ------------------------------------------------------------------ курс обмена

        /// <summary>
        /// Курс для упаковки ищется по ItemData.itemName — ровно как ShipCargoConsoleWindow.RefreshInventory:
        /// id строки инвентаря и имя определения разные вещи, а курс задан именем.
        /// </summary>
        private static ExchangeRateEntry? FindStoreRate(int inventoryItemId)
        {
            var resolver = ResourceExchangeResolver.Default;
            if (resolver == null) return null;

            var inv = InventoryClientState.Instance;
            var def = inv != null ? inv.GetItemDefinition(inventoryItemId) : null;
            if (def == null || string.IsNullOrEmpty(def.itemName)) return null;

            return resolver.FindRateForItemName(def.itemName);
        }

        /// <summary>Курс для распаковки ищется по warehouseItemId строки груза — как ShipCargoConsoleWindow.RefreshCargo.</summary>
        private static ExchangeRateEntry? FindRetrieveRate(string cargoItemId)
        {
            var resolver = ResourceExchangeResolver.Default;
            if (resolver == null || string.IsNullOrEmpty(cargoItemId)) return null;
            return resolver.FindRateForWarehouseItem(cargoItemId);
        }

        private static string FormatRate(ExchangeRateEntry rate)
        {
            return rate.inventoryQty + " шт = " + rate.warehouseQty + " ящ.";
        }

        /// <summary>
        /// Подписи окна. Ключей ui.cn.* в проекте нет (04 §6, D18), поэтому тексты живут здесь одним блоком
        /// с русским фолбэком у Loc.Get: пока ключей нет — показывается понятная строка, а не id ключа.
        /// </summary>
        private static class Messages
        {
            public const string Approach = "подойди к обменнику";
            public const string MarketPrefix = "рынок";
            public const string ConsolePrefix = "консоль трюма";

            public const string NoQuest = "квест не выбран";
            public const string NoContract = "контракт не выбран";
            public const string NoShip = "нет корабля";
            public const string NoSkill = "навык не выбран";
            public const string LearnSent = "запрос на изучение отправлен";
            public const string ForgetSent = "запрос на забывание отправлен";
            public const string Bound = "навык назначен";
            public const string Unbound = "навык снят со слота";
            public const string NoRate = "курс обмена не найден";
            public const string RequestSent = "запрос отправлен";
            public const string Tracking = "слежу";
            public const string Untracked = "слежение снято";
            public const string AcceptSent = "запрос на принятие отправлен";
            public const string ReceiptIssued = "груз по расписке уже выдан";
            public const string NothingToDrop = "нечего выбрасывать";
            public const string NothingToEquip = "нечего надеть";
            public const string NothingToUnequip = "нечего снять";
            public const string SlotEmpty = "слот пуст";
            public const string Equipped = "надето";
            public const string Unequipped = "снято";

            public static string Replaced(string displayName) => "заменено: надето " + displayName + ", прежний — в багаж";

            public const string TrackerUnavailable = "трекер квестов недоступен";
            public const string QuestUnavailable = "состояние квестов недоступно";
            public const string ContractUnavailable = "контракт недоступен";
            public const string ContractNotActive = "контракт не активен";
            public const string CargoServerUnavailable = "сервер груза недоступен";
            public const string SkillsServerUnavailable = "сервер навыков недоступен";
            public const string SkillInputUnavailable = "служба ввода навыков недоступна";
            public const string RejectUnavailable = "отказ от квеста пока не реализован (ждёт серверную часть)";
            public const string InventoryUnavailable = "инвентарь недоступен";
            public const string EquipmentServerUnavailable = "сервер экипировки недоступен";
            public const string PlayerUnavailable = "игрок не найден";

            public static string NoPack(int need, int gives)
            {
                return "нет полной упаковки (курс: " + need + " шт = " + gives + " ящ.)";
            }

            public static string Stored(int items, int boxes, string displayName)
            {
                return "упаковано " + items + " × " + displayName + " → " + boxes + " ящ. в трюм";
            }

            public static string Retrieved(int boxes, int items, string displayName)
            {
                return "распаковано " + boxes + " ящ. " + displayName + " → " + items + " шт. в багаж";
            }

            public static string Dropped(int quantity, string displayName)
            {
                return "выброшено на землю: " + quantity + " × " + displayName;
            }
        }
    }
}
