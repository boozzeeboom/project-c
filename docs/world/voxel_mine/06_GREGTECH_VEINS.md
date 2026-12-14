# 06. GregTech GTNH 6.17.06 — система рудных жил (разбор jar) и таблица v1 для Project C

Дата: 2026-12-14. Источник: `Q:\GTNH\gregtech_1.7.10-6.17.06.jar` (20 МБ), декомпиляция CFR 0.152 ключевых классов во временную папку вне проекта. Проект этим разбором не менялся.
Статус: анализ завершён; принятая адаптация — `05_V2_PLAN_2026-12-14.md` §2. Здесь — факты jar и полная таблица-основа.

## 0. Главное о jar-версии

- Классов `GT_Ore_*` / `Ore_Vein` в 6.17.06 **нет**. Система: `gregapi/worldgen/*` + таблицы в `gregtech/loaders/b/Loader_Worldgen.class` (`run()`: Large L576–618, Bedrock L424–473, Small L492–568, StoneLayer-породы). Диспетчер — `gregapi/worldgen/GT6WorldGenerator`; детерминизм — `gregapi/util/WD.random(world, x, z)`; материалы — `MT.*`.
- **Два взаимоисключающих режима Overworld** (конфиг `worldgenerator.stonelayers.Enabled`, `WorldGenerationNew.cfg`, дефолт кода `true`): `WorldgenStoneLayers` ставит `GENERATE_STONE=true` и **Large-жилы в Overworld null'ятся**; при `Enabled=false` работают `GEN_OVERWORLD` + Large-список (`CS.ORE_OVERWORLD`). Значение в паке GTNH — **NOT FOUND** (cfg генерируется рантаймом, в jar его нет). Под «жилами GTNH» ниже — набор режима `stonelayers=false`.
- Конфиги Large читаются из `old_barely_used_gt5_style_garbage_worldgen.cfg` (`GT_API`: `WORLDGEN_GT5`), ключи `worldgenerator.<имя>`: `Enabled/MinHeight/MaxHeight/RandomWeight/Density/Size/IndicatorRocks/OreTop/OreBottom/OreBetween/OreSpread`.

## 1. Большие жилы (`WorldgenOresLarge`) — Overworld, 31 жила

Конструктор: `(name, default, indicatorRocks, minY, maxY, weight, density, size, Top, Bottom, Between, Spread, ...)`.

Механика (`GT6WorldGenerator.WorldGenContainer` + `WorldgenOresLarge.generate`):

- Origin-чанки — сетка шаг **3 чанка (48 блоков)**: `chunkX%3==1 && chunkZ%3==1` (с поправкой `0x18000000`). На origin — **ровно одна** жила, тип взвешенно по `weight`; сумма Overworld = **1635**.
- Базовая высота: `baseY = minY + rand(origin).nextInt(maxY-minY-5)`; фактический диапазон руд **[minY−1 … maxY−1]**.
- Вертикальный профиль — плита 7 слоёв от `baseY−1`: **Bottom** — слои −1,+1 (три слоя `baseY−1..+1`), **Between** — один случайный из `+2..+3`, **Top** — три слоя `+3..+5`, **Spread** — один случайный слой всего окна −1..+5. Жила — горизонтальная плита, а не шар/куб.
- Footprint: `size` — выход за края origin-чанка (`origin−rand(size)` … `origin+16+rand(size)` по оси; средняя ширина ≈ 16+size). Жила перегенерируется в каждом соседнем чанке (окно ±32) — края рваные.
- Плотность по колонке: шанс слоя ≈ `1−(1−1/dX)(1−1/dZ)`, `d = max(1, distToEdge/density)`; меньше density — плотнее. Объём жилы — оценка порядка 10³ блоков (точное число jar не даёт).
- Маркер: 1–3 камня-индикатора на поверхности.

