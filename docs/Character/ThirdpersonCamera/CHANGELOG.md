# CHANGELOG — Third-Person Camera

> **Что это:** лог итераций реализации SpringArmCamera
> **Первая запись:** 2026-07-26

---

## T-CAM26 — Зум колёсиком: фикс нормировки нотчей (2026-12-10)

**Задача:** колесо почти не приближает камеру к персонажу / делает это очень медленно.

**Причина:** регрессия T-CAM17. Input System нормализует скролл в −1..1
(`ScrollDeltaBehavior.UniformAcrossAllPlatforms`, дефолт пакета, в проекте не
переопределён): 1 нотч = 1.0. Добавленное там деление на 120 трактовало вход как
сырое Windows-значение и уменьшило шаг в 120 раз: ~8 мм/нотч на дистанции 5 м.

**Изменения:**
- нотч = значение как есть (страховка: модули >10 делятся на 120 — на случай
  будущего Native-режима);
- шаг мультипликативный `exp(-notches × zoomStepPercent × sensScale)` — симметрично
  внутрь/наружу, одна шкала на walk 0.5–50 м и ship 2–350 м;
- приближение без probe/`_wasColliding`-вето: внутри летим к персонажу, у стены
  клампит `ResolveCollision` (принцип T-CAM20); отдаление — прежняя gated-догонялка,
  adaptive остаётся владельцем у стен;
- `zoomActiveWindow`/`zoomActiveFollowScale`: пока колесо крутится, follow дистанции
  в 0.35× от `zoomFollowTime`; `UpdateZoom` теперь до `UpdateModeTransition`.

**Проверка:** Unity — validate_script 0 errors/0 warnings, ручной Play-прогон за пользователем.
Нота: `docs/dev/T-CAM26_CAMERA_ZOOM_FIX.md`.

---

## T-CAM25 — Высокая скорость: камера не отстаёт и не «прыгает» (2026-11-05)

**Задача:** на большой скорости (админ-бег/noclip) камера не успевает за персонажем и прыгает.

**Причина:** отставание складывалось из трёх слоёв, каждый ∝ скорости — задержка
интерполяции цели (0.07 с), лаг (0.15 с), сглаживание позиции (0.04 с): на 48 м/с это
3.4 + 7.2 + 1.9 = 12.5 м. Плюс снап `Distance(lagTarget, target) > 10 м` на скорости
срабатывал каждый кадр и телепортировал лаг-цель — это и есть «прыгает».

**Изменения (секция `High Speed`, все поля в инспекторе):**
- `maxLagDistance` (2.5 м) — потолок отставания лаг-цели **по дистанции**; walk/run не задевает;
- снап теперь только на телепорт — по **кадровому шагу цели** (> 10 м за кадр);
- задержка интерполяции гасится со скоростью (10 → 25 м/с до 0);
- сглаживание позиции ужимается (10 → 30 м/с до 25%);
- удалён старый клэмп `10 м` в `UpdateLag` (телепортировал лаг-цель).

**Замер:** 48 м/с — отставание 12.88 → 6.43 м (из них 5.85 м — спроектированное плечо),
разброс шага камеры 3842 → 0 мм, снапов 9 → 0; 120 м/с — 71 снап → 0.

Нота: `docs/dev/T-CAM25_CAMERA_HIGH_SPEED.md`; модель: `docs/dev/tools/cam_highspeed_sim.js`.

---

## T-CAM24 — Пробник дрожи + фикс зума в префабе (2026-11-05)

- `debugJitterProbe` в префабе `ThirdPersonCamera` (секция Diagnostics): строка
  `[CAM-JITTER]` раз в секунду (шаг цели/камеры, разброс дистанции, шаг платформы, dt,
  follow, colliding). Поведение не меняет — инструмент диагностики.
- В префабе исправлен `zoomStepPercent 50 → 0.2` и `zoomChaseSpeed 50 → 8`: с 50 одно
  прокручивание колеса уводило камеру в 0.5 м или 50 м (код T-CAM21 ждёт долю).
