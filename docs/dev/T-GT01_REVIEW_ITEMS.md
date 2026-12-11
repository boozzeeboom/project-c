# T-GT01 — аудит унификации предметного каталога (легаси + GT)

**Дата:** 2026-12-11. **Режим:** только чтение (Play Mode не запускался, код/ассеты не правились).
**Объект:** «единый каталог» предметов — GT-набор из `docs/dev/gtnh/gt07_spec.json` и легаси-предметы до-GT.

## Методика

- Класс каталога: `ProjectC.Items.ItemData` (`Assets/_Project/Scripts/Core/ItemType.cs`, guid скрипта `bc6870a8…2ffb2`). Подсчёт — по всем `.asset` в `Assets/_Project` с этим guid в `m_Script` и `m_EditorClassIdentifier: …ItemData`, парсинг YAML с учётом переноса строк Unity (иначе кириллические `itemName`/`description` обрезаются по первой строке — первая версия подсчёта дала ложные дубли, исправлено).
- Подклассы `ItemData` считались отдельно по своим script-guid: `ClothingItemData` (127), `WeaponItemData` (56), `ModuleItemData` (5), `CompanionItemData` (22).
- Сверка со спекой — по полю `items[].file`; реестр id — по `Assets/_Project/Resources/Items/Data/ItemRegistry.asset` (guid → путь через `.meta`); визуалы — по `Assets/_Project/Data/Items/ItemVisualMap.csv` (1338 строк) и guid→файл для `icon`/`visualPrefab`; генераторы: `Assets/_Project/Editor/Crafting/GT01PilotContentBuilder.cs`, `Assets/_Project/Editor/Items/PickableItemVisualSetup.cs`, `Assets/_Project/Editor/Crafting/RecipeAuditAndRepair.cs`.

## Ключевые цифры

| Показатель | Значение |
|---|---|
| Предметов в `gt07_spec.json` / рецептов | **614 / 3139** (+7 станций, 5 gaps) — заявленное подтверждается |
| Ассетов `ItemData` на диске | **1700** = GT 614 + легаси 1086 |
| Предметов из спеки без ассета | **0** (614/614 файлов существуют) |
| Ассетов `ItemData` без спеки (легаси) | **1086** |
| Всего предметоподобных ассетов (с подклассами) | **1910** (1700 + Clothing 127 + Weapon 56 + Companion 22 + Module 5) |
| Рецептов `RecipeData` на диске | 3187 = GT 3139 + легаси 48 |
| Записей в `ItemRegistry` | 2826 (заполнено 1820, null-дырок 1006); диапазон id 1–2858, отсутствуют id 2168–2199 (32) |
| GT в реестре | **614/614** (id 1073–2858) |
| Не зарегистрированы (нет стабильного id) | **90** (26 ItemData + 40 Clothing + 21 Weapon + 3 Module) |
| GT без `visualPrefab` | **278/614**; корректный префаб по спеке у NEW-форм: **0/280** |
| Легаси без `visualPrefab` / без иконки | 21 / 21 (те же файлы: чертежи компаньонов) |
| `basePrice=0` | GT 5/614 (все — reuse); легаси ItemData **1043/1086 (96%)** |
| Иконок без файла (битый guid) | **0**; но различных guid иконок всего 28 на 1700 предметов |

---

## 1. Сверка каталогов: спека ↔ диск

### 1.1. GT-часть: полная сходимость по файлам

- Спека: 614 предметов, ключи все вида `gt_*`, дублей `key`/`file`/`itemName` в спеке нет.
- На диске: все 614 файлов по путям из спеки существуют (607 сгенерированных + 7 reuse).
- Типы: спека `Resources` 478 + `Tech` 136; ассеты — те же 478/136, **расхождений itemType спека↔ассет: 0**.
- Числа спека↔ассет: `basePrice`/`weightKg`/`maxStack` совпадают у всех, **кроме reuse-когорты** (см. §4): price расходится у 7, weight у 5, maxStack у 2.
- Имена спека↔ассет расходятся у 14 (все — reuse или кодировка кабеля, §4.4).
- Рецепты спеки: 3139; все ссылки inputs/outputs (6940 слотов) разрешаются в ключи спеки (**0 неизвестных**); `stations[].recipeIds` = 3139 уникальных, сирот нет. На диске `Recipe_Gt*.asset` ровно **3139** — рецепты сгенерированы полностью.
- GT-предметы по рецептам: производятся 414, потребляются 541, не производятся никогда 200 (сырьё/листья: `gt_blockraw_*`, редкие формы), не потребляются 73 (компоненты `gt_comp_*`, выходы цепочек), «ни туда ни сюда» — 0.
- Флаг `questionable: true` — 48 предметов (экзотические материалы: galvanized/magnetic/tinalloy/batteryalloy × plate/bolt/gear/foil/ring/rotor/screw/spring/wireFine/stick). В ассете флага нет — «редкость» теряется (в старом тексте описания могла добавляться пометка, в текущем генераторе добавляется, но на диске такого текста нет, §6.3).

### 1.2. Легаси-часть (1086 `ItemData` вне спеки)

| Папка | Кол-во | Комментарий |
|---|---|---|
| `Assets/_Project/Resources/Items/` | 1029 | основная масса: Equipment 584*, Food, Tech, Resources, Medical, Key… |
| `…/Items/Companions/Blueprints/` | 20 | чертежи компаньонов (без иконки и визуала, §5–6) |
| `Assets/_Project/Resources/Equipment/Gadgets/` | 16 | гаджеты со своими `PF_Item_GADGET_*` и уникальными иконками |
| `…/Items/Q001/` | 12 | квестовые `item_q001_*` (имя = код, §7) |
| `Assets/_Project/Items/` | 2 | `TestItem_Type1/Type6` — тестовый мусор |
| `…/Equipment/Weapons/Components/` | 2 | `Item_WPN_XBOW_*` (тип Tech!) |
| `Assets/_Project/Resources/Crafting/Recipes/` | 2 | дубли слитков `Item_Железный_слиток`, `Item_Медный_слиток` (сироты-дубли GT reuse) |
| `Assets/_Project/Art/` | 1 | `1 item.asset` — пустое имя |
| `…/Items/Companions/` | 1 | комппендиум |
| `…/Equipment/Blacksmith/` | 1 | `Forge_Material_Composite_Ingot` (остальные 2 кузнечных слитка — GT reuse) |

