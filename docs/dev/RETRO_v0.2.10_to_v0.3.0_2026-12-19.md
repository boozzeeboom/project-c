# Ретроспектива: v0.2.10 → v0.3.0

**Период:** 26.11.2026 → 19.12.2026 (23 суток)
**Начало:** `8c19df5cd` (version changes 0.2.10 - global optimisation, 2026-11-26 10:25 +0500)
**Конец:** `28376eae0` (HEAD, 0.3.0 version change, 2026-12-19 09:20 +0500)
**Коммитов в диапазоне:** **623** (один автор)
**Файлов изменено:** **18 135** (A 17 433 / M 663 / D 53); **+2 354 331 / −1 747 751** строк — из них 1 745 870 удалений это вынос `WorldScene_0_0.unity` из git
**Маркеры версий:** `0.2.10` (`8c19df5cd`) → `0.2.35` (`8979eab48`, 03.12, 136 коммитов) → `0.2.60` (`d68782181`, 10.12, 212) → `0.2.95` (`e8e28d2c5`, 19.12 01:03, 264) → **`0.3.0`** (`28376eae0`, 19.12 09:20, 11)
**Маркер версии в сцене:** `BootstrapScene.unity` → `versionText = 0.3.0` (синхронизирован); в `ProjectSettings.bundleVersion` — всё ещё `0.1.0` (рассинхрон)
**Сгенерировано:** 19.12.2026, по `git log 8c19df5cd..28376eae0` + `git diff --stat/numstat/name-status` + системным докам и журналам в `docs/`.
**Компаньоны этого отчёта:** `docs/dev/PROJECT_STATE_v0.3.0_2026-12-19.md` (что есть на 0.3.0 по всему проекту), `docs/MMO_Development_Plan.md`, `README.md`, `docs/changelogs.md`.

> **Как проверялось.** Проект не изменялся, Unity и Play Mode не запускались (правило `manual-playtest-only`). Все runtime-утверждения ниже — из коммитов/доков; где написано «NOT RUN» — проверка осталась за владельцем.

---

## 1. Метрики

| Метрика | Значение |
|---|---|
| **Коммитов** | **623** (`git rev-list --count 8c19df5cd..28376eae0`) |
| **Дней / автор** | 23 суток / 1 (Indeed) |
| **Файлов изменено** | **18 135** (A 17 433 / M 663 / D 53) |
| **Строк** | **+2 354 331 / −1 747 751** (без удаления сцены из git: ≈ +2 354 331 / −1 900) |
| **C# в диапазоне** | **649** затронуто: 338 новых, 310 изменённых, 1 удалён; **+162 182 / −9 139** |
| **C# на HEAD** | `Assets` — 1 348 файлов (в `_Project` — 1 219: 873 runtime / 346 editor, ~346 тыс. непустых строк) |
| **Документация** | **353 новых `.md`** (+57 895 строк), 68 изменённых, 26 удалённых; всего новых файлов в `docs/` — **522** (+59 `.py`, 71 `.csv`, 25 `.json`, 6 `.ps1`, 6 `.blend`) |
| **Новый контент** | 3 354 рецепта, 1 703+ предмета (2 026 ItemData всего), 907 квестов (900 в пуле), 1 134 NPC, 1 132 диалога, 60 префабов `FARM_GEN`, 22 чанка кабелей, 572 аудиоклипа (555 в `_Project`) |
| **Пики активности** | 12.12 — **86** коммитов, 07.12 — 72, 11.12 — 67; 16–17.12 — без коммитов |

### 1.1 Коммиты по сегментам версий

| Сегмент | Коммитов | Файлов | A / M / D | Insertions / Deletions | C# (A/M/D) | Новых `.md` |
|---|---:|---:|---|---|---|---|
| **S1** 0.2.10→0.2.35 (26.11–03.12) | 136 | 1 548 | 1 179 / 344 / 26 | +278 859 / −10 855 | 82 / 144 / 0 | 83 |
| **S2** 0.2.35→0.2.60 (03.12–10.12) | 212 | 2 293 | 1 804 / 483 / 7 | +404 093 / −1 779 215* | 178 / 191 / 0 | 90 |
| **S3** 0.2.60→0.2.95 (10.12–19.12 01:03) | 264 | 15 155 | 14 430 / 710 / 25 | +1 749 912 / −14 090 | 76 / 212 / 1 | 178 |
| **S4** 0.2.95→0.3.0 (19.12 01:03–09:20) | 11 | 80 | 25 / 55 / 0 | +3 873 / −447 | 2 / 14 / 0 | 2 |
| **Итого (endpoint diff)** | **623** | **18 135** | **17 433 / 663 / 53** | **+2 354 331 / −1 747 751** | **338 / 310 / 1** | **353** |

\* 1 745 870 из 1 779 215 удалений S2 — удаление `Assets/_Project/Scenes/World/WorldScene_0_0.unity` из git (файл > 100 МБ, лимит GitHub; 11.12 сцена добавлена в `.gitignore`, осталась локально + в Lore VCS/бэкапах).

### 1.2 Темы периода (623 коммита по группам)

| # | Тема | Коммитов | Сегменты |
|---|---|---:|---|
| 1 | **T-GT01** — крафт/рецепты/предметы/знания + CN↔крафт | **88** | S2 12, S3 76 |
| 2 | **T-VOX*** — воксельная шахта | **41** | S3 41 |
| 3 | **Market/Contracts/Repair/Dialog/Craft × Cloud Navigator** (MCN/RCN/DCN/CN/CN-EQUIP) | **42** | S3 42 |
| 4 | **T-PERF26–70** — производительность, LOD, загрузка, выход из Play | **43** | S1 15, S2 17, S3 11 |
| 5 | **T-SOUND01–18** — звуковая система мира | **38** | S1 29, S2 6, S3 3 |
| 6 | **Корабли/модули/ALT/связь/паром/пады** (FLIGHT/MOD05–07/MODQ01/COMM/CAPTAIN/GIGANT/ENG03/PAROM/DOCKPAD/ALT) | **37** | S1 20, S2 9, S3 8 |
| 7 | **Станции и пром-арт** (VEIL/FACTORY/WINDMILL/AIRP/WTRP/WST/SATD/LIFE50/DOCKCRANE/COMMT10/STLOD/пропсы/FARMLIGHT01) | **31** | S2 30, S4 1 |
| 8 | **Фермы и Гималаи** (FARMPARTS/FARMGEN01–07/HIMALAYA01/SUPPORT-TRUSS01/NAV-MEGAFARM/FARM-NPC/STRUCT) | **31** | S1 2, S2 15, S3 14 |
| 9 | **NPC-джиттер / Floating Origin / навигация NPC-кораблей** | **31** | S1 21, S2 8, S3 2 |
| 10 | **NPC: торговцы, кузнецы, квесты/диалоги, вариации** | **27** | S1 9, S2 15, S3 3 |
| 11 | **Облака/атмосфера/луна/созвездия/снег/ветер/проц. контент** | **26** | S1 5, S2 21 |
| 12 | **Экипировка/броня/оружие/визуал предметов** (ARM/WPN/ITEM-VIS) | **21** | S1 18, S2 3 |
| 13 | **Провода/кабели и арки заборов** (WIRE01, FENCE-ARCH) | **20** | S1 2, S2 12, S4 6 |
| 14 | **Инфра/редактор/прочее** (version change, INFRA, gitignore) | **20** | S1 5, S2 12, S3 2, S4 1 |
| 15 | **Steamworks + StwFill** (паровой квартал PRIMUM) | **18** | S2 18 |
| 16 | **T-UI22 Liquid Cloud** (единый стиль всех меню) | **17** | S3 17 |
| 17 | **Экономика и контракты** (ECON/CON/MKT-PRICE) | **16** | S2 4, S3 12 |
| 18 | **Бой/знания E2E** (T-CB20, T-QKN01, T-KNFACT01) | **14** | S3 14 |
| 19 | **Наземная шахта** (MINE-REV01, MINE-GEN01/02/02a/02b) | **9** | S2 6, S4 3 |
| 20 | **Прочий UI** (UI18/19/20/21/23) | **8** | S1 2, S2 4, S3 2 |
| 21 | **Глобальная вода** (T-WATER01–06) | **8** | S3 8 |
| 22 | **Компаньоны** (COMP01–03) | **7** | S2 7 |
| 23 | **Stats-rev01 + 50 социальных навыков** | **7** | S2 7 |
| 24 | **Админ-панель** (ADM-10…14) | **6** | S1 3, S2 2, S3 1 |
| 25 | **Чистка консоли** (T-CONSOLE01) | **6** | S3 6 |
| 26 | **Загрузка/меню** (LOAD02/03) | **5** | S1 5 |
| 27 | **Ревью мультиплеера T-MPREV01** (только доки) | **1** | S3 1 |
| 28 | **CN-инвентарь** (drag/equip/unequip/внешность) | **5** | S2 4, S3 1 |

**Вывод одной строкой.** Период — не «только арт кораблей и окружения», как обещала старая карта вех 0.3.0, а **крупнейший контентно-системный рывок**: переработка крафта GT01 (622 предмета / 3 308 рецептов), воксельная шахта, 900 NPC-квестов и 1 133 авторских диалога, полноценная звуковая система мира, Cloud Navigator как единый UI-хаб, экономика 2.0 с 1 000-дневной симуляцией, 59 генеративных ферм в Гималаях, Steamworks-квартал, глобальная вода, плюс программа производительности T-PERF26–70. Почти всё новое — **«код готов, Compile 0, Play Mode NOT RUN»** (проверка за владельцем); мультиплеерные блокеры (T-MPREV01) остались неисправленными.

---

## 2. Что сделали — по направлениям

### 2.1 T-GT01 — переработка крафта и предметной базы (88 коммитов, главный блок)

**Зачем.** Заменить прежний MVP-крафт (3 легаси-рецепта, 2 станции) индустриальной системой в духе GregTech 6.17.06: сотни предметов, тысячи рецептов, многостадийные цепочки, химия, знания-чертежи.

**Что сделано.**
- **Спека и каталоги** (`docs/dev/gtnh/` — 59 файлов; `docs/dev/T-GT01_*` ~30 файлов): фаза A — 1 319 рецептов, фаза B — 5 319, B2 — 960; калибровка INT-скоринга; итог — **622 GT-предмета и 3 308 рецептов** (3 306 GT + 46 легаси; 3 353 ассета рецептов).
- **Станции:** `StationType` расширен append-only (6–12): `Crusher`, `Smelter`, `FormingPress`, `Lathe`, `Wiremill`, `Assembler`, `ChemicalReactor` (всего 13 конфигов: 6 легаси + 7 GT). Собраны 3D-модели/префабы 7 станций с MECH-частями; 7 GT-станций поставлены у мастерской Миры (`STW_11_MACHINE_WORKSHOP`).
- **Рецепты:** батчи 2–5 (409/2 927 → molten-носители и IL-тиры → химия 125 рецептов на `ChemicalReactor` → унификация → OR-слоты (ИЛИ) 66 рецептов/3 135 → ANY-альтернативы), 16 рецептов плат, 42 Food-предмета перетипизированы, 167 сирот закрыты.
- **Знания:** все GT-рецепты закрыты знаниями `gt_<станция>`; 7 чертежей-предметов (Tech/Book, 500–2 000 CR) — в рынке PRIMIUM и квесте Игнатия; батч-персист знаний (LT 2 327 рецептов, CR 117); обход Игнатия `all/*` отключён.
- **UI крафта:** one-screen окно (зоны «Имею / выходы / вариант / шаги / полоса цепочки»), браузер рецептов с поиском/фильтрами/группировкой, карточка «как сделать / где используется», дерево цепочки цели, `CnTip`, состояния/CTA/R/U, без emoji; интеграция CN↔крафт (курс «Крафт», диплинки к столам/карте, чипы станций, R в багаже).
- **Реестр/иконки/цены:** `ItemRegistry` 1 915/1 915 (затем 1 916 с квестовыми), 34 новые иконки `PF_Item_*`, 1 627 предметов с иконками, append-id до 2954+, 22 308 ассетов force-add в git.
- **Пайплайн/ревью:** `CraftingContentBuilder`, `GT01PilotContentBuilder`, `RecipeAuditAndRepair`, `CraftingStationPrefabBuilder`, `AssignCraftingStationAudio`; ревью 5 отчётов, R1-закрытие (`T-GT01_R1_CLOSEOUT.md`), 622/622 достижимость, GT во фронтенде — 0.

