# T-PERF70: аудит выхода из Play Mode и загрузки WorldScene_0_0 — диета объектов и быстрые кодовые меры

**Тикет:** `T-PERF70` · **Дата:** 2026-12-18 · **Статус:** read-only аудит (код/сцена/ассеты не менялись, Unity MCP и Play Mode не использовались)

**Источники:**
- свежий захват `ProfilerCaptures/ProjectC_client_2026-12-18_06-48-23.data` (3,25 ГБ, кадры 0-139 и 1597) и `Logs/Editor.log` (строки 21735-21760, 21782-21789, 23508-23533);
- `Assets/_Project/Scenes/World/WorldScene_0_0.unity` — текущий бинарный файл 28 269 760 байт;
- для структурного разбора — YAML-бэкап `_local_backups/T-PERF65_phase2_2026-12-15/WorldScene_0_0.unity` (130 374 106 байт, 87 332 документа, 8 469 `PrefabInstance`, 311 483 `propertyPath`): это последняя читаемая YAML-версия сцены до T-PERF67 (монстр `PRIMUM_CITY` ещё в сцене) и до T-PERF69 (добавлены только baked-layout ассеты, иерархия не менялась);
- 59 префабов `Assets/_Project/Prefabs/City/Farms/Generated/FARM_GEN_Himalaya_*.prefab` (YAML), 50 префабов `Assets/_Project/Prefabs/Steamworks/**/STW_*.prefab` (YAML), манифесты `Assets/_Project/Generated/StwFill/**/house_numbers.txt`;
- код: `Assets/_Project/Editor/**`, `Assets/_Project/Scripts/**`, `Assets/_Project/Items/**`;
- документы: `T-PERF63_SYNTHESIS.md`, `T-PERF63_SCENE_RENDER.md`, `T-PERF65_PHASE2_PREFLIGHT.md`, `T-PERF68_EXIT_V3.md`, `T-PERF69_CROWD_STREAMING.md`, `ITERATIONS.md`, `docs/world/primum_city/**`, `docs/world/farm_generator/README.md`, `T-HIMALAYA01_EAST_BRANCHES.md`, `T-STWFILL01/02/03`.

> Все числа из бэкапа 15.12 сверены с фактами текущего захвата. Там, где бэкап и текущая сцена расходятся (T-PERF67, DontSave-превью станций, FBX-внутренности), это оговорено отдельно. Все прогнозы времени/объектов ниже помечены **«оценка»**.

---

## TL;DR

1. **Выход и вход в Play упираются в один и тот же восстановленный граф сцены.** Выход: `Deserialize 52,8 с + Integration 12,6 с = 65,4 с`, GC 8,4 с, нетимируемый teardown ≈ 40,7 с (114,5 − 65,4 − 8,4 − 0,03). Вход: восстановление `Temp/__Backupscenes/0.backup` — `67,3 + 28,6 = 96,7 с` холодным кэшем, потому что пилот грузит `WorldScene_0_0.unity` через `SceneManager.LoadSceneAsync` в Play (`GlobalMotionPilotRuntime.cs:100-139`), а в редакторе это backup-копия открытой сцены. Толпа после T-PERF69 в сцену не входит (runtime-пул), поэтому `Loaded Objects` упали 1 719 204 → 1 545 093, но **65 с восстановления бэкапа не изменились** — цена масштабируется числом объектов сцены/префабов.
2. **Два корня дают ~68% объектов сцены и ~75% рендереров/коллайдеров:**
   - `HimalayaEast_Generated` — 100 387 T / 43 510 MR / 43 722 коллайдера / 6 326 `LODGroup`: 59 ферм `FARM_GEN_Himalaya_*` (внутри 6 444 `PrefabInstance`, 108 на ферму; 43 274 MR; 6 326 LODGroup) + 59 групп `Farm_*_SupportsV2` (177 GO, 118 MR, 0 коллайдеров).
   - `Primum_тороговая _аллея_жилые_районы_генератив_1` — 87 801 T / 60 808 MR / 25 816 коллайдеров / 2 069 LODGroup: 2 069 домов-инстансов 50 STW-префабов (53 479 MR = 41 931 статика LOD0 + 2 069 LOD1 + 7 234 `SteamworksMover` + 2 245 двери) + 7 630 scene-native объектов (таблички: 2 069 `HouseSign` + 2 069 `Plate` + 363 `Bracket` + 2 432 TMP-текста; 164 дорожных меша; 14 `ALLEY_PLANES`; 449 кварталов в 14 `QUARTERS`).
3. **Диета реалистична и уже имеет проверенные паттерны в проекте:** `FarmPartsOptimizer` (несколько `BoxCollider` на одном GO + LOD1 на шейдере `ProjectC/PrimumHlod`), `PrimumHouseColliders` (10 411 коллайдеров на 1 354 GO через мульти-BoxCollider и `R/r<yaw>`-фреймы), `CityPropsPrefabBuilder`/`PrimumHlodBaker` (мерж по материалам, чтение non-readable мешей, HLOD-шейдер), `BuildSettlementColliders.MergeBoxes` (слияние коробок).
4. **Оценка после поэтапного бейка обеих групп (без Play Mode):** объекты сцены 272,5k → ~145-160k T (**−42…−47%**), рендереры 136,5k → ~70-80k (**−41…−49%**), `LODGroup` 9 625 → ~1 000-1 500 (**−84…−90%**), `Loaded Objects` 1,545M → ~1,05-1,2M (**−22…−32%**); `Deserialize+Integration` 65,4 → ~35-45 с, GC 8,4 → ~6,5-7 с, нетимируемый teardown 40,7 → ~18-25 с, полный выход 114,5 → ~60-75 с, вход 117,8 → ~65-80 с (**оценка**, требует замера владельцем после бейка).
5. **Быстрая кодовая победа №1 — `Items.RegisterAll` 7,26 с внутри `StartHost` 8,5 с / `PrepareAndStartHost` 9,0 с.** `ItemRegistry.SetInstance` → `BuildCache()` (`ItemRegistry.cs:54-69`) и `InventoryWorld.RegisterAllItems()` (`InventoryWorld.cs:1169-1235`) трогают `entry.item` у **1 916** непустых записей реестра (2 922 всего), форсируя загрузку 1 916 `ItemData`-ассетов (1 725 файлов, 2,13 МБ в `Resources/Items`); `InventoryServer.OnNetworkSpawn` (`InventoryServer.cs:427-478`) затем повторно делает `EnsureLoaded()`/`BuildCache()` и ещё раз обходит весь реестр. `PickupItem` в сцене всего 23 (9 native + 14 инстансов префабов), т.е. O(N×M)-цикл `:1223-1234` не главный. Ленивый `ItemRegistry`/однократная инициализация дают **~−7 с на каждый вход в Play (оценка)** без мержа.
6. **`Prefabs.MergePrefabs 13,5 с` / `ApplyModificationsToObjects 3,6 с` не лечатся кодом в рантайме:** это цена 8 469 префаб-инстансов и 311 483 оверрайдов (174 005 из них после T-PERF67 переехали в `PRIMUM_CITY_BAKED.prefab`), плюс 6 680 вложенных префаб-инстансов внутри 59 ферм. Частично помогают только плоские (flat) бейк-префабы без вложенных PI/оверрайдов; это часть той же диеты объектов.
7. **`GeneratedFarmNavFrame`/`NavMeshSurface` в рантайме не пересобираются** (вызовы `BuildNavMesh` только в Editor-тулах); 59 `NavMeshSurface` просто регистрируют готовые `NavMesh-*.asset` на `OnEnable`. При изменении коллайдеров ферм нужно перебейкать навмеши (меню 11) и прогнать аудит якорей толпы.
8. **Стартовые спайки `WorldAmbienceDirector` 0,25-0,5 с** — это в основном синхронные аудио-загрузки/прогрев: `LoadVoiceFolders` (`Resources.LoadAll<AudioClip>` по папке за кадр, 20 папок, ~120 клипов), `DistantMetalAudio.BuildBanksAndSources` (`LoadBank` 24 клипа + `WarmBank` → `LoadAudioData()` пачкой; комментарий T-PERF42 оценивает 24-48 клипов в ~100-190 мс), плюс разовые `FindObjectsByType<HouseMarker>`/BFS `FindAdminTransform` и фоновый скан ферм (бюджетирован 1,5 мс/кадр). Лечится дроблением на кадры/кэшем.

---

## 1. Что уже есть: генераторы, префабы, компоненты, инструменты

### 1.1 `FARM_GEN_Himalaya_*` — 59 сгенерированных ферм

**Где и как собраны**
- `HimalayaEastFarms.PlaceFarms` (`Assets/_Project/Editor/World/HimalayaEast/HimalayaEastFarms.cs:31-118`): для каждого из 59 сайтов вызывает `FarmGenerator.Generate(settings)` (`:85`), кладёт префаб `Assets/_Project/Prefabs/City/Farms/Generated/FARM_GEN_Himalaya_{k}_{i}.prefab`, инстанцирует под `WorldRoot_0_0/HimalayaEast_Generated` (`:97-102`) и сразу строит опоры `FarmPlatformSupportTool.Build/Activate` (`:104-109`). Позже опоры V2 пересбираются как сиблинги фермы `Farm_<code>_SupportsV2` (`FarmSupportsV2.cs:284-288`), внутрь префаба не входят.
- `FarmGenerator.BuildPlatforms` (`Assets/_Project/Editor/FarmGenerator/FarmGenerator.cs:1229-1261`): на каждую площадку создаёт `Platforms/Platform_XX_<Role>` (GO-холдер, yaw), инстанцирует вложенный префаб `Visual` (`Spawn(LoadPart(...))`), режет перила (`CutRailings`), добавляет коллайдеры перил (`AddRailingColliders`, `:1278+`) и дека (`AddDeckCollider`, `:1258-1266`, 1 `BoxCollider` на холдер), строит здания/дома (`BuildBuildings`, `:1390+`), док-пады `DockPad_Medium` + лестницы (`BuildPadsAndStairs`, `:1514+`), мосты/лестницы, менеджеров (`BuildManagers`, `:1566-1678`): `NetworkObject`, `SphereCollider`(триггер), `OuterCommZone`, `DockStationController`, `PadStateSync`, `RepairManager`, `StationRootReference`, `MarketZone`; и директора толпы `BuildCrowd` (`:1790-1815`, `PrimumNpcCrowdDirector` — в сценовых инстансах выключен).
- `AddRailingSegment` (`FarmGenerator.cs:1360-1386`) режет перила на сегменты **≤1,5 м**, каждый — отдельный GO `RailCol` с `BoxCollider`. В одном `FARM_GEN_Himalaya_1_0`: **475 собственных `BoxCollider` GO = 464 `RailCol` + 11 дека**.
- Навмеш: `GeneratedFarmNavBaker.BakeOne` (`Assets/_Project/Editor/World/HimalayaEast/GeneratedFarmNavBaker.cs:59-176`) добавляет в корень каждого префаба `GeneratedFarmNavFrame_<код>` с `NavMeshSurface` (identity, `m_CollectObjects=Volume`, `enabled=true`, `navMeshData=Assets/_Project/Prefabs/City/Farms/Generated/NavMeshes/NavMesh-FARM_GEN_Himalaya_*.asset`). Источники — не-триггерные `BoxCollider`/`MeshCollider` слоёв Default|PRIMUM из prefab-contents, поддерево `Dockings` исключено (`:84-125`). Меню: `ProjectC/World/Himalaya East/11. Bake Farm NavMeshes (into prefabs)` (`:24-28`).

**Состав (парсинг 59 YAML-префабов + рекурсия вложенных префабов + факты сцены)**