\* по токену имени файла `Item_Equipment_*` — 584 только в этой папке; всего Equipment-типа в легаси 600 (ещё Gadgets и пр.).

Состав легаси по `ItemType`: Equipment 600, Food 165, Tech 141, Resources 82, Medical 45, Key 24, Antigrav 15, Meziy 7, Fuel 7.
Итого по всему `ItemData` (1700): Equipment 600, Resources 560 (478 GT + 82 легаси), Tech 277 (136 GT + 141 легаси), Food 165, Medical 45, Key 24, Antigrav 15, Meziy 7, Fuel 7.

Отдельный «параллельный мир материалов» легаси: 82 Resources + 141 Tech англоязычных предметов-шаблонов (см. §4) — тематически перекрываются с GT-материалами (напр. `Brass Sheet`, `Galvanized Sheet Steel`, `Steel Cable 6mm` против GT plate/wire), но буквальных дублей имён с GT `enGloss` — **0**. Это не дубли ассетов, а две несведённые концепции «материал».

### 1.3. Подклассы вне GT-спеки (полный предметный вселенный срез)

| Класс | Файлов | Папки | `itemType` | В реестре |
|---|---|---|---|---|
| `ClothingItemData : ItemData` | 127 | Armor 84, Blacksmith 35, Items/Clothing 5, Equipment/Clothing 3 | Equipment ×127 | 87 (Armor 84 + Equipment/Clothing 3) |
| `WeaponItemData : ItemData` | 56 | Equipment/Weapons 33, Blacksmith 13, Items/Weapons 10 | Equipment ×56 | 35 |
| `ModuleItemData : ItemData` | 5 | Items/Module 3, Equipment/Modules 2 | Equipment ×5 | 2 |
| `CompanionItemData : ItemData` | 22 | Items/Companions 22 | Tech ×22 | 22 |

GT-предметов среди подклассов нет: GT — только чистый `ItemData`, `equipSlot=0` у всех 614.

---

## 2. Уникальность id и кодовых имён

### 2.1. Поля `itemId` в `ItemData` нет

У предмета три параллельных идентификатора, единого поля в ассете нет:

1. **Unity GUID ассета** (`.meta`) — на него ссылаются `visualPrefab`/`icon`/реестр/рецепты (object ref).
2. **int id в `ItemRegistry.asset`** (`Assets/_Project/Items/Core/ItemRegistry.cs`, `InventoryWorld.cs:1199-1208`).
3. **`itemName` строкой** — фактический ключ в нескольких местах: `PickupItem.FindItemByName` (кэш по имени, `Scripts/Core/PickupItem.cs:413-433`), `ItemVisualMap` (lookup по имени, `PickableItemVisualSetup.cs:304`), `RecipeAuditAndRepair.FindRegisteredByName` (дедуп по имени), `InventoryWorld.GetOrRegisterItemId` (fallback по имени, `InventoryWorld.cs:298-306`), квесты (`ItemRegistry.TryGetIdByName`).

Спецификационный ключ `gt_*` в ассет **не пишется**: `GT01PilotContentBuilder.BuildItems` ключ использует только как ключ словаря для рецептов; в `ItemData` остаются `itemName/itemType/description/icon/maxStack/weightKg/basePrice/visualPrefab`.

### 2.2. Реестр: что покрыто, где дыры

`ItemRegistry.asset`: 2826 записей, заполнено 1820, null-дыр 1006 (id 1–1004 — сплошной блок незаполненных + ещё 2 выше), id 2168–2199 отсутствуют как записи. Дублирующих guid нет, битых ссылок (guid без файла) нет.

Покрытие: GT **614/614**; легаси `ItemData` 1060/1086; подклассы — таблица §1.3. Регистрация идёт не «по каталогу», а по факту употребления в рецептах: `RecipeAuditAndRepair.RegisterMissingItems` (`Editor/Crafting/RecipeAuditAndRepair.cs:73-104`) обходит `RecipeData` и регистрирует встреченные предметы; GT-билдер вызывает `RepairAll()` в конце `BuildAll` (`GT01PilotContentBuilder.cs:86`). Следствия:

- **90 предметов без стабильного id**: 26 `ItemData` (Key ×21, Resources ×4 — `1 item`, `TestItem_Type1`, `Item_Resources_Говно`, `Item_Resources_Dustdiv72Iron`, Meziy ×1 — `TestItem_Type6`), Clothing ×40 (Blacksmith `Forge_*` 35 + Items/Clothing 5), Weapon ×21, Module ×3.
- Для незарегистрированных работает runtime-авторегистрация «первый свободный id» (`InventoryWorld.GetOrRegisterItemId/RegisterIfMissing`, `InventoryWorld.cs:267-314`) — id зависит от порядка первого подбора; `AdminItemCatalog` прямо документирует обход: id=0, на сервер уходит имя ассета (`Scripts/Admin/AdminItemCatalog.cs:9-13`).
- Дырки 1–1004 будут заполняться именно авторегистрацией «с первого свободного», т.е. семантика этих id — случайная.

### 2.3. Дубли отображаемых имён

Точных дублей `itemName` среди 1700 `ItemData` — всего 4 пары (8 ассетов), GT внутри себя дублей не имеет (0), регистронезависимых дублей сверх этого нет:

| Имя | Файлы |
|---|---|
| «Говно» ×2 | `Assets/_Project/Items/TestItem_Type1.asset`, `Assets/_Project/Resources/Items/Item_Resources_Говно.asset` |
| «Мезий» ×2 | `Assets/_Project/Items/TestItem_Type6.asset`, `Assets/_Project/Resources/Items/Item_Meziy_Мезий.asset` |
| «Железный слиток» ×2 | `…/Resources/Items/Item_Resources_Железный_слиток.asset` (GT-reuse) + `…/Resources/Crafting/Recipes/Item_Железный_слиток.asset` (сирота в папке рецептов) |
| «Медный слиток» ×2 | аналогично |

Дубли безобидны только пока `FindItemByName`/реестр молча берут первый/канонический — но это именно молчаливое поведение (лог «duplicate: using registered …» в `RecipeAuditAndRepair.cs:99-100`).

Дополнительно: совпадений **стемов файлов** между папками 0; дублей `m_Name` как следствия нет. Семантических дублей легаси↔GT по английским именам (`itemName` легаси == `enGloss` GT) — 0.

---

## 3. `ItemType`: ошибочные типы и Food-история

### 3.1. GT: типовая чистота

GT использует только `Resources` (478) и `Tech` (136); расхождений спека↔ассет 0; `equipSlot!=0` у GT нет; имени файла токен типа всегда соответствует типу (проверено по всем 1700: filename-type mismatches **0** — конвенция `Item_<Type>_…` соблюдается везде, кроме файлов без префикса, §7).

### 3.2. Фикс «8 предметов Food» — в ассетах сделан, в CSV не перенесён

`ItemVisualMap.csv` содержит колонку `Type`; при сверке с ассетами по точному имени расхождений ровно **8**, и все — `VM=Food`, а ассет уже исправлен:

| Предмет (VM Name) | VM Type | Фактический тип ассета | Файл |
|---|---|---|---|
| Riveting Hammer | Food | Equipment | `Item_Equipment_Riveting_Hammer.asset` |
| Primium Forged Steel | Food | Resources | `Item_Resources_Primium_Forged_Steel.asset` |
| Skol 100 (Platinum) | Food | Resources | `Item_Resources_Skol_100_Platinum.asset` |
| Steel Frame Rib | Food | Resources | `Item_Resources_Steel_Frame_Rib.asset` |
| Technical Silver | Food | Resources | `Item_Resources_Technical_Silver.asset` |
| Technical Tin | Food | Resources | `Item_Resources_Technical_Tin.asset` |
| Metal Stove Kettle | Food | Equipment | `Item_Equipment_Metal_Stove_Kettle.asset` |
| Metal Barrel 200L | Food | Equipment | `Item_Equipment_Metal_Barrel_200L.asset` |

Это в точности «8 предметов чинили ранее»: ассеты починены, а `ItemVisualMap.csv` (строки Type=Food) остался старым. Обратных расхождений (ассет Food, VM не-Food) — 0. На визуалы не влияет (`PickableItemVisualSetup` читает только Name+Group), но CSV как источник правды по типам врёт в этих 8 строках.

### 3.3. Остаточные ошибочные Food в легаси — значительно больше 8

Среди 165 ассетов типа `Food` — массовые непищевые предметы (одежда, приборы, инструменты, оружие, тара). По ключевому словарю не-пищевых понятий — **42** кандидата, из них вручную очевидные (без ложных срабатываний) — не менее 30, примеры:

- приборы: `Item_Food_Barometric_Altimeter.asset` («Barometric Altimeter»), `Item_Food_Hair_Hygrometer.asset`, `Item_Food_Canning_Machine.asset`, `Item_Food_Smooth_Micrometer_M-50.asset`, `Item_Food_Landing_Light.asset`, `Item_Food_Scope_Tube-4x.asset`;
- одежда/экипировка: `…_Airfield_Worker_Coveralls`, `…_Children_s_Coverall`, `…_Fisherman_s_Boots`, `…_GS_Yuft_Boots`, `…_Leather_Flight_Helmet`, `…_Flight_Cap_Sturm`, `…_Rubber_Galoshes`, `…_Storm_Hood`, `…_Storm_Backpack`, `…_Turtleneck_Sweater`, `…_Waterproof_Cloak`, `…_Pilot_Goggles`, `…_Respirator_Secundus-4`;
- инструменты/прочее: `…_Side_Cutters`, `…_Electric_Kettle`, `…_Moka_Pot`, `…_Ceramic_Mug_Primium`, `…_Porcelain_Teapot`, `…_Oak_Barrel_50L`, `…_Woven_Basket`, `…_SMG_Tiger_mod_2088` (оружие!), `…_Portable_Gramophone`, `…_Identification_Tag`, `…_Pilot_s_License`, `…_Playing_Cards_Ferry`, `…_Ferry_Captain_Patch`, `…_Collectible_Stamp_Ferries`, `…_Laundry_Soap`, `…_General_Arrangement_Drawing`, `…_Photo_Locket`.

Полный список кандидатов — Приложение A. Это легаси-класс `Item_Food_*`, GT к нему не относится (у GT Food нет вообще). Последствие: фильтры инвентаря/торго по типу, логика еды и VM-группировки вводят в заблуждение; визуал при этом часто корректен (группа в VM у этих предметов Cloth/Tool/Device и т.д. — т.е. VM «знает», что они не еда, только колонка Type устарела/сгенерирована из имени файла).

Прочие типовые аномалии (поштучно):

- `Item_Tech_Rifle_GS-1_mod_2080.asset` — тип Tech при `equipSlot=9` (WeaponMain); среди 13 `ItemData` с `equipSlot=9` — винтовки/клинки как «Equipment» плюс этот Tech.
- `Asbestos Sheet` лежит как `Item_Tech_Asbestos_Sheet` (Tech) при группе Ore в VM — материал в Tech.
- 13 оружий оформлены чистым `ItemData` (Equipment+slot9) параллельно с 56 `WeaponItemData` — две вселенные оружия (§7).

