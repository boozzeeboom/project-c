# 01 — Текущее состояние: маркет/контракты и Cloud Navigator

Статус: снимок ДО интеграции T-MCN01 (фазы P1–P6 плана 04 устраняют конфликты §4 и дыры данных §5; актуальное состояние после реализации — README.md).
Метод: чтение `.cs/.uxml/.uss/.unity/.asset` текстом по репозиторию + три ресёрча субагентами. Unity/Play Mode не запускался.
Тикет: **T-MCN01** (Market × Cloud Navigator).

## 1. ДВА разных торговых контура — не путать

| Контур | Окно | Данные | Standing/фракция |
|---|---|---|---|
| **Зона-рынок** (Trade) | `MarketWindow` (`MarketWindowHost` + 3 таба) | `MarketSnapshotDto` + `ContractSnapshotDto`, симуляция цен/стока, склад, трюм кораблей | **нет** — ни owner-фракции, ни скидки от репутации |
| **NPC-торговец** (Quests) | правый блок `merchant-panel` внутри `DialogWindow` | `MerchantShopSnapshotDto` (сервер собирает цены под игрока) | **да** — полная петля: тир, скидка/наценка, бойкот, прирост репутации от покупок |

Ценовая модель зоны: `PriceFormula` (base×(1+demand−supply)×event, кламп [floor..ceiling]×base) × комиссии конфига × соц. навыки × bulk-скидка ≥10 шт — считается на сервере в момент сделки; в снапшоте едет «сырая» `currentPrice`. Репутация за сделки на зоне **не начисляется** (в `Trade/Core|Network` нет обращений к `QuestWorld`).

## 2. Зона-рынок: окно и контроллеры

- Код: `Assets/_Project/Trade/Scripts/Client/` — `MarketWindow.cs` (31 стр., facade-синглтон), `MarketWindowHost.cs` (393 стр., жизненный цикл/шапка/вкладки/видимость), `MarketTabController.cs` (рынок+склад/трюм), `ContractsMarketTabController.cs` (409 стр., контракты), `ExchangeTabController.cs` (обменник пикаблы↔ящики).
- Ассеты: `Assets/_Project/Trade/Resources/UI/MarketWindow.uxml` (125 стр.), `MarketWindow.uss` (641 стр.), `MarketPanelSettings.asset` (sortingOrder **0**).
- Размещение: scene-placed GO **`[MarketWindow]`** в `BootstrapScene.unity:7815` (+ `[MarketClientState]` :10077). DDOL — только клиент-стейт; окно живёт в Bootstrap.
- Вкладки (`SwitchTab`): `market | warehouse | contracts | exchange`; кнопки accept/receive/complete/fail общие для всех вкладок, видимостью рулит контрактный контроллер.
- `Show()` подписывает на снимок рынка (если ещё нет — «Загрузка…»), запрашивает инвентарь+рынок+обменник; `Hide()` прячет корень и лочит курсор, если сеть слушает.
- **В стек `UIManager` окно НЕ зарегистрировано**: Esc поллит сам в `Update()` (`MarketWindowHost.cs:107-116`), курсор лочится сам в `SetVisible`. UIManager знает о нём только хардкод-веткой `IsAnyExternalWindowOpen()` (`UIManager.cs:258-266`).
- Inline-fallback стили `ApplyInlineFallbackStyles` (`MarketWindowHost.cs:322-352`) дублируют USS палитры захардкоженными цветами. ⚠️ USS окна в рантайме применяется ненадёжно — поэтому инлайн-стили в коде (qty-row и др., см. `docs/Markets/QTY_ROW_REFACTOR.md`): перекраска P6 обязана уважать инлайн-переопределения, а не только USS.
- Корзины/подтверждения нет: каждая кнопка сразу шлёт RPC, фидбек — только `message-label`.

## 3. NPC-торговец в диалоге (уже интегрирован T-DCN01, не переделываем)

- Правый блок того же UIDocument диалога: `DialogWindow.cs` merchant-логика (~330 строк: `PresentServices` :537, `RefreshMerchantUI` :1315, `RebuildMerchantItemsList` :1380-, ряды buy/sell, detail, qty). Включение — флагами `DialogStepDto.hasMerchant` ← `NpcDefinition.IsMerchant`; снимок запрашивается `QuestClientState.RequestMerchantShop(npcId)`.
- Снимок богат: `npcAttitudeExact`, `factionReputationExact`, `standingScore`, `standingTier`, `discountPercent`, `isTradeRefused+reason`, `factionDisplayName`, позиции с `isUnlocked/lockedReason` (гейты по отношению/реп/квесту — `QuestWorld.CheckMerchantEntryUnlocked`).
- Остаток после закрытия диалога: снимок **удерживается** в `QuestClientState.CurrentMerchantShop` (не очищается) — это готовый источник для CN-секции «Рынок» (блок последнего торговца), без новых RPC.
- Overflow-защита RPC есть только здесь: `TruncateShopItemsForRpc` (бюджет 44 000 байт, ≤600 позиций, `QuestWorld.cs:579-603`) — фикс T-DCN01 P6.

## 4. Подтверждённые конфликты сосуществования с CN (главный предмет P1)

1. **CN и маркет могут быть открыты одновременно** — запретов нет ни в одну сторону. CN рисуется поверх (PanelSettings 200 > 0); маркет остаётся `IsVisible` невидимым под вуалью.
2. **Esc при обоих открытых может закрыть оба в том же кадре** (UIManager закрывает CN из стека, собственный Esc-поллинг маркета прячет маркет) — вместо «только верхнее окно».
3. **Курсор**: закрытие любого окна лочит курсор, не зная о втором открытом окне (маркет знает только про слушающую сеть).
4. Маркет не в стеке `UIManager` (CN=60, Dialog=70, EscMenu=100) — Esc-роутинг/приоритеты идут хардкодом.

