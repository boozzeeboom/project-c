# T-WST01 — накопители воды (Blender → Unity)

Многоярусное сооружение для хранения воды: открытый нижний ярус с трубами,
четыре башни-резервуара на палубе, обходные кольца, лестницы и контрольная
будка. Габарит 25.9 × 20.1 × 16.0 м — уровень пятиэтажного дома.

## 1. Файлы

| Что | Путь |
|---|---|
| Blender-генератор | `Tools/Blender/WaterStorage/build_water_storage.py` |
| Blender-исходник | `Assets/_Project/Art/Models/Stations/WaterStorage/WST_Reservoir.blend` |
| Экспорт | `Assets/_Project/Art/Models/Stations/WaterStorage/WST_Reservoir.fbx` |
| Префаб | `Assets/_Project/Prefabs/Stations/WaterStorage/WaterStorage_Reservoir_01.prefab` |
| Материалы-варианты | `Assets/_Project/Materials/WaterStorage/M_WST_Tank_Teal.mat`, `M_WST_Pipe_Patina.mat` |
| Звуки | `Assets/_Project/Resources/Audio/Machines/WaterStorage/` |
| Код | `Assets/_Project/Scripts/World/WaterStorage/`, `Assets/_Project/Editor/Stations/WaterStorage/` |

## 2. Контракт осей и посадочная точка

- Blender: `+Z` вверх, origin — центр на земле.
- Unity: корень модели после импорта `rot 270° X`, `scale 1`; `fileScale = 1`
  (FBX пишется с `UnitScaleFactor = 100`, `apply_scale_options='FBX_SCALE_UNITS'`).
- Blender `+X → Unity −X`, `+Y → Unity −Z`, `+Z → Unity +Y`.
- Фасад с фронтальными заслонками (Blender `−Y`) смотрит в Unity `+Z`.
- Префаб ставится origin'ом на землю; высота палубы 7.0 м, верх башен 15.0 м,
  вентиляционные оголовки — до 16.0 м.

## 3. Состав модели

Меши сгруппированы по ярусу и материалу (`WST_Structure_*`, `WST_Pipes_*`,
`WST_Tanks_*`, `WST_Deck_*`, `WST_Control_*`), всего 30 рендереров и
~44.7k трис.

| Ярус | Что внутри |
|---|---|
| Нижний (0…7 м) | 12 стальных колонн на бетонных башмаках, раскосы, кольцевой коллектор, 5 параллельных труб с фланцами и вентилями, 2 ржавые магистрали, дренажные стояки, 3 насосных агрегата |
| Палуба (7 м) | стальной настил с балками, периметр-ограждение с проёмами под лестницы, мостик к будке |
| Средний (7…15 м) | 4 резервуара R3.2 м с рёбрами, кольцами жёсткости, седлами, лестницами, обходными кольцами и ограждением на крыше; межбашенные перемычки |
| Верх | люки, вентиляционные оголовки-гусаки |
| Будка | 5.0 × 4.8 м на четырёх опорах с раскосами, остекление, дверь, козырёк, труба, антенна, лампы |

## 4. Движимые части

Шесть заслонок-жалюзи нижнего яруса — отдельные объекты FBX:
`WST_Damper_Front_01…04`, `WST_Damper_Back_01…02`. Пивот каждой — верхняя
кромка панели (шарнир), а не центр меша.

`WaterStorageMechanism` качает их по циклу «открыть-закрыть» 36–50 с со
сдвигом фаз; ось шарнира и знак раскрытия определяются по bounds меша и
пробному повороту, поэтому импортные `−90° X` / `scale 100` не ломают
анимацию. События `DamperCreak` / `DamperClosed` запускают скрип и лязг.

## 5. Материалы

В Blender назначены ключи `WST_*`; сборщик префаба заменяет их на общие
процедурные материалы проекта (никаких встроенных копий FBX):

