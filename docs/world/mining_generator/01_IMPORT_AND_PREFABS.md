# Mining Parts — импорт и сборка префабов

## 1. Пайплайн

Blender-исходник (`PM_MINING_PARTS.blend`) → FBX (по одному на модуль) →
`Assets/_Project/Art/Models/MiningParts/` → editor-сборщик →
`Assets/_Project/Prefabs/Mining_parts/`.

Настройки `ModelImporter` (канон Mining_parts — масштаб ×1.07):

```
globalScale = 1.07        # MiningPartsPrefabBuilder.ModelScale
useFileUnits = true, useFileScale = true
bakeAxisConversion = false
importAnimation = false, importCameras = false, importLights = false
meshCompression = Off, weldVertices = true
materialImportMode = ImportViaMaterialDescription
materialLocation = InPrefab
SearchAndRemapMaterials(BasedOnMaterialName, Everywhere)
```

**Почему 1.07, а не 1:1.** Исходные FBX-модели Mining_parts были выгружены в
масштабе 1:1 и оказались маловаты для персонажа: проёмы, площадка и кабина лифта
были впритык (CharacterController игрока — радиус 0.30, высота 1.80, `stepOffset`
0.30; визуальная модель героя — 1.96 м). `ModelScale = 1.07` применяется на
импорте (`importer.globalScale`), поэтому префабы, коллайдеры и эталоны
габаритов (`ExpectedBounds`, `ScaledBounds`) автоматически получают ×1.07.
Шаг шахты и тоннельных сегментов = `4 × 1.07 = 4.28 м`.

### Калибровка осей (важно)

При таком импорте координаты Blender отображаются в Unity как:

```
Unity = (-bx, bz, -by)
```

То есть **X зеркалится**. Все модели набора уже скомпенсированы: в Blender
геометрия зеркалится по X и разворачиваются нормали, поэтому в Unity пивоты и
положения совпадают с авторскими координатами префаба (`+X` — вперёд по
тоннелю, `+Y` — вверх, `+Z` — сторона площадки лифта).

Если добавляете новый модуль, проще всего строить его в Blender в координатах
`(x, -z, y)` и затем зеркалить X (`v.co.x = -v.co.x`, `location.x = -location.x`,
reverse faces), либо сразу строить с `bx = -x, by = -z, bz = y`.

## 2. Материалы

В FBX лежат имена материалов; сборщик заменяет их на процедурные материалы
проекта:

| Имя в FBX | Ассет |
|---|---|
| `M_PC_Steel_v2` | `Materials/Steel/M_PC_Steel_v2.mat` |
| `M_PC_Steel_v2_Dark` | `Materials/Steel/M_PC_Steel_v2_Dark.mat` |
| `M_PC_Steel_v2_Safety` | `Materials/Steel/M_PC_Steel_v2_Safety.mat` |
| `M_PC_IronRust` | `Materials/Iron/M_PC_IronRust.mat` |
| `M_PC_Plate` | `Materials/Plate/M_PC_Plate.mat` |
| `M_PC_Wood_Dark` / `M_PC_Wood_Ochre` | `Materials/Wood/…` |
| `M_PC_Lantern` | `Materials/Lantern/M_PC_Lantern.mat` |
| `M_PC_Glass_Green` | `Materials/Glass/EMPTY_COLOR/M_PC_Glass_Green.mat` |
| `M_PC_Concrete` | `Materials/Concrete/M_PC_Concrete.mat` |
| `M_PC_Terrain` | `Materials/Terrain/M_PC_Terrain.mat` |
| `M_PC_Plastic_Rubber` | `Materials/Plastic/M_PC_Plastic_Rubber.mat` |

Не добавляйте новые материалы в FBX без строки в `BuildMaterialMap()` —
сборщик сообщит «нет маппинга».

## 3. Подвижные части и имена узлов

Сборщик находит узлы по префиксу:

| Имя в модели | Что делает сборщик |
|---|---|
| `DoorLeaf*` | пивот на позиции объекта → `DoorController.HingedSingle` |
| `GateLeaf_L*`, `GateLeaf_R*` | два пивота → `DoorController.SlidingDouble` |
| `Lid*` | пивот на задней верхней кромке → распашная крышка (`Top`) |
| `Wheel_FL/FR/BL/BR` | пивот на оси колеса → массив `MiningCartMover.wheelPivots` |
| `HeadSheave` | пивот на оси шкива → `MiningSheaveSpin` |

Origin подвижной части должен стоять **на оси вращения** (петля/ось колеса).
Для створок ворот origin — центр панели (сдвиг вдоль X).

## 4. Сборщик

Меню:

- `ProjectC/World/Mining Parts/0. Configure Import Only` — только настройки
  импорта FBX (может вызвать переимпорт/domain reload).