---

## 4. Качество данных полей

### 4.1. `basePrice`

| Когорта | =0 | >0 | Комментарий |
|---|---|---|---|
| GT сгенерированные (607) | 0 | 607 | медиана 80, max 1620; цены из спеки |
| GT reuse (7) | 5 | 2 | бронза 30 вместо 55, сталь 45 вместо 90 по спеке |
| Легаси ItemData (1086) | **1043 (96%)** | 43 | >0 — в основном чертежи компаньонов (по 300–1500), Компендиум 5000, Pickaxe 45, CarrierEmpty 10, Dustdiv72 22 |
| Clothing (127) | 7 | 120 | |
| Weapon (56) | 10 | 46 | |
| Module (5) | 5 | 0 | |
| CompanionItemData (22) | 0 | 22 | |

Семантика: `PriceFormula.CalculatePrice` при `basePrice<=0` возвращает 0 (`Trade/Scripts/Service/PriceFormula.cs:42`), `MarketTrader` исключает такие предметы; комментарий поля в `ItemType.cs:46` обещает «0 = вычисляется автоматически», но такого вычисления в торговом пути нет (есть только опция оценки в `ItemVariationProfileFactory`). Итого: легаси-предметы экономически «бесценны» в прямом смысле, а торговля живёт отдельным каталогом `TradeItemDatabase` (114 боксов `TradeItem_*`, GT-предметов там **0**) — третья параллельная вселенная рядом с двумя предметными.

### 4.2. `weightKg` и `maxStack`

| Поле | GT (614) | Легаси ItemData (1086) |
|---|---|---|
| weight = явный расчётный | 614 (0.087 болт Fe, 0.784 blockRaw Ni и т.п.), =0 нет, дефолтный 0.1 — только 3 reuse-слитка | 0.5 кг ×707 (65%), 0.3 ×162, 1 ×116, 0.1 ×62, 0.2 ×20 |
| maxStack | 50×476, 20×81, 10×33, 5×24 (Resources=50) | 5×659, 10×239, 20×89, 1×56, 50×43 |

Легаси — шаблонные значения по типу (Equipment: stack5/вес0.5; Food: stack10/0.5; часть Resources/Tech: stack50/1 или stack20/1). GT — вычисленные по материалу/форме. Грузоподъёмность и стаки между вселенными несопоставимы: одинаковые по смыслу предметы (легаси `Steel Cable 6mm` stack50/вес1 vs GT wire) живут по разным правилам.

Расхождения спека↔диск (только reuse, билдер их не трогает — `GT01PilotContentBuilder.cs:136-147`): `gt_ingot_fe` stack 10 вместо 50, вес 0.1 вместо 0.7; `gt_ingot_cu` аналогично; `gt_plate_rubber` вес 1 вместо 0.105; `gt_wiregt01_cu` вес 1 вместо 0.395; `gt_ingot_bronze` вес 0.6/цена 30 вместо 0.77/55; `gt_ingot_steel` цена 45 вместо 90; `gt_fluid_sulfuricacid` цена 0 вместо 80 (в спеке есть прямое предупреждение `reuse_note`: «existing bulk asset reused as bottle item (stack50 in asset vs bottle rule stack10 for others)»).

### 4.3. `itemName` (DisplayName)

| Когорта | Кириллица | Только латиница | Пустое |
|---|---|---|---|
| GT (614) | 571 | **43** | 0 |
| Легаси ItemData (1086) | 69 | **1016** | 1 (`1 item.asset`) |
| Clothing (127) | 41 | 86 (из них кодовые 84) | 0 |
| Weapon (56) | 50 | 6 | 0 |
| Module (5) | 3 | 2 | 0 |
| Companion (22) | 22 | 0 | 0 |

GT латиница (43) —spec-источник, не ошибка генератора: в спеке 40 латиничных `itemName` (все `gt_comp_circuit*`/`gt_comp_electric_*` компоненты — схемы и моторы названы по-английски в самой спеке) + 3 reuse-актива с легаси-английскими именами (`Sulfuric Acid`, `Technical Rubber`, `Copper Wire`). Полный список ключей — Приложение B.

Легаси: 1016/1086 названы по-английски (`16mm Film Camera`, `Absorption Refrigerator`, …) при русских `description`. Единого DisplayName-стандарта между вселенными нет: GT ≈ русский, легаси ≈ английский.

### 4.4. Порча имён и артефакты кодировки (игрок видит как есть)

- **Кабели `1×/2×` → `1xD7/2xD7`** (4 GT): `Item_Tech_Cable1xTin.asset` («Оловянный кабель 1xD7»), `Item_Tech_Wire1xSolderingAlloy`, `…Wiregt02Copper`, `…Wiregt02SolderingAlloy`. В спеке и VM — корректный `×`. Тот же класс порчи: легаси `Item_Tech_Power_Cable_2x4mm_.asset` → имя `Power Cable 2x4mmxB2` (VM: `2x4mm²`).
- **Кавычки/скобки** (7 GT): `Item_Tech_ElectricMotorHv.asset` и др. — `itemName = "'Compact Electric Motor ( [tier3]'"` (ведущая и замыкающая одиночные кавычки, битая скобка, английский). В спеке кавычек нет — артефакт генерации/парсинга.
- **`xAB…xBB`** (21 ItemData + 22 CompanionItemData имён; в описаниях ItemData — 51 вхождение): `Чертёж: Дрон xABБлюдцеxBB`, `Компендиум компаньонов xABОрбитаxBB` и т.п. — незаменённые escape-маркеры исходных данных.
- **Код вместо имени**: `Clothing_ARM_01_STEEL_HEAD` и весь Armor-блок — 84 предмета, `itemName == m_Name == имя файла`; `Key_<Корабль>` — 23 Key-предмета; `item_q001_*` — 12 квестовых. Игрок видит код.
- **Грамматика GT-имён** (машинная генерация прил.+сущ. без согласования рода): «Медный фольга» (все 24 foil), «Медный пластина» (69 plate*), «Железный шестерня» (43 gear*), «Резиновый кольцо», «Аккумуляторный сплав изогнутая пластина» и т.п. Косметика, но массовая и именно в GT-вселенной.

