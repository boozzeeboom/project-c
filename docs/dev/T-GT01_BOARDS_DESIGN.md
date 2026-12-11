# T-GT01 — Рецепты плат `circuit_board_*`: дизайн 16 сиротских плат

**Дата:** 11.12.2026 · **Режим:** только дизайн (код/спеку/AS ассеты не правились, Play Mode не запускался, коммита нет).
**Источники:** `docs/dev/gtnh/gt07_spec.json` (614 предметов, 3139 рецептов; парсинг скриптом), `docs/dev/T-GT01_REVIEW_RECIPES.md` §4–§5, §8-HIGH2, `docs/dev/T-GT01_CRAFTING_DESIGN.md` §1 (реальные материалы), §4 (станции), §6.1 (INT-калибровка).

**HARD-контекст применён:** казуально просто, но разнообразно · форма = машина (игрок даёт только ингредиенты, возвращаемых форм/контейнеров нет) · одна станция на функцию — все платы на сборочном автомате **Assembler (`gt_as`)** · INT каталиброван `form_class × глубина` с потолком «строго ниже потребителя» · количества 1–4 шт.

---

## 1. Полный список плат: 17 предметов, 16 сирот + 1 существующая

В спеке `circuit_board_*` — 17 ключей. Производитель есть только у `basic` (`recipe_gt_pr_circuit_board_basic`, PR, INT1: `gt_comp_circuit_plate_copper×1 + gt_comp_circuit_part_basic×4`). Остальные **16 никем не производятся** (проверено по `outputs[]` всех 3139 рецептов), но потребляются ваннами AS.

| # | Ключ платы | itemName (спека) | Потребители (bath, все AS cs6) | INT потребителей | min INT |
|---|---|---|---|---|---|
| — | `gt_comp_circuit_board_basic` | Плата схемы T1 | `bath_circuit_basic_sn` *(существует producer PR INT1)* | 1 | 1 |
| 1 | `gt_comp_circuit_board_good` | Circuit Board Good | `…basic_pb_2`, `…good_sn`* | 1, 2 | 1 |
| 2 | `gt_comp_circuit_board_advanced` | Circuit Board Advanced | `…basic_pb_3`, `…good_sn_2`, `…advanced_solderingalloy` | 1, 2, 3 | 1 |
| 3 | `gt_comp_circuit_board_elite` | Circuit Board Elite | `…good_pb`, `…advanced_sn`, `…elite_solderingalloy` | 2, 3, 4 | 2 |
| 4 | `gt_comp_circuit_board_master` | Circuit Board Master | `…advanced_pb`, `…elite_sn`, `…master_solderingalloy` | 3, 4, 4 | 3 |
| 5 | `gt_comp_circuit_board_ultimate` | Circuit Board Ultimate | `…elite_pb`, `…master_sn`, `…ultimate_solderingalloy` | 4, 4, 5 | 4 |
| 6 | `gt_comp_circuit_board_bc_redstone` | Circuit Board BC Redstone | `…bc_redstone_solderingalloy` | 2 | 2 |
| 7 | `gt_comp_circuit_board_bc_iron` | Circuit Board BC Iron | `…bc_iron_solderingalloy` | 2 | 2 |
| 8 | `gt_comp_circuit_board_bc_gold` | Circuit Board BC Gold | `…bc_gold_solderingalloy` | 2 | 2 |
| 9 | `gt_comp_circuit_board_bc_diamond` | Circuit Board BC Diamond | `…bc_diamond_solderingalloy` | 2 | 2 |
| 10 | `gt_comp_circuit_board_bc_emerald` | Circuit Board BC Emerald | `…bc_emerald_solderingalloy` | 2 | 2 |
| 11 | `gt_comp_circuit_board_bc_ender` | Circuit Board BC Ender | `…bc_ender_solderingalloy` | 2 | 2 |
| 12 | `gt_comp_circuit_board_bc_quartz` | Circuit Board BC Quartz | `…bc_quartz_solderingalloy` | 2 | 2 |
| 13 | `gt_comp_circuit_board_bc_comparator` | Circuit Board BC Comparator | `…bc_comparator_solderingalloy` | 2 | 2 |
| 14 | `gt_comp_circuit_board_magic` | Circuit Board Magic | `…magic_solderingalloy` | 2 | 2 |
| 15 | `gt_comp_circuit_board_signalum` | Circuit Board Signalum | `…signalum_pb` | 2 | 2 |
| 16 | `gt_comp_circuit_board_enderium` | Circuit Board Enderium | `…enderium_solderingalloy` | 2 | 2 |

