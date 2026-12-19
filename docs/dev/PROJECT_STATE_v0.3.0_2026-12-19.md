# Project C: The Clouds — состояние проекта на версии 0.3.0

**Срез:** HEAD `28376eae0` («0.3.0 version change», 2026-12-19 09:20 +0500), ветка `main`, всего в истории **3 513 коммитов**.
**Предыдущая веха:** v0.2.10 (`8c19df5cd`, 26.11.2026). Между ними — 623 коммита, 0.2.35 → 0.2.60 → 0.2.95 → 0.3.0.
**Назначение:** полный инвентарь того, что фактически есть в проекте на 0.3.0 — код, контент, ассеты, документация, статусы и ограничения.
**Связанные документы:** ретроспектива периода — `docs/dev/RETRO_v0.2.10_to_v0.3.0_2026-12-19.md`; план — `docs/MMO_Development_Plan.md`; changelog — `docs/changelogs.md`.
**Метод:** read-only анализ репозитория и файловой системы; Unity и Play Mode не запускались (правило `manual-playtest-only`). Счётчики файлов — без `.meta`, если не указано иное; «≈» — оценка.

---

## 1. Сводка в цифрах

| Метрика | Значение на 0.3.0 |
|---|---|
| Unity Editor | **6000.5.2f1** (revision `eb73d3b415a1`), URP 17.5.0 |
| Коммитов в истории / диапазон 0.2.10→0.3.0 | **3 513** / **623** |
| C# в `Assets` | **1 348** файлов, 431 939 raw строк |
| C# в `Assets/_Project` | **1 219** файлов: 873 runtime (241 225 raw) + 346 editor (149 969 raw); ~346 тыс. непустых строк |
| Namespace / своих `.asmdef` | 162 / **0** (весь проект в `Assembly-CSharp`; 2 asmdef — сторонний Graphy) |
| NetworkBehaviour / `[Rpc]` / `NetworkVariable` | 60 / 163 (Server 93, Owner 37, Specified 17, Everyone 13, ClientsAndHost 2, NotServer 1) / 81 |
| Сцены `.unity` | 36 в `Assets`: `BootstrapScene` + 24 `WorldScene_X_Z` (6×4) + `MineScene_0_0` + `UIv2Sandbox` + 3 бэкапа + сторонние; в `_Project` 30 |
| Префабы | 958 в `Assets` (888 в `_Project`; в `Prefabs` 867) |
| Ассеты `.asset` | 14 252 (≈ 6 380 ScriptableObject-оценка) |
| Материалы / шейдеры | 657 `.mat` (395 в `_Project/Materials`); 39 кастомных `.shader` в `_Project` (+26 `.shadergraph`) |
| Аудио | 572 клипа (555 в `_Project`: 495 `Resources/Audio` + 60 Companions); 1 `ProjectMixer`, `AudioMixProfile`, +30 процедурных WAV Steamworks |
| UI | 202 иконки (18 папок), 34 UXML, 37 USS, 29 PanelSettings; UIv2-каркас (6 экранов), Aura Cloudy Navigator (44 файла) |
| Данные контента | 2 026 `ItemData`, 3 354 `RecipeData`, 13 станций, 75 скиллов (вкл. 50 соц.), 907 квестов (900 в NPCPool), 1 134 NPC, 1 132 диалога, 74 рынка, 79 Docking-данных, 10 фракций |
| Арт | 1 894 FBX (6,39 ГБ); `_Project/Art/Models` 357; `_Project/Generated` 3 241 ассет; `Tools/Blender` 5 655 файлов (2,53 ГБ) |
| Документация | 1 863 `.md` в `docs/` (367 в `archive`); +522 файла в диапазоне (353 новых `.md`) |
| Сборка / платформа | StandaloneWindows64; Build Settings: Bootstrap + 16 `WorldScene` + `MineScene_0_0`; 8 сцен `X_4/X_5` выключены |
| Версия продукта | маркер в `BootstrapScene` = `0.3.0`; `ProjectSettings.bundleVersion` = `0.1.0` (рассинхрон) |

---

## 2. Технологический стек и инфраструктура

### 2.1 Пакеты (`Packages/manifest.json` + `packages-lock.json`)

| Пакет | Версия | Примечание |
|---|---|---|
| `com.unity.render-pipelines.universal` | **17.5.0** | URP; renderers `ProjectC_URP_Renderer` (VolumetricClouds, EdgeDetection, DistantFocus, SnowOverlay, MoonSky) и `ProjectC_URP_Renderer_Mine` (тёмный SSAO-рендерер шахты, T-VOX38) |
| `com.unity.netcode.gameobjects` | **2.13.0** | NGO 2.x; `NetworkPrefabsLists` назначен (`DefaultNetworkPrefabs`, 58 записей); `TickRate 30`, `EnableSceneManagement 1`, `ForceSamePrefabs 1`, `ProtocolVersion 61446` |
| `com.unity.inputsystem` | **1.19.0** | Ввод читается кодом (`Keyboard.current`/`Mouse.current`/`Gamepad`), `.inputactions`-ассетов нет |
| `com.unity.cinemachine` | 3.1.7 | транзитивно |
| `com.unity.visualeffectgraph` / `com.unity.probuilder` | 17.5.0 / 6.1.2 | direct |
| `com.unity.ugui` | 2.5.0 | UI Toolkit — основной UI; uGUI/TMPro — остатки (13 файлов с `UnityEngine.UI`, 24 с `TMPro`) |
| `com.unity.localization` | 1.5.12 | 9 локалей, 4 таблицы × 9 (реально наполнены EN/RU; остальные — заглушки/автоперевод) |
| `com.unity.addressables` | 2.9.1 | транзитивно; прямых обращений в коде нет, группы локализации есть |
| `com.unity.test-framework` (+perf) | 1.7.0 (+3.5.0) | подключён, собственных тестов нет (см. §7) |
| `com.unity.burst` / `collections` / `mathematics` | 1.8.29 / 6.5.0 / 1.4.0 | транзитивно; собственного кода на Jobs/Burst нет |
| `com.unity.ai.navigation` | 2.0.13 | NavMesh |
| Steamworks / Valve SDK | **отсутствует** | `T-STEAM*` — игровой район Steamworks, не платформа Valve |
| Внешние git-пакеты | `com.ramenvr.aura-unity`, `com.ramenvr.autopilot` (pin `60ddaaf5…`), `com.projectc.lore-unity`, MCP-пакеты | Aura-фреймворк/моды (Cloudy Navigator, PCMM Main Menu), Lore VCS, MCP-тулинг |
| Прочее | `com.unity.ads` 4.16.4, `purchasing` 5.3.1, `microsoft.gdk` 1.6.0, `timeline` 1.8.13, `multiplayer.center` 1.0.1, `2d.sprite/tilemap` 1.0.0 | legacy/транзитивно |

### 2.2 VCS, сборка, CI

- **Git + Lore VCS.** В git — код, `BootstrapScene.unity`, шейдеры (кроме части), FO-пилот, документация, часть ассетов (force-add GT01). `.gitignore` исключает `*.unity` (кроме Bootstrap), `*.prefab` (кроме 104 в FO/PCMM), `*.fbx`, `*.png/jpg`, `*.wav/mp3`, `*.meta`, `Generated_Models*`, `*.shader/shadergraph` (кроме `_Project/Shaders/**`), `docs/world/primum...`-генераты и т.п. LFS-файлов — 121. Сцены `WorldScene_0_0`/`MineScene_0_0`, большинство префабов/аудио живут локально/в Lore.
- **Build target:** StandaloneWindows64. `EditorBuildSettings`: Bootstrap [0], 16 `WorldScene` (X 0..3, Z 0..3) + `MineScene_0_0` [26]; 8 `WorldScene_X_4/X_5` выключены (файлы `WorldScene_4_*/5_*` отсутствуют), есть мёртвая запись `Assets/BootstrapScene.unity`.
- **CI:** только `.github/workflows/deploy-pages.yml` (публикация `docs/` на GitHub Pages); сборки/тестов/линта в CI нет.
- **Render/Build настройки:** `ProjectSettings.asset` в бинарной сериализации Unity 6; `bundleVersion` по строковому дампу `0.1.0`, `productName` `ProjectC_client`, `companyName` `DefaultCompany`. `MainMenuWindow.cs` дефолт `versionText = "0.1"` (перекрывается сценой `0.3.0`).

---

## 3. Кодовая база

### 3.1 Корни кода

| Корень | `.cs` | Строк (raw) | Назначение |
|---|---:|---:|---|
| `Assets/_Project/Scripts` | 757 | — (входит в 241 225 raw `_Project` runtime) | все рантайм-подсистемы (27 папок) |
| `Assets/_Project/Editor` | 252 | 107 711 непустых | редакторские тулзы/бейкеры/валидаторы |
| `Assets/_Project/Trade` (Scripts + Exchange) | 71 | 17 550 | автономная экономика (рынки, контракты, обменник, трюм) |
| `Assets/_Project/Quests` | 77 | 26 675 | квесты, диалоги, NPC, торговцы, кузнецы, редакторы/импорт |
| `Assets/_Project/Items` | 28 | 8 153 | ItemWorld/Registry/Variation, PickupNetworkState |
| `Assets/Aura` | 65 | 28 357 | Aura + моды: `ProjectCCloudyNavigator` (44 файла, CN) и `ProjectCMainMenu` (PCMM) |
| `Assets/Graphy` / `Kevin Iglesias` / `CloudGenerator` | 28 / 5 / 6 | 6 635 / 1 517 / 1 566 | сторонние/утилитарные |
| `Assets/_Project/UIv2` | 28 | 1 634 | параллельный UI Toolkit-каркас (6 экранов, DS-компоненты, sandbox) |
| `Assets/_Project/Core` | 3 | 660 | мелкие типы (вне Scripts) |
| `Assets/Editor` | 25 | 2 670 | legacy/утилитарные редакторы и probes |
| `Tools/` | 35 (+56 `.py`) | — | Blender-пайплайны (CharacterRig/Retopo/Rebake, ShipGigant/ShipModules, LifeSupport, WaterPurifier/WaterStorage), генераторы (MerchantPrimumn80, BlacksmithPrimumn20), Paving, TerrainMaterial, UnityMcp |
| `src/` (корень) | 2 | ~48 КБ | CloudGenerator + CloudMath (переиспользуемая математика облаков, не в `Assets`) |

**Asmdef/namespace:** собственных `.asmdef`/`.asmref` нет — всё в `Assembly-CSharp`/`Assembly-CSharp-Editor`; 162 namespace с префиксом `ProjectC.<Subsystem>` (`ProjectC.World.FloatingOrigin.Network` — 74 файла, `ProjectC.Core` — 51, `ProjectC.Ship` — 37, `ProjectC.AI` — 27, `ProjectC.World.VoxelMine` — 26, `ProjectC.Audio` — 25, `ProjectC.Companions` — 23, `ProjectC.World.Generation` — 19, `ProjectC.Crafting` — 18, `ProjectC.Skills` — 15…).