### 4.5. `description`

- GT: 607/614 — шаблон билдера «`<имя> (<enGloss>) — предмет GT-пилота T-GT01. Форма …, материал …`»; 7 reuse — легаси-тексты («Слиток железа», «Для гальванического производства…»). Пустых нет.
- Легаси ItemData: пустых 5 (`1 item`, `TestItem_Type1/6`, оба дубля «Говно»/«Мезий»-пар), медианная длина 35 символов, масса коротких обрывков («Для воды.», «Форма СОЛ-1.», «На 12 бутылок.»). Подклассы: пустых описаний — Weapon 1, остальные 0.
- **Рассинхрон билдер↔диск:** текущий `GT01PilotContentBuilder.BuildItemDescription` (`GT01PilotContentBuilder.cs:178-188`) пишет «предмет из пилотного набора» + компонент/форму иначе, на диске же 607 описаний со старой формулировкой «предмет GT-пилота T-GT01» и **0** с новой. Т.е. ассеты генерировались более старой версией билдера; перегенерация сегодня перепишет все 607 описаний (плюс см. §6 — затрёт визуалы).

---

## 5. Иконки

- Битых ссылок нет: все guid в полях `icon` разрешаются в существующие файлы (0 missing), пустых `icon` у GT — 0.
- Но разнообразие нулевое: на 1700 `ItemData` — **28 различных guid иконок**. GT: **607/614 — одна и та же заглушка** `Icon_Station_CraftingTable.png` (билдер берёт иконку стола крафта — `GT01PilotContentBuilder.PlaceholderIcon`, `GT01PilotContentBuilder.cs:107-112,163`). Легаси: категории по типу — `Icon_Cat_Equipment` ×581, `Icon_Cat_Food` ×174, `Icon_Cat_Tech` ×118, `Icon_Cat_Resources` ×81, `Icon_Cat_Medical` ×45, `Icon_Cat_Key` ×24, `Icon_Cat_Antigrav` ×15, `Icon_Cat_Meziy/Fuel` ×7. Реальные уникальные иконки есть только у 16 гаджетов (`Assets/Generated_Images/CL_F_GADGET_*.png`).
- Без иконки (`{fileID: 0}`): 21 легаси ItemData — комппендиум + 20 чертежей компаньонов (`…/Companions/Blueprints/Item_CompanionBlueprint_*.asset`), и все 22 `CompanionItemData` (у самих дронов/роботов иконок нет; визуал у них есть). У Clothing/Weapon/Module ×0 без иконки.
- Подклассы иконки наследуют из `ItemData` (поля своего нет) — здесь унификация полная.

---

## 6. `visualPrefab` и `ItemVisualMap.csv`

### 6.1. Механика (два писателя, один редактор)

1. `GT01PilotContentBuilder.BuildItems` для GT: `visualPrefab = ResolveVisual(...)`, где для `visual = "NEW:PF_Item_*"` **всегда возвращается null** (`GT01PilotContentBuilder.cs:190-197`, комментарий: «модели появятся позже»). Для не-NEW форм префаб берётся из `Prefabs/Items/PickableModels`.
2. `PickableItemVisualSetup.AssignItemData` (`Editor/Items/PickableItemVisualSetup.cs:264-329`): по `ItemVisualMap.csv` (ключ — `itemName`) назначает `PF_Item_<Group>` предметам без визуала; уже назначенные из PickableModels не трогает; `BarStack→Ingot` — хардкод.

Прямой вызов: любой запуск GT `BuildAll` **зануляет** visualPrefab у всех NEW-предметов, даже если SetupAll их уже назначил. Порядок «сначала GT, потом SetupAll» обязателен и нигде не закреплён.

### 6.2. GT-формы: факт на диске

Спека: 22 различных visual, из них `NEW:` — 14 групп на **280** предметов (Plate 48, PlateCurved 21, Bolt 28, Screw 28, FoilSheet 24, Gear 19, GearSmall 24, Rotor 20, Spring 16, Ring 21, FineCoil 20, CableCoil 5, CircuitBoard 5, CircuitChip 1). Все 14 префабов `PF_Item_<Group>.prefab` на диске существуют (`Prefabs/Items/PickableModels/`).

Факт ассетов GT:

| Категория | Всего | visualPrefab назначен | Совпадает со спекой |
|---|---|---|---|
| Старые формы (Sack/Ore/Cylinder/Device/Bottle/Can/Crystal/Ingot) | 334 | 334 | 332 (2 reuse — чужие префабы) |
| NEW-формы (Plate/Gear/Rotor/Screw/Bolt/Spring/Ring/Foil/Circuit…) | 280 | 2 | **0** |

По формам (prefix спеки → назначено): `bolt` 0/28, `screw` 0/28, `foil` 0/24, `gearGt` 0/19, `gearGtSmall` 0/24, `rotor` 0/20, `spring` 0/16, `ring` 0/21, `plate` 1/26, `plateDense` 0/21, `plateCurved` 0/21, `wireFine` 0/20, `cableGt01/wireGt02` 0/3+; против `dust` 45/45, `dustTiny` 24/24, `blockRaw` 23/23, `crushed` 23/23, `ingot` 22/22, `stick/stickLong` 56/56, `fluid` 32/32, `fluid_molten` 22/22, `nugget` 21/21, `ore` 14/14.

