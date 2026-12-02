# Архитектура системы радиосвязи `T-Comm` и переиспользование модулей

## 1. Принцип максимального переиспользования

Система построена поверх уже проверенных в бою подсистем проекта без дублирования сетевых менеджеров, зон или диалоговых окон:

| Модуль проекта | Путь | Роль в новой системе `T-Comm` |
|---|---|---|
| `OuterCommZone` | `Assets/_Project/Scripts/Docking/Zones/OuterCommZone.cs` | Определяет вхождение игрока/корабля в радиус УКВ-связи станции (`commRange`, обычно 1000 м). |
| `DockingZoneRegistry` | `Assets/_Project/Scripts/Docking/Network/DockingZoneRegistry.cs` | Хранит `LocalPlayerShipStation`, `LocalPlayerStation` и словарь всех станций `All` (используется также для пеленга до ближайшего порта вне зоны). |
| `DockingServer` / `DockingWorld` | `Assets/_Project/Scripts/Docking/Network/DockingServer.cs` | Серверный SOT назначения падов, таймеров посадочного окна, блокировки/разблокировки двигателей (`EnterDocked` / `ExitDocked`). |
| `DockingClientState` | `Assets/_Project/Scripts/Docking/Client/DockingClientState.cs` | Клиентская проекция состояния стыковки и событий диспетчера. |
| `NpcProximityZone` | `Assets/_Project/Scripts/PeacefulShip/Stations/NpcProximityZone.cs` | Содержит `AwarenessRadius` (по умолчанию 400 м) — готовый радиус корабельной радиосвязи. |
| `NpcShipZoneRegistry` | `Assets/_Project/Scripts/PeacefulShip/Network/NpcShipZoneRegistry.cs` | Реестр активных `NpcShipController` (регистрация при `OnNetworkSpawn` и на сервере, и на клиенте). |
| `ShipCrewSpawner` / `ShipCrewManifest` | `Assets/_Project/Scripts/PeacefulShip/Crew/` | Связывает корабль с его капитаном (`ShipCrewRole.Captain` -> `NpcDefinition` и `defaultDialogTree`). |
| `QuestServer` / `QuestWorld` | `Assets/_Project/Quests/Network/QuestServer.cs` | Авторитативный сервер диалогов, отношений, квестов и торговли NPC. Валидирует как пешую дистанцию (`3 м`), так и корабельный радиоканал (`AwarenessRadius ×` модуль-антенна). |
| `DialogWindow` | `Assets/_Project/Quests/UI/DialogWindow.cs` | Штатное окно диалога с NPC (поддерживает портрет/имя, отношение `❤`, ветки диалога, квесты и торговлю). |
| `ShipHudController` | `Assets/_Project/Scripts/Ship/UI/ShipHudController.cs` | Полётный HUD пилота, колонка K5 (`DISPATCH / RADIO`). |
| `ShipModule` / `ShipModuleManager` | `Assets/_Project/Scripts/Ship/` | Модульная система корабля. `T-COMM-02`: антенна (`commRangeMultiplier`, `commRangeCoversScene`) расширяет дальность всех контуров рации. |

---

## 2. Новые и обновлённые компоненты

### 2.1. `ShipRadioScanner` (`Assets/_Project/Scripts/Docking/Client/ShipRadioScanner.cs`)
Чистый вспомогательный сервис (статический + без аллокаций в горячем цикле), который:
- Вычисляет эффективный радиус радиосвязи между двумя кораблями:
  `ShipCommRange = AwarenessRadius × max(CommRangeMultiplier)` (дефолт `400 м`),
  `EffectiveCommRange = Mathf.Max(PlayerShip.ShipCommRange, TargetShip.ShipCommRange)`.
  Модуль `T-COMM-02` с `commRangeCoversScene` поднимает дальность до диагонали сцены
  (`FullSceneCommRange ≈ 120 км`).
- Собирает список `RadioContactInfo` для всех NPC-кораблей в радиусе связи от корабля игрока, сортируя их по возрастанию дистанции:
  - `NpcShipController` / `ShipController`
  - `ShipDisplayName` (из `ShipController.CustomDisplayName` или очищенного имени префаба)
  - `FlightClass` (`Light`, `Medium`, `Heavy`, `HeavyII`)
  - `CaptainNpcId` и `CaptainDisplayName` (разрешается через `ShipCrewSpawner.Manifest`, дочерний `NpcController` или fallback-кэш `Resources/PeacefulShip/ShipCrewManifest_*`)
  - `DistanceMeters`, `CommRangeMeters`, `SignalQuality01`
  - `BearingDegrees` и `CardinalLabel` (`WorldNorth`)
  - `NavStatusKey` / статус движения (`Docked`, `Cruising`, `Approaching`, `Avoiding`)
- Находит ближайшую диспетчерскую станцию из `DockingZoneRegistry.All`, когда корабль летит в открытом небе вне `OuterCommZone`.
- На сервере (`IsPlayerWithinShipRadioRangeOfNpc`) проверяет, находится ли корабль игрока в радиусе радиосвязи корабля, которому принадлежит указанный `npcId` (с 15% гистерезисом на время уже открытого разговора, чтобы диалог не рвался на границе сферы).

### 2.2. `CommPanelWindow` (`Assets/_Project/Scripts/Docking/UI/CommPanelWindow.cs`)
Переработан в полноценный приборный интерфейс корабельной рации:
- Вызывается по клавише `T` в любой точке мира, пока игрок за штурвалом (`DockingClientState.IsLocalPlayerPilotingShip()`).
- Содержит:
  1. **Шапку радиостанции** с индикатором активности эфира, текущей частотой, радиусом приёма (`400 м` / `1000 м`) и кнопкой закрытия `[T / ESC]`.
  2. **Блок «КАНАЛ I: ДИСПЕТЧЕР ПОРТА (УВД)»**:
     - Статус связи с портом, имя станции, дистанция.
     - Реплики диспетчера, шкала времени посадочного окна (`landing-window-bar`).
     - Кнопки управления стыковкой / отстыковкой / подтверждением пада.
  3. **Блок «КАНАЛ II: ЭФИР ПИЛОТОВ (СКАНЕР БОРТОВ)»**:
     - Верхняя панель сканером со счётчиком бортов в радиусе и кнопкой **«Сканировать эфир»**.
     - Прокручиваемый список карточек обнаруженных кораблей (`ScrollView`) с информацией о судне, капитане, пеленге, дистанции, уровне сигнала и кнопкой **«Связаться»**.
     - При нажатии **«Связаться»** отправляет `RequestTalkToNpc(captainNpcId)` и открывает диалог с капитаном.

### 2.3. `QuestServer` (`Assets/_Project/Quests/Network/QuestServer.cs`)
- Метод `GetPlayerPosition(ulong clientId)` использует `np.GetEffectivePosition()`, корректно возвращая мировые координаты игрока даже когда он находится за штурвалом корабля.
- Проверка дистанции в `RequestTalkToNpcRpc` (и сервисных RPC) вынесена в единый метод `IsPlayerWithinNpcOrRadioRange(clientId, npcCtrl, npcId)`:
  - Разрешает взаимодействие, если игрок подошёл к NPC пешком (`npcCtrl.IsWithinDistance(playerPos)`).
  - Разрешает взаимодействие по радиоканалу, если игрок пилотирует корабль, а `npcId` является капитаном/членом экипажа NPC-корабля в радиусе корабельной радиосвязи.
