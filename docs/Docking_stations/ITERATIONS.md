# Итерация — Docking Stations

## Итерация от 2026-12-12 — T-DOCKPAD06: сцена (71 пад заменён), генераторы, ремонт размерности

**Задача:** обновить старые пады в `WorldScene_0_0` (город+фермы) и префабах-генераторах на DockPad_<Class>; FO-ребейк.

**Что сделано:**
- `DockPadPipeline` меню 4: все 71 пад заменены инстансами префабов классов на местах старых (трансформ сохранён; класс — максимальный из совместимости старого пада, all-class фермы/Roads — Medium, mega — Heavy), padId перенумерованы по станции `Pad_01..N` (дубль Pad_019 ушёл), цифры табличек выставлены, дубли `PadStateSync` на Road-станциях убраны (3 шт.)
- **Ремонт размерности** (находка пользователя «сцена покрылась падами»): старые GO Примума имели ненормированные скейлы до ×35 — замена их сохранила, габариты доходили до 6,3 км. Меню 5: скейлы в единицу (кроме компенсации скейла фермы 0_0), Примум переложен рядами по классам с отступами вокруг старого кластера (6 рядов: Light/Medium/Heavy×2/HeavyII, шаг и зазоры — по габаритам префабов), фермерские станции 0_0–0_4 переведены Medium→Light (17 падов, на настиле). Итог: Light 30×5×43м, Medium 42×7×111м, Heavy 72×11×186м, HeavyII 181×22×455м — все в метрах, проверка bounds в сцене
- `FarmGenerator.BuildPadsAndStairs`: пад — инстанс `DockPad_Medium` + лестница (совместимость все 4 класса сохранена), без кодогенерации маркера/TMP; сэмпл-ферма перегенерирована (аудит: замечаний 0). `gen_01`-префаб пересобирается окном генератора при необходимости
- `PortStationCreator`: пады — инстансы `DockPad_Medium`, шаг ряда не уже 40м, без мёртвых полей v5-маркера в обоих генераторах (были бы NRE после T-DOCKPAD03)
- FO-каталог ребейкнут дважды (RunOneClickRebake OK, entries=281, stale обновлены); сцена и префабы — Lore (gitignore), в git: код, FO-ассеты, MarketConfig сэмпла

**Проверка:** validate 0 errors по всем файлам; bounds/классы/нумерация сверены в сцене execute_code; FO clean. Play Mode — NOT RUN: пользователь двигает ряды сам в сцене и тестирует полную версию.

---

## Итерация от 2026-12-12 — T-DOCKPAD05: импорт FBX и префабы DockPad_<Class>

**Задача:** FBX из Blender (T-DOCKPAD04) → материалы палитры `M_PC_*` ремапом по имени → 4 префаба с триггером по классу, мувером, драйвером ламп и LODGroup.

**Изменения:**
- `Assets/_Project/Editor/Docking/DockPadPipeline.cs` (новый, меню `ProjectC/Docking Pads/1-3`): импорт-настройки канона новых билдеров (`ImportViaMaterialDescription`, globalScale 1, без коллайдеров/ридабл), ремап embedded→палитра по образцу `PrimumPortV3Pipeline`, сборка префабов в preview-сцене, Verify-отчёт
- Префабы `Assets/_Project/Prefabs/Docking/DockPad_{Light,Medium,Heavy,HeavyII}.prefab` (в gitignore/Lore, как порт): корень scale 1 + FBX-модель ребёнком с ротацией −90° по X (экспорт без bake — оси Blender; забор на −Z, высота по +Y), BoxCollider-триггер размером класса (18×12×26 … 120×60×380), `DockingPadTriggerBox` с конфигом класса (contactHeight 4.05/5.70/7.24/10.12, времена 3.5–7с), `PadTriggerReference`, `DockPadVisualMarker`, `DockPadPlatformMover` (parkOffset в осях Blender родителя PlatformRoot), LODGroup (0.07/0.014/0.001; LOD1 без цифр/тросов/барабанов, LOD2 силуэт), цифры по умолчанию «01», лампы cyan вкл/amber выкл
- Итоги Verify: bounds Y-up корректны (Light 30.5×4.9×42.6, HeavyII 180.7×22.4×454.5), embedded=0, urpLit=0, null=0, материалов 8 на класс

