# T-GT01 — Аудит рецептной системы (RecipeData): старые vs GT-рецепты как единый каталог

**Дата:** 11.12.2026 · **Режим:** только чтение (YAML-ассеты + `gt07_spec.json` парсились скриптами Python/PowerShell по диску). Play Mode не запускался, код/ассеты не правились.
**Источники:** `Assets/_Project/Scripts/Crafting/RecipeData.cs` (`_recipeId`, `_knowledgeUnlockType/Id/Item`, `_requiredIntelligenceTier`, `_craftSeconds`, `Ingredients[].alternatives`), `CraftingStationConfig.cs` (StationType 0–12, `_allowedRecipes`), `docs/dev/gtnh/gt07_spec.json` (заявлено 3139 рецептов, 66 с alternatives).

**Краткий вердикт:** механически каталог унифицирован полностью — GT-часть на диске байт-в-байт (по полям) совпадает со спекой 3139/3139, все рецепты достижимы через станции. Проблемы не в расхождениях спека↔диск, а в смысловых разрывах единого каталога: у GT-«чертежей» нет источника открытия в рантайме, 16 плат схем никто не производит, две старые выплавки едят сами себя, химия CRX висит в закрытых циклах без входа.

---

## 1. Число ассетов рецептов: диск vs спека

Поиск RecipeData сделан по `m_Script.guid = 8b48ce019ea4ade43829203fc1cc6444` (мета `RecipeData.cs`) по всем `*.asset` проекта — не по имени файла.

| Показатель | Значение |
|---|---|
| Spec `gt07_spec.json` → `recipes[]` | **3139** (уникальных) |
| RecipeData-ассетов на диске (по script-guid) | **3187** |
| из них: GT (`recipeId` есть в спеке ≡ префикс `recipe_gt_`) | **3139** |
| из них: старые (нет в спеке) | **48** |
| RecipeData вне `Assets/_Project/Resources/Crafting/Recipes/` | **0** (все 3187 там; каталог грузится `Resources.LoadAll<RecipeData>("Crafting/Recipes")` — `CraftingWorld.cs:56`) |
| Файлов всего в папке `Resources/Crafting/Recipes/` | 3189 = 3187 рецептов + **2 чужих ItemData** (см. §5) |
| Рецептов из спеки без ассета | **0** |
| GT-рецептов на диске вне спеки | **0** |

Старые 48 (disk-only множество): `recipe_arm_*` ×10, `recipe_companion_comp_fly_*` ×10, `recipe_companion_comp_gnd_*` ×10, `recipe_wpn_*` ×8, слитки ×5 (`bronze/composite/copper/iron/steel`), `recipe_mod_*` ×2, `recipe_ship_key_light` ×1. Полный список — по файлам `Recipe_Arm_*.asset`, `Recipe_Companion_*.asset`, `Recipe_Wpn_*.asset`, `Recipe_*Ingot.asset`, `Recipe_Mod_*.asset`, `Recipe_ShipKeyLight.asset` в той же папке.

Расхождений количества нет: 3139 (GT) + 48 (старые) = **3187**, что и лежит на диске.

**Полевая сверка GT диска со спекой — 0 расхождений по всем 3139:** последовательность ингредиентов, последовательность выходов, количества ингредиентов, `alternatives`, `_requiredIntelligenceTier`, `_craftSeconds`, `_customIntXpReward` совпадают везде. `knowledge` в спеке = `null` у всех 3139 (спека знания не кодирует — их проставил генератор при записи ассетов, см. §3).

## 2. Дубли RecipeId

| Источник | Дублирующихся `_recipeId`/`recipeId` |
|---|---|
| Спека (3139 записей) | **0 групп** |
| Диск (3187 ассетов, пустых id — 0) | **0 групп** |
| Превышений лимита FixedString64 (61 байт UTF-8, `RecipeData.cs:301`) | 0 (макс. длина id на диске — 54 байта) |

## 3. Знания (`_knowledgeUnlockType`: 0 None, 1 Blueprint, 2 NpcTeach, 3 QuestReward, 4 Station)

| Тип | Все (3187) | GT (3139) | Старые (48) |
|---|---|---|---|
| 0 None (всегда виден) | **0** | **0** | **0** |
| 1 Blueprint | 3166 | **3139** | 27 |
| 2 NpcTeach | 20 | 0 | 20 |
| 3 QuestReward | 1 | 0 | 1 |
| 4 Station | 0 | 0 | 0 |

