# T-CITYPROP01 — городской проп-пак (100 пропсов, Blender → Unity, M_PC + мердж + LOD1)

Дата: 2026-12-10. Образцы оптимизации: `docs/dev/steamworks/T-STEAM52.md` (T-STEAM52),
`docs/dev/T-STLOD01.md` (T-STLOD01) — LOD0 на процедурных `M_PC_*`, LOD1 одним
мешем в вершинных цветах под `ProjectC/PrimumHlod` (`PrimumHlodBaker.Classify`),
LODGroup `screenRelativeTransitionHeight = 0.07`, уроки плейтестов: кап
metallic ≤ 0.25 / smoothness ≤ 0.35 в LOD1, альфа вершины = класс эмиссии,
ламповые сабмеши (cls 255) в LOD1 выбрасываются, тени/SSAO в LOD1 не глушатся.

## Задача

`Assets/_Project/Prefabs/City/props/` (пуст) — создать подкаталоги с рядом
пропсов, ~100 разных. Моделинг — через Blender MCP; `.blend` проекту не нужен
(источник правды — генератор `docs/dev/cityprops/cityprop_kit.py`, как
`sw_kit.py` у Steamworks). Сразу по принятому пайплайну оптимизации:
материалы — только процедурные графы `M_PC_*`; мердж по материалу в LOD0;
LOD1 одним мешем + LODGroup (по образцу `StationLodBaker.BuildOnRoot` /
`SteamworksLodBaker`); коллайдеры — только Box (урок T-STEAM52/53), без
MeshCollider; слой `PRIMUM` (8) на префабе.

## Каталог (10 категорий × 10)

`StreetFurniture`: BENCH_WOOD_A/B, BENCH_STONE_A, BOLLARD_STEEL_A,
BOLLARD_BRONZE_A, TRASH_BIN_STEEL_A, PLANTER_CONCRETE_A, PLANTER_WOOD_A,
BIKE_RACK_A, FOUNTAIN_DRINKING_A.
`Containers`: CRATE_WOOD_A/B, CRATE_STACK_A, BARREL_STEEL_A, BARREL_WOOD_A,
BARREL_RUST_A, JERRYCAN_A, CHEST_METAL_A, SACK_PILE_A, BOTTLE_GAS_A.
`Market`: STALL_COUNTER_A, STALL_CANOPY_A, TABLE_MARKET_A, BASKET_A,
SCALE_STALL_A, AWNING_WALL_A, SIGN_BOARD_AFRAME, CART_HAND_A,
CRATE_PRODUCE_A, UMBRELLA_MARKET_A.
`Garden`: FENCE_WOOD_A, FENCE_IRON_A, GATE_WOOD_A, TRELLIS_A,
BENCH_GARDEN_IRON_A, BIRD_BATH_A, FLOWER_POT_A, WATERING_CAN_A,
TOOL_BOX_A, LANTERN_GARDEN_A.
`InfraPipes`: PIPE_VALVE_A, PIPE_ELBOW_A, PIPE_STACK_A, MANHOLE_A,
DRAIN_GRATE_A, FIRE_HYDRANT_A, PUMP_MANUAL_A, TANK_SMALL_A, METER_BOX_A,
CABLE_SPOOL_A.
`Signs`: SIGN_POST_A, SIGN_POST_DUAL_A, SIGN_HANGING_A, PLAQUE_LECTERN_A,
MILE_MARKER_A, DIRECTION_POST_A, NOTICE_BOARD_A, STREET_NAME_A,
WARNING_SIGN_A, CLOCK_POST_A.
`Barriers`: BARRIER_CHAIN_A, BARRIER_ROPE_A, BARRIER_WOOD_A, CONE_TRAFFIC_A,
CONE_STACK_A, SAWBUCK_BARRIER_A, METAL_GATE_A, KERB_STONE_A, RAMP_PLATE_A,
CHAIN_POSTS_BRONZE_A.
`DepotWorkshop`: WORKBENCH_A, TOOL_CABINET_A, STEP_LADDER_WOOD_A,
STEP_LADDER_STEEL_A, SCAFFOLD_SMALL_A, ANVIL_STUMP_A, GRINDSTONE_A,
BELLOWS_A, HOIST_TRIPOD_A, WELDING_SCREEN_A.
`UrbanTech`: VENT_SHAFT_A, SPEAKER_POST_A, TELEGRAPH_POLE_A,
TRANSFORMER_BOX_A, CHARGING_POST_A, AIR_PUMP_A, MAILBOX_A,
NEWSPAPER_STAND_A, ICEBOX_STREET_A, WATER_TROUGH_A.
`LoadsClutter`: PALLET_WOOD_A, PALLET_LOAD_A, TIRE_STACK_A, PIPE_LOAD_A,
TIMBER_STACK_A, COAL_PILE_A, SAND_PILE_A, WHEELBARROW_A, BUCKET_STEEL_A,
SHOVEL_CRATE_A.