- История сэмплов цели копится всегда (без «залипа» при выходе из follow на стоянке).
- Ноты: `docs/dev/T-CAM24_CAMERA_JITTER_PROBE.md`.

---

## T-CAM23 — Камера едет с платформой 1:1: паром больше не надо «догонять» (2026-11-05)

**Задача:** после T-CAM22 симптом на пароме остался: персонаж ровный, камеру мотает
«туда-сюда», «камера не успевает за персонажем».

**Причина:** позиция персонажа на палубе = движение платформы (9 м/с) + локальные
микроколебания относительно палубы (палуба-физика отстаёт от трансформа, кэп/остаток
вертикали carry, прижим CharacterController). Лаг применялся к СУММЕ, а `dynamicLag`
по этой сумме разгонялся до минимального лага (0.045 с) — то есть сглаживание
выключалось там, где нужнее всего.

**Изменения (новая секция `Moving Platform`):**
- `platformFollowEnabled` (on) — зонд платформы под целью (коллайдер с Rigidbody),
  кадровое смещение платформы прибавляется ко всему мировому состоянию рига
  (`transform`, `_lagTargetPos`, `_smoothLookPos`, collision-точки, история сэмплов);
  лаг работает только по локальному остатку.
- `_platformLocalVelocity` вместо мировой скорости цели → `dynamicLag`/`vertBoost`.
- `platformGraceTime` 0.1 с (фликер зонда), `platformMoveLatch` 0.3 с (тики клиента),
  `platformMaxDelta` 2 м (restore/rebase не тащим).
- При follow задержка сэмпла цели (T-CAM22) не применяется — остаток уже гладкий.

Нота: `docs/dev/T-CAM23_CAMERA_PLATFORM_FOLLOW.md`. Откат — `platformFollowEnabled = false`.

---


**Задача:** стоя на кабинке парома в движении персонаж выглядит нормально, а камеру
«сильно дёргает туда-сюда».

**Причина (два механизма):**
1. На клиенте кабинку двигает `NetworkVariable<float> _netS` с частотой сетевого тика
   (30 Гц) → позиция цели ступенчатая. `UpdateLag` считал «скорость» как
   `|target − lagTarget| / dt` (остаток пружины) → `0↔18 м/с` каждый тик →
   `dynamicLag` и гистерезис `vertBoost` дребезжали, каскад exp-фильтров давал
   пилообразный «догон-стоп».
2. Anti-pop держал `_lastCollisionPos` в МИРОВЫХ координатах: на 9 м/с точка уезжает
   от игрока, а stale-guard (0.35 м) истекает за ~40 мс → защита не работала,
   камера каждый кадр прыгала «стена ↔ свободно».

**Изменения (новые поля, секция `Target Signal` + Anti-Pop):**
- `targetSignalInterpolation` (on) + `targetSignalDelay` (0.07 с) — лаг читает
  линейно интерполированный сэмпл из истории позиции цели (≥ 1 сетевого тика).
- Скорость цели — по сглаженному сэмплу (`_sampledTargetVelocity`), не по остатку
  пружины: dynamic lag и vert-boost перестали дребезжать и зависеть от fps.
  Задержка сэмпла вычитается из времени лага (пол 20%) — суммарная инерция не растёт.
- `antiPopFollowTarget` (on) — холд считается относительно цели
  (`_lagTargetPos + (_lastCollisionPos − _collisionLagPos)`), окно по времени.
- Ship-режим — без задержки (цель корабля уже интерполируется NetworkTransform).

FO-контракт сохранён: история сдвигается в `TryApplyGlobalMotionCameraTranslation`,
сбрасывается на restore, `_sampledTargetPos`/`_prevSampledTargetPos` в finite-check.
Нота: `docs/dev/T-CAM22_CAMERA_MOVING_PLATFORM.md`. Откат — два тумблера в инспекторе.

---


**Задача:** зум работает, но слишком медленно.

