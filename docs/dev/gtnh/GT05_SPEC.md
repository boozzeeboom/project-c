# T-GT01 Spec05 — унификация (аудит + трансформация)

База gt04: 616 предметов / 3337 рецептов. После UNIFY05: 614 / 3155 (изменено 53, дропнуто 182).

## Аудит

- gt_carrier_empty в выходах: 52 рецептов (casting SM + Bath AS), по станциям {'AS': 31, 'SM': 21}.
- Identity-пары вход∩выход (форма=станок): 182 рецептов, предметы: {'gt_ingot_ag': 2, 'gt_ingot_al': 2, 'gt_ingot_au': 2, 'gt_ingot_constantan': 2, 'gt_ingot_cr': 2, 'gt_ingot_cupronickel': 2, 'gt_ingot_fe': 2, 'gt_ingot_mn': 2, 'gt_ingot_ni': 2, 'gt_ingot_pb': 2, 'gt_ingot_sn': 2, 'gt_ingot_stainlesssteel': 2, 'gt_ingot_steel': 2, 'gt_ingot_w': 2, 'gt_ingot_wroughtiron': 2, 'gt_ingot_zn': 2, 'gt_ingot_cu': 2, 'gt_ingot_brass': 2, 'gt_ingot_bronze': 2, 'gt_ingot_si': 2, 'gt_ingot_solderingalloy': 2, 'gt_plate_ag': 1, 'gt_plate_al': 1, 'gt_plate_au': 1, 'gt_plate_constantan': 1, 'gt_plate_cr': 1, 'gt_plate_cupronickel': 1, 'gt_plate_fe': 1, 'gt_plate_mn': 1, 'gt_plate_ni': 1, 'gt_plate_pb': 1, 'gt_plate_sn': 1, 'gt_plate_stainlesssteel': 1, 'gt_plate_steel': 1, 'gt_plate_w': 1, 'gt_plate_wroughtiron': 1, 'gt_plate_zn': 1, 'gt_plate_cu': 1, 'gt_plate_brass': 1, 'gt_plate_bronze': 1, 'gt_plate_si': 1, 'gt_plate_solderingalloy': 1, 'gt_stick_ag': 1, 'gt_stick_al': 1, 'gt_stick_au': 1, 'gt_stick_constantan': 1, 'gt_stick_cr': 1, 'gt_stick_cupronickel': 1, 'gt_stick_fe': 1, 'gt_stick_mn': 1, 'gt_stick_ni': 1, 'gt_stick_pb': 1, 'gt_stick_sn': 1, 'gt_stick_stainlesssteel': 1, 'gt_stick_steel': 1, 'gt_stick_w': 1, 'gt_stick_wroughtiron': 1, 'gt_stick_zn': 1, 'gt_stick_cu': 1, 'gt_stick_brass': 1, 'gt_stick_bronze': 1, 'gt_stick_si': 1, 'gt_stick_solderingalloy': 1, 'gt_sticklong_ag': 1, 'gt_sticklong_al': 1, 'gt_sticklong_au': 1, 'gt_sticklong_constantan': 1, 'gt_sticklong_cr': 1, 'gt_sticklong_cupronickel': 1, 'gt_sticklong_fe': 1, 'gt_sticklong_mn': 1, 'gt_sticklong_ni': 1, 'gt_sticklong_pb': 1, 'gt_sticklong_sn': 1, 'gt_sticklong_stainlesssteel': 1, 'gt_sticklong_steel': 1, 'gt_sticklong_w': 1, 'gt_sticklong_wroughtiron': 1, 'gt_sticklong_zn': 1, 'gt_sticklong_cu': 1, 'gt_sticklong_brass': 1, 'gt_sticklong_bronze': 1, 'gt_sticklong_si': 1, 'gt_sticklong_solderingalloy': 1, 'gt_bolt_ag': 1, 'gt_bolt_al': 1, 'gt_bolt_au': 1, 'gt_bolt_constantan': 1, 'gt_bolt_cr': 1, 'gt_bolt_cupronickel': 1, 'gt_bolt_fe': 1, 'gt_bolt_mn': 1, 'gt_bolt_ni': 1, 'gt_bolt_pb': 1, 'gt_bolt_sn': 1, 'gt_bolt_stainlesssteel': 1, 'gt_bolt_steel': 1, 'gt_bolt_w': 1, 'gt_bolt_wroughtiron': 1, 'gt_bolt_zn': 1, 'gt_bolt_cu': 1, 'gt_bolt_brass': 1, 'gt_bolt_bronze': 1, 'gt_bolt_si': 1, 'gt_bolt_solderingalloy': 1, 'gt_ring_ag': 1, 'gt_ring_al': 1, 'gt_ring_au': 1, 'gt_ring_constantan': 1, 'gt_ring_cr': 1, 'gt_ring_cupronickel': 1, 'gt_ring_fe': 1, 'gt_ring_pb': 1, 'gt_ring_sn': 1, 'gt_ring_stainlesssteel': 1, 'gt_ring_steel': 1, 'gt_ring_w': 1, 'gt_ring_wroughtiron': 1, 'gt_ring_cu': 1, 'gt_ring_brass': 1, 'gt_ring_bronze': 1, 'gt_wiregt01_cu': 1, 'gt_wiregt01_solderingalloy': 1, 'gt_geargt_ag': 1, 'gt_geargt_al': 1, 'gt_geargt_au': 1, 'gt_geargt_constantan': 1, 'gt_geargt_cr': 1, 'gt_geargt_cupronickel': 1, 'gt_geargt_fe': 1, 'gt_geargt_pb': 1, 'gt_geargt_sn': 1, 'gt_geargt_stainlesssteel': 1, 'gt_geargt_steel': 1, 'gt_geargt_w': 1, 'gt_geargt_wroughtiron': 1, 'gt_geargt_cu': 1, 'gt_geargt_brass': 1, 'gt_geargt_bronze': 1, 'gt_geargtsmall_ag': 1, 'gt_geargtsmall_al': 1, 'gt_geargtsmall_au': 1, 'gt_geargtsmall_constantan': 1, 'gt_geargtsmall_cr': 1, 'gt_geargtsmall_cupronickel': 1, 'gt_geargtsmall_fe': 1, 'gt_geargtsmall_mn': 1, 'gt_geargtsmall_ni': 1, 'gt_geargtsmall_pb': 1, 'gt_geargtsmall_sn': 1, 'gt_geargtsmall_stainlesssteel': 1, 'gt_geargtsmall_steel': 1, 'gt_geargtsmall_w': 1, 'gt_geargtsmall_wroughtiron': 1, 'gt_geargtsmall_zn': 1, 'gt_geargtsmall_cu': 1, 'gt_geargtsmall_brass': 1, 'gt_geargtsmall_bronze': 1, 'gt_geargtsmall_si': 1, 'gt_geargtsmall_solderingalloy': 1, 'gt_dust_c': 1}.
- dustDiv72: предметов ['gt_dustdiv72_fe'], в рецептах только выход screw_Fe (пилот). scrap*: предметов [], в рецептах 0 (отсечён форм-фильтром батча 2).
- dustTiny сохранены: 24 предметов, входов 167 рецептов.
- Неиспользуемых предметов в gt04 до трансформации: [].

