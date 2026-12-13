# T-MPREV01 шаг 6 — Производительность и архитектура: хост платит за всех

> Источник: аудит сабагента №6 (парсер тел Update + ручная вычитка топа);
> ключевые места перепроверены главным агентом:
> `new Matrix4x4[_currentCount]` (`DistantCloudManager.cs:175`,
> `NearCloudRenderer.cs:236` — файл в `Scripts/Core/`, не в `World/Clouds`),
> некэшированный `FindGameObjectWithTag("Player")` (`DistantCloudManager.cs:260`,
> `NearCloudRenderer.cs:314`), автосейв каждые 30 c (`StatsServer.cs:727-738,911`),
> `new List<ChunkId>()` в Update (`ChunkLoader.cs:385`).
> Топология: dedicated-сервера нет — весь серверный код выполняется **на хосте**
> и конкурирует за главный поток с его рендером и UI. Каждый серверный
> `Update/FixedUpdate` платит ×N клиентов.

## 1. Количественная картина (grep по Assets/_Project, 1164 .cs)

| Метрика | Значение |
|---|---|
| Рантайм без `*/Editor/*` | 786 файлов |
| `Update/FixedUpdate/LateUpdate` (рантайм) | 171 / 10 / 28 = 209 методов |
| Тела Update-семейства >40 строк / >100 строк | 46 / 7 из 205 |
| Самые длинные тела | `NetworkPlayer.Update` 333, `ShipController.FixedUpdate` 260, `MotionBricksRuntimePlayback.Update` 161, `WindVisualStreaks.LateUpdate` 137, `StatsServer.FixedUpdate` 127, `CharacterWindow.Update` 123 |
| `GetComponent*` | 1021 вхожд., 281 файл; внутри тел Update — лишь 12 методов |
| `GetComponentsInChildren` | 117 вхожд.; в телах Update — 1 (Debug) |
| `FindObjectsByType` | 197 вхожд., 83 файла; в основном спавн/RPC, не кадр |
| `GameObject.Find*` | 51 вхожд., 34 файла |
| `Camera.main` | 75 вхожд., 39 файлов |
| LINQ | 33 вхожд. в 11 рантайм-файлах; в теле Update — 1 метод |
| Интерполяция `$"` | 2865 вхожд., 291 файл; в телах Update — 27 методов, большинство под гардами |
| `.text =` | 691 вхожд., 42 файла |
| `Physics.OverlapSphere` аллоцирующая | 5 вхожд./4 файла; NonAlloc — 3 |
| `Resources.Load` | 189 вхожд., 82 файла (лениво, не в кадр — по образцам) |
| `DontDestroyOnLoad` реальные вызовы | 73 в 54 файлах |
| `StartCoroutine` / `yield return null` / `new WaitForSeconds` | 110 / 98 / 44 |
| `static event` | 25 в 9 файлах |
| `Debug.Log*` | 2209 вхожд., 297 файлов |
| UI | доминирует UI Toolkit (`UIDocument` 25 ф., `VisualElement` 41 ф.); uGUI — остатки |
| God-классы рантайм | >2000 строк — 8 файлов, >1000 — 39, >500 — 94 |

Методологическая оговорка аудитора: «файл содержит X и Update» — не доказательство
горячести. Ниже только места, где тело метода реально прочитано; непрямые вызовы
(`GetPlayerPosition()` → `FindGameObjectWithTag`) вынесены отдельно.

## 2. ТОП дефектов

### P0 — каждый кадр / фрейм-стоппер на хосте

**1. `DistantCloudManager` — Find + SetFloat каждый кадр.**
Update → `ApplyHSVToMaterials()` + `GetPlayerPosition()`
(`DistantCloudManager.cs:122-128,258-262` — `FindGameObjectWithTag("Player")` без
кэша каждый кадр, подтверждено); `SetFloat/SetColor` ×4 на материал каждый кадр
(`:212-225`). На хосте конкурирует с серверной симуляцией за кадр.

