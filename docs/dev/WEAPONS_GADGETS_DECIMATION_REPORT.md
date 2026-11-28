# Оружие и гаджеты 03_Weapons / 04_Gadgets: decimate + rebake — прогон T-WPN03a

> **Дата:** 2026-11-27 · **Тикет:** T-WPN03a
> **Статус:** прогон выполнен, decimated-арт лежит в `Assets/Generated_Models_Rebaked_Decimated`; в Unity не импортировался и в игре не проверялся.
> Продолжение броневого прогона `docs/dev/ARMOR_DECIMATION_REPORT.md` (T-ARM03a) тем же инструментом.

## 1. Что прогнано

| Категория | Модели | Источник |
|---|---:|---|
| 03_Weapons | 37 | `Assets/Generated_Models_Rebaked/03_Weapons/<MODEL>/<MODEL>_Rebaked.fbx` |
| 04_Gadgets | 16 | `Assets/Generated_Models_Rebaked/04_Gadgets/<MODEL>/<MODEL>_Rebaked.fbx` |
| **Всего** | **53** | — |

`05_Residents_EarlyOct` (11), `01_Characters` (106) и `02_Armor` (93, уже сделан) в этот прогон не входят.

Инструмент — тот же `Tools/Blender/CharacterRetopo/retopo_character.py`, без изменений:

```
blender -b --factory-startup --python-exit-code 1 -P Tools\Blender\CharacterRetopo\retopo_character.py -- \
  --input "<REBAKED_FBX>" --out-dir "<OUT_DIR>" --out-name "<MODEL>_Dec" \
  --method decimate --target-tris <N> --planar 2 --res 2048 --samples 8 \
  --margin-px 4 --bleed-px 16 --report "<REPORT_JSON>" --no-render
```

Blender: `Blender 5.3.0`, `W:\SteamLibrary\steamapps\common\Blender\blender.exe`. Запуск последовательный, один процесс на модель.

## 2. Бюджеты

Готового бюджета для оружия/гаджетов в проекте не было — числа ниже заданы этим прогоном по тому же принципу, что и броня
(`target = clamp(бюджет, 400, floor(src_tris * 0.55))`), с оглядкой на силуэт: клинки, тетивы и мелкие накладки не должны рассыпаться.

| Класс | Бюджет | Модели |
|---|---:|---:|
| Мечи/топоры (SWORD, AXE) | 1600 | 8 |
| Двуручные (GSWORD) | 2200 | 4 |
| Луки (BOW) | 1800 | 4 |
| Арбалеты (XBOW, целые) | 2200 | 3 |
| Арбалет: ложе (XBOW_STOCK) | 1000 | 1 |
| Арбалет: дуга (XBOW_PROD) | 700 | 1 |
| Рапиры (RAPIER) | 1100 | 4 |
| Пистолеты (PISTOL) | 1100 | 4 |
| Ножи (KNIFE) | 900 | 4 |
| Трости (CANE) | 900 | 4 |
| Крупные гаджеты (GRAVSLED, LANDPAD) | 1800 | 2 |
| Средние гаджеты (GRAVHOOK, HEATER, MAGPACK, WINCH) | 1500 | 4 |
| Мелкие гаджеты (приборы, ключи, токены) | 1000 | 10 |

Точечно повышены после первого прохода: `CL_F_WPN_BOW_02_COMPOSITE` 1800 → 2250 (ушёл `degenerate_uv_tris=1`),
`CL_F_WPN_CANE_04_AGRAV` 900 → 1300 (Collapse не доходил до 900, останавливался на 1067).

## 3. Итог

| Показатель | Значение |
|---|---:|
| Моделей | 53 |
| JSON-отчётов создано | 53 |
| Прошли все проверки | 33 |
| С замечаниями | 20 |
| Tris до (Rebaked) | 403 488 |
| Tris после (Decimated) | 73 470 |
| Фактический срез | 81.8 % |
| Попали в target*1.02 | 53/53 |

## 4. По категориям и классам