Два «назначенных» исключения — reuse-активы со старыми префабами вместо спековых: `Item_Resources_Technical_Rubber.asset` (спека Plate → фактически `PF_Item_Ingot`) и `Item_Tech_Copper_Wire.asset` (CableCoil → `PF_Item_Cloth`). Коммит `41d94b84` («Визуалы форм GT — 14 новых PF_Item групп», VM +278 строк, заявлено «SetupAll назначил visualPrefab 278 предметам») — на сегодняшнем диске назначенных NEW-предметов 0 корректных: последующие запуски GT-билдера (батчи 3/5, Spec07) занулили результат (§6.1).

### 6.3. ItemVisualMap: покрытие и дыры

Файл: `Assets/_Project/Data/Items/ItemVisualMap.csv`, 1338 строк (Name/Type/Group; групп — 34). По точному имени найдены в `ItemData` 1314 строк; 16 строк относятся к подклассам (Weapon/Clothing/Module — напр. «Антиграв-клинок», «Плащ торговца», «Крафт-ассистент»), 8 строк не находятся нигде: 4 кабеля с `×` (ассеты испорчены в `xD7`), `Резиновый пластина` (ассет зовётся Technical Rubber), `Power Cable 2x4mm²` (ассет `…xB2`), `Pickaxe` (ассет «Кирка рудокопа»). Дублирующихся Name в CSV нет.

Покрытие GT: в VM есть 277/614. Это ровно NEW-когорта минус 2 отсутствующие строки (`gt_geargtsmall_c` «Углеродный малая шестерня», `gt_ring_rubber` «Резиновый кольцо»): 278/280 спековых имён NEW-форм в VM есть, а достигаемы по фактическим именам ассетов — меньше (кабели `xD7` ×4 и reuse `Technical Rubber` имена в VM не совпадают с именами ассетов, §6.3 выше; reuse `Copper Wire` в VM есть по легаси-имени и даёт группу Cloth). Старые GT-формы (331 предмет: Sack 69, Ore 60, Cylinder 56, Device 48, Bottle 31, Can 26, Crystal 21, Ingot 20) в VM **не заведены** — им не нужен VM сегодня (билдер назначил напрямую), но «SetupAll как единственный источник» их не воспроизведёт. Расхождений Group↔спека у найденных GT — 4 (reuse: Technical Rubber BarStack≠Plate, оба слитка-дубля BarStack≠Ingot (нормализуется кодом), Copper Wire Cloth≠CableCoil).

Покрытие легаси ItemData: в VM 1041/1086. Нет 45: чертежи+компендиум 21 (и визуала нет — согласовано), гаджеты 16 (свои префабы вне PickableModels — согласовано), `1 item`, `Dustdiv72Iron`, `CarrierEmpty`, `Power_Cable_2x4mm_` (порча имени), `Pickaxe`, `Forge_Material_Composite_Ingot`, XBOW-компоненты ×2. Назначенный visualPrefab у легаси соответствует VM-группе у всех, кроме `TestItem_Type1` («Говно»: VM Ore, фактически Crate).

**Итог по визуалам:** легаси — почти полная унификация (1065/1086 назначено, механизм один, префабы — 20 архетипов + гаджетные/оружейные исключения). GT — раскол внутри себя: старые формы унифицированы так же, как легаси; NEW-формы имеют префабы и VM-строки, но в ассетах визуал не назначен (278 null + 2 чужих). Предметы без visualPrefab отображаются только иконкой (семантика поля, `ItemType.cs:60-65`) — для мира это отсутствие 3D-объекта подбора у всех GT plate/gear/bolt/screw/spring/ring/foil/rotor/wire/circuit.

Отдельно: `*.prefab` и `Resources/Items/` в `.gitignore` (контент — через Lore VCS, `.gitignore:57,154-156`; в git трекаются лишь исключения, напр. `ItemRegistry.asset`, Q001). Поэтому «на диске» здесь — локальное состояние этой машины; префабы PickableModels (87 `PF_Item_*`) в git отсутствуют полностью (tracked pickable prefabs: 0).

---

## 7. Стили именования и «единый реестр» id

Единого реестра кодов нет — есть четыре несвязанных пространства имён:

| Пространство | Стиль | Где живёт | Пример |
|---|---|---|---|
| GT-ключ спеки | `gt_<form>_<material>` snake_case, все 614 — `gt_` | только JSON + `recipeId` | `gt_blockraw_ni`, `gt_comp_circuit_bc_ender` |
| Имя файла ассета (GT новые) | `Item_<Type>_<Form><Material>.asset` PascalCase | диск | `Item_Resources_BlockRawNickel.asset` |
| Имя файла легаси | `Item_<TypeToken>_<English_Words>.asset` | диск | `Item_Equipment_16mm_Film_Camera.asset` |
| Кодовые имена классов-подклассов | `Clothing_ARM_##_<MAT>_<SLOT>`, `Forge_<mat>_ARM_<SLOT>`, `Key_<Ship>`, `item_q001_*` | диск + `itemName` | `Clothing_ARM_01_STEEL_HEAD` |

Коллизий префиксов GT↔легаси нет (полный `gt_` только в спеке/рецептах; в файлах ассетов GT визуально неотличим от легаси — тот же `Item_Resources_/Item_Tech_`). Но и связи «ключ спеки ↔ ассет» на диске нет: восстановить `gt_bolt_fe` из ассета можно только по внешней спеке (файл+форма+материал); в рецептах ассетов связи через object-ref, в JSON — через ключ.

Отклонения от конвенции `Item_<Type>_…` (все — легаси/reuse): `Pickaxe.asset`, `Key_*.asset` (24), `item_q001_*.asset` (12), `TestItem_Type*.asset` (2), `1 item.asset`, `Clothing_*.asset` (ClothingItemData в Items/Clothing), `Forge_*.asset` (Blacksmith), `Gadget_*.asset`, `Weapon_*.asset`, `Module_*.asset`, reuse-GT: `Forge_Material_Bronze_Ingot`, `Item_Resources_Sulfuric_Acid` (подчёркивания посреди), `Item_Resources_Медный_слиток` (кириллица в имени файла), `Item_Resources_Технический…`→`Technical_Rubber`. Токен типа в имени, где есть, типу соответствует всегда (0 расхождений).