### 3.2 Рантайм-подсистемы `Assets/_Project/Scripts` (27 папок, 757 `.cs`)

| Папка | Файлов | Строк (непустых) | Ключевое |
|---|---:|---:|---|
| `World` | 270 | 62 711 | FloatingOrigin 94, VoxelMine 26, Clouds 15, Generation 19, Scene/Streaming, CommTowers, Steamworks 6, VeilFactory 7, Wires 4, Snow 4, Parom 6, Water 1, WaterPurifier/WaterStorage/AirPurifier/LifeSupport/DockCrane/WindTurbine/Wind/Communications, Mining 8, Npc/Primum 7, видимость/тени/свет/карта/дома/ветер/день-ночь |
| `Core` | 66 | 17 432 | `NetworkManagerController`, `NgoMetricsCollector`, `ProjectCPerfHUD` (F3), `CpuBudgetTracker`, `ItemData/ItemType/ItemLightProfile`, `LootTable`, `PickupItem`, `ChestContainer`, `InteractableManager`, `WorldCamera`, `SpringArmCamera`, `SettingsManager`, `CloudManager/CloudSystem/StormController/ServerStormManager/ServerWeatherController/WindManager`, `DayNightController/Profile/TimeOfDayPhase/MoonController/ConstellationController`, `EdgeDetection*`, `ShipPositionRepository`, `JsonTimeRepository`, `PlayerPositionServer` |
| `Player` | 12 | 7 865 | `NetworkPlayer` (3 539), `PlayerController`, `PlayerInputReader`, `PlayerStateMachine`, `ShipController` (2 663), `ShipInputReader`, `ShipFlightClass`, `PlayerRespawnTracker`, `CharacterEquipmentVisualApplier`, `CharacterCustomisationApplier` |
| `Ship` | 55 | 15 497 | `ShipModuleManager/Server/VisualApplier`, `ShipModule`, `ModuleShopDatabase`, `ShipHull`, `ShipDeckNav`, `PilotSeatController`, `DoorController`, `RepairManager/Window`, `ShipFuelSystem`, `ShipCargoRegistry/LimitsConfig/Console`, `AltitudeCorridorSystem/Data/PermitEvaluator`, `WindZone/SplineWindZone/ShipWindZone`, `KeyRodInstanceWorld/Repository`, `ShipHullVisualScanner`, `ShipModuleOwnershipWorld`, `ShipTelemetryClientState`, `ShipObservationCamera`, `ShipHudController`, `ShipPartShake`, редакторы |
| `Crafting` | 21 | 7 606 | `CraftingServer/ClientState/World`, `CraftingStation`, `CraftingStationConfig`, `CraftingQualityEngine`, `CraftingTimeService`, `CraftingProgressController`, `RecipeData`, `RecipeClientRegistry`, `CraftingWindow` (3 762 строки) через `OpenAt` для CN, `CraftingStationAudio`, `StationMechanismAnimator`, `CraftingTip` |
| `Audio` (+`World`, `Tools`) | 26 | 7 133 | `AudioMixProfile/Router/DefaultsApplier`, `RuntimeAudioTuner` (F11), `AudioShutdownGuard`, `FootstepAudioController`, `GatherSfx*`, `PlayerVocalAudio`, `ShipAltitudeAudio`, `AmbientBed/Zone`, `CityLifeAudio`, `CrowdBarkEmitter`, `FarmBarkEmitter`, `DistantMetalAudio`, `DistantMusicDirector`, `PortDispatcher`, `WorldAmbienceDirector`, `WorldSfxPool/WorldOneShotBudget`, `ShipAntiGravityAudio`, `ShipFlyoverAudio` |
| `UI` | 37 | 16 133 | `UIManager`, `HUDManager`, `UIFactory`, `UITheme`, `LiquidGlass`, `UiMotion`, `AltitudeUI`, `ControlHintsUI`, `ChartWindow`, `CharacterWindow` (legacy, выключен), `EscMenuWindow`, `MainMenuWindow`, `KeybindingsWindow`, `SkillBindingWindow`, `CloudToastView`, `PickupNotificationController/Math/Slot/RingTexture`, `PersistenceDebugTools`, `NetworkUI`, `SceneDebugHUD` |
| `Combat` | 33 | 4 660 | `CombatServer`, `PlayerAttacker/PlayerTarget/NpcAttacker/NpcTarget`, `DamageCalculator/Result/Type/Dice`, `CombatConfig`, `TargetLockService`, `TargetingService`, `DamageNumberService`, `ProjectileVisual`, `ThrowArcVisual`, каталоги оружия/брони/техник |
| `AI` | 31 | 6 948 | `NpcBrain` (FSM, 10 Гц, сон >300 м, hostile 2 Гц), `NpcGroupController`, `NpcSpawner`, `NpcSocialBrain`, `NpcDeckPatrol`, `NpcLootPickup`, `VengeanceMemory`, `CoverPoint`, `NpcSkillSet`, `NpcVisualApplier`, `SpawnRestartGate/Timer/TriggerZone` |
| `Skills` | 25 | 5 888 | `SkillsServer/ClientState/World`, `SkillNodeConfig`, `SkillVisibility`, `SkillInputService`, `SkillTreeWindow`, `SkillAnimationPlayer`, `SkillVfxService`, `SocialSkillCatalog/Service/Profile`, `SocialSkillTreeWindow` |
| `Companions` (+Progression) | 23 | 2 824 | `CompanionAgent`, `FlyingCompanionAgent`, `GroundCompanionAgent`, `CompanionInstanceWorld`, `CompanionBonusService`, `CompanionVariationGenerator`, `CompanionShipAssistant`, `CompanionVisualMotion`, `CompanionInventoryBinder/Equipment`, прогрессия 12 файлов |
| `Docking` | 21 | 5 001 | `DockingServer/ClientState/World`, `DockStationController`, `PadStateSync`, `DockPadLayout`, `DockPadPlatformMover`, `DockPadVisualMarker`, `CommPanelWindow`, `ShipRadioScanner`, `ZoneActorSnapshot`, `OuterCommZone` |
| `PeacefulShip` | 33 | 8 564 | `NpcShipServer`, `NpcShipController` (4 054), `NpcShipTrafficManager`, `NpcShipRoute/Schedule/World`, `AirwayDirectory`, `RouteGraph`, `PeakRegistry`, `NpcProximityZone`, `ShipCrewSpawner/Manifest`, `NpcCargoService` |
| `Stats` | 15 | 1 945 | `StatsServer/ClientState/World`, `PlayerStats`, `StatsConfig`, `ExperienceConfig`, `HealthConfig`, `StatSourceMapConfig`, `JsonCharacterDataRepository`, `CharacterSaveData` |
| `Equipment` | 13 | 1 517 | `EquipmentServer/ClientState/World`, `EquipmentData`, `Clothing/Weapon/ModuleItemData`, `EquipSlot`, визуальные маунты (`EquipmentMirrorMount`, `EquipmentSkinMount`) |
| `ResourceNode` | 5 | 1 849 | `GatheringServer/ClientState`, `ResourceNode`, `GatheringToastController`, `ResourceNodeConfig` |
| `Knowledge` | 8 | 1 215 | `KnowledgeManager`, `FactoryKnowledgeClientState`, `KnowledgeLossConfig`, `KnowledgeRevealTrigger`, `KnowledgeToast`, `VeilFactoryDiscoveryWatcher` |
| `MetaRequirement` | 8 | 1 122 | `MetaRequirement`, `MetaRequirementRegistry`, `LockBox`, `MetaRequirementToast`, DTO |
| `Rendering` | 7 | 1 666 | `VolumetricCloudsRenderFeature/Pass`, `MoonSkyRenderFeature/Pass`, `SnowOverlayRenderFeature/Pass`, `DistantFocusRenderFeature/Pass`, `FarFocusController`, `GazeAutofocus` |
| `Admin` | 7 | 2 455 | `AdminBootstrap`, `AdminFacade`, `AdminRuntimeWindow` (F12), `AdminMoveCheats`, `AdminItemCatalog`, `NeedToTestParser` |
| `Items` | в `_Project/Items` | 8 153 | `ItemWorld/Registry`, `ItemVariation*`, `PickupItemNetworkState` |
| `Animation` | 7 | 1 904 | MotionBricks (baked root-motion, runtime playback, retarget) — STOP-проект, в билд не входит (настройки mode 0) |
| `Localization` / `Input` / `Customisation` / `Network` / `Reputation` / `Debug` / `Editor` | 3 / 2 / 7 / 2 / 2 / 2 / 18 | — | `Loc`, `LocaleSelector`, `LocalizationBootstrap`; `InputBindingsConfig/Runtime`; `CustomisationClientState/Save/Window`; `NetworkPlayerSpawner`; репутация; debug-утилиты; editor-валидаторы MotionBricks/PortStationCreator |

### 3.3 Редакторский тулинг (`_Project/Editor` 252 `.cs` + подсистемные редакторы)