| Класс | n | budget | src total | out total | avg out | max out | в target*1.02 | срез |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Gadget | 16 | 1000/1500/1800 | 121 413 | 19 583 | 1 224 | 1 800 | 16/16 | 83.9 % |
| XBOW | 5 | 700/1000/2200 | 39 040 | 8 289 | 1 658 | 2 198 | 5/5 | 78.8 % |
| RAPIER | 4 | 1100 | 30 990 | 4 395 | 1 099 | 1 099 | 4/4 | 85.8 % |
| SWORD | 4 | 1600 | 30 929 | 6 390 | 1 598 | 1 600 | 4/4 | 79.3 % |
| BOW | 4 | 1800/2250 | 30 850 | 7 642 | 1 910 | 2 249 | 4/4 | 75.2 % |
| KNIFE | 4 | 900 | 30 564 | 3 594 | 898 | 899 | 4/4 | 88.2 % |
| CANE | 4 | 900/1300 | 30 438 | 3 993 | 998 | 1 295 | 4/4 | 86.9 % |
| AXE | 4 | 1600 | 29 857 | 6 392 | 1 598 | 1 600 | 4/4 | 78.6 % |
| GSWORD | 4 | 2200 | 29 744 | 8 794 | 2 198 | 2 200 | 4/4 | 70.4 % |
| PISTOL | 4 | 1100 | 29 663 | 4 398 | 1 100 | 1 100 | 4/4 | 85.2 % |
| **Всего** | **53** | — | **403 488** | **73 470** | — | — | **53/53** | **81.8 %** |

## 5. Модели с замечаниями

Всего 20 из 53; ни одна не вышла за `target*1.02`.

| Модель | Класс | src | target | out | Замечание |
|---|---|---:|---:|---:|---|
| CL_F_WPN_AXE_03_BRONZE | AXE | 7 626 | 1600 | 1 598 | roundtrip.ok=false (в FBX 1580 tris против 1598, потеря 18) |
| CL_F_WPN_BOW_03_BRONZE | BOW | 7 452 | 1800 | 1 798 | roundtrip.ok=false (в FBX 1792 tris против 1798, потеря 6) |
| CL_F_WPN_BOW_04_AGRAV | BOW | 8 047 | 1800 | 1 798 | degenerate_uv_tris=3 (микро-слайверы); roundtrip.ok=false (в FBX 1786 tris против 1798, потеря 12) |
| CL_F_WPN_CANE_02_COMPOSITE | CANE | 7 835 | 900 | 900 | roundtrip.ok=false (в FBX 897 tris против 900, потеря 3) |
| CL_F_WPN_CANE_04_AGRAV | CANE | 7 863 | 1300 | 1 295 | roundtrip.ok=false (в FBX 1290 tris против 1295, потеря 5) |
| CL_F_WPN_KNIFE_04_AGRAV | KNIFE | 7 534 | 900 | 899 | roundtrip.ok=false (в FBX 890 tris против 899, потеря 9) |
| CL_F_WPN_PISTOL_02_COMPOSITE | PISTOL | 7 643 | 1100 | 1 099 | roundtrip.ok=false (в FBX 1092 tris против 1099, потеря 7) |
| CL_F_WPN_PISTOL_03_BRONZE | PISTOL | 7 559 | 1100 | 1 099 | roundtrip.ok=false (в FBX 1096 tris против 1099, потеря 3) |
| CL_F_WPN_PISTOL_04_AGRAV | PISTOL | 7 452 | 1100 | 1 100 | roundtrip.ok=false (в FBX 1097 tris против 1100, потеря 3) |
| CL_F_WPN_RAPIER_01_STEEL | RAPIER | 8 012 | 1100 | 1 099 | degenerate_uv_tris=4 (микро-слайверы) |
| CL_F_WPN_RAPIER_04_AGRAV | RAPIER | 7 755 | 1100 | 1 099 | roundtrip.ok=false (в FBX 1091 tris против 1099, потеря 8) |
| CL_F_WPN_SWORD_04_AGRAV | SWORD | 8 070 | 1600 | 1 598 | degenerate_uv_tris=10 (микро-слайверы); roundtrip.ok=false (в FBX 1594 tris против 1598, потеря 4) |
| CL_F_WPN_XBOW_01_STEEL_2VIEW | XBOW | 7 674 | 2200 | 2 197 | roundtrip.ok=false (в FBX 2186 tris против 2197, потеря 11) |
| CL_F_WPN_XBOW_01_STEEL_SIDE | XBOW | 7 710 | 2200 | 2 198 | roundtrip.ok=false (в FBX 2195 tris против 2198, потеря 3) |
| CL_F_WPN_XBOW_PROD_01_STEEL | XBOW | 7 782 | 700 | 698 | roundtrip.ok=false (в FBX 691 tris против 698, потеря 7) |
| CL_F_WPN_XBOW_STOCK_01_STEEL | XBOW | 7 997 | 1000 | 1 000 | roundtrip.ok=false (в FBX 984 tris против 1000, потеря 16) |
| CL_F_GADGET_LEAKLISTENER_01_v2 | Gadget | 7 572 | 1000 | 998 | roundtrip.ok=false (в FBX 993 tris против 998, потеря 5) |
| CL_F_GADGET_MAGPACK_01 | Gadget | 7 516 | 1500 | 1 499 | roundtrip.ok=false (в FBX 1494 tris против 1499, потеря 5) |
| CL_F_GADGET_MESCOLLECTOR_01 | Gadget | 7 732 | 1000 | 1 000 | roundtrip.ok=false (в FBX 997 tris против 1000, потеря 3) |
| CL_F_GADGET_WINCH_01 | Gadget | 7 746 | 1500 | 1 500 | roundtrip.ok=false (в FBX 1483 tris против 1500, потеря 17) |

