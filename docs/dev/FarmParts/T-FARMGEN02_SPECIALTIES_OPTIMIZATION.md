# T-FARMGEN02 — Farm Generator: специальности, новые постройки, оптимизация

Статус: дизайн-нота по итогам 6 параллельных аудитов (FarmGenerator / Farm_parts / эталон M_PC* / маркет+NPC / пул специальностей / Blender-разведка). Код до апрува решений §5 не пишется.

## 1. Факты аудита (все с file:line в отчётах)

- Enum единственный: `FarmMarketTheme` (`Editor/FarmGenerator/FarmGenerator.cs:29-38`): Timber=0, Food=1, Metal=2, Chemistry=3, Antigrav=4, Textile=5, Technical=6. Нигде не сериализуется (только память окна генератора) — удаление членов безопасно при сохранении чисел оставшихся, `[FormerlySerializedAs]` не нужен.
- **Геометрической разницы по темам нет**: тема влияет только на `MarketConfig` (товары). Все темы: дома 1F/2F, `WAREHOUSE_2F`/`PRODUCTION` 50/50 rng (`:994`), одинаковые платформы/мосты/пады/пропсы. `RequiredParts` — 17 имён (`:432-454`).
- Проходы: `Opening`-rects + `CutRailings` (вырезает перила) + `VerifyPassages` + резервы от пропсов — сильная часть. Остаточные риски: дома не проверяются против Opening; хаб R9 проверяется квадратом; пропсы yaw90 без свапа экстентов.
- Сгенерированный префаб `FARM_GEN_Primium_farm_gen_01.prefab` — сирота (ссылок из сцен нет), меши `cut2_*` (40) не чистятся.
- Ассеты: `MarketConfig` заполняется полностью, `DockStation.voiceLines=null`. Визуал RepairManager — builtin-капсула placeholder (`:1121-1134`). Настройки окна не персистятся.

## 2. Farm_parts: состояние и дефекты оптимизации

18 префабов, 162 MeshFilter=MeshRenderer=MeshCollider (каждый меш — 1 раз, шаринга нет), 44 444 tris на набор, материалы — 14 общих ассетов (в т.ч. 2 клона `M_FRMPT_*` на Steel_v2), 0 Standard, двери оформлены правильно (Pivot + триггер-зона, слой 10).

Дефекты против цели:
- **LODGroup 0/18** — билдер LOD не генерирует вообще.
- **162 точных MeshCollider** (non-convex, на визуальных мешах, включая створки и перила) против целевых минимальных Box: стена=1, стена с дверью=3 (лево/право/перемычка), крыша=1, пол=1, лестница=1 наклонный. Коллайдер одного Body-меша покрывает разнесённые детали здания.
- Нет семантической сегментации стена/крыша/пол: слияние по материалу ещё в Blender (`docs/dev/FarmParts/build_farm_parts.py`, `Kit.finish`). Координаты всех боксов уже есть в генераторе → Box-прокси генерировать там же (new `ColliderSpec` в `FarmPartsPrefabBuilder`), не выводить из FBX.
- Все рендереры кастят тени (в т.ч. стекло/фонари); static-флагов нет сознательно (Floating Origin).

Эталон (город): `SteamworksPrefabBuilder` + `SteamworksLodBaker` + `SteamworksColliderBuilder` (`Editor/Steamworks/`), пропы — `CityPropsPrefabBuilder`. Паттерн здания: `Model` (1 слитый меш/материал) + `COL` (боксы) + двери отдельным префабом (слой 10) + `LOD1`. LOD здания: `0.07 → LOD1(vertex-color, интерьер вырезан) 0.014 → cull 0`; пропа: `0.07 → LOD1 0`, 1 бокс. Материалы `M_PC_<Family>[_<Color>]` по палитре `Assets/_Project/Materials/`, verify 0 `URP/Lit`. Импорт FBX нового контента: `materialImportMode=2`, scale 1, без коллайдеров.

## 3. Маркет и NPC: что есть, что placeholder

