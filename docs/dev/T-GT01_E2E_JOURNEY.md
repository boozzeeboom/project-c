# T-GT01 — E2E-аудит пути нового игрока «от нуля до первого сложного изделия»

**Дата:** 2026-12-11 · **Режим:** только чтение кода/ассетов/спеки (Play Mode не запускался, код не правился, коммита нет).
**Состояние дерева:** HEAD `11b1096ed` (T-GT01R1 завершён). Подсчёты ниже — парсингом `docs/dev/gtnh/gt07_spec.json`, ассетов в `Assets/_Project/Resources/Crafting/**`, `Trade/Data/Markets/**`, сцен `Scenes/World/*.unity` скриптами в этом заходе; не по отчётам.

## Вердикт одной фразой

Легальный путь «чертёж → знание → крафт» по данным собран полностью (предметы, рынок, квест, код открытия), но **физически пройти путь до `pump_lv` нельзя**: GT-станции не стоят ни в одной сцене, конфиги станций отстают от спеки на 167 R1-рецептов, у большинства GT-сырьевых предметов нет мирового источника, а химия E1–E3 после R1 снова замкнута на воду без входа. Единственный реально проходимый GT-сегмент новичка — Fe/Cu-слитки с узлов → `plate/gear/bolt` (и то после расстановки станций). Отдельно: диалог Игнатия «открыть все» открывает **все** рецепты, включая GT, — гейт чертежей обходится одной репликой.

## 1. Старт: что есть у нового игрока

| Факт | Доказательство |
|---|---|
| Инвентарь пуст (нет стартового кита, нет кирки) | `InventoryData(bool)` создаёт пустые списки: `Assets/_Project/Scripts/Core/InventoryData.cs:69-80`; новый игрок = `new InventoryData(true)` (`Items/Core/InventoryWorld.cs:318-326`) |
| Знаний рецептов — 0. Все 3352 рецепта на диске закрыты: GT 3306 × Blueprint(type1), легаси 27×Blueprint + 18×NpcTeach + 1×QuestReward, type0(None) — **0** | Подсчёт по `Resources/Crafting/Recipes/*.asset` (`_knowledgeUnlockType`); серверный гейт не знает исключения None: `Scripts/Crafting/CraftingServer.cs:328-334` (`IsRecipeKnown` ИЛИ F12-сессия) |
| Свежий сейв: `knownRecipes = []` | `Quests/Persistence/QuestSaveData.cs:97` |
| Стартовые кредиты: **1000 CR** (обе репозиторные реализации) | `Trade/Scripts/Repository/ServerFileRepository.cs:23,44`; `PlayerPrefsRepository.cs:26,39`; выбор репозитория: `Trade/Scripts/Network/MarketServer.cs:46,97-98` |
| INT/STR/DEX тиры 0, XP 0 | `Scripts/Stats/PlayerStats.cs:32` (`Default => default`), `:127-130` |

**Онбординг-рампы, которые реально есть в игре:**

- **Архивный стенд у Миры** (`[CraftingKnowledge_ArchiveStand]`, сцена `WorldScene_0_0`, постановка: `Editor/Crafting/CraftingContentBuilder.cs:1377-1383,1525-1531`). При подходе серверно открывает рецепты из списка (`Scripts/Knowledge/KnowledgeRevealTrigger.cs:43-62`). Но список устарел: `recipe_copper_ingot` и `recipe_iron_ingot` — удалённые self-loop рецепты, их ассетов на диске больше нет (проверено; удалены коммитом `5f87fcbdf`). Реально стенд сегодня открывает только `recipe_wpn_knife_steel` + `recipe_arm_mining_helmet`.
- **Игнатий** (`[RecipeMaster_Ignatius]` рядом с Мирой, `CraftingContentBuilder.cs:1293-1325`): меню учит 28 легаси-рецептов по категориям (`:1111-1114`), кнопка «Получить комплект всех ресурсов (×5)» выдаёт все легаси-ингредиенты + 3 инструмента, включая кирку (`:1045-1079`; кирка в ассете диалога: `dlg_recipe_master_ignatius.asset:2213`), кнопка «Открыть ВСЕ рецепты» (`:1096-1100`, ассет: `dlg_...:163-193`, `stringParam: all`).
- **Кирка легально также продаётся** у торговца `Merchant_057_Table` (`Quests/Data/Merchants/Merchant_057_Table.asset:30-33`, цена — дефолт предмета).