### 5.1. `roundtrip.ok` — потеря tris при записи FBX

Проверка требует, чтобы после записи FBX и повторного импорта число треугольников отличалось от собранного меша не больше чем на `max(2, 0.1%)`.
На части моделей Blender 5.3 при экспорте отбрасывает треугольники нулевой площади, которые оставляет Collapse Decimate:
меш до экспорта полный, в FBX приходит на 1–18 tris меньше. Это та же особенность движка, что и в броневом прогоне
(T-ARM03a) и воспроизводится отдельным экспортом без bake. Итоговый FBX при этом **ниже** бюджета, `uv.flips = 0`,
UV-слой и текстура в roundtrip на месте. Для игры это не потеря: отброшенные треугольники имеют нулевую площадь.

### 5.2. `degenerate_uv_tris` — вырожденные UV-треугольники

Четыре модели: `CL_F_WPN_SWORD_04_AGRAV` (10), `CL_F_WPN_RAPIER_01_STEEL` (4), `CL_F_WPN_BOW_04_AGRAV` (3).
Проба этих FBX в Blender показала, что вырожденные UV-треугольники — микро-слайверы: их площадь в 3D ≤ 1e-9 от площади модели,
суммарная доля 0.0 %, у RAPIER_01 и BOW_04 все они вообще нулевой площади в 3D (не рисуются). У SWORD_04 восемь слайверов имеют
ненулевую, но микроскопическую площадь — визуально не различимы. Подъём бюджета на этих моделях не помог (а на SWORD_04/BOW_04 добавил `uv.flips`),
поэтому бюджеты оставлены базовыми. Лечение — отдельный проход `dissolve_degenerate` в скрипте, он в этом прогоне не менялся.

## 6. Где что лежит

- Арт: `Assets/Generated_Models_Rebaked_Decimated/<03_Weapons|04_Gadgets>/<MODEL>/<MODEL>_Dec.fbx` + `<MODEL>_Dec_BaseColor.png` (2048).
- JSON на модель: `Tools/Blender/CharacterRetopo/_reports/items_decimate/<MODEL>_decimate.json` (53).
- CSV: `Tools/Blender/CharacterRetopo/_reports/items_decimate/_weapons_gadgets_decimate_summary.csv`.
- Контрольные рендеры: `Tools/Blender/CharacterRetopo/_reports/items_decimate/renders/` — 7 моделей, по 6 кадров (`A_high_*` до, `B_low_*` после; front / side / threeq):
  `CL_F_GADGET_GRAVSLED_01`, `CL_F_GADGET_WINCH_01`, `CL_F_WPN_AXE_01_STEEL`, `CL_F_WPN_BOW_01_STEEL`, `CL_F_WPN_PISTOL_01_STEEL`, `CL_F_WPN_SWORD_01_STEEL`, `CL_F_WPN_XBOW_01_STEEL`.

## 7. Что не проверялось

- Импорт в Unity (масштаб, материалы, слоты), сборка pickable-предметов, визуал в игре, анимации — следующий этап, проверяет пользователь.
- Визуальная приёмка рендеров глазами (клинки, тетивы, заклёпки, швы) — пользовательская.
- `Assets/Generated_Models` и `Assets/Generated_Models_Rebaked` не изменялись; decimation только в Blender.
