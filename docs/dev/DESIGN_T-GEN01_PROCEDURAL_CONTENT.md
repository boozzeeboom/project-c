# T-GEN01 — процедурный контент: первичный драфт

> **Дата:** 2026-12-01, обновлено 2026-12-03 · **Тикет:** T-GEN01 (предлагается, в трекере не заведён) · **Статус:** DRAFT · кода нет

## 1. Зачем

Разнообразить действия игрока, не наращивая авторский контент вручную: мир должен каждый игровой день давать новые поводы летать — работа, дефицит, событие, опасность, — а не только «взять стандартный контракт».

Ограничение Stage 2.5: построен один город PRIMUM и 5 ферм. Полная процедурная геометрия мира сейчас дороже и рискованнее, чем процедурное **состояние** поверх уже существующего контента.

## 2. Инвентаризация (проверено по коду и ассетам)

| Система | Что уже есть | Чего не хватает | Где смотреть |
|---|---|---|---|
| Экономика | ~22 зоны рынка; 12 включённых локаций; ~110 товаров на ферме; динамические цена/спрос/предложение, комиссии, декей, реген | события рынка почти не используются (одно дефолтное), нет общего директора | `Assets/_Project/Trade/Scripts/Network/MarketZone.cs`, `Trade/Data/Markets/MarketConfig_Primium_farm_*.asset`, `Trade/Scripts/Core/MarketEvent.cs` |
| Контракты | 3 типа (Standard / Urgent / Receipt); на доску — 1 случайный товар, qty 2–7, 3 оффера; таймеры, долг, receipt-cargo, сейв | нет весов по дефициту, multi-leg, типов работ; доска статична по смыслу | `Trade/Scripts/Core/ContractWorld.cs:438-483`, `Trade/Scripts/ContractData.cs`, `Trade/Resources/ContractCatalog.asset` |
| Фермы | 5 корней на навмешах, 76 NPC, свой маркет у каждой, дистанции 1–9 км; контракты уже могут лететь на фермы | нет производства, урожая, заказов, сезонности | `WorldScene_0_0/WorldRoot_0_0/Primum_farms`, `PrimumNpcCrowdDirector`, `ContractCatalog.asset:24-35` |
| NPC | 80 именных торговцев, городская толпа, социальный мозг (патруль, бегство, обиды, укрытия, сдача), idle-активности | NPC — декорации и торговцы, но не источники работы и событий | `Assets/_Project/Scripts/AI/NpcSocialBrain.cs`, `NpcIdleActivity.cs` |
| Квесты | 6 ассетов; objective-типы включают `WaitForEvent` и `EventDriven`; шина `WorldEventBus` | мало контента; генерации квестов нет | `Assets/_Project/Quests/Quests/QuestObjective.cs:15`, `Assets/_Project/Core/WorldEvent.cs` |
| Предметы | детерминированный генератор вариаций T-VAR01 (seed, SplitMix64) | задействован только кузнецом, не в луте/стоке/контрактах | `Assets/_Project/Items/Variation/`, `Quests/Core/QuestWorld.cs:1163` |
| Время и погода | серверный календарь, температура, ветер, шторма | не влияет на экономику, контракты и доступность маршрутов | `Assets/_Project/Scripts/Core/ServerWeatherController.cs`, `Scripts/World/Clouds/StormCellDirector.cs` |
| Крафт | 3 рецепта, станции, прогресс | нет заказов на крафт | `Assets/_Project/Resources/Crafting/Recipes/` |

Вывод: «кирпичей» много, а **циклов мало**. Доска контрактов, рынок, фермы, NPC и календарь существуют по отдельности; процедурный слой должен связать их в замкнутый контур.

## 3. Принципы

1. Сервер — истина, клиент только отображает; никакой генерации на клиенте.
2. Сначала генерируем **состояние и выбор**, а не геометрию.
3. Seed + дельты в сейве: результат воспроизводим, сейв хранит только отличия от базы.
4. Floating Origin: контент под корнями `WorldScene_*` или FO-участник; якоря через `NavMesh.SamplePosition`; без кэшей мировых координат.
5. Бюджет: ленивая активация по зоне/радиусу, пулы, LOD; не спавнить на весь мир сразу.
6. Видимость: у каждого события есть канал — баннер, доска, барк, цена, изменение маршрута.
7. Не добавлять runtime-спавн `NetworkObject`, пока не назначен `NetworkPrefabsList` (известный блокер динамического спавна).

## 4. Кандидаты