**Файлы:** `Scripts/Crafting/**` (21 `.cs`, 7 606 строк; `CraftingWindow.cs` +2 431/−312, `CraftingQualityEngine.cs` 495, `CraftingStationAudio.cs` 333, `StationMechanismAnimator.cs` 145, `CraftingTip.cs` 220), `Editor/Crafting/**` (5 файлов, 2 725 строк), `Resources/Crafting/Recipes` (3 353), `Trade/Data/Items` (+138), `Trade/Data/Markets` (+61).

**Открытые хвосты:** ручная проверка в Play Mode (расстановка 7 станций, Bake Pilot Catalog, F8/F9, MECH-анимация, путь новичка Игнатий → чертёж CR → дробилка → слиток/пластина → жилы Sn/Pb/Si/W/C/NaCl/Water → пар → химия); INT-пейсинг вживую не тестировался; skill-гейт крафта — Phase 2 (заглушка: все рецепты 0, гейт только INT); 58 рецептов с дублями выходов в спеке; 21 старый предмет компаньонов без `visualPrefab`; архивный стенд в сцене ссылается на удалённые легаси-рецепты; генераторы спеки в temp не починены; `.meta` почти не трекаются (чистый клон требует сборки из CSV/билдеров).

### 2.2 Воксельная шахта T-VOX00…38 (41 коммит, 14–19.12)

**Что сделано.** Отдельная портальная сцена `MineScene_0_0` (вне сетки 6×4), «нижний мир того же XZ»: пара порталов по `pairId`, вход у Миры в `WorldScene_0_0`; общий мир на сервере (один seed + журнал дельт), late-join = seed + снапшот; блок 1×1×1 м, чанк 16³.
- **Ядро** (`Scripts/World/VoxelMine/Core/` 9 файлов / 2 204 строки): детерминированный потенциал, GT-жилы (жилы v2: 20 сидов, 12 руд на ≥95% миров, 10 активных defId + 3 выключенных, камни-индикаторы), reveal-карта, обвалы, балки, `VoxelHash`, `VoxelShape`, `VoxelLight` (0..15), `VoxelBeamSnap`; harness ALL PASS.
- **Unity-слой** (`Scripts/World/VoxelMine/` 17 файлов / 7 218 строк): `VoxelMineWorldView` 2 198, `MinePortalService` 1 510, `VoxelWorldHost` 1 087 (NetworkObject: журнал+seq, серверная валидация копки/балок/модулей, дропы, broadcast, late-join снапшот), `VoxelMineLighting` 607, `VoxelMineBlockFx` 541, `VoxelMesher` 246, `VoxelMineSaveStore` 226 (`VoxelMine.json` v2), `VoxelMineSfx` и др.; mine-режим `SpringArmCamera` (игнор воксель-чанков, cap 2.8 м).
- **Геймплей:** hold-копка с видимым прогрессом (контур/заливка `VoxelBreakOverlay.shader`, VFX разрушения и засасывания), формы клетки (Full / BeamX/Y/Z / Slab / Corner, R-цикл, авто-ориентация, снаппинг к торцам), mesh-модули (Ящик, Бочка, Рельсы 4 м, Упор рельсов; `anchor + footprint`, сейв v2), обвалы и балки.
- **Свет/атмосфера:** тёмная шахта (SSAO-рендерер `ProjectC_URP_Renderer_Mine`, ambient/fog, без солнца), карманный свет, `lightProfile`-предметы «Каска с фонарём» (id 2955) и «Поясной фонарь» (id 2956), свет по вокселям + emissive-руды, пул 4 point-света; предмет «Камень» (id 2954, `PF_Item_Stone`, `VoxelStone.mat`).
- **Звук:** `VoxelMineSfx` + `GatherSfxController` — звуки по материалам, сухие удары, 10 отдельных `Gather_Break_*`, частицы по типу блока, подсказки `HintMode.Mine`, ползунок `voxelMineVolume` в F11.
- **Персистентность/респавн:** `VoxelMine.json` (дельты, формы, модули, контекст игрока `LocationContext=Mine`, `minePairId`, `mineLocalPose`), респавн у mine-якоря, снос сейва из главного меню/F12 (`Wipe: Шахта`), co-shift `MineScene_0_0` как участника FO-транзакции (`T-VOX11`), регистрация в FO-каталоге (2 записи: всего 313).

**Инциденты/фиксы:** краш `initial_scene_set_changed` (предзагрузка сцены до `TryPrepare`), двойной `RegisterFrame(2)` из-за общей `PhysicsScene` (отмена перепривязки фрейма), Y=4876 при респавне (относительное смещение), `NgoMetricsCollector`-дубли роняли FO-транзакцию (индексный суффикс id), `VoxelWorldHost` не спавнился как Unmanaged → `SceneNetworkObject`/SceneOwned, `parent_not_registered` у хоста.

**Статус:** **Play Mode NOT RUN**; релизный гейт 0.3.0 — до `T-VOX10` (подтверждение портала) и `T-VOX11` (co-shift) шахта dormant (`MineScene` не в билде/выключена); открыты `T-VOX20d` (хост-путь), `T-VOX33` (перф-замеры в Standalone), `T-VOX34` (финальные доки/приёмка); `T-VOX30b` (атлас) отменён владельцем, AO через SSAO в `T-VOX38`; электрика шахты `T-VOX40–45` — после 0.3.x. Доки: `docs/world/voxel_mine/` (9 md).

### 2.3 Облака v4 → 3.5 и атмосфера (T-CLOUD52–65, 26+ коммитов)

- **T-CLOUD52–55c:** реконструкция облаков — шум, half-res, история глубины, локальный след; убран мерцающий джиттер (54 — статический), **градиентные облака** вместо однотонного белого (`T-CLOUD55/55c`, холодный ambient + тёплое солнце, градиентный шейдер ближних облаков, `CloudSphere`).
- **T-CLOUD60–65 (3.5):** рефакторинг штормов — автоспавн вокруг игрока, keep-out от рынков, молнии, турбулентность, FBM+seed, дальний LOD без «этажерки»; шторм появляется **ростом геометрии** (стартовый масштаб 0.07, время роста 16 с, стаггер 7 с), а не фейдом плотности.
- **Луна T-MOON01:** `MoonController` + `MoonSkyRenderFeature` (проход после пост-обработки, окклюзия по глубине, следует за камерой игрока, фазы по календарю, `MoonLunarPhase.shader`).
- **Созвездия T-CONST01:** рефакторинг неба (`RebuildSkyDome`), навык «Звёздочёт» (соц-ветка Stargazer).
- **Снег T-SNOW01/02:** процедурный снег от температуры/сезона (`SnowAccumulationController`, 10 Гц), `SnowOcclusionMap` (под крышами/в помещениях не копится), `SnowOverlayRenderFeature`.
- **Ветер T-WIND04:** `WindVisualStreaks` — процедурные штрихи/пылинки вокруг камеры, сила от скорости ветра, городской демпфинг.
- **Статус:** Compile/шейдеры 24/24; визуальная приёмка части этапов v4/GPU-замеры/Play Mode — за пользователем (NOT RUN).

### 2.4 Звуковая система T-SOUND01–18 (38 коммитов, 29.11–12.12)

**Архитектура.** `ProjectMixer` (Master / Music / SFX / Voice / UI) + `AudioMixProfile` + `AudioMixRouter`/`AudioMixDefaultsApplier`; `AudioListener` на камере игрока (самовосстанавливающийся); `WorldAmbienceDirector`, `WorldSfxPool`/`WorldOneShotBudget`, `AmbientBed/Zone`, `CrowdBarkEmitter`, `FarmBarkEmitter`, `PortDispatcher`, `CityLifeAudio`, `DistantMetalAudio`, `DistantMusicDirector`, `ShipFlyoverAudio`, `ShipAntiGravityAudio`, `FootstepAudioController`, `GatherSfxController`, `PlayerVocalAudio`, `ShipAltitudeAudio`, `AudioShutdownGuard`, `RuntimeAudioTuner` (F11).

**Что появилось:** шаги по поверхностям и костям стоп (фазы анимации, lowpass); карта звука мира (город/порт/ветер/пролетающие корабли/двигатели); 120 реплик толпы (10 голосов × 30 нарезок × 80 вариантов), 26 линий диспетчера порта; многоязычные голоса города и ферм; музыка меню и дальняя музыка мира; дальний металл (2 банка × 24 клипа); звуки персонажа (прыжок, дыхание, удары, урон, смерть, M/F голоса); высотные предупреждения корабля и голос ИИ; звуки станций (9 множителей GlobalVolume в F11, профиль/пресет, автосейв); F11-тюнер всех слоёв с пресетами и VU-метром; нормализация LUFS; 495 клипов в `Resources/Audio` + 60 клипов компаньонов (572 в `Assets`).

**Оптимизация:** T-PERF70 — `Resources.LoadAsync` по 2 клипа/кадр, `LoadAudioData`, Loaded-гард `PlayOneShot`, дистанционный гейт 8 классов звука, жизненный цикл директора; `AudioShutdownGuard` (Stop при выходе из Play).

**Статус:** Compile 0; **Play Mode NOT RUN** по всем T-SOUND*. Доки: `docs/world/sound/` (15 md + tools + `voices/lines.csv`).

### 2.5 Cloud Navigator: единый UI-хаб и интеграции (T-UI22 + MCN/RCN/DCN/CN)