**2. Облачные менеджеры — `new Matrix4x4[N]` в LateUpdate каждый кадр.**
`DistantCloudManager.cs:175`, `NearCloudRenderer.cs:236` (подтверждено). При 80 тучах
~5 КБ гарантированного GC на итерацию × каждый кадр. Там же некэшированный
`FindGameObjectWithTag` (`NearCloudRenderer.cs:314`) и `Vector3.Distance` (sqrt)
по каждой туче (`:188`). Правильный паттерн уже есть: `HorizonVeilRenderer.cs:181-196`.

**3. `StatsServer` — синхронный автосейв всех игроков в главном потоке.**
Каждые 30 c (`StatsServer.cs:911`) в FixedUpdate цикл по всем игрокам:
`BuildFullSaveData` + `Save`; репозиторий — `ToJson` + `WriteAllText` + `Delete` +
`Move` под lock, синхронно (`JsonCharacterDataRepository.cs:106-109`). На хосте —
фрейм-стоппер раз в 30 с: тормозит рендер хоста **и** серверный тик (задержка
репликации у клиентов). Растёт с размером сейва.

**4. `StatsServer.FixedUpdate` — работа по каждому клиенту на каждый тик (50 Гц × N).**
Цикл по `ConnectedClientsIds`, `TryGetComponent(out NetworkPlayer)` на каждого;
если игрок не на платформе — `ResolveRiddenPlatform` линейно сканирует все
`ParomRoute.Active` (`StatsServer.cs:718,750-866`). На хосте платит за всех
клиентов ×50 Гц; на чистых клиентах не выполняется вовсе.

### P1 — горячие серверные/UX-пути

**5. `ShipController.FixedUpdate` — 260 строк серверного шага на каждый корабль.**
Только не-сервер выходит рано; на хосте — полный шаг каждого корабля игрока и NPC
на 50 Гц × сумма по всем клиентам. Детали — шаг 3 §4.

**6. `CharacterWindow` — HP-поллинг каждый кадр при открытом окне.**
`RefreshHpFromNetworkVariable()` каждый кадр (`CharacterWindow.cs:673-676`):
`GetComponent<PlayerTarget>()` (`:4187`), `style.width` (layout invalidation,
`:4196`), `$"{curHp}/{maxHp}"` аллокация (`:4200`). Плюс ~9 ленивых подписок
опрашиваются каждый кадр в Update (`:591-669`) хотя это разовая операция.

**7. `ChunkLoader.Update` — `new List<ChunkId>()` каждый кадр безусловно.**
`ChunkLoader.cs:382-396`, аллокация на `:385` вне условий (подтверждено).

**8. `CommPanelWindow` — string alloc каждый кадр в состоянии Assigned.**
`_progressBar.title = $"{...}"` каждый кадр (`CommPanelWindow.cs:1437-1443`);
скан при этом правильно троттлится.

**9. `TargetingService` — аллоцирующие Overlap в боевом пути сервера.**
`Physics.OverlapSphere/Capsule/Box` (`TargetingService.cs:177,203,228,257`) +
`GetComponentInParent<IDamageTarget>()` по каждому хиту. На хосте сервер разрешает
атаки всех клиентов. Правильный NonAlloc-паттерн в проекте есть
(`CompanionPhysics.cs:21,41`; `PlatformRideHelper.cs:27`; `PrimumCrowdNpc.cs:425`).

**10. `NetworkPlayer` RPC-обработчики — `FindObjectsByType` полным сканом.**
HidePickup/CollectNpcLoot/OpenChest (`NetworkPlayer.cs:2619,2637,2653`): каждый
подбор = полный поиск по сцене + перебор с дистанцией; Everyone-RPC исполняется
на всех пирах. Реестр по NetworkObjectId снимает скан полностью (паттерн в проекте есть).

**11. `ParomRoute.PublishNet` — 4 записи NetworkVariable каждый Update.**
`ParomRoute.cs:341-344,434-440`: NGO помечает dirty каждый кадр; на хосте репликация
расходится на N−1 клиентов. Клиентская интерполяция спроектирована под снапшоты —
троттлинг до 10–20 Гц не повредит.

