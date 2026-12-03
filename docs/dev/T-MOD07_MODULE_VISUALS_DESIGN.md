# T-MOD07 — Low-poly визуалы модулей корабля

**Дата:** 2026-12-03  
**Скоуп:** все 49 `ShipModule` из `Assets/_Project/Data/Modules`.  
**Статус:** модели сгенерированы, импортированы, префабы собраны, материалы `M_PC_*` назначены, `visualPrefab` привязаны. Play Mode не запускался (правило проекта).

## 1. Генерация в Blender

- Скрипт: `Tools/Blender/ShipModules/build_ship_modules.py` (Blender MCP, Blender 5.x).
- На модуль — один mesh-объект; части склеены по материалам, поэтому в меше ровно один сабмеш на используемый материал.
- Плоское затенение (`use_smooth = False`), нормали пересчитаны, 1 Blender unit = 1 м.
- Оригин — поверхность крепления: днищевые модули строятся в `−Z`, крышевые (`COMM`, `ALT_UPPER`) — в `+Z`.
- Экспорт FBX: `apply_unit_scale=True`, `apply_scale_options='FBX_SCALE_NONE'`, `bake_space_transform=False`, `axis_forward='-Z'`, `axis_up='Y'`.

Семейства и число модулей: `lift` 4, `pitch` 4, `yaw` 4, `roll` 4, `thrust` 4, `cargo` 4, `comm` 4, `alt_lower` 4, `alt_upper` 4, `meziy` 6, `spec_*` 3, `engine` 4.

## 2. Калибровка осей и масштаба в Unity

Проверено тестовым FBX с тремя маркерами по осям. Рабочие настройки `ModelImporter`:

| Параметр | Значение |
|---|---|
| `globalScale` | `1` |
| `useFileScale` | `true` |
| `bakeAxisConversion` | `false` |
| `meshCompression` | `Off` |
| `isReadable` | `false` |
| `indexFormat` | `UInt16` |
| `materialImportMode` | `ImportViaMaterialDescription` |
| `materialLocation` | `InPrefab` |

Итоговое соответствие Blender → Unity:

- `+X → −X` (право/лево; модули симметричны, для деталей допустимо);
- `+Y → −Z`, то есть `−Y → +Z` — перед модели смотрит вперёд корабля;
- `+Z → +Y` — вверх;
- выхлоп двигателя (`+Y` в Blender) направлен назад (`−Z` в Unity).

1 Blender-метр = 1 Unity-метр. На дочернем объекте модели остаются импортные `localRotation = −90° X` и `localScale = 100`; корень префаба чистый (`identity`), поэтому авто-масштаб слота применяется к нему без искажений.

## 3. Материалы

- Используются только существующие процедурные материалы палитры: `M_PC_Steel_v2*`, `M_PC_Bronze*`, `M_PC_Lantern*`, `M_PC_Glass_Green`, `M_PC_Plastic_*`.
- После импорта вызывается `SearchAndRemapMaterials(BasedOnMaterialName, Everywhere)`: каждый сабмеш получает ссылку на ассет палитры, встроенные материалы FBX не создаются.
- Порядок сабмешей в FBX не совпадает с канонической палитрой, поэтому материалы назначаются не по индексу, а по имени через ремап.

## 4. Префабы и привязка

- Путь: `Assets/_Project/Prefabs/Ships/Modules/<MODULE_ID>.prefab`.
- Структура: корень `MODULE_*` (identity) → `MODULE_*_Model` (импортный инстанс FBX).
- Коллайдеры, `Rigidbody` и `Animator` из модели удаляются; физика визуала управляется `ShipModule.colliderMode` в рантайме.
- `ShipModule.visualPrefab` назначен всем 49 ассетам; `attachPositionOffset = 0`, `attachRotationOffset = 0`, `attachScale = 1`, `attachSocketPath = ""`, `normalizeToHullScale = true`.
- `preferredMountZone`: `FrontRoof` для `COMM_RANGE`/`ALT_UPPER`, `Stern` для `ENGINE`, `BottomHull` для остальных.

## 5. Посадка на HULL

`ShipHullVisualScanner.ComputeAutoSurfacePointMeters` переведён на конвенцию «оригин на поверхности»:

- днище: `y = bottomY + max(0.02, visualScale * 0.03)`;
- крыша: `y = topY − max(0.02, visualScale * 0.03)`;
- отладочная капсула сдвинута соответственно: верх капсулы на днище — в оригине, низ вертикальной антенны — в оригине.

Слоты всех 20 кораблей пере-спекены меню `ProjectC/Ships/Module Visuals (L1)/2. Apply …`.

## 6. Повторный прогон

1. `ProjectC/Ships/Module Visuals (L1)/3. Import Low-Poly Module FBX & Assign To ShipModule Assets` — импорт FBX, префабы, материалы, привязка.
2. `ProjectC/Ships/Module Visuals (L1)/1. Dry-Run Scan All Ships & Verify Capsule Fit` — проверка без записи.
3. `ProjectC/Ships/Module Visuals (L1)/2. Apply Auto-Hull Layout & Capsule Fallback To All Ships` — запись слотов.

Отчёты: `docs/Ships/customisation/04_MODULE_LOWPOLY_REPORT.md`, `docs/Ships/customisation/03_HULL_AUTO_VISUAL_REPORT.md`.

## 7. Результат проверки

- Модулей: **49/49**.
- Назначено `visualPrefab`: **49/49**.
- Проблем импорта/материалов/ориентации: **0**.
- Треугольников на модуль: 120–840 (низкополигонально), все сабмеши — материалы палитры `M_PC_*`.
- Консоль компиляции: без ошибок.
- Play Mode: **не запускался** — визуальная проверка в игре за пользователем.
