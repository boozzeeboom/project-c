# Crafting System & Recipe Knowledge — Архитектура и Гайд по созданию контента (`T-CRAFT-REV01`)

> **Актуально на:** 2026-12-06
> **Код:** `Assets/_Project/Scripts/Crafting/`, `Assets/_Project/Scripts/Knowledge/`, `Assets/_Project/Editor/Crafting/CraftingContentBuilder.cs`
> **Ассеты:** `Assets/_Project/Resources/Crafting/Recipes/` (28 рецептов), `Assets/_Project/Resources/Crafting/Stations/` (5 станций)
> **Сцена:** `Assets/_Project/Scenes/World/WorldScene_0_0.unity` (рядом с `NPC/[Mira]`)

---

## 1. Обзор актуальной архитектуры

Система крафта в **Project C: The Clouds** — серверно-авторитетная (`Server-Authoritative`) ремесленная подсистема, тесно связанная с:
1. **Системой Знаний (`ProjectC.Knowledge` / `CraftingWorld._knownRecipes` / `RecipeKnowledgeClientState`)**:
   - **По умолчанию все рецепты закрыты для игрока** — пока `recipeId` не открыт в знаниях игрока, чертёж скрыт в рабочем списке станции и защищён серверным гейтом в `CraftingServer.StartCraftRpc`.
   - При смерти игрока знания рецептов могут частично теряться (`QuestWorld.ApplyDeathKnowledgeLoss`), но высокий **Интеллект (`INT`)** защищает память и снижает шанс потери.
2. **Характеристикой Интеллект (`INT`, `ProjectC.Stats`)**:
   - **Гейт сложности чертежа (`RecipeData.RequiredIntelligenceTier`)**: сложные чертежи (композит, антигравиевые клинки и нагрудники, нейро-импланты) требуют минимального тира Интеллекта (`INT Tier 0..3+`).
   - **Скорость сборки**: эффективный `INT` (+ импланты типа `Processor`) ускоряет крафт (`+1%` скорости за каждую единицу `INT` сверх 10, до `+100%`).
   - **Прогрессия `INT`**: завершение каждого крафта публикует `CraftingCompletedEvent` в `WorldEventBus`, начисляя XP в `StatType.Intelligence` (+ опциональный `CustomIntXpReward` рецепта).
   - **Генерация случайного качества, редкости и характеристик (`CraftingQualityEngine`)**: при получении готового предмета (`CollectRpc`) сервер генерирует уникальный ролл через `ItemVariationGenerator` с учётом эффективного `INT` игрока.

---

## 2. Генерация случайной редкости, качества и характеристик от `INT`

Класс `Assets/_Project/Scripts/Crafting/CraftingQualityEngine.cs` использует детерминированное ядро `ProjectC.Items.Variation.ItemVariationGenerator` и общий с NPC-кузнецом персистентный реестр `QuestWorld.RegisterCraftedItemVariation`:

### 2.1. Пять тиров редкости при крафте

| Индекс | Тир редкости | Цвет | Доп. аффиксы (`extraRolls`) | Множитель статов (база) | Множитель цены |
|---|---|---|---|---|---|
| 0 | **Обычный** (`common`) | `#B8C0CC` | +0 | ×1.00 | ×1.00 |
| 1 | **Необычный** (`uncommon`) | `#52C48A` | +1 | ×1.15 | ×1.30 |
| 2 | **Редкий** (`rare`) | `#4FA3FF` | +1 | ×1.35 | ×1.70 |
| 3 | **Эпический** (`epic`) | `#B36BFF` | +2 | ×1.60 | ×2.30 |
| 4 | **Легендарный** (`legendary`) | `#FFB020` | +3 | ×1.95 | ×3.10 |