| Уровень | GameObject / Transform | MeshRenderer | BoxCollider | LODGroup | MonoBehaviour | PrefabInstance |
|---|---:|---:|---:|---:|---:|---:|
| Собственные документы 59 префабов | 28 447 / 34 832 | 0 (вся геометрия в nested) | 26 285 (649 деко + 25 636 `RailCol`) | 0 | 531 | 6 444 (108/ферма) |
| Развёрнутые вложенные префабы | 88 704 / 95 325 | 43 274 | 43 427 | **6 326** (107,2/ферму) | 2 141 | 6 680 |
| FBX-внутренности (2 мерчанта + `DockPad_Medium`) | ~+4 884 T (оценка по разности сцены) | — | — | 0 | — | — |
| Сцена `HimalayaEast_Generated` (факт захвата) | **100 387** | **43 510** | **43 722** | **6 326** | — | 59 инстансов ферм |
| + `Farm_*_SupportsV2` (scene-native) | 177 GO (крышка контейнера + 59×3) | 118 (Steel+Concrete) | 0 | 0 | 0 | — |

- Вложенные префабы: `PM_FRM_PROP_BARREL` ×1236, `PM_FRM_PROP_CRATE_S` ×816, `PM_FRM_PROP_PALLET` ×590, `PM_FRM_PROP_CRATE_L` ×561, `PM_FRM_PROP_CONTAINER_S` ×398, `PM_FRM_PT_PLATFORM_RECT_24X16` ×550, `PM_FRM_PT_BRIDGE_6M` ×231, `PM_FRM_PROP_LOGPILE` ×195, `PM_FRM_PT_BRIDGE_12M` ×152, `PM_FRM_PT_HOUSE_CNT_1F` ×148, `PM_FRM_PT_WAREHOUSE_2F` ×119, `PM_FRM_PT_STAIRS_35` ×118, `DockPad_Medium` ×118, `PM_FRM_PT_APIARY_SHED_6X4` ×59, `PM_FRM_PT_PLATFORM` ×59, `PM_FRM_PT_PLATFORM_RECT_12X8` ×59, `PM_FRM_PT_HOUSE_CNT_2F` ×48, `PM_FRM_PT_WORKSHOP_8X6` ×46, `PrimumFarmMerchant_*` ×118 и др. (всего 44 шаблона).
- Каждый `Farm_parts`-префаб уже имеет **1 `LODGroup`**: здания/платформы `0.07 / 0.014 / 0` (`LOD0` несколько MR, `LOD1` — один merged-меш с шейдером `ProjectC/PrimumHlod` / `FRM_HLOD_L1.mat`), пропсы/платформы — `0.07 / 0`; это работа `FarmPartsOptimizer` (`Assets/_Project/Editor/FarmParts/FarmPartsOptimizer.cs:421-465,630-760`; дизайн `docs/dev/FarmParts/T-FARMGEN02_UNITY_OPTIMIZATION_DESIGN.md`).
- Коллайдеры вложенных префабов уже консолидированы: например, `PM_FRM_PT_HOUSE_CNT_1F` имеет **12 `BoxCollider` на одном GO `COL`** + 3 одиночных (`COL_ROOF`, `Pivot_DoorZone`, `DoorZone`), `PM_FRM_PT_WAREHOUSE_2F` — 36 коробок на `COL`-группах; пропсы (бочка/ящик/паллета) — по 1 коробке на GO `COL` (итого ~5-6k проп-коробок на 59 ферм). Всего вложенных коробок 17 142, собственных 26 285.
- Скрипты/динамика: `DoorController` на домах/складах/мастерских (`PM_FRM_PT_HOUSE_CNT_1F` — 1, `2F` — 1, `WAREHOUSE_2F` — 2, `WORKSHOP_8X6` и др.); `NavMeshModifier` на `COL_ROOF`; `PrimumFarmMerchant_*` (118 штук, 2/ферму, FBX-риг + nameplate) — живые NPC/визуал ремонта; `DockPad_Medium` (118) содержит `DockingPadTriggerBox`/визуал пада; на корне фермы — `NetworkObject` (сетевой объект! сцена-плейс, каталог FO), `DockStationController`, `OuterCommZone`, `PadStateSync`, `MarketZone`, `RepairManager`, `StationRootReference`, `PrimumNpcCrowdDirector`; `GeneratedFarmNavFrame_*` с `NavMeshSurface`; `Farm_*_SupportsV2` (`Steel`/`Concrete`) — 2 merged-меша без коллайдеров (`FarmSupportsV2.cs:284-288,491-500`).
- В сцене `HimalayaEast_Generated` — 59 инстансов ферм с 912 оверрайдами и 177 scene-native GO опор; это **единственное место использования** каждого `FARM_GEN_Himalaya_*` префаба (других инстансов нет).

### 1.2 `Primum_тороговая _аллея_жилые_районы_генератив_1` — 14 генеративных районов StwFill

**Важное уточнение про «plain hierarchy»:** в YAML-бэкапе под корнем района лежат **2 069 `PrefabInstance`** (инстансы 50 префабов `Assets/_Project/Prefabs/Steamworks/**/STW_*.prefab`), а не плоская иерархия. «Плоскость» в дампе загруженной сцены — это развёрнутые внутренности префабов (2 069 × ~40 GO), которые в YAML сцены не хранятся. Настоящая scene-native часть под корнем — 7 630 GO (таблички/дорожные меши/каркасы кварталов). Всего под корнем 14 контейнеров `QUARTERS` (449 кварталов; у района I `..._генератив_1` — 36 кварталов I1..I36) и 13 вложенных `_FILL`-подкорней.

**Где и как собраны**
- `StwFillGenerator.Generate` (`Assets/_Project/Editor/StwFill/StwFillGenerator.cs:111-228`): создаёт корень `<плоскость>_FILL` (или `..._генератив_1` для района I), детей `ROADS`/`ALLEYS`/`QUARTERS` (`:201-203`), строит дороги (по мешу-ассету на улицу, `:343-405`), общий меш `ALLEY_PLANES` (`:407-440`), кварталы и дома (`BuildBuildings`, `:556-597`): каждый дом — `PrefabUtility.InstantiatePrefab(building.Def.Prefab, quarterRoot)` (`:570`) с локальными позицией/поворотом и именем `<префаб>_<HouseId>`; `AddHouseNumber` (`:599-657`) добавляет на корень дома `HouseMarker` (компонент поверх префаб-инстанса) и дочерний `HouseSign_<id>`.
- Таблички: `StwFillSignPlate.Assemble` (`Assets/_Project/Editor/StwFill/StwFillSignPlate.cs:288-365`): плоские — `Plate` + `Text`; у 363 домов STW_01/STW_10 с кронштейном — `Plate` + `Bracket` + `TextA` + `TextB`; рендереры регистрируются в `LOD0` дома (`SteamworksLodBaker.AddToLod0`, `StwFillGenerator.cs:653`, `SteamworksLodBaker.cs:160-174`). Номера уникальны A–N (`StwFillSignFixer.cs:100-140`, манифесты 13 `_FILL`-районов + 2069/2069 домов).
- Меши покрытия лежат в `Assets/_Project/Generated/StwFill/<район>/` (14 папок; 192 `.asset` дорог/проулков + `house_numbers.txt`), общие меши табличек — `Generated/StwFill/Shared/HouseSign{Plate,Bracket}.asset`.
- Документы `T-STWFILL01_STW_QUARTER_FILL.md:65-93` фиксируют: дома — экземпляры префабов, слой PRIMUM, `isStatic=false`, все координаты локальны корню (FO), NavMesh/HLOD для района не перепекаются, коллайдеры улиц по умолчанию выключены.

**Состав (взвешенно по 2 069 домам из манифестов; 50 STW-префабов)**

| Категория | GO/Transform | MeshRenderer | BoxCollider | LODGroup | MonoBehaviour |
|---|---:|---:|---:|---:|---:|
| STW-префабы (развёрнуто) | 79 931 GO / 79 943 T | **53 479** | **25 778** | **2 069** | 15 686 скриптов + 2 069 `HouseMarker` (added) |
| — статика LOD0 (тела/крыши/окна/декор) | — | **41 931** (20,27/дом) | — | — | — |
| — `LOD1` (низкополигональный меш `STW_HLOD_L1`) | 2 069 GO | **2 069** (1/дом) | — | — | — |
| — `SteamworksMover` (вращение/качание/ход; `SteamworksMover.cs:14-75`) | 7 234 GO | **7 234** (3,5/дом) | — | — | 7 234 `SteamworksMover` |
| — двери (`DoorController`, Hinge/DOORLEAF) | 6 735 T | **2 245** (1,09/дом) | — | — | 2 245 `DoorController` |
| — коллайдеры `COL`/`COL_ROOF`/двери-триггеры | ~4-6k GO `COL` | — | 25 778 компонентов (12-15 на `COL`-GO, напр. STW_01: `COL` — 7 коробок на одном GO) | — | — |
| Scene-native добавки района (7 630 GO) | 7 630 | **7 125** (расчётно; сцена даёт 60 808 всего) | +14 `MeshCollider` у дорог | 0 | 2 432 TMP-текста + 2 069 `HouseMarker` (added) |
| — таблички | 2 069 `HouseSign` + 2 069 `Plate` + 363 `Bracket` + 2 432 `Text/TextA/TextB` = 6 933 GO | плашки/кронштейны/тексты | — | — | TMP ×2 432 |
| — дороги/проулки/каркасы | 164 `road_*` + 14 `ALLEY_PLANES` + 14×`ROADS/ALLEYS/QUARTERS` + 477 прочих | 164 + 14 дорожных + … | 14 MeshCollider | — | — |
| **Итого корень района (факт захвата)** | **87 801 T** | **60 808** | **25 816** | **2 069** | — |

- Скрипты на домах: `SteamworksMover` 7 234, `DoorController` 2 245, `SteamworksBuilding` 2 069 (пассивный маркер), `SteamworksAmbientAudio` 2 069 (в `Awake` создаёт 2 `AudioSource` на дом — runtime-цена, в сцене только компонент), `NavMeshModifier` (пакет `Unity.AI.Navigation`) 2 069, `HouseMarker` 2 069. **`NetworkObject` на STW-префабах отсутствует.**
- `SteamworksLodBaker.BuildOnRoot` (`Assets/_Project/Editor/Steamworks/SteamworksLodBaker.cs:101-153`): `LODGroup` с уровнями `0.07` (LOD0 — все рендереры дома), `0.014` (LOD1 — один меш/mat `STW_HLOD_L1`, шейдер `ProjectC/PrimumHlod`), `0` (cull). Двери/движимые части **не входят в LOD1**, остаются в LOD0 (см. `T-FARMGEN02_UNITY_OPTIMIZATION_DESIGN.md` §1.1, §4.6).
- Всего в сцене **2 131** инстанс STW-префабов (2 069 в районе + 62 в других местах), что даёт 2 131 `LODGroup` из 9 625; остальные 6 326 — фермы, 1 030 — `Primum_props`, 56 — `Primum_staationsprefabs`, 21 — `DockStation_Primium`, 17 — `Primum_farms`, ~30 — `Secund/Tertius/Quartus`, ~14 — прочие/корабли.

### 1.3 `PRIMUM` / `PRIMUM_CITY_BAKED` и инструменты города