### A. World Event Director (T-GEN02, объём S/M)

#### A.1. Что это

Серверный «рассказчик»: на старте игрового дня (и по редким экстренным проверкам) выбирает события по весам и условиям, держит их состояние, применяет эффекты к рынкам, контрактам и квестам, и транслирует игроку видимый канал.

Границы MVP:

- не генерирует геометрию и не создаёт `NetworkObject`;
- работает только с уже загруженными рынками, сценами и NPC;
- каждое событие обязано быть видно игроку — баннер, доска, метка на карте, цена или квест.

Почему первым: использует уже существующие `TradeWorld`, `MarketEvent`, `WorldEventBus`, календарь и погоду; не требует нового арта; даёт ежедневную вариативность на единицу работы.

#### A.2. Опора в коде (что реально есть)

| Система | Что даёт | Ограничение |
|---|---|---|
| `ServerWeatherController` | `TimeOfDay`, `Temperature`, `CurrentDay/Weekday/Month/Year`, публикация `GameDayChangedEvent`, `SetWind`/`TransitionWind` | нет серверного состояния шторма и «закрытых маршрутов» |
| `MarketTimeService` | серверный тик рынка (база 5 мин), `onMarketTick`, множитель | тик слишком редкий для UI-отсчёта события |
| `TradeWorld` | `Markets` (IReadOnly), `MarketState.Items`, `MarketItemState.eventMultiplier`, `SaveAll` | `eventMultiplier` уже есть в формуле цены, но никто его не выставляет |
| `PriceFormula.CalculatePrice` | цена = base × (1 + demand − supply) × `eventMultiplier`, клампы 0.5…2.0 | demand/supply тоже клампятся 0…1.5 |
| `MarketEvent` | готовая POCO-модель события, сохранение runtime-полей в `MarketSaveData` | применяет эффект умножением demand/supply и делит при снятии — дрейф при клампах и стекинге |
| `ContractWorld.GenerateContractsForLocation` | генерация офферов, сохранение активных при регенерации | берёт 1 случайный товар, 1 случайную локацию; доска обновляется только когда пуста |
| `ContractServer` | валидация зоны, accept/complete/fail, публикация `ContractCompletedEvent` | нет проверки «локация закрыта событием» |
| `QuestServer` + `WorldEventBus` | `CustomEvent` по игроку, `MarkEventOccurred`, EventDriven-квесты | глобальное событие нужно публиковать каждому клиенту отдельно |
| `DayNightController` | фазы и визуал дня на клиенте | это клиентская визуализация, не источник истины |
| `ChartMarkManager` | метки на карте, `ChartMarkType.Danger`, `ApplyRebaseTranslation`, `RemoveMark(int)` | метки бессрочные, нет TTL; удаление по id есть |
| `QuestToast` | UI Toolkit-тост: очередь, локализация, bottom-center | 2.5 с, не подходит для «живого» баннера события |
| `PortDispatcher` | PA-линии в порту | линии заранее записаны, нет выбора по событию |
| `DeterministicRandom` (`Items/Variation/Core/VariationRandom.cs`) | публичный SplitMix64 | лежит в подсистеме предметов; для событий лучше не тянуть зависимость, а продублировать 30 строк |
| `MarketSaveData` | уже хранит runtime-поля событий, schemaVersion | `startTimeUnscaled` не переживает перезапуск процесса |

#### A.3. Модель данных

Новый код — `Assets/_Project/Scripts/World/Events/` (namespace `ProjectC.World.Events`), данные — `Assets/_Project/Data/WorldEvents/`.

`WorldEventDefinition : ScriptableObject`

| Группа | Поля | Смысл |
|---|---|---|
| Identity | `eventId`, `titleKey`, `descriptionKey`, `icon`, `category`, `severity` | стабильный id в snake_case; ключи локализации `worldEvent.<id>.title` / `.desc`; категории Economy / Weather / Politics / Combat |
| Timing | `durationSeconds`, `cooldownSeconds`, `weight`, `maxPerDay`, `oneShot` | длительность в реальных секундах; при игровом дне = 1 реальному часу 30 мин = полдня |
| Window | `minDay`, `maxDay`, `allowedWeekdays`, `allowedPhases`, `allowedMonths` | окно применимости; пустые списки = без ограничения |
| Trigger | `trigger` = Daily / Emergency / Manual, `emergencyWeight` | Daily — на `GameDayChangedEvent`; Emergency — по таймеру директора |
| Conditions | `WorldEventCondition[]` | все условия должны выполниться (AND); внутри условия — свой comparer |
| Effects | `WorldEventEffect[]` | что именно меняется; пустой список = событие-заглушка, запрещён валидацией |