⚠️ **Критично:** «Открыть все» Игнатия = `DialogueActionType.UnlockRecipe` со строкой `all` → `CraftingWorld.UnlockAllRecipes(clientId)` (`Quests/Network/QuestServer.cs:2101-2124`), а это открывает **все зарегистрированные рецепты без разбора**, включая 3306 GT (`Scripts/Crafting/CraftingWorld.cs:251-262`; реестр грузит все из `Resources`: `:54-61`). Т.е. вся экономика чертежей обходится одним разговором у стартового NPC. В мастер-ревью этот обход не отмечен (там F12 назван единственным нелегитимным каналом).

**Ресурсные узлы (что даёт мир):** конфигов ровно 5 (`Resources/ResourceNodes/`), в `WorldScene_0_0` каждый расставлен **по одному разу** (GUID конфига встречается 1 раз на тип):

| Конфиг | Добыча (`_resultItem`) | Инструмент обязателен | Выход/сбор |
|---|---|---|---|
| `ResourceNode_IronVein.asset:16-27` | Железный слиток (= ассет `gt_ingot_fe`, GUID `7234a95b…`) | Кирка (`:18-19`) | 1–2 × 5 сборов, 2.8 с |
| `ResourceNode_CopperVein.asset:16-27` | Медный слиток (= `gt_ingot_cu`, GUID `66d116b9…`) | Кирка | 1–2 × 5, 2.6 с |
| `ResourceNode_Tree.asset:16-27` | Teak Beam | Топор плотника | 1–2 × 4 |
| `ResourceNode_PlantHerb.asset:16-27` | Crystals | Геологический молоток | 1–2 × 4 |
| `ResourceNode_RawAntigrav.asset:16-27` | Raw Antigrav | Кирка | 1 × 3 |

Механика строгости: `_requireToolStrictly=1` у всех пяти (`ResourceNodeConfig.cs:67-69`); без инструмента сбор не стартует. **Руд (gt_ore_*/gt_blockraw_*) узлы не дают вообще** — только готовые Fe/Cu-слитки, и именно эти ассеты переиспользуются GT-каталогом (`gt_ingot_fe.file = Item_Resources_Железный_слиток.asset`, reuse в спеке) — это единственная стыковка легаси-мира с GT-цепочками.

## 2. Первый чертёж: квест Игнатия и рынок PRIMIUM

### Квест — ✅ работает по всем трём слоям

- Билдер: `CraftingContentBuilder.cs:979-985` добавляет `pickupItem = Item_Tech_GTBlueprintCrusher`, `:987-992` — `credits=150`, unlocks ship_key + agrav sword.
- Ассет на диске: `Quests/Data/Quests/quest_craft_apprentice.asset` — `rewards.credits: 150`, `items[0].pickupItem` GUID `0ecd784b…` = `Item_Tech_GTBlueprintCrusher.asset`, `oneShot: 1`, цель `TalkToNpc npc_recipe_master_ignatius`.
- Рантайм: `Quests/Core/QuestWorld.cs:1807-1842` (`pickupItem` → `ResolveItemId` → `AddItemDirect` ×count) → `InventoryWorld.PublishItemAdded` (`Items/Core/InventoryWorld.cs:1020`) → `CraftingWorld.TryUnlockRecipesByItem` (`Scripts/Crafting/CraftingWorld.cs:278-319`: референсный матч `:291`, батч-персист одним `SavePlayer` `:307-317` — хич LT из BLUEPRINT_DESIGN §8 закрыт).

### Рынок PRIMIUM — ✅ данные полны, ⚠️ экономика старта тонкая