- **Floating Origin:** 53 файла — 40+ `Validate*`-самопроверок контрактов, `BakePilotSceneCatalog.cs` (меню `ProjectC/World/Floating Origin/Bake Pilot Catalog (Preview + Apply)`), `AuditGlobalSceneCatalog`, `BuildGlobalMotionRebaseParticipantMapping`, `FloatingOriginMigrationCensus` — фактически «тесты» проекта.
- **World/Generation:** `HimalayaEast/*` (5 файлов, 2 131 строки), `SupportTruss` + `SupportTrussV2` (`PlatformSupportTrussBuilder` 1 362, `FarmPlatformSupportTool`, `FarmSupportsV2` 799), `SplineFence`/`SplineRoad`/`FenceOpening`, `Wires` (Cable Studio, 5 файлов 1 983), `VoxelMine*` (lighting/module/stone setup), `TerrainWaterAudit/Deepen`, `TerrainRuinsReconcile`, `Snow`.
- **Станции/промышленность:** `Editor/Stations/*` (26 файлов: AirPurifier, CommTowers, DockCrane, LifeSupport, SatelliteDish, VeilFactory, WaterPurifier, WaterStorage, WindTurbine), `Editor/FarmGenerator` (4 файла, 3 473; `FarmGenerator.cs` 2 558, `GeneratedFarmLighting.cs` 672), `FarmParts` (2 файла 2 069), `MiningParts` (3 файла 3 193: `MiningPartsPrefabBuilder`, `MiningSiteGenerator`, `MiningPartsColliderValidator`), `Mining/MiningContentBuilder`, `Steamworks` (5 файлов 2 871), `StwFill` (8 файлов 4 033), `CityProps` (`CityPropsPrefabBuilder` 770), `Docking/DockPadPipeline` 643.
- **Корабли/экипировка/предметы:** `Editor/Ships` (16: `ShipModuleCatalogBuilder`, `ShipModuleLowPolyImporter`, `ShipHullModuleVisualTool`, `GigantPrefabBuilder`, `ShipEconomyIdPatcher`, `ShipPresetCreator`, `ShipSummaryWindow`), `Editor/Equipment` (`ArmorKitBuilder.cs` 3 904, `WeaponGadgetKitBuilder.cs` 817), `Editor/Items/PickableItemVisual*`, `Editor/Companions` (8 файлов 2 820).
- **NPC/квесты/торговцы:** `Quests/Editor` (`NpcQuestBuilder.cs` 1 458, `NpcDialogueBuilder.cs` 347, `NpcCsvExporter`, CSV-импортёры, `QuestGraphWindow`/`UnifiedQuestGraphWindow`), `Editor/Npc` (9: `CaptainSetupTool` 703, `PrimumCrowdStreamingBaker`, `PrimumCrowdBuilder`, `GeneratedFarmCrowdBuilder` 602, `MerchantHousePlacement`, `PrimumFarmMerchantBuilder`, аудиты), `Editor/Skills/SocialSkillAssetBuilder`, `Editor/Mining`, `Editor/Culling` (бенчи/acceptance-зонды), `Editor/Localization` (9), `Editor/Audio` (5).
- **Прочее:** `Primum` (11 — коллайдеры/двери/раскладка), `HouseNumbering`, `Lighting`, `Materials`, `CharacterRig`, `Tools` (`NpcShipScheduleOverviewWindow`, `NpcWorldInspectorWindow`), `Assets/Editor` (25 legacy-генераторов/probes).

---

## 4. Архитектура и ключевые контуры

### 4.1 Bootstrap и запуск

- `BootstrapScene`: один `NetworkManager` (`NetworkManagerController`, `UnityTransport`, `serverIp=127.0.0.1`, порт `7777`) + `GlobalMotionPilotRuntime` (pilot-host лончер; `_autoStartHost: 0` в сцене), `GlobalMotionPilotSpawnSource`, `GlobalMotionControlledRebaseSlice` (скоуп `WorldScene_0_0`, `_autoRebaseEnabled: 1`), `GlobalMotionPilotProfile` (`_enforceGlobalContracts: 1`).
- `ClientSceneLoader` (обычный `LoadSceneAsync`, не `NetworkSceneManager`; конкретнее `SceneManager.LoadSceneAsync` в лоадере), `ScenePlacedObjectSpawner` (доспавнивает scene-placed `NetworkObject` с `InScenePlacedSourceGlobalObjectIdHash == 0`), `NetworkPlayerSpawner`.
- UI/сервисы в Bootstrap: `MainMenu` (PCMM/Aura), `UIManager`, `LocalizationBootstrap` (-250), `InputBindingsRuntime` (DDOL), `ProjectCPerfHUD`/`SceneDebugHUD` (HUD выключен в сцене по T-PERF64), `DayNightController` → `AdditionalLightIntensityController` (5 групп, вкл. `PRIMUM_FARMLIGHT` mult 20, кривая OUT), `GlobalWaterSurfaceController`, `VeilController`, `ServerWeatherController`, `AudioMixProfile`-инфраструктура, `MainMenu`-загрузчик.
- Живой хост-путь: `MainMenuWindow` → `GlobalMotionPilotRuntime.StartPilotHost()` → грузит `WorldScene_0_0` (+ `MineScene_0_0`) → `GlobalMotionNetworkStartup.TryPrepare(Host)` → `NetworkManager.StartHost()`; серверный `GlobalMotionPlayerBootstrap` спавнит игроков (`CreatePlayerObject=false`).
- **Мультиплеер 2+ клиента:** аудит `T-MPREV01` (13.12) — **чистый клиент не стартует** (`PrepareGlobalMotionStart(Client)` → `yield break`), сценическая координация отсутствует, FO-фокус только от хост-игрока, админ-RPC/pickup/chest/teleport — Everyone и др. (см. §9). К 0.3.0 не правилось.

### 4.2 Мир, сцены, стриминг

- `SceneRegistry`: `GridColumns = 6`, `GridRows = 4`, `SCENE_SIZE = 79999f`, `ScenePathFormat = Assets/_Project/Scenes/World/{0}{1}_{2}.unity`; 24 сцены `WorldScene_X_Z`, фокус — `WorldScene_0_0`.
- Наполнена фактически только `WorldScene_0_0` (26,83 МБ, бинарная Mixed): `WorldRoot_0_0` → `Primum` (`PRIMUM_CITY_BAKED` + HLOD), `Primum_farms` (4 ручные фермы + `FARM_MEGA_REFINERY_1`), `HimalayaEast_Generated` (59 `FARM_GEN_Himalaya_*` + 59 `*_SupportsV2`), `HimalayaEast_Stations` (59 станций), 826 `GENERATED_FARM_CROWD`, 59 ферм/4 744 источника (пул 6 982), 62 `PrimumCrowdLayout` (2 848 записей), портал у Миры в `MineScene_0_0`, 11 маршрутов `ParomRoute`, 3 сети кабелей (22 чанка), 39 заводов VEIL, 71 док-пад, 4 сайта шахт, 80 торговцев + 20 кузнецов.
- `MineScene_0_0` (0,01 МБ) — портальная сцена шахты (вне сетки), `MineRoot` (40158,120,40030), `VoxelWorldHost`, WorldView, пара `mine_0_0__mira`, build [26].
- Остальные 23 `WorldScene_X_Z` — заглушки (~0,04 МБ); `ClientSceneLoader`/`WorldStreamingManager`/`ChunkLoader` — код есть, реально используется загрузка сцен по `SceneRegistry`; `ServerSceneManager` в сцене не размещён; `unloadDistance` 10000 при шаге 79999 — кандидат на thrashing (T-MPREV01).

### 4.3 Floating Origin

- Механика: транзакция `GlobalMotionControlledRebaseSlice` — F8 вручную / авто (>256 м на корабле/платформе, >1024 м пешком, опрос 5 с, кулдаун 35 с) / F9 откат; сдвиг корней сцен + игроков + `NetworkTransform.Teleport` для spawned NO + локальные кэши (deathY, камера, палубы, carry пикапов/NPC, шторма, AABB ветра, fallback-точки, `CumulativeRebaseOffset.y`); broadcast `FO06_REBASE_SHIFT`; откат при успешном restore.
- Новый контент: субсистемы A (сдвиг мира — под `WorldScene_*` бесплатно; кэши `Vector3` — `ApplyRebaseTranslation`; рантайм-спавн — регистрация участником) и B (допуск при старте: scene-placed `NetworkObject` → `GlobalSceneSourceMarker` + запись в `GlobalMotionPilotSceneCatalog` + digest); инструмент `BakePilotSceneCatalog` + 53 редакторских валидатора; пайплайн — `docs/world/floatingorigin/09S_NEW_CONTENT_PIPELINE.md`.
- Каталог на HEAD: **313 entries** (Bootstrap 67 + WorldScene_0_0 244 + MineScene_0_0 2), `missing=0`, `digest match`, `spawnOrder 313` (после фикса 19.12). `runtimeRebaseReadiness = NOT_READY` (не объявлялся READY); `Respawn_Default` в воздухе; `Physics.WriteColliderPoses` 499 мс в ребейзе; `MineScene` co-shift — участник транзакции; для 2+ клиентов есть P0/P1 (T-MPREV01).

### 4.4 Сетевая модель

- NGO 2.13, server-authoritative: симуляция/экономика/бой/инвентарь/квесты/крафт/знания/статы — на сервере; клиент отправляет команды и отображает. Dedicated-сервера нет (серверный код исполняется на хосте в общем главном потоке).
- 60 `NetworkBehaviour`, 163 `[Rpc]` (`SendTo.Server` 93, `Owner` 37, `SpecifiedInParams` 17, `Everyone` 13, `ClientsAndHost` 2, `NotServer` 1), 0 legacy `[ServerRpc]/[ClientRpc]`; 81 `NetworkVariable`. DTO — `INetworkSerializable`.
- Системный контур: `MetaRequirement`/`MetaRequirementRegistry` (гейты предметов), `NetworkPlayer` (46 `[Rpc]`, 3 539 строк) — центральный игрок; серверные хабы подсистем (`CraftingServer`, `DockingServer`, `QuestServer`, `MarketServer`, `ContractServer`, `CombatServer`, `SkillsServer`, `StatsServer`, `EquipmentServer`, `GatheringServer`, `ExchangeServer`, `NpcShipServer`, `VoxelWorldHost`, `ServerWeatherController` и др.).
- **Открытые MP-проблемы (T-MPREV01, код не правился):** см. §9.

### 4.5 Персистентность (JSON в `Application.persistentDataPath`)

| Файл | Источник | Что хранит |
|---|---|---|
| `character_{clientId}.json` | `Stats/Persistence/JsonCharacterDataRepository.cs` | статы/HP/XP + `EquipmentSave`, `SkillsSave` |
| `inventory_{clientId}.json` | `Core/JsonInventoryRepository.cs` | инвентарь |
| `companions_{clientId}.json` | `Companions/Progression/CompanionInstanceWorld.cs` | инстансы компаньонов |
| `customisation_{clientId}.json` | `Customisation/...` | внешность/одежда |
| `ShipPositions.json` | `Core/ShipPosition/ShipPositionRepository.cs` (+`PlayerPositionServer`) | позиции/лоадауты кораблей (FO-кумулятив; `LocationContext`, `minePairId`, `mineLocalPose`) |
| `time_state.json` | `Core/TimePersistence/JsonTimeRepository.cs` | игровое время/календарь |
| `KeyRodInstances.json` | `Ship/Key/KeyRodInstanceRepository.cs` | состояние key-rod |
| `Skills/slot_bindings_{clientId}.json` | `Skills/SkillInputService.cs` | привязки скиллов |
| `Chart/chart_{clientId}.json`, `Chart/houses_{clientId}.json` | `World/ChartJournalStore.cs`, `HouseDiscoveryStore.cs` | карта/метки/треки, открытые дома |
| `VoxelMine.json` | `World/VoxelMine/VoxelMineSaveStore.cs` | мир шахты (дельты/формы/модули, v2), контекст игрока; снос из меню/F12 |
| `contracts.json`, `markets.json` | `Trade/Scripts/Repository/ServerFileRepository.cs` | контракты и рынки (серверный файл-репозиторий) |
| квесты (`JsonQuestStateRepository`) | `Quests/Persistence/` | состояние квестов |
| `GlobalPlayerCheckpoint*.json` (`.primary/.backup/.pending/.quarantine-*`) | `World/FloatingOrigin/Persistence/GlobalPlayerCheckpointStorage.cs` | чекпоинты глобальной позиции игрока (FO-aware restore) |
| `PlayerPrefs` | настройки/бинды/reduced-motion | локальные настройки |