## 5. Что уже есть в CN по контрактам (повторяться не нужно)

- `CnDataFeed.ReadContracts()` каждый тик (дёшево: reference-equality кэш массивов) → `CnContractRow[] contracts` + `canAcceptContracts`/долг/тик из `ContractSnapshotDto`.
- Панель **Журнал**: режим контрактов (`CnQuestsPanel` ModeContracts, фильтр ПРИНЯТЫЕ/ДОСТУПНЫЕ), карточка контракта (маршрут/груз/награда/расписка/таймер), действия ВЗЯТЬ/ПОЛУЧИТЬ ГРУЗ/СДАТЬ/ПРОВАЛИТЬ только через `CnActions` (честные Fail: нет контракта неактивен/недоступен; ВЗЯТЬ глушится вне рынка отправления с подсказкой).
- **Главная линия** контракта (`CnMainView.ContractLine`): шаги Контракт→Груз→Доставка→Сдача, доступные контракты — только в своём рынке (`CanAcceptHere`).
- **Календарь**: сроки активных контрактов в игровых днях.
- `CnActions.ReadZone()` — свежая проверка зоны (рынок `MarketZoneRegistry.LocalPlayerZone` / консоль трюма) поллингом 0.2 с; используется обменником в Багаже.
- Кредиты в CN берутся только из снимка маркета (`CnDataFeed.cs:711-719`) — без подписки на зону `hasCredits=false`.
- ⚠️ Дыра свежести: **CN нигде не зовёт `RequestList`** — контракты в Журнале читаются из последнего снимка, который могли запросить только маркет/CharacterWindow или запушить после сделки. Секция «Рынок»/Журнал обязаны сами запрашивать список своей зоны при открытии (P3/P4).
- Третий UI контрактов — legacy-таб в `CharacterWindow` (P): только Active, нет ReceiveCargo, баг индекса при фильтре (действие может уйти не тому контракту), таймер-заглушка. CN при показе прячет CharacterWindow, поэтому таб не развивается; баг индекса чинится минимально в P5.

## 6. Дырки интеграции (предмет P2–P5)

1. **Нет CN-секции «Рынок»**: ни цен зоны без открытия окна, ни «у меня на складе», ни бейджа «груз нужен контракту», ни последнего NPC-торговца со standing.
2. **Нет диплинка CN→маркет**: из Журнала контракт нельзя открыть в окне маркета (только действия в CN); из секции крафта есть лишь текстовая подсказка «Рынок Примума (Обмен)».
3. **Нет диплинка маркет→CN**: кнопка «В навигаторе», фокус на выбранный товар/контракт.
4. **Нет фокуса в окне маркета**: публичного `OpenAt(tab, focus)` нет; строка ни по `itemId`, ни по `contractId` извне не выбирается (контроллеры держат `_selectedMarketItem`/`_selectedContractItem` приватно, выбор — только кликом).
5. **Нет метки на карте к рынку** из CN (у крафта есть: `MarkCraftingStation` → `ChartMarkManager.AddMark` + `FocusWorld`).

## 7. Дырки данных (НЕ UI — фиксируем, чинить в этом тикете НЕ обещаем)

- У зона-маркета и контрактов **нет owner/giver-фракции и required standing** ни в конфигах (`MarketConfig`, `ContractData`), ни в DTO. «Рынок фракции X, ваш standing Y» для зоны неоткуда взять без расширения серверных моделей — UI их не выдумывает.
- Два несовместимых enum фракций: гильдийный `FactionId/FactionDefinition(wireId)` vs торговый `ProjectC.Trade.Faction`; `factionRestriction` в `MarketItemConfig` нигде не enforced (снапшот шлёт все товары, отказ — только по `TradeResultDto`).
- `npReputation` при генерации контрактов всегда `0f` → репутационный бонус награды мёртв; завершение контракта репутацию не начисляет.
- `ContractMetaBridge` помечает флаги `contractsAccepted/Completed` в квестах, но потребителя нет (ни objective-, ни prerequisite-типа) — квест «выполни контракт» не авторится.
- RPC 64 КБ: защита от overflow есть только у NPC-магазина; `MarketSnapshotDto` (товары+склад+груз всех кораблей зоны) шлётся полным, delta-синка нет (`marketVersion` в DTO есть, сервер его не использует для дельт).
- `ContractDto` без `distanceKm`; `contractId` содержит случайный хвост — доска Pending генерится заново, стабильной ссылки на оффер нет.

## Инвентарь ключевых файлов

| Назначение | Путь |
|---|---|
| Зона-рынок хост/окно | `Assets/_Project/Trade/Scripts/Client/MarketWindowHost.cs`, `MarketWindow.cs` |
| Табы маркет/контракты/обменник | `…/Client/MarketTabController.cs`, `ContractsMarketTabController.cs`, `ExchangeTabController.cs` |
| Вход E в зоне | `…/Client/MarketInteractor.cs`; приоритет E — `NetworkPlayer.cs:1431-1457` |
| Клиент-проекции | `…/Client/MarketClientState.cs`, `ContractClientState.cs` |
| Сервер | `…/Network/MarketServer.cs`, `ContractServer.cs`, `MarketZone.cs` |
| NPC-торговец | `Assets/_Project/Quests/UI/DialogWindow.cs` (merchant-блок), DTO `Quests/Dto/MerchantDtos.cs` |
| CN контракты | `CnDataFeed.cs` (ReadContracts), `CnQuestsPanel.cs`, `CnMainView.cs`, `CnActions.cs` |
| Сцена | `BootstrapScene.unity` (`[MarketWindow]` :7815, `[MarketClientState]` :10077) |