- Все 7 записей есть: `Trade/Data/Markets/MarketConfig_Primium.asset` (`buyCommission: 1.15` — строка 26; `gt_cr` — строка 936, `gt_crx` — строка 984 и т.д.): `basePrice` 500/800/800/1000/1500/2000/2000, `initialStock: 5`, `regenPerTick: 0.01`, `allowBuy: 1`, `allowSell: 0`.
- Ссылки целы: `definition` → `TradeItem_gt_*.asset` (все 7, проверено разрешением GUID), дефиниции в `TradeItemDatabase.asset`, предметы в `ItemRegistry.asset` (GUID всех 7 присутствуют), курсы Exchange 1:1 (`Resources/Exchange/DefaultExchangeRate.asset`, блоки `gt_cr…gt_crx`: `warehouseQty:1 → inventoryQty:1`).
- Эффективная цена при свежем рынке: `price = base × (1+demand−supply) × eventMult`, клемп `[0.5; 5.0]` (`Trade/Scripts/Service/PriceFormula.cs:48-52`), покупка поднимает спрос +0.02/шт (`:71-76`); с комиссией 1.15: `gt_cr` ≈ **575**, `gt_sm/gt_pr` ≈ 920, `gt_wm` ≈ 1150, `gt_lt` ≈ 1725, `gt_as/gt_crx` ≈ 2300.
- **Откуда у новичка деньги:** стартовые 1000 CR покрывают `gt_cr` (575) или один из `gt_sm/gt_pr` (920) впритык; квест Игнатия даёт чертёж CR бесплатно + 150 CR. Остальные станции на старте не купить. Источники дохода новичка по факту: квестовые награды (этот квест — 150 CR; прочие квесты CSV в этом аудите не сверялись), продажа NPC-торговцам (`allowPlayerSellToNpc`, sellback ×0.4 — `Merchant_057_Table.asset:17-18`), контракты (`Trade/Scripts/Core/ContractWorld.cs`, суммы не сверялись). Продажа добытых Fe/Cu-слитков через рынок **не работает как ожидалось**: для `resource_iron_box`/`resource_copper_box` в `DefaultExchangeRate.asset` записей нет вообще (grep — 0), т.е. коробки железа/меди на PRIMIUM купить можно (basePrice 112/128, stock 40), а распаковать нечем; обратный Pack железных слитков тоже не задан (в 115 записях Exchange нет ни одной с именем железного/медного слитка).

## 3. Цепочка первого изделия: руда → … → motor_lv → pump_lv

Сразу поправка к постановке: в актуальной спеке `motor_lv` **не потребляет** gear/bolt/plate_fe. Фактические входы — см. таблицу. Рецепты сверены спека↔диск (примеры: `Recipe_GtCrCrushFe.asset:26-44`, `Recipe_GtAsPumpLv.asset`).