- Ларёк не создаётся вообще; на хабе только NPC. Маркет-NPC = `Npc_peacfull_market_zone` — модель HumanM есть, но это **боевой гоблин** (Animator Goblin, `Npc_Goblin.asset`, боевой `NpcBrain`, нет `NpcController`).
- Жителей генератор не спавнит. Готовая система: `PrimumFarmCrowdConfig` (шаблон + 5 фермерских моделей `Generated_Models_Rigged_NPC/05_Residents_EarlyOct/` + контроллеры Idle/Walk + 76 определений) — директор заякорен только на 5 ручных ферм.
- Деревьев/урожая/света/вывесок нет (единственное дерево — legacy `Assets/Tree.prefab`).
- Готовые кандидаты без нового Blender: ларёк — `City/props/Market/PM_PROP_STALL_COUNTER_A` + `STALL_CANOPY_A` (⚠️ COL навеса — сплошной бокс) + весы/ящики; торговец — свап модели на `MaleFarmerResident_Rigged_NPC_Humanoid.fbx` + снимание боевой логики по паттерну `SwapModel` (`Tools/MerchantPrimumn80/Generator.cs:970-997`), либо канонический `[Mira]` префаб; жители — клон CrowdConfig + директор на корень фермы; свет — `City/Lights/` (7 префабов); пропсы — ~70 готовых `City/props/*`.

## 4. Пул специальностей (предложение game-designer)

Фильтр «маленькая ферма»: сырьё растёт на платформе ≤24×16; переработка ручная (1–3 чел.); продукт — ящик для баржи; силуэт читается с 200–300 м.

Итог — **9 тем**: Timber, Orchard (плодовый сад/дендрарий внутри купола Ø9), Crops (бывш. Food), Livestock, Apiary, Fiber (бывш. Textile), Artisan (пекарня+сыроварня слиты), Carpentry, Herbal (цветы+травы слиты). Убрать: **Metal, Chemistry, Antigrav** (требуют шахт/плавки/реакторов) + предложение убрать **Technical** (городская торговля, не ферма). Предметы из экономики не удаляются. Существующие MarketConfig-ассеты не удалять — переобучить sell-списки.

Комбинирование: 1 первичная тема + ≤1 переработка (Artisan/Carpentry) + Apiary бонусом на Annex + склад-миксин везде. Две конкурирующие первичные темы запрещены.

Блокер экономики: для мёда/сыра/яиц/джема и др. нет boxed `TradeItemDefinition` — тема с 0 sell-товаров падает в `problems` (`FarmGeneratorAssets.cs:58-62`). Нужны новые def (отдельная задача economy).

### Blender: приоритет постройки (в стиле ферм 0-2/0-3: плоские `MF_*` Principled → ремап в `M_PC_*`, без `.blend` в репозиторий — FBX в `Art/Models/FarmParts/`)

- **P0 (общий кит):** оболочка мастерской 8×6 (Bakery/Dairy/Weaving/Drying/Joinery — различие интерьером), теплица 12×8, киоск 5×3 (навес+прилавок; тема — одеждой прилавка), забор загона (сегмент 4 м), грядка 2×6, 3 дерева (сосна/дуб/плодовая).
- **P1 (сигнатуры):** SawmillShed 12×8 (Timber), OrchardDome Ø9 (Orchard), Barn 12×8 + Coop 6×4 (Livestock), ApiaryShed 6×4 + Hive (Apiary), WeavingLooms/FlaxRack (Fiber), BakeryOven/DairyColdBoxes/Smoker (Artisan), JoineryBenches/CooperageCanopy+BarrelRow (Carpentry), DryingHerbs/FlowerBed (Herbal).
- **P2:** животные (моделей/AI в проекте нет), стадии роста, ветряк/водокачка.

Blender-контекст: живой Blender 5.3.1 пуст, источники — Yandex Disk `models\primumfarm_0_2\…` (TIMBER-эталон), `0_3` (RICE), `0_4`; экспорт headless по рецепту `115_CITY_FBX_EXPORT.md` (scale 1, `FBX_SCALE_NONE`, `-Z/Y`), коллекции по `.opencode/rules/blender-mcp.md`.

## 5. Решения пользователя (апрувнут 2026-12-12)

1. ✅ Пул 9 тем, **Technical убирается** вместе с Metal/Chemistry/Antigrav.
2. ✅ Животные — позже отдельным тикетом; загоны строятся без животных.
3. ✅ Маркет-NPC: модель/пул из `Assets/Generated_Models_Rigged_NPC/05_Residents_EarlyOct/` — правильные фермерские модели, отличающиеся между собой (пул, не одна кукла).
4. ✅ Порядок: **сначала весь Blender (P0+P1)**, затем импорт/префабы/оптимизация/генератор/маркет.