- **Cloudy Navigator (CN)** — Aura-мод `Assets/Aura/Mods/ProjectCCloudyNavigator` (44 файла): главный экран, станция (персонаж/экипировка/багаж), секции: Карта, Атлас связей, Навыки (SkillTree + Social), Рынок, Ремонт, Диалог, Крафт, Журнал квестов, Корабль, Календарь, Кастомизация, Роза течений. После `T-UI22 S6/S7` — **CN на клавише `P`**, легаси `CharacterWindow` выключено (`LegacyCharacterWindowEnabled=false`).
- **T-UI19/20:** атлас связей (граф на `MeasuredTextSize`, без HTML), «жидкое облако» (анимация фона, вуаль вместо blur, облачные фоны, hover, адаптив 1280×720), «Роза течений», трассировка связей, прямые жесты.
- **T-MCN01–03 — рынок/контракты в CN (21 коммит):** секция «Рынок» в CN, единый экран маркета в три колонки без вкладок (поиск, сегмент Купить/Продать, чипы фильтров, карточка товара/контракта, анимации); проекция в `CnDataFeed`; диплинки в обе стороны; бюджет RPC-снапшотов 64 КБ; `distanceKm`, `tradeMode/allowBuy/allowSell`, фракционные standing-цены; sell-кламп арбитража, effective-цены, парсинг `contractId`, baseline при активации, квест-цели/предусловия по контрактам (`CompleteContract`/`AcceptContract`), долг/расписка в UI, свежесть снимков. `CnMarketPanel.cs` 606.
- **T-DCN01 — диалог в CN (10 коммитов):** секция «Диалог», взаимоисключение с CN, серверный контекст NPC (портрет/имя/роль/фракция), контекстная рамка NPC, робастность сериализации, фикс `OverflowException` снимка магазина Миры (лимит RPC 64 КБ), полный редизайн окна диалога (`CnDialogPanel.cs` 451).
- **T-RCN01/02 — ремонт в CN (11 коммитов):** секция «Ремонт», единый экран ремонта, проекции дока/действий, переходы Журнал/Навыки/Корабль ↔ Ремонт, R2-фиксы (позиция пилота, гейты, пре-чек кредитов, hull из телеметрии), E2E-ревью (`CnRepairPanel.cs` 574, `RepairTip.cs` 221).
- **T-CN01 / CN↔крафт:** курс «Крафт», поиск рецептов, диплинки к столам/карте, обратные переходы, лента цели крафта, чипы станций, R в багаже, FocusWorld карты.
- **CN-инвентарь:** drag&drop (`CnItemDrag.cs` 732), экипировка драгом/двойным кликом с заменой, сравнение предметов (`CnItemCompare.cs` 312), снятие (драг, ПКМ, 2×ЛКМ, меню), `T-CN-EQUIP04`/`T-CN-UNEQUIP01`, панель кастомизации (`CnCustomisationPanel.cs` 274).
- **T-UI22 «Liquid Cloud: единый стиль всех меню» (17 коммитов, S0–S7):** аудит → фокус-гарды/утечки стека/сортировка/`reduced-motion` → `LiquidGlass.cs` (стекло: гамма-вуаль + halo, без настоящего blur) → проходы всех standalone-окон (Market, Repair, Dialog, Craft, EscMenu+настройки, Chart, CommPanel, ShipCargo, InventoryWheel, ShipHud, QuestTracker, SkillTree, AltitudeUI, Customisation) → CN-панели (Market/Repair/Dialog/Craft/Bag/Skills/Rel) → токены/типсы/иконки → CN на `P`, легаси выключено; `ScaleMode 1920×1080 Match 0.5` для всех runtime-окон; `GameplayUiFont`/`UiMotion`.
- **T-UI21 / T-UI23:** `CloudToastView` + `CloudToastLane` — единая шторка тостов (9 типов уведомлений, локализация `ui.toast.*`); `PickupNotificationController/Math/Slot/RingTexture` — радиальный HUD уведомлений о подборе/списании (позиция 75%/75%, self-check 53/53).

**Статус:** Compile 0; runtime-приёмка CN/окон/тостов/радиального HUD — **NOT RUN** (за пользователем). Остатки MCN: #10 `factionRestriction` не enforced, #12 `MarketTradedEvent.ItemId=0`, #14 `QuestReward.cargoItems`/`KillEntity`-заглушка/`PlayerFaction`-условие всегда false/unlock DialogTree+Zone только лог, #15 `UIv2/Screens/Quests` — стаб без входов; DTO без версии; валидатор квестов не знает новых типов целей. T-UI22 P2-долги: CommPanel/InventoryWheel/ShipCargoConsole/QuestTracker/Keybindings/RebindPrompt/Customisation standalone; два шрифта; «настоящий blur» отклонён владельцем. SkillTree в Bootstrap — известное «визуально развалено, NOT RUN до живой сессии».

### 2.6 Бой, знания и квесты E2E (T-CB20, T-QKN01, T-KNFACT01) — 14 коммитов

- **T-CB20 S0–S6:** E2E-ревью боя/знаний перед Mixamo-вехой; серверные гейты скиллов (`learned + known + weaponMask + throwRange/NoAmmo`), `SkillVisibility`; фикс хост-self-damage; анимационный контракт (`hitMomentSeconds`, `castDurationSeconds`, `applyRootMotion`, честная `attackClipSpeed`, watchdog fallback-impact, cast VFX на clip-пути); сервер владеет hit-moment по снапшоту, бродкаст `SkillCastStarted` всем, презентация не-owner, `skillId` в `DamageResultDto`; UX CN — тосты Learn/Forget/отказов, промах-цифры, E=Interact / Tab=цикл / I=инвентарь, Esc-стек; RNG+тост потери знаний при смерти, `KnowledgeLossConfig` (skill=0 ADR-7), сброс `primed` при реконнекте, F12-видимость деревьев.
- **T-QKN01 R1/R1b/R2:** серверная синхронизация трекинга квестов, честные unlock знаний (bool → нет XP-фермы), тосты отказов, fallback-диалог без stale-кэша, broadcast наград, optional/WaitForEvent-baseline, честные стабы действий, `KnowledgeLossConfig` подключён, фокус-гарды M/P, FO-сдвиг карты/домов/циркуля, свежесть вкладки знаний.
- **T-KNFACT01:** знания о заводах VEIL (`knownFactories`, `veilfactory-{seed}-{i}-{j}`, выдача в радиусе 500 м, диалог-действие `UnlockVeilFactory=57`, подгруппа «Заводы» в CN/Атласе/P-окне, слой на карте M).
- **T-CN-EQUIP/UNEQUIP** см. 2.5.
- **Статус:** Compile 0; Play Mode NOT RUN. Отложено: маркер цели квеста на карте (DTO без позиции), hotkeys 1–9 в диалоге, перебилд шага при тике, `KillEntity`/`CargoHasItem`/`PlayerInZone`/`WasNodeVisited` (всегда false), поиск по вкладке знаний, награда в журналах, потеря знаний фракций/NPC; отложенные пункты T-CB20 (унификация кулдаунов, ресурсная цена каста, лечение, `CombatConfig`, две реализации AoE, аллокации hot-path, рефлексия `SkillsServer`, NPC-презентер, реконсиляция predicted-каста, `rangedMaxRange` для single-target без цели).

### 2.7 Stats-rev01 и 50 социальных навыков (T-STATS-REV01, T-SOC-50) — 7 коммитов

- Единый серверный расчёт эффективных STR/DEX/INT; XP за диалоги (уникальные `DialogVisitedEvent`), торговлю, крафт, добычу, пилотирование, урон/убийства; вклад: STR → maxHP и скорость добычи, DEX → шанс попадания (лук/броски), криты, кулдауны, INT → сила соц-навыков, крафт, знания, антигравий/механика; фикс бага `PlayerId==0` (хост не получал XP), фикс DEX на пароме; `SubmitJumpRpc` только после реального прыжка; отображение фактических бонусов в окнах персонажа/навыков (`docs/UI/CHARACTER_WINDOW_STATS.md`).
- **50 социальных навыков** в 5 ветках (BasicTalk, Barter, Persuasion, Leadership, Stargazer; 5 ручных + 45 ассетов), эффекты в 15 системах (StatsServer XP, QuestWorld buy/sell/rep, TradeWorld скидки/наценки, ContractWorld, KnowledgeManager ×2 INT, CraftingServer, ResourceNode, ShipController, ShipFuelSystem, ShipModuleServer, RepairManagerWindow, ShipRadioScanner, DockingServer, Companions).
- **Статус:** Compile 0; Play Mode NOT RUN; эффекты завязаны на INT-шкалу.

### 2.8 Экономика и контракты (T-MKT-PRICE01, T-ECON01–16, T-CON01/02) — 16+ коммитов

- **T-MKT-PRICE01:** канонические цены, комиссии, ассортимент PRIMUM и ферм; рынок **Free Traders** на мегаферме (скупка, контракты, доки, пады); инвариант «продажа > скупка» 113/113 у мегафермы (`docs/Markets/FARM_AND_PRIMIUM_MARKET_PRICING_T-MKT-PRICE01.md`).
- **T-ECON01–03:** аудит 143 товара / 79 рынков / 20 NPC-судов; норматив правил; автономный симулятор 1 000 дней (`docs/world/economics/tools/sim_economy.py`): baseline **−1,23 млрд CR** → tuned **+10,30 млн CR** прибыли флота (2 404 рейса, 20 судов); дробный регенерацией стока, NPC-продажи по комиссии рынка, бюджеты с сидом, price-guard, вместимости, перепись рынков/расписаний/префабов.
- **T-ECON04–16:** `distanceKm`/свежесть, `ECON05` вердикт (ферма 0_0 Crops совпадает, фантом 1_1 удалён), `ECON06` стабильный GUID кораблей (вариант A, `ShipEconomyIdPatcher.cs` на 23 корабля, без миграции старых тестовых сейвов), `ECON07` досборка рынков догруженных сцен (`sceneLoaded` + `RegisterMarkets`), `ECON08` миграция сейва markets 1→2, `ECON11` чистка сирот, `ECON16` честное превью продажи на buyAny-рынках.
- **T-CON01/02:** контракты игрока end-to-end — **72 точки** (все фермы): генерация «производитель → потребитель», дистанционный срок, миграция сейва, живой отсчёт таймера в обоих UI (эффективный остаток + schedule-тик 1 с).
- **Статус:** Python-симулятор + Edit-Mode; ручной Play-тест экономики — NOT RUN. Доки `docs/world/economics/` (17 файлов).

### 2.9 Производительность T-PERF26–70 и загрузка (43 коммита)

