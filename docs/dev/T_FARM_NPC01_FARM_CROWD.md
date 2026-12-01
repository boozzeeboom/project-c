# T-FARM-NPC01 — фермерская толпа пяти ферм PRIMUM

## Задача

- `PRIMUM_NPC_CROWD` (город) должен ставить **городских жителей** из
  `Assets/Generated_Models_Rigged_NPC/05_Residents_EarlyOct`, а не 106 моделей каталога
  `01_Characters` (гвардейцы, пилоты, кузнецы).
- Все пять ферм `WorldRoot_0_0/Primum_farms` (станция `Средняя 0_0` + `Ферма Примуса 0_1…0_4`)
  получают такую же толпу, но из **фермерских** моделей того же набора.

## Prior art (что переиспользуем)

Городская толпа (`docs/NPC_others_peacfull/PRIMUM_NPC/00…06`) уже даёт всё нужное:

- `PrimumNpcCrowdDirector` — батчевый спавн по бюджетау времени, фазовые тики, LOD по камере игрока,
  реакция на Floating Origin (`ApplyWorldRebase`), контейнер `Residents` с пивотом у домов
  (анти-джиттер humanoid-скиннинга, T-JITTER-NPC);
- `PrimumCrowdNpc` — NavMeshAgent без Rigidbody/CharacterController, выравнивание визуала по земле
  (пивот FBX внутри голеней), нейм-плейт по голове модели, `NpcController` (E-key/диалог);
- шаблон `PrimumCrowdNpc_Template`, контроллеры `PrimumCrowd_Female/Male`, конфиг `PrimumCrowdConfig`.

## Решение

Один движок, два режима зон (`PrimumNpcCrowdDirector.CrowdZoneKind`):

| Режим | Источник якорей | Контейнер |
|---|---|---|
| `City` | `HouseMarker` (ёмкость 4 на дом) | `Residents` |
| `Farm` | точки на навмеше в границах каждой фермы, ёмкость 1 | `Residents_<zoneId>` на каждую ферму |

Ферма — это не дом с `HouseMarker`: у неё своя `NavMeshSurface` (`PrimumFarmNavFrame_0_N`).
Якоря снимает `PrimumCrowdAnchorSampler`: детерминированный `System.Random(seed = hash(zoneId))`,
`NavMesh.SamplePosition` внутри render bounds фермы, отступ ≥1 м от края меша (иначе агент 0.5 м
стоит наполовину вне полигона) и ≥5 м между якорями.

Отдельный контейнер на ферму — из-за T-JITTER-NPC: у пяти ферм один общий пивот был бы в километрах
от NPC, а дрожание humanoid-скиннинга зависит от величины локальных координат предков.

## Данные

| Ассет | Значение |
|---|---|
| Городской конфиг | `Assets/_Project/Data/NPC/PrimumCrowdConfig.asset` — каталог 6 городских жителей |
| Фермерский конфиг | `Assets/_Project/Data/NPC/PrimumFarmCrowdConfig.asset` — 5 фермерских моделей |
| Шаблон/контроллеры | общие (`PrimumCrowdNpc_Template`, `PrimumCrowd_Female/Male`) |
| Личности ферм | `Assets/_Project/Quests/Data/Npcs/PrimumFarmCrowd/primum_farm_0_N_NNN.asset` |
| Корень в сцене | `WorldScene_0_0 / WorldRoot_0_0 / PRIMUM_FARM_NPC_CROWD` |

Роли моделей: `Farmer*` — фермы, остальные — город. `FarmerChildCloakScarf` нормализован как взрослый
(T-CHAR-RES01), поэтому `PrimumCrowdConfig.childModelScale = 0.62` уменьшает его в рантайме.

Цели по фермам: `0_0` — 24 (станция), `0_1` — 10, `0_2` — 16, `0_3` — 14, `0_4` — 12 (всего 76).

## Изменения в соседях

- Аудио: `CrowdBarkEmitter`/`WorldAmbienceDirector` берут **городского** директора
  (`PrimumNpcCrowdDirector.CityCrowd`), `FarmBarkEmitter` ищет NPC по всем директорам в радиусе
  своей фермы (раньше он видел только городскую толпу и всегда падал на «голос из здания»).
- Сцена не пересоздаётся: билдеры правят только `WorldScene_0_0` и сохраняют её.

## Проверка (без Play Mode агента)

1. Compile → 0 errors.
2. `Tools/Project C/NPC/Primum Crowd/1b) …` — каталог города без `Farmer*`.
3. `Tools/Project C/NPC/Primum Farm Crowd/1) Build` и `2) Place root in WorldScene_0_0`.
4. `Primum Farm Crowd/0) Audit` — по каждой ферме якорей = цели, все на навмеше, разнос по высотам,
   конфиг/определения/шаблон на месте.
5. Play-проверка — пользователь: на фермах видны фермеры, на улицах города — горожане.
