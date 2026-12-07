# T-COMMT10 — Communication towers (10 variants)

Дата: 2026-12-07. Статус: ассеты и код собраны, Play Mode проверяет пользователь.

## Задача

10 разных башен связи большого масштаба в стиле steampunk + dieselpunk:
сооружения с процедурными материалами проекта, отдельными вращающимися узлами,
ближним звуком и сигнальными лампами разных цветов. Плюс генеративная раскладка
по возвышенностям террейна с LOD и учётом Floating Origin.

## Башни

Все высоты/габариты — метры, из фактического FBX. LOD0 — статический Body +
отдельные Rotor-объекты; LOD1 — decimate 42%; LOD2 — ручной силуэт ~168 трис.

| # | Имя | Высота | Габарит XZ | Подвижные узлы |
|---|---|---:|---:|---|
| 01 | Lattice Sentinel | 127.6 | 52.2 | антенный стек (5 rpm), 2 вентилятора |
| 02 | Boiler Relay | 110.6 | 48.0 | тарелка на погоне (1.6 rpm), вентилятор |
| 03 | Derrick Array | 101.3 | 31.5 | качающийся horn-yoke (4 rpm), анемометр |
| 04 | Quadpod Modern | 142.0 | 56.0 | радарный барабан (8 rpm), анемометр |
| 05 | Telescope Stack | 150.9 | 95.6 | кольцевая антенна (3.2 rpm) |
| 06 | Diesel Bastion | 92.0 | 52.4 | тарелка на погоне, 2 вентилятора |
| 07 | Suspended Gondola | 116.9 | 55.5 | антенный крест (9 rpm), анемометр |
| 08 | Twin Horn | 97.0 | 43.5 | центральный yoke (4 rpm), 2 вентилятора |
| 09 | Guyed Spike | 163.3 | 111.8 | верхний крест (8 rpm), анемометр |
| 10 | Chimney Relay | 118.9 | 34.0 | тарелка на погоне (1.6 rpm), анемометр |

Габариты 05 и 09 включают растяжки/якоря; сама база 17–26 м в радиусе.

Дизайн: бетонный/бетонно-металлический цоколь, клёпаные пояса, решётчатые
мачты, котельные и дизельные дома, трубы, медные/латунные трубопроводы,
решётчатые площадки с ограждениями, лестницы, тарелки, барабаны, horn-рупоры,
стеклянные пояса, панельные антенны, маяки и сигнальные лампы.

## Ассеты

- Blender-генератор: `docs/dev/T-COMMTOWERS/build_comm_towers.py`
- Blender-сцена: `docs/dev/T-COMMTOWERS/CommTowers_Kit.blend`
- FBX: `Assets/_Project/Art/Models/Stations/CommTowers/FBX/CTW_CommTower_01..10.fbx`
- Префабы: `Assets/_Project/Prefabs/Stations/CommTowers/CTW_CommTower_01..10.prefab`
- Копии для спавнера: `Assets/_Project/Resources/World/CommTowers/`
- Материалы: `Assets/_Project/Materials/CommTowers/M_COMMT_Steel_Oxide.mat`,
  `M_COMMT_Steel_Painted.mat` + палитра `M_PC_*`
- Звуки: `Assets/_Project/Resources/Audio/Machines/CommTowers/` (8 WAV)
- Скрипты: `Assets/_Project/Scripts/World/CommTowers/`
- Editor: `Assets/_Project/Editor/Stations/CommTowers/`

Вращение: `CommTowerAnimator` (скриптовое, не AnimatorController). На десятках
башен это дешевле и не требует клипов на каждый вариант; ось берётся из
родительского пространства, базовая поза — из FBX (`-90° X` у мешей).

Звук: `CommTowerAudio` — 3 петли (электрический гул, дизель только у 02/06/10,
сервоприводы) + 5 акцентов (реле, горн, пар, скрип мачты, радиопомехи). Источники
пространственные, linear rolloff, 5–130 м; у каждого клипа свой pitch/phase.

Лампы: `CommTowerLights` — красный маяк мигает, янтарные «дышат», зелёные горят
ровно, циановые пульсируют. Цвет пишется в `_Glow_Color`/`_Core_Color`
через MaterialPropertyBlock, поэтому материал общий. Реальных Point Light нет:
эмиссия + bloom, чтобы 24 башни не добавляли полсотни источников света.

