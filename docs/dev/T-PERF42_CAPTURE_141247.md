# T-PERF42 — запись 14:12:47: скрытые глобальные сканы, звуковые подгрузки и пересборки UI

Источник: `ProfilerCaptures/ProjectC_client_2026-12-09_14-12-47.data`, 600 кадров.
Запись сделана через ~1 ч после T-PERF41 в том же районе Steamworks (2 069 домов,
игрок на ногах). Устойчивый срез — f60–598 (539 кадров).

Метод: `ProfilerDriver.LoadProfile` + `GetRawFrameDataView` (главный поток),
`Scene` = `UpdateScene`, `Render` = `RenderPlayModeViewCameras`; вложенные маркеры
включают детей, «self» — собственное время маркера. Отдельно разобран GC по родителю
`GC.Alloc` (маркер-родитель = источник аллокации) и счётчики памяти/геометрии.

## Замер

| f60–598 | p50 | p95 | p99 | max |
|---|---:|---:|---:|---:|
| Полный кадр, мс | 79,86 | 109,16 | 122,56 | 1307,9 |
| Игровой CPU (`Scene` + `Render`), мс | 48,86 | 63,68 | 72,47 | 120,69 |
| `UpdateScene`, мс | 41,86 | 56,96 | 66,08 | 114,64 |
| `RenderPlayModeViewCameras`, мс | 7,08 | 9,03 | 10,49 | 16,14 |
| `PhysicsFixedUpdate` (4–5 шагов), мс | 18,65 | 24,28 | 26,85 | 30,86 |
| `EditorLoop` (только Editor), мс | 20,23 | 39,54 | 54,92 | 1245,4 |
| Аллокации PlayerLoop GC, КиБ | 2,80 | 47,9 | 118,1 | 351,8 |
| GPU Frame Time, мс | 22,97 | 43,53 | 50,02 | 60,79 |
| Triangles, млн | 12,80 | 21,24 | 21,24 | 21,29 |

Относительно T-PERF41 (p50 игрового CPU 57,86 мс) кадр подешевел до 48,86 мс.
Остаточные пики — не работа в кадре, а **периодические глобальные сканы сцены**:
`BehaviourUpdate` 20–29,7 мс на кадрах f68, f442, f519, f542, f568, f592.

### Куда уходил кадр (self, f60–598)

| Маркер | мс/кадр | max (кадр) | Комментарий |
|---|---:|---:|---|
| `FinalizeUpdateTask` | 9,62 | — | PhysX-задача внутри `PxScene.simulate` |
| `PxScene.simulate` | 3,06 | 7,19 | 4–5 шагов физики на кадр |
| `Canvas.SendWillRenderCanvases` | 2,15 | 3,73 | пересборка uGUI-канваса **каждый кадр** |
| `Physics.SwapPhysXBuffersJob` | 1,82 | — | Unity internal |
| `Idle` (main) | 1,39 | — | ожидание задач |
| `WaitForJobGroupID` | 1,19 | — | ожидание задач |
| `AI.NpcBrain.FixedUpdate` | 0,91 | 3,06 | 530 вызовов/кадр |
| `GPUResidentDrawer` | 2,16 | 8,36 | CPU-часть GRD |
| `NPC.Nav.Lidar.Course` | 0,77 | 4,00 | NPC-корабли |
| `BuildDrawListsJob` (Burst) | 0,76 | 2,15 | |
| `Physics.Raycast` | 0,72 | 1,94 | gameplay-запросы |
| `Physics.CapsuleCastNonAlloc` | 0,59 | 2,10 | NPC/игрок |
| `NPC.Nav.Cruising` | 0,57 | 12,00 | NPC-корабли |
| `WorldAmbienceDirector.Update` | 0,49 | 16,69 | пики — см. ниже |
| `UIManager.Update` | 0,43 | 17,27 | пики — см. ниже |
| `Ship.Controller.FixedUpdate` | 0,34 | 3,27 | |

### Пики `BehaviourUpdate` — что внутри (точечный разбор кадров)

| Кадр | Полный кадр | `BehaviourUpdate` | Внутри |
|---|---:|---:|---|
| f68 | 20,85 | `UIManager.Update` | скан `FindObjectsByType<UIDocument>` |
| f542 | 11,07 + 10,21 | `UIManager.Update` + `WorldAmbienceDirector.Update` | скан документов + скан локального игрока |
| f568 | 27,90 | 11,56 + 13,81 | то же + первая подгрузка клипа металла |
| f592 | 29,72 | 10,55 + 16,69 | то же + `SoundManager.LoadFMODSound` 4,84 мс |
| f519 | 19,95 | 11,79 | скан документов |
| f442 | 23,57 | 15,54 | скан локального игрока |

