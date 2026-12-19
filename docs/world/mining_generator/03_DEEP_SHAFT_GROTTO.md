# Глубокая шахта, лифт и грот (T-MINE-GEN02)

Документ описывает сценарий «игрок на поверхности → шахта лифта → спуск на
произвольную глубину → закрытый грот с атрибутикой и якорем портала». Play Mode
не запускался: всё ниже — контракт по коду и проверкам Edit Mode; рантайм
проверяет пользователь по чек-листу в конце.

## 1. Итоговая схема

```
поверхность (y = 0)
  ЛКМ/двор (центр сайта)
      │
      ▼  площадка Landing_1_Surface (ворота SlidingDouble, панель вызова)
  ┌───────────────┐   Segment_Surface (y = 0)
  │   Car (y = 0) │   Head (y = +4.28)
  │  кабина лифта │
  └───────────────┘
      │  Segment_1 … Segment_N каждые 4.28 м (N = ceil(depth / 4.28))
      │  только ствол, без промежуточных площадок и ворот
      ▼
глубина y = -ShaftDepth (по умолчанию -150 м)
  Base (y = -depth)
  Landing_0_Grotto (ворота, панель вызова)
      │ проём 2.35 × 2.78 в передней стене грота
      ▼
  PM_MINE_GROTTO_ROOM (закрытая комната 10.17 × 5.46 × 10.18)
      • пол/стены/потолок, стальная рама проёма, рёбра, 3 балки
      • 5 пропсов: сундук, 2 ящика, 2 бочки
      • 2 тёплых точечных светильника
      • PortalPad + PortalAnchor (MinePortalAnchor, _side = Surface)
```

Корень `Shaft` — это одновременно `MiningElevatorShaft` и родитель всех узлов
шахты (`Base`, `Segment_*`, `Landing_*`, `Head`, `Car`, `Grotto`). Шахта стоит на
одной из сторон света в `9.63 м` от центра двора и развёрнута площадками (`+Z`)
во двор. Грот — дочерний объект `Shaft`, поэтому перемещается вместе с шахтой.

## 2. Сериализованные параметры

### `MiningElevatorShaft` (на корне `Shaft`)

| Поле | Значение глубокой шахты | Смысл |
|---|---|---|
| `floorHeight` | `4.28` | шаг ствола (для legacy-шахт без `stopHeights`) |
| `floorCount` | `2` | число остановок |
| `stopHeights` | `[-ShaftDepth, 0]` | локальные Y остановок по возрастанию; индекс 0 — дно, последний — верх |
| `startFloor` | `1` | кабина стартует на верхней остановке |
| `car` | `Car` | кабина |
| `landings` | `[Landing_0_Grotto, Landing_1_Surface]` | площадки по индексу остановки |
| `floorRoot` | `Shaft` | родитель для достройки (не используется при 2 готовых площадках) |
| `headAnchor` | `Head` | оголовок |
| `segmentPrefab` / `landingPrefab` | `PM_MINE_SHAFT_SEGMENT_4M` / `PM_MINE_ELEVATOR_LANDING` | для `EnsureFloors` |

Свойства: `FloorCount` (по `stopHeights.Length`, иначе `floorCount`),
`StartFloor`, `TopFloor`, `BottomFloor`, `Depth`, `GetFloorLocalY(i)`,
`GetNearestFloor(worldY)`, `GetLanding(i)`, `GetLandingDoor(i)`,
`TryResolveFloorForActor`, `FindNearestForActor`. Если `stopHeights` пуст, высота
берётся из фактических площадок (`landings[i].localPosition.y`), поэтому старые
сцены с override `floorHeight = 4` не ломают пересобранные префабы (реальный шаг
4.28 м).

### `MiningElevatorCar` (на `Car`)