| Шаг | Рецепт (станция, INT) | В конфиге станции? | Сырьё в мире? | Итог |
|---|---|---|---|---|
| `gt_ore_fe → gt_crushed_fe` | `recipe_gt_cr_crush_fe` (CR, INT0) | ✅ IN | ❌ `gt_ore_fe` нигде не добывается и не продаётся | ⚠️ обходится узлом (слиток напрямую) |
| `crushed → gt_dust_fe` | `recipe_gt_cr_crushed_dust_fe` (CR, INT0) | ✅ IN | через предыдущий шаг | ⚠️ тот же обход |
| `dust → gt_ingot_fe` | `recipe_gt_sm_smelt_dust_fe` (SM, INT0) | ✅ IN | узел даёт тот же ассет слитка | ✅ |
| `ingot → gt_plate_fe` | `recipe_gt_pr_plate_fe` (PR, INT1, 48 с) | ✅ IN | Fe-слиток с узла | ✅ (если станция стоит) |
| `ingot ×4 → gt_geargt_fe`, `ingot → gt_bolt_fe ×8` | `recipe_gt_lt_gear_fe` / `_bolt_fe` (LT, INT2) | ✅ IN | Fe-слиток | ✅ (если станция стоит) |
| `gt_ingot_steel` (вход в гальванизацию) | легаси `recipe_steel_ingot`: 2×`gt_ingot_fe` + 1× Galvanized Sheet Steel (`Recipe_SteelIngot.asset:24-44`, INT1) | легаси-станция | ✅ лист покупается коробкой (310 CR, Unpack 100 шт), железо — узел | ✅ |
| `gt_dust_steel` (для болтов оцинковки) | `recipe_gt_sm_steel_dust` (SM, INT1): `gt_dust_wroughtiron` + угольная альтернатива | ✅ сам рецепт IN, но `recipe_gt_cr_crushed_dust_wroughtiron` **MISSING** из CR | ❌ `gt_ore_wroughtiron`/`gt_blockraw_wroughtiron` — без мирового источника | ❌ **блокер** |
| `gt_plate_steelgalvanized` | `recipe_gt_pr_plate_steelgalvanized` (PR, INT1) от `gt_ingot_steel` | ❌ **MISSING** из PR | слиток — ✅ (см. выше) | ❌ **блокер конфига** |
| `gt_platecurved_steelgalvanized` | `recipe_gt_pr_platecurved_steelgalvanized` (PR, INT2) | ❌ **MISSING** из PR | — | ❌ **блокер конфига** |
| `gt_bolt_steelgalvanized` | `recipe_gt_lt_bolt_steelgalvanized` (LT, INT2) | ❌ **MISSING** из LT | пыль стали — ❌ | ❌ **блокер** |
| `gt_cablegt01_sn` (олово в мотор) | `recipe_gt_wm_cablegt01_sn` (WM, INT1) от `gt_stick_sn` (LT от пыли Sn) | ❌ **MISSING** из WM | ❌ `gt_ore_sn` нет в мире/рынке; легаси Technical Tin — **другой ассет**, в GT-рецептах не участвует | ❌ **блокер** |
| `gt_wiregt01_cu` | `recipe_gt_wm_wiregt01_cu` (WM, INT1) от `gt_ingot_cu` | ✅ IN | ✅ медный узел | ✅ |
| `gt_comp_motor_lv` | `recipe_gt_as_motor_lv` (AS, INT2): cableSn×2 + wireCu×4 + stick_steelgalv + stick_ironmagnetic + platecurved_steelgalv | ✅ IN (сам рецепт) | ❌ три из пяти входов выше | ❌ **блокер по входам** |
| `gt_screw_steelgalvanized` | `recipe_gt_as_screw_steelgalvanized` (AS, INT2) от болтов | ❌ **MISSING** из AS | ❌ | ❌ **блокер** |
| `gt_ring_rubber` | `recipe_gt_lt_ring_rubber` (LT, INT1) ← `gt_plate_rubber` (PR) ← `gt_dust_rubber` (CRX) ← пар | ❌ все три **MISSING** из конфигов | ❌ пар из воды-цикла (§5) | ❌ **блокер** |
| `gt_comp_pump_lv` | `recipe_gt_as_pump_lv` (AS, INT2): screw×2 + platecurved + motor + rotor + ring_rubber | ✅ IN (сам рецепт) | ❌ входы выше | ❌ **блокер по входам** |

**Инструменты (tools) — не блокер, но расхождение дизайна:** в спеке у сотен LT-рецептов `tools: IL.Shape_Extruder_*`, у помпы — `craftingToolScrewdriver/Wrench`. Билдер инструменты в ассеты не переносит: в `RecipeData` поля tools нет, в ассете помпы упоминание только в описании; рантайм проверяет лишь станционный MetaRequirement (`CraftingServer.cs:386-391`). Т.е. gear/bolt делаются без экструдер-формов — проходимо, но спека ≠ поведение.

### INT-гейт — ✅ проходим (математика сходится)