`FindObjectsByType<T>` в Unity 6.5 для managed-типов делает глобальный обход объектов:
на наборе сцен Steamworks **141 365 Transform** один вызов `UIDocument`/`NetworkPlayer`
стоил **8–10 мс** (замер в редакторе: 21 документ — 10,6 мс/вызов; 0 `NetworkPlayer`
— 9,4 мс/вызов). Периодические вызовы шли из:

- `UIManager.HandleUiToolkitHooks` — раз в 2 с (10–12 мс);
- `WorldAmbienceDirector.TickAntiGravity` / `MaintainAudioListener` — раз в 1–2 с (10–15 мс);
- `AudioMixDefaultsApplier` / `RuntimeAudioTuner` — раз в 0,5 с до первого спавна
  (в редакторе маскировалось готовым тюнером; в билде — постоянно).

### Аллокации и подгрузки

| Источник | Всего | Комментарий |
|---|---:|---|
| `ProjectC.Startup.Audio.FarmScan` | 29–47 КиБ пиками | одноразовый скан ферм, T-PERF41 |
| `Audio.Mixer.RouteStage` | 76–197 КиБ пиками | инкрементальный скан `AudioSource` каждые 2,5 с |
| `ChartTrackRecorder` | 132 КиБ (1 кадр) | автосейв журнала раз в 30 с |
| `ShipPositionServer.Update` | 41 КиБ пиками | сохранение позиций раз в 5 с |
| `SoundManager.LoadFMODSound` / `AsyncReadManager.SyncRequest` | 4,8–6,4 мс пиками | первый `PlayOneShot` клипов металла (`loadType: Compressed In Memory`, `preloadAudioData: 0`) |
| `Canvas.SendWillRenderCanvases` | 13,8 КиБ за запись | не GC, а пересборка батчей |

Память на конце записи: total used 14,9 ГБ, mesh 3,17 ГБ, texture 2,52 ГБ, gfx 5,21 ГБ,
GC used 1,25 ГБ. GC-пауза f150 — 49 мс (`GarbageCollector.CollectIncremental` +
`GC.Collect` 28,8 мс): это плата за большой managed-heap, не за отдельную утечку.

## Что изменено

| Путь кадра | Исправление |
|---|---|
| `UIManager.HandleUiToolkitHooks` 10–12 мс каждые 2 с | `FindObjectsByType<UIDocument>` заменён на сбор по корням сцен (`GetRootGameObjects` + `GetComponentsInChildren<UIDocument>(true)`). Стриминговые `WorldScene_*` пропускаются: в них 150k+ объектов и нет UI Toolkit-окна (UI живёт в Bootstrap / DontDestroyOnLoad). Скан двух лёгких сцен — 0 мс на 10 итераций (замер). Глобальный `FindObjectsByType` остался только как fallback, когда в лёгких сценах не нашлось ни одного документа. |
| `WorldAmbienceDirector.FindLocalPlayer` 10–15 мс раз в 1–2 с | Локальный игрок берётся из `NetworkManager.SpawnManager.GetLocalPlayerObject()` (O(1)); это убирает сканы из `TickAntiGravity` и `MaintainAudioListener`. |
| `AudioMixDefaultsApplier` / `RuntimeAudioTuner` | Те же O(1)-получения игрока для footsteps/vocals; `FindAnyObjectByType<ShipAltitudeAudio>` и `CraftingStationAudio` разрежены с 0,5 до 2 с (компоненты появляются позже — посадка в корабль/станция). |
| `DistantMetalAudio` 4,8–6,4 мс на первый клип, пик 16,7 мс (f592) | После загрузки банков вызывается `AudioClip.LoadAudioData()`: сжатые данные 48 клипов грузятся в фоне заранее, первый `PlayOneShot` больше не делает `AsyncReadManager.SyncRequest`. |
| `Canvas.SendWillRenderCanvases` 2,15 мс/кадр | `ControlHintsUI.UpdateFade` писал `CanvasGroup.alpha` каждый кадр даже на устоявшейся альфе 1,0 — HUD-канвас пересобирался всё время. Теперь альфа пишется только при изменении. |
| `ConstellationStargazerOverlay` | `style.opacity` записывается только при изменении (раньше — каждый кадр). |
| `UIManager.HandleUiPointerSounds` ~0,43 мс/кадр | hover-луч `GraphicRaycaster.RaycastAll` — не чаще 20 Гц; `PointerEventData` переиспользуется (GC в `EventSystem.Update`). |
| `ShipHudController` (полётный HUD, UI Toolkit) | HUD пересобирался каждый кадр: `Refresh` → 10 Гц, `_modulesContainer.Clear()` + новые `Label`/`VisualElement` только при смене подписи состава/состояния/перегрева, `Q("env-wind")` заменён кэшем, `FindAnyObjectByType<ChartMarkManager>` — на `ChartMarkManager.Instance`. В стартовой фазе записи HUD стоил 12,9 мс и держал `UIElements.UpdatePanels`/`RepaintPanels` горячими. |

