# T-PERF70: пакет оптимизаций по захвату 2026-12-18_06-48-23

**Тикет:** `T-PERF70` · **Дата:** 2026-12-18 · **Статус:** код применён, Unity compile — 0 errors; **Play Mode NOT RUN** (проверка за владельцем).

**Входные аудиты (read-only):**
- `docs/dev/T-PERF70_GAMEPLAY_AUDIT.md` — покадровый аудит 1455 gameplay-кадров + спайки загрузки/FO-rebase, 14 приоритетных правок.
- `docs/dev/T-PERF70_EXIT_LOAD_AUDIT.md` — аудит выхода из Play и загрузки `WorldScene_0_0`, диета объектов, разбор `Items.RegisterAll`, `MergePrefabs`, `PrepareAndStartHost`.

**Сцена/префабы/ассеты не менялись.** Все правки — только runtime-скрипты (+ новый `ZonePollHub.cs`); новых ассетов нет, бэкап сцены не требовался.

---

## 1. Что применено

### 1.1. Спайки загрузки мира, аудио и FO-rebase

| Правка | Файл | Что изменено | Ожидаемый эффект (оценка) |
|---|---|---|---|
| `CombatServer.RecoverExistingEntities` | `Assets/_Project/Scripts/Combat/Network/CombatServer.cs` | Вместо 4× `FindObjectsByType` по всей сцене — обход `NetworkManager.Singleton.SpawnManager.SpawnedObjects` (`GetComponentsInChildren<T>(false)`). Все 4 типа (`PlayerAttacker/PlayerTarget/NpcAttacker/NpcTarget`) — `NetworkBehaviour`, спавн-список их покрывает. | спайк f146 73.7 мс → <1–3 мс; то же на старте хоста |
| `DockingWorld.ScanExistingOccupants` | `Assets/_Project/Scripts/Docking/Core/DockingWorld.cs` | Вместо `Physics.OverlapBox` + `GetComponentInParent<ShipController>` на каждый хит — `ZoneActorSnapshot.Refresh()`/`Ships` и проверка позиции корабля в `BoxCollider.bounds` триггера; `ShipController` берётся с найденного `NetworkObject`. | спайк f147 36.2 мс → <1–2 мс |
| `DistantMetalAudio` | `Assets/_Project/Scripts/Audio/World/DistantMetalAudio.cs` | `Resources.LoadAll` (24 клипа разом) заменён на `Resources.LoadAsync` по 2 клипа за кадр (`Amb_Metal_City_01..N`, `Amb_Metal_Ship_01..N`, стоп по первому `null`). `WarmBank` удалён: `LoadAudioData()` вызывается сразу для каждого загруженного клипа, чтобы первый `PlayOneShot` не делал синхронный `SyncRequest`. | сняты 2×~259 мс (f498/499); спайк размазан на ~12 кадров на банк |
| `WorldAmbienceDirector` | `Assets/_Project/Scripts/Audio/World/WorldAmbienceDirector.cs` | `LoadVoiceFolders` — вместо `Resources.LoadAll` на папку `Resources.LoadAsync` по 2 клипа за кадр (`Amb_Voice_<Folder>_01..N`, стоп по `null`); `LoadWorldClips` и announcements вызывают `LoadAudioData()` после загрузки клипа. | сняты ~20×~37 мс (f263..); голоса грузятся гладко |
| `WorldOneShotBudget` | `Assets/_Project/Scripts/Audio/World/WorldSfxPool.cs` | Убран «холодный кадр», пропускавший `Unloaded`-клип в `PlayOneShot`; теперь `Unloaded` получает `LoadAudioData()` и пропускается до готовности, `Loaded` играет сразу. | уходят синхронные ~5 мс на первый клип (`PlayOneShot` 188 мс/36 вызовов) |
| FO rebase: телепорт и кэши | `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionControlledRebaseSlice.cs` | `PublishNetworkTeleport` — через `SpawnManager.SpawnedObjects` + `PublishNetworkTeleportOne` (fallback — активные сцены); `ShiftCarryCaches` и `ClearShiftedParticles` — через `FindObjectsByType<T>(FindObjectsInactive.Exclude)` вместо `Resources.FindObjectsOfTypeAll`. Семантика фильтра `IsActiveParticipantComponent`/`IsContainedByRegisteredRoot` сохранена. | −60…−70 мс на каждый rebase (f1349); `Physics.WriteColliderPoses` 499 мс остаётся |
| `GlobalSceneNativeExecutor.SteadyProbeIntact` | `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalSceneNativeExecutor.cs` | Покадровая O(1)-проба больше не обходит `SceneManager`/`_prepared.Scenes`; полная проверка `InitialPreparedSceneSetIsIntact` выполняется в `Advance()` не реже 0.25 с. | −0.12…−0.15 мс/кадр; дрейф сцен ловится с задержкой ≤0.25 с |
| `GlobalMotionWorld.Update` | `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionWorld.cs` | `PrepareBaseline()` вызывается только для `!IsBaselineReady` (готовые актёры всё равно готовятся в `GlobalMotionPoseAdapter.LateUpdate`/`ApplyFixedPose` того же кадра). | −0.05…−0.10 мс/кадр |