`WorldEventCatalog : ScriptableObject` — `definitions[]`, `maxActiveGlobal` (по умолчанию 2), `maxActivePerCategory` (1), `emergencyCheckSeconds` (60), `dailyEventBudget` (0–2). Валидация: уникальные `eventId`, непустые ключи, хотя бы один эффект, корректные ссылки на локации/теги.

`WorldEventState` (POCO, не SO):

- `eventId`, `phase` (Idle / Active / Cooldown / Done), `seedRoll`;
- `startedAtUtcTicks`, `endsAtUtcTicks`, `lastEndedAtUtcTicks`, `lastFiredDayKey`;
- `appliedChartMarkId`, `appliedEffectMask` — чтобы снять эффекты ровно один раз.

Сохранение — расширение `MarketSaveData` (schema 1 → 2): `worldEventSeed`, `lastRolledDayKey`, `worldEvents[]` с entry-полями `eventId`, `phase`, `startedAtUtcTicks`, `endsAtUtcTicks`, `lastEndedAtUtcTicks`, `lastFiredDayKey`, `seedRoll`, `appliedChartMarkId`. Время — UTC ticks, не `Time.realtimeSinceStartup`.

#### A.4. Планировщик (seed + расписание)

1. При первом запуске без сейва: `worldEventSeed = hash(UTC date, machine id)` и сразу сохранить; дальше seed фиксирован.
2. `DayKey = hash(worldEventSeed, year, month, day)`; из него — `DeterministicRandom` для ролла дня. Один и тот же день при том же seed даёт тот же набор событий.
3. На `GameDayChangedEvent` (сервер уже публикует): закрыть истёкшие, сбросить дневные счётчики, бросить 0…`dailyEventBudget` событий по весам с учётом условий.
4. На старте сервера: загрузить состояние, **не проигрывать пропущенные дни**, один раз докатить текущий день, если `lastRolledDayKey` не совпадает.
5. Emergency-проверка раз в 60 с: только `trigger=Emergency`, низкий шанс, свой кулдаун; удобно для шторма и пиратов.
6. Активация: повторная проверка условий; если не прошли — отложить на 5 минут, не жечь полный кулдаун.
7. Завершение: по `endsAtUtcTicks`. На загрузке, если время уже прошло, — завершить и снять эффекты, не показывая баннер.
8. Состояния: `Idle → Active → Cooldown → Idle`; `oneShot` → `Done` навсегда.

Тик директора — собственный `Update` с аккумулятором 1 с, без зависимости от 5-минутного тика рынка. Рынок обновляется только в момент старта/конца события, не каждый тик.

#### A.5. Условия

| Тип | Источник | Замечание |
|---|---|---|
| `DayPhase` | `ServerWeatherController.TimeOfDay` + `DayNightProfile.GetPhaseForHour` | для сервера использовать час, не клиентский `DayNightController` |
| `Weekday`, `Month`, `DayRange` | `ServerWeatherController.CurrentWeekday/CurrentMonth/CurrentDay` | поддерживает «ярмарка по выходным» |
| `TemperatureMin/Max` | `ServerWeatherController.Temperature` | уже учитывает сезон и суточный ход |
| `MarketDeficit` / `MarketSurplus` | `MarketState.Items[item].availableStock / config.initialStock` | `initialStock` есть в `MarketItemConfig`; ratio 0…1 |
| `RecentTrades` | новые счётчики в `TradeWorld` | «действия игроков»: сколько купили/продали за окно |
| `RecentContracts` | новые счётчики в `ContractWorld` | принято/завершено/провалено за окно |
| `ActiveEvent` / `NotActiveEvent` | состояние директора | не ставить два взаимоисключающих события |
| `RandomChance` | `DeterministicRandom` | только для Emergency |
| `PlayerOnlineNear` | позиции игроков | опционально; по умолчанию не использовать, чтобы события были глобальными |

Репутация: `QuestWorld.GetReputation(clientId, faction)` есть, но она **per-player**. Для MVP не делать событие, зависящее от репутации одного игрока: в мультиплеере это недетерминированно. Вариант позже — «репутация любого игрока в зоне» или «средняя по подключённым».

«Действия игроков» требуют новых счётчиков. Минимальный набор:

- `TradeWorld.TryBuyCore` / `TrySellCore` после успеха: `(locationId, itemId, qty, credits, utc)` в кольцевой буфер на 24 игровых часа;
- `ContractWorld.TryAccept/TryComplete/TryFail`: `(locationId, itemId, outcome, utc)`;
- подписка директора на `EntityKilledEvent` из `WorldEventBus` для «пиратской активности».

Счётчики можно держать в памяти и сбрасывать на старте сервера (MVP). Если нужен перезапуск без потери давления — сохранять агрегаты раз в игровой час.

#### A.6. Эффекты

| Эффект | Точка реализации | MVP | Комментарий |
|---|---|---|---|
| `MarketPriceMultiplier` | `TradeWorld` + `MarketItemState.eventMultiplier` | да | пересчитать `eventMultiplier = произведение активных множителей`, вызвать `RecalculatePrice`, `version++`, пометить рынок грязным |
| `TradeBlocked` | `TradeWorld.TryBuyCore` / `TrySellCore` | да | runtime-флаг по `locationId` и стороне (Buy/Sell/Both); не менять `MarketConfig.tradeMode` |
| `ContractBias` | `ContractWorld.GenerateContractsForLocation` | да | вес товара/направления = база + сумма bias'ов по тегам и локациям |
| `ContractRegenerate` | `ContractWorld.GenerateContractsForLocation` | да | вызвать принудительно, но не чаще 1 раза в 30 с на локацию; активные контракты сохраняются |
| `QuestEvent` | `WorldEventBus` | да | на каждого подключённого игрока: `world_event:<id>`, `world_event:<id>:started`, `world_event:<id>:ended` |
| `ChartMark` | `ChartMarkManager` на клиенте | да | `Danger` в точке локации/дороги; хранить id и снимать по концу события |
| `WindModifier` | `ServerWeatherController.TransitionWind` | опционально | влияет на полёт, но визуальный шторм не синхронизирован |
| `Bark` / `PA` | `CrowdBarkEmitter` / `PortDispatcher` | позже | нужны записанные линии и клиентский event state |
| `SpawnGroup` | `NpcSpawner` / `NpcShipServer` | нет | блокер `NetworkPrefabsList`; не тащить в MVP |

Важно: **не расширять `MarketEvent.ApplyToMarket`**. Он умножает `demandFactor`/`supplyFactor`, клампы 0…1.5 теряют информацию, а `RemoveFromMarket` делит — при двух событиях и клампе цены «уезжают». `eventMultiplier` уже в формуле, клампится 0.5…2.0 и идеально подходит для стека: `eventMultiplier = ∏(active)`. Легаси-событие `mesium_rush_001` можно оставить как есть или позже перевести в `WorldEventDefinition`.

#### A.7. Каналы до игрока

1. **DTO**: `WorldEventSnapshotDto` (`INetworkSerializable`) — `revision`, `serverNowSeconds`, `WorldEventEntryDto[] active`; entry: `eventId`, `titleKey`, `descriptionKey`, `icon`, `severity`, `locationIds`, `remainingSeconds`.
2. **Транспорт**: новый `NetworkPlayer.ReceiveWorldEventSnapshotTargetRpc(...)` по образцу `ReceiveMarketSnapshotTargetRpc`. Рассылка — по всем `ConnectedClientsList` при изменении набора активных событий + heartbeat раз в 15–30 с для отсчёта. Не пихать в `MarketSnapshotDto`: он уходит только игрокам в зоне рынка, а событие должно дойти до пилота в полёте.
3. **Клиент**: `WorldEventClientState` (singleton, `OnActiveChanged`, `OnStarted`, `OnEnded`) → `WorldEventBanner` (UI Toolkit, top-center): постоянная полоса на время события, отдельный тост на старт/конец, иконка, severity-цвет, таймер, `Loc.Get` с fallback.
4. **Карта**: `WorldEventClientState` добавляет `Danger`-метку через `ChartMarkManager.AddMark` и снимает её на конце через уже существующий `RemoveMark(int)`. `ChartMarkManager` уже умеет FO-сдвиг.
5. **Рынок**: в окне рынка — бейдж «событие» из `WorldEventClientState`, без изменения `MarketSnapshotDto`.
6. **Звук**: позже; для MVP достаточно баннера и метки.

Правило: событие, у которого нет ни одного канала, считается нереализованным.

#### A.8. Персистентность и детерминизм