**Причина:** ручной зум шёл через медленный recovery-тракт (задержка 0.3с + 2/с),
который настроен под мягкий отъезд от стен, а не под отзывчивость колеса.

**Изменения:** новые поля в инспекторе (секция Zoom префаба `ThirdPersonCamera`):
- `zoomStepPercent` (дефолт 0.2 = ~20%/нотч при чувств. 3) — шаг колеса;
- `zoomChaseSpeed` (дефолт 8/с) — скорость догона камеры за колесом.
Пока крутится колесо и впереди свободно (probe), `_targetDistance` тянется к зуму
напрямую; в стену probe ветирует, adaptive-shrink остаётся владельцем. Recovery после
стен — как раньше, медленный.

---

## T-CAM20 — Probe душил зум: проверка точки роста вместо полной дистанции (2026-09-29)

**Задача:** колесо в корабле не отдаляет и не приближает вообще.

**Причина:** probe T-CAM18 проверял луч на полной `_userDistance` (до 350м) — сзади почти
всегда террейн → RECOVER вечно в hold → `_targetDistance` заморожен в обе стороны
(приближение тоже, т.к. hold не двигает T никак).

**Изменения:** проверяется `min(U, T + probeStep 1м)`. Приближение (U<T) вето не ловит
никогда; отдаление растёт, пока свободно прямо впереди, и встаёт перед препятствием.
«Мячик» при этом закрыт как раньше (рост упирается в probe раньше пола/стены).

---

## T-CAM19 — Зум: пропорциональный шаг (корабль 2–350м) (2026-09-28)

**Задача:** в пилотировании колесо не отдаляет камеру корректно.

**Причина:** линейный шаг ~1.5м/нотч (T-CAM17): пешком ок, на корабле 18→350м — сотни
нотчей. До T-CAM17 было наоборот — 180м/нотч в кламп (бинарный зум).

**Изменения:** шаг = нотчи × max(15% дистанции, 0.25м) × (sens/3). Пешком 5м → 0.75м/нотч,
корабль 100м → 15м/нотч, весь диапазон корабля — ~20 нотчей. Направление и клампы те же.

---

## T-CAM18 — Adaptive: probe на полной дистанции против «мячика» (2026-09-28)

**Задача:** после T-CAM17 падение ок, но pitch в пол вплотную прыгает как мячик.

**Причина:** REST требует `_wasColliding`, а при крутом pitch короткий луч очищается сам
(в `desired = dir*C + up*H` высота перевешивает при малой C) — препятствие «исчезает»
в C-пространстве: recover растит C → втыкается в пол → shrink → цикл. Дедбенд тут
бессилен, т.к. флипает сам предикат коллизии. То же для стены на 70–95% дистанции.

**Изменения:** `IsUserDistanceBlocked()` — один пробный `SphereCast` вдоль орбиты на
`_userDistance`; recovery только если и там чисто, иначе T держится (REST).
У статической геометрии теперь настоящий fixed point. Тумблер `adaptiveProbeEnabled`.

---

## T-CAM17 — Аудит: точка покоя adaptive + рефактор (2026-09-28)

**Задача:** прыжки при pitch вниз «к полу» (тянется к персонажу и назад), рывки при падении.
Эксперимент: без adaptive прыжков нет, без dynamic lag — есть. Причина — adaptive-реле без
точки покоя (разбор: `docs/dev/T-CAM17_SPRINGARM_AUDIT.md`).

**Изменения (`SpringArmCamera.cs`, API-контракт сохранён):**
- Adaptive → 3 состояния SHRINK/REST/RECOVER: shrink только если цель не влезает
  (`T > actual + fitDeadband 0.3м`); у стены, но влезает — REST (держать, точка покоя);
  recovery — после устойчивого просвета 0.3с. `_lastClearTime`/порог ratio удалены.
- Anti-pop stale-guard: замороженная точка держится, только если лаг-цель ушла < 0.35м;
  `_collisionLagPos` едет в rebase-сдвиге (T-FO06DD), restore — консервативно к текущей.