- Пороги: `XpForNextTier(t) = 100 × 1.5^t` (`Scripts/Stats/ExperienceConfig.cs:73-77`; ассет: `Resources/Stats/ExperienceConfig_Default.asset:16,26-27` — crafting 5 XP/предмет, base 100, growth 1.5). Кумулятивно: T1=100, T2=250, T3=475, T4=812.5, T5=1318.75.
- Источники INT: крафт даёт **дважды** — генерический XP из события (`StatsServer.cs:307-313`, 5 × кол-во выходов; маппинг Crafting→Intelligence: `StatSourceMapConfig.cs:21`) **плюс** `CustomIntXpReward` при сборе (`CraftingServer.cs:625-630`; по спеке: INT0-рецепт 15, INT1 26, INT2 43, INT3 74, INT4 125, единственный INT5 213). Добыча даёт STR, не INT (`StatSourceMapConfig.cs:17`) — «намайнить» INT нельзя, только крафтить/торговать/диалоги/квесты/пилот (мелкие INT-источники: exchange 2/op, market 1/op, quest 3+10, dialog 1 — `ExperienceConfig_Default.asset:17-21`).
- Итог по факту: T1 ≈ 5 крафтов INT0 (по 20 XP), T2 ≈ ещё 5 крафтов INT1 (по 31), T3 ≈ 5 крафтов INT2 (по 48), T4 ≈ 8 крафтов INT2, T5 ≈ 11 крафтов INT2 или 4 крафта INT3 (по 79). Гейт сравнивает **базовый тир**, а не эффективный стат с экипировкой (`CraftingServer.cs:340-343`); трата XP на скиллы тир не понижает (`StatsServer.cs:512-534`).
- Распределение INT в спеке (3306): T0=441, T1=1714, T2=1142, T3=3, T4=5, T5=1 — все T3+ это 9 bath-рецептов AS. Цепочка до помпы упирается в INT2 — в пределах достижимого.

## 4. Сложный путь: circuit board (AS) → bath-схемы (AS, INT T3–T5)

- **Платы в спеке производимы** (R1): 16 рецептов AS на диске (`Recipe_GtAsCircuitBoardGood.asset:25-49` — plate_cu + foil_cu×2 + wirefine_sn; INT0–2 по BOARDS_DESIGN). **Но ни одного из 16 нет в `Station_Assembler.asset`** — все 16 в missing-списке конфига (§6). Сервер на старте рецепта вне `AllowedRecipes` отвечает отказом (`CraftingServer.cs:371-384`), т.е. знание без конфига бесполезно.
- **Носители припоя производимы в спеке**: `recipe_gt_sm_pour_solder_carrier_{sn,pb,solderingalloy}` (SM, INT0, от слитков Sn/Pb/SolderingAlloy) — ассеты на диске есть, **в `Station_Smelter.asset` отсутствуют** (все 3 в missing-списке). Плюс слитки Sn/Pb/SolderingAlloy в мире недоступны (нет узлов/рынка GT; см. §3 про Sn).
- **Bath-рецепты сами в конфиге AS есть** (`bath_circuit_basic_sn`, `…_good_sn`, `…_advanced_solderingalloy`, `…_elite_solderingalloy`, `…_ultimate_solderingalloy` — все IN, проверено), INT1–5, вход: плата ×1 + носитель (с ANY-альтернативами трёх носителей, напр. `recipe_gt_as_bath_circuit_basic_sn` в спеке).
- **Легаси-цепочка board_basic (PR, INT1)** тоже упирается в конфиги: `recipe_gt_pr_circuit_plate_empty` MISSING из PR, `recipe_gt_cr_dusttiny_cu` MISSING из CR, `recipe_gt_pr_plategemtiny_si` MISSING из PR; плюс `plate_si` требует кремниевой руды/пыли — мирового источника Si нет.
- INT для T3–T5 достижим по §3 (гринда на T5 — порядка 1300 XP ≈ 27 крафтов уровня INT2; это долгий, но не закрытый путь). Итог по bath-пути: **блокер** (конфиги + мировые источники Sn/Si/Pb), не INT.

## 5. Химия: входы E1–E3

Формально рецепты R1 на диске есть и совпадают со спекой:

- E1 `recipe_gt_crx_entry_saltwater`: `gt_dust_na×1 + gt_fluid_steam×3 → gt_fluid_saltwater×4` (INT1)
- E2 `recipe_gt_crx_entry_sulfur`: `gt_fluid_fuel×1 + gt_fluid_air×2 → gt_dust_s×1` (`Recipe_GtCrxEntrySulfur.asset:25-46`, INT1)
- E3 `recipe_gt_crx_entry_fluorine`: `gt_dust_al2o3×10 + gt_dust_charcoal×3 → gt_fluid_fluorine×1` (INT1)

