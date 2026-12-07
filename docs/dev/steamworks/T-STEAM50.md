# T-STEAM50 — Steamworks: 50 зданий парового квартала

Статус: сгенерировано, импортировано, собрано в префабы и проверено аудитом
(Blender + Unity Editor). Runtime-проверка (ход игрока, двери, звук) — за
пользователем, Play Mode агент не запускает.

## Что сделано

- 50 параметрических зданий в стилистике steampunk/dieselpunk: жилые (10),
  производство (10), металлообработка (7), гражданские (9), инфраструктура (9),
  торговля (5). 1–2 этажа, у всех есть интерьер, лестница (для 2 этажей) и
  входная дверь, через которую проходит игрок.
- Движимые части вынесены отдельными объектами `MECH_*` (всего 203): вентиляторы,
  флюгеры, маховики, пары шестерён, водяные колёса, пилы, точила, мехи, насосные
  коромысла, краны, лебёдки, турбины, купол обсерватории, армиллярная сфера,
  часовые стрелки, колокола, вывески.
- Двери — отдельные створки `DOORLEAF_*` (всего 65), превращённые в распашные
  `DoorController` с петлёй на краю створки и открытием наружу.
- 30 процедурных WAV-звуков (20 петель + 10 акцентов), ближняя пространственная
  зона: `minDistance` 2.5–6.5 м, `maxDistance` 26–65 м.

## Каталог

`Assets/_Project/Art/Models/Steamworks/steamworks_catalog.json` — полный
манифест (двери, мехи, маркеры). `steamworks_build_catalog.json` — урезанная
копия для `JsonUtility` (поля `id/name/kind/w/d/floors/roof/roof_mat/wall_mat/audio/floor_height/base_height/doors/moves`).

Диапазон: участки 7×7 … 17×13 м, высота 6 … 13 м; вход всегда с +Z (Unity),
фасад с крыльцом/навесом. Идентификаторы: `STW_01…STW_50`.

## Калибровка FBX

- Масштаб 1:1 в метрах, без ×100.
- Blender +X → Unity −X, +Y → −Z, +Z → +Y; фасад в Blender −Y → Unity +Z.
- У импортированных объектов локальный поворот 270° по X, поэтому оси мехов
  считаются через `InverseTransformDirection` на этапе сборки префаба.
- Экспорт: `apply_unit_scale`, `FBX_SCALE_ALL`, `axis_forward='-Z'`,
  `axis_up='Y'`, `bake_space_transform=False`, `global_scale=1`.

## Компоненты

| Компонент | Где | Назначение |
|---|---|---|
| `ProjectC.World.Steamworks.SteamworksBuilding` | корень префаба | паспорт: id, имя, тип, этажи, габариты, аудиоключ |
| `ProjectC.World.Steamworks.SteamworksMover` | каждый `MECH_*` | spin/swing/slide относительно базовой позы, ось в локальных координатах |
| `ProjectC.Ship.DoorController` | каждый `DOOR_*` | распашная дверь, петля-ребёнок `Hinge`, авто-закрытие 2.5 с |
| `ProjectC.World.Steamworks.SteamworksAmbientAudio` | ребёнок `Audio` | петля механизма + редкие акценты, линейный спад, SFX-миксер |

Контракты данных (из каталога):

- `moves[]`: `object_name`, `mode` (`spin|swing|slide`), `axis` (Blender),
  `speed` (°/с), `amplitude` (° или м), `frequency` (Гц), `phase`.
- `doors[]`: `object_name`, `outward` (Blender), `width`, `height`.

Вертикальный `slide` на этапе сборки ограничивается так, чтобы нижняя точка
хода не уходила под пол (`min Y ≥ 0.25 м`) — иначе крюк/груз лебёдки
проваливался сквозь плиту.

## Файлы

```
Assets/_Project/Art/Models/Steamworks/FBX/                50 × .fbx
Assets/_Project/Art/Models/Steamworks/*_catalog.json      манифесты
Assets/_Project/Prefabs/Steamworks/{Residential,Production,Metalworks,Civic,Infrastructure,Trade}/STW_*.prefab
Assets/_Project/Resources/Audio/Machines/Steamworks/     30 × .wav
Assets/_Project/Scripts/World/Steamworks/                SteamworksMover, SteamworksBuilding, SteamworksAmbientAudio
Assets/_Project/Editor/Steamworks/                       SteamworksAudioBuilder, SteamworksPrefabBuilder
docs/dev/steamworks/blender/                             sw_kit.py, sw_catalog.py (исходник генератора)
```

Префабы: Residential 10, Production 10, Metalworks 7, Civic 9, Infrastructure 9,
Trade 5.

## Инструменты

Меню `ProjectC/Steamworks`:

1. `Generate Procedural Audio` — пересобирает 30 WAV (моно, петли Vorbis,
   акценты PCM).
2. `Verify Audio` — проверка 30/30.
3. `Import FBX & Build Prefabs` — настройка `ModelImporter`, материалы проекта,
   `MeshCollider` на `STATIC_*`, `SteamworksMover` на `MECH_*`, `DoorController`
   на створках, `SteamworksAmbientAudio` и маркер здания.
4. `Validate Prefabs` — сверка префабов с каталогом.
5. `Build All (Audio + Prefabs)`.

Материалы не создаются: используются существующие `M_PC_*`, `M_LS_*`,
`M_WIND_*` из `Assets/_Project/Materials` (35 различных в наборе).

## Проверено

- Blender-аудит всех 50: `issues=0` — нет геометрии под землёй, висящих
  деталей, перекрытых дверных и лестничных проёмов.
- Unity-компиляция: без ошибок.
- 50/50 префабов, 1298 `MeshCollider`, 203 `SteamworksMover`, 65 `DoorController`,
  0 ошибок настройки дверей, 0 пустых/чужих материалов, 0 зданий без звука.
- Проёмы: луч на высоте 1.3 м проходит внутрь на 6 м (три проверенных здания).
- Двухэтажные: перекрытия 0.18 и 3.58 м, лестничный уклон 0.58…2.93 м,
  высота потолка 3.2 м.
- Стрелка двери открывается наружу на 0.63 м при створке 1.27 м (95°),
  петля на краю створки.

## Что проверить в Play Mode (пользователь)

1. Поставить любой префаб из `Assets/_Project/Prefabs/Steamworks` в
   `WorldScene_0_0` под `WorldRoot_0_0`, не в `BootstrapScene`.
2. Подойти к фасаду (+Z), нажать взаимодействие — дверь открывается наружу и
   закрывается сама через 2.5 с; войти внутрь, подняться по лестнице.
3. Убедиться, что вентилятор/шестерни/маховик вращаются, флюгер и колокол
   качаются, лебёдка ездит по вертикали, ничего не улетает.
4. Подойти к стене: петля звука слышна отчётливо, к 26–65 м уходит в фон;
   редкие акценты (пар, удар, колокол) не чаще 10–24 с.
