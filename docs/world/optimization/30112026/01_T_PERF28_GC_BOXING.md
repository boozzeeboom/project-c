# T-PERF28 — боксинг энумератора в горячих NPC/Stats-циклах

Основание — захват `ProjectC_client_2026-11-30_00-43-56.data` (`00_CAPTURE_2026-11-30_ANALYSIS.md`).
Первая партия выбрана как **не меняющая поведение**: только форма обхода уже существующих списков.

## Причина

`NetworkManager.ConnectedClientsList` и `ConnectedClientsIds` — это `IReadOnlyList<T>`. `foreach` по интерфейсу
боксует `List<T>.Enumerator` (≈35–40 байт на вызов). В замере:

| Узел | Причина | GC/кадр |
|---|---|---:|
| `AI.NpcBrain.Update` | 110 вызовов `FindNearestHostileTarget` × 40 Б | ~1.9–4.3 KB |
| `StatsServer.FixedUpdate` | 18 вызовов × 35 Б (`ConnectedClientsIds`) | ~0.65 KB |

Тот же паттерн был в `NpcSocialBrain` и `ThreatAssessment` (менее горячие, но тот же бокс).

## Что сделано

`foreach` заменён на индексный цикл с локальной ссылкой на список — без аллокаций:

- `Assets/_Project/Scripts/AI/NpcBrain.cs` — `FindNearestPlayerTarget`, `FindNearestHostileTarget`.
- `Assets/_Project/Scripts/AI/NpcSocialBrain.cs` — `CheckVengeanceTrigger`, `CheckGrudgeTrigger`,
  `ResolvePlayerClientId`, `FindNearestPlayerInRange`.
- `Assets/_Project/Scripts/AI/ThreatAssessment.cs` — `HasEnemiesInRange`, `CountEnemyStrength`.
- `Assets/_Project/Scripts/Stats/StatsServer.cs` — обход `ConnectedClientsIds` в `FixedUpdate`.

Поведение не менялось: набор элементов, порядок и условия те же. Ничего не спавнится/не уничтожается внутри
циклов, поэтому live-изменение коллекции не создаёт нового риска.

## Ожидаемый эффект

- минус ~2.5 KB GC/кадр в установившемся режиме (≈15% от 16.1 KB/кадр);
- меньше поводов для GC-спайков на сервере с NPC-толпой.
  Время кадра эта правка почти не двигает — основной выигрыш в мусоре.

## Верификация

- Компиляция: `scriptCompilationFailed=False`, Console — 0 ошибок (только транспортный шум MCP).
- Play Mode агентом не запускался.

## Ручная проверка (пользователь)

1. Play Mode, подойти к NPC в городе: агрессия/погоня/урон работают как раньше.
2. Убить NPC и проверить, что `Vengeance`/`Grudge` триггеры срабатывают (игрок в радиусе).
3. Профайлер: `AI.NpcBrain.Update` и `StatsServer.FixedUpdate` без узлов `GC.Alloc`.
4. Свежий захват — сравнить GC/кадр с 16.1 KB (медиана) и количество `GC.Alloc` у этих двух узлов.

## Следующая партия (не входит в этот коммит)

1. Матрица коллизий и `Generate On Trigger Stay Events` — физика 10.15 ms, 4 960 overlaps.
2. Парковочная `MainCamera` — 1.90 ms рендера в никуда.
3. Shader-billboard вместо 102 × `transform.LookAt`.
4. `NpcShipWorld` NavTick 50 → 15–20 Гц (требует Play-прогона).
5. Кэш pass-объектов трёх URP-фич (3.72 KB/кадр).
6. Boxed-foreach в FO-узлах (`GlobalMotionWorld`, `GlobalSceneNativeExecutor`, `GlobalMotionPoseAdapter`).