**Но достижимости от сырья нет.** В исходном CHEM_DESIGN входами были «источники без производителя»: пыль Na, бутыли steam/fuel/air, уголь. R1-блок `ce932b8a3` добавил им производителей — и все они завязаны на воду:

- `gt_fluid_steam ← gt_fluid_water` (`recipe_gt_crx_fluid_steam`), `gt_fluid_air ← steam`, `gt_fluid_fuel ← gt_dust_coal + steam`, `gt_dust_na ← gt_dust_nacl` (цикл), `gt_dust_al2o3 ← gt_dust_fe2o3 + molten_al`, а `fe2o3 ← gt_dust_fe + steam`.
- У `gt_fluid_water` **16 производителей — все внутри химического цикла** (rec_29/30/32/34/41/42/43/44/45/49/68–71…: входы — HF, H2SiF6, NaOH, CaCO3, H2S, HNO3 и т.п.). Внешнего входа нет.
- Мирового источника бутылей/пылей тоже нет: GUID предметов воды/натрия/топлива встречаются только в ассетах рецептов (поиск по всему `Assets/`); в рынках всех локаций GT-предметов ровно 7 — чертежи (подсчёт по `Trade/Data/Markets/*.asset`), в Exchange GT-только чертежи.

Полный фикспойнт по спеке (источники = 44 предмета без производителя: руды/блоки руд + 7 чертежей): **достижимо 556/622, недостижимо 66** — все жидкости кроме расплавов (вода, пар, воздух, топливо, кислоты, газы…), пыль Na/K/Mg/S/Ca и их соли, `gt_dust_al2o3`, `gt_dust_fe2o3`, резиновая цепочка (`dust_rubber/plate_rubber/ring_rubber`), все 5 помп, конвейер LV, `gt_stick_c/graphite/sticklong_*` (двухцикловое кольцо stick↔sticklong без входа). Т.е. CHEM_DESIGN-доказательство «614/614 после E1–E3» опиралось на предположение «источники спеки = доступны в мире»; реализация R1 это предположение сломала, подставив производителей вместо мировых источников. Дополнительно все 14 R1-рецептов CRX (E1–E3, fluid_*, na_from_nacl, ca_from_brine, fe2o3, rubber_dust) **отсутствуют в конфиге реактора** (§6) — даже при наличии входов станция их не примет.

## 6. Станции: префабы, конфиги, получение игроком

- **Префабы существуют и привязаны к конфигам**: `Prefabs/Stations/Crafting/Station_*.prefab` (7 GT + легаси), GUID конфига внутри каждого префаба присутствует (проверено все 7 GT).
- **Конфиги станций устарели ровно на R1**: `AllowedRecipes` в ассетах = 3139 суммарно (CR 81, SM 244, PR 78, WM 57, LT 2316, AS 252, CRX 111), в спеке `recipes` — 3306. Причина найдена точная: билдер строит конфиги из `spec.stations[].recipeIds` (`Editor/Crafting/GT01PilotContentBuilder.cs:364-398`, список станций — `:50`), а в `gt07_spec.json` секции `stations[].recipeIds` остались старыми (сумма 3139), хотя R1 добавил рецепты в `recipes[]`. Перезапуск билдера без правки спеки конфиги не починит. Missing по станциям: CR 36 (в т.ч. `crushed_dust_wroughtiron`, `coal_dust`, `charcoal_dust`, `dusttiny_*`), SM 4 (3×pour_carrier + smelt_dust_al2o3), PR 75 (все nugget-формы, `plate_rubber`, `plate_steelgalvanized`, `platecurved_*`…), WM 6 (в т.ч. `cablegt01_sn`), LT 11 (в т.ч. `bolt_steelgalvanized`, `ring_rubber`), AS 21 (16 плат + `screw_steelgalvanized` + motor EV/HV/MV/ULV), CRX 14 (E1–E3 + fluid_* + rubber).
- **В сценах GT-станций нет**: GUID префабов `Station_Crusher/Smelter/FormingPress/Wiremill/Lathe/Assembler/ChemicalReactor` — 0 вхождений во всех 24 `WorldScene_*.unity`. В `WorldScene_0_0` стоят только легаси-столы у Миры (`[CraftingStation_Workbench]` и др. — по 1 каждого, примитивы билдера `CraftingContentBuilder.cs:1332-1374`) + Игнатий + стенд.
- **Игрок станцию получить не может вообще**: `StationItem`/крафта станции/плейсмента в рантайме нет (поиск по `Scripts/` — пусто; компонент прямо помечен «scene-placed»: `Scripts/Crafting/CraftingStation.cs:1-2`, регистрация при спавне `:56-101`). Станции — только редакторская расстановка (это и было в FULL_REVIEW «не входит в бэклог», но для E2E-пути это блокер №1).