## LOD

LODGroup на корне префаба, screen-relative высоты:

| Уровень | Порог | Что видно |
|---|---:|---|
| LOD0 | 0.160 | полный Body + вращающиеся узлы |
| LOD1 | 0.052 | decimate-копия (2.1–6.2k трис) |
| LOD2 | 0.018 | ручной силуэт (~168 трис) |
| cull | 0.006 | ничего |

Для башни 120 м при FOV 60 это примерно: LOD0 до ~650 м, LOD1 до ~2 км,
LOD2 до ~6 км, cull ~18 км. Дальше `animateDistance = 1600 м` узлы не крутятся,
`CommTowerLights` не обновляет лампы дальше 1500 м, акценты звука не планируются
дальше 260 м.

## Генеративный спавн

- `CommTowerWorldConfig` в `Resources/World/CommTowers/CommTowerWorldConfig.asset`
- Сид `20261207`, шаг скана 700 м, до 24 башен, интервал 3200 м.
- Пик: локальный максимум в окне 2 ячейки, превышение над кольцом 3 ячейки
  ≥ 80 м, высота ≥ 900 м, уклон пятна (R=34 м) ≤ 0.30.
- `CommTowerSiteScanner` — чистая функция, детерминированный RNG ячейки.
- `CommTowerWorldSpawner` сам цепляется после загрузки `WorldScene_0_0`
  (`RuntimeInitializeOnLoadMethod` + `sceneLoaded`), создаёт контейнер
  `RuntimeCommTowers` под `WorldRoot_0_0` и ставит префабы из Resources.
- Floating Origin: контейнер — ребёнок `WorldRoot_0_0`, позиции хранятся в
  локальных координатах; мировые `Vector3` между кадрами не кэшируются.
- Сеть: контент без `NetworkObject` — маркеры/каталог/digest пилота не нужны
  (§3.1 пайплайна FO).
- На склоне под пятном строится бетонный `FoundationSkirt` по перепаду рельефа,
  материал — бетон/ржавчина самого префаба. Ширина цоколя берётся из
  `CommTowerFootprint.Radius` (24/24/15.5/28/17/22/26/21/12/17 м): полный
  габарит с растяжками у 05/09 дал бы плиту 100+ м.

## Меню

`ProjectC/Stations/Comm Towers/`:

- `0. Build All (Audio + Prefabs + Resources)`
- `1. Import FBX & Build Prefabs`
- `1b. Rebuild Material Variants`
- `2. Build Procedural SFX` / `2b. Verify Procedural SFX`
- `3. Sync Resources`
- `4. Validate Prefabs`
- `5. Preview Spawn Sites` — 24 DontSave-объекта в открытой `WorldScene_0_0`
- `5b. Clear Site Preview`

## Проверка (пользователь)

1. Console → 0 errors; `ProjectC/Stations/Comm Towers/4. Validate Prefabs`.
2. `5. Preview Spawn Sites` — посмотреть 24 башни на пиках в Scene view,
   затем `5b. Clear Site Preview` (сцена не сохраняется, DontSave).
3. Play Mode на `BootstrapScene` → должна загрузиться `WorldScene_0_0`,
   в консоли `[CommTowers] Скан ... ставлю 24`.
4. Подойти к башне: вращаются тарелка/барабан/вентиляторы; слышны гул, реле,
   горн; маяк мигает красным, янтарные/зелёные/циановые лампы светятся.
5. Уйти на 2+ км: башня должна перейти в упрощённый LOD, на 6+ км — исчезнуть.
6. F8/F9 — башни едут вместе с миром, в консоли 0 errors.

## Не сделано / ограничения

- Play Mode и скриншоты не запускались (правило проекта) — runtime-проверка за
  пользователем.
- Башни постоянные (не стримятся по дистанции): это наземные ориентиры;
  нагрузку снимают LODGroup и дистанционные пороги скриптов.
- Свет ламп — эмиссивный (bloom), без реальных Point Light.
- Один общий набор из 8 звуков на все башни; дизель включён у 3 вариантов.