Реестр int-id (§2.2) — единственный сквозной каталог, но: (а) заполняется от рецептов, не от каталога; (б) GT и легаси в нём перемешаны по порядку регистрации (GT id 1073–2858 вперемешку с легаси до 2298; reuse-слитки сидят в легаси-диапазоне ~1005+); (в) 90 предметов вне его. «Единый реестр» как контракт заявлен в коде (`ItemRegistry.cs:7-9` — «single source of truth»), фактически — реестр употреблённых в рецептах.

---

## 8. Итог: что унифицировано, расхождения, рекомендации

### 8.1. Уже унифицировано (подтверждено подсчётом)

- Один базовый класс `ItemData` (+ подклассы-наследники) и один enum `ItemType` (9 значений) на обе вселенные; GT-генератор пишет те же ассеты в ту же папку `Resources/Items` по той же конвенции имени файла.
- Спека↔диск по GT: 614/614 файлов, типы 0 расхождений, числа — вне reuse 0 расхождений; рецепты 3139/3139, ссылки замкнуты внутри GT, станции согласованы.
- Реестр id: GT 614/614 зарегистрированы, дублей guid нет, битых ссылок нет; легаси ItemData 1060/1086.
- Визуальный механизм один (visualPrefab + архетипы `PF_Item_*` + VM): легаси покрыт 1065/1086, GT-старые формы 334/334; все guid иконок/префабов разрешаются в файлы (0 битых).
- Иконки/префабы подклассов — те же поля базового класса; filename-type токен не врёт ни у одного из 1700.

### 8.2. Расхождения по классам проблем