## 7. Бутылки жидкостей и «мл» в UI

- Количество в рецептах — **бутылями** (бутыль = 1000 мл): жидкости в спеке с именами вида «Вода (бутыль 1000 мл)», носители — «Носитель припоя Tin (72 мл)», расплавы — «Тигель: расплав Tin (144 мл)».
- Игрок видит объём **только как часть имени предмета** в чипах ингредиентов и в текстовом описании рецепта (билдер пишет «Топливо (бутыль 1000 мл)x1; Воздух (бутыль 1000 мл)x2… Требуется Интеллект T1+» — `Recipe_GtCrxEntrySulfur.asset:17-23`). Отдельной объёмной нотации в Crafting UI нет (поиск «мл» по `Scripts/Crafting/UI/` — пусто).
- Путаница масштаба: бутыль 1000 мл и «бутыль» расплава 144 мл показываются одинаково «×N», разница видна лишь по имени. Статус: **OK с минорным UX-долгом**, не блокер (и сейчас недостижимо по §5).

## Итоговая таблица шагов

| Шаг пути | Статус | Доказательство (кратко) |
|---|---|---|
| 1. Старт без знаний | ⚠️ частично | 0 рецептов, пустой инвентарь, 1000 CR (§1); рампы есть (стенд протух на 2/4, Игнатий учит легаси-28) |
| 2а. Чертёж CR квестом | ✅ ок | ассет+билдер+рантайм сходятся (§2) |
| 2б. Чертежи рынком PRIMIUM | ✅ данные / ⚠️ цены | 575…2300 CR при старте 1000 (§2) |
| 3а. Fe/Cu: слиток→plate→gear/bolt | ⚠️ ок при условиях | рецепты в конфигах, INT достижим; нужны расставленные станции + знания (§3) |
| 3б. → motor_lv | ❌ блокер | cableSn: нет сырья и нет в конфиге WM; гальванизация: нет в конфигах PR/LT (§3) |
| 3б. → pump_lv | ❌ блокер | screw/ring_rubber: нет в конфигах; резина: нет пара (§3, §5) |
| 4. Плата + bath T3–T5 | ❌ блокер | платы и носители отсутствуют в конфигах AS/SM; Sn/Si нет в мире; INT — не проблема (§4) |
| 5. Химия E1–E3 от сырья | ❌ блокер | входы замкнуты на воду без входа; 66 предметов недостижимы; R1-рецепты CRX нет в конфиге (§5) |
| 6а. Префабы+конфиги станций | ⚠️ префабы ок / ❌ конфиги stale | конфиги = 3139 из 3306 (§6) |
| 6б. Поставить станцию в мире | ❌ блокер | 0 GT-станций во всех сценах, плейсмента нет (§6) |
| 7. Бутылки/мл в UI | ✅ ок (минор) | объём в имени предмета и описании (§7) |
| Обход: Игнатий «все» | ⚠️ дыра гейта | UnlockAllRecipes открывает и GT (§1) |

## Блокеры и рекомендации (по приоритету)

