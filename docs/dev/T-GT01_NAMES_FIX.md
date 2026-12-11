# T-GT01 — аудит отображаемых имён предметов (itemName): точный список порчи и план фикса

**Дата:** 2026-12-11. **Режим:** только чтение (ассеты/код/спеки не правились; Play Mode не запускался). **Объект:** все 1910 предметоподобных ассетов (`ItemData` 1700 + `ClothingItemData` 127 + `WeaponItemData` 56 + `ModuleItemData` 5 + `CompanionItemData` 22), спека `docs/dev/gtnh/gt07_spec.json` (614 предметов), `ItemVisualMap.csv`, генератор `GT01PilotContentBuilder.cs`.

## Методика (важно: корректный YAML-декодер вместо сырого текста)

Предыдущий аудит (`T-GT01_REVIEW_ITEMS.md` §4.4) читал `itemName` как сырой текст строк YAML. Unity пишет не-ASCII символы в double-quoted YAML escape-последовательностями (`\u041E…`, `\xD7`, `\xAB`) и оборачивает длинные строки переносом с фолдингом. Сырое чтение даёт ложные «порчи» вида `1xD7`, `xAB…xBB`, «кавычки» у одинарных кавычек-делимитеров. Этот аудит декодирует `itemName`/`description` по семантике YAML 1.1 (PyYAML `safe_load` на извлечённом скалярном токене; single-quoted `''`→`'`, double-quoted `\xXX`/`\uXXXX`, фолдинг переносов), затем сверяет тройку **спека (JSON) ↔ ассет (декодированный YAML) ↔ VM (CSV, utf-8-sig)**. Все числа ниже — по декодированным значениям (то, что видит игрок и что резолвит Unity при загрузке ассета: Unity и пишет эти escape своим же сериализатором, round-trip гарантирован).

Сводка расхождений с §4.4 ревью — в §0.1; она меняет вердикт по трём классам из пяти (см. финал).

## 0. Главный вердикт одной таблицей

| Класс | Декодированных значений с дефектом | Этап порчи | Источник истины для фикса |
|---|---|---|---|
| `×`/`²`/`«»` «escape-порча» (кабели, Power Cable, кавычки-ёлочки) | **0** (66 ассетов — валидные YAML-escape, значение корректно) | Порчи нет — артефакт сырого чтения в ревью §4.4 | Ничего не чинить (см. §1.1, §2.1) |
| Скобки `( [tierN]` у моторов/поршней | **7** предметов (+7 описаний наследуют) | Спека-генерация: `phaseB2_gen.py:346` | `gt07_spec.json` + `phaseB2_gen.py` (§1.2) |
| Грамматика прил.+сущ. / сущ.-материалы | **321** из 481 prefix-имён спеки (320 отображаются так в ассетах; 1 — reuse) | Спека-генерация: `spec01_build.py` (`METALS`×`FORMS`) | `gt07_spec.json` + словари генераторов (§1.6, §3) |
| Код вместо имени (`Clothing_ARM_*`, `Key_*`, `item_q001_*`) | **119** (84+23+12) | `ArmorKitBuilder.cs` (84); ручные ассеты (35) | `ArmorKitBuilder.cs` + разовый editor-проход (§1.3) |
| Пустое имя | **1** (`1 item.asset`, YAML null) | Тестовый мусорный ассет | Удалить/вывести из каталога (§1.4) |
| Reuse: спека обещает RU-имя, ассет показывает легаси-EN | **3** (из 7 reuse; у 4 слитков имена совпадают) | Легаси-ассет; билдер reuse осознанно пропускает (`GT01PilotContentBuilder.cs:136-147`) | Решение по 3 ассетам (§1.5, §4 шаг 3) |
| Пропущенный материал + двойной пробел (`gt_fluid_molten_annealedcopper`) | **1** | Спека (шаблон `fluid_molten`) | `gt07_spec.json` (§1.5) |

Итого отображаемо битых значений: **450 из 1910** (грамматика-ассеты 320 + тиры 7 + коды 119 + пустое 1 + reuse-EN 2 вне грамматики + annealed 1; `gt_plate_rubber` посчитан в reuse). В спеке править: **329** `itemName` (321 грамматика + 7 тиров + 1 annealed) и **8** `enGloss` (7 тиров + 1 annealed).

### 0.1. Поправки к `T-GT01_REVIEW_ITEMS.md` §4.4/§6.3 (сырой YAML vs значение)

| Утверждение ревью | Факт по декодированным значениям |
|---|---|
| Кабели «1×»→«1xD7» (4 GT) | Значение — «…кабель 1×» (U+00D7); в VM такие имена есть и находятся. Игрок видит правильно |
| Легаси «²»→«xB2» (Power Cable) | Значение `Power Cable 2x4mm²`; в VM есть |
| Кавычки у моторов/поршней (7) | Кавычек в значении нет: `'…'` в файле — YAML single-quote-делимитер. Реальный дефект — только `( [tierN]` |
| Паттерн `xAB…xBB` (43 имени) | Буквальных `xAB/xBB` в декодированных именах и описаниях — **0**. Декодированные «…» — в 61 имени (21 ItemData + 22 CompanionItemData + 12 WeaponItemData + 6 ClothingItemData) и в 84 описаниях. В scope ревью (ItemData+Companion) те же 43 |
| Имена спека↔ассет расходятся у 14 | **4**: 3 reuse (plate_rubber, wiregt01_cu, sulfuricacid) + 1 пробел (`gt_fluid_molten_annealedcopper`, фолдинг YAML). Остальные 10 из «14» — reuse-слитки с совпадающими RU-именами и кабели |
| VM не находит 8 имён из-за порчи (§6.3) | Кабели и `Power Cable 2x4mm²` в VM находятся по декодированным именам. Реально недоступны по spec-имени: `Резиновый пластина` (ассет зовётся `Technical Rubber`) и `Pickaxe` (ассет — «Кирка рудокопа») |
| Пустое имя — 1; Clothing_ARM 84; Key 23; item_q001 12 | Подтверждено декодированно (для Key наивное `itemName==m_Name` по сырому тексту даёт 3: у 20 кириллических ключей `m_Name` в YAML записан quoted-токеном) |

## 1. Полный список по классам

### 1.1. Класс FP-ESCAPE: `×`, `²`, `«»` — НЕ порча (ложное срабатывание сырого чтения)

Доказательство — тройное совпадение спец/ассет/VM на декодированных значениях и сырой YAML-токен ассета:

| Ключ спеки / файл | itemName в спеке (JSON) | Сырой токен в ассете (YAML) | Декодированное значение ассета = VM |
|---|---|---|---|
| `gt_cablegt01_sn`<br>`Assets/_Project/Resources/Items/Item_Tech_Cable1xTin.asset` | Оловянный кабель 1× | `"\u041E\u043B\u043E\u0432\u044F\u043D\u043D\u0…` | Оловянный кабель 1× (в VM: да) |
| `gt_wiregt01_solderingalloy`<br>`Assets/_Project/Resources/Items/Item_Tech_Wire1xSolderingAlloy.asset` | Припойный кабель 1× | `"\u041F\u0440\u0438\u043F\u043E\u0439\u043D\u0…` | Припойный кабель 1× (в VM: да) |
| `gt_wiregt02_cu`<br>`Assets/_Project/Resources/Items/Item_Tech_Wiregt02Copper.asset` | Медный кабель 2× | `"\u041C\u0435\u0434\u043D\u044B\u0439 \u043A\u…` | Медный кабель 2× (в VM: да) |
| `gt_wiregt02_solderingalloy`<br>`Assets/_Project/Resources/Items/Item_Tech_Wiregt02SolderingAlloy.asset` | Припойный кабель 2× | `"\u041F\u0440\u0438\u043F\u043E\u0439\u043D\u0…` | Припойный кабель 2× (в VM: да) |
| (легаси, вне спеки)<br>`Assets/_Project/Resources/Items/Item_Tech_Power_Cable_2x4mm_.asset` | — | `"Power Cable 2x4mm\xB2"` | Power Cable 2x4mm² (в VM: да) |

Сырой пример токена целиком (`Item_Tech_Cable1xTin.asset`): `"\u041E\u043B\u043E\u0432\u044F\u043D\u043D\u044B\u0439 \u043A\u0430\u0431\u0435\u043B\u044C
    1\xD7"…`. В спеке `×` лежит настоящим UTF-8-символом U+00D7 (в файле спеки 5 вхождений байтов `0xC3 0x97` и **0** буквальных `\xd7`). В ассете Unity-эмиттер сам выбрал `\xD7` внутри double-quoted строки — валидный YAML 1.1 hex-escape. Кабели GT сгенерированы билдером из спеки (`item.itemName = si.itemName`, `GT01PilotContentBuilder.cs:160`) — трансформировать там нечего и не нужно. Предлагаемое правильное имя = текущее. Замечание для полноты: восстанавливать гипотетические «1×2mm²» не надо — mm-данных в спеке нет (есть только `enGloss` вида `Cable 1x Tin`), имя кабеля уже корректно.

Кавычки-ёлочки: буквальных `xAB`/`xBB`-символов в декодированных именах — **0**, в описаниях — **0**; escape-вариант `\xAB`/`\xBB` в double-quoted токенах имён — у 61 ассета, в токенах описаний — у 84 ассетов. Пример: `Assets/_Project/Resources/Items/Companions/Item_Companion_Fonar.asset` — токен `"\u0414\u0440\u043E\u043D \xAB\u0424\u043E\u043D\u0430\u0440\u044C\xBB"` → значение «Дрон «Фонарь»». Полный список 61 ассета (значение корректно, правок не требует):

| Файл ассета | Класс | Декодированное itemName (корректно) |
|---|---|---|
| `Assets/_Project/Resources/Equipment/Blacksmith/Forge_Signature_003.asset` | WeaponItemData | Лук Морено «Тихий выстрел» |
| `Assets/_Project/Resources/Equipment/Blacksmith/Forge_Signature_004.asset` | WeaponItemData | Рапира Окады «Ласточка» |
| `Assets/_Project/Resources/Equipment/Blacksmith/Forge_Signature_005.asset` | WeaponItemData | Топор Асланова «Горный зуб» |
| `Assets/_Project/Resources/Equipment/Blacksmith/Forge_Signature_006.asset` | ClothingItemData | Шлем Верес «Стеклянный купол» |
| `Assets/_Project/Resources/Equipment/Blacksmith/Forge_Signature_007.asset` | WeaponItemData | Секира Ильина «Кузнечный гром» |
| `Assets/_Project/Resources/Equipment/Blacksmith/Forge_Signature_008.asset` | WeaponItemData | Кинжал Бекетова «Степная игла» |
| `Assets/_Project/Resources/Equipment/Blacksmith/Forge_Signature_009.asset` | WeaponItemData | Клинок Лоу «Кромка ветра» |
| `Assets/_Project/Resources/Equipment/Blacksmith/Forge_Signature_010.asset` | WeaponItemData | Палаш фон Рейна «Зимний суд» |
| `Assets/_Project/Resources/Equipment/Blacksmith/Forge_Signature_011.asset` | WeaponItemData | Трость-клинок Такэды «Бамбук» |
| `Assets/_Project/Resources/Equipment/Blacksmith/Forge_Signature_012.asset` | WeaponItemData | Пистоль Шаха «Караван» |
| `Assets/_Project/Resources/Equipment/Blacksmith/Forge_Signature_013.asset` | WeaponItemData | Пистоль Гальярдо «Последний довод» |
| `Assets/_Project/Resources/Equipment/Blacksmith/Forge_Signature_014.asset` | WeaponItemData | Тесак Чена «Морской узел» |
| `Assets/_Project/Resources/Equipment/Blacksmith/Forge_Signature_015.asset` | ClothingItemData | Нагрудник Хаддад «Песчаная стена» |
| `Assets/_Project/Resources/Equipment/Blacksmith/Forge_Signature_016.asset` | ClothingItemData | Нагрудник Ковача «Молот и горн» |
| `Assets/_Project/Resources/Equipment/Blacksmith/Forge_Signature_017.asset` | ClothingItemData | Шлем Родригес «Железная роза» |
| `Assets/_Project/Resources/Equipment/Blacksmith/Forge_Signature_018.asset` | WeaponItemData | Рапира Юсупова «Невесомость» |
| `Assets/_Project/Resources/Equipment/Blacksmith/Forge_Signature_019.asset` | ClothingItemData | Сапоги Коваль «Угольный шаг» |
| `Assets/_Project/Resources/Equipment/Blacksmith/Forge_Signature_020.asset` | ClothingItemData | Наплечники Мюллера «Северный ветер» |
| `Assets/_Project/Resources/Items/Companions/Blueprints/Item_CompanionBlueprint_Blyudtse.asset` | ItemData | Чертёж: Дрон «Блюдце» |
| `Assets/_Project/Resources/Items/Companions/Blueprints/Item_CompanionBlueprint_Fonar.asset` | ItemData | Чертёж: Дрон «Фонарь» |
| `Assets/_Project/Resources/Items/Companions/Blueprints/Item_CompanionBlueprint_Geksa.asset` | ItemData | Чертёж: Робот «Гекса» |
| `Assets/_Project/Resources/Items/Companions/Blueprints/Item_CompanionBlueprint_Gusenitsa.asset` | ItemData | Чертёж: Робот «Гусеница» |
| `Assets/_Project/Resources/Items/Companions/Blueprints/Item_CompanionBlueprint_Kait.asset` | ItemData | Чертёж: Дрон «Кайт» |
| `Assets/_Project/Resources/Items/Companions/Blueprints/Item_CompanionBlueprint_Koltso.asset` | ItemData | Чертёж: Дрон «Кольцо» |
| `Assets/_Project/Resources/Items/Companions/Blueprints/Item_CompanionBlueprint_Meduza.asset` | ItemData | Чертёж: Дрон «Медуза» |
| `Assets/_Project/Resources/Items/Companions/Blueprints/Item_CompanionBlueprint_Mnogonozhka.asset` | ItemData | Чертёж: Робот «Многоножка» |
| `Assets/_Project/Resources/Items/Companions/Blueprints/Item_CompanionBlueprint_Oko.asset` | ItemData | Чертёж: Дрон «Око» |
| `Assets/_Project/Resources/Items/Companions/Blueprints/Item_CompanionBlueprint_Osa.asset` | ItemData | Чертёж: Дрон «Оса» |
| `Assets/_Project/Resources/Items/Companions/Blueprints/Item_CompanionBlueprint_Pes.asset` | ItemData | Чертёж: Робот «Пёс» |
| `Assets/_Project/Resources/Items/Companions/Blueprints/Item_CompanionBlueprint_Pogruzhchik.asset` | ItemData | Чертёж: Робот «Погрузчик» |
| `Assets/_Project/Resources/Items/Companions/Blueprints/Item_CompanionBlueprint_Rover.asset` | ItemData | Чертёж: Робот «Ровер» |
| `Assets/_Project/Resources/Items/Companions/Blueprints/Item_CompanionBlueprint_Shar.asset` | ItemData | Чертёж: Робот «Шар» |
| `Assets/_Project/Resources/Items/Companions/Blueprints/Item_CompanionBlueprint_Skat.asset` | ItemData | Чертёж: Дрон «Скат» |
| `Assets/_Project/Resources/Items/Companions/Blueprints/Item_CompanionBlueprint_Skid.asset` | ItemData | Чертёж: Робот «Скид» |
| `Assets/_Project/Resources/Items/Companions/Blueprints/Item_CompanionBlueprint_Sokol.asset` | ItemData | Чертёж: Дрон «Сокол» |
| `Assets/_Project/Resources/Items/Companions/Blueprints/Item_CompanionBlueprint_Tank.asset` | ItemData | Чертёж: Робот «Танк» |
| `Assets/_Project/Resources/Items/Companions/Blueprints/Item_CompanionBlueprint_Zhuk.asset` | ItemData | Чертёж: Дрон «Жук» |
| `Assets/_Project/Resources/Items/Companions/Blueprints/Item_CompanionBlueprint_Zmey.asset` | ItemData | Чертёж: Робот «Змей» |
| `Assets/_Project/Resources/Items/Companions/Item_Companion_Blyudtse.asset` | CompanionItemData | Дрон «Блюдце» |
| `Assets/_Project/Resources/Items/Companions/Item_Companion_Compendium.asset` | ItemData | Компендиум компаньонов «Орбита» |
| `Assets/_Project/Resources/Items/Companions/Item_Companion_Crawler.asset` | CompanionItemData | Гусеничный Робот «Ползун-2» |
| `Assets/_Project/Resources/Items/Companions/Item_Companion_Fonar.asset` | CompanionItemData | Дрон «Фонарь» |
| `Assets/_Project/Resources/Items/Companions/Item_Companion_Geksa.asset` | CompanionItemData | Робот «Гекса» |
| `Assets/_Project/Resources/Items/Companions/Item_Companion_Gusenitsa.asset` | CompanionItemData | Робот «Гусеница» |
| `Assets/_Project/Resources/Items/Companions/Item_Companion_Kait.asset` | CompanionItemData | Дрон «Кайт» |
| `Assets/_Project/Resources/Items/Companions/Item_Companion_Koltso.asset` | CompanionItemData | Дрон «Кольцо» |
| `Assets/_Project/Resources/Items/Companions/Item_Companion_Meduza.asset` | CompanionItemData | Дрон «Медуза» |
| `Assets/_Project/Resources/Items/Companions/Item_Companion_Mnogonozhka.asset` | CompanionItemData | Робот «Многоножка» |
| `Assets/_Project/Resources/Items/Companions/Item_Companion_Oko.asset` | CompanionItemData | Дрон «Око» |
| `Assets/_Project/Resources/Items/Companions/Item_Companion_Osa.asset` | CompanionItemData | Дрон «Оса» |
| `Assets/_Project/Resources/Items/Companions/Item_Companion_Pes.asset` | CompanionItemData | Робот «Пёс» |
| `Assets/_Project/Resources/Items/Companions/Item_Companion_Pogruzhchik.asset` | CompanionItemData | Робот «Погрузчик» |
| `Assets/_Project/Resources/Items/Companions/Item_Companion_Rover.asset` | CompanionItemData | Робот «Ровер» |
| `Assets/_Project/Resources/Items/Companions/Item_Companion_SentryBall.asset` | CompanionItemData | Дрон-Сфера «Страж-1» |
| `Assets/_Project/Resources/Items/Companions/Item_Companion_Shar.asset` | CompanionItemData | Робот «Шар» |
| `Assets/_Project/Resources/Items/Companions/Item_Companion_Skat.asset` | CompanionItemData | Дрон «Скат» |
| `Assets/_Project/Resources/Items/Companions/Item_Companion_Skid.asset` | CompanionItemData | Робот «Скид» |
| `Assets/_Project/Resources/Items/Companions/Item_Companion_Sokol.asset` | CompanionItemData | Дрон «Сокол» |
| `Assets/_Project/Resources/Items/Companions/Item_Companion_Tank.asset` | CompanionItemData | Робот «Танк» |
| `Assets/_Project/Resources/Items/Companions/Item_Companion_Zhuk.asset` | CompanionItemData | Дрон «Жук» |
| `Assets/_Project/Resources/Items/Companions/Item_Companion_Zmey.asset` | CompanionItemData | Робот «Змей» |