### P2 — утечки, средний GC, масштаб по клиентам

**12. Подписки на `static event` без отписки.**
`SpringArmCamera.cs:581-583` — лямбды на `SettingsManager` (отписаться нельзя в
принципе), отписок в OnDisable/OnDestroy нет — static держит камеру живой.
Аналогично `WorldCamera.cs:240-241`, `EscMenuWindow.cs:114,123,132,141,318`
(лямбды, `-=` в OnDestroy нет), `ViewDistanceApplier.cs:40-41`.
Эффект накапливается при пересоздании окон/камер. (Статические подписки с гардами
в `GraphicsEffectsApplier`, `AudioMixSettingsBridge`, `UiMotion` — по дизайну, не текут.)

**13. `HorizonVeilRenderer` — 8× SetColor/SetFloat по материалу каждый Update**
безусловно (`:161-179,198-210`).

**14. `ServerStormManager` — LINQ + 3×`ToArray()` в серверном синке** раз в 2 c
(`:191-200`, `_maxStorms=5` — объём ничтожен; это единственный LINQ в теле Update).

**15. `QuestWorld.TickAll` — `new List<ulong>(keys)` на каждый тик** (5 c, сервер-only,
суммарно по всем клиентам на хосте) (`QuestWorld.cs:2617,2532`).

**16. `DockingWorld.Update` — сканы словарей каждый кадр на сервере** без троттлинга
(`DockingWorld.cs:718-766`; правильный аккумулятор есть в `ContractServer.cs:408-413`).

**17. `SkillInputService.Update` — `TryGetComponent<PlayerTarget>` каждый кадр** (`:185`).

**18. `CompanionVisualMotion` — повторный поиск агента каждый кадр** + Get/SetPropertyBlock
по глазам каждый кадр (`:260,333-335`); на хосте — сумма по всем компаньонам.

**19. `ConstellationStargazerOverlay` — `.text` + интерполяция каждый кадр** при активном
небе (`:49,77,81-82`); GetComponent при этом кэшируется корректно.

### P3 — dev-код и мелочи
- `SkillAoeDebugVisualizer` — GetComponentsInChildren + `lr.material` (инстансирование!) каждый кадр, гейтится флагом, живёт в рантайм-папке (`:96,101,114`).
- `Admin/` целиком в рантайме (F12-слушатель каждый кадр — дёшево; но окно — см. шаг 4 P0-1 дополнение). Образец правильного гейта: `ProjectCPerfHUD.cs:29` (`#if DEVELOPMENT_BUILD || UNITY_EDITOR`).
- Тестовые спавнеры в рантайме: `TestStormSpawner`, `TestPlatformCreator`, `Debug/NavMeshAgentAudit`.
- `TradeDatabase.cs:67-88` — LINQ `Where().ToList()` на каждый запрос каталога (сервер хоста).
- `CharacterWindow` поиск по инвентарю — `Where`+`ToLowerInvariant()` на символ (event-driven).
- Вечные pulse-корутины `yield return null`: GatherPulse, ResourceNode pulse, CraftingStation —
  резюм каждый кадр на активную станцию/узел (стоимость, не утечка; у PlayerTarget retry останавливается корректно).

## 3. GC в горячих путях (сводная таблица аудитора)

Главный шум — не LINQ и не строки, а три места: облачные `Matrix4x4[]`
(N×64 Б × FPS), `ChunkLoader` List каждый кадр, UI-строки
(`CharacterWindow` HP, `CommPanel` title, Constellation text).
Интерполяция в целом (2865) в основном под гардами Verbose/флагами.

## 4. Архитектурные риски

1. **Нет asmdef вообще (0)** — весь рантайм в одном `Assembly-CSharp`: любая правка =
   полная перекомпиляция ~800 файлов; Editor/Tests/Runtime не разделены границами
   сборки; тестовая сборка не выделится. (HARD-правило проекта: asmdef руками не
   писать — только отдельным одобренным планом.)
