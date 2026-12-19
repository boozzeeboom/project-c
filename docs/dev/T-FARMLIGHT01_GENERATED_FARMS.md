# T-FARMLIGHT01 — свет генеративных ферм (`FARM_GEN_*`)

> Проблема: ночью все 60 сгенерированных ферм в `Assets/_Project/Prefabs/City/Farms/Generated`
> тёмные — в префабах нет ни одного `Light` (только emissive-геометрия фонарей `M_PC_Lantern*`,
> которая день/ночь не слушает). Нужны источники внутри префабов и одна группа ALIC,
> настроенная как PRIMUM-свет в `WorldScene_0_0`.

## 1. Что сделано

| Слой | Файл | Роль |
|---|---|---|
| Расстановка ламп в префабах | `Assets/_Project/Editor/FarmGenerator/GeneratedFarmLighting.cs` (новый) | Ищет приборы по геометрии, ставит nested-инстансы `PM_LIGHT_*` в контейнер `PRIMUM_FARMLIGHT`, идемпотентно; меню, `EnsureAlicGroup()`, `Verify()` |
| Перегенерация ферм | `Assets/_Project/Editor/FarmGenerator/FarmGenerator.cs` | `Generate()` вызывает `ApplyToFarmRoot(root)` до `SavePrefab` — новые/пересобранные фермы получают лампы автоматически |
| Пул источников | `Assets/_Project/Scripts/World/PrimumLightPool.cs` | `Rebuild()` собирает источники из `lightsRoot`, `extraLightRoots[]` и автоматически из соседа `HimalayaEast_Generated` (`includeGeneratedFarmsRoot = true`); дедуп через `HashSet<Light>`; `_applied[]` вместо нативного геттера `Light.enabled` в чеке; `ExtraRootsUsed` |
| Группа ALIC | `Assets/_Project/Scenes/BootstrapScene.unity` (`DayNightController` → `AdditionalLightIntensityController`) | Новая группа `PRIMUM_FARMLIGHT` (index 3 из 5), клон `PRIMUM_OUTLIGHT` |
| Префабы ферм | `Assets/_Project/Prefabs/City/Farms/Generated/FARM_GEN_*.prefab` (60 шт.) | В каждом — контейнер `PRIMUM_FARMLIGHT` с лампами; в git не входят (`*.prefab` в `.gitignore`) |

Бэкап до изменений: `_local_backups/T-FARMLIGHT01_2026-12-19/` (`BootstrapScene.unity` + `Generated/`, 120 файлов prefab+meta).
`WorldScene_0_0.unity` **не сохранялась** (изменения подтянулись в её инстансы из префабов автоматически).

## 2. Как расставляются лампы

1. По всем `MeshRenderer` префаба (кроме `DPME_*` и всего под `/Dockings/` — это индикаторы пада, не освещение)
   ищутся субмеши с материалом `M_PC_Lantern*` (`M_PC_Lantern`, `_Cool`, `_Green`, `_Red`).
   Меши читаются через `UnityEditor.MeshUtility.AcquireReadOnlyMeshData` (работает и для non-readable).
2. Вершины переводятся в локальные координаты корня фермы. Треугольники кластеризуются по центроидам
   в радиусе **1.8 м** (пространственный хэш 27 ячеек + union-find) — один кластер = один прибор
   (меши деталей склеены по материалу, в `Body_Lantern` лежат все фонари сразу).
3. Центр лампы = центр bbox кластера. Категория и имя:
   - `/Buildings/<buildingName>/...` → здание, `PM_LIGHT_FACADE_WALL` (range 6, intensity 1.6);
   - `Platforms/<platformName>/...` → площадка, `PM_LIGHT_STREET_WALL` (range 9, intensity 2.2);
   - иначе → здание, `PM_LIGHT_FACADE_WALL`.
   Имя источника: `PRIMUM_FARMLIGHT_<key>_<NN>` (сортировка key → x → z → y, нумерация с `01`).
4. Контейнер `PRIMUM_FARMLIGHT` — прямой ребёнок корня префаба: identity, слой 8, static=0.
   Лампы — nested-инстансы `PM_LIGHT_*` через `PrefabUtility.InstantiatePrefab`, `Light.enabled = false`,
   `shadows = None`, `Point`, `Realtime` (как в самих `PM_LIGHT_*`). Старый контейнер удаляется перед
   сборкой — повторный запуск идемпотентен.

## 3. День/ночь и пул — «как PRIMUM»

- **Группа ALIC** `PRIMUM_FARMLIGHT` (`nameContains = "PRIMUM_FARMLIGHT"`) вставлена перед catch-all
  (`AllAdditionalLights`): `intensityMultiplier = 20`, кривая склонирована с `PRIMUM_OUTLIGHT`
  (0–5 ч = 1, 6–17 ч = 0, 19 ч = 0.25, 21–24 ч = 1), `overrides` выключены, `flicker = false`.
  Итог: `baseIntensity × multiplier × curve(t)` — ночью `1.6–2.2 × 20` (тот же масштаб, что
  `PRIMUM_OUTLIGHT` с базой 3.0), днём 0. Группа перехватывает и новые лампы `PRIMUM_FARMLIGHT_*`,
  и старые 151 `PRIMUM_FARMLIGHT_*` под `PRIMUM_LIGHTS` (раньше они падали в catch-all с множителем 1).
  Порядок групп: `[0] PRIMUM_OUTLIGHT → [1] PRIMUM_INLIGHT → [2] CityLamps → [3] PRIMUM_FARMLIGHT → [4] AllAdditionalLights`.
