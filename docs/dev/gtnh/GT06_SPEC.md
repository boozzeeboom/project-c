# T-GT01 Spec06 — ИЛИ-слоты (свёртка дублей)

База gt05: 614 предметов / 3155 рецептов. После свёртки: 614 / 3139 (слияний групп: 14, дропнуто рецептов: 16).

## Аудит до свёртки

- Сигнатурных групп (station+outputs+slots+tools+fluid_class): 3139; с >1 рецептом: 14 (рецептов в них: 30).
- Целиком разные пути к тем же выходам (station+outputs с разными сигнатурами, не трогались): 366 групп.

## Топ групп слияния

- n=3 AS → (('gt_comp_circuit_basic', 1),): ['recipe_gt_as_bath_circuit_basic_sn', 'recipe_gt_as_bath_circuit_basic_solderingalloy', 'recipe_gt_as_circuit_basic_bath']
- n=3 AS → (('gt_comp_circuit_signalum', 1),): ['recipe_gt_as_bath_circuit_signalum_pb', 'recipe_gt_as_bath_circuit_signalum_sn', 'recipe_gt_as_bath_circuit_signalum_solderingalloy']
- n=2 WM → (('gt_wiregt01_cu', 2),): ['recipe_gt_wm_wiregt01_cu', 'recipe_gt_wm_wiregt01_sn']
- n=2 SM → (('gt_ingot_fe', 1),): ['recipe_gt_sm_cast_fe', 'recipe_gt_sm_cast_wroughtiron']
- n=2 SM → (('gt_ingot_cu', 1),): ['recipe_gt_sm_cast_annealedcopper', 'recipe_gt_sm_cast_cu']
- n=2 SM → (('gt_fluid_molten_constantan', 2),): ['recipe_gt_sm_alloys_gt_mixer_00001', 'recipe_gt_sm_alloys_gt_mixer_00002']
- n=2 SM → (('gt_fluid_molten_bronze', 4),): ['recipe_gt_sm_alloys_gt_mixer_00003', 'recipe_gt_sm_alloys_gt_mixer_00004']
- n=2 SM → (('gt_fluid_molten_brass', 4),): ['recipe_gt_sm_alloys_gt_mixer_00005', 'recipe_gt_sm_alloys_gt_mixer_00006']
- n=2 SM → (('gt_fluid_molten_stainlesssteel', 9),): ['recipe_gt_sm_alloys_gt_mixer_00007', 'recipe_gt_sm_alloys_gt_mixer_00008']
- n=2 AS → (('gt_comp_circuit_good', 1),): ['recipe_gt_as_bath_circuit_good_sn', 'recipe_gt_as_bath_circuit_good_solderingalloy']

## Примеры до/после

- `recipe_gt_as_bath_circuit_basic_sn` (+2 вариантов): входы [('gt_comp_circuit_board_basic', 1, None), ('gt_solder_carrier_sn', 1, ['gt_solder_carrier_pb', 'gt_solder_carrier_solderingalloy'])] → выходы [('gt_comp_circuit_basic', 1)] INT1 6с
- `recipe_gt_as_bath_circuit_signalum_pb` (+2 вариантов): входы [('gt_comp_circuit_board_signalum', 1, None), ('gt_solder_carrier_pb', 1, ['gt_solder_carrier_sn', 'gt_solder_carrier_solderingalloy'])] → выходы [('gt_comp_circuit_signalum', 1)] INT2 6с
- `recipe_gt_wm_wiregt01_cu` (+1 вариантов): входы [('gt_ingot_cu', 1, None)] → выходы [('gt_wiregt01_cu', 2)] INT1 6с
- `recipe_gt_sm_cast_fe` (+1 вариантов): входы [('gt_fluid_molten_fe', 1, ['gt_fluid_molten_wroughtiron'])] → выходы [('gt_ingot_fe', 1)] INT1 6с
- `recipe_gt_sm_cast_annealedcopper` (+1 вариантов): входы [('gt_fluid_molten_annealedcopper', 1, ['gt_fluid_molten_cu'])] → выходы [('gt_ingot_cu', 1)] INT1 6с
- `recipe_gt_sm_alloys_gt_mixer_00001` (+1 вариантов): входы [('gt_fluid_molten_cu', 1, ['gt_fluid_molten_annealedcopper']), ('gt_fluid_molten_ni', 1, None)] → выходы [('gt_fluid_molten_constantan', 2)] INT2 6с
- `recipe_gt_sm_alloys_gt_mixer_00003` (+1 вариантов): входы [('gt_fluid_molten_cu', 3, ['gt_fluid_molten_annealedcopper']), ('gt_fluid_molten_sn', 1, None)] → выходы [('gt_fluid_molten_bronze', 4)] INT2 6с
- `recipe_gt_sm_alloys_gt_mixer_00005` (+1 вариантов): входы [('gt_fluid_molten_cu', 3, ['gt_fluid_molten_annealedcopper']), ('gt_fluid_molten_zn', 1, None)] → выходы [('gt_fluid_molten_brass', 4)] INT2 6с
- `recipe_gt_sm_alloys_gt_mixer_00007` (+1 вариантов): входы [('gt_fluid_molten_fe', 6, ['gt_fluid_molten_wroughtiron']), ('gt_fluid_molten_ni', 1, None), ('gt_fluid_molten_cr', 1, None), ('gt_fluid_molten_mn', 1, None)] → выходы [('gt_fluid_molten_stainlesssteel', 9)] INT2 6с
- `recipe_gt_as_bath_circuit_good_sn` (+1 вариантов): входы [('gt_comp_circuit_board_good', 1, None), ('gt_solder_carrier_sn', 1, ['gt_solder_carrier_solderingalloy'])] → выходы [('gt_comp_circuit_good', 1)] INT2 6с

