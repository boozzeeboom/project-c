# 01 — Текущее состояние: окно ремонта и Cloud Navigator

Тикет: **T-RCN01** (Repair × Cloud Navigator). Источники: аудиты кода по `Assets/_Project/Scripts/Ship/**`, `Assets/Aura/Mods/ProjectCCloudyNavigator/**`, прецеденты `docs/UI/Dialog-window-CN/`, `docs/UI/market-window-CN/`, `docs/dev/T-GT01_CRAFT_UI_REDESIGN.md`, `T-CN01_*`.

## 1. Окно сейчас

| Файл | Роль |
|---|---|
| `Assets/_Project/Scripts/Ship/UI/RepairManagerWindow.cs` (1240 строк) | UI Toolkit окно: выбор корабля/слота, каталог модулей, продажа, установка, покраска, ремонт корпуса, recall, камера наблюдения. `Show:358`, `SetOpen:321`, `PreselectShip:397`, `OnRepairHullClicked:611`, `OnRecallShipClicked:637`, `OnInstallClicked:958` |
| `Assets/_Project/Scripts/Ship/RepairManager.cs` | NPC в доке (`IInteractable`): цены `_repaintCost=500:24`, `_hullRepairCost=300:28`, `_shipRecallCost=500:32` — все `private [SerializeField]`, публичных геттеров нет (только `ShopDatabase:49`); `Interact():80` → `Show:89` |
| `Assets/_Project/Scripts/Ship/ShipModuleServer.cs` | Серверный тракт на корабле: RPC install/remove/sell/repaint/hull-repair, свои серверные цены `_serverRepaintCost=500:33`, `_serverHullRepairCost=300:36` |
| `Assets/_Project/Resources/UI/RepairManagerWindow.uxml` (95 строк) | Линейная разметка: header → recall → ship/slot → hull → модули → paint → footer. На строке 39 — висячий маркер слияния `=======` (мусор, убрать при редизайне) |
| `Assets/_Project/Resources/UI/RepairManagerWindow.uss` (467 строк) | Старый сине-серый литеральный USS без токенов CN, всё с `!important`: панель `rgb(18,28,40)`, рамка 2px `rgb(60,85,115)`, фикс-ширина 580px |
| `Assets/_Project/Prefabs/NPC_ZONES/RepairManager.prefab` | Legacy-шаблон NPC (Transform+Mesh+капсула-триггер+`RepairManager`); полей `_hullRepairCost/_shipRecallCost` в префабе нет — живут дефолтами кода. Живые станции в Primum создаёт `FarmGenerator.cs:1570-1632` (цены 500/300/500, радиус 22) |

Окно умеет: выбор заспавненного корабля по ключам (`InventoryWorld.GetMyShips` + fallback `KeyRodInstanceWorld`), слоты и занятость, каталог модулей с фильтром совместимости и trade-in ценой, продажу за `cost/2`, ремонт корпуса (кнопка активна только `hull<max && IsDocked`, цена со соцскидкой локально), покраску (10 пресетов), recall на ближайший свободный пад, орбитальную камеру корабля (`ShipObservationCamera`), кредиты из зеркала `TradeWorld.Repository`. Пакетов ремонта нет; частичного ремонта нет — всегда до максимума.

## 2. Серверный тракт

Все RPC на корабле (`ShipModuleServer.cs`), клиентские цены — display-hint, сервер игнорирует и логирует mismatch (T-SHIP-FIX03). Платит владелец ключа.

| Операция | RPC | Проверки | Цена сервера |
|---|---|---|---|
| Ремонт корпуса | `RequestRepairHullRpc:534` | ключ+корабль `:543-555`, `IsDocked:558`, корпус не полный `:573` | `300 × RepairCostMult` (соцскидка, `:581-582`) → `RepairFull()+ClearHullBroken():603-607` |
| Установка модуля | `RequestInstallModuleRpc:71` | ключ, `IsDocked:97`, слот, каталог, `CanInstallModule` | `costCredits − tradeIn` |
| Снятие / продажа | `:179` / `:259` | ключ, `IsDocked` | бесплатно / `max(1,cost/2)` |
| Покраска | `RequestRepaintShipRpc:451` | ключ, `IsDocked:476` | 500 |
| Recall | `ShipController.RecallShipToPadServerRpc:2511` | владение кораблём, свободный пад в 15 м от клиентской точки, телепорт на серверную позицию | 500, списывается до телепорта |

Чего нет в проверках: **дистанции до NPC `RepairManager`** (единственная привязка к месту — `IsDocked`; при `null` контроллера проверка пропускается), rate-limit, результата клиенту — `NotifyError/SuccessClientRpc:425-437` это заглушки с логом («UI toast будет добавлен»). Окно после клика делает оптимистичный статус + `DelayedRefresh(0.5f)`; при отказе игрок видит «Готово». `requiredResources` модуля отображаются в окне, но сервером не списываются и не проверяются.

Формула цены корпуса:

```
serverCost = Max(0, Round(300 × RepairCostMult))   // RepairCostMult = Clamp(1 − repairDiscount, 0.5, 1)
```

Источник скидки один: навык `social_pilot_repair` «Полевой ремонт» (`repair_discount=0.20`, `SocialSkillCatalog.cs:259-262`, сумма в `SocialSkillService.cs:124,166`). Клиент-превью берёт базу у NPC (`RepairManager._hullRepairCost`), сервер — свою с префаба корабля (`ShipModuleServer._serverHullRepairCost`); равенство — только ручная сверка инспекторов.