- **Удаление/сброс сейвов:** `PersistenceDebugTools` — главное меню и F12: `ShipPositions`, `KeyRodInstances`, `time_state`, `VoxelMine.json` (Wipe: Шахта), «Delete All Saves» включает шахту.

### 4.6 UI-архитектура

- **UI Toolkit** — основной слой (25+ файлов с `UIDocument`, 1 303 упоминания `VisualElement|UIDocument`, 34 UXML + 35 USS в `_Project`); uGUI — остатки в 13 файлах (`HUDManager`, `UIManager`, `AltitudeUI`, `ControlHintsUI`, `ConfirmationDialog`, `PeakNavigationUI`, `SceneDebugHUD`, `NetworkUI/NetworkTestMenu`, `UIFactory`, оверлеи камер/загрузки); TMPro — 24 файла.
- **Cloudy Navigator (CN)** — Aura-мод `Assets/Aura/Mods/ProjectCCloudyNavigator/Scripts/UI` (44 файла): главный экран/станция, секции Карта/Атлас/Навыки/Рынок/Ремонт/Диалог/Крафт/Журнал/Корабль/Календарь/Кастомизация/Роза; `CnDataFeed` (поллинг 0,5 с), `CnActions` (диплинки в `CraftingWindow.OpenAt`, ремонт, карту), `CnItemDrag` (732), `CnItemCompare` (312), `CnMarketPanel` (606), `CnRepairPanel` (574), `CnDialogPanel` (451), `CnCraftPanel` (650), `CnCustomisationPanel` (274), `CnMotion`, `CnTip`, `CnStationView`, `CnDockView`, `CnPopup`; язык **Liquid Clouds** (стекло: гамма-вуаль + halo, без настоящего blur). Хоткей — **`P`** (`CloudyNavigatorHotkey.toggleKey=Key.P`), legacy-`CharacterWindow` выключено (`LegacyCharacterWindowEnabled=false`).
- **T-UI22 «Liquid Cloud»:** единый стиль ~25 окон/панелей (стекло, motion, reduced-motion, focus-guards, `UIManager`-стек и sorting-таблица, `ScaleMode 1920×1080 Match 0.5`); `LiquidGlass.cs`, `UiMotion.cs`, `GameplayUiFont.cs`.
- **T-UI21 тосты:** `CloudToastView` + `CloudToastLane` (9 типов уведомлений, max 3 видимых, локализация `ui.toast.*`).
- **T-UI23 радиальный HUD:** `PickupNotificationController/Math/Slot/RingTexture` (подбор/списание, позиция 75%/75%, self-check 53/53).
- **UIv2** (`_Project/UIv2`, 28 `.cs`, 16 uxml/18 uss, 6 экранов) — параллельный Toolkit-каркас/задел (DesignSystem-компоненты, theming, animation, UIPool), не основной рантайм-UI.
- Legacy-окна (`CharacterWindow`, `DialogWindow`, `MarketWindow`, `RepairManagerWindow`, `CraftingWindow`, `ChartWindow`, `CommPanelWindow`, `EscMenu`) сохранены; standalone-поверхности переведены в CN-стиль и/или дублируются секциями CN.

### 4.7 Ввод и локализация

- **Input:** Input System 1.19 (`Keyboard.current`/`Mouse.current` в 34+ файлах); `InputBindingsConfig` (SO) + `InputBindingsRuntime` (singleton DDOL, rebind, сброс, PlayerPrefs) + окна `KeybindingsWindow`/`RebindPromptWindow`/`SkillBindingWindow`; `SkillInputService` (JSON слоты). Legacy `Input.GetKey*` — в 3 файлах (`AdminRuntimeWindow`, `ProjectCPerfHUD`, `StreamingTest_AutoRun`).
- **Локализация:** Unity Localization 1.5.12, 9 локалей (`en`, `ru`, `de`, `es`, `fr`, `hi`, `ja`, `pt`, `zh`), 4 таблицы (`UI_Table`, `Dialogue_Table`, `Static_Table`, `System_Table`) × 9; фактически наполнены EN/RU (UI ru 83 КБ / en 46 КБ; Dialogue ru 38 / en 17; Static ru 14,6 / en 1,3; System все ~5–10 КБ); остальные локали — заглушки/автоперевод. `Loc`/`LocalizedString` — 68 вхождений; много русских строк в контенте/UI. Экспорт `Assets/_Project/Localization/Export/UI_Table.csv` (gitignored).

### 4.8 Аудио-стек

- `ProjectMixer` (Master, Music, SFX, Voice, UI + Snapshot); `AudioMixProfile` (SO, `Resources/AudioMixProfile.asset`) + `AudioMixRouter`/`AudioMixRouting`/`AudioMixDefaultsApplier`/`AudioMixSettingsBridge`; F11 `RuntimeAudioTuner` (все слои, пресеты, VU-метр, сохранение в PlayerPrefs и build-профиль через `AudioTunerPresetBaker`).
- 26 файлов `Scripts/Audio` (+ `World` 13, `Tools`): шаги по поверхностям/костям, сбор ресурсов, голос/дыхание игрока (M/F), высота/антигравий/пролёт корабля, эмбиент/город/ночь, толпа/фермы (120 реплик), порт/диспетчер (26 линий), дальний металл (2×24), дальняя музыка/музыка меню, пул one-shot с бюджетом, `AudioShutdownGuard`.
- Ассеты: 495 клипов в `Resources/Audio` (Ambience 230, Machines 118, Player 71, Gather 34, Ship 14, Crafting 12, UI 9, Music 7), 60 клипов Companions, 30 процедурных WAV Steamworks.

### 4.9 Стек производительности

- **HUD/метрики:** `ProjectCPerfHUD` (F3, раз в секунду), `ProjectCPerfCounters`, `CpuBudgetTracker`, `NgoMetricsCollector`, `CloudPerfMonitor`, `UIPerformanceMonitor`.
- **Видимость/дистанции:** `VisibilityDirector`, `DetailDistanceCuller` (чекнутые руины/чанки), `SignDistanceCuller`, `DoorVisibilityBudget`, `ShadowBudget`/`CityShadowBudget`, `ViewDistanceApplier/Config`, `FarFocusController`/`GazeAutofocus`, `GameplayCameraProvider` (провайдер камеры/фаз).
- **Свет:** `PrimumLightPool` (2 238 PRIMUM + 4 744 генеративных ферм = **6 982** после T-FARMLIGHT01; `extraLightRoots`), `DayNightController` + ALIC-группы (`PRIMUM_FARMLIGHT` mult 20), `LightGroup`/`LightOverrides`.
- **HLOD/LOD/толпа:** `PrimumHlodManifest`/`PrimumHlodBaker` (L1 >3 км, L2 >12 км, 1000 м HLOD), `StationLodBaker` (`Generated/Stations/LOD` 40), `SteamworksLodBaker`, `PrimumCrowdLayout`/`PrimumNpcCrowdDirector` (стриминг 62 раскладок/2 848 записей, кольца 60/180 м, пулы 96/256, ленивое создание 2 мс/кадр, 36 аниматоров-бюджет).
- **Прочее:** `ZonePollHub` (72 MarketZone + 69 OuterCommZone без per-object Update), `WorldSfxPool`/`WorldOneShotBudget`, ранние выходы `NpcBrain` (сон >300 м, hostile 2 Гц), `NpcSocialBrain` 0,5 с, бинарная сериализация сцен/мешей (46 Rebased-мешей, 1070→516 МиБ), `PRIMUM_CITY_BAKED`, асинхронная загрузка аудио-банков (2 клипа/кадр, `LoadAudioData`, Loaded-гард), `GlobalWater` ре-резолв 1 Гц, `ParomRoute.AnchorsMoved` раз в кадр, пады 8 Гц, `StormCellDirector` 10 Гц.
- **Результат T-PERF70 (по замерам, без Play-подтверждения):** Editor avg 68,25 → ожидание 63–66 мс, билд −1,5…−3 мс/кадр; выход/вход Play не сокращены (десятки секунд), отложена диета объектов.

---

## 5. Игровые системы на 0.3.0

> Статус у всех новых систем общий: **код+контент+Edit-Mode/compile, Play Mode NOT RUN** (проверка за владельцем). Ниже — что именно есть.

### 5.1 Ядро и игрок

- **Пеший режим:** `NetworkPlayer` (`CharacterController`), Sprint/Jump, ветер в `ProcessMovement`, состояния `OnFoot`/`InShip`/`Docked`, респавн, `SpringArmCamera` (SHRINK/REST/RECOVER, collision, moving platform, анти-поп, зум, высотный фидбек), паром/палуба carry.
- **Посадка/выход:** F → `InteractableManager` → `ShipController.SubmitSwitchModeRpc`; ключи кораблей (`KeyRodInstanceWorld`, 20 ключей капитанов), MetaRequirement-гейты; выход `T-SHIPDECK-03` без телепорта (локальная поза палубы), `T-SHIPDECK-01/02` (из прошлого периода); в шахте — `LocationContext=Mine`, респавн у mine-якоря (`T-VOX22`).
- **Сохранения:** JSON per-client (см. §4.5), SAVE-GUARD, сейв при выходе, удаление сейва шахты из меню/F12.

### 5.2 Корабли