Префиксы: префабы `PM_PROP_<NAME>.prefab` (по образцу `PM_LIGHT_*`/`PM_DOOR_*`),
меши — `props/Meshes/<CAT>/<имя>_<M_PC-имя>.asset` (LOD0 по материалам) и
`..._<имя>_LOD1.asset`. Префабы и FBX в git — Lore (`.gitignore *.prefab/*.fbx`),
в git уходят: меши `.asset`, билдеры, генератор и этот документ — как у
Steamworks/Stations (T-STEAM52/T-STLOD01).

## Пайплайн

1. **Blender** (`cityprop_kit.py` через MCP): каждый проп — коллекция
   `CITY_PROPS/<CAT>/<PROP>`, детали `<PROP>_<part>`, слоты материалов названы
   ровно именами `M_PC_*` ассетов Unity. Экспорт FBX в
   `props/_src/<CAT>/` (ось −Z/Y, объекты сеткой 10×10 для аудита).
   `.blend` не сохраняем.
2. **Unity** (`Assets/_Project/Editor/CityProps/CityPropsPrefabBuilder.cs`):
   читает FBX (`PrefabUtility.LoadPrefabContents`), группирует рендереры по
   имени материала слота → ассет `M_PC_*` по явному реестру путей; мердж
   геометрии каждого материала в один меш-ассет (мировые матрицы детей учтены,
   как у дверей `*_merged.asset`); префаб = корень + `Model`
   (1 MeshRenderer, сабмеши = материалы LOD0, сортировка по имени материала)
   + `COL` (1 BoxCollider по габариту LOD0) + слой PRIMUM; нормализация:
   центр XZ в 0, низ в y=0.
3. **LOD1** (`CityPropsLodBaker` в том же билдере, по образцу
   `StationLodBaker`): пекёт из LOD0-рендереров один меш в вершинных цветах
   (`PrimumHlodBaker.Classify`, капы metallic/smoothness, альфа = класс,
   лампы выбрасываются), материал `PROP_HLOD_L1`
   (`Assets/_Project/Generated/CityProps/PROP_HLOD_L1.mat`, шейдер
   `ProjectC/PrimumHlod`), узел `LOD1`, `LODGroup` на корне
   (0.07 / 0, без кроссфейда — как у станций; cull-уровня нет: пропы —
   ориентиры улицы, не дома, цена 1 DC).
4. **Verify**: меню `ProjectC/CityProps/2. Verify` — у каждого префаба:
   LODGroup из 2 уровней, LOD0 сабмешей = числу материалов (все `M_PC_*`),
   LOD1 1 сабмеш/1 материал `PROP_HLOD_L1` непуст и легче LOD0, ровно 1
   BoxCollider и 0 MeshCollider, слой PRIMUM везде, габариты sane.

Меню: `ProjectC/CityProps/1. Build All From FBX`, `2. Verify (All)`,
`3. Rebake LOD1 (All)` (перепечь LOD1 без пересборки из FBX).

## Итог (2026-12-10, сделано агентом)

- Blender (MCP, `cityprop_kit.py`): 100 пропов, 866 деталей, 35 748 тр.,
  вырожденных мешей 0; экспорт FBX в `props/_src/<CAT>/` (`.blend` не сохранялся).
  Визуальный аудит сетки в Blender — формы читаются, «прошиваний» нет.
- Unity (`CityPropsPrefabBuilder`, батчи по 10–15 из-за таймаутов MCP;
  повторные запуски импорт не переделывают): **100/100 префабов**,
  `Verify (All)` — «100/100, проблем нет».
- Цифры: LOD0 — 333 рендерера/сабмеша (мердж 866 деталей по 32 материалам
  `M_PC_*`), 35 748 тр.; LOD1 — 100 мешей одним сабмешем, 35 736 тр.
  (минус 12 тр. — ламповый сабмеш `M_PC_Lantern` выброшен по уроку T-STEAM52);
  коллайдеров: 100 Box / 0 Mesh; нормализация низа: minY = 0 у всех 100.
  Самый тяжёлый проп — кабельная катушка (1 640 тр.).
- Меши: 433 ассета в `props/Meshes/<CAT>/` (333 LOD0 + 100 LOD1); префабы и FBX —
  Lore (gitignore), в git уходят меши/билдер/генератор/доки.

Проверка пользователем: Compile (консоль — только старые варнинги),
`ProjectC/CityProps/2. Verify (All)` — 100/100; открыть 2–3 префаба в Prefab
Stage (слои PRIMUM, LODGroup, материалы `M_PC_*`); расставить в сцене и проверить
переход LOD на дистанции и F8/F9 (пропы координат не кэшируют).

## Что не делаем

- Не ставим пропы в сцену и не трогаем `WorldScene_0_0` (расстановка — отдельной
  задачей; префабы под корнями сцен поедут с FO-ребейзом бесплатно, координат
  в скриптах нет).
- Play Mode не запускаем (правило проекта) — проверка пользователем: compile,
  Verify-меню, ручной осмотр пропов в сцене/Prefab Stage, F8/F9 после расстановки.
