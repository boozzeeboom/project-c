# T-FO04H — reviewed scene catalog и lifecycle receipts

Дата: 2026-09-09. Baseline: `b77c3404`. **Подготовительные contracts/validator/audit реализованы; compile PASS, 334 pure PASS / 0 FAIL. Реальный каталог НЕ утверждён; native executor и runtime coverage НЕ реализованы. Global mode/world shift выключены.**

## 1. Реализовано

В начале этапа в рабочем дереве уже присутствовал untracked `GlobalMotionSceneCatalog.cs` со схемой authoring data и immutable plan. Он прочитан, сохранён без перезаписи и включён как зависимость этого этапа. Catalog asset не создавался.

Добавлены:

- `GlobalSceneCatalogCompiler`: строгая проверка замкнутости **заявленного** набора scene GUID и observed roots/NetworkObjects; deterministic SHA256; parent-first topological plan и reverse retirement order; immutable snapshot уже предусмотрен схемой.
- `GlobalSceneLifecycleLedger`: исполняемая pure state machine учёта результатов внешних операций, с scene-load tickets и registration/retirement tokens. Она не вызывает Spawn/Despawn/SetParent/load/unload и не выдаёт native ACK.
- `AuditGlobalSceneCatalog`: read-only authoring snapshot только уже открытых сцен; unloaded scenes явно остаются uninspected. Никакой автоматической классификации/утверждения или копирования legacy Transform в GlobalPosition.
- `ValidateGlobalSceneCatalog`: 56 чистых проверок data/ordering/digest/ledger.

`GlobalMotionNetworkProfile` теперь содержит ссылку на каталог. `GlobalMotionPrefabInspector.TryBuildHello` требует успешной компиляции каталога и равенства его вычисленного digest заявленному `SceneLayoutDigest`. Для replacement entries проверяется наличие matching hash **и Spatial/NonSpatial role** в классифицированном prefab catalog. Произвольной строки hash больше недостаточно. Ошибка global-контракта не переключает запуск в legacy.

Global protocol **0xF004** вместо G **0xF003**. Hello остаётся 72 bytes; snapshot/control/seed formats не менялись. Legacy protocol=0 при unassigned profile сохраняет рабочую ветку. Исторический G validator допускает новые spawn-capable global версии, но продолжает отвергать F.

## 2. Каталог: точные границы

Source identity имеет canonical вид `sceneGuid:GlobalObjectId.targetObjectId:targetPrefabId`, не runtime NetworkObjectId. GUID lowercase; authored object ID ненулевой; prefab ID может быть нулём. GlobalObjectId используется только в Editor; runtime resolver/baked scene identity ещё не реализован.

Compiler требует:

1. Точное соответствие expected scene GUIDs и source descriptors, без дублей, неосмотренных или dirty sources; scene paths под Assets и saved dependency stamps.
2. Ровно одну review entry для каждого наблюдения, без лишних/неизвестных IDs. Unreviewed, пустая reviewNote и unknown treatment блокируют компиляцию.
3. Явную World/ParentLocal pose для spatial entry. Неиспользуемая координатная ветка не должна нести другую точку; non-spatial/excluded entries не получают world pose. Finite/rotation/scale guards применяются до digest.
4. Согласованность treatment с наблюдаемым NetworkObject: его нельзя объявить обычным PreserveContent. Replacement требует prefab hash, остальные treatment не могут его скрыто нести.
5. Initial parentSourceId соответствует observed authored parent. Этот catalog slice не перестраивает исходную hierarchy: динамическое gameplay parenting остаётся слоем F/native bridge. Missing/cross-scene/self/cyclic parent, spatial child under unframed parent, ошибочный ParentLocal и World под network parent отвергаются.
6. Exclude/replacement исходного ancestor требует явного Exclude старых observed descendants. Новый prefab имеет отдельный layout contract.

Hash включает schema, scene GUID/path/dependency stamps, observations со structural hashes, все review decisions и координатные поля. Порядок массивов и CultureInfo не меняют hash. План копирует entries, scene set и digest; последующие изменения authoring arrays не изменяют полученный plan.