- **T-PERF26–39 (S1):** фиксы регрессий после 0.2.10 — спираль смерти физики, утечка палубного прокси `NpcBrain`, CCD флота, стоп 50 Гц `ContractWorld.SaveAll`, сглаживание пиков диалогов/аудио/кораблей/квестов/эмбиента/флота, фризы при беге по PRIMUM/диалогах/торговле, лидар/знания/подсветка целей, reuse NPC route probe, ранняя загрузка меню.
- **T-PERF40–56 (S2):** один `Update` на движимые части/звук Steamworks, комплексные проходы по захватам 12:49–17:47, `NonAlloc` платформы, `raycastTarget` HUD, физика 40 Гц, бюджет коллайдеров дверей по радиусу камеры, `VisibilityDirector` без `sqrt`, корабли без домов — слой 7, матрица без PRIMUM/дверей, объезд HLOD-боксов, `SetDestination` в погоне только при смещении ≥1.5 м, пики старта (yield + инкрементальный `DetailDistanceCuller`), `NavLog` без цены при выключенном логе; `T-LOD01b` (chunked ruins culling через SetActive), `T-CAM26` (фикс зума SpringArm).
- **T-PERF57–70 (S3, 15–18.12) — крупная программа:**
  - `T-PERF57`: корень долгого выхода из Play — `WorldScene_0_0.unity` 716 МБ YAML (606 МБ embedded Steel-мешей), а не `OnDestroy`.
  - `T-PERF60`: инструмент выноса встроенных мешей в ассеты (`ExtractEmbeddedMeshesTool`, 61 крупный меш; Apply за пользователем).
  - `T-PERF61/62`: пилот и батч `FarmSupportCard` — текстурные карточки опор ферм (254k→2,6k вершин; Farm_1_0 201 312→2 112; сцена 751→130 МБ после чистки сирот), `Generated/Supports` 2 276 ассетов.
  - `T-PERF63–65`: синтез по 4 субаудитам, камера-провайдер и фазы, инкрементальные бюджеты по сценам, дистанционный гейт аудио 8 классов, `SignDistanceCuller`, HLOD 1000 м, `SceneDebugHUD` off, сон `NpcBrain` >300 м, троттлинг hostile 2 Гц, откат децимации кораблей (dt), `GlobalWater` ре-резолв 1 Гц.
  - `T-PERF66/67`: бинарная сериализация 46 Rebased-мешей (1070→516 МиБ); история с `PRIMUM_CITY` — откат после `SaveAsPrefabAsset` (поглотил 10 сетевых участников) → переделка: 10 сетевых станций отцеплены под `WorldRoot`, `PRIMUM_CITY_BAKED`, SHA-256 дампа идентичен, каталог чист (357 entries), сцена **26,83 МБ** (Mixed), открытие ~29,5 с; сцены других 23 заглушки.
  - `T-PERF68`: аудит сабагентами (гипотеза «диалоги тормозят выход» опровергнута), teardown v3, фиксы аудио-флуда, `LightGroup` скан только сцен, `AltitudeUI` гард, interactable троттлинг 10 Гц, `SignCuller` кэш через якорь.
  - `T-PERF69`: **GTA-стриминг толпы** — 62 `PrimumCrowdLayout` / 2 848 записей в `WorldScene_0_0`; пул по моделям и кольца 60/180 м (полное тело / кинематика без агента / без тела), ленивое создание 2 мс/кадр, пин квестовых, возврат тел после трупа, `CrowdHitProxy.Deactivate`, реестр `NpcController`.
  - `T-PERF70` (18.12): пакет по захвату 06-48-23 (1 455 кадров, avg 68,25 мс): `CombatServer.RecoverExistingEntities` через `SpawnManager` (73,7 → <1–3 мс), `DockingWorld.ScanExistingOccupants` через `ZoneActorSnapshot` (36,2 → <1–2 мс), асинхронная загрузка аудио-банков (сняты 2×~259 мс и ~20×~37 мс), `WorldOneShotBudget`, FO-rebase без `FindObjectsOfTypeAll`, `SteadyProbeIntact` O(1), stride кинематики толпы (−50…−70% записей), ранние выходы `NpcBrain`, `LifeSupportMechanism` LOD 120 м, `CityShadowBudget` срез 4096, `SignDistanceCuller`, `StormCellDirector` 10 Гц, пады 8 Гц, новый `ZonePollHub.cs` (72 MarketZone + 69 OuterCommZone без своих Update), `ParomRoute.AnchorsMoved` раз в кадр, `ItemRegistry` guard, `InventoryWorld` HashSet; фикс 93 animator-warning.
  - **Итог/статус:** Compile 0; **Play Mode NOT RUN**; ожидания — Editor 68,25 → ~63–66 мс avg, билд −1,5…−3 мс/кадр; **вход/выход Play не сокращены** (выход ~74–100 с, вход ~100–118 с по разным замерам; Deserialize 48,7 + Integration 15,1 + GC 10,4 в T-PERF68_EXIT_V3). Отложено: ленивый `ItemRegistry`, диета `HimalayaEast_Generated`/StwFill, `Prefabs.MergePrefabs`, `EnterPlayModeOptions (Reload Scene)` (решение владельца), flat-бейк 8 469 префаб-инстансов, `Physics.WriteColliderPoses` 499 мс, `ShipDeckNav` AddNavMeshData ~51 мс, `MinePortalService.BuildWorld` 43 мс, `Canvas.SendWillRenderCanvases` 2,2 мс, `DoorVisibilityBudget`/`PrimumLightPool.CheckCore`/`CommTowerLights`/`ShipPartShake`.
- **T-CONSOLE01 (6):** знания рецептов постранично (фикс `OverflowException` DTO на 3 187 id), NavMesh-гард палубного прокси после ребейза, SAVE-GUARD без спама, `PadStateSync.stationId` в `FixedString64Bytes`, DIAG под Verbose, lazy/dup-варнинги, ассеты `ShipDamage`/`MarketClientState` в корень Bootstrap.
- **T-LOAD02/03 (5):** холодный старт Windows Player, чистый запуск меню и метки входа, облегчён экран загрузки, сборка эмбиента разбита.

### 2.10 Фермы, Гималаи, опоры и генератор шахт (T-FARMGEN/HRIMALAYA/MINE)

- **T-FARMPARTS01:** набор `Farm_parts` (дома, площадки, док, склад, производство, мостики, лестницы, пропсы) в 18 префабах → LOD1 + Box-коллайдеры; `FarmPartsPrefabBuilder`/`FarmPartsOptimizer`.
- **T-FARMGEN01–07:** процедурный генератор фермы из `Farm_parts` по seed (Hub, пром-площадки 24×16, склейки 12×8, 1F/2F корпуса, склад/производство); **9 специализаций** (Timber, Orchard, Crops, Livestock, Apiary, Fiber, Artisan, Carpentry, Herbal; убраны Metal/Chemistry/Antigrav/Technical); новые постройки P0+P1 (пекарня/сыроварня/ткацкая/сушильня/столярка, лесопилка, сарай, курятник, пасека, теплица-купол и др.), LOD и Box-коллайдеры, фермеры-торговцы, толпа, 23 boxed-товара; пады только к прямоугольным пром-площадкам (привязка по `FNC_Rails`); проёмы в ограждении с учётом поворота, наружная лестница 2F, каркас крылечка; **60 префабов `FARM_GEN`** (59 Himalaya + `Primium_farm_gen_01`).
- **T-FARMGEN02/03 / SUPPORT-TRUSS01 / SUPPORTS-V2:** адаптивные ферменные опоры до террейна (`PlatformSupportTrussBuilder`, `PlatformSupportTruss`, `FarmPlatformSupportTool` DryRun/Build/Remove; `M_PC_Steel_Rusted`; без `BatchingStatic`, иначе Play Mode терял опоры после ребейза); адаптивные башни `Farm_1..10` — бейк `Farm Supports` (2 242 ассета в `Generated/Supports`; после T-PERF62 — 2 276 файлов).
- **T-HIMALAYA01 (5 коммитов, 13.12):** восточная гималайская гряда, центральная ветка 1-0…10-0, **59 генеративных ферм на башнях** (`HimalayaEast_Generated`), паромы Central + Branch_1..10, `HimalayaEast_Stations` — 59 станций у круглых хабов (1 опора, проход), **826 жителей** `GENERATED_FARM_CROWD` (аудит zone-defs 59/59, 826/826; навмеши в префабах, FO-ребейк 355 entries), генератор `Editor/World/HimalayaEast/*` (5 файлов, 2 131 строка).
- **T-MINE-REV01:** фикс потока сбора, строгие инструменты (кирка, топор, геологический молоток), стеллаж `[MiningTools_Rack]` у Миры, выдача инструментов у Игнатия, звуки по материалам, 3D-вывеска требования.
- **T-MINE-GEN01/02/02a/02b:** набор `Mining_parts` (23 префаба: контейнерный дом, тоннель с рельсами/вагонеткой, шахтный лифт, пропсы) + 4 сайта `MINE_SITE_*`; `MiningSiteGenerator` — глубокая шахта 150 м (10–300), грот `PM_MINE_GROTTO_ROOM` 10,17×5,46×10,18, лифт со стартом сверху (2 остановки, 4,4/7 м/с, закрытие ворот с задержкой 0,9 с), вагонетка, вызов лифта, `MiningPartsColliderValidator`; `T-MINE-GEN02/02a` — масштаб 1,07, вырезание дверного коллайдера ствола (проход CharacterController), `T-MINE-GEN02b` — Fall-анимация на подъёме (`IsGrounded` учитывает `_onPlatform`).
- **Статус:** Blender/Edit-Mode проверки; **Play Mode NOT RUN** везде, включая T-FARMLIGHT01 (см. 2.11); T-FARMLIGHT01 поднял пул света до 6 982 источников (риск цены 3,4–14,3 мс, неизвестно).

### 2.11 Промышленный арт и станции (31 коммит)

- **T-VEIL01:** завод «завесы» — 4 варианта: A `VeilFactory_Mega_01` (60×44×66,3 м, 46 802 tris, 7 роторов, 74 коллайдера, 10 дымовых систем), B «трубный собор» (36×34×82,5), C «широкая рафинерия» (64×52×54,5), D «двойной шпиль» (38×44×95,2); 10/9/11/7 Shuriken-дымов с дистанционным LOD (190/165 м), 14 WAV, 7 `.cs`; процедурная раскладка в `WorldScene_0_0` — **39 заводов** (Y 650,2–1 125,5; 867 коллайдеров), `VeilFactorySiteScanner`, id по ячейке (знания T-KNFACT01).
- **T-WINDMILL01:** гибридный ветряк-мельница v3 — 42,9 м, ротор 32,6 м, 33 170 tris, 3 рендерера; `WindTurbineMechanism` (вращение, фаза на инстанс), `WindTurbineAudio`, `WindTurbineLightningVfx` (пул LineRenderer, HDR-разряды); Blender QA 0 non-manifold/0 boundary edges.
- **T-LIFE50/51:** **50 сооружений жизнеобеспечения** (8 производство, 14 тепло/энергия, 8 вода, 6 воздух, 7 добыча, 7 уборка/быт), 50 префабов, 101 движущаяся деталь, 18 WAV, 18 материалов `M_LS_*`, 9 наборов VFX и 9 пропсов; `LifeSupportMechanism`, `LifeSupportAudio`; материалы переведены на `M_PC`-графы.
- **T-AIRP01:** воздухоочиститель 17,1 м (5 этажей, ~23 900 tris), 8 рендереров, `AirPurifierMechanism/Audio/FlowVfx` (зелёный впуск/чистый выхлоп).
- **T-WTRP01:** водоочиститель 21,1×17,9×21,0 м (5 этажей, ~37 220 tris), 7 движущихся мешей, 9 точек VFX, ленты воды, 7 AudioSource; `WaterPurifierMechanism/Audio`.
- **T-WST01:** накопитель воды 25,9×20,1×16,0 м (30 рендереров, ~44,7k tris), `WaterStorageMechanism/Audio`.
- **T-SATD01:** башня-тарелка Mega (~256 м, 75 этажей, тарелка 76 м), ~80 движущихся частей, `SatelliteDishMechanism/Audio`.
- **T-COMMT10:** 10 вариантов башен связи (127,6–163,3 м; LOD0/1/2), `CommTowerAnimator/Audio/Lights`, генеративный спавн на пиках (`minPeakY 650` после T-WATER04; 80 из 121 площадок выше 650), связь по T с диалогом, отметки зоны связи на карте M.
- **T-DOCKCRANE01:** рельсовый доковый кран 32,73×10,72×18,40 м (пролёт 32 м), 10 мешей, ~42 узла анимации, `DockCraneMechanism/Audio`, LOD1.
- **T-STLOD01:** LOD1 для 39–40 префабов станций (`Generated/Stations/LOD` 40 ассетов, `STN_HLOD_L1`), 970→178 сабмешей, `DockCrane` 62→1.
- **T-CITYPROP01:** 100 городских пропсов из Blender (10 групп по 10), мердж по материалу, LOD1 одним мешем, BoxCollider (`Prefabs/City/props` 433 добавленных файла).
- **T-FARMLIGHT01 (S4, 19.12):** свет генеративных ферм — лампы `PRIMUM_FARMLIGHT` в 60 префабах `FARM_GEN` (4 845 источников), `HimalayaEast_Generated` подключён к пулу (итого **6 982** источника), группа ALIC `PRIMUM_FARMLIGHT` (mult 20, кривая OUT), `GeneratedFarmLighting.cs` 672; **Play Mode NOT RUN**.

### 2.12 Корабли: штурвал, модули, капитаны, паромы, пады, ALT, связь