## 6. План генератора после апрува

- `ThemeBuildings[theme] = (main, secondary, annex, stallDressing, outdoor)` рядом с `ThemeItems`; тему прокинуть в `Plan/BuildBuildings/BuildProps` (сейчас `:994` rng 50/50).
- Новые префабы: `PartSpec` в `FarmPartsPrefabBuilder.Parts` + имя в `RequiredParts` (валидация подхватит).
- Дома: проверка против `Openings` в `PlantHouses`; хаб: круговой `RectInDeck` для аэра; пропсы yaw90: свап экстентов.
- Маркет: стойка+навес+весы+вывеска в зарезервированную зону хаба по теме; NPC — стационарный фермер-торговец; жители — CrowdDirector на корень; свет — 2–3 лампы на хаб/у домов.
- Оптимизация существующих: LODGroup по эталону Steamworks/CityProps (LOD1-бейкер — переиспользовать `SteamworksLodBaker`-логику обобщённо или новый `FarmPartsLodBaker`), Box-коллайдеры с семантикой из `build_farm_parts.py ColliderSpec`, тени стекла/фонарей off.

## 7. Blender-этап (выполнен, верифицирован главным агентом)

Скрипт `docs/dev/FarmParts/build_farm_parts_v2.py` (Kit v1 + cone/quad_panel/prism_x), запуск в живом Blender 5.3.1 через MCP. Экспорт в `Assets/_Project/Art/Models/FarmParts/` (папка gitignored, как старый кит — FBX на диске, скрипт в репо): **29 новых FBX** (47 всего с существующими 18, старые не перезаписаны): здания WORKSHOP_8X6, GREENHOUSE_12X8, SAWMILL_12X8, ORCHARD_DOME Ø9, BARN_12X8, COOP_6X4, APIARY_SHED_6X4, COOPERAGE_8X6 + пропы FENCE_4M, GATE_4M, CROPBED_2X6, FLOWERBED_2X6, TREE_PINE/OAK/FRUIT, HIVE, LOGPILE, HAYBALE, SAWMILL_FRAME, LOOM, BAKERY_OVEN, DAIRY_BOXES, WORKBENCH, DRYING_RACK, HONEY_CRATE, WOOL_BALE, FRUIT_CRATE, TROUGH, SMOKER. Tris: здания 204–2344, пропы 36–588. Материалы: 17 слотов (14 старых + Foliage/Bark/Fabric_Canvas/Cream/Bordeaux; не использованы Ochre-вариант и Lantern_Green). Скриншоты Workshop/Greenhouse/Dome/Barn — ОК. Семантические боксы: `farm_parts_v2_colliders.json` (8 зданий: Workshop 19 боксов/1 дверь, Greenhouse 9/1, Sawmill 10/0, Dome 14/1, Barn 23/2, Coop 9/1, Apiary 10/0, Cooperage 8/0). Отклонения: свесы крыш шире footprint на 0.5–0.9 м (стены/полы ровно по ТЗ), окно Coop — накладная панель, пильный диск сквозь стол (слот).

## 8. Дизайн Unity-фазы (готово, см. отчёт T-FARMGEN02_UNITY_OPTIMIZATION_DESIGN)

- Новый `Editor/FarmParts/FarmPartsOptimizer.cs`: таблицы ColliderSpec в Unity-координатах (`Unity=(-Bx,Bz,-By)`), узел COL (+COL_ROOF с NavMeshModifier, COL_STAIRS), по Box на пивот створки, LOD по эталону Steamworks (`Classify`, капы 64/89, дроп ламп) — здания `0.07/0.014/cull`, платформы/мосты/пропы `0.07/LOD1`; LOD1-ассеты `Generated/FarmParts/LOD/<part>_LOD1.asset`, материал `FRM_HLOD_L1.mat`.
- Интеграция в `FarmPartsPrefabBuilder.BuildPrefab`: `FlipHouseStair → BuildDoor×n → ApplyColliders → BakeLOD → Save`; `AddMeshColliders` удалить, валидатор заменить (MeshCollider==0 обязателен). Таблицы для 1F (13 боксов), 2F (18), Warehouse (31 ступенями — марш 47.4° > slopeLimit 45, наклонный нельзя), Production (11), платформ/мостов/пада/пропов — в дизайне.
- Компаньон в FarmGenerator: `AddRailingColliders` (перила/забор после снятия меш-коллайдеров) + `CutMeshVersion="cut3"`.