| Ключ | Материал Unity |
|---|---|
| `WST_Tank_Teal` | `M_WST_Tank_Teal` (вариант `M_PC_Steel_v2`) |
| `WST_Pipe_Patina` | `M_WST_Pipe_Patina` (вариант `M_PC_Steel_v2`) |
| `WST_Steel` | `M_PC_Steel_v2` |
| `WST_Steel_Dark` | `M_PC_Steel_v2_Dark` |
| `WST_Safety` | `M_PC_Steel_v2_Safety` |
| `WST_Pipe_Rust` | `M_PC_IronRust` |
| `WST_Copper` | `M_PC_Bronze` |
| `WST_Brass` | `M_PC_Bronze_Brass` |
| `WST_Concrete` | `M_PC_Concrete` |
| `WST_Deck` | `M_PC_Plate` |
| `WST_Glass` | `M_PC_Glass_Green` |
| `WST_Lamp_Green` / `WST_Lamp_Red` | `M_PC_Lantern_Green` / `M_PC_Lantern_Red` |
| `WST_Rubber` | `M_PC_Plastic_Rubber` |

Ржавчина и патина — процедурные (object-space шейдера `Steel_v2`), поэтому
рисунок не зависит от UV и переживает floating-origin сдвиг.

## 6. Звук

Все клипы 44.1 кГц mono. Петли — CompressedInMemory/Vorbis, акценты —
DecompressOnLoad/PCM. Микшер — общая группа `Master/SFX`. Дальность линейная:
у сооружения слышно вблизи, к 32–55 м звук уходит в фон.

| Клип | Тип | Источник в префабе | Дальность |
|---|---|---|---|
| `WaterStorage_Pump_Hum_Loop` | петля | `Loop_Pumps` (нижний ярус) | 4…46 м |
| `WaterStorage_Water_Trickle_Loop` | петля | `Loop_Water` (палуба у башен) | 3…40 м |
| `WaterStorage_Reservoir_Rumble_Loop` | петля | `Loop_Reservoirs` (под башнями) | 5…55 м |
| `WaterStorage_Valve_Hiss` | акцент 18–42 с | `OneShot_ValveHiss` (коллектор) | 3…38 м |
| `WaterStorage_Pipe_Knock` | акцент 9–24 с | `OneShot_PipeKnock` (насосный зал) | 2…32 м |
| `WaterStorage_Damper_Creak` | по событию | `OneShot_DamperCreak` (фасад) | 2…34 м |
| `WaterStorage_Damper_Clank` | по событию | `OneShot_DamperClank` (фасад) | 2…36 м |

Петли бесшовные (кроссфейд хвоста в начало), стартуют со случайной фазы.
Громкости выведены в инспектор (`WaterStorageAudio`) под F11.

## 7. Пересборка

1. `ProjectC/Stations/Water Storage/1. Build Procedural SFX` — синтез 7 WAV и
   импорт-настройки.
2. `ProjectC/Stations/Water Storage/2. Import FBX & Build Prefab` — импорт FBX,
   варианты материалов, префаб, коллайдеры, звук.
3. `ProjectC/Stations/Water Storage/3. Validate Prefab` — проверка.
4. `ProjectC/Stations/Water Storage/4. Rebuild Material Variants` — только материалы.

Blender-генератор запускается на ноде Blender; экспорт — `axis_forward='-Z'`,
`axis_up='Y'`, `apply_unit_scale=True`, `apply_scale_options='FBX_SCALE_UNITS'`.

## 8. Проверка

- Компиляция: `check_compile_errors` — 0 ошибок.
- `3. Validate Prefab` — 6/6 заслонок с пивотами на шарнирах, все клипы и
  источники назначены, 7 коллайдеров, материалы только `M_PC_*` / `M_WST_*`.
- Play Mode (пользователь): поставить префаб на землю, подойти к фасаду —
  слышны насосы и вода, ближе к нижнему ярусу — гул и стук; при открытии
  заслонок слышен скрип, при закрытии — лязг; на 40–55 м звук уходит в фон.
- Сцена не менялась: собран только prefab-ассет. Постановка в
  `BootstrapScene` / `WorldScene_0_0` — отдельным шагом.
