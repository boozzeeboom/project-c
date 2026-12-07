# Mining Parts — импорт и сборка префабов

## 1. Пайплайн

Blender-исходник (`PM_MINING_PARTS.blend`) → FBX (по одному на модуль) →
`Assets/_Project/Art/Models/MiningParts/` → editor-сборщик →
`Assets/_Project/Prefabs/Mining_parts/`.

Настройки `ModelImporter` (канон проекта, как у `FarmParts`):

```
globalScale = 1
useFileUnits = true, useFileScale = true
bakeAxisConversion = false
importAnimation = false, importCameras = false, importLights = false
meshCompression = Off, weldVertices = true
materialImportMode = ImportViaMaterialDescription
materialLocation = InPrefab
SearchAndRemapMaterials(BasedOnMaterialName, Everywhere)
```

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
  коллайдеры, двери, скрипты, вложенные префабы, этажи/ворота, AABB по эталону.
- `ProjectC/World/Mining Parts/3. Random Mining Site Generator` — генератор
  сайтов (`02_COLLIDERS_AND_GENERATOR.md`).

Сборщик идемпотентен: повторный запуск пересобирает префабы поверх старых.
Не запускайте его в Play Mode.

## 5. Слои и коллайдеры

- 8 `PRIMUM` — статика, полы, стены, вагонетка, кабина.
- 10 `PRIMUM_DOORS` — створки, пивоты, зоны взаимодействия.
- Коллайдеры: один `StaticCollider` с общим `MeshCollider` (`convex = false`)
  на неподвижную геометрию; отдельный `MeshCollider` на каждый подвижный пивот
  (створки/ворота/крышка), меш считается **в пространстве пивота**. Колёса и
  шкив — без коллайдеров. Зоны дверей — `BoxCollider.isTrigger = true`.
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
5. Compile: 0 errors.
