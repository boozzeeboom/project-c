# T-LIFE50 — отчёт

## Что сделано
- 50 сооружений жизнеобеспечения в стилистике steampunk/dieselpunk:
  ветрозащита (8), тепло и котельные (14), вода (8), воздух (6),
  энергия (7), убежища и быт (7). Масштабы: локальные 2.6–21 м,
  районные 16–31 м, глобальные 40–69 м.
- Blender-генератор `Tools/Blender/LifeSupport/build_life_support.py`:
  параметрический кит (фундаменты, каркасы, кровли с фронтонами, дымоходы,
  резервуары, лестницы, ограждения, трубопроводы, шкалы, вентили, лампы)
  и 50 рецептов. Статика слита по (группа, материал), движимые части —
  отдельные меши с пивотами, FX-анкоры — пустыми `FX_*`.
- Шесть FBX по категориям: `Assets/_Project/Art/Models/Stations/LifeSupport/LS_<CAT>.fbx`.
- 50 префабов: `Assets/_Project/Prefabs/Stations/LifeSupport/<Name>_01.prefab`.
- 18 процедурных звуков: `Assets/_Project/Resources/Audio/Machines/LifeSupport`.
- 18 процедурных вариантов материалов `M_LS_*`: `Assets/_Project/Materials/LifeSupport`.

## Сборка
Меню Unity:
1. `ProjectC/Stations/Life Support/1. Generate Procedural Audio`
2. `ProjectC/Stations/Life Support/2. Verify Audio`
3. `ProjectC/Stations/Life Support/3. Import FBX & Build Prefabs`
4. `ProjectC/Stations/Life Support/4. Validate Prefabs`
5. `ProjectC/Stations/Life Support/5. Build All (Audio + Prefabs)`

## Движимые части
Имена в FBX: `_Rotor_##` (вентиляторы, маховики, шнеки, турбины, маяк),
`_Damper_##` (заслонки на шарнире), `_Piston_##` (штоки насосов),
`_Slide_##` (сдвижные ворота и воздушные шлюзы). Пивоты запечены в Blender.
`LifeSupportMechanism` сам разгоняет роторы, качает заслонки, двигает штоки и
створки; направление открытия заслонок выбирается от центра сооружения.
Всего 101 движимый узел.

## Звук и VFX
- 9 петель: котельная, дизель, вентилятор, турбина, насос, пар, вода,
  электрический гул, ветер. 9 акцентов: клапаны, сброс пара, скрип,
  храповик, запуск, сирена, искры, уголь.
- Профили по типу сооружения; все источники 3D, линейный спад,
  minDistance 1.5–3.6 м, maxDistance 18–42 м, акценты играют только
  в радиусе слышимости.
- VFX из анкоров: `FX_Steam`, `FX_Smoke`, `FX_Heat`, `FX_Spark`, `FX_Dust`,
  `FX_Water`, `FX_Ember`; материалы `M_VEIL_Smoke` и `M_AIRP_VFX_AirPuff`.

## Проверка
- Blender: 50/50 моделей, у всех `min z` в пределах ±0.06 м и все движимые
  части пересекаются с креплением (зазор 0.00 м). 101 движимый узел.
- Unity: 50/50 префабов, у каждого непустые материалы, аудио-клипы и
  источники, минимум одна VFX-система и коллайдеры. Ошибок валидации нет.
- Play Mode и скриншоты не запускались — по правилам проекта это делает
  пользователь.

## Ручная проверка
1. Console → 0 errors.
2. Открыть любой префаб из `Prefabs/Stations/LifeSupport`, нажать Play:
   роторы/заслонки/штоки/створки должны двигаться, у сооружения слышны
   петли и редкие акценты, из анкоров идёт пар/дым/пыль/искры.
3. Проверить 2–3 префаба разного масштаба: `HTR_BoilerHouse_Small_01`,
   `WAT_WaterTower_Mega_01`, `WSP_AeroSpike_01`.

## Хранение
FBX, префабы, WAV и Blender-кит лежат в штатных папках проекта (`Art/Models`,
`Prefabs`, `Resources/Audio`, `Tools/Blender`) и по правилам репозитория не
попадают в Git (`*.prefab`, `*.wav`, `*.meta`, `Assets/_Project/Art/*`,
`Tools/Blender/*`). В коммит входят код, процедурные материалы `M_LS_*` и эта
документация; ассеты пересобираются меню `ProjectC/Stations/Life Support`.