- `MarketSaveData.CurrentSchemaVersion` 1 → 2; добавить `worldEventSeed`, `lastRolledDayKey`, `worldEvents[]`. `PlayerPrefsRepository.NormalizeMarkets` инициализирует новые списки; старые сейвы читаются без потерь.
  > Примечание (T-ECON08): схема 2 уже занята миграцией стока Примума (обнуление legacy-stock при загрузке в обоих репозиториях). Миграцию мировых событий делать схемой **3**.
- Сохранять при старте/конце события и при смене дня, не каждый тик.
- После загрузки **пересчитать** `eventMultiplier` из активных событий заново, а не доверять сохранённым множителям.
- Владелец записи — `TradeWorld` (он уже пишет `MarketSaveData`). Директор либо кладёт состояние в `TradeWorld.WorldEvents`, либо получает новый метод `TradeWorld.RequestWorldEventSave()`. Двух писателей в один файл быть не должно.
- `startTimeUnscaled` из `MarketEventSaveEntry` для новых событий не использовать: после перезапуска `Time.realtimeSinceStartup` начинается заново. Только UTC ticks.

#### A.9. Точки изменения в существующем коде

| Файл | Что добавить |
|---|---|
| `Trade/Scripts/Core/TradeWorld.cs` | счётчики сделок; проверка `IsTradeBlocked`; метод применения `eventMultiplier`; публикация `MarketTradedEvent` после успешной сделки |
| `Trade/Scripts/Core/ContractWorld.cs` | веса генерации офферов; проверка «локация закрыта»; принудительная регенерация с троттлингом |
| `Trade/Scripts/Network/MarketServer.cs` | после `TradeWorld.CreateAndInitialize` инициализировать директор (или дать директору дождаться `TradeWorld.Instance`) |
| `Trade/Scripts/Dto/MarketSaveData.cs` | schema 2 и новые поля |
| `Trade/Scripts/Repository/PlayerPrefsRepository.cs` | инициализация новых списков в `NormalizeMarkets` |
| `Scripts/Player/NetworkPlayer.cs` | новый TargetRpc события |
| `Scripts/World/ChartMarkManager.cs` | TTL/удаление по id для событийных меток (если не хватает `RemoveMark`) |
| `Scripts/UI` или `Quests/UI` | `WorldEventBanner` по образцу `QuestToast` |
| `Scripts/Core/WorldEvent.cs` | при необходимости `WorldEventStartedEvent`/`WorldEventEndedEvent`, если квесты захотят отдельные типы |

Публикация `MarketTradedEvent`: тип уже объявлен и `StatsServer` на него подписан, но **никто его не публикует** — сейчас рыночный XP мёртв. Добавление публикации в `TryBuyCore`/`TrySellCore` закрывает и эту дыру, и даёт счётчики для условий.

#### A.10. MVP-события

Все — без спавна и без новой геометрии.

| id | Триггер | Длительность | Эффекты | Канал |
|---|---|---|---|---|
| `mesium_rush` | Daily, вес 30 | 30–45 мин | `MarketPriceMultiplier` ×1.35 на тег `mesium` в городе и на дорогах; `ContractBias` на мезий | баннер + цены + доска |
| `poor_harvest_<farm>` | Daily, вес 20, условие: дефицит еды на ферме | 6–12 игровых часов | food ×1.5 на ферме; `ContractBias` на поставку еды; `ChartMark` на ферме | баннер + метка + доска |
| `embargo_<city>` | Daily, вес 15 | 2–4 игровых часа | `TradeBlocked(Sell)` по тегу в городе; исключить город из назначений контрактов | баннер + отказ в торговле с понятным кодом |
| `fair_<city>` | Daily, вес 20, выходные | 3–4 игровых часа | все товары ×0.85; +1 оффер на доске | баннер + цены |
| `storm_route_<road>` | Emergency, вес 10 | 30–60 мин | исключить дорогу из контрактов; `ChartMark(Danger)`; опционально `WindModifier` | баннер + метка |
| `pirate_activity_<road>` | Emergency, вес 10 | 30–60 мин | `ContractBias` на сопровождение/риск; `ChartMark(Danger)`; `QuestEvent` | баннер + метка + квест |

«Караван» и «пиратский рейд» с реальными кораблями/NPC — после фикса `NetworkPrefabsList`; до этого это только экономические и квестовые события.

#### A.11. Чего не хватает и что блокирует