### 1.2. Толпа, AI и покадровые директоры

| Правка | Файл | Что изменено | Ожидаемый эффект (оценка) |
|---|---|---|---|
| Кинематика толпы | `Assets/_Project/Scripts/World/Npc/Primum/PrimumNpcCrowdDirector.cs` | Дистанционный stride записи трансформа: `< fullRadius+25 м` — каждый кадр, `<130 м` — 1/2, далее — 1/3 (фаза по `recordIndex` относительно `Time.frameCount`). Позиция по-прежнему считается от абсолютного `now`. Rotation пишется только при `Quaternion.Dot < 0.999995` (~0.36°). `LateUpdate` передаёт позицию камеры стриминга. Также исправлен баг T-PERF69: убран `SetFloat(Speed)` до включения `Animator` (93 предупреждения `Animator is not playing an AnimatorController`), Speed ставится в `RefreshKinematicAnimators` при enable. | −50…−70% записей кинематики: `TransformChangeSystem`/`UpdateRendererBoundingVolumes`/`MeshRendererFinalizeUpdate` −0.5…−1.2 мс/кадр; лог чист от animator-warning |
| `NpcBrain` | `Assets/_Project/Scripts/AI/NpcBrain.cs` | `Update`: сначала таймер `_nextTickTime`, затем marker/`CanSimulateInCurrentCoordinates`; marker `MaintainOffMeshAgentPark` перенесён внутрь метода после таймера. `FixedUpdate`: ранние выходы до marker/FO-гейта для спящих наземных без палубных/carry-веток, выключенного carry/пустой маски и до таймера discovery. `Tick`: `distFromSpawn` считается только после sleep/wake. `UpdateAnimator` пропускает спящих. | −0.25…−0.45 мс/кадр редактор / −0.1…−0.3 билд |
| `LifeSupportMechanism` | `Assets/_Project/Scripts/World/LifeSupport/LifeSupportMechanism.cs` | Время/углы копятся как раньше, но трансформы роторов/заслонок/поршней/створок не пишутся дальше 120 м от камеры (`Billboard.ActiveCamera`, fallback `GameplayCameraProvider.GameCameras`, кэш 0.25 с). Статики сбрасываются через `RuntimeInitializeOnLoadMethod(SubsystemRegistration)` (важно при выключенном Domain Reload). Без камер (dedicated) поведение прежнее. | −0.1…−0.25 мс/кадр + меньше churn трансформов |
| `CityShadowBudget` | `Assets/_Project/Scripts/World/CityShadowBudget.cs` | Накопитель сдвига камеры `_cameraTravelSinceSweep`: полный проход по 53k записей с пакетным вычитанием выполняется только при reset или накоплении ≥1 м; иначе обновляется только срез 4096. Полный reset/teleport и `Restore()` сбрасывают накопитель. | −0.2…−0.3 мс/кадр |
| `SignDistanceCuller` | `Assets/_Project/Scripts/World/SignDistanceCuller.cs` | Снимок всех геймплейных камер (позиция/поворот); при неизменных камерах после завершённого полного прохода срез пропускается. Снимок/`_sweepCompleted` сбрасываются в `OnEnable`/`OnDisable`, при `sceneLoaded`/`sceneUnloaded` (новые вывески обязаны пройти срез). | −0.05…−0.08 мс/кадр |
| `StormCellDirector` | `Assets/_Project/Scripts/World/Clouds/StormCellDirector.cs` | Статические `Shader.SetGlobal*` — в `PushStaticStormGlobals` (Awake/OnValidate/`_staticGlobalsDirty`); массивы ячеек и `BroadcastStormIntensity` — 10 Гц (broadcast только при Δ>0.001); `UpdateFlash` гасит flash-вектор при окончании; debug markers не вызываются при выключенных; фокус — O(1) локальный игрок NGO (`SpawnManager.GetLocalPlayerObject()`), fallback `Camera.main`; `LoadFromEditorPrefs` взводит dirty. | −0.08…−0.13 мс/кадр + снят спайк `FindGameObjectWithTag` раз в 2 с |
| Пады | `Assets/_Project/Scripts/Docking/Stations/DockPadPlatformMover.cs`, `DockPadVisualMarker.cs` | Опрос `PadStateSync`/видимости — 8 Гц с фазовым офсетом по `PadId`; у `DockPadPlatformMover` интерполяция при `_animating` остаётся покадровой. | self 378 `LateUpdate` ~0.25 → ~0.04–0.06 мс/кадр |
| Зоны рынка/связи | `Assets/_Project/Scripts/World/ZonePollHub.cs` (новый), `Assets/_Project/Trade/Scripts/Network/MarketZone.cs`, `Assets/_Project/Scripts/Docking/Zones/OuterCommZone.cs` | `MarketZone` (72) и `OuterCommZone` (69) больше не имеют собственного `Update`; реализуют `IZonePollable.TickZonePoll(dt)` и регистрируются в общем `ZonePollHub` (один скрытый DDOL-хаб, сброс статик при SubsystemRegistration, чистка destroyed-объектов). Таймеры/интервалы зон не менялись. | −0.15…−0.20 мс/кадр + снята нативная диспетчеризация 141 `Update` |
| `ParomRoute` | `Assets/_Project/Scripts/World/Parom/ParomRoute.cs` | `AnchorsMoved()` вычисляется один раз за кадр и передаётся в `MaybeRebuildCables(bool anchorsMoved)` (раньше два обхода станций). | микроснижение (−0.03…−0.06 пакетно) |

