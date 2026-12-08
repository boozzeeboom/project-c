# T-COMP02 — Blender-пайплайн моделей

Модели сделаны процедурно в Blender 4.5 LTS и экспортированы в FBX.
Исходники пайплайна лежат в `docs/companions/blender/`:

| Файл | Назначение |
|---|---|
| `comp_lib.py` | материалы, примитивы, пивоты, хелперы |
| `comp_models_fly.py` | 10 летающих моделей |
| `comp_models_ground.py` | 10 наземных моделей |
| `comp_build.py` | сборка, экспорт FBX, контрольный лист, `.blend` |
| `companions_roster.blend` | сохранённая сцена всех 20 (7.8 МБ, бинарь) |

## Конвенции

- **Масштаб:** 1 unit = 1 m. После импорта в Unity размеры совпадают 1:1
  (проверено по bounds: «Сокол» ≈ 0.97×0.97×0.72 м, «Гусеница» ≈ 0.65×0.66×0.56 м).
- **Ориентация:** «перед» модели — Blender −Y; после FBX-конверсии это Unity +Z.
- **Origin:** летающие — центр корпуса; наземные — на земле (z = 0).
- **Пивоты:** пустые объекты с именами, которые разбирает
  `CompanionVisualMotion`:
  `BobRoot`, `Rotor_AZ_*`, `Orbit_AZ_*`, `Wheel_AX_*`, `Leg_AX_*`,
  `Wing_AY_*`, `Arm_AX_*`, `Tendril_AX_*`, `Antenna_AX_*`, `Jaw_AX`,
  `Tail_AY`, `Turret_AZ`, `Core_AX`, `Thruster_*` / `Vent_*` (якоря VFX).
  Суффикс `_AX/_AY/_AZ` задаёт локальную ось вращения; Blender может добавить
  хвост `.001`, парсер его допускает.
- **Материалы:** пять на модель с префиксами
  `M_Hull_*`, `M_Accent_*`, `M_Rubber_*`, `M_Glass_*`, `M_Eye_*`.
  Unity-сборщик маппит их по префиксу на пять общих материалов и красит
  через `CompanionPalette` (MaterialPropertyBlock).

## Полигонаж

Mid-poly, 1 744–5 788 треугольников на модель:

| Модель | Трис | Модель | Трис |
|---|---:|---|---:|
| Сокол | 5 524 | Гусеница | 1 896 |
| Оса | 3 502 | Ровер | 2 020 |
| Кольцо | 3 516 | Гекса | 3 840 |
| Фонарь | 2 816 | Пёс | 4 032 |
| Скат | 3 184 | Змей | 3 256 |
| Око | 2 184 | Танк | 2 604 |
| Блюдце | 3 296 | Шар | 2 224 |
| Медуза | 2 192 | Скид | 2 656 |
| Кайт | 1 744 | Многоножка | 5 788 |
| Жук | 5 236 | Погрузчик | 2 276 |

## Экспорт / импорт

Blender:
`bpy.ops.export_scene.fbx(..., use_selection=True, apply_scale_options='FBX_SCALE_ALL', global_scale=1.0, use_mesh_modifiers=True)`.

Unity (`CompanionRosterBuilder.ConfigureModel`):
`globalScale = 1`, анимации/камеры/свет выключены, mesh compression Off,
`materialImportMode = ImportStandard`, `materialLocation = InPrefab`,
нормали Import, тангенты CalculateMikk.

**Осевая поправка (важно):** при `bakeAxisConversion = 0` Unity кладёт
конверсию Z-up → Y-up на корень FBX — `localRotation = 270°` по X. Сборщик
обязан переносить этот поворот на корень `Visual_*` как есть: если затереть
его в `identity`, модель ложится набок и едет боком. То же правило — для
визуалов, которые инстанцируются из `visualPrefab` вне сборщика (пикапы).
Проверка — `ProjectC → Companions → Roster → 2. Validate Roster`, починка
готовых префабов — `… → 4. Repair Visual Orientation`.

## Как пересобрать

1. Открыть/поднять Blender-ноду Aura, загрузить файлы из `docs/companions/blender/`.
2. Запустить `comp_build.py` с `OUT_DIR`/`HERE` = папка скриптов.
3. Забрать `fbx/*.fbx` и положить в `Assets/_Project/Art/Companions/Models/`.
4. В Unity: `ProjectC → Companions → Roster → 1. Build 20 Companions`.
5. `2. Validate Roster` → `3. Run Roster Self-Test` (edit-mode, без Play).

Префабы, предметы и пикапы в git не хранятся (`*.prefab`,
`Resources/Items/`, `Assets/_Project/Art/*` в `.gitignore`) — их
пересобирает сборщик. Скрипты пайплайна и `.blend` остаются источником.