1. **Нет каталога событий** — всё захардкожено в `InitDefaultMarketEvents` (одно событие). Нужны `WorldEventDefinition` + `WorldEventCatalog` + валидатор. Стоимость: S.
2. **Клиент не знает о событиях** — в `MarketSnapshotDto` нет событий, снапшоты уходят только игрокам в зоне. Нужен отдельный DTO/RPC/state. Стоимость: S/M.
3. **`eventMultiplier` не используется** — поле есть в `MarketItemState`, входит в `PriceFormula.CalculatePrice`, сохраняется, но никто его не выставляет. Это бесплатный чистый канал. Стоимость: S.
4. **`MarketTradedEvent` не публикуется** — `StatsServer` подписан, публикатора нет; рыночный XP не начисляется. Стоимость: S.
5. **Нет счётчиков действий игроков** — условия «давно не покупали мезий», «много контрактов провалено» не на чем строить. Нужны кольцевые буферы в `TradeWorld`/`ContractWorld`. Стоимость: S/M.
6. **`MarketEvent` теряет эффект при клампах** — apply/remove через demand/supply необратим. Для новых событий использовать `eventMultiplier`. Стоимость: S (новый код), миграция легаси — отдельно.
7. **`startTimeUnscaled` не переживает рестарт** — сохранять UTC deadline. Стоимость: S.
8. **Нет `worldEventSeed` в сейве** — детерминизм после перезапуска не гарантирован. Стоимость: S.
9. **Нет серверного состояния шторма/закрытой дороги** — `StormCellDirector` — локальный визуал, `ShipWindZone`/`WindZoneData` — SO-ассеты, мутировать их в рантайме нельзя. MVP: «дорога закрыта» = запрет контрактов + метка, без синхронизации визуального шторма. Стоимость: M.
10. **Динамический спавн сломан** — `NetworkPrefabsList` не назначен (известный issue). `NpcSpawner`, `ShipCrewSpawner`, NPC-корабли делают `Instantiate + Spawn`. Любые «рейды» и «караваны» с новыми объектами — после фикса. Стоимость: L/блокер.
11. **Нет API активации заранее расставленных NPC** — `NpcBrain` умеет respawn, но не «включить по событию». Альтернатива для рейда без спавна: заранее расставить и телепортировать (`agent.Warp`) в зону, но это требует отдельного тикета. Стоимость: M/L.
12. **Нет ключей локализации событий** — нужны `worldEvent.<id>.title` / `.desc` в таблицах. Стоимость: S (контент).
13. **Нет событийного банка PA/барков** — `PortDispatcher` играет заранее записанные линии. Стоимость: M (аудио-контент).
14. **Рынки собираются один раз** в `MarketServer.OnNetworkSpawn`; если сцена подгрузится позже, её рынок не получит множители. Для текущего одного `WorldScene_0_0` не критично, но при стриминге нужен хук «рынок зарегистрирован». Стоимость: M.
15. **Доска контрактов обновляется только когда пуста** — событие не изменит офферы без явного `ContractRegenerate`. Нужен троттлинг, чтобы не пересоздавать доску каждый тик. Стоимость: S.
16. **Глобальные квестовые события** — `QuestServer.OnCustomEvent` вызывает `MarkEventOccurred(ev.PlayerId, ...)`, поэтому `PlayerId = 0` никого не обновит. Публиковать по каждому клиенту. Стоимость: S.
17. **Нет ручного триггера события** — для проверки нужен debug-метод/контекстное меню «запустить событие X», иначе тестировать ежедневный ролл больно. Стоимость: S.

#### A.12. Этапы T-GEN02

| Этап | Что входит | Результат |
|---|---|---|
| T-GEN02a | definition/catalog, seed, планировщик, `eventMultiplier`, save schema 2, debug-триггер | события меняют цены и переживают перезапуск; UI ещё нет |
| T-GEN02b | `WorldEventSnapshotDto`, TargetRpc, `WorldEventClientState`, баннер, метки на карте, `QuestEvent` | событие видно игроку и триггерит EventDriven-квесты |
| T-GEN02c | `TradeBlocked`, `ContractBias`, `ContractRegenerate`, счётчики сделок/контрактов, `MarketTradedEvent` | эмбарго, ярмарка, неурожай, шторм-дорога как игровые ситуации |
| T-GEN02d (позже) | PA/барки, `WindModifier`, спавн-события после `NetworkPrefabsList` | полноценные рейды и караваны |

Почему такой порядок: сначала «мозг» и цены (дешёво, проверяемо), затем «лицо» (баннер/карта), затем «правила» (запреты/контракты), и только потом то, что требует починки спавна.

### B. Contract v2 — «живая доска» (T-GEN03, объём M)