## 3. Конфликты сосуществования с CN (главная болезнь — как у диалога/маркета до P1)

1. **Вне стека UIManager.** Окно не вызывает `OpenPanel`; UIManager лишь читает его как «внешнее окно» (`IsAnyExternalWindowOpen:332-338`). Свой Esc-поллинг в `Update:212-217` + Esc стека = два поллера; при открытом CN Esc закрывает CN, а окно остаётся под вуалью.
2. **CN не знает про окно.** В `CloudyNavigatorHost.Show/Update` и хоткее `[` проверок ремонта нет (grep по моду — 0 совпадений): CN открывается поверх дока, док не закрывает CN. Экономически это «невидимый живой CN под окном» — та же поломка, что чинили T-DCN01 P1 / T-MCN01 P1.
3. **Курсор вслепую.** `SetOpen(false)` форсит `Locked/invisible` при любой живой сессии (`:349-354`) — запрёт курсор поверх CN/Dialog/Market, если те открыты после.
4. **Сортировка.** Собственный UIDocument, `sortingOrder=10` хардкод (`:251`) против CN 200: визуально CN выше окна, поэтому диплинк CN→окно обязан сначала `ClosePanel("CloudyNavigator")` (паттерн крафта `CnActions.cs:125-127`).

## 4. Что CN уже умеет про корабли (и чего не хватает)

- `CnDataFeed.CnShipRow` (`CnDataFeed.cs:193-210`): hull/fuel/груз/модули/двигатель, опрос 0.2 с. **Нет `IsDocked` и `IsBroken`** — а именно `IsDocked` гейтит ремонт на сервере; источники на клиенте есть (`ShipController.IsDocked`), правка только проекции.
- `CnShipPanel` показывает hull только числом, без бара/процента/докинга; кредиты не показывает; действий нет, кроме бирки «багаж». Секция «Корабль» — сосед ремонта: общий выбор корабля уже есть (`CnViewState.selectedShip`).
- Кредиты в CN — из снимка рынка (`hasCredits`, `CnDataFeed.cs:788-797`); легаси-окно берёт из репозитория напрямую. Два источника — известная дыра, CN обязана честно показывать «нет снимка», а не ноль.
- Квесты в CN: `CnQuestGoal` выбрасывает `objectiveId` (`CnDataFeed.cs:830-836`), хотя DTO его несёт. Для подсветки цели Миры это надо вернуть в проекцию.
- Навыки в CN проецируются (`skillNodes`, `CnDataFeed.cs:279-300`) — состояние «Полевой ремонт» читается оттуда; множитель скидки — `SocialSkillService.GetLocalProfile().RepairCostMult` (публичен, равен серверному при свежем снапшоте).

## 5. Квест Mira (onboarding)

`onboarding_alfa`: `meet_mira → go_repair → return_from_repair → go_market → return_from_market`. Цель `go_repair` — чистый `ReachLocation` (`objectiveType=2`, точка в Primum, радиус 8, `onboarding_alfa.asset:44-57`); привязки к компоненту/окну нет — достаточно пройти мимо точки, сервер считает дистанцию (`QuestWorld.cs:2668-2673`). Возврат — разговор с Mira, не координата. В DTO тип/координаты цели клиенту не едут (только `objectiveId`, текст, прогресс) — CN может подсветить цель только по `questId+currentStageId+objectiveId`, а метку ставить по живому объекту сцены.

## 6. Дыры данных (чего нет на клиенте для CN-секции)

1. **Цены станции клиенту не отдаются.** `_repaintCost/_hullRepairCost/_shipRecallCost` у NPC и `_server*` у кораблей — `private [SerializeField]` без геттеров. Точное превью без публичного доступа невозможно; дефолты 300/500/500 на конкретном префабе могут быть перевёрнуты вручную.
2. **Списка ремонтников нет.** `InteractableManager` хранит только зарегистрированных по триггеру (`RegisterRepairManager:328`, поиск `FindNearestRepairManager:338`); публичного списка, как у крафт-станций, нет. Регистрация — лишь когда игрок вошёл в капсулу.
3. **Результата RPC нет** (заглушки) — CN может честно писать только «запрос отправлен», состояние перепроверять опросом hull.
4. **Незаспавненные корабли невидимы** всем трём потребителям (CN, окно, MyShipsTab пропускают без `SpawnedObjects`); hull не персистится — после респавна снова полный.
5. **Фракции у дока нет** (`RepairManager` — без фракции/`NpcDefinition`); `StandingService` в проекте не существует, репутация цену ремонта не читает. Честный CN показывает это прямо, а не намекает на скидку.
6. **Урона модулей нет** — ломается только корпус целиком; расходников/repair-kit в коде нет.
7. **Кредиты без снимка рынка неизвестны** в CN (`hasCredits=false`) — affordability в этом состоянии честна только как «неизвестно».
8. **Радиус E ≠ радиус дока.** Реальный E — `pickupRange=3` м у `NetworkPlayer`, поле `_interactionRadius` (20.76 в префабе / 22 у FarmGenerator) никем не читается, кроме gizmo. Для CN-гейта надо явно выбрать радиус и задокументировать.

## 7. Визуал окна сегодня

Старый сине-серый USS без токенов (`rgb(18,28,40)`, рамка `rgb(60,85,115)`), всё с `!important`, нативные `tooltip` в 4 местах, инлайн-цвета в коде (бар корпуса, редкость модулей, палитра краски). Это ровно состояние маркета до T-MCN03: «токены только на поверхностях» там не спасли от переделки — см. 03 §3.
