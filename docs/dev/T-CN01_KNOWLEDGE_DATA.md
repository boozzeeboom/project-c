# T-CN01 — Инвентаризация клиентских данных крафта/знаний для Cloud Navigator

> Задача: что клиент реально знает о рецептах, станциях, чертежах и инвентаре —
> чтобы CN мог показывать «где станции / какие рецепты знаю / где взять чертёж /
> могу ли скрафтить здесь и сейчас». Только чтение кода и ассетов, код не правился.
> Все ссылки — `file:line` (от корня репозитория), если не указано иное.
> Дисковая сверка ассетов выполнена скриптом по `Resources/Crafting/**` и
> `Trade/Data/Markets/MarketConfig_Primium.asset` на момент написания.

## 0. Ключевой факт-ловушка

Знания рецептов живут **не** в `CraftingClientState`, а в отдельном синглтоне
`RecipeKnowledgeClientState`. `CraftingClientState` — это только live-состояние
крафта на подписанных станциях (snapshot'ы, буферы, прогресс) и второй,
дублирующий кеш рецептов. CN должен подписаться на оба, но «знаю ли рецепт» —
только `RecipeKnowledgeClientState`.

---

## 1. Клиентское состояние знаний

### 1.1. Где лежит и как обновляется

| Элемент | Место |
|---|---|
| Клиентский кеш известных рецептов | `Assets/_Project/Scripts/Crafting/RecipeKnowledgeClientState.cs:20` — `public HashSet<string> KnownRecipeIds { get; private set; }` |
| Событие обновления | там же `:23` — `event Action<HashSet<string>> OnRecipeKnowledgeUpdated` |
| Приём от сервера | там же `:47-57` — `OnRecipeKnowledgeReceived(RecipeKnowledgeDto)`: **полная замена** множества (не дельта), затем fire события |
| DTO | `Assets/_Project/Scripts/Crafting/Dto/RecipeKnowledgeDto.cs:13` — `string[] knownRecipeIds`, `INetworkSerializable` (`:15-30`) |
| TargetRpc на клиенте | `Assets/_Project/Scripts/Player/NetworkPlayer.cs:3123-3126` — `ReceiveRecipeKnowledgeTargetRpc` → `RecipeKnowledgeClientState.Instance?.OnRecipeKnowledgeReceived(dto)` |
| Авто-спавн | `Assets/_Project/Scripts/Core/NetworkManagerController.cs:219-220` (вызов), `:571-591` (`CreateRecipeKnowledgeClientState`, root GameObject, DontDestroyOnLoad) |
| Загрузка игрока / сброс | `RecipeKnowledgeClientState.cs:59-62` — `ClearState()` (вызывателей в рантайме не найдено — см. `docs/dev/T-GT01_REVIEW_CODE.md:281`; на практике сервер присылает полный DTO, и сет заменяется) |

### 1.2. Серверная правда и канал доставки

- Правда: `CraftingWorld._knownRecipes : Dictionary<ulong, HashSet<string>>`
  (`Assets/_Project/Scripts/Crafting/CraftingWorld.cs:35`).
  `IsRecipeKnown(clientId, recipeId)` — `:214-218`;
  `UnlockRecipeKnowledge` — `:220-230` (сразу персистит через `QuestWorld.SavePlayer`, `:236-248`);
  `GetKnownRecipeIds` — `:321-322` (**возвращает живой mutable-сет**, не копию — на сервере);
  `LoadRecipeKnowledge` / `BuildRecipeKnowledgeSave` — `:361-382`;
  потеря при смерти `ApplyDeathRecipeLoss` — `:338-358`.
- Персистентность: сейв игрока в `QuestWorld` (`Assets/_Project/Quests/Core/QuestWorld.cs:2721` — запись, `:3026` — flush при shutdown).
- Push на клиент: `CraftingServer.SendRecipeKnowledgeToClient`
  (`Assets/_Project/Scripts/Crafting/CraftingServer.cs:737-754`) — собирает DTO из
  `GetKnownRecipeIds`, шлёт TargetRpc; если `NetworkPlayer` ещё не готов — retry-корутина
  до 15 кадров (`:785-803`). Вызыватели: подбор blueprint-предмета
  (`Assets/_Project/Items/Core/InventoryWorld.cs:1024`), квесты/диалоги
  (`Assets/_Project/Quests/Network/QuestServer.cs:1430,1459,2124,2137`),
  `KnowledgeManager` (`Assets/_Project/Scripts/Knowledge/KnowledgeManager.cs:145`),
  смерть (`QuestWorld.cs:2990-3002` — после `ApplyDeathRecipeLoss` DTO пушится),
  старт крафта по рецепту-станции (`CraftingServer.cs:452`).
- Серверный гейт при старте крафта: `CraftingServer.cs:328-334` — `IsRecipeKnown` ИЛИ
  сессионный F12-флаг `_adminOpenAllRecipeClients` (`:761-783`, только хост);
  отдельно INT-гейт `:336-350`, проверка `AllowedRecipes` станции `:371-384`.

### 1.3. Публичный API, который CN может использовать уже сейчас

Готового `IsKnown(recipeId)` на клиенте **нет** — только сет + событие. Паттерн
из продового UI (`Assets/_Project/Scripts/Crafting/UI/CraftingWindow.cs:2662-2668`):

```csharp
private static bool IsKnownClientId(string recipeId) =>
    !string.IsNullOrEmpty(recipeId)
    && RecipeKnowledgeClientState.Instance?.KnownRecipeIds.Contains(recipeId) == true;
```

(в `CraftingWindow` дополнительно есть `AdminRuntimeWindow.OpenAllRecipes` — для CN
лучше свой see-all переключатель по образцу `AdminSeeAll` в
`Assets/Aura/Mods/ProjectCCloudyNavigator/Scripts/Data/CnDataFeed.cs:975-979`, а не чужой F12-флаг).

- «Знаю ли рецепт X» → `KnownRecipeIds.Contains(recipeId)` (null-safe через `?.`).
- «Сколько знаю по станции Y» → пересечение `stationConfig.AllowedRecipes` с сетом;
  готовый паттерн с бейджем «Знания known/total» — `CraftingWindow.cs:842-857`.
- Реакция на изменения → подписка на `OnRecipeKnowledgeUpdated`; на входе сет
  полностью заменён, CN просто перечитывает.

### 1.4. Расхождения сервер ↔ клиентский кеш

1. **Старт сессии**: до первого DTO сет пуст = «не знаю ничего», хотя сервер может
   уже разблокировать при загрузке. Серверный retry (`CraftingServer.cs:785-803`)
   закрывает гонку «NetworkPlayer не готов», но окно «CN открыт до прихода DTO» даст
   ложные «неизвестно» по всем рецептам. Лечится состоянием «данные ещё не пришли»
   (флаг первого события), а не новым RPC.
2. **F12 OpenAllRecipes**: клиентский флаг рисует UI как «всё знаю», серверный сессионный
   флаг пропускает гейт только для хоста (`CraftingServer.cs:771-783`). CN, читающий
   только сет, в админ-сессии покажет «не знаю» при фактически доступном крафте — это
   расхождение осознанное; для CN-маркеров решатьsee-all политикой мода.
3. **Death loss** обрабатывается корректно: сервер пушит новый полный DTO
   (`QuestWorld.cs:3002`).
4. `CraftingClientState` знаний не хранит вообще (см. §0) — его `OnSnapshotUpdated`
   (`CraftingClientState.cs:48`, приём `:239-283`) это live-статус станций, не знания.

---

## 2. Реестр рецептов на клиенте

### 2.1. Два кеша одного источника (важно не перепутать)

| Кеш | Место | Загрузка |
|---|---|---|
| `RecipeClientRegistry` (канонический, static) | `Assets/_Project/Scripts/Crafting/RecipeClientRegistry.cs:17-40` | `Resources.LoadAll<RecipeData>("Crafting/Recipes")` один раз; дубликат `recipeId` — warning+skip (`:31-35`) |
| Кеш внутри `CraftingClientState` (дубль) | `Assets/_Project/Scripts/Crafting/CraftingClientState.cs:58,143-156` | тот же `Resources.LoadAll`, лениво |

CN: использовать `RecipeClientRegistry` (предзагружается в
`RecipeKnowledgeClientState.Awake :31`). API реестра:
`GetRecipe(recipeId)` (`RecipeClientRegistry.cs:42-48`),
`GetAllRecipes()` → `IReadOnlyCollection<RecipeData>` (`:50-54`),
`Reload()` (`:56-60`), `GetRecipeId(recipe)` (`:62-67`),
`TryResolveLegacyId(int)` (`:70-81`, обратная совместимость сейвов).
Серверный близнец — `CraftingWorld` (`GetRecipe :116-121`, `GetAllRecipes :123`;
авто-регистрация из тех же Resources — `:54-61`).

**Обратных индексов нет нигде**: ни `GetRecipesByOutput(item)`, ни
`GetRecipesByStation(...)`, ни `GetStationForRecipe(...)`. CN строит их сам одним
проходом по `GetAllRecipes()` (3354 ассета — дёшево, кешировать на инициализации фида).

### 2.2. Что несёт `RecipeData` (всё доступно на клиенте без сети)

`Assets/_Project/Scripts/Crafting/RecipeData.cs`:

- Идентичность: `_recipeId` (`:125`, публичный `:166`), `DisplayName` (`:100/:156`),
  `Icon` (`:103/:157`), `Description` (`:106/:158`), `Category` (`:109/:159`;
  enum `RecipeCategory` `:31-42`).
- Входы/выходы: `Ingredients[]` (`:113/:160`, тип `RecipeIngredient :70-82` —
  `item`, `quantity`, `alternatives[]` ИЛИ-слота), `Outputs[]` (`:117/:161`,
  `RecipeOutput :86-93`).
- Время: `CraftSeconds` (`:121/:162`).
- Знание: `KnowledgeUnlockType` (`:129/:167`; enum `:59-66` —
  `None=0, Blueprint=1, NpcTeach=2, QuestReward=3, Station=4`),
  `KnowledgeUnlockId` (`:132/:168`), `KnowledgeUnlockDescription` (`:135/:169`) —
  готовая человеческая подсказка «как узнать» для UI,
  `KnowledgeUnlockItem` (`:138/:170`, предмет-чертёж).
- Гейты: `RequiredIntelligenceTier` (`:142/:171`, сервер проверяет — см. §6);
  `RequiredSkillLevel`/`RequiredSkill` (`:149-152`) — **заглушка, сервером не проверяется**
  (прямо сказано в tooltip `:148`).

### 2.3. Станции-конфиги на клиенте

`Assets/_Project/Scripts/Crafting/CraftingStationConfig.cs`:
`DisplayName` (`:50/:89`), `Icon` (`:53/:90`), `Description` (`:56/:91`),
`StationType` (`:59/:92`; enum `:27-43`, 13 типов: `CraftingTable=0, Shipyard=1,
Forge=2, Loom=3, Alchemy=4, CompanionBench=5, Crusher=6, Smelter=7, FormingPress=8,
Lathe=9, Wiremill=10, Assembler=11, ChemicalReactor=12`),
`AllowedRecipes` (`:64/:93`), `CraftSpeedMultiplier` (`:73/:95`),
`InteractRadius` (`:78/:96`).

Конфиги лежат в `Assets/_Project/Resources/Crafting/Stations/` (13 ассетов) —
клиент может грузить `Resources.LoadAll<CraftingStationConfig>("Crafting/Stations")`;
существующий клиентский код так не делает (станции приходят только через сцену, §3).
Факт по дисковой сверке (число `AllowedRecipes`):

| Конфиг | StationType | DisplayName | Рецептов |
|---|---|---|---|
| Station_CraftingTable | 0 CraftingTable | Инженерный Верстак | 4 |
| Station_Shipyard | 1 Shipyard | Корабельный | 1 |
| Station_WeaponsmithAnvil | 2 Forge | Оружейная Наковальня | 8 |
| Station_TechLab | 4 Alchemy | Лаборатория | 4 |
| Station_CompanionWorkbench | 5 CompanionBench | Стол сборка компаньонов | 20 |
| Station_ArmorsmithBench | 3 Loom | Бронная и Портняжная | 10 |
| Station_Crusher | 6 Crusher | Дробильная мельница | 117 |
| Station_Smelter | 7 Smelter | Тигельная плавильня | 248 |
| Station_FormingPress | 8 FormingPress | Прокатно-прессовый | 153 |
| Station_Lathe | 9 Lathe | Токарно-экструзионный | 2329 |
| Station_Wiremill | 10 Wiremill | Проволочный | 63 |
| Station_Assembler | 11 Assembler | Сборочный автомат | 273 |
| Station_ChemicalReactor | 12 ChemicalReactor | Химический реактор | 125 |

### 2.4. Иконки/glyph станций — пробел контента

- `CraftingStationConfig._icon` задан у 12 из 13 (CompanionWorkbench — null),
  **но** GT01-билдер всем GT-станциям назначил одну заглушку —
  `PlaceholderIcon()` = иконку `Station_CraftingTable` (`Assets/_Project/Editor/Crafting/GT01PilotContentBuilder.cs:111-116`, применение `:404`).
  То есть по `config.Icon` GT-станции между собой не различить.
- Отдельных `Icon_Station_*` в проекте фактически две (`CraftingTable`, `Shipyard`);
  `Forge/Loom/Alchemy` и GT-типы отсутствуют (см. `docs/UI/ICONS.md:360-364,523,558`).
  Папки `UI/Icons/Stations` на диске нет.
- Иконки способов открытия знания существуют файлами:
  `Assets/_Project/UI/Icons/Knowledge/Icon_Know_{Blueprint,NpcTeach,QuestReward,Station}.png`
  (реестр — `docs/UI/ICONS.md:163-172`), но они **не под Resources** — прямым
  `Resources.Load` из мода не достаются.
- Вывод для CN: glyph станции = текстовый код типа (`CR/SM/PR/WM/LT/AS/CRX` для GT,
  первые буквы для легаси) либо `config.Icon` как есть с пониманием, что у GT он общий.
  Генерация спрайтов — отдельная контент-задача (§7).

---

## 3. Станции в мире: живые объекты, позиции, floating origin

### 3.1. Компонент станции

`Assets/_Project/Scripts/Crafting/CraftingStation.cs:13` — `NetworkBehaviour, IInteractable`, scene-placed:

- `Config` (`:36`), `DisplayName` (`:43`), `InteractionRadius` (`:44`),
  `Position => transform.position` (`:45`), `InstanceId => NetworkObjectId.ToString()` (`:42`).
- Реплицируемое состояние (читается на клиенте): `CurrentState` (`:37`),
  `CurrentOwner` (`:38`), `ActiveRecipeId` (`:39`) — NetworkVariable'ы `:24-31`.
  Для CN-маркеров «занята/свободна, что крафтится» этого достаточно.
- Регистрация в серверный реестр — только на сервере:
  `CraftingWorld._stations : Dictionary<ulong, MonoBehaviour>` (`CraftingWorld.cs:29`),
  `RegisterStation` (`:129-134`), вызов из `CraftingStation.OnNetworkSpawn` при `IsServer`
  (`CraftingStation.cs:84-99`). **На чистом клиенте `CraftingWorld` не инициализирован** —
  клиентского реестра станций не существует.

### 3.2. Как клиент может найти живые станции (три пути, у всех ограничения)

1. **`InteractableManager.GetCraftingStations()`** — `Assets/_Project/Scripts/Core/InteractableManager.cs:280`,
   список `:25`, `FindNearestCraftingStation` `:282-294`. Но регистрация триггерная:
   станция попадает в список только когда игрок вошёл в её trigger
   (`CraftingStation.cs:116-126` OnTriggerEnter/Exit). Для карты мира этого мало —
   видны лишь станции, к которым уже подходили.
2. **`FindObjectsByType<CraftingStation>`** по загруженным сценам (паттерн серверного кода —
   `CraftingServer.cs:72`; клиентский аналог в `MarketClientState.FindLocalPlayer` —
   `Assets/_Project/Trade/Scripts/Client/MarketClientState.cs:185-193`).
   Видны только спавненные объекты загруженных стриминговых сцен; `NetworkObjectId` ключа для подписки.
3. **Статический каталог из сцен** недоступен клиенту в рантайме для незагруженных сцен.

### 3.3. Что реально расставлено в мире (дисковая сверка)

- Во всех сценах проекта `CraftingStation` встречается только в
  `Assets/_Project/Scenes/World/WorldScene_0_0.unity` — **4 объекта**:
  `[CraftingStation_Workbench]`, `[CraftingStation_Weaponsmith]`,
  `[CraftingStation_Armorsmith]`, `[CraftingStation_TechLab]` — все под
  `WorldRoot_0_0` у Миры (размещение: `Assets/_Project/Editor/Crafting/CraftingContentBuilder.cs:1280-1322`).
- GT-станции: префабы есть у всех 13 типов
  (`Assets/_Project/Prefabs/Stations/Crafting/Station_*.prefab`), но **ни один GT-префаб
  не расставлен ни в одной сцене**. То есть живых GT-станций в мире сейчас нет —
  CN покажет по GT только «тип станции существует, рецептов N, размещённой станции нет»,
  пока контент не расставит префабы (см. §7, главный пробел).

### 3.4. Floating origin: как получать актуальную позицию

- Станции едут со сдвигом бесплатно: они под корнем `WorldRoot_0_0` — участником ребейза;
  сам `CraftingStation` участником `IGlobalMotionActorParticipant` **не является**
  (для сравнения: `NetworkPlayer` — `NetworkPlayer.cs:39`, `ShipController` — `ShipController.cs:43`).
  Отдельного кэша `GlobalPosition` у станции нет и не нужно.
- **Правило для CN**: никогда не кешировать `transform.position` станции между ребязами.
  Дистанция/направление до игрока — из живых `transform.position` обоих объектов в одном
  runtime-пространстве (сдвиг сокращается). Абсолютные («глобальные») координаты для
  отображения: `global = runtime − CumulativeRebaseOffset` — статик
  `GlobalMotionControlledRebaseSlice.CumulativeRebaseOffset`
  (`Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionControlledRebaseSlice.cs:89`;
  векторный паттерн и знак — `Assets/_Project/Scripts/World/FloatingOrigin/WorldAltitude.cs:7-11`).
  CN уже читает этот статик вживую на каждый refresh: `CnDataFeed.cs:943-944`.
- Строгий контракт (если понадобится): `LocalCoordinateFrame.ToGlobal(Vector3)`
  (`Assets/_Project/Scripts/World/FloatingOrigin/LocalCoordinateFrame.cs:62-68`),
  фрейм — `GlobalMotionControlledRebaseSlice.CurrentFrame` (`:127`),
  поколение — `CumulativeRebaseFrame` (`:90`).
  `GlobalPosition.FromLegacyAbsolute` (`Assets/_Project/Scripts/World/FloatingOrigin/GlobalPosition.cs:37-40`)
  для живых transform'ов применять **нельзя** (предупреждение `:35`).
- Ключ станции для CN — `NetworkObjectId` ( ulong ); позицию перечитывать по живому объекту
  при каждом тике фида, смену поколения фрейма ловить по `CumulativeRebaseFrame`.

---

## 4. Источники чертежей («где взять чертёж: …»)

### 4.1. GT-чертежи: 1 предмет на станцию

Ключи: `gt_cr / gt_sm / gt_pr / gt_wm / gt_lt / gt_as / gt_crx`
(`GT01PilotContentBuilder.cs:66-68`). Предметы — `ItemData` в
`Assets/_Project/Resources/Items/Item_Tech_GTBlueprint*.asset`
(имена «Чертёж: Дробильная/Тигельная/Прокатно-прессовый/Проволочный/Токарно-экструзионный/Сборочный/Химический»):

| Ключ рынка | Станция (StationType) | Предмет | basePrice (предмет = рынок) |
|---|---|---|---|
| gt_cr | Crusher (6) | Item_Tech_GTBlueprintCrusher | 500 |
| gt_sm | Smelter (7) | Item_Tech_GTBlueprintSmelter | 800 |
| gt_pr | FormingPress (8) | Item_Tech_GTBlueprintFormingPress | 800 |
| gt_wm | Wiremill (10) | Item_Tech_GTBlueprintWiremill | 1000 |
| gt_lt | Lathe (9) | Item_Tech_GTBlueprintLathe | 1500 |
| gt_as | Assembler (11) | Item_Tech_GTBlueprintAssembler | 2000 |
| gt_crx | ChemicalReactor (12) | Item_Tech_GTBlueprintChemicalReactor | 2000 |

Связь рецепт ↔ чертёж задана в самом рецепте: каждый GT-рецепт —
`KnowledgeUnlockType=Blueprint`, `KnowledgeUnlockId` = имя ассета чертежа
(напр. `Item_Tech_GTBlueprintLathe`), `KnowledgeUnlockItem` = сам предмет
(`GT01PilotContentBuilder.cs:251-275`). Дисковая сверка всех 3354 рецептов:
Blueprint ×3335 (в т.ч. GT по станциям ровно 2329/273/248/153/125/117/63),
NpcTeach ×18, QuestReward ×1, None/Station ×0.
Подбор чертежа открывает **все** рецепты станции одним батчем:
`CraftingWorld.TryUnlockRecipesByItem` (`CraftingWorld.cs:278-319`), вызывается при
получении предмета в инвентарь (`InventoryWorld.cs:1011-1026`); второй путь —
`ItemData.unlocksKnowledgeOnPickup` (`Assets/_Project/Scripts/Core/ItemType.cs:93`).

Подсказка для UI уже в данных: `KnowledgeUnlockDescription` у GT-рецептов —
«Чертёж: продаётся на рынке Примума (вкладка „Обмен“ — распаковать в инвентарь)»,
для CR дополнительно Игнатий (`GT01PilotContentBuilder.cs:255-259`). CN может показывать
её дословно, но для CR лучше собирать строку из фактов (рынок+цена+квест), см. ниже.

### 4.2. Рынок PRIMIUM (MarketConfig_Primium)

`Assets/_Project/Trade/Data/Markets/MarketConfig_Primium.asset:936-991` — все 7 ключей:
`basePrice` 500/800/800/1000/1500/2000/2000, `initialStock=5`, `regenPerTick=0.01`,
`allowBuy=1`, `allowSell=0`; шапка ассета: `locationId=PRIMIUM`, `buyCommission=1.15`,
`sellCommission=1`. Покупка идёт на склад (TradeItem `gt_*`, ассеты
`Assets/_Project/Trade/Data/Items/TradeItem_gt_*.asset`), дальше распаковка 1:1 в
инвентарь: `Assets/_Project/Resources/Exchange/DefaultExchangeRate.asset` —
7 записей `warehouseItemId: gt_* → inventoryItemName: "Чертёж: …"`.

Нюансы для CN-текста:
- **Базовая цена ≠ цена покупки.** Нейтральная цена покупки = `basePrice × 1.15`
  (≈575/920/920/1150/1725/2300/2300 CR), плюс дрейф спроса/предложения
  (`Assets/_Project/Trade/Scripts/Config/MarketItemConfig.cs:24-33`).
  Показывать «от 500 CR (база)» честнее, чем фиксированную цену.
- **Живая цена/сток на клиенте есть только в активном маркете**: `MarketClientState.CurrentSnapshot`
  (`Assets/_Project/Trade/Scripts/Client/MarketClientState.cs:28-29`) приходит после
  `RequestSubscribeMarket(locationId)` (`:121-135`) — т.е. когда игрок в зоне рынка.
  Дистанционно узнать текущий сток/цену нельзя — нового RPC не предусмотрено.
- **Сам ассет `MarketConfig_Primium` клиенту недоступен**: он лежит вне Resources
  (`Trade/Data/Markets/`) и пришит в Bootstrap-сцену на `MarketServer`. `Resources.Load`
  его не найдёт. Работающий обходной путь без правок: `ItemData.basePrice` чертежа
  (Resources/Items) совпадает с рыночной базой у всех 7 — CN берёт цену оттуда (§7).

### 4.3. Квест Игнатия

`Assets/_Project/Quests/Data/Quests/quest_craft_apprentice.asset` — «Испытание
ремесленника»: цель `TalkToNpc npc_recipe_master_ignatius`, `oneShot=1`,
награды: 150 CR + предмет ×1 (GUID `0ecd784b…` = `Item_Tech_GTBlueprintCrusher`,
сверено с meta чертежа) + прямые unlock'и `recipe_ship_key_light`,
`recipe_wpn_sword_agrav`. NPC `[RecipeMaster_Ignatius]` стоит у Миры в `WorldScene_0_0`
(`CraftingContentBuilder.cs:1241-1273`), диалог — `dlg_recipe_master_ignatius.asset`.

Итоговая строка CN для заготовок (по фактам данных, не по тексту билдера):
- CR: «Чертёж: квест Игнатия (у Миры) или рынок Примума — от 500 CR».
- Остальные GT: «Чертёж: рынок Примума — от N CR (Обмен → распаковать)».
- Легаси NpcTeach (18 рецептов): «Изучить у Мастера Игнатия (у Миры)» —
  `KnowledgeUnlockId=npc_recipe_master_ignatius`, подсказка уже в рецепте.
- QuestReward (1): `recipe_ship_key_light` ← `quest_craft_apprentice`.

---

## 5. Предметы: «где делается предмет X»

- `ItemData` (`Assets/_Project/Scripts/Core/ItemType.cs:23-94`): `itemName :26`,
  `itemType :27`, `description :29`, `icon :30`, `equipSlot :34`, `maxStack :41`,
  `weightKg :43`, `basePrice :48`, `visualPrefab :65`.
- Реестр на клиенте: `ItemRegistry` SO (`Assets/_Project/Items/Core/ItemRegistry.cs:12-122`) —
  `TryGetItem(id)` (`:72-76`), `TryGetId(item)` (`:78-82`), `GetEntries()` (`:112`),
  `TryGetIdByName` (`:95-110`); грузится из Resources (`:35-37`).
  Единый резолвер с фолбэками — `InventoryClientState.GetItemDefinition(int)`
  (`Assets/_Project/Items/Client/InventoryClientState.cs:270-296`:
  кеш сервера → `InventoryWorld` → `ItemRegistry`).
- ⚠️ `int itemId` шаткий: `InventoryWorld.GetOrRegisterItemId`
  (`Assets/_Project/Items/Core/InventoryWorld.cs:290+`) назначает id по порядку
  регистрации, `CraftingClientState.GetItemId` (`CraftingClientState.cs:175-181`) делегирует туда же.
  Для CN надёжнее ключи — сами `ItemData`-ссылки (рецепты хранят ссылки, не id), а id
  резолвить только для сверки с инвентарём и через ту же цепочку фолбэков.
- Поиск «где делается X»: `RecipeClientRegistry.GetAllRecipes()` →
  фильтр `Outputs.Any(o => o.item == X)` → для каждого рецепта станции из индексов по
  конфигам (§2.1) → статус знания из `KnownRecipeIds`. Всё клиентское, сервер не нужен.
  Иконка предмета — `ItemData.icon`; у чертежей GT переопределена на категорийную
  `Icon_Cat_Tech` (`GT01PilotContentBuilder.cs:173-178`).

---

## 6. Инвентарь игрока: «могу скрафтить здесь и сейчас»

### 6.1. Что даёт клиент

- `InventoryClientState` (`Assets/_Project/Items/Client/InventoryClientState.cs`):
  `CurrentSnapshot` (`:38`), событие `OnSnapshotUpdated` (`:49`),
  `GetItems()` (`:217-226`), `GetItemsByType` (`:229-239`), `GetCountByType` (`:242-252`).
  **Готового `GetCount(itemId)` нет** — суммировать по `snapshot.items[]`
  (`InventoryItemDto.itemId/quantity` — `Assets/_Project/Items/Dto/InventoryItemDto.cs:29-31`).
  Паттерн подсчёта уже есть в проде: `CraftingWindow.GetBagCount`
  (`CraftingWindow.cs:2601-2623`) — id через `CraftingClientState.GetItemId`,
  сумма quantity по снапшоту (+ хост-фолбэк `InventoryWorld.CountOf`).
- INT-гейт на клиенте: `StatsClientState.CurrentStats.intelligenceTier`
  (`Assets/_Project/Scripts/Stats/StatsClientState.cs:54`, событие `:58`, тир в снапшоте `:96-98`)
  сравнивать с `RecipeData.RequiredIntelligenceTier`.
- Буфер конкретной станции на клиенте есть только после подписки:
  `CraftingClientState.GetSnapshot(stationNetId)` (`CraftingClientState.cs:68-71`),
  подписка — `RequestSubscribe` (`:98-108`).

### 6.2. Готовый предикат «могу скрафтить» (собран из продового кода окна)

```
known(recipe) && playerIntTier >= recipe.RequiredIntelligenceTier
&& forall ingredient slot:
     sum(GetBagCount(v) for v in {item} ∪ alternatives) + bufferCount >= slot.quantity
```

- ИЛИ-слоты суммируются по вариантам: `CraftingWindow.AcceptedItemsOf` (`:2642-2650`),
  проверка целиком — `CanCraftFromBagOrBuffer` (`:2697-2708`),
  развёрнутая диагностика с недостающим — `InspectRecipeIngredients` (`:2710-2787`).
- Для **удалённых** станций буфер недоступен — считать только по рюкзаку: сервер при
  старте сам добирает недостающее из инвентаря (`CraftingServer.cs:352-358`
  `TryEnsureRecipeIngredientsInBuffer`), так что bag-only предикат для маркеров не врёт.
- Трюм корабля **не** учитывается крафтом (сервер тянет только инвентарь игрока);
  `ShipCargoClientState` (`Assets/_Project/Trade/Scripts/Client/ShipCargoClientState.cs:19+`)
  деталями трюма не светить как «хватает».
- Кредиты на покупку чертежа дистанционно недоступны (только в маркет-снапшоте,
  `MarketClientState.cs:68`) — CN показывает цену, не «хватает/не хватает».
- Обновление маркеров: три события — `OnRecipeKnowledgeUpdated`,
  `InventoryClientState.OnSnapshotUpdated`, `StatsClientState.OnStatsUpdated`;
  до первого снапшота каждого считать состояние «неизвестно», а не «не хватает».

---

## 7. Пробелы и минимальные расширения

| # | Пробел | Влияние на CN | Минимальное расширение (без новых RPC, если возможно) |
|---|---|---|---|
| G1 | **GT-станции не расставлены в мире**: префабы есть, инстансов в сценах нет (проверено по всем `.unity`); живые станции — только 4 легаси у Миры | Маркеры GT-станций некуда ставить | Контент: расставить Station_*.prefab по PRIMUM (отдельная задача билдера сцен). До этого CN честно показывает тип станции из конфига + «не размещена». Для маркеров в незагруженных сценах позже — каталог-asset в Resources (StationType + `GlobalPosition` double, не Vector3) или DTO с login; сейчас не нужен |
| G2 | Клиент не может найти все станции мира: `CraftingWorld` серверный, `InteractableManager` — только триггерные рядом | «Где станции» неполно даже для легаси вне зоны видимости | `FindObjectsByType<CraftingStation>` по загруженным сценам + каталог (G1) для остальных. Серверный реестр на клиент не тащить |
| G3 | `MarketConfig_Primium` вне Resources; живая цена — только в маркете | «500 CR» может врать при дрейфе цены | Сейчас: цена из `Item_Tech_GTBlueprint*.basePrice` (совпадает с базой рынка) с пометкой «от». Правильно позже: копия конфига в Resources или extract-asset цен — одна ассет-правка, без кода сети |
| G4 | Нет обратных индексов (предмет→рецепты, рецепт→станции) и хелперов known/count | CN пишет свой индекс один раз при инициализации фида | Чистый клиентский код мода; сервер не трогать. 3354 рецепта + 13 конфигов — один проход |
| G5 | Иконки станций: GT — общая заглушка стола, `Icon_Station_*` есть у 2 типов, `Icon_Know_*` не под Resources | Глифы маркеров одинаковые | Текстовый glyph по `StationType` (код CR/SM/…). Спрайты — контент-задача генерации + `Resources`-пути |
| G6 | До первого DTO знаний/стата/инвентаря сет пуст = ложное «не знаю» | Мерцание маркеров на старте | Состояния «нет данных» в фиде до первого события каждого источника; новых запросов не надо |
| G7 | Расхождение доков и диска: `docs/dev/T-GT01_E2E_JOURNEY.md:15` говорит 3352 рецепта/3306 GT, на диске 3354 ассета, Blueprint ×3335 | Мелочь, но цифры в UI CN брать из рантайм-реестра, не из доков | — (заметка для будущих сверок) |
| G8 | F12 OpenAllRecipes: UI-флаг ≠ сет знаний; сервер-флаг только хосту | Админ-сессия: CN по сету покажет «не знаю» | Своя see-all политика мода (паттерн `CnDataFeed.AdminSeeAll`), не читать чужой флаг |

**Итог по серверным запросам**: полноценный CN-слой (станции из конфигов, рецепты,
знания, чертежи с базовыми ценами, «где делается», «хватает ли») собирается
**целиком из клиентских данных** — Resources-SO, три клиентских стейта и живые
`CraftingStation` в загруженных сценах. Новые DTO/RPC нужны только если захочется
(а) станции в незагруженных сценах с актуальными позициями и (б) живые цены рынка
дистанционно — обе фичи вне минимального скоупа.

---

## Финал: готовый API для CN по пунктам

| Вопрос игрока | Источник данных (клиент) | Ключ/паттерн |
|---|---|---|
| Какие рецепты я знаю? | `RecipeKnowledgeClientState.KnownRecipeIds` + событие `OnRecipeKnowledgeUpdated` | `RecipeKnowledgeClientState.cs:20,23,47-57` |
| Знаю ли рецепт X? | `KnownRecipeIds.Contains(recipeId)` | паттерн `CraftingWindow.cs:2662-2668` |
| Сколько знаю по станции? | `config.AllowedRecipes ∩ KnownRecipeIds` | паттерн `CraftingWindow.cs:842-857`; конфиги — `Resources.LoadAll<CraftingStationConfig>("Crafting/Stations")` |
| Что умеет станция / её рецепты? | `CraftingStationConfig` (SO в Resources) | `CraftingStationConfig.cs:89-96`; инвентаризация §2.3 |
| Список всех рецептов, по выходу/предмету | `RecipeClientRegistry.GetAllRecipes()` + свой индекс | `RecipeClientRegistry.cs:50-54`; полей хватает: `RecipeData.cs:156-172` |
| Где живые станции? | `FindObjectsByType<CraftingStation>` в загруженных сценах (+ `InteractableManager.GetCraftingStations()` для рядом) | `CraftingStation.cs:36-45`; ⚠️ GT не расставлены (G1) |
| Позиция станции (FO-safe) | живой `transform.position` каждый тик; глобально — минус `CumulativeRebaseOffset` | `GlobalMotionControlledRebaseSlice.cs:89`; паттерн `CnDataFeed.cs:943-944`, `WorldAltitude.cs:7-11` |
| Занята ли станция / что крафтит | реплицированные `CurrentState/ActiveRecipeId/CurrentOwner` | `CraftingStation.cs:24-39` |
| Где взять чертёж GT? | `RecipeData.KnowledgeUnlockItem/Id/Description` + цена из `ItemData.basePrice` чертежа; CR — ещё квест Игнатия | `RecipeData.cs:167-170`; `GT01PilotContentBuilder.cs:251-259`; рынок `MarketConfig_Primium.asset:936-991` |
| Где делается предмет X? | обратный индекс по `Outputs[].item` + станции по `AllowedRecipes` + статус знания | §5; `ItemData` — `ItemType.cs:23-94`, `ItemRegistry.cs:72-82` |
| Могу скрафтить сейчас? | known && INT-tier (`StatsClientState`) && bag-count по ИЛИ-слотам (`InventoryClientState` снапшот) | предикат §6.2; паттерны `CraftingWindow.cs:2601-2708` |
| Живая цена чертежа | только `MarketClientState.CurrentSnapshot` в зоне рынка | `MarketClientState.cs:28-29,121-135`; дистанционно — пробел G3 |

**Главные пробелы**: G1 (нет размещённых GT-станций — маркеры появятся после
контент-расстановки), G3 (цены только базовые, живой рынок — только на месте),
G5 (нет разных иконок станций), G6 (стартовое «нет данных» ≠ «пусто»).
Всё остальное — клиент-only вычисление из существующих SO и стейтов, без новых RPC.