2. **Тестов нет** (`Tests/` пуст) — а серверная логика исполняется именно на хосте для всех.
3. **God-классы**: >2000 строк — 8, >1000 — 39 (топ: CharacterWindow 4216,
   NpcShipController 4019, CraftingWindow 3762, NetworkPlayer 3418).
4. **73 вызова DontDestroyOnLoad в 54 файлах** — десятки DDOL-состояний; риск дублей
   при рестарте сессии на хосте.
5. **Dev-код в игроке** без asmdef-границы (Admin/Debug/тестовые спавнеры шиппятся).
6. **Дубли типов** — в основном вложенные технические; коллизий неймспейсов не найдено.
   `NotImplementedException` — 0.
7. **Положительные паттерны уже есть** (не изобретать): бюджетный тик толпы
   `PrimumNpcCrowdDirector` (`tickBudgetMs=2`), троттлинг ShipHud 0.1 c,
   аккумулятор ContractServer, TickAll 5 c, NonAlloc-физика, кэш игрока в
   HorizonVeilRenderer, маркеры `ProjectCPerfCounters` почти во всех системах.

## 5. Гипотезы vs факты (честные опровержения аудитора)

- «LINQ повсюду в Update» — **нет**: в теле Update 1 метод из 205.
- «GetComponent в каждом Update» — 12 из 205; реальные точки непрямые
  (`GetPlayerPosition` в облаках, HP-поллинг, TryGetComponent на клиента в StatsServer).
- «FindObjectsByType каждый кадр» — масса в спавне/RPC; исторический кейс в
  `NetworkPlayer` уже исправлен троттлингом (21.94 мс → реестры).
- «Корoutine-утечки» — не подтвердилось у проверенных; есть 3 вечных pulse-цикла (стоимость).
- «UI каждый кадр» — смешанно: ShipHud 0.1 c, время окна 2 c; но HP-бар/title/текст — каждый кадр.
- «Physics без NonAlloc везде» — нет: аллоцирующие сконцентрированы в TargetingService.
- «Все static-подписки текут» — нет: process-lifetime подписки с гардами по дизайну текут только MonoBehaviour-подписчики (п.12).
- NPC-платформа смягчена: DetectPlatform троттлится 0.1 c, каст NonAlloc; цена — до 10 кастов/с на неприпаркованного NPC на сервере хоста.

## 6. План по ROI (шаг = замер)

**Шаг 0 — база.** Хост+2 клиента, PRIMUM с толпой, корабль в полёте, бой с AoE:
Profiler-маркеры `ProjectCPerfCounters.*`, GC Alloc/frame, спайк каждые 30 с,
исходящий трафик хоста (байты/с). Без базы шаги 1–4 не верифицировать.
**Быстрые победы:** (1) кэш игрока в облаках по образцу HorizonVeilRenderer;
(2) переиспользуемые `Matrix4x4[]` буферы; (3) поле-список в ChunkLoader вместо new;
(4) HP/title — запись только при изменении значения.
**Сервер хоста:** (5) кэш NetworkPlayer по clientId в StatsServer + кэш платформы
вместо скана маршрутов каждый тик; (6) автосейв разнесён по игрокам + IO в фоновую
очередь; (7) TargetingService → NonAlloc; (8) RPC-реестры по NetworkObjectId вместо
FindObjectsByType; (9) ParomRoute.PublishNet троттлинг 10–20 Гц.
**Корректность:** (10) именованные отписки (SpringArmCamera, WorldCamera, EscMenu, ViewDistanceApplier).
**Структурные (отдельные тикеты с одобрением):** (11) asmdef-разбивка + dev-код под
гейты; (12) EditMode-тесты серверных тиков; (13) распил god-классов.
Ожидаемый эффект: шаги 1–3 убирают гарантированный GC-шум; 5–6 снимают множитель
«сервер на потоке рендера хоста» и 30-секундный стоппер; 7–9 разгружают сервер;
11–13 не дают регрессиям вернуться при 3-м+ клиенте.
