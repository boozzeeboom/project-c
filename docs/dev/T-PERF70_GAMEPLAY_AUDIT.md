# T-PERF70: gameplay-аудит по захвату 2026-12-18_06-48-23

> Read-only аудит кода. Код/сцена/ассеты не менялись, Play Mode не запускался, Unity MCP не использовался.
> Источник: `ProfilerCaptures/ProjectC_client_2026-12-18_06-48-23.data` (1598 кадров; gameplay 140..1594 = 1455 кадров;
> средний кадр 68.25 мс, p50 61.3, p90 100.7, p99 217.8). Дополнительно использованы выгрузки main-сессии
> `tperf70_deep/combos/tree/slow/quick` (агрегаты того же захвата) и прошлые отчёты `T-PERF63..69`.
> Все «мс/кадр» ниже — по кадрам **этого** редакторного захвата (≈14.7 fps); в билде при 60 fps
> время-зависимые расходы делятся примерно на 4 (`16.7/68`), покадровые (трансформы, bounds, Update-вызовы) — почти нет.
> Оценки эффекта — расчётные по коду, не билд-замер.

## 1. Короткий вердикт

- **Редакторный пол кадра:** `EditorLoop` 24.55 + `Profiler.FlushMemoryCounters` 2.44 + `OpenWin32Handle` 1.00 ≈ 28 мс/кадр — кодом не лечится.
- **Реальные скриптовые рычаги (по убыванию):**
  1. **Кинематика толпы + рендер-границы:** `PrimumNpcCrowdDirector.UpdateKinematicBodies` пишет position+rotation **всем** активным кинематик-телам каждый кадр. Это главный подтверждённый драйвер `TransformChangeSystem` 0.94/2.30 total и `UpdateRendererBoundingVolumes` 1.48/1.73 total (`MeshRendererFinalizeUpdate` 1.67 total). Троттлинг с фазой и дистанцией: **−0.5…−1.2 мс/кадр** в редакторе и в билде.
  2. **Спайки загрузки мира/звука:** `CombatServer.RecoverExistingEntities` 73.7 мс (f146), `DockingWorld.ScanExistingOccupantsDelayed` 36 мс (f147), `DistantMetalAudio.BuildBanksAndSources` 2×259 мс (f498/499), `LoadVoiceFolders` ~37 мс ×20 кадров, синхронная подгрузка голосов `PlayOneShot` ~5 мс ×36. Всё снимается точечно (см. §2).
  3. **FO rebase f1349 (871 мс):** `Physics.WriteColliderPoses` 499 мс — архитектурная цена сдвига ~51k коллайдеров (безопасного минимального фикса нет). Но `ShiftCarryCaches` 55 мс + `PublishNetworkTeleport` 18 мс — это `Resources.FindObjectsOfTypeAll` по всему проекту; замена на реестры/активные выборки даёт **−60…−70 мс на каждый rebase** без смены семантики. Плюс после rebase идёт поезд `NavMesh.AddTile` ~51 мс/палуба (f1350).
  4. **Canvas:** код-аудит **не нашёл** покадрового dirty-писателя uGUI (все известные писатели под гардами; UI Toolkit в этот маркер не входит). Нужен бинарный A/B-замер, а не слепая правка (протокол в §3).
  5. **Массовые мелкие Update/LateUpdate:** 189 `DockPadPlatformMover` + 189 `DockPadVisualMarker` (0.25 мс/кадр self), 72 `MarketZone` (0.20), 69 `OuterCommZone` (0.04), 80 `CommTowerLights` (0.06), 29 `LifeSupportMechanism` (0.06 self + churn трансформов), 124 `Billboard` (0.06). Централизация/троттлинг дают **−0.5…−0.8 мс/кадр** + снимают churn.
  6. **Директоры/мозги:** `NpcBrain.Update/FixedUpdate` 0.76/0.69 (перестановка ранних выходов: **−0.25…−0.45**), `GlobalSceneNativeExecutor.Update` 0.16 (полный скан набора сцен каждый кадр → **−0.12…−0.15**), `CityShadowBudget.Update` 0.38 (**−0.2…−0.3**), `StormCellDirector.Update` 0.15 (**−0.08…−0.13** + спайк `FindGameObjectWithTag` раз в 2 с), `GlobalMotionWorld.Update` 0.13 (**−0.05…−0.1**).

## 2. Приоритет (a): спайки загрузки мира, аудио и FO rebase

### 2.1. `CombatServer.RecoverExistingEntities` — 73.7 мс, кадр 146 (и вызов при старте)
- **Где:** `Assets/_Project/Scripts/Combat/Network/CombatServer.cs:75-93` — `Invoke(nameof(RecoverExistingEntities), 1.0f)` поверх вызова в `OnNetworkSpawn`; `:101-157` — **четыре** полных `FindObjectsByType<T>()` (`PlayerAttacker`, `PlayerTarget`, `NpcAttacker`, `NpcTarget`) по всей сцене (тысячи объектов).
- **Причина:** каждый `FindObjectsByType` даёт ~18 мс в редакторе; 4 подряд = 74 мс; повторный `Invoke` через 1 с ловит это уже в gameplay.
- **Минимальный фикс:** обойти `NetworkManager.Singleton.SpawnManager.SpawnedObjects` (там ~десятки–сотни `NetworkObject`) и на каждом корне взять компоненты (`TryGetComponent` / `GetComponentsInChildren<T>(true)`), регистрируя как раньше. Все 4 класса — `NetworkBehaviour` (проверено: `PlayerAttacker.cs:28`, `PlayerTarget.cs:22`, `NpcAttacker.cs:22`, `NpcTarget.cs:13`), т.е. спавн-список их покрывает. Отложенный `Invoke` можно оставить (теперь он дёшев) или убрать.
- **Эффект:** спайк 74 мс → <1 мс (f146), плюс такой же выигрыш на старте хоста.
- **Риск/проверка:** низкий; проверить, что все 4 типа находятся на корне или детях `NetworkObject` (если что-то не на спавн-объекте — зарегистрировать это исключение явно). Проверка: логи/инспектор `attackers/targets` до/после, бой NPC/игрока.

### 2.2. `DockingWorld.ScanExistingOccupantsDelayed` — 36.2 мс, кадр 147
- **Где:** `Assets/_Project/Scripts/Docking/Core/DockingWorld.cs:106-119` (корутина через 1 с), `:125-174`; `:146` — `Physics.OverlapBox(...)` с аллокацией массива **на каждый пад** (189 падов) + `GetComponentInParent<ShipController>()` на каждый хит.
- **Минимальный фикс:** вместо физического `OverlapBox` по паду использовать готовый `ZoneActorSnapshot.Ships` (`:252-256` уже используется MarketZone/OuterCommZone) и проверять попадание позиции корабля в `BoxCollider.bounds` триггера (`tb.GetComponent<BoxCollider>()`, кэшировать на пад). `GetComponentInParent<ShipController>` вызывать только у найденного корабля. Итого ~189×Ships проверок, без physics и аллокаций.
- **Эффект:** 36 мс → <1–2 мс однократно (f147).
- **Риск/проверка:** низкий; проверить, что стартово занятые пады по-прежнему получают `EnterDocked` и маркер (сцена: загруженный сейв с кораблём на паду).

