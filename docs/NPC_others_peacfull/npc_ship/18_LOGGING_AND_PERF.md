# 18 — Логирование NPC-кораблей: что выключено и как вернуть

> **Project C: The Clouds** | Тикет T-NS-PERF01 (коммит `b295e7a3`)
> **Статус:** тихий режим для перф-замеров. Этот документ — единственная точка
> правды по выключателям. Изменения поведения (полёт, доки, FO) — нет,
> только тишина.
>
> ⚠️ T-NS-AIR01: логирование ВКЛЮЧЕНО обратно (`Enabled = true`) для отладки
> магистралей. Перед перф-замерами вернуть `false` (см. §2 наоборот).
>
> ⚠️ T-NS-PERF02: выключено обратно (`Enabled = false`) — наблюдение поведения
> и другие действия без логов. Актуальный статус всегда в этом абзаце.

---

## 1. Что выключено (4 места)

| # | Что | Где | Как выключено |
|---|---|---|---|
| 1 | CSV-лог + summary в консоль | `PeacefulShip/Core/NpcShipNavLog.cs:21` | `public static bool Enabled = false` |
| 2 | `debugMode` синглтонов | `NpcShipServer.cs`, `NpcShipTrafficManager.cs`, `NpcShipClientState.cs`, `NpcCargoService.cs`, `NpcShipWorld.cs` | дефолт `false` (было `true`, кроме кораблей) |
| 3 | Сериализованный флаг сцены | `BootstrapScene.unity`, `[NpcShipServer]` | `debugMode: 1 → 0` (1 строка) |
| 4 | — | корабли/сейвы | ничего делать не надо: кораблей нет в сценах (только персистентный спавн), префабы уже `debugMode=false`, сейвы флаг не хранят |

## 2. Как вернуть разбор (по шагам, именно в этом порядке)

1. **CSV + summary:** в `NpcShipNavLog.cs` поставить `Enabled = true`,
   дождаться компиляции (`is_compiling == false`), проверить консоль
   (`[NpcShipNavLog] logging to ...` при первом переходе).
2. **Консольные детали:** включить нужные `debugMode`:
   - отдельный корабль — инспектор префаба `Prefabs/Ships/<Имя>` (поле Debug);
   - сервер/координация — `[NpcShipServer]` в Bootstrap (инспектор);
   - рантайм-синглтоны (`TrafficManager`, `World`, `ClientState`, `Cargo`) —
     только кодом (дефолт), сцены их не хранят.
3. Прогон → CSV в `%USERPROFILE%\AppData\LocalLow\DefaultCompany\ProjectC_client\`,
   разбор как раньше (BEAT/TRANS/SUMMARY).
4. После разбора — вернуть `false` (перф-замеры только в тишине).

## 3. Что шумит даже в тихом режиме (сознательно оставлено)

* Разовые строки за сессию: `PeakRegistry built: N peaks + M meshes`,
  `TrafficManager Created`, `NpcShipWorld Created` (только при debug).
* Варнинги о проблемах: нет расписания / `npcInstanceId = 0` / нет
  `ShipController`, `ConfirmTouchdown`-цепочка, displacement пада.
  Это сигналы, не шум — не глушить.

## 4. Для перф-замеров (базовый протокол)

1. Тишина включена (этот документ), 20 кораблей, старт пачкой из одного города.
2. Прогон 5+ мин. Смотреть в Profiler (Server): суммарный `FixedUpdate`,
   `Physics.Raycast/SphereCast` (лидар 9+1 лучей × stagger 0.2 с;
   лучи PlanRoute/графа — раз на leg, не каждый тик).
3. Потребители по убыванию (ожидаемо): физика 20 Rigidbody → лучи лидара →
   остальное пренебрежимо (строковая интерполяция на местах вызовов NavLog
   осталась, но без файла это доли миллисекунд).
4. Если `FixedUpdate` NPC торчит — кандидаты на оптимизацию (по приоритету):
   stagger проб реже, кэш скана на несколько тиков, `wallObstacleMask` уже
   (проверить слои), Broadphase spatial hash уже есть (`NpcShipZoneRegistry`).

## 5. Проверка тишины (после любых правок логов)

* `read_console` (MCP): по фильтру `NpcShip|PeakRegistry|TrafficManager`
  за сессию — только разовые строки из §3, периодики ноль.

## 6. T-NS-LOG03 — NavLog при выключенном логе: ноль цены (2026-12-09)

**Аудит:** `NpcShipNavLog.Enabled` — `false` по умолчанию, присваиваний
`true` в проекте нет; свежих CSV в сессиях декабря нет, запись в файл
не идёт и не шла. Но цена вызовов платилась при выключенном логе:
34 точки `Transition(...)` в `NpcShipController` вычисляли аргументы
до раннего выхода внутри `Transition` — `enum.ToString()` ×2 в
`SetMode` на каждый переход режима и интерполяции detail на
событийных точках (traffic-course, city-block, wall-side, nav-wp,
depart-*).

**Сделано:** горячие и интерполируемые вызовы обёрнуты в
`if (NpcShipNavLog.Enabled)` — интерполяция и ToString при выключенном
логе не выполняются. Heartbeat и раньше был за гейтом на месте вызова.

**Что НЕ является логом и не тронуто:**

* `ShipPositionServer` — сейв позиций каждые 5 с (персистентность,
  не лог; ~15 КБ JSON на флот).
* `ProjectCPerfHUD` — только DEVELOPMENT/EDITOR, по умолчанию скрыт,
  текст раз в 1 с при видимости.
* `Debug.Log` полётных путей — все за `debugMode` (в префабах `0`);
  без гейта только разовые spawn/despawn/error строки (§3).
* Profiler-маркеры NavTick — цена только при включённой записи
  профайлера; нужны для захватав `.data`, не трогаем.

**Проверка:** validate 0 errors; Unity compile — 0 errors по тикету.
Тишина по §5: сессия без NavLog CSV, в консоли только §3.
* Каталог `%USERPROFILE%\...\ProjectC_client\`: новых `NpcShipNavLog_*.csv` нет.
* `git status`: только относящиеся файлы (сцены без шума при сейве).