- **Пул** `PrimumLightPool` на `PRIMUM_LIGHTS` (`lightsRoot = null` → root = сам `PRIMUM_LIGHTS`):
  в `Rebuild()` к источникам `lightsRoot` добавляется сосед `WorldRoot_0_0/HimalayaEast_Generated`
  (оба корня — дети `WorldRoot_0_0`, поэтому локальные координаты в базисе `PRIMUM_LIGHTS`
  и Floating Origin-сдвиг согласованы). Классификация `KindFarm` по подстроке `PRIMUM_FARMLIGHT`
  уже была. `Light.enabled` по-прежнему пишет только пул; `intensity` — только ALIC.
- **Оптимизация чека:** вместо чтения `l.enabled` у каждого источника на каждом чеке пул
  сравнивает управляемый массив `_applied[i]` с целевым `_on[i]` (семантика `TryHoldForFade`
  сохранена: пока ALIC гасит, `enabled` и `_applied` остаются `true`, затем пул выключает).

## 4. Меню

- `ProjectC/World/Farm Generator/Свет: расставить лампы во всех префабах (ALL)` — `ApplyAll()`
- `ProjectC/World/Farm Generator/Свет: настроить группу PRIMUM_FARMLIGHT (ALIC)` — `EnsureAlicGroup()`
- `ProjectC/World/Farm Generator/Свет: проверить (verify)` — `Verify()`

API: `GeneratedFarmLighting.ApplyAll()`, `ApplyToPrefab(path)`, `ApplyToFarmRoot(root)`, `EnsureAlicGroup()`, `Verify()`.
В Play Mode `ApplyAll`/`EnsureAlicGroup` отказывают (лампы и ALIC правятся только в Edit Mode).

## 5. Факт после применения (Edit Mode, 19.12.2026)

- Префабов: **60**, источников: **4845** (площадки 3559, здания 1286), на префаб 43–101
  (`FARM_GEN_Primium_farm_gen_01` — 101).
- `Verify()`: без контейнера 0, кривые имена 0, не слой 8 0, с тенями 0, не `PM_LIGHT_*` 0,
  включены в edit-mode 0, контейнер не identity 0 — **ИТОГ: OK**.
- Сцена `WorldScene_0_0`: в `HimalayaEast_Generated` **59** инстансов ферм (+59 `*_SupportsV2`),
  в них **4744** источника, включено 0. Один префаб из 60 в сцену не поставлен.
- Пул в сцене: `includeGeneratedFarmsRoot = true`, `extraLightRoots = 0`; в игре будет
  зарегистрировано **6982** источника (2238 `PRIMUM_LIGHTS` + 4744 ферм).
- ALIC в `BootstrapScene`: 5 групп, `PRIMUM_FARMLIGHT` index 3/5, multiplier 20, flicker False.
- Аудит `FarmGenerator.AuditPrefab`: `FARM_GEN_Himalaya_1_0` и `FARM_GEN_Primium_farm_gen_01` — problems=0.
- Структурная сверка `FARM_GEN_Himalaya_1_0` с бэкапом (через `LoadPrefabContents`, без контейнера ламп):
  tr=1788, mr=786, mf=784, col=787, mb=43, nested=108, names=1336 — совпало до единицы.
- Формат префабов: пересохранены Unity в **бинарном** виде — проект с 15.12 в `Mixed`
  (коммит `2971ec47f`, выбор владельца; см. `T-PERF65_phase2`). `WorldScene_0_0` и `BootstrapScene` — бинарные как были.

## 6. Проверка (Play Mode NOT RUN)

Автотесты Play Mode не запускались (правило проекта: тесты делает пользователь). Шаги проверки:

1. Compile: Console → 0 errors (после наших правок компиляция чистая).
2. Открыть `WorldScene_0_0`, встать на любую ферму `HimalayaEast_Generated` ночью (время 21–05):
   фонари на площадках и фасадах горят, включаются/выключаются при подходе (пул, радиус 100 м, cap 96).
3. Днём (6–17): лампы ферм погашены (кривая 0), в отличие от emissive-геометрии.
4. `BootstrapScene` → `DayNightController` → `AdditionalLightIntensityController` → Groups[3] `PRIMUM_FARMLIGHT`.
5. F8/F9 (Floating Origin): фермы и их свет едут вместе с `WorldRoot_0_0`, ошибок 0.
6. Замер (желательно): чек пула теперь идёт по 6982 источникам вместо 2238 — ориентир из
   `LIGHTS.md` §8.4: 5–10 тыс. источников дают 3.4–14.3 мс на чек (0.25 с, адаптив 0.15 с).
   `_applied` убирает нативные геттеры, но если спайки заметны — следующий шаг пространственный
   индекс/чанки (отдельный тикет, в этот объём не входило).

## 7. Откат

Восстановить `BootstrapScene.unity` и `Generated/` из `_local_backups/T-FARMLIGHT01_2026-12-19/`;
код — `git revert` коммита `T-FARMLIGHT01` (префабы и `.meta` из бэкапа вернуть на место).