### 2.2. Как `INT` влияет на ролл предмета
- **Смещение весов редкости (`GetAdjustedTierWeights`)**:
  - При `INT = 10 (T0)`: Обычный ~58%, Необычный ~26%, Редкий ~11%, Эпический ~4%, Легендарный ~1%.
  - При `INT = 25 (T3)`: Обычный ~34%, Необычный ~32%, Редкий ~20%, Эпический ~10%, Легендарный ~4%.
  - При `INT = 45 (T7)`: Обычный ~15%, Необычный ~27%, Редкий ~28%, Эпический ~19%, Легендарный ~11%.
- **Количество случайных модификаторов (`minRolls..maxRolls`)**: растёт от `1..2` на начальном `INT` до `2..4` (+ `extraRolls` от выпавшей редкости).
- **Пул модификаторов (`BuildCraftingModifiers`)**:
  - **Оружие (`WeaponItemData`)**: `Закалённый` (+урон), `Калиброванный` (+шанс крита), `Дальнобойный` (+дальность), `Надёжный` (+прочность), `Силовой` (+СИЛ), `Сбалансированный` (+ЛОВ), `Резонансный` (+ИНТ), `Облегчённый` (−вес), `Мастерский` (+ценность).
  - **Броня и одежда (`ClothingItemData`)**: `Бронированный` (+защита), `Стремительный` (+скорость движения), `Надёжный` (+прочность), `Силовой` (+СИЛ), `Сбалансированный` (+ЛОВ), `Резонансный` (+ИНТ), `Облегчённый` (−вес).
  - **Импланты и гаджеты (`ModuleItemData`)**: бонусы к ИНТ, ЛОВ, СИЛ, прочности и ценности.
- **Боевая и статовая интеграция**:
  - `EquipmentWorld.GetEquipStatBonuses` учитывает сгенерированные бонусы `strengthMilli`, `dexterityMilli`, `intelligenceMilli` надетых предметов.
  - `PlayerTarget.GetArmorDefense` учитывает сгенерированный `finalStats.armor` на всех слотах брони.
  - `WeaponDamageSource` учитывает сгенерированный `finalStats.damage`, `critChance` и `rangeMilli` оружия в руках игрока.

---

## 3. Все способы открытия знаний рецептов

По умолчанию игрок не знает ни одного рецепта (`KnownRecipeIds` пуст). Рецепт открывается четырьмя способами:

### Способ 1. Через диалог с NPC (`DialogueActionType.UnlockRecipe`)
- В `DialogueEdge.action` или `DialogueNode.onEnterActions` выберите `Action = UnlockRecipe`.
- Перетащите `RecipeData` в поле `Recipe (drag .asset)` ИЛИ укажите в `stringParam`:
  - одиночный `recipeId` (например, `recipe_wpn_sword_steel`),
  - список через запятую (`recipe_copper_ingot,recipe_iron_ingot`),
  - или `"all"` — чтобы открыть сразу все зарегистрированные рецепты.
- Для сброса всех знаний рецептов (для тестирования закрытости по умолчанию) используйте `Action = ResetRecipes`.

### Способ 2. Награда за завершение квеста (`QuestUnlockType.Recipe`)
- В ассете `QuestDefinition` → секция `Rewards` → `🔓 Unlocks` добавьте запись с типом `Recipe`.
- Перетащите ассет `RecipeData` в поле объекта (или укажите строковый `Recipe ID`).
- При сдаче квеста (`QuestWorld.ApplyQuestRewards`) рецепт автоматически открывается, сохраняется и отправляется клиенту с показом `KnowledgeToast`.

### Способ 3. Пересечение / исследование зоны или чтение стенда (`KnowledgeRevealTrigger`)
- Добавьте на объект с `Collider (isTrigger = true)` компонент `KnowledgeRevealTrigger`.
- Перетащите нужные ассеты `RecipeData` в массив `recipesToReveal`.
- Когда игрок входит в триггер (корректно работает и для Хоста `clientId == 0`, и для клиентов в мультиплеере), вызывается `KnowledgeManager.Instance.UnlockAll`.