**GT-рецепты без закрытия (type None/0): 0.** Все 3139 — Blueprint, `_knowledgeUnlockId` = `gt_<станция>` строго по спеке (несоответствий 0):

| `_knowledgeUnlockId` | Кол-во | = спеке (station) |
|---|---|---|
| `gt_lt` | 2316 | LT 2316 |
| `gt_as` | 252 | AS 252 |
| `gt_sm` | 244 | SM 244 |
| `gt_crx` | 111 | CRX 111 |
| `gt_cr` | 81 | CR 81 |
| `gt_pr` | 78 | PR 78 |
| `gt_wm` | 57 | WM 57 |

**Старые рецепты без закрытия: 0.** Все 48 закрыты реальными источниками:
- Blueprint ×27 — у каждого задан `_knowledgeUnlockItem` и GUID существует (компаньоны: `Item_CompanionBlueprint_*` в `Resources/Items/Companions/Blueprints/`; броня/оружие: `Item_Antigrav_Sheet/Rod_Antigrav`, `Item_WPN_XBOW_PROD_01_STEEL` и т.п.).
- NpcTeach ×20 — все на одного `npc_recipe_master_ignatius` (ассет есть: `Assets/_Project/Quests/Data/Npcs/npc_recipe_master_ignatius.asset` + диалог `dlg_recipe_master_ignatius`).
- QuestReward ×1 — `recipe_ship_key_light` → `quest_craft_apprentice` (ассет есть в `Quests/Data/Quests/`).

### ⚠️ HIGH: у GT-Blueprint нет источника открытия в рантайме

Формально все GT закрыты, но открыть их нечем:

- `_knowledgeUnlockItem` у GT = `null` (`{fileID: 0}`) у **3139/3139** — в отличие от старых Blueprint, где предмет задан у 27/27.
- В коде рантайма (`Assets/_Project/Scripts/**`, без Editor) строк `gt_lt/gt_as/gt_cr/gt_sm/gt_pr/gt_wm/gt_crx` **нет** (единственное вхождение — генератор `Editor/Crafting/CraftingContentBuilder.cs`). ItemData с именем/отображаемым именем `gt_*` в `Resources/Items` отсутствует. `TryUnlockRecipesByItem` (`CraftingWorld.cs:293–326`) открывает Blueprint только по совпадению `_knowledgeUnlockId` с `item.name`/`itemName` — такого предмета не существует.
- Единственный легальный обход — админ-сессия F12 (`CraftingServer.cs:301`, `_adminOpenAllRecipeClients`): серверный гейт знания пропускает только её. `UnlockAllRecipes()` (`CraftingWorld.cs:251`) в рантайме никем не вызывается.
- Побочно: тип **Station (4)** объявлен в enum, но не используется (0 рецептов) — именно он напрашивается для «первое использование станции открывает её GT-пул». Латентная несогласованность: комментарий enum обещает None = всегда виден, но серверный гейт (`CraftingServer.cs:301–305`) отклоняет неизвестный рецепт любого типа — сейчас None-рецептов 0, поэтому не стреляет.

Итог по знаниям: старые — полностью рабочие источники; GT — декларативно закрыты «правильно», фактически недостижимы без админки. Описания у GT честно говорят «Чертеж GT: выдаётся по мере прогресса», но механики такой выдачи в коде нет.

## 4. INT-гейт (`_requiredIntelligenceTier`) и `_craftSeconds`

### Распределение INT

| Tier | GT (3139) | % GT | Старые (48) | Все (3187) | Спека GT |
|---|---|---|---|---|---|
| T0 | 397 | 12.6% | 11 | 408 | 397 |
| T1 | 1631 | 52.0% | 14 | 1645 | 1631 |
| T2 | 1102 | 35.1% | 13 | 1115 | 1102 |
| T3 | 3 | 0.1% | 6 | 9 | 3 |
| T4 | 5 | 0.2% | 4 | 9 | 5 |
| T5 | 1 | 0.03% | 0 | 1 | 1 |
| нет поля / null | 0 | | 0 | 0 | 0 |

Диск = спека по INT у **3139/3139** (расхождений 0).

Калибровка v2 подтверждается структурно:

| fluid_class (спека) | Рецептов | Диапазон INT |
|---|---|---|
| F0 | 2708 | T0–T2 только |
| F1 | 209 | T1–T2 только |
| F2 | 222 | T1–T5 (**все T3–T5 каталога — здесь**) |

