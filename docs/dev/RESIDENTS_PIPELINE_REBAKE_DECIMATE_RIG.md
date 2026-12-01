# Жители 05_Residents_EarlyOct: rebake → decimate → rig → NPC transfer

Тикет: T-CHAR-RES01. Разбор пайплайна, которым уже прошли `01_Characters`,
и прогон по нему жителей.

## Какими скриптами это делалось

| Стадия | Скрипт | Результат |
|---|---|---|
| 1. Перепечка UV/текстуры | `Tools/Blender/CharacterRebake/rebake_character_v1.py`, обёртки `rebake_residents_v1.ps1` / `run_residents_v1.bat` | `Assets/Generated_Models_Rebaked/<Набор>/<Имя>/<Имя>_Rebaked.fbx` + `_Rebaked_BaseColor.png` |
| 2. Децимация (Retopo NPC) | `Tools/Blender/CharacterRetopo/retopo_library.ps1` → `retopo_character.py`, обёртка `run_retopo_npc.bat` | `Assets/Generated_Models_Retopo_NPC/<Набор>/<Имя>/<Имя>_RetopoNPC.fbx` + `_RetopoNPC_BaseColor.png` |
| 3. Риг 40k | `Tools/Blender/CharacterRig/rig_character_v2.py` | `Assets/Generated_Models_Rigged/<Набор>/<Имя>/<Имя>_Rigged_Humanoid.fbx` |
| 4. Перенос рига на NPC | `Tools/Blender/CharacterRig/transfer_npc_rig.py` | `Assets/Generated_Models_Rigged_NPC/<Набор>/<Имя>/<Имя>_Rigged_NPC_Humanoid.fbx` |
| 5. Импорт в Unity | `Tools/Blender/CharacterRig/setup_humanoid_unity.py` (логика ModelImporter) | Humanoid + CreateFromThisModel, проверка `Avatar.isValid/isHuman` |

Параметры, с которыми делался каталог (из отчётов и обёрток):

- Rebake: `--res 2048 --supersample 2 --samples 4 --margin-px 8 --bleed-px 16 --pack-shape AABB`, UV — Minimum Stretch.
- Retopo NPC: `--method decimate --target-tris 12000 --planar 5 --keep-uv` (родной атлас, без второй перепечки).
- Риг: 50 деформирующих костей, имена `B-*`, строгий отбор пяти пальцев, перчаточный фолбэк на сросшихся кистях.
- Перенос: armature берётся 1-в-1 из 40k-рига, веса — барицентрика по ближайшему треугольнику 40k-меша (BVH), кисти переопределяются тем же `weight_hands`; отказ при `p95` несовмещения > 1 см.
- Нормализация: все персонажи каталога, включая детей, приводятся к `H_REF = 1.7837` м (рост задаётся в игре масштабом объекта).

## Состояние для 05_Residents_EarlyOct

- Стадия 1 **уже выполнена**: 11/11 `_Rebaked.fbx` в `Assets/Generated_Models_Rebaked/05_Residents_EarlyOct`,
  отчёты в `Tools/Blender/CharacterRebake/_reports/v1_residents/05_Residents_EarlyOct/`.
- Стадии 2–5 не выполнялись — этого набора нет ни в `Generated_Models_Retopo_NPC`, ни в `Generated_Models_Rigged*`.
- Источник — Tripo image-to-model, `face_limit 20000`; после rebake ~18.9k треугольников, поэтому децимация
  до 12k мягкая (для каталога 01_Characters источник был 0.6–0.9M).

## Прогон

```powershell
# 2. Децимация (параллельно 4)
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Blender/CharacterRetopo/retopo_library.ps1 `
  -SourceRoot "Assets\Generated_Models_Rebaked\05_Residents_EarlyOct" `
  -OutRoot    "Assets\Generated_Models_Retopo_NPC\05_Residents_EarlyOct" `
  -ReportRoot "Tools\Blender\CharacterRetopo\_reports\residents" `
  -TargetTris 12000 -MaxParallel 4 -Tag residents -Suffix _RetopoNPC

# 3-4. Риг + перенос
python Tools/Blender/CharacterRig/run_residents_pipeline.py
```

`run_residents_pipeline.py` — тонкая обёртка над `rig_character_v2.py` и `transfer_npc_rig.py`
(у жителей нет готового 40k-рига, поэтому он строится из `_Rebaked.fbx`, а затем переносится на `_RetopoNPC.fbx`).
Лог: `Tools/Blender/CharacterRig/_work/residents_pipeline/batch_log.json`.

## Приёмка

- Каждый `_Rigged_NPC_Humanoid.fbx`: 50 костей, 0 невзвешенных вершин, ≤4 влияния, сумма весов ≈ 1, `alignment.p95 < 0.01`.
- В Unity: Animation Type = Humanoid, Avatar Definition = Create From This Model, `isValid/isHuman = true`.
- Визуально: рендеры `_reports/residents_rig/<Имя>/` и `_reports/residents_npc_transfer/<Имя>/` (rest/posed, кисти).

## Результат прогона

- Децимация: **11/11**, 263 611 → 131 952 трис, максимум 12 000 (`Tools/Blender/CharacterRetopo/_retopo_residents_summary.csv`).
- Риг 40k: **11/11**, по 50 костей, 0 невзвешенных вершин, ≤4 влияния, суммы весов 0.9999999…1.0000002.
- Перенос на NPC: **11/11 OK**, совмещение `p95` 0,54–1,26 мм (гейт 10 мм), `max` ≤ 3,62 мм, 0 невзвешенных.
- Unity: 22/22 аватара (11 NPC + 11 промежуточных 40k) — Humanoid, `isHuman=true`, `isValid=true`,
  Scale Factor 1.00, `useFileScale=true`, материал подхватывает `<Имя>_Rigged_NPC_Humanoid_BaseColor`.
- Рост после импорта (localBounds, со снаряжением) 1,86–2,00 м, ребёнок 2,09 м — см. ниже.

### Особенности, которые надо учесть

- **Перчаточный режим у всех 11**: строгий детектор пальцев не нашёл пять раздельных цепочек
  (у Tripo-мешей пальцы часто срослись или слиты с ладонью), поэтому кисть целиком едет за
  `B-hand`/`B-forearm`. Это тот же компромисс, что у 48 из 106 моделей каталога (решение от 2026-11-12).
- **Все модели нормализованы к 1,7837 м**, включая `FarmerChildCloakScarf`; рост ребёнка задаётся
  масштабом объекта при постановке (≈0,62), как у детей каталога `01_Characters`.
- Два меша потребовали правок эвристик в `rig_character.py` (T-CHAR-RES01):
  `ElderlyMaleCityResident` — разреженный меш (9349 вершин) не набирал 20 вершин на срез в трассировке ног,
  теперь порог адаптивный (`len(co)//900`, 6…20); `MalePilotCharacter` — I-pose, руки у бедра, из-за чего
  «внешний кластер» сливался с силуэтом тела и линия руки уходила наружу — такие band'ы теперь пропускаются.
  Для плотных A-pose мешей каталога оба правила не меняют результат (порог остаётся 20, кластеры разделены).