## 9. Дизайн маркета/NPC и экономики (готово)

- Торговец: билдер `Editor/Npc/PrimumFarmMerchantBuilder.cs`, пул 4 взрослых фермерских моделей, выбор по `seed*2654435761 % pool`, без боя/агента/`NpcController` (E открывает рынок). Толпа жителей — фаза 2 (фиксы id в `PrimumNpcCrowdDirector` + BuildCrowd в генераторе).
- Экономика: 23 новых boxed-def через существующий `ResourcesCsvImporter` (delta-CSV, НЕ канонический импорт целиком), цены-якоря в дизайне; исключить из скупки фермами `gt_*`, `skol_*`, `mesium_canister_v01`.

## 11. Прогресс Unity-этапов (2026-12-12)

- ✅ **Префабы**: `FarmPartsOptimizer.cs` + интеграция в `FarmPartsPrefabBuilder` (47 PartSpec, +5 материалов). Собрано 47/47, валидатор `[ok]`, MeshCollider=0, LODGroup 47/47, BoxCollider 266. Дизайн: `T-FARMGEN02_UNITY_OPTIMIZATION_DESIGN.md`.
- ✅ **Экономика**: 23 boxed импортированы (DB 120→143, exchange 117→140, канонический CSV +57 строк, delta: `farm_boxed_delta.csv`). ⚠️ Новые ассеты в gitignored `Trade/Data/Items/` — коммит через `git add -f`.
- ⏸ **Торговцы**: билдер `Editor/Npc/PrimumFarmMerchantBuilder.cs` написан (validate_script 0/0), префабы НЕ построены — блокер: компиляция красная в чужих Trade-файлах T-MCN02 (`ContractWorld.cs` CS0104 Object/Random ×5). Решение пользователя: ждать T-MCN02. Resume: меню `Tools/Project C/NPC/Primum Farm Merchant/Build Prefabs` → 4 префаба в `Prefabs/NPC/PrimumCrowd/FarmMerchant/`.
- ⏳ **FarmGenerator-финал** (после торговцев): enum 9 тем (Timber/Crops/Orchard/Livestock/Apiary/Fiber/Artisan/Carpentry/Herbal; удалить Metal/Chemistry/Antigrav/Technical, числа не перенумеровывать), ThemeItems по §3 экономики (23 новых id уже есть), ThemeBuildings (главное/вторичное/annex/киоск/наружные пропы по темам на новые PM_FRM_*), ларёк PM_PROP_STALL_COUNTER/CANOPY + весы/ящики на хаб, торговец из пула по `seed*2654435761%pool`, толпа: фиксы id в `PrimumNpcCrowdDirector` (hitTargetId/crowdId от zoneId) + BuildCrowd (target=Clamp(4+2*houses,8,24)), `AddRailingColliders` + `CutMeshVersion="cut3"`, фикс «дома vs Openings» в PlantHouses, тестовая генерация (seed, тема) + аудит 0 problems. Коммит — только после чистой компиляции и проверки пользователя.

## 10. Исполнение Unity-фазы (2026-12-12, выполнено)

