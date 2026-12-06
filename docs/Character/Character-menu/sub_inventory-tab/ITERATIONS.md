# Итерации — sub_inventory-tab

## Итерация от 2026-12-07 (продолжение) — LiquidClouds (клавиша `[`)

**Уточнение задачи:** рабочий интерфейс — окно **Cloudy Navigator** (`CloudyNavigatorHotkey`,
`Key.LeftBracket`), бренд `LIQUIDCLOUDS`, а не `CharacterWindow` на `P`.

**Изменения:**
- `CnDataFeed` — `CnBagItem.icon/maxStack`, `CnCargoRow.icon` (резолв через
  `ProjectC.UI.Client.ItemIconResolver`, груз — по имени).
- `CnBagPanel` — иконка в строке (`.cn-bgp__icon`), Shift+ЛКМ/Ctrl+ЛКМ деление стека
  (`InventoryClientState.RequestSplit`), попап с иконкой и строкой «деление».
- `CnDockView` — иконки плитки багажа/груза + те же жесты на плитке.
- `CnShipPanel` — иконки груза и модулей.
- `CnStationView` — иконки в слотах экипировки.
- `CnTip` — опциональная иконка в шапке карточки (`Make(title, sub, icon)`), обновлены оценки размеров.
- `CN_Window.uss` — блок иконок/карточки.
- NEW `91_LIQUIDCLOUDS_BAG_ICONS_STACKS.md` — дизайн/проверка.

**Проверено (Editor, без Play Mode):** CSS-пробник с реальным `CN_Window.uss` (строка багажа,
плитка, груз/модули, слот, попап с иконкой), компиляция 0 errors.

## Итерация от 2026-12-07

**Задача:** T-INV-ICON01 + T-INV-STACK01 — иконки предметов во всех под-вкладках меню `P`
и настоящие стаки в инвентаре (Shift+ЛКМ — половина, Ctrl+ЛКМ — 1 шт., попап с подсказками).

**Причина отсутствия иконок (найдена в Editor):**
- `Resources.Load<StyleSheet>("UI/CharacterWindow")` возвращает inline-под-ассет UXML
  (`name="inlineStyle"`, 8 правил) вместо `CharacterWindow.uss` (249 правил) → стили
  не применялись, `.inventory-icon` был `560×0` (проверено EditorWindow-пробником).
- Не было единого резолвера `ItemData`; в половине вкладок не было иконочных элементов.

**Изменения:**
- NEW `Assets/_Project/Scripts/UI/Client/CharacterWindow/ItemIconResolver.cs` —
  единый резолвер: `ItemRegistry` → `InventoryWorld` → `InventoryServer` → по имени →
  иконка категории; + `GetSkillIcon/GetRecipeIcon/GetFactionIcon`.
- `Assets/_Project/Scripts/Core/InventoryData.cs` — параллельные списки количеств,
  `AddItem(qty,maxStack)`, `RemoveQuantityAt`, `SplitStack`, `CountOfItem`, `TotalItemQuantity`.
- `Assets/_Project/Items/Core/InventoryWorld.cs` — стаки в `TryPickup/AddItemDirect/
  RemoveItems/BuildSnapshot/BuildServiceItemCounts`, новые `TrySplit`, `GetMaxStack`,
  `HasRoomForAdd`; `CountOf` теперь суммирует количества.
- `Assets/_Project/Core/JsonInventoryRepository.cs` — `*Qtys` + миграция старых сейвов.
- `Assets/_Project/Items/Network/InventoryServer.cs` — `RequestSplitRpc`, quantity в pickup/drop.
- `Assets/_Project/Items/Client/InventoryClientState.cs` — `RequestSplit`, quantity,
  fallback `GetItemDefinition` → `ItemRegistry`.
- `Assets/_Project/Items/Dto/InventoryResultDto.cs` — поле `quantity`.
- `Assets/_Project/Scripts/Core/PickupItem.cs` + `PickupItemNetworkState.cs` — quantity стека.
- `Assets/_Project/Scripts/UI/Client/CharacterWindow/InventoryTab.cs` — строка = стек,
  Shift/Ctrl+ЛКМ, тултип, detail-pane (иконка + `×N` + суммарный вес).
- `Assets/_Project/Scripts/UI/Client/CharacterWindow.cs` — фикс загрузки USS
  (`LoadCharacterWindowStyleSheet`), иконки одежды/модулей/навыков/знаний, `EquipRow.Data`.
- `Assets/_Project/UI/Client/InventoryUI.cs` — фикс загрузки `InventoryWheel.uss`, иконки колеса.
- `Assets/_Project/Scripts/UI/Client/CharacterWindow/MyShipsTab.cs` — иконки груза/модулей.
- `Assets/_Project/UI/Resources/UI/CharacterWindow.uxml/.uss` — detail-icon/qty, тултип,
  `.icon-filled/.icon-empty`, `scale-to-fit`.
- `Assets/_Project/UI/Resources/UI/InventoryWheel.uss` — `scale-to-fit` для иконок.
- `Assets/_Project/Editor/Localization/LocalizationTableRepair.cs` — ключи подсказок.
- NEW `docs/Character/Character-menu/sub_inventory-tab/90_ICONS_AND_STACKS.md` — дизайн/проверка.

**Проверено (Editor, без Play Mode):** математика стаков, серверный цикл
pickup→split→drop→pickup→remove, резолвер иконок, визуальный CSS-пробник.

**Дальше:** Play Mode-прогон пользователем (см. §4 в `90_ICONS_AND_STACKS.md`);
drag-and-drop между слотами — отдельный тикет.

## Итерация от 2026-07-05

**Задача:** fix NRE при сериализации InventoryItemDto (itemName=null для Key-предметов)
**Коммит:** `81bf170` — T-INV05: fix NRE при сериализации InventoryItemDto (itemName=null для Key-предметов)
**Изменения:**
- `Assets/_Project/Items/Dto/InventoryItemDto.cs` — null-safe string serialization
- `Assets/_Project/Items/Core/InventoryWorld.cs` — itemName для Key-слотов
- `docs/Character/Character-menu/sub_inventory-tab/bugfix_null_itemname_crash.md` — баг-репорт

## Итерация от 2026-07-02

**Задача:** Добавить кнопку «БРОСИТЬ» в CharacterWindow → вкладка «Инвентарь» (аналог drop-btn из TAB-колеса).

**Изменения:**
- `Assets/_Project/Scripts/UI/Client/CharacterWindow/InventoryTab.cs` — 4 правки:
  - `InventoryListItem` struct: добавлено поле `slotIndex`
  - `RefreshInventoryCache`: сохранение `first.slotIndex` в кэш
  - `MakeInventoryRow`: добавлена кнопка `row-drop-btn` с текстом «БРОСИТЬ»
  - `BindInventoryRow`: wiring кнопки (паттерн T-EV-002 через userData)
  - Новый метод `OnDropFromInventoryClicked` — вызывает `InventoryClientState.RequestDrop`
- `Assets/_Project/UI/Resources/UI/CharacterWindow.uss` — стили `.inventory-drop-btn` / `.inventory-drop-label` (красный аналог equip-btn)
- `docs/Character/Character-menu/sub_inventory-tab/00_OVERVIEW.md` — обновлён статус CharacterWindow.tab-inventory
- `docs/Character/Character-menu/sub_inventory-tab/ITERATIONS.md` — этот файл