Счёт по классам: {'WeaponItemData': 12, 'ClothingItemData': 6, 'ItemData': 21, 'CompanionItemData': 22}. Ревью §4.4 считало только ItemData (21) + CompanionItemData (22) = 43 и пропускало WeaponItemData (12) и ClothingItemData (6).

### 1.2. Класс TIER: битая скобка `( [tierN]` — 7 предметов

Текущее значение одинаково в спеке (`itemName` и `enGloss`) и в ассете (билдер копирует дословно, описания наследуют имя шаблоном `BuildItemDescription`). Происхождение — `docs/dev/gtnh/phaseB2_gen.py:341-346`: имя GTNH-источника вида `Compact Electric Motor (` (строка `addItem(..., "Compact Electric Motor (")` обрывается на открывающей скобке, дальше в GTNH идёт `+ tierName + ")"`) склеивается с суффиксом вида ` [tier<idx>]` → `( [tier3]`. Восстановление: суффикс напряжения из `component_ref` (`IL.Electric_Motor_HV` → `(HV)`); цифры tier при этом согласованы (ULV=0, MV=2, HV=3, EV=4 — проверка по всем 7).

| Ключ спеки / файл | Текущее itemName (= enGloss = ассет) | Предполагаемое правильное |
|---|---|---|
| `gt_comp_electric_motor_hv`<br>`Assets/_Project/Resources/Items/Item_Tech_ElectricMotorHv.asset`<br>ref: `IL.Electric_Motor_HV` | Compact Electric Motor ( [tier3] | Compact Electric Motor (HV) |
| `gt_comp_electric_motor_mv`<br>`Assets/_Project/Resources/Items/Item_Tech_ElectricMotorMv.asset`<br>ref: `IL.Electric_Motor_MV` | Compact Electric Motor ( [tier2] | Compact Electric Motor (MV) |
| `gt_comp_electric_motor_ulv`<br>`Assets/_Project/Resources/Items/Item_Tech_ElectricMotorUlv.asset`<br>ref: `IL.Electric_Motor_ULV` | Compact Electric Motor ( [tier0] | Compact Electric Motor (ULV) |
| `gt_comp_electric_piston_ev`<br>`Assets/_Project/Resources/Items/Item_Tech_ElectricPistonEv.asset`<br>ref: `IL.Electric_Piston_EV` | Compact Electric Piston ( [tier4] | Compact Electric Piston (EV) |
| `gt_comp_electric_piston_hv`<br>`Assets/_Project/Resources/Items/Item_Tech_ElectricPistonHv.asset`<br>ref: `IL.Electric_Piston_HV` | Compact Electric Piston ( [tier3] | Compact Electric Piston (HV) |
| `gt_comp_electric_piston_mv`<br>`Assets/_Project/Resources/Items/Item_Tech_ElectricPistonMv.asset`<br>ref: `IL.Electric_Piston_MV` | Compact Electric Piston ( [tier2] | Compact Electric Piston (MV) |
| `gt_comp_electric_piston_ulv`<br>`Assets/_Project/Resources/Items/Item_Tech_ElectricPistonUlv.asset`<br>ref: `IL.Electric_Piston_ULV` | Compact Electric Piston ( [tier0] | Compact Electric Piston (ULV) |

Соседи по когорте (не битые, но несогласованные — учитывать при будущем RU-переводе): `gt_comp_electric_motor_lv` = «Электромотор LV», `gt_comp_electric_piston_lv` = «Электропоршень LV», `gt_comp_electric_motor_ev` = `Electric Motor EV` (чистый EN без Compact), `gt_comp_conveyor_lv` = «Конвейерный модуль LV», насосы `gt_comp_pump_*` = «Насос (Compact Electric Pump XX)». Рекомендация минимального фикса — таблица выше (сохранить `Compact … (XX)` как задумано в `enGloss`); отдельная задача владельца — унифицировать когорту в RU по образцу LV/насосов. Сырой токен ассета (виден single-quote делимитер):

`Assets/_Project/Resources/Items/Item_Tech_ElectricMotorHv.asset`: `itemName: 'Compact Electric Motor ( [tier3]'` → значение `Compact Electric Motor ( [tier3]` (ведущей/замыкающей кавычки в значении нет).

### 1.3. Класс CODE: код вместо отображаемого имени — 119 предметов

Общее: декодированное `itemName` равно коду файла (`m_Name`). Файловые имена и GUID при фиксе не трогаем (ссылки по пути/GUID в рецептах безопасны: напр. `CraftingContentBuilder.cs:578-716` ссылается на броню по `OutputItemPath`); меняем только `itemName` + все строковые ссылки на старое имя (см. §4).

#### 1.3.1. `Clothing_ARM_*` — 84 (`ClothingItemData`, `…/Equipment/Clothing/Armor/`)

Генератор: `ArmorKitBuilder.cs` — `displayName = $"Clothing_ARM_{line}_{slot}"` (10 мест: `:2098, 2146, 2195, 2222, 2266, 2318, 2361, 2396, 2436, 2481`), затем `item.itemName = spec.displayName` (`:1476`). Перегенерация брони вернёт коды — словарь имён чинить в билдере до/вместе с разовым переименованием (§4 шаг 5). Эталонный словарь уже есть в проекте — Forge-аналоги (`Forge_{steel,bronze,composite,antigrav}_ARM_{slot}` в `…/Equipment/Blacksmith/`, 28 ассетов с человеческими именами): слот→существительное: HEAD→шлем (m), BELT→пояс (m), CHEST→нагрудник (m), BACK→наспинная пластина (f), FEET→сапоги (pl), LEGS→поножи (pl), SHOULDERS→наплечники (pl); прилагательное материала согласуется в роде/числе (Стальной шлем / Стальная наспинная пластина / Стальные сапоги). Для слотов HANDS прецедента в каталоге нет — предложены «перчатки» (pl). Сеты без Forge-прецедента (MEDICAL, CHEMICAL, ENGINEER, RESEARCH, SUPERHEAVY, TANK, RANGER, CHROME, RUNIC, KORU, FIELD-, THOUGHTS_ENGINEER-, LAMES-) — прилагательные предложены по токену и помечены в колонке «Примечание»; их должен утвердить владелец сетов до применения.

| Код / файл | Текущее itemName | Предполагаемое правильное | Примечание |
|---|---|---|---|
| `Clothing_ARM_01_STEEL_BACK`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_01_STEEL_BACK.asset` | Clothing_ARM_01_STEEL_BACK | Стальная наспинная пластина |  |
| `Clothing_ARM_01_STEEL_BELT`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_01_STEEL_BELT.asset` | Clothing_ARM_01_STEEL_BELT | Стальной пояс |  |
| `Clothing_ARM_01_STEEL_CHEST`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_01_STEEL_CHEST.asset` | Clothing_ARM_01_STEEL_CHEST | Стальной нагрудник |  |
| `Clothing_ARM_01_STEEL_FEET`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_01_STEEL_FEET.asset` | Clothing_ARM_01_STEEL_FEET | Стальные сапоги |  |
| `Clothing_ARM_01_STEEL_HEAD`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_01_STEEL_HEAD.asset` | Clothing_ARM_01_STEEL_HEAD | Стальной шлем |  |
| `Clothing_ARM_01_STEEL_LEGS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_01_STEEL_LEGS.asset` | Clothing_ARM_01_STEEL_LEGS | Стальные поножи |  |
| `Clothing_ARM_01_STEEL_SHOULDERS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_01_STEEL_SHOULDERS.asset` | Clothing_ARM_01_STEEL_SHOULDERS | Стальные наплечники |  |
| `Clothing_ARM_02_COMPOSITE_BACK`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_02_COMPOSITE_BACK.asset` | Clothing_ARM_02_COMPOSITE_BACK | Композитная наспинная пластина |  |
| `Clothing_ARM_02_COMPOSITE_BELT`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_02_COMPOSITE_BELT.asset` | Clothing_ARM_02_COMPOSITE_BELT | Композитный пояс |  |
| `Clothing_ARM_02_COMPOSITE_CHEST`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_02_COMPOSITE_CHEST.asset` | Clothing_ARM_02_COMPOSITE_CHEST | Композитный нагрудник |  |
| `Clothing_ARM_02_COMPOSITE_FEET`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_02_COMPOSITE_FEET.asset` | Clothing_ARM_02_COMPOSITE_FEET | Композитные сапоги |  |
| `Clothing_ARM_02_COMPOSITE_HEAD`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_02_COMPOSITE_HEAD.asset` | Clothing_ARM_02_COMPOSITE_HEAD | Композитный шлем |  |
| `Clothing_ARM_02_COMPOSITE_LEGS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_02_COMPOSITE_LEGS.asset` | Clothing_ARM_02_COMPOSITE_LEGS | Композитные поножи |  |
| `Clothing_ARM_02_COMPOSITE_SHOULDERS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_02_COMPOSITE_SHOULDERS.asset` | Clothing_ARM_02_COMPOSITE_SHOULDERS | Композитные наплечники |  |
| `Clothing_ARM_03_BRONZE_BACK`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_03_BRONZE_BACK.asset` | Clothing_ARM_03_BRONZE_BACK | Бронзовая наспинная пластина |  |
| `Clothing_ARM_03_BRONZE_BELT`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_03_BRONZE_BELT.asset` | Clothing_ARM_03_BRONZE_BELT | Бронзовый пояс |  |
| `Clothing_ARM_03_BRONZE_CHEST`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_03_BRONZE_CHEST.asset` | Clothing_ARM_03_BRONZE_CHEST | Бронзовый нагрудник |  |
| `Clothing_ARM_03_BRONZE_FEET`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_03_BRONZE_FEET.asset` | Clothing_ARM_03_BRONZE_FEET | Бронзовые сапоги |  |
| `Clothing_ARM_03_BRONZE_HEAD`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_03_BRONZE_HEAD.asset` | Clothing_ARM_03_BRONZE_HEAD | Бронзовый шлем |  |
| `Clothing_ARM_03_BRONZE_LEGS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_03_BRONZE_LEGS.asset` | Clothing_ARM_03_BRONZE_LEGS | Бронзовые поножи |  |
| `Clothing_ARM_03_BRONZE_SHOULDERS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_03_BRONZE_SHOULDERS.asset` | Clothing_ARM_03_BRONZE_SHOULDERS | Бронзовые наплечники |  |
| `Clothing_ARM_04_AGRAV_BACK`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_04_AGRAV_BACK.asset` | Clothing_ARM_04_AGRAV_BACK | Антигравитационная наспинная пластина |  |
| `Clothing_ARM_04_AGRAV_BELT`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_04_AGRAV_BELT.asset` | Clothing_ARM_04_AGRAV_BELT | Антигравитационный пояс |  |
| `Clothing_ARM_04_AGRAV_CHEST`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_04_AGRAV_CHEST.asset` | Clothing_ARM_04_AGRAV_CHEST | Антигравитационный нагрудник |  |
| `Clothing_ARM_04_AGRAV_FEET`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_04_AGRAV_FEET.asset` | Clothing_ARM_04_AGRAV_FEET | Антигравитационные сапоги |  |
| `Clothing_ARM_04_AGRAV_HEAD`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_04_AGRAV_HEAD.asset` | Clothing_ARM_04_AGRAV_HEAD | Антигравитационный шлем |  |
| `Clothing_ARM_04_AGRAV_LEGS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_04_AGRAV_LEGS.asset` | Clothing_ARM_04_AGRAV_LEGS | Антигравитационные поножи |  |
| `Clothing_ARM_04_AGRAV_SHOULDERS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_04_AGRAV_SHOULDERS.asset` | Clothing_ARM_04_AGRAV_SHOULDERS | Антигравитационные наплечники |  |
| `Clothing_ARM_05_MEDICAL_BACK`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_05_MEDICAL_BACK.asset` | Clothing_ARM_05_MEDICAL_BACK | Медицинская наспинная пластина |  |
| `Clothing_ARM_05_MEDICAL_BELT`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_05_MEDICAL_BELT.asset` | Clothing_ARM_05_MEDICAL_BELT | Медицинский пояс |  |
| `Clothing_ARM_05_MEDICAL_CHEST`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_05_MEDICAL_CHEST.asset` | Clothing_ARM_05_MEDICAL_CHEST | Медицинский нагрудник |  |
| `Clothing_ARM_05_MEDICAL_FEET`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_05_MEDICAL_FEET.asset` | Clothing_ARM_05_MEDICAL_FEET | Медицинские сапоги |  |
| `Clothing_ARM_05_MEDICAL_FIELD_CHEST`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_05_MEDICAL_FIELD_CHEST.asset` | Clothing_ARM_05_MEDICAL_FIELD_CHEST | Полевой медицинский нагрудник | FIELD: конструкция предложена, словаря сетов в проекте нет |
| `Clothing_ARM_05_MEDICAL_FIELD_FEET`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_05_MEDICAL_FIELD_FEET.asset` | Clothing_ARM_05_MEDICAL_FIELD_FEET | Полевые медицинские сапоги | FIELD: конструкция предложена, словаря сетов в проекте нет |
| `Clothing_ARM_05_MEDICAL_FIELD_LEGS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_05_MEDICAL_FIELD_LEGS.asset` | Clothing_ARM_05_MEDICAL_FIELD_LEGS | Полевые медицинские поножи | FIELD: конструкция предложена, словаря сетов в проекте нет |
| `Clothing_ARM_05_MEDICAL_FIELD_SHOULDERS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_05_MEDICAL_FIELD_SHOULDERS.asset` | Clothing_ARM_05_MEDICAL_FIELD_SHOULDERS | Полевые медицинские наплечники | FIELD: конструкция предложена, словаря сетов в проекте нет |
| `Clothing_ARM_05_MEDICAL_LEGS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_05_MEDICAL_LEGS.asset` | Clothing_ARM_05_MEDICAL_LEGS | Медицинские поножи |  |
| `Clothing_ARM_05_MEDICAL_SHOULDERS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_05_MEDICAL_SHOULDERS.asset` | Clothing_ARM_05_MEDICAL_SHOULDERS | Медицинские наплечники |  |
| `Clothing_ARM_06_CHEMICAL_BACK`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_06_CHEMICAL_BACK.asset` | Clothing_ARM_06_CHEMICAL_BACK | Химическая наспинная пластина |  |
| `Clothing_ARM_06_CHEMICAL_BELT`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_06_CHEMICAL_BELT.asset` | Clothing_ARM_06_CHEMICAL_BELT | Химический пояс |  |
| `Clothing_ARM_07_ENGINEER_BACK`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_07_ENGINEER_BACK.asset` | Clothing_ARM_07_ENGINEER_BACK | Инженерная наспинная пластина |  |
| `Clothing_ARM_07_ENGINEER_BELT`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_07_ENGINEER_BELT.asset` | Clothing_ARM_07_ENGINEER_BELT | Инженерный пояс |  |
| `Clothing_ARM_07_THOUGHTS_ENGINEER_CHEST`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_07_THOUGHTS_ENGINEER_CHEST.asset` | Clothing_ARM_07_THOUGHTS_ENGINEER_CHEST | Нагрудник инженера мысли | THOUGHTS_ENGINEER: лор-имя сета не подтверждено — нужно решение владельца |
| `Clothing_ARM_07_THOUGHTS_ENGINEER_FEET`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_07_THOUGHTS_ENGINEER_FEET.asset` | Clothing_ARM_07_THOUGHTS_ENGINEER_FEET | Сапоги инженера мысли | THOUGHTS_ENGINEER: лор-имя сета не подтверждено — нужно решение владельца |
| `Clothing_ARM_07_THOUGHTS_ENGINEER_LEGS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_07_THOUGHTS_ENGINEER_LEGS.asset` | Clothing_ARM_07_THOUGHTS_ENGINEER_LEGS | Поножи инженера мысли | THOUGHTS_ENGINEER: лор-имя сета не подтверждено — нужно решение владельца |
| `Clothing_ARM_07_THOUGHTS_ENGINEER_SHOULDERS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_07_THOUGHTS_ENGINEER_SHOULDERS.asset` | Clothing_ARM_07_THOUGHTS_ENGINEER_SHOULDERS | Наплечники инженера мысли | THOUGHTS_ENGINEER: лор-имя сета не подтверждено — нужно решение владельца |
| `Clothing_ARM_08_RESEARCH_BACK`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_08_RESEARCH_BACK.asset` | Clothing_ARM_08_RESEARCH_BACK | Исследовательская наспинная пластина |  |
| `Clothing_ARM_08_RESEARCH_BELT`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_08_RESEARCH_BELT.asset` | Clothing_ARM_08_RESEARCH_BELT | Исследовательский пояс |  |
| `Clothing_ARM_09_SUPERHEAVY_CHEST`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_09_SUPERHEAVY_CHEST.asset` | Clothing_ARM_09_SUPERHEAVY_CHEST | Сверхтяжёлый нагрудник |  |
| `Clothing_ARM_09_SUPERHEAVY_FEET`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_09_SUPERHEAVY_FEET.asset` | Clothing_ARM_09_SUPERHEAVY_FEET | Сверхтяжёлые сапоги |  |
| `Clothing_ARM_09_SUPERHEAVY_HANDS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_09_SUPERHEAVY_HANDS.asset` | Clothing_ARM_09_SUPERHEAVY_HANDS | Сверхтяжёлые перчатки | слот HANDS→«перчатки»: прецедентов в каталоге нет |
| `Clothing_ARM_09_SUPERHEAVY_LAMES_CHEST`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_09_SUPERHEAVY_LAMES_CHEST.asset` | Clothing_ARM_09_SUPERHEAVY_LAMES_CHEST | Сверхтяжёлый ламеллярный нагрудник | LAMES: трактовка «ламеллярный» предложена по токену |
| `Clothing_ARM_09_SUPERHEAVY_LEGS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_09_SUPERHEAVY_LEGS.asset` | Clothing_ARM_09_SUPERHEAVY_LEGS | Сверхтяжёлые поножи |  |
| `Clothing_ARM_09_SUPERHEAVY_SHOULDERS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_09_SUPERHEAVY_SHOULDERS.asset` | Clothing_ARM_09_SUPERHEAVY_SHOULDERS | Сверхтяжёлые наплечники |  |
| `Clothing_ARM_10_TANK_CHEST`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_10_TANK_CHEST.asset` | Clothing_ARM_10_TANK_CHEST | Танковый нагрудник |  |
| `Clothing_ARM_10_TANK_FEET`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_10_TANK_FEET.asset` | Clothing_ARM_10_TANK_FEET | Танковые сапоги |  |
| `Clothing_ARM_10_TANK_HANDS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_10_TANK_HANDS.asset` | Clothing_ARM_10_TANK_HANDS | Танковые перчатки | слот HANDS→«перчатки»: прецедентов в каталоге нет |
| `Clothing_ARM_10_TANK_LAMES_CHEST`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_10_TANK_LAMES_CHEST.asset` | Clothing_ARM_10_TANK_LAMES_CHEST | Танковый ламеллярный нагрудник | LAMES: трактовка «ламеллярный» предложена по токену |
| `Clothing_ARM_10_TANK_LEGS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_10_TANK_LEGS.asset` | Clothing_ARM_10_TANK_LEGS | Танковые поножи |  |
| `Clothing_ARM_10_TANK_SHOULDERS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_10_TANK_SHOULDERS.asset` | Clothing_ARM_10_TANK_SHOULDERS | Танковые наплечники |  |
| `Clothing_ARM_11_RANGER_BELT`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_11_RANGER_BELT.asset` | Clothing_ARM_11_RANGER_BELT | Рейнджерский пояс | прилагательное сета RANGER в проекте не зафиксировано (предложено по токену) |
| `Clothing_ARM_11_RANGER_CHEST`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_11_RANGER_CHEST.asset` | Clothing_ARM_11_RANGER_CHEST | Рейнджерский нагрудник | прилагательное сета RANGER в проекте не зафиксировано (предложено по токену) |
| `Clothing_ARM_11_RANGER_FEET`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_11_RANGER_FEET.asset` | Clothing_ARM_11_RANGER_FEET | Рейнджерские сапоги | прилагательное сета RANGER в проекте не зафиксировано (предложено по токену) |
| `Clothing_ARM_11_RANGER_HANDS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_11_RANGER_HANDS.asset` | Clothing_ARM_11_RANGER_HANDS | Рейнджерские перчатки | прилагательное сета RANGER в проекте не зафиксировано (предложено по токену); слот HANDS→«перчатки»: прецедентов в каталоге нет |
| `Clothing_ARM_11_RANGER_LEGS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_11_RANGER_LEGS.asset` | Clothing_ARM_11_RANGER_LEGS | Рейнджерские поножи | прилагательное сета RANGER в проекте не зафиксировано (предложено по токену) |
| `Clothing_ARM_11_RANGER_SHOULDERS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_11_RANGER_SHOULDERS.asset` | Clothing_ARM_11_RANGER_SHOULDERS | Рейнджерские наплечники | прилагательное сета RANGER в проекте не зафиксировано (предложено по токену) |
| `Clothing_ARM_12_CHROME_BELT`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_12_CHROME_BELT.asset` | Clothing_ARM_12_CHROME_BELT | Хромовый пояс | прилагательное сета CHROME в проекте не зафиксировано (предложено по токену) |
| `Clothing_ARM_12_CHROME_CHEST`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_12_CHROME_CHEST.asset` | Clothing_ARM_12_CHROME_CHEST | Хромовый нагрудник | прилагательное сета CHROME в проекте не зафиксировано (предложено по токену) |
| `Clothing_ARM_12_CHROME_FEET`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_12_CHROME_FEET.asset` | Clothing_ARM_12_CHROME_FEET | Хромовые сапоги | прилагательное сета CHROME в проекте не зафиксировано (предложено по токену) |
| `Clothing_ARM_12_CHROME_HANDS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_12_CHROME_HANDS.asset` | Clothing_ARM_12_CHROME_HANDS | Хромовые перчатки | прилагательное сета CHROME в проекте не зафиксировано (предложено по токену); слот HANDS→«перчатки»: прецедентов в каталоге нет |
| `Clothing_ARM_12_CHROME_LEGS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_12_CHROME_LEGS.asset` | Clothing_ARM_12_CHROME_LEGS | Хромовые поножи | прилагательное сета CHROME в проекте не зафиксировано (предложено по токену) |
| `Clothing_ARM_12_CHROME_SHOULDERS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_12_CHROME_SHOULDERS.asset` | Clothing_ARM_12_CHROME_SHOULDERS | Хромовые наплечники | прилагательное сета CHROME в проекте не зафиксировано (предложено по токену) |
| `Clothing_ARM_13_RUNIC_BELT`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_13_RUNIC_BELT.asset` | Clothing_ARM_13_RUNIC_BELT | Рунический пояс |  |
| `Clothing_ARM_13_RUNIC_CHEST`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_13_RUNIC_CHEST.asset` | Clothing_ARM_13_RUNIC_CHEST | Рунический нагрудник |  |
| `Clothing_ARM_13_RUNIC_FEET`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_13_RUNIC_FEET.asset` | Clothing_ARM_13_RUNIC_FEET | Рунические сапоги |  |
| `Clothing_ARM_13_RUNIC_HANDS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_13_RUNIC_HANDS.asset` | Clothing_ARM_13_RUNIC_HANDS | Рунические перчатки | слот HANDS→«перчатки»: прецедентов в каталоге нет |
| `Clothing_ARM_13_RUNIC_LEGS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_13_RUNIC_LEGS.asset` | Clothing_ARM_13_RUNIC_LEGS | Рунические поножи |  |
| `Clothing_ARM_13_RUNIC_SHOULDERS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_13_RUNIC_SHOULDERS.asset` | Clothing_ARM_13_RUNIC_SHOULDERS | Рунические наплечники |  |
| `Clothing_ARM_14_KORU_BELT`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_14_KORU_BELT.asset` | Clothing_ARM_14_KORU_BELT | Корундовый пояс | прилагательное сета KORU в проекте не зафиксировано (предложено по токену) |
| `Clothing_ARM_14_KORU_CHEST`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_14_KORU_CHEST.asset` | Clothing_ARM_14_KORU_CHEST | Корундовый нагрудник | прилагательное сета KORU в проекте не зафиксировано (предложено по токену) |
| `Clothing_ARM_14_KORU_FEET`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_14_KORU_FEET.asset` | Clothing_ARM_14_KORU_FEET | Корундовые сапоги | прилагательное сета KORU в проекте не зафиксировано (предложено по токену) |
| `Clothing_ARM_14_KORU_HANDS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_14_KORU_HANDS.asset` | Clothing_ARM_14_KORU_HANDS | Корундовые перчатки | прилагательное сета KORU в проекте не зафиксировано (предложено по токену); слот HANDS→«перчатки»: прецедентов в каталоге нет |
| `Clothing_ARM_14_KORU_LEGS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_14_KORU_LEGS.asset` | Clothing_ARM_14_KORU_LEGS | Корундовые поножи | прилагательное сета KORU в проекте не зафиксировано (предложено по токену) |
| `Clothing_ARM_14_KORU_SHOULDERS`<br>`Assets/_Project/Resources/Equipment/Clothing/Armor/Clothing_ARM_14_KORU_SHOULDERS.asset` | Clothing_ARM_14_KORU_SHOULDERS | Корундовые наплечники | прилагательное сета KORU в проекте не зафиксировано (предложено по токену) |

#### 1.3.2. `Key_*` — 23 (`ItemData` типа Key, `…/Resources/Items/Key_*.asset`)

Ручные ассеты; собственные `description` уже содержат человеческие имена («Ключ корабля «Альбатрос» (Heavy)») — предложенные имена восстановлены из них. VM содержит все 23 кода как `Name` (lookup по имени сейчас работает именно на коде) — переименование требует правки тех же 23 строк VM и литерала в `CaptainSetupTool.cs:85` (`Key_Ship_Medium`).

| Код / файл | Текущее itemName | Предполагаемое правильное | Примечание |
|---|---|---|---|
| `Key_Ship_Medium`<br>`Assets/_Project/Resources/Items/Key_Ship_Medium.asset` | Key_Ship_Medium | Ключ корабля «Ship_Medium» | шаблонный ключ без имени корабля (desc: «Ключ корабля «Ship_Medium» (Medium)»); альтернатива — «Ключ среднего корабля» |
| `Key_heavyII_ship`<br>`Assets/_Project/Resources/Items/Key_heavyII_ship.asset` | Key_heavyII_ship | Ключ корабля HeavyII_03 | имя из описания («Ключ корабля HeavyII_03») — похоже на ключ конкретного борта, не класса |
| `Key_light_ship`<br>`Assets/_Project/Resources/Items/Key_light_ship.asset` | Key_light_ship | Ключ зелёного корабля | в описании нет имени корабля («для типа зелёного корабля») — класс Light трактован как «зелёный», нужно подтверждение |
| `Key_Альбатрос`<br>`Assets/_Project/Resources/Items/Key_Альбатрос.asset` | Key_Альбатрос | Ключ корабля «Альбатрос» |  |
| `Key_Берег`<br>`Assets/_Project/Resources/Items/Key_Берег.asset` | Key_Берег | Ключ корабля «Берег» |  |
| `Key_Вавилон`<br>`Assets/_Project/Resources/Items/Key_Вавилон.asset` | Key_Вавилон | Ключ корабля «Вавилон» |  |
| `Key_Ветроворот`<br>`Assets/_Project/Resources/Items/Key_Ветроворот.asset` | Key_Ветроворот | Ключ корабля «Ветроворот» |  |
| `Key_Гигант`<br>`Assets/_Project/Resources/Items/Key_Гигант.asset` | Key_Гигант | Ключ корабля «Гигант» |  |
| `Key_Горгона`<br>`Assets/_Project/Resources/Items/Key_Горгона.asset` | Key_Горгона | Ключ корабля «Горгона» |  |
| `Key_Жук`<br>`Assets/_Project/Resources/Items/Key_Жук.asset` | Key_Жук | Ключ корабля «Жук» |  |
| `Key_Летучий`<br>`Assets/_Project/Resources/Items/Key_Летучий.asset` | Key_Летучий | Ключ корабля «Летучий» |  |
| `Key_Лорейн`<br>`Assets/_Project/Resources/Items/Key_Лорейн.asset` | Key_Лорейн | Ключ корабля «Лорейн» |  |
| `Key_Мастодонт`<br>`Assets/_Project/Resources/Items/Key_Мастодонт.asset` | Key_Мастодонт | Ключ корабля «Мастодонт» |  |
| `Key_Олимп`<br>`Assets/_Project/Resources/Items/Key_Олимп.asset` | Key_Олимп | Ключ корабля «Олимп» |  |
| `Key_Пещера`<br>`Assets/_Project/Resources/Items/Key_Пещера.asset` | Key_Пещера | Ключ корабля «Пещера» |  |
| `Key_Река`<br>`Assets/_Project/Resources/Items/Key_Река.asset` | Key_Река | Ключ корабля «Река» |  |
| `Key_Сильфида`<br>`Assets/_Project/Resources/Items/Key_Сильфида.asset` | Key_Сильфида | Ключ корабля «Сильфида» |  |
| `Key_Скат`<br>`Assets/_Project/Resources/Items/Key_Скат.asset` | Key_Скат | Ключ корабля «Скат» |  |
| `Key_Странник`<br>`Assets/_Project/Resources/Items/Key_Странник.asset` | Key_Странник | Ключ корабля «Странник» |  |
| `Key_Торренс`<br>`Assets/_Project/Resources/Items/Key_Торренс.asset` | Key_Торренс | Ключ корабля «Торренс» |  |
| `Key_Угольщик`<br>`Assets/_Project/Resources/Items/Key_Угольщик.asset` | Key_Угольщик | Ключ корабля «Угольщик» |  |
| `Key_Цитадель`<br>`Assets/_Project/Resources/Items/Key_Цитадель.asset` | Key_Цитадель | Ключ корабля «Цитадель» |  |
| `Key_Шмель`<br>`Assets/_Project/Resources/Items/Key_Шмель.asset` | Key_Шмель | Ключ корабля «Шмель» |  |

#### 1.3.3. `item_q001_*` — 12 (`…/Resources/Items/Q001/`)

Ручные ассеты; предложенное имя = собственный `description` (готовые RU-нейминги). Критично: квестовые данные ссылаются на предметы **строкой имени** — `itemTradeItemId: item_q001_*` и `stringParam: item_q001_*` в 9 ассетах (`Quests/Data/Quests/q_001a_signal_reconstruction`, `q_001b_blackbox_salvage`, `q_001c_silent_exchange`, `q_001_ash_under_glass`, `Dialogs/dlg_{bram,kael,noll,sela,veska}_q001`), плюс 12 строк VM и `Items/Data/Resources_Import.csv`. Переименование без синхронной правки этих файлов ломает квесты (§4 шаг 0/6).

| Код / файл | Текущее itemName | Предполагаемое правильное (= description) |
|---|---|---|
| `item_q001_archive_shard`<br>`Assets/_Project/Resources/Items/Q001/item_q001_archive_shard.asset` | item_q001_archive_shard | Осколок архивного ядра |
| `item_q001_blackbox_core`<br>`Assets/_Project/Resources/Items/Q001/item_q001_blackbox_core.asset` | item_q001_blackbox_core | Чёрный ящик экспедиции |
| `item_q001_broker_packet`<br>`Assets/_Project/Resources/Items/Q001/item_q001_broker_packet.asset` | item_q001_broker_packet | Скомпрометированный пакет данных |
| `item_q001_false_manifest`<br>`Assets/_Project/Resources/Items/Q001/item_q001_false_manifest.asset` | item_q001_false_manifest | Фальшивый манифест перевозки |
| `item_q001_false_seal`<br>`Assets/_Project/Resources/Items/Q001/item_q001_false_seal.asset` | item_q001_false_seal | Поддельная печать хранилища |
| `item_q001_fragment_archive`<br>`Assets/_Project/Resources/Items/Q001/item_q001_fragment_archive.asset` | item_q001_fragment_archive | Фрагмент журнала из архива |
| `item_q001_fragment_dock`<br>`Assets/_Project/Resources/Items/Q001/item_q001_fragment_dock.asset` | item_q001_fragment_dock | Фрагмент журнала из дока |
| `item_q001_fragment_sela`<br>`Assets/_Project/Resources/Items/Q001/item_q001_fragment_sela.asset` | item_q001_fragment_sela | Повреждённый протокол Селы |
| `item_q001_resonance_lens`<br>`Assets/_Project/Resources/Items/Q001/item_q001_resonance_lens.asset` | item_q001_resonance_lens | Резонансная линза |
| `item_q001_sealed_note`<br>`Assets/_Project/Resources/Items/Q001/item_q001_sealed_note.asset` | item_q001_sealed_note | Запечатанная записка Лиры |
| `item_q001_truth_packet`<br>`Assets/_Project/Resources/Items/Q001/item_q001_truth_packet.asset` | item_q001_truth_packet | Подтверждённый пакет доказательств |
| `item_q001_vault_key`<br>`Assets/_Project/Resources/Items/Q001/item_q001_vault_key.asset` | item_q001_vault_key | Ключ карантинного хранилища |

### 1.4. Класс EMPTY: пустое имя — 1

| Файл | Текущее itemName | Предполагаемое правильное |
|---|---|---|
| `Assets/_Project/Art/1 item.asset` | `itemName: ` (YAML null; `description` тоже пуст) | Имени нет и не нужно: тестовый мусор вне каталога — удалить ассет/вывести из `Resources` решением владельца (не переименовывать) |

### 1.5. Reuse-рассинхрон (3) и пропущенный материал (1)

| Ключ спеки / файл | itemName в спеке | itemName в ассете (декодир.) | Диагноз / предлагаемое |
|---|---|---|---|
| `gt_plate_rubber`<br>`Assets/_Project/Resources/Items/Item_Resources_Technical_Rubber.asset` | Резиновый пластина | Technical Rubber | reuse: билдер ассет не трогает (`GT01PilotContentBuilder.cs:136-147`). Предлагаемое ассету — имя спеки ПОСЛЕ грамматического фикса: для `gt_plate_rubber` это «Резиновая пластина» (спека сейчас «Резиновый пластина» — строка грамматики §1.6; в VM есть и EN-имя ассета, и битая spec-строка «Резиновый пластина») |
| `gt_wiregt01_cu`<br>`Assets/_Project/Resources/Items/Item_Tech_Copper_Wire.asset` | Медный кабель 1× | Copper Wire | reuse: билдер ассет не трогает (`GT01PilotContentBuilder.cs:136-147`). Предлагаемое ассету — имя спеки ПОСЛЕ грамматического фикса: для `gt_plate_rubber` это «Резиновая пластина» (спека сейчас «Резиновый пластина» — строка грамматики §1.6; в VM есть и EN-имя ассета, и битая spec-строка «Резиновый пластина») |
| `gt_fluid_sulfuricacid`<br>`Assets/_Project/Resources/Items/Item_Resources_Sulfuric_Acid.asset` | Серная кислота (бутыль 1000 мл) | Sulfuric Acid | reuse: билдер ассет не трогает (`GT01PilotContentBuilder.cs:136-147`). Предлагаемое ассету — имя спеки ПОСЛЕ грамматического фикса: для `gt_plate_rubber` это «Резиновая пластина» (спека сейчас «Резиновый пластина» — строка грамматики §1.6; в VM есть и EN-имя ассета, и битая spec-строка «Резиновый пластина») |
| `gt_fluid_molten_annealedcopper`<br>`Assets/_Project/Resources/Items/Item_Tech_FluidMoltenAnnealedCopper.asset` | Тигель: расплав␣␣(144 мл) (`enGloss`: `Molten␣␣Carrier 144ml`) | Тигель: расплав (144 мл) | Материал AnnealedCopper потерян шаблоном (у соседей — EN-слово материала: «расплав Silver»). Предлагаемое: «Тигель: расплав Annealed Copper (144 мл)», `enGloss` → `Molten Annealed Copper Carrier 144ml`. Двойной пробел в ассете схлопнут фолдингом YAML — виден только в спеке |

Остальные 4 reuse (`gt_ingot_fe/cu/steel/bronze`) — имена спеки и ассетов совпадают («Железный слиток» и т.п.), класса порчи по именам нет (расхождения там только по цене/весу/стаку — вне этого аудита).

### 1.6. Класс GRAMMAR: несогласование прилагательного/материала с формой — 321 в спеке

Все 481 prefix-сгенерированное имя спеки строится как `f"{adj} {form_ru}"` (см. §2.3). Битые: **256** с прилагательным-материалом (238 форма=fem + 18 форма=neut: прилагательное всегда masc) и **65** с существительным-материалом во всех формах (конструкция «<материал-сущ.> <форма>» неграмматична при любом роде формы). Отображаемо в ассетах биты 320 (321-я — `gt_plate_rubber`, reuse: ассет показывает `Technical Rubber`, §1.5). Предлагаемые имена: для прилагательных — феминизация/нейтрализация (особый случай: `Медно-никелевый` → f «Медно-никелевая», n «Медно-никелевое» — простое отрезание суффикса всей цепочки даст «Медный-никелевая»); для существительных-материалов — бесприлагательная конструкция «<Форма> из <материал в род. п.>». Полный список — по группам форм ниже (файл: `Assets/_Project/Resources/Items/<basename>`, указан в колонке; текущее в ассете = текущее в спеке, кроме помеченной reuse-строки).

Сводка по формам (бито/всего в спеке):

| Prefix | Форма RU (род головы) | Бито | Всего |
|---|---|---|---|
| `blockRaw` | блок руды (m) | 1 | 23 |
| `bolt` | болт (m) | 4 | 28 |
| `cableGt01` | кабель 1× (m) | 0 | 1 |
| `crushed` | дроблёная руда (f) | 23 | 23 |
| `dust` | пыль (f) | 45 | 45 |
| `dustTiny` | мелкая пыль (f) | 24 | 24 |
| `foil` | фольга (f) | 24 | 24 |
| `gearGt` | шестерня (f) | 19 | 19 |
| `gearGtSmall` | малая шестерня (f) | 24 | 24 |
| `ingot` | слиток (m) | 2 | 22 |
| `ore` | руда (f) | 14 | 14 |
| `plate` | пластина (f) | 26 | 26 |
| `plateCurved` | изогнутая пластина (f) | 21 | 21 |
| `plateDense` | плотная пластина (f) | 21 | 21 |
| `plateGemTiny` | микропластина самоцвета (f) | 1 | 1 |
| `ring` | кольцо (n) | 21 | 21 |
| `rotor` | ротор (m) | 3 | 20 |
| `screw` | винт (m) | 4 | 28 |
| `spring` | пружина (f) | 16 | 16 |
| `stick` | стержень (m) | 4 | 28 |
| `stickLong` | длинный стержень (m) | 4 | 28 |
| `wireFine` | тонкая проволока (f) | 20 | 20 |
| `wireGt01` | кабель 1× (m) | 0 | 2 |
| `wireGt02` | кабель 2× (m) | 0 | 2 |


**`blockRaw` — 1:**

| Ключ (файл) | Текущее itemName | Предполагаемое правильное |
|---|---|---|
| `gt_blockraw_wroughtiron` (Item_Resources_BlockRawWroughtIron.asset) | Ковкое железо блок руды | Блок руды из ковкого железа |

**`bolt` — 4:**

| Ключ (файл) | Текущее itemName | Предполагаемое правильное |
|---|---|---|
| `gt_bolt_batteryalloy` (Item_Resources_BoltBatteryAlloy.asset) | Аккумуляторный сплав болт | Болт из аккумуляторного сплава |
| `gt_bolt_steelgalvanized` (Item_Resources_BoltGalvanizedSteel.asset) | Оцинкованная сталь болт | Болт из оцинкованной стали |
| `gt_bolt_tinalloy` (Item_Resources_BoltTinAlloy.asset) | Оловянный сплав болт | Болт из оловянного сплава |
| `gt_bolt_wroughtiron` (Item_Resources_BoltWroughtIron.asset) | Ковкое железо болт | Болт из ковкого железа |

**`crushed` — 23:**

| Ключ (файл) | Текущее itemName | Предполагаемое правильное |
|---|---|---|
| `gt_crushed_ag` (Item_Resources_CrushedOreAg.asset) | Серебряный дроблёная руда | Серебряная дроблёная руда |
| `gt_crushed_al` (Item_Resources_CrushedOreAluminium.asset) | Алюминиевый дроблёная руда | Алюминиевая дроблёная руда |
| `gt_crushed_au` (Item_Resources_CrushedOreAu.asset) | Золотой дроблёная руда | Золотая дроблёная руда |
| `gt_crushed_brass` (Item_Resources_CrushedOreBrass.asset) | Латунный дроблёная руда | Латунная дроблёная руда |
| `gt_crushed_bronze` (Item_Resources_CrushedOreBronze.asset) | Бронзовый дроблёная руда | Бронзовая дроблёная руда |
| `gt_crushed_c` (Item_Resources_CrushedOreCarbon.asset) | Углеродный дроблёная руда | Углеродная дроблёная руда |
| `gt_crushed_constantan` (Item_Resources_CrushedOreConstantan.asset) | Константановый дроблёная руда | Константановая дроблёная руда |
| `gt_crushed_cr` (Item_Resources_CrushedOreChromium.asset) | Хромовый дроблёная руда | Хромовая дроблёная руда |
| `gt_crushed_cu` (Item_Resources_CrushedOreCopper.asset) | Медный дроблёная руда | Медная дроблёная руда |
| `gt_crushed_cupronickel` (Item_Resources_CrushedOreCupronickel.asset) | Медно-никелевый дроблёная руда | Медно-никелевая дроблёная руда |
| `gt_crushed_fe` (Item_Resources_CrushedOreIron.asset) | Железный дроблёная руда | Железная дроблёная руда |
| `gt_crushed_graphite` (Item_Resources_CrushedOreGraphite.asset) | Графитовый дроблёная руда | Графитовая дроблёная руда |
| `gt_crushed_mn` (Item_Resources_CrushedOreManganese.asset) | Марганцевый дроблёная руда | Марганцевая дроблёная руда |
| `gt_crushed_ni` (Item_Resources_CrushedOreNickel.asset) | Никелевый дроблёная руда | Никелевая дроблёная руда |
| `gt_crushed_pb` (Item_Resources_CrushedOreLead.asset) | Свинцовый дроблёная руда | Свинцовая дроблёная руда |
| `gt_crushed_si` (Item_Resources_CrushedOreSilicon.asset) | Кремниевый дроблёная руда | Кремниевая дроблёная руда |
| `gt_crushed_sn` (Item_Resources_CrushedOreTin.asset) | Оловянный дроблёная руда | Оловянная дроблёная руда |
| `gt_crushed_solderingalloy` (Item_Resources_CrushedOreSolderingAlloy.asset) | Припойный дроблёная руда | Припойная дроблёная руда |
| `gt_crushed_stainlesssteel` (Item_Resources_CrushedOreStainlessSteel.asset) | Нержавеющий дроблёная руда | Нержавеющая дроблёная руда |
| `gt_crushed_steel` (Item_Resources_CrushedOreSteel.asset) | Стальной дроблёная руда | Стальная дроблёная руда |
| `gt_crushed_w` (Item_Resources_CrushedOreW.asset) | Вольфрамовый дроблёная руда | Вольфрамовая дроблёная руда |
| `gt_crushed_wroughtiron` (Item_Resources_CrushedOreWroughtIron.asset) | Ковкое железо дроблёная руда | Дроблёная руда из ковкого железа |
| `gt_crushed_zn` (Item_Resources_CrushedOreZinc.asset) | Цинковый дроблёная руда | Цинковая дроблёная руда |

**`dust` — 45:**

| Ключ (файл) | Текущее itemName | Предполагаемое правильное |
|---|---|---|
| `gt_dust_ag` (Item_Resources_DustAg.asset) | Серебряный пыль | Серебряная пыль |
| `gt_dust_al` (Item_Resources_DustAluminium.asset) | Алюминиевый пыль | Алюминиевая пыль |
| `gt_dust_al2o3` (Item_Resources_DustAlumina.asset) | Оксид алюминия пыль | Пыль из оксида алюминия |
| `gt_dust_au` (Item_Resources_DustAu.asset) | Золотой пыль | Золотая пыль |
| `gt_dust_brass` (Item_Resources_DustBrass.asset) | Латунный пыль | Латунная пыль |
| `gt_dust_bronze` (Item_Resources_DustBronze.asset) | Бронзовый пыль | Бронзовая пыль |
| `gt_dust_c` (Item_Resources_DustCarbon.asset) | Углеродный пыль | Углеродная пыль |
| `gt_dust_ca` (Item_Resources_DustCalcium.asset) | Кальциевый пыль | Кальциевая пыль |
| `gt_dust_caco3` (Item_Resources_DustLimestone.asset) | Известняк пыль | Пыль из известняка |
| `gt_dust_caf2` (Item_Resources_DustFluorite.asset) | Флюорит пыль | Пыль из флюорита |
| `gt_dust_charcoal` (Item_Resources_DustCharcoal.asset) | Древесный уголь пыль | Пыль из древесного угля |
| `gt_dust_coal` (Item_Resources_DustCoal.asset) | Угольный пыль | Угольная пыль |
| `gt_dust_constantan` (Item_Resources_DustConstantan.asset) | Константановый пыль | Константановая пыль |
| `gt_dust_cr` (Item_Resources_DustChromium.asset) | Хромовый пыль | Хромовая пыль |
| `gt_dust_cu` (Item_Resources_DustCopper.asset) | Медный пыль | Медная пыль |
| `gt_dust_cupronickel` (Item_Resources_DustCupronickel.asset) | Медно-никелевый пыль | Медно-никелевая пыль |
| `gt_dust_fe` (Item_Resources_DustIron.asset) | Железный пыль | Железная пыль |
| `gt_dust_fe2o3` (Item_Resources_DustIronOxide.asset) | Оксид железа пыль | Пыль из оксида железа |
| `gt_dust_graphite` (Item_Resources_DustGraphite.asset) | Графитовый пыль | Графитовая пыль |
| `gt_dust_k2s` (Item_Resources_DustPotassiumSulfide.asset) | Сульфид калия пыль | Пыль из сульфида калия |
| `gt_dust_k2so4` (Item_Resources_DustPotassiumSulfate.asset) | Сульфат калия пыль | Пыль из сульфата калия |
| `gt_dust_kcl` (Item_Resources_DustPotassiumChloride.asset) | Калийная соль пыль | Пыль из калийной соли |
| `gt_dust_koh` (Item_Resources_DustPotassiumHydroxide.asset) | Едкий кали пыль | Пыль из едкого калия |
| `gt_dust_mg` (Item_Resources_DustMagnesium.asset) | Магниевый пыль | Магниевая пыль |
| `gt_dust_mgcl2` (Item_Resources_DustMagnesiumChloride.asset) | Хлорид магния пыль | Пыль из хлорида магния |
| `gt_dust_mn` (Item_Resources_DustManganese.asset) | Марганцевый пыль | Марганцевая пыль |
| `gt_dust_mno2` (Item_Resources_DustManganeseDioxide.asset) | Оксид марганца пыль | Пыль из оксида марганца |
| `gt_dust_na` (Item_Resources_DustSodium.asset) | Натриевый пыль | Натриевая пыль |
| `gt_dust_na2co3` (Item_Resources_DustSodaAsh.asset) | Сода пыль | Пыль из соды |
| `gt_dust_na2s` (Item_Resources_DustSodiumSulfide.asset) | Сульфид натрия пыль | Пыль из сульфида натрия |
| `gt_dust_na2so4` (Item_Resources_DustSodiumSulfate.asset) | Сульфат натрия пыль | Пыль из сульфата натрия |
| `gt_dust_nacl` (Item_Resources_DustSalt.asset) | Соль поваренная пыль | Пыль из поваренной соли |
| `gt_dust_naoh` (Item_Resources_DustSodiumHydroxide.asset) | Едкий натр пыль | Пыль из едкого натра |
| `gt_dust_ni` (Item_Resources_DustNickel.asset) | Никелевый пыль | Никелевая пыль |
| `gt_dust_pb` (Item_Resources_DustLead.asset) | Свинцовый пыль | Свинцовая пыль |
| `gt_dust_s` (Item_Resources_DustSulfur.asset) | Серный пыль | Серная пыль |
| `gt_dust_si` (Item_Resources_DustSilicon.asset) | Кремниевый пыль | Кремниевая пыль |
| `gt_dust_sio2` (Item_Resources_DustSilica.asset) | Диоксид кремния пыль | Пыль из диоксида кремния |
| `gt_dust_sn` (Item_Resources_DustTin.asset) | Оловянный пыль | Оловянная пыль |
| `gt_dust_solderingalloy` (Item_Resources_DustSolderingAlloy.asset) | Припойный пыль | Припойная пыль |
| `gt_dust_stainlesssteel` (Item_Resources_DustStainlessSteel.asset) | Нержавеющий пыль | Нержавеющая пыль |
| `gt_dust_steel` (Item_Resources_DustSteel.asset) | Стальной пыль | Стальная пыль |
| `gt_dust_w` (Item_Resources_DustW.asset) | Вольфрамовый пыль | Вольфрамовая пыль |
| `gt_dust_wroughtiron` (Item_Resources_DustWroughtIron.asset) | Ковкое железо пыль | Пыль из ковкого железа |
| `gt_dust_zn` (Item_Resources_DustZinc.asset) | Цинковый пыль | Цинковая пыль |

**`dustTiny` — 24:**

| Ключ (файл) | Текущее itemName | Предполагаемое правильное |
|---|---|---|
| `gt_dusttiny_ag` (Item_Resources_DustTinyAg.asset) | Серебряный мелкая пыль | Серебряная мелкая пыль |
| `gt_dusttiny_al` (Item_Resources_DustTinyAluminium.asset) | Алюминиевый мелкая пыль | Алюминиевая мелкая пыль |
| `gt_dusttiny_au` (Item_Resources_DustTinyAu.asset) | Золотой мелкая пыль | Золотая мелкая пыль |
| `gt_dusttiny_brass` (Item_Resources_DustTinyBrass.asset) | Латунный мелкая пыль | Латунная мелкая пыль |
| `gt_dusttiny_bronze` (Item_Resources_DustTinyBronze.asset) | Бронзовый мелкая пыль | Бронзовая мелкая пыль |
| `gt_dusttiny_c` (Item_Resources_DustTinyCarbon.asset) | Углеродный мелкая пыль | Углеродная мелкая пыль |
| `gt_dusttiny_charcoal` (Item_Resources_DustTinyCharcoal.asset) | Древесный уголь мелкая пыль | Мелкая пыль из древесного угля |
| `gt_dusttiny_coal` (Item_Resources_DustTinyCoal.asset) | Угольный мелкая пыль | Угольная мелкая пыль |
| `gt_dusttiny_constantan` (Item_Resources_DustTinyConstantan.asset) | Константановый мелкая пыль | Константановая мелкая пыль |
| `gt_dusttiny_cr` (Item_Resources_DustTinyChromium.asset) | Хромовый мелкая пыль | Хромовая мелкая пыль |
| `gt_dusttiny_cu` (Item_Resources_DustTinyCopper.asset) | Медный мелкая пыль | Медная мелкая пыль |
| `gt_dusttiny_cupronickel` (Item_Resources_DustTinyCupronickel.asset) | Медно-никелевый мелкая пыль | Медно-никелевая мелкая пыль |
| `gt_dusttiny_fe` (Item_Resources_DustTinyIron.asset) | Железный мелкая пыль | Железная мелкая пыль |
| `gt_dusttiny_mn` (Item_Resources_DustTinyManganese.asset) | Марганцевый мелкая пыль | Марганцевая мелкая пыль |
| `gt_dusttiny_ni` (Item_Resources_DustTinyNickel.asset) | Никелевый мелкая пыль | Никелевая мелкая пыль |
| `gt_dusttiny_pb` (Item_Resources_DustTinyLead.asset) | Свинцовый мелкая пыль | Свинцовая мелкая пыль |
| `gt_dusttiny_si` (Item_Resources_DustTinySilicon.asset) | Кремниевый мелкая пыль | Кремниевая мелкая пыль |
| `gt_dusttiny_sn` (Item_Resources_DustTinyTin.asset) | Оловянный мелкая пыль | Оловянная мелкая пыль |
| `gt_dusttiny_solderingalloy` (Item_Resources_DustTinySolderingAlloy.asset) | Припойный мелкая пыль | Припойная мелкая пыль |
| `gt_dusttiny_stainlesssteel` (Item_Resources_DustTinyStainlessSteel.asset) | Нержавеющий мелкая пыль | Нержавеющая мелкая пыль |
| `gt_dusttiny_steel` (Item_Resources_DustTinySteel.asset) | Стальной мелкая пыль | Стальная мелкая пыль |
| `gt_dusttiny_w` (Item_Resources_DustTinyW.asset) | Вольфрамовый мелкая пыль | Вольфрамовая мелкая пыль |
| `gt_dusttiny_wroughtiron` (Item_Resources_DustTinyWroughtIron.asset) | Ковкое железо мелкая пыль | Мелкая пыль из ковкого железа |
| `gt_dusttiny_zn` (Item_Resources_DustTinyZinc.asset) | Цинковый мелкая пыль | Цинковая мелкая пыль |

**`foil` — 24:**

| Ключ (файл) | Текущее itemName | Предполагаемое правильное |
|---|---|---|
| `gt_foil_ag` (Item_Resources_FoilAg.asset) | Серебряный фольга | Серебряная фольга |
| `gt_foil_al` (Item_Resources_FoilAluminium.asset) | Алюминиевый фольга | Алюминиевая фольга |
| `gt_foil_au` (Item_Resources_FoilAu.asset) | Золотой фольга | Золотая фольга |
| `gt_foil_brass` (Item_Resources_FoilBrass.asset) | Латунный фольга | Латунная фольга |
| `gt_foil_bronze` (Item_Resources_FoilBronze.asset) | Бронзовый фольга | Бронзовая фольга |
| `gt_foil_constantan` (Item_Resources_FoilConstantan.asset) | Константановый фольга | Константановая фольга |
| `gt_foil_cr` (Item_Resources_FoilChromium.asset) | Хромовый фольга | Хромовая фольга |
| `gt_foil_cu` (Item_Resources_FoilCopper.asset) | Медный фольга | Медная фольга |
| `gt_foil_cupronickel` (Item_Resources_FoilCupronickel.asset) | Медно-никелевый фольга | Медно-никелевая фольга |
| `gt_foil_fe` (Item_Resources_FoilIron.asset) | Железный фольга | Железная фольга |
| `gt_foil_ironmagnetic` (Item_Resources_FoilIronMagnetic.asset) | Железный магнитный фольга | Железная магнитная фольга |
| `gt_foil_mn` (Item_Resources_FoilManganese.asset) | Марганцевый фольга | Марганцевая фольга |
| `gt_foil_ni` (Item_Resources_FoilNickel.asset) | Никелевый фольга | Никелевая фольга |
| `gt_foil_pb` (Item_Resources_FoilLead.asset) | Свинцовый фольга | Свинцовая фольга |
| `gt_foil_si` (Item_Resources_FoilSilicon.asset) | Кремниевый фольга | Кремниевая фольга |
| `gt_foil_sn` (Item_Resources_FoilTin.asset) | Оловянный фольга | Оловянная фольга |
| `gt_foil_solderingalloy` (Item_Resources_FoilSolderingAlloy.asset) | Припойный фольга | Припойная фольга |
| `gt_foil_stainlesssteel` (Item_Resources_FoilStainlessSteel.asset) | Нержавеющий фольга | Нержавеющая фольга |
| `gt_foil_steel` (Item_Resources_FoilSteel.asset) | Стальной фольга | Стальная фольга |
| `gt_foil_steelmagnetic` (Item_Resources_FoilSteelMagnetic.asset) | Стальной магнитный фольга | Стальная магнитная фольга |
| `gt_foil_tinalloy` (Item_Resources_FoilTinAlloy.asset) | Оловянный сплав фольга | Фольга из оловянного сплава |
| `gt_foil_w` (Item_Resources_FoilW.asset) | Вольфрамовый фольга | Вольфрамовая фольга |
| `gt_foil_wroughtiron` (Item_Resources_FoilWroughtIron.asset) | Ковкое железо фольга | Фольга из ковкого железа |
| `gt_foil_zn` (Item_Resources_FoilZinc.asset) | Цинковый фольга | Цинковая фольга |

**`gearGt` — 19:**

| Ключ (файл) | Текущее itemName | Предполагаемое правильное |
|---|---|---|
| `gt_geargt_ag` (Item_Resources_GearAg.asset) | Серебряный шестерня | Серебряная шестерня |
| `gt_geargt_al` (Item_Resources_GearAluminium.asset) | Алюминиевый шестерня | Алюминиевая шестерня |
| `gt_geargt_au` (Item_Resources_GearAu.asset) | Золотой шестерня | Золотая шестерня |
| `gt_geargt_brass` (Item_Resources_GearBrass.asset) | Латунный шестерня | Латунная шестерня |
| `gt_geargt_bronze` (Item_Resources_GearBronze.asset) | Бронзовый шестерня | Бронзовая шестерня |
| `gt_geargt_constantan` (Item_Resources_GearConstantan.asset) | Константановый шестерня | Константановая шестерня |
| `gt_geargt_cr` (Item_Resources_GearChromium.asset) | Хромовый шестерня | Хромовая шестерня |
| `gt_geargt_cu` (Item_Resources_GearCopper.asset) | Медный шестерня | Медная шестерня |
| `gt_geargt_cupronickel` (Item_Resources_GearCupronickel.asset) | Медно-никелевый шестерня | Медно-никелевая шестерня |
| `gt_geargt_fe` (Item_Resources_GearIron.asset) | Железный шестерня | Железная шестерня |
| `gt_geargt_ironmagnetic` (Item_Resources_GearIronMagnetic.asset) | Железный магнитный шестерня | Железная магнитная шестерня |
| `gt_geargt_pb` (Item_Resources_GearLead.asset) | Свинцовый шестерня | Свинцовая шестерня |
| `gt_geargt_sn` (Item_Resources_GearTin.asset) | Оловянный шестерня | Оловянная шестерня |
| `gt_geargt_stainlesssteel` (Item_Resources_GearStainlessSteel.asset) | Нержавеющий шестерня | Нержавеющая шестерня |
| `gt_geargt_steel` (Item_Resources_GearSteel.asset) | Стальной шестерня | Стальная шестерня |
| `gt_geargt_steelmagnetic` (Item_Resources_GearSteelMagnetic.asset) | Стальной магнитный шестерня | Стальная магнитная шестерня |
| `gt_geargt_tinalloy` (Item_Resources_GearTinAlloy.asset) | Оловянный сплав шестерня | Шестерня из оловянного сплава |
| `gt_geargt_w` (Item_Resources_GearW.asset) | Вольфрамовый шестерня | Вольфрамовая шестерня |
| `gt_geargt_wroughtiron` (Item_Resources_GearWroughtIron.asset) | Ковкое железо шестерня | Шестерня из ковкого железа |

**`gearGtSmall` — 24:**

| Ключ (файл) | Текущее itemName | Предполагаемое правильное |
|---|---|---|
| `gt_geargtsmall_ag` (Item_Resources_GearSmallAg.asset) | Серебряный малая шестерня | Серебряная малая шестерня |
| `gt_geargtsmall_al` (Item_Resources_GearSmallAluminium.asset) | Алюминиевый малая шестерня | Алюминиевая малая шестерня |
| `gt_geargtsmall_au` (Item_Resources_GearSmallAu.asset) | Золотой малая шестерня | Золотая малая шестерня |
| `gt_geargtsmall_brass` (Item_Resources_GearSmallBrass.asset) | Латунный малая шестерня | Латунная малая шестерня |
| `gt_geargtsmall_bronze` (Item_Resources_GearSmallBronze.asset) | Бронзовый малая шестерня | Бронзовая малая шестерня |
| `gt_geargtsmall_c` (Item_Resources_GearSmallCarbon.asset) | Углеродный малая шестерня | Углеродная малая шестерня |
| `gt_geargtsmall_constantan` (Item_Resources_GearSmallConstantan.asset) | Константановый малая шестерня | Константановая малая шестерня |
| `gt_geargtsmall_cr` (Item_Resources_GearSmallChromium.asset) | Хромовый малая шестерня | Хромовая малая шестерня |
| `gt_geargtsmall_cu` (Item_Resources_GearSmallCopper.asset) | Медный малая шестерня | Медная малая шестерня |
| `gt_geargtsmall_cupronickel` (Item_Resources_GearSmallCupronickel.asset) | Медно-никелевый малая шестерня | Медно-никелевая малая шестерня |
| `gt_geargtsmall_fe` (Item_Resources_GearSmallIron.asset) | Железный малая шестерня | Железная малая шестерня |
| `gt_geargtsmall_mn` (Item_Resources_GearSmallManganese.asset) | Марганцевый малая шестерня | Марганцевая малая шестерня |
| `gt_geargtsmall_ni` (Item_Resources_GearSmallNickel.asset) | Никелевый малая шестерня | Никелевая малая шестерня |
| `gt_geargtsmall_pb` (Item_Resources_GearSmallLead.asset) | Свинцовый малая шестерня | Свинцовая малая шестерня |
| `gt_geargtsmall_si` (Item_Resources_GearSmallSilicon.asset) | Кремниевый малая шестерня | Кремниевая малая шестерня |
| `gt_geargtsmall_sn` (Item_Resources_GearSmallTin.asset) | Оловянный малая шестерня | Оловянная малая шестерня |
| `gt_geargtsmall_solderingalloy` (Item_Resources_GearSmallSolderingAlloy.asset) | Припойный малая шестерня | Припойная малая шестерня |
| `gt_geargtsmall_stainlesssteel` (Item_Resources_GearSmallStainlessSteel.asset) | Нержавеющий малая шестерня | Нержавеющая малая шестерня |
| `gt_geargtsmall_steel` (Item_Resources_GearSmallSteel.asset) | Стальной малая шестерня | Стальная малая шестерня |
| `gt_geargtsmall_steelgalvanized` (Item_Resources_GearSmallGalvanizedSteel.asset) | Оцинкованная сталь малая шестерня | Малая шестерня из оцинкованной стали |
| `gt_geargtsmall_tinalloy` (Item_Resources_GearSmallTinAlloy.asset) | Оловянный сплав малая шестерня | Малая шестерня из оловянного сплава |
| `gt_geargtsmall_w` (Item_Resources_GearSmallW.asset) | Вольфрамовый малая шестерня | Вольфрамовая малая шестерня |
| `gt_geargtsmall_wroughtiron` (Item_Resources_GearSmallWroughtIron.asset) | Ковкое железо малая шестерня | Малая шестерня из ковкого железа |
| `gt_geargtsmall_zn` (Item_Resources_GearSmallZinc.asset) | Цинковый малая шестерня | Цинковая малая шестерня |

**`ingot` — 2:**

| Ключ (файл) | Текущее itemName | Предполагаемое правильное |
|---|---|---|
| `gt_ingot_al2o3` (Item_Resources_IngotAlumina.asset) | Оксид алюминия слиток | Слиток из оксида алюминия |
| `gt_ingot_wroughtiron` (Item_Resources_IngotWroughtIron.asset) | Ковкое железо слиток | Слиток из ковкого железа |

**`ore` — 14:**

| Ключ (файл) | Текущее itemName | Предполагаемое правильное |
|---|---|---|
| `gt_ore_ag` (Item_Resources_OreAg.asset) | Серебряный руда | Серебряная руда |
| `gt_ore_al` (Item_Resources_OreAluminium.asset) | Алюминиевый руда | Алюминиевая руда |
| `gt_ore_au` (Item_Resources_OreAu.asset) | Золотой руда | Золотая руда |
| `gt_ore_c` (Item_Resources_OreCarbon.asset) | Углеродный руда | Углеродная руда |
| `gt_ore_cr` (Item_Resources_OreChromium.asset) | Хромовый руда | Хромовая руда |
| `gt_ore_cu` (Item_Resources_OreCopper.asset) | Медный руда | Медная руда |
| `gt_ore_fe` (Item_Resources_OreIron.asset) | Железный руда | Железная руда |
| `gt_ore_graphite` (Item_Resources_OreGraphite.asset) | Графитовый руда | Графитовая руда |
| `gt_ore_pb` (Item_Resources_OreLead.asset) | Свинцовый руда | Свинцовая руда |
| `gt_ore_si` (Item_Resources_OreSilicon.asset) | Кремниевый руда | Кремниевая руда |
| `gt_ore_sn` (Item_Resources_OreTin.asset) | Оловянный руда | Оловянная руда |
| `gt_ore_steel` (Item_Resources_OreSteel.asset) | Стальной руда | Стальная руда |
| `gt_ore_w` (Item_Resources_OreW.asset) | Вольфрамовый руда | Вольфрамовая руда |
| `gt_ore_wroughtiron` (Item_Resources_OreWroughtIron.asset) | Ковкое железо руда | Руда из ковкого железа |

**`plate` — 26:**

| Ключ (файл) | Текущее itemName | Предполагаемое правильное |
|---|---|---|
| `gt_plate_ag` (Item_Resources_PlateAg.asset) | Серебряный пластина | Серебряная пластина |
| `gt_plate_al` (Item_Resources_PlateAluminium.asset) | Алюминиевый пластина | Алюминиевая пластина |
| `gt_plate_au` (Item_Resources_PlateAu.asset) | Золотой пластина | Золотая пластина |
| `gt_plate_brass` (Item_Resources_PlateBrass.asset) | Латунный пластина | Латунная пластина |
| `gt_plate_bronze` (Item_Resources_PlateBronze.asset) | Бронзовый пластина | Бронзовая пластина |
| `gt_plate_constantan` (Item_Resources_PlateConstantan.asset) | Константановый пластина | Константановая пластина |
| `gt_plate_cr` (Item_Resources_PlateChromium.asset) | Хромовый пластина | Хромовая пластина |
| `gt_plate_cu` (Item_Resources_PlateCopper.asset) | Медный пластина | Медная пластина |
| `gt_plate_cupronickel` (Item_Resources_PlateCupronickel.asset) | Медно-никелевый пластина | Медно-никелевая пластина |
| `gt_plate_fe` (Item_Resources_PlateIron.asset) | Железный пластина | Железная пластина |
| `gt_plate_ironmagnetic` (Item_Resources_PlateIronMagnetic.asset) | Железный магнитный пластина | Железная магнитная пластина |
| `gt_plate_mn` (Item_Resources_PlateManganese.asset) | Марганцевый пластина | Марганцевая пластина |
| `gt_plate_ni` (Item_Resources_PlateNickel.asset) | Никелевый пластина | Никелевая пластина |
| `gt_plate_pb` (Item_Resources_PlateLead.asset) | Свинцовый пластина | Свинцовая пластина |
| `gt_plate_rubber` (Item_Resources_Technical_Rubber.asset) | Резиновый пластина | Резиновая пластина (reuse-ассет: см. §1.5) |
| `gt_plate_si` (Item_Resources_PlateSilicon.asset) | Кремниевый пластина | Кремниевая пластина |
| `gt_plate_sn` (Item_Resources_PlateTin.asset) | Оловянный пластина | Оловянная пластина |
| `gt_plate_solderingalloy` (Item_Resources_PlateSolderingAlloy.asset) | Припойный пластина | Припойная пластина |
| `gt_plate_stainlesssteel` (Item_Resources_PlateStainlessSteel.asset) | Нержавеющий пластина | Нержавеющая пластина |
| `gt_plate_steel` (Item_Resources_PlateSteel.asset) | Стальной пластина | Стальная пластина |
| `gt_plate_steelgalvanized` (Item_Resources_PlateGalvanizedSteel.asset) | Оцинкованная сталь пластина | Пластина из оцинкованной стали |
| `gt_plate_steelmagnetic` (Item_Resources_PlateSteelMagnetic.asset) | Стальной магнитный пластина | Стальная магнитная пластина |
| `gt_plate_tinalloy` (Item_Resources_PlateTinAlloy.asset) | Оловянный сплав пластина | Пластина из оловянного сплава |
| `gt_plate_w` (Item_Resources_PlateW.asset) | Вольфрамовый пластина | Вольфрамовая пластина |
| `gt_plate_wroughtiron` (Item_Resources_PlateWroughtIron.asset) | Ковкое железо пластина | Пластина из ковкого железа |
| `gt_plate_zn` (Item_Resources_PlateZinc.asset) | Цинковый пластина | Цинковая пластина |

**`plateCurved` — 21:**

| Ключ (файл) | Текущее itemName | Предполагаемое правильное |
|---|---|---|
| `gt_platecurved_ag` (Item_Resources_PlateCurvedAg.asset) | Серебряный изогнутая пластина | Серебряная изогнутая пластина |
| `gt_platecurved_al` (Item_Resources_PlateCurvedAluminium.asset) | Алюминиевый изогнутая пластина | Алюминиевая изогнутая пластина |
| `gt_platecurved_au` (Item_Resources_PlateCurvedAu.asset) | Золотой изогнутая пластина | Золотая изогнутая пластина |
| `gt_platecurved_batteryalloy` (Item_Resources_PlateCurvedBatteryAlloy.asset) | Аккумуляторный сплав изогнутая пластина | Изогнутая пластина из аккумуляторного сплава |
| `gt_platecurved_brass` (Item_Resources_PlateCurvedBrass.asset) | Латунный изогнутая пластина | Латунная изогнутая пластина |
| `gt_platecurved_bronze` (Item_Resources_PlateCurvedBronze.asset) | Бронзовый изогнутая пластина | Бронзовая изогнутая пластина |
| `gt_platecurved_constantan` (Item_Resources_PlateCurvedConstantan.asset) | Константановый изогнутая пластина | Константановая изогнутая пластина |
| `gt_platecurved_cr` (Item_Resources_PlateCurvedChromium.asset) | Хромовый изогнутая пластина | Хромовая изогнутая пластина |
| `gt_platecurved_cu` (Item_Resources_PlateCurvedCopper.asset) | Медный изогнутая пластина | Медная изогнутая пластина |
| `gt_platecurved_cupronickel` (Item_Resources_PlateCurvedCupronickel.asset) | Медно-никелевый изогнутая пластина | Медно-никелевая изогнутая пластина |
| `gt_platecurved_fe` (Item_Resources_PlateCurvedIron.asset) | Железный изогнутая пластина | Железная изогнутая пластина |
| `gt_platecurved_ironmagnetic` (Item_Resources_PlateCurvedIronMagnetic.asset) | Железный магнитный изогнутая пластина | Железная магнитная изогнутая пластина |
| `gt_platecurved_pb` (Item_Resources_PlateCurvedLead.asset) | Свинцовый изогнутая пластина | Свинцовая изогнутая пластина |
| `gt_platecurved_sn` (Item_Resources_PlateCurvedTin.asset) | Оловянный изогнутая пластина | Оловянная изогнутая пластина |
| `gt_platecurved_stainlesssteel` (Item_Resources_PlateCurvedStainlessSteel.asset) | Нержавеющий изогнутая пластина | Нержавеющая изогнутая пластина |
| `gt_platecurved_steel` (Item_Resources_PlateCurvedSteel.asset) | Стальной изогнутая пластина | Стальная изогнутая пластина |
| `gt_platecurved_steelgalvanized` (Item_Resources_PlateCurvedGalvanizedSteel.asset) | Оцинкованная сталь изогнутая пластина | Изогнутая пластина из оцинкованной стали |
| `gt_platecurved_steelmagnetic` (Item_Resources_PlateCurvedSteelMagnetic.asset) | Стальной магнитный изогнутая пластина | Стальная магнитная изогнутая пластина |
| `gt_platecurved_tinalloy` (Item_Resources_PlateCurvedTinAlloy.asset) | Оловянный сплав изогнутая пластина | Изогнутая пластина из оловянного сплава |
| `gt_platecurved_w` (Item_Resources_PlateCurvedW.asset) | Вольфрамовый изогнутая пластина | Вольфрамовая изогнутая пластина |
| `gt_platecurved_wroughtiron` (Item_Resources_PlateCurvedWroughtIron.asset) | Ковкое железо изогнутая пластина | Изогнутая пластина из ковкого железа |

**`plateDense` — 21:**

| Ключ (файл) | Текущее itemName | Предполагаемое правильное |
|---|---|---|
| `gt_platedense_ag` (Item_Resources_PlatedenseAg.asset) | Серебряный плотная пластина | Серебряная плотная пластина |
| `gt_platedense_al` (Item_Resources_PlatedenseAluminium.asset) | Алюминиевый плотная пластина | Алюминиевая плотная пластина |
| `gt_platedense_au` (Item_Resources_PlatedenseAu.asset) | Золотой плотная пластина | Золотая плотная пластина |
| `gt_platedense_brass` (Item_Resources_PlatedenseBrass.asset) | Латунный плотная пластина | Латунная плотная пластина |
| `gt_platedense_bronze` (Item_Resources_PlatedenseBronze.asset) | Бронзовый плотная пластина | Бронзовая плотная пластина |
| `gt_platedense_constantan` (Item_Resources_PlatedenseConstantan.asset) | Константановый плотная пластина | Константановая плотная пластина |
| `gt_platedense_cr` (Item_Resources_PlatedenseChromium.asset) | Хромовый плотная пластина | Хромовая плотная пластина |
| `gt_platedense_cu` (Item_Resources_PlatedenseCopper.asset) | Медный плотная пластина | Медная плотная пластина |
| `gt_platedense_cupronickel` (Item_Resources_PlatedenseCupronickel.asset) | Медно-никелевый плотная пластина | Медно-никелевая плотная пластина |
| `gt_platedense_fe` (Item_Resources_PlatedenseIron.asset) | Железный плотная пластина | Железная плотная пластина |
| `gt_platedense_mn` (Item_Resources_PlatedenseManganese.asset) | Марганцевый плотная пластина | Марганцевая плотная пластина |
| `gt_platedense_ni` (Item_Resources_PlatedenseNickel.asset) | Никелевый плотная пластина | Никелевая плотная пластина |
| `gt_platedense_pb` (Item_Resources_PlatedenseLead.asset) | Свинцовый плотная пластина | Свинцовая плотная пластина |
| `gt_platedense_si` (Item_Resources_PlatedenseSilicon.asset) | Кремниевый плотная пластина | Кремниевая плотная пластина |
| `gt_platedense_sn` (Item_Resources_PlatedenseTin.asset) | Оловянный плотная пластина | Оловянная плотная пластина |
| `gt_platedense_solderingalloy` (Item_Resources_PlatedenseSolderingAlloy.asset) | Припойный плотная пластина | Припойная плотная пластина |
| `gt_platedense_stainlesssteel` (Item_Resources_PlatedenseStainlessSteel.asset) | Нержавеющий плотная пластина | Нержавеющая плотная пластина |
| `gt_platedense_steel` (Item_Resources_PlatedenseSteel.asset) | Стальной плотная пластина | Стальная плотная пластина |
| `gt_platedense_w` (Item_Resources_PlatedenseW.asset) | Вольфрамовый плотная пластина | Вольфрамовая плотная пластина |
| `gt_platedense_wroughtiron` (Item_Resources_PlatedenseWroughtIron.asset) | Ковкое железо плотная пластина | Плотная пластина из ковкого железа |
| `gt_platedense_zn` (Item_Resources_PlatedenseZinc.asset) | Цинковый плотная пластина | Цинковая плотная пластина |

**`plateGemTiny` — 1:**

| Ключ (файл) | Текущее itemName | Предполагаемое правильное |
|---|---|---|
| `gt_plategemtiny_si` (Item_Resources_PlateGemTinySilicon.asset) | Кремниевый микропластина самоцвета | Кремниевая микропластина самоцвета |

**`ring` — 21:**

| Ключ (файл) | Текущее itemName | Предполагаемое правильное |
|---|---|---|
| `gt_ring_ag` (Item_Resources_RingAg.asset) | Серебряный кольцо | Серебряное кольцо |
| `gt_ring_al` (Item_Resources_RingAluminium.asset) | Алюминиевый кольцо | Алюминиевое кольцо |
| `gt_ring_au` (Item_Resources_RingAu.asset) | Золотой кольцо | Золотое кольцо |
| `gt_ring_brass` (Item_Resources_RingBrass.asset) | Латунный кольцо | Латунное кольцо |
| `gt_ring_bronze` (Item_Resources_RingBronze.asset) | Бронзовый кольцо | Бронзовое кольцо |
| `gt_ring_constantan` (Item_Resources_RingConstantan.asset) | Константановый кольцо | Константановое кольцо |
| `gt_ring_cr` (Item_Resources_RingChromium.asset) | Хромовый кольцо | Хромовое кольцо |
| `gt_ring_cu` (Item_Resources_RingCopper.asset) | Медный кольцо | Медное кольцо |
| `gt_ring_cupronickel` (Item_Resources_RingCupronickel.asset) | Медно-никелевый кольцо | Медно-никелевое кольцо |
| `gt_ring_fe` (Item_Resources_RingIron.asset) | Железный кольцо | Железное кольцо |
| `gt_ring_ironmagnetic` (Item_Resources_RingIronMagnetic.asset) | Железный магнитный кольцо | Железное магнитное кольцо |
| `gt_ring_pb` (Item_Resources_RingLead.asset) | Свинцовый кольцо | Свинцовое кольцо |
| `gt_ring_rubber` (Item_Resources_RingRubber.asset) | Резиновый кольцо | Резиновое кольцо |
| `gt_ring_sn` (Item_Resources_RingTin.asset) | Оловянный кольцо | Оловянное кольцо |
| `gt_ring_stainlesssteel` (Item_Resources_RingStainlessSteel.asset) | Нержавеющий кольцо | Нержавеющое кольцо |
| `gt_ring_steel` (Item_Resources_RingSteel.asset) | Стальной кольцо | Стальное кольцо |
| `gt_ring_steelgalvanized` (Item_Resources_RingGalvanizedSteel.asset) | Оцинкованная сталь кольцо | Кольцо из оцинкованной стали |
| `gt_ring_steelmagnetic` (Item_Resources_RingSteelMagnetic.asset) | Стальной магнитный кольцо | Стальное магнитное кольцо |
| `gt_ring_tinalloy` (Item_Resources_RingTinAlloy.asset) | Оловянный сплав кольцо | Кольцо из оловянного сплава |
| `gt_ring_w` (Item_Resources_RingW.asset) | Вольфрамовый кольцо | Вольфрамовое кольцо |
| `gt_ring_wroughtiron` (Item_Resources_RingWroughtIron.asset) | Ковкое железо кольцо | Кольцо из ковкого железа |

**`rotor` — 3:**

| Ключ (файл) | Текущее itemName | Предполагаемое правильное |
|---|---|---|
| `gt_rotor_steelgalvanized` (Item_Resources_RotorGalvanizedSteel.asset) | Оцинкованная сталь ротор | Ротор из оцинкованной стали |
| `gt_rotor_tinalloy` (Item_Resources_RotorTinAlloy.asset) | Оловянный сплав ротор | Ротор из оловянного сплава |
| `gt_rotor_wroughtiron` (Item_Resources_RotorWroughtIron.asset) | Ковкое железо ротор | Ротор из ковкого железа |

**`screw` — 4:**

| Ключ (файл) | Текущее itemName | Предполагаемое правильное |
|---|---|---|
| `gt_screw_batteryalloy` (Item_Resources_ScrewBatteryAlloy.asset) | Аккумуляторный сплав винт | Винт из аккумуляторного сплава |
| `gt_screw_steelgalvanized` (Item_Resources_ScrewGalvanizedSteel.asset) | Оцинкованная сталь винт | Винт из оцинкованной стали |
| `gt_screw_tinalloy` (Item_Resources_ScrewTinAlloy.asset) | Оловянный сплав винт | Винт из оловянного сплава |
| `gt_screw_wroughtiron` (Item_Resources_ScrewWroughtIron.asset) | Ковкое железо винт | Винт из ковкого железа |

**`spring` — 16:**

| Ключ (файл) | Текущее itemName | Предполагаемое правильное |
|---|---|---|
| `gt_spring_ag` (Item_Resources_SpringAg.asset) | Серебряный пружина | Серебряная пружина |
| `gt_spring_al` (Item_Resources_SpringAluminium.asset) | Алюминиевый пружина | Алюминиевая пружина |
| `gt_spring_au` (Item_Resources_SpringAu.asset) | Золотой пружина | Золотая пружина |
| `gt_spring_brass` (Item_Resources_SpringBrass.asset) | Латунный пружина | Латунная пружина |
| `gt_spring_bronze` (Item_Resources_SpringBronze.asset) | Бронзовый пружина | Бронзовая пружина |
| `gt_spring_constantan` (Item_Resources_SpringConstantan.asset) | Константановый пружина | Константановая пружина |
| `gt_spring_cr` (Item_Resources_SpringChromium.asset) | Хромовый пружина | Хромовая пружина |
| `gt_spring_cu` (Item_Resources_SpringCopper.asset) | Медный пружина | Медная пружина |
| `gt_spring_cupronickel` (Item_Resources_SpringCupronickel.asset) | Медно-никелевый пружина | Медно-никелевая пружина |
| `gt_spring_fe` (Item_Resources_SpringIron.asset) | Железный пружина | Железная пружина |
| `gt_spring_pb` (Item_Resources_SpringLead.asset) | Свинцовый пружина | Свинцовая пружина |
| `gt_spring_sn` (Item_Resources_SpringTin.asset) | Оловянный пружина | Оловянная пружина |
| `gt_spring_stainlesssteel` (Item_Resources_SpringStainlessSteel.asset) | Нержавеющий пружина | Нержавеющая пружина |
| `gt_spring_steel` (Item_Resources_SpringSteel.asset) | Стальной пружина | Стальная пружина |
| `gt_spring_w` (Item_Resources_SpringW.asset) | Вольфрамовый пружина | Вольфрамовая пружина |
| `gt_spring_wroughtiron` (Item_Resources_SpringWroughtIron.asset) | Ковкое железо пружина | Пружина из ковкого железа |

**`stick` — 4:**

| Ключ (файл) | Текущее itemName | Предполагаемое правильное |
|---|---|---|
| `gt_stick_batteryalloy` (Item_Resources_RodBatteryAlloy.asset) | Аккумуляторный сплав стержень | Стержень из аккумуляторного сплава |
| `gt_stick_steelgalvanized` (Item_Resources_RodGalvanizedSteel.asset) | Оцинкованная сталь стержень | Стержень из оцинкованной стали |
| `gt_stick_tinalloy` (Item_Resources_RodTinAlloy.asset) | Оловянный сплав стержень | Стержень из оловянного сплава |
| `gt_stick_wroughtiron` (Item_Resources_RodWroughtIron.asset) | Ковкое железо стержень | Стержень из ковкого железа |

**`stickLong` — 4:**

| Ключ (файл) | Текущее itemName | Предполагаемое правильное |
|---|---|---|
| `gt_sticklong_batteryalloy` (Item_Resources_RodLongBatteryAlloy.asset) | Аккумуляторный сплав длинный стержень | Длинный стержень из аккумуляторного сплава |
| `gt_sticklong_steelgalvanized` (Item_Resources_RodLongGalvanizedSteel.asset) | Оцинкованная сталь длинный стержень | Длинный стержень из оцинкованной стали |
| `gt_sticklong_tinalloy` (Item_Resources_RodLongTinAlloy.asset) | Оловянный сплав длинный стержень | Длинный стержень из оловянного сплава |
| `gt_sticklong_wroughtiron` (Item_Resources_RodLongWroughtIron.asset) | Ковкое железо длинный стержень | Длинный стержень из ковкого железа |

**`wireFine` — 20:**

| Ключ (файл) | Текущее itemName | Предполагаемое правильное |
|---|---|---|
| `gt_wirefine_ag` (Item_Tech_WireFineAg.asset) | Серебряный тонкая проволока | Серебряная тонкая проволока |
| `gt_wirefine_al` (Item_Tech_WireFineAluminium.asset) | Алюминиевый тонкая проволока | Алюминиевая тонкая проволока |
| `gt_wirefine_au` (Item_Tech_WireFineAu.asset) | Золотой тонкая проволока | Золотая тонкая проволока |
| `gt_wirefine_brass` (Item_Tech_WireFineBrass.asset) | Латунный тонкая проволока | Латунная тонкая проволока |
| `gt_wirefine_bronze` (Item_Tech_WireFineBronze.asset) | Бронзовый тонкая проволока | Бронзовая тонкая проволока |
| `gt_wirefine_constantan` (Item_Tech_WireFineConstantan.asset) | Константановый тонкая проволока | Константановая тонкая проволока |
| `gt_wirefine_cr` (Item_Tech_WireFineChromium.asset) | Хромовый тонкая проволока | Хромовая тонкая проволока |
| `gt_wirefine_cu` (Item_Tech_WireFineCopper.asset) | Медный тонкая проволока | Медная тонкая проволока |
| `gt_wirefine_cupronickel` (Item_Tech_WireFineCupronickel.asset) | Медно-никелевый тонкая проволока | Медно-никелевая тонкая проволока |
| `gt_wirefine_fe` (Item_Tech_WireFineIron.asset) | Железный тонкая проволока | Железная тонкая проволока |
| `gt_wirefine_ironmagnetic` (Item_Tech_WireFineIronMagnetic.asset) | Железный магнитный тонкая проволока | Железная магнитная тонкая проволока |
| `gt_wirefine_pb` (Item_Tech_WireFineLead.asset) | Свинцовый тонкая проволока | Свинцовая тонкая проволока |
| `gt_wirefine_sn` (Item_Tech_WireFineTin.asset) | Оловянный тонкая проволока | Оловянная тонкая проволока |
| `gt_wirefine_solderingalloy` (Item_Tech_WireFineSolderingAlloy.asset) | Припойный тонкая проволока | Припойная тонкая проволока |
| `gt_wirefine_stainlesssteel` (Item_Tech_WireFineStainlessSteel.asset) | Нержавеющий тонкая проволока | Нержавеющая тонкая проволока |
| `gt_wirefine_steel` (Item_Tech_WireFineSteel.asset) | Стальной тонкая проволока | Стальная тонкая проволока |
| `gt_wirefine_steelmagnetic` (Item_Tech_WireFineSteelMagnetic.asset) | Стальной магнитный тонкая проволока | Стальная магнитная тонкая проволока |
| `gt_wirefine_tinalloy` (Item_Tech_WireFineTinAlloy.asset) | Оловянный сплав тонкая проволока | Тонкая проволока из оловянного сплава |
| `gt_wirefine_w` (Item_Tech_WireFineW.asset) | Вольфрамовый тонкая проволока | Вольфрамовая тонкая проволока |
| `gt_wirefine_wroughtiron` (Item_Tech_WireFineWroughtIron.asset) | Ковкое железо тонкая проволока | Тонкая проволока из ковкого железа |

## 2. Этап порчи: где именно ломается строка (доказательства)

### 2.1. Кабели/«²»/«» — порчи нет ни на одном этапе

| Источник | Пример кабеля (`gt_cablegt01_sn`) | Пример «» (`Item_Companion_Fonar`) |
|---|---|---|
| Спека JSON | `Оловянный кабель 1×` — настоящий U+00D7 в UTF-8 (5 байтовых вхождений, 0 литеральных `\xd7`) | Вне спеки (легаси) |
| Ассет YAML (сырой токен) | `"\u041E\u043B\u043E\u0432\u044F\u043D\u043D\u044B\u0…` — double-quoted, `\xD7` = YAML hex-escape | `"\u0414\u0440\u043E\u043D \xAB\u0424\u043E\u043D\u0430\u0440\u044C\xBB"` — `\xAB/\xBB` = «/» |
| Декодированное значение | Оловянный кабель 1× | Дрон «Фонарь» |
| ItemVisualMap.csv | Имя находится в VM (lookup работает) | Имя в VM присутствует как значение с «» (декодированный CSV utf-8-sig; ридер `PickableItemVisualSetup.cs:334` — `Encoding.UTF8`) |

Билдер `GT01PilotContentBuilder.BuildItems` имени не трансформирует вообще: единственная запись — `item.itemName = si.itemName` (`:160`); `.Replace(...)` есть только в шаблоне описания (`:185-187`, для `itemName` не применяется). Порча «только в ассете» для GT невозможна при таком билдере — и декодированная сверка это подтверждает: из 614 предметов спека↔ассет расходятся по именам лишь в 4 случаях (§1.5), все объснены reuse/фолдингом, не кодировкой.

### 2.2. Скобки тиров — этап: генерация спеки (phaseB), не билдер, не ассет

- Сырая строка спеки уже битая во всех версиях gt02–gt07 идентично (`Compact Electric Motor ( [tier3]` ×2 поля itemName+enGloss; в gt01_spec тиров ещё нет — 0 вхождений).
- Механизм: `docs/dev/gtnh/phaseB2_gen.py:341-346` — group(3) GTNH-строки `addItem(..., "Compact Electric Motor (")` оканчивается на `(`, скрипт дописывает ` [tier<idx>]`. Артефакт виден и в промежуточном `phaseB2_outputs.csv:220-221,496-507` (те же `( [tierN]` у моторов, поршней и — вне пилота спеки — конвейеров).
- Билдер копирует дословно (`:160`), ассет равен спеке символ в символ; описания ассетов наследуют битую строку шаблоном (`:181`).

### 2.3. Грамматика — этап: словари спеки (`spec01_build.py`), не билдер

- `spec01_build.py:58-66` (`METALS`): материал задан одной строкой — у 30 материалов прилагательным в masc (`Медный`, `Железный`…), у 21 — существительной фразой (`Ковкое железо`, `Оцинкованная сталь`, `Оксид железа`…). `spec01_build.py:67-78` (`FORMS`): форма задана существительным со своим родом (`фольга` f, `кольцо` n, `слиток` m…); род нигде не хранится.
- `spec01_build.py:264`: сборка `itemName = adj + form_ru` — прилагательное не согласуется никогда. Позже добавленные формы наследуют механизм (`spec03_build.py:15-18`: `plateDense` → «плотная пластина» — внутреннее прилагательное формы fem уже верно, материал по-прежнему masc).
- Билдер: дословное копирование (`:160`), ассеты равны спеке для всех 320 сгенерированных битых имён; описания на диске начинаются с битого имени у 320 GT-ассетов (шаблон `:181`). Трансформировать имя в Unity-билдере НЕ надо: это создаст второй источник правды, который спека-перегенерация молча перезапишет. Править словари генераторов + результат в `gt07_spec.json` (§3, §4).

### 2.4. Коды вместо имён — этап: генератор брони (84) и ручные ассеты (35)

- `Clothing_ARM_*`: `ArmorKitBuilder.cs` пишет код в `displayName` (`:2098` и др.) → `itemType/itemName` (`:1476`). Это не «забыли переименовать», а конструкция генератора; без правки билдера любая перегенерация брони возвращает коды.
- `Key_*`/`item_q001_*`: генераторов в проекте не найдено (grep по `.cs` — только ссылочные литералы); ассеты заведены вручную с `itemName == m_Name == stem файла`, человеческие имена лежат в `description`. VM для ключей и Q001 зеркалит коды как ключи поиска.

### 2.5. Reuse и annealed — этап: пропуск билдера / шаблон спеки

- Reuse (3): `GT01PilotContentBuilder.cs:136-147` — при `reuse_existing` ассет в `result` кладётся как есть (`continue`, без записи полей). Имена — легаси-ассетные EN; спековые RU-имена в ассет не попадают по дизайну.
- Annealed: имя собрано шаблоном `fluid_molten` в спеке (пропущен `mat_en` отожжённой меди; у соседних 21 molten-имён материал присутствует EN-словом). В ассете двойной пробел дополнительно схлопнут YAML-фолдингом — то есть ассет «чище» спеки случайно.

## 3. Грамматика: словарь и правило для генератора

### 3.1. Формы и их род (словарь FORMS дополнить родом)

| Prefix | Форма | Род головы | Прилагательные внутри формы уже согласованы |
|---|---|---|---|
| `blockRaw` | блок руды | m | — |
| `bolt` | болт | m | — |
| `cableGt01` | кабель 1× | m | — |
| `crushed` | дроблёная руда | f | — |
| `dust` | пыль | f | — |
| `dustTiny` | мелкая пыль | f | — |
| `foil` | фольга | f | — |
| `gearGt` | шестерня | f | — |
| `gearGtSmall` | малая шестерня | f | — |
| `ingot` | слиток | m | — |
| `ore` | руда | f | — |
| `plate` | пластина | f | — |
| `plateCurved` | изогнутая пластина | f | — |
| `plateDense` | плотная пластина | f | — |
| `plateGemTiny` | микропластина самоцвета | f | — |
| `ring` | кольцо | n | — |
| `rotor` | ротор | m | — |
| `screw` | винт | m | — |
| `spring` | пружина | f | — |
| `stick` | стержень | m | — |
| `stickLong` | длинный стержень | m | — |
| `wireFine` | тонкая проволока | f | — |
| `wireGt01` | кабель 1× | m | — |
| `wireGt02` | кабель 2× | m | — |

### 3.2. Материалы: две категории

**Категория A — прилагательные (30 материалов, 238 битых строк fem-форм + 18 neut-форм).** Феминизация/нейтрализация суффиксов `-ый/-ий/-ой`→`-ая/-ое` механически верна для всех, кроме составного `Медно-никелевый` (f: `Медно-никелевая`, n: `Медно-никелевое`). Полный реестр прилагательных из спеки: «Алюминиевый», «Бронзовый», «Вольфрамовый», «Графитовый», «Железный», «Железный магнитный», «Золотой», «Кальциевый», «Константановый», «Кремниевый», «Латунный», «Магниевый», «Марганцевый», «Медно-никелевый», «Медный», «Натриевый», «Нержавеющий», «Никелевый», «Оловянный», «Припойный», «Резиновый», «Свинцовый», «Серебряный», «Серный», «Стальной», «Стальной магнитный», «Углеродный», «Угольный», «Хромовый», «Цинковый».

**Категория B — существительные материалы (21 материал, 65 битых строк):** конструкция «прилагательное не применимо» — только род. падеж: «<Форма> из <материал>». Реестр с готовыми формами:

| Материал (именит.) | Род. падеж (для конструкции) | Пример |
|---|---|---|
| Аккумуляторный сплав | аккумуляторного сплава | Изогнутая пластина из аккумуляторного сплава |
| Диоксид кремния | диоксида кремния | Пыль из диоксида кремния |
| Древесный уголь | древесного угля | Пыль из древесного угля |
| Едкий кали | едкого калия | Пыль из едкого калия |
| Едкий натр | едкого натра | Пыль из едкого натра |
| Известняк | известняка | Пыль из известняка |
| Калийная соль | калийной соли | Пыль из калийной соли |
| Ковкое железо | ковкого железа | Пыль из ковкого железа |
| Оксид алюминия | оксида алюминия | Пыль из оксида алюминия |
| Оксид железа | оксида железа | Пыль из оксида железа |
| Оксид марганца | оксида марганца | Пыль из оксида марганца |
| Оловянный сплав | оловянного сплава | Болт из оловянного сплава |
| Оцинкованная сталь | оцинкованной стали | Малая шестерня из оцинкованной стали |
| Сода | соды | Пыль из соды |
| Соль поваренная | поваренной соли | Пыль из поваренной соли |
| Сульфат калия | сульфата калия | Пыль из сульфата калия |
| Сульфат натрия | сульфата натрия | Пыль из сульфата натрия |
| Сульфид калия | сульфида калия | Пыль из сульфида калия |
| Сульфид натрия | сульфида натрия | Пыль из сульфида натрия |
| Флюорит | флюорита | Пыль из флюорита |
| Хлорид магния | хлорида магния | Пыль из хлорида магния |

Примечание: в самой спеке материал KOH записан «Едкий кали» (пропущена «й»; `gt_dust_koh` — «Едкий кали пыль») — в словаре §3.3 его следует завести сразу как «Едкий калий», а таблицу §1.6 это не меняет (предложенное имя строится от род. падежа).

### 3.3. Предлагаемое правило (куда встраивать)

В генераторе спеки (канонично — `spec01_build.py:58-78`, зеркально в последующих `spec0X_build.py` при появлении новых материалов/форм):

1. `METALS[mat]` разбить на `{adj_m, adj_f, adj_n, genitive}` — для категории A заполняются три прилагательных (словарь, не суффиксный хак: закрывает `Медно-никелевый` и будущие исключения), для категории B — только `genitive`.
2. `FORMS[prefix]` дополнить `gender` головы (`m/f/n`).
3. Сборка имени: A → `f"{adj[gender]} {form}"`; B → `f"{Form} из {genitive}"` (с заглавной первой буквы формы).
4. В `gt07_spec.json` результат вносится скриптовой трансформацией по таблицам §1.6 (не руками по одному) с дифф-ревью.

В Unity-билдере трансформации имени НЕ вводить. Вместо этого — линтер-предупреждения в `BuildItems` (диагностика, не молчаливая правка): `itemName` не должен содержать `[tier`, двойных пробелов, не должен равняться stem-у файла для GT; для prefix-имён — проверка gender-линзы по мини-таблице §3.1. Так поздняя порча спеки будет видна при генерации, а не у игрока.

## 4. Точный план фикса (порядок важен: спец-генераторы → спека → перегенерация → легаси → VM)

| Шаг | Файлы | Объём | Зачем первым/прежде |
|---|---|---|---|
| 0. Свитч референсов | grep по `Assets/_Project` за старыми именами-строками (квесты 9 ассетов, `CaptainSetupTool.cs:85`, VM, `Resources_Import.csv`) | Инвентарь перед переименованиями | `itemName` — фактический ключ (`FindItemByName`, VM-lookup, квесты); слепое переименование ломает их молча |
| 1. Генераторы спеки | `docs/dev/gtnh/phaseB2_gen.py:341-346` (суффикс тира: срезать хвост `(` и писать `(VOLT)`); `spec01_build.py:58-78,264` + `spec03_build.py:15-18` (словарь §3.3) | 3 файла | Иначе следующая сборка спеки вернёт порчу; архивные `gt02_spec…gt06_spec` не правим (билдер читает только `gt07_spec.json`, `SpecRelPath:19`) — зафиксировать это в коде билдера комментарием |
| 2. Спека `gt07_spec.json` | 329 `itemName` (321 грамматика + 7 тиров + 1 annealed) + 8 `enGloss` (7 тиров + 1 annealed) — скриптом по таблицам §1.2/§1.5/§1.6 с дифф-ревью | 1 файл | Источник правды для 607 ассетов; `enGloss` тиров чинить вместе с именами, иначе описания/глоссы продолжат нести `( [tierN]` |
| 3. Reuse-решение | 3 ассета (`Item_Resources_Technical_Rubber`, `Item_Tech_Copper_Wire`, `Item_Resources_Sulfuric_Acid`) — переименовать `itemName` в редакторе на спековые (после шага 2: «Резиновая пластина», «Медный кабель 1×», «Серная кислота (бутыль 1000 мл)») ИЛИ принять EN-имена в спеку. Рекомендация: переименовать (GT-вселенная RU; VM-строки обоих вариантов уже есть) | 3 ассета, только через редактор/MCP (не руками YAML) | Билдер reuse не трогает — без явного шага рассинхрон спека↔ассет останется |
| 4. Билдер-линтер | `GT01PilotContentBuilder.cs` `BuildItems` | ~20 строк диагностик (§3.3) | Страховка от повторной сборки битой спеки; имя по-прежнему копируется дословно |
| 5a. Броня-генератор | `ArmorKitBuilder.cs` (`displayName` → словарь сет×слот §1.3.1) | 10 мест присваивания + словарь | До любой перегенерации брони: сейчас перегенерация перезапишет человеческие имена кодами (`:1476`) |
| 5b. Броня-ассеты | 84 `Clothing_ARM_*.asset` — разовый editor-проход по таблице §1.3.1 (только `itemName`; файлы/GUID не трогаем) | 84 ассета | VM строк ARM не содержит (0) — VM не задет; рецепты ссылаются по пути — безопасно |
| 6. Легаси-коды + референсы | `Key_*.asset` (23) + `Q001/item_q001_*.asset` (12): `itemName` по §1.3.2/§1.3.3; `CaptainSetupTool.cs:85` литерал; 9 квест-ассетов (`itemTradeItemId`/`stringParam`); `Items/Data/Resources_Import.csv` | 35 ассетов + 1 .cs + 9 quest-ассетов + 1 csv | Одним проходом с шагом 7: имена-строки квестов должны совпасть с новыми `itemName` в том же коммите |
| 7. VM CSV | `ItemVisualMap.csv`: Name-строки Key (23) + Q001 (12) + reuse (3: EN-строки → RU; «Резиновый пластина» → «Резиновая пластина») + грамматика GT, присутствующая в VM | 240 строк (23+12+3+202) | Иначе `SetupAll` перестанет находить переименованные имена; затем SetupAll + счётчик «декодированных GT-имён ∉ VM» по NEW-когорте |
| 8. Перегенерация GT | Меню билдера Build All (шаги 1–4 выполнены) → 607 ассетов; описания переписываются новым шаблоном билдера у всех 607 (на диске сейчас старая формулировка, ревью §4.5) — принять одним диффом; после — SetupAll | 607 ассетов предметов (+3139 рецептов: их display берётся из itemName выхода, `GT01PilotContentBuilder.cs:227`, и обновится автоматически) | Только после шагов 1–2, иначе порча вернётся; описания принесут исправленные имена автоматически |
| 9. Мусор | `Assets/_Project/Art/1 item.asset` | Удалить решением владельца | Единственное пустое имя каталога |

Проверка после плана (пользователь, не агент): Console 0 errors при Build All; аудит-скрипт заново: декодированных `[tier` = 0, `itemName==stem` для GT = 0, grammar-lint по §3 = 0, VM-lookup для переименованных = все найдены; ручной проход F8/Play — по скиллам проекта.

## Финал: сводка по классам и вердикт про этап порчи

| Класс порчи | Количество | Этап порчи (вердикт) |
|---|---|---|
| FP-ESCAPE (`×`/`²`/`«»`, «кавычки» у моторов) | 66 ассетов с escape-токенами, **0** битых значений | **Не существует.** Спека (UTF-8) → билдер дословно → Unity YAML-escape. Дефект был в инструменте аудита ревью (сырой текст), а не в данных |
| TIER `( [tierN]` | 7 предметов (+7 описаний) | **Спека-генерация** (`phaseB2_gen.py:346`), унаследовано gt02→gt07 |
| GRAMMAR | 321 спековых имён (256 прил. + 65 сущ.-материалов); 320 в ассетах | **Спека-генерация** (`spec01_build.py` METALS×FORMS без рода), унаследовано последующими спеками |
| CODE | 119 (84 броня + 23 ключа + 12 Q001) | **Генератор брони** (`ArmorKitBuilder.cs:1476`, 84) и **ручные ассеты** (35) |
| EMPTY | 1 | Тестовый ассет |
| REUSE-EN | 3 | **Легаси-ассет** + осознанный пропуск билдера (`:136-147`) |
| ANNEALED (пропуск материала) | 1 | **Спека** (шаблон molten) |

**Вердикт про этап:** Unity-билдер `GT01PilotContentBuilder` не портит ни одного имени — он копирует `itemName` из спеки дословно (`:160`) и пропускает reuse (`:136-147`). Вся «системная» порча рождена раньше — в Python-генерации спеки (`phaseB2_gen.py`, `spec01_build.py`) — плюс два локальных источника вне GT-контура (`ArmorKitBuilder.cs` для брони, ручные ассеты Key/Q001). Ассетный слой сам по себе чист: 610 из 614 GT-имён совпадают со спекой посимвольно после декодирования (исключения — §1.5). Соответственно чинить надо спецификацию и её генераторы, а перегенерация ассетов — лишь следствие; правка «только ассетов» будет стёрта первым же Build All.

---

*Методика и воспроизводимость: каталог ассетов — все `*.asset` с `m_EditorClassIdentifier` ∈ {ItemData, ClothingItemData, WeaponItemData, ModuleItemData, CompanionItemData} (1910); скаляры декодированы PyYAML из извлечённых токенов с сохранением переносов; спека — `json.loads` (UTF-8); VM — `csv` (utf-8-sig). Состояние — локальный диск 2026-12-11.*