- **`PRIMUM` — да, это один префаб-инстанс `Assets/_Project/Prefabs/City/PRIMUM_CITY_BAKED.prefab`** под `WorldRoot_0_0/PRIMUM`. По `T-PERF67` (`ITERATIONS.md:879-883`): 10 сетевых станций отцеплены под `WorldRoot_0_0` с сохранением TRS, остальной город сбейкан `SaveAsPrefabAssetAndConnect`; дамп «до/после» SHA-256 идентичен, **7 543 трансформа**, 6 303 636 трисов; префаб бинарный, 11 921 812 байт. Старый `PRIMUM_CITY.prefab` (YAML 7 338 031 байт) остался на диске и в активной сцене не используется. Факт захвата: `PRIMUM` = 7 543 T / 3 489 MR / 3 199 коллайдеров. Монстр-инстанс до T-PERF67 (бэкап 15.12) был одним `PrefabInstance` с **174 005 `propertyPath`**; после T-PERF67 эти оверрайды переехали внутрь `PRIMUM_CITY_BAKED.prefab` (бинарный файл вырос 7,3 → 11,9 МБ), а не исчезли — `T-PERF68_EXIT_V3.md:16`.
- `docs/world/primum_city/` содержит полную историю/пайплайн: `README.md`, `02_PIPELINE/05_SCRIPTS_AND_BACKUPS.md`, `04_COLLIDERS/04_STATUS_AND_GAPS.md` (BASE 74 + дома 10 355 + ADMIN 382 коробок), `09_MATERIALS/01_MATERIAL_UNIFICATION.md` (105 материалов → 45), `10_CULLING_RESEARCH/` (HLOD/GRD/бенчи).
- Editor-инструменты PRIMUM:
  - `PrimumMeshRebase.cs` (`RebaseChunk` ~:388) — ребейз 23 чанков FBX в YUP-меши; `PrimumMaterialMap.cs` — ремап материалов;
  - `PrimumCollidersBuilder.cs` — BASE WALK/STAIR коробки по `colliders_v3.csv`; `PrimumHouseColliders.cs` — дома/ADMIN по `houses_boxes.json`; `PrimumBaseDeckColliders.cs` — BASE дека/лестницы/покрытия; `PrimumDoorPlacement.cs` — `PRIMUM_DOORS` (2 363 инстанса дверей); `PrimumLampLighting.cs` — `PRIMUM_LIGHTS` (2 238 инстансов);
  - `PrimumHlodBaker.cs` — HLOD L1/L2 (24 блока, `Resources/HLOD/PRIMUM_HLOD.asset`, `VisibilityDirector`), внутри использует `CombineMeshes`/`PrimumHlod`-шейдер и `Mesh.AcquireReadOnlyMeshData` для non-readable мешей (`:378,499-515,1595`);
  - `SteamworksLodBaker.cs`, `StationLodBaker.cs`, `CityPropsPrefabBuilder.cs` (LOD0 по материалам + LOD1 + BoxCollider, `:248-472,490-540`), `FarmPartsOptimizer.cs`, `FarmPartsPrefabBuilder.cs`, `CityPropsPrefabBuilder.cs`.
- `PRIMUM_COLLIDERS` (факт бэкапа/сцены): 1 354 GO на 10 411 `BoxCollider` — уже консолидировано по схеме «много `BoxCollider` на одном GO + повёрнутые `R/r<yaw>`-фреймы» (`PrimumHouseColliders.cs:231-287`), `isStatic=false` (FO).

### 1.4 Существующие инструменты мержа/коллайдеров/мешей — что переиспользовать

| Инструмент | Что делает | Годен ли как есть |
|---|---|---|
| `Assets/_Project/Editor/CombineMeshesToCollider.cs:77-180` | Собирает все `MeshFilter` детей в 1 меш, опционально сносит рендереры, вешает `MeshCollider`/`MeshRenderer` на корень; **один материал**, без LOD/исключений | Только как прототип: не material-aware, не сохраняет LODGroup/динамику, `RecalculateNormals` ломает нормали; для диеты не годится без переработки |
| `Assets/_Project/Editor/World/ExtractEmbeddedMeshesTool.cs:12-104` | Выносит embedded-меши сцены (≥10k вершин) в `.asset` с дедупом по SHA | Полезен для проверки/выноса новых мешей, но объектов не сокращает |
| `Assets/_Project/Editor/BuildSettlementColliders.cs:57,616-688` | Строит `BoxCollider` по именам/частям FBX, умеет `DryRun`, `MergeBoxes(gap, align, scope)` — слияние соседних коробок в кластеры, slice-коллайдеры | **Полезен для слияния `RailCol`/коробок**: `DryRunMerge`/`MergeBoxes` можно вызвать на группе коллайдеров платформы (нужно адаптировать, т.к. инструмент рассчитан на `<Root>_Colliders`) |
| `Assets/_Project/Editor/Primum/PrimumHouseColliders.cs:231-287` | Группа `HOUSE_*_BOX` — один GO с многими `BoxCollider`; для повёрнутых — дочерние `R`/`r<yaw>` фреймы | **Готовый паттерн консолидации коллайдеров** без потери формы и с FO-безопасным identity-родителем |
| `Assets/_Project/Editor/Primum/PrimumCollidersBuilder.cs`, `PrimumBaseDeckColliders.cs` | Генерация/проверка коробок PRIMUM по CSV/OBJ | Паттерн dry-run/отчётов и identity-фреймов; менять не нужно |
| `Assets/_Project/Editor/FarmParts/FarmPartsOptimizer.cs:421-760` | Уже сжимает коллайдеры в `COL`-GO (много BoxCollider) + печёт `LOD1` меш на `FRM_HLOD_L1`/`ProjectC/PrimumHlod`; `ApplyCollidersOnRoot`, `BakeLodOnRoot` | **Ближайший prior art**: его `LOD1` и `Classify`-подход можно переиспользовать для чанк-LOD1 ферм/домов |
| `Assets/_Project/Editor/Culling/PrimumHlodBaker.cs:159-163,522-592,499-515` | `Classify` материала в цвет/тип (стекло/окно/лампа/opaque) и HLOD L1-шейдер; комбайн non-readable мешей | Переиспользовать `PrimumHlodBaker.Classify` и шейдер `ProjectC/PrimumHlod` для LOD1; **не трогать** манифест HLOD/24 блока города |
| `Assets/_Project/Editor/CityProps/CityPropsPrefabBuilder.cs:248-472,490-540` | Сборка префаба из FBX: LOD0 слияние по материалам в submesh-меши, LOD1 один меш, LODGroup 0.07/0, BoxCollider | Паттерн `MergeParts` (чтение non-readable, UV/цвета/нормали) для material-aware merge |
| `Assets/_Project/Editor/StwFill/StwFillGenerator.cs`, `StwFillSignFixer.cs`, `StwFillSignPlate.cs` | Генерация района/домов/номеров/табличек, ремонт номеров A–N | Обязательный источник структуры; **повторная генерация перезаписывает район** → бейк должен быть отдельным пост-пассом или интегрирован |
| `Assets/_Project/Editor/World/HimalayaEast/HimalayaEastFarms.cs`, `GeneratedFarmNavBaker.cs`, `FarmSupportsV2.cs`, `GeneratedFarmCrowdBuilder.cs`, `PrimumCrowdStreamingBaker.cs` | Постановка ферм/станций, опоры V2, навмеши в префабах, зоны/якоря толпы (826), baked-раскладки 62/2848 | После бейка ферм: обновить навмеши (меню 11) и аудит толпы (Generated Farm Crowd 3) |
| `CombineMeshes` в `PrimumHlodBaker.cs:378,1595`; `Mesh.AcquireReadOnlyMeshData` | Комбайн submesh-ов без требования Read/Write | Использовать для комбайна мешей без порчи исходных ассетов |

---

## 2. Диета объектов

### 2.0 База: что именно занимает время выхода/входа

**Выход из Play (последний, строки 23508-23533):**
- managed shutdown (NGOWorld/сейвы/Quest) — плотный, <0,1 с;
- `Loaded scene 'Temp/__Backupscenes/0.backup'` (WorldScene_0_0): **Deserialize 52 838,2 мс, Integration 12 587,1 мс, Integration of assets 101,8 мс, Total 65 432,9 мс**;
- `Unloading 1851 unused Assets / 95,5 МБ. Loaded Objects now: 1 545 093`; GC: `FindLiveObjects 190,9 мс, CreateObjectMapping 1 734,2 мс, MarkObjects 6 397,9 мс, DeleteObjects 53,9 мс, Total 8 376,8 мс`;
- `GPU Resident Drawer disposed.` → `created with GPU Occlusion Culling.`; APR 0,028 с;
- нетимируемый teardown ≈ **40,7 с** (114 485,6 − 65 432,9 − 8 376,8 − 28 ≈ 40 648 мс; в кадре 1597 `EditorLoop` self 114,3 с).

**Вход в Play (строки 21752-21757, кадры 0-139 = 117 782 мс):**
- `Loaded scene 'Temp/__Backupscenes/0.backup'`: **Deserialize 67 304,5 мс, Integration 28 569,9 мс, Total 96 702,0 мс** (холодный кэш; в обычных выходах Deserialize 42-53 с, Integration 12-15 с — `T-PERF68_EXIT_V3.md:69-74`);
- в «горячих» стек-слотах загрузки: `Prefabs.MergePrefabs` 6,8 с self / 13,5 с total; `Loading.AwakeFromLoad` 5,3 с self / 8,5 с total (971k вызовов); `Prefabs.ApplyModificationsToObjects` 3,6 с self; `LoadSceneOperation.CompleteAwakeSequence` 3,6 с; `GenerateCachedPrefabSourceObjectData` 1,8 с; `GlobalMotionPilotRuntime.PrepareAndStartHost` 9,0 с total; `StartHost` 8,5 с total; `Items.RegisterAll` 7,26 с total; `Internal_SceneLoaded` 1,86 с.
- **Почему тот же бэкап на входе:** `GlobalMotionPilotRuntime.PrepareAndStartHost` вызывает `SceneManager.LoadSceneAsync("Assets/_Project/Scenes/World/WorldScene_0_0.unity", Additive)` (`GlobalMotionPilotRuntime.cs:100-139`); в редакторе открытая сцена подменяется её `Temp/__Backupscenes/0.backup`. Поэтому оптимизация объекта сцены ускоряет **оба** конца (вход и выход), а не только выход.

**Почему T-PERF69 не изменил 65 с:** толпа теперь не в сцене (baked layout + ленивый пул в Play; `PrimumCrowdStreamingBaker.cs`, `T-PERF69_CROWD_STREAMING.md`), поэтому `Loaded Objects` упали на 174k (это были runtime-тела прошлой сессии), но edit-сцена/бэкап не поменялись: 63,7 → 65,4 с — шум. Нетимируемый teardown теперь тоже в основном сцена+город+рендер, а не 2022 тела (в логе 23514-23516 `NPC=0`).

**Крупнейшие корни сцены (факты захвата + бэкап):**

