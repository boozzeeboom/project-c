# T-PERF69: GTA-стриминг толпы PRIMUM (baked layout + пул + кольца)

**Тикет:** `T-PERF69` · **Дата:** 2026-12-18 · **Тип:** реализация Фазы 3 из `T-PERF63_SYNTHESIS.md`
**Play Mode НЕ запускался (NOT RUN)** — runtime-проверка за владельцем.

## Что сделано

Толпа PRIMUM больше не инстанцирует все тела на старте. Для каждого директора в сцене
запекается раскладка (`PrimumCrowdLayout`), а в Play Mode работает пул тел в кольцах вокруг камеры:

| Кольцо | Дистанция (дефолт `PrimumCrowdConfig`) | Что есть у тела |
|---|---|---|
| **Full** | ≤ `streamFullRadius` = **60 м** (и всегда — `pinned`) | Полное тело: `PrimumCrowdNpc`, `NavMeshAgent`, аниматор, `NpcController` (E-диалог), `CrowdHitProxy` (урон/бой), капсула-триггер, нейм-плейт |
| **Kinematic** | 60–180 м (`streamKinematicRadius`) | Только визуал: модель + аниматор (не более `streamKinematicAnimated` = 12 ближайших), движение по запечённому замкнутому маршруту из 4 точек; агент/контроллер/коллайдер/прокси выключены; интеракта нет |
| **None** | > 180 м | Тела нет (объект лежит в пуле выключенным) |

Пул отдельный по модели (`config.modelCatalog[entry.modelIndex]`), оба типа тел переиспользуются:
`SetActive(false) → Dequeue → Initialize`. Тела создаются лениво, с бюджетом `streamBuildBudgetMs`
(2 мс/кадр на директора), а не все сразу.

## Ключевые контракты и защита

- **Floating Origin:** `homeLocal`, `spawnLocal`, `routeLocal` запечены **в локальных координатах
  `WorldRoot_0_0`** (по образцу `PRIMUM_HLOD`), поэтому сдвиг корня мира не ломает раскладку;
  кинематика каждый кадр считает мировую позицию через `_worldRoot.TransformPoint`, полные тела
  используют существующий `ApplyWorldRebase`. Контейнеры жителей — как раньше (`Residents` /
  `Residents_<zoneId>`), пивот по среднему записей.
- **Квестовые NPC:** `PrimumCrowdEntry.pinned` — запись всегда в полном кольце. Бейк ставит пин для
  определений с `services != None`, `IsMerchant`, `IsBlacksmith`, `GetQuestOfferIds()`,
  `GetQuestTurnInIds()` (сейчас среди определений толпы таких 0 — пин готов на будущее).
  Runtime API: `PrimumNpcCrowdDirector.SetCrowdNpcPinned(crowdId, pinned)`.
- **Урон/диалог/звук:** `CrowdHitProxy` есть только у полного кольца; при возврате в пул
  `CrowdHitProxy.Deactivate()` снимает цель/атакующего с `CombatServer` и из `AliveProxies`,
  `NpcController.ResetInteractionState()` + `SetDefinition` снимают старый ключ реестра.
  `CrowdBarkEmitter` для громкости walla берёт `PopulationCount` (полная численность), а не число
  активных тел; позиционные голоса/плотность у слушателя — по ближнему кольцу (≤60 м).
- **Смерть тела:** запись помечается мёртвой (`_streamAlive=false`, не возрождается при возврате
  камеры); после анимации смерти труп возвращается в пул, а не `Destroy`.
- **Fallback:** если `bakedLayout` пуст/не совпадает с `TargetCount`/`config`/`zoneKind`, либо
  `config.disableStreaming = true` — работает старый полный `SpawnRoutine` (включая стресс-тиры
  T3000–T10000, которых нет в бейке). При смене `tier` в Play Mode `ClearCrowd` сносит пулы и
  пере-спавнит по новому тиру.
