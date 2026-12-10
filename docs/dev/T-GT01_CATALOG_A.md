# T-GT01 — Каталог фазы A (явные рецепты GregTech 6)

> Исполнено в temp `…\Temp\opencode\gtnh\catalog\` (CFR 0.152, JDK 17). В проект перенесены сводки и пилотный срез; полные JSONL (`techA.jsonl` 1.8 МБ, `mats.json` 612 КБ) лежат в temp рядом со скриптами `phaseA_*.py` (копии скриптов — в этой папке).

## Словари

- Материалы MT: **1657** полей (MT 1248 + STONES/WOODS/OREMATS/UNUSED/TECH). Статусы: `real` **34**, `real_rare` 5 (Pt/Ir/Rh — в пилот не берём), `questionable` 8 (IronCast, PigIron, BlackSteel, DamascusSteel, HSLA, Os/Osmium — помечены флагом, не включаются молча), `neutral_real` 215, `excluded` 1185+87+123.
- Реальные по дизайн-ноте §1: Fe, Cu, Sn, Zn, Al, Pb, Ni, Cr, Mn, W, Ag, Au, Si, C/Graphite, WroughtIron + алиасы-элементы; сплавы Steel, StainlessSteel, Bronze, Brass, Constantan, Cupronickel, SolderingAlloy(отсекается по Sb в рецептах).
- Префиксы OP: **460**, ANY: 54 (Glowstone развёрнут в 7 материалов), IL: 2272. Пары из LoaderItemData: 228 развёрнутых / 57 различных.

## techA (явные рецепты после фильтров)

**1319 рецептов** (literal 413 / loop 906): chem_fluids 888, forming_machining 227, ore_processing 102, components_machines 98, smelting_alloy 4. По жидкостям: F0 396, F1 857, F2 66. Топ карт: Mixer 811, Extruder 179, ManualCrafting 64, Bath 58, Sifter 52. Источники: Other 845, Extruder 179, Vanilla 113, Ores 68, Handlers-литералы 64, Woods 32, Alloys 11, Furnace 7.
Исключено при фильтре: материалы 1360, шаблоны фазы B 35, карты-исключения Other/Vanilla (Nanofab/Massfab/Replicator/Fusion/Lightning/Squeezer/Juicer), food/bee/plant/magic токены 41. Chem, OreDict-листенеры (кроме шаблонов) и Decomp **не парсились** — фаза B.

## Пилотный срез и вывод фазы B

`pilot.jsonl`/`pilot.csv`: **127 рецептов** (Mixer 51, Sifting 30, Extruder 20, Hammer 9, Crusher 9, Compressor 5, Smelter 2, Centrifuge 1). Честно: с пилотными металлами — только **53** (Mixer 51 пылевые сплавы из Other + Smelter 2 из Alloys); остальные 74 проходят «вакуумно» (камень/гравийные шейпы Extruder, Sifting, Vanilla Hammer/Crusher) и цепочку металлов не двигают.

**Нулевые карты: CrucibleSmelting, Furnace, Press, Anvil, Lathe, Wiremill, Assembler** — явных рецептов с пилотными материалами нет. Металлическая часть этих карт целиком живёт в 478 обработчиках `Loader_Recipes_Handlers`, слушателе `Loader_OreProcessing` и MT-данных (`setSmelting`/`setPulver`/…). ⇒ **Фаза B обязательна для пилотной цепочки**; techA — явный срез, не полный технический каталог.

Pilot-пары (prefix×material, все real): Cu/Sn/Zn × dust/dustSmall/dustTiny/nugget/scrapGt (15 пар, `pilot_pairs.json`). Fluid-пары: `molten.copper→molten.annealedcopper`, `molten.iron→molten.wroughtiron` (Smelter, 1 мБ).

## Валидация

- Alloys raw = 103 (96 + 7 lumium по ANY.Glowstone); все 5 контрольных рецептов (anneal, constantan, stainless, HSSS, lumium) найдены и совпали по входам/EUt/длительности. В techA из Alloys осталось 11 реальных.
- Unresolved fluid-имен: 7 (`indigo`, `molten.osmiumelemental`, `squidink`, `molten hsla` — опечатка с пробелом в исходнике, `potion.*` соки) — все вне пилотного whitelist; молча не чинены.
- Пилот: ассерты «все Mixer solid-only» и «материалы ⊆ pilot-списка» — пройдены.
