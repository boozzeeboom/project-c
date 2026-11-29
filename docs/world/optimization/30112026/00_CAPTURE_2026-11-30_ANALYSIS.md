# Захват 2026-11-30 00-43-56 — разбор

Файл: `ProfilerCaptures/ProjectC_client_2026-11-30_00-43-56.data` (2.5 ГБ, 2000 кадров, 141 с).
Editor Play Mode, Allocation Call Stacks **выключены** — GC-атрибуция по родительскому узлу, не по строке.

## Итоговые цифры

| Метрика | Значение |
|---|---|
| PlayerLoop | p50 **29.9 ms**, avg 33.1, p90 45.9, p99 53.7 |
| EditorLoop | p50 7.9, avg 18.7, p90 62.6 (в билде отсутствует) |
| Оценка билда | ~27–29 ms PlayerLoop (~35 FPS) |
| GC | 36.2 MB за сессию, 16.1 KB/кадр в рабочем режиме |

`f1998` (937 ms) и `f1999` (27 133 ms) — EditorLoop без детей (конец записи/сохранение профиля), не игровые.

## PlayerLoop (avg 33.1 ms)

| Ветка | ms | % |
|---|---:|---:|
| `FixedUpdate.PhysicsFixedUpdate` | 10.15 | 30.9 |
| `RenderPlayModeViewCameras` | 6.67 | 20.3 |
| `Update.ScriptRunBehaviourUpdate` | 3.43 | 10.4 |
| `FixedUpdate.ScriptRunBehaviourFixedUpdate` | 3.12 | 9.5 |
| `GPUResidentDrawer` | 1.71 | 5.2 |
| `PostLateUpdate.UpdateAllRenderers` | 1.41 | 4.3 |
| анимация (Begin+End) | 1.63 | 4.9 |
| `PreUpdate.AIUpdate` | 0.75 | 2.3 |
| `LateBehaviourUpdate` | 0.65 | 2.0 |
| UGUI canvases | 0.53 | 1.6 |
| UI Toolkit panels | 0.90 | 2.7 |

## Физика

Счётчики f802: **19 896 static colliders**, 23 dynamic / 21 active, **4 960 overlaps** (4 383 discrete + 577 trigger),
122 colliders synced. Шагов физики **2.7–2.8 на кадр** — аккумулятор считает и EditorLoop; в билде ~1.65, физика ~6 ms.

`FinalizeUpdateTask` 4.81 ms/кадр (~1.7 ms/шаг), `PxScene.simulate` 2.08, `SendTriggerEvents` 0.56.

## Главные пути

- `NpcShipWorld.FixedUpdate` 1.72 ms → `NpcShipController.NavTick` на 50 Гц (`NpcShipController.cs:825`) →
  `NPC.Nav.Cruising` 1.10 + `Physics.Raycast` 0.43 (29.5 лучей/кадр).
- `NpcBrain.Update` 0.58 ms, 110 вызовов/кадр, GC 1.91 KB/кадр — бокс энумератора 40 Б × 110
  (`FindNearestHostileTarget`, `NpcBrain.cs:1625`).
- `ParomRoute.Update` 0.56 ms → `PhysicsSyncCoordinator.Request` → `Physics.SyncTransforms`
  (0.27 `WriteColliderPoses` + 0.30 `TransformChangeSystem`).
- `WindManager.FixedUpdate` 0.41 → `Wind.Spline.Detect` 0.39.
- `Billboard.LateUpdate` 102 вызова пишут `transform.LookAt` каждый кадр (`Billboard.cs:36`) → вклад в
  `UpdateAllRenderers` 1.41 / `FinalizeUpdateRendererBoundingVolumes` 1.20 (88 изменений трансформа/кадр).
- `GlobalMotionControlledRebaseSlice.Update` (f1385) 1157 ms, из них `Physics.SyncTransforms` →
  `Physics.WriteColliderPoses` **1053 ms** (`GlobalMotionControlledRebaseSlice.cs:343`) — худший игровой стойл.
- `MainCamera` (парковочная из BootstrapScene, depth 0, на экран, mask -1) рендерится каждый кадр 1.90 ms,
  `ThirdPersonCamera_0` рисует игру поверх (`VisibilityDirector.cs:26` называет её парковочной).
- `WorldAmbienceDirector.Update` стойл 6.15 ms (f687): `SoundManager.LoadFMODSound` → `File.Open` 5.84 ms.
- `ChartTrackRecorder` — пики 135+8 KB каждые 30 с: `SaveJournal` (`ChartTrackRecorder.cs:136`,
  `ChartJournalStore.cs:109`).
- Топ GC — `Inl_ScriptableRenderer.AddRenderPasses` 3.72 KB/кадр (23%): три URP-фичи делают
  `new …Pass` на камеру каждый кадр (`EdgeDetectionRenderFeature.cs:126`, `DistantFocusRenderFeature.cs:90`,
  `VolumetricCloudsRenderFeature.cs:352`).
- Камеры: MainCamera 1.90 + ThirdPersonCamera_0 2.02 + Submit 1.91 + RecordRenderGraph 0.78.

## Что проверять дальше

Матрица коллизий «всё со всем» (`m_LayerCollisionMatrix` all ff); `m_GenerateOnTriggerStayEvents: 1` при
единственном пустом `OnTriggerStay` (`VeilSystem.cs:306`); UGUI canvas перестраивается каждый кадр;
UI Toolkit panels 0.90 ms; синхронный I/O журнала и загрузки звука.