- Дизайн сохранён: `docs/dev/FarmParts/T-FARMGEN02_UNITY_OPTIMIZATION_DESIGN.md`.
- Новый `Assets/_Project/Editor/FarmParts/FarmPartsOptimizer.cs`: таблицы ColliderSpec (старые части по дизайну §4; 8 новых зданий конвертированы из `farm_parts_v2_colliders.json` по формуле `Unity=(-Bx,Bz,-By)`, rot: rx→X+, ry→Z+, rz→Y−; 21 новый проп — 1 бокс по измеренному в Unity AABB FBX), LOD-бейк клоном Steamworks (`Classify`, капы 64/89, дроп cls255, interior-центроид в осях корня, `FRM_HLOD_L1`), меню 3/4.
- `FarmPartsPrefabBuilder`: `AddMeshColliders` удалён; порядок Flip→Doors→ApplyColliders→BakeLOD→Save; `Parts` 18→47 (Workshop/GH/Dome/Coop — пространственный подбор створки по шарниру `FindLeavesNear`, Barn — 2 распашные на большие ворота (Right/Left) + персонал; Sawmill/Apiary/Cooperage без дверей); `BuildMaterialMap` += Foliage/Bark/Fabric_Canvas/Cream/Bordeaux (все .mat найдены); валидатор заменён (MeshCollider==0 + сверка с таблицей + точки проёмов + LOD).
- Прогоны: меню 1 — **47/47 собрано**; меню 2 — **47 [ok], проблем 0**; меню 4 — **47/47**. По YAML: MeshCollider 0/47, LODGroup 47/47, BoxCollider-строк 266 (=237 COL по таблицам + 14 триггеров + 15 leaf), LOD-ассетов 47 в `Generated/FarmParts/LOD/`. Спот-чек Workshop/Dome/Barn: пороги 0.07/0.014/0, fade None, материалы только M_PC_*/M_FRMPT_* (+FRM_HLOD_L1 на LOD1), пивоты на местах шарниров.
- Отклонения от дизайна: (1) купол без interior-выреза (квадратный бокс резал бы диагонали кольца); (2) створки новых зданий — пространственно по шарниру, а не по префиксу (у Barn все DoorLeaf_* одинаковые); (3) скрипты созданы write/edit-инструментами + refresh компиляции (create_script не использовался из-за размера таблиц).
- Осталось: FarmGenerator-компаньон (`AddRailingColliders`, `CutMeshVersion=cut3`) — следующий этап; ручная проверка пользователем (подъём на антресоль склада, сеновал Barn, выходы с мостов, клиппинг головы о плиту антресоли склада — дефект Blender-кита); деревья — полный AABB-бокс (крона блокирует проход под ней).

## 12. FarmGenerator-финал T-FARMGEN02 (2026-12-12, выполнено)

Код: `Editor/FarmGenerator/FarmGenerator.cs`, `FarmGeneratorAssets.cs`, `Scripts/World/Npc/Primum/PrimumNpcCrowdDirector.cs`. Коммит главным агентом после проверки пользователя (агент-исполнитель не коммитил).

- **A. Enum/темы**: `FarmMarketTheme` = Timber=0, Crops=1, Fiber=5, Orchard=7, Livestock=8, Apiary=9, Artisan=10, Carpentry=11, Herbal=12 (Metal/Chemistry/Antigrav/Technical удалены, номера не перенумерованы). `randomTheme` — массив из 9 разрешённых. Все ThemeItems-id сверены по `Trade/Data/Items` (DB 143) — пропусков нет, ничего не дропалось.
- **B. Скупка**: `FarmBuyExcluded` = `gt_as/cr/crx/lt/pr/sm/wm` (7) + `resource_skol_5_bronze_box`, `resource_skol_10_silver_box`, `resource_skol_25_gold_silver_box` + `mesium_canister_v01` (11). В buy-списке MarketConfig отсутствуют (проверено ассертом по ассету).
- **C. Здания**: `MainBuilding`/`SecondaryBuilding` по §12 ТЗ, 3-я+ пара — `WAREHOUSE_2F`, annex — пасечный сарай (у Apiary — мастерская). Постановка обобщена (`PlaceBuildingOnDeck`): фасад новых префабов — +Z Unity (дверные зоны билдера), `doorSide=-ShedSide`, clamp по настилу как раньше; аудит bounds префабов подтвердил. Fallback отсутствующего здания — `PM_FRM_PT_PRODUCTION` + problem. Интерьеры — дети корня здания (в сохранённом префабе присутствуют), дворовые пропсы — вдоль краёв двора (центр свободен), ульи 5–8 — второй ярус y+0.95. `RequiredParts` расширен всеми новыми именами.
- **D. Ларёк/торговец/ремонт**: `MarketStall` на хабе у якоря торговца (−3,0,0.8): прилавок в +Z (центр локально z=+1.6), навес над прилавком центрирован — торговец вне его сплошного бокса (1.6 > 1.025+0.35), весы на столешнице, dressing по теме справа. Торговец — пул `PrimumFarmMerchant_*` по `(uint)(seed*2654435761u)%4`, yaw=0 (лицом +Z к прилавку), `MarketZone` как раньше; fallback на старого NPC + problem. Аудит: Animator есть, включённого NavMeshAgent/NpcBrain/NpcAttacker нет. Ремонтник — модель пула idx+1 ребёнком `RepairManager` без его Capsule/Sphere (триггеры родителя на месте), fallback — старая капсула.
- **E. Толпа**: `hitTargetId` в Farm — `Base + (StableHash(zoneId)%90000+1)*100000 + spawned` (бакет +1 против совпадения с городом; `farm_0_0..0_4` дают 50346..50350 — различны, проверено расчётом; тестовые зоны — 30980/61663/82043). `crowdId` в Farm префиксуется `zoneId_`. `SpawnSeed` в Farm XOR-ит хэши всех zoneId директора. `BuildCrowd`: `PRIMUM_FARM_NPC_CROWD` на корень фермы, одна зона namespaceId, target=`Clamp(4+2·houses,8,24)`. Нужны запечённая навмеш и ферма под `WorldRoot_0_0`.
- **F. Перила/дома**: `AddRailingColliders` после `VerifyPassages` — rect-линии из `build_farm_parts.py` (gapF=`min(4.2,L·0.24)`, gapS=`min(3.6,W·0.34)`, забор h2.15 + возвраты 2.2), дуги хаба хордами ≤15° (забор R−0.12 дуга 10–170°, перила R−0.20 дуги 170–215/235–305/325–370° Blender→Unity), куски ≤1.5 м, вычитание AABB проёмов (метод `ReservePassages` +0.4 м). `CutMeshVersion="cut3"`. `PlantHouses`: apron перед дверью пересекает проём (углы в оси проёма) — кандидат отклоняется, счётчик в notes. Пропсы: свап экстентов при yaw 90/270.