- Пул 4–6 офферов на доску вместо одного товара.
- Вес оффера от состояния рынка: дефицит → выше награда и приоритет; профицит → дешевле.
- Ограничения по тегам товаров (еда, топливо, металл, мезий) и по локациям (город/ферма/дорога).
- Новые типы поверх существующих: снабжение фермы, вывоз урожая, сопровождение, разведка (ReachLocation).
- Multi-leg как отдельный этап: A → B → C с промежуточной сдачей.
- DoD: доска обновляется по времени, офферы различимы, награды реагируют на события, всё валидируется сервером.

### C. «Живая ферма» — производство (T-GEN04, объём M)

- `FarmRuntimeState` на каждую из 5 ферм: культура, день посадки, срок роста, ожидаемый урожай, состояние (засуха/шторм), склад.
- Влияние календаря, температуры и шторма на рост и урожай.
- Дефицит на складе фермы → рост цен и генерация контрактов на снабжение; избыток → вывоз.
- Действия игрока: 2 работы на старте — сбор урожая и доставка; грядки как scene-placed интерактивы (по образцу `ResourceNode`).
- DoD: цикл «собрал → вывез → цены отреагировали» проходится за один игровой день; состояние в сейве.

### D. Вариации предметов в лут и сток (T-GEN05, объём S)

- Профили T-VAR01 для лута, стока торговцев и груза контрактов.
- Seed от instanceId/контейнера, редкость и аффиксы; отображение в UI.
- DoD: 3–5 профилей, лут и сток показывают варианты, сейв/восстановление работают.

### E. Procedural POI и salvage (T-GEN06, объём M/L, позже)

- Обломки, брошенные склады, пиратские стоянки по seed; лут-контейнеры и записки.
- Только редакторная генерация с бейком в сцену и записью в FO-каталог; не рантайм-геометрия.
- DoD: 5–10 POI в `WorldScene_0_0`, FO-сдвиг не ломает, бюджет в норме.

### F. NPC-караваны и рейды (T-GEN07, объём L, позже)

- Маршруты между фермами, дорогами и городом; NPC-корабли с грузом.
- Игрок может сопроводить, купить груз на месте или ограбить.
- Требует: полётный нав/маршруты, сетевой спавн (сначала `NetworkPrefabsList`), бюджет.
- DoD: 1 маршрут, 1 караван, полный цикл «увидел → догнал → взаимодействовал».

## 5. «Генеративные фермы по примеру наших»

Это два разных уровня, их нельзя смешивать в одном этапе.

| Уровень | Что генерируется | Стоимость | Что нужно |
|---|---|---|---|
| L1 — состояние | урожай, запасы, дефицит, заказы, цены | S/M | серверный тик, сейв, привязка к 5 существующим фермам |
| L2 — планировка | новая ферма из модулей: дома, стены, проходы, маркеры | L | новый корень, навмеш-кадр, FO-каталог, маркет-зона, якоря толпы, LOD-бюджет |

Рекомендация: сначала L1 на существующих фермах; L2 — только редакторным инструментом с бейком и после проверки L1 в игре.

## 6. Этапность

| Этап | Тикеты | Результат |
|---|---|---|
| 1 | T-GEN02a–c + T-GEN03 | события и живая доска: ежедневная вариативность без нового арта |
| 2 | T-GEN04 + T-GEN05 | фермы производят, предметы варьируются |
| 3 | T-GEN06 + T-GEN07 | исследование и караваны |

Каждый этап — отдельный коммит и отдельный ручной playtest пользователя.

## 7. Технические контракты (чеклист)

- Сейв: `schemaVersion` + миграции; отсутствие сейва = дефолтное состояние, не ошибка.
- Детерминизм: SplitMix64/`System.Random(seed)`, seed хранится на сервере.
- События: стабильные id и ключи локализации; id нельзя переиспользовать.
- События: время жизни — UTC ticks (`startedAtUtcTicks` / `endsAtUtcTicks`), не `Time.realtimeSinceStartup`.
- События: ценовой эффект — только через `MarketItemState.eventMultiplier` (произведение активных), не через мутацию demand/supply.
- События: после загрузки сейва `eventMultiplier` пересчитывается из активных событий, сохранённым множителям не доверяем.
- События: клиенту уходит отдельный `WorldEventSnapshotDto` при смене набора + heartbeat; `MarketSnapshotDto` не трогаем.
- События: глобальный `CustomEvent` публикуется каждому подключённому клиенту (PlayerId = 0 никого не обновит).
- FO: новые корни регистрируются в каталоге сцен; после F8 объект на месте, 0 errors.
- NGO: scene-placed по умолчанию; runtime-спавн — только после назначения `NetworkPrefabsList`.
- Производительность: без спавна вне зоны игрока; пулы и LOD; замер до/после.
- UI: событие без видимого канала не считается готовым.