- **T-SHIP-FLIGHT01 (2):** «штурвал баржи, не новый движок» — только серверный привод; классовый масштаб времени хода (Light 1 / Medium 1.5 / Heavy 2.5 / HeavyII 8); yaw по умолчанию 24/15/7/2 °/с (прямое °/с вместо Н·м, старые −1 мигрируют); сцепление вдоль борта (убран снос боком); лимит лифта по вертикальной скорости; команда 1 раз/пилот, подтверждение 100 мс, TTL 400 мс; модификаторы осей (`MODULE_ROLL`, `MODULE_PITCH_ENH`, мезиевые, `MODULE_MEZIY_PITCH` 12 °/с); `ShipController.cs` +409/−485.
- **T-MOD05–07, T-MODQ01:** каталог редкости **49 модулей T1–T4** (синхронизация слотов/энергии), LOD1/авто-сканер внешнего HULL (`ShipHullVisualScanner` 923), low-poly визуалы всех 49 модулей (`Prefabs/Ships/Modules` 49, `Generated/...`), квест-гранты модулей (`ShipModuleOwnershipWorld` — бесплатная установка у дока).
- **T-ENG03:** двигатели/роторы SUPPLIES (11 префабов + 10 материалов) на «Альбатрос» и «Гигант».
- **T-GIGANT01:** корабль «Гигант» — 5 групп, коллайдеры, двери в манифесте, остекление `M_PC_Glass_Dark` (5 мешей вместо 1), дизайн-док пайплайна; в симуляции экономики HeavyII — самый прибыльный рейс (15,5 млн CR выручки / 6,38 млн прибыли за 1 000 дней).
- **T-CAPTAIN01 / T-SHIPNAV01 / T-SHIPDECK-03:** 20 капитанов кораблей (модели, палубный патруль, лут-ключ, диалоги, 20 `Captains`), палубные навмеши 20 кораблей (фильтр внешнего HULL, фикс «Лорейн»), выход с корабля без телепорта + локальная поза палубы.
- **T-PAROM-28…32:** станции парома (городская/фермерская модели, префабы, `ParomStation` 351), паром без разворота на терминале (вагонетка на тросе), Yaw Offset вокруг вертикали, превью не создаётся в `OnValidate`.
- **T-ALT01–04:** высотные коридоры (серверная проверка границ/скорости, HUD `AltitudeUI` и карта M), `AltitudePermitEvaluator` + модули-допуски и телеметрия/персист лоадаута, предупреждения/шум/голос ИИ корабля, камера-фидбек `ShipAltitudeCameraFeedback` (roll/FOV/offset, 7–14 порогов severity, ReduceMotion); `T-FO09W` — единый `WorldAltitude` для приборов/коридоров/облаков.
- **T-COMM-01/02 + T-COMMT10:** радио-UI корабля (T), `ShipRadioScanner` (500), диалог с капитанами NPC, 4-тировые антенны-модули радиуса связи, HUD/сканер/диспетчер (`docs/T_Dispatcher_Comm/` 6 md).
- **T-DOCKPAD01–07 (S3):** финальная система посадочных падов — 4 тира (Light/Medium/Heavy/HeavyII), 7 зон, **71 объект** в сцене, `DockPadPlatformMover` (фазы, снап борта, отстыковка через парковку), `PadStateSync`/`DockPadVisualMarker`; SOT P0/P1-фиксы (occupant-id, expiry, ретрай touchdown, проверки владения); Blender-ассеты 4 классов + импорт-тулза `DockPadPipeline.cs` 643; `Docking/Resources/Data` 65 новых `DockStation_Himalaya_*`. Этап 07 (Play-тест) — NOT RUN.
- **T-NS-DEPART6–10 + STAB01 + NAV17 (S1/S2):** вылет NPC-кораблей — соло-слои, side locks, набор высоты к маршруту, платформенная стабилизация корпуса + гистерезис `WallFollow`, коридорный клиренс и упреждающее расхождение; `NavLog` без цены при выключенном логе.
- **Статус:** Compile 0; Play Mode/Test Runner/профилирование — **NOT RUN**; «ощущение хода» не измерено.

### 2.13 Экипировка, броня, оружие, визуал предметов (21 коммит)

- **T-ARM01–05:** инвентаризация и план брони; decimate/rebake (76 предметов брони из decimated-арта, запечённые зеркальные пары), measure-based fitting (ремни → аксессуары, якорь ботинка по щиколотке, масштаб шлема/наплечников, скиннинг башмаков/ног/кистей по 2–3 костям), `ArmorKitBuilder.cs` 3 904; `EquipmentMirrorMount`/`EquipmentSkinMount`.
- **T-WPN03a/04:** decimate и rebake оружия/гаджетов → 53 префаба, иконки, `ItemData`; `WeaponGadgetKitBuilder.cs` 817.
- **T-ITEM-VIS01/02:** 3D-визуал pickable-предметов (20 low-poly архетипов), убраны primitive-заглушки; немедленный спавн дропа и сетевая синхронизация `itemId` (`PickupItemNetworkState`), дроп от позиции игрока, выравнивание по полу, дроп на видимую поверхность корабля, сохранение масштаба префаба и сдвиг с FO; убрано отладочное логирование `PickupItem`.
- **T-CHAR-RES01:** жители `05_Residents_EarlyOct` до decimate + Humanoid-риг NPC.
- **Статус:** Compile 0; Play Mode NOT RUN; `T-MPREV01`: Equip/Unequip/Replace нетранзакционны, late-join/restore race.

### 2.14 NPC: торговцы, кузнецы, вариации, 900 квестов, 1 133 диалога (27 коммитов)

- **T-MERCH80/80b/81 / MERCH-REP01 / MERCH-DIAG / MERCH01:** **80 именных торговцев PRIMUM** (модели по полу, фракции guild/free-trader/villager, личные товарные таблицы, ассеты, группа в `WorldScene_0_0`, FO-бейк), расстановка по домам торговых аллей; магазин в `DialogWindow` (вкладка «Товары»), тестовый sell-all, серверная репутация +0,1 за 100 CR; репутационное ценообразование **−75%…+100%** и отказ при отрицательной репе; возврат торговцев/кузнецов на улицу, витрина со стороны улицы, агро с 1 удара.
- **T-SMITH01 / T-SMITH20:** кузнец-апгрейд на `ItemVariation`, маска тиров Bronze/Steel/Composite/Antigrav, две формы оплаты, +0,2 репутации за 100 CR, side-by-side «Диалог + Торговец + Кузнец» UI; **20 именных кузнецов** PRIMUM (тейблы, диалоги, фракции, расстановка у Миры).
- **T-VAR01:** детерминированный генератор вариаций предметов (`ItemVariationGenerator` SplitMix64, профили, редкость/качество/статы/цена/durability; Editor-окно `ItemVariationWindow`, Server API, JSON-кэш, self-test); **не подключён** к `PickupItem`/`LootTable`/магазинам — используется кузнецом и прогрессией компаньонов.
- **T-NPC-DIALOGUE (1 коммит, 14.12):** **1 133 NPC / 1 132 `DialogTree`** — 8 CSV-семейств (80 торговцев, 20 кузнецов, 20 капитанов, жители PRIMUM/ферм/толпы, именные), 0 висячих рёбер/пустых опций; удалены 2 orphan-дерева; предсуществующее: `dlg_recipe_master_ignatius` нода `unlocked_all` недостижима, Зипун делит дерево `MiraDefault` с Мирой.
- **T-NPC-QUESTS (1 коммит, 18.12):** **900 квестов** = 100 цепочек × 9 (l1–l5 → m1–m3 → h1), **500 низших / 300 средних / 100 высших**, 200 корней, 5 гильдий × 180, награды CR + репутация + INT XP, **300 предметных** квестов (уникальные предмет/описание, выдача при входе, списание при сдаче, возврат при провале), **2 ветки провала** у каждого (неверный ответ / свидетель-ловушка), роли: 1 121 NPC (1002 толпы + 80 торговцев + 20 кузнецов + 19 капитанов), 900 уникальных гиверов, 609 NPC сдачи, 679 свидетелей; 20 срезов CSV; `NpcQuestBuilder.cs` 1 458 (меню Build NPC Quests From CSV/Validate); 7 300 узлов / 22 800 рёбер; `QuestDatabase`: 907 квестов, 1 133 NPC, 1 132 дерева; `QuestReward.intelligenceXp`; +300 `ItemData` в `Resources/Items/QuestItems`.
- **T-Q19.4:** экспорт всего пула NPC в CSV (1 133) + поиск по `npcId` в импортёре.
- **Проверка/хвосты:** Unity-валидация 0/0, независимый `FINAL_REVIEW`: 1 остаточный major (`npcq_c014_l4 / witnessFailText` — копипаст) + P1 minor (лимиты в срезах 07/14/18, повторяющиеся зачины в 7 срезах) + P2 косметика; **Play Mode NOT RUN**. Доки: `docs/dev/npc_quests/` (94), `docs/dev/npc_dialogue/` (24), `docs/NPC_quests/merchants/`.

### 2.15 Толпа PRIMUM, NPC-джиттер, Floating Origin

- **Толпа:** PRIMUM 100 городских + 76 фермерских + **826** `GENERATED_FARM_CROWD` (59 ферм) = 1 002 в пуле NPC; T-CROWD-PERF (квоты районов, дешёвый спавн/LOD), T-CROWD-HIT01–09/DET01/PERF03 — диалог на всех телах толпы, удар `CrowdHitProxy`, смерть/репутация −2/−20, промоут в бойцов (бюджет 8, лиза 15 с, лиш 35–50 м, кулак, 6 м/с, предикт, анимации Damage/Death, труп 2,5 с, агро-флаг, блокировка диалога в агро, наведение по ближайшей видимой цели), бюджеты аниматоров 36, кэш домов, Run@4,3 в BlendTree; T-PERF69 — стриминг 62 раскладок / 2 848 записей (кольца 60/180 м, пулы 96/256).
- **T-JITTER-NPC (10 коммитов, 28–29.11):** зонд `[NPCMOTION]` → джиттер не в позиции, а в BlendTree Speed→Idle/Walk; фиксы: мёртвая зона 0,25 м/с, удержание предков NPC рядом с origin (humanoid skinning), парковка `NavMeshAgent` на FO-ребейзе, `NavMeshAgent.updateRotation`; **приёмка PASS 29.11** (пользователь), зонд удалён.
- **T-FO09S (10 коммитов, 27.11–19.12):** 1-click rebake пилот-каталога + DDOL auto-fix; классификация ownership по источнику, неактивные bootstrap-корни не `PersistentBootstrapService` (CloudManager), ownership физики до старта FO, бейк новых родителей/перенесённых NPC, маркер только на корне сцены/NetworkObject, `NgoMetricsCollector`-суффикс; **каталог 313 entries (Bootstrap 67 + WorldScene_0_0 244 + MineScene_0_0 2), missing=0, digest match** (19.12 — фикс «пропавший родитель не блокируется пропавшим ребёнком»); `BakePilotSceneCatalog.cs` +573/−53.
- **T-FO09W/U/T:** `WorldAltitude.cs` — единая высота мира; навмеш PRIMUM в кадре города (09U); высоты облаков через кумулятив (09T); FO-сдвиг карты, домов, циркуля; `GlobalWaterSurfaceController`/`VeilController` `Refresh*Plane()` в ребейзе.
- **Статус FO:** рабочий хостовой ребейз F8/авто (>256 м на корабле, >1024 м пешком, кулдаун 35 с)/F9-откат; но **`runtimeRebaseReadiness = NOT_READY`** (не объявлялся READY), `Respawn_Default` в воздухе, `Physics.WriteColliderPoses` 499 мс, T-PERF70 отложил двойной `TryBuildHello`; для 2+ клиентов — блокеры T-MPREV01 (фокус только от хост-игрока, неполный клиентский handler, late-join без кумулятива, scope только WorldScene_0_0).

### 2.16 Steamworks-квартал PRIMUM и StwFill (18 коммитов)

