# T-WINDMILL01 — Wind Turbine Mill

## Что сделано

Гибрид современного ветряка и баварской мельницы в стилистике
steampunk + dieselpunk: семиэтажная башня с кирпичным низом, клёпаным
стальным верхом, галереей, зубчатым кольцом поворота, машинным залом,
трансформатором и отдельным трёхлопастным ротором.

- Общая высота с лопастями — **32.8 м**, диаметр ротора — **17.8 м**.
- Габарит по земле — **16.25 × 22.58 м** (с выносным трансформатором).
- **30 610 трис**, 3 меш-объекта: корпус, ротор, анемометр.
- Отдельные подвижные объекты: `WindMill_Rotor` (пивот в ступице) и
  `WindMill_Anemometer` (пивот на вертикальной оси).

## Файлы

```
Assets/_Project/Art/Models/Stations/WindTurbine/WindMill_Mega.fbx
Assets/_Project/Art/Models/Stations/WindTurbine/WindMill_Mega.blend
Assets/_Project/Prefabs/Stations/WindTurbine/WindMill_Mega_01.prefab

Assets/_Project/Materials/WindTurbine/M_WIND_Steel_Patina.mat
Assets/_Project/Materials/WindTurbine/M_WIND_Steel_Warm.mat
Assets/_Project/Materials/WindTurbine/M_WIND_Brick_Soot.mat
Assets/_Project/Materials/WindTurbine/M_WIND_Wood_Tar.mat
Assets/_Project/Materials/WindTurbine/M_WIND_Ceramic.mat

Assets/_Project/Resources/Audio/Machines/WindTurbine/*.wav
Assets/_Project/Scripts/World/WindTurbine/WindTurbineMechanism.cs
Assets/_Project/Scripts/World/WindTurbine/WindTurbineAudio.cs
Assets/_Project/Editor/Stations/WindTurbine/WindTurbineAudioBuilder.cs
Assets/_Project/Editor/Stations/WindTurbine/WindTurbinePrefabBuilder.cs
```

Генератор модели (воспроизводимый): `docs/dev/T-WINDMILL01/build_windmill.py`.
Проверка WAV: `docs/dev/T-WINDMILL01/check_audio.py`.

## Ярусы и геометрия

| Ярус | Высота, м | Содержимое |
|---|---:|---|
| Основание | 0.0–1.2 | бетонная плита, кирпичный цоколь, ступени, арочные клёпаные ворота, лампа |
| Кирпичная башня | 1.2–14.4 | 5 этажей, фахверк, окна с наличниками и ставнями, кольцевые пояса |
| Стальной верх | 14.4–21.6 | 2 этажа, клёпаная обшивка, иллюминаторы, трубы, кабели |
| Галерея | 13.45 | деревянный настил, стальные ограждения и опоры, 4 лампы |
| Корона | 21.6–26.6 | поворотная платформа, зубчатое кольцо (44 зуба), медный купол, флюгер |
| Машинный зал | 0.0–8.9 | кирпичный пристрой, щипцовая кровля, генераторный барабан, 2 выхлопные трубы |
| Ротор | 15.0–32.8 | ступица, латунный обтекатель, 3 лопасти, латунная передняя кромка, Safety-наконечники |

Ротор и анемометр сделаны отдельными объектами в Blender с пивотами на осях
вращения; корпус собран в один меш. UV — Smart Project, топология без
non-manifold/boundary edges.

## Материалы

Все материалы — процедурные Shader Graph проекта. Новые варианты сделаны из
существующих базовых материалов, поэтому шум/ржавчина/износ работают штатно:

| Материал | База | Назначение |
|---|---|---|
| `M_WIND_Steel_Patina` | `M_PC_Steel_v2` | стальной верх башни, обшивка гондолы, кожа лопастей |
| `M_WIND_Steel_Warm` | `M_PC_Steel_v2` | тёплые стальные панели, люки, детали гондолы |
| `M_WIND_Brick_Soot` | `M_PC_Brick_Red` | закопчённый кирпич нижней башни |
| `M_WIND_Wood_Tar` | `M_PC_Wood_Dark` | фахверк, ставни, корневая часть лопастей |
| `M_WIND_Ceramic` | `M_PC_Concrete` | изоляторы трансформатора |

