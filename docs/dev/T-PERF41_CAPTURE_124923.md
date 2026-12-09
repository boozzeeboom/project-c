# T-PERF41 — запись 12:49:23: комплексный проход по горячим точкам кадра

Источник: `ProfilerCaptures/ProjectC_client_2026-12-09_12-49-23.data`, 566 кадров.
Запись сделана через несколько минут после T-PERF40 на том же районе Steamworks
(2 069 домов) и на том же билде сцены. Устойчивый срез — f44–562 (519 кадров).

Метод: `ProfilerDriver.LoadProfile` + `GetRawFrameDataView` (главный поток),
`Scene` = `UpdateScene`, `Render` = `RenderPlayModeViewCameras`; вложенные маркеры
включают детей, «self» — собственное время маркера.

## Замер

| f44–562 | p50 | p95 | p99 | max |
|---|---:|---:|---:|---:|
| Полный кадр, мс | 87,84 | 116,17 | 133,83 | 157,76 |
| Игровой CPU (`Scene` + `Render`), мс | 57,86 | 72,92 | 79,20 | 93,17 |
| `UpdateScene`, мс | 51,19 | 65,51 | 72,92 | 84,93 |
| `RenderPlayModeViewCameras`, мс | 6,73 | 8,41 | 8,88 | 10,99 |
| `PhysicsFixedUpdate` (5 шагов), мс | 19,87 | 24,66 | 26,18 | 33,65 |
| `EditorLoop` (только Editor), мс | 20,08 | 39,84 | 49,34 | 64,11 |
| Аллокации PlayerLoop GC, КиБ | 9,31 | 55,85 | 251,85 | 483,17 |
| GPU Frame Time, мс | 21,94 | 41,29 | 44,62 | 46,93 |
| Triangles Count, млн | 12,45 | 19,43 | 20,12 | 20,30 |

Относительно T-PERF40 (p50 игрового CPU 89,0 мс) кадр подешевел до 57,86 мс.
Пики `Flush DSP connections` на 152–182 мс исчезли: `PostLateUpdate.UpdateAudio`
теперь max 1,73 мс — эффект аудиодиректоров T-PERF40. Остались другие пики:
`ShipPositionServer.Update` 29,47 мс (f438), `UIManager.Update` 14,40 мс (f319)
и 11,81 мс (f364), `WorldAmbienceDirector.Update` 13,58 мс (f58) и 10,77 мс (f391),
`CityLifeAudio` 36,74 мс (f75), `RuntimeAudioTuner.Update` 45,9/35,8 мс (f21/f22).

### Куда уходил кадр (self, f44–562)

| Маркер | мс/кадр | max (кадр) | Комментарий |
|---|---:|---:|---|
| `NpcShipWorld.FixedUpdate` | 2,21 | 10,26 (f104) | NPC-корабли, навигация |
| `SteamworksMotionDirector.Update` | 2,04 | 5,49 (f71) | движимые части 2 069 домов |
| `NPC.Nav.Cruising` | 1,98 | | внутри `NpcShipWorld` |
| `AI.NpcBrain.FixedUpdate` | 1,49 | | 575 вызовов/кадр |
| `NpcBrain.Update` | 1,21 | 6,63 (f117) | |
| `Lidar.Probe` | 1,17 | | NPC-корабли |
| `WindManager.FixedUpdate` | 1,12 | | + `Wind.Spline.NearestMiss` 1,03 |
| `ParomRoute.Update` | 0,49 | | из них `Physics.SyncTransforms` 0,45 |
| `CityShadowBudget.Update` | 0,46 | 4,19 (f391) | полный перемер 53k записей раз в 4 тика |
| `HouseDiscovery.Update` | 0,43 | 4,02 (f63) | 77,6 КиБ GC |
| `DoorVisibilityBudget.Update` | 0,38 | 4,17 (f60) | |

### Аллокации (GC Alloc, f44–562)