## Ожидаемый эффект

- Пики `BehaviourUpdate` 10–29 мс на f68/f442/f519/f542/f568/f592 должны исчезнуть
  (≈ −10 мс на кадр раз в 2 с + −8…15 мс на кадр раз в 1–2 с от скана игрока).
- Первые проигрывания металла больше не дают 4,8–6,4 мс `SyncRequest`
  (и пик 16,7 мс на f592).
- HUD-канвас: `ControlHintsUI` больше не пишет `CanvasGroup.alpha` на устоявшейся
  альфе. `Canvas.SendWillRenderCanvases` стабильно стоил 2,15 мс/кадр при отсутствии
  TMP-перестроений — самая вероятная причина отпала; подтверждение — повторным захватом.
  Если пересборка останется, следующий подозреваемый — фоновые `Image` стеклянных
  карточек (много вершин на один пересчёт), их пробовать разделять по отдельным канвасам.
- GC: минус мелкие аллокации от hover-луча и от HUD-модулей в полёте.

## Что осталось (и почему не трогалось)

- **Физика.** 18,65 мс p50 — 4–5 шагов PhysX при кадре 50–80 мс. При 22 динамических
  телах это в основном broadphase по 60 028 статических коллайдеров. Рычаг — объединение
  статических коллайдеров кварталов (отдельная контент-задача) либо `Time.maximumDeltaTime`
  (правка `ProjectSettings`, нужно решение пользователя — замедляет игровое время на
  тяжёлых кадрах).
- **GPU.** p95 43,5 мс при 12,8–21,2 млн треугольников. Если CPU уйдёт ниже GPU,
  следующий рычаг — бюджет теней/LOD0, а не скрипты.
- **`AI.NpcBrain.FixedUpdate`** (0,91 мс/кадр, 530 вызовов): `PlatformRideHelper.DetectPlatform`
  кастуется каждый физический тик на каждого NPC с `platformCarry`. Можно разрежать
  проверку потери платформы до 15–20 Гц (поза платформы читается из кэша), но это
  меняет поведение экипажа на палубах — отдельным проходом с проверкой.
- **`NPC.Nav.WallFollow` / `Lidar.Course`** (2,3 мс/кадр включительно, пики 8,4 мс):
  веер лидара — до 17 секторов × 1–2 луча на сближение. Уменьшение `lidarStepDeg`
  или числа двойных проверок меняет траектории обхода — нужен отдельный замер поведения.
- **`VisibilityDirector`** (1,8 мс пиками раз в ~10 с) и `CityShadowBudget` (2,4 мс пиками) —
  уже срезаны T-PERF41; остались равномерные пики бюджетов.
- **Managed heap 1,25 ГБ** и пауза GC 49 мс — следствие объёма мира; уменьшать только
  системно (пулы/структуры данных), это не одна правка.

## Проверка

1. Unity → Compile: **0 errors** (проверено, `Assembly-CSharp` собран).
2. Play Mode у пользователя: зайти в район Steamworks, походить пешком и полетать.
   Ожидание: нет фризов ~10–15 мс раз в 2 секунды при ходьбе и в полёте; клики/hover
   по HUD и UI Toolkit-окнам звучат как раньше.
3. F1 — подсказки управления появляются/исчезают плавно, без «залипания» звука.
4. F11 — тюнер по-прежнему подхватывает громкости игрока/корабля; в полёте HUD
   обновляется (10 Гц), полосы скорости/топлива/высоты живые.
5. Металл «где-то там»: первый скрип/гул не даёт одиночного фриза.
6. F8/F9 — HUD, дома и звук остаются на месте после ребейза.
7. Повторный захват: сравнить p95 игрового CPU, пики `BehaviourUpdate`, 
   `Canvas.SendWillRenderCanvases`, `SoundManager.LoadFMODSound`,
   `UIManager.Update`, `WorldAmbienceDirector.Update`.