- **T-STEAM50–54:** **50 процедурных зданий `STW_01…STW_50`** (жилые 10, производство 10, металлообработка 7, гражданские 9, инфраструктура 9, торговля 5), 190 механизмов `MECH_*` (вентиляторы, маховики, шестерни, водяные колёса, пилы, насосы, краны, лебёдки, турбины, купол обсерватории, армиллярная сфера, часы, колокола), 65 распашных дверей, 30 процедурных WAV, 1 255 MeshCollider, LOD1 50 зданий (`STW_HLOD_L1`), фонари/таблички; Blender-аудит 50/50 `issues=0`, 65/65 дверей проходимы, 26/26 двухэтажных с выходом.
- **T-STWFILL01–03:** заполнение кварталов (сетка/извилистые/кольца/смешанный, 36/36 кварталов), **2 069 домов** с уникальными номерами A–N и 3D-пластинами на фасадах, замена навмеша `WorldRoot` → `PrimumNavFrame`; генератор `Editor/StwFill` (8 файлов, 4 033 строки), `Editor/Steamworks` (5 файлов, 2 871), `Scripts/World/Steamworks` (6 файлов, 860), `Prefabs/Steamworks` 50.
- **Статус:** Play Mode NOT RUN (ход игрока, двери, звук); **важно:** это игровой район, а не интеграция Valve Steam — Steamworks SDK в проекте отсутствует, пункт дорожной карты 0.7 «Steam-интеграция» не начат.

### 2.17 Глобальная вода T-WATER01–06 (8 коммитов, 12.12)

- **SEA = 450 м**; ремап террейна origin/size 600/4400 → 0/5000 + гауссовы депрессии, маски по озёрам/углям/болотам/Secund/портам, height-gate 1400–1700, exclusion руин r400/800 → min 211,5, медиана 1 144,5, ниже SEA 55 котловин (~2,7% суши); резервные копии `Terrain_0_0_TerrainData_backup_TWATER02.asset` и сцены.
- **Поверхность:** одна непрозрачная unlit-плоскость-follower (`GlobalWaterSurfaceController`, квант 200 м, высота `WorldAltitude.ToRuntimeY(450)`, шейдер `ProjectC/GlobalWaterUnlit`, 2 полосы value-noise, туман, follower за игроком); в FO-ребейзе `RefreshWaterPlane()` + `WaterShifted`.
- **Правила размещения:** VeilFactory ≥650 м (39 заводов), CommTowers ≥650 (80 из 121), `TerrainRuinsReconcile` — 15 руин приподняты (+0,85/0,92 м), 496/496 ok, `deathY=0`.
- **Ограничения v1:** нет плавания/плавучести/отражений/преломлений/волн/рек; швы соседних террейнов отложены (R6); `PeakRegistry` follow-up; **Play Mode NOT RUN** (спуск к морю, F8/F9, сортировка, смерть в воде, сейвы, «заводы сухо»).

### 2.18 Cable Studio / провода T-WIRE01 (8+ коммитов, S1/S2/S4)

- **V1-база (`0c22e244d`, 01.12):** только визуал, без физики/коллайдеров/Rigidbody/Joint/Cloth: `CableNetwork` (одна «пустышка» = сеть, точки/пролёты массивами), `CableGeometryBuilder` → чанк-меши `WIRE_CHUNK_x_y` (200 м, 1 материал на тип → 3 DC на чанк), квадратичный провис, лента 2 трис/сегмент, `CableRibbon.shader` (billboard, fake round normal, мин. экранная ширина, качание от ветра, SampleSH+main light), `CableProfile` (Rope/Cable/Wire), `CableWireSparks` (раз в 2,5–7 с серия 1–2 разрядов, ломаная 1,5–4,5 м, пул LineRenderer, `M_WireSpark_*`, тихий процедурный треск); `CablePainterWindow.cs` 926 (кисть/точки/правка/связи), `CableDefaults.cs`, `CableNetworkEditor.cs`.
- **S4-доводка (19.12):** фикс режимов point/edit/connect, рендер **толстых жгутов** с per-vertex толщиной и масштабируемым разбросом, применение толщины/оверрайдов к существующим трассам, per-run overrides и выбор трасс в Edit, мультиселект трасс для групповой правки, **множитель хаотичного скручивания жгута**; 20–22 чанка `Generated/Wires` в 3 сетях; материалы `M_Cable/M_Rope/M_Wire/M_WireSpark_*`.
- **Статус:** Compile 0; Play Mode NOT RUN; нет фурнитуры (T-WIRE03), автозаполнения (T-WIRE04), кондуитов (T-WIRE05), профиля свивки/текстуры (T-WIRE02); переименование сети оставляет старые меши; `Generated/Wires/*` gitignore-вопрос не решён.

### 2.19 Заборы, дороги, пропсы, прочее

- **T-FENCE-ARCH01–07 + CRASH01 + FENCE:** арочные проёмы в кирпичном заборе (детект по коллайдеру секции), без дублей столбов, скошенные плечи/адаптивные пропорции, арка центром на столбе, фикс краша редактора (протухшая ссылка меша), `openingWidth`, `centerOffset`, подсказка при пустом сплайне/автовыбор; `SplineRoad` — меш дорожки «площадь», `Spline_3`, Brick шов/тон (мип-размытие).
- **Компаньоны T-COMP01–03:** 2 базовых (летающая сфера id 2166 `SentryBall`, наземный краулер id 2167 `Crawler`) + **20 mid-poly компаньонов** (Blender, анимации частей, процедурное аудио и VFX), 2 архетипа, редкость, вариации, бонусы персонажу/кораблю, прогрессия (`Companions/Progression` 12 файлов), `CompanionBench` (тип станции 5), **20 рецептов**; 21 легаси-предмет без visualPrefab; Play Mode NOT RUN. Доки `docs/companions/` 9 md + blender.
- **Админка T-ADM-10–14:** выдача предметов с фильтрами/скроллом и кредиты, телепорты 5 ферм → мегаферма + 59 HimalayaEast по веткам (FO-безопасный резолв Market-зоны), вкладка «Статы» (тиры STR/DEX/INT), вёрстка F12 и гейт ввода; F12 «Wipe: Шахта», «Открыть все рецепты». **Осторожно:** T-MPREV01 P0 — `RequestAdminSetCredits/Infinite`, `RequestAdminGiveItem` без проверки привилегий; в Release вырезать/закрыть.
- **Инфра/редактор:** `T-EDITOR-SCENEVIEW-COMFORT` (editor-only комфорт Scene View), `T-EDITOR-NET01` (`NetworkPlayModeReloadGuard` — защита транспорта при перекомпиляции Play Mode), `T-NAMES01` (гендерные/мультинациональные имена NPC, `NpcNameResolver.cs` 104), URP `RenderingDebuggerRuntimeResources`, `packages-lock`, `INFRA` pin `com.ramenvr.autopilot` до `60ddaaf5…`, `logStats` выключен в `PrimumCrowdConfig`, удаление `CraftingStationDto.cs` (мёртвый код), T-DOCS02 чистка `docs/NPC_quests` (26 md удалено), `47b06f242` — `WorldScene_0_0.unity` в `.gitignore`.

### 2.20 T-MPREV01 — аудит мультиплеера «хост + 2 клиента» (только документация)

13.12, коммит `d69d98a42`, **код не правился**. 9 документов `docs/dev/T-MPREV01_2PLUS_REVIEW/`: 6 аудитов + сводный план P0–P3 + матрица `08_TWO_CLIENT_TEST_MATRIX.md`.

Ключевые находки (остаются открытыми на 0.3.0):
- **P0-1:** чистый клиент не стартует (`PrepareGlobalMotionStart(Client)` → `yield break`, нет `StartPilotClient`).
- **P0-2:** посадка на корабль чистого клиента мертва (`SubmitSwitchModeRpc` — Everyone + MetaReq fail-closed на клиенте); `InteractableManager.RegisterShip` снимает корабль по trigger-exit.
- **P0-3:** FO в мультиплеере — фокус/триггер только от хост-игрока, клиентский handler неполон, поздний joiner без кумулятива, scope только `WorldScene_0_0`.
- **P0-4:** толпа в мультиплеере — полу-боевой вариант, смерть/урон видит только хост (нужно продуктовое решение).
- **P0-5:** админ-RPC без проверки привилегий/rate-limit; **P0-6:** pickup/drop/сундуки как клиентские Everyone-RPC, нет атомарности и идемпотентности `requestId`; **P0-7:** admission движения `_ => true` после выхода с корабля; **P0-8:** `NetworkTransform` кораблей не ServerAuthority, пилоты не реплицируются `NetworkList<ulong>`, boost не решён.
- **P1:** сцены — серверный refcount, `unloadDistance=10000` при шаге 79999 → thrashing; Build Settings — 8 сцен `X_4/X_5` выключены/отсутствуют, мёртвая запись `Assets/BootstrapScene.unity`; `TeleportServerRpc`/`RequestRespawn*` — Everyone; `SubmitJumpRpc` без серверного кулдауна; модули/груз при позднем входе без снапшота, broadcast `cargoDetail` всем (утечка чужого груза); Equip/Unequip/Replace и экономические транзакции нетранзакционны/неидемпотентны; двери/механизмы (`MiningElevatorCar`, `MiningCartMover`, `DockCrane`) — не серверная фаза; **P2:** кэши после ребейза (`NpcBrain._deckActivityWorldTarget`, `NpcSocialBrain._wanderTarget/_fleeTarget`, `CrowdNpc._aggroOriginWorld`), Door-коллайдеры по union игроков, Snow-окклюзия от `Camera.main`.

---

## 3. Документация — что задокументировали

Всего в диапазоне добавлено **353 `.md`** (+57 895 строк), 68 изменённых, 26 удалённых; новых файлов в `docs/` всех типов — **522**.