## Классификация *_empty*

- `gt_carrier_empty` — (а) тара-возврат: удалён из выходов и из items (файл для удаления главным агентом: `Item_Tech_CarrierEmpty.asset`).
- `gt_comp_battery_lead_cell_empty` — (б) расходуемый компонент (корпус ячейки внутрь filled/battery): оставлен, обоснование — это крафтовый выход-компонент, а не возврат тары.
- `gt_comp_circuit_plate_empty` — (б) расходуемая заготовка платы (вход Press → Circuit_Plate_Copper): оставлена.

## Дропнутые рецепты (identity, опустели)

- `recipe_gt_lt_gt_extruder_b00082` → `Recipe_GtLtGtExtruderB00082.asset` (identity_pair(gt_ingot_ag: form=station))
- `recipe_gt_lt_gt_extruder_b00083` → `Recipe_GtLtGtExtruderB00083.asset` (identity_pair(gt_ingot_al: form=station))
- `recipe_gt_lt_gt_extruder_b00084` → `Recipe_GtLtGtExtruderB00084.asset` (identity_pair(gt_ingot_au: form=station))
- `recipe_gt_lt_gt_extruder_b00086` → `Recipe_GtLtGtExtruderB00086.asset` (identity_pair(gt_ingot_constantan: form=station))
- `recipe_gt_lt_gt_extruder_b00087` → `Recipe_GtLtGtExtruderB00087.asset` (identity_pair(gt_ingot_cr: form=station))
- `recipe_gt_lt_gt_extruder_b00088` → `Recipe_GtLtGtExtruderB00088.asset` (identity_pair(gt_ingot_cupronickel: form=station))
- `recipe_gt_lt_gt_extruder_b00090` → `Recipe_GtLtGtExtruderB00090.asset` (identity_pair(gt_ingot_fe: form=station))
- `recipe_gt_lt_gt_extruder_b00093` → `Recipe_GtLtGtExtruderB00093.asset` (identity_pair(gt_ingot_mn: form=station))
- `recipe_gt_lt_gt_extruder_b00094` → `Recipe_GtLtGtExtruderB00094.asset` (identity_pair(gt_ingot_ni: form=station))
- `recipe_gt_lt_gt_extruder_b00096` → `Recipe_GtLtGtExtruderB00096.asset` (identity_pair(gt_ingot_pb: form=station))
- `recipe_gt_lt_gt_extruder_b00098` → `Recipe_GtLtGtExtruderB00098.asset` (identity_pair(gt_ingot_sn: form=station))
- `recipe_gt_lt_gt_extruder_b00099` → `Recipe_GtLtGtExtruderB00099.asset` (identity_pair(gt_ingot_stainlesssteel: form=station))
- `recipe_gt_lt_gt_extruder_b00100` → `Recipe_GtLtGtExtruderB00100.asset` (identity_pair(gt_ingot_steel: form=station))
- `recipe_gt_lt_gt_extruder_b00101` → `Recipe_GtLtGtExtruderB00101.asset` (identity_pair(gt_ingot_w: form=station))
- `recipe_gt_lt_gt_extruder_b00102` → `Recipe_GtLtGtExtruderB00102.asset` (identity_pair(gt_ingot_wroughtiron: form=station))
- `recipe_gt_lt_gt_extruder_b00103` → `Recipe_GtLtGtExtruderB00103.asset` (identity_pair(gt_ingot_zn: form=station))
- `recipe_gt_lt_gt_extruder_b00104` → `Recipe_GtLtGtExtruderB00104.asset` (identity_pair(gt_ingot_cu: form=station))
- `recipe_gt_lt_gt_extruder_b00105` → `Recipe_GtLtGtExtruderB00105.asset` (identity_pair(gt_ingot_brass: form=station))
- `recipe_gt_lt_gt_extruder_b00106` → `Recipe_GtLtGtExtruderB00106.asset` (identity_pair(gt_ingot_bronze: form=station))
- `recipe_gt_lt_gt_extruder_b00107` → `Recipe_GtLtGtExtruderB00107.asset` (identity_pair(gt_ingot_si: form=station))
- `recipe_gt_lt_gt_extruder_b00108` → `Recipe_GtLtGtExtruderB00108.asset` (identity_pair(gt_ingot_solderingalloy: form=station))
- `recipe_gt_lt_gt_extruder_b00607` → `Recipe_GtLtGtExtruderB00607.asset` (identity_pair(gt_plate_ag: form=station))
- `recipe_gt_lt_gt_extruder_b00608` → `Recipe_GtLtGtExtruderB00608.asset` (identity_pair(gt_plate_al: form=station))
- `recipe_gt_lt_gt_extruder_b00609` → `Recipe_GtLtGtExtruderB00609.asset` (identity_pair(gt_plate_au: form=station))
- `recipe_gt_lt_gt_extruder_b00611` → `Recipe_GtLtGtExtruderB00611.asset` (identity_pair(gt_plate_constantan: form=station))
- … и ещё 157 (полный список в spec05_summary.json)