| Корень под `WorldRoot_0_0` | Transform | MeshRenderer | Коллайдеры | LODGroup | Примечание |
|---|---:|---:|---:|---:|---|
| `HimalayaEast_Generated` + `SupportsV2` | 100 387 | 43 510 | 43 722 | 6 326 | 59 ферм + 118 merged-опор |
| `Primum_...генератив_1` (14 районов StwFill) | 87 801 | 60 808 | 25 816 | 2 069 | 2 069 STW-домов + таблички/дороги |
| `PRIMUM_DOORS` | 9 960 | 4 949 | 4 989 | 0 | 2 363 инстанса дверей, 33 080 оверрайдов |
| `Primum_props` | 7 440 | 4 349 | 1 030 | 1 030 | 1 030 инстансов `PM_PROP_*` |
| `PRIMUM` (`PRIMUM_CITY_BAKED.prefab`) | 7 543 | 3 489 | 3 199 | 0 | 1 PI; внутри 174k оверрайдов/23 FBX-чанка |
| `FARM_MEGA_REFINERY_1` | 6 378 | 3 046 | 2 977 | 0 | 1 инстанс, ~1 437 MB (бэкап) |
| `Primum_farms` | 6 329 | 1 625 | 2 445 | 17 | 128 PI + 1 527 scene-native GO |
| `PRIMUM_PORT` | 5 444 | 4 745 | 418 | 0 | 1 инстанс |
| `HimalayaEast_Stations` | 3 541 | 2 950 | 413 | 0 | 237 native якорей + 59 DontSave-превью `ParomStation_Farm` (3 304 T / 2 832 MR / 236 колл.) |
| `PRIMUM_LIGHTS` | 2 260 | 0 | 0 | 0 | 2 238 `PM_LIGHT_*`, 25 601 оверрайдов |
| `Primum_fences` | 1 729 | 217 | 1 493 | 0 | scene-native |
| `PRIMUM_COLLIDERS` | 1 354 | 0 | 10 411 | 0 | 10 411 `BoxCollider` на 1 354 GO (мульти-Box) |
| корабли/станции/`NPC_*`/руины и пр. | ~32k | ~8k | ~4k | ~100 | 23 корабля, 59 станций, merchants 160 PI, blacksmiths 40 PI, `RuinsValleys` 496 MR, `DockStation_Primium` 21 PI и т.д. |

**Оговорка по `ParomStation_Farm`:** в бэкапе 15.12 под `HimalayaEast_Stations` только 237 native GO (якоря+пилоны+настилы). Разница до текущих 3 541 T / 2 950 MR / 413 колл. = ровно 59 × `ParomStation_Farm` (56 T / 48 MR / 4 колл. на станцию): это `HideFlags.DontSave`-превью, создаваемые в Edit Mode `ParomStation.EnsurePreview` через `delayCall` (`ParomStation.cs:61-73,237-299`) и пересоздаваемые на `EnteredEditMode`; в сцену не сохраняются, но живут в загруженном графе редактора (и те же 59 визуалов создаются в Play через `Instantiate` в `EnsureRuntimeVisual`, `:127-154`, и уничтожаются на выходе). Это ~3,3k временных T и ~2,8k MR, не основной рычаг, но учитывать в аудите загрузки/выхода.

**MonoBehaviour 31 679:** крупнейшие вклады: район StwFill ≈ 20,2k (15,7k скриптов STW-префабов + 2 432 TMP + 2 069 `HouseMarker`), `PRIMUM_DOORS` 2 363, `FARM_MEGA_REFINERY_1` ~1,4k, `NPC_PRIMUM_MERCHANTS` 721, `NPC_PRIMUM_BLACKSMITHS` 181, станции/доки/`archive_nodes` ~200+; остальное — `PRIMUM_CITY_BAKED` и мелкие корни (~5-6k, оценка). **Loaded Objects 1 545 093** — это в первую очередь сценовый граф (≈0,9-1,0 млн native-объектов: GO+Transform, MR+MF, коллайдеры, MB, LODGroup, Lights, TMP RectTransform и т.п.) плюс ассеты/префабы/редакторные DontSave-объекты; точная разбивка по типам без Memory Profiler в Edit Mode — отдельный шаг (T-PERF63 P2).

---

### 2.1 (a) Мерж статической геометрии `FARM_GEN_Himalaya_*`

**Что является статикой, а что трогать нельзя**
- Статика: `LOD0`-рендереры всех `Farm_parts` (тела платформ, домов, складов, мастерских, пропсы, мосты, лестницы) и их `LOD1`-рендереры (`FRM_HLOD_L1.mat`, `ProjectC/PrimumHlod`). Всё это уже лежит в 1 444 вложенных префаб-инстансах на 59 ферм, но каждый инстанс тянет свой `LODGroup`, `Transform`, `MeshFilter`, `MeshRenderer` (6 326 LODGroup, 43 274 MR, ~60k вложенных Transform).
- Нельзя сливать/удалять:
  - `DoorController`-поддеревья (створка/hinge/триггер) в домах/складах/мастерских — двери открываются/анимируются, на них ссылаются `DoorController`, `DoorVisibilityBudget`-подобные проверки и интеракции; их рендереры должны остаться в LOD0;
  - `PrimumFarmMerchant_*` (118 инстансов, FBX-риг, `Animator`/`SkinnedMeshRenderer`, nameplate) — NPC/ремонт;
  - `DockPad_Medium` (118) — `DockingPadTriggerBox`, `PadStateSync`, причальные пады; их визуал можно мержить отдельно только после проверки докинга, проще оставить;
  - `GeneratedFarmNavFrame_*` (`NavMeshSurface`) и корневые скрипты (`NetworkObject`, `DockStationController`, `OuterCommZone`, `PadStateSync`, `RepairManager`, `StationRootReference`, `MarketZone`, `PrimumNpcCrowdDirector`) — это сетевой/станционный контракт и каталог FO;
  - `Farm_*_SupportsV2` — уже 2 merged-рендера на ферму; трогать не нужно.
- `FARM_GEN_Himalaya_*` — уникальные префабы (по 1 инстансу в сцене), поэтому бейк можно делать **прямо в префаб-ассеты** (`LoadPrefabContents` → `SaveAsPrefabAsset`), не разворачивая 59 ферм в сцену и сохраняя 59 PI с 912 оверрайдами. Это важно: сцена не вырастет, а вложенные PI внутри ферм (6 444) исчезнут, если flatten-нуть оставшуюся динамику (двери/мерчанты/пады можно оставить вложенными — их немного: ~5 дверей + 2 мерчанта + 2 пада на ферму).

**Предлагаемая схема бейка (Editor-тул `ProjectC/World/Diet/Bake Farm Static (Preview|Apply)`)**
1. Для каждой фермы (сначала пилот на 1 маленькой, например `FARM_GEN_Himalaya_10_0`, затем все 59):
   - обойти префаб; собрать кандидатов: `MeshRenderer` в LOD0/LOD1 всех вложенных `Farm_parts`, исключая поддеревья `DoorController`, `PrimumFarmMerchant_*`, `DockPad_Medium`, объекты с `SkinnedMeshRenderer`/`Animator`, корневые скрипты/`NavMeshSurface`. Сгруппировать по **пространственным чанкам** (4-8 чанков на ферму: по платформам/кластерам или сетка ~24-32 м) и по **материалу** (LOD0) / единому `FRM_HLOD_L1` (LOD1).
   - собрать комбайны через `Mesh.AcquireReadOnlyMeshData`/`CombineMeshes` (паттерн `CityPropsPrefabBuilder.MergeParts` / `PrimumHlodBaker`): на чанк — один `Mesh` с submesh-ами по материалам (LOD0) и один `Mesh` LOD1; вершины в **локальных координатах корня фермы** (FO: корень под `WorldRoot_0_0`, ставить `isStatic=false`/`StaticEditorFlags=0`, **не** включать BatchingStatic — иначе после F8 геометрия останется на старых координатах, см. `PlatformSupportTrussBuilder.cs:920-924`); индекс UInt16 при ≤65 535 вершин на чанк, иначе UInt32 или дробление; сохранять ассеты в `Assets/_Project/Generated/Farms/Baked/<farm>/` (в текущем Mixed-режиме сериализации проверить, что меши пишутся бинарно, а не YAML — урок T-PERF65/66 про 13× раздувание YAML).
   - сохранить настройки рендера: `shadowCastingMode`, `receiveShadows`, `lightProbeUsage`, `reflectionProbeUsage`, `motionVectorGenerationMode`, слой 8 (PRIMUM), материалы в том же порядке submesh; материалы с `castShadows` Off/On группировать отдельно, чтобы не потерять флаги теней; `m_StaticBatchInfo` пустой.
   - `LODGroup`: вместо 107 на ферму сделать **1 LODGroup на чанк** (4-8 на ферму → 236-472 на все 59; либо 1 на ферму = 59, но хуже поппинг/куллинг). LOD0 — массив combined-рендереров чанка, LOD1 — 1 combined-рендерер чанка, пороги те же (`0.07 / 0.014 / 0`); проверить `LODGroup.localReferencePoint/size`.
   - **Коллайдеры (43 722 компонента):**
     - собственные 26 285 = 649 деко (по 1 на `Platform_XX` — оставить) + **25 636 `RailCol`** (сегменты 1,5 м, по 464 GO на ферму). Слить коллинеарные сегменты в длинные боксы (алгоритм `BuildSettlementColliders.MergeBoxes`/переписать `AddRailingSegment` на длинные пролёты) → ориентировочно 434 → 50-100 коробок на ферму (**оценка**), а несколько `BoxCollider` повесить на один GO-холдер (для дуг хаба — `R/r<yaw>`-фреймы как в `PrimumHouseColliders.cs:231-287`). Это убирает ~25k GO/Transform `RailCol` и ~18-20k компонентов коллайдеров;
     - вложенные 17 142: коробки зданий/платформ (уже на `COL`-GO — оставить/перенести на холдеры платформ) + **проп-коробки** (бочки/ящики/паллеты ~5-6k). Пропы декоративны; после подтверждения владельцем, что игрок/лут не опирается на их физику, коробки пропсов можно убрать (или оставить 1 грубый бокс на платформу); это ещё −5-6k компонентов и −5k GO. **Итого коллайдеров ~15-24k (оценка)**;
     - **навмеш:** не пересобирается в рантайме, но `GeneratedFarmNavBaker` строит `NavMesh-*.asset` из коллайдеров **prefab-contents** (`GeneratedFarmNavBaker.cs:84-125`). После изменения коллайдеров обязательно перебейкать меню `ProjectC/World/Himalaya East/11. Bake Farm NavMeshes (into prefabs)` и прогнать `Tools/Project C/NPC/Generated Farm Crowd/3) Audit` (`GeneratedFarmCrowdBuilder.cs`), иначе навмеш/якоря толпы разойдутся. Если меняем только визуал, а коллайдеры не трогаем — навмеш не трогать.
   - Удалить исходные статические GO/компоненты вложенных префабов (после комбайна), оставив динамику; при желании flatten-нуть оставшиеся немногочисленные объекты дверей/мерчантов/падов или оставить их как вложенные PI. В идеале префаб фермы после бейка — **плоский** (без 108 вложенных PI): это снимет 6 444 `MergePrefabs`-слияний.
   - **Ожидаемый результат на 59 фермах (оценка):** T 100 387 → ~12-18k (остаются 59 корней + ~650 холдеров платформ/коллайдеров + двери/мерчанты ~5-7k + чанки ~500 + опоры 177); MR 43 510 → ~2-3k (чанки LOD0/LOD1 0,5-1k + опоры 118 + двери ~0,5k + мерчанты/пады ~0,5k); LODGroup 6 326 → 236-472 (−93…−96%); коллайдеры 43 722 → ~15-24k; Loaded Objects −~250-300k (оценка).

**Риски (a):** потеря/искажение материалов и UV/нормалей при чтении non-readable мешей (лечится `AcquireReadOnlyMeshData` и verify-проходом по triangle/vertex count и bounds); потеря теней/слоёв/receiveShadows; визуальные отличия LOD0↔LOD1 при чанковом LODGroup (весь чанк переключается одновременно — нужен визуальный тест); сломанные ссылки `DoorController`/`DockPad`/`NavMeshModifier`; просадка физики/навмеша после слияния `RailCol`/удаления проп-коробок; повторная генерация фермы `FarmGenerator`/меню 3 перезапишет бейк (нужен пост-пасс или запрет перегенерации без бейка); FO — только локальные координаты и `isStatic=false`.

---

### 2.2 (b) Мерж статической геометрии `QUARTERS`/`FILL` (14 районов StwFill)