## 8. Что не делаем сейчас

- Рантайм-генерацию геометрии города и ферм.
- Генерацию на клиенте или без серверного сейва.
- Новые сетевые спавны до фикса `NetworkPrefabsList`.
- События, которые меняют только цифры в БД и не видны игроку.
- Расширение `ContractType` без плана миграции сейвов.
- Новые события через `MarketEvent.ApplyToMarket` (мутация demand/supply с клампами и дрейфом).
- Мутацию SO-ассетов (`MarketConfig`, `WindZoneData`, `ContractCatalog`) в рантайме ради эффекта события.

## 9. Открытые вопросы

1. Темп событий: одно активное событие за игровой день или несколько одновременно?
2. Фермы: игрок — работник (посади/собери) или только заказы и доставка?
3. Амплитуда событий: насколько сильно двигать цены (×1.2–×3)?
4. Нужны ли multi-leg контракты уже в первом этапе?
5. Можно ли менять `ContractType` и схему сейва контрактов, или только добавлять новые поля?
6. Где держать баланс (веса, кулдауны, амплитуды): SO в `Resources` или константы кода?
7. Новые фермы: сначала насыщать `WorldScene_0_0` или сразу тиражировать в соседние сцены?
8. Event Director: сколько событий в день — 1 или до 2 одновременно? По умолчанию в ноте — 0…2 в день, не больше 2 активных глобально.
9. События и репутация: разрешаем ли условия «репутация игрока», или в MVP только мировые условия (день, температура, дефицит, действия мира)? В ноте — только мировые.
10. Легаси `mesium_rush_001`: оставляем как есть или переводим в `WorldEventDefinition` и выключаем `InitDefaultMarketEvents`?
11. Шторм на дороге: делаем в MVP как «дорога закрыта» (контракты + метка), без синхронизации визуального шторма, или ждём серверный шторм?
12. Перезапуск сервера: не проигрывать пропущенные дни (в ноте так) или догонять их пачкой?
13. Локализация: сразу RU+EN ключи или RU-фолбэк в MVP?

## 10. Приёмка

- Compile: 0 errors.
- Edit-mode тесты на ролл/веса/детерминизм.
- Edit-mode тесты событий: один и тот же seed + день → один и тот же набор; кулдаун и лимиты; произведение `eventMultiplier` и кламп 0.5…2.0; save/load с активным событием; истёкшее событие снимается на загрузке.
- Ручной playtest — пользователь (агент Play Mode не запускает).
- Метрики: число различных офферов за игровой день, доля нестандартных контрактов, время до первого события, отсутствие роста ошибок FO/сети.
- Ручные проверки событий: баннер на старте/конце, цена в окне рынка изменилась, доска обновилась, EventDriven-квест найден, метка на карте появилась и исчезла, F8 не ломает метку, рестарт сервера посреди события корректно восстанавливает остаток.

## 11. Ссылки

- `Assets/_Project/Trade/Scripts/Core/ContractWorld.cs`
- `Assets/_Project/Trade/Scripts/Core/MarketEvent.cs`
- `Assets/_Project/Trade/Scripts/Network/MarketZone.cs`
- `Assets/_Project/Trade/Scripts/Core/MarketItemState.cs`
- `Assets/_Project/Trade/Scripts/Service/PriceFormula.cs`
- `Assets/_Project/Trade/Scripts/Network/MarketServer.cs` / `MarketTimeService.cs`
- `Assets/_Project/Trade/Scripts/Repository/PlayerPrefsRepository.cs`
- `Assets/_Project/Trade/Resources/ContractCatalog.asset`
- `Assets/_Project/Quests/Quests/QuestObjective.cs`
- `Assets/_Project/Core/WorldEvent.cs`
- `Assets/_Project/Scripts/Core/ServerWeatherController.cs`
- `Assets/_Project/Scripts/Player/NetworkPlayer.cs`
- `Assets/_Project/Scripts/World/ChartMarkManager.cs`
- `Assets/_Project/Quests/UI/QuestToast.cs` (образец UI Toolkit-тоста)
- `Assets/_Project/Items/Variation/`
- `docs/world/floatingorigin/09S_NEW_CONTENT_PIPELINE.md`