| Папка (новые файлы) | Кол-во | Что покрывает |
|---|---:|---|
| `docs/dev/` (корень) | 126 (125 md) | T-GT01_* (~30: дизайн, каталоги, ревью, NAMES_FIX 904 строки, R1_CLOSEOUT, E2E_GAPS/JOURNEY), T-PERF29…70_* (захваты и аудиты), T-UI22_LIQUID_CLOUD_UNIFIED, T-FO09S-* (4), T-FENCE-ARCH02…07, T-NS-DEPART6…10, T-CN01_* (4), T-MOD06/07, T-DOCKPAD01, T-ECON06, T-HIMALAYA01, T-NAVROOF01, T-RECIPE-AUDIT, ARMOR_* (5), WEAPONS_* (2), GIGANT_SHIP_PIPELINE, DESIGN_T-GEN01, T-STLOD01, T-STWFILL01–03, T-PERF63_* (5), T-PERF65_* (4), T-PERF68/69/70_*, T-FARMLIGHT01, T-FO09W, T_EDITOR_NET01, T_MERCH80, T_SMITH20, T_NPC_DIALOGUE_PLAN, T_NPC_QUESTS_PLAN, farm-support-truss, support-truss-generator и др. |
| `docs/dev/npc_quests/` (+ `slices`, `editor_reports`) | **94** | 900 NPC-квестов: README_TASK, PLAN, LORE_BRIEF, STYLE_GUIDE, FINAL_REVIEW, E2E_REPORT, VERIFY_REPORT, STRUCTURAL_REPORT, chains.md; 20 срезов (brief+manifest по 45 квестов), 10 отчётов редактора + 10 CSV фиксов, 20 CSV квестов, манифесты, BUILD_REPORT.txt, VALIDATION_REPORT.txt |
| `docs/dev/gtnh/` | **59** (5 md) | «Фабрика спеки» GT01: GT01/03–06_SPEC.md, JSON-спеки `gt01…gt07_spec.json`, `phaseA/B/B2`, `spec03…06_summary`, `pilot_*`, `unresolved_fluids`; Python-генераторы/валидаторы; CSV |
| `docs/dev/npc_dialogue/` | 24 (15 md) | 1 133 диалога пула NPC: README_TASK, CHECK_REPORT_1…5, E2E_REPORT, corpus_excerpts, families_*.md (7), dialogues_*.csv (7), farm_registry.csv, fixes_needed.csv |
| `docs/world/sound/` (+ `tools`, `voices`) | **22** | Звук мира: README, 01–14 (шаги, эмбиент, аудит/фазы, F11-тюнер, порт, музыка, город/ночь, микшер, мультиязычность, дальний металл, перф, звуки персонажа, высота), ITERATIONS; 6 PS-сборщиков банков; `voices/lines.csv` |
| `docs/world/economics/` (+ tools, results) | **17** | Аудит 143 товара/79 рынков, нормативы, маршрутные листы, 1000-дневная симуляция, контракты (72 точки), ITERATIONS, `sim_economy.py`/`check_contracts.py`, результаты baseline/tuned |
| `docs/world/global_water/` | 12 | Программа T-WATER01–06: README, аудит коллизий/террейна, SEA-контракт, ремап, поверхность, правила размещения, руины/низменности, корабли/игрок/сейвы, план, риски, ITERATIONS |
| `docs/NPC_others_peacfull/crowd_brains/` | 11 (+2 изм.) | Толпа: стресс T10000/T300, H0/H1 hit/dialog ID, H1 промоут, HIT04–HIT09 (погоня/агро/цели), PERF03 бюджет аниматоров |
| `docs/dev/T-MPREV01_2PLUS_REVIEW/` | 9 | Ревью «хост + 2+ клиента»: 6 аудитов, сводный план, тест-матрица |
| `docs/world/voxel_mine/` | 9 | README, ресёрч, архитектура, план реализации, риски/тесты/Q1–Q17, V2-план, GT-жилы, план 07, будущая электрика |
| `docs/dev/steamworks/` (+ blender) | 8 | T-STEAM50/52/53/54, каталоги/скрипты Blender |
| `docs/dev/FarmParts/` | 9 | T-FARMPARTS01/02, kit, скрипты, JSON коллайдеров |
| `docs/dev/steamworks` → Steam-инфра | — | иных документов Valve/Steamworks нет |
| `docs/UI/market-window-CN` / `repair-window-CN` / `Dialog-window-CN` / `pickup-notification` | 7 / 6 / 5 / 2 | Аудиты, планы, `05_REMAINING_TASKS`, `06_UNIFIED_SCREEN_REDESIGN`, E2E-ревью, дизайн радиального HUD |
| `docs/pickble_items/variation_generator` | 6 | T-VAR01: README и 5 документов генератора вариаций |
| `docs/companions/` (+ `blender`) | 9 + 5 | Дизайн, рантайм, контент/тесты, ростер, Blender-пайплайн, аудио/VFX, прогрессия/крафт, changelog |
| `docs/T_Dispatcher_Comm/` | 6 | Радио-UI (T), архитектура, HUD-спека, поток радио-диалога, антенны-модули, итерации |
| `docs/world/CLOUD_system/3.5/` | 4 | Шторма: far LOD, FBM, спавн, рефакторинг |
| `docs/world/mining_generator/` | 4 | Импорт/префабы, коллайдеры/генератор, глубокий ствол/грот |
| `docs/Crafting_system/` | +3 | README и гайд автора, STATIONS_ART, отчёт |
| `docs/world/floatingorigin/` | +3 | 09U (навмеш PRIMUM), 09V, 09W |
| `docs/world/altitude_corridors/` | +2 | 01_DESIGN, приёмка T-ALT01 |
| `docs/world/wiresandcabbles/` | 2 | README, AUTHORING |
| `docs/dev/T-VEIL01` / `T-COMMTOWERS` / `T-DOCKCRANE01` / `T-LIFE50` / `T-AIRP01` / `T-SATD01` / `cityprops` / `T-WINDMILL01` / `T-DOCKPAD01` | по 2–7 | Отчёты/дизайн станций и пропсов |
| `docs/Character/` (Social-skills, Skills/E2E_REVIEW_T-CB20, Character-menu/sub_inventory-tab, INVESTIGATION…), `docs/Ships/{customisation,Modul_system}`, `docs/Markets`, `docs/Mining/30_AUDIO.md`, `docs/world/{snow,farm_generator,parom_road,Calendar/Day-Night,constellations,Winds,water_storage,optimization/30112026}`, `docs/NPC_quests/{README,00_NAMED_NPC_PIPELINE,merchants}` | по 1–3 | Профильные доки и правила |

**Принцип периода:** «сначала замер/лог → потом код»; где продукт не проверен, в доках и коммитах явно стоит **NOT RUN / runtime за владельцем**; STOP/отмена/отложенное фиксируются отдельно (`T-VOX30b` атлас отменён, `T-MOTIONBRICKS` STOP остался из прошлого периода, `T-ECON06` решение владельца, T-MPREV01 — план на будущие тикеты). Пробел дисциплины: `docs/dev/global_needtotest/` не пополнялся с 06.11 (201 открытых `[ ]`, 0 закрытых) — новые чек-листы разбросаны по отдельным докам; `docs/world/optimization/ITERATIONS.md` застрял на T-PERF28.

---

## 4. Файлы сцены, контента и конфигурации

- **Сцены:**
  - `BootstrapScene.unity` (0,26 МБ, бинарная Mixed) — единственная `.unity` в git; `versionText = 0.3.0`; `DayNightController` → `AdditionalLightIntensityController`: 5 групп, включая новую `[3] PRIMUM_FARMLIGHT` (mult 20, кривая OUT, flicker False); обновления T-UI22/T-SOUND05/06/T-FARMLIGHT01/0.2.95.
  - `WorldScene_0_0.unity` — сжата с 716 МБ до **26,83 МБ** (бинарная Mixed после T-PERF66/67); в git не хранится (удалена из git в S2, с 11.12 в `.gitignore`; локально 3 бэкапа 716/705/109 МБ). Содержимое: `WorldRoot_0_0` → `Primum` (`PRIMUM_CITY_BAKED`, HLOD), `Primum_farms` (4 ручные фермы 0-0…0-4 + `FARM_MEGA_REFINERY_1`), `HimalayaEast_Generated` (59 `FARM_GEN_Himalaya_*` + 59 `*_SupportsV2`), `HimalayaEast_Stations` (59 станций), `GENERATED_FARM_CROWD` 826, 59 ферм с 4 744 источниками (пул 6 982), портал у Миры в шахту, 11 маршрутов `ParomRoute` (2 парома), 62 `PrimumCrowdLayout` (2 848 записей), 80 торговцев + 20 кузнецов, 3 сети кабелей (22 чанка), 39 заводов VEIL, 71 объект док-падов, 4 сайта шахт, привязки `DockStation_Himalaya_*`.
  - `MineScene_0_0.unity` (0,01 МБ) — **новая** портальная сцена (T-VOX10a): `MineRoot` (40158,120,40030), `VoxelWorldHost`, WorldView, пара `mine_0_0__mira`, в Build Settings [26] (локально, не в git).
  - Остальные 23 `WorldScene_X_Z` — заглушки по ~0,04 МБ (не менялись); UIv2Sandbox; сцены Kevin Iglesias (сторонние).
  - **Build Settings:** включены Bootstrap + 16 `WorldScene_*` (X 0..3, Z 0..3) + `MineScene_0_0`; 8 сцен `X_4/X_5` выключены; `WorldScene_4_*/5_*` отсутствуют; мёртвая запись `Assets/BootstrapScene.unity`.
- **Префабы (git + локально):** 958 в `Assets` (867 в `_Project/Prefabs`): City 210 (в т.ч. `Farms/Generated` 60), Equipment 169, Items 89, Ships 87 (20 именных + «Гигант» + 49 `MODULE_*` + 12 Supplies + 2 парома), Stations 85, Steamworks 50, Companions 47, Farm_parts 47, Mining_parts 27, NPC 27; в git-диффе диапазона добавлено 60 префабов (49 модулей + 11 Supplies) и изменено ~42 (все корабли, игрок, броня, оружие, станции, пикапы).
- **Данные:** 2 026 `ItemData` (1 652 корень + 300 QuestItems + прочие), 3 354 `RecipeData`, 13 станций, 75 скиллов (включая 50 соц-навыков), `Quests/Data` 3 294 ассета (907 квестов = 7 + 900 NPCPool; 1 134 NPC; 1 132 диалога; 100 торговых столов; 20 кузнецов), 74 `MarketConfig`, 79 Docking-данных, 10 фракций, Воксель: 10 активных жил + 3 disabled, 20 тестовых сидов, 3 профиля кабелей, 5 биомов, 4 `Clouds`, 50 модулей, 62 CrowdLayouts.
- **Графика/аудио:** 657 `.mat` (236 добавлено) — Armor 84, Weapons 37, LifeSupport 23, Gadgets 16, DockCrane 12, Ship 10, Companions 10, WindTurbine 7, VeilFactory 6, Wires 5 и др.; 39 кастомных `.shader` в `_Project` (новые `CableRibbon`, `VoxelBreakOverlay`, `GlobalWaterUnlit`, `MoonLunarPhase`, `SnowOverlay`), 26 `.shadergraph`; 572 аудиоклипа (555 в `_Project`: `Resources/Audio` 495 + Companions 60), `ProjectMixer.mixer`, `AudioMixProfile.asset`; 202 UI-иконки (168 + 34 новых); 34 uxml / 37 uss; 29 PanelSettings; 1 894 FBX (6,39 ГБ, включая внешние `Generated_Models*`); `WorldScene`-генераты: `Generated` 3 241 ассет (Supports 2 276, StwFill, Armor, Fences, HLOD, Wires 22 и др.).
- **Пакеты/инфра:** `Packages/manifest.json` — pin `com.ramenvr.autopilot` до `60ddaaf5…` (обновлялся в T-GEN01/INFRA), URP `RenderingDebuggerRuntimeResources`; `.gitignore` — `WorldScene_0_0.unity` (11.12); новые папки в git: `docs/dev/gtnh`, `docs/dev/npc_quests`, `docs/dev/npc_dialogue`, `docs/world/{voxel_mine,global_water,economics,sound}`, `Assets/Aura/Mods/ProjectCCloudyNavigator` (44 файла), `Assets/_Project/Generated/{Supports,Armor,Steamworks,StwFill,FarmParts,Stations,Wires,MiningParts}`; force-add 7 198 ignored-файлов каталога GT01 (T-GT01R1); Kit-файлы: `Resources` +10 586, `Quests` +1 693, `Trade` +392, `Prefabs` +681, `Generated` +2 876.
- **Версии:** `BootstrapScene.versionText` = `0.3.0`; `ProjectSettings.asset` бинарный — `bundleVersion` по строковому дампу `0.1.0` (не синхронизирован); `MainMenuWindow.cs:26` дефолт `"0.1"` (перекрыт сценой); README/MMO_Development_Plan/changelogs/GLOBAL_ROADMAP отставали (этим отчётом и сопутствующими правками синхронизируются README/план/changelog; GLOBAL_ROADMAP остаётся ревизией 07.08.2026).

---

## 5. Итог: статус на 0.3.0

