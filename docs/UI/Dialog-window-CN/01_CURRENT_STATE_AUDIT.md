# 01 — Текущее состояние: диалог NPC и Cloud Navigator

Статус: снимок ДО интеграции T-DCN01 (фазы P1–P4 устранили конфликты §3 и дыру контекста DTO; актуальное состояние — README.md).
Метод: чтение `.unity/.prefab/.uxml/.uss/.cs` текстом по репозиторию. Unity/Play Mode не запускался.

## 1. Диалоговое окно NPC — UI Toolkit, без префаба

- Код: `Assets/_Project/Quests/UI/DialogWindow.cs` (1964 стр., `ProjectC.Quests.UI`, `[RequireComponent(typeof(UIDocument))]`).
- Ассеты: `Assets/_Project/Quests/Resources/UI/DialogWindow.uxml` (130 стр.), `DialogWindow.uss` (753 стр.), `DialogPanelSettings.asset` (sortingOrder 0).
- Размещение: scene-placed GO **`[QuestClientState]`** в `BootstrapScene.unity:2488` (единственное место в проекте). В `WorldScene_0_0` отсутствует.
- Живёт через смену сцен: `QuestClientState.Awake` → `DontDestroyOnLoad`.
- `EnsureBuilt()` заново клонирует UXML в `CloneTree()`, добавляет USS, применяет `GameplayUiFont.ApplyTree`, растягивает fullscreen-root и прячет (`display:None`, picking Ignore).
- Singleton: `DialogWindow.Instance`; дубликат уничтожается целиком.

### Что уже есть внутри диалога (UXML)

```
dialog-root (backdrop)
└── workspace (row)
    ├── panel 800×560: npc-name, npc-attitude, service-switcher (both/shop/smith),
    │   text-scroll (typewriter), options-scroll (кнопки строятся кодом), toast
    ├── merchant-panel 640×560 (скрыта): credits/slots/rep, buy/sell, search,
    │   categories, items, detail-box, qty controls, trade-action
    └── blacksmith-panel 640×560 (скрыта): search, categories, tiers,
        pay modes, preview-box, upgrade-btn
```

Режимы Both / MerchantOnly / BlacksmithOnly переключает код (`ServiceLayoutMode`, `.dialog-panel-narrow` 470px / `-compact` 350px).

### Открытие / закрытие

- Открытие — **только по серверному шагу**: `QuestClientState.OnDialogStepReceived` → `HandleStepReceived` → `Show()`; `step.isEnd` → `Close()`.
- `Show()`: root Flex + picking Position, курсор свободный.
- `Close()`: root прячется, курсор лочится (если сеть слушает и не открыта `CommPanelWindow`). **`Close()` не знает про Cloud Navigator.**
- Esc обрабатывает сам диалог в `Update()` (поллинг) → `EndConversation()`. В стек `UIManager` диалог **не зарегистрирован**; UIManager знает о нём только хардкод-веткой `IsAnyExternalWindowOpen()` (`Assets/_Project/Scripts/UI/UIManager.cs:268-274`).
- Backdrop-клик диалог не закрывает (нет обработчика) — клик вне панели глотается fullscreen-root.
- Клик по тексту / клавиша F — пропуск typewriter.

## 2. Cloud Navigator — UI Toolkit, дерево строится кодом

- Префаб: `Assets/Aura/Mods/ProjectCCloudyNavigator/Prefabs/CloudyNavigatorUI.prefab` (1 GO, детей нет).
  Компоненты: `UIDocument` (PanelSettings `CN_PanelSettings`, sortingOrder 200; UIDocument 20), `CloudyNavigatorHost` (USS `CN_Window.uss`, 5271 стр.), `CloudyNavigatorHotkey` (клавиша `[`).
- UXML отсутствует: всё дерево строит `CloudyNavigatorWindow.Mount()` кодом (`CnStyle`-фабрики).
- В сцене: PrefabInstance в корне `BootstrapScene` (:3657). В `WorldScene_0_0` отсутствует.
- **DDOL нет** — живёт только потому, что BootstrapScene не выгружается; singleton-защиты нет.

### Структура экрана (один thorough экран + попапы)