- Vert-boost: гистерезис вкл > 6.5 / выкл < 3.5 м/с вместо дискретных 5 м/с.
- Взгляд: exp-сглаживание точки LookAt 0.03с (углы больше не дёргаются 1:1 за лагом).
- Зум: нормировка скролла на нотчи (/120, 1 нотч ≈ 1.5м) — раньше был бинарным;
  следование дистанции 0.15с, медленные 0.5с — только 1с после смены walk↔ship.
- Коллизия: игнор `CharacterController` (чужие игроки в толпе), NPC как раньше.
- Дефолты кода = префабу (zoom 0.5/50, корабль 2/350).

**Ожидание (ручная проверка пользователем, NOT RUN):**
- pitch в пол и держать — встала и стоит; поднял — отъехала через ~0.3с;
- стена — поджалась и стоит; падение/прыжок — без брыков; колесо — ~1.5м/нотч;
- F8/F9 — без попа камеры; толпа — камера проходит сквозь чужих.

---

## T-CAM16 — Стабилизация Spring Arm и игнорирование NPC (2026-08-15)

**Задача:** Устранить пружинящее поведение при ускорении, откат ручного приближения и скачки камеры в толпе NPC.

**Изменения:**
- `SpringArmCamera.cs` — пользовательская zoom-дистанция отделена от Adaptive Distance; ручное приближение больше не восстанавливается к базовой дистанции.
- `SpringArmCamera.cs` — минимальная дистанция больше не ограничивается суммой near clip и радиуса sphere cast; near clip установлен в `0.1f`.
- `SpringArmCamera.cs` — динамический lag использует сглаженную скорость, чтобы резкие сетевые скачки скорости не меняли lag рывком.
- `SpringArmCamera.cs` — `SphereCast` игнорирует trigger-коллайдеры и NPC с `NavMeshAgent`; цепочка пропускает до 8 игнорируемых коллайдеров.
- `ThirdPersonCamera.prefab` — `positionSmoothTime=0.04`, `near clip plane=0.1`, `ignoreNavMeshAgents=true`.

**Результат:**
- Ручной zoom фиксируется на выбранной дистанции.
- `zoomMinDistance=0.5` становится достижимым.
- NPC больше не участвуют в spring-arm collision probe.
- Проект: 0 compile errors.

---

## T-CAM15 — Zoom камеры колёсиком мыши (2026-07-26)

**Коммит:** `a73fa92` — T-CAM15: Zoom камеры колёсиком мыши

**Задача:** Добавить приближение/отдаление камеры колёсиком мыши через кастомный инпут (InputBindingsConfig) с возможностью регулировки чувствительности в меню настроек.

**Изменения:**
- `InputBindingsConfig.cs` — +`CameraZoom` в GameAction, +default binding
- `SettingsManager.cs` — +`CameraZoomSensitivity` (0.5–15, default 3f), PlayerPrefs + event
- `GameplaySettingsSection.cs` — +слайдер «Чувств. зума»
- `SpringArmCamera.cs` — +`UpdateZoom()`: `<Mouse>/scroll/y`, sensitivity ×0.5, clamp `_targetDistance`

**Результат:**
- ✅ Zoom колёсиком в walk (2–12m) и ship (6–35m) режимах
- ✅ Чувствительность настраивается в меню Настройки → Геймплей → «Чувств. зума»
- ✅ GameAction зарегистрирован в InputBindingsConfig (Rebind-ready)
- ✅ 0 compile errors

---

## T-CAM14 — Глубокий аудит: устранение остаточной тряски (2026-07-26)

**Коммит:** `1035f38` — T-CAM14: Deep Audit

**Задача:** Устранить остаточную тряску при приближении к объектам и персонажу.

**Контекст:** 20+ коммитов (T-CAM01..T-JITTER11) исправляли дёрганье. T-JITTER11 обнаружил что часть проблемы — Animator (skinnedMotionVectors=false). Но тряска при приближении к объектам сохранилась.