### 1.3. Инвентарь/старт хоста — важное уточнение по `Items.RegisterAll`

Быстрый вариант из exit/load-аудита «ленивый `BuildCache()` без загрузки 1 916 `ItemData`» **не даёт −7 с в текущем виде**: проверено в Edit Mode через Unity MCP (`execute_code`, после `UnloadUnusedAssetsImmediate`) — один только `Resources.Load<ItemRegistry>("Items/Data/ItemRegistry")` загружает все **1 916** `ItemData`-ссылок (до обхода `entries`), то есть Unity загружает ссылки ассета сразу. Поэтому в этом батче сделаны только безопасные улучшения:
- `ItemRegistry.EnsureLoaded`/`SetInstance` не пересобирают кэш повторно (в логе старта был второй `[ItemRegistry] Loaded 1916 items`);
- `InventoryWorld.RegisterAllItems` — `HashSet<ItemData>` вместо O(P×M) вложенного обхода `_itemDatabase` по 23 `PickupItem`.

Реальное −7 с требует перепекания самого `ItemRegistry.asset` в лёгкий индекс (id → путь/метаданные) с ленивым `Resources.Load` по требованию — вынесено в отдельный тикет (средний риск, меняется контракт `GetEntries()`/`TryGetItem`, нужен Editor-бейк и аудит всех потребителей). В текущем батче ассеты не менялись.

---

## 2. Проверка