| Жила `ore.large.*` | Y (cfg) | Вес (% origin) | Density | Size | Top / Bottom / Between / Spread |
|---|---|---|---|---|---|
| lignite | 50–130 | 160 (9,8%) | 8 | 32 | Lignite/Lignite/Lignite/**Coal** |
| coal | 50–80 | 80 (4,9%) | 6 | 32 | Coal/Coal/Coal/Lignite |
| apatite | 40–60 | 60 (3,7%) | 3 | 16 | Apatite/Apatite/PhosphorusBlue/PO4 |
| lapis | 20–50 | 40 (2,4%) | 5 | 16 | Lazurite/Sodalite/**Lapis**/Azurite |
| bauxite | 50–90 | 80 (4,9%) | 4 | 24 | Bauxite/Bauxite/Bauxite/Ilmenite |
| iodinesalt | 50–60 | 30 (1,8%) | 3 | 24 | KIO3/NaCl/Borax/Zeolite |
| rocksalt | 50–60 | 30 (1,8%) | 3 | 24 | KCl/Coltan/Lepidolite/Spodumene |
| asbestos | 10–40 | 30 (1,8%) | 3 | 16 | Chromite/Talc/Gypsum/Asbestos |
| sapphire / sapphire2 | 10–40 | 30+30 | 3 | 16 | сапфиры×4 / зел.+рубин+… |
| garnet | 10–40 | 60 (3,7%) | 3 | 16 | Almandine/Pyrope/Andradite/Uvarovite |
| pitchblende | 10–40 | 40 (2,4%) | 3 | 16 | Pitchblende/Pitchblende/Uraninite/Uraninite |
| monazite | 20–40 | 30 (1,8%) | 3 | 16 | Bastnasite/Bastnasite/Monazite/Nd |
| diamond | 5–20 | 40 (2,4%) | **2** | 16 | Graphite/Graphite/**Diamond**/Graphite |
| galena | 30–60 | 40 (2,4%) | 5 | 16 | Galena/Galena/**Ag**/Pb |
| quartz | 40–80 | 60 (3,7%) | 3 | 16 | MilkyQuartz/Barite/CertusQuartz/CertusQuartz |
| peridot | 10–40 | 60 (3,7%) | 3 | 16 | Kyanite/MgCO3/**Peridot**/Glauconite |
| gold | 20–30 | **5 (0,3%)** | 3 | 16 | Pyrite/Chalcopyrite/Arsenopyrite/**Au** |
| platinum | 40–50 | **5 (0,3%)** | 3 | 16 | Cooperite/**Pd**/Sperrylite/**Ir** |
| molybdenum | 20–50 | 5 (0,3%) | 3 | 16 | Wulfenite/Molybdenite/**Mo**/Powellite |
| cassiterite | 40–90 | **170 (10,4%)** | 5 | 24 | Stannite/Kesterite/Huebnerite/**Cassiterite** |
| tungstate | 20–50 | 10 (0,6%) | 3 | 16 | Scheelite/Russellite/**Tungstate**/Pinalite |
| manganese | 20–30 | 20 (1,2%) | 3 | 16 | Grossular/Spessartine/MnO2/Coltan |
| beryllium / beryllium2 | 5–30 | 15+15 | 3 | 16 | …/**Emerald**/Th и бериллы |
| titanium | 10–40 | 40 (2,4%) | 3 | 16 | TiO2/TiO2/Zircon/Ilmenite |
| nickel | 10–40 | 40 (2,4%) | 3 | 16 | Garnierite/Ni/Cobaltite/Pentlandite |
| redstone | 10–40 | 60 (3,7%) | 3 | 24 | Redstone/Redstone/Ruby/Cinnabar |
| tetrahedrite | 70–120 | 150 (9,2%) | 4 | 24 | Tetrahedrite/Tetrahedrite/**Cu**/Stibnite |
| iron | 10–40 | 120 (7,3%) | 4 | 24 | BrownLimonite/YellowLimonite/**Fe2O3**/Malachite |
| copper | 10–30 | 80 (4,9%) | 4 | 24 | Chalcopyrite/Fe2O3/Pyrite/**Cu** |

Неочевидности: жила всегда коктейль 4 руд; целевая руда часто только в Spread (Au) или только в Between (Diamond, Emerald, Lapis, Ag, Cu-тетраэдирит); чистой Fe-руды нет (лимониты+гематит); оловянной жилы Sn нет (cassiterite-жила). Не-Overworld Large (Mars/Moon/End/Planets): adamantium, naquadah, trinium и др. + 10 custom-слотов (дефолт выкл).

## 2. Мелкие руды (`WorldgenOresSmall`) — 76 записей

На чанк: `j = max(1, amount/2 + rand(1+amount)/2)` одиночных блоков в случайных (x,z), Y равновероятно в диапазоне (среднее: amount 4→2,8; 16→11,8; 36→26,8). Не кластеры — присыпка по чанку; блок выбирается по host-породе.

Ключевые Overworld:

| Руда | Y | Amount (ср/анк) | Материал |
|---|---|---|---|
| copper / chalcopyrite / tin / cassiterite | 60–120 | 16 (11,8) | Cu / Chalcopyrite / Sn / Cassiterite |
| hematite (железо) | 40–80 | 24 (17,8) | Fe2O3 |
| coal | 40–100 | 36 (26,8) | Coal |
| lead / galena | 40–80 | 16 | Pb / Galena |
| malachite / zinc | 40–70 | 8 / 4 | Malachite / Zn |
| sphalerite | 30–60 | 12 | Sphalerite |
| silver / gold / pyrite | 20–40 | 4 (2,8) | Ag / Au / Pyrite |
| lapis | 20–40 | 8 | Lapis |
| redstone | 5–20 | 16 | Redstone |
| diamond / graphite | 5–10 | 2 (1,3) | Diamond / Graphite |
| sulfur | 5–15 | 8 | S |
| amber | 5–70 | 1 | Amber |
| следовые (craponite и др.) | 1–250 | 1–2 | прочее |

## 3. Bedrock-жилы (`WorldgenOresBedrock`) — у пола мира

32 Overworld-записи, суммарно **≈0,0049/анк ≈ 1 жила на ~204 чанка**. «Below bedrock» нет (мир обрезан y=0). Механика: центр чанка на y=0 должен быть bedrock/oreBedrock, иначе отказ. y=0: область 5..10×5..10 — 1/6 `oreBedrock`, 2/6 small, +1 гарантированный oreBedrock (предмет Bedrock Drill). y=1..6: конус-линза над полом, ширины слоёв **7,12,14,16,12,7** (≈838 клеток): 1/6 normal, 2/6 small. Усики вверх: 5–7 блужданий от y=7 до воды (~63), small с шансом 2/3.

Частоты (1/N на чанк): Diamond 128000 · вольфрамовая группа ×7 по 96000 · Uraninite/Pitchblende 60000 · Gold ×2 по 32000 · Cooperite/Cu/Monazite 16000 · Powellite 14000 · Bastnasite/Arsenopyrite 8000 · Redstone 7000 · V2O5/Galena 6000 · Coal/Graphite 5000 · Stibnite/Hematite 4000 · группа по 3000 · Bauxite/Cassiterite/Chalcopyrite 2000.

## 4. Режим каменных слоёв и прочее

`StoneLayer`: порода в точке — 3D cellular-noise (seed мира; x/z 0,009 ≈ ячейка ~111 блоков, y 0,075 ≈ 13 блоков); внутри однородной области — руды породы, на контакте — таблица пар top/bottom (~22 пары). Шансы на блок (знаменатель 648648000): 0,78% … 16,7%. Примеры: Komatiite → Redstone 12,5% Y0–30; Kimberlite → Diamond 2,08% Y0–12; Basalt → MnO2/Chromite по 12,5%; Marble → Cassiterite 6,25%; GraniteBlack → Ir 1,56% Y0–8; на стыке слоёв с шансом 1/100 — случайная small-gem руда. Эффективную мировую плотность из jar не восстановить (**NOT FULLY RECONSTRUCTED**) — механизм ясен. Deepslate при y<24 заменяет слои с `mNoDeep`.

`WorldgenBlob` в этом jar для Overworld — только Twilight-руды (35 записей); vanilla-жилы GT не переопределяет. `WorldgenColtan` (`ore.special.coltan`): **одна точка на мир**, гаусс σ=1500 от `seed+5`, радиус 480 small + 64 normal, в центре форсится bedrock-жила — паттерн «единственное месторождение мира».

## 5. Детерминизм GT (главный переносимый принцип)

`WD.random(world, chunkX, chunkZ)`: `r = Random(seed ^ dimId)` → прогрев 50×`nextInt(0xFFFFFF)` → `Random(seed ^ (r.nextLong()>>3)*chunkX + (r.nextLong()>>3)*chunkZ)` → прогрев 50×. Тип Large-жилы и её Y — чистый потенциал origin-чанка (функция `(seed, dim, originX, originZ)`). А вот форма жилы в GT — нет: края и плотность из последовательного RNG целевого чанка, перевыброс на каждый чанк/колонку; детерминизм держится на фиксированном порядке генераторов, хрупок к вставке генератора.

**Наш перевод — чище GT**: всё — чистые хэши: `hash(worldSeed, defIdHash, originCellX/Z)` → {есть жила, baseY, rect}; `hash(..., x, y, z, layerRole)` → плотность/слой. Жила материализуется при копке без хранения и одинаково у всех пиров, не зависит от порядка загрузки (см. `05_*` §3).

## 6. Таблица v1 для Project C (принята в `05_*` §2.3)

Пересчёт Y от пола: `localY = 2 + gtY × 36/128` (playable 2..37 при объёме 40 и рамке 2). Origin-ячейка 16 м, шаг eligible 32 м, плита 3 слоя + Spread. Независимые роллы `hash(worldSeed, defId, originCell) < pOrigin`, defId — строка.

| defId | GT-оригинал | localY | pOrigin | Профиль плиты | Дроп (существующий item) |
|---|---|---|---|---|---|
| `iron` | large.iron 10–40 w120 | 5–13 (+spread до 20) | 0,14 | Limonite/**Hematite**/Limonite, присыпка медь | OreIron |
| `copper` | large.copper 10–30 + tetrahedrite | 5–10 и 22–33 | 0,13 | Chalcopyrite/Pyrite/Fe2O3, присыпка Cu | OreCopper |
| `tin_cassiterite` | large.cassiterite 40–90 w170 | 13–26 | 0,11 | Stannite/Kesterite/Stannite, присыпка касситерит | OreTin |
| `coal_carbon` | large.coal/lignite | 16–33 | 0,15 | Coal/Lignite/Coal | BlockRawCarbon |
| `bauxite_al` | large.bauxite 50–90 | 16–26 | 0,12 | Bauxite×3 | OreAluminium |
| `galena_lead_silver` | large.galena 30–60 | 10–18 | 0,10 | Galena/**Ag**/Galena | OreLead (+OreAg) |
| `gold` | large.gold w5 + small Au | 7–10 | 0,04 | Pyrite/Chalcopyrite/Pyrite, присыпка Au | OreAu |
| `tungsten` | large.tungstate 20–50 | 7–15 | 0,10 | Scheelite/Russellite/Scheelite | OreW |
| `antigrav` | ProjectC-only (роль Between), Coltan-паттерн: 1 гарантированная жила на мир | 2–6 | guaranteed | Тёмная/**AntigravOre**/тёмная | Raw Antigrav |
| `lapis_quartz_silicon` | large.lapis/quartz | 8–24 | 0,06 | Lapis, кварц-подтип | OreSilicon (кварц) |
| `diamond_graphite` | large.diamond (Between=Diamond) | 3–8 | 0,04 | Graphite/**Diamond**/Graphite | **item нет → enabled:false** |
| `redstone` | large.redstone | 5–13 | 0,06 | Redstone×2+Pyrite | **item нет → enabled:false** |
| `platinum_group` | large.platinum + bedrock | 13–16 | 0,025 | Cooperite/Pd/Sperrylite, присыпка Ir | **item нет → enabled:false** |

Small v1 (на 16×16-ячейку): Hematite y10–28 ×6; Cu/Sn y18–33 ×5; Coal y14–34 ×8; Au y6–14 ×1–2; Pb/Galena y12–24 ×5; Graphite у пола. Bedrock-карман: 1/50 ячейку обычные, 1/250 редкие; конус GT дословно; усики до y≈20.

Будущее без кода: новые def одной строкой (старые сиды не трогаются за счёт defId-хэша + замороженного `tableVersion`); Diamond/Redstone/Platinum включаются с появлением предметов; индикатор-камни над жилой; StoneLayer-режим целиком; Coltan-паттерн единственной антиграв-жилы.

## 7. Честные пробелы

- `stonelayers.Enabled` в паке GTNH: NOT FOUND.
- Точное число блоков Large-жилы: только оценка ~10³.
- Эффективные плотности StoneLayer-руд: NOT FULLY RECONSTRUCTED.
- В Project C ore-item'ов Diamond/Emerald/Lapis/Redstone/Platinum/OreNickel/OreZinc/OreManganese не найдено (есть Ore Fe/Cu/Sn/Au/Ag/Pb/Al/W/Cr/Si/C, Crystals, слитки).