| # | Класс проблемы | Масштаб | Severity | Рекомендация фикса |
|---|---|---|---|---|
| 1 | NEW-визуалы GT не назначены | 278 null + 2 чужих из 280; корректно 0 | **Блокер** (визуал) | В `GT01PilotContentBuilder.ResolveVisual` для `NEW:` резолвить `PF_Item_<Group>.prefab` из PickableModels (префабы уже есть) вместо `return null`; либо жёсткий порядок BuildAll→SetupAll + запрет обратного затирания. Контроль: счётчик «GT NEW без visualPrefab = 0» в аудите билдера. |
| 2 | VM неполна и частично рассинхрона | GT старых форм нет 331; нет строк под 2 NEW; Type врёт в 8 строках (§3.2); 8 имён не находятся из-за порчи (§4.4) | **Блокер** для воспроизводимости визуалов | Генерировать VM из спеки+легаси одним проходом (все 614 GT + исправить 8 Type + добавить 2 строки + починить имена кабелей, §4.4); SetupAll читать Type только для аудита. |
| 3 | Имена-ключи: `itemName` — фактический id | VM/Pickup/Quest/RepairAll/Admin-резолв по имени; `gt_*` ключ в ассет не пишется | **Блокер** (хрупкость) | Завести стабильный код в ассет (поле `itemCode`/`stableId` строкой вида `gt_bolt_fe`) для GT и постепенно для легаси; поиск по имени оставить только legacy-fallback с логом. До этого — запрет переименований без обновления VM/квестов. |
| 4 | Реестр дырявый | 90 предметов без id (вкл. 21 Key); дырки 1–1004; gap 2168–2199; авто-id от порядка встречи | **Блокер** (сеть/админка) | Регистрация по полному скану каталога (не только по рецептам): расширить `RepairAll.RegisterMissingItems` источником `Resources.LoadAll<ItemData>("Items")` + подклассы; Key-предметы зарегистрировать обязательно; дырки оставить дырками (не заполнять авторегистрацией молча — логировать). |
| 5 | Ошибочный `ItemType=Food` у не-еды | ≥30–42 легаси из 165 Food (§3.3, Прил. A) | **Блокер** (логика фильтров/еды) | Ручная ревизия списка Прил. A: перетипизировать в Equipment/Tech/Resources по смыслу (одежда→Equipment, приборы→Tech, тара→Equipment/Resources), обновить VM Type тем же проходом. |
| 6 | Иконки-заглушки | GT 607/614 — иконка стола крафта; легаси — 9 категорийных на 1679; без иконки 43 | Major | GT: иконки по форме (plate/gear/bolt… — есть группы префабов, нужны спрайты по группам); минимум — поле-шаблон по `visual`/prefix вместо одной. Чертежи/CompanionItemData — назначить существующие книжные/дроновые иконки. |
| 7 | `basePrice=0` у легаси | 1043/1086 (96%); торговля — отдельный TradeItem-мир (114, GT 0) | Major | Либо проставить цены легаси (расчёт от типа/типа-варианта — `ItemVariationProfileFactory` уже умеет оценивать, но это не источник цены), либо задокументировать, что легаси-предметы вне монетарной экономики, и убрать из UI цену 0. GT в Trade-каталог не заводить без отдельного решения. |
| 8 | Порча имён: `×→xD7`, `²→xB2`, кавычки, `xAB…xBB` | 4 GT-кабеля, 1 легаси-кабель, 7 GT моторов/поршней, 43 имени с xAB (+51 в описаниях) | Major (игрок видит; ломает VM-lookup) | Починить в данных-источниках (спека для кабелей — проверить кодировку `×` при генерации; моторы — шаблон имени в спеке `gt_comp_*`); xAB-маркеры заменить на ««» прямые кавычки/тире при миграции; после фикса перегенерировать VM. |
| 9 | Кодовое DisplayName | Clothing_ARM 84, Key_* 23, item_q001_* 12, пустое 1 | Major (UI) | Заполнить человеческие имена (словари уже есть для Forge-аналогов одежды и VM-имён кораблей); Q001 — решить, квестовый код это или имя для игрока. |
| 10 | Шаблонные вес/стаки легаси vs расчётные GT | вес 0.5 ×707; stack5 ×659 против GT-расчёта | Косметика/баланс | Не перегенерировать массово; при унификации — таблица весов/стаков по типам как единый стандарт и проход только для предметов, попадающих в торговлю/груз. |
| 11 | Грамматика GT-имён | фольга 24, пластина 69, шестерня 43 (+ кольцо/изогнутая) | Косметика | Словарь форм с родом существительного в генераторе имён спеки; перегенерация имён = правка VM-ключей (см. #3 — сначала стабильный код). |
| 12 | Reuse-когорта GT (7) | цена/вес/стак/имя/визуал не по спеке (§4.1–4.2, §6.2) | Косметика (локально) | Либо принять ассетные значения в спеку (убрать расхождение источника правды), либо снять reuse и сгенерировать GT-версию. Сейчас спека врёт про 7 предметов. |
| 13 | Мусор/дубли в каталоге | `1 item`, TestItem×2, «Говно»-дубли×2, Recipes-folder слитки×2, Dustdiv72Iron | Косметика | Удалить/архивировать тестовые ассеты вне `Resources/Items`; дубль-слитки из `Crafting/Recipes/` убрать (канонический — в реестре). |
| 14 | Билдер↔диск version skew | описания GT в билдере ≠ диск (607) | Косметика→риск | Зафиксировать шаблон описания в одном месте; перед перегенерацией — дифф-проход аудитом (число изменённых полей). |
| 15 | Префабы/ассеты вне git | `PF_Item_*` tracked 0; `Resources/Items` — Lore VCS | Процессный риск | Зафиксировать в релизном чеклисте: поставка контента — Lore, git-клон не самодостаточен. Не чинить кодом. |

### 8.3. Что НЕ является проблемой (частые ложные тревоги сняты)

- «Предметы из спеки без ассета» — нет таких (0).
- Битых guid иконок/префабов — 0; все назначенные `visualPrefab` существуют на диске.
- Дублей `itemName` в GT — 0; полных дублей по каталогу — только §2.3 (4 пары, из них 2 тестовых).
- Расхождений типа/чисел спека↔ассет вне reuse-когорты — 0.
- Рецепты GT не ссылаются на несуществующие ключи — 0 висячих ссылок из 6940.

---

## Приложение A. Кандидаты `Food` ≠ еда (42 по словарю, легаси)

`Item_Food_Airfield_Worker_Coveralls`, `Barometric_Altimeter`, `Canning_Machine`, `Ceramic_Mug_Primium`, `Children_s_Coverall`, `Collectible_Stamp_Ferries`, `Electric_Kettle`, `Ferry_Captain_Patch`, `Ferry_Insurance_Policy`, `Ferry_Jackpot_Lottery`, `Ferry_Waybill`, `Fisherman_s_Boots`, `Flight_Cap_Sturm`, `General_Arrangement_Drawing`, `GS_Yuft_Boots`, `Hair_Hygrometer`, `Hard_Drawing_Plumb_T-3`, `Identification_Tag`, `Landing_Light`, `Laundry_Soap`, `Leather_Flight_Helmet`, `Moka_Pot`, `Oak_Barrel_50L`, `Photo_Locket`, `Pilot_Goggles`, `Pilot_s_License`, `Playing_Cards_Ferry`, `Portable_Gramophone`, `Respirator_Secundus-4`, `Rubber_Galoshes`, `Scope_Tube-4x`, `Side_Cutters`, `SMG_Tiger_mod_2088`, `Smooth_Micrometer_M-50`, `Storm_Backpack`, `Storm_Hood`, `Turtleneck_Sweater`, `Waterproof_Cloak`, `Woven_Basket`, `Archive_File_(Empty)`, `Archive_Label`, `GT_Access_Token`. (Путь префикса у всех: `Assets/_Project/Resources/Items/Item_Food_…`.) Словарный проход мог дать 1–2 ложных (еда с «техническими» словами) — список для ручной ревизии, не для автоправки.

Отдельно (VM-Type, ассеты уже исправлены): 8 предметов из §3.2 — в VM до сих пор Food.

## Приложение B. GT-предметы с латиничным `itemName` (43)

40 из спеки (все `prefix=None`/компоненты): `gt_comp_circuit_advanced`, `gt_comp_circuit_elite`, `gt_comp_circuit_enderium`, `gt_comp_circuit_good`, `gt_comp_circuit_magic`, `gt_comp_circuit_master`, `gt_comp_circuit_signalum`, `gt_comp_circuit_ultimate`, `gt_comp_circuit_bc_*` (8: comparator, diamond, emerald, ender, gold, iron, quartz, redstone), `gt_comp_circuit_board_*` (advanced, elite, enderium, good, magic, master, signalum, ultimate + bc_* 8), `gt_comp_electric_motor_ev/hv/mv/ulv`, `gt_comp_electric_piston_ev/hv/mv/ulv`. Плюс 3 reuse с легаси-именами: `gt_fluid_sulfuricacid` («Sulfuric Acid»), `gt_plate_rubber` («Technical Rubber»), `gt_wiregt01_cu` («Copper Wire»).

## Приложение C. Ограничения аудита

- Состояние — локальный диск этой машины на 2026-12-11; ассеты/префабы `Resources/Items` и `*.prefab` вне git (Lore VCS), поэтому git-историю по ассетам проверить нельзя (доступна только история CSV/кода, напр. `41d94b84`, `4aba4ef0`).
- Runtime-поведение (авто-регистрация id, подбор по имени, fallback визуала) выведено из кода, без Play Mode; проверка «как выглядит в игре» — за пользователем.
- Эвристики §3.3/Прил. A — словарные, с ручным отбором примеров; финальная классификация «еда/не еда» — дизайн-решение.