**Это не доказательство всего игрового мира.** Scope — authored roots + объекты с NetworkObject; прочие вложенные GameObjects входят в structural subtree hash, но не получают самостоятельную semantic review entry. Набор runtime loading paths, native writers и динамические spawns ещё нужно закрыть. Editable `inspectedComplete/saved` в авторском asset — review assertions, не защищённая runtime attestation.

## 3. Lifecycle ledger и ограничения

- Load ticket связан с session, конкретным экземпляром ledger (Guid nonce), scene GUID и monotonically increasing load generation. Старый callback не применяется к новой загрузке или другому ledger.
- Регистрация разрешена только для известного non-Exclude source. Parent должен быть зарегистрирован первым; spatial representation требует positive local frame ID и тот же frame, что parent. Non-spatial receipt имеет frame=0, без координатной семантики.
- Network receipt требует явных session/object/spawn generations. Object ID=0 допускается как настоящий ID. Duplicate live object и повтор/понижение ранее учтённой spawn generation блокируются.
- Каждый receipt, включая обычный non-network content, получает уникальный registration token. Старое завершение retirement не удаляет новую representation того же source.
- Retirement и Exclude acknowledgements — child-first. Descendant checks используют заранее построенный child index, не полный scan каталога на каждый child.
- `AllSourcesAccountedFor` означает только наличие текущих receipts/exclusion acknowledgements; НЕ `IsReadyForSimulation`.
- EndLoad требует исторического учёта всех sources и отсутствия live receipts. Unseen sources нельзя молча забыть. Exclusion acknowledgement должен поступать только после фактического устранения исходного объекта внешним executor.
- Fault блокирует новые live admissions и coverage; cleanup уже зарегистрированных объектов остаётся возможен. Если fault произошёл с Unseen sources, scope намеренно нельзя просто Clear/Abandon: требуется внешнее native recovery и завершение сессии. Создание нового ledger само по себе не убирает физические объекты и не считается recovery.
- Ledger не вызывает native pool/NGO callbacks и не исполняет reparent. High-water identity history сохраняется на срок ledger; allocation/performance и реальный pool lifecycle ещё не профилировались.

## 4. Реальный read-only аудит

Артефакт: `04H_SCENE_CATALOG_AUDIT.json`. Candidate scope: `Assets/_Project/Scenes`, enabled EditorBuildSettings scenes, уже loaded scenes с сохранённым asset path. Сцены дополнительно не открывались и не сохранялись.

| Наблюдение | Результат |
|---|---:|
| Scene candidates | 26 |
| Loaded inspected | 1 |
| Uninspected | 25 |
| Dirty loaded scenes | 1 |
| Root/NetworkObject observations | 61 |
| Catalog assets / valid catalog assets | 0 / 0 |
| Missing-component subtree diagnostics | 3 |

Диагностики в Bootstrap относятся к поддеревьям:
- `Inventory`, source `336a190646b19bc46b22dd4e78f99800:1633574711:0`;
- `Inventory/[ShipKeyServer]`, source `336a190646b19bc46b22dd4e78f99800:582163927:0`;
- `Toasts_and_meta`, source `336a190646b19bc46b22dd4e78f99800:502945014:0`.

**Это три subtree-диагностики, не обязательно три различных отсутствующих скрипта**: наблюдаемые поддеревья могут пересекаться. Они не исправлялись в этом этапе. Dirty scene не сохранена. 25 сцен не выдаются за осмотренные. Все 61 draft entries остаются Unreviewed, poses не выведены из legacy floats. Эти находки блокируют утверждение реального каталога и не являются падением pure fixture tests.

Structural hash включает descendant IDs, hierarchy order, local transforms, active/layer/tag/static metadata, component slots/types/enabled и NGO sync flags. Он не заменяет semantic audit каждого writer; dependency hash относится к сохранённым asset dependencies. Для уже существующих catalog assets audit также сравнивает свежие loaded observations, saved dependency hash и dirty state.

## 5. Проверки

Фактически выполнен `Temp/Aura/ValidateFo04H.cs` в стабильном Edit Mode:

| Suite | PASS | FAIL |
|---|---:|---:|
| ValidateGlobalSceneCatalog | 56 | 0 |
| ValidateGlobalMotionSpawn | 44 | 0 |
| ValidateGlobalMotionHierarchy | 40 | 0 |
| ValidateGlobalMotionNetworkContracts | 48 | 0 |
| ValidateGlobalMotionActorReadiness | 26 | 0 |
| ValidateGlobalMotionApplication | 32 | 0 |
| ValidateGlobalMotionTransport | 32 | 0 |
| ValidateGlobalMotionProtocol | 33 | 0 |
| ValidateFloatingOriginFoundation | 23 | 0 |
| **Total** | **334** | **0** |

Compile: **No compile errors**. Результаты: `04H_STATIC_VALIDATION.json`. Повторный E asset guard: 58 prefab candidates, opt-in=0, profile assets=0, loaded assigned profiles/opt-in adapters=0. Эта выборка не является полным prefab/scene census.

**UNTESTED:** реальные scene loads/unloads, NGO callbacks, runtime identities, native executor, physics/nav, late join/ownership/parent/pool transitions. Play Mode, игровые сессии, GameObject-тесты, screenshots, scene/prefab edits не выполнялись. Устранение jitter не заявляется.

## 6. Следующий integration gate

Установленный NGO `NetworkManager.cs` вызывает `ServerSpawnSceneObjectsOnStartSweep` **до OnServerStarted** (server: 1366→1370; host: 1525→1530). Поэтому просто подключить ledger или новый callback после старта недостаточно: native in-scene spawn может обойти prepared-frame placement. Legacy `ScenePlacedObjectSpawner` в global mode уже уступает startup lease, но это не отменяет native sweep.

Следующая часть T-FO04 — native scene-source binding и безопасный spawn/retire executor с контролем этой pre-start границы, загрузочной транзакцией и genuine prepared-content receipts в согласовании с T-FO05–08. Утверждение реального scene scope, missing-component/dirty blockers и обследование unloaded scenes остаются отдельными обязательными пунктами. Каталог-asset/profile, baked IDs, source provider и world shift пока не включать.

Один commit кода/meta/отчётов/roadmap/существующего `Assets/_Project/Docs/ITERATIONS.md`. Temp runner, несвязанный LiberationSans fallback и исторические G/F artifacts не включаются/не переписываются.

## 7. Bake-окно пилота: структурный дрейф чинится сам (T-FO06L follow-up, 2026-11-15)

**Симптом.** После серии правок `WorldScene_0_0` пилот отказывал в старте: `[T-FO06L] Pilot global startup refused: scene_preparation:authored_parent_binding_mismatch`. Место — `GlobalSceneNativeExecutor.BuildPreparation` (первая петля по `plan.SpawnOrder`), т.е. отказ происходит до любой расстановки. Сообщение объект не называет, поэтому источник расхождения ищется сверкой каталога с живым деревом.

**Причина.** Каталог был запечён до правок сцены. Проверка живёт на паре «живой ближайший предок-маркер» ↔ `entry.parentSourceId`, и она fail-closed. В конкретном случае `WorldRoot_0_0/DockStation_Primium` (`837a3910185f2b9478ce71df025ccc7c:2099880783:0`) был заведён под `WorldRoot_0_0` (`...:14177344:0`), а каталог считал его корнем; дополнительно устарели 50 `layoutHash` и `dependencyHash` обеих сцен (каталог отставал не только по родителю).

**Граница, которую не покрывало окно.** `BakePilotSceneCatalog.ScanCatalog` складывал такой дрейф в `errors` («Structural drift, нужен ручной разбор») и **пропускал запись**, поэтому ни `ApplySelected`, ни повторный скан её не закрывали: `entry` и `observation` правились только вручную, а digest без окна не пересчитать. В итоге «нормальный» путь bake не доводил каталог до состояния, в котором пилот стартует.

**Что теперь делает окно.** Структурный дрейф — отдельный раздел «Структурный дрейф — репарент/корень/сетевость» с превью `parent old → new`, `isRoot`, `isNetworkObject` и текстом существующего `reviewNote`. Применение правит `entry.parentSourceId` и `observation.parentSourceId/isRoot/isNetworkObject` **парой** (их равенство и проверяет компилятор), а `layoutHash`/`dependencyHash`/digest закрываются теми же шагами, что и раньше.