| Источник | Всего | Вызовов | Кадров | Комментарий |
|---|---:|---:|---:|---|
| `WorldAmbienceDirector.BuildFarmBarks/FarmScan` | 7 274 КиБ | 128 061 | 193 | обход `COL`/`PRIMUM_LIGHTS`/района |
| `AudioMixRouter.Update` / `Audio.Mixer.RouteStage` | 836 КиБ | 3 297 | | пик 479,4 КиБ (f119) |
| `GUIUtility.BeginGUI` | 800,7 КиБ | | | IMGUI-оверлеи (Debug/Tuner) |
| `NetworkPlayer.InteractionHint` | 206,7 КиБ | 4 325 | | |
| `ShipController.FixedUpdate` | 193,2 КиБ | | | телеметрия |
| `StatsServer.FixedUpdate` | 187,6 КиБ | | | |
| `GlobalSceneNativeExecutor.Update` | 151,2 КиБ | 3 строки | | `Scene.name` — не трогали (FO fail-closed) |
| `CharacterPanelSettings.ValidateLayout` | 156 КиБ | | | |
| `StormCellDirector`, `PrimumLightPool`, `ShipCargoVisual` | 71,5 / 63,8 / 40,5 КиБ | | | |

## Что изменено

### Steamworks: движимые части и звук домов

| Путь кадра | Исправление | Что сохранено |
|---|---|---|
| `SteamworksMotionDirector.Update` 2,04 мс | Радиусы анимации 120/160 → **95/115 м**; новый порог `fullRateDistance = 45 м` (вплотную — каждый кадр, 45–115 м — через кадр по чётности `Time.frameCount`); срез проверки 2 000 → 1 024. Регистрация/снятие частей — O(1) по индексу (swap-remove), позиции читаются из параллельного `LivePositions` без `transform.position`, анимация идёт по компактному списку `Near`. | Гистерезис near/far, абсолютная фаза (Spin/Swing/Slide), `_useUnscaledTime`, `Bind` и поля инспектора. Floating Origin: `SyncWorldRebaseIfNeeded` сдвигает кэш позиций по дельте якоря. |
| `SteamworksMover` | Кэш `Transform` и нормализованной оси в `Bind`, без нормализации в каждом `Apply`; поля индексов `LiveIndex`/`NearIndex`, `IsVeryNear`. | Логика позы и `Apply` не менялась. |
| `SteamworksAudioDirector` / `SteamworksAmbientAudio` | O(1) регистрация/снятие; слышимость считается по `distanceSqr` (`UpdateAudibilitySqr`), акценты тикают только по списку `Audible`; `GlobalVolume.set` — ранний выход по `Mathf.Approximately` и обновление только слышимых домов; сдвиг кэша позиций при ребейзе. | Клипы, громкости, радиусы near/far, микшер, счётчик `STW N` и ползунок «Быт домов». |

### Аудио, IMGUI, башни

| Путь кадра | Исправление |
|---|---|
| `WorldAmbienceDirector` 7,27 МБ GC | `BuildFarmBarks` не спускается в `COL`, `PRIMUM_LIGHTS` и в корни `Primum_тороговая*`; `MaintainAudioListener` чистит слушатели только при смене целевой камеры/набора сцен и только активные (`FindObjectsInactive.Exclude`, `FindObjectsSortMode.None`). |
| `AudioMixRouter.Update` 836 КиБ | Инкрементальный скан: первый проход — `Include`, дальше `Exclude` + `FindObjectsSortMode.None`, срез 64 источника за кадр, `HashSet<ulong>` уже маршрутизированных по `EntityId`, пересканирование при смене `sceneCount`. `_owners` больше не чистится вслепую каждый проход. |
| `CityLifeAudio` 36,74 мс (f75) | `FindAdminTransform` ищет админ-корень ограниченным обходом: сначала `STREETS` (мелко), затем его поддерево, затем весь мир с бюджетом 120k узлов, минуя генеративный район и `PRIMUM_LIGHTS`; результат кэшируется. `GameObject.Find` по всем 150k объектов больше не вызывается — админ-корень лежит на 5–6 уровне вложенности и прежний поиск по 3 уровням его терял. |
| IMGUI 800 КиБ | `RuntimeAudioTuner`: `useGUILayout` включается только при видимом оверлее; `DayNightController` синхронизирует `useGUILayout` с фактической видимостью отладочной информации. |
| `CommTowerAudio` | Петли гула/дизеля/серво стартуют выключенными; слышимость проверяется раз в 0,5 с (фаза по инстансу, `SteamworksListenerProbe`), гистерезис `+40 м`. |

### Бюджеты теней, discovery, ветер

