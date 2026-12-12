# 02 — Карта точек входа: маркет, контракты, NPC-торговец

> Исторический снимок на момент аудита T-MCN01 (до P2): потеря зоны в OpenMarket и отсутствие CN-вызывающих `RequestList` с тех пор исправлены (T-MCN01 P2/P3, T-MCN02 P13). Актуальное состояние — README.md.

Вывод аудита: в проекте **три** клиентских торговых поверхности и **пять** внешних точек входа в них. Отдельного окна контрактов нет — контракты живут вкладкой зона-маркета и секцией Журнала CN.

## Поверхности

| # | Поверхность | Где живёт | Как открывается |
|---|---|---|---|
| A | **Зона-рынок** `MarketWindow` (табы Рынок/Склад/Контракты/Обменник) | `MarketWindowHost` в Bootstrap `[MarketWindow]`, PanelSettings sorting 0 | E в зоне; действие диалога OpenMarket |
| B | **NPC-торговец** `merchant-panel` в `DialogWindow` | тот же UIDocument диалога | шаг диалога `hasMerchant` у NPC с `IsMerchant` |
| C | **Консоль трюма** `ShipCargoConsoleWindow` (обмен инвентарь↔трюм, T-CARGO-UI-02) | Bootstrap `[ShipCargoConsoleWindow]` | F у грузовой консоли корабля |

Поверхность C — соседняя (трейд зона-консоли уже учитывает `CnActions.ReadZone`), в этом тикете не переделывается; зафиксирована для полноты карты.

## Точки входа в зону-рынок (A)

| # | Триггер | Место | Что передаётся |
|---|---|---|---|
| 1 | **E пешком в зоне рынка** (основной) | `NetworkPlayer.cs:1431-1457` приоритет E: MetaRequirement → Repair → NPC → сундук → **рынок** → `MarketInteractor.TryOpenMarket()` | ничего (зона берётся из `MarketZoneRegistry.LocalPlayerZone`, при stale — nearest в радиусе, `MarketInteractor.cs:27-45`) |
| 2 | **Действие диалога OpenMarket=40** | сервер `QuestServer.FireDialogAction` (`QuestServer.cs:1914-1919`, зона в `action.stringParam`) → `DialogWindow.HandleActionResultReceived` (`DialogWindow.cs:597-602`): `Close()` диалога + `TryOpenMarket()` | ⚠️ зона из action **теряется** (`resultData` игнорируется) — открывается локальная зона; диалог закрывается до проверки, нашлась ли зона; возможен повторный `Show()` диалога следом за market-открытием (результат шлётся до перехода ноды). Чинится в P2: `TryOpenMarket(preferredLocationId)`, закрывать диалог только при успехе |
| 3 | **CN → маркет** | ❌ отсутствует (предмет P2/P4: `CnActions.OpenMarket` по образцу `OpenCraftingStation`) | — |

`TryOpenMarket` (`MarketInteractor.cs:25-71`): подписка на снимок маркета зоны + `ContractClientState.RequestList(зона)` (иначе вкладка контрактов пуста), затем `MarketWindow.Instance.Show()`. Мёртвые публичные швы без вызывающих: `MarketWindowHost.Toggle()`, `MarketInteractor.AutoSubscribeIfInZone()`.

Автоподписка без окна: сервер шлёт снимки подписчикам зоны; клиент держит последний снимок в `MarketClientState.CurrentSnapshot` — CN-секция читает его без открытия окна (P3).

## Точки входа в NPC-торговца (B)

Один серверный тракт диалога (см. `Dialog-window-CN/02`): E у NPC / рация → `RequestTalkToNpc` → `DialogStepDto(hasMerchant)` → `DialogWindow.PresentServices` (`DialogWindow.cs:537-557`) → при отсутствии снимка `QuestClientState.RequestMerchantShop(npcId)` → сервер `BuildMerchantShopSnapshot` (цены под standing игрока, `TruncateShopItemsForRpc`) → `ReceiveMerchantShopSnapshotTargetRpc` → `RefreshMerchantUI`.

Нюансы:
- Снимок показывается со **следующего кадра** после шага (`_serviceDisplayFrame`, чтобы успели приехать снимки услуг).
- Если у NPC и магазин, и кузница — переключатель Both/Shop/Smith (`UpdateServicePanelsLayout` :1243); контекстная рамка T-DCN01 при обоих прячется.
- После закрытия диалога снимок остаётся в `QuestClientState.CurrentMerchantShop` — CN-секция «Рынок» показывает его как «последний торговец» (P4), честно помечая, что это снимок последнего разговора.
- Покупка/продажа — только внутри диалога (Rpc в `QuestServer`); из CN прямого трейда с NPC нет и не планируется (диплинк «Говорить» + магазин в диалоге).

## Контракты: входы и выходы

| Направление | Место | Что |
|---|---|---|
| Вкладка в маркете | `ContractsMarketTabController` | список: активные + Pending **этой** зоны (`fromLocationId == зона`); действия ВЗЯТЬ/ПОЛУЧИТЬ ГРУЗ/СДАТЬ/ПРОВАЛИТЬ → `ContractClientState.Request*`; после каждого результата — свежий `RequestList` + реподписка рынка |
| Журнал CN | `CnQuestsPanel` режим контрактов | те же действия через `CnActions` без открытия окна; ВЗЯТЬ доступно только в рынке отправления |
| Главная CN | `CnMainView.ContractLine` | линия с шагами и кнопкой текущего действия |
| Календарь CN | `CnCalendarPanel` | дедлайны активных |
| Legacy-таб P | `CharacterWindow/ContractsTab.cs` | только Active, без ReceiveCargo; ⚠️ баг индекса при фильтре и таймер-заглушка `:0` — минимальный фикс индекса в P5, таб больше не развивается (CN его перекрывает) |

Сервер: доска генерируется на локацию (`ContractWorld.GenerateContractsForLocation`: по одному publishable-контракту каждого типа, item случайный, qty 2–7); гейты приёма — только долг < Restricted и активных < 3 (`MaxActiveContractsPerPlayer`). Подписка на список — pull: `ContractClientState.RequestList(locationId)`; пушит сервер снимок+результаты.

## Серверные тракты (кратко)

```
Зона:  MarketServer.SubscribeMarketRpc → SendSnapshotToClient (items/warehouse/cargo кораблей/кредиты)
       тики рынка обновляют снапшот подписчикам; сделки — RequestBuy/Sell/Load/Unload/SetSelectedShipRpc
Контракты: ContractServer.RequestListRpc → ContractWorld.BuildSnapshot
       RequestAccept/ReceiveCargo/Complete/FailRpc → ContractResultDto владельцу
NPC:   QuestServer.RequestMerchantShopRpc → BuildMerchantShopSnapshot → ReceiveMerchantShopSnapshotTargetRpc
       покупка/продажа — MerchantBuy/SellRpc (валидация дистанции, цен под standing — на сервере)
```

Клиентских NetworkVariable по этим системам нет — всё push-Rpc в `*ClientState`-синглтоны (`MarketClientState`, `ContractClientState`, `QuestClientState.CurrentMerchantShop`, `ReputationClientState`, `NpcAttitudeClientState`).

## Что отсутствует (цели диплинков P2)

1. CN → маркет с фокусом (товар/контракт/вкладка) — нет публичного `OpenAt`.
2. Маркет → CN с фокусом (выбранный товар → поиск в CN-секции «Рынок»; выбранный контракт → Журнал `c:{id}`).
3. Метка на карте к зоне рынка из CN.
4. Журнал → маркет на карточке контракта («открыть в рынке» честно отказывает вне рынка отправления).