## Удалённые предметы

- `gt_carrier_empty` → `Assets/_Project/Resources/Items/Item_Tech_CarrierEmpty.asset`
- `gt_dustdiv72_fe` → `Assets/_Project/Resources/Items/Item_Resources_Dustdiv72Iron.asset`

## Примеры до/после

- `recipe_gt_lt_screw_fe`: было [gt_bolt_fe×1 → gt_screw_fe×1, gt_dustdiv72_fe×1] стало [gt_bolt_fe×1 → gt_screw_fe×1]
- `recipe_gt_as_circuit_basic_bath`: было [gt_comp_circuit_board_basic×1, gt_solder_carrier_pb×1 → gt_comp_circuit_basic×1, gt_carrier_empty×1] стало [gt_comp_circuit_board_basic×1, gt_solder_carrier_pb×1 → gt_comp_circuit_basic×1]
- `recipe_gt_sm_cast_fe`: было [gt_fluid_molten_fe×1 → gt_ingot_fe×1, gt_carrier_empty×1] стало [gt_fluid_molten_fe×1 → gt_ingot_fe×1]
- `recipe_gt_sm_cast_wroughtiron`: было [gt_fluid_molten_wroughtiron×1 → gt_ingot_fe×1, gt_carrier_empty×1] стало [gt_fluid_molten_wroughtiron×1 → gt_ingot_fe×1]
- `recipe_gt_sm_cast_cu`: было [gt_fluid_molten_cu×1 → gt_ingot_cu×1, gt_carrier_empty×1] стало [gt_fluid_molten_cu×1 → gt_ingot_cu×1]
- `recipe_gt_sm_cast_annealedcopper`: было [gt_fluid_molten_annealedcopper×1 → gt_ingot_cu×1, gt_carrier_empty×1] стало [gt_fluid_molten_annealedcopper×1 → gt_ingot_cu×1]
- `recipe_gt_sm_cast_sn`: было [gt_fluid_molten_sn×1 → gt_ingot_sn×1, gt_carrier_empty×1] стало [gt_fluid_molten_sn×1 → gt_ingot_sn×1]
- `recipe_gt_sm_cast_zn`: было [gt_fluid_molten_zn×1 → gt_ingot_zn×1, gt_carrier_empty×1] стало [gt_fluid_molten_zn×1 → gt_ingot_zn×1]
- `recipe_gt_sm_cast_al`: было [gt_fluid_molten_al×1 → gt_ingot_al×1, gt_carrier_empty×1] стало [gt_fluid_molten_al×1 → gt_ingot_al×1]
- `recipe_gt_sm_cast_pb`: было [gt_fluid_molten_pb×1 → gt_ingot_pb×1, gt_carrier_empty×1] стало [gt_fluid_molten_pb×1 → gt_ingot_pb×1]