| Поле | Значение | Смысл |
|---|---|---|
| `shaft` | `Shaft` | родительская шахта |
| `moveSpeed` | `8` | скорость без пассажира, м/с |
| `riderUpSpeed` | `4.4` | скорость с пассажиром вверх (лимит carry 0.08 м/кадр ≈ 4.8 м/с при 60 fps) |
| `riderDownSpeed` | `7` | скорость с пассажиром вниз (лимит carry 0.25 м/кадр) |
| `smoothTime` | `0.55` | сглаживание `SmoothDamp` |
| `arriveTolerance` | `0.01` | допуск прибытия |
| `doorCloseDelay` | `0.9` | пауза после команды закрытия ворот до начала движения |
| `openStartFloorDoors` | `true` | открыть ворота стартовой остановки в `Start()` |
| `interactionRadius` | `3.6 × 1.07 = 3.852` | радиус F-взаимодействия с кабиной |
| `displayName` | «Шахтный лифт» | подпись |

`MiningElevatorCar` имеет kinematic `Rigidbody` (gravity off, FreezeRotation) на
корне и `StaticCollider` с `MeshCollider` на полу/стенах. `NetworkPlayer` видит
этот `Rigidbody` в `DetectGroundPlatform()` и переносит пассажира через штатный
moving-platform carry. `HasRider()` (OverlapBox внутри кабины по
`CharacterController`) выбирает безопасную скорость, чтобы остаток переноса
`NetworkPlayer._platformRemainderY` не накапливался.

### Панель вызова `MiningElevatorCallPanel` (внутри каждой площадки)

`car` = кабина, `floorIndex` = 0 (грот) / 1 (поверхность), `interactionRadius`
= `2.6 × 1.07 = 2.782`. В `Awake` панель сама доуточняет `floorIndex` по высоте
панели (`shaft.GetNearestFloor`), поэтому работает и на верхней площадке, и в
гроте. `FindNearest(position, range)` учитывает `min(range, interactionRadius)`.

### `MiningSiteInfo` (корень сайта)

Добавлены/заполняются поля: `shaftDepth` (м; 0 у legacy-сайтов), `surfaceLanding`,
`grottoLanding`, `grotto`, `grottoPortalAnchor`. Свойства: `ShaftDepth`,
`SurfaceLanding`, `GrottoLanding`, `Grotto`, `GrottoPortalAnchor`.

## 3. Логика лифта

Состояния кабины:

- **Покой на остановке** (`_moving = false`, `_waitingToDepart = false`): кабина
  стоит на `_currentFloor`, ворота этой остановки открыты (при старте — если
  `openStartFloorDoors`); ворота остальных закрыты.
- **Ожидание отправления** (`_waitingToDepart = true`, `IsBusy = true`):
  `DepartTo(floor)` закрыл все ворота, запомнил `_pendingFloor/_targetFloor` и
  запустил таймер `doorCloseDelay = 0.9 с`. Кабина стоит на месте, пока ворота
  закрываются; новые команды игнорируются.
- **Движение** (`_moving = true`, `IsBusy = true`): `Update` ведёт локальный Y к
  `GetFloorLocalY(_targetFloor)` через `Mathf.SmoothDamp(..., maxSpeed)`;
  `_rb.position` синхронизируется с `transform.position`; по достижении
  (`|Δy| ≤ max(arriveTolerance, 0.015)` и `|velocity| < 0.05`) кабина
  прищёлкивается к остановке, `_currentFloor = _targetFloor`, `_moving = false`,
  открываются ворота прибытия (`OpenFloorDoors`).

Методы:

- `CallToFloor(floor)` — вызов с панели: если кабина уже здесь — открыть ворота
  (повторный `Open()` идемпотентен), иначе `DepartTo(floor)`.
- `RequestFromOutsideAt(floor)` — F снаружи/с площадки: то же самое; возвращает
  `true`, если команда принята (в том числе если кабина уже занята/в пути).