По EU — кап тоже виден: max `eu_total` при T0 = 36864, T1 = 55296, T2 = 81920; рецептов с `eu_total ≥ 100000` — **0**. EU сам по себе T3+ не даёт.

INT по станциям (GT): CR 71×T0/10×T1; LT 285/1128/903 (T0/T1/T2); SM 41/196/7; PR, WM — T1/T2; CRX 80×T1/31×T2; AS — единственный носитель T3–T5.

### Выбросы (методика и оговорка)

Наивная «глубина цепочки» по графу спеки непригодна: граф содержит циклы переработки (экструдер обратно в слиток и т.п.), longest-path раздувается до глубины 171 — это артефакт, а не сложность. Ниже — min-depth (кратчайший путь от сырья, где нет производителя = 0) + EU + поля `int_note` спеки.

**«Сложные по цепочке с T0» — 8 рецептов**, все якоря recal2 (переплав пыли сплава = базовая операция T0, несмотря на minInD=3): `recipe_gt_sm_smelt_dust_{stainlesssteel,bronze,brass,constantan}`, `recipe_gt_lt_gt_extruder_{b00005,b00018,b00024,b00025}` (EU 0–1536, cs 6). Вместе с ними ещё 154 рецепта T0 при minInD=1 и 85 при minInD=2 (crush→dust→smelt лестница) — это замысел калибровки (гейт = операция, а не происхождение входа), а не баг. Единственные T0 с высоким EU: 3 дробилки (`recipe_gt_cr_gt_crusher_b00024/00028/00029`, eu_total 36864, cs 60).

**«Простые с высоким T» — все 9 рецептов T3–T5:** паевые ванны AS, fluid F2, вход — 2 предмета, `eu_t=0`, `craftSeconds=6`:

| recipeId | T | Входы | Выход |
|---|---|---|---|
| `recipe_gt_as_bath_circuit_ultimate_solderingalloy` | 5 | board_ultimate + carrier | circuit_ultimate |
| `recipe_gt_as_bath_circuit_elite_{solderingalloy,sn,pb}` | 4 | board_elite/master/ultimate + carrier | circuit_elite |
| `recipe_gt_as_bath_circuit_master_{solderingalloy,sn}` | 4 | board_master/ultimate + carrier | circuit_master |
| `recipe_gt_as_bath_circuit_advanced_{solderingalloy,sn,pb}` | 3 | board_advanced/elite/master + carrier | circuit_advanced |

По графу спеки платы `circuit_board_{advanced,elite,master,ultimate}` — «сырьё» (глубина 0, производителя нет, см. §5/§8-HIGH2). T здесь семантический (тир платы), а не операционный: операция тривиальна (cs 6, EU 0), но гейт T3–T5 задуман. Плюс перекрёстные входы (elite из board_master/ultimate, advanced из board_elite/master) — наследство GTNH bath-семейства, на диске повторено точно.

**Прочее по калибровке:**
- T2 при полностью сырьевых входах (minInD=0): 247 GT-рецептов (в основном LT-экструдер форм из руды/пыли) — это и есть член `form_class` формулы; аномалией не является.
- 56 рецептов спеки несут `int_note=recal2/AS override`: 49 калибровочных якорей + 7 AS-override. Из оверрайдов 5 дают T2 (=recal2), а два занижены вручную: `recipe_gt_pr_circuit_board_basic` T1 и `recipe_gt_pr_circuit_part_basic` T1 при помете «recal2 would give 2» — осознанное понижение, но именно эти две платы — фундамент всей схемной ветки, понижение стоит перепроверить дизайном.
- Старые 48: лестница компаньонов идеально парная (fly/gnd 01–02 → T0/cs54; 03–04 → T1/cs88; 05–06 → T2/cs122; 07–08 → T3/cs156; 09–10 → T4/cs190) — выбросов нет. Мелкая несогласованность: `recipe_steel_ingot` T1 при T0 у `copper/iron/bronze` слитков (входы: iron×2 + лист → сталь) — спорно, но защищаемо.

### `_craftSeconds`: аномалий нет, есть две экономики

| Показатель | GT (3139) | Старые (48) |
|---|---|---|
| 0 / <1 / отсутствует | **0** | **0** |
| Минимум | 6 | 6 (`copper/iron_ingot`) |
| Топ значений | 6с ×2161 (68.8%), 9с ×368, 12с ×334, 16с ×81, **60с ×56** | компаньоны 54/88/122/156/190 (двадцатка парами), остальное 6–16 |
| Максимум | **60** | **190** |