- **Полёт/штурвал (`T-SHIP-FLIGHT01`):** серверный привод, классовые константы хода (Light 1 / Medium 1.5 / Heavy 2.5 / HeavyII 8), yaw 24/15/7/2 °/с, сцепление вдоль борта, лимит лифта, команда 1 раз/пилот (подтверждение 100 мс, TTL 400 мс), модификаторы осей модулями/мезиями; 4 класса (`ShipClass`: Light/Medium/Heavy/HeavyII), `ShipClassMappingConfig`, per-instance лимиты груза.
- **Модули:** каталог **49 модулей T1–T4** (`MODULE_*`), 50 SO-конфигов, установка/снятие/продажа/ремонт в доке (`ShipModuleServer`, `RepairManagerWindow`), визуалы всех 49 модулей (`ShipModuleVisualApplier`, `ShipModuleLowPolyImporter`), авто-сканер внешнего HULL (`ShipHullVisualScanner`), квест-гранты модулей (`ShipModuleOwnershipWorld`), `T-ENG03` — двигатели/роторы SUPPLIES (11 префабов) на «Альбатрос» и «Гигант».
- **Урон/корпус/трюм:** `ShipHull`, `ShipDamageConfig` (100/200/400/600 HP, armor 5), `ShipCollisionDamageConfig` (`TryDamageCargo` — dangerous 5→10%, fragile), `ShipCargoRegistry/LimitsConfig/Console/Visual` (per-instance лимиты, модульные бонусы, штраф скорости `_serverCargoPenalty`), `ShipCargoConsoleWindow`; hull в CN-ремонте из телеметрии.
- **Докование и пады:** `DockingServer/ClientState/World`, `DockStationController`, `PadStateSync`, `DockPadTriggerBox`, **DockPad01–07** — 4 тира падов, 71 объект в сцене, `DockPadPlatformMover` (фазы, снап борта, авто-отстыковка), 65 `DockStation_Himalaya_*` данных; доковый кран `DockCraneMechanism` (10 мешей, 42 узла).
- **Палуба:** `ShipDeckNav` (навмеши 20 кораблей, фильтр HULL), палубные NPC (`NpcDeckPatrol`), `T-SHIPNAV01`.
- **NPC-корабли:** `NpcShipController` (4 054 строки), 20 именных судов (19 капитанов + reference), маршруты/расписания/трафик, `AirwayDirectory`, `RouteGraph`, `PeakRegistry`, координация вылетов `T-NS-DEPART6–10`/`STAB01`/`NAV17`, коридорный клиренс, side locks, стабилизация корпуса, `T-CAPTAIN01` — 20 капитанов (модели, патруль, лут-ключ, диалоги).
- **Паром (Parom):** маршруты Central + Branch_1..10 (Гималаи) + 2 в `WorldScene_0_0`; `ParomRoute`, `ParomStation` (351), `ParomTrolley`; интерполяция клиента, carry игрока/тележки, камера 1:1, станции парома (модели/префабы), без разворота на терминале.
- **«Гигант»:** самый большой корабль (HeavyII в симуляции) — 5 групп, коллайдеры, двери, стекло `M_PC_Glass_Dark`, SUPPLIES-двигатели; наполнение толпой 150+ — только дизайн.
- **Высотные коридоры T-ALT01–04:** 1200–4450 м, PRIMUM нижняя 500 / минимальная 200, серверная проверка границ/скорости; `AltitudePermitEvaluator`, модули-допуски, телеметрия/лоадаут, HUD `AltitudeUI` + карта M, голос/шум/предупреждения, камера-фидбек (roll/FOV/offset, ReduceMotion), `WorldAltitude` (единый). `useCityGates` для NPC включать не рекомендуется.
- **Радио/связь T-COMM-01/02:** радио-UI (T), `ShipRadioScanner` (500), диалог с капитанами, 4-тировые антенны-модули, HUD/сканер/диспетчер.
- **Кастомизация корабля (цвет/геометрия/сборка)** — не начата (только L0–L3 модулей/визуалов).

### 5.3 Бой, навыки, статы, знания

- **Бой:** server-authoritative `CombatServer` (`ResolveAttack`), `DamageCalculator` (hit/miss/crit/armor/skills/STR-DEX-INT), 5 форм AOE, ranged/melee/throwables, `TargetLockService`/`TargetingService`, outline, damage numbers, `ProjectileVisual`/`ThrowArcVisual`.
- **T-CB20 S0–S6:** серверные гейты скиллов (`learned+known+weaponMask+throwRange/NoAmmo`, `SkillVisibility`), серверный hit-moment (`hitMomentSeconds` + снапшот контекста), бродкаст `SkillCastStarted`, `skillId` в `DamageResultDto`, анимационный контракт (`castDurationSeconds`, `applyRootMotion`, `attackClipSpeed`, fallback-impact, cast VFX на clip-пути); UX CN (E=Interact, Tab=цикл, I=инвентарь, Esc-стек, тосты отказов).
- **Навыки:** 25 боевых скилл-ассетов (4 типа), `SkillsServer/ClientState/World`, `SkillTreeWindow`, `SkillAnimationPlayer`, `SkillVfxService`, `SkillModifier`; **50 социальных навыков** (5 веток × BasicTalk/Barter/Persuasion/Leadership/Stargazer; эффекты в 15 системах); `SkillInputService` (слоты JSON).
- **Статы/прогрессия (`T-STATS-REV01`):** STR/DEX/INT, `StatsToFlat(tier)=tier*5+10`, effective stats (base+equip+multipliers), XP за бой/диалоги/торговлю/крафт/добычу/пилотирование; вклад STR → HP/скорость добычи, DEX → попадание/криты/кулдауны, INT → соц-навыки/крафт/знания/антигравий; персист `character_{id}.json`.
- **Знания:** 4 типа (фракции/NPC/навыки/рецепты) + «Заводы VEIL» (`knownFactories`, proximity ≤500 м, `UnlockVeilFactory=57`); `KnowledgeManager`, `KnowledgeLossConfig` (потеря при смерти; skill=0 ADR-7), `KnowledgeRevealTrigger`, `KnowledgeToast`; T-QKN01 — серверный трекинг, честные unlock, fallback-диалог, broadcast наград, FO-сдвиг карты/домов; часть условий-заглушек всегда false.
- **Инвентарь/экипировка:** Inventory v2 (1000 слотов, стаки, вес, pickups), `EquipmentServer/World/ClientState` (13 слотов, 3 категории), `WeaponItemData`/`Clothing`/`ModuleItemData`, `EquipSlot`, визуальные маунты (оружие в правой руке, скиннинг башмаков/ног/кистей, зеркальные пары брони), 3D-визуал пикапов (20 low-poly архетипов), дроп на поверхность/пол, `CharacterEquipmentVisualApplier`.
- **Кастомизация:** M/F, 6 типов тела, 2 причёски, кожа/глаза/одежда, `AnimatorOverrideController`, save `customisation_{id}.json`, `CustomisationWindow` + CN-панель.
- **Компаньоны:** 2 базовых (летающая сфера id 2166, наземный краулер id 2167) + 20 mid-poly (Blender, анимации частей, процедурное аудио/VFX), 2 архетипа, редкость, вариации, бонусы персонажу/кораблю, прогрессия (12 `.cs`), `CompanionBench` (тип станции 5), 20 рецептов, `companions_{id}.json`, 60 аудиоклипов.

### 5.4 Экономика, крафт, торговцы

- **Рынок:** `TradeWorld`/`MarketState`/`MarketServer`/`MarketTimeService` (тик 300 с, множитель 0.1×…100×), 72 `MarketZone` (через `ZonePollHub`), цена `base × (1 + demand − supply) × event`, клампы `[0.5×, 5×]`, half-life 1800 с, 5 вкладок MarketWindow + CN-секция; 74 `MarketConfig` (Himalaya 59, PRIMUM/фермы и др.), 143 товара; T-MKT-PRICE01 — канонические цены/комиссии/ассортимент, рынок Free Traders на мегаферме, инвариант «продажа > скупка» 113/113.
- **Контракты:** `ContractServer/ClientState/World`, `ContractCatalog`, `ContractDebt`, `ContractRuntimeStore`; lifecycle board → active → completed; Receipt flow Accept → Claim Cargo → Transport → Submit; серверная проверка владельца/груза/точки/корабля, rollback; **72 точки** (все фермы), дистанционный срок, живой таймер (эффективный остаток + тик 1 с), квест-цели `AcceptContract`/`CompleteContract`, долг/расписка, миграция сейва; `contracts.json`/`markets.json`.
- **Экономика (`docs/world/economics/`):** аудит 143 товара / 79 рынков / 20 NPC-судов; нормативы; 1000-дневная симуляция: baseline −1,23 млрд CR → tuned +10,30 млн CR (2 404 рейса); 20 NPC-судов классов, stable GUID кораблей (`ShipEconomyIdPatcher`), досборка рынков догруженных сцен, миграция markets 1→2, репутационные цены.
- **Крафт GT01:** 622 предмета, **3 354 `RecipeData`** (3 306 GT + 46 легаси; спека 622/3 308), **13 станций** (6 легаси: CraftingTable, Shipyard, Forge, Loom, Alchemy, CompanionBench; 7 GT: Crusher, Smelter, FormingPress, Lathe, Wiremill, Assembler, ChemicalReactor), 7 чертежей-предметов, OR/ANY-слоты, химия, molten/IL-тиры, `CraftingQualityEngine` (INT-качество/прогноз), `CraftingWorld/Server/ClientState`, one-screen `CraftingWindow` + CN-интеграция, `CraftingStationAudio`/`StationMechanismAnimator`, `CraftingContentBuilder`/`GT01PilotContentBuilder`/`RecipeAuditAndRepair`; 7 GT-станций у мастерской Миры; **skill-гейт — Phase 2 заглушка** (гейт только INT).
- **Торговцы/кузнецы:** **80 именных торговцев PRIMUM** (фракции guild/free-trader/villager, модели по полу, личные таблицы, 80 диалогов, 81 `Npcs/Merchants`), **20 кузнецов** (`Blacksmiths` 20, 20 `BlacksmithConfig`, 20 диалогов), магазин в диалоге (вкладка «Товары»), sell-all тестовый, репутация +0,1 (торговец) / +0,2 (кузнец) за 100 CR, цены **−75%…+100%**, отказ при отрицательной репе; кузнец-апгрейд на `ItemVariation` (Bronze/Steel/Composite/Antigrav, две формы оплаты), side-by-side UI «Диалог+Торговец+Кузнец».
- **Item Variation (`T-VAR01`):** детерминированный генератор (`ItemVariationGenerator` SplitMix64, профили, редкость/качество/статы/цена/durability), Editor-окно, Server API, JSON-кэш `ItemVariationInstances`, self-test; используется кузнецом и прогрессией компаньонов; в `PickupItem`/`LootTable`/магазины не подключён.
- **Обменник ресурсов:** pickable ↔ boxed (100:1), 4 вкладки, `ExchangeServer/World/ClientState`, 4 курса (`DefaultExchangeRate`); `ExchangeCompletedEvent` даёт INT XP.

### 5.5 Мир, NPC и контент

