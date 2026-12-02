# Итерации разработки `T-Comm` (Бортовая рация: Диспетчер + Эфир пилотов)

## 2026-12-02 — `T-COMM-02`: Модули-антенны дальности связи (4 тира)

### Задачи итерации
1. Расширить `ShipModule`/`ShipModuleManager` полями дальности: `commRangeMultiplier` и `commRangeCoversScene` (тир 4 покрывает всю сцену).
2. Подключить дальность к `ShipRadioScanner.GetShipCommRange` — она стала основой и для сканера, и для серверной проверки радиодиалога, и для диспетчера.
3. Научить Канал I выбирать диспетчерскую станцию по антенне вне `OuterCommZone` (`TryResolveDispatcherStation`) и разрешать запрос посадки в радиусе связи.
4. Показать реальную дальность в шапке рации и K5 (`FormatRange`), добавить статус «ДАЛЬНЯЯ СВЯЗЬ».
5. Создать 4 ассета модулей (`MODULE_COMM_RANGE_T1..T4`), взаимно несовместимых, и зарегистрировать их в `ModuleShopDatabase`.

### Изменённые и добавленные файлы
- `Assets/_Project/Scripts/Ship/ShipModule.cs`
- `Assets/_Project/Scripts/Ship/ShipModuleManager.cs`
- `Assets/_Project/Scripts/Docking/Client/ShipRadioScanner.cs`
- `Assets/_Project/Scripts/Docking/UI/CommPanelWindow.cs`
- `Assets/_Project/Scripts/Ship/UI/ShipHudController.cs`
- `Assets/_Project/Editor/Localization/AddDialogueEntries.cs`
- `Assets/_Project/Editor/Ships/CommRangeModuleBuilder.cs` (новый)
- `Assets/_Project/Data/Modules/MODULE_COMM_RANGE_T1..T4.asset` (новые)
- `Assets/_Project/Data/Modules/ModuleShopDatabase.asset`
- `docs/T_Dispatcher_Comm/04_COMM_RANGE_MODULES.md` (новый)

### Проверка
- `check_compile_errors`: **0 errors**.
- Генератор модулей выполнен через редактор: `[CommRangeModuleBuilder] Comm range modules ready: 4 (new: 4)`.
- Ручной сценарий в Play Mode (выполняет пользователь) — в `04_COMM_RANGE_MODULES.md` §6.

## 2026-12-02 — `T-COMM-01`: Редизайн рации на `T` (Диспетчер городов + Радиосканер и диалоги с капитанами NPC-кораблей)

### Задачи итерации
1. Снять ограничение на открытие рации (`T`) только внутри `OuterCommZone` — бортовая рация теперь доступна всегда, когда игрок пилотирует корабль.
2. Разработать сервис `ShipRadioScanner`, использующий существующие радиусы комм-связи кораблей (`NpcProximityZone.AwarenessRadius`), реестр `NpcShipZoneRegistry` и манифесты экипажей (`ShipCrewSpawner` / `ShipCrewManifest`).
3. Обновить UI рации (`CommPanelWindow`, `CommPanel.uxml`, `CommPanel.uss`):
   - Канал I: Диспетчер порта (запрос посадки, подтверждение пада, таймер подхода, отстыковка, а вне зоны порта — пеленг и дистанция до ближайшей станции).
   - Канал II: Радиосканер эфира (список NPC-кораблей в радиусе связи, имя судна и капитана, класс, пеленг, дистанция, уровень сигнала, кнопка «Связаться»).
4. Поддержать серверную валидацию радиодиалогов в `QuestServer` (`IsPlayerWithinNpcOrRadioRange`), чтобы вызов капитана с борта корабля открывал штатный `DialogWindow` на дистанции радиосвязи корабля.
5. Обновить колонку K5 (`DISPATCH / RADIO`) в полётном HUD (`ShipHudController`) для отображения как статуса порта, так и количества бортов в радиоэфире.

### Изменённые и добавленные файлы
- `Assets/_Project/Scripts/Docking/Client/ShipRadioScanner.cs` (новый)
- `Assets/_Project/Scripts/Docking/UI/CommPanelWindow.cs`
- `Assets/_Project/Docking/Resources/UI/CommPanel.uxml`
- `Assets/_Project/Docking/Resources/UI/CommPanel.uss`
- `Assets/_Project/Scripts/Ship/UI/ShipHudController.cs`
- `Assets/_Project/Scripts/PeacefulShip/Stations/NpcShipController.cs`
- `Assets/_Project/Quests/Network/QuestServer.cs`
- `Assets/_Project/Quests/UI/DialogWindow.cs`
- `Assets/_Project/Scripts/Player/NetworkPlayer.cs`
- `Assets/_Project/Editor/Localization/AddDialogueEntries.cs`

### Проверка
- `check_compile_errors`: **0 errors**.
- Вычищены предупреждения импорта `CommPanel.uss` (`line-height`, `gap`), убраны спецсимволы вне глифов `LegacyRuntime.ttf` (`⟳`, `📡`, `👤`, `⌖`, `▂▄▆█`, `✕`), снят ложный `LogWarning` при старте `CommPanelWindow.Start()` и устаревшие вызовы `FindObjectsSortMode.None` в `NetworkPlayer.cs`.
- Ручной сценарий проверки в Play Mode (выполняется пользователем):
  1. Сесть за штурвал корабля в порту или в открытом небе → в правом блоке полётного HUD (`RADIO / DISPATCH`) отображаются статус порта и число бортов в радиусе радиосвязи.
  2. Нажать `T` → открывается обновлённая приборная панель `БОРТОВАЯ РАЦИЯ // T-COMM`:
     - В **Канале I (УВД порта)** работают запрос посадки, подтверждение пада `[Хорошо]/[Отбой]` и `Отстыковка` при стоянке, а вне зоны порта показывается пеленг и дистанция до ближайшей станции.
     - В **Канале II (Эфир пилотов)** отображаются все NPC-корабли в радиусе комм-связи (`AwarenessRadius`, 400 м) с именем борта, классом, именем капитана, пеленгом, дистанцией и уровнем сигнала.
  3. Нажать `Связаться` напротив корабля в радиусе → открывается окно диалога (`DialogWindow`) с капитаном этого корабля (`📡 [РАДИО] Капитан ...`).