GT cs=60 ×56 по станциям: CRX 27, CR 23 (8–9-слотовые дробилки блок-руд), AS 2 (welder), PR 2, WM 2. INT с временем не коррелирует: все T3–T5 имеют cs=6. Старые компаньоны (54–190с) живут в другой временной экономике, чем весь GT (≤60с, медиана 6с) — единый каталог, но не единая шкала времени.

## 5. Ссылки ингредиентов/выходов на ItemData

Парсинг всех 3187 YAML: слотов ингредиентов **3656**, выходов **3515**, альтернатив **152** (всего ссылок на предметы).

| Проверка | Результат |
|---|---|
| Пустые `_outputs` (`outputs: []`/нет) | **0** рецептов |
| Пустые `_ingredients` | **0** рецептов |
| `null`-item (`{fileID: 0}`) в входах/выходах/альтернативах | **0** |
| GUID, отсутствующий в `.meta`-карте проекта (битые ссылки) | **0** (входы, выходы, альтернативы, `_knowledgeUnlockItem` старых) |
| `quantity ≤ 0` или отсутствует | **0** (max quantity входа 360, выхода 64) |
| Уникальных предметных GUID в ссылках | 695: ItemData ×653 + подклассы ItemData ×42 (CompanionItemData ×20, ClothingItemData ×10, WeaponItemData ×10, ModuleItemData ×2 — все наследники `ItemData`, `ResolveItemIds` их принимает) |
| Выход `item` у рецептов-кораблей (ShipKeyBinding) | не используется; выходы — только ItemData |

Не-битые ссылки, но содержательные проблемы:

1. **HIGH — self-loop старых слитков.** `Recipe_CopperIngot.asset` и `Recipe_IronIngot.asset`: вход = выход одним GUID, пропорция **2 → 1** (`66d116b9…` «Медный слиток», `7234a95b…` «Железный слиток» из `Resources/Items/Item_Resources_*.asset`). Рецепт уничтожает предмет и платит +15 INT XP за крафт — переплавка руды явно подразумевалась, вход подменён выходом. Те же два предмета переиспользуются GT как `gt_ingot_cu/gt_ingot_fe` (трейт `reuse_existing` в спеке) — то есть сломанный старый путь конкурирует с рабочей GT-плавкой пыли.
2. **MEDIUM — дубли-входы в одном рецепте: 35 GT** (PR-anvil ×21: `gt_stick_X` дважды по 1; CRX ×14: `gt_fluid_na3alf6` дважды). Серверная валидация буфера обрабатывает слоты последовательно (`CraftingServer.cs:877–899`), суммарная потребность сходится — функционально, но `OnValidate` (`RecipeData.cs:290`) шумит предупреждением на каждый, а UI покажет дубль. У CRX за дублем скрыта потеря информации: входы 13 мл и 27 мл Na₃AlF₆ (`amount_mb_original`) на диске схлопнуты в 2 бутыли по qty1.
3. **LOW — дубли-выходы: 58 GT-рецептов** (CR ×37, LT ×21) несут один предмет несколькими слотами, напр. `recipe_gt_cr_gt_crusher_b00019`: 9 слотов × `gt_crushed_ag` qty2 (=18 шт.). Начисление суммируется, но слоты избыточны UI/логам; спека хранит это как 9 записей с chance 10000 — диск повторяет 1-в-1.
4. **INFO — осиротевшие входы.** 237 уникальных предметов никогда не производятся ни одним рецептом каталога. Большинство — легальное сырьё мира (blockraw, антиграв-руды, компоненты). Критичное подмножество: **16 плат** `gt_comp_circuit_board_{good,advanced,elite,master,ultimate,magic,signalum,enderium,bc_*}` — производителей нет ни в GT, ни в старых; при этом они потребляются в **26 слотах** (все 9 bath-схем T3–T5 + BC-ванны). Производится только `gt_comp_circuit_board_basic`. Выходов-«стоков» (никогда не вход) — 114, нормально для конечных форм.

## 6. alternatives (T-GT01 §9, поле `Ingredients[].alternatives`)

| Показатель | Спека | Диск |
|---|---|---|
| Рецептов с непустыми alternatives | 66 | **66** |
| Совпадение множества recipeId | — | **точное (66/66, расхождений 0)** |
| Непустых слотов / суммарных альтернатив | 66 слотов | 66 слотов / 152 ссылки, 19 уникальных предметов |