**Проверка:** меню 1–3 выполнены в редакторе, логи чистые. Play Mode — NOT RUN. Визуальная приёмка — в полном плейтеста пользователем.

---

## Итерация от 2026-12-12 — T-DOCKPAD03: код платформы (фазы, снап, драйвер таблички)

**Задача:** платформа снизу к днищу по решению пользователя: touchdown → сервер снапит борт в позу пада → платформа выезжает и стыкуется → Docked; отстыковка: сначала платформа уезжает в парк, потом борт свободен.

**Изменения:**
- `PadStateSync.cs` — фаза платформы в снапшоте (`DockPadPlatformPhase`: Parked/Approaching/Docked/Departing + старт фазы)
- `DockingWorld.cs` — серверные таймеры переходов (`_platformTransitions`, обработка в `Update`); `ConfirmTouchdown` снапит борт (`SnapShipToPad`: центр корпуса по замеренным смещениям Light −2.11/Medium −3.71/HeavyII −9.07, доворот `snapYawOffsetDegrees`) и стартует Approaching; `RequestUndock` — отложенная отстыковка через событие `OnPlatformParked`; `ReleaseAssignment` (NPC/abort/recall) уводит платформу визуально сразу
- `DockingServer.cs` — подписка `OnPlatformParked`: Release + ExitDocked + TakeoffApproved только после парковки платформы; `RequestTakeoffRpc` при RequestUndock=true не освобождает сразу
- `DockPadPlatformMover.cs` (новый) — локальная анимация PlatformRoot между парком и доком от реплицированной фазы, smoothstep, длительности с `DockingPadTriggerBox`
- `DockingPadTriggerBox.cs` — конфиг класса пада: `padShipClass`, времена approach/depart, `contactHeightAbovePad`, `snapYawOffsetDegrees`, `snapLocalOffset` (ставит префаб, T-DOCKPAD05)
- `DockPadVisualMarker.cs` — переписан из квад-генератора v5 в драйвер ламп таблички/платформы (cyan/янтарь, blink pending, мигание движущейся платформы); GUID сохранён. На старых сценах визуала больше нет до замены падов (этап 06)

**Проверка:** validate_script по всем тронутым файлам — 0 errors. Полная компиляция ассемблы в момент проверки блокировалась чужим незакоммиченным WIP параллельной ветки (`VeilFactoryDiscoveryWatcher.cs`, untracked) — не наш файл, после его фикса нужна перепроверка в редакторе. Play Mode — NOT RUN (тестируем полную версию).

---

## Итерация от 2026-12-12 — T-DOCKPAD02: фиксы SOT (P0/P1), без визуала

**Задача:** закрыть P0-1…P0-3, P0-5, P0-6 и P1 аудита T-DOCKPAD01 минимальными диффами; старый квад-маркер ещё жив, платформа — следующий этап.

**Изменения:**
- `DockingWorld.cs` — типизированный `PadOccupant` (PlayerClient/NpcInstance/ShipPhysical) вместо голого ulong (P0-2); `PendingConfirmSeconds=30` константа источника правды; `OnAssignmentExpired` событие; ревалидация в `ConfirmAssignment` (bool-возврат, отказ при expired/занятом чужим игроком паде, окно от подтверждения); очистка орфанов в `RegisterPending`; touchdown сверяет stationId + класс корабля с падом (P0-5); `maxConcurrentLandings` и в игроковом пути; fallback-release только по ShipPhysical
- `DockingServer.cs` — подписка на expiry → Cancelled клиенту; проверки владения для Docking/Takeoff/TouchedDown (`NOT_YOUR_SHIP`); Repark-очистка перед AssignPad; Confirm-rejected → Cancelled
- `PadStateSync.cs` — поле `occupiedIsNpc` в снапшоте; клиент запрашивает перепосылку при спавне (ретраи ×10) — поздние клиенты больше не видят вечный «Free»
- `DockingPadTriggerBox.cs` — `HashSet<ShipController>` вместо bool; ретрай touchdown 20×0.5с при недоступном сервере (P0-6/B-006)
- `DockPadVisualMarker.cs` — NPC по флагу снапшота; хост видит AssignedToMe
- `DockingDto.cs` — `pendingConfirmSeconds` в назначении; `CommPanelWindow.cs` — дедлайн подтверждения от pending-TTL, окно от подтверждения, прогресс-бар от реальной длительности (не хардкод 90)
- `NpcShipController.cs` — touchdown со stationId из назначения + проверка результата (AbortBerth при отказе)
- `ShipController.cs` — Recall освобождает pad в SOT (`ReleaseAssignment`, P0-1); `TryResolveFreePad` сверяется с SOT

