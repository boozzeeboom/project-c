# 07 — Фермерская толпа пяти ферм (T-FARM-NPC01)

## Что это

Тот же движок, что у городской толпы, но с якорями на навмешах пяти ферм
`WorldRoot_0_0/Primum_farms` и каталогом фермерских моделей. Корень в сцене —
`WorldScene_0_0 / WorldRoot_0_0 / PRIMUM_FARM_NPC_CROWD`.

| Ферма | zoneId | NPC |
|---|---|---|
| `Средняя 0_0` (станция) | `farm_0_0` | 24 |
| `Ферма Примуса 0_1` | `farm_0_1` | 10 |
| `Ферма Примуса 0_2` | `farm_0_2` | 16 |
| `Ферма Примуса 0_3` | `farm_0_3` | 14 |
| `Ферма Примуса 0_4` | `farm_0_4` | 12 |

## Как устроено

- `PrimumNpcCrowdDirector.zoneKind = Farm`, `farmZones` — 5 пар «корень фермы → цель».
- Якоря снимает `PrimumCrowdAnchorSampler` с навмешей `PrimumFarmNavFrame_0_N`:
  `System.Random(seed = hash(zoneId))`, `NavMesh.SamplePosition` внутри render bounds фермы,
  отступ ≥1 м от края полигона и ≥5 м между якорями. Ёмкость якоря 1 → NPC расходятся по палубе.
- У каждой фермы свой контейнер `Residents_<zoneId>`; он выносится в корень сцены мира и
  становится пивотом в центре якорей своей фермы (T-JITTER-NPC: иначе локальные координаты
  предков в километрах и humanoid-скиннинг дрожит).
- Дальше всё общее с городом: `PrimumCrowdNpc` (NavMeshAgent, выравнивание по земле, нейм-плейт,
  `NpcController`), реакция на Floating Origin, LOD по камере игрока, батчевый спавн.

## Данные

| Ассет | Путь |
|---|---|
| Конфиг | `Assets/_Project/Data/NPC/PrimumFarmCrowdConfig.asset` |
| Личности | `Assets/_Project/Quests/Data/Npcs/PrimumFarmCrowd/primum_farm_0_N_NNN.asset` |
| Модели | `Assets/Generated_Models_Rigged_NPC/05_Residents_EarlyOct` (`Farmer*`), 5 шт. |
| Шаблон/контроллеры | общие с городом: `PrimumCrowdNpc_Template`, `PrimumCrowd_Female/Male` |

Контроллеры и шаблон **переиспользуются**: `PrimumCrowdBuilder.EnsureSharedAssets(false, …)`.
Пересоздание меняет GUID и обнуляло бы ссылку в соседнем конфиге.

## Меню

`Tools/Project C/NPC/Primum Farm Crowd`:

0. **Audit (no Play Mode)** — якоря по фермам (сколько/высоты/минимальный разнос), каталог,
   определения, корень в сцене; заодно проверяет, что в городском каталоге нет `Farmer*`.
1. **Build (config + definitions)** — конфиг + 76 `NpcDefinition` (id детерминированные).
2. **Place root in WorldScene_0_0** — ставит/обновляет `PRIMUM_FARM_NPC_CROWD`, привязывает
   5 корней ферм по именам и сохраняет только `WorldScene_0_0`.

Городской каталог обновляется пунктом `Primum Crowd/1b) Refresh model catalog (keep definitions)`.

## Проверка

1. Compile → 0 errors.
2. `Primum Farm Crowd/0)` → по каждой ферме `anchors = цель`, `minPair ≥ 5`, высоты в пределах палуб.
3. Play-проверка (пользователь): на пяти фермах — фермеры в одежде набора 05_Residents, на улицах
   города — горожане; нет стопок и парящих NPC; E-диалог работает (нейм-плейт из определения).
4. F8/F9: толпа едет со сдвигом мира, агенты остаются на навмешах (существующий `ReLandOnNavMesh`).

## Ограничения

- Уровни палуб не связаны лестницами (см. `docs/world/floatingorigin/09V_PRIMUM_FARMS_NAV.md`):
  NPC ходят в пределах своей связной сети; смена уровня — только через `NavMeshLink` (не делалось).
- Двери ферм на слое `PRIMUM_DOORS` в навмеш не входят — интерьеры не используются.
- Цель по ферме задаётся в `PrimumFarmCrowdBuilder.Zones`; при изменении — Build + Place root.
