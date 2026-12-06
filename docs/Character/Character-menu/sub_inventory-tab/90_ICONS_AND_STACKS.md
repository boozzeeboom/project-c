# Инвентарь: иконки предметов + реальные стаки

**Дата:** 2026-12-07
**Тикеты:** `T-INV-STACK01` (стаки), `T-INV-ICON01` (иконки)
**Скоуп:** `CharacterWindow` (меню на `P`) — все под-вкладки; серверный инвентарь; persistence.

---

## 1. Проблема

### 1.1 Иконки

- В меню персонажа (`P`) иконки предметов не отображались **ни в одной** под-вкладке:
  инвентарь, «Персонаж» (одежда/модули), «Знания» (фракции/навыки/рецепты),
  «Корабли» (груз).
- Причины (найдены и подтверждены в Editor):
  1. **Сломанная загрузка USS.** `Resources.Load<StyleSheet>("UI/CharacterWindow")`
     возвращает **inline-под-ассет UXML** (`name="inlineStyle"`, 8 правил), а **не**
     `CharacterWindow.uss` (249 правил). Если сериализованное поле `characterWindowUss`
     пустое — стили не применяются вообще: `.inventory-icon` остаётся `0×0`,
     `.inventory-row` — без `flex-direction: row`. То же для `InventoryWheel`
     (TAB-колесо). Проверено изолированным EditorWindow-пробником:
     `icon.resolvedStyle.width = 560, height = 0`.
  2. **Нет единого резолвера `ItemData`.** Код брал `ItemData` через
     `InventoryClientState.GetItemDefinition()` → `InventoryServer.Instance`
     (мог быть `null` в момент `bindItem`). В остальных вкладках резолвера не было.
  3. **У иконок не было правил масштабирования** в USS: спрайты 1024×1024 рисовались
     без `-unity-background-scale-mode`, из-за чего картинка обрезалась/не вписывалась
     в 24×24 бокс.
  4. В под-вкладках (одежда, модули, знания, груз) **не было создано ни одного**
     `VisualElement` под иконку — показывать было нечего.

### 1.2 Стаки

- `InventoryData` хранил **плоский `List<int> ids` на тип** — каждая единица предмета
  занимала отдельный слот, `quantity` в snapshot всегда `= 1`.
- Клиентский UI «склеивал» одинаковые `itemId` в одну строку (`×N`) — это была
  **косметическая** группировка. Сервер по-прежнему видел N отдельных слотов,
  поэтому:
  - дроп из такой строки выбрасывал ровно 1 шт.;
  - «разделить стак» было невозможно — делить было нечего;
  - `maxStack` из `ItemData` нигде не использовался.

---

## 2. Решение

### 2.1 Единый резолвер иконок

Новый файл: `Assets/_Project/Scripts/UI/Client/CharacterWindow/ItemIconResolver.cs`

```
ItemIconResolver
├─ GetDefinition(int itemId, ItemType type = Resources, string name = null) : ItemData
├─ GetDefinitionByName(string name) : ItemData
├─ GetIcon(...) : Sprite
├─ Apply(VisualElement el, int itemId, ItemType type, string name = null)
└─ Invalidate()   // сброс кэшей (reload ресурсов)
```

Порядок резолва `itemId → ItemData`:

1. `ItemRegistry` (Resources/Items/Data/ItemRegistry) — единый источник ID.
2. `InventoryWorld.Instance` (host/server) — runtime-регистрация экипировки.
3. `InventoryServer.Instance.GetCachedDefinition` — серверный кэш.
4. По `itemName` из DTO — индекс `Resources.LoadAll<ItemData>("Items")` (+ `"Equipment"`).
5. Fallback: иконка категории (`ItemType`) — первый `ItemData` этого типа с иконкой.

Все UI-вкладки используют только `ItemIconResolver`, поэтому иконка не зависит от
того, успел ли `InventoryServer` инициализироваться.

USS: для всех иконочных боксов добавлено
`-unity-background-scale-mode: scale-to-fit;` (иконка вписывается, не кропается).
Пустой слот помечается классом `icon-empty` (рисует нейтральную заглушку).

Где иконки появились:

| Вкладка | Элемент | Источник |
|---|---|---|
| Инвентарь | `.inventory-icon` в строке + `inventory-detail-icon` в панели описания | `ItemIconResolver` по `itemId` |
| Инвентарь (TAB-колесо) | `.sublist-row-icon` | `ItemIconResolver` |
| Персонаж | `.equip-slot-icon` в строках Одежда/Модули | `EquipRow.Data` (точное `ItemData`) |
| Персонаж (навыки) | `.knowledge-icon` в `skill-row` | `SkillNodeConfig.icon` |
| Знания | `.knowledge-icon` (фракции, навыки, рецепты) | `FactionDefinition.iconSprite`, `SkillNodeConfig.icon`, `RecipeData.Icon` |
| Корабли | `.ship-cargo-icon`, `.ship-module-icon` | по имени предмета/модуля |