### Способ 4. Подбор или получение предмета со знанием (`ItemData.unlocksKnowledgeOnPickup` / `RecipeData.KnowledgeUnlockItem`)
- В любом предмете `ItemData` в массиве `Unlocks Knowledge On Pickup` укажите рецепты `RecipeData` (или в самом `RecipeData` укажите `Knowledge Unlock Item`).
- Как только предмет попадает в инвентарь игрока (подбор в мире через `E`, взятие из сундука, награда), `InventoryWorld.PublishItemAdded` автоматически открывает знание связанного рецепта.

---

## 4. Как создавать новые рецепты и крафт-столы

### 4.1. Создание нового рецепта (`RecipeData`)
1. В окне Project нажмите `Create → Project C → Crafting → Recipe` и сохраните ассет в `Assets/_Project/Resources/Crafting/Recipes/Recipe_<Name>.asset`.
   *(Важно: все рецепты должны лежать в `Resources/Crafting/Recipes/`, чтобы `CraftingWorld` на сервере и `RecipeClientRegistry` на клиенте подхватывали их автоматически).*
2. Заполните поля в Инспекторе:
   - `_recipeId`: уникальный строковый ID (например, `recipe_wpn_spear_steel`).
   - `_displayName`, `_icon`, `_description`, `_category` (`Weapon`, `Armor`, `Module`, `Gadget`, `Material`, `Ship`).
   - `_ingredients`: массив входных предметов `ItemData` и их количество (`quantity`). Без дубликатов одного и того же предмета.
   - `_outputs`: массив выходных предметов `ItemData` и их количество.
   - `_craftSeconds`: базовое время крафта в секундах.
   - `_requiredIntelligenceTier`: минимальный тир Интеллекта (`0..10`).
   - `_customIntXpReward`: дополнительный XP в Интеллект при сборе изделия.
   - `_knowledgeUnlockType`, `_knowledgeUnlockId`, `_knowledgeUnlockDescription`, `_knowledgeUnlockItem`: описание и источник открытия знания.

### 4.2. Создание нового крафт-стола (`CraftingStationConfig` + объект на сцене)
1. Создайте конфиг `Create → Project C → Crafting → Station Config` в `Assets/_Project/Resources/Crafting/Stations/Station_<Name>.asset`.
2. Укажите `_displayName`, `_description`, `_stationType` (`CraftingTable`, `Forge`, `Loom`, `Alchemy`, `Shipyard`), `_craftSpeedMultiplier`, `_interactRadius` и список `_allowedRecipes`.
3. На рабочей сцене (`WorldScene_0_0`) создайте объект стола **внутри `WorldRoot_0_0`** с компонентами:
   - `NetworkObject`
   - `BoxCollider` (`isTrigger = true`, размер ~`2.6 × 2.4 × 2.6`)
   - `CraftingStation` (привяжите созданный `CraftingStationConfig` в поле `_config`)
   > Для 5 существующих станций готовые префабы уже собраны:
   > `Assets/_Project/Prefabs/Stations/Crafting/Station_*.prefab` — их можно ставить
   > вместо куба-заглушки (компоненты и `_config` внутри). Пересборка/проверка:
   > `ProjectC → Crafting → Stations → 1. Import Station FBX & Build Prefabs` и
   > `2. Validate Station Prefabs`. Подробности — `docs/Crafting_system/STATIONS_ART.md`.
4. Поскольку на столе есть `NetworkObject`, обязательно выполните:
   `ProjectC → World → Floating Origin → Bake Pilot Catalog (Preview + Apply)` → **«Ребейк (сделать всё автоматически)»**.

### 4.3. Звуки крафт-столов и отладка в F11 (`T-CRAFT-AUDIO01`)
Звуковые клипы лежат в `Assets/_Project/Resources/Audio/Crafting/` (MP3, импорт PCM / Decompress On Load / preload / mono):
- `Crafting_Open_<Type>.mp3` — звук открытия стола (F). Типы: `Workbench`, `Forge`, `Loom`, `TechLab`, `Shipyard`.
- `Crafting_Work_<Type>.mp3` — зацикленный рабочий цикл стола во время `InProgress`.
- `Crafting_Complete.mp3` — завершение сборки; `Crafting_Denied.mp3` — отказ/нехватка компонентов.