**Что сливаем и что оставляем**
- Дома — 2 069 инстансов 50 STW-префабов. В каждом доме:
  - **статика LOD0: 41 931 MR (20,27/дом)** — стены/крыши/окна/декор; **LOD1: 2 069 MR** (1/дом, `STW_HLOD_L1`);
  - **движимое:** 7 234 `SteamworksMover` (по 3,5/дом: флюгера, фены, часы, колокола, ставни; `SteamworksMover.cs:14-75`, `SteamworksMotionDirector.cs:8-15,33-35`) — их `Transform`/`MeshRenderer` **обязаны** остаться отдельными (анимация вращения/качания/сдвига вблизи ≤95-115 м, `SteamworksMotionDirector` держит реестр `Live` на 7 234 части);
  - **двери:** 2 245 `DoorController` (1,09/дом; 6 735 T = 3,26/дом, 2 245 MR листьев) — оставить поддеревья `DOOR_DOORLEAF_FRONT/Hinge/DOORLEAF_*` с триггерами/BoxCollider; `DoorVisibilityBudget`/интеракции;
  - **коллайдеры:** 25 778 `BoxCollider` (25 816 с учётом 14 `MeshCollider` дорог) уже лежат пачками на `COL`/`COL_ROOF`/`COL_STAIRS` (по 7-15 коробок на GO) — **не компонентная, а объектная проблема лишь ~4-6k `COL`-GO**; их можно оставить под каждым домом (риск минимален), либо консолидировать по четверти/чанку в `R/r<yaw>`-фреймы (`PrimumHouseColliders`-паттерн), убрав ~4k GO;
  - **скрипты:** `SteamworksBuilding` (данные дома), `SteamworksAmbientAudio` (создаёт в `Awake` 2 `AudioSource` — 4 138 источников на город; не мешать), `NavMeshModifier`, `HouseMarker` (added-компонент на корне — **обязательно сохранить 2 069 маркеров**: по ним строятся раскладки толпы/`CityLifeAudio`/карта), `SteamworksMover`, `DoorController`;
  - **вывески:** 2 069 `HouseSign` (2 069 `Plate` + 363 `Bracket` + 2 432 TMP `Text/TextA/TextB`), рендереры табличек включены в LOD0 дома через `AddToLod0` (`StwFillGenerator.cs:624-654`, `SteamworksLodBaker.cs:160-174`). **Фаза 1 — не трогать** (TMP/RectTransform/`SignCuller`/тексты); фаза 2 (optional) — слить только `Plate`/`Bracket` (2 432 MR) в чанковые меши, оставив TMP-тексты (2 432 MB/GO), или позже запечь текст в меш/атлас (отдельный тикет);
  - **сетевых объектов на домах нет** — только сценовые `NetworkObject` станций/паромов отдельно; домам сеть не нужна.
- **Геометрия:** резать не по одному дому, а по **четвертям/пространственным чанкам** (449 кварталов; для крупных `_FILL` с 90 домами — разбить на клетки ~32-48 м): для каждого чанка собрать combined-меш LOD0 с submesh-ами по материалам (LOD0-материалы — общий пул `M_PC_*`/STW-материалы; в городе 50 шаблонов используют ограниченный набор) и combined-меш LOD1 (все LOD1-меши домов чанка, материал `STW_HLOD_L1`/`ProjectC/PrimumHlod`). Вершины — в **локальных координатах чанка/района** (корень района под `WorldRoot_0_0` на ~40 км; мировые координаты дадут точность/FO-проблемы; сцена StwFill уже в локальных координатах корня, `T-STWFILL01:65`), `isStatic=false`, `StaticEditorFlags=0`.
- **LODGroup:** заменить 2 069 по-домовых LODGroup на **1 LODGroup на чанк** (~300-500 на весь район, оценка): LOD0 содержит combined-меши чанка + «динамические» рендереры (movers/doors/таблички), LOD1 — 1 combined-меш чанка. Важно: таблички и двери/движимые части должны быть в списке LOD0 чанка, иначе на дистанции LOD1 они останутся висеть/исчезнут неправильно. Если объединять LODGroup сложно — минимальный вариант: оставить per-house LODGroup у домов ради динамики, но тогда 2 069 LODGroup остаются; это хуже для счётчика объектов, но безопаснее визуально.
- **Как убрать 2 069 префаб-инстансов без 51 542 оверрайдов:** два варианта:
  1. **Unpack + delete static children** в сцене (Edit Mode): у каждого дома оставить плоские scene-объекты (root + `HouseMarker`/`SteamworksBuilding`/`AmbientAudio`/`NavMeshModifier` + `COL`-GO с боксами + mover-ы + дверные поддеревья + таблички), удалить статические рендереры/GO. Итого на дом ~10-12 GO + таблички (~4-5 GO): ~2 069×~14 ≈ 29-31k scene GO вместо 87,8k; **PI домов 2 069 → 0, оверрайды 51 542 → 0**. Это Flat-сцена: `MergePrefabs`/`ApplyModifications` по домам исчезают; но scene-документы растут (динамика/таблички) — всё равно меньше 87,8k.
  2. **Baked-префабы на район/четверть** (плоские, без вложенных PI): 14-449 префабов; сцена получает 14-449 PI с минимальными оверрайдами; внутри — combined-меши + динамика. Плюс: не раздуваем сцену; минус: больше работы с сохранением ссылок/`HouseMarker`/скриптов и повторяемостью.
  Рекомендация: **вариант 2 для крупных данных или вариант 1 как пилот**; в обоих случаях статику обязательно вынести в отдельные combined-меши-ассеты (не держать вершины в сцене).
- **Вывески/дороги:** road-меши (164) и 14 `ALLEY_PLANES` уже combined (по мешу на улицу/район) — их не трогать. `HouseSign` оставить в фазе 1; при желании во фазе 2 объединить `Plate`/`Bracket` в чанк, сохранив TMP-тексты (TMP-компонент и RectTransform остаются на месте).
- **Ожидаемый результат (оценка):**
  - удаляется ~41,9k статических MR + ~41k MF + ~42k T/M GO + 2 069 LODGroup + 2 069 LOD1 GO + (опционально) 2,4k табличных MR/GO; добавляется ~1-3k combined-рендереров (чанки×LOD) и ~300-500 LODGroup;
  - район: T 87 801 → **~45-48k** (−45…−49%), MR 60 808 → **~16-19k** (−69…−74%; остаются 7 234 mover + 2 245 двери + 4 864 таблички/тексты + combined ~1-3k + дороги), LODGroup 2 069 → ~300-500, коллайдеры остаются ~25,8k компонентов (GO `COL` можно проредить с ~4-6k до ~0,5-1k);
  - Loaded Objects −~150-200k (оценка).

**Риски (b):** `DoorController`/`SteamworksMover` ссылки (Renderer/Transform/Animator), `SteamworksMotionDirector` реестр 7 234 (если удалить mover-объект — рассинхрон), `HouseMarker` координаты/бейк толпы (`PrimumCrowdStreamingBaker`, 62 layout/2848 записей) и `CityLifeAudio`/`HouseDiscovery`; потеря TMP/LOD0-регистрации табличек; изменение количества/имён GO может задеть `VisibilityDirector`/`CityShadowBudget`/`SignCuller` (нужен аудит логов и поведение бюджетов); `StwFillGenerator` при повторной генерации снесёт бейк (пост-пасс); `PrimumNavFrame`/crowd anchors в этом районе не перепекались (см. `T-STWFILL01:89`); визуальный LOD/поппинг; FO — локальные координаты, `isStatic=false`.

---

### 2.3 (c) Остальные крупные корни и вклад в 1,545M Loaded Objects

- **`PRIMUM` / `PRIMUM_CITY_BAKED`** — 7 543 T / 3 489 MR / 3 199 колл. (один PI, внутри 23 вложенных FBX-префаба и ~174k оверрайдов). Это второй по величине «монстр» после ферм/домов, но его мерж/HLOD уже частично сделан (L1/L2 HLOD, 24 блока), а `VisibilityDirector`/`PrimumHlodBaker` завязаны на имена/структуру. **Не трогать в первом этапе**; отдельный тикет — flatten internal nested FBX/overrides в `PRIMUM_CITY_BAKED` (снимет часть `ApplyModificationsToObjects`/`MergePrefabs`) и, возможно, статический мерж внутри чанков (с сохранением `PRIMUM_COLLIDERS` и HLOD-манифеста).
- **`PRIMUM_DOORS`** — 9 960 T / 4 949 MR / 4 989 колл., 2 363 `DoorController`, 33 080 оверрайдов. Двери интерактивны/анимируются и управляются `DoorVisibilityBudget` (тени/коллайдеры 15-25 м); мержить нельзя; можно лишь позже сократить оверрайды (prefab-варианты/меньше per-instance настроек) — не приоритет.
- **`PRIMUM_LIGHTS`** — 2 260 T / 0 MR / 0 колл., 2 238 инстансов `PM_LIGHT_*` с 25 601 оверрайдами. Свет — отдельные `Light`-объекты, `PrimumLightPool`; мерж не применим. Потенциал — уменьшить оверрайды/число Light-объектов (кластеризация/замена на emissive там, где не нужен реальный Light) — отдельный дизайн-вопрос.
- **`Primum_props`** — 7 440 T / 4 349 MR / 1 030 колл. / 1 030 LODGroup (1 030 инстансов `PM_PROP_*`, 11 330 оверрайдов). Это пропсы с готовым LOD0/LOD1 и 1 BoxCollider; вклад в T/MR умеренный (~3%); можно позже применить тот же чанковый мерж по городу, но они уже хорошо оптимизированы (`CityPropsPrefabBuilder`: 100 пропсов, 1 рендерер на материал, LOD1, 1 Box). Не приоритет.
- **`FARM_MEGA_REFINERY_1`** (6 378 T / 3 046 MR / 2 977 колл., ~1 437 MB), **`Primum_farms`** (6 329/1 625/2 445), **`PRIMUM_PORT`** (5 444/4 745/418), **`Primum_staationsprefabs`** (1 439/691/287, 56 LODGroup), **`DockStation_Primium`** (63/840/21, 21 LODGroup), **`Secund/Tertius/Quartus`** (по 33/403/10), ручные фермы: это готовые/уникальные префабы; суммарно ~20k T и ~12k MR. Кандидаты на **вторую волну** после пилотов (для мега-фермы/порта можно применить тот же чанковый мерж статики, но там есть `NetworkObject`-корни/доки/лифты — проверять отдельно).
- **`HimalayaEast_Stations`** — 59 DontSave-превью `ParomStation_Farm` (3 304 T / 2 832 MR / 236 колл.) + 237 native T. В Play те же 59 визуалов создаются в `ParomStation.EnsureRuntimeVisual` (`ParomStation.cs:127-154`) и уничтожаются на выходе; в Edit Mode превью пересоздаются на `EnteredEditMode` (`:61-73,237-299`). Это ~1-2% графа; не главный рычаг, но если хотите сократить startup-хвост — можно отключать `_showPreviewInEditor` у 59 станций (визуал пропадёт в Edit Mode) или сделать превью упрощённым/одним общим мешем; **но это влияет на редактирование сцен** — решение владельца.
- **`PRIMUM_COLLIDERS`** — 1 354 GO / 10 411 `BoxCollider`: **уже** консолидировано (7,7 коробки на GO, `PrimumHouseColliders.cs:231-287`), не трогать.
- **MonoBehaviour 31 679:** после мержа района остаётся ~20k TMP+HouseMarker+скриптов домов; крупные не-диетные вклады — `PRIMUM_DOORS` 2,363, `FARM_MEGA_REFINERY_1` ~1,4k, NPC-мерчанты/кузнецы ~900; трогать их ради счётчика не стоит.
- **Префаб-инстансы и `MergePrefabs` 13,5 с / `ApplyModifications` 3,6 с:** см. §3.2 — 8 469 PI/311 483 оверрайда (бэкап) — это не «лишние ассеты в корутине», а сериализация сцены; без уменьшения числа PI/оверрайдов (flat-бейк ферм/домов, уменьшение оверрайдов у ферм/домов) время не уйдёт.

