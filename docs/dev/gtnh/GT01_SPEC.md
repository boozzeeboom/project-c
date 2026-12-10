# T-GT01 Spec01 — пилотный контент (сводка)

Сгенерировано исполнением из каталогов A+B (5446) и B2 (960). Items: 86 (новых 80, reuse 6). Recipes: 58.

## Рецепты по станциям

| Станция | Тип | Рецептов |
|---|---|---|
| CR Дробильная мельница | Crusher | 14 |
| SM Тигельная плавильня | Smelter | 17 |
| PR Кузнечный пресс | FormingPress | 8 |
| LT Токарно-экструзионный станок | Lathe | 7 |
| WM Проволочный стан | Wiremill | 5 |
| AS Сборочный автомат | Assembler | 7 |

## INT-распределение (recal v2 + AS-override)

- INT0: 26
- INT1: 16
- INT2: 16

## 10 примеров

| recipeId | Входы | Выходы | INT | сек | XP |
|---|---|---|---|---|---|
| recipe_gt_sm_smelt_dust_fe | gt_dust_fe×1 | gt_ingot_fe×1 | 0 | 6 | 15 |
| recipe_gt_pr_plate_fe | gt_ingot_fe×1 | gt_plate_fe×1 | 1 | 48 | 26 |
| recipe_gt_lt_gear_fe | gt_ingot_fe×4 | gt_geargt_fe×1 | 2 | 6 | 43 |
| recipe_gt_wm_wirefine_cu | gt_stick_cu×1 | gt_wirefine_cu×4 | 1 | 6 | 26 |
| recipe_gt_lt_screw_fe | gt_bolt_fe×1 | gt_screw_fe×1, gt_dustdiv72_fe×1 | 2 | 6 | 43 |
| recipe_gt_as_motor_lv | gt_cablegt01_sn×2, gt_wiregt01_cu×4, gt_stick_steelgalvanized×1, gt_stick_ironmagnetic×1, gt_platecurved_steelgalvanized×1 | gt_comp_motor_lv×1 | 2 | 12 | 43 |
| recipe_gt_as_piston_lv | gt_screw_steelgalvanized×2, gt_plate_steelgalvanized×2, gt_stick_steelgalvanized×2, gt_comp_motor_lv×1, gt_geargtsmall_steelgalvanized×1 | gt_comp_piston_lv×1 | 2 | 12 | 43 |
| recipe_gt_as_conveyor_lv | gt_plate_rubber×6, gt_comp_motor_lv×2, gt_cablegt01_sn×1 | gt_comp_conveyor_lv×1 | 2 | 12 | 43 |
| recipe_gt_as_rotor_welder | gt_platecurved_fe×4, gt_ring_fe×1 | gt_rotor_fe×1 | 2 | 51 | 43 |
| recipe_gt_as_circuit_basic_bath | gt_comp_circuit_board_basic×1, gt_solder_carrier_pb×1 | gt_comp_circuit_basic×1, gt_carrier_empty×1 | 1 | 6 | 26 |

## Формулы
- craftSeconds: machine — `clamp(round(duration/16),6,60)`; manual/нулевая длительность — `clamp(6+3·INT,3,60)`. Якоря существующих 48 рецептов: 6–190с (медиана не-компаньонских ~10–16с); GT duration 16–768 тиков даёт 6–48с.
- INT: recal v2 (form×depth, +1 при eu_total≥50000, +1 при F2/F3); AS-узлы — override-таблица §6.1 (motor/piston/conveyor/rotor/battery=2, circuit=1).
- customIntXp = round(15·1.7^INT), кап 1000.

## Gaps

- **steel_dust_carbon**: Нет каталожного рецепта dust_WroughtIron+C->dust_Steel → пилот: синтез SM: dust_WI+dust_C->dust_Steel (EU16/dur32), dust_C — стоковый предмет без рецепта
- **stainless_invar**: GT-путь нержавейки идёт через Invar (нет в металлах пилота) → пилот: синтез по жидкому соотношению Alloys (WI6+Ni1+Cr1+Mn1->9)
- **ore_sources**: GT-руды металлов — OREMATS/Bauxite (excluded); ore_Zn/ore_Ni пар в каталоге нет (только blockRaw) → пилот: ore_*/blockRaw_* — стоковые предметы без mining-рецептов
- **crushed_to_dust**: Mortar-карта не генерировалась в B (пропущена как non-pilot); crushed->dust в A+B отсутствует → пилот: синтез CR из Mortar-шаблонов Handlers (EU16/dur16)
- **platecurved_source**: plateCurved отсутствовал в AB (form-skip фазы B) → пилот: синтез PR из AnvilBendBig шаблона Handlers:216 (EU64/dur192)
- **batteryalloy_upstream**: нет цепочки dust_BatteryAlloy → пилот: plateCurved_BatteryAlloy — стоковый предмет для ячейки
- **solder_carrier_filling**: нет Canner-рецепта наполнения носителя Pb (72mB) → пилот: gt_solder_carrier_pb — стоковый; Circuit_Basic возвращает gt_carrier_empty (SS5-A)
- **circuit_plate_empty**: Press-рецепт Circuit_Plate_Empty (MIT:672) отсечён по Plastic-семейству → пилот: gt_comp_circuit_plate_empty — стоковый предмет платы
- **dustsmall_collapse**: dustSmall-формы и их рецепты (byproduct dust tiers) не включены → пилот: упрощение: только dustTiny_Cu (для Part_Basic); цена — потеря GT byproduct-цепочек dustSmall
- **galvanized_magnetic_upstream**: нет dust/ingot цепочек SteelGalvanized/IronMagnetic/SteelMagnetic → пилот: только нужные для Motor LV формы (stick/plateCurved) как стоковые предметы
- **sifting_centrifuge**: Sifting/Centrifuge не входят в 6 станций пилота → пилот: byproduct-сепарация руд отложена (Hammer/Crusher byproducts помечены byproduct_unresolved)
- **circuit_part_redstone**: GT Circuit_Part требует Redstone dust (вне whitelist) → пилот: замена Redstone dustTiny -> Cu dustTiny по решению 1c; scale x9->x1

## Reuse существующих ассетов
- `gt_ingot_bronze` → `Assets/_Project/Resources/Equipment/Blacksmith/Forge_Material_Bronze_Ingot.asset`
- `gt_ingot_cu` → `Assets/_Project/Resources/Items/Item_Resources_Медный_слиток.asset`
- `gt_ingot_fe` → `Assets/_Project/Resources/Items/Item_Resources_Железный_слиток.asset`
- `gt_ingot_steel` → `Assets/_Project/Resources/Equipment/Blacksmith/Forge_Material_Steel_Ingot.asset`
- `gt_plate_rubber` → `Assets/_Project/Resources/Items/Item_Resources_Technical_Rubber.asset`
- `gt_wiregt01_cu` → `Assets/_Project/Resources/Items/Item_Tech_Copper_Wire.asset`

MAG-D motor (`Item_Tech_Electric_Motor_MAG-D_0_5kW`) и AG-Lead battery как выходы GT-рецептов **не переиспользуются**: это готовые брендовые устройства (itemName-семантика «Electric Motor MAG-D 0.5kW», тип Tech, существующие рецепты/цена), а GT compact motor/cell — обобщённые компоненты; создан новый предмет gt_comp_motor_lv (Device-визуал).