- **PRIMUM:** город (10 811+ коллайдеров, 2 363 двери, 2 087 источников света, 534 маркера домов, HLOD 5,41M→267k), 2 069 домов StwFill с адресными пластинами, 50 зданий Steamworks (190 `MECH_*`, 65 дверей, 30 WAV, 1 255 MeshCollider), 100 городских пропсов; 80 торговцев, 20 кузнецов, толпа PRIMUM 100 + 76 фермерских.
- **Steamworks-район:** 6 категорий зданий (жилые/производство/металлообработка/гражданские/инфраструктура/торговля), LOD1 50 зданий, генератор кварталов `StwFill` (сетка/извилистые/кольца/смешанный, 36/36 кварталов, буквы A–N), механизмы/движущиеся части, эмбиент/аудио.
- **Фермы:** 4 ручные (0-2 Timber, 0-3 Rice, 0-4 Cereal, 0-0 в сцене) + `FARM_MEGA_REFINERY_1` + **60 `FARM_GEN`** (59 Himalaya + `Primium_farm_gen_01`); процедурный генератор `FarmGenerator` (seed, 9 специализаций, новые постройки, LOD1/Box-коллайдеры, пады, торговцы, толпа); `Farm_parts` 47/FarmParts 18; **адаптивные опоры** `PlatformSupportTruss`/`FarmSupportsV2` (2 276 ассетов `Generated/Supports`), опоры PORT_V3, `FarmSupportCard`; **HimalayaEast**: 59 ферм на башнях, 826 жителей `GENERATED_FARM_CROWD`, 59 станций, паромы Branch_1..10, навмеши, FO-бейк; **T-FARMLIGHT01** — 4 845 ламп в 60 префабах, пул 6 982 источника, группа ALIC.
- **Генератор шахт (T-MINE-GEN01/02/02a/02b):** `Mining_parts` 23 префаба + 4 сайта `MINE_SITE_*`; глубокий ствол 150 м (10–300), грот `PM_MINE_GROTTO_ROOM` 10,17×5,46×10,18, лифт со стартом сверху (2 остановки, 4,4/7 м/с, задержка ворот 0,9 с), вагонетка, рельсы, вызов лифта, `MiningPartsColliderValidator`, вырезание дверного коллайдера ствола, Fall-анимация на подъёме (`_onPlatform`); строгие инструменты (кирка/топор/геологический молоток) у Миры/Игнатия, звуки по материалам.
- **Промышленные станции/сооружения:** 4 варианта `VeilFactory` (A/B/C/D; 39 заводов в сцене, Y 650–1 125, 867 коллайдеров), **50 LifeSupport** (101 движущаяся деталь, 9 VFX-наборов, 18 WAV), воздухоочиститель (`AirPurifier`), водоочиститель (`WaterPurifier`, 21×18×21 м), накопитель воды (`WaterStorage`, 26×20×16 м), башня-тарелка `SatelliteDish` (~256 м), 10 башен связи `CommTower` (127–163 м, LOD, генеративный спавн ≥650 м), рельсовый `DockCrane` (32 м), ветряк-мельница v3 (42,9 м, ротор 32,6 м, 33 170 tris, молнии/аудио), LOD1 40 станций (`STN_HLOD_L1`).
- **Глобальная вода T-WATER01–06:** SEA = 450 м, ремап террейна (600/4400→0/5000), 55 котловин (~2,7% суши), `GlobalWaterSurfaceController` (unlit плоскость-follower, квант 200 м, `GlobalWaterUnlit.shader`), FO-хук `RefreshWaterPlane`/`WaterShifted`, заводы/башни ≥650 м, руины 496/496 ok, `deathY=0`.
- **Облака/погода:** Cloud Ocean 3.0 + v4 (dual-HG, Beer-Lambert/powder, coverage/form/detail/stable, half-res RGBA16F + bilateral upscale, temporal reprojection, sun-space self-shadowing + god rays, de-flicker) + 3.5 (шторма: автоспавн, keep-out, молнии, турбулентность, FBM/seed, far LOD, рост геометрии 0.07→1 за 16 с, стаггер 7 с, шаг марча); `CloudManager`, `VolumetricCloudsRenderFeature`, `StormCellDirector`, `CumulonimbusManager`, `VeilSystem`/`VeilRaymarch*`/`HorizonVeilRenderer`.
- **Атмосфера:** луна (`MoonController` + `MoonSkyRenderFeature`, фазы, окклюзия по глубине), 24 созвездия + «Звёздочёт», 5 фаз дня/ночи + календарь/сезоны/температура, процедурный снег (`SnowAccumulationController` 10 Гц, `SnowOcclusionMap`, `SnowOverlayRenderFeature`), ветер (`WindManager`, `ShipWindZone`, `SplineWindZone`, `WindVisualStreaks`), `ServerWeatherController`.
- **Провода T-WIRE01:** визуал без физики: `CableNetwork` (сеть = один компонент с массивами точек/пролётов), `CableGeometryBuilder` → чанк-меши `WIRE_CHUNK_x_y` (200 м), `CableRibbon.shader`, 3 `CableProfile` (Rope/Cable/Wire), толстые жгуты (per-vertex thickness, spread, per-run overrides, мультиселект, хаотичная скрутка), `CableWireSparks` (молнии/треск), Cable Studio (`CablePainterWindow` — кисть/точки/правка/связи/соединение), 3 сети/22 чанка в сцене.
- **Воксельная шахта:** см. §5.6.
- **Квесты/диалоги/NPC:** 907 квестов (7 базовых + 900 NPCPool), 1 134 `NpcDefinition`, 1 132 `DialogTree`, 100 торговых столов (80 + 20 кузнецов), 10 фракций; `QuestWorld/Server/ClientState`, `DialogTree`/`DialogWindow` (CN-секция), `QuestTracker`, `QuestToast`, `QuestDatabase`, `NpcController`, CSV-импорт/экспорт, `NpcQuestBuilder`/`NpcDialogueBuilder`, редакторы графов; 900 NPC-квестов: 100 цепочек × (l1–l5 → m1–m3 → h1), 500/300/100, 200 корней, 5 гильдий ×180, 300 предметных, 2 ветки провала, награды CR/репутация/INT XP, роли на 1 121 NPC; 1 132 диалога покрывают 1 133 NPC (8 CSV-семейств).
- **Толпа:** PRIMUM 100 + фермерские 76 + 826 `GENERATED_FARM_CROWD` = 1 002 в пуле; стриминг 62 раскладки / 2 848 записей (кольца 60/180 м, пул 96 аниматоров / 256 реплик, 36 аниматоров-бюджет, ленивое создание 2 мс/кадр); бой/диалог: `CrowdHitProxy`, промоут в бойцов (бюджет 8, лиза 15 с, лиш 35–50 м, 6 м/с, предикт), смерть/репутация −2/−20, труп 2,5 с, агро-флаг, таргетинг по ближайшей видимой цели; `T-JITTER-NPC` — PASS 29.11.
- **Админка F12:** выдача предметов (фильтры/поиск/скролл, `AdminItemCatalog`), кредиты, вкладка «Статы» (тиры STR/DEX/INT), телепорты на 5 ферм / мегаферму / 59 HimalayaEast, «Wipe: Шахта», «Открыть все рецепты», вкладка «Тесты» (`NeedToTestParser` — читает `global_needtotest` из git); **RPC админки без проверки привилегий** (MP-P0).

### 5.6 Воксельная шахта (T-VOX)

- Отдельная сцена `MineScene_0_0`; общий мир (seed + журнал дельт, late-join снапшот), блок 1×1×1 м, чанк 16³; ядро `VoxelMine/Core` (9 файлов: генератор потенциала, GT-жилы, reveal, обвалы, `VoxelLight`, `VoxelShape`, `VoxelBeamSnap`, `VoxelHash`, `VoxelBlockId`); рантайм 17 файлов (`VoxelWorldHost` NetworkObject — журнал+seq, валидация копки/балок/модулей, дропы, broadcast, снапшот; `VoxelMineWorldView`, `VoxelChunkView`, `VoxelMesher`, `MinePortalService/Interactor/Anchor`, `PortalPairRegistry`, `PortalCoordinateMapping`, `VoxelMineConfig`, `VoxelMineSaveStore` (`VoxelMine.json` v2), `VoxelMineSfx`, `VoxelMineLighting`, `VoxelMineBlockFx`, `VoxelMineModuleCatalog/Instance`).
- Контент: 10 активных жил + 3 disabled (diamond/redstone/platinum), 20 тестовых сидов, камни-индикаторы, формы клетки (Full/BeamX/Y/Z/Slab/Corner), mesh-модули (Ящик, Бочка, Рельсы 4 м, Упор рельсов), предметы «Камень» (2954), «Каска с фонарём» (2955), «Поясной фонарь» (2956), тёмный SSAO-рендерер `ProjectC_URP_Renderer_Mine`, свет 0..15 + emissive-руды + пул 4 point-света, прогресс разрушения/VFX (`VoxelBreakOverlay`), звук по материалам + `voxelMineVolume` в F11, респавн у mine-якоря, снос сейва.
- **Гейт:** сцена не в билде/dormant до `T-VOX10` и `T-VOX11`; Play Mode NOT RUN; T-VOX20d/33/34 открыты; электрика T-VOX40–45 после 0.3.x; атлас T-VOX30b отменён.

---

## 6. Контент и ассеты (файловая система)

### 6.1 `Assets/` верхний уровень

- `_Project` — 38 078 файлов / 4 083,9 МБ (основной контент); `Generated_Models*` (7 папок, 1 787 FBX, ≈8,5 ГБ), `Generated_Images` 589 png (729 МБ), `Aura` 221 файл (Cloudy Navigator + PCMM), `Kevin Iglesias` 1 245 файлов (сторонние анимации), `Screenshots` 150 png, `Editor` 126, `Graphy`, `TextMesh Pro`, `AddressableAssetsData`, `Audio` (15 mp3), `CloudGenerator`, `UI Toolkit`.
- Всего `Assets/`: ≈64 тыс. файлов, ≈15,5 ГБ (вне `Assets`: `Tools/Blender` 5 655 файлов / 2,53 ГБ).

### 6.2 Сцены и префабы

- Сцены: `BootstrapScene` (0,26 МБ, бинарная), `WorldScene_0_0` (**26,83 МБ**, бинарная Mixed; бэкапы 716/705/109 МБ рядом), 23 заглушки `WorldScene_X_Z` (~0,04 МБ), `MineScene_0_0` (0,01 МБ), `UIv2Sandbox`, `_Recovery/0.unity`, 5 демо Kevin Iglesias.
- Префабы 958 (в `_Project/Prefabs` 867): **City 210** (`PRIMUM_CITY`, `PRIMUM_CITY_BAKED`, `Farms` 64 [4 ручные/мега + 60 Generated], `props` 100, `Colliders` 18, `Doors` 12, `Lights` 7, `Port` 6, `Supports` 1), **Equipment 169** (броня), **Items 89** (Weapons 37, PickableModels 35 вкл. `PF_Item_Stone`, Gadgets 16), **Ships 87** (20 именных + «Гигант» + 4 базы, `Паромы` 2, `Modules` 49, `Supplies` 12), **Stations 85** (LifeSupport 50, Crafting 13, CommTowers 10, VeilFactory 4, Parom 2, AirPurifier/DockCrane/SatelliteDish/WaterPurifier/WaterStorage/WindTurbine), **Steamworks 50** (Residential 10, Production 10, Metalworks 7, Civic 9, Infrastructure 9, Trade 5), **Companions 47**, **Farm_parts 47**, **Mining_parts 27** (23 `PM_MINE_*` + 4 Generated), **NPC 27** (Мира, шаблон толпы, 4 FarmMerchant, 20 капитанов), Docking 4, AI 3, NPC_ZONES 3, FloatingOrigin 1 (`NetworkPlayer_GlobalPilot`).

