# T-WTRP01 — Водоочистительное сооружение (Blender → Unity)

Статус: реализовано, префаб собран, Play Mode не запускался (правило проекта).

## Что сделано

- Процедурная модель в Blender: многоярусное сооружение 21.10 × 17.93 × 21.02 м
  (5-этажный масштаб), смесь градирни и большого верхнего ротора.
- Нижний ярус: трубные эстакады, насосы, вентили, фланцы, фильтровые сосуды,
  грязевые дренажи и лужи.
- Средний ярус: фильтровый зал, две градирни (основная и малая на крыле),
  воздуховоды, смотровые окна, обслуживающие площадки.
- Верхний ярус: палуба градирни, кожух турбины, главный ротор 9.66 м и два
  вспомогательных ротора на крыше зала.
- Движимые части вынесены в отдельные меши с пивотами на оси/шарнире:
  `WaterPurifier_Mega_Rotor_Main`, `_Rotor_Aux_L`, `_Rotor_Aux_R`,
  `_Damper_Front_L`, `_Damper_Front_R`, `_Damper_Side_L_Front`,
  `_Damper_Side_L_Back`. В префабе они вращаются/качаются компонентом
  `WaterPurifierMechanism` (RPM, разгон, фазы, цикл заслонок) — это
  компонентная анимация уровня префаба, как у `AirPurifier`.
- 9 маркеров для будущего VFX: `FX_Outlet_Dirty_01..06`,
  `FX_Splash_Basin`, `FX_Steam_MainTop`, `FX_Steam_AuxTop`.
- 7 пространственных AudioSource + 8 процедурных клипов (см. ниже).

## Ассеты

| Что | Путь |
|---|---|
| Blender-скрипт | `Tools/Blender/WaterPurifier/build_water_purifier.py` |
| Blender-сцена | `Assets/_Project/Art/Models/Stations/WaterPurifier/WaterPurifier_Mega.blend` |
| FBX | `Assets/_Project/Art/Models/Stations/WaterPurifier/WaterPurifier_Mega.fbx` |
| Префаб | `Assets/_Project/Prefabs/Stations/WaterPurifier/Purifier_WaterMega_01.prefab` |
| Материалы-варианты | `Assets/_Project/Materials/WaterPurifier/M_WTRP_Steel_Teal.mat`, `M_WTRP_Steel_Deep.mat` |
| Звуки | `Assets/_Project/Resources/Audio/Machines/WaterPurifier/` |
| Runtime | `Assets/_Project/Scripts/World/WaterPurifier/` |
| Editor-сборщик | `Assets/_Project/Editor/Stations/WaterPurifier/` |

Меню: `ProjectC/Stations/Water Purifier/`
1. Generate Procedural Audio
2. Verify Audio
3. Import FBX & Build Prefab
4. Validate Prefab
5. Build All (Audio + Prefab)

## Префаб

- Корень `Purifier_WaterMega_01` в оригине, перед — +Z; масштаб 1:1.
- 8 рендереров, ~37 220 трис: тело 33 564 + 7 движимых мешей.
- 10 сабмешей тела: `M_PC_Concrete`, `M_PC_Plate`, `M_PC_Steel_v2_Safety`,
  `M_WTRP_Steel_Deep`, `M_WTRP_Steel_Teal`, `M_PC_Bronze_Brass`,
  `M_PC_Lantern_Cool`, `M_PC_IronRust`, `M_PC_Glass_Green`,
  `M_PC_Glass_Dark`.
- 9 BoxCollider на корне: основание, два крыла, зал, градирня, верх турбины,
  задний блок, малая градирня, передняя площадка. На движимых частях
  коллайдеров нет.
- Роторы: главный 42 rpm (разгон 14 с), Aux L 330 rpm, Aux R −285 rpm.
  Оси определяются автоматически по самой тонкой оси локальных bounds
  (Blender Z → Unity Y), поэтому FBX-масштаб 100 и поворот 270°X не мешают.
