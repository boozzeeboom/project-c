# T-GT01 — Доступность GT-знаний: чертежи станций (end-to-end дизайн)

**Дата:** 11.12.2026 · **Режим:** только дизайн (код/ассеты не правились, Play Mode не запускался, коммита нет).
**Источники:** `Assets/_Project/Scripts/Crafting/{RecipeData,CraftingWorld,CraftingServer}.cs`, `Scripts/Knowledge/KnowledgeManager.cs`, `Items/Core/InventoryWorld.cs`, `Editor/Crafting/{GT01PilotContentBuilder,CraftingContentBuilder,RecipeAuditAndRepair}.cs`, `Trade/**`, `Quests/{Core/QuestWorld,Network/QuestServer,Editor/QuestCsvImporter}.cs`, `docs/dev/gtnh/gt07_spec.json`; подсчёты по ассетам — скриптами (см. §1.6).

**Проблема:** у всех 3139 GT-рецептов `_knowledgeType=Blueprint`, `_knowledgeUnlockId=gt_<станция>`, но `_knowledgeUnlockItem=null` и предмета чертежа не существует. Легальный путь «добыл чертёж → изучил → крафтит» отсутствует; открыть можно только F12-сессией (не пишется в сейв, §1.4).

---

## Вывод (выбранный путь)

**1 предмет на станцию (7 шт.), тип `Blueprint`, изучение — существующим механизмом подбора в инвентарь. Два канала получения: (1) рынок PRIMIUM (все 7, основной), (2) квест Мастера Игнатия `quest_craft_apprentice` (чертёж CR, обучающий). Код рантайма не меняется; правятся билдер + данные.**

Опорный прецедент уже в проекте: 20 чертежей компаньонов (`Item_CompanionBlueprint_*`, Tech, цена 300–1500) открывают по одному рецепту тем же путём. Для GT один предмет открывает всю станцию (57–2316 рецептов).

---

## 1. Как работает знание-предмет сейчас (факты)

### 1.1 Модель данных

`RecipeData.cs:59-66,127-138,172-176`:

| Поле | Значения |
|---|---|
| `_knowledgeUnlockType` (byte) | `0=None` (всегда виден, backward compat), `1=Blueprint`, `2=NpcTeach`, `3=QuestReward`, `4=Station` |
| `_knowledgeUnlockId` (string) | источник: ассет-имя предмета / имя предмета / npcId / questId / станция |
| `_knowledgeUnlockDescription` (string) | подсказка «как узнать» — CraftingWindow показывает её для неизвестного рецепта (`CraftingWindow.cs:2269-2270`) |
| `_knowledgeUnlockItem` (ItemData ref) | предмет-источник знания |

`ItemData` (`Scripts/Core/ItemType.cs:5-20,23-94`): `itemName`, `itemType` (0 Resources, 1 Equipment, 2 Food, 3 Fuel, 4 Antigrav, 5 Meziy, 6 Medical, **7 Tech**, 8 Key), `description`, `icon`, `maxStack`, `weightKg`, `basePrice`, `visualPrefab`, `unlocksKnowledgeOnPickup[]`. Dedicated blueprint-предметы проекта — все `Tech(7)`.

### 1.2 Единственный исполнитель «предмет → знание»

`CraftingWorld.TryUnlockRecipesByItem(clientId, item)` (`CraftingWorld.cs:293-326`) — перебор всех рецептов, два пути матча:

1. **референсный:** `recipe.KnowledgeUnlockItem == item` (точное равенство ассета);
2. **строковый (только для Blueprint):** `KnowledgeUnlockId` == `item.name` (имя ассета) ИЛИ == `item.itemName`, без регистра.

Матч → `UnlockRecipeKnowledge` (`CraftingWorld.cs:220-230`): `HashSet.Add` (идемпотентно, дубли безопасны) + **`PersistRecipeKnowledge` = `QuestWorld.SavePlayer` на КАЖДЫЙ рецепт** (важно для LT, §8). Предмет при этом **не расходуется** — остаётся в инвентаре навсегда (существующая семантика всех blueprint-предметов).

