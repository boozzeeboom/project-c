# Паромные станции: модели Blender (T-PAROM-30)

Две модели станций для паромной ветки — городская и фермерская. Обе сделаны под
текущую механику: паром — вагонетка на тросе, на станции он не разворачивается
(T-PAROM-29), поэтому станция симметрична по оси маршрута, а выход один — на
ту же сторону, что двери/ворота кабинки.

## 1. Файлы

| Что | Путь |
|---|---|
| Blender-исходник (сцены `STATION_CITY`, `STATION_FARM`, референсные ферри и `VERIFY`) | `Assets/_Project/Art/Models/Stations/Parom/ParomStations.blend` |
| Экспорт городской станции | `Assets/_Project/Art/Models/Stations/Parom/ParomStation_City.fbx` |
| Экспорт фермерской станции | `Assets/_Project/Art/Models/Stations/Parom/ParomStation_Farm.fbx` |
| Префаб городской станции (материалы проекта) | `Assets/_Project/Prefabs/Stations/Parom/ParomStation_City.prefab` |
| Префаб фермерской станции (материалы проекта) | `Assets/_Project/Prefabs/Stations/Parom/ParomStation_Farm.prefab` |

В сцене Blender станция собрана из деталей (`FARM_10_STRUCTURE`,
`CITY_40_ROOF`, …), а на экспорт идёт корень `ParomStation_City` /
`ParomStation_Farm` со всеми детьми, сгруппированными по материалам
(`PST_City_*`, `PST_Farm_*`) — 45 и 48 мешей соответственно.

## 2. Контракт ориентации

Blender (исходник):

- `+X` — **выход/посадка** (сторона дверей городского парома и ворот
  фермерского);
- `Y` — ось маршрута (вдоль троса);
- `Z` — вверх;
- origin `(0,0,0)` — **линия троса** в точке-якоре (ровно туда ставится
  `ParomStation` на якоре).

Unity после импорта (так же, как у ферри `ProjectC_ship_parom_city_1_1.fbx`):
корневой трансформ повёрнут на `270°` по X, поэтому
`Blender +X → Unity −X`, `Blender +Y → Unity −Z`, `Blender +Z → Unity +Y`.

Итог: при `Yaw Offset = 0` и forward якоря вдоль `+Z` **выход станции смотрит
в −X**, как двери кабинки. Развернуть станцию на 180° — `Yaw Offset = 180`.

## 3. Габариты и посадочные высоты

Габариты в осях Blender (X × Y × Z), origin — трос:

| Станция | Габарит, м | Платформа (верх) | Ступень/порожек | Лестница |
|---|---|---|---|---|
| Городская | 12.57 × 13.56 × 6.81 | `−3.95` (бетон), катвок `−3.92` | носик `−3.60`, длинная ступень `−3.71` | `+Y` конец, `y 4.84…6.46`, спуск `−4.13 → −5.00` |
| Фермерская | 9.86 × 13.15 × 6.84 | `−3.99` (дерево) | край `−3.93`, ступень `−3.92` | `+Y` конец, `y 4.76…6.34`, спуск `−4.19 → −5.00` |

Стыковка с кабинкой при `_cabinHangDepth = 4`:

- городской паром — дверной порог ≈ `−3.58`, носик станции `−3.60`;
- фермерский паром — порог ворот ≈ `−3.99…−4.00`, платформа `−3.99`,
  ступень `−3.92`.

То есть платформа стоит на уровне пола кабинки, а ступень/носик закрывают
зазор. При смене `Cabin Hang Depth` у ветки станцию надо сдвинуть по Y
(`Local Offset.y`), а не масштабировать.

## 4. Слоты и имена объектов

Экспорт сохраняет имена — по ним удобно искать узлы под будущий интерактив:

| Слот | Городская | Фермерская | Примечание |
|---|---|---|---|
| Карта | `City_Map_Screen` | `Farm_Map_Screen` | pivot в центре экрана; 0.245×1.06×0.63 и 0.224×0.94×0.57 м; экран смотрит в −X (на пассажира) и вверх |
| Сигналы «можно/нельзя» | `PST_City_Signals_LampGreen` / `LampRed` | `PST_Farm_Signals_LampGreen` / `LampRed` | два столба (город: `y −3.55` и `+4.45`) / один (`y −3.45`) |
| Лампы навеса, ворот | `PST_City_Signals_LampWarm`, `PST_City_Booth_LampWarm` | `PST_Farm_Signals_LampWarm`, `PST_Farm_Booth_LampWarm` | тёплые, эмиссия |
| Порожки у дверей | `City_Boarding_DoorNosing_0/1`, `City_Boarding_DoorStep_0/1` | — (роль играет `Farm_Boarding_Step`) | город: под двери кабинки, `y −3.78…−2.12` и `1.67…3.33` |
| Борт платформы | `City_Boarding_Step_Long`, `City_Boarding_Nosing_Long` | `Farm_Boarding_Step`, `Farm_Boarding_Edge` | вдоль всей станции |
| Лестница | `PST_City_Boarding_*` | `PST_Farm_Boarding_*` | `+Y` конец |
| Навес/крыша | `PST_City_Roof_*` | `PST_Farm_Roof_*` | ферма — двускатная `Λ`, конёк `x ≈ 0.40`, скаты к свесам `z 0.86…0.98` |
| Узлы троса | `PST_City_Cables_*` | `PST_Farm_Cables_*` | балки `y = ±5.6…5.7`, зажимы `x = ±0.6` |