- `TryInteractPlayer(pos)` — F-взаимодействие: если `IsPlayerInside(pos)` — при
  открытых воротах отправиться на следующую остановку
  (`NextFloor = (from + 1) % FloorCount`, для двух остановок 1→0 и 0→1), иначе
  открыть ворота; если снаружи — `RequestFromOutsideAt(nearest floor)`.
- `Toggle()` / `MoveNext()` — совместимость.

`IsPlayerInside` (локальные координаты кабины):
`|x| < 1.05`, `−1.2 < z < 1.5`, `−0.35 < y < 2.6`. Верхняя граница `z < 1.5`
специально меньше порога площадки (`z ≈ 1.65`), чтобы игрок перед воротами на
площадке не считался пассажиром и F не увозил кабину без него.

Порядок F-взаимодействия (`NetworkPlayer` → `MiningElevatorInteractor`):

1. `MiningElevatorCar.FindNearest(position, range)`; если игрок **внутри**
   кабины — `car.TryInteractPlayer`.
2. Ближайшая панель вызова (`MiningElevatorCallPanel.FindNearest`, радиус 2.782) —
   `panel.RequestCall()` → `car.CallToFloor(floorIndex)`.
3. Ближайшая шахта по вертикали/горизонтали (`MiningElevatorShaft.FindNearestForActor`,
   допуск по Y `max(1.2, 0.45 × FloorHeight) ≈ 1.93 м`, дальность — `range = 5`) —
   `car.RequestFromOutsideAt(floor)`.
4. Запасной вариант — `car.TryInteractPlayer`.

`HasNearby` для подсказки F проверяет те же три источника. В `NetworkPlayer`
ветка шахтного лифта стоит **выше** обычных дверей (`TryInteractNearestDoor`),
поэтому F у ворот верхней площадки не «съедается» `DoorController` и работает
как вызов/открытие ворот лифта при любой позиции кабины.

### Сценарий «сверху вниз» (основной)

1. В префабе `Car` стоит на `y = 0` (верх), `StartFloor = 1`; в `Start()` кабина
   прищёлкивается к верхней остановке и вызывает `OpenFloorDoors(1)` — ворота
   поверхности открываются.
2. Игрок подходит к верхней площадке. Если ворота почему-то закрыты — F у панели
   или на площадке: `CallToFloor(1)` / `RequestFromOutsideAt(1)` видит, что
   кабина уже на остановке 1, и открывает ворота.
3. Игрок входит в кабину (пол кабины +0.13 м, резиновая кромка +0.37 м — шаг от
   пола кабины 0.24 м < `stepOffset` 0.30) и жмёт F:
   `DoorsOpenAt(1) == true` → `DepartTo(NextFloor(1) = 0)`. Все ворота закрываются,
   через 0.9 с кабина идёт вниз на `-150` (с пассажиром ~7 м/с, ~21.5 с +
   разгон/торможение).
4. По прибытии ворота грота открываются; игрок выходит на `Landing_0_Grotto`,
   проходит проём грота и попадает в закрытую комнату к `PortalPad`.
5. F внутри кабины в гроте → `DepartTo(NextFloor(0) = 1)` — подъём наверх (с
   пассажиром ~4.4 м/с, ~34 с).

### Проходимость входа в кабину (T-MINE-GEN02a)

Причина, по которой персонаж не заходил в кабину при открытых воротах, была не в
воротах, а в `StaticCollider` сегмента `PM_MINE_SHAFT_SEGMENT_4M`: торец ствола в
модели — замкнутая коробка с порогом `y≈0.04…0.21` и перекладиной `y≈2.05…2.23`.
`CharacterController` (height 1.80, skin 0.08, stepOffset 0.30) шагал на порог
0.21 и упирался в перекладину (просвет 1.84 м меньше эффективной высоты капсулы).
`MiningPartsPrefabBuilder` теперь при сборке `StaticCollider` сегмента вырезает
центральную часть торцевой коробки (`ShaftDoorwayColliderCarve`: локально x ±1.2,
y 0…2.5, z ≈1.41…1.77, уже ×1.07), оставляя боковые стойки, верхний пояс и
визуальные меши. Ворота площадки (проём 2.02 м), пол кабины (+0.13 м) и её
резиновая кромка (+0.37 м) проходятся.