Вызывается из `InventoryWorld.PublishItemAdded` (`InventoryWorld.cs:1011-1025`) на каждое успешное `AddItemDirect` (+ `SendRecipeKnowledgeToClient`, `SavePlayer`). Там же второй путь: `ItemData.unlocksKnowledgeOnPickup` → `KnowledgeManager.UnlockAll`. Для GT **не используем**: у LT это 2316 референсов в ассете предмета; референсный путь рецептов масштабируется без раздутия ассета (прецедент компаньонов: `unlocksKnowledgeOnPickup: []`).

### 1.3 Гейты крафта и клиент

- Серверный гейт: `CraftingServer.cs:328-334` — `IsRecipeKnown` ИЛИ сессионный F12-флаг; отдельно INT-гейт (`:343-350`, чертеж его не обходит).
- Клиент: `RecipeKnowledgeClientState.KnownRecipeIds` ← DTO от сервера; `CraftingWindow.IsKnownClientId` (`:2662-2668`) = серверное знание ИЛИ `AdminRuntimeWindow.OpenAllRecipes`; тост «Открыто знание ×N» — `KnowledgeToast` по diff `OnRecipeKnowledgeUpdated`.

### 1.4 Что такое F12 на самом деле (уточнение к постановке)

F12 «Открыть все рецепты» — **сессионный флаг без записи в сейв**: `CraftingServer._adminOpenAllRecipeClients` (`:755-781`), комментарий `:428` «старт только по админ-флагу НЕ персистим в сейв — F12 остаётся сессионным». После перезапуска GT-рецепты снова закрыты. Персистентно знания пишут только: подбор предмета (§1.2), NPC-диалог (`UnlockRecipe`, в т.ч. кнопка «все» Игнатия → `UnlockAllRecipes`), квест-награда `unlocks[Recipe]` (§3). **Выключение F12 не отзывает уже персистентно открытые знания** (`LockGtRecipes`, `CraftingWorld.cs:278-287`, существует, но вызывающих нет; тоггл F12 лишь снимает флаг).

### 1.5 Старые рецепты: 27 Blueprint + 20 NpcTeach + 1 QuestReward

Подсчитано по диску (`Resources/Crafting/Recipes/`, всего 3189 ассетов = 3139 GT + 48 легаси + 2 не-рецепт `.asset`):

| Группа | Кол-во | UnlockItem | Как выдаётся |
|---|---|---|---|
| Компаньоны (`recipe_companion_*`) | 20 | dedicated `Item_CompanionBlueprint_<X>` (`Resources/Items/Companions/Blueprints/`): `itemName=«Чертёж: …»`, Tech, stack 1, 0.2 кг, **300–1500 CR**, icon/visual `null`, `_knowledgeUnlockId` = имя ассета | **никак**: GUIDы предметов встречаются только в самих рецептах и `ItemRegistry.asset` — ни торговли, ни квестов, ни диалогов (проверено поиском по GUID) |
| Броня/оружие/модуль | 7 | **обычные ресурсы-компоненты**, не чертежи: Brass Sheet, Galvanized Sheet Steel, Technical Carbon Fiber, Sheet/Rod Antigrav, XBOW prod, Archive Book | побочно: любой подбор ресурса учит рецепт; отдельной выдачи нет |
| NpcTeach | 20 | `null`, `_knowledgeUnlockId=npc_recipe_master_ignatius` | диалог Игнатия (см. §4) |
| QuestReward | 1 | `null`, `quest_craft_apprentice` | награда `unlocks[Recipe]` того же квеста |

Вывод: **механизм «предмет-чертёж» в проекте реализован и работает, но канала выдачи у dedicated чертежей нет ни у кого** — GT будут первыми с полным путём.

---

## 2. Торговая система — канал 1 (все 7 станций)

### 2.1 Архитектура (факты)

