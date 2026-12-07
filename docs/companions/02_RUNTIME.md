# 02 — Runtime: классы и алгоритмы

Тикет: **T-COMP01**.

---

## 1. Классы

### `CompanionItemData : ItemData`

Поля:

| Поле | Назначение |
|---|---|
| `companionKind` | `Flying` / `Ground` |
| `companionPrefab` | префаб с агентом |
| `followDistance` | дистанция следования |
| `sideOffset` | боковой сдвиг точки |
| `heightOffset` | высота парения (только flying) |
| `stopDistance` | радиус прибытия |
| `maxSpeed`, `acceleration` | движение |
| `teleportDistance` | порог телепорта |
| `groundOffset` | отступ от земли (только ground) |

`Reset()` выставляет `ItemType.Tech`, `maxStack = 1`, `weightKg = 9`.

### `CompanionInventoryBinder`

Живёт на `NetworkPlayer` владельца. Добавляется из
`NetworkPlayer.InitializeCompanionBinder()` в owner-ветке `OnNetworkSpawn`.

- подписывается на `InventoryClientState.OnSnapshotUpdated`;
- пока snapshot'а нет — раз в 2 секунды зовёт `RequestRefresh()`;
- собирает из `snapshot.items` все `CompanionItemData` с `quantity > 0`;
- сортировка — порядок snapshot'а, лимит `_maxActiveCompanions`;
- `itemId → CompanionAgent` в словаре, чтобы move/split не пересоздавали
  компаньона;
- `OnDestroy` уничтожает всех своих компаньонов и отписывается от события.

Резолв `ItemData` идёт через `ItemIconResolver.GetDefinition(itemId, itemName)`:
сначала `ItemRegistry`, затем `Resources/Items` (рекурсивно, включая
`Items/Companions`), затем серверный кэш. Поэтому клиенту не нужен отдельный
сетевой слой для имени/иконки.

### `CompanionAgent` (abstract)

Общее:

- `Initialize(owner, definition)` — применяет параметры и телепортирует к
  владельцу;
- `Update()` — ищет владельца (`binder` → `NetworkManager.LocalClient.PlayerObject`),
  проверяет дистанцию телепорта, вызывает `Simulate(dt)`;
- `GetFollowPoint()` — точка сзади/сбоку от игрока;
- `Face()` — плавный поворот с выравниванием по нормали поверхности;
- `CurrentSpeed`, `Kind` — для визуала.

### `FlyingCompanionAgent`

Алгоритм кадра:

1. Желаемая скорость = `min(maxSpeed, sqrt(2·a·(dist - stop)) + 1.5)`.
2. `_velocity = MoveTowards(_velocity, desired, acceleration·dt)`.
3. Spherecast по направлению шага; при попадании — скольжение по нормали плюс
   горизонтальное отталкивание.
4. После шага — луч вниз; если ниже `ground + groundClearance`, поднять.
5. Поворот: yaw по скорости (или на игрока), крен `bank` от боковой скорости,
   тангаж `pitch` от продольной скорости; всё сглаживается.

### `GroundCompanionAgent`

Алгоритм кадра:

1. Плановое направление — горизонтально к точке следования; скорость с
   прибытием.
2. Луч вниз от `position + up·0.8` на `0.8 + 2.4` м.
3. Если земли нет — гравитация `-24 м/с²`, движение вниз до телепорта.
4. Если земля есть — скорость проецируется на плоскость уклона.
5. Уклон круче `maxSlopeAngle` — убирается составляющая «в гору».
6. Spherecast вперёд (радиус 0.45 м, центр 0.35 м) — скольжение по нормали.
7. Луч в точку после шага: подъём больше `stepHeight` — шаг отменяется;
   иначе корень ставится на `ground + groundOffset`.
8. Поворот с выравниванием `up` по нормали поверхности.

### `CompanionPhysics`

Общие `RaycastNonAlloc`-пробы. Отбрасывают:

- триггеры;
- `CharacterController` (игрок/NPC);
- коллайдеры под `ignoreRoot`;
- коллайдеры с `CompanionAgent` или `NetworkPlayer` в родителях.

Это важно, потому что компаньоны не имеют собственных коллайдеров и не должны
«находить» игрока как землю.

### `CompanionVisualMotion`

Процедурная анимация без Animator:

- винты (flying) — `Rotate` вокруг локального Y, скорость зависит от
  `CurrentSpeed`;
- колёса (ground) — угловая скорость `speed / radius`;
- парение корпуса (bob) — синус по локальной позиции `Bob`;
- «глаз» — `MaterialPropertyBlock` с пульсацией `_EmissionColor`.

Работает и на pickup-визуале: если рядом нет `CompanionAgent`, проигрывается
idle-анимация (медленные винты/пульс глаза).

---

## 2. Tuning

Все параметры вынесены в `CompanionItemData` и префаб агента. Менять лучше в
item-ассете — `Initialize` перезаписывает ими значения префаба.

| Параметр | Страж-1 | Ползун-2 |
|---|---:|---:|
| followDistance | 3.2 | 2.8 |
| sideOffset | +1.1 | −1.0 |
| stopDistance | 0.7 | 0.8 |
| maxSpeed | 8 | 7 |
| acceleration | 18 | 16 |
| heightOffset | 1.6 | — |
| groundClearance | 0.9 | — |
| teleportDistance | 45 | 45 |

---

## 3. Floating origin

Компаньон не регистрируется участником rebase: он локальный и не хранит
мировых координат в сейве. При сдвиге сцен игрок уезжает вместе с корнем, а
компаньон оказывается дальше `teleportDistance` и телепортируется к игроку
на следующем кадре. Для пилота это выглядит как «компаньон догнал», а не как
уехавший в пустоту объект.

---

## 4. Сетевая граница

Сейчас:

- сервер: предмет в `InventoryData`;
- клиент владельца: локальный `CompanionAgent`;
- другие клиенты: компаньона не видят.

Почему так:

- динамический `NetworkObject` требует записи в `NetworkPrefabsList`, который
  в проекте пока не назначен (известная проблема);
- компаньон не влияет на бой/лут, поэтому его можно безопасно оставить
  клиентским до отдельного тикета;
- контракт инвентаря уже сетевой, так что предмет можно передать другому
  игроку — у него компаньон появится локально.