- Заслонки: 4 шт., открытие 65°, циклы 28/33/31/37 с, фазы 0.82/0.86/0.44/0.58;
  знак открытия вычисляется пробным поворотом «наружу».

### Импорт FBX

`useFileScale=true`, `globalScale=1`, `bakeAxisConversion=false`,
`meshCompression=Off`, `isReadable=false`, без камер/света/анимации,
`importViaMaterialDescription`, `InPrefab` + `SearchAndRemapMaterials`.
Калибровка та же, что у корабельных модулей: 1 Blender-м = 1 Unity-м;
Blender `+X → −X`, `−Y → +Z`, `+Z → +Y` (поэтому левые/правые имена в
Blender зеркальны в Unity; коллайдеры и звук привязаны к фактическим
координатам, а не к именам).

## Звук

4 бесшовные петли по 10/8 с и 4 one-shot:

| Клип | Назначение | Дальность |
|---|---|---|
| `WaterPurifier_Water_Loop` | вода/пузыри у фильтрового крыла | 5–44 м |
| `WaterPurifier_Filter_Loop` | насосы и фильтры | 4–38 м |
| `WaterPurifier_Turbine_Loop` | гул и свист верхнего ротора | 8–70 м |
| `WaterPurifier_Steam_Loop` | пар у градирни | 5–55 м |
| `Valve_Clank_01/02` | случайный клапан | 2–32 м |
| `Steam_Release` | сброс пара у малой градирни | 4–48 м |
| `Damper_Slap` | хлопок закрывшейся заслонки | 3–36 м |

Все источники: `spatialBlend=1`, `dopplerLevel=0`, `Linear` rolloff,
группа `Master/SFX`, `playOnAwake=false`. Петли входят с фейдом 2 с,
акценты играют только если слушатель внутри `maxDistance`. Громкости
выведены в инспектор (`WaterPurifierAudio`, поля 0..1) для F11.

## Как проверить (делает пользователь)

1. Compile: Console → 0 errors.
2. Открыть префаб: 3 ротора, 4 заслонки, 9 коллайдеров, 9 FX-маркеров,
   7 AudioSource с клипами.
3. Play Mode: главный ротор делает ~0.7 об/с, Aux L/R — 5.5/4.75 об/с;
   заслонки качаются с разными фазами; при закрытии слышен хлопок.
4. Подойти к фильтровому крылу / верхнему ротору: вода, фильтры, турбины
   и пар слышны вблизи и уходят в фон к 40–70 м. Проверить F11.
5. Пересборка: меню `ProjectC/Stations/Water Purifier/5. Build All`.

Сцены не изменялись: `BootstrapScene` и `WorldScene_0_0` не тронуты,
префаб лежит отдельно и готов к расстановке.

---

# Визуальная вода из патрубков (без взаимодействия)

Вода нужна только как картинка: без коллайдеров, без сети, без урона/толчка.
В модели уже есть 6 точек слива и 3 точки пара:

| Маркер | Локальная позиция Unity | Высота слива |
|---|---|---|
| `FX_Outlet_Dirty_01..03` | x=−9.55, z=+2.6 / 0 / −2.6 | y=0.24 (низкий дренаж) |
| `FX_Outlet_Dirty_04` | x=+9.75, z=+3.2 | y=0.24 |
| `FX_Outlet_Dirty_05` | x=+9.85, z=−4.9 | y=2.78 (верхний перелив) |
| `FX_Outlet_Dirty_06` | x=−9.85, z=+5.9 | y=2.78 (верхний перелив) |
| `FX_Splash_Basin` | x=−9.62, z=0 | y=0.10 |
| `FX_Steam_MainTop` | x=0, z=−1.5 | y=17.62 |
| `FX_Steam_AuxTop` | x=+7.2, z=−2.6 | y=11.18 |

Для выразительного «льётся» лучше всего подходят 05/06: от них до лужи
~2.2 м, время падения ≈0.67 с. 01–04 — низкие дренажи: там уместен
короткий напор/гейзер у земли, а не длинная струя.

## Рекомендуемый вариант: лента + брызги (A+B)