- **`MarketConfig`** (`Trade/Data/Markets/MarketConfig_*.asset`, 17 шт.) — конфиг рынка локации: `locationId`, комиссии, коридор цен, **`items: List<MarketItemConfig>`** (`itemId`, `definition`, `basePrice`, `initialStock`, `regenPerTick`, `factionRestriction`, `allowBuy/allowSell`).
- **`TradeItemDefinition`** (`Trade/Data/Items/TradeItem_*.asset`, 113 шт.) + **`TradeItemDatabase.asset`** (`allItems`, 113) — UI/вес/объём по строковому `itemId`; серверная логика опирается только на `itemId` (`MarketItemConfig.cs:11-12`), валидатор редактора требует наличия в БД (`MarketConfigEditor.cs:284`).
- **`MarketServer`** (Bootstrap) собирает конфиги из `MarketZone` сцен + ручной список (`MarketConfigCollector`), `TradeWorld.TryBuy` кладёт товар **на склад локации (Warehouse, строковые id)**, не в инвентарь (`TradeWorld.cs:599-674`). Цена: `MarketItemConfig.basePrice` × коридор `[0.5; 5.0]` (`PriceFormula.cs:39-50`) × `buyCommission`; тик рынка 300 с, реген стока — `regenPerTick` от `initialStock`.
- **PRIMIUM** — целевой рынок: `MarketConfig_Primium.asset` (`locationId=PRIMIUM`, 113 товаров, `buyCommission=1.15`, `sellCommission=1.0`, `buyAnyItem=0`), ассет прикреплён в `BootstrapScene` и `WorldScene_0_0`. Прочие конфиги — farm-копии и пустые (`Secundus/Tertius/Quartus` — 0 товаров): **в v1 трогаем только PRIMIUM**.

### 2.2 Мост склад → инвентарь (ключевое место)

Покупка сама по себе знание НЕ открывает. Нужен Exchange/Unpack:

- **`ExchangeWorld.Unpack`** (`Trade/Exchange/Core/ExchangeWorld.cs:104-164`): склад → `AddItemDirect` в инвентарь (→ §1.2, автo-открытие). Резолв предмета — по `ExchangeRateEntry.inventoryItemName == ItemData.itemName` (`ResourceExchangeResolver.cs:85-101`, сравнение после `Trim`, регистр значим).
- Курсы — **`Assets/_Project/Resources/Exchange/DefaultExchangeRate.asset`** (108 записей; сейчас везде `1 коробка = 100 предметов`). Математика курса общая (`inventoryDelta = count/warehouseQty × inventoryQty`), **1:1 поддерживается данными**.
- Тот же курс обслуживает альтернативный путь трюм→инвентарь (`ShipCargoServer.RequestRetrieveFromCargoRpc`); прямой путь для игрока — вкладка Exchange в MarketWindow в той же зоне PRIMIUM (`ExchangeServer.ValidateInZone`).

### 2.3 Ответ: добавить 7 товаров можно правкой данных

**Да.** Нужны: 7 `TradeItemDefinition` (`Trade/Data/Items/TradeItem_gt_*.asset`) + их регистрация в `TradeItemDatabase.allItems` + 7 записей в `MarketConfig_Primium.items` + 7 записей курса 1:1 в `DefaultExchangeRate.asset`. Код не меняется. Ограничения: склад ≤ 50 типов товаров (`Warehouse.cs:57` — 7 чертежей помещаются при условии своевременного Unpack); сток рынка общий для всех игроков; цена дрейфует в коридоре ×0.5–5.0 (типичный тюнинг — §5.2).

---

## 3. Квесты — канал 2

### 3.1 Что умеет QuestReward (`Quests/Quests/QuestReward.cs`, `QuestWorld.ApplyQuestRewards:1778-1897`)

| Поле | Поведение | Пригодность для GT |
|---|---|---|
| `items[]` + `pickupItem` (ref ItemData) | `AddItemDirect` × count → §1.2 | **выбранный путь**: ref надёжнее имени |
| `items[]` + `tradeItemId` (string) | `ResolveItemId`: int → `ItemRegistry.TryGetIdByName` → скан Resources (`QuestWorld.cs:2280-2324`) | работает при точном `itemName` и регистрации в реестре (§6, шаг B4) |
| `unlocks[]` типа `Recipe` | прямой `UnlockRecipeKnowledge(recipeId)` по одному рецепту | только поштучно (прецедент — `quest_craft_apprentice`: ship_key + agrav sword); для станции LT = 2316 записей — **не подходит** |
| `cargoItems[]` | логирует warning и пропускает (`QuestWorld.cs:1849`) | **нельзя** |