Все 66 — GT: CRX rec-семейство (55), смешивание SM (8: `steel_dust`, `stainless_dust`, `cast_fe`, `cast_annealedcopper`, `alloys_gt_mixer_*`), AS-ванны (3: `bath_circuit_basic_sn`, `bath_circuit_good_sn`, `bath_circuit_signalum_pb`). Эталонный пример на диске: `Recipe_GtAsBathCircuitBasicSn.asset:34` — слот носителя Pb/Sn/SolderingAlloy.

Представление пустых: у GT все 3473 слота несут поле явно — `alternatives: []` ×3407 пустых + 66 непустых списков; у старых 183 слота поле **отсутствует** в YAML (десериализуется в null — код `RecipeData.ResolveItemIds:209` null и пустой список трактует одинаково). Расхождения спека↔диск по альтернативам: 0.

## 7. Станции и достижимость

Конфиги найдены по script-guid `CraftingStationConfig` (`75e8ddd3…`): **13 ассетов**, все в `Assets/_Project/Resources/Crafting/Stations/`. По одному конфигу на каждый StationType 0–12, типов без конфига нет.

| StationType | Конфиг | AllowedRecipes (диск) | Спека |
|---|---|---|---|
| 0 CraftingTable | `Station_CraftingTable.asset` | 6 | — (старые) |
| 1 Shipyard | `Station_Shipyard.asset` | 1 | — |
| 2 Forge | `Station_WeaponsmithAnvil.asset` | 8 | — |
| 3 Loom | `Station_ArmorsmithBench.asset` | 10 | — |
| 4 Alchemy | `Station_TechLab.asset` | 4 | — |
| 5 CompanionBench | `Station_CompanionWorkbench.asset` | 20 | — |
| 6 Crusher | `Station_Crusher.asset` | **81** | 81 ✓ |
| 7 Smelter | `Station_Smelter.asset` | **244** | 244 ✓ |
| 8 FormingPress | `Station_FormingPress.asset` | **78** | 78 ✓ |
| 9 Lathe | `Station_Lathe.asset` | **2316** | 2316 ✓ |
| 10 Wiremill | `Station_Wiremill.asset` | **57** | 57 ✓ |
| 11 Assembler | `Station_Assembler.asset` | **252** | 252 ✓ |
| 12 ChemicalReactor | `Station_ChemicalReactor.asset` | **111** | 111 ✓ |

- Диапазоны 6–12 (GT) в enum (`CraftingStationConfig.cs:36–42`, append-only после 0–5) соответствуют именам спеки (`stations[].stationType` CR/SM/PR/LT/WM/AS/CRX) **1-в-1**; каждый GT-рецепт лежит именно в конфиге своей станции из спеки (несоответствий 0).
- Битых/чужих GUID в `_allowedRecipes`: **0**; дублей внутри станции: **0**; `null`-элементов: **0**.
- **Недостижимых рецептов: 0** — все 3187 числятся хотя бы в одном конфиге. Всего записей AllowedRecipes 3188 при 3187 рецептах: один рецепт на двух станциях — `recipe_ship_key_light` (CraftingTable + Shipyard), вероятно намеренно (ключ-стеж идёт на верстаке и дренируется на верфи); отметить как INFO.
- Старые по станциям: Loom 10 (броня), CompanionBench 20, Forge 8 (оружие), TechLab/Alchemy 4 (2 модуля + 2 гранаты), CraftingTable 5 слитков + ship_key, Shipyard ship_key.
- Косметика: конфиг типа Alchemy (4) называется `Station_TechLab` («Лаборатория») — имя файла и тип расходятся.

Категории (для UI-фильтра): GT — только Material ×2131 + Module ×1008 (LT/AS/PR/WM-формы); Weapon/Armor/Gadget/Companion/Ship — исключительно старые 48. GT-предметы под «оружейные» фильтры не попадут в принципе, т.к. GT не производит оружие/броню.

## 8. Итог: что унифицировано, расхождения по severity, рекомендации

**Унифицировано (подтверждено цифрами):**
- Один физический каталог: 3187 ассетов одного класса в одной папке, один `Resources.LoadAll` реестр, один набор станционных конфигов.
- GT-часть — точная материализация спеки: ids, входы/выходы/количества, alternatives (66/66), INT (3139/3139), craftSeconds, customIntXp, станционная привязка — 0 расхождений.
- Ни одного битого GUID, пустого выхода или None-знания во всём каталоге; все рецепты достижимы через станции.