| Путь кадра | Исправление |
|---|---|
| `CityShadowBudget.Update` 4,19 мс (f391) | Вместо единовременного перемера всех ~53k записей раз в 4 тика — фоновый срез по 4 096 записей за тик; Δ-граница считается по смещению камер за кадр (`frameDelta`); центры и прошлые позиции камер сдвигаются при Floating Origin по якорю; `renderer == null` проверяется только при фактическом переключении теней. |
| `DoorVisibilityBudget.Update` 4,17 мс (f60) | Кэш позиции группы, Δ-граница по `frameDelta`, сдвиг при ребейзе; таймер теней смещён на пол-интервала, чтобы не совпадать по кадру с `CityShadowBudget`; проверка `root == null` — только при переключении. |
| `HouseDiscovery.Update` 4,02 мс (f63) | Позиции маркеров кэшируются (`Vector3[]`) и пересобираются только при смене `SceneManager.sceneCount` или разрушении первого маркера; проверка по квадрату расстояния; локальный игрок кэшируется и ищется через `TryGetComponent`; `_discoveredIds.Contains` — только для маркеров в радиусе. |
| `WindVisualStreaks` | Позиции домов кэшируются и сдвигаются при ребейзе. |

### Корабли, паром, ветер

| Путь кадра | Исправление |
|---|---|
| `ShipPositionServer.Update` 29,47 мс (f438) | Кэш кораблей живёт до `InvalidateShipCache()`/смены набора сцен (TTL в 5 с истекал ровно к каждому сейву); `GetCachedParoms` берёт `ParomRoute.Active`; списки DTO переиспользуются, `transform.position/rotation` читаются один раз на корабль; периодическая запись файла — в фоне, `SaveNow()` перед выходом — блокирующая (`SaveAllBlocking`), чтобы не потерять последний снапшот. |
| `PlayerPositionServer` | Игроки берутся из `NetworkManager.Singleton.ConnectedClientsList`, компоненты — через `TryGetComponent`. |
| `ParomRoute.Update` | `RouteId` кэшируется; список станций пересобирается только при `< 2`, длины — только при несовпадении счётчика или смещении якорей; `PhysicsSyncCoordinator.Request()` — только когда наблюдатель в 60 м от тележки. |
| `WindManager.FixedUpdate` | Детекция зоны — не чаще раза за рендер-кадр (при 4–5 подшагах `FixedUpdate`); в `DetectShipsInZone` — Δ-граница по неравенству треугольника: дорогой `SplineUtility.GetNearestPoint` не вызывается, если корабль гарантированно вне коридора; при смещении < 0,25 м переиспользуется прошлый замер. Силы применяются каждый `FixedUpdate`, как раньше. |

### AI, навигация, статы

| Путь кадра | Исправление |
|---|---|
| `NpcBrain.FixedUpdate/Update` | Анимационные параметры — по `Animator.StringToHash`, неизменные `SetFloat/SetBool/SetTrigger` не отправляются; фаза тика размазана по инстансу (`GetEntityId`), чтобы 575 мозгов не тикали в один кадр; поиск ближайшего врага — только в `Aggressive` или при уже включённой агрессии, с ранним отсевом по `d > bestDistSq`; `SetDestination` не вызывается, если цель сдвинулась ≤ 5 см. |
| `NpcShipController` | Буфер попаданий о стену стартует с 256 и больше не растёт (потолок); `IsWallCollider` отсекает коллайдеры без `Rigidbody` до `GetComponentInParent<ShipController>()`. |
| `StatsServer.FixedUpdate` | Прямой вызов `NetworkPlayer.ReceiveStatsSnapshotTargetRpc(snap)` вместо рефлексии + `Activator.CreateInstance` + `object[]`; `TryGetComponent`; строка `reason` для XP создаётся только при включённом debug-логе. |
| `DoorController` | Коллайдер взаимодействия ищется один раз (`_interactionColliderResolved`). |

### UI и визуалы