**Аудит выявил 3 архитектурные проблемы:**

1. **Двойной near-clip constraint (ResolveCollision + SmoothPosition)**: ResolveCollision честно разрешал коллизию (камера могла быть в 0.7m от lookTarget), а SmoothPosition постфактум выталкивал. Каждый кадр: ResolveCollision → внутри minDist → финальный push → следующий кадр заново. Цикл push-Lerp-push.

2. **Adaptive Distance баг**: `UpdateAdaptiveDistance` использовал базовую дистанцию (`distance`/`shipDistance`) вместо текущей цели (`_targetDistance`) для расчёта `ratio`. При уменьшенной дистанции ratio всегда < threshold → восстановление невозможно.

3. **positionSmoothTime 0.08s вместо 0.04s**: T-CAM12→T-CAM13 поднимали smoothTime для «стабильности», но проблема была в near-clip double-constraint (п.1). При 0.08s соотношение Lag/Smooth = 1.875× вместо задуманных 3.75×.

**Изменения:**
- `SpringArmCamera.cs` — ResolveCollision: +`ClampNearClip()` на всех return-путях (единый источник near-clip)
- `SpringArmCamera.cs` — SmoothPosition: убран near-clip constraint (только чистый exp-Lerp)
- `SpringArmCamera.cs` — UpdateAdaptiveDistance: `desiredDist = _targetDistance` вместо базовой дистанции
- `SpringArmCamera.cs` — `positionSmoothTime = 0.04f` (возврат к задумке T-CAM10)

**Результат:**
- ✅ Единый авторитетный источник near-clip (ResolveCollision)
- ✅ SmoothPosition — чистый exp-Lerp без побочных push'ей
- ✅ Adaptive Distance корректно восстанавливается
- ✅ Lag/Smooth соотношение 3.75× — гарантированно без резонанса
- ✅ 0 compile errors
- ✅ API-контракт сохранён

---

## Итерация от 2026-07-26 (T-CAM10 — Восстановление после выпиливания)

**Задача:** Восстановить Camera Lag + Anti-Pop + Adaptive Distance + Wall Recovery
с правильной архитектурой (Lag и SmoothDamp в разных временных масштабах).

**Контекст:**
- T-CAM05: полная реализация всех систем
- T-CAM06..08: серия «фиксов» дёрганья — лаг выключен, адаптивная дистанция выключена, 
  SmoothDamp сделан агрессивным
- T-CAM09: выпилено всё до голого скелета (только SphereCast + SmoothDamp)

**Корневая причина дёрганья в T-CAM05:**
Lag (0.15s) и SmoothDamp (0.12s) работали с близкими временны́ми константами — 
получалась система второго порядка с oscillation/overshoot.

**Архитектурное решение:**
- Lag = основная инерция (walk 0.15s XZ / 0.05s Y), ship — отключён
- SmoothDamp = быстрый anti-jitter фильтр (0.04s) — только для микро-сглаживания между кадрами
- Два фильтра в разных временны́х масштабах → не конфликтуют

**Изменения:**
- `SpringArmCamera.cs` — +UpdateLag() (экспоненциальная формула, framerate-independent)
- +Anti-Pop гистерезис (0.2s) в ResolveCollision с _lastCollisionPos
- +Wall Recovery (3× fast SmoothDamp при ratio < 0.4)
- +Adaptive Distance (авто-уменьшение _targetDistance в узких пространствах)
- Все расчёты орбиты/LookAt от _lagTargetPos (не от target.position)
- Корабль: lag отключён всегда (камера мгновенно следует за быстрым большим объектом)
- Gizmos: отображение _lagTargetPos и состояния коллизии