- **Пул и `NpcController`:** при `SetActive(false)` `OnDisable` снимает старый `runtimeNpcId`;
  `PrimumCrowdNpc.Initialize` при повторном подъёме переиспользует визуал (`BuildVisual` один раз),
  сбрасывает агента/триггеры (`Animator.Rebind`), пере-выдаёт definition/crowdId/hitTargetId,
  возвращает NpcController в `enabled = true` и пересчитывает LOD по реальной камере.

## Файлы

- `Assets/_Project/Scripts/World/Npc/Primum/PrimumCrowdLayout.cs` (новый) — `ScriptableObject`
  раскладки (`PrimumCrowdEntry[]`, локальные координаты, route, hitTargetId, tickInterval,
  kinematicSpeed, pinned, bounds).
- `Assets/_Project/Scripts/World/Npc/Primum/PrimumNpcCrowdDirector.cs` — поля `bakedLayout`,
  `BeginStreaming`/`PlaceStreamingContainers`/`RebuildStreamingPlan`/`ProcessStreamingPending`,
  пулы `Acquire/Release/Recycle`, кинематик-обновление и аниматор-бюджет, `PopulationCount`,
  `IsStreaming`, `SetCrowdNpcPinned`, редакторский `BakeStreamingLayout` (`#if UNITY_EDITOR`).
  `_cameraRefreshTime` инициализирован `-999f` — камера находится на первом LateUpdate, без
  секундной задержки; в LateUpdate добавлены `UpdateStreamingPlan` и `UpdateKinematicBodies`.
- `Assets/_Project/Scripts/World/Npc/Primum/PrimumCrowdNpc.cs` — `BuildVisual` (однократно),
  `Initialize` для повторного подъёма из пула, `DeactivateForPool`, `LayoutIndex`,
  `PoolModelIndex`, общий кэш флагов параметров аниматора `HasSpeedParameter`.
- `Assets/_Project/Scripts/World/Npc/Primum/CrowdHitProxy.cs` — `Deactivate()` (используется
  `Initialize` и `OnDestroy`).
- `Assets/_Project/Quests/NpcController.cs` — снятие прежнего ключа в `SetDefinition`,
  `ResetInteractionState()`.
- `Assets/_Project/Scripts/World/Npc/Primum/PrimumCrowdConfig.cs` — секция стриминга:
  `disableStreaming` (негативный флаг — старые ассеты без поля получают стриминг),
  `streamFullRadius=60`, `streamKinematicRadius=180`, `streamRefreshSeconds=0.25`,
  `streamBuildBudgetMs=2`, `maxFullBodies=96`, `maxKinematicBodies=256`,
  `streamKinematicAnimated=12`.
- `Assets/_Project/Scripts/Audio/World/CrowdBarkEmitter.cs` — `PopulationCount` для плотности walla.
- `Assets/_Project/Editor/Npc/PrimumCrowdStreamingBaker.cs` (новый) — меню
  `Tools/Project C/NPC/Crowd Streaming/1) Bake layouts for open scene` и
  `2) Audit layouts in open scene (no Play Mode)`; создаёт/обновляет ассеты через
  `AssetDatabase`, назначает `bakedLayout` через `SerializedObject`, сохраняет сцену.
- `Assets/_Project/Data/NPC/CrowdLayouts/WorldScene_0_0/*.asset` — 62 запечённых раскладки
  (0.81 МБ, бинарные из-за Mixed serialization mode).

## Результат бейка текущей сцены `WorldScene_0_0`

- Директоров: **62** (город `PRIMUM_NPC_CROWD`, `GENERATED_FARM_CROWD`, ручная ферма 196 и
  59 farm-директоров по 10–20 тел). Записей: **2848** (1000 город + 826 generated + 196 + 59×N).
- `baked=62 totalEntries=2848 pinned=0 failed=0`; аудит: `withLayout=62 missing=0 mismatch=0
  entries=2848 badDef=0 badModel=0 badRoute=0`.
- Бейк использует тот же детерминированный `TryPlace`/выбор моделей и определений, что и старый
  `SpawnRoutine`; маршруты кинематики — 4 точки на навмеше вокруг дома (радиус 3…16 м,
  выборка `NavMesh.SamplePosition` в редакторе).