- `ProjectC/World/Mining Parts/1. Import FBX + Build Prefabs` — полный цикл.
- `ProjectC/World/Mining Parts/2. Validate Prefabs` — рендереры, материалы,
  коллайдеры (`MiningPartsColliderValidator`), двери, скрипты, вложенные префабы,
  этажи/ворота, AABB по эталону.
- `ProjectC/World/Mining Parts/3. Random Mining Site Generator` — генератор
  сайтов (`02_COLLIDERS_AND_GENERATOR.md`).
- `ProjectC/World/Mining Parts/3a. Generate Site With Random Seed` — один клик
  со случайным сидом.
- `ProjectC/World/Mining Parts/3b. Regenerate Existing Sites` — пересобрать все
  `MINE_SITE_<seed>` в `Generated/` с текущими настройками.
- `ProjectC/World/Mining Parts/4. Validate Generated Sites` — проверка
  сохранённых сайтов, включая проходимость и пересечения.

Помимо 15 базовых частей сборщик собирает:

- `PM_MINE_GROTTO_ROOM` — закрытая комната-грот: `Shell` (пол, потолок, 5 стен с
  проёмом 2.35 × 2.78 на `-Z`, стальная обвязка проёма, 4 ребра, 3 потолочные
  балки, `PortalPad`), `Props` (5 вложенных префабов: сундук, 2 ящика, 2 бочки),
  `Lights` (2 тёплых точечных светильника: цвет `(1, 0.80, 0.58)`, интенсивность
  2.6, range `12 × 1.07`, тени выключены), `PortalAnchor` (`MinePortalAnchor`,
  `_side = Surface`, пустые `_pairId`/`_anchorId`, scale 1). Статическая геометрия
  и `PortalPad` входят в общий `StaticCollider`; вложенные пропсы сохраняют свои
  коллайдеры.
- `PM_MINE_SHAFT`, `PM_MINE_SHAFT_2F…6F` — этажные варианты с шагом 4.28 м;
  `PM_MINE_RAIL_RUN_12M`, `PM_MINE_TUNNEL_RUN_12M` — прогоны для проверки.

Сборщик идемпотентен: повторный запуск пересобирает префабы поверх старых.
Не запускайте его в Play Mode.

## 5. Слои и коллайдеры

- 8 `PRIMUM` — статика, полы, стены, вагонетка, кабина.
- 10 `PRIMUM_DOORS` — створки, пивоты, зоны взаимодействия.
- Коллайдеры: один `StaticCollider` с общим `MeshCollider` (`convex = false`)
  на неподвижную геометрию; отдельный `MeshCollider` на каждый подвижный пивот
  (створки/ворота/крышка), меш считается **в пространстве пивота**. Колёса и
  шкив — без коллайдеров. Зоны дверей — `BoxCollider.isTrigger = true`.
- У `PM_MINE_SHAFT_SEGMENT_4M` из общего `StaticCollider` вырезается центральная
  часть торцевой коробки проёма (`ShaftDoorwayColliderCarve`, T-MINE-GEN02a):
  порог и перекладина больше не блокируют `CharacterController`; боковые стойки,
  верхний пояс и визуальные меши остаются на месте.
- `MiningPartsColliderValidator.ValidateColliderSetup` проверяет: слой 8/10 у
  каждого коллайдера; trigger только `BoxCollider` на слое 10; непустой
  `MeshCollider` с ненулевым габаритом и ≤255 вершинами для convex; наличие
  non-convex `StaticCollider` на слое 8 и совпадение его AABB со статической
  геометрией (допуск 0.30 м); у подвижных пивотов `MeshCollider` на слое 10
  совпадает с геометрией створки (допуск 0.25 м); у декоративных колёс/шкива
  коллайдера нет; у `DoorController` есть trigger-зона на слое 10; все
  `Rigidbody` — kinematic без гравитации.
- Меши-коллайдеры сохраняются в `Assets/_Project/Generated/MiningParts/`.
- `Rigidbody` (kinematic, gravity off) есть у вагонетки и кабины лифта — без него
  `NetworkPlayer` не переносит игрока (moving-platform carry требует RB).
- Сборщик сверяет AABB каждой части с эталоном `ExpectedBounds`: если модель
  уехала от пивота (так был пойман сдвиг дома на +9 м) — это ошибка, а не норма.
  Осознанная правка габаритов — обновите эталон.

## 6. Проверка после правки модели

1. Переэкспортировать FBX в `Art/Models/MiningParts`.
2. `0. Configure Import Only` (дождаться окончания импорта).
3. `1. Import FBX + Build Prefabs`.
4. `2. Validate Prefabs` — все `[ok]`, двери без `[warn]`.
5. `3b. Regenerate Existing Sites` и `4. Validate Generated Sites` — 4/4 `[ok]`.
6. Compile: 0 errors.
7. Play Mode не запускается агентом — ручная проверка за пользователем
   (`03_DEEP_SHAFT_GROTTO.md`).