---

### 2.4 (d) Ожидаемый эффект, риски, безопасный порядок

**Сводный прогноз после обоих бейков (оценка; линейная экстраполяция по доле объектов, проверять A/B-замером владельцем):**

| Метрика | Сейчас (факт) | После (a)+(b) (оценка) | Δ (оценка) |
|---|---:|---:|---:|
| Transform/GameObject сцены | 272 511 | 145-160k | −42…−47% |
| MeshRenderer | 136 536 | 70-80k | −41…−49% |
| Collider (все) | 102 304 | 60-75k | −27…−41% |
| LODGroup | 9 625 | 1 000-1 500 | −84…−90% |
| Loaded Objects (после выхода) | 1 545 093 | 1,05-1,2M | −22…−32% |
| `Deserialize + Integration` (выход) | 65 433 мс | ~35-45 с | −20…−30 с |
| GC-выгрузка | 8 377 мс | ~6,5-7 с | −1,4…−1,9 с |
| Нетимируемый teardown выхода | ≈40,7 с | ~18-25 с | −15…−22 с |
| Полный выход из Play | 114 486 мс | ~60-75 с | −35…−50 с |
| Вход в Play (бэкап + старт) | 117 782 мс | ~65-80 с (плюс −7 с от Items) | −35…−45 с |

*Эти цифры — оценка, а не гарантия: нелинейность возможна из-за GC/allocator/fragment и `Internal_SceneLoaded`; после каждого этапа замерять `Total Operation Time`, `Loaded Objects now` и `Total:` GC.*

**Риски и меры:**
1. **Floating Origin:** вся объединённая геометрия — в локальных координатах родителя под `WorldRoot_0_0`, `isStatic=false`, `StaticEditorFlags=0`; не использовать BatchingStatic/запечённые мировые меши; проверка F8/F9 обязательна.
2. **Ссылки и динамика:** до удаления любого GO проверять, что на него не ссылаются `DoorController`, `SteamworksMover`, `SteamworksMotionDirector` (реестр), `ParomStation`, `DockStationController`, `PadStateSync`, `DockingPadTriggerBox`, `NavMeshSurface`/`NavMeshModifier`, `HouseMarker`, `SteamworksBuilding`, `SteamworksAmbientAudio`; сохранять `HouseMarker` и `Transform` корней домов; рендереры дверей/движимых частей — в LOD0 чанка.
3. **Навмеш и толпа:** `GeneratedFarmNavBaker`/`GeneratedFarmCrowdBuilder`/`PrimumCrowdStreamingBaker` — после бейка перебейкать навмеши ферм и прогнать аудиты (826/826 якорей, `withLayout=62 missing=0 mismatch=0`). Для StwFill навмеш не перепекался; `HouseMarker` не удалять.
4. **Визуал/LOD:** сохранять материалы/UV/нормали/цвета (LOD1-меши STW/FarmParts уже несут цвет в `Classify`-формате); проверять bounds/кол-во треугольников до/после; LODGroup-пороги и списки рендереров; тени (cast/receive), слой 8, `renderingLayerMask`.
5. **Регенерация:** `FarmGenerator`/`HimalayaEast` меню 3 и `StwFillGenerator` перезаписывают префабы/районы — бейк делать отдельным пост-пассом (или меню `.../Bake Static`), в идеале идемпотентным; при повторной генерации предупреждать, что бейк нужно повторить.
6. **Сериализация:** новые меш-ассеты — в `Assets/_Project/Generated/...`; проверить, что в текущем Mixed-режиме меши пишутся бинарно; не раздувать сцену огромными embedded-мешами (воспользоваться `ExtractEmbeddedMeshesTool`-логикой/проверкой размера).
7. **FO-каталог:** после любых изменений иерархии под `WorldRoot_0_0` запустить `ProjectC/World/Floating Origin/Bake Pilot Catalog (Preview + Apply)` (`BakePilotSceneCatalog.cs:39-82`, DryRun `new=0 stale=0 errors=0 digest=match`); каталог в git — коммитить отдельно; без `RunOneClickRebake` Host упадёт на `uncontrolled_network_source_before_native_sweep` / missing.
8. **Сцена/префабы — Lore/gitignore**, коммитить только код/доки/FO-каталог; бэкапы `_local_backups/T-PERF70_<этап>_<дата>/` + SHA-256-манифест (сцена, все изменённые префабы, `Generated/**`, FO-каталог, `EditorSettings.asset`).

**Безопасная последовательность (без Play Mode; Play-проверка — владельцем после каждого крупного этапа):**
1. **Preflight (read-only):** Editor-аудит-дамп (объекты по корням, префаб-инстансы/оверрайды, LODGroup, коллайдеры, вершины/треугольники, ссылки динамики, SHA-256 файлов) + `BakePilotSceneCatalog.DryRun()`; бэкап `_local_backups/T-PERF70_pre_2026-12-18/` + SHA-манифест.
2. **Пилот (a):** один маленький префаб фермы (`FARM_GEN_Himalaya_10_0`), Preview-режим тула (ничего не меняет), затем Apply на копии/с бэкапом; проверить counts/bounds/материалы/ссылки; владелец — визуал в Edit Mode, F8/F9, навмеш/аудит толпы, если коллайдеры менялись; замерить вес префаба/меши.
3. **Батч (a):** все 59 ферм (меню батча с сохранением после каждой/пачками), перебейкать навмеши (11) и аудит Generated Farm Crowd; FO-каталог DryRun/Apply; владелец — F8/F9, визуал, замер выхода.
4. **Пилот (b):** один маленький район (`..._0-3_FILL`, 33 дома, или `..._4-3_FILL`, 39) — бейк статики + чанковые LODGroup/combined-меши; проверить таблички/двери/movers/`HouseMarker`; владелец — визуал, толпа, F8/F9, `Composite`/`SignCuller`.
5. **Батч (b):** остальные 13 районов; обновить FO-каталог; проверить `PrimumCrowdStreamingBaker`/`PrimumCrowdAudit` (маркеры/раскладки не сломаны); владелец — замер входа/выхода.
6. **Опционально (c):** `PRIMUM_CITY_BAKED` flatten/мерж статики, знаки (TMP→меш/атлас), мега-ферма/порт; отдельными тикетами, не смешивать с пилотами.

**Оценка варианта `EnterPlayModeOptions` (не применять без разрешения владельца):**
- Сейчас `EnterPlayModeOptions` = **3** (Disable Domain Reload + Disable Scene Reload; `T-PERF63_EXIT_PLAYMODE.md:23-26`, `ProjectSettings/EditorSettings.asset` сейчас бинарный). Из-за этого редактор держит `Temp/__Backupscenes/0.backup` и восстанавливает его на выходе (65,4 с), а вход в Play с пилотным `LoadSceneAsync(WorldScene_0_0)` грузит ту же backup-копию (96,7 с).
- **Вариант «Reload Scene»** (включить Scene Reload, оставив/выключив Domain Reload — менять `ProjectSettings` только владельцу): Unity перестанет восстанавливать бэкап, а будет перезагружать сцену из сохранённого файла; для текущей бинарной сцены 28 МБ это может быть ближе к времени открытия сцены (~29,5 с по `T-PERF68_STEADY_V2.md:55`) вместо 65-97 с, **оценка**. Но: (1) меняется жизненный цикл статики/сцен и пилота FO (`GlobalMotionPilotRuntime` ожидает уже загруженную сцену/DDOL-маркеры, `GlobalSceneNativeExecutor` catalog-проверки), (2) возможны обращения к `static`-кэшам между сессиями и необходимость сброса, (3) это не отменяет объектную цену самой сцены в Play/теардауне (272k T всё равно создаются) — экономит только backup-restore-часть; (4) требует A/B-замера входа/выхода и проверки пилота/FO. Не считать применённым и не менять `ProjectSettings` в этом тикете.

---

## 3. Быстрые кодовые меры (без большого мержа)

### 3.1 `Items.RegisterAll` 7,26 с внутри `StartHost` 8,5 с / `PrepareAndStartHost` 9,0 с

**Факты**
- `Logs/Editor.log:21782-21789`: `[ItemRegistry] Loaded 1916 items from ItemRegistry`; `[InventoryWorld] Created ... Items registered: 1916`; затем снова `[ItemRegistry] Loaded 1916 items...`; `[InventoryServer] OnNetworkSpawn ... _itemCache=1916`.
- `Assets/_Project/Items/Core/InventoryWorld.cs:1169-1235` (`_registerItemsMarker` вокруг всего метода, `:37,1171`):
  - если `ItemRegistry.Instance == null` — `Resources.Load<ItemRegistry>("ItemRegistry")`, затем `"Items/Data/ItemRegistry"`, затем fallback `AssetDatabase` (`:1174-1197`); `ItemRegistry.SetInstance` вызывает `BuildCache()` (`ItemRegistry.cs:48-52`);
  - `ItemRegistry.BuildCache()` (`ItemRegistry.cs:54-69`) идёт по всем `entries` (2 922) и обращается к `e.item == null` / `_byItem[e.item]` — **форсирует загрузку 1 916 внешних `ItemData`-ассетов** (1 725 файлов, 2,13 МБ в `Resources/Items`; в `ItemRegistry.asset` 2 922 записи, 1 916 непустых ссылок);
  - затем `RegisterAllItems` ещё раз идёт `foreach (entry in registry.GetEntries())` и снова трогает `entry.item` (`:1202-1207`);
  - fallback `Object.FindObjectsByType<PickupItem>(FindObjectsInactive.Include)` (`:1223`) + вложенный цикл по `_itemDatabase` (`:1229-1232`) — формально O(P×M), но `PickupItem` в сцене всего **23** (9 native-документов + 14 инстансов префабов `Pickup_Companion_*`/`Pickup_Armor`/`PickupItem_Test`), т.е. ~44k сравнений — миллисекунды, не причина 7 с.
- `Assets/_Project/Items/Network/InventoryServer.cs:427-478` (`OnNetworkSpawn`): после `CreateAndInitialize` (`:435`) снова `Resources.Load<ItemRegistry>` (`:455-457`), `registry.EnsureLoaded()` (`:460`) — повторный `BuildCache()` (второй лог), и ещё один полный обход `entries` с заполнением `_itemCache` (`:461-465`); fallback `Resources.LoadAll<ItemData>` (`:470`) не выполняется, т.к. реестр есть.
- Итог: **7,26 с — это в основном первичная синхронная загрузка 1 916 `ItemData`-ассетов через `ItemRegistry.BuildCache()`/`RegisterAllItems()`** внутри `StartHost` (в цепочке `OnNetworkSpawn` серверных синглтонов/сцены), а не сеть/NGO и не O(N²). Остаток `StartHost` 8,5 − 7,26 ≈ 1,2 с — прочие `OnNetworkSpawn` (SkillsServer, CraftingServer/25 станций, EquipmentServer, ShipCargoServer, CombatServer, QuestWorld, TradeWorld (73 рынка), ShipPositionServer, VoxelMine и т.д., см. лог 21780-21851).