### 2.3. Аудио-спайки загрузки: `DistantMetalAudio` и `WorldAmbienceDirector`
- **Где:**
  - `Assets/_Project/Scripts/Audio/World/DistantMetalAudio.cs:99-128` — `BuildBanksAndSources`: `:103` `LoadBank(CityFolder)` и `:108` `LoadBank(ShipFolder)`; `:307-318` — `Resources.LoadAll<AudioClip>(folder)` синхронно грузит 24 клипа за раз → **2 кадра по 259 мс** (f498/499).
  - `Assets/_Project/Scripts/Audio/World/WorldAmbienceDirector.cs:906-979` (`BuildFarmBarks`), `:923` `LoadVoiceFolders` → `:1323-1333`: `Resources.LoadAll<AudioClip>(".../Voices/" + folder)` по одной папке за кадр → **~37 мс ×20 кадров** (739 мс суммарно, сэмпл f263 = 52 мс).
  - Синхронный `PlayOneShot`: `Assets/_Project/Scripts/Audio/World/WorldSfxPool.cs:13-21,69-101` (особенно `:100`) — `TryReserve` пропускает `Unloaded`-клип на «холодном» кадре, и `PlayOneShot` тянет сжатые данные синхронно: в захвате `Audio.World.Play.CrowdOrPortSfx` = 188 мс на 36 вызовов (**~5 мс/вызов**, avg 0.13 мс/кадр).
- **Почему можно разбить:** в `Resources/Audio/Ambience/Voices/<Folder>/` все 128 клипов строго следуют шаблону `Amb_Voice_<Folder>_NN` без пропусков (проверено по файлам); металл — `Amb_Metal_City_01..24` и `Amb_Metal_Ship_01..24`.
- **Минимальный фикс:**
  1. В `LoadVoiceFolders` и `DistantMetalAudio.LoadBank` заменить `Resources.LoadAll` на цикл `Resources.LoadAsync<AudioClip>` по известным путям (папка/номер 01..N; стоп по `null`), по 1–4 запроса на кадр; по завершении `clip.LoadAudioData()` (`WarmBank` уже есть в `DistantMetalAudio.cs:327-335`, вынести общий helper). `LoadBank` сделать `IEnumerator`/callback, `BuildBanksAndSources` уже корутина.
  2. В `WorldAmbienceDirector.LoadWorldClips` тоже прогревать загруженные клипы (`LoadAudioData`), а `WorldOneShotBudget.TryReserve` разрешать только `AudioDataLoadState.Loaded` (строки `:16-20`), чтобы не было синхронного чтения в `PlayOneShot`.
- **Эффект:** снимаются 2×259 мс и ~20×37 мс кадры → ровный асинхронный поток (остаточная интеграция по 1–5 мс/кадр); среднее падение avg ≈ −0.3…−0.6 мс/кадр (часть асинхронной работы останется); `PlayOneShot` 5 мс ×36 → почти 0, avg −0.1…−0.13 мс/кадр. Главное — уходят фризы 250+ мс и 35–50 мс.
- **Риск/проверка:** низкий–средний; проверить старт без звука и появление walla/металла через 1–2 с, отсутствие `PlayOneShot` до `Loaded` (гард в `WorldOneShotBudget`), фолбэк если папка/нумерация изменится (наличие хотя бы одного клипа и предупреждение в лог).
- **FarmScan:** `WorldAmbienceDirector.cs:912-951` уже срезан (бюджет 1.5 мс/кадр, операций 1536), `FarmScan` = 305 мс на 225 кадров ≈ 1.35 мс/кадр, `BuildFarmBarks` avg 0.22 мс/кадр — это **не одиночный спайк**, а фон ~15 с. Можно снизить `FarmScanOperationsPerFrame`/бюджет до ~0.5 мс или искать `Market_zone_farm_*` под известным корнем `Primum_farms` вместо DFS всего `WorldRoot` (если структура сцены это гарантирует) — экономия ~0.1–0.15 мс/кадр на 10–15 с, низкий приоритет.

### 2.4. `MinePortalService.EnsureMineSceneLoaded` — 43 мс, кадр 1315 (однократно)
- **Где:** `Assets/_Project/Scripts/World/VoxelMine/MinePortalService.cs:751-778` → `:781-824` `TryBuildMineWorld` → `VoxelMineWorldView.BuildWorld()` (`Assets/_Project/Scripts/World/VoxelMine/VoxelMineWorldView.cs:108-144`): синхронная сборка всех воксельных чанков в одном кадре при первом приближении к порталу (`NetworkPlayer.cs:3059` → `EnsureMineSceneLoadedVisual`).
- **Минимальный фикс:** превратить `BuildWorld` в срезовый корутин/метод `BuildWorldSliced(budgetMs=2)`: инициализация `VoxelWorldData` сразу, затем по 1–4 чанка/бюджет на кадр; `EnsureMineSceneLoaded` ждёт завершения (флаг/корутина), `EnsureMineSceneLoadedVisual` запускает заранее (уже запускается при приближении), так что к нажатию портала мир обычно готов. Если игрок вошёл раньше — ждём 0.2–0.5 с.
- **Эффект:** 43 мс → 2 мс/кадр на ~10–20 кадров; убирает однократный фриз.
- **Риск/проверка:** средний (меняется момент готовности воксельного вида); проверить вход/выход из шахты, копку сразу после входа, `IsBuilt`/`ProcessDirty` не на недопостроенном `Data`.

### 2.5. FO rebase — кадр 1349 (871 мс, `FO.Rebase.Automatic` 651 мс)
- **`Physics.WriteColliderPoses` 499 мс** — `GlobalMotionControlledRebaseSlice.cs:368` `Physics.SyncTransforms()` после `ApplyParticipants`. Двигаются корни `WorldScene_0_0` (+ `MineScene`), PhysX переписывает позы всех активных коллайдеров (~51k: 44k PRIMUM + 7k Default; двери уже погашены бюджетом). Безопасного минимального фикса нет: убирать `SyncTransforms` нельзя (контракт транзакции/валидации), отключать коллайдеры зданий нельзя (лидар флота/игрок). Варианты только архитектурные (слияние статики при бейке, отдельная физическая сцена/слой статики) — **не трогать сейчас**, отдельный тикет.
- **`FO.Rebase.ShiftCarryCaches` 55 мс** — `GlobalMotionControlledRebaseSlice.cs:1073-1118`: `Resources.FindObjectsOfTypeAll<PickupDeckRide>()` (`:1077`) и `<NpcBrain>()` (`:1095`) обходят **все** загруженные объекты (включая ассеты) + `FindObjectsByType<PickupDeckRide>` (`:1087`) — ещё один обход. Заменить на реестры (`PickupDeckRide.Active`, `NpcBrain.AllBrains`/существующий статический список — проверить наличие) или `FindObjectsByType<T>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)`; активные участники всё равно фильтруются `IsActiveParticipantComponent`. **Эффект: −45…−50 мс на rebase.** Риск низкий (фильтр активности тот же).
- **`FO.Rebase.PublishNetworkTeleport` 18 мс** — `:603-629`, `:613` `Resources.FindObjectsOfTypeAll<NetworkTransform>()`. Заменить на `NetworkManager.Singleton.SpawnManager.SpawnedObjects` (уже используется в проекте) + `TryGetComponent<NetworkTransform>`/`GetComponentsInChildren` на корнях; либо кэшируемый список NT. **Эффект: −15…−17 мс на rebase.** Риск низкий (проверить `CanCommitToTransform` и активность).
- **`ClearShiftedParticles`** `:1120-1143` — те же 3 `Resources.FindObjectsOfTypeAll`; в self-топ не попал, но паттерн тот же; заменить на `FindObjectsByType` Exclude или реестры при ближайшей правке (не раздувать диff).
- **Итого по rebase:** 871 → ~800 мс (без WriteColliderPoses — архитектура); сняты десятки мс лишних полных сканов. **Проверка:** F8/F9, `runtimeRebase` evidence `CarryCachesShifted`/`NetworkPublished` (pickups/npcs/teleported не изменились), NPC не «телепортируются» после сдвига.

