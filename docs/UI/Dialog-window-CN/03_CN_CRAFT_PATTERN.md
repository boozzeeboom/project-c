# 03 — Cloud Navigator и эталонный паттерн Craft (T-GT01 + T-CN01)

## Поправка к терминологии

Класс — **Cloudy Navigator** (namespace `ProjectCCloudyNavigator`), живёт модом в `Assets/Aura/Mods/ProjectCCloudyNavigator/`, без asmdef (компилируется в `Assembly-CSharp`). Источники правды: `docs/dev/T-CN01_INTEGRATION_DESIGN.md`, `T-CN01_CN_ARCH_RESEARCH.md`, `T-CN01_UX_DESIGN.md`, `T-CN01_KNOWLEDGE_DATA.md`, `T-GT01_CRAFT_UI_REDESIGN.md`.

## Два слоя «Craft под CN» — не путать

1. **T-GT01** — `CraftingWindow` перерисован в языке CN на собственном UIDocument (токены `--cn-*`, hover-паттерн CnTip скопирован без Aura-зависимости как `CraftingTip`, one-screen сетка, идентичность станций `.st-*` по 13 типам). Окно станции осталось отдельным.
2. **T-CN01** — интеграция диплинками в обе стороны. **Экраны не слиты** (принцип T-CN01): CN отвечает «где это и что делать», крафт — окно станции, карта — карта. В CN появилась попап-секция `CnCraftPanel` — поисковик/статусы, а не копия крафта.

⚠️ Важное следствие для диалогов: эталон **не** требует впихивать окно целиком в CN. Требуется: (а) перерисовка окна диалога в языке CN, (б) секция диалога в CN с контекстом и честными переходами, (в) взаимное исключение окон и единый Esc/курсор.

## Архитектура CN (кратко)

- **Один физический экран**: 1 UIDocument → 1 `cn-root`. Раскладка `CloudyNavigatorWindow.Mount` (:125-131): станция | центр | альтиметр, затем попапы, drag&drop, подсказки, движение. Попап — ребёнок того же корня, не свой UIDocument.
- **Хост** `CloudyNavigatorHost`: `Show()/Hide()/Toggle()/IsOpen/Window`, `PanelName="CloudyNavigator"`, `PanelPriority=60`. При показе регистрируется в `UIManager.OpenPanel` → input lock + курсор + Esc. Ленивый `EnsureMounted`.
- **Хоткей** `[` (`CloudyNavigatorHotkey`, `Keyboard.current` мимо InputBindings): `CanToggle` = сеть + локальный игрок + не печатает в uGUI/TMP-поле. **Проверки открытого диалога нет** (см. 01).
- **Данные**: `CnDataFeed` — только чтение клиентских снапшотов → плоские struct-проекции (`CnQuestRow`, `CnFactionRow`, `CnNpcRow`, …). `Tick(dt)` — единственный источник времени от хоста; поллинг каскадом (персонаж/квесты каждый кадр, отношения 0.2 с, крафт 0.5 с). `RefreshOnNextTick()`.
- **Запись**: `CnActions` — единственное место игровых `Request*`; возвращает `CnActionResult.Ok/Fail(message)` с честной причиной отказа.
- **Попапы**: `CnPopups` (менеджер) + `CnPopup` (оболочка: scrim, шапка, «Роза течений», кнопка «На станцию», строка сигнала, возврат фокуса, ПКМ/Backspace-назад; Esc попап не закрывает). Секции: Quests, Ship, Bag, Skills, Social, Calendar, Rel, Courses, Customisation, Craft. **Готового `RegisterScreen` нет** — регистрация секции = рецепт из 5 мест (enum, поле+`??=`, `OpenX`, ветка Refresh, курс в `CnCurrentRose` + глиф; ⚠️ глифов `Marks` 7 при 8 курсах).
- **Вид**: `CnStyle` (палитра из `ProjectCMainMenuPalette`, фабрики Label/Control/Tag/Box/Row, гамма-корректные заливки), `CnTip.Hover` + `CnTipCard`, `CnHover`-шина подсветки, `CnMotion.Swap` для смены контента, `CnViewState` — память вида без персиста.

