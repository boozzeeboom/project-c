# T-GT01 — Каталог фазы B (генерация обработчиками + скоринг сложности)

> Исполнено в temp `…\Temp\opencode\gtnh\catalog\`; в проект перенесены сводки/матрица/unresolved и скрипты `phaseB_*.py`. Полные `phaseB_pilot.jsonl` (5319) и `pilot_depth_int.jsonl` (5446 = A+B) — 8 МБ, лежат в temp.

## Генерация

Прочитана семантика всех handler-классов (`Prefix/Material/Shredding/Forging/Crushing`: fluid по `FL.mul`, duration по `units(...)` от `prefix.mAmount`, pulverized-remains byproduct), MT-таргеты, слушатели `Loader_OreProcessing` (Recycling→Melter/Smelter, Decomposition→Centrifuge) и `getRecipeFor` карт Crucible/Hammer/Furnace. Вселенная пар (prefix×material) = LoaderItemData ∪ генератор по OP-условиям × effective-тегам MT (с разворачиванием `TD.ItemGenerator.G_*`-групп — без этого пары ingot/plate для Fe/Cu не генерировались).

**5319 рецептов** (handler 4413, listener 776, mt_target 130): Extruder 4084, Smelter 637, Melter 133, CrucibleSmelting 74, Lathe 58, Hammer 49, Crusher 49, Wiremill 48, RollBender 44, Anvil 27, Compressor 27, RollingMill 27, ClusterMill 27, AnvilBendBig 22, Furnace 7, Centrifuge 6. **Press 0** в пилотных формах (выходы toolHead/bullet), **Assembler 0** (шаблонов нет), Sifting в B нет (остаются 30 из фазы A). Extruder-доминирование = все шейп-варианты экструзии по материалам; для контента пилота берём только формы цепочки.

## Валидация 5 фактов GT6 — 5/5

1. **Plate**: RollingMill ingot→plate (Fe 16 EUt×768) и Extruder Normal; Press/Anvil ingot→plate не дают.
2. **Ingot**: CrucibleSmelting dust→ingot (EU0, special=meltingPoint 1811K для Fe); Furnace — только ore→ingot при FURNACE-теге (Fe отсечён NEVER_FURNACE; есть только 7 шт.: AnnealedCopper/Si/Brass/Bronze/SolderingAlloy…).
3. **Wire**: Wiremill stick→wireFine и ingot→wireGt01 (easy-материалы); Extruder ingot→wireFine для металлов запрещён условием вызова.
4. **Screw/bolt**: Lathe bolt→screw; Extruder ingot/dust→bolt.
5. **Gear**: Extruder `ingot×4→gearGt` с шейпом `Shape_Extruder_Gear` (+ ручной CraftFrom stone-вариант вне пилота).

**RollingMill добавлен в пилот сверх первичной таблицы** — без него plate не генерируется ни одной пилотной картой. В ProjectC это станок PR (прокатно-прессовый).

## Отсутствия (важно для цепочки)

- **rotor** — Welder-handler (`plateCurved×4+ring→rotor`, карта вне пилота) + ручной CraftFrom.
- **circuit/motor/piston/conveyor** — ручной крафт: CraftFrom-листенеры + литеральные AdvancedCrafting в Other/Vanilla; в techA после фильтров Motor/circuit = 0. Шаблонов Assembler не существует — GT-сборка этих узлов ручная, в ProjectC её несёт станция AS.
⇒ **Фаза B2 обязательна**: Welder + CraftFrom + AdvancedCrafting-литералы по пилотным материалам/IL-выходам (Electric_Motor, Piston, Conveyor_Module, Circuit_*, Battery…).

## Сложность (предварительно, требует перекалибровки)

Граф по (prefix,material)+fluids: 766 узлов, SCC-конденсация (циклы dust↔ingot), chain_depth 1–4 (2038/2633/600/48). Тир машины по EUt (пороги 8/32/128/512/2048/8192): LV 2387, MV 2886, ULV 17, HV 11, EV 1. Предварительный INT-скоринг (`phaseB_summary.json`) **не принят как калибровка**: gear INT4 < plate INT5 (артефакт короткого Normal-экструдера), Fe-ingot INT3 против якоря INT0–1 в ProjectC (§6.1 ноты). Перекалибровка — отдельной линией поверх распределений фазы B и якорей §6.1.

## Unresolved

Duration unresolved 1722 (Recycling 770 — формула строкой; Extruder Normal 952 — meltingPoint части материалов), byproducts Hammer/Crusher не распарсены (98), fluid-имён неизвестных 0 новых. Шаблоны внепилотных карт (Boxinator/Welder/Bath/Shredder/…) — фаза C.