Остальные слоты — существующая палитра: `M_PC_Steel_v2_Dark`,
`M_PC_IronRust`, `M_PC_Bronze_Brass`, `M_PC_Bronze`, `M_PC_Concrete`,
`M_PC_Brick_Red`, `M_PC_Wood_Ochre`, `M_PC_Steel_v2_Safety`,
`M_PC_Glass_Green`, `M_PC_Glass_Amber`, `M_PC_Lantern`,
`M_PC_Lantern_Green`, `M_PC_Plastic_Rubber`.

## Импорт FBX

`WindTurbinePrefabBuilder.ConfigureModelImporter`:

- `globalScale = 1`, `useFileScale = true`, `bakeAxisConversion = false`;
- без камер, света, анимации, blend shapes и visibility;
- сжатие мешей Off, вторичные UV Off, `isReadable = false`;
- материалы ремапятся по имени и затем явно назначаются из палитры.

Unity импортирует ноды с локальным поворотом `-90° X` и масштабом 100; это
учтено в осях и пивотах.

## Префаб и движение

`WindMill_Mega_01`:

- `Model` — FBX-инстанс: корпус + `WindMill_Rotor` + `WindMill_Anemometer`;
- `WindTurbineMechanism` на корне: ротор **9.5 об/мин**, разгон **12 с**,
  анемометр **120 об/мин**; если фаза в инспекторе 0, она выводится из позиции
  инстанса, чтобы ряд мельниц не крутился синхронно;
- ось ротора определяется по самой тонкой оси `Renderer.localBounds`
  (локальный Y), ось анемометра — локальный Z (вертикаль);
- `Audio` — 6 `AudioSource` (3 петли + 3 one-shot);
- 9 `BoxCollider`: цоколь, 3 пояса башни, галерея, пристрой, гондола,
  трансформатор, генератор.

Вращение сделано механикой, а не Animator/AnimatorController — это
соответствует решению T-AIRP01: в MMO дешевле и позволяет менять обороты и
фазу без пересборки клипов.

## Звук

Клипы: `Assets/_Project/Resources/Audio/Machines/WindTurbine/`.

| Клип | Роль | Дальность |
|---|---|---:|
| `WindTurbine_Rotor_Loop` | ветер и проходы лопастей | 6–75 м |
| `WindTurbine_Generator_Loop` | 50 Гц гул, поршневые толчки | 5–48 м |
| `WindTurbine_Electrical_Loop` | высокий вой и треск электрики | 3–30 м |
| `WindTurbine_Gear_Creak_01..03` | скрип шестерён | 4–40 м |
| `WindTurbine_Metal_Groan_01..02` | стон металла | 5–38 м |
| `WindTurbine_Relay_Click_01..02` | щелчок реле | 2–22 м |

Все источники 3D, `Linear` rolloff, doppler 0, группа `Master/SFX`.
Петли стартуют со случайной фазы; акценты играют случайно каждые
8–18 / 15–32 / 10–24 с. Петли импортируются как Vorbis
`CompressedInMemory`, one-shot — PCM `DecompressOnLoad`, mono, preload.

## Как проверить

1. Unity → Console: `No compile errors`.
2. Меню `ProjectC/Stations/Wind Turbine/4. Validate Prefab` — должно быть
   `Проверка пройдена` и `renderers=3, tris=30610, colliders=9`.
3. Перетащить `WindMill_Mega_01` в тестовую сцену (рабочие сцены без запроса
   не трогались).
4. Play Mode запускает пользователь: проверить вращение ротора, анемометра,
   ближний звук и затухание на 50–75 м.

## Ограничения

- Один типоразмер (Mega); компактную версию можно сделать масштабом префаба
  или вторым набором пропорций.
- Нет VFX пара/дыма: только геометрия, материалы и звук.
- Префаб не ставился в рабочую сцену.
- В рабочем дереве уже были чужие изменения; в этот тикет они не входят.

## Правки вне тикета

- `Assets/_Project/Editor/Stations/SatelliteDish/SatelliteDishPrefabBuilder.cs`:
  loop-переменная `body` переименована в `rigidbody`, чтобы убрать CS0136 и
  дать проекту скомпилироваться. Файл уже был в рабочем дереве отдельной
  задачей и в коммит этого тикета не включается.