\* полные id: `recipe_gt_as_bath_circuit_*` (см. §3). Все выходы ванн (`circuit_good/elite/…/bc_*`) — терминальные: потребителей в каталоге нет (0), платы — их единственный вход кроме носителя припоя.

**INT-потолок (главный вывод §1):** перекрёстные ванны-понижалки GTNH-наследования («плата уровнем выше → схема уровнем ниже») делают binding не «родной» INT, а **минимум**: `good` и `advanced` должны быть INT0, `elite` ≤1, все BC/экзотика ≤1, `master` ≤2, `ultimate` ≤3. Это осознанная цена единого каталога, а не ошибка калибровки: прогрессия тиров сохраняется материалами и временем (см. §2).

## 2. Проект рецептов (16 шт., все AS / `gt_as`, выход ×1)

Шаблон казуален и един: **пластина-основа ×1 + фольга-трассы ×1–2 + тонкая проволока/стержень-акцент ×1–2** (3 входа; только ultimate — 4). Материал — тир: Cu → Al → сталь → нержавейка/Au → W/Ag/Si; BC и экзотика — монохром по имени платы реальными прокси (§1 дизайна: фэнтези-материалов GT нет, имена — ярлыки).

| # | Плата (выход ×1) | RecipeId (предлож.) | INT | cs | Входы (ключ ×qty) |
|---|---|---|---|---|---|
| 1 | `…_board_good` | `recipe_gt_as_circuit_board_good` | **0** | 9 | `gt_plate_cu×1`, `gt_foil_cu×2`, `gt_wirefine_sn×1` |
| 2 | `…_board_advanced` | `recipe_gt_as_circuit_board_advanced` | **0** | 12 | `gt_plate_al×1`, `gt_foil_al×2`, `gt_wirefine_cu×2` |
| 3 | `…_board_elite` | `recipe_gt_as_circuit_board_elite` | **1** | 12 | `gt_plate_steel×1`, `gt_foil_steel×2`, `gt_wirefine_ag×1` |
| 4 | `…_board_master` | `recipe_gt_as_circuit_board_master` | **2** | 16 | `gt_plate_stainlesssteel×1`, `gt_foil_au×2`, `gt_wirefine_au×2` |
| 5 | `…_board_ultimate` | `recipe_gt_as_circuit_board_ultimate` | **2** | 16 | `gt_plate_w×1`, `gt_foil_ag×2`, `gt_wirefine_ag×1`, `gt_plate_si×1` |
| 6 | `…_board_bc_redstone` | `recipe_gt_as_circuit_board_bc_redstone` | **1** | 9 | `gt_plate_cu×1`, `gt_wirefine_cu×2`, `gt_dust_c×1` |
| 7 | `…_board_bc_iron` | `recipe_gt_as_circuit_board_bc_iron` | **1** | 9 | `gt_plate_fe×1`, `gt_foil_fe×2`, `gt_wirefine_fe×1` |
| 8 | `…_board_bc_gold` | `recipe_gt_as_circuit_board_bc_gold` | **1** | 9 | `gt_plate_au×1`, `gt_foil_au×1`, `gt_wirefine_au×1` |
| 9 | `…_board_bc_diamond` | `recipe_gt_as_circuit_board_bc_diamond` | **1** | 9 | `gt_plate_si×1`, `gt_dust_c×2`, `gt_wirefine_w×1` |
| 10 | `…_board_bc_emerald` | `recipe_gt_as_circuit_board_bc_emerald` | **1** | 9 | `gt_plate_cr×1`, `gt_foil_cr×2`, `gt_wirefine_cr×1` |
| 11 | `…_board_bc_ender` | `recipe_gt_as_circuit_board_bc_ender` | **1** | 9 | `gt_plate_w×1`, `gt_foil_w×2`, `gt_stick_ni×1` |
| 12 | `…_board_bc_quartz` | `recipe_gt_as_circuit_board_bc_quartz` | **1** | 9 | `gt_plate_si×1`, `gt_foil_si×2`, `gt_stick_si×1` |
| 13 | `…_board_bc_comparator` | `recipe_gt_as_circuit_board_bc_comparator` | **1** | 9 | `gt_plate_constantan×1`, `gt_foil_constantan×2`, `gt_wirefine_constantan×1` |
| 14 | `…_board_magic` | `recipe_gt_as_circuit_board_magic` | **1** | 12 | `gt_plate_si×1`, `gt_foil_ag×2`, `gt_wirefine_ag×1` |
| 15 | `…_board_signalum` | `recipe_gt_as_circuit_board_signalum` | **1** | 12 | `gt_plate_cupronickel×1`, `gt_foil_cupronickel×2`, `gt_wirefine_ag×1` |
| 16 | `…_board_enderium` | `recipe_gt_as_circuit_board_enderium` | **1** | 12 | `gt_plate_stainlesssteel×1`, `gt_foil_ni×2`, `gt_wirefine_w×1` |

