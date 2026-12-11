# T-GT01 Spec04 — химия (бутыли 1000 мл)

База gt03 без изменений (558/3222). Items: 616 (новых 58). Recipes: 3337 (новых 115, дублей с базой отброшено 22).

## Рецепты по подкартам GT (новые, станция CRX)

- Mixer: 53
- Electrolyzer: 23
- Lightning: 3
- HeatMixer: 5
- Bath: 5
- BurnMixer: 9
- SteamCracking: 2
- CatalyticCracking: 2
- Roasting: 10
- Drying: 3

## Инвентарь жидкостей (новые бутыли, in/out)

- `gt_fluid_air`: in 4, out 0
- `gt_fluid_butane`: in 1, out 0
- `gt_fluid_carbondioxide`: in 7, out 31
- `gt_fluid_carbonmonoxide`: in 0, out 4
- `gt_fluid_chlorine`: in 3, out 6
- `gt_fluid_distilledwater`: in 15, out 4
- `gt_fluid_ethylene`: in 0, out 4
- `gt_fluid_fluorine`: in 3, out 14
- `gt_fluid_fuel`: in 1, out 0
- `gt_fluid_h2sif6`: in 2, out 1
- `gt_fluid_hydrochloricacid`: in 3, out 6
- `gt_fluid_hydrofluoricacid`: in 4, out 1
- `gt_fluid_hydrogen`: in 5, out 19
- `gt_fluid_hydrogenperoxide`: in 3, out 2
- `gt_fluid_hydrogensulfide`: in 3, out 1
- `gt_fluid_methane`: in 0, out 2
- `gt_fluid_na3alf6`: in 28, out 5
- `gt_fluid_nitricacid`: in 4, out 3
- `gt_fluid_nitricoxide`: in 1, out 7
- `gt_fluid_nitrogen`: in 1, out 0
- `gt_fluid_nitrogendioxide`: in 3, out 1
- `gt_fluid_oxygen`: in 13, out 10
- `gt_fluid_petrol`: in 1, out 0
- `gt_fluid_propane`: in 1, out 0
- `gt_fluid_propylene`: in 0, out 4
- `gt_fluid_saltedwater`: in 4, out 5
- `gt_fluid_saltwater`: in 4, out 5
- `gt_fluid_steam`: in 2, out 0
- `gt_fluid_sulfurdioxide`: in 7, out 2
- `gt_fluid_sulfuricacid`: in 0, out 2
- `gt_fluid_sulfurtrioxide`: in 2, out 2
- `gt_fluid_water`: in 16, out 16

## Примеры


## Gaps

- **chem_not_parsed_maps**: Chem.java части карт Lightning/Fermenter не включены (вне списка карт батча); Pyrolyse карта в каталогах не встречается как отдельный RM field в выбранных записях → Lightning/Fermenter отложены; Pyrolyse — проверить при унификации
- **excluded_fantasy_fluids**: Исключённые fluid-ключи (счётчики в summary.stats excluded_fluid_*): vitriols, chloroauric/chloroplatinic acids, stannicchloride, UF6/U238F6/U235F6, D2O/T2O/HDO, SpDew/MnWtr, Reikanol/Reikygen, Biomass, lava, конкрет/латекс/смолы → не включены; счётчики сохранены
- **canner_excluded**: Canner-рецепты (тара<->жидкость) исключены полностью по правилу бутыли → счётчик excluded_canner в stats
- **recycling_notdiv**: Recycling molten ниже кратности 144 не в батче 3 (батч-3 правило сохранено) → отложены; chem molten через существующие carriers gt03
- **chem_loader_unparsed_parts**: Chem.java циклы по CS.FluidsGT.OXYGEN/AIR разрешены в единственное значение (oxygen/air); FL.waters — только Water/DistW (MnWtr/SpDew исключены) → варианты авторов модов не представлены

Бутыль-правило: вход ceil(amb/1000) (мин.1), выход round_half_up (мин.1); molten — существующие носители 144 мл батча 3 (ceil/round по 144). Пустой тары нет нигде.