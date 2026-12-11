# T-GT01 Spec03 — жидкости-расплавы + IL-тиры (сводка)

База gt02 без изменений (495/2985). Items: 558 (новых 63). Recipes: 3222 (новых 237).

## Рецепты по станциям (новые)

- CR Crusher: новых 0, всего 81
- SM Smelter: новых 202, всего 272
- PR FormingPress: новых 0, всего 78
- LT Lathe: новых 0, всего 2476
- WM Wiremill: новых 0, всего 58
- AS Assembler: новых 35, всего 257

## Molten carriers (созданы)

- `gt_fluid_molten_ag`
- `gt_fluid_molten_al`
- `gt_fluid_molten_annealedcopper`
- `gt_fluid_molten_au`
- `gt_fluid_molten_brass`
- `gt_fluid_molten_bronze`
- `gt_fluid_molten_c`
- `gt_fluid_molten_constantan`
- `gt_fluid_molten_cr`
- `gt_fluid_molten_cu`
- `gt_fluid_molten_fe`
- `gt_fluid_molten_mn`
- `gt_fluid_molten_ni`
- `gt_fluid_molten_pb`
- `gt_fluid_molten_si`
- `gt_fluid_molten_sn`
- `gt_fluid_molten_solderingalloy`
- `gt_fluid_molten_stainlesssteel`
- `gt_fluid_molten_steel`
- `gt_fluid_molten_w`
- `gt_fluid_molten_wroughtiron`
- `gt_fluid_molten_zn`

## IL-тиры покрытие

- Motor/Piston/Conveyor: ULV–HV из батчей 1–2 (EV+ отсечены NeodymiumMagnetic/Ti).
- Pump: ULV–EV добавлены в батче 3 (MIT:548, в B2 не парсились).
- Robot Arm: ULV–EV в gt02; Emitter/Sensor: ULV–MV (HV отсечён гемом Emerald).
- Circuit: Basic (пилот, Pb-carrier) + Good/Advanced/Elite/Master/Ultimate (Bath, Sn/SolderingAlloy носители 72мл).
- Battery: Lead-Acid Cell Empty (пилот); остальные ячейки отсечены (Cd/Co/Li/KOH/MnO2 вне whitelist).

## Примеры

- `recipe_gt_sm_cast_fe`: gt_fluid_molten_fe×1 → gt_ingot_fe×1, gt_carrier_empty×1 | INT1 | 6с | XP26
- `recipe_gt_sm_melt_annealedcopper_geargt_10`: gt_geargt_cu×1 → gt_fluid_molten_annealedcopper×4 | INT1 | 9с | XP26
- `recipe_gt_as_bath_circuit_good_sn`: gt_comp_circuit_board_good×1, gt_solder_carrier_sn×1 → gt_comp_circuit_good×1, gt_carrier_empty×1 | INT2 | 6с | XP43
- `recipe_gt_as_pump_lv`: gt_screw_steelgalvanized×2, gt_platecurved_steelgalvanized×1, gt_comp_motor_lv×1, gt_rotor_steelgalvanized×1, gt_ring_rubber×1 → gt_comp_pump_lv×1 | INT2 | 12с | XP43

## Gaps

- **fluids_batch3_chem**: Не-molten жидкости не генерировались: рецептов techA с не-molten fluid 5, имён 2 (кислоты/газы/steam/красители карьерно не парсились) → батч 3+; инвентарь: топ имён в summary
- **recycling_notdiv144**: Recycling рецепты, где amount_mb не кратен 144: 403 → отложены с пометкой; носитель 144мБ не масштабируется без дробления
- **cupronickel_molten**: Отдельного molten.cupronickel в каталогах нет (Cupronickel ≡ Constantan в MT:4190, fluid = molten.constantan) → носитель не создавался; медь-никель идёт через constantan carrier
- **il_high_tiers**: IL-тиры выше HV (motor/piston/robot/emitter/sensor/circuit Master+) отсечены материалами (NeodymiumMagnetic/Ti/Graphene/гемы) → батч 4 при расширении whitelist
- **battery_filled**: Battery filled-ячейки: каталожного рецепта наполнения (Canner) нет; NiCd/Li отсечены по Cd/Co/LiClO4/KOH/MnO2 → только Lead-Acid Cell Empty (пилот) + multiblock батареи вне батча
- **casting_synth**: Прямого каталожного casting molten->ingot нет (Crucible в каталоге = solid->ingot) → синтез carrier->ingot+empty (EU16/dur32), помечен в notes

Chem non-molten инвентарь: рецептов techA с не-molten fluid 5, топ: [('liquid.au', 3), ('liquid.si', 2)]