> Квесты и контракты: в проекте нет per-quest/per-contract иконок (только
> `Icon_QuestState_*` вне Resources) — поэтому там иконки не добавлялись.

### 2.2 Стаки на сервере

`InventoryData` получает параллельные списки количеств **на каждый не-Key тип**:

```
_resourceIds : List<int>   // id стека (порядок = порядок слотов)
_resourceQtys: List<int>   // количество в стеке (1..maxStack)
```

Правила:

- `AddItem(type, itemId, qty, maxStack)` — сначала доливает в существующий стек,
  у которого `qty < maxStack`, остаток кладёт новым стеком/стеками.
- Key-предметы (`ItemType.Key`) — **всегда 1 шт.** (уникальный `instanceId`),
  их стаки запрещены.
- `TotalCount` остаётся **числом занятых слотов** (лимит `maxSlots` работает по слотам).
- `CountOf(itemId)` теперь суммирует **количества**, а не записи (квесты/крафт видят
  реальное число предметов).
- `RemoveItems` списывает из стеков с конца (как и раньше), уменьшая `qty` и удаляя
  опустевшие стеки.
- `BuildSnapshot` отдаёт **одну DTO на стек** с реальным `quantity` и `slotIndex`.
- Persistence (`InventorySaveData`): параллельные `resourceQtys[]…techQtys[]`.
  Обратная совместимость: старые файлы без количеств → каждый id = 1 шт.

Новые операции:

| RPC | Сервер | Смысл |
|---|---|---|
| `RequestSplitRpc(slotIndex, amount)` | `TrySplit` | отделить `amount` шт. из стека в **новый слот** (для Shift/Ctrl+ЛКМ) |
| `RequestDropRpc(slotIndex, quantity, …)` | `TryDrop` | выбрасывает `quantity` шт. из стека; опустевший стек удаляется |
| `RequestPickupRpc(…, quantity)` | `TryPickup` | подбирает стек целиком (дропнутый стак не «теряет» остаток) |

`PickupItem.quantity` + `PickupItemNetworkState.Quantity` — выброшенный стак
подбирается тем же количеством (иначе остаток исчезал бы).

### 2.3 UI: стаки и разделение

`InventoryTab`:

- **Убрана косметическая группировка по `itemId`** — теперь **одна строка = один слот/стек**.
  Сортировка по `(ItemType, displayName, slotIndex)` стабильна.
- В строке: иконка, имя, тип, `×{quantity}` (для 1 шт. — пусто, чтобы не шуметь).
- **Shift + ЛКМ** по строке → разделить стек пополам (`amount = qty / 2`).
- **Ctrl + ЛКМ** по строке → отделить 1 шт. (`amount = 1`).
- Обычный ЛКМ — выделение (как раньше), кнопки НАДЕТЬ/БРОСИТЬ работают по `slotIndex`.
- **Попап наведения** (`.inv-tooltip`): иконка 44×44, имя, тип, `×N`, вес (1 шт. и итого),
  и подсказки:
  - `ЛКМ — выбрать`
  - `Shift + ЛКМ — разделить пополам`
  - `Ctrl + ЛКМ — отделить 1 шт.`
  - (если стек неделим: `Shift/Ctrl — только для стопок`)

Попап живёт в корне окна (absolute), позиционируется рядом с курсором, скрывается по
`PointerLeave`, не перехватывает клики (`pickingMode = Ignore`).

---

## 3. Файлы

**Новые**

- `Assets/_Project/Scripts/UI/Client/CharacterWindow/ItemIconResolver.cs`
- `docs/Character/Character-menu/sub_inventory-tab/90_ICONS_AND_STACKS.md` (этот файл)

**Изменённые**

- `Assets/_Project/Scripts/Core/InventoryData.cs` — количества стеков, API.
- `Assets/_Project/Items/Core/InventoryWorld.cs` — стаки, `TrySplit`, `TryDrop(quantity)`,
  `BuildSnapshot`, `CountOf`, `RemoveItems`, `BuildServiceItemCounts`.
- `Assets/_Project/Core/JsonInventoryRepository.cs` — qty-списки + миграция.
- `Assets/_Project/Items/Network/InventoryServer.cs` — `RequestSplitRpc`, quantity в pickup.
- `Assets/_Project/Items/Client/InventoryClientState.cs` — `RequestSplit`, quantity в pickup,
  fallback `GetItemDefinition` → `ItemRegistry`.
