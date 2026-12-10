# T-GT01 — Каталог фазы B2 (узлы сборки: Welder + CraftFrom + Advanced/MIT)

> Исполнено в temp `…\Temp\opencode\gtnh\catalog\`; в проект перенесены сводки/выходы/скрипты. Полный `phaseB2_pilot.jsonl` (960) — в temp.

## Источники (найдено исполнением, не предположением)

- **Welder**: 46 handler-инстансов, все без fluid-входа (solder там нет). Сгенерировано 546: rotor 26, casingMachine*/Double/Quadruple/Dense 244, plate/stick/stickLong/ingot×N/blockSolid — остальное.
- **CraftFrom** (`Loader_OreProcessing:185-234`): 268 (screw/stick/casings/wireFine/rotor/gearGt/wireGt01, инструменты по карте `CR.java`). Motor/piston/conveyor/circuit среди CraftFrom-выходов **нет**.
- **MultiItemTechnological** (`CR.shaped`): MOTORS[0..9], CONVEYERS/PISTONS/ROBOT_ARMS/PUMPS i<10, EMITTERS/SENSORS, Battery-клетки, Circuit_Wire + RM.Press/Bath circuit-литералы. Плюс multiblock-крафт машин в `Loader_MultiTileEntities` (Electric Motor LV/MV/HV, батареи) — отдельная сущность от compact-motor item.
- **Other/Vanilla/Tools: 0 совпадений** по motor/piston/conveyor/circuit — в GT6 эти рецепты не в рецепт-лоадерах.

Итого **960**: welder 546, craftfrom 268, advanced_literal 146. Поля: tools[] (отвёртка/молот/напильник/гаечный ключ), fluids, fluid_class.

## Валидация (дословно file:line)

- **Electric_Motor_LV compact** (`MultiItemTechnological:537`): shaped `CWR/WIW/PWC` — cableGt01(Sn)×2, wireGt01(ANY.Cu)×4, stick(SteelGalvanized), stick(IronMagnetic), plateCurved(SteelGalvanized). В ProjectC это готовый аналог существующего `Item_Tech_Electric_Motor_MAG-D_0_5kW`.
- **Piston LV** (`:550`): screw(SteelGalv)×2, plate×2, stick×2, Electric_Motor_LV, gearGtSmall, инструмент-отвёртка.
- **Conveyor LV** (`:549`): plate(ANY.Rubber)×6, Electric_Motor_LV×2, cableGt01(Sn).
- **Circuit_Basic** (3 стадии, все MIT): Part — Press: wireFine×9 + Redstone dust + plateGemTiny(Si)×9 → Circuit_Part×9 (`:708`); Board — Press: Circuit_Plate_Copper + Part×4 → Board (`:777`); Circuit — **Bath**: Board + жидкий Pb/Sn/SolderingAlloy 72 мБ → Circuit_Basic (`:817-819`, ×5 вариантов). Circuit — первый настоящий F2-fluid рецепт цепочки: в ProjectC это носитель «свинцовый припой 72 мБ» (вариант A жидкостей).
- **Rotor**: Welder (`Handlers:337`) plateCurved×4+ring → rotor (Fe EU16×816); CraftFrom-дубль с инструментами hardHammer/file/screwdriver.

## Решения по материалам (приняты в дизайн-ноте)

1. **questionable-расширения B2 приняты как real_variant**: `SteelGalvanized` (оцинкованная сталь — в ProjectC лист уже есть), `IronMagnetic`/`SteelMagnetic` (намагниченные железо/сталь), `TinAlloy`, `BatteryAlloy` (свинцовый сплав). Без них не генерится ни один мотор и ни одна батарея — по факту все пять являются реальными человеческими материалами/процессами.
2. **Circuit_Part**: GT-литерал отсечён фильтром по Redstone (30 попыток). В ProjectC Part синтезируется заменой Redstone dust → **медная пыль** (проводящий порошок, уже пилотный материал): wireFine×9 + Cu dust + plateGemTiny(Si) — зафиксированное отклонение от литерала, цепочка при этом не висячая.
3. Circuit_Plate_Empty (Plastic-ANY вне статуса) — в пилоте заменяется существующим полимерным листом Plexi-AG по смыслу; финальный список входов AS-рецептов — на этапе контента.

## Пробелы

Circuit_Part_* всех тиров в GT-каталоге отсутствуют (Redstone/Ge/Signalum вне whitelist) при существующих Board/Circuit — закрыто решением 2 выше только для Basic. Батареи: Pb-клетка есть (BatteryAlloy+Pb foil), NiCd/Li отсечены (Cd/Co/Li). Emitters/Sensors — только до MV. IL-тирные ссылки освобождены от фильтра — возможны висячие tier-ссылки (напр. Piston ZPM без Motor ZPM); на этапе контента берём только согласованные тиры LV/MV.