**Проверка:** Compile 0 errors (консоль редактора, MCP). Play Mode — NOT RUN, проверяет пользователь: запросить посадку → подтвердить → сесть на свой пад (Docked, кнопка Undock); повторно запросить (Repark) — старый пад освобождён; не подтверждать 30с — панель получает Cancelled; Recall пристыкованного корабля — пад свободен для нового запроса; NPC-корабли садятся/улетают как раньше.

---

## Итерация от 2026-12-12 — T-DOCKPAD01: аудит и дизайн финальной системы падов (этап 0)

**Задача:** довести заглушку «корабли паркуются, пады меняют цвет» до финального вида: невидимая зона + забор с большой номерной табличкой + подъезжающая снизу платформа с тросами к днищу.

**Что сделано (только аудит и дизайн, код не тронут):**
- Полный аудит кода `Scripts/Docking/` + интеграций: 6×P0, 14×P1, 6×P2 (Recall без ReleaseAssignment, смешение пространств id в `_occupiedPads`, нет платформы, зона 8×3×8 без проверки класса, B-006 без ретрая, NPC-touchdown шлёт locationId и игнорирует результат, молчаливые expiry, нет перепосылки PadStateSync…)
- Инвентарь сцены: 71 пад только в `WorldScene_0_0`, 10 станций, 4 пути рождения, аномалии данных (дубль padId, битые тексты, дубли PadStateSync)
- Лор/GDD: канон про пады почти молчит; цвета по канону свечения (cyan/янтарь) вместо красный/зелёный
- Замеры корпусов в редакторе; производные размеры зон/платформ по классам
- Решения пользователя зафиксированы (6 пунктов), этапы T-DOCKPAD02…07 расписаны

**Дизайн:** `docs/dev/T-DOCKPAD01_PAD_SYSTEM.md`. Play Mode — NOT RUN (проверяет пользователь на следующих этапах).

---

## Итерация от 2026-07-24 — T-DOCK15: фикс спама Pad Occupied в FixedUpdate

**Задача:** Устранить спам логов и CPU-нагрузку от Physics.OverlapBox при попытке NPC назначить занятый пад.

**Коммит:** `8d391a9d3c6616c1215f59b98e56d2cdd8876a06` — T-DOCK15: фикс спама Pad Occupied в FixedUpdate

**Изменения:**
- `Assets/_Project/Scripts/PeacefulShip/Stations/NpcShipController.cs` — retry-cooldown 3 сек (`_lastPadAssignAttemptTime`, `PAD_ASSIGN_RETRY_SEC`)
- `Assets/_Project/Scripts/Docking/Core/DockingWorld.cs` — авто-регистрация корабля в `_occupiedPads` при обнаружении через Physics.OverlapBox

**Корень проблемы:** `_occupiedPads` расходился с реальностью — застыкованные корабли не были зарегистрированы в словаре. Каждый FixedUpdate NPC долбил `Physics.OverlapBox` по всем падам.

---

## Итерация от 2026-07-16 (фикс визуалов)

**Задача:** Починка DockPadVisualMarker — розовые/серые пады в Play Mode, v3→v5.

**Коммиты:** `b5a93f8` → `00592b6` → `c712e1c` → `d2eeeea` → `ab68de3`