1. **[CRITICAL] GT-станции не расставлены в мире.** Рекомендация: расставить 7 префабов под `WorldRoot_0_0` у кластера Примума (рядом с легаси-столами у Миры), прогнать Bake Pilot Catalog + F8/F9 по пайплайну floating-origin. Без этого §3–§5 не тестируются даже вручную.
2. **[CRITICAL] Конфиги станций отстают на 167 рецептов.** Причина: `gt07_spec.json` → `stations[].recipeIds` не обновлён при R1, а билдер строит `AllowedRecipes` именно по нему (`GT01PilotContentBuilder.cs:383-388`). Рекомендация: перегенерировать `stations[].recipeIds` из `recipes[]` по полю `station` (CR 117, SM 248, PR 153, WM 63, LT 2327, AS 273, CRX 125), перезапустить Build All, сверить счётчики конфигов со спекой. Это один проход спеки+билдера, разблокирует все R1-цели (платы, носители, E1–E3, резину, кабели).
3. **[CRITICAL] Нет мировых источников GT-сырья, кроме Fe/Cu-слитков (и легаси-стали).** Рынки GT-товаров не содержат (только чертежи), узлов под Sn/Pb/Al/Si/W/Ni/Zn/углерод нет, легаси-коробки распаковывают **другие ассеты** (Technical Tin ≠ `gt_ingot_sn`, Galvanized Sheet Steel ≠ `gt_plate_steelgalvanized`, Activated Charcoal ≠ `gt_dust_charcoal`). Рекомендация: выбрать одну стратегию — либо ноды+рынок для `gt_ore_*/gt_blockraw_*/gt_ingot_*`, либо переиспользование легаси-ассетов в спеке (как сделано для Fe/Cu/Steel). Заодно починить Exchange: добавить записи для `resource_iron_box/resource_copper_box` и корректные имена (сейчас `resource_technical_rubber_box → "Technical Rubber"` не матчится с `itemName` «Резиновая пластина» ассета `Item_Resources_Technical_Rubber` (`ResourceExchangeResolver.cs:91-96` — матч по точному `itemName`), распаковка резины мертва).
4. **[CRITICAL] Химия замкнута на воду.** Рекомендация: дать воде (и/или пыли Na) настоящий внешний вход по исходному CHEM_DESIGN — мировой предмет/рыночная бутыль/нодовый ресурс, а не рецепт из цикла; после этого E1–E3 заработают как задумано (фикспойнт 614/614 из дизайна). Проверить, что `gt_fluid_water` останется достижим именно этим входом, а не «производителями» R1.
5. **[HIGH] Игнатий «открыть все» обходит чертежи.** Рекомендация: ограничить ветку `all` легаси-28 (фильтр по станциям type<6 или префиксу `recipe_gt_` в `UnlockAllRecipes`) и убрать тестовые кнопки за dev-флаг; иначе пункты 2а/2б теряют смысл.
6. **[HIGH] Bath-путь закрыт конфигами и сырьём Sn/Si даже при живых платах.** Снимается пунктами 1–3 (before: 16 плат в AS-конфиг, 3 носителя в SM-конфиг, источники Sn/Si/Pb).
7. **[MEDIUM] Стартовая экономика чертежей:** при 1000 CR доступны только `gt_cr` (бесплатно квестом) и по одному из `gt_sm/gt_pr`. После разблокировки станций — тюнинг цен/стартового баланса или квестовые чертежи для SM/PR по образцу CR.
8. **[LOW] Прочее:** инструменты из спеки не энфорсятся (решить: энфорсить или убрать из описаний); стенд открывает 2 удалённых рецепта — почистить список (`CraftingContentBuilder.cs:1526-1527`); `plate_fe` 48 с против медианы GT 6 с — выровнять; объём «144 мл» расплавов показывать в UI иначе, чем бутыли 1000 мл; чертежи компаньонов (20 легаси) каналов выдачи не имеют (проверено по GUID на примере Zmey — в купеческих таблицах отсутствует) — путь им даёт только Игнатий-«все».

## Что чинить первым

Порядок именно такой: **(1) расставить станции → (2) перегенерировать `stations[].recipeIds` и конфиги → (3) дать миру источники сырья (Sn/Pb/Al/Si/C/сталь-пыль) и единый вход в химию (вода/Na)**. После этих трёх шагов путь «Fe/Cu-слиток → plate/gear/bolt (INT2) → motor_lv → pump_lv → плата → bath T3» становится проходимым по данным; INT и чертежи к тому моменту уже готовы (INT-математика сходится, цепочка чертежей цела). Параллельно закрыть Игнатий-«все», иначе весь чертёжный гейт останется декоративным.