| Подсистема | Статус на 0.3.0 |
|---|---|
| **Крафт GT01** | ✅ Код+контент: 622 предмета, 3 308 рецептов, 7 GT-станций (13 всего), 7 чертежей, OR-слоты, химия, one-screen UI; 622/622 достижимость; **Play Mode NOT RUN**; skill-гейт — Phase 2; ручной путь новичка не пройден |
| **Воксельная шахта T-VOX** | 🔄 Код готов (26 `.cs` + Core 9, `MineScene_0_0`, сейв, свет, звук, SSAO, формы, модули); **Play Mode NOT RUN**; dormant до T-VOX10/11 (релизный гейт 0.3.0); T-VOX33/34 открыты; электрика после 0.3.x |
| **Звук T-SOUND01–18** | ✅ Код+ассеты (~555 клипов, `ProjectMixer`/`AudioMixProfile`, F11, 120 реплик толпы, музыка, станции, шахта); **Play Mode NOT RUN** |
| **Cloud Navigator / UI22** | ✅ Код: CN на `P`, легаси `CharacterWindow` выключено, секции Market/Repair/Dialog/Craft/Bag/Skills/Rel/Quests/Ship/Calendar/Customisation, Liquid Cloud для ~25 окон, `CloudToastView`, радиальный HUD T-UI23; **Play Mode NOT RUN**; P2-долги/2 шрифта/отказ от blur |
| **Бой/знания/квесты T-CB20/QKN01/KNFACT01** | ✅ Код: серверные гейты, hit-moment, бродкаст каста, E2E-фиксы, знания о заводах VEIL; **Play Mode NOT RUN**; анимации скиллов — placeholder до Mixamo; часть условий-заглушек |
| **900 NPC-квестов + 1 132 диалога** | ✅ Контент+валидация: 900 квестов (500/300/100, 100×9, 300 предметных, 2 ветки провала), 1 133 NPC/1 132 дерева; **Play Mode NOT RUN**; 1 остаточный major + P1 minor; `Data/Quests`, `Resources/Items`, `Data/Npcs` в `.gitignore` |
| **Stats-rev01 + 50 соц-навыков** | ✅ Код; **Play Mode NOT RUN** |
| **Экономика 2.0 + контракты** | ✅ Код+симулятор: 143 товара, 79 рынков, 20 NPC-судов, baseline −1,23 млрд → tuned +10,30 млн CR; 72 точки контрактов, живые таймеры, Free Traders, фракционные цены; **Play Mode NOT RUN**; MP-транзакции — P0/P1 |
| **Фермы/Гималаи/опоры/генератор шахт** | ✅ Контент+Edit-Mode: 59 ферм, 826 жителей, 60 `FARM_GEN`, 2 276 supports, 4 сайта глубоких шахт (150 м); T-FARMLIGHT01 — 6 982 источника света (риск цены); **Play Mode NOT RUN** |
| **Steamworks + StwFill** | ✅ Контент: 50 зданий, 190 механизмов, 65 дверей, 30 WAV, 2 069 домов с адресными пластинами; **Play Mode NOT RUN** |
| **Промышленные станции/пропсы** | ✅ 50 LifeSupport, 4 варианта VEIL (39 в сцене), ветряк v3, воздухо/водоочиститель, накопитель, тарелка, кран, 10 башен связи (≥650), 100 пропсов, LOD1 станций; **Play Mode NOT RUN** |
| **Корабли/модули/пады/ALT/паром** | ✅ Штурвал переработан, 49 модулей T1–T4 + визуалы, 20 капитанов, палубные навмеши, 71 пад (4 тира), ALT 1200–4450 м, радио T, «Гигант», станции парома; **Play Mode NOT RUN**; кастомизация корабля (цвет/геометрия) не начата |
| **Экипировка/оружие/пикапы** | ✅ 76 брони, 53 префаба оружия/гаджетов, 20 low-poly архетипов пикапов, дроп на поверхности; **Play Mode NOT RUN** |
| **NPC-торговцы/кузнецы/Variation** | ✅ 80 торговцев + 20 кузнецов, репутационные цены −75%…+100%, кузнец-апгрейд, ItemVariation API/окно; **Play Mode NOT RUN**; Variation не подключён к loot/pickup |
| **Толпа PRIMUM** | ✅ Стриминг 62 раскладки / 2 848 записей, pools 96/256, H0/H1 бой/диалог, JITTER-NPC PASS 29.11; **Play Mode NOT RUN** для большей части; в MP смерть/урон видит только хост (P0-4) |
| **Облака/атмосфера** | 🔄 v4 + 3.5 (шторма, градиент), луна/созвездия/снег/ветер; Compile 0/шейдеры; визуал/GPU/Play Mode — за пользователем |
| **Глобальная вода T-WATER01–06** | ✅ Код+террейн: SEA=450, ремап, 55 котловин, unlit-плоскость-follower, 496/496 руин, 39 заводов и 80 башен ≥650; **Play Mode NOT RUN**; плавание/рефлексы/реки/швы не в v1 |
| **Cable Studio / провода T-WIRE01** | ✅ v1 визуал: сети, чанк-меши, `CableRibbon`, искры, Studio (кисть/точки/связи), толстые жгуты, per-run, мультиселект, хаотичная скрутка; **Play Mode NOT RUN**; без физики/фурнитуры/автозаполнения |
| **Компаньоны** | ✅ 2 базовых + 20 mid-poly, прогрессия, 20 рецептов, `CompanionBench`; **Play Mode NOT RUN** |
| **Производительность T-PERF** | 🔄 T-PERF26–70: сцена 716→26,8 МБ, PRIMUM `CITY_BAKED`, crowd-стриминг, сняты спайки загрузки/аудио/CombatServer/DockingWorld/FO; ожидания Editor 63–66 мс avg; **Play Mode NOT RUN**, вход/выход Play не сокращены; отложена диета объектов |
| **Floating Origin** | 🔄 Живой хостовой ребейз F8/F9/авто, каталог 313 entries (missing=0), 09S-пайплайн, MineScene co-shift; **`runtimeRebaseReadiness = NOT_READY`**; `Respawn_Default` в воздухе; MP-блокеры T-MPREV01 |
| **Мультиплеер 2+ клиента** | ⚠️ Только аудит T-MPREV01 (9 доков, план P0–P3), код не правился: чистый клиент не стартует, посадка мертва, FO только от хоста, админ-RPC, pickup/drop, транзакции, NT кораблей, сцены/стриминг |
| **Документация/версии** | 🔄 522 новых файла в docs; но README/план/changelog/roadmap/ProjectSettings.bundleVersion отставали; `global_needtotest` не пополнялся с 06.11; optimization ITERATIONS на T-PERF28 |

---

## 6. Открытые хвосты

- **Проверка Play Mode**: почти все новые системы (GT01, VOX, звук, CN/UI22/23, экономика, контракты, фермы/Гималаи, Steamworks, станции, вода, снег, луна, облака-3.5, корабли/ALT, экипировка, торговцы, квесты/диалоги, толпа) — **NOT RUN**; 51 новый `.md` содержит «NOT RUN». Ручная проверка — за владельцем.
- **Воксельная шахта**: релизный гейт T-VOX10/T-VOX11 (шахта dormant), T-VOX20d, T-VOX33 (перф Standalone), T-VOX34 (финальные доки/приёмка); атлас T-VOX30b отменён; электрика T-VOX40–45 — после 0.3.x.
- **Floating Origin**: `runtimeRebaseReadiness = NOT_READY`; 19.12-фикс `ScanCatalog` не проверен хостом; `Respawn_Default` в воздухе; `Physics.WriteColliderPoses` 499 мс; для MP — фокус от хоста/неполный клиентский handler/late-join/scope.
- **T-MPREV01**: все P0–P3 (pure client, посадка, FO MP, толпа, админ-RPC, pickup/drop, admission движения, NT кораблей, сцены/Build Settings/`unloadDistance`, транзакции/идемпотентность, снапшот модулей/груза, механизмы, кэши после ребейза) — план есть, код не тронут.
- **Крафт GT01**: skill-гейт Phase 2; ручной путь новичка/Bake/F8-F9/станции; непочиненные temp-генераторы спеки; архивный стенд ссылается на удалённые рецепты; 58 рецептов с дублями выходов; 21 предмет компаньонов без visualPrefab; «3 несвязанные цены»; `.meta`/gitignore-риск чистого клона.
- **NPC-контент**: 1 остаточный major (`npcq_c014_l4 / witnessFailText`) + P1 minor в 7 срезах; `dlg_recipe_master_ignatius` нода `unlocked_all` недостижима; Зипун делит дерево с Мирой; квест-условия `KillEntity`/`CargoHasItem`/`PlayerInZone`/`WasNodeVisited` всегда false; нет маркера цели на карте, hotkeys 1–9, награды в журналах, поиска по знаниям; `Data/Quests`/`Resources/Items`/`Data/Npcs` в `.gitignore`.
- **UI**: T-UI22 P2-долги (CommPanel, ShipCargoConsole, InventoryWheel, QuestTracker USS-баги, Keybindings/RebindPrompt, Customisation standalone); два шрифта; «настоящий blur» не делается; SkillTree в Bootstrap — «визуально развалено, NOT RUN»; остатки MCN #10/#12/#14/#15; DTO без версии; валидатор квестов не знает новых целей.
- **Перф/загрузка**: вход/выход Play остаются долгими (≈74–100 с выход, ≈100–118 с вход; teardown ~40 с); отложены ленивый `ItemRegistry`, диета `HimalayaEast_Generated`/StwFill, `EnterPlayModeOptions (Reload Scene)`, `MergePrefabs`, flat-бейк 8 469 префаб-инстансов, `ShipDeckNav` AddNavMeshData 51 мс, `MinePortalService.BuildWorld` 43 мс, `Canvas.SendWillRenderCanvases` 2,2 мс; риск цены пула 6 982 источников после T-FARMLIGHT01 (3,4–14,3 мс — неизвестно).
- **Экономика**: Play-тест не проводился; `T-ECON06` без миграции старых тестовых сейвов; T-MKT-PRICE01 вне области — пустые `MarketConfig` Secundus/Tertius/Quartus и `PRIMIUM_TEST_ZONE`; симулятор не заменяет рантайм.
- **Вода/облака/атмосфера**: плавание/плавучесть/рефлексы/реки/швы террейна не в v1; визуальная приёмка 44/45/47–51 v4, штормов 3.5, луны/снега — за пользователем; GPU-замеров нет.
- **Провода**: фурнитура/автозаполнение/кондуиты/текстура свивки (T-WIRE02–05); переименование сети оставляет старые меши; gitignore для `Generated/Wires/*` не решён.
- **Компаньоны**: 21 легаси-предмет без visualPrefab; Play Mode NOT RUN.
- **Процесс/документы**: `global_needtotest` не пополнялся с 06.11 (201 открытых кейсов, 0 закрытых) — новые чек-листы разбросаны по отдельным докам; `ProjectSettings.bundleVersion` = 0.1.0 (нужно синхронизировать при удобном случае — правка ProjectSettings только с одобрения владельца); `GLOBAL_ROADMAP` — ревизия 07.08.2026 (v0.1.0); `docs/gdd/GDD_INDEX` — v1.1/04.08; `MainMenuWindow.cs` дефолт `"0.1"`; `docs/world/optimization/ITERATIONS.md` застрял на T-PERF28.
- **Steam (Valve)**: достижения/облако/магазин/кооп — не начаты; `T-STEAM*` — игровой район Steamworks.
- **Отложенные продуктовые решения**: толпа в MP (косметика vs серверные промоуты), диета объектов/`EnterPlayModeOptions` (ProjectSettings — нужно одобрение), «настоящий blur», два шрифта, T-VOX30b закрыт, будущая электрика шахты.

---

*Диапазон: `8c19df5cd` (v0.2.10) → `28376eae0` (HEAD, v0.3.0). 623 коммита, 18 135 файлов, 623 коммита одним автором за 23 суток. Маркер в `BootstrapScene.unity` = `0.3.0`; версия периода — 0.3.0.*