### 6.3 Графика, шейдеры, аудио

- **Материалы:** 657 `.mat` (395 в `_Project/Materials`, 236 добавлено в диапазоне): Armor 84, Weapons 37, LifeSupport 23, Gadgets 16, DockCrane 12, Ship 10/12, Companions 10, WindTurbine 7, VeilFactory 6, Wires 5, Supports 3, WaterPerifier/AirPerifier 3, и др.
- **Шейдеры:** 39 кастомных `.shader` в `_Project` (28 в `Shaders`: VolumetricClouds, PrimumHlod/Impostor, MoonLunarPhase, SkyboxBlend, SnowOverlay, ConstellationLines, Stars, AirPurifierPuff, VeilSmokePuff, **CableRibbon** (Wires), CloudSphere, DistantCloud*, DistantFocus, EarthCurvature, EdgeDetection(+Mask), **GlobalWaterUnlit**, OcclusionDither, ProceduralSteel, TargetOutline, VeilRaymarch(+Mesh), VeilShader, **VoxelBreakOverlay**, WaterRibbon; + Resources/Wind/WindStreak, StormLightning, Art/8, UIv2/1); 26 `.shadergraph` (процедурные материалы `M_PC_*`). Renderer features: VolumetricClouds, EdgeDetection, DistantFocus, SnowOverlay, MoonSky.
- **Текстуры:** `_Project/Textures` 23 файла (20 `Cloud-*.png`, `BlueNoise64`, `T_Companion_SoftDot`, `T_AIRP_PuffSoft`, `T_VEIL_SmokeSoft`), 202 иконки `UI/Icons`, `FarmSupportCard.png`; всего в `Assets` 2 045 png / 270 jpg.
- **Арт/FBX:** `_Project/Art/Models` 357 (Primum 83 / 657 МБ, Ships 70, Stations 63, Steamworks 54, FarmParts 47, MiningParts 16, Peaks 14, RuinsGen 5, DockPad 4), `_Project/Models` 9 исходников (80,9 МБ), `_Project/Generated` 3 241 ассет (Supports 2 276, StwFill 194, Armor 157, Fences 272, HLOD 30, Ships 99, Steamworks 51, FarmParts 48, Stations 41, Wires 22, MiningParts 20, Roads 11, EdgeBaked 9, WaterPurifier 2); `Tools/Blender` — Blender-скрипты/исходники/бэкапы.
- **Аудио:** 495 клипов `Resources/Audio` (Ambience 230: Voices 128, Metal 48, Port 35, City 15, Ships 3, Wind 1; Machines 118; Player 71: Sfx 17, Voices 42, Breath 12; Gather 34; Ship/Altitude 14; Crafting 12; UI 9; Music 7), 60 клипов `Audio/Companions`, `ProjectMixer.mixer`, `AudioMixProfile.asset`.

### 6.4 Данные (ScriptableObject/ассеты)

| Группа | Кол-во | Примечание |
|---|---:|---|
| `ItemData` (`Resources/Items`) | **2 026** | 1 652 корень (1 627 `Item_*`), 300 QuestItems, Companions 23, Q001/Module/Weapons/Clothing и др. |
| Рецепты (`Resources/Crafting/Recipes`) | **3 354** | GT01 + легаси; 13 станций (`Resources/Crafting/Stations`) |
| Скиллы (`Resources/Skills`) | 75 | 25 боевых/прочих + 50 социальных |
| Экипировка (`Resources/Equipment`) | 192 файла | Clothing/Armor 88, Blacksmith 51, Weapons 35, Gadgets 16, Modules 2 |
| Вариации (`Items/Variation`) | 12 | T-VAR01 |
| Торговые товары (`Trade/Data/Items`) | 143 | +3 Trade-конфига |
| NPC (`Quests/Data/Npcs`) | **1 134** | GeneratedFarmCrowd 826, PrimumCrowd 100, Merchants 81, PrimumFarmCrowd 76, Blacksmiths 20, Ships 20, Q001 6 |
| Диалоги (`Quests/Data/Dialogs`) | **1 132** | GeneratedFarmCrowd 826, PrimumCrowd 100, Merchants 80, PrimumFarmCrowd 76, Captains 20, Blacksmiths 20, Named 1 |
| Квесты (`Quests/Data/Quests`) | **907** | 7 базовых + 900 `NPCPool` |
| Торговые столы (`Quests/Data/Merchants`) | 100 | 80 торговцев + 20 Blacksmiths (`Blacksmiths` 20) |
| Всего `Quests/Data` | **3 294** `.asset` | 41,9 МБ |
| Рынки (`Trade/Data/Markets`) | **74** | Himalaya 59, Primium/Primium_farm/Mega/Test, Quartus/Secundus/Tertius + дороги |
| Docking-данные (`Docking/Resources/Data`) | 79 | 59 `DockStation_Himalaya_*` + фермы/города + `DockPadLayout_*`, `DispatcherVoiceLines_Default` |
| Модули кораблей (`Data/Modules`) | 50 | +49 префабов `Prefabs/Ships/Modules` |
| NPC CrowdLayouts (`Data/NPC/CrowdLayouts/WorldScene_0_0`) | 62 | 2 848 записей |
| Воксельная шахта (`Data/World/VoxelMine`, `Resources/World/VoxelMine`) | 5 + 4 | `VoxelBlockCatalog`, `VoxelMineConfig(+Spike)`, `PortalPairRegistry`, `PortalFrameMat`; `VoxelMineModuleCatalog`, `VoxelStone.mat`, `Light_HelmetLamp`, `Light_BeltLamp` |
| Кабели (`Data/World/Wires`, `Generated/Wires`) | 3 профиля + 22 чанка | 3 сети (`Кабели_1957c555` 11, `_fcf1114e` 9, `_a67a5cc4` 2) |
| Заборы (`Data/World/Fences`) | 2 | `FT_Fence_Bar_Steel`, `FT_Fence_Brick_Block` |
| Биомы/массивы/террейн | 5 / 5 / 5 | + 4 бэкапа TerrainData, `WorldData.asset` |
| Погода/календарь/день-ночь/ветер/облака | 1 / 2+7 / 5 / 6 / 4 | Calendar, DayNightProfile/ConstellationData/фазы/Volumes; WindZones 5, AltitudeCorridors 6, Clouds 4 |
| Лут/ресурсы/AI/статы/бой/обмен | 20 / 13 / 13 / 4 / 4 / 1 | Captains loot, ResourceNodes, AI/Stats/Combat/Exchange |
| Локализация (`Settings/Localization`) | 50 | Shared Data + 49 таблиц (9 локалей × 4 + дубли) |

### 6.5 UI-ассеты

- 202 иконки в 18 папках (`UI/Icons`: Actions 3, Categories 11, Classes 13, DamageTypes 5, Debt 5, Disciplines 5, Factions 15, Knowledge 4, Map 4, ModuleTypes/Slots 4, Objectives 8, RecipeCategories 5, Relations 3, Services 6, Skills 4, Slots 10, States 6, Stats 3, Status 11, Types 6, Generated 34 `PF_Item_*` и др.).
- 34 UXML / 37 USS: старые окна (`Resources/UI`, `Trade/Resources/UI`, `Quests/Resources/UI`, `Docking/Resources/UI`, `UI/Resources/UI`, `Ship/UI`, Crafting) + UIv2 (16 uxml/18 uss, 10 DS-компонентов: Avatar, Badge, Button, EmptyState, Input, Modal, Slider, TabBar, Toast, Toggle; 6 экранов Bag/Calendar/Home/MainMenu/Quests/Ships; Sandbox) + Aura CN (`CN_Window.uss`) и PCMM.
- 29 PanelSettings (21 `_Project` + 6 UIv2 + 2 Aura); `UITheme_Default.asset`, `GameplayAlphabet.asset`.

---

## 7. Документация, тесты и процесс

- **Документация:** 1 863 `.md` в `docs/` (архив 367). Ключевые новые папки диапазона: `docs/dev/npc_quests` (94), `docs/dev/gtnh` (59), `docs/dev/npc_dialogue` (24), `docs/world/sound` (22), `docs/world/economics` (17), `docs/world/global_water` (12), `docs/NPC_others_peacfull/crowd_brains` (11), `docs/world/voxel_mine` (9), `docs/dev/T-MPREV01_2PLUS_REVIEW` (9), `docs/dev/steamworks` (8), `docs/dev/FarmParts` (9), `docs/UI/{market-window-CN, repair-window-CN, Dialog-window-CN, pickup-notification}` (20), `docs/world/wiresandcabbles` (2), `docs/world/mining_generator` (4), `docs/pickble_items/variation_generator` (6), `docs/companions` (9+5), `docs/dev/T-WINDMILL01` (7) и др.
- **Ключевые точки входа:** `docs/world/floatingorigin/README.md` + `09S_NEW_CONTENT_PIPELINE.md` + `06AP`; `docs/world/voxel_mine/README.md`; `docs/world/wiresandcabbles/{README,AUTHORING}.md`; `docs/world/sound/README.md`; `docs/world/economics/README.md`; `docs/world/global_water/README.md`; `docs/dev/T-UI22_LIQUID_CLOUD_UNIFIED.md`; `docs/dev/T-GT01_R1_CLOSEOUT.md`; `docs/dev/T-MPREV01_2PLUS_REVIEW/07_CONSOLIDATED_PLAN.md`; `docs/dev/ITERATIONS.md` (763 строки, живой журнал, но не хронологичен); `docs/dev/global_needtotest/` (3 файла).
- **Тесты:** Unity Test Framework подключён, но **собственных тестов нет**: `Assets/_Project/Tests/` и `UIv2/Tests/` пусты, тестовых `.asmdef`/NUnit-тестов нет. Фактические «тесты» — ~40 `Validate*` в `Editor/FloatingOrigin`, бенчи `Editor/Culling`, `CompanionSelfTest`, `PrimumCrowdAudit`, `MotionBricksGuardSelfTest`, `QuestDebugVerify`, `NeedToTestParser`, harness-проверки ядра VoxelMine/эдиторов в Edit Mode. CI — только деплой `docs/` на GitHub Pages.
- **Процесс:** агенты не запускают Play Mode/Test Runner/Build (`manual-playtest-only`, `dont-start-play`); в доках и коммитах повсеместно «Compile 0 errors; Play Mode NOT RUN / runtime за владельцем». Ручные проверки копятся в `docs/dev/global_needtotest/` (201 открытый `[ ]`, 0 закрытых; не пополнялись с 06.11.2026), а новые чек-листы 0.3.x разбросаны по отдельным докам (T-PERF69/70, voxel_mine/07, global_water/08, economics/04–05, T-UI22, T-GT01_R1_CLOSEOUT, T-PERF70_SUMMARY).
- **Журналы:** `docs/world/optimization/ITERATIONS.md` — последняя запись T-PERF28 (30.11); T-PERF29–70 — в `docs/dev/*.md` (не сведены). `docs/dev/global roadmap/GLOBAL_ROADMAP.md` — ревизия 1.0 от 07.08.2026 (v0.1.0), не отражает 0.2.x/0.3.0. `docs/gdd/GDD_INDEX.md` — v1.1/04.08.2026.