### 3.2 CSV `quests_bd_v1.csv` (5050 строк)

Структура: `questId,…,stageNum,stageId,…,objectiveType,objectiveId,itemName,npcId,npcDisplayName,npcFaction,qty,onCompleteActions,rewardCR,rewardRep,rewardItems`. Импортёр (`QuestCsvImporter.cs:556-561`, `706-715`) берёт награды **последней строки квеста**; колонка `rewardItems` — алиас канонической `rewardItem` (`QuestCsvSchema.cs:57`); формат значения: `ИмяПредмета:кол-во;…` → `QuestRewardItem{tradeItemId=имя}` (без `pickupItem`). Т.е. строка вида `…,rewardCR=150,rewardRep=…,rewardItems=Чертёж: Дробильная мельница:1` выдала бы чертёж при turn-in.

**В v1 CSV не трогаем** (решение дизайна): переимпорт перегенерирует все QUEST-ассеты (риск диффа на 5050 строк), резолв по русскому имени хрупок (опечатка = молчаливый пропуск с warning), CSV-импортёр авто-создаёт NPC по `npcId` — конфликт с существующим Игнатием. CSV остаётся documented-опцией для будущей массовой GT-квест-цепочки.

### 3.3 Выбранная квест-точка

Существующий **`quest_craft_apprentice`** («Испытание ремесленника: Закалка ума», редакторский ассет из `CraftingContentBuilder.BuildOrUpdateCraftingQuest`): NPC Игнатий уже размещён у Миры в `WorldScene_0_0`, цель — `TalkToNpc`, `oneShot`, сейчас награда = 150 CR + 2 `unlocks[Recipe]`. В v1 добавляем в `rewards.items[]` один `pickupItem` = чертёж CR (входная станция). Это бесплатно обучает игрока механике «чертёж → знание» до первого похода на рынок; остальные станции — торговля. Расширение до прочих станций = +1 запись в тот же список (когда появится дизайн GT-квест-цепочки).

---

## 4. NPC-обучение — оценка применимости

Настоящий NpcTeach (§1.5) живёт в диалоге Игнатия (`dlg_recipe_master_ignatius.asset`): рёбра `DialogueActionType.UnlockRecipe` (`QuestServer.cs:2101-2132`) — по одному рецепту (`recipeRef`), списком через запятую или `all/*`. Исполнение — цикл `UnlockRecipeKnowledge` с персистом на каждый.

Применимость к GT-станциям:

- **Прямой UnlockRecipe-список — отклонён:** LT = строка из 2316 id в ассете диалога + 2316 `SavePlayer` по клику (тот же перф-риск, §8, но без промежуточного предмета).
- **GiveItem-ребро — применим и дешёв:** `DialogueActionType.GiveItem` с `itemRef` (§3.1, `QuestServer.cs:1901-1981`) выдаёт предмет → работает §1.2. 7 рёбер у Игнатия могли бы быть каналом 3 («архивариус продаёт/выдаёт чертежи») — **не в v1**: бесплатная раздача у того же NPC обесценит рынок; если дизайн позже захочет аналога компаньон-чертежей у NPC — это +7 рёбер диалога без кода.
- **Выбранный NPC-канал** — квест-награда Игнатия (§3.3): тот же NPC, тот же предмет, но оформлено как награда, а не раздача.

---

## 5. Проект: 7 предметов чертежей

### 5.1 Таблица предметов

Ключи — существующие unlockId станций (`gt_<код>`), они же станут spec-ключами и trade `itemId` (уникальны в обоих пространствах; код от строк `gt_*` не зависит — проверено поиском).