Маппинг `StationType → суффикс`: `CraftingTable → Workbench`, `Forge → Forge`, `Loom → Loom`, `Alchemy → TechLab`, `Shipyard → Shipyard`.

Клипы назначаются в `CraftingStationConfig` (`_openSound`, `_workLoopSound`). Если поля пусты, `CraftingStationAudio` сам подхватывает клип по типу станции из `Resources/Audio/Crafting/`. Переназначение после пересборки конфигов:
`ProjectC → Crafting → Assign Station Audio (Open + Work Loop)` (`Assets/_Project/Editor/Crafting/AssignCraftingStationAudio.cs`).

`CraftingStationAudio` (авто-синглтон) проигрывает открытие/закрытие окна, петлю во время сборки, звук завершения и отказа; петля останавливается при `Completed`, `Cancelled`, `Interrupted` и после `Collect`.

В F11-тюнере есть секция **«КРАФТ-СТОЛЫ»**:
- `Открытие стола`, `Рабочий цикл (петля)`, `Завершение / отказ` — громкости применяются сразу;
- кнопки прослушивания открытия по каждому типу стола, циклов, завершения и отказа;
- «Сохранить пресет» пишет значения в `AudioMixProfile` (`craftingOpenVolume`, `craftingLoopVolume`, `craftingDoneVolume`) и PlayerPrefs; `AudioMixDefaultsApplier` применяет их в билде.

---

## 5. Каталог созданных крафт-столов и рецептов у `NPC/[Mira]` в `WorldScene_0_0`

Для генерации/обновления всего набора в один клик используется меню:
`ProjectC → Crafting → Build All Crafting Content & Place Near Mira (Idempotent)` (`Assets/_Project/Editor/Crafting/CraftingContentBuilder.cs`).

Рядом с `NPC/[Mira]` в `WorldScene_0_0` размещены:
- **`NPC/[RecipeMaster_Ignatius]`** — **Мастер Игнатий (Архивариус Ремесла)**: тестовый и обучающий NPC, у которого в диалоге по кнопкам можно изучить любой отдельный рецепт (разбито по 4 категориям), изучить все 28 рецептов сразу, получить по 5 шт. каждого ресурса для теста крафта или сбросить знания рецептов в закрытое состояние.
- **`WorldRoot_0_0/[CraftingKnowledge_ArchiveStand]`** — исследовательский стенд с `KnowledgeRevealTrigger` (открывает 4 базовых рецепта при подходе).
- **4 специализированных крафт-стола (`WorldRoot_0_0/[CraftingStation_*]`)**:
  1. **`[CraftingStation_Workbench]` — Инженерный Верстак и Плавильня** (6 рецептов: Медный слиток, Железный слиток, Бронзовый слиток, Стальной слиток, Композитный слиток, Ключ-стержень малого судна).
  2. **`[CraftingStation_Weaponsmith]` — Оружейная Наковальня Примума** (8 рецептов оружия: Стальной нож разведчика, Пехотный стальной меч, Бронзовый абордажный топор, Композитная дуэльная рапира, Двуручный меч стражи, Штурмовой стальной арбалет из плеч и ложи, Композитный пневмо-пистолет, Антигравиевый резонансный клинок).
  3. **`[CraftingStation_Armorsmith]` — Бронная и Портняжная Мастерская** (10 рецептов надеваемой брони: Каска рудокопа, Укреплённый рабочий комбинезон, Ботинки со стальным носком, Бронзовая кираса навигатора, Стальной панцирь бастиона, Стальной шлем часового, Наручи ветрового рейнджера, Инженерный ранец Гильдии Мысли, Композитные поножи штурмовика, Антигравиевый нагрудник стратосферы).
  4. **`[CraftingStation_TechLab]` — Лаборатория Имплантов и Антиграва** (4 рецепта: Сенсорный имплант «Базовый дальномер», Нейро-процессор «Мнемонический усилитель», Осколочная фугасная граната, Импульсная антиграв-граната).