### Сценарий «вызов, когда кабина внизу»

Игрок на верхней площадке нажимает F (панель или площадка):
`CallToFloor(1)` / `RequestFromOutsideAt(1)` → `DepartTo(1)` → закрытие ворот →
0.9 с → движение вверх (порожняя 8 м/с, ~18.8 с) → прибытие → ворота верхней
площадки открываются. Аналогично вызов из грота наверх вниз (`0`).

## 4. Грот

`PM_MINE_GROTTO_ROOM` собирается в `MiningPartsPrefabBuilder.BuildGrottoRoom`:

- **Оболочка** `Shell`: `Floor` (плита 0.30 × 1.07), `Ceiling` (сталь),
  `Wall_Left`, `Wall_Right`, `Wall_Back`, `Wall_Front_L`, `Wall_Front_R`,
  `Wall_Front_Top` (проём `2.354 × 2.782` по центру `-Z`), стальная обвязка
  `DoorFrame_L/R/Top`, 4 ребра `Rib_*`, 3 потолочные балки `CeilingBeam_*`,
  `PortalPad` (1.55 × 0.04 × 1.55 базовых × 1.07).
- **Props** (вложенные префабы): `Prop_Chest` `(-3.103, 0, 2.889)` yaw 180°,
  `Prop_Crate_1` `(3.21, 0, 2.782)`, `Prop_Crate_2` `(-3.4775, 0, 0.3745)`,
  `Prop_Barrel_1` `(3.5845, 0, -0.963)` yaw 90°, `Prop_Barrel_2`
  `(2.9425, 0, -3.2635)`.
- **Lights**: `Lamp_1` / `Lamp_2` — потолочные плафоны (`M_PC_Lantern`) на
  `x = ±2.461`, `z = 0.428`, `y = h − 0.107 = 4.708`; точечный `Light` ниже
  плафона на `0.214`: цвет `(1, 0.80, 0.58)`, интенсивность `2.6`, range
  `12.84`, тени выключены (`LightShadows.None`).
- **PortalAnchor**: пустой GO с `MinePortalAnchor` (`Assets/_Project/Scripts/World/VoxelMine/`),
  локально `(0, 0, 2.5145)`, Y-поворот 180° (forward смотрит на вход/к центру
  комнаты), масштаб 1; `_side = PortalSide.Surface`, `_pairId = ""`,
  `_anchorId = ""`. Коллайдера и `NetworkObject` нет (по контракту `MinePortalAnchor`).
- **Коллайдеры**: один `StaticCollider` (non-convex `MeshCollider`) на `Shell`
  + `PortalPad`; вложенные пропсы сохраняют собственные коллайдеры. Слой — 8.

### Как подключить телепорт в воксельную шахту

1. Задать `PortalAnchor` уникальные `_pairId` и `_anchorId` (например,
   `pairId = "mine_site_<seed>"`, `anchorId = "grotto"`), `_side` оставить
   `Surface`.
2. На тот же GO добавить `MinePortalInteractor` и указать `PortalPairRegistry`
   и `VoxelMineConfig` (как у существующих якорей на поверхности).
3. В `PortalPairRegistry` создать/настроить пару: `SurfaceAnchorId` = `anchorId`
   этого якоря, `MineAnchorId` = якорь внутри воксельной шахты, `MineSeed` и
   прочие поля пары.
4. Проверить, что трансформ якоря имеет `scale = 1` (комната масштабируется
   геометрией, не Transform-ом) и что якорь находится внутри комнаты (валидатор
   генератора это проверяет).

Пока пара не настроена, `PortalAnchor` — безопасная заготовка: `MinePortalService`
не запускается, коллайдера/сети нет.

## 5. Проверки (Edit Mode)