Тестовые генерации (houses=4, industrial=2, `randomTheme=false`; префабы в `Prefabs/City/Farms/Generated/`, Primium_farm_gen_01 не тронут):

| Тема | seed | namespace | problems | sell | buy | главное здание | торговец | ремонтник | COL_Railings | толпа |
|---|---|---|---|---|---|---|---|---|---|---|
| Timber | 2001 | test_Timber | 0 | 3 | 129 | PM_FRM_PT_SAWMILL_12X8 (+WORKSHOP, +annex APIARY_SHED) | AsianMaleFarmerResident | FemaleFarmerResidentWarm | 258 боксов / 7 групп | 12 |
| Livestock | 2002 | test_Livestock | 0 | 6 | 126 | PM_FRM_PT_BARN_12X8 (+COOP, +annex APIARY_SHED) | FemaleFarmerResidentWarm | MaleFarmerResident | 254 / 7 | 12 |
| Apiary | 2003 | test_Apiary | 0 | 3 | 129 | PM_FRM_PT_APIARY_SHED_6X4 (+WORKSHOP, +annex WORKSHOP) | MaleFarmerResident | AsianFemaleFarmerResident | 254 / 7 | 12 |

Общие проверки по сохранённым префабам (execute_code + manage_prefabs hierarchy): ларёк (counter/canopy/scale) есть во всех; `PRIMUM_FARM_NPC_CROWD` — director, zoneKind=Farm, 1 зона, farmRoot=корень; интерьеры на месте; MarketConfig: исключённых id в buy нет, total 132 (143 − 11 исключённых). Дома размещено 2/4 во всех тестах (2 кандидата отклонены из-за проёмов в apron — notes, не problems). Двор: Timber логпилы 1/2 на первом дворе и 2/2 на втором, остальное по плану полностью (ульи 8/8 ×2).

Отклонения/заметки: (1) загоны Livestock забором не сегментируются — только корыто/сено (осознанно по ТЗ); (2) dressing ларька Carpentry=LOGPILE, Herbal=DRYING_RACK (в перечне ТЗ не было — выбраны разумные существующие); (3) интерьер annex (honey crate в пасечном сарае / x2 в восковой мастерской) добавлен по смыслу — в ТЗ не расписан; дверь annex смотрит +Z (сторона пада annex); (4) формула hitTargetId — `(hash%90000+1)·100000`, а не `hash%90000·100000` (бакет 0 не должен совпадать с городом); (5) дома 2/4 — apron-пересечение считается по AABB проёма в его осях (консервативно).