### 2.6. `NavMesh.AddTile` 51 мс, кадр 1350 (после rebase) — поезд регистраций палуб
- **Где:** `Assets/_Project/Scripts/Ship/ShipDeckNav.cs:275-303` — `LateUpdate` drift-детектор: после rebase `NotifyWorldRebased` (`:410-423`) сбрасывает 30-с кулдаун, корабли сдвинулись на ~2560 м → каждый `Unregister` + очередь; `ProcessPendingRegistrations` (`:305-333`) регистрирует **1 палубу за кадр**, каждая `NavMesh.AddNavMeshData` (`:364`) ≈ 51 мс (в редакторе; с логом-фильтром). В захвате виден только первый кадр 1350 (>150 мс суммарно с другими событиями), но дальше идёт хвост ~50 мс/кадр на каждую палубу.
- **Минимальный фикс (вариант A):** в drift-ветке `LateUpdate` не перерегистрировать палубу, если на ней нет потребителей навмеша (нет активных `NpcBrain`/экипажа с `_deckNavActive` и локальный игрок не на этом корабле): достаточно обновить `_lastRegisteredShipPos = shipPos`? Нельзя — навмеш останется в старой точке; при появлении потребителя нужна перерегистрация. Лучше: хранить `_needsRebaseReRegister` и выполнять регистрацию лениво при первом `IsReady`/`SampleOnDeck`/`DeckLocalToNav`-запросе (или когда на борт садится/спавнится экипаж), а в idle-очереди — только если на палубе есть активные агенты. Тогда rebase не порождает волну 50-мс кадров; когда игрок реально ступает на корабль, цена одна (и можно показать/размазать).
- **Минимальный фикс (вариант B, проще):** `MAX_REGISTRATIONS_PER_FRAME=1` → 1 регистрация не чаще 1 раза в 3–4 кадра (таймер) — не убирает 51-мс спайк, но снижает плотность; хуже.
- **Эффект:** устранение поезда ~51 мс × N_палуб после каждого rebase (в редакторе), потенциально сотни мс суммарного фриза; риск средний (навигация экипажа на палубе до регистрации). Проверка: F8/F9 с NPC на палубе, посадка/высадка на корабль, `ShipDeckNav.DumpStats` (fo-rebuild/drift не растут).
- **VisibilityDirector** 6.7 мс на f1350 — `_forceTick` после rebase (`VisibilityDirector.cs:800-848`), разовый тик; приемлемо, не трогать.

### 2.7. Прочие разовые спайки кадра 933 (UI Toolkit) и редакторные 254/255/659
- **f933 (150 мс):** `PostLateUpdate.UIElementsRepaintPanels` 47 мс + `FontEngine.GetPairAdjustmentRecords` 10 мс + `Mono.JIT` 10 мс. Похоже на первое открытие/перестройку UITK-окна (шрифт/текст) — **не атрибутировано** (какое окно было открыто на f933). Код не менять до воспроизведения; проверить, какое UITK-окно открывается в этот момент, и по возможности прогревать/не перестраивать дерево целиком при открытии.
- **OpenWin32Handle / EditorLoop (254/255/659)** — editor-only загрузка файлов/окно, в билде отсутствует.

## 3. Приоритет (b): `Canvas.SendWillRenderCanvases` 2.20 мс/кадр

**Подтверждения покадрового dirty-писателя в коде нет** (повторяет вывод `T-PERF65 §5.1`). Что проверено в этом проходе:

- `ControlHintsUI.cs:204-217` — Update троттлит `RefreshState` 0.15 с; `UpdateFade` `:577-594` пишет `CanvasGroup.alpha` только при изменении; `RefreshInteractionHint` `:619-658` пишет текст/активность только при изменении; ширина канваса — с гардом `:567-572`.
- `AltitudeUI.cs:51-58` — 5 Гц; тексты под гардами `:206-228,283-287`; цвета/фон под кэшем `:289-306` (T-PERF68).
- `SceneDebugHUD.cs:35-58` — в `BootstrapScene.unity` `m_Enabled: 0`, `showGridOnUpdate: 0`; при выключенном флаге компонент отключается и панель не создаёт.
- `HUDManager.cs:63-141` — канвас создаётся один раз; `GetOrCreateHUDCanvas` не пишет в canvas.
- `NetworkTestCanvas` в `BootstrapScene.unity:9235-9258` — `Canvas.m_Enabled: 0`; `NetworkTestMenu` не участвует.
- `ShipHudController.cs:142-173` (UI Toolkit, 10 Гц, не этот маркер), `InventoryUI.cs:129-143` (UI Toolkit, только Esc + lazy subscribe), `UIManager.cs:164-178` (InputSystem/hover 20 Гц, UI Toolkit).
- `WorldAmbienceDirector` uGUI не трогает вообще.
- `DamageNumberInstance` — world-space canvas, активен только на время цифры (~1 с в бою); prewarm 10 шт. деактивируются в том же кадре (`DamageNumberService.cs:87-92,228-233`).
- В захвате у маркера есть только дети `WaitForJobGroupID` 37 мс total (0.03 мс/кадр) и `Layout` 13 мс total (0.01 мс/кадр); остальные ~3.1 с — self нативного `Canvas.SendWillRenderCanvases`.

**Что делать (сначала замер, потом минимальная правка):**
1. В Play Mode (владелец) бинарный A/B по `HUD_Canvas`: поочерёдно `SetActive(false)` для `ControlHintsRoot`, `AltitudeHUD_Panel`, legacy `ControlHintsText`/`InteractionHintText`, затем `HUD_Canvas.enabled=false`; смотреть `Canvas.SendWillRenderCanvases` self. 5–10 минут, в редакторе и в билде.
2. Если виноват один динамический блок (вероятнее `AltitudeUI`/`ControlHints`): вынести его на **вложенный `Canvas`** (изолирует пересборку поддерева от остального HUD; ~3–5 строк в `Build`/`SetupUI`) или перевести его обновление на событийный/больший троттл. Если виноват статический HUD_Canvas сам по себе (редакторная особенность overlay-canvas с TMP) — проверить в билде; в коде не лечить.
3. Не делать «фиксов вслепую» (снятие/перестановка TMP-гардов уже сделаны в PERF42/43/68).

Ожидаемый эффект: **0…−2.2 мс/кадр** — пока не атрибутировано; цифру обещать нельзя.

## 4. Приоритет (c): кинематика толпы, `TransformChangeSystem`, `UpdateRendererBoundingVolumes`