- Прикидка плотности (без Play Mode): для 40 точек города среднее **~16 полных + ~86 кинематик**,
  максимум 30/146 (потолки 96/256 не достигаются); вместо 1000 городских + 826 farm тел на старте
  в сцене будет порядка ~100–200 активных тел у камеры, а far-директора не создают ни одного тела.
- Ожидаемый эффект (оценки, не гарантия до Play Mode): убирается спавн-фронт 2848 `Instantiate`
  (создание только активных ячеек, 2 мс/кадр на директора); на порядок меньше активных
  `NavMeshAgent`/аниматоров/тиков; на выходе из Play меньше объектов-тел толпы (оценка вклада в
  нетимируемый teardown — десятки секунд, точную цифру даёт только замер владельца). Deserialize
  бэкапа по-прежнему определяется числом документов сцены (город) — эта работа стримингом не
  лечится.

## Ограничения и что не сделано

- **Play Mode НЕ запускался (NOT RUN)**; runtime-поведение (спавн из пула, диалог E, урон,
  анимация кинематики, F8/F9, выход) не проверено в редакторе.
- Стресс-тиры города `T5000/T10000` (и любые тиры, не совпадающие с числом записей бейка) идут
  старым полным спавном — это осознанный fallback.
- Раскладка статична: после изменения сцены/навмеша/конфига/состава директоров нужно перезапустить
  бейк (меню 1); при несовпадении числа записей с `TargetCount` стриминг сам откатится на старый
  спавн, но визуально NPC могут стоять по старой раскладке.
- `pinned` сейчас 0: ни одно определение толпы не имеет квестов/сервисов; API пиннинга готов.
- Кинематик-тела не участвуют в `NpcController.Registry`, `CrowdHitProxy`, `CrowdBarkEmitter.Npcs`
  и `WorldAmbienceDirector` (только визуал) — это соответствует кольцевой схеме.
- Сцена `WorldScene_0_0.unity` в `.gitignore` (Lore), бэкап исходной сцены и конфигов:
  `_local_backups/T-PERF69_streaming_2026-12-18/` (`WorldScene_0_0.unity` 28 265 648 Б,
  `PrimumCrowdConfig.asset`, `PrimumFarmCrowdConfig.asset`, `GeneratedFarmCrowdConfig.asset`).

## Проверка владельцем (все шаги — вручную)

1. **Edit Mode:** открыть `WorldScene_0_0`, `Tools/Project C/NPC/Crowd Streaming/2) Audit layouts in
   open scene (no Play Mode)` → ожидается `withLayout=62 missing=0 mismatch=0 badDef=0 badModel=0
   badRoute=0`. Console → 0 ошибок компиляции.
2. **Вход в Play:** зайти в город/ферму. Ожидается: нет многоминутного/секундного спавн-фронта
   толпы; NPC в радиусе ~60 м ходят, реагируют на E (диалог), получают урон/бой; на 60–180 м
   видны идущие по маршруту фигуры (без интеракта), дальше — никого; при движении игрока тела
   появляются/исчезают (возможны короткие подгрузки в пределах бюджета). Проверить Console:
   никаких `[PrimumCrowd]` ошибок.
3. **Смерть:** убить NPC в ближнем кольце → труп падает/исчезает, запись не возрождается при
   отходе-возврате; прокси снят (нет фантомного урона/наведения).
4. **Floating Origin:** F8 → NPC/кинематика остаются на месте относительно города; F9 → возврат.
5. **Выход из Play:** замерить T0 Stop → T1 `Unloading 0 Unused Serialized files` → T2 отклик;
   сравнить с прошлым ~120 с; в логе проверить отсутствие флуда и `Loaded Objects now`.
6. **Аварийный откат:** вернуть `WorldScene_0_0.unity` из бэкапа (ссылки `bakedLayout` исчезнут)
   или временно включить `disableStreaming` в конфиге — вернётся старый полный спавн; код
   откатывается коммитом T-PERF69.