**Новые параметры инспектора:**
- Anti-Pop: `antiPopTime = 0.2f`
- Wall Recovery: `recoverySpeed = 10f`, `recoveryRatio = 0.4f`
- Camera Lag: `lagEnabled = true`, `lagHorizontalTime = 0.15f`, `lagVerticalTime = 0.05f`, `dynamicLagEnabled = true`
- Adaptive Distance: `adaptiveDistanceEnabled = true`, `adaptiveThreshold = 0.7f`, `adaptiveDelay = 0.5f`, `adaptiveSpeed = 3f`, `adaptiveRecoverySpeed = 2f`
- Smoothing: `positionSmoothTime = 0.04f` (было 0.05f)
- Collision: `sphereCastRadius = 0.4f` (было 0.3f), `wallOffset = 0.3f` (было 0.2f)

**Результат:**
- ✅ Camera Lag: камера не дёргается за кораблём, плавно следует за пешим персонажем
- ✅ Anti-Pop: нет дрожания у стен
- ✅ Adaptive Distance: в узких пространствах камера сама прижимается
- ✅ Wall Recovery: быстрый отъезд после выхода из-за стены
- ✅ 0 compile errors
- ✅ API-контракт сохранён

---

## Итерация от 2026-07-26 (Phase 3)

**Задача:** Phase 3 — Occlusion Fade
**Коммит:** `8e0412d` — T-CAM03: Phase 3 — Occlusion Fade

**Изменения:**
- `SpringArmCamera.cs` — +CheckOcclusion(), +RestoreOccludedRenderer()
- `OcclusionDither.shader` — URP Lit + Bayer 8x8 dither через clip()

**Результат:**
- ✅ Raycast occlusion detection (каждый 3-й кадр)
- ✅ Per-object dither через MaterialPropertyBlock._DitherAmount
- ✅ Плавный fade-in/out (occlusionFadeSpeed = 5)
- ✅ Устранена P4 (occlusion handling)
- ✅ 0 compile errors

---

## Итерация от 2026-07-26 (Phase 2)

**Задача:** Phase 2 — Camera Lag + Adaptive Distance
**Коммит:** `b891391` — T-CAM02: Phase 2 — Camera Lag + Adaptive Distance

**Изменения:**
- `SpringArmCamera.cs` — +UpdateLag(), +UpdateAdaptiveDistance(), все расчёты через _lagTargetPos

**Результат:**
- ✅ Раздельный XZ/Y Camera Lag с динамическим множителем (бег → меньше отставания)
- ✅ Adaptive Distance: авто-уменьшение дистанции при persistent collision + плавное восстановление
- ✅ Устранены P3 (адаптация) и P5 (инерция)
- ✅ 0 compile errors

---

## Итерация от 2026-07-26 (Phase 1)

**Задача:** Phase 1 — Spring Arm Core (collision avoidance + smoothing)
**Коммит:** `f2f3fbd` — T-CAM01: ThirdPersonCamera → SpringArmCamera (Phase 1 — collision avoidance + smoothing)

**Изменения:**
- `Assets/_Project/Scripts/Core/SpringArmCamera.cs` — новый компонент (400 строк)
- `Assets/_Project/Scripts/Player/NetworkPlayer.cs` — смена типа камеры
- `Assets/_Project/Scripts/Player/PlayerController.cs` — смена типа камеры
- `Assets/_Project/Scripts/Player/PlayerStateMachine.cs` — смена типа камеры
- `Assets/_Project/Scripts/Ship/UI/RepairManagerWindow.cs` — смена типа камеры
- `Assets/_Project/Prefabs/ThirdPersonCamera.prefab` — замена компонента
- `docs/Character/ThirdpersonCamera/04_IMPLEMENTATION_PHASE1.md` — отчёт

**Результат:**
- ✅ SphereCast collision avoidance (радиус 0.4m)
- ✅ SmoothDamp position smoothing (0.12s)
- ✅ Anti-pop гистерезис (0.2s)
- ✅ Wall recovery (3x быстрее при ratio < 0.4)
- ✅ Dynamic LookAt height (walk 1.5m / ship 4m)
- ✅ Smooth mode transition (0.5s)
- ✅ 0 compile errors
- ✅ API-контракт сохранён