### 4.1. Кинематик-тела толпы пишут трансформы каждый кадр (главный подтверждённый хотспот)
- **Где:** `Assets/_Project/Scripts/World/Npc/Primum/PrimumNpcCrowdDirector.cs:1096-1105` `UpdateKinematicBodies` — без дистанции/троттлинга проходит все `_allKinBodies`; `:1107-1122` `UpdateKinematicBodyTransform` каждый кадр пишет `transform.position` (`:1115`) и `transform.rotation` (`:1121`). Вызывается из `LateUpdate` `:2193-2197` для каждого из 3 активных директоров (4365 вызовов `LateUpdate`).
- **Почему это дорого:** каждое тело — корень с моделью (renderer'ы/скиннинг); запись transform каждый кадр помечает его в `TransformChangeSystem` (0.94 self / 2.30 total, 102 403 изменения = ~70/кадр) и тянет `UpdateRendererBoundingVolumes` (1.48 self / 1.73 total) → `MeshRendererFinalizeUpdate` 1.67 total. Кинематик-тела по T-PERF69 — до ~86 на директора в кольце 60–180 м; им не нужна 60-Гц точность на 100–180 м.
- **Минимальный фикс:** в `LateUpdate` передавать `cameraPosition` (уже есть в `:2218`, для стриминга взять `_cameraTransform.position` один раз) в `UpdateKinematicBodies(now, cameraPos)`:
  - для каждого активного тела считать дистанцию до камеры от `body.transform.position` (или кэш `homeLocal` записи, не критично);
  - ввести шаг по дистанции: `< fullRadius+25 м` → stride 1 (каждый кадр); `< 130 м` → stride 2; дальше → stride 3; условие `(body.recordIndex + Time.frameCount) % stride == 0`;
  - позицию/поворот по-прежнему считать от абсолютного `now` (скорость не плывёт, шаг лишь реже применяется);
  - в `UpdateKinematicBodyTransform`: не писать rotation, если угол до предыдущего `body.transform.rotation` < 0.25° (на прямых участках маршрута rotation не меняется; кэш `Quaternion lastRotation` в `KinematicBody`).
  - Опционально: при `stride` брать `nextLocal` на 0.35 м как сейчас — направление то же.
- **Эффект:** −50…−70% записей кинематики → `TransformChangeSystem` −0.2…−0.5 мс/кадр, `UpdateRendererBoundingVolumes/MeshRendererFinalizeUpdate` −0.3…−0.7 мс/кадр; суммарно **−0.5…−1.2 мс/кадр** (редактор и билд, т.к. работа покадровая). Визуально на 60–180 м: шаг 1/2–1/3 кадра при 60 fps (1–2 кадра) практически незаметен; в редакторе (68 мс/кадр) дальние тела будут двигаться 5–7 Гц — проверить визуально; при необходимости поднять stride для 130–180 м до 2 и для 60–130 м до 1.
- **Риск/проверка:** низкий–средний (визуальный шаг дальних кинематик-тел в редакторе); проверить переход kin→full на границе 60 м (мгновенная позиция = абсолютный `now`, без рывка), ходьбу по кольцу, F8/F9, `Profiler` `TransformChangeSystem`/`UpdateRendererBoundingVolumes`.

### 4.2. `LifeSupportMechanism` двигает трансформы 29 экземпляров каждый кадр
- **Где:** `Assets/_Project/Scripts/World/LifeSupport/LifeSupportMechanism.cs:214-269` — каждый кадр пишет `localRotation` роторов/заслонок (`:229,241`) и `localPosition` поршней/створок (`:251,266`) для всех активных экземпляров (42195 вызовов / 1455 = 29/кадр), независимо от расстояния/видимости.
- **Минимальный фикс:** раз в N кадров (например, `(EntityId & 1)` или раз в 2 кадра) проверять дистанцию до камеры (`Billboard.ActiveCamera`/`GameplayCameraProvider.GameCameras`, первый валидный) или `Renderer.isVisible` любого из движимых узлов; при дальше ~100–120 м **не писать** трансформы, но продолжать считать `_time`/углы (визуал остаётся в старой позе вне зоны видимости; при возврате в радиус сразу применить актуальную позу — 1 кадр «догона», для дальних объектов незаметно). Кэшировать `CachedTransforms` (уже есть массивы) чтобы не читать `unit.rotor` каждый раз.
- **Эффект:** −15…−25 изменений трансформов/кадр из 29 → `TransformChangeSystem`/bounds ещё **−0.1…−0.25 мс/кадр** + self 0.03–0.04; риск низкий (роторы в 120+ м не читаются; ближние не трогаем). Проверка: визуально вентиляторы/заслонки у ближних сооружений, на возврате к дальнему — плавность/допустимый снап.

### 4.3. `UpdateRendererBoundingVolumes > MeshRendererFinalizeUpdate` 1.67 мс
- Причина — те же изменённые трансформы (§4.1, §4.2) + движение полных тел толпы (NavMeshAgent, ближнее кольцо ~16/директор), персонажа/камеры/кораблей. Отдельного кодового писателя границ нет; `SetPropertyBlock` (CommTowerLights) и `shadowCastingMode` (бюджеты) границы не двигают. После §4.1/4.2 ожидается пропорциональное падение; остальное — движковая цена движущихся объектов.

## 5. Приоритет (d): `NpcBrain`, `NpcShipWorld`, `GlobalMotion*`, `MarketZone`, `StormCell`, `LightPool`, `WorldAmbience`

### 5.1. `NpcBrain.Update` 0.76 / `FixedUpdate` 0.69 (369 730 вызовов = 254/кадр)
- **Где:** `Assets/_Project/Scripts/AI/NpcBrain.cs:913-924` (`Update`), `:926-994` (`FixedUpdate`), `:1351-1438` (`Tick`, `TickBody` 0.65 self), `:1337-1349` (`NearestGameplayCameraSqr`), `:1998-2028` (`UpdateAnimator`).
- **Причина:** `Update` на каждом из ~131 мозгов **сначала** проверяет `CanSimulateInCurrentCoordinates` (FO-гейт, `:919`) и только потом таймер `_nextTickTime` (`:920`) — при 10 Гц тиках это лишняя работа на ~60% вызовов. `FixedUpdate` (254 вызова/кадр = 2 fixed-шага × 127 тел) на каждом вызове делает `ProfilerMarker` + `CanSimulateInCurrentCoordinates` (`:928-929`) **до** дешёвых проверок (`_explicitShipAttachment`, `_platformCarryEnabled`, `_platformMask`, таймер discovery, сон). Спящие/наземные NPC не двигаются, но платят этот гейт в каждом fixed-тике.
- **Минимальный фикс:**
  1. `Update`: поменять порядок — сначала `if (Time.unscaledTime < _nextTickTime) return;`, затем `CanSimulateInCurrentCoordinates`.
  2. `FixedUpdate`: ранние выходы до `CanSimulate`/маркера:
     ```csharp
     if (!IsServer) return;
     if (_sleeping && !_parentedToShip && _ridePlatform == null && !_deckNavActive && !_explicitShipAttachmentRequested) return;
     if (!_explicitShipAttachmentRequested)
     {
         if (!_platformCarryEnabled || _platformMask == 0) return;
         if (_ridePlatform == null && Time.unscaledTime < _nextPlatformDiscoveryTime) return;
     }
     using var _ = ProjectCPerfCounters.NpcBrainFixedUpdate.Auto();
     if (!CanSimulateInCurrentCoordinates) return;
     ```
     (сохранив ветку `_explicitShipAttachmentRequested` как есть).
  3. В `Tick` для спящих тел ранний выход уже есть (`:1372-1385`), но `Vector3.Distance(transform.position, _spawnPoint)` (`:1356`) делается до сна — перенести расчёт ниже проверки сна (или сравнить `sqrMagnitude`). В `UpdateAnimator` (`:2001-2010`): при `_sleeping` выходить сразу до чтения `_agent.velocity`/`Animator.SetFloat`.
- **Эффект:** −0.25…−0.45 мс/кадр в редакторе (часть — снятие маркерного оверхеда в редакторе), в билде реально −0.1…−0.3 мс/кадр + меньше fixed-нагрузки. Риск низкий; проверить: NPC на палубах/пароме продолжают ехать (ветки `_parentedToShip`/`_ridePlatform` не отсечены), пробуждение спящих по урону/отношению, агро.
- **Дальше (опционально):** `tickRate` для пассивных Idle-тел дальше 60 м — ×2 интервал (как у толпы), ожидаемо ещё −0.1…−0.2 мс/кадр; требует проверки соц-поведения.

### 5.2. `NpcShipWorld.FixedUpdate` 1.29 мс (Cruising 1.00, Berthing 0.21)
- **Где:** `Assets/_Project/Scripts/PeacefulShip/Core/NpcShipWorld.cs:145-166`; `NpcShipController.cs:933-1106` `NavTick` → `:1465-1726` `TickCruise`; `:990-992` — комментарий, что децимация далёких кораблей откачена (обработчики используют `Time.fixedDeltaTime`, а не `dt`).
- **Анализ:** 39 465 вызовов `NPC.Nav.Cruising` (~27/кадр = ~13–14 кораблей × 2 fixed-шага), ~22 мкс на тик. Внутри — обязательные `Rigidbody`-записи каждый fixed-тик; лидары/зонды уже с фазовым разносом (`wallProbeIntervalSec`, watchdog 0.2 с, comm-zone 0.2 с). Быстрого «минимального» фикса без смены темпа нет.
- **Отложенный фикс (средний риск):** вернуть децимацию **только для далёких** кораблей (>1.5–2 км от ближайшей камеры/игрока) с честным `_navDt`: пробросить `dt` в `TickCruise/HandleWallApproach/FlyTrafficCourse/FlyByWaypointReached` и заменить 8 мест `Time.fixedDeltaTime` на `dt` (список из `T-PERF68 §4.5`); при `dt = 2×fixedDeltaTime` раз в 2 fixed-тика. В городе/порту, где корабли <2 км, эффект ~0; в сценах с дальним флотом −0.2…−0.6 мс/кадр. Проверка: скорость/антигравий/посадка дальних кораблей, `NPC.Nav.Cruising`, визуальная плавность.
- **Сейчас:** не трогать `NavTick` (после отката децимации T-PERF65 это регрессионно опасно), только при необходимости — отдельный тикет.

### 5.3. `GlobalSceneNativeExecutor.Update` 0.16 мс/кадр
- **Где:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalSceneNativeExecutor.cs:342-347` — `Update` каждый кадр → `SteadyThrottled()` `:353-362` → каждый кадр вызывает `SteadyProbeIntact()` `:364-370`, который делает `InitialPreparedSceneSetIsIntact` (`:371-404`: цикл по `SceneManager.sceneCount` и по `_prepared.Scenes`, проверка path/loaded) + `IsInstalled`. При этом `Advance()` через `SteadyAdvanceInterval=0.25 c` сам проверяет тот же `InitialPreparedSceneSetIsIntact`.
- **Минимальный фикс:** разделить пробу: каждый кадр — только O(1) дешёвые условия (`_manager`/`_world`/`IsListening`/`ShutdownInProgress`/`IsInstalled`, без обхода сцен); полный `InitialPreparedSceneSetIsIntact` — только когда `now >= _nextSteadyAdvanceAt` (или раз в 0.25 с в `SteadyThrottled`). Дрейф набора сцен будет детектиться ≤0.25 с (как и задумано комментарием `:57-62`).
- **Эффект:** −0.12…−0.15 мс/кадр (редактор/билд). Риск низкий (латентность обнаружения выгрузки сцены 0.25 с вместо 0 кадра; fail-closed при следующем `Advance`). Проверка: загрузка/выгрузка `WorldScene_0_0`/`MineScene`, логи `initial_scene_set_changed`, host kick.

### 5.4. `GlobalMotionWorld` Update 0.13 + FixedUpdate 0.12; `GlobalMotionPoseAdapter`
- **Где:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionWorld.cs:227-232` — каждый кадр вызывает `PrepareBaseline()` для всех `_ordered`; `:233-238` — `ApplyFixedPose()` каждый fixed-тик. `GlobalMotionPoseAdapter.cs:219-242` `LateUpdate` **уже** вызывает `PrepareBaseline()` для каждого актёра в том же кадре, затем публикует/пишет позу. В `PrepareBaseline` (`:123-172`) при уже применённом baseline всё равно делается `TryPlan` (`:136`).
- **Минимальный фикс:** в `GlobalMotionWorld.Update` вызывать `PrepareBaseline()` только для актёров, у которых `!IsBaselineReady` (либо раз в ~0.1 с для готовых — страховка от смены binding; `LateUpdate` всё равно готовит в том же кадре). `FixedUpdate` `ApplyFixedPose` оставить (нужен репликам).
- **Эффект:** −0.05…−0.10 мс/кадр. Риск низкий (порядок Update→LateUpdate сохранён; готовые актёры не теряют подготовку). Проверка: пилот/второй клиент, смена baseline после respawn/телепорта, F8/F9.

### 5.5. `MarketZone.Update` 0.20 (72 вызова/кадр) + `OuterCommZone.Update` 0.04 (69/кадр)
- **Где:** `Assets/_Project/Trade/Scripts/Network/MarketZone.cs:178-190` — 72 `MonoBehaviour.Update` каждый кадр только чтобы накопить `Time.deltaTime` и раз в 0.25 с выполнить `PollActorsInRadius` (`:258-318`) + `PollLocalPlayerZone` (`:193-242`); `MarketZone.FindLocalPlayer` (`:245-250`) делает `GetComponent<NetworkPlayer>()` на каждый полл каждой зоны. Соседний `Assets/_Project/Scripts/Docking/Zones/OuterCommZone.cs:138-150` — то же самое для 69 зон (тот же `FindLocalPlayer` `:211-216`).
- **Причина:** 141 Update-вызов/кадр диспетчеризуются движком в редакторе (self ~0.20+0.04 мс), плюс повторные `FindLocalPlayer`/`RefreshPollActors`.
- **Минимальный фикс:** один статический/диспетчерский апдейтер в `MarketZoneRegistry` (и аналогично в `DockingZoneRegistry` или общий `ZoneTickHub` на `[DockingWorld]`): зоны в `Update` не тикают (`if (ZoneTickHub.Driven) return;` или перенести логику в `public void TickZone(float dt)`), хаб раз в кадр:
  - получает локального игрока один раз (`NetworkManager.LocalClient.PlayerObject` + кэш `NetworkPlayer`);
  - идёт по курсору срезами (например, 16–24 зоны за кадр с шагом `dt`/накоплением на зону, чтобы каждая проверялась 4 Гц);
  - для `PollActorsInRadius` вызывает `ZoneActorSnapshot.Refresh()` один раз на кадр (сейчас каждый тик зоны вызывает `RefreshPollActors`, стоит проверить его внутренний троттл `ZoneActorSnapshot.cs:42`).
- **Эффект:** −0.15…−0.20 мс/кадр (редактор), в билде −0.08…−0.15, плюс исчезают 141 `Update`-вызова из диспетчера. Риск средний (порядок/латентность обнаружения зоны ≤0.25 с сохранить); проверка: вход/выход из рынка (E), T-key у станции, `LocalPlayerZone`/`LocalPlayerStation`, серверный poll кораблей.
- **Ещё проще (если не хочется хаба):** кэшировать `NetworkPlayer` и `transform.position` и проверять `if (!_isServer)` ветку только для ближайших зон; но это не уберёт 72 Update-вызова из диспетчера.

### 5.6. `StormCellDirector.Update` 0.15
- **Где:** `Assets/_Project/Scripts/World/Clouds/StormCellDirector.cs:260-279` — каждый кадр `UpdateCells` + `UpdateFlash` + `SyncDebugMarkers` + `PushStormCellsToShader` (`:692-743`): ~20 `Shader.SetGlobal*` (статические константы — `:717-736`) + 2 массива; `:278` `GlobalStormEvents.BroadcastStormIntensity` каждый кадр; `TryGetFocusPosition` (`:749-775`) раз в 2 с делает `GameObject.FindGameObjectWithTag("Player")` по всей сцене; `SyncDebugMarkers` (`:781-800`) каждый кадр зовёт `ClearDebugMarkers()` (проверить, что внутри).
- **Минимальный фикс:**
  1. Статические `SetGlobal*` (`StormDensityMult`…`StormBaseDarkness`, flash radius/color) пушить один раз в `Awake`/`OnValidate`/`ApplyTune` (они меняются только из EditorPrefs); в `Update` пушить только 2 массива ячеек + count (+ flash pos, если `_flashStrength>0` или только что обнулился).
  2. Массивы/ячейки обновлять 10–15 Гц с аккумулятором (шторма дрейфуют ~0.8 м за 0.1 с — визуально незаметно); `UpdateFlash` оставить покадрово, пока `_flashStrength>0`.
  3. `BroadcastStormIntensity` — 4–10 Гц или при Δ>0.01.
  4. `TryGetFocusPosition`: вместо `FindGameObjectWithTag("Player")` брать `NetworkManager.Singleton?.LocalClient?.PlayerObject` (O(1), как `WorldAmbienceDirector.FindLocalPlayer` `:1419-1433`) с fallback на `Camera.main`; убрать 2-секундный спайк поиска по сцене.
- **Эффект:** self −0.08…−0.13 мс/кадр + снятие спайка ~0.5–3 мс раз в 2 с. Риск низкий; проверить визуально рост/дрейф/молнии шторма и `StormCellDirectorEditor`-переменные.

### 5.7. `PrimumLightPool.Update` 0.14 / `PRIMUM/LightPool.Check` 0.13 (0.53 мс/чек, 4 Гц)
- **Где:** `Assets/_Project/Scripts/World/PrimumLightPool.cs:551-572`; `CheckCore` `:698-997`: проход по 2238 лампам (`:791-868`), сортировки `_keep`/`_cand` (`:874-876`), сброс/заполнение `_on` по всем (`:907-908`), третий проход по всем с диагностикой (`:922-978`).
- **Минимальный фикс (осторожно — диагностика T-LIGHT16 контрактная):**
  - Не сбрасывать и не сканировать `_on` дважды: применять изменения по `_desired` + `_keep`/`_cand`, а `l.enabled` сверять только по списку затронутых/активных (≤cap + keep), а не по 2238 каждый чек; диагностические счётчики считать там же, где лампа уже оценена (вместо третьего прохода).
  - Сортировки: `_cand` ограничивать top-cap частичным выбором (или `Array.Sort` по score с ранним отсечением по `cap`, `cap=96`).
  - При неподвижном фокусе/камере (адаптивный триггер не сработал) — 2–3 Гц вместо 4 (проверить визуально задержку включения).
- **Эффект:** −0.04…−0.07 мс/кадр средней и −0.2…−0.3 мс на чек-пике; риск средний (не сломать день/ночь-гейт, резерв OUT/IN, `ActiveLightChanged`, диагностику). Проверка: `ConfigLine`, `CheckCount/LastCheckMs`, лампы день/ночь, вход/выход из интерьера, `HeldForFade`.

### 5.8. `WorldAmbienceDirector.Update` 0.18 (self мал; в основном `PlayOneShot`)
- Уже покрыто §2.3: `Audio.World.Play.CrowdOrPortSfx` 0.13 мс/кадр и 5-мс спайки уходят прогревом клипов.
- Дополнительно (мелочь): `_flyover.Tick` каждый кадр пишет 4 AudioSource (`transform.position/volume/pitch`) — троттлинг 10 Гц, `−0.01…−0.03`; `UpdateCityCrowdDensity` 1.5 с по `Npcs` уже ок.

### 5.9. `CityShadowBudget.Update` 0.38 (self) — O(N) каждый 0.33 с
- **Где:** `Assets/_Project/Scripts/World/CityShadowBudget.cs:168-198` (`Update`), `UpdateShadows` `:345-443`: срез 4096 записей + **полный проход по всем 53k** в `for (i=0..count)` (`:396-409`) ради `nearestDistance -= frameDelta` для вне-среза записей; на каждый тик 3 Гц.
- **Минимальный фикс:** копить сдвиг камеры `_pendingCameraTravel += frameDelta`; вне-срез коррекцию применять пачкой, только когда накоплено ≥1–2 м (или при `_pendingCameraTravel > 0.5f`), а в срезе по-прежнему полный перемер. При стоячей/медленной камере полный проход 53k не выполняется. При «дальних» прыжках камеры (телепорт) уже сбрасывается `_cameraSnapshotValid` → полный reset.
- **Эффект:** −0.20…−0.30 мс/кадр в редакторе (в билде ~−0.05…−0.08 из-за 60 fps), риск низкий (задержка выключения тени дальних объектов до 1–2 м пути камеры; гистерезис 20 м). Проверка: тени города при ходьбе/полёте, F8/F9 (кэш центров сдвигается по якорю `:349-361`), `CityShadowBudget` лог/DC.
- **DoorVisibilityBudget.Update** 0.11 — тот же паттерн (`DoorVisibilityBudget.cs:492-536` проход по ~2.6k групп каждый тик 3 Гц; `:589-631` второй проход по коллайдерам). Тот же накопитель сдвига камеры + вынести `UpdateDoorColliders` на 2 Гц (радиусы 15/25 м дают запас) → **−0.03…−0.06 мс/кадр**; низкий риск.

### 5.10. `ParomRoute.Update` 0.13, `SignDistanceCuller.Update` 0.11, `AudioMixRouter.Update` 0.10
- `ParomRoute.cs:318-355` — 13 активных маршрутов каждый кадр: `AnchorsMoved()` вызывается дважды (`:335` и через `MaybeRebuildCables` `:831`), перебирая станции; `ApplyTrolley` (`:707-751`) пишет трансформ только при `moved||rotated` (уже хорошо). Микро-фикс: один вызов `AnchorsMoved` за кадр с общим флагом; троттлинг далёких стоящих маршрутов (не симулировать `SimulateServer`/не перестраивать тросы, если нет движения и далеко от камеры) — **−0.03…−0.06**. Низкий приоритет.
- `SignDistanceCuller.cs:111-168` — срез 512/0.1 с; 0.11 мс/кадр. Добавить пропуск среза, если камера не сдвинулась/не повернулась >0.5 м/1° с прошлого среза, и/или 256/0.1 с → −0.05…−0.08 мс/кадр; риск: включение вывесок с задержкой ≤0.2 с на 320 м — незаметно.
- `AudioMixRouter.cs:189-231` — 0.10 мс/кадр в среднем из-за одноразового скана ~4500 источников срезами по 64/кадр (70 кадров ×~2 мс). Это не стационар; можно увеличить батч до 128 (сократит число кадров, не сумму) или не трогать; главное — не повторять скан при каждом изменении `sceneCount` без нужды (сценарий уже есть).

## 6. Приоритет (e): массовые мелкие Update/LateUpdate

### 6.1. Пады: 189 `DockPadPlatformMover` + 189 `DockPadVisualMarker` = 0.25 мс/кадр self (378 LateUpdate/кадр)
- **Где:** `Assets/_Project/Scripts/Docking/Stations/DockPadPlatformMover.cs:56-81` — каждый кадр читает `_stateSync.GetState(_padBox.PadId)` (словарь), сверяет фазу, и в 99% случаев `!_animating` → return; `DockPadVisualMarker.cs:57-73` — каждый кадр читает состояние, `isVisible`, считает `DetermineState`/`ApplyLamps` (гард по лампам есть `:148-151`, но проверка состояния/входа каждый кадр). 189×2 = 378 вызовов LateUpdate/кадр + 0.25 мс self.
- **Минимальный фикс:** вынести опрос состояния из `LateUpdate` в событие/троттлинг:
  - Вариант A (лучше): в `PadStateSync.ApplySnapshot` (`PadStateSync.cs:450-466`) и `UpdatePadState` (`:270-303`) после обновления состояния дёргать событие `OnPadStateChanged(padId)`; `DockPadPlatformMover`/`DockPadVisualMarker` подписываются в `Start` и реагируют только при изменении (для мигания `Pending`/`Approaching` — у маркера есть `Blink()` от `Time.time`, но его надо пересчитывать пока идёт мигание: поставить лёгкий таймер только для падов в `Pending`/`Approaching`/`Departing`, обычно 0–2 штуки).
  - Вариант B (минимум кода): в обоих `LateUpdate` троттлить опрос до 10 Гц с фазой по `PadId`/`GetEntityId` (`if ((Time.frameCount + phase) % 6 != 0) return;` — при 60 fps опрос ~10 Гц; при 14 fps — каждый кадр, но в редакторе квантование по `Time.unscaledTime` с шагом 0.1 с + фаза даст ~1/7 экземпляров на кадр). `DockPadPlatformMover`, когда `_animating`, обновлять каждый кадр (интерполяция плавная), но фазу проверять по таймеру.
- **Эффект:** self обоих ~0.25 → ~0.04–0.06 мс/кадр, плюс меньше 378 вызовов диспетчера; риск низкий (латентность старта анимации/подсказки ≤0.1 с; фаза мигания от `Time.time` не прыгает). Проверка: посадка/отправление, лампы Free/Pending/Assigned/Occupied, мигание, все станции/пады.
- **Бонус:** `DockPadPlatformMover` при `_animating` пишет `platformRoot.localPosition` каждый кадр — это нужный churn, он кратковременный; с троттлингом фазы оставить покадровый `Lerp`.

### 6.2. `CommTowerLights.Update` 0.06 (80 экз./кадр) + `CommTowerAudio`/`CommTowerAnimator` (по 80) + `LifeSupportAudio` 34
- `Assets/_Project/Scripts/World/CommTowers/CommTowerLights.cs:53-76`: каждый Update только `_timer -= Time.deltaTime` и раз в 0.08 с `Apply` (`:86-107`) с `Get/SetPropertyBlock` на Renderer'ах; 80 экземпляров = 80 Update/кадр. По эффекту — 0.06 self + dispatch; **низкий приоритет**, но дёшево централизовать: один статический диспетчер (или `CommTowerWorldSpawner` тикает список башен раз в 0.1 с и зовёт `TickLights(now)`), в компоненте `Update` отключить/оставить заглушку; `_near` проверять по камере. Ожидаемо −0.04…−0.05 мс/кадр. Риск низкий; проверка ламп днём/ночью/вблизи.
- То же по `CommTowerAudio`/`CommTowerAnimator` (суммарно 0.05 self) — объединить в один тик на башню (общий hub) при желании; не срочно.
- `DockCraneMechanism` 8/кадр (0.05), `AirPurifierMechanism` 6/кадр (0.03), `ShipPartShake` 47/кадр (0.04), `ShipContrailVfx` 14/кадр (0.04), `EngineThrusterVisual` 40/кадр (0.03), `ParomStation` 67/кадр (0.01), `SteamworksAudioDirector` — суммарно ~0.2–0.3 мс/кадр; мелкие, не топ; не трогать сейчас, кроме `ShipPartShake` (47 вызовов/кадр — проверить, можно ли троттлить тряску тех же 47 кораблей/частей 10–15 Гц; −0.03).

### 6.3. `Billboard.LateUpdate` 0.06 (124 экз./кадр)
- `Assets/_Project/Scripts/UI/Billboard.cs:36-62`: далёкие (>75 м) не вращаются, `_isNear` пересчитывается раз в 8 кадров; self 0.06 — мелочь. Ближние вращаются каждый кадр, но с проверкой `rotation != facing`. **Не трогать** (или опционально троттлинг ближних 2–3 кадра — риск «дёргания» текста при повороте камеры).

## 7. Итоговая таблица приоритетов

### Делать сейчас (низкий риск, подтверждённые цифры/код)

| # | Правка | Файл:строка | Эффект Editor (этот захват) | Эффект билда (оценка) | Риск |
|---|---|---|---|---|---|
| 1 | Троттлинг кинематики толпы (stride 1/2/3 по дистанции + фаза, скип равного rotation) | `PrimumNpcCrowdDirector.cs:1096-1122,2193-2197` | −0.5…−1.2 мс/кадр (TransformChange+bounds) | −0.5…−1.2 мс/кадр (покадрово) | низкий–средний |
| 2 | `CombatServer.RecoverExistingEntities` по `SpawnManager.SpawnedObjects` | `CombatServer.cs:101-157` | −73 мс на f146, −~73 мс на старте | то же (один раз) | низкий |
| 3 | `DockingWorld.ScanExistingOccupants` без `OverlapBox`, по `ZoneActorSnapshot.Ships` | `DockingWorld.cs:125-174` | −35 мс на f147 | то же (один раз) | низкий |
| 4 | Асинхронная загрузка голосов/металла по путям + `LoadAudioData`/`Loaded`-гард для `PlayOneShot` | `WorldAmbienceDirector.cs:1323-1333`, `DistantMetalAudio.cs:99-128,307-318`, `WorldSfxPool.cs:13-21` | −2×~250 мс, −20×~35 мс; avg −0.4…−0.7; −5 мс×36 | то же + короче первые секунды | низкий–средний |
| 5 | Реестры вместо `Resources.FindObjectsOfTypeAll` в FO-сдвигах | `GlobalMotionControlledRebaseSlice.cs:1073-1118,603-629` | −60…−70 мс на каждый rebase | то же | низкий |
| 6 | Ранние выходы `NpcBrain.Update/FixedUpdate` до `CanSimulate`/маркера, скип сна | `NpcBrain.cs:913-994,1351-1386,1998-2010` | −0.25…−0.45 мс/кадр | −0.1…−0.3 мс/кадр | низкий |
| 7 | `LifeSupportMechanism` — не писать трансформы дальше 100–120 м (время копить) | `LifeSupportMechanism.cs:214-269` | −0.1…−0.25 мс/кадр | −0.1…−0.2 | низкий |
| 8 | `GlobalSceneNativeExecutor.Update`: дешёвая проба каждый кадр, скан сцен по таймеру 0.25 с | `GlobalSceneNativeExecutor.cs:342-370` | −0.12…−0.15 мс/кадр | то же | низкий |
| 9 | `CityShadowBudget` накопитель сдвига камеры (вне-срез пачкой); аналогично `DoorVisibilityBudget` (2 Гц коллайдеры) | `CityShadowBudget.cs:396-409`, `DoorVisibilityBudget.cs:492-536,589-631` | −0.22…−0.35 мс/кадр | −0.06…−0.1 | низкий |
| 10 | Троттлинг/события падов (189+189 LateUpdate) | `DockPadPlatformMover.cs:56-81`, `DockPadVisualMarker.cs:57-73`, `PadStateSync.cs:450-466` | −0.18…−0.22 мс/кадр + dispatch | −0.1…−0.15 | низкий |
| 11 | Единый тик `MarketZone` (72) + `OuterCommZone` (69) с курсором и кэшем игрока | `MarketZone.cs:178-250`, `OuterCommZone.cs:138-150` | −0.15…−0.20 мс/кадр | −0.08…−0.15 | средний |
| 12 | `StormCellDirector`: статические `SetGlobal` один раз, массивы 10–15 Гц, фокус O(1), интенсивность 4–10 Гц | `StormCellDirector.cs:260-279,692-775` | −0.08…−0.13 мс/кадр + спайк 2 с | −0.05…−0.1 | низкий |
| 13 | `GlobalMotionWorld.Update`: `PrepareBaseline` только не-готовым | `GlobalMotionWorld.cs:227-232` | −0.05…−0.10 мс/кадр | то же | низкий |
| 14 | `SignDistanceCuller`: пропуск среза при стоячей камере / 256 срез | `SignDistanceCuller.cs:111-168` | −0.05…−0.08 мс/кадр | −0.03…−0.05 | низкий |

**Сумма «сделать сейчас» (без Canvas и без архитектурного WriteColliderPoses):**
- **Editor (в этом захвате):** **≈ −2.4…−4.3 мс/кадр** среднего (покадровые + время-зависимые), плюс снятие разовых спайков: f146 −73 мс, f147 −35 мс, f498/499 −~500 мс, f263..−~20×35 мс, f1315 −43 мс (если в этот же батч), f1349 −~65 мс, f1350/поезд — отдельно (п. «позже»). p90/p99 заметно улучшатся за счёт спайков; p50 — на ~2–4 мс.
- **Билд (оценка, 60 fps):** **≈ −1.5…−3.0 мс/кадр** на кадр + снятые однократные фризы и синхронные подгрузки аудио (время-зависимые части — ~¼ редакторной цифры, покадровые — как в редакторе; без EditorLoop/профайлера).

### Позже (нужен замер/средний риск/архитектура)

| Что | Где | Почему позже / эффект |
|---|---|---|
| Canvas 2.2 мс/кадр: бинарный A/B потребителей HUD | `HUDManager`, `ControlHintsUI`, `AltitudeUI` | Нет подтверждённого писателя; 0…−2.2 мс только после замера |
| `Physics.WriteColliderPoses` 499 мс/FO-rebase | `GlobalMotionControlledRebaseSlice.cs:368`, коллайдеры города | Безопасного минимального фикса нет; слияние статики/физика-архитектура |
| `ShipDeckNav` поезд `AddNavMeshData` 51 мс/палуба после rebase | `ShipDeckNav.cs:275-303,410-423` | Ленивая перерегистрация только для палуб с потребителями; средний риск |
| `MinePortalService.BuildWorld` 43 мс | `MinePortalService.cs:751-824`, `VoxelMineWorldView.cs:108-144` | Срезовая сборка чанков; средний риск |
| `NpcShipWorld`/`NpcShipController` дальняя децимация с `_navDt` | `NpcShipWorld.cs:145-166`, `NpcShipController.cs:990-992` | В городе ~0; в дальних сценах −0.2…−0.6; средний риск |
| `PrimumLightPool.CheckCore` partial-select и один проход применения | `PrimumLightPool.cs:698-997` | Контракт диагностики T-LIGHT; −0.04…−0.07 avg |
| `FarmScan` бюджет 1.5→0.5 мс / поиск под `Primum_farms` | `WorldAmbienceDirector.cs:912-951` | −0.1…−0.15 мс/кадр на ~15 с; низкий приоритет |
| `ParomRoute` двойной `AnchorsMoved` / троттлинг стоящих маршрутов | `ParomRoute.cs:318-355,821-838` | −0.03…−0.06; низкий приоритет |
| `CommTowerLights`/`Audio`/`Animator` централизация (240 Update/кадр), `ShipPartShake` троттлинг | `CommTowerLights.cs:53-76`, `ShipPartShake` | −0.05…−0.1 суммарно; низкий приоритет |
| `UIElementsRepaintPanels` 47 мс на f933 + `FontEngine` 10 мс | не атрибутировано | Одноразово (вероятно, первое открытие UITK-окна); воспроизвести |
| `GlobalMotionControlledRebaseSlice.ClearShiftedParticles` полные сканы | `:1120-1143` | Тот же паттерн `Resources.FindObjectsOfTypeAll`, в self-топ не попал; сделать вместе с п.5 |

### Не трогать (редактор/движок/шум или ловушки)

- `EditorLoop` 24.55, `Profiler.FlushMemoryCounters` 2.44, `OpenWin32Handle` 1.00 — редактор/профайлер/окна; в билде отсутствуют (рычаг — только воркфлоу владельца: лейаут без SceneView, Profiler закрыт вне захватов).
- `FinalizeUpdateTask` 3.16, `WaitForJobGroupID` 1.64, `ExecuteRenderQueueJob` 1.08, `BuildDrawListsJob` 0.85, `FindDrawInstancesJob` 0.49, `SRPBatcher.Flush` 0.38, `Inl_On Record Render Graph` 0.43 — рендер/джобы движка, не скриптовые правки.
- `Physics.SwapPhysXBuffersJob` 1.19 / `PxScene.simulate` 0.68 / `ScScene.*` — физика на 2.8 fixed-шагах/кадр (в билде ~1 шаг/кадр); не трогаем без отдельного физического аудита.
- `BehaviourUpdate` 0.64 / `LateBehaviourUpdate` 0.36 self — распределённый overhead сотен мелких `Update`; лечится только централизацией (§6), не «оптимизацией» конкретного вызова.
- `ParomStation`/`OuterCommZone`-подобные мелкие 0.01–0.04 — не стоят риска сейчас.
- `VisibilityDirector` после rebase 6.7 мс (f1350) — транзиентный тик, политика/HLOD работают; не трогать.
- Транзакция FO (`TryPrepare/Apply/Rebuild/Validate`, `Physics.SyncTransforms` в `:368`, rollback) — не ослаблять семантику ради снятия спайка; только безопасные замены сканов (п.5).

### Ожидаемый итог по кадру (честно)
- **Editor Play:** средний 68.25 → **≈ 63–66 мс** после батча «сейчас» (без Canvas и без WriteColliderPoses); p99 218 → заметно ниже за счёт снятия 74/35/259/259/43/65 мс спайков и поезда палуб (если включить §2.6); p50 61.3 → ~57–59.
- **Билд (60 fps):** основной выигрыш — скриптовые ms/кадр ~−1.5…−3 (плюс отсутствие EditorLoop 24.6 и Flush 2.4, которые в редакторе и так дают ~27 мс пола); спайки загрузки/аудио/FO всё равно надо снимать — они не редакторные. Canvas и `WriteColliderPoses` — единственные крупные неизвестные; без замера/архитектуры их вклад не обещается.

## 8. Проверка владельцем (Play Mode агентом не запускался)

1. **Compile:** Console → 0 errors, 0 новых warnings после батча правок (каждый подтикет отдельным диффом, с `T-PERF70` в комментариях).
2. **Спайки:** новый захват того же сценария (вход в мир → город → портал шахты → F8/F9): проверить отсутствие кадров >100 мс с `CombatServer.RecoverExistingEntities`, `DockingWorld.ScanExistingOccupants`, `DistantMetalAudio.BuildBanksAndSources`, `LoadVoiceFolders`, `MinePortalService.BuildWorld`; `FO.Rebase.*` без `ShiftCarryCaches`/`PublishNetworkTeleport` (WriteColliderPoses остаётся), `ShipDeckNav` не спамит `AddNavMeshData` после F8/F9.
3. **Толпа/трансформы:** визуально дальние кинематик-тела 60–180 м (особенно в редакторе 14 fps), граница перехода в полное тело, F8/F9, диалог/урон в ближнем кольце; `TransformChangeSystem`/`UpdateRendererBoundingVolumes` вниз.
4. **UI:** A/B по `HUD_Canvas` (§3): зафиксировать, какой блок даёт `Canvas.SendWillRenderCanvases`; проверить подсказки F1, панель высоты, legacy-тексты, UI Toolkit-окна (инвентарь/карта/крафт — отдельный маркер).
5. **Симуляция/мир:** NPC на палубах и пароме, рынок (E/T), станции (лампы/платформы), шторм (рост/молнии), лампы день/ночь, тени города при ходьбе и F8/F9, звук голосов/металла после загрузки.