**Расхождения и проблемы:**

| # | Sev | Проблема | Цифры / где |
|---|---|---|---|
| 1 | **HIGH** | GT-чертежи `gt_<станция>` не имеет рантайм-источника открытия: нет предмета-источника (`_knowledgeUnlockItem=null` 3139/3139), нет грантора по префиксу в `Scripts/`; открыть можно только админ-F12 | §3; `CraftingWorld.cs:310`, `CraftingServer.cs:301` |
| 2 | **HIGH** | 16 плат `circuit_board_*` (good…ultimate, bc_*, magic, signalum, enderium) не производятся ничем, но потребляются в 26 слотах, включая все 9 рецептов T3–T5. Каталог формально достижим по станциям, фактически — по ингредиентам нет | §5.4; производители есть только у `circuit_board_basic` |
| 3 | **HIGH** | Старые выплавки меди/железа — self-loop 2→1 тем же предметом, платит INT XP за уничтожение; рядом в папке рецептов лежат 2 нессылочных дубля ItemData «Железный/Медный слиток» (`Recipe…/Item_*.asset`, GUID `141ce43e…`/`ee18a4c2…`, никем не референсятся; настоящие цели — `Resources/Items/Item_Resources_*.asset`) | §5.1; `Recipe_CopperIngot.asset:24–28`, `Recipe_IronIngot.asset:23–27` |
| 4 | MEDIUM | Химия CRX: 37 предметов (флюиды/пыли кислот и солей, напр. `gt_fluid_na3alf6`, `gt_dust_naoh`, `gt_fluid_water`) образуют закрытые циклы без сырьевого входа в спеке; 102 рецепта потребляют их как первичный вход. Перекликается с `gaps[]` в спеке (`chem_not_parsed_maps`, `chem_loader_unparsed_parts`) — долг осознанный, но в каталоге не закрыт | §4; списки в §§4–5 расчёта min-depth |
| 5 | MEDIUM | Две шкалы баланса в одном каталоге: старые компаньоны cs 54–190с / T до 4 против GT cs ≤60с (медиана 6с) / T3–T5 только у 9 ванн. Категории GT ограничены Material/Module | §4, §7 |
| 6 | MEDIUM | Дубли слотов: входы ×35 рецептов (PR-anvil, CRX; у CRX потеряны мл-доли флюидов), выходы ×58 (CR/LT до 9 одинаковых слотов). Работает, но шумит в OnValidate/UI | §5.2–5.3 |
| 7 | LOW | INT-семантика: T3–T5 при cs6/EU0 (операция тривиальна); `circuit_board_basic/part_basic` понижены оверрайдом ниже recal2; `steel_ingot` T1 против T0 соседей | §4 |
| 8 | LOW | `alternatives: []` мусором у 3407 GT-слотов против отсутствия поля у 183 старых — безвредно (null≡[] в резолвере), но два стиля сериализации в одном каталоге | §6 |
| 9 | INFO | `ship_key_light` на двух станциях; `Station_TechLab` при типе Alchemy; enum Station(4) не используется; None-тип обещан как «всегда виден», серверный гейт его не освобождает (сейчас None=0) | §3, §7 |

**Рекомендации (приоритет):**
1. Дать GT-чертежам источник: либо 7 blueprint-предметов `gt_cr…gt_crx` с `_knowledgeUnlockItem` (паттерн старых, 27/27 рабочих), либо открытие пула станции при первом её использовании типом Station (enum уже есть). Без этого весь GT-контент (3139) недоступен обычному игроку.
2. Добавить производителей 16 плат схем (или явно пометить bath/BC-ветку как недоступную до PR-расширения) — иначе 9 самых «умных» рецептов каталога мертвы по входам.
3. Переделать `recipe_copper_ingot`/`recipe_iron_ingot` на руду/сырьё и удалить два stray ItemData из папки рецептов (коллизия itemName с рабочими слитками).
4. CRX: дать точкам входа циклов сырьевой источник (вода/воздух/O₂, концентраты) по `gaps` спеки; до этого 102 рецепта висят в воздухе.
5. Схлопнуть дубли слотов генератором (quantity-суммы) и вернуть CRX мл-доли отдельной моделью флюидов — или оставить, но убрать дубль-предупреждения OnValidate для PR/CRX-паттернов.
6. Решить про две экономики времени/INT: либо компаньоны вписать в GT-шкалу (≤60с), либо задокументировать старую ветку как handcraft-исключение.