| Станция | Ключ spec / trade itemId | Файл ItemData | itemName (рус.) | Рецептов открывает |
|---|---|---|---|---|
| CR — Дробильная мельница | `gt_cr` | `Item_Tech_GTBlueprintCrusher.asset` | Чертёж: Дробильная мельница | 81 |
| SM — Тигельная плавильня | `gt_sm` | `Item_Tech_GTBlueprintSmelter.asset` | Чертёж: Тигельная плавильня | 244 |
| PR — Прокатно-прессовый стан | `gt_pr` | `Item_Tech_GTBlueprintFormingPress.asset` | Чертёж: Прокатно-прессовый стан | 78 |
| WM — Проволочный стан | `gt_wm` | `Item_Tech_GTBlueprintWiremill.asset` | Чертёж: Проволочный стан | 57 |
| LT — Токарно-экструзионный станок | `gt_lt` | `Item_Tech_GTBlueprintLathe.asset` | Чертёж: Токарно-экструзионный станок | 2316 |
| AS — Сборочный автомат | `gt_as` | `Item_Tech_GTBlueprintAssembler.asset` | Чертёж: Сборочный автомат | 252 |
| CRX — Химический реактор | `gt_crx` | `Item_Tech_GTBlueprintChemicalReactor.asset` | Чертёж: Химический реактор | 111 |

Названия станций — по `StationTitles` билдера (те же, что в игровых конфигах станций; в спеке у PR написано «Кузнечный пресс» — не используем).

**Общие поля ItemData** (по прецеденту `Item_CompanionBlueprint_*` + GT-спека):

- `itemType = Tech (7)`, `maxStack = 1`, `weightKg = 0.2`, `equipSlot = None`, `unlocksKnowledgeOnPickup = []` (пустой — см. §1.2);
- `visualPrefab`: **`PF_Item_Book`** (существует в `Prefabs/Items/PickableModels/`; тот же визуал у Archive Book) — в спеке поле `visual: "PF_Item_Book"`, билдер резолвит (§6/B2);
- `icon`: `Icon_Cat_Tech.png` (`UI/Icons/Categories/`) — билдеру нужна спец-обработка, иначе он ставит `PlaceholderIcon` стола крафта всем GT-предметам (`GT01PilotContentBuilder.cs:163`); у компаньон-чертежей icon=null, но для GT лучше категориальная (подробно §6/B3);
- `description` (рус., шаблон): «Схема и чертежи станции „{Станция}“. Изучите, чтобы открыть все рецепты этой станции на крафт-столе. Продаётся на рынке Примума (вкладка „Обмен“ — распаковать).» Для CR дополнительно: «Первый чертёж также выдаёт Мастер Игнатий за испытание ремесленника.»

**Связь с рецептами** (билдер, §6/B2): `_knowledgeUnlockType=Blueprint` (как сейчас), `_knowledgeUnlockItem=<предмет станции>`, `_knowledgeUnlockId=<имя ассета предмета>` (стиль компаньон-прецедента: тогда работает и референсный, и строковый путь §1.2), `_knowledgeUnlockDescription` — подсказка вместо нынешнего «выдаётся по мере прогресса»: «Чертёж „{Станция}“: продаётся на рынке Примума (PRIMIUM) или выдаётся за квест.» (для CR — оба канала, прочие — рынок).

### 5.2 Цены и параметры торговли

Ориентир: компаньон-чертежи 300–1500 CR за **один** рецепт; GT-предметы спеки 2–1620 CR (медиана 80). Чертёж станции — знание на всю ветку, цена по месту станции в прогрессии:

| Ключ | `basePrice` (ItemData = TradeItemDefinition = MarketItemConfig) | Комментарий |
|---|---|---|
| `gt_cr` | **500** | входная станция |
| `gt_sm` | **800** | |
| `gt_pr` | **800** | |
| `gt_wm` | **1000** | проволока открывает кабели/цепи |
| `gt_lt` | **1500** | самый объёмный каталог (2316) |
| `gt_as` | **2000** | моторы/поршни/схемы |
| `gt_crx` | **2000** | жидкости и химия |