- `cn-root` fullscreen:
  - левая колонка `CnStationView`: календарь-прибор, STR/DEX/INT, кольцо экипировки, кредиты, модули корабля, `CnSkillsView` (соцграф), блок репутации (клик → попап отношений);
  - центр `CnMainView`: шапка + кнопка курса, строка «СЕЙЧАС», `CnLinesView` (ленты линий/заданий), `CnDockView` (док);
  - правая колонка `CnAltRailView`: альтиметр;
  - `CnPopup` — единая оболочка попапов (scrim закрывает только попап, крестик, ПКМ по пустому месту; Esc закрывает весь CN);
  - слои drag&drop, подсказок, движения.
- Попапы: Courses, Quests, Ship, Bag, Skills, **Social**, Calendar, Rel, Customisation, **Craft** — каждый своей панелью внутри одной оболочки.

## 3. Подтверждённые конфликты (главный предмет переделки)

1. **CN и диалог могут быть открыты одновременно** — запретов нет ни в одну сторону. CN рисуется поверх (PanelSettings 200 > 0), диалог остаётся `IsOpen` и невидим под вуалью CN; серверный разговор не прерван.
2. **Esc при обоих открытых закрывает оба окна в том же кадре**: UIManager (стек, exec-order −200) закрывает CN, а собственный поллинг Esc диалога завершает разговор на сервере. Вместо ожидаемого «сначала верхнее окно».
3. **Курсор**: закрытие любого окна лочит курсор, не зная о втором открытом окне. Диалог знает только про `CommPanelWindow`.
4. Диалог не в стеке `UIManager.OpenPanel` (CN там с priority 60) — Esc-роутинг/приоритеты идут хардкодом.
5. CN↔CharacterWindow(P) взаимоисключение есть в обе стороны; CN↔Dialog — нет.

## 4. Что уже общее и переиспользуемо

- `UIManager.OpenPanel/ClosePanel/IsPanelOpen` + `IsGameplayInputBlocked()` — единый гейт ввода; CN уже подключён, диалог — нет.
- UIManager автоматически вешает hover/press/click-звуки на все Button/Toggle/Slider/Dropdown в UITK-деревьях — новоявленные элементы обоих окон озвучатся бесплатно.
- Диалог: `GameplayUiFont` (Resources `UI/GameplayAlphabet`). CN: свой шрифт `ProjectCMainMenuFonts` через `CnStyle.ApplyFont`. При унификации шрифт выбирается один.
- CN: фабрики `CnStyle` (Label/Control/Box/Row/...), палитра `ProjectCMainMenuPalette`, гамма-корректные заливки.
- В проекте есть неиспользуемая дизайн-система `Assets/_Project/UIv2/DesignSystem/Components/` (DS_Button/Modal/Input/TabBar/Toast/Badge/Avatar/EmptyState) — ни диалог, ни CN её не используют; кандидат на рассмотрение, не обязательство.

## 5. Открытые вопросы (ждут оставшиеся ресерчи)

- Полная карта точек входа в диалоги (кто/откуда открывает, серверные шаги, граф реплик).
- Эталонный паттерн T-CN01: как именно Craft встроен в CN единым экраном (`CnCraftPanel`, диплинки, обратные переходы) — переносим на диалог.
- Какие данные квестов/фракций/отношений реально доступны API для обвязки диалога вокруг (vs. заглушки).
- Целевой UX единого экрана «диалог + CN-контекст» и поэтапный план с коммитами.

## Инвентарь ключевых файлов

| Назначение | Путь |
|---|---|
| Диалог (код) | `Assets/_Project/Quests/UI/DialogWindow.cs` |
| Диалог (UXML/USS) | `Assets/_Project/Quests/Resources/UI/DialogWindow.uxml` / `.uss` |
| Клиент квестов (DDOL) | `Assets/_Project/Quests/Client/QuestClientState.cs` |
| CN префаб | `Assets/Aura/Mods/ProjectCCloudyNavigator/Prefabs/CloudyNavigatorUI.prefab` |
| CN хост/хоткей | `Assets/Aura/Mods/ProjectCCloudyNavigator/Scripts/CloudyNavigatorHost.cs`, `CloudyNavigatorHotkey.cs` |
| CN окно/попапы | `…/Scripts/CloudyNavigatorWindow.cs`, `Scripts/UI/CnPopup.cs`, `CnPopups.cs`, `CnStyle.cs` |
| CN стили | `Assets/Aura/Mods/ProjectCCloudyNavigator/UI/CN_Window.uss` |
| Общий UI-менеджер | `Assets/_Project/Scripts/UI/UIManager.cs`, `GameplayUiFont.cs` |
| Сцена | `Assets/_Project/Scenes/BootstrapScene.unity` (оба окна живут здесь) |