## 5. Материалы

В Blender назначены существующие материалы проекта `M_PC_*`; в префабах они
привязаны к общим ассетам (`Assets/_Project/Materials/...`), а не к встроенным
копиям FBX — правки материалов подхватываются станцией как и ферри.

| Группа | Материалы |
|---|---|
| Каркас | `M_PC_Steel_v2`, `M_PC_Steel_v2_Dark`, `M_PC_Steel_v2_Safety`, `M_PC_Concrete`, `M_PC_Bronze_Brass` |
| Платформа | `M_PC_Concrete`, `M_PC_Bronze_Brass`, `M_PC_Steel_v2`, `M_PC_Wood_Pine`, `M_PC_Wood_Dark` |
| Будка | `M_PC_Wood_Dark`, `M_PC_Wood_Pine`, `M_PC_IronRust`, `M_PC_Steel_Rusted`, `M_PC_Glass_Green`, `M_PC_Fabric_Canvas` |
| Крыша | `M_PC_Steel_v2`, `M_PC_Steel_v2_Dark`, `M_PC_Glass_Green` (город), `M_PC_Wood_Dark`, `M_PC_IronRust`, `M_PC_Steel_Rusted` (ферма) |
| Свет | `M_PC_Lantern_Green`, `M_PC_Lantern_Red`, `M_PC_Lantern_Cool` |

## 6. Экспорт и импорт (важная ловушка масштаба)

Экспорт из Blender (`io_scene_fbx`):

- `use_selection=True` — выбран корень станции и все дети (референсные ферри и
  коллекция-референс в экспорт не попадают);
- `object_types={'MESH','EMPTY'}`, `axis_forward='-Z'`, `axis_up='Y'`;
- `apply_unit_scale=True`, `global_scale=1.0`;
- **`apply_scale_options='FBX_SCALE_UNITS'`** (в UI — Apply Scalings: *FBX Units Only*).

При этих настройках в FBX пишется `UnitScaleFactor = 100`, Unity ставит
`ModelImporter.fileScale = 1`, корень импортируется с `scale = 1` — ровно как у
ферри. Если экспортировать с настройками по умолчанию (`FBX_SCALE_NONE`, в UI —
*FBX All*), в файл пишется `UnitScaleFactor = 1`: размер в Unity остаётся
верным, но `fileScale = 0.01` и корень получает `scale = 100` — лишний
трансформ в префабе. Проверка после импорта:

```csharp
var imp = (ModelImporter)AssetImporter.GetAtPath(path);
Debug.Log($"{imp.fileScale} / {AssetDatabase.LoadAssetAtPath<GameObject>(path).transform.localScale}");
// ожидается: 1 / (1,1,1)
```

## 7. Как поставить станцию на точку

1. На объекте-якоре (`Parom_A_Start`, `Parom_B1`, `Parom_C_End`, …) добавить
   компонент **ParomStation** — или кнопкой ветки «Добавить ParomStation на
   якоря без компонента» (§6.2 `00_PAROM_DESIGN.md`).
2. `Visual Prefab` → `ParomStation_City.prefab` или
   `ParomStation_Farm.prefab`.
3. Подогнать `Local Offset` (обычно `0`), `Yaw Offset` (0 — выход в −X,
   180 — в +X) и `Visual Scale` (обычно `1`).
4. Превью (`__PREVIEW_StationVisual`, `HideFlags.DontSave`) сразу показывает
   позу; вместе с предвизуалом кабинки (§6.1) видно стык дверей и ступени.
5. После добавления компонентов на ветку — пересчитать каталог пилота
   (`Bake Pilot Catalog`, §8): `ParomStation` меняет список компонентов узла.

## 8. Что пока не сделано

- Коллайдеров у станции нет: это чистый визуал (как и заявлено в
  `ParomStation`). Платформа/ступени — только меши; ходить по ним можно будет
  после отдельной задачи по коллайдерам/навмешу станции.
- Карта, сигналы и лампы — статичные слоты под будущий интерактив; поведение
  (переключение ламп, экран карты) в этот тикет не входит.
- Модели и префабы лежат под `.gitignore` (`Assets/_Project/Art/*`, `*.prefab`),
  в git они не попадают — только этот документ.