Сумма всех семи = 9600 CR; эффективная цена покупки на PRIMIUM ×1.15 (`buyCommission`) до спроса. Прочие параметры рынка (одинаково для всех 7): `initialStock=5`, `regenPerTick=0.01` (тик 300 с; сток общий на сервер — малое число даёт дефицит, а не склад из 40 копий «уникального документа»), `allowBuy=true`, **`allowSell=false`** (документ не продаётся обратно; петли Pack/Unpack рынок не даёт прибыли: покупка ×1.15, продажа ×1.0), `factionRestriction=None`. `TradeItemDefinition`: `weight=0.5`, `volume=0.05`, `slots=1`, `icon=Icon_Cat_Tech`, `requiredFaction=None`, флаги опасности 0. Цены — стартовый тюнинг в одном месте (таблица выше ↔ три ассета на предмет), коридор ×0.5–5.0 общий для рынка и попредметно не настраивается.

### 5.3 Путь игрока (end-to-end, v1)

1. **Торговля:** зона PRIMIUM → MarketWindow → рынок: купить `gt_*` за CR → товар на складе локации → вкладка «Обмен»: Unpack ×1 → чертёж в инвентаре → `TryUnlockRecipesByItem` открывает все рецепты станции → персист в сейв → снапшот на клиент → тост «Открыто знание ×N» → рецепты видны и доступны на станции (INT-гейты по рецептам сохраняются).
2. **Квест (только CR):** Игнатий у Миры → `quest_craft_apprentice` turn-in → +150 CR и чертёж CR в инвентаре → та же цепочка открытия.
3. Альтернативная под-нога к п.1: склад → трюм корабля → ShipCargo «Забрать» (тот же курс 1:1).

---

## 6. Шаги билдера (реализация — не эта задача)

- **B1. Спека** `docs/dev/gtnh/gt07_spec.json`: +7 записей в `items[]` по ключам §5.1 (`file`, `itemName`, `enGloss`, `itemType:"Tech"`, `itemTypeId:7`, `maxStack:1`, `weightKg:0.2`, `basePrice` по §5.2, `visual:"PF_Item_Book"`, `reuse_existing:null`). Рецепты/станции в спеке не меняются (`station` уже есть у каждого рецепта).
- **B2. `GT01PilotContentBuilder.BuildRecipes`** (`Editor/Crafting/GT01PilotContentBuilder.cs:229-245`): вместо `null` подставлять `unlockItem = items["gt_" + sr.station.ToLowerInvariant()]` (ключи B1 совпадают с текущим `unlockId`); `_knowledgeUnlockId` = имя ассета предмета (`item.name`, прецедент компаньонов); `_knowledgeUnlockDescription` — текст §5.1 (словарь по станции рядом с `StationDescriptions`). `BuildItems`/`ResolveVisual` уже умеют `PF_Item_Book`.
- **B3. Иконка (полировка, 2 строки в билдере):** в `BuildItems` для ключей `gt_cr…gt_crx` брать `Icon_Cat_Tech` вместо `PlaceholderIcon`. Без этого BuildAll затрёт ручную иконку — поэтому только кодом билдера.
- **B4. Регистрация в реестре (обязательно):** `RecipeAuditAndRepair.CollectMissing` (`:170-178`) собирает только ingredients/outputs — unlock-предметы не зарегистрируются, а реестр — единственный источник id при непустом реестре (`InventoryWorld.RegisterAllItems:1199-1208`). Рекомендуется расширить `CollectMissing`/`FindMissing` полем `KnowledgeUnlockItem` (заодно чинит аудит легаси-чертежей) — новые id назначатся append'ом `maxId+1` (совместимо с сейвами, §8).
- **B5. Торговля (Unity Editor, не руками по YAML):** создать 7 `TradeItemDefinition` в `Trade/Data/Items/` (`TradeItem_gt_cr.asset` …; поля §5.2), добавить в `TradeItemDatabase.allItems`; в `MarketConfig_Primium.items` — 7 записей (параметры §5.2, `definition` на новые ассеты); в `DefaultExchangeRate.asset` — 7 записей `{warehouseItemId:"gt_xx", warehouseQty:1, inventoryQty:1, inventoryItemName:"<точный itemName>", displayName:"<itemName>"}`.
- **B6. Квест:** в `CraftingContentBuilder.BuildOrUpdateCraftingQuest` (`Editor/Crafting/CraftingContentBuilder.cs:979-983`) добавить в `rewards.items` запись `{pickupItem: LoadAsset(gt_cr path), count:1}` (null-guard с warning, как в `BuildOrUpdateRecipe`); применить правкой ассета `quest_craft_apprentice.asset` (перезапуск билдера целиком не требуется, но код правится, чтобы следующая генерация не стёрла награду).
- **B7. (Опционально)** 7 строк в `Data/Items/ItemVisualMap.csv` (`"<itemName>","Tech","Book"`) — чтобы `PickableItemVisualSetup` тоже ставил PF_Item_Book; при B2 это избыточно.
- **B8. Прогон:** `ProjectC/Crafting/GT01/Build All Pilot Content` → Console 0 ошибок (внимание: билдер перезаписывает описания/иконки всех GT-ассетов — дифф будет большим, это ожидаемо); проверка счётчика «GT-рецептов с `_knowledgeUnlockItem != null` = 3139».