**Что сделать (по возрастанию объёма)**
1. **Убрать дубль в `InventoryServer.OnNetworkSpawn`**: не вызывать `registry.EnsureLoaded()`/`BuildCache()` повторно, если `InventoryWorld` уже инициализирован; не пересобирать `_itemCache` полным обходом (или переиспользовать словарь `InventoryWorld`/`ItemRegistry`).
2. **Ленивый `ItemRegistry`**: `BuildCache()` не должен трогать `e.item`. Держать `Dictionary<int, int entryIndex>` (id → запись) без загрузки `ItemData`; `TryGetItem(id)` загружает только запрошенный `entry.item` и кэширует; `_byItem`/`TryGetId` строить лениво только при реальном вызове (или по индексу). В `InventoryWorld` либо перейти на ленивый резолвер `GetItemDefinition` (часть методов использует `_itemDatabase.TryGetValue`), либо хранить в реестре лёгкую мета-таблицу `id → itemName/type/maxStack` (без загрузки `ItemData`) для стартовых проверок/стекинга, а `ItemData` подгружать по требованию. Проверить места, которые перебирают все записи: `AdminItemCatalog.cs:53-65`, `ItemIconResolver.cs:220-230`, `QuestWorld.cs:2601+`, `InventoryClientState` — они должны оставаться корректными (ленивая загрузка по факту открытия UI/квеста допустима).
3. **PickupItem fallback**: заменить `foreach (kvp in _itemDatabase)` на `HashSet<ItemData>`/словарь по instanceID (или проверять по `ItemRegistry`), а сам скан использовать только если реестр отсутствует/неполон; 23 объекта — но уберём квадратичный паттерн на будущее.
4. **Опционально (если ленивый реестр слишком инвазивен):** один раз испечь `ItemData` в единый бинарный `ItemDatabase`-ассет (id → сериализованные поля/ссылки) или перенести `Resources.Load` в асинхронную предзагрузку за экраном загрузки, но не в синхронный `OnNetworkSpawn`.

**Ожидаемый эффект (оценка):** `Items.RegisterAll` 7,26 с → ~0,05-0,3 с; `StartHost` 8,5 → ~1,2-1,5 с; `PrepareAndStartHost` 9,0 → ~1,5-2 с; суммарно **~−7 с на каждый вход в Play**, без изменения сцены. Риск средний (контракт `ItemRegistry`/`InventoryWorld` используется многими системами — нужен compile+smoke/аудит вызовов `GetEntries()`).

### 3.2 `Prefabs.MergePrefabs` 13,5 с и `ApplyModificationsToObjects` 3,6 с

- **Сколько префаб-инстансов/оверрайдов:** в YAML-бэкапе 15.12 — **8 469 `PrefabInstance`, 311 483 `propertyPath`**:
  - `PRIMUM_CITY` (монстр, до T-PERF67): 1 PI, **174 005** оверрайдов (56%); после T-PERF67 эти 174k переехали в `PRIMUM_CITY_BAKED.prefab` (23 вложенных FBX-чанка, бинарный 11,9 МБ) — при загрузке сцены они всё равно применяются, но уже на уровне префаб-ассета (T-PERF68: число рендереров города не изменилось — 104 100);
  - оставшиеся ~137k в сцене: `Primum_...генератив_1` — 2 069 PI / **51 542** оверрайда; `PRIMUM_DOORS` — 2 363 / **33 080**; `PRIMUM_LIGHTS` — 2 238 / **25 601**; `Primum_props` — 1 030 / **11 330**; `Primum_staationsprefabs` — 56 / 2 087; `Primum_farms` — 128 / 1 900; `HimalayaEast_Generated` — 59 / 912; прочие (доки, NPC-зоны, корабли и т.д.) — остаток;
  - плюс вложенные префабы **внутри** ассетов: 59 ферм содержат **6 444** вложенных `PrefabInstance` (108/ферма; 6 680 с учётом рекурсии), 3 STW-префаба ссылаются на станционные префабы (12 PI на 2 069 домов), `PRIMUM_CITY_BAKED` — 23 вложенных FBX-чанка с оверрайдами.
- **Почему 13,5 с / 3,6 с:** `Prefabs.MergePrefabs` (self 6,8 с) и `ApplyModificationsToObjects` (self 3,6 с) — движковая стоимость разворачивания десятков тысяч префаб-инстансов и применения сотен тысяч `m_Modifications` при `LoadScene`/`Awake` сцены. Это не игровой код, корутины или лишние ассеты, поэтому «быстрым кодом» это не отключить.
- **Что помогает без полного мержа геометрии:**
  1. **Не плодить оверрайды при генерации:** `StwFillGenerator` при инстанцировании задаёт position/rotation/name/layer (2 069 × ~25 модов = 51k); `PrimumDoorPlacement`/`PrimumLampLighting` — 58k оверрайдов на двери/лампы; если бейк-пайплайн будет создавать **плоские префабы/сценовые объекты без PrefabInstance-оверрайдов** (или использовать батч-плейсмент с минимальными модами), эти оверрайды исчезнут. Для 59 ферм — flatten вложенных PI (см. §2.1) убирает 6 444 merge-вызова.
  2. **`PRIMUM_CITY_BAKED`:** вынести/прижать 23 вложенных FBX-чанка и 174k оверрайдов внутрь плоского префаба (запечь m_Mesh/m_Materials/TRS в постоянные объекты без вложенных `PrefabInstance`), сохранив дамп/HLOD/FO; это снимет большую часть `ApplyModificationsToObjects` и `MergePrefabs`, но требует отдельного аккуратного Editor-тула и сверки (T-PERF67 уже делал SaveAs с SHA-дампом — можно переиспользовать подход). Не в этом пилоте.
  3. **Двери/свет/пропсы:** не удалять (нужны), но при желании уменьшить оверрайды за счёт prefab-вариантов/настроек по умолчанию — отдельный тикет.
- **Ожидаемый эффект (оценка):** после flat-бейка ферм (6 444 nested PI исчезают) и домов (2 069 PI/51 542 оверрайда исчезают) `MergePrefabs` 13,5 → ~4-7 с, `ApplyModifications` 3,6 → ~1,5-2 с (оценка; зависит от того, насколько `PRIMUM_CITY_BAKED` останется вложенным). Проверять по профайлеру на входе/выходе.

### 3.3 `GlobalMotionPilotRuntime.PrepareAndStartHost` 9,0 с / `TryPrepare`

- Корутина `PrepareAndStartHost` (`Assets/_Project/Scripts/World/FloatingOrigin/Pilot/GlobalMotionPilotRuntime.cs:75-307`): загрузка `WorldScene_0_0` `LoadSceneAsync` (`:100-139`), ожидание стабилизации набора сцен (`:223-268`), `RefreshPreparedContent` (`:199-207`), `GlobalMotionNetworkStartup.TryPrepare` (`:274-281`), `_manager.StartHost()` (`:283-285`), `CloseStartupMenusWhenLocalPlayerReady` (`:298,309-356`). По захвату: **9,0 с total**, внутри `StartHost` — **8,5 с**, а внутри него `Items.RegisterAll` — **7,26 с**; т.е. ~7,26 с из 9,0 — это `Items.RegisterAll` (§3.1), а не FO-код.
- Оставшиеся ~0,5 с (оценка по разнице) — в основном провижининг FO:
  - `GlobalMotionNetworkStartup.TryPrepare` (`GlobalMotionNetworkStartup.cs:110-184`) вызывает `GlobalMotionPrefabInspector.TryBuildHello` **дважды** (`:138` и `:150`) — каждый раз компилирует `profile.SceneCatalog.Data` (`GlobalSceneCatalogCompiler.TryCompile`/`TryMatchDigest`, `GlobalSceneCatalogCompiler.cs:37-148`), инспектирует все `profile.Prefabs` через `Inspect` (`GlobalMotionPrefabInspector.cs:12-54`: `GetComponentsInChildren<NetworkBehaviour>`, `<MonoBehaviour>`, `<Renderer>`, `<Collider>`, `FindObjects` по префабу) и считает SHA-256 дайджест (`GlobalMotionNetworkContract.TryBuildDigest`, `:98-130`);
  - `GlobalMotionPlayerBootstrap.ValidateNetworkStart` (`GlobalMotionPlayerBootstrap.cs:65-69`) → `GlobalSceneNativeExecutor.ValidatePreparation` → `BuildPreparation` (`GlobalSceneNativeExecutor.cs:74-130`): сканирует **все корни всех загруженных сцен** `GetComponentsInChildren<GlobalSceneSourceMarker>(true)` (`:122`) — обход ~272k Transform, и `Resources.FindObjectsOfTypeAll<GlobalSceneSourceMarker>()` (`:128`) — проход по ~1,5M Loaded Objects; затем `InstallNetworkStart` (`:119-131`) снова вызывает `ValidateNetworkInputs` (и `ValidatePreparation`/`BuildPreparation` ещё раз) и `PrepareBeforeNetworkStart` (`GlobalSceneNativeExecutor.cs:277-281`) — **третья** проверка `ValidateCatalogedDdolRoots` и второй `BuildPreparation` с теми же двумя полными сканами; ещё один `Resources.FindObjectsOfTypeAll` в `:785`.
  - `GlobalMotionPilotSpawnSource.Prepare` (`GlobalMotionPilotSpawnSource.cs:135-171`): если `_spawnAnchor` не назначен, fallback `FindInScene` (`:173-184`) делает `root.GetComponentsInChildren<Transform>(true)` по всем корням — при ~272k Transform это заметный скан; проверить, что `_spawnAnchor` реально заполнен в `BootstrapScene` (если нет — назначить).
  - `GlobalMotionPlayerBootstrap.ValidateNetworkStart` ищет `FindObjectsByType<ClientSceneLoader>` (`:94`) — мелко.
- **Явных O(N²) в корутине нет**; есть повторные полные сканы/валидации. Быстрые меры: один `TryBuildHello` (второй заменить сравнением/хешем уже построенного hello), не пересобирать `BuildPreparation` дважды (кэшировать `Preparation`/список маркеров между `ValidatePreparation` и `PrepareBeforeNetworkStart`), заменить `Resources.FindObjectsOfTypeAll<GlobalSceneSourceMarker>()` на список из `_prepared`/каталога; проверить `_spawnAnchor`. Ожидаемо ~−0,2-0,5 с на старте (оценка; после исправления `Items` это будет заметная доля оставшихся 1,5-2 с). Риск средний — это контракт FO/пилота; менять с тестами/ревью.

### 3.4 `GeneratedFarmNavFrame` / `NavMeshSurface`: пересборки в рантайме нет

- В runtime-коде нет вызовов `BuildNavMesh()`/`NavMeshBuilder.Build*` — они только в Editor-тулах (`GeneratedFarmNavBaker.cs:135-161`, `ShipPresetCreator.cs:706-730`, `NpcDeckNavRebaker.cs`/`ShipPresetCreator` и т.п.). 59 `GeneratedFarmNavFrame_<код>` с `NavMeshSurface` лежат в префабах ферм с `enabled=true` и готовым `navMeshData` (`NavMesh-FARM_GEN_Himalaya_*.asset`); при загрузке сцены `NavMeshSurface.OnEnable` лишь регистрирует данные (AddNavMeshData), пересборка не запускается. `PrimumNavFrame` с `CollectObjects=All/layerMask=8` — это настройки **бейка**, не рантайм-пересборки.
- **Условие для бейка:** `GeneratedFarmNavBaker` берёт источники из коллайдеров prefab-contents (кроме `Dockings`); `GeneratedFarmCrowdBuilder` step 3 проверяет `AddNavMeshData`/`SamplePosition` для 59 ферм (`GeneratedFarmCrowdBuilder.cs:307-319`), `PrimumCrowdAudit.AuditScene` считает `NavMeshSurface` с данными (`PrimumCrowdAudit.cs:227-231`). Если при мерже ферм меняются/удаляются коллайдеры — **обязательно** повторить меню `ProjectC/World/Himalaya East/11. Bake Farm NavMeshes (into prefabs)` и аудит `Tools/Project C/NPC/Generated Farm Crowd/3) Audit`; если меняется только визуал, а коллайдеры остаются — навмеши можно не трогать. Если конфигурация/позиции домов в StwFill не меняются — навмеш StwFill и так не перепекался (`T-STWFILL01:89`).