## Паттерн T-CN01 по шагам (переносим на диалог 1-в-1)

**CN → легаси-окно** (`CnActions.OpenCraftingStation`, CnActions.cs:111-129):
1. Найти живую цель (`FindCraftStation` по реестру); вне радиуса — честный `Fail` строкой, без сетевого вызова.
2. **`UIManager.ClosePanel("CloudyNavigator")` сначала** (PanelSettings CN=200 поверх окна 0, иначе накроет и съест ввод).
3. Диплинк в окно: `CraftingWindow.Instance.OpenAt(stationNetId, recipeId)` — публичный метод, резолвит конфиг, показывает, подписывается, выбирает рецепт (раньше `SelectRecipe` был приватным; диплинк = сделать его публичным с контрактом).

**Легаси-окно → CN** (`CraftingWindow.OpenNavigatorCraft`, :620-630):
4. `FindObjectOfType<CloudyNavigatorHost>()` (единственная обратная ссылка `_Project → мод`) → `host.Show()` → `host.Window.OpenCraftSection(focusItemName)` → `CnPopups.OpenCraft`. Контекст — примитивом (фокус-строка поиска).

**Обратные кнопки в легаси-окне** (K1/K4 в крафте):
5. K4 «В навигаторе» — контекстная кнопка в карточке, видна только в релевантном состоянии (неизвестный рецепт).
6. K1 «карта» — `ChartMarkManager.AddMark(pos, Destination, label)` + `ChartWindow.FocusWorld/SetOpen` (метка едет с floating origin сама).

**Данные** (`ReadCrafting` в CnDataFeed, поллинг 0.5 с):
7. Только существующие клиентские снапшоты; живые позиции по netId каждый опрос (FO-safe, ребейз чинится ≤0.5 с); без новых RPC. Матрица статусов в панели с приоритетом действия (нет знания → нет INT → далеко → можно).

## Эталон OpenX (CnPopups.cs:181-187, крафт)

```csharp
_craft ??= new CnCraftPanel(_actions, Report, _tip, _motion);
_section = Section.Craft;
_craft.Open(focusItemName);
_popup.Show("Крафт", "Чертежи · станции · где скрафтить", _craft.Build(), ResetSection, 8);
```

Публичный диплинк в окне: `CloudyNavigatorWindow.OpenCraftSection(focusItemName)` (:103-106) — зеркало для будущего `OpenDialogSection(ctx)`.

## Git

Фундамент CN: `ac870d066`…`12453ccf6` (шаги 0–9, 2026-10-29). Редизайн крафта: `b2054e7fe`…`60eb8bf42` + полировки. Интеграция: `f13fe4d8c` T-CN01 CN→крафт (+1966, 11 файлов), `b6113214c` обратные переходы (+84, 2 файла).

## Чек-лист для диалога как секции CN

1. Enum `Section.Dialog`, поле+`??=` панели, `OpenDialog(ctx)`, ветка в `Refresh`, курс в `CnCurrentRose.Courses` (+8-й глиф в `Marks`), публичный `OpenDialogSection` в `CloudyNavigatorWindow`.
2. Переход CN→диалог: сначала закрыть CN из стека, потом показать диалог.
3. Фокус: `CnPopup.Show` фокусит кнопку закрытия — первый ответ диалога фокусить вручную в `panel.Open`; элементы диалога строго внутри тела попапа (FocusIn-trap).
4. Свои хоткеи диалога обязаны проверять фокус текстового поля (гарды в CN уже есть).
5. Esc закрывает весь CN — если нужен Esc=шаг назад по дереву диалога, это отдельная логика (стандартное поведение не перехватывать молча).