**Сопутствующий код-фикс (P1, отдельным тикетом рекомендуется до LT):** батч-персист в `CraftingWorld.TryUnlockRecipesByItem` — сейчас `SavePlayer` на каждый из 2316 рецептов LT при одном подборе. Вариант: внутренний флаг подавления персиста в цикле + один `PersistRecipeKnowledge` в конце (семантика `UnlockAllRecipes:251-262`). Без фикса v1 формально работоспособен, но подбор чертежа LT зависнет на сериализации сейва сотни раз.

---

## 7. Список файлов для правок (точный)

**Спецификация и код билдеров:**
1. `docs/dev/gtnh/gt07_spec.json` — +7 предметов (B1).
2. `Assets/_Project/Editor/Crafting/GT01PilotContentBuilder.cs` — unlockItem/unlockId/description (B2), иконка (B3).
3. `Assets/_Project/Editor/Crafting/RecipeAuditAndRepair.cs` — CollectMissing += KnowledgeUnlockItem (B4, рекомендуется).
4. `Assets/_Project/Editor/Crafting/CraftingContentBuilder.cs` — награда квеста (B6).
5. `Assets/_Project/Scripts/Crafting/CraftingWorld.cs` — только если делается P1-фикс батч-персиста (абзац после B8 в §6).

**Данные (ассеты; новые .meta только через Unity Editor):**
6. 7 новых `Assets/_Project/Resources/Items/Item_Tech_GTBlueprint*.asset` (создадутся билдером B8; имена — §5.1).
7. `Assets/_Project/Resources/Crafting/Recipes/Recipe_Gt*.asset` ×3139 — билдер перезапишет 3 поля знаний (B2/B8).
8. `Assets/_Project/Resources/Items/Data/ItemRegistry.asset` — +7 записей (B4).
9. 7 новых `Assets/_Project/Trade/Data/Items/TradeItem_gt_*.asset` (B5).
10. `Assets/_Project/Trade/Data/TradeItemDatabase.asset` — +7 референсов `allItems` (B5).
11. `Assets/_Project/Trade/Data/Markets/MarketConfig_Primium.asset` — +7 товаров (B5).
12. `Assets/_Project/Resources/Exchange/DefaultExchangeRate.asset` — +7 курсов 1:1 (B5).
13. `Assets/_Project/Quests/Data/Quests/quest_craft_apprentice.asset` — `rewards.items` + чертёж CR (B6).
14. Опционально: `Assets/_Project/Data/Items/ItemVisualMap.csv` — +7 строк (B7).

**Не трогаем в v1:** `Assets/_Project/Quests/Import/quests_bd_v1.csv`, прочие `MarketConfig_*` (farm/пустые), `GlobalBuyPrices_*`, сцены (размещения в мире нет — Floating Origin не задействован), рантайм-код крафта/торговли/квестов.