- `Assets/_Project/Items/Dto/InventoryResultDto.cs` — поле `quantity`.
- `Assets/_Project/Scripts/Core/PickupItem.cs` — `quantity` + передача в pickup.
- `Assets/_Project/Items/Network/PickupItemNetworkState.cs` — `NetworkVariable<int> Quantity`.
- `Assets/_Project/Scripts/UI/Client/CharacterWindow/InventoryTab.cs` — строки=стеки,
  split-жесты, тултип, иконки, detail-pane иконка/qty.
- `Assets/_Project/Scripts/UI/Client/CharacterWindow.cs` — фикс загрузки USS
  (`LoadCharacterWindowStyleSheet`), иконки одежды/модулей/навыков/знаний, `EquipRow.Data`.
- `Assets/_Project/UI/Client/InventoryUI.cs` — фикс загрузки `InventoryWheel.uss`, иконки.
- `Assets/_Project/Scripts/UI/Client/CharacterWindow/MyShipsTab.cs` — иконки груза/модулей.
- `Assets/_Project/UI/Resources/UI/CharacterWindow.uxml` — `inventory-detail-icon`/`-qty`.
- `Assets/_Project/UI/Resources/UI/CharacterWindow.uss` — правила иконок и тултипа.
- `Assets/_Project/UI/Resources/UI/InventoryWheel.uss` — scale-mode для `.sublist-row-icon`.
- `Assets/_Project/Editor/Localization/LocalizationTableRepair.cs` — новые ключи (fallback).

---

## 4. Проверка (ручная, пользователь)

1. **Компиляция:** Console → 0 errors.
2. **Иконки:** `P` → ИНВЕНТАРЬ: в каждой строке видна иконка; выбрать предмет → иконка
   в панели описания справа.
3. **Одежда/Модули:** `P` → ПЕРСОНАЖ — у надетых предметов иконки.
4. **Знания:** `P` → ЗНАНИЯ — иконки фракций / навыков / рецептов.
5. **Корабли:** `P` → КОРАБЛЬ — иконки в списке груза и модулей.
6. **Стаки:** подобрать 2+ одинаковых предмета (например, Brass Sheet, maxStack=50) →
   одна строка `×N`, а не N строк.
7. **Разделение:** `Shift + ЛКМ` → появляются два стека (N/2 и остаток);
   `Ctrl + ЛКМ` → из стека выделяется 1 шт. отдельным слотом.
8. **Тултип:** навести на строку → попап с именем/весом/подсказками по жестам.
9. **Дроп:** БРОСИТЬ из стека `×5` → в мире лежит предмет, при подборе возвращается 5 шт.
10. **Persistence:** перезайти (Stop → Play) → количества стеков сохранились.

---

## 5. Проверено в Editor (без Play Mode)

Автоматические прогоны через Unity Editor (Anklebreaker MCP, `unity_execute_code`):

1. **Математика стаков** (`InventoryData`):
   `120 × AddItem(maxStack=50)` → `[50][50][20]`, `TotalItemQuantity=120`;
   `RemoveQuantityAt` с конца → 50 в одном стеке; `SplitStack(0, 25)` → `[25][25]`.
2. **Серверный сценарий** (`InventoryWorld` + `JsonInventoryRepository`):
   5 подборов → 1 стек ×5; `TrySplit(2)` → `[3][2]`; `TryDrop(2)` → `[1][2]`,
   `result.quantity=2`; повторный `TryPickup(2)` → `[3][2]` (слияние);
   `RemoveItems(4)` → осталось 1.
3. **Резолвер иконок**: `GetDefinition`/`GetIcon` без сети → `Mezium → Icon_Cat_Meziy`;
   `GetSkillIcon("social_basic_talk")`, `GetRecipeIcon("recipe_arm_agrav_chest")`,
   `GetFactionIcon("Bandits")` → все спрайты найдены.
4. **Визуальная проверка CSS**: временный EditorWindow с реальным `CharacterWindow.uss`
   показал иконки 24×24 в строках, иконку в detail-pane и попап с подсказками.

## 6. Риски / открытые вопросы
- `EquipmentServer` регистрирует экипировку в runtime-базе с собственными id — для таких
  предметов `ItemIconResolver` падает в поиск по имени (DTO всегда несёт `itemName`).
- Старый сейв без `*Qtys` читается как «все по 1 шт.» — потерянных предметов нет.
- `maxStack` берётся из `ItemData`; предметы вне базы (не найдены) считаются
  non-stackable (`maxStack = 1`).
- Ключи (`ItemType.Key`) намеренно не стакаются: у каждого свой `KeyRodInstance`.
- Drag-and-drop между слотами по-прежнему TODO (отдельный тикет) — сейчас разделение
  через Shift/Ctrl+ЛКМ.