### 3.5 `WorldAmbienceDirector` — стартовые корутины и спайки 0,25-0,5 с

`WorldAmbienceDirector.BuildRoutine` (`Assets/_Project/Scripts/Audio/World/WorldAmbienceDirector.cs:230-365`) идёт стадиями по кадрам (`BuildStages`, `:367-384`) и делает:
- `CreateContainerAndAnchors`/`CreateSfxPool` (`:369-373`, `:840-885`): `_worldRoot.Find`, `CollectPads` по детям `DockStation_Primium`, создание пула;
- `CreateBeds` (`:374,859-875`): синхронные `Resources.Load<AudioClip>` 4 клипов;
- `CreateShipAudio`/`CreateFlyover` (`:376-383,1099-1104,1203-1214`): ещё `Resources.Load` клипов;
- `BuildRoutine` далее: `LoadWorldClips` (`:1146-1158`) — `Resources.LoadAsync<AudioClip>` по одному и `yield return request` (кадр на клип; ~20 клипов City/Port);
- `CreateCityLife` (`:278-294,1088-1097`) → `CityLifeAudio.Prepare` (`CityLifeAudio.cs:110-126`): `BuildSites()` → `FindObjectsByType<HouseMarker>(FindObjectsInactive.Exclude)` (`CityLifeAudio.cs:160-166`) по сцене (~2 603 маркера; в комментариях `PrimumNpcCrowdDirector.cs:1916` оценка ~0,9 мс, но это ещё один полный скан), затем `FindAdminTransform` (`CityLifeAudio.cs:215-235`) — BFS по дереву с бюджетом до 20k/120k Transform (если админ-корень не под `STREETS` — может быть заметно); затем `BuildEmitterBatch(2)` по 2 эмиттера в кадр (`:289-318`, 13 кадров; дёшево);
- `CreateAnnouncements` (`:296-315,1180-1201`): `DispatchClipPaths` — ~29 асинхронных клипов по одному на кадр (`Resources.LoadAsync` + `yield return request`);
- `LoadVoiceFolders` (`:322-324,1309-1333`): 20 папок `Resources/Audio/Ambience/Voices/<folder>`, на каждую — **синхронный** `Resources.LoadAll<AudioClip>` в одном кадре (в папках 2-12 клипов, всего ~120 файлов/~9,5 МБ) → по одному потенциальному спайку 0,05-0,2 с на папку;
- `CreateCrowdBarks` + `BuildFarmBarks` (`:340-341,887-979`): фоновая корутина обходит дерево `WorldRoot_0_0` с бюджетом `_farmScanBudgetTicks` = 1,5 мс/кадр и `FarmScanOperationsPerFrame=1536`, пропуская `COL`, `PRIMUM_LIGHTS` и `Primum_тороговая*` (`:930-950`); затем `AddFarm`/`CreateMetalAudio`; `DistantMetalAudio.BuildBanksAndSources` (`DistantMetalAudio.cs:99-131`) в **одном кадре** грузит банк `Resources/Ambience/Metal/City` (24 файла, 2,5 МБ) и **сразу** `WarmBank` → `LoadAudioData()` для всех клипов (`:307-331`), на следующем кадре то же для `Ships` (24 файла, 3,3 МБ). Комментарий T-PERF42 при `WarmBank` (`DistantMetalAudio.cs:336-346`) прямо оценивает 24-48 клипов в ~100-190 мс — это и есть главный вклад в спайки 0,25-0,5 с вместе с синхронными `LoadVoiceFolders`.
- **Что сделать (низкий риск):** в `LoadVoiceFolders` грузить по 1-2 клипа/папку за кадр (`Resources.LoadAsync` или `Resources.LoadAll` разбить через `Resources.LoadAsync` по путям) вместо `LoadAll` на папку; в `DistantMetalAudio.WarmBank` прогреть 2-4 клипа за кадр (или разбить `BuildBankAndSources` на кадры); `CreateAnnouncements` уже по кадру; `FindObjectsByType<HouseMarker>` закэшировать один раз (общий статический индекс с `PrimumNpcCrowdDirector`, которая тоже строит house index по 2 603 маркерам) и не сканировать BFS `FindAdminTransform` каждый старт (например, один раз найти/закэшировать в сцене или передать ссылку); при желании запускать `BuildRoutine` после скрытия loading-экрана/первого кадра. `BuildFarmBarks` уже бюджетирован; если нужно — уменьшить `_farmScanBudgetTicks`/`FarmScanOperationsPerFrame`. Ожидаемо: спайки 0,25-0,5 с → <50-100 мс (**оценка**), без изменения геймплея; проверить, что все клипы/банки/эмиттеры создаются до первого звука.

### 3.6 Прочие стартовые наблюдения (для следующего тикета)

- В логе входа (21780-21851) серверные `OnNetworkSpawn` идут плотной цепочкой после восстановления сцены; `TradeWorld` (73 рынка), `QuestWorld` (1 133 NPC), 25 `CraftingStation` и т.д. — суммарно ~1,2 с после вычета `Items.RegisterAll`; отдельных O(N²) в них не видно (но стоит померить маркерами, если после фикса Items остаток будет >1 с).
- В кадрах T-PERF69 (лог 21734-21736, 21897-23085+) идёт флуд `Failed to create agent because it is not close enough to the NavMesh` и `Animator is not playing an AnimatorController` со стектрейсами при активации тел толпы (`PrimumCrowdNpc.cs:311`, `PrimumNpcCrowdDirector.cs:860/924/1013`); это runtime-баг T-PERF69 (спавн тел до/вне навмеша и до аниматора), засоряет лог/профайлер и может добавлять задержки старта/выхода — учитывать отдельно, не смешивать с диетой сцены.

---

## 4. Приоритизированный план

### Сейчас — кодом / Editor-тулом, без Play Mode
1. **P0 — `Items.RegisterAll` (7,26 с → ~0,1-0,3 с, оценка):** ленивый `ItemRegistry` без загрузки 1 916 `ItemData` на старте; убрать дублирующий `EnsureLoaded/BuildCache` в `InventoryServer.OnNetworkSpawn`; убрать O(N×M) fallback (HashSet); аудит вызовов `GetEntries()/TryGetItem`; **не менять сцену**. Проверка: compile 0 errors, лог `Loaded 1916 items` один раз, замер `StartHost`/`PrepareAndStartHost` в Play (владелец).
2. **P0 — `WorldAmbienceDirector` стартовые спайки:** раздробить `LoadVoiceFolders` и `WarmBank` на кадры, переиспользовать индекс `HouseMarker`, закэшировать якорь админки/станции; ожидаемо −0,25-0,5 с спайков (оценка), низкий риск.
3. **P1 — `GlobalMotionPilotRuntime`/`GlobalSceneNativeExecutor`:** убрать двойной `TryBuildHello` и двойной `BuildPreparation`/`FindObjectsOfTypeAll`, проверить `_spawnAnchor`; ожидаемо −0,2-0,5 с (оценка) + меньше пиковых проходов по 1,5M Loaded Objects.
4. **P1 — Editor-аудит/тул (dry-run) для диеты:** `Bake Static (Preview|Apply)` + `Audit Scene Diet (no Play Mode)` (объекты/префаб-инстансы/оверрайды/LODGroup/коллайдеры/вершины/треугольники/ссылки динамики/SHA-манифест; Preview ничего не меняет). Сделать `_local_backups/T-PERF70_pre_...` + SHA-256.

### Требует решения/исполнения владельца (Play Mode и большой бейк)
5. **P1 — пилот (a) на 1 ферме → 59 ферм:** чанковый material-aware мерж LOD0/LOD1, чанковые LODGroup, слияние `RailCol` и консолидация коллайдеров (с перебейкой навмешей меню 11 + аудит Generated Farm Crowd), flatten вложенных PI; бэкапы + F8/F9 + визуал + замер выхода. Ожидаемо −10…−15 с на выходе/входе уже на этом этапе (оценка).
6. **P1 — пилот (b) на 1 маленьком `_FILL` → все 14 районов:** чанковый мерж статики STW (41 931 MR), чанковые LODGroup, удаление 2 069 PI/51 542 оверрайдов (unpack-to-flat или baked-префабы), сохранение дверей/`SteamworksMover`/`HouseMarker`/`COL`/табличек; опционально фаза 2 — `Plate/Bracket` merge и позже TMP. После — `PrimumCrowdStreamingBaker` аудит (62/2848), FO-каталог Preview→Apply, F8/F9, замер выхода.
7. **P2 — `EnterPlayModeOptions` (Reload Scene) A/B:** только по решению владельца, `ProjectSettings` не менять в этом тикете; оценить на бинарной сцене 28 МБ: может заменить восстановление backup (65-97 с) на открытие сцены (~29,5 с, оценка), но требует проверки пилота FO/статики; не путать с диетой — объектная цена Play остаётся.
8. **P2 — `PRIMUM_CITY_BAKED` flatten / 174k оверрайдов, `PRIMUM_DOORS`/`PRIMUM_LIGHTS` оверрайды, TMP-вывески, мега-ферма/порт:** отдельные тикеты после подтверждения эффекта пилотов; сейчас не трогать.

### Не трогать сейчас
- `PRIMUM_COLLIDERS` (уже оптимизировано: 10 411 Box на 1 354 GO), `PRIMUM_DOORS`/`PRIMUM_LIGHTS` (интерактив/свет/бюджеты), `PRIMUM_CITY_BAKED` и HLOD-манифест/24 блока, `PrimumNavFrame` (Collect=All — только бейк), `Farm_*_SupportsV2` (уже 2 merged-меша), `StwFill` дороги/`ALLEY_PLANES` (уже combined), `CityProps` (уже LOD1+1 Box), `ScenePlacedObjectSpawner`/`ClientSceneLoader`/`NetworkManager` (правила проекта), `ProjectSettings/*`, `.gitignore`, `.meta`/`.asmdef` руками, Play Mode агентом.

### Обязательный чек-лист проверки после кодовых/бейк-этапов (владелец)
- Compile: Console → 0 errors (после скриптов дождаться `is_compiling=false` и `read_console`).
- Edit Mode: `Bake Farm NavMeshes` (если менялись коллайдеры) → `Generated Farm Crowd/3) Audit` (826/826 зон/якорей); `Crowd Streaming/2) Audit` (`withLayout=62 missing=0 mismatch=0 badDef=0 badModel=0 badRoute=0`); `Bake Pilot Catalog` Preview/DryRun (`new=0 stale=0 errors=0 digest=match`); визуальный spot-check ферм/района/табличек/дверей/движимых частей; F8 → объект на месте, F9 → возврат.
- Play (владелец): вход — время до меню/игрока и логи `Loaded scene 'Temp/__Backupscenes/0.backup'` (Deserialize/Integration/Total), `StartHost`/`Items.RegisterAll` (по маркерам/логу); выход — `Total Operation Time`, `Loaded Objects now`, GC `Total:`/`MarkObjects`, `GPU Resident Drawer`, `[PrimumCrowd] NPC=0`; сравнить с базой 65 433 мс / 8 377 мс / 1 545 093 / 114 486 мс.
- Откат: закрыть редактор → вернуть файлы из `_local_backups/T-PERF70_<этап>_<дата>/` по SHA-манифесту → переоткрыть сцену; новые `Generated/**`-ассеты удалить/откатить; FO-каталог вернуть из бэкапа. Push — только вручную владельцем.