---

## 8. Риски и совместимость

- **Дубли знаний / уже знает игрок:** `UnlockRecipeKnowledge` идемпотентен (`HashSet.Add` → false) — повторный чертёж просто лежит в инвентаре (предмет не расходуется существующей семантикой). Игрок, открывавший GT кнопкой Игнатия «все 28»/`all` (персистентно), купит чертёж зря — безвредно; отозвать это F12 не может (§1.4), `LockGtRecipes` существует без вызывающих — при желании проводка его в тоггл F12 «закрыть GT» — отдельный мелкий тикет.
- **F12-сессия:** админ-крафт по флагу знание в сейв не пишет (`CraftingServer.cs:449`) — конфликта с чертежами нет: после рестарта рецепты закрыты до первого настоящего изучения.
- **Сейв-совместимость:** схема не меняется. `knownRecipes: List<string>` (`QuestSaveData.cs:97`) дополняется только новыми id; id предметов реестра назначаются append'ом (существующие не перенумеровываются — критично, `RegisterMissingItems:GetMaxId+1`); рыночный сейв: новые товары подмешаются из конфига, отсутствующие в сейве записи игнорируются и инициализируются (`TradeWorld.LoadAll:489-490`); завершённый `quest_craft_apprentice` (`oneShot`) награду задним числом не получит — таким игрокам остаётся торговля (и это по дизайну: канал 2 — обучающий).
- **Производительность LT (главный риск):** 2316 × `SavePlayer` (полная сериализация состояния игрока) при подборе одного чертежа — хич/зависание хоста. Смягчение: сопутствующий P1-фикс батч-персиста (§6 после B8, ~10 строк). Для остальных станций (57–252) приемлемо и без фикса.
- **Смерть и потеря знаний:** `KnowledgeLossConfig.recipeLossChance=0.25` — после смерти станция может частично «забыться», а лежащий в рюкзаке чертёж повторно не сработает (триггер только на добавлении) — потребуется второй экземпляр с рынка. В v1 принимаем существующее поведение; «переизучить по предмету в инвентаре при загрузке» — возможное будущее улучшение.
- **Точность рус. имён:** `itemName` чертежа должен байт-в-байт совпадать в `ItemData.itemName` и `ExchangeRateEntry.inventoryItemName` (резолвер по имени, §2.2), а для CSV-пути (§3.2, не в v1) — ещё и ключ реестра. Кавычки «» в именах §5.1 не используем именно поэтому (в itemName их нет — только «Чертёж: …»).
- **Экономика:** коридор цен PRIMIUM ×0.5–5.0 и общий сток: при `initialStock=5` первые покупатели поднимут цену, реген 0.01/тик (300 с) вернёт сток медленно; `allowSell=false` отсекает арбитраж. Тюнинг цен — таблица §5.2, всё в одном месте.
- **INT-гейт не обходится:** чертёж открывает знание, но рецепты с `RequiredIntelligenceTier>0` по-прежнему требуют INT — прогрессия GT при этом не ломается.
- **Объём диффа:** прогон B8 перегенерирует все 3139 GT-рецептов и 614 предметов (известное поведение билдера) — коммит будет крупным; ревьюить имеет смысл только новые файлы + 3 поля в рецептах (выборочно).

---

## 9. Проверка после реализации (ручная, пользователем)

1. Play Mode запрещено агенту — проверка пользователем: Compile → 0 errors; аудит билдера: GT с unlockItem = 3139/3139, чертежи в реестре.
2. PRIMIUM → купить `gt_cr` → склад → Обмен Unpack ×1 → тост «×81», на столе дробилки рецепты известны (INT0 — крафтятся), после рестарта знания на месте.
3. Игнатий → `quest_craft_apprentice` (новый персонаж) → в инвентаре чертёж CR + открытие.
4. LT: купить/распаковать → фиксация хича подбора (без P1-фикса §6 — ожидаем лаг; с фиксом — нет).
5. F12 on/off: сессия не ломает персистентные знания; после рестарта без чертежа GT закрыты.
