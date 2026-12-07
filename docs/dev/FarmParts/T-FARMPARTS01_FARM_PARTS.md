# T-FARMPARTS01 — Farm_parts: модульный набор фермы

## Задача

Собрать ряд визуалов/моделей для фермерских площадок, импортировать их по канону
проекта и собрать префабы с процедурными материалами и дверями.

Префабы: `Assets/_Project/Prefabs/Farm_parts/`
Модели: `Assets/_Project/Art/Models/FarmParts/`
Материалы-варианты: `Assets/_Project/Materials/FarmParts/`
Blender-исходник и генератор: `docs/dev/FarmParts/build_farm_parts.py`, `farm_parts_kit.blend`

## Состав

| Префаб | Что это | Двери |
|---|---|---|
| `PM_FRM_PT_HOUSE_CNT_1F` | контейнерный дом 1 этаж, проход внутрь | HingedSingle |
| `PM_FRM_PT_HOUSE_CNT_2F` | два контейнера, наружная лестница, проходы на 1 и 2 этаж | 2 × HingedSingle |
| `PM_FRM_PT_PLATFORM` | круглая площадка ⌀18 м, ветрозащитный забор на 160°, ограждения и проёмы под мостики | — |
| `PM_FRM_PT_PLATFORM_RECT_12X8` | прямоугольная площадка 12×8 м, забор на задней стороне + боковые возвраты, ограждения с тремя проёмами | — |
| `PM_FRM_PT_PLATFORM_RECT_18X12` | прямоугольная площадка 18×12 м, тот же узел | — |
| `PM_FRM_PT_PLATFORM_RECT_24X16` | прямоугольная площадка 24×16 м, тот же узел | — |
| `PM_FRM_PT_PLATFORM_SUPPORT` | сварная опора 12 м под площадку | — |
| `PM_FRM_PT_DOCKING_PAD` | стыковочная площадка 18×12 м с разметкой, гантри и кнехтами | — |
| `PM_FRM_PT_WAREHOUSE_2F` | склад 20×12 м, ангарные ворота 8×5.2, мезонин и лестница | SlidingDouble + HingedSingle |
| `PM_FRM_PT_PRODUCTION` | производственный корпус 18×13 м, пилообразная кровля, трубы и кран-балка | SlidingSingle + HingedSingle |
| `PM_FRM_PT_BRIDGE_6M`, `PM_FRM_PT_BRIDGE_12M` | мостики 6/12 м, ферма и перила | — |
| `PM_FRM_PT_STAIRS_35` | лестница 3.5 м с площадкой | — |
| `PM_FRM_PROP_CRATE_L/S`, `_BARREL`, `_CONTAINER_S`, `_PALLET` | ящики, бочка, малый контейнер, паллета с грузом | — |

## Оси и посадка

- Blender: `+Z` вверх, фасад — `-Y`; origin — низ по центру.
- Экспорт: `axis_forward='-Z'`, `axis_up='Y'`, `FBX_SCALE_NONE`, `global_scale=1`,
  `apply_unit_scale=False`, `object_types={'MESH','EMPTY'}`.
- В Unity приходит поворот X≈270° и масштаб ×100 — нормально, компенсируется `useFileScale`.
- Важно: при этом каноне **Blender +X → Unity −X** (зеркало по X). Фасад остаётся `+Z`.
  Поэтому левые/правые элементы (створки, петли, посадочные зоны дверей) в префабах
  разложены уже по Unity-координатам; в скрипте сборки это учтено.

## Импорт и материалы

- `ModelImporter`: `globalScale=1`, `useFileUnits/useFileScale=true`,
  `bakeAxisConversion=false`, без анимации/камер/света/блендшейпов,
  `meshCompression=Off`, `addCollider=false`.
- Импорт материалов по имени + `SearchAndRemapMaterials(Everywhere)`.
- Используются процедурные материалы проекта: `M_PC_Steel_v2`, `_Dark`, `_Safety`,
  `M_PC_IronRust`, `M_PC_Plate`, `M_PC_Wood_Dark/Ochre`, `M_PC_Lantern`,
  `M_PC_Lantern_Green`, `M_PC_Glass_Green`, `M_PC_Plastic_Rubber`, `M_PC_Concrete`.
- Варианты контейнерной краски: `M_FRMPT_Steel_Teal`, `M_FRMPT_Steel_Ochre`
  (на базе `M_PC_Steel_v2`, меняются `_Steel_Color`, `_Worn_Color`, `_Rust_Amount`).

## Двери и коллайдеры

- На каждую дверь — дочерний `DoorZone` (слой 10, `BoxCollider isTrigger`) с `DoorController`.
- Петли/створки — отдельные Transform-пивоты под корнем префаба; створки сохраняют
  локальный масштаб/поворот FBX и репарентятся с сохранением world-позы.
- `HingedSingle`: открытие наружу (`openAngle 95`, `hingeSide Right` из-за зеркала по X).
- `SlidingDouble`: ангар, створки 4 м, `AutoBySize` (разъезд на свою ширину).
- `SlidingSingle`: производственный проём 6 м, сдвиг вправо, `AutoBySize`.
- Все меши получают `MeshCollider` (non-convex), слой 8 (`PRIMUM`); двери — слой 10.
- Статические флаги не ставятся (Floating Origin).

## Проверка

Меню: `ProjectC/World/Farm Parts/1. Import FBX + Build Prefabs`,
`ProjectC/World/Farm Parts/2. Validate Prefabs`.

Валидатор проверяет рендереры, пустые слоты материалов, MeshCollider и
`DoorController.GetSetupIssues` у каждой двери. На момент сборки: 18/18 префабов,
0 ошибок; у дверей ошибок конфигурации нет.

Ручная проверка (пользователь): поставить префабы на площадку, пройти внутрь домов,
открыть двери E, проверить проезд/проход по мостикам и лестнице, посмотреть
стыковочную площадку и забор против ветра.

## Ассеты

- 18 FBX + `.meta` в `Assets/_Project/Art/Models/FarmParts/`
- 2 `.mat` в `Assets/_Project/Materials/FarmParts/`
- 18 `.prefab` в `Assets/_Project/Prefabs/Farm_parts/`