Автопочинка разрешена только там, где репарент меняет лишь бухгалтерию идентичности, то есть у `Unmanaged` (исполнитель такие источники не размещает, не активирует и не спавнит). Блокируются с причиной: управляемая запись (`PreserveContent`/`SceneNetworkObject`/`ReplaceWithNetworkPrefab`/`Exclude`) — репарент меняет позу/активацию; новый родитель без записи в каталоге; родитель `Exclude`/`ReplaceWithNetworkPrefab` (компилятор отвергнет); цикл; `poseKind=ParentLocal` без родителя. Заблокированные записи не отмечаются автоматически, а попытка применить отмеченную блокирует весь батч.

**Проверка (ручная, Edit Mode).** Round-trip на фикстуре: `entry`+`observation` объекта `336a190646b19bc46b22dd4e78f99800:1181311400:0` (`[MetaRequirementRegistry]` под `Toasts_and_meta`) искусственно возвращены в «корень» → скан показал `reparent=1` без красной ошибки и с корректным `newParentName` → «Применить» вернуло `entry`/`observation` к живому значению, `TryCompile=True`, `TryMatchDigest=True`, `entries=146`. Изменений в `BootstrapScene.unity` после применения нет (`git status` чист по этой сцене).

**Ограничение, которое осталось.** Скан по-прежнему показывает как «новые» все корневые объекты без маркера (на 2026-11-15 — 14 штук: меню/UI/кубы/пробы), хотя такие объекты вне FO-скоупа и старт пилота не блокируют. Это шум списка, а не расхождение каталога.

## 8. Bake-окно пилота: пропавший родитель больше не блокируется пропавшим ребёнком (T-FO09S follow-up, 2026-12-19)

**Симптом.** После перестройки шахты в `WorldScene_0_0` пилот отказывал на старте: `scene_preparation:catalog_markers_bound_mismatch:catalog=357;markers=311;bound=311;missingSourceId=837a3910185f2b9478ce71df025ccc7c:1334246185813415076:1509794190;authoredScene=Assets/_Project/Scenes/World/WorldScene_0_0.unity`. Кнопка «Ребейк (сделать всё автоматически)» возвращала отказ «заблокированы изменения» и каталог не менялся.

**Причина.** В `BakePilotSceneCatalog.ScanCatalog` проверка «не удалять запись-родителя, на которую ссылается живая запись» перебирала все `catalog.Data.entries`, включая записи, которые сами попали в `missingItems`. В сцене одновременно исчезли корень `837a…:654695914:0` и его сетевые дети, поэтому корень навсегда блокировался ссылкой на собственного пропавшего ребёнка (`…:5886009066709116313:1417069060`), а `RunOneClickRebake` отказывал целиком. `PurgeMissing` при этом уже корректно исключал удаляемых детей (`!removeIds.Contains(...)`).

**Фикс.** После сбора `missingItems` строится `missingIds`; в цикле блокировки родителя ссылки от записей из `missingIds` пропускаются. Живой ребёнок (или ребёнок в невыгруженной сцене) по-прежнему блокирует удаление родителя fail-closed; при ручном снятии галочки с ребёнка `PurgeMissing` возвращает отказ.

**Проверка (Edit Mode, 2026-12-19).** Исходный `DryRun`: `new=2 missing=46 reparent=0 ddolOwn=0 ddolFlag=0 stale=84 errors=0 digest=match` (новые корни `PM_MINE_SHAFT_6F`, `PM_MINE_TUNNEL_SEGMENT_4M`). `RunOneClickRebake`: `OK: +2 новых, -46 пропавших, stale=84, entries=313, digest=971421ddbc292145… | Проверка: всё чисто`; контрольный `DryRun`: `new=0 missing=0 stale=0 errors=0 digest=match`, `spawnOrder=313` (Bootstrap 67 + WorldScene_0_0 244 + MineScene_0_0 2). Play Mode агентом не запускался — старт хоста за пользователем.