| Путь кадра | Исправление |
|---|---|
| `UIManager.Update` 14,4 мс (f319) | `UIDocument` ищутся только активные (`FindObjectsInactive.Exclude`, `FindObjectsSortMode.None`). |
| `NetworkPlayer.InteractionHint` 207 КиБ | `MarketZoneRegistry.All` возвращает конкретный `Dictionary<string, MarketZone>` вместо `IReadOnlyDictionary`: `foreach` по интерфейсу боксовал энумератор (~48 Б на вызов). Тот же источник — 71,5 КиБ в `StormCellDirector`. |
| `CharacterPanelSettings.ValidateLayout` 156 КиБ | Снапшот статов игнорируется при закрытом окне; `ApplyTierClass` не снимает/добавляет класс, если он уже стоит. |
| Торговля | `MarketZone.LocationId` кэшируется по `ReferenceEquals` конфига; `FindObjectsByType<NetworkPlayer>` в `PollLocalPlayerZone` — только при debug-логе. |
| `ShipCargoVisual`, `ShipController` | Корневой корабль кэшируется; `ShipTelemetryState.ToString()` не вызывается каждый тик. |
| `PickupDeckRide` | Поиск платформы под ногами — раз в 0,2 с (фаза по инстансу), на палубе — покадрово. |
| `Billboard` | Дистанция пересчитывается раз в 8 кадров; дальше 75 м билборд не доворачивается. |
| `EngineThrusterVisual` | Ранний выход, когда двигатель стоит и позы устоялись, и когда камера дальше 220 м. |

### Совместимость Unity 6.5

Проект перешёл на Unity 6.5, где `Object.GetInstanceID()` помечен `[Obsolete(error: true)]`
(CS0619). Все новые фазовые смещения и ключи источников переведены на
`EntityId.ToULong(GetEntityId())` — тот же приём, что уже используется в `NpcAttacker`,
`SpringArmCamera` и `SkillAnimationPlayer`.

## Ожидаемый эффект

Точный повторный замер не делался; по стоимости найденных путей ожидается:
`SteamworksMotionDirector` −1,2…1,5 мс, бюджеты теней −0,5…0,8 мс на тик (и исчезновение
пиков 4,2 мс), `HouseDiscovery` −0,3 мс и −78 КиБ/кадр в среднем, `WorldAmbienceDirector`
−7 МБ GC за запись, `AudioMixRouter` −0,8 МБ, IMGUI −0,8 МБ, `ShipPositionServer`
−29 мс пиков, `WindManager` −0,5…1,0 мс, AI −0,5…1,0 мс.

## Что осталось

- **Физика.** 19,87 мс p50 — это пять шагов PhysX на кадр (кадр 57,86 мс при
  `fixedDeltaTime` 0,02 с). Стоимость шага сама по себе — 3,5–4,5 мс; сократится
  вместе с кадром.
- **Editor.** `EditorLoop` p50 ~20 мс и `Profiler.FlushCounters` — цена Play Mode
  и записи, в билде их нет.
- **GPU.** p95 41,3 мс при 12,5–20,3 млн треугольников (LOD0 + теневой проход).
  Если после правок CPU уйдёт ниже GPU, следующий рычаг — бюджет теней/дистанция
  LOD0, а не новые правки скриптов.
- **`GlobalSceneNativeExecutor.Update`** 151 КиБ — строки `Scene.name`. Не трогали:
  каталог FO fail-closed по хэшу сцены, правка требует перепечки каталога (`T-FO09S`).
- **`NpcShipWorld.FixedUpdate` / `NPC.Nav.Cruising` / `Lidar.Probe`** (2,2 мс, пик
  10,3 мс) — следующий кандидат: тики навигации NPC-кораблей и лидара. В этом
  проходе не менялись, чтобы не смешивать поведение навигации с оптимизацией.
- **`Mono.JIT`** размазан по десяткам `Update`; единого горячего места нет.

## Проверка

1. Unity → Compile: **0 errors** (проверено; `Assembly-CSharp` пересобран).
2. Play Mode у пользователя: зайти в район `Primum_тороговая _аллея_жилые_районы_генератив_1`.
   Ожидание: движимые части крутятся у домов рядом и стоят на 100+ м; звук домов
   и башен появляется у стен и пропадает на удалении; нет фризов на 30+ мс при сейве.
3. F11: счётчик `STW N` по-прежнему 2 069, ползунок «Быт домов» действует.
4. F8/F9: дома, движимые части, двери и тени остаются на месте после ребейза.
5. Проверить сохранение позиций: `SaveNow` перед выходом пишет файл синхронно
   (последняя позиция корабля не теряется).
6. Повторный захват профиля — сравнить p95 игрового CPU, `SteamworksMotionDirector.Update`,
   `CityShadowBudget.Update`, `DoorVisibilityBudget.Update`, `HouseDiscovery.Update`,
   `ShipPositionServer.Update`, GC по `WorldAmbienceDirector` и `AudioMixRouter`.