**Проблемы и решения:**
1. `[ExecuteAlways]` + `Destroy()` отложенный → старые `_PadSurface` дети с битыми GUID висели до конца кадра поверх новых → **убран `[ExecuteAlways]`, заменён на `DestroyImmediate`**
2. Сцена потеряла пользовательские фермы/пады (перезапись YAML) → **восстановлена из `b79b72e`**
3. `[SerializeField] Material` поля — все `null` в рантайме несмотря на правильные GUID в YAML → **v4: хардкод-материалы через `new Material(Shader.Find(...))`**
4. Хардкод неприемлем → **v5: гибрид — сериализованные поля + `?? s_default*` кодогенерация как fallback**

**Архитектура v5:**
- `[SerializeField] Material neutralMat/freeMat/...` — можно задать в инспекторе, используется если не null
- `static Material s_defaultNeutral/...` — создаются в коде один раз (`Awake`, `HideAndDontSave`), если поле не задано
- `ResolveMaterial(state)` → `field ?? s_default*` — приоритет: инспектор > код
- `CreateVisual()` → один Quad (`_PadVisual`) над триггер-боксом
- `LateUpdate()` → `DetermineState()` из `PadStateSync` → смена материала при изменении состояния
- 7 состояний: Neutral, Free, Pending, AssignedToMe, AssignedOther, OccupiedNpc, OccupiedPlayer

**Изменения:**
- `Assets/_Project/Scripts/Docking/Stations/DockPadVisualMarker.cs` — v5 финальная версия

---

## Итерация от 2026-07-12 (реализация)

**Задача:** Реализация T-DOCK-14a..14e — PadStateSync, интеграция с DockingWorld, материалы, DockPadVisualMarker v2.

**План:** `docs/Docking_stations/11_VISUAL_MARKERS_PLAN.md`

**Изменения:**
- `Assets/_Project/Scripts/Docking/Stations/PadStateSync.cs` — новый NetworkBehaviour (ClientRpc-синхронизация падов)
- `Assets/_Project/Scripts/Docking/Stations/DockPadVisualMarker.cs` — полный rewrite (7 состояний, holographic-эффекты)
- `Assets/_Project/Scripts/Docking/Core/DockingWorld.cs` — интеграция с PadStateSync (6 точек вызова)
- `Assets/_Project/Scripts/Docking/Network/DockStationController.cs` — +RequireComponent PadStateSync
- `Assets/_Project/Scripts/Editor/PortStationCreator.cs` — обновлён под v2 материалы
- `Assets/_Project/Prefabs/NPC_ZONES/Pad_01.prefab` — обновлён (7 материалов)
- `Assets/_Project/Materials/Docking/` — 7 новых материалов (M_Pad_*)
- `Assets/Generated_Models/PadRing/` — ring mesh
- `docs/Docking_stations/06_ROADMAP.md` — T-DOCK-14 → ✅
- `docs/Docking_stations/00_README.md` — Known issues обновлён

## Итерация от 2026-07-12 (план)

**Задача:** Глубокий анализ `DockPadVisualMarker` + план v2 с holographic-маркерами.

**План:** `docs/Docking_stations/11_VISUAL_MARKERS_PLAN.md` — 6 тикетов T-DOCK-14a..14f
**Коммит:** `6c65546` — T-DOCK-14: План переработки DockPadVisualMarker v2

**Изменения:**
- `docs/Docking_stations/11_VISUAL_MARKERS_PLAN.md` — новый документ
- `docs/Docking_stations/00_README.md` — обновлён Known issues + навигация
- `docs/Docking_stations/CHANGELOG.md` — запись 2026-07-12

---

## Итерация от 2026-07-07

**Задача:** Создать Custom Editors для NpcShipController и NpcShipSchedule — фолдауты, inline-редактирование, dropdown станций из сцены, кнопка Create New Schedule.

**Коммит:** `7064204` — T-NPCEDIT01: Custom Editors для NpcShipController и NpcShipSchedule

**Изменения:**
- `Assets/_Project/Scripts/PeacefulShip/Editor/NpcShipControllerEditor.cs` — новый файл
- `Assets/_Project/Scripts/PeacefulShip/Editor/NpcShipScheduleEditor.cs` — новый файл
- `Assets/_Project/Scripts/PeacefulShip/Editor/NpcShipRouteDrawer.cs` — новый файл
- `docs/Docking_stations/10_NPC_SHIP_EDITOR.md` — документация