- **Compile (Unity MCP, Edit Mode):** после финального батча `refresh_unity` → `read_console` — **0 ошибок `error CS`**. Новых строк с устаревшим `FindObjectsSortMode` в добавленном коде нет (использованы overload'ы Unity 6); существующие warning'и проекта (CS0618 в других файлах и т.п.) не трогались.
- **Play Mode агент не запускал (NOT RUN).** Ни вход, ни выход, ни F8/F9, ни скриншоты не проверялись в рантайме.
- **Сцена/префабы/ассеты:** не изменялись; `ZonePollHub.cs.meta` сгенерирован Unity автоматически и, как все `.meta`, в git не входит (`.gitignore: *.meta`).

### Ручной чек-лист владельца (Play Mode)

1. **Старт/аудио:** войти в мир; в Console нет 93 предупреждений `Animator is not playing an AnimatorController`; голоса/металл появляются через 1–3 с без кадров >100 мс с `LoadVoiceFolders`/`DistantMetalAudio`/`LoadBankRoutine`.
2. **Спайки:** `CombatServer.RecoverExistingEntities` (старт и +1 с) и `DockingWorld.ScanExistingOccupantsDelayed` (стартово занятый пад: `EnterDocked`, маркер пада) — без спайков 30–70 мс; бой NPC/игрока и регистрация `attackers/targets` работают.
3. **Толпа:** дальние кинематик-тела 60–180 м в редакторе (14 fps) движутся с шагом 1/2–1/3 кадра, без рывка при переходе в полное тело у 60 м; F8/F9; `TransformChangeSystem`/`UpdateRendererBoundingVolumes` ниже; 0 animator-warning.
4. **FO rebase:** F8/F9 — `runtimeRebase` evidence `CarryCachesShifted`/`NetworkPublished` (pickups/npcs/teleported не изменились), NPC не телепортируются после сдвига; игрок/дропы едут с миром; `ClearShiftedParticles` чистит частицы.
5. **NPC/мир:** NPC на палубах/пароме и carry-платформах едут; спящие NPC просыпаются по урону/отношению; рынки (E/T у станции), лампы/платформы падов, шторм (рост/дрейф/молнии/вспышки), тени города при ходьбе и F8/F9, вентиляторы/заслонки у ближних и дальних сооружений; `ParomRoute` тросы перестраиваются при rebase.
6. **Диагностика/логи:** `RuntimeInitializeOnLoadMethod`-сбросы срабатывают при повторном входе в Play (Domain Reload выключен): зоны рынка/связи тикают, `LifeSupportMechanism` анимирует ближние механизмы, `ZonePollHub`-хост создаётся один раз.

---

## 3. Ожидания (честно)

- **Editor Play (захват 68.25 мс avg):** ≈ −2.4…−4.3 мс/кадр по аудиту, плюс снятие разовых спайков (f146 74 мс, f147 36 мс, f498/499 ~500 мс, f263.. ~20×35 мс, f1349 ~65 мс). Реалистичная цель среднего — **~63–66 мс**, p50 ~57–59 мс, p99 заметно ниже; **без** `Canvas.SendWillRenderCanvases` (2.2 мс, писатель не найден, нужен A/B владельца) и **без** `Physics.WriteColliderPoses` (499 мс в rebase).
- **Билд (60 fps):** ожидаемо −1.5…−3.0 мс/кадр (покадровые правки действуют и в билде; редакторные `EditorLoop`/`FlushMemoryCounters` в билде отсутствуют) + снятые однократные фризы загрузки/аудио.
- **Выход из Play / вход в Play:** этим батчем **не сокращается** — код не меняет число объектов сцены и `Temp/__Backupscenes/0.backup` (остаётся Deserialize 52.8 с + Integration 12.6 с + GC 8.4 с + teardown ≈40.7 с на выходе; вход 117.8 с). Рычаги — диета объектов (пилоты ферм/StwFill) и/или `EnterPlayModeOptions` (Reload Scene) по решению владельца; `ProjectSettings` не менялись.

---

## 4. Отложено / требует решения

| Пункт | Почему не в этом батче |
|---|---|
| Ленивый `ItemRegistry` (−7 с старта) | `Resources.Load<ItemRegistry>` сам загружает 1 916 `ItemData` (проверено probe); нужен Editor-бейк индекса id→путь и ревизия контракта `GetEntries()`/`TryGetItem()` — отдельный тикет, риск средний |
| Диета объектов: мерж статики `FARM_GEN_Himalaya_*` (59 ферм: 100k T / 43.5k MR / 43.7k коллайдеров) и StwFill (2 069 домов: 87.8k T / 60.8k MR) | Большой Editor-бейк с бэкапами, перебейкой навмешей (меню 11), FO-каталогом и визуальной проверкой; сцена не трогалась. План и оценки — `T-PERF70_EXIT_LOAD_AUDIT.md` §2–4 |
| `EnterPlayModeOptions` (Reload Scene) | Требует явного решения владельца (`ProjectSettings/*`), проверки FO-пилота/статики и A/B-замера |
| `Prefabs.MergePrefabs` 13.5 с / `ApplyModificationsToObjects` 3.6 с | Следствие 8 469 префаб-инстансов/311k оверрайдов; только flat-бейк префабов, не runtime-код |
| Двойной `TryBuildHello` / `BuildPreparation` / `Resources.FindObjectsOfTypeAll` в `GlobalMotionNetworkStartup` и `GlobalSceneNativeExecutor` | Оценка −0.2…−0.5 с; средний риск для FO/пилот-контракта, требует отдельного ревью/тестов |
| `Physics.WriteColliderPoses` 499 мс в FO-rebase | Нет безопасного минимального фикса (архитектура физики/слияние статики) |
| `ShipDeckNav` поезд `AddNavMeshData` 51 мс/палуба после rebase | Ленивая перерегистрация только для палуб с потребителями — средний риск |
| `MinePortalService.BuildWorld` 43 мс | Срезовая сборка воксельных чанков — средний риск (меняется момент готовности вида) |
| `NpcShipWorld/NpcShipController` дальняя децимация с `_navDt` | После отката T-PERF65 требует аккуратного проброса `dt` в 8 мест; средний риск |
| `Canvas.SendWillRenderCanvases` 2.2 мс/кадр | Писатель не найден; нужен бинарный A/B по HUD_Canvas (протокол в gameplay-аудите §3) |
| `DoorVisibilityBudget` (накопитель/2 Гц коллайдеры, −0.03…−0.06), `PrimumLightPool.CheckCore` (−0.04…−0.07, контракт диагностики), `CommTowerLights`/`ShipPartShake` (−0.05…−0.1 суммарно) | Малый выигрыш/отдельные контракты; оставлены на следующий проход |
| `WorldAmbienceDirector.BuildFarmBarks` DFS-бюджет 1.5→0.5 мс и кэш `HouseMarker`/якоря админки | Низкий приоритет; фон уже бюджетирован (~1.35 мс/кадр) |

---

## 5. Файлы

**Изменённые скрипты (21):**
`Assets/_Project/Items/Core/InventoryWorld.cs`, `Assets/_Project/Items/Core/ItemRegistry.cs`,
`Assets/_Project/Scripts/AI/NpcBrain.cs`,
`Assets/_Project/Scripts/Audio/World/DistantMetalAudio.cs`, `WorldAmbienceDirector.cs`, `WorldSfxPool.cs`,
`Assets/_Project/Scripts/Combat/Network/CombatServer.cs`,
`Assets/_Project/Scripts/Docking/Core/DockingWorld.cs`,
`Assets/_Project/Scripts/Docking/Stations/DockPadPlatformMover.cs`, `DockPadVisualMarker.cs`,
`Assets/_Project/Scripts/Docking/Zones/OuterCommZone.cs`,
`Assets/_Project/Scripts/World/CityShadowBudget.cs`,
`Assets/_Project/Scripts/World/Clouds/StormCellDirector.cs`,
`Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionControlledRebaseSlice.cs`, `GlobalMotionWorld.cs`, `GlobalSceneNativeExecutor.cs`,
`Assets/_Project/Scripts/World/LifeSupport/LifeSupportMechanism.cs`,
`Assets/_Project/Scripts/World/Npc/Primum/PrimumNpcCrowdDirector.cs`,
`Assets/_Project/Scripts/World/Parom/ParomRoute.cs`,
`Assets/_Project/Scripts/World/SignDistanceCuller.cs`,
`Assets/_Project/Trade/Scripts/Network/MarketZone.cs`.

**Новый скрипт:** `Assets/_Project/Scripts/World/ZonePollHub.cs` (+ авто-`.meta`, в git не входит).

**Документация:** `docs/dev/T-PERF70_SUMMARY.md` (этот файл), `docs/dev/ITERATIONS.md` (запись T-PERF70), входные отчёты `docs/dev/T-PERF70_GAMEPLAY_AUDIT.md`, `docs/dev/T-PERF70_EXIT_LOAD_AUDIT.md`.