- `2. Validate Prefabs` → `PM_MINE_GROTTO_ROOM` `[ok]` (renderers 42, props 5,
  lights 2, bounds 10.17 × 5.46 × 10.18), `PM_MINE_SHAFT_SEGMENT_4M` — 548
  треугольников коллайдера, все 23 префаба `[ok]`.
- `3b. Regenerate Existing Sites` → пересобрано 4/4; `ValidateSitePassability`
  проходит настоящим `CharacterController` по полосам `x = 0, ±0.35` (верх
  площадка → ворота → кабина; низ кабина → площадка → грот → якорь портала).
- `4. Validate Generated Sites` → 4/4 `[ok]`:
  `MINE_SITE_5150`, `MINE_SITE_424242`, `MINE_SITE_777001`, `MINE_SITE_20261207`
  (tunnels 2, stops 2, depth 150 м, props 8, overlaps проверено).
- Компиляция: 0 ошибок (`check_compile_errors` / консоль без `error CS`).
- Рабочие сцены не изменялись; `BootstrapScene`/`WorldScene_0_0` не сохранялись.

## 6. Ручной чек-лист в Play Mode (за пользователем)

Play Mode агентом не запускался. Минимальная проверка:

1. Убедиться, что в консоли 0 ошибок; при необходимости прогнать
   `ProjectC/World/Mining Parts/1. Import FBX + Build Prefabs`, затем
   `3b. Regenerate Existing Sites`, `4. Validate Generated Sites`.
2. Поставить `Assets/_Project/Prefabs/Mining_parts/Generated/MINE_SITE_20261207.prefab`
   на поверхность/тестовую площадку (или использовать уже размещённый сайт).
3. На старте: кабина на верхней остановке (`y = 0`), ворота верхней площадки
   открываются; в гроте никого.
4. Подойти к верхней площадке, нажать **F** у панели вызова/площадки:
   - если кабина наверху — ворота открываются;
   - если кабину предварительно отправить вниз — она приезжает наверх и открывает
     ворота.
5. Войти в кабину, нажать **F**: ворота закрываются, пауза ~0.9 с, кабина едет
   вниз ~150 м, игрок не выпадает и не «подпрыгивает»; по прибытии ворота грота
   открываются.
6. Выйти из кабины, пройти нижнюю площадку и проём грота: комната закрытая,
   горят 2 тёплых светильника, видны сундук/ящики/бочки, `PortalPad` со светлой
   разметкой; `PortalAnchor` доступен для установки портала.
7. Встать в кабину в гроте, нажать **F**: кабина поднимается наверх (без
   «выстреливания» пассажира после прибытия), ворота поверхности открываются.
8. Проверить, что старый `PM_MINE_SHAFT_6F` в `WorldScene_0_0` продолжает
   работать (вызов/движение между этажами, шаг площадок 4.28 м).

## 7. Настройка под задачу

- Глубина: поле `ShaftDepth` в окне генератора (10…300 м; для теста 150) —
  пересобрать сайт (`3a` или `3b`). Промежуточных этажей нет по построению:
  `floorCount = 2`, `stopHeights = [-depth, 0]`.
- Скорость: `moveSpeed` (пустая кабина), `riderUpSpeed`, `riderDownSpeed` на
  `Car` префаба `PM_MINE_ELEVATOR_CAR` (или в `BuildElevatorCar`/`BuildDeepShaft`).
  Не поднимайте `riderUpSpeed` выше ~4.7 м/с при 60 fps: `NetworkPlayer` переносит
  вверх не более 0.08 м/кадр.
- Время закрытия ворот: `doorCloseDelay` на `Car` (0.9 с; совпадает с
  `DoorController.openDuration` ворот 0.9 с).
- Свет грота: `AddLightFixture` в `MiningPartsPrefabBuilder` (цвет, интенсивность,
  range, тени) — пересобрать префабы, затем сайты (`3b`).