### A. Меш-лента и прокрутка UV

1. На каждый патрубок собрать quad-strip (6–8 сегментов) от устья до
   точки удара. Ширина 0.35 м для 05/06 и 0.20 м для 01–04; лёгкая
   парабола наружу (0.10–0.15 м в середине), чтобы струя не была линейкой.
2. Материал URP: `Surface Type = Transparent`, `Blend = Alpha`,
   `Cull = Off`, `ZWrite = Off`, `Queue = 3000`. База — холодный
   серо-зелёный (0.55, 0.72, 0.70), Smoothness 0.85.
3. Текстура: серо-белый шум/пена, Tiling (1, 3), Panner по V
   со скоростью −2.0…−2.6 (сверху вниз). Альфа: 0.65–0.8 у устья,
   рваная к низу, чтобы струя не выглядела стеклянной палкой.
4. Скрипт `WaterFallRibbon` (один на патрубок): строит меш в `Awake`
   из `outlet`/`impact`, каждый кадр двигает `_BaseMap_ST`/offset
   (или `MaterialPropertyBlock`). Никаких коллайдеров.
5. Дешёвый вариант без скрипта: статичная лента в Blender + шейдер
   с `_Time` и Panner; но тогда ширина/парабола не настраиваются.

### B. Particle System (Shuriken) для брызг

- Основная струя (опционально, если ленты мало): rate 60–90/с,
  lifetime 0.5–0.7 с, start speed 0.2–0.5 вниз, gravity 9.81,
  size 0.03–0.08, Stretched Billboard length 3, max 200,
  Simulation Space = World, Culling = Automatic.
- Всплеск у лужи: rate 25–40/с, lifetime 0.35–0.5 с,
  start speed 0.6–1.4 вверх, конус 25°, size 0.02–0.05,
  gravity 9.81, max 120. Отдельный эмиттер на каждую лужу.
- Столкновение: одна плоскость на высоте лужи (Collision Module,
  Plane) или kill-плоскость; без Rigidbody.

Итог A+B: 6 лент + 6 всплесков ≈ несколько draw call, < 1 000 частиц,
не зависит от физики и сети. Для пара на `FX_Steam_*` — отдельный
лёгкий Shuriken (rate 12–20/с, lifetime 3–5 с, size 0.6→2.5,
подъём 1.2–2.0 м/с, цвет белый, alpha 0.25).

## Альтернативы

- **Только Shuriken**: проще, но струя читается как капли, а не поток;
  держать плотность 80–120/с и Stretch 3–4.
- **VFX Graph**: лучший вариант для 6 сливов + пены + брызг на GPU,
  но для одной машины это лишняя сложность; брать, если таких
  сооружений будет много и нужен общий пул.
- **Шейдерная «гильза»**: цилиндр вокруг устья с прокруткой альфы/шума;
  самый дешёвый, но не даёт свободного падения — только для низких
  дренажей 01–04.

## Интеграция и бюджет

- Всё клиентское: не добавлять `NetworkObject`, коллайдеры, Rigidbody,
  не включать в сейв. Вода не должна влиять на навигацию/игрока.
- Общий материал на все ленты + `MaterialPropertyBlock` для фазы,
  либо один Shader Graph с `_Time`; не создавать по материалу на кадр.
- Отключать VFX по дистанции 80–100 м (LODGroup или маленький
  `DistanceCuller`), чтобы не платить за 6 систем вдали.
- Петля `WaterPurifier_Water_Loop` уже привязана к фильтровому крылу;
  при желании её громкость можно модулировать состоянием заслонок
  (`WaterPurifierMechanism.DamperClosed`).

## Если нужен именно Animator-клип

Сейчас вращение — компонент `WaterPurifierMechanism` (RPM/разгон/фазы),
это дешевле Animator и позволяет менять скорость из событий. Если нужен
именно `AnimationClip` для кинематика, его можно добавить отдельным
слоем/контроллером, но тогда `WaterPurifierMechanism` на это время
нужно выключить, чтобы роторы не вращались дважды.
