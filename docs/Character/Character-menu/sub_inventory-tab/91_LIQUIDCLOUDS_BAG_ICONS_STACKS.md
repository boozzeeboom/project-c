# LiquidClouds (Cloudy Navigator, клавиша `[`) — иконки предметов и стаки в багаже

**Дата:** 2026-12-07
**Интерфейс:** `Assets/Aura/Mods/ProjectCCloudyNavigator` — окно «Cloudy Navigator», открывается по `[`
(`Key.LeftBracket`), в шапке подсказки брендировано `LIQUIDCLOUDS / СВЕДЕНИЯ`.
**Тикеты:** `T-INV-ICON01` (иконки), `T-INV-STACK01` (стаки + деление).
**Не путать:** `P` → `CharacterWindow` (отдельное окно, там иконки/стаки уже сделаны в
`90_ICONS_AND_STACKS.md`). Здесь — именно LiquidClouds.

---

## 1. Что было

- **Иконок не было вообще**: в `CnBagPanel.Row` строка состояла из `≡ / имя / тип / ×N / вес / кнопка`,
  в `CnDockView.BagTile`, `CnDockView.CargoRow`, `CnShipPanel` (груз/модули), `CnStationView`
  (слоты экипировки) — тоже ни одного `VisualElement` под иконку. Данные иконок в
  `CnDataFeed` не проецировались (`CnBagItem`/`CnCargoRow` их не содержали).
- **Стаки**: сервер до `T-INV-STACK01` хранил каждый предмет отдельным слотом с `quantity = 1`,
  поэтому багаж показывал `×1` на каждой строке. Группировки/деления не было.
- В попапе наведения (`CnTip`/`CnTipCard`) не было ни иконки предмета, ни подсказки о делении.

## 2. Что сделано

### 2.1 Данные (`CnDataFeed`)

- `CnBagItem` + `Sprite icon`, `int maxStack`; `CnCargoRow` + `Sprite icon`.
- `ReadInventory()`: иконка берётся из `ItemData` (`inv.GetItemDefinition`) с fallback на
  единый `ProjectC.UI.Client.ItemIconResolver` (не зависит от `InventoryServer.Instance`);
  `maxStack` — из `ItemData.maxStack`.
- `ReadShips()`: иконка груза — `ItemIconResolver.GetIconByName(displayName)`
  (у `CargoDetailDto` только строковый id).

### 2.2 Багаж (`CnBagPanel`)

- В строке появилась иконка `.cn-bgp__icon` (22×22, `scale-to-fit`) после грипа `≡`.
- `Entry` получил `slotIndex` / `maxStack` / `icon`.
- **Shift + ЛКМ** по строке — разделить стек пополам; **Ctrl + ЛКМ** — отделить 1 шт.
  (только для багажа игрока, `quantity > 1`, `maxStack > 1`; сервер валидирует и отвечает
  `RequestSplitRpc`). Действие показывает сообщение `Отделено: N шт.`.
- Попап наведения: иконка 34×34 в шапке карточки, строка
  `деление — Shift+ЛКМ — пополам · Ctrl+ЛКМ — 1 шт.`

### 2.3 Остальные подменю

| Где | Что добавлено |
|---|---|
| Док (`CnDockView`) | иконка в плитке багажа `.cn-tile__icon`; иконка в строке груза `.cn-sh__cico`; те же Shift/Ctrl-жесты на плитке багажа + строка подсказки |
| Корабль (`CnShipPanel`) | иконки груза `.cn-shp__cico` и модулей `.cn-shp__mico` |
| Станция (`CnStationView`) | иконка надетого предмета в слоте экипировки `.cn-slot__icon` (буквенная аббревиатура скрывается, если иконка есть) |
| Любой попап (`CnTipCard`) | опциональная иконка в шапке (`Make(title, sub, icon)`), поддержана в оценке размеров карточки |

USS: `CN_Window.uss` — блок `T-INV-ICON01 / T-INV-STACK01` в конце файла
(`.cn-bgp__icon`, `.cn-tile__icon`, `.cn-sh__cico`, `.cn-shp__cico/.mico`, `.cn-slot__icon`,
`.cn-tip__head/.headtext/icon`; все иконки `-unity-background-scale-mode: scale-to-fit`).

## 3. Файлы

- `Assets/Aura/Mods/ProjectCCloudyNavigator/Scripts/Data/CnDataFeed.cs`
- `Assets/Aura/Mods/ProjectCCloudyNavigator/Scripts/UI/CnBagPanel.cs`
- `Assets/Aura/Mods/ProjectCCloudyNavigator/Scripts/UI/CnDockView.cs`
- `Assets/Aura/Mods/ProjectCCloudyNavigator/Scripts/UI/CnShipPanel.cs`
- `Assets/Aura/Mods/ProjectCCloudyNavigator/Scripts/UI/CnStationView.cs`
- `Assets/Aura/Mods/ProjectCCloudyNavigator/Scripts/UI/CnTip.cs`
- `Assets/Aura/Mods/ProjectCCloudyNavigator/UI/CN_Window.uss`
- Серверная часть стаков — `T-INV-STACK01` (`InventoryData`, `InventoryWorld.TrySplit`,
  `InventoryServer.RequestSplitRpc`, `InventoryClientState.RequestSplit`), см.
  `90_ICONS_AND_STACKS.md`.

## 4. Проверка (ручная)

1. `[` → БАГАЖ: в каждой строке иконка предмета; стопки показывают `×N`.
2. Навести на строку — попап с иконкой, весом и строкой «деление».
3. `Shift+ЛКМ` по стопке — появляются два стека (половина/остаток); `Ctrl+ЛКМ` — отдельная 1 шт.
4. Вкладка ДОК: плитки багажа и груз с иконками; Shift/Ctrl+ЛКМ на плитке тоже делит стек.
5. Вкладка КОРАБЛЬ: строки груза и модулей с иконками.
6. Вкладка СТАНЦИЯ: слоты экипировки показывают иконки надетых предметов.
7. Старый сейв: после загрузки одинаковые предметы склеиваются в стеки (миграция на сервере).

## 5. Проверено в Editor (без Play Mode)

- CSS-пробник с реальным `CN_Window.uss`: строка багажа, плитка дока, строки груза/модулей,
  слот экипировки и карточка наведения с иконкой — всё рисуется (см. скриншот в рабочей сессии).
- Компиляция: 0 errors.

## 6. Ограничения

- У груза корабля нет числового `itemId` (только строковый) — иконка ищется по имени;
  если имени нет в `ItemData`-базе, рисуется пустой бокс-заглушка.
- Стаки груза корабля не делятся: серверная операция деления есть только для багажа игрока.
- Drag-and-drop переносов не менялся — жесты деления добавлены поверх существующих.