## Удалено из spec (предметы)


## Дропнутые рецепты (файлы билдера)

- `recipe_gt_wm_wiregt01_sn` → `Recipe_GtWmWiregt01Sn.asset` (в `recipe_gt_wm_wiregt01_cu`)
- `recipe_gt_as_bath_circuit_basic_solderingalloy` → `Recipe_GtAsBathCircuitBasicSolderingalloy.asset` (в `recipe_gt_as_bath_circuit_basic_sn`)
- `recipe_gt_as_circuit_basic_bath` → `Recipe_GtAsCircuitBasicBath.asset` (в `recipe_gt_as_bath_circuit_basic_sn`)
- `recipe_gt_sm_cast_wroughtiron` → `Recipe_GtSmCastWroughtiron.asset` (в `recipe_gt_sm_cast_fe`)
- `recipe_gt_sm_cast_cu` → `Recipe_GtSmCastCu.asset` (в `recipe_gt_sm_cast_annealedcopper`)
- `recipe_gt_sm_alloys_gt_mixer_00002` → `Recipe_GtSmAlloysGtMixer00002.asset` (в `recipe_gt_sm_alloys_gt_mixer_00001`)
- `recipe_gt_sm_alloys_gt_mixer_00004` → `Recipe_GtSmAlloysGtMixer00004.asset` (в `recipe_gt_sm_alloys_gt_mixer_00003`)
- `recipe_gt_sm_alloys_gt_mixer_00006` → `Recipe_GtSmAlloysGtMixer00006.asset` (в `recipe_gt_sm_alloys_gt_mixer_00005`)
- `recipe_gt_sm_alloys_gt_mixer_00008` → `Recipe_GtSmAlloysGtMixer00008.asset` (в `recipe_gt_sm_alloys_gt_mixer_00007`)
- `recipe_gt_as_bath_circuit_good_solderingalloy` → `Recipe_GtAsBathCircuitGoodSolderingalloy.asset` (в `recipe_gt_as_bath_circuit_good_sn`)
- `recipe_gt_as_bath_circuit_signalum_sn` → `Recipe_GtAsBathCircuitSignalumSn.asset` (в `recipe_gt_as_bath_circuit_signalum_pb`)
- `recipe_gt_as_bath_circuit_signalum_solderingalloy` → `Recipe_GtAsBathCircuitSignalumSolderingalloy.asset` (в `recipe_gt_as_bath_circuit_signalum_pb`)
- `recipe_gt_crx_gt_mixer_00002` → `Recipe_GtCrxGtMixer00002.asset` (в `recipe_gt_crx_gt_mixer_00001`)
- `recipe_gt_crx_gt_mixer_00004` → `Recipe_GtCrxGtMixer00004.asset` (в `recipe_gt_crx_gt_mixer_00003`)
- `recipe_gt_crx_gt_mixer_00006` → `Recipe_GtCrxGtMixer00006.asset` (в `recipe_gt_crx_gt_mixer_00005`)
- `recipe_gt_crx_gt_mixer_00008` → `Recipe_GtCrxGtMixer00008.asset` (в `recipe_gt_crx_gt_mixer_00007`)