Полные ключи выходов: `gt_comp_circuit_board_*` (см. §1). Станция у всех: **AS (Assembler, `gt_as`)** — единая функция «платы»; legacy-исключение: существующая `board_basic` живёт на PR (не трогаем в этом тикете). Выходов-обёрток/возвратов нет: единственный output — плата ×1; qty входов 1–2 (ultimate: 4 входа по 1–2 шт.).

**Вкусовые прокси (реальные материалы вместо отсутствующих в каталоге):** `bc_diamond` = алмаз→углерод `gt_dust_c` на кремнии; `bc_emerald` = зелёный хром; `bc_quartz` = кварц→кремний (Si); `bc_redstone` = медь+углерод (красно-коричневая проводимость); `magic` = «волшебный чип» Si+Ag; `signalum` = Cu-Ni (+Ag) — буквально состав Thermal Signalum; `enderium` = плотный Ni-W на нержавейке (Pt в каталоге нет); `bc_comparator` = константан (резисторный сплав — точный сенсорный акцент). `gt_wirefine_ni`/`gt_wirefine_si` в спеке **отсутствуют** — вместо них `gt_stick_ni`/`gt_stick_si` (проверено по каталогу).

**Калибровка INT:** правило `INT(плата) = min(recal2(form3, глубина), minINT(потребители)−1)` (§6.1 дизайна: form3 при глубине 1–3 → 2; прецедент — `board_basic` понижена оверрайдом INT1 при recal2=2). Отсюда: good/advanced 0 (потолок 0), elite/BC/экзотика 1 (потолок 1), master 2 (потолок 2), ultimate 2 (формула 2 при глубине платы 3; потолок 3 не связывает — тир виден материалом Ag/W, 4 входами и cs16, а не гейтом).

### Доказательство глубины ≤2 и отсутствия циклов

Глубина — по методу ревью §4 (нет производителя = 0; кратчайший путь). Все входы новых рецептов — только три семейства форм с доказанными производителями:

| Вход | Производитель (пример, спека) | Глубина |
|---|---|---|
| `gt_plate_*` (Cu, Al, Fe, Au, Cr, Si, W, Steel, StainlessSteel, Constantan, Cupronickel) | PR RollingMill `gt_ingot_X→gt_plate_X` (напр. `recipe_gt_pr_plate_cu`, `…_gt_rollingmill_b00013` SS) INT1 | **1** |
| `gt_foil_*` (Cu, Al, Fe, Au, Cr, Ni, Si, W, Ag, Steel, Constantan, Cupronickel) | WM ClusterMill `gt_plate_X×1→gt_foil_X×4` (напр. `recipe_gt_wm_foil_cu`) INT2 | **2** |
| `gt_wirefine_*` (Cu, Sn, Fe, Au, Cr, W, Ag, Constantan) | WM Wiremill `gt_stick_X×1→×4` (напр. `recipe_gt_wm_wirefine_cu`) INT1 | **2** |
| `gt_stick_ni`, `gt_stick_si` | LT Extruder из слитка/пыли INT1 | **1** |
| `gt_dust_c` | SM Crucible `gt_crushed_c→gt_dust_c` INT0 | **1** |

**Сырьё на дне (глубина 0, мир):** `gt_ore_{cu,fe,al,sn,pb,ni,si,cr,w,au,ag,c,…}`, `gt_blockraw_{…}` → CR crushed → dust → SM ingot → PR/LT plate/stick → WM foil/wirefine → **плата (AS)** → bath-схема (AS). Ни один вход не является платой/схемой/носителем — граф ацикличен по построению, новые рецепты добавляют только листья-выходы `circuit_board_*`. Платы как входы плат **не используются** (без `circuit_part_basic`/`circuit_plate_copper`: их существующая цепочка висит на сиротах `gt_comp_circuit_plate_empty` и `gt_plategemtiny_si` — см. оговорку ниже).

⚠️ **Вне скоупа, но честно фиксируем:** (а) носители припоя `gt_solder_carrier_{sn,pb,solderingalloy}` — тоже без производителя; закрытие слотов плат (§3) не делает сами ванны полностью производимыми — нужен отдельный тикет на 3 носителя; (б) legacy-цепочка `board_basic` (PR) висит на тех же двух сиротах — существующий долг, новыми рецептами не усугубляется.

## 3. Проверка закрытия: все 26 слотов плат в ваннах AS

Каждая bath-ванна имеет ровно 1 слот платы. После добавления 16 рецептов §2 каждый слот закрыт производителем:

| # | Рецепт-потребитель (`recipe_gt_as_bath_circuit_*`) | INT | Слот платы → производитель после фикса |
|---|---|---|---|
| 1 | `basic_sn` | 1 | `board_basic` → существующий PR INT1 |
| 2 | `basic_pb_2` | 1 | `board_good` → новый AS INT0 |
| 3 | `basic_pb_3` | 1 | `board_advanced` → новый AS INT0 |
| 4 | `good_sn` | 2 | `board_good` → новый AS INT0 |
| 5 | `good_sn_2` | 2 | `board_advanced` → новый AS INT0 |
| 6 | `good_pb` | 2 | `board_elite` → новый AS INT1 |
| 7 | `advanced_solderingalloy` | 3 | `board_advanced` → новый AS INT0 |
| 8 | `advanced_sn` | 3 | `board_elite` → новый AS INT1 |
| 9 | `advanced_pb` | 3 | `board_master` → новый AS INT2 |
| 10 | `elite_solderingalloy` | 4 | `board_elite` → новый AS INT1 |
| 11 | `elite_sn` | 4 | `board_master` → новый AS INT2 |
| 12 | `elite_pb` | 4 | `board_ultimate` → новый AS INT2 |
| 13 | `master_solderingalloy` | 4 | `board_master` → новый AS INT2 |
| 14 | `master_sn` | 4 | `board_ultimate` → новый AS INT2 |
| 15 | `ultimate_solderingalloy` | 5 | `board_ultimate` → новый AS INT2 |
| 16 | `bc_redstone_solderingalloy` | 2 | `board_bc_redstone` → новый AS INT1 |
| 17 | `bc_iron_solderingalloy` | 2 | `board_bc_iron` → новый AS INT1 |
| 18 | `bc_gold_solderingalloy` | 2 | `board_bc_gold` → новый AS INT1 |
| 19 | `bc_diamond_solderingalloy` | 2 | `board_bc_diamond` → новый AS INT1 |
| 20 | `bc_ender_solderingalloy` | 2 | `board_bc_ender` → новый AS INT1 |
| 21 | `bc_quartz_solderingalloy` | 2 | `board_bc_quartz` → новый AS INT1 |
| 22 | `bc_comparator_solderingalloy` | 2 | `board_bc_comparator` → новый AS INT1 |
| 23 | `bc_emerald_solderingalloy` | 2 | `board_bc_emerald` → новый AS INT1 |
| 24 | `magic_solderingalloy` | 2 | `board_magic` → новый AS INT1 |
| 25 | `enderium_solderingalloy` | 2 | `board_enderium` → новый AS INT1 |
| 26 | `signalum_pb` | 2 | `board_signalum` → новый AS INT1 |

**Итог: 26/26 слотов закрыто** (25 сиротских — новыми рецептами §2, 1 basic — существующим). «Висячих» входов-плат не остаётся; единственный остаточный висячий вход ванн — носитель припоя (оговорка §2, отдельный тикет).

## 4. Альтернатива (одной строкой)

Если резать объём: 11 плат с единственным потребителем (8×BC + magic/enderium/signalum, чьи схемы терминальны) можно не плодить — заменить их слоты в ваннах на `gt_comp_circuit_board_ultimate` (уже производимая, INT2) по образцу существующих перекрёстных понижалок, оставив рецепты только для good→ultimate.