---

## 8. Матрица зрелости на 0.3.0

**Обозначения:** ✅ — код/контент и Edit-Mode проверки (runtime за пользователем); 🟡 — код готов, Play Mode NOT RUN/частично; 🔄 — частично/идёт; ⚠️ — блокер/не готово; ⏸ — отложено/после 0.3.x.

| Направление | Статус | Кратко |
|---|---|---|
| Крафт GT01 (622 предмета / 3 354 рецепта / 13 станций / 7 чертежей) | ✅/🟡 | 622/622 достижимость, 0 ошибок; Play Mode NOT RUN; skill-гейт Phase 2 |
| Воксельная шахта (26+9 `.cs`, `MineScene_0_0`) | 🟡 | Код готов; dormant до T-VOX10/11; runtime NOT RUN; T-VOX33/34/20d |
| Звук T-SOUND01–18 (555 клипов, F11) | ✅/🟡 | Стек+контент; Play Mode NOT RUN |
| Cloud Navigator + T-UI22/21/23 | ✅/🟡 | CN на P, legacy выкл., все окна Liquid Cloud, тосты, радиальный HUD; runtime NOT RUN; P2-долги |
| Бой/знания/квесты (T-CB20, QKN01, KNFACT01) | 🟡 | Серверные гейты/hit-moment/бродкаст; анимации скиллов placeholder; Play Mode NOT RUN |
| NPC-квесты 900 + диалоги 1 132 | ✅/🟡 | Валидация 0/0, независимый аудит принят (1 major+P1 minor); Play Mode NOT RUN; часть контента в .gitignore |
| Stats-rev01 + 50 соц-навыков | 🟡 | Код+ассеты; Play Mode NOT RUN |
| Экономика 2.0 + контракты (143/79/20, 72 точки) | ✅/🟡 | Симулятор/код; Play Mode NOT RUN; MP-идемпотентность P0/P1 |
| Фермы/Гималаи/опоры/генератор шахт | ✅/🟡 | 59 ферм, 826 жителей, 60 FARM_GEN, 2 276 опор, 4 сайта 150 м; T-FARMLIGHT01 6 982 света — риск; NOT RUN |
| Steamworks + StwFill (50 зданий, 2 069 домов) | ✅/🟡 | Blender/Edit проверки; NOT RUN |
| Промышленные станции/пропсы | ✅/🟡 | 50 LifeSupport, 39 VEIL, ветряк v3, очистители, тарелка, кран, 10 башен связи, 100 пропсов, LOD1; NOT RUN |
| Корабли/модули/пады/ALT/паром | ✅/🟡 | Штурвал, 49 модулей, 20 капитанов, 71 пад, ALT, радио, «Гигант»; NOT RUN; кастомизация корабля не начата |
| Экипировка/оружие/пикапы | ✅/🟡 | 76 брони, 53 префаба оружия, 20 архетипов пикапов; NOT RUN |
| Торговцы/кузнецы/Variation | ✅/🟡 | 80+20, репутационные цены, кузнец-апгрейд; Variation не в loot/pickup; NOT RUN |
| Толпа PRIMUM | ✅/🟡 | Стриминг 2 848 записей, пулы, бой/диалог; JITTER PASS; в MP полу-боевая (P0-4) |
| Облака/атмосфера (v4+3.5, луна, созвездия, снег, ветер) | 🟡 | Шейдеры/compile; визуал/GPU/Play Mode — за пользователем |
| Глобальная вода (SEA=450) | 🟡 | Ремап/плоскость/правила/руины 496/496; Play Mode NOT RUN; без плавания/рефлексов/рек |
| Cable Studio / провода | ✅/🟡 | Визуал v1 + жгуты/per-run/мультиселект/скрутка; без физики/фурнитуры/автозаполнения; NOT RUN |
| Компаньоны | ✅/🟡 | 2+20, прогрессия, 20 рецептов; NOT RUN |
| Производительность T-PERF26–70 | 🔄 | Сцена 716→26,8 МБ, PRIMUM baked, crowd-стриминг, снятие спайков; Play Mode NOT RUN; вход/выход Play не сокращены; диета отложена |
| Floating Origin | 🔄 | Живой хост-F8/F9/авто, каталог 313 missing=0, 09S-пайплайн; `NOT_READY`; `Respawn_Default` в воздухе; MP P0/P1 |
| Мультиплеер 2+ клиента | ⚠️ | Только аудит T-MPREV01; чистый клиент не стартует, посадка/FO/админ/pickup/транзакции/сцены — открыты |
| Тесты/CI | ⚠️ | Своих тестов нет; только Edit-валидаторы/бенчи; CI только GitHub Pages |
| Документация/версии | 🔄 | 522 новых файла; README/план/changelog синхронизированы этим обновлением; bundleVersion 0.1.0, GLOBAL_ROADMAP/GDD устарели; global_needtotest не пополнялся |

---

## 9. Блокеры и риски (кратко)

1. **Мультиплеер (T-MPREV01, П0):** pure client не стартует (`PrepareGlobalMotionStart(Client)` yield break); посадка на корабль чистого клиента мертва; FO считается только от хост-игрока, клиентский handler неполон, late-join без кумулятива, scope только `WorldScene_0_0`; толпа — смерть/урон видит только хост; админ-RPC без привилегий; pickup/drop/chest — Everyone-RPC без атомарности/идемпотентности; admission движения `_ => true` после выхода с корабля; NT кораблей не ServerAuthority; сцены без серверной координации, `unloadDistance` 10000 → thrashing, 8 сцен `X_4/X_5` выключены/отсутствуют; транзакции экономики/экипировки нетранзакционны; модули/груз при late-join без снапшота, `cargoDetail` broadcast всем.
2. **Проверка пользователем:** все новые системы — Play Mode NOT RUN; 51 новый `.md` содержит «NOT RUN»; `global_needtotest` не пополнялся с 06.11 (201 открытых, 0 закрытых).
3. **Floating Origin:** `runtimeRebaseReadiness = NOT_READY`; `Respawn_Default` в воздухе; `Physics.WriteColliderPoses` 499 мс; 19.12-фикс каталога не проверен хостом.
4. **Воксельная шахта:** релизный гейт T-VOX10/11 (dormant); T-VOX20d/33/34; электрика после 0.3.x; `MineScene_0_0` не в git.
5. **Производительность:** вход/выход Play остаются долгими (десятки секунд); отложены диета `HimalayaEast_Generated`/StwFill, `EnterPlayModeOptions` (ProjectSettings — нужно одобрение), ленивый `ItemRegistry` (−7 с), flat-бейк префабов, `Physics.WriteColliderPoses`, `ShipDeckNav` AddNavMeshData, `MinePortalService.BuildWorld`, `Canvas.SendWillRenderCanvases`; риск цены пула 6 982 источников после T-FARMLIGHT01.
6. **Крафт GT01:** skill-гейт Phase 2; ручной путь новичка/станции/F8-F9; temp-генераторы спеки; архивный стенд; 58 рецептов с дублями выходов; 21 предмет компаньонов без visualPrefab; `.meta`/gitignore-риск чистого клона.
7. **NPC-контент:** 1 остаточный major (`npcq_c014_l4/witnessFailText`) + P1 minor; недостижимая нода `unlocked_all` у Игнатия; Зипун делит дерево с Мирой; заглушки условий (`KillEntity`/`CargoHasItem`/`PlayerInZone`/`WasNodeVisited`); нет маркера цели на карте, hotkeys 1–9, награды в журналах, поиска по знаниям.
8. **UI:** T-UI22 P2-долги; два шрифта; «настоящий blur» отклонён; SkillTree в Bootstrap «визуально развалено, NOT RUN»; остатки MCN #10/#12/#14/#15; DTO без версии; валидатор квестов не знает новых целей.
9. **Контент/ассеты в gitignore:** `Data/Quests`, `Resources/Items` (частично), `Data/Npcs`, `WorldScene_0_0.unity`, `MineScene_0_0.unity`, префабы/аудио/текстуры — на чистом клоне требуют Lore/локальных артефактов или пересборки билдерами/CSV; это известный риск воспроизводимости.
10. **Версии/доки:** `ProjectSettings.bundleVersion` = `0.1.0` (правка ProjectSettings — только с одобрения), `MainMenuWindow.cs` дефолт `"0.1"`; `GLOBAL_ROADMAP` (07.08, v0.1.0) и `GDD_INDEX` (04.08) устарели; `docs/world/optimization/ITERATIONS.md` на T-PERF28.

---

## 10. Вывод для дорожной карты

На 0.3.0 проект фактически **сильно опережает старую веху «Кор-визуал: корабли и окружение»**: помимо визуального наполнения (модели кораблей/модулей/станций, броня/оружие, фермы/Гималаи, Steamworks-квартал, вода/снег/луна/облака) закрыты крупные игровые пласты из будущих вех — переработка крафта (GT01), воксельная шахта, 900 NPC-квестов и 1 132 диалога, звуковая система (T-SOUND01–18), Cloud Navigator как единый UI-хаб (T-UI22), экономика 2.0 и контракты, компаньоны, соц-навыки/статы, производительность T-PERF26–70. При этом игра остаётся **однопользовательской/хост-ориентированной**: мультиплеер на 2+ клиента не работает (T-MPREV01), Play Mode-приёмка всего нового — за владельцем, а Floating Origin формально `NOT_READY`. Следующий критический фокус — не новый контент, а **верификация в Play Mode, разблокировка мультиплеера (T-MPREV01), снятие релизного гейта шахты (T-VOX10/11), сокращение времени входа/выхода Play и синхронизация версии/документации**.
