# План разработки ММО "Project C: The Clouds" на Unity

**Последнее обновление:** 19 декабря 2026 г. | **Текущая версия:** `v0.3.0` (маркер в `BootstrapScene.unity` — `0.3.0`; `ProjectSettings.bundleVersion` отстаёт и не синхронизирован)

> **Актуальный срез проекта (0.3.0):** `docs/dev/PROJECT_STATE_v0.3.0_2026-12-19.md`
> **Ретроспектива периода 0.2.10 → 0.3.0:** `docs/dev/RETRO_v0.2.10_to_v0.3.0_2026-12-19.md`
> **Changelog по версиям:** `docs/changelogs.md`

## Актуальное состояние на v0.3.0 (19.12.2026)

За 23 суток (26.11–19.12.2026) в проекте прошло **623 коммита** (0.2.10 → 0.2.35 → 0.2.60 → 0.2.95 → 0.3.0). Это крупнейший контентно-системный рывок: помимо визуального наполнения закрыты целые игровые пласты из будущих вех.

| Направление | Что есть на 0.3.0 | Статус |
|---|---|---|
| **Крафт GT01** | 622 GT-предмета, 3 354 рецепта (3 306 GT + 46 легаси; спека 622/3 308), 13 станций (6 легаси + 7 GT: Crusher, Smelter, FormingPress, Lathe, Wiremill, Assembler, ChemicalReactor), 7 чертежей, OR/ANY-слоты, химия, one-screen UI | ✅ код+контент; **Play Mode NOT RUN**; skill-гейт — Phase 2 |
| **Воксельная шахта T-VOX** | `MineScene_0_0` (портальная сцена), общий мир, жилы GT v2, обвалы, балки/формы клетки, mesh-модули, свет 0..15, SSAO-рендерер, `VoxelMine.json` v2, звук, «Камень»/каска/поясной фонарь | 🔄 код готов; **dormant до T-VOX10/11** (релизный гейт 0.3.0); runtime NOT RUN |
| **Звук T-SOUND01–18** | `ProjectMixer` + `AudioMixProfile`, F11-тюнер, шаги/эмбиент/город/порт/музыка/дальний металл/голоса, 120 реплик толпы, 26 линий диспетчера, 555 клипов в `_Project` | ✅ стек+ассеты; **Play Mode NOT RUN** |
| **Cloud Navigator + UI** | CN на `P` (Aura-мод, 44 файла: Карта/Атлас/Навыки/Рынок/Ремонт/Диалог/Крафт/Журнал/Корабль/Календарь/Кастомизация), легаси-`CharacterWindow` выключен; T-UI22 Liquid Cloud (~25 окон), `CloudToastView` (T-UI21), радиальный HUD T-UI23 | ✅ код; **Play Mode NOT RUN**; P2-долги |
| **Квесты/диалоги NPC** | 907 квестов (7 базовых + 900 в `NPCPool`: 500/300/100, 100 цепочек × 9, 300 предметных, 2 ветки провала), 1 132 диалога на 1 133 NPC, 100 торговых столов (80 торговцев + 20 кузнецов) | ✅ валидация 0/0; **Play Mode NOT RUN**; 1 major + P1 minor |
| **Бой/знания E2E** | Серверные гейты скиллов, серверный hit-moment, бродкаст каста, честные отказы/тосты, знания о заводах VEIL; 50 социальных навыков; Stats-rev01 (STR/DEX/INT, XP) | ✅ код; **Play Mode NOT RUN**; анимации скиллов — placeholder до Mixamo |
| **Экономика 2.0** | 143 товара / 79 рынков / 20 NPC-судов; 1000-дневная симуляция: baseline −1,23 млрд → tuned +10,30 млн CR; 72 точки контрактов с живыми таймерами; Free Traders на мегаферме; репутационные цены −75%…+100%; ItemVariation | ✅ код+симулятор; **Play Mode NOT RUN**; MP-идемпотентность/транзакции — P0/P1 |
| **Мир: фермы/Гималаи** | 59 генеративных ферм `HimalayaEast`, 826 жителей, 60 `FARM_GEN`, 9 специализаций, 2 276 ассетов опор, 4 сайта глубоких шахт (150 м, грот, лифт) | ✅ контент+Edit-Mode; T-FARMLIGHT01 — 6 982 источника света (риск цены); **Play Mode NOT RUN** |
| **Мир: Steamworks + станции** | Steamworks-квартал: 50 зданий, 190 механизмов, 65 дверей, 2 069 домов StwFill; 50 LifeSupport, 4 варианта VeilFactory (39 в сцене), ветряк v3, очистители, тарелка, кран, 10 башен связи, 100 пропсов | ✅ контент+Edit-Mode; **Play Mode NOT RUN**; это игровой район, не Valve Steam |
| **Вода/облака/атмосфера** | Глобальная вода SEA=450 (ремап террейна, 55 котловин, unlit-follower, 496/496 руин); облака v4+3.5 (шторма, градиент); луна, созвездия, снег, ветер | 🔄 код/контент; визуал/GPU/**Play Mode NOT RUN**; плавание/рефлексы/реки не в v1 |
| **Корабли/модули** | Штурвал переработан; 49 модулей T1–T4 + визуалы; 20 капитанов; 71 док-пад (4 тира); ALT-коридоры 1200–4450 м; радио T; «Гигант»; станции парома | ✅ код+контент; **Play Mode NOT RUN**; кастомизация корабля (цвет/геометрия) не начата |
| **Экипировка/предметы/торговцы** | 76 брони, 53 префаба оружия/гаджетов, 20 low-poly архетипов пикапов, 80 торговцев + 20 кузнецов PRIMUM, ItemVariation (API) | ✅ код+контент; **Play Mode NOT RUN**; Variation не подключён к loot/pickup |
| **Толпа** | Стриминг 62 раскладок / 2 848 записей, пулы 96/256, бой/диалог (H0/H1), JITTER-NPC PASS 29.11 | ✅ код; **Play Mode NOT RUN**; в MP смерть/урон видит только хост (P0-4) |
| **Производительность** | T-PERF26–70: `WorldScene_0_0` 716 МБ → **26,8 МБ**; `PRIMUM_CITY_BAKED`; crowd-стриминг; сняты спайки аудио/CombatServer/DockingWorld/FO-rebase | 🔄 Play Mode NOT RUN; вход/выход Play не сокращены; диета объектов отложена |
| **Floating Origin** | Живой хостовой F8/F9/авто-ребейз; каталог **313 entries** (missing=0); пайплайн 09S; `MineScene` co-shift | 🔄 `runtimeRebaseReadiness = NOT_READY`; `Respawn_Default` в воздухе; MP-блокеры |
| **Мультиплеер 2+ клиента** | Только аудит `T-MPREV01` (9 доков, план P0–P3), код не правился | ⚠️ блокер: pure client не стартует, посадка мертва, FO только от хоста, админ-RPC, pickup/drop, транзакции, NT кораблей, сцены |
| **Тесты/CI** | Своих тестов нет (Tests пусты), только Edit-валидаторы/бенчи; CI — только GitHub Pages | ⚠️ Play Mode проверяет пользователь |

**Ключевые цифры кода/контента:** Unity 6000.5.2f1, URP 17.5.0, NGO 2.13.0, Input System 1.19.0; **1 348 `.cs`** в `Assets` (в `_Project` 1 219: 873 runtime / 346 editor, ~346 тыс. непустых строк), 162 namespace, своих asmdef нет; **958 префабов**, **14 252 `.asset`** (≈6,4 тыс. SO), 657 `.mat`, 39 кастомных `.shader` + 26 `.shadergraph`, 555 аудиоклипов в `_Project`, 202 иконки; 1 863 `.md` в `docs/`. Полностью — в `docs/dev/PROJECT_STATE_v0.3.0_2026-12-19.md`.

**Главный вывод:** проект сильно опередил старую веху 0.3.0 «Кор-визуал: корабли и окружение» — фактически закрыты крупные части 0.4–0.6 (звук, UI, навыки, крафт, контент, шахта). Узкое место — не контент, а **Play Mode-верификация (NOT RUN), мультиплеер (T-MPREV01), релизный гейт шахты (T-VOX10/11), время входа/выхода Play и синхронизация версии/документации**.

---

## История обновлений

> **Что нового (26 ноября – 19 декабря 2026):** **v0.2.10 → v0.3.0.** 623 коммита (`8c19df5cd..28376eae0`; промежуточные маркеры 0.2.35 / 0.2.60 / 0.2.95). **Крафт GT01:** 622 предмета, 3 354 рецепта, 7 GT-станций (13 всего), 7 чертежей, OR-слоты, химия, one-screen UI, 34 иконки, 622/622 достижимость. **Воксельная шахта T-VOX00–38:** `MineScene_0_0`, `VoxelWorldHost`, жилы v2, формы/балки/обвалы, mesh-модули, свет 0..15, SSAO-рендерер, сейв `VoxelMine.json`, звук; dormant до T-VOX10/11. **Звук T-SOUND01–18:** микшер/`AudioMixProfile`, F11-тюнер, 120 реплик толпы, музыка, шаги, дальний металл, голоса/звуки персонажа, станции, ~40 коммитов. **UI:** Cloud Navigator на `P` (44 файла) как единый хаб; секции Market/Repair/Dialog/Craft/Bag/Skills/Rel; T-UI22 Liquid Cloud (~25 окон), T-UI21 тосты, T-UI23 радиальный HUD; легаси-`CharacterWindow` выключен. **Бой/знания/квесты:** T-CB20 (серверные гейты, hit-moment, бродкаст каста), T-QKN01, T-KNFACT01; **900 NPC-квестов** + **1 132 диалога** на 1 133 NPC; 50 соц-навыков; Stats-rev01. **Экономика 2.0:** 143 товара/79 рынков/20 NPC-судов, симуляция 1000 дней (−1,23 млрд → +10,30 млн CR), 72 точки контрактов с живыми таймерами, Free Traders, 80 торговцев + 20 кузнецов, ItemVariation. **Мир:** 59 ферм `HimalayaEast` + 826 жителей + 2 276 опор, Steamworks-квартал (50 зданий, 190 механизмов, 2 069 домов StwFill), 50 LifeSupport, VeilFactory A–D (39), ветряк v3, очистители/накопитель/тарелка/кран/10 башен связи, глобальная вода SEA=450, снег, луна/созвездия, облака 3.5 (шторма), Cable Studio (провода-визуал), компаньоны (2+20). **Корабли:** штурвал T-SHIP-FLIGHT01, 49 модулей T1–T4 + визуалы, 20 капитанов, 71 док-пад (4 тира), ALT-коридоры, радио T, «Гигант», станции парома. **Перф:** T-PERF26–70 — `WorldScene_0_0` 716 МБ → 26,8 МБ, `PRIMUM_CITY_BAKED`, crowd-стриминг 62 раскладки/2 848 записей, `ZonePollHub`, аудио-`LoadAsync`, снятие спайков. **Мультиплеер:** аудит T-MPREV01 (только доки, P0: pure client не стартует, посадка мертва, FO только от хоста, админ-RPC, pickup/drop, транзакции, NT кораблей); FO `runtimeRebaseReadiness = NOT_READY`; каталог 313 entries (missing=0). Почти всё новое — **Play Mode NOT RUN** (за владельцем). Полные отчёты: `docs/dev/RETRO_v0.2.10_to_v0.3.0_2026-12-19.md` и `docs/dev/PROJECT_STATE_v0.3.0_2026-12-19.md`.
>
> **Что нового (08–14 сентября 2026):** **v0.1.60.** Floating Origin — крупный интеграционный slice и набор контрактов для палуб кораблей, NPC, погоды, камеры, респауна и сохранений. Исторические verify-прогоны были положительными, но текущий аудит v0.1.85 отдельно фиксирует, что concrete adapters, runtime installation, live manifest/participant admission, controlled rebase/rollback и `runtimeRebaseReadiness` ещё не доказаны. Свет — малая интеграция (T-LIGHT01–09): ночные фонари (realtime), фикс ночной экспозиции, Lighting Settings мира. Подробности: `docs/dev/RETRO_FO_LIGHT_2026-09-14.md` и `docs/world/floatingorigin/06AP_CONSOLIDATED_INTEGRATION_STATUS.md`.
>
> **Что нового (14–21 сентября 2026):** **v0.1.60 → v0.1.85.** Ретроспектива группирует изменения как 41 коммит, но точечная проверка Git для диапазона `2e998329..28772325` показывает 105 коммитов и 174 изменённых файла (`+97324 / −39330`). Добавлены паромная ветка, новый content/bake pipeline, ViewDistance-пресеты, VeilController → CLOUD_system, единый террейн и генеративные руины, server-authoritative ship fixes FIX01–12, world map и compass rose, Admin F12 и PerfHUD-подготовка, DayNight/Calendar-обновления, NPC-ship route fixes, named crew и DistantFocus. Полный отчёт: `docs/dev/RETRO_v0.1.60_to_v0.1.85_2026-09-21.md`.
>
> **Что нового (22–28 сентября 2026):** **v0.1.85 → v0.1.91.** 118 коммитов (`b39549b8..c7e11be9`): паром доведён до персистентности веток + carry-рестор + platform-rescue (T-PAROM-13…22, постмортем серии 04…12); NPC-навигация — лидар-веер VFH, вотчдоги сближения, граф Дейкстры, PeakRegistry-диски, воздушные магистрали AIR01…03e (LOS 92% → 97%, v0.1.90); тишина 119 точек логов; перф-расследование зон/ветра (T-PERF02, GC зон −27%); камера SHRINK/REST/RECOVER (T-CAM17/18, v0.1.91); чанк-лоадер закрыт ресёрчем (legacy 2K deprecated); ключи fail-closed (T-KEY-10/11), приватные детали трюма (T-CARGO-UI-03 Phase 1), F12 Маршрут+Тесты (T-ADM-08/09). Арт: смоделены фермерские поселения 0-0 и 0-2, мегаферма-рефайнери, корабль «Гигант» (самый большой в игре, плавучий город на 300+ человек). Полный отчёт: `docs/dev/RETRO_v0.1.85_to_v0.1.91_2026-09-28.md`.
>
> **Что нового (29 сентября – 06 ноября 2026):** **v0.1.91 → 0.2.0.** 366 коммитов (`c7e11be9..0c45f778`): PRIMUM — город доведён до merged-префабов/коллайдеров (10 811)/дверей (2 363)/света (2 087 источников, пул ≤96)/HLOD (5.41M → 267k трианглов)/процедурных материалов (0 URP/Lit), Y-up rebase 22 чанка; фермы 0-0…0-4 + MEGA_REFINERY_1 (90–121 батчей, 89 коллайдеров мегафермы); NPC-корабли — визуальный грейфт 17 кораблей + rebake навмешей, LOR/ALB; паром T-PAROM-23…27 (интерполяция `s`, синк физики, гашение краёв в метрах); камера T-CAM22…25 (SpringArm на платформе, высокая скорость); загрузка T-LOAD01 (экран загрузки + предзагрузка за меню, вход с первого клика); UIv2 — порт MainMenu (v4-2) и Cloudy Navigator (шаги 0–9 + A7–A13), 168 иконок (379 файлов, 17 категорий); T-CULL01 финальная приёмка (Stage 8 PASS, P1 2229 DC, L1–L6 свет); T-HOUSE01 нумерация домов + discovery на карте (534 маркера, радиус 15 м). Полный отчёт: `docs/dev/RETRO_v0.1.91_to_v0.2.0_2026-11-06.md`.
> **Что нового (06–26 ноября 2026):** **v0.2.0 → 0.2.10.** 185 коммитов (`bbeb900b..8c19df5c`): T-PERF01…25 — глобальная оптимизация по Profiler-замерам (SendTriggerEvents self −99.8%, мусор колбэков 65 703 КБ → 0, нативные NavMesh-warning 671 → 18, FO-исполнитель −77%); облака v4 T-CLOUD43…51 (dual-HG, form/detail/stable, half-res + temporal, sun-space self-shadow); MotionBricks T-MB01…06 — ресерч с STOP-вердиктом, в билд не попал; ELIO — внешний JS-прототип правил + сайт; FENCE/SplineRoad — генератор заборов и дорог (self-check 25/25); PRIMUM_PORT v2/v3 разметен в сцене; T-CHAR-RIG01/02 — 106/106 Humanoid-ригов; T-NS-DEPART4/5 + T-SHIPDECK-01/02 — вылеты NPC и палуба игрока; T-BUILD01 — player-сборка. Полный отчёт: `docs/dev/RETRO_v0.2.0_to_v0.2.10_2026-11-26.md`.
>
> **Предыдущее обновление (5–20 августа 2026):** **v0.1.20 → v0.1.21.** Contract core refactor: разделены board offers, active contracts и terminal history; добавлен полный Receipt flow `Accept → Claim Cargo → Transport → Submit`, серверная валидация доставки и rollback при ошибках persistence. **v0.1.21** — локализационный фикс. Подробности: `docs/changelogs.md` и `docs/dev/RETROSPECTIVE_2026-08-17.md`.
>
> **☁️ Cloud Ocean 3.0 (T-CLD01, T-CLOUD02..42):** ~75 коммитов. Объёмная система облаков — 🟢 продакшн-готово. Volumetric raymarch (4 слоя 800–7000м), цветовые рампы день/закат, light march (HG g=0.7 + multi-scatter), half-res + blue-noise + temporal. Интерактивность: LocalDensityBuffer (96³), корабельный след (displacement + кильватерный конус), VFX contrail, штормовые ячейки (procedural cellular-форма «цветная капуста», иммунны к displacement, runtime save/load, anti-banding). Источник правды: `docs/world/CLOUD_system/3.0/STATUS.md`.
>
> **🧩 Unified Quest Graph v5 (T-QEDIT v1–v5.22, T-U01–U10):** ~41 коммит. Единый нодовый редактор NPC+Dialog+Quest в одном окне GraphView (тонкий слой над существующими SO, Undo/Redo, resizable-ноды). DialogTreeEditor v2 (T-DLG01) — редактируемые рёбра, drag-and-drop. QuestDefinitionEditor (T-QUEDIT), drag-and-drop наград/целей (T-QREWARD), NpcDefinition editor (T-NPC24).
>
> **🧠 Knowledge System v2/v3 (T-KNOWLEDGE-V2, T-KNOW-V3):** ~18 коммитов. Знания/скиллы/рецепты: открытие через KnowledgeRevealTrigger, потеря при смерти, гейты крафта, строковый recipeId, KnowledgeToast, кастомные редакторы SkillNodeConfig/QuestDefinition, SocialSkillTreeWindow.
>
> **🚶 NPC Activity Anchors (T-NPC-S23):** Transform-якоря Work/Sit/Sleep/Socialize, стейт-машина AnchorState (NeedMove→Moving→Active), random выбор точек.
>
> **🔧 Фиксы:** краш билда (InvestigateAnimator → `#if UNITY_EDITOR`), WindZone → ShipWindZone (конфликт с Unity), авто-снап камеры (T-CAM15), persistentShipId (T-KEY-FIX), Edge Detection пост-процесс (T-VFX01), mesh collider combiner.
>
> **Предыдущее обновление (22–28 июля 2026):** **71 коммит, 11 направлений.** Версия v0.0.70. Подробная ретроспектива: `docs/dev/RETROSPECTIVE_0.0.70.md`.
>
> **🎥 SpringArmCamera (T-CAM01..15):** Полный цикл — 17 коммитов. Collision avoidance (SphereCast), Camera Lag + Anti-Pop + Adaptive Distance, Occlusion Fade (dither shader), FOV Dynamics + Auto-Center, Over-the-shoulder offset, Mouse dead-zone + эксп. decay, Zoom колёсиком, Near-clip защита. Чистка legacy ThirdPersonCamera.cs.
>
> **⚡ Performance (T-PERF01..09):** Профилирование 14 подсистем через ProfilerMarker. Runtime HUD + CPU Budget + NGO Metrics. Устранение ритмичных лагов: NavMesh re-registration разброс 0→10s + cooldown 30s, архитектурный рефакторинг FindObjectsByType. Подавление GC-аллокаций NotifyNavMeshAdded (filterLogType=Exception). Guard 15+ unguarded Debug.Log → `_debugLog`/`#if UNITY_EDITOR`. SplineWindZone оптимизация: stagger detection + static ship registry.
>
> **🌬️ Wind System Refactor (T-WIND03):** Централизованный процессинг в WindManager с round-robin и per-zone throttling. AABB-предфильтр перед GetNearestPoint. Fix: ZoneRuntimeState struct→class (счётчик не сохранялся в словарь).
>
> **🔧 Core Fixes (T-CORE14..17):** ~35 compiler warnings устранено (obsolete APIs, unused fields, CS0253, TMP). Runtime-спам подавлен: downgrade severity для NavMesh/PadStateSync/meziy/KeyRod/StationRoot/ResourceNode. Verbose init/save/restore под `Debug.isDebugBuild`.
>
> **🔧 Docking Fix (T-DOCK15):** Retry-cooldown + авто-регистрация в `_occupiedPads` → спам «Pad Occupied» в FixedUpdate устранён.
>
> **💾 Persistence Fix (T-PERSIST-FIX):** Deadlock `_restoreCompleted` + ThreadPool persistentDataPath исправлен.
>
> **🕐 TimeManager (T-TIME01):** Игровой календарь, персистенция, UI, квестовые триггеры. CalendarConfig ScriptableObject.
>
> **📚 Docs Audit (T-DOCS01):** Структуризация docs/dev — 38 файлов → целевые папки. Аудит и очистка — ~180 файлов в архив. Актуализация ссылок в GDD. Переработан Character/00_README.md.
>
> **🧹 GIT01:** Бинарные ассеты (scenes, prefabs, shaders) вынесены в Lore VCS.
>
> **Предыдущий спринт (7–21 июля 2026):** **134 коммита, 17 эпиков.** Подробная ретроспектива: `docs/dev/retrospective_d1850f6c_to_HEAD.md`.
>
> **⚔️ Боевая система:** Полный цикл ranged/throwables (луки, арбалеты, ружья, гранаты) + projectile/throw visuals. Унификация иерархии оружия (3→2 типа). Skill Tree: persistence, cooldown per skill, slot bindings save/load, throwCount consumption. Targeting: Q/E cycling, outline highlight (URP shader), obstruction check.
>
> **🎯 VFX System (Phase 0-2):** Data model (11 полей в SkillNodeConfig) → Runtime (ISkillVfxProvider + SkillVfxService + ObjectPool) → 4 primitive prefabs + назначение на 27 скиллов. NPC VFX унификация.
>
> **💥 Damage Numbers:** World Space TMP + pool + Billboard + distance scaling для всех типов атак, AOE и критов.
>
> **📊 Stats Architecture Refactoring (T-STAT01..05):** Аудит (10 проблем) → 5 этапов исправлений. Единая формула Player/NPC: `StatsToFlat(tier) = tier * 5 + 10`. StatBucket вместо flat struct. StatsConfig → 3 SO. Equipment multipliers applied.
>
> **👾 NPC Unified Behavior (Phase 1-4, S01-S21):** NpcSocialBrain — центральный контроллер. Patrol, Flee, Grudge, Emotions, Morality, Group Tactics, Cover, Surrender, FactionSystem, VengeanceMemory, Full Idle. Код-ревью: 3 P0 + 2 P1 + 3 P2 исправлено. Статические реестры (AllBrains/AllCoverPoints/AllSitPoints) вместо FindObjectsByType.
>
> **🎓 NPC Skills:** NpcSkillSet + NpcSkillOverride (data layer) + multi-source assignment + NpcSkillSetEditor.
>
> **⚙️ NPC Systems:** Spawn Cycle Control (конечные волны + перезапуск), Loot Config (визуал + лут-таблица в инспекторе), NPC AOE/Ranged/Throwables + Debug visualization.
>
> **🔧 Crafting:** Глубокий аудит → 12/12 fixes (5 критических + 7 техдолгов).
>
> **⛏️ Mining:** Аудит + критические fixes (disconnect handler, WorldEventBus XP path, copy-paste bug).
>
> **📜 Quests:** Двойной аудит → диагностика утерянных ассетов (FactionDefinition, NpcDefinition, QuestDefinition).
>
> **🖥️ UI:** Переработка блока характеристик (цвета per-stat, tier-рамки, font-size 11px). DialogWindow fix. Кнопка «БРОСИТЬ» в инвентаре. Pickup перенесён с E на F.
>
> **📚 Документация:** `docs/dev/retrospective_d1850f6c_to_HEAD.md`, `docs/dev/ITERATIONS.md`, 6 аудитов, 15+ итерационных логов.
>
> **Speed-run 14–21 июля:** **134 коммита, 21 рабочий поток.** Подробная ретроспектива: `docs/dev/RETROSPECTIVE_2026-07-14_2026-07-21.md`.
>
> **🏗️ Editor Tools (T-TRADE01-04, T-MOD01-03, T-DOCK-Editor, T-SHIP01/06-08, T-NS-TOOL01, T-NPCEDIT01-02, T-EDITOR01, T-NPC-S01-EDITOR, T-NPC-01-EDITOR):** Кастомные редакторы для MarketConfig, TradeDatabase, MarketZone (inline на сцене), ModuleShopDB, RepairManager, DockStationController (inline Definition+Duplicate), ShipController (8 foldout+Runtime), ShipSummaryWindow (сводный по всем кораблям), ShipPresetCreator (универсальный), NpcShipScheduleOverviewWindow (3 вкладки), NpcShipController, NpcShipSchedule, NpcSpawnerConfig, NpcBrain, NpcSocialBrain. Унификация меню Tools/Project C, чистка старых editor-скриптов, Collapse/Expand для NPC редакторов.
>
> **🚢 NPC Navigation (T-NS-N01, T-NS-BZ01-07, T-NS11):** Class-based speed + override toggle для NavTick. Ship-to-Build avoidance (проход сквозь здания). AvoidancePriority, ZoneShape (Sphere|Box), Raycast escape corridor из Π-образных доков. Фикс detectCollisions=false на платформе NPC-корабля.
>
> **💾 Persistence (T-PERSIST, T-PLAYER-PERSIST, T-PSHPER):** Ship Position Persistence (core). Player-ship persistence: freeze → save → restore → ship-proximity respawn. Фиксы: isEngineRunning в DTO, LastShip вместо IsInShip, save-before-restore timing race, UXML-артефакты. Кнопки «СПАСЕНИЕ» (EscMenu) и «Вызвать корабль» (RepairManager, за кредиты). Архитектурная справка.
>
> **🌬️ Spline Wind Corridors (T-WIND02 + T-WIND03):** SplineWindZone — сплайновые ветровые коридоры. T-WIND02: reverseDirection, centeringStrength, HUD K4 displayName. T-WIND03 (v0.0.70): централизованный процессинг в WindManager с round-robin + per-zone throttling, AABB-предфильтр, fix struct→class.
>
> **🏛️ Faction Unification + Knowledge System (T-FACTION-UNIFY, T-FACT01, T-KNOW):** NpcFaction → FactionDefinition объединение (A-F). Выпадающий список фракций в редакторах, таб «🏛 Factions» в NpcWorldInspector. Server-authoritative Knowledge System с UI фильтрацией.
>
> **👤 Civilian NPC (T-CNPC-01):** [Mira] — CharacterController + HumanM_Model + Animator. AI+Quest через репутацию. Фикс атрибуции attackerClientId. Руководство по настройке NPC.
>
> **🔧 DockPadVisualMarker v2→v5 (T-DOCK-14*):** 16 коммитов от `[ExecuteAlways]` до гибрида SerializeField+код. URP/Unlit шейдер, alpha-пульсация, fallback-материал. Стабилен.
>
> **⚙️ Core fix (T-CORE):** Загрузка сцен по полным путям вместо имён — решение проблемы коллизии имён сцен.
>
> **🎮 Ship Presets & Engine (T-SHIP04-08, T-ENG02, T-SHIP-SHAKE):** Medium/Heavy/HeavyII пресеты. NavMesh по имени корабля. Фикс розовых материалов (sharedMaterial из ассета). ShipRootReference return to root. Fix disembark — визуалы не реагируют на WASD без пилота. NPC Fallback — визуалы на Rigidbody.
>
> **💰 Prices refactoring (T-MOD04, T-MODUL):** Все цены централизованы в NPC RepairManager. Кнопка «Вызвать» в RepairManagerWindow.
>
> **🧹 Docs & Roadmap:** GDD v2, roadmap v2, README update.

> **Предыдущее обновление (30 июня 2026):** **Character Customisation L1+L3+L4 ✅ + v0.0.35.** Полный цикл — 6 документов дизайна → 15 C# файлов (CustomisationSave, DTO, ClientState, Applier, UI Window) → M/F переключение, 6 пресетов тела, 2 стиля волос, цвета кожи/волос/одежды, AnimatorOverrideController. UI по паттерну SkillTreeWindow. Bug #1 (domain reload → heightScale=0 → персонаж невидим) исправлен.
>
> **NPC Enemy System P0-P2 ✅:** NpcBrain FSM (Idle→Chase→Attack→Dead), NpcSpawner с surface validation/rate-limit/leash, goblin prefab (NetworkObject), 5-state AnimatorController, passive/aggressive/neutral поведение, loot pickup.
>
> **Real-Time Combat MVP ✅ + Skills Phase 1-4 ✅:** 24+ файла боевого ядра — DamageCalculator (hit/miss/crit/armor/skills), AOE (5 формул), SkillTreeWindow UI (graph+zoom/pan+badges), 27+ Skill SO, SkillAnimationPlayer (runtime override controller), Weapon/Armor/Technique catalogs, raycast targeting.
>
> **Character Animations 🔄 v0.5.1:** BlendTree directional movement (MoveX/MoveY), combat clips (idle/walk/run/attack/death), female override controller.
>
> **Input System ✅ Phase 1-2.5:** InputBindingsConfig SO (31 binding), EscMenu, key rebinding, save/load/reset через PlayerPrefs.
>
> **Equipment Visual Phase 2 ✅:** CharacterEquipmentVisualApplier (bone mapping, visual sockets), equip bug fix (rate-limit N callback).
>
> **NPC Ships M3.2.15:** ✅ Подробнее — см. ретроспективу `docs/NPC_others_peacfull/pc_ship/99_RETROSPECTIVE.md`.

> **Предыдущее обновление (24 июня 2026):** **NPC Ships M3.2.15 — первый рабочий round-trip ✅.** 27 коммитов, полный ретроспективный анализ: `docs/NPC_others_peacfull/pc_ship/99_RETROSPECTIVE.md`.

> **Предыдущее обновление (17 июня 2026):** **T-CARGO-06: Per-instance лимиты трюма + модульное расширение.** Cargo лимиты перенесены из статического `ShipClassLimits.Get(cls)` в Inspector-editable поля `ShipController`. ~3 ч. См. `docs/Ships/cargo_system/CARGO_REFACTOR_PLAN_2026-06-17.md` §T-CARGO-06.

> **Предыдущее обновление (17 июня 2026):** **Cargo System v2 (Trade-интеграция) — рефакторинг завершён.** Cargo больше не отдельный `MonoBehaviour` (ProjectC.Player.CargoSystem удалён) — теперь подсистема Trade: `ProjectC.Trade.Core.CargoData` (POCO) + `TradeWorld._cargoCache[shipId]` + `OnCargoChanged` event. Штраф скорости `GetSpeedPenalty` — серверная формула, реплицируется через `NetworkVariable<float>` в `ShipController._serverCargoPenalty`. Маппинг `ShipFlightClass → ShipClass` через `ShipClassMappingConfig` SO (inspector-editable, `Resources/ShipClassMapping.asset`). Столкновения: `ShipController.OnCollisionEnter` → `TradeWorld.TryDamageCargo` → dangerous leak (5%×10%), fragile marked. Параметры — `ShipCollisionDamageConfig` SO (`Resources/ShipCollisionDamage.asset`). Удалены: legacy `CargoSystem.cs` MonoBehaviour, 3 broken-refs в `WorldScene_0_0.unity`. ~10.5 ч, 5 этапов. См. `docs/Ships/cargo_system/CARGO_REFACTOR_PLAN_2026-06-17.md`.

> **Предыдущее обновление (17 июня 2026):** **Composite Ship Architecture — Phase 0+1.** Корабль больше не монолитный блок — теперь это составная конструкция (летающая баржа). Реализованы: `ShipRootReference` (маркер на любой части корабля), `ShipComponentLocator` (единый поиск ShipController), `PilotSeatController` (место пилота как отдельный ребёнок), `DoorController` (slide-анимация E-key). Ключевые изменения: игрок НЕ пропадает при посадке (стоит в кресле), парентируется к корню корабля (физика не дергается). Камера переключает target на `ShipRoot`. `InteractableManager.FindNearestShip` использует PilotSeat коллайдер для чёткой зоны посадки. Полный анализ и roadmap: `docs/Ships/analysis-composite-ship.md`, `docs/Ships/roadmap-integration.md`.
> 3 характеристики: Сила (майнинг), Ловкость (ходьба/прыжок), Интеллект (квесты/диалоги) с геометрическим ростом по тирам. 13 слотов экипировки (10 одежда + 3 модуля). Effective stats (base + equip bonuses). [НАДЕТЬ] из инвентаря, [СНЯТЬ] в одежде. 8 навыков (4 боевых + 4 социальных).
> **UI-рефакторинг:** CharacterWindow полностью переработан — single-page ПЕРСОНАЖ layout (характеристики + одежда + модули + навыки). Inventory split layout (ScrollView list + detail panel). Устранено пустое пространство под списком, фильтр "Все типы" убран с инвентаря. USS-стили переписаны с нуля для корректного flex-растяжения.
> **Технические фиксы:** динамическое разрешение ID предметов (FindItemIdByName), auto-registration ClothingItemData в _itemDatabase, fix unequip→inventory (AddItemDirect + ID fallback по slot), save/load (flush on disconnect + auto-save 30s), effective stats inline в SendSnapshotToOwner.
> См. `docs/Character/00_README.md`, `docs/Character/08_ROADMAP.md`.
>
> **Предыдущее обновление (13 июня 2026):** **Resources Exchanger (обменник ресурсов) — MVP завершён.** Мост между двумя системами предметов: pickable (инвентарь, 1 кг) ↔ boxed (склад, 100 кг). 4-я вкладка «Обменник» в MarketWindow. Pack: 100 осколков → 1 ящик на складе. Unpack: 1 ящик → 100 осколков в инвентарь. InventoryWorld.MAX_SLOTS увеличен до 1000 (конфигурируется в инспекторе). Исправлены: спавн scene-placed NetworkObject в BootstrapScene (OnServerStarted), PushSnapshot инвентаря и склада после каждой операции, группировка предметов по itemId в UI. 5 тикетов T-E01–T-E05, ~30 ч работы. См. `docs/Markets/Resources_exchanger/01_ANALYSIS.md`.
>
> **Предыдущее обновление (10 июня 2026):** **Crafting (крафт-система) — MVP завершён.** Подойти к станции → F → окно → выбрать рецепт → добавить ингредиенты (+1/+Все) → Начать крафт → таймер (10с) с ProgressBar + тост + анимация станции → Готово → Забрать → предмет в инвентарь. 2 станции в WorldScene_0_0: [CraftingStation_Table] (3 рецепта: медный/железный слиток, ключ корабля) и [CraftingStation_Shipyard] (1 рецепт). Подписки на несколько станций, независимая работа. Инвентарь: списание/выдача через InventoryWorld. 9 тикетов T-C01–T-C07c, ~12-15 ч работы. См. `docs/Crafting_system/ROADMAP.md`.

---

## Этап 0: Подготовка окружения ✅ ЗАВЕРШЁН
**Цель:** Настроить рабочую среду и базовую архитектуру проекта.

### Задачи:
1. **Установка ПО:** ✅
   - ✅ Unity 6 с URP
   - ✅ Netcode for GameObjects (NGO)
   - ✅ Visual Studio Code / IDE с C#
   - ✅ Git LFS для работы с ассетами

2. **Настройка репозитория:** ✅
   - ✅ Структура папок `Assets/_Project/`
   - ✅ `.gitignore` + `.gitattributes` (LFS)
   - ✅ Ветка `main` на GitHub

3. **Базовая архитектура:** ✅
   - ✅ Unity Netcode for GameObjects (вместо Mirror)
   - ✅ Прототип серверной части: .NET 8 Console App
   - ✅ Документация протокола клиент-сервер (позже)

---

## Этап 1: Прототип ядра геймплея 🔄 В ПРОЦЕССЕ
**Цель:** Реализовать базовые механики в оффлайн-режиме.

### 1.1 Мир и генерация ✅
- ✅ Процедурная генерация горных пиков (шум Перлина)
- ✅ Мелкие острова между пиками
- ✅ Система облаков: 3 слоя, 890+ облаков, движение, анимация формы (legacy cloud shader; техническое имя CloudGhibli)
- ✅ ⭐ **Cloud Ocean 3.0 (v0.0.85)** — volumetric raymarch: `VolumetricClouds.shader` + `VolumetricCloudsRenderFeature`, 4 слоя 800–7000м, цветовые рампы день/закат, light march (HG g=0.7 + multi-scatter), half-res + blue-noise + temporal, displacement (корабельный след), штормовые ячейки, VFX contrail. Статус 🟢: `docs/world/CLOUD_system/3.0/STATUS.md`
- ✅ Интеграция с WorldGenerator
- ✅ **Система штормов (Storm Cloud System):**
  - ✅ StormCloudGenerator — пул штормов (max 5), спавн по паттерну
  - ✅ CloudSpherePhysics — parting physics (сферы разлетаются при пролёте)
  - ✅ EventCloud — event-driven шторма через ServerStormManager
  - ✅ CloudLayerConfig — ScriptableObject с generator7.0 параметрами
  - ✅ RuntimeMeshSampler — runtime sampling меша для ParentMeshPath
  - ⏳ **Parent mesh pattern** — генерация сфер по поверхности меша (отложено)
  - ⏳ **Advanced physics** — collision между сферами (отложено)
  - ✅ **Lightning VFX (v0.0.85)** — `LightningBolt.vfx` (VFX Graph) + `StormLightningVfx` (T-CLOUD17..19); прод-интеграция молний в грозовые ячейки → v3.5
  - ⏳ **Runtime pattern loading** — Addressables для CloudLayerConfig (отложено)

### 1.2 Камера ✅ v0.0.85
- ✅ WorldCamera — свободный полёт, телепортация к пикам (N/B/R/H)
- ✅ **SpringArmCamera** — полный цикл (T-CAM01..15, 17 коммитов, v0.0.70):
  - ✅ Collision avoidance (SphereCast)
  - ✅ Camera Lag + Anti-Pop + Adaptive Distance
  - ✅ Occlusion Fade (dither shader + detection)
  - ✅ FOV Dynamics + Auto-Center
  - ✅ Over-the-shoulder offset
  - ✅ Mouse dead-zone + экспоненциальный decay
  - ✅ Zoom колёсиком (SettingsManager + InputBindingsConfig)
  - ✅ Near-clip защита
  - ✅ Авто-снап при телепортации/загрузке сохранения (T-CAM15, 2026-07-31)
   - ✅ Cleanup legacy ThirdPersonCamera.cs
   - ✅ **T-CAM17/18 (v0.1.91, 28.09.2026):** adaptive-реле → 3 состояния SHRINK/REST/RECOVER (точка покоя, shrinkDelay 0.2 с / recoverDelay 0.3 с, fitDeadband 0.3 м), stale-guard anti-pop, гистерезис vert-boost 6.5/3.5 м/с, сглаживание взгляда, нормировка зума, игнор чужих CharacterController; CAM18 — RECOVER только по чистому пробному SphereCast на полной дистанции (закрыт цикл при крутом pitch). Аудит 12 findings F1–F12: `docs/dev/T-CAM17_SPRINGARM_AUDIT.md`. Код: `Scripts/Core/SpringArmCamera.cs` (±207).

### 1.3 Контроллер персонажа (пеший режим) ✅
- ✅ WASD — движение вперёд/назад + стрейф
- ✅ Мышь — вращение камеры
- ✅ Space — прыжок
- ✅ Left Shift — бег
- ✅ CharacterController + коллизии
- ✅ **Ветер для персонажа (✅ 2026-07-01)** — `WindManager` + `ShipWindZone` (переименован из `WindZone`, T-FIX01 2026-07-29 — конфликт со встроенным Unity WindZone) применяются к персонажу через `NetworkPlayer.ProcessMovement`. Правила по состоянию: на палубе/на земле/в прыжке — ветер с разными коэффициентами. Профили: Constant, Gust, Shear.

### 1.4 Контроллер корабля ✅ ЗАВЕРШЕНО (Сессии 1-5_4: 12 апреля 2026)
- ✅ Smooth movement — Mathf.SmoothDamp для frame-rate независимого сглаживания
- ✅ W/S — тяга вперёд/назад (плавный ramp-up 0.3s)
- ✅ A/D — рыскание (поворот, smooth 0.3s, decay 1.0s)
- ✅ Q/E — лифт вверх/вниз (smooth 1.0s, max 2.5 м/с)
- ✅ Мышь Y — тангаж (нос вверх/вниз, smooth 0.7s, ±20°)
- ✅ Left Shift — ускорение (x2 тяга)
- ✅ Rigidbody + антигравитация (зависание)
- ✅ Стабилизация к горизонту (pitch + roll, auto при отсутствии ввода 0.5s+)
- ✅ ⭐ 4 класса кораблей: Light/Medium/Heavy/HeavyII (масса, скорость, маневренность)
- ✅ ⭐ Altitude Corridor System — коридоры высот, турбулентность, деградация
- ✅ ⭐ Wind & Environmental Forces — зоны ветра (Constant, Gust, Shear), снос корабля
- ✅ ⭐ Module System — ShipModule/ModuleSlot/ShipModuleManager, совместимость, энергия
- ✅ ⭐ Fuel System — расход/регенерация, дозаправка L, stall при fuel < 10
- ✅ ⭐ Meziy Passive/Active/Overheat — MODULE_MEZIY_PITCH/ROLL/YAW/THRUST
- ✅ ⭐ Meziy Status HUD (F4) — индикаторы 🟢🔵🔴, прогресс-бары перегрева/кулдауна
- ✅ ⭐ MODULE_MEZIY_THRUST — Shift+W (рывок вперёд) / Shift+S (торможение)
- ✅ ⭐ MODULE_ROLL — разблокировка крена (Z/X), force = mass * 0.2f
- ✅ ⭐ MeziyThrusterVisual — URP-совместимые частицы, авто-создание
- ✅ ⭐ ShipDebugHUD (F3) — debug overlay: fuel, speed, meziy state, roll
- ✅ ⭐ Co-op пилотирование — несколько игроков, усреднение ввода (NetworkBehaviour)
- ✅ ⭐ **Engine ON/OFF + IDLE (2026-07-05)** — `_netEngineRunning` NetworkVariable. Enter — включить/выключить. IDLE-расход 0.05 fuel/s (корабль «завис» без пилота). Выход (F) разрешён всегда на любой скорости. NPC всегда ENGINE ON. HUD индикатор в K3. См. `docs/Ships/ENGINE_POWER_STATE.md`.
- ✅ ⭐ **Ship Damage Subsystem (2026-07-05)** — `ShipHull` (NetworkBehaviour, `IDamageTarget`). HP по классам (100/200/400/600), armorHull=5. Два источника: столкновения (формула `(energy−8)×0.5`, cap 50) + боевое оружие. 0 HP = «сломан» (скорости ×0.1, груз обнулён, `IsAlive()=true` — корабль не деспаунится). Ремонт в доке за 300 кр. Три защиты от ложных ударов при стыковке (minRelativeSpeed 3 м/с + postUndockGrace 3 сек + IsDocked guard). См. `docs/Ships/damage_subsystem/`.
- ✅ ⭐ **Repair Manager (2026-07-04..05)** — доковый менеджер модулей: `ShipModuleServer` (RPC install/remove/sell/repaint/hull-repair), `RepairManagerWindow` (UI Toolkit), Ship Observation Camera (FlyToShip + ▲▼◀▶), Ship Repainting (цвет + кредиты), Module Visual Preview (Editor tool). См. `docs/Ships/Modul_system/`.
- ✅ ⭐ **Ship Key subsystem (R2-SHIP-KEY-001, 2026-06-06)** — ~~физический ключ-предмет для запуска. `ShipKeyBinding` + `ShipKeyServer` + `ShipKeyClientState` + `ShipKeyToast`.~~ **Obsolete — удалено в P1 рефакторинге (2026-07-05).** Заменено на `KeyRodInstanceWorld` (static facade, 0 reflection, 1 источник правды) + `MetaRequirementRegistry`. См. `docs/Ships/Key-subsystem/` + `docs/Ships/SHIP_REFACTOR_PLAN_2026-07-21.md`.
- ✅ Рефакторинг кода — ShipController.cs (2000+ строк), разделение на подсистемы
- ✅ **T-SHIP-FIX13/14 (v0.1.91, 22.09.2026):** выход с корабля (exit-position) и посадка без ключа (keyless-boarding). Тикеты-доки: `docs/Ships/fix/T-SHIP-FIX13_exit-position.md`, `docs/Ships/fix/T-SHIP-FIX14_keyless-boarding.md`.
- ✅ ⭐ **Обновление 0.3.0 (декабрь 2026):**
  - **Штурвал (T-SHIP-FLIGHT01):** серверный привод, классовые константы хода (Light 1 / Medium 1.5 / Heavy 2.5 / HeavyII 8), yaw 24/15/7/2 °/с (прямое °/с), сцепление вдоль борта, лимит лифта, команда 1 раз/пилот (подтверждение 100 мс, TTL 400 мс), модификаторы осей модулями/мезиями; `ShipController.cs` +409/−485.
  - **Модули:** каталог **49 модулей T1–T4** (`MODULE_*`), low-poly визуалы всех 49 (`Prefabs/Ships/Modules`), `ShipHullVisualScanner` (авто-сканер внешнего HULL), `ShipModuleOwnershipWorld` (квест-гранты бесплатной установки), `T-ENG03` — двигатели/роторы SUPPLIES (11 префабов) на «Альбатрос» и «Гигант».
  - **Капитаны/палубы/радио:** 20 капитанов кораблей (модели, палубный патруль, лут-ключ, диалоги), палубные навмеши 20 кораблей (`ShipDeckNav`), `T-SHIPDECK-03` — выход без телепорта + локальная поза палубы; радио-UI (T), `ShipRadioScanner`, диалог с капитанами, 4-тировые антенны-модули (T-COMM-01/02).
  - **Докование:** `T-DOCKPAD01–07` — 4 тира падов (Light/Medium/Heavy/HeavyII), 71 объект в сцене, `DockPadPlatformMover` (фазы, снап борта, авто-отстыковка), 65 `DockStation_Himalaya_*`; рельсовый доковый кран `DockCraneMechanism` (10 мешей, 42 узла).
  - **Высотные коридоры T-ALT01–04:** 1200–4450 м, серверная проверка границ/скорости, `AltitudePermitEvaluator` + модули-допуски и персист лоадаута, HUD `AltitudeUI`/карта M, голос/шум/предупреждения, камера-фидбек `ShipAltitudeCameraFeedback` (roll/FOV/offset, ReduceMotion), единый `WorldAltitude`.
  - **Паром:** `T-PAROM-28…32` — станции парома (модели/префабы, `ParomStation`), без разворота на терминале (вагонетка на тросе); маршруты Central + Branch_1..10 (Гималаи) + 2 в `WorldScene_0_0`.
  - **«Гигант» (T-GIGANT01):** 5 групп, коллайдеры, двери, остекление `M_PC_Glass_Dark`; HeavyII в симуляции экономики — самый прибыльный рейс.
  - ⚠️ **Кастомизация корабля** (цвет/геометрия/сборка, L2/L3/G) — не начата; Play Mode NOT RUN по всем пунктам.

### 1.5 Переключение режимов (пеший ↔ корабль) ✅
- ✅ F — подойти к кораблю (< 5м) → сесть/выйти
- ✅ PlayerStateMachine — управление состояниями
- ✅ Камера адаптируется к режиму
- ✅ Проверка при выходе: ~~корабль на земле ИЛИ скорость < 2 м/с~~ → **снято (2026-07-05):** выход разрешён всегда, на любой скорости (двигатель остаётся в текущем состоянии — ON=зависнет, OFF=упадёт)
- ✅ ⭐ **Server-side key validation (R2-SHIP-KEY-001, 2026-06-06)** — F-посадка блокируется, если в инвентаре пилота нет нужного ключа. Pre-F RPC `RequestCanBoard` (1.5 сек timeout) → `ShipKeyServer.InventoryWorld.HasItem` → вернуть CanPlayerBoard result + reason. Defense-in-depth: повторная проверка внутри `SubmitSwitchModeRpc` (на случай bypass через прямой RPC). `ShipKeyToast` UI: "Нужен ключ X для корабля Y" + fade-out 3 сек. **Сейчас superseded by MetaRequirement** (см. §1.9) — единый generic механизм для всех Interactable-объектов.

### 1.6 Подбор предметов и инвентарь ✅
- ✅ **Подбор предметов** (E — ближайший в радиусе 3м)
- ✅ **Круговой инвентарь (TAB-колесо)** — UI Toolkit singleton, 8 секторов, группировка по типам
  - ✅ Hover-подсветка секторов (жёлтый при наведении)
  - ✅ Подсписок при >1 предмета в секторе
  - ✅ **Auto-spawn через RuntimeInitializeOnLoadMethod (Phase 4)**
- ✅ **CharacterWindow → таб "Инвентарь" (P-таб)** — детальный список с фильтрами по типу, поиском по имени
  - ✅ Single source of truth: оба UI читают **тот же** `InventoryClientState` (server-authoritative singleton)
  - ✅ Подбор → оба UI обновляются атомарно через `OnSnapshotUpdated`
  - ✅ Phases 0–7 ✅ done (2026-06-05), Phase 8 (cleanup `InventoryUI.cs` IMGUI-файл) — TODO
  - ✅ `TryDrop / TryMove / TryUse` (InventoryServer) — TODO; UI кнопки есть, RPC не подключены
- ✅ **Открытие сундуков** — контейнеры с несколькими предметами через LootTable
- ✅ **Анимация сундука** — плавное вращение + масштаб при открытии
- ✅ **Вспышка секторов** — визуальная обратная связь при получении лута
- ✅ **Приоритет взаимодействия** — сундук > обычный предмет
- ✅ **Drop в мир (Phase 10, 2026-06-05)** — server-spawn PickupItem (R3-INV-DROP-001: visual representation теряется, см. `docs/Character-menu/sub_inventory-tab/60_KNOWN_ISSUES.md`)

**Документация:** `docs/Character-menu/sub_inventory-tab/00_OVERVIEW.md` + `60_KNOWN_ISSUES.md`.

### 1.7 UI ✅ ЗАВЕРШЕНО (Спринты 1-3: 10-12 апреля 2026) + Character Window v2 (2026-06-05)
- ✅ ControlHintsUI — подсказки управления (F1 — скрыть/показать)
- ✅ PeakNavigationUI — навигация между пиками (скрыт в production builds)
- ✅ InventoryUI — круговое колесо (8 секторов, semantic labels: Resources, Equipment, Food, Fuel, Antigrav, Meziy, Medical, Tech)
- ✅ NetworkUI — подключение/отключение (Disconnect по центру, Reconnect, Player Count)
- ✅ TradeUI — торговля (TextMeshPro, UITheme, UIFactory)
- ✅ ContractBoardUI — контракты (TextMeshPro, UITheme, UIFactory)
- ✅ ⭐ **CharacterWindow** (P-окно, 5+ табов, UI Toolkit) — `Assets/_Project/UI/Resources/UI/CharacterWindow.{uxml,uss,asset}` + `Assets/_Project/Scripts/UI/Client/CharacterWindow.cs` (1345+ LOC)
  - ✅ Pattern скопирован с MarketWindow: 4 FIX'ы сразу бесплатно (pickingMode/cursor/inline-fallback/MarkDirtyRepaint)
  - ✅ Таб "Инвентарь" — sub_inventory-tab, см. секцию 1.6 + `docs/Character-menu/sub_inventory-tab/`
  - ✅ Таб "Квесты" — 6-й таб, добавлен в T-Q11 (см. `08_ROADMAP.md` §8.3.1 T-Q11)
  - ✅ Track-кнопка в строках квестов (T-Q12) — QuestTracker toggle
  - ✅ Таб "Персонаж" — T-P01..T-P18 (Character Progression: STR/DEX/INT + 13 экипировки + 8 навыков, single-page)
  - ✅ Таб "Репутация" — реализован в NPC+Quests v2 (см. секцию 1.7)
  - ✅ Таб "Контракты" — реализован в NPC+Quests v2 (T-Q11..T-Q20+, см. `docs/Character-menu/sub_contracts-tab/`)
  - ✅ Таб "Корабль" — MVP-заглушка (хард-стат), план в `docs/Character-menu/00_OVERVIEW.md` §3
  - ✅ Таб "Знания" (T-KNOWLEDGE-V2 Phase B, 2026-08-01) — открытые знания/навыки/рецепты игрока
  - ✅ Visual fix 2026-06-05: characterWindowUss привязан к правильному USS-ассету (был UXML-bug); все class-стили с `!important` (UnityDefaultRuntimeTheme fix)
- ✅ ⭐ **SkillTreeWindow** (UI Toolkit) — интерактивный граф навыков: zoom/pan, learned/available/locked узлы, badge-счётчики, tooltip при наведении. Паттерн — CharacterWindow (Clear+CloneTree+Resources.Load fallback). 5 FIX'ов (см. `docs/Character/Skills/UI_TOOLKIT_GUIDE.md`).
- ✅ ⭐ **SocialSkillTreeWindow** (T-SOC-01, 2026-08-01) — граф социальных навыков, реюз UXML/USS боевого окна (вёрстка идентична)
- ✅ ⭐ **Input System Phase 1-2.5** — `InputBindingsConfig` SO (31 биндинг), EscMenu с UI Toolkit окном, полноценный rebinding (Listen → Assign → Save), сброс на defaults, сериализация в PlayerPrefs.
- ✅ ⭐ UIManager — централизованный менеджер UI (приоритеты, z-ordering, input management)
- ✅ ⭐ UIFactory — фабрика UI компонентов (8 методов, устранено 120 строк дублирования)
- ✅ ⭐ UITheme — ScriptableObject темы (51+ цвет → UITheme.Default, авто-создание)
- ✅ ⭐ TextMeshPro migration — все UI на TMP (убран legacy UnityEngine.UI.Text)
- ✅ ⭐ Cursor management — lock/unlock при открытых UI
- ✅ ⭐ Input priority system — CanReceiveInput, Escape закрывает верхнюю панель
- ✅ ⭐ ConfirmationDialog — создан (отключён для торговли по фидбеку)
- ✅ ⭐ Audio feedback infrastructure — готовы методы PlayClick/PlayError/Open/Close
- ✅ Эмодзи устранены из TMP UI (📋📦⚡📝📢 → [Контракт] [Груз] [Срочный])
- ✅ Оценка UI системы: 4.5/10 → 7/10 (+55%)
- ✅ ⭐ **Обновление 0.3.0 (декабрь 2026):**
  - **Cloud Navigator (CN)** — Aura-мод `Assets/Aura/Mods/ProjectCCloudyNavigator` (44 файла) стал главным UI-хабом: главный экран/станция, секции Карта, Атлас связей, Навыки (SkillTree+Social), Рынок, Ремонт, Диалог, Крафт, Журнал квестов, Корабль, Календарь, Кастомизация, Роза течений; `CnDataFeed` (поллинг 0,5 с), `CnActions` (диплинки).
  - **T-CN01 / MCN01–03 / RCN01–02 / DCN01:** CN↔Крафт (курс «Крафт», поиск рецептов, чипы станций, R в багаже), единый экран рынка и контрактов (3 колонки без вкладок, поиск, фильтры, карточка, анимации), секция «Ремонт», секция «Диалог» (серверный контекст NPC, портрет/имя/роль/фракция), drag&drop экипировки/снятие/сравнение (`CnItemDrag`, `CnItemCompare`).
  - **T-UI22 «Liquid Cloud»:** единый стиль ~25 окон/панелей (стекло: гамма-вуаль + halo, motion, reduced-motion, focus-guards, sorting-таблица `UIManager`, `ScaleMode 1920×1080 Match 0.5`); **CN на `P`**, легаси-`CharacterWindow` выключен (`LegacyCharacterWindowEnabled=false`).
  - **T-UI21 / T-UI23:** `CloudToastView`+`CloudToastLane` (9 типов уведомлений, `ui.toast.*`), радиальный HUD подбора/списания `PickupNotificationController/Math/Slot/RingTexture` (75%/75%, self-check 53/53).
  - **T-UI19/20:** атлас связей (граф на `MeasuredTextSize`), «жидкое облако» (вуаль вместо blur, адаптив 1280×720), «Роза течений».
  - Допы/ограничения: `UIv2` — параллельный Toolkit-каркас (6 экранов, DesignSystem), не основной рантайм; P2-долги T-UI22 (CommPanel, ShipCargoConsole, InventoryWheel, QuestTracker USS-баги, Keybindings/RebindPrompt, Customisation standalone); SkillTree в Bootstrap «визуально развалено — NOT RUN»; остатки MCN #10/#12/#14/#15; **Play Mode NOT RUN**.

### 1.7.1 Docking Stations (MVP) ✅ ЗАВЕРШЕНО (2026-06-20)

**Цель:** Реализовать стыковочные порты — игрок подлетает в зоне связи, открывает CommPanel, запрашивает посадку, получает назначенный pad, летит к нему, при касании — двигатель блокируется (Docked). Двусторонняя связь с диспетчером.

**Серверный hub:**
- ✅ `DockingServer` (NetworkBehaviour, scene-placed в `BootstrapScene`) — `RequestDockingRpc`, `RequestConfirmAssignmentRpc` (Q7 двусторонняя), `RequestTakeoffRpc`, `NotifyTouchedDownRpc`
- ✅ `DockingWorld` (server-only singleton MonoBehaviour, DontDestroyOnLoad) — single source of truth занятости pads (`_occupiedPads: Dictionary<padKey, clientId>`)
- ✅ Rate limiting (copy-paste из `QuestServer`), null-safety на всех string DTO полях
- ✅ `ScanExistingOccupants()` при старте — корабли, уже стоящие на падах, регистрируются как occupants

**Клиентский state:**
- ✅ `DockingClientState` (singleton, `[RuntimeInitializeOnLoadMethod] AutoCreate`) — events `OnAwaitingConfirmation`, `OnAssignmentFailed`, `OnStatusReceived`, `OnTakeoffApproved`, `OnTouchedDown`
- ✅ `DockingZoneRegistry` (static) — `LocalPlayerStation` / `LocalPlayerShipStation` для T-key check

**UI:**
- ✅ `CommPanelWindow` (UI Toolkit) — двусторонний диалог с диспетчером, кнопки `[Запросить посадку]`, `[Хорошо]`, `[Отбой]`, `[Отменить запрос]`, `[Отстыковка]`. Расположен справа (`right:24px; top:50%`), компактный (320×~200px). Не модальный (без затемнения экрана). Theme + `!important`-стили по канону `docs/UI/UI_TOOLKIT_GUIDE.md`.
|- ✅ `DockPadVisualMarker` v5 (2026-07-17) — гибрид [SerializeField] + кодогенерация, URP/Unlit шейдер, alpha-пульсация fallback-материал. Тикет T-DOCK-14 закрыт. Подробнее: `docs/dev/RETROSPECTIVE_2026-07-14_2026-07-21.md` §2.3.

**FSM / физика:**
- ✅ `ShipController._netIsDocked` (NetworkVariable<bool>, server-write) — сервер-авторитативный флаг
- ✅ `EnterDocked()` / `ExitDocked()` — `_rb.isKinematic = true/false`, обнуление velocity
- ✅ `SendShipInput` — guard `if (_netIsDocked.Value) return;` (owner + server defense in depth)

**SO + ассеты:**
- ✅ `DockStationDefinition` (паспорт станции) — stationId, locationId, displayName, padLayout, voiceLines, landingWindowSeconds
- ✅ `DockPadLayout` (список pads) — `Pads[]` с `padId`, `localPosition`, `localEulerAngles`, `compatibleShipClasses[]`, `triggerBoxSize`. `DefaultTriggerBoxSize` для всех pads.
- ✅ `DispatcherVoiceLines` (фразы по контексту: Greeting, Assigning, Assigned, AwaitingConfirmation, Touchdown, WrongPad)
- ✅ `DockStationDefinition_Primium.asset` (5 pads: PAD-001..005, разные классы совместимости), `DockPadLayout_Primium.asset`, `DispatcherVoiceLines_Default.asset`
- ✅ `CommPanelPanelSettings.asset` (themeUss=UnityDefaultRuntimeTheme)

**Сцена:**
- ✅ `[DockStation_Primium]` в `WorldScene_0_0.unity` — root с `DockStationController` + `OuterCommZone` (radius=1000m), 5 child trigger-boxов `Pad_001..005` с `DockingPadTriggerBox` + `DockPadVisualMarker`
- ✅ `[CommPanelWindow]` в `BootstrapScene.unity` — UIDocument + CommPanelWindow + PanelSettings

**HUD интеграция (T-DOCK-HUD):**
- ✅ `ShipHudController.K5 (DISPATCH)` — подключена к `DockingZoneRegistry.LocalPlayerShipStation`. Красная точка ● вне зоны, зелёная в зоне. Показывает `DISPATCHER STN-PRM-001` + `REGION Примум` + подсказка `T — связаться`.

**Подсистемы / Edge cases:**
- ✅ Физическая проверка падов — `Physics.OverlapBox` через `DockingWorld.AssignPad` (нельзя сесть на занятный физически)
- ✅ Совместимость классов — проверка `IsCompatible` с fallback override из trigger-box
- ✅ Initial state detection в UI — если `Ship.IsDocked == true`, CommPanel показывает Docked state
- ✅ Auto-close после одобрения отстыковки — `HandleTakeoffApproved` → `SetOpen(false)`

**Фиксы (v0.0.70):**
- ✅ **T-DOCK15:** Фикс спама «Pad Occupied» в FixedUpdate — retry-cooldown + авто-регистрация в `_occupiedPads`

**Что НЕ сделано (Phase 2 / Phase 1.5):**
- ✅ **Departure subsystem** — отдельная подсистема вылета по запросу через T (`08_DEPARTURE_SUBSYSTEM.md`)
- ⏳ **Автопилот стыковки** (модуль `MODULE_AUTO_DOCK`) — GDD-10 §4.2 P2-T2
- ✅ **NPC-корабли на падах (M3.2)** — Полный round-trip: док → взлёт → полёт → CommZone → пад → стыковка → обратно. 4 NPC, 2 станции. Документация: `docs/NPC_others_peacfull/pc_ship/`.
- ✅ **`DockPadVisualMarker` v5 (2026-07-17)** — гибрид [SerializeField] + кодогенерация, URP/Unlit прозрачность, alpha-пульсация. Полный рефакторинг: T-DOCK-14a-e. Подробнее: `docs/dev/RETROSPECTIVE_2026-07-14_2026-07-21.md` §2.3

**Документация:**
- ✅ `docs/Docking_stations/AUDIT_AND_REFACTOR.md` — полный аудит + 5 фаз рефакторинга
- ✅ `docs/Docking_stations/CHANGELOG.md` — лог всех фиксов (RPC null-safety, UI реверт, двигатель-блокировка, initial scan, отстыковка)
- ✅ `docs/Docking_stations/REFACTOR_PLAN.md`, `docs/Docking_stations/BUG_AUDIT.md` — предыдущие отчёты

**Stats:**
- **+12** новых C# файлов (`Assets/_Project/Scripts/Docking/**`, ~50 KB)
- **+3** SO файлов
- **+1** PanelSettings
- **+1** обновлён `ShipHudController` (K5 Dispatch column)
- **+1** новый документ `docs/UI/UI_TOOLKIT_GUIDE.md` (~24 KB)
- **+3** документа в `docs/Docking_stations/` (AUDIT_AND_REFACTOR, CHANGELOG entry)

### 1.8 Сетевая инфраструктура (базовая) ✅ ЗАВЕРШЕНО

---

### 1.9 Meta-требования (ключ-замок, lock-key) ✅ Этап 1 ЗАВЕРШЁН (R2-META-REQ-001, 2026-06-06)
**Цель:** обобщить Ship Key Subsystem (1 предмет на 1 корабль) в **универсальную систему требований** для любых Interactable-объектов: корабли, двери, контейнеры, терминалы, квестовые зоны. Массив требуемых предметов (от 1 до N) с логикой ALL / ANY / AT_LEAST_N.

**Серверный hub:**
- ✅ `MetaRequirementRegistry` (NetworkBehaviour, scene-placed в `BootstrapScene`) — `RegisterMetaRequirement(netId, MetaRequirement)`, `CanPlayerUse(clientId, netId) → bool + reason`, `RequestCanUseRpc(netId) → TargetRpc`
- ✅ `MetaRequirement` (NetworkBehaviour MonoBehaviour, generic) — `_requiredItems: ItemData[]`, `_logic: RequirementLogic { All, Any, AtLeastN }`, `_requiredCount: int` (для AtLeastN), `_interactableDisplayName: string`, `OnInventoryChanged` event, `CanPlayerUse(clientId, out reason)`, `ProgressInfo` struct для UI
- ✅ `MetaRequirementClientState` (client singleton) — `OnCanUseResponse`, `OnBindingsPushed`, `OnInteractableFound`
- ✅ `MetaRequirementToast` (UIDocument) — generic UI: показывает "X/N собрано" + список недостающих предметов + reason

**Extensions в `InventoryWorld`:**
- ✅ `HasAllItems(ulong clientId, int[] itemIds)` — AND-логика
- ✅ `HasAnyItem(ulong clientId, int[] itemIds)` — OR-логика
- ✅ `CountOf(ulong clientId, int itemId)` — сколько штук (для AT_LEAST_N)
- ✅ `GetMissingItems(ulong clientId, int[] itemIds)` — массив недостающих

**Wiring:**
- ✅ `NetworkManagerController.CreateMetaRequirementClientState()` (auto-spawn root GO в `Awake`)
- ✅ `NetworkPlayer.TryInteractNearestMetaRequirement()` (E-key entry point для НЕ-кораблей)
- ✅ `NetworkPlayer.ReceiveMetaRequirementResponseTargetRpc` + `ReceiveMetaRequirementBindingsTargetRpc`

**Алиасы (backward compat):**
- ✅ **Удалены в P1 рефакторинге (2026-07-05)** — `ShipKeyBinding.cs`, `ShipKeyServer.cs`, `ShipKeyClientState.cs`, `ShipKeyToast.cs`, `ShipOwnershipRegistry.cs`, `KeyRodInstanceBinding.cs` (7 файлов, -1139 строк). `NetworkManagerController` больше не создаёт `ShipKeyClientState`. `NetworkPlayer` — убраны `ReceiveShipKey*TargetRpc`.
- ✅ Единый источник правды: `KeyRodInstanceWorld` (static facade, 0 reflection). `ShipController` создаёт `KeyRodInstance` в `OnNetworkSpawn`. См. `docs/Ships/Key-subsystem/31_KEY_ANALYSIS_2026-07-21.md` + `docs/Ships/SHIP_REFACTOR_PLAN_2026-07-21.md`.

**Тестовые ассеты (R2-META-REQ-001 verification, 2026-06-06):**
- ✅ 3 SO `ItemData`: `Item_Key_Blue.asset` / `Item_Key_Red.asset` / `Item_Key_Green.asset`
- ✅ 6 URP/Lit материалов: `Key_{Blue,Red,Green}.mat` + `LockBox_{Blue,Red,Green}.mat`
- ✅ `MetaRequirementPanelSettings.asset` (dedicated UI Toolkit PanelSettings)
- ✅ `WorldScene_0_0.unity`: parent `[MetaRequirement_Test]` (X=40050/40044/40038, Y=2502.7, Z=39990) с 3 Pickup-сферами + 3 LockBox-кубами
- ✅ `BootstrapScene.unity`: `[MetaRequirementRegistry]` (server hub) + `[MetaRequirementToast]` (UI)

**Stats:**
- **+7** новых C# файлов (`Scripts/MetaRequirement/*`, ~50 KB)
- **+4** extensions в `InventoryWorld` (backward compatible)
- **+3** SO ItemData
- **+6** материалов
- **+9** GameObject'ов в сценах
- **+9** документов в `docs/MetaRequirement/`
- **Compile:** 0 errors, warnings только pre-existing + by-design obsolete-usage в алиасах

**TODO (Этап 2+):**
- ⏳ `_consumeOnUse` логика + reservation pattern (сейчас поле есть, логика — TODO)
- ⏳ `ProgressInfo` UI в `MetaRequirementToast` (multi-item tooltip "3/5 ключей собрано")
- ⏳ Disconnect → reconnect race fix (`OnClientConnectedCallback` пушит bindings, race с уже-spawned)
- ⏳ Multi-MetaRequirement в одной зоне (сейчас 1→1)
- ⏳ Использование `MetaRequirement` для квестов (см. `docs/NPC_quests/08_ROADMAP.md` — T-Q?? когда потребуется)

**Документация:** `docs/MetaRequirement/00_OVERVIEW.md` (517 строк) + `10_IMPLEMENTATION_GUIDE.md` (22 KB) + `20_INSPECTOR_REFERENCE.md` + `30_RUNTIME_FLOW.md` + `40_TESTING_GUIDE.md` + `50_KNOWN_ISSUES.md` + `99_CHANGELOG.md` + `RECIPES.md` (10 рецептов).
**Преемник:** R2-SHIP-KEY-003 — уникальные экземпляры ключей (2026-06-19, v18-v20 MVP завершён). Каждый корабль имеет уникальный KeyRodInstance (server-side registry `KeyRodInstanceWorld`). Подбор/дроп с передачей instanceId. Persistence через `JsonKeyRodInstanceRepository`. Drop↔pickup реактивирует Lost instance, не создаёт дубль. UI: вкладка "КОРАБЛЬ" в CharacterWindow показывает только корабли игрока (`MyShipsTab`). TAB-колесо: сектор 1 = "ВЛАДЕНИЕ" (Equipment + Key). См. `docs/Ships/Key-subsystem/99_CHANGELOG.md` (v1–v20) + `28_KEY_ARCHITECTURE_REVIEW.md` (глубокий обзор).

**Фикс T-KEY-FIX (2026-08-03):** `persistentShipId` — потеря доступа к кораблю между сессиями устранена (пост-мортем: `docs/Ships/Key-subsystem/00_OVERVIEW.md`).
- **T-KEY-10 (v0.1.91, 23.09.2026):** fail-closed + self-heal регистрации замков кораблей — фикс свободной посадки без ключа.
- **T-KEY-11 (v0.1.91, 23.09.2026):** доступ к грузовой консоли корабля по ключу (гейт открытия как у кресла пилота). Чейнджлог: `docs/Ships/Key-subsystem/99_CHANGELOG.md`.

**Migration guide:** `docs/Ships/Key-subsystem/SHIP_KEY_TO_META_REQUIREMENT_MIGRATION.md` (337 строк).
**Предшественник:** `docs/Ships/Key-subsystem/00_OVERVIEW.md` (Ship Key MVP, R2-SHIP-KEY-001).

---

### 1.10 Сбор ресурсов (Resource Gathering / Mining) ✅ MVP + CRITICAL Fixes (T-G01–T-G07, 2026-06-10 + T-MINE01, июль 2026)

**Новая подсистема:** интерактивные 3D-объекты в мире — подойти и нажать F → сбор N секунд → предмет в инвентарь.

**Принцип:** «пусть бегает и рубит» — движение не прерывает сбор. Tool check через MetaRequirement (Кирка → Руда). Возобновляемые узлы с cooldown.

| Компонент | Назначение | Тикет |
|-----------|-----------|-------|
| `ResourceNodeConfig` (SO) | Параметры: время сбора, кол-во harvests, cooldown, результат, анимация | T-G01 ✅ |
| `ResourceNode` (NetworkBehaviour) | State machine (Idle/Occupied/Depleted/Cooldown) + MetaReq tool check + client animation | T-G02 ✅ |
| `ResourceNodeConfig` — расширение (T-G08) | Tool check через ItemId, Anim trigger parameter, 3 доп. конфига (Iron, Copper, Herb) | T-G08 ✅ |
| Player gather animation (T-G09) | Scale-pulse + emission flash, интеграция с CharacterAnimationController (StateHasher < 0.3f) | T-G09 ✅ |
| `GatheringServer` (NetworkBehaviour) | RPC hub + server tick (0.5s) + cooldown tick + GatherResult DTO (INetworkSerializable) | T-G03 ✅ |
| `GatheringClientState` (client singleton) | Events: OnGatherProgress/Completed/Interrupted/Denied/Cancelled + timer timeout | T-G04 ✅ |
| `GatheringToastController` (UIDocument) | ProgressBar + "Добыто: X × N" + flash-fill на прерывании | T-G04 ✅ |
| `NetworkPlayer.TryGatherNearestNode()` | F-key entry (gather > boarding), MetaReq → OnAccessAllowed → gather | T-G05 ✅ |
| ResourceNode animation (client) | Scale-pulse ±15% + emissive flash (LockBox pattern, `_EMISSION` material) | T-G06 ✅ |
| Player gather animation (MVP) | Scale-pulse ±8% на персонаже во время сбора (вход для будущего StateHasher) | T-G07 ✅ |

**В сцене WorldScene_0_0:**
- 3 ResourceNode (IronVein, CopperVein, PlantHerb) — каждый с BoxCollider (trigger) + NetworkObject + ResourceNode + MetaRequirement
- 2 Pickup_Pickaxe (E → подобрать) — Кирка как tool

**В BootstrapScene:**
- `[GatheringServer]` (NetworkObject + GatheringServer)
- `[GatheringToast]` (UIDocument + GatheringToastController)
- `GatheringClientState` — auto-spawn через `NetworkManagerController.CreateGatheringClientState()`

**Ключевые решения:**
- **F-key** (выше boarding по приоритету)
- **MetaRequirement** для tool check (All/Any/AtLeastN) — бесплатный toast отказа
- **Без distance check** во время сбора (пусть бегает и рубит)
- **ProgressBar** через UI Toolkit runtime-constructed VisualElement

**Документация:** `docs/Mining/00_OVERVIEW.md` + `10_DESIGN.md` + `20_IMPLEMENTATION_PLAN.md` + `ROADMAP.md` + `99_CHANGELOG.md` + `AUDIT_2026-07-11.md` + `AUDIT_2026-07-12_DEEP.md`.

**Фиксы (T-MINE01, июль 2026):** disconnect handler, WorldEventBus XP path, copy-paste XP Quantity bug, prefab update, Tree.asset, StatsConfig deprecation. См. `docs/dev/retrospective_d1850f6c_to_HEAD.md` §2.16.

**Обновление 0.3.0 (декабрь 2026):**
- ✅ **T-MINE-REV01:** фикс потока сбора, строгие инструменты (Кирка, Топор, Геологический молоток), стеллаж `[MiningTools_Rack]` у Миры, выдача инструментов у Игнатия, звуки по материалам, 3D-вывеска требования.
- ✅ **T-MINE-GEN01/02/02a/02b:** набор `Mining_parts` (23 префаба + 4 сайта `MINE_SITE_*`), глубокие шахты 150 м (10–300) с гротом `PM_MINE_GROTTO_ROOM`, шахтный лифт со стартом сверху (2 остановки, 4,4/7 м/с, вызов, задержка ворот 0,9 с), вагонетка/рельсы, `MiningPartsColliderValidator`, вырезание дверного коллайдера ствола, Fall-анимация на подъёме (`IsGrounded` учитывает `_onPlatform`); **Play Mode NOT RUN**.
- 🔄 **Воксельная шахта T-VOX00–38** (новая система, см. §1.23): `MineScene_0_0`, `VoxelWorldHost`, жилы GT v2, обвалы, балки/формы, mesh-модули, свет 0..15, SSAO-рендерер, `VoxelMine.json` v2, звук; dormant до T-VOX10/11 (релизный гейт 0.3.0).
- ✅ **Новые жилы/инструменты:** 8 новых жил (Sn/Pb/Al/Si/W/C/NaCl/Water) в `WorldScene_0_0` (T-GT01R1), `ItemRegistry` 1 916, 300 квест-предметов.

### 1.11 Крафт-система (Crafting) ✅ MVP + 12/12 Fixes (T-C01–T-C07c, 2026-06-11 + T-CRAFT01, июль 2026)

**Цель:** Позволить игроку превращать ресурсы в полезные предметы через крафт-станции.

**Что реализовано:**

| Компонент | Описание | Статус |
|-----------|----------|--------|
| `RecipeData` (SO) | Ингредиенты, выходы, время крафта (сек) | T-C01 ✅ |
| `CraftingStationConfig` (SO) | Список рецептов, displayName | T-C01 ✅ |
| `CraftingWorld` (POCO singleton) | Реестр рецептов/станций/jobs, state machine (Empty/Buffered/InProgress/Completed) | T-C02 ✅ |
| `CraftingTimeService` (MonoBehaviour) | Tick 1Гц, событие OnTick, подписка CraftingServer | T-C02 ✅ |
| DTOs (6 structs) | CraftingSnapshotDto, CraftingResultDto, CraftingJobState, CraftingResultCode, BufferedIngredientDto, CommittedIngredientDto | T-C02 ✅ |
| `CraftingServer` (NetworkBehaviour) | 5 RPC (Subscribe/AddIngredient/Start/Cancel/Collect), rate-limit, subscriber push (1Гц), CheckDistance | T-C03 ✅ |
| `CraftingStation` (NetworkBehaviour) | 3 NetworkVariable (replicatedState, jobOwnerClientId, activeRecipeId), trigger zone, MetaReq tool check, client emission animation | T-C04 + T-C07c ✅ |
| `CraftingClientState` (client singleton) | Events (Progress/Completed/Interrupted/Denied/Cancelled), timeout watcher, RequestSubscribe/AddIngredient/Start/Cancel/Collect | T-C05 ✅ |
| `CraftingProgressController` (UIDocument toast) | ProgressBar + "✅ Готово" — живёт при закрытом окне | T-C05 ✅ |
| `CraftingWindow` (UIDocument) | Recipe ListView, BufferGrid, +1/+All, Start/Cancel/Collect кнопки, ProgressBar, Station switch | T-C06 ✅ |
| InventoryWorld интеграция | RemoveItems при AddIngredient, AddItemDirect при Collect, возврат при Cancel | T-C07b ✅ |
| Станция анимация | Emission pulse (orange, HDR) + scale wiggle при InProgress, зелёная вспышка при Completed | T-C07c ✅ |

**Assets в Resources:**
- `Resources/Crafting/Recipes/Recipe_CopperIngot.asset` — 3×CopperOre → 1×CopperIngot, 10с
- `Resources/Crafting/Recipes/Recipe_IronIngot.asset` — 3×IronOre → 1×IronIngot, 10с
- `Resources/Crafting/Recipes/Recipe_ShipKeyLight.asset` — 1×Ingot + 1×CrystalDust → 1×ShipLight, 30с
- `Resources/Crafting/Stations/` — Station_CraftingTable.asset (3 рецепта), Station_Shipyard.asset (1 рецепт)

**Scene placement:**
- WorldScene_0_0: `[CraftingStation_Table]` @ (39969, 2502.8, 40045) — универсальная (3 рецепта)
- WorldScene_0_0: `[CraftingStation_Shipyard]` @ (39940, 2502.8, 39982) — только ShipKeyLight
- BootstrapScene: `[CraftingServer]` (NetworkObject + CraftingServer)
- BootstrapScene: `[CraftingClientState]` (auto-spawn NMC)
- BootstrapScene: `[CraftingProgressController]` (UIDocument + panelSettings)

**Паттерн:** копия Gathering/Mining (ResourceNode → CraftingStation, GatheringServer → CraftingServer, GatheringToast → CraftingProgress). 9 тикетов, ~12-15 ч работы.

**Фиксы (T-CRAFT01, июль 2026):** Глубокий аудит → 5 критических багов (B1-B5) + 7 техдолгов (T1-T7) = 12/12 исправлено. L1: `CraftingCompletedEvent` в `WorldEventBus`. См. `docs/Crafting_system/AUDIT_2026-07-09.md`, `docs/Crafting_system/ITERATIONS.md`.

**Документация:** `docs/Crafting_system/00_OVERVIEW.md` + `10_DESIGN.md` + `ROADMAP.md` + `AUDIT_2026-07-09.md`.

---

### 1.12 Обменник ресурсов (Resources Exchanger) ✅ MVP ЗАВЕРШЁН (T-E01–T-E05, 2026-06-11)

**Цель:** Создать мост между двумя системами предметов — pickable (инвентарь, добыча/крафт) и boxed (склад/рынок/торговля), не ломая существующие системы.

**Что реализовано:**

| Компонент | Описание | Статус |
|-----------|----------|--------|
| `ExchangeRateConfig` (SO) | Список пар: warehouseItemId ↔ inventoryItemName + курс (inventoryQty/warehouseQty) | T-E01 ✅ |
| `ExchangeRateEntry` (struct) | warehouseItemId, inventoryItemName, inventoryQty, warehouseQty, displayName | T-E01 ✅ |
| `ResourceExchangeResolver` | Lookup-слой: FindRateForItemName / FindRateForWarehouseItem, ResolveInventoryItemId (int ID ↔ itemName) | T-E01 ✅ |
| `ExchangeWorld` (POCO singleton) | Pack (инвентарь→склад) + Unpack (склад→инвентарь) с rollback на каждой стороне | T-E02 ✅ |
| `ExchangeServer` (NetworkBehaviour) | 2 RPC (RequestPackRpc / RequestUnpackRpc), zone validation, rate-limit, try-catch | T-E03 ✅ |
| `ExchangeClientState` (client singleton) | Events OnResultReceived для UI | T-E03 ✅ |
| `ExchangeResultDto` | success/message/warehouseDelta/inventoryDelta — INetworkSerializable | T-E03 ✅ |
| 4-я вкладка «Обменник» в MarketWindow | Левая панель (pickable, grouped), правая (warehouse), кнопки Упаковать/Распаковать | T-E04 ✅ |
| `[ExchangeServer]` в BootstrapScene | Root NetworkObject + NetworkObject. Спавнится через ScenePlacedObjectSpawner.OnServerStarted | T-E05 ✅ |
| Antigrav pickable item + курс | Item_Antigrav_осколок.asset + antigrav_ingot_v01 курс в DefaultExchangeRate | T-E05 ✅ |

**Архитектурные изменения:**

| Изменение | Мотивация |
|-----------|-----------|
| `InventoryWorld.MAX_SLOTS` 32→1000, конфигурируется через `InventoryServer.maxSlots` | Unpack 100 предметов за раз не влезал в 32 слота |
| `ScenePlacedObjectSpawner` подписка на `NetworkManager.OnServerStarted` | Scene-placed NetworkObject в BootstrapScene не спавнились (InScenePlacedSourceGlobalObjectIdHash==0) |
| `MarketServer.PushPlayerSnapshot(clientId)` public helper | После Pack склад в UI не обновлялся (InventoryServer не шлёт market snapshot) |
| `InventoryServer.Instance.PushSnapshot` + `MarketServer.Instance.PushPlayerSnapshot` | Клиент не видел изменения ни инвентаря, ни склада после Pack/Unpack |

**DefaultExchangeRate.asset (Resources/Exchange/):**

| warehouseItemId | inventoryItemName | Курс |
|----------------|-------------------|:----:|
| resource_iron_box | Железная руда | 100:1 |
| resource_copper_box | Медная руда | 100:1 |
| resource_wood_box | Древесина | 100:1 |
| antigrav_ingot_v01 | Антигравий (осколок) | 100:1 |

**Scene placement:**
- BootstrapScene: `[ExchangeServer]` (NetworkObject + ExchangeServer)
- BootstrapScene: `[ExchangeClientState]` (auto-spawn NMC)
- WorldScene_0_0: PickupItem (Item_Antigrav_осколок) на земле возле рынка

**Паттерн:** MarketServer (RPC hub) + ExchangeWorld (POCO) + tab в MarketWindow + config-driven (новые пары = запись в SO).

**Документация:** `docs/Markets/Resources_exchanger/01_ANALYSIS.md` + `02_IMPLEMENTATION.md` + `03_FIXES_HISTORY.md`.

### 1.13 NPC + Quests v2 (полная подсистема) ✅ ЗАВЕРШЕНО (M1–M19, 2026-06-09..13) + Аудиты + Dialog Fixes + Editor Tooling v2 (июль–август 2026; пост-аудитный контент)
**Цель:** Полноценная система квестов и диалогов с NPC, от создания данных до выполнения в игре и редакторского инструментария.

| Компонент | Описание | Статус |
|-----------|----------|--------|
| `QuestServer` (NetworkBehaviour) | 9 RPC, tick 5s, rate-limit 30/min/client | ✅ M1-M4 |
| `QuestWorld` (POCO) | Quest state, reputation, attitude, flags | ✅ M5-M8 |
| `QuestClientState` (singleton) | 6 событий, 8 DTOs | ✅ M6 |
| `DialogWindow` (UIDocument) | Typewriter 40cps, F-skip, 4 FIX'ы | ✅ M9 |
| `QuestTracker` (HUD) | Track/Untrack, top-right | ✅ M10 |
| `NpcController` | Trigger zone, E-key chain | ✅ M11 |
| Persistence | JsonQuestStateRepository, immediate save | ✅ M8 |
| Multi-stage | onEnter/onComplete, TryAdvanceStage | ✅ M13 |
| ItemRegistry | SO, 32 items, id↔ItemData | ✅ M14 |
| Toast | Queue-based, 4 события | ✅ M15 |
| QuestDatabaseWindow | Editor: Tools→Quests→Explorer | ✅ M16 |
| QuestNodeGraph | Readonly + Editable (M18) | ✅ M17-M18 |
| CSV Import/Export | 3 входа (quests + npcs + dialogs), 1 кнопка | ✅ M19 |
| **Unified Quest Graph v5** (T-QEDIT, T-U01–U10) | Единый нодовый редактор NPC+Dialog+Quest в одном окне GraphView, тонкий слой над SO, Undo/Redo, resizable-ноды | ✅ 2026-07-31 |
| **DialogTreeEditor v2** (T-DLG01) | Карточки нод, drag-and-drop условий/speaker, редактируемые рёбра, PropertyDrawer fix (enumValueIndex→intValue) | ✅ 2026-07-30 |
| **QuestDefinitionEditor** (T-QUEDIT) | Кастомный редактор для не-технарей, drag-and-drop NPC/квесты/сцены/диалоги | ✅ 2026-07-30 |

**Stats:** ~8400 строк кода (исторический объём подсистемы; на 0.3.0 `Quests` — 77 `.cs`, 26 675 строк). **Актуальный набор данных на 0.3.0:** `Quests/Data` — **3 294 ассета**: **907 квестов** (7 базовых + **900 в `NPCPool`**), **1 134 `NpcDefinition`**, **1 132 `DialogTree`**, 100 торговых столов (80 торговцев + 20 кузнецов), 20 `BlacksmithConfig`; всего 10 фракций. Статистика 106 NPC / 802 квеста / 6 CSV относится к прежнему bulk-импорту и больше не описывает текущее содержимое.

> ⚠️ **Обновление 0.3.0 (декабрь 2026):**
> - **900 NPC-квестов (`T-NPC-QUESTS`, 18.12):** 100 цепочек × 9 (l1–l5 → m1–m3 → h1), 500 низших / 300 средних / 100 высших, 200 корней, 5 гильдий × 180, награды CR + репутация гильдии + INT XP, 300 предметных квестов (уникальный предмет/описание, выдача при входе, списание при сдаче, возврат при провале), 2 ветки провала у каждого (неверный ответ / свидетель-ловушка), 1 121 NPC задействован (1002 толпы + 80 торговцев + 20 кузнецов + 19 капитанов), 900 уникальных гиверов, 609 NPC сдачи, 679 свидетелей; 20 CSV-срезов; `NpcQuestBuilder.cs` 1 458 (меню `Tools/Project C/Quests/Build NPC Quests From CSV` / `Validate NPC Quests`); 7 300 узлов / 22 800 рёбер; `QuestDatabase`: 907 квестов, 1 133 NPC, 1 132 дерева; `QuestReward.intelligenceXp`; +300 `ItemData` в `Resources/Items/QuestItems`.
> - **1 132 авторских диалога на 1 133 NPC (`T-NPC-DIALOGUE`, 14.12):** 8 CSV-семейств (80 торговцев, 20 кузнецов, 20 капитанов, жители PRIMUM/ферм/толпы, именные), 0 висячих рёбер/пустых опций; удалены 2 orphan-дерева; `NpcDialogueBuilder.cs` 347; `T-Q19.4` — экспорт всего пула в CSV + поиск по `npcId`.
> - **Проверка/хвосты:** AssetDatabase-валидация 0/0, независимый `FINAL_REVIEW` — 1 остаточный major (`npcq_c014_l4 / witnessFailText`) + P1 minor (лимиты в срезах 07/14/18, повторяющиеся зачины в 7 срезах) + P2; предсуществующее: `dlg_recipe_master_ignatius` нода `unlocked_all` недостижима, Зипун делит дерево `MiraDefault` с Мирой; **Play Mode NOT RUN**; `Quests/Data`, `Resources/Items`, `Data/Npcs` частично в `.gitignore` (нужна пересборка из CSV/билдеров).
> - **Квест-ядро:** `QuestWorld`/`QuestServer`, `DialogTree`, `DialogWindow`, `QuestTracker`, `QuestToast`, `QuestDatabase`, CSV-импорт/экспорт, графовые редакторы; `T-QKN01` — серверная синхронизация трекинга, честные unlock, fallback-диалог без stale-кэша, broadcast наград, FO-сдвиг карты/домов; `T-DCN01` — диалог в CN.
> - **Торговцы/кузнецы:** 80 именных торговцев PRIMUM + 20 кузнецов (магазин в диалоге, репутационные цены −75%…+100%, отказ при отрицательной репе, кузнец-апгрейд на `ItemVariation`), `T-VAR01` — детерминированный генератор вариаций (API/окно, не подключён к pickup/loot).
> - Полные отчёты: `docs/dev/npc_quests/` (94), `docs/dev/npc_dialogue/` (24), `docs/dev/RETRO_v0.2.10_to_v0.3.0_2026-12-19.md`.

**Аудиты (июль 2026):** Двойной глубокий аудит → критическое открытие: квестовые ассеты (FactionDefinition, NpcDefinition, QuestDefinition) утеряны — GUIDs в QuestDatabase висят в никуда. См. `docs/NPC_quests/DEEP_AUDIT_2026-07-09.md` + `DEEP_AUDIT_2026-07-13.md`.
**DialogWindow fix (T-UI04):** Текст NPC всегда виден сверху, кнопки квестов прокручиваются. Fix: 85vh → 520px (vh не поддерживается Unity USS).

**Документация:** `docs/NPC_quests/08_ROADMAP.md` + `docs/NPC_quests/M19_CSV_PIPELINE_v2.md` + `docs/NPC_quests/ITERATIONS.md`.

### 1.14 Composite Ship Architecture (Phase 0–1) ✅ MVP ЗАВЕРШЁН (2026-06-17)

**Цель:** Перейти от монолитного корабля (1 куб с ShipController) к составному — летающая баржа из иерархии GameObjects. Фундамент для всех будущих ship-систем.

**Что реализовано:**

| Компонент | Файл | Назначение | Статус |
|-----------|------|------------|--------|
| `ShipRootReference` | `Scripts/Ship/ShipRootReference.cs` | Маркер на любой части корабля. Кеширует ShipController/Rigidbody/NetworkObject с корня | Phase 0 ✅ |
| `ShipComponentLocator` | `Scripts/Ship/ShipComponentLocator.cs` | Static helper: FindShipController(GameObject) от любой части | Phase 0 ✅ |
| `ShipRoot` on ShipController | `Scripts/Player/ShipController.cs` | `public Transform ShipRoot => transform.root` | Phase 0 ✅ |
| `PilotSeatController` | `Scripts/Ship/PilotSeatController.cs` | Триггер места пилота. `_controller.enabled = false` при посадке | Phase 1 ✅ |
| Camera → ShipRoot | `Scripts/Core/ThirdPersonCamera.cs` | `SetTargetMode(target, isShip)` — атомарная смена target+режима | Phase 1 ✅ |
| Player parenting | `Scripts/Player/NetworkPlayer.cs` | `SetParent(ShipRoot)` при посадке, `SetParent(null)` при выходе | Phase 1 ✅ |
| Player stays visible | `Scripts/Player/NetworkPlayer.cs` | _playerRenderers НЕ отключаются — стоит в кресле | Phase 1 ✅ |
| `DoorController` | `Scripts/Ship/DoorController.cs` | Slide-анимация (Lerp), локальная, E-key toggle | Phase 3 ✅ |
| `DoorController` + MetaRequirement | — | Дверь-замок: требуется ключ для открытия | Phase 3 ⬜ |

**Изменения в существующих подсистемах:**

| Подсистема | Изменение | Статус |
|-----------|-----------|--------|
| `InteractableManager.FindNearestShip` | Приоритет PilotSeat коллайдера (чёткая зона посадки) | ✅ |
| `ShipModuleManager` | `GetComponentsInChildren<ModuleSlot>()` — уже ищет в детях | ✅ Готов (не менялся) |
| `WindZone` | `GetComponentInParent<ShipController>()` — уже находит корень | ✅ Готов (не менялся) |
| `MeziyModuleActivator` | Нужен `GetComponentsInChildren<MeziyNozzle>()` вместо serialized ссылки | ⏳ Phase 4 |

**Архитектурные решения:**
- ShipController **остаётся на корне** — не переносим на место пилота
- Один Rigidbody на корне — все дети без Rigidbody
- Дочерние объекты **без NetworkObject** (для MVP)
- Парентинг игрока к ShipRoot — фикс физики («дергалось» без этого)

**Документация:**
- `docs/Ships/00_COMPOSITE_SHIP_SUMMARY.md` — обзор (3 KB)
- `docs/Ships/analysis-composite-ship.md` — полный анализ (29 KB, 12 разделов)
- `docs/Ships/roadmap-integration.md` — план реализации (10 KB, 224 строки)
- `docs/gdd/GDD_10_Ship_System.md` §14 — GDD-дополнение

---

### 1.15 Real-Time Combat + Skills (T-RTC, T-CB, T-INP) ✅ MVP ЗАВЕРШЁН (2026-06-25..28) + Расширения (июль 2026)

**Цель:** Добавить полноценный real-time combat с DamageCalculator, AOE, скиллами, деревом навыков, прицеливанием и анимациями атак.

#### Боевое ядро (T-RTC):

| Компонент | Файл / Path | Назначение | Статус |
|-----------|-------------|------------|--------|
| `DamageCalculator` | `Scripts/Combat/DamageCalculator.cs` | hit/miss/crit/armor/skills — 5 формул | T-RTC-01 ✅ |
| `AOEHelper` | `Scripts/Combat/AOEHelper.cs` | 5 формул AOE: sphere, box, capsule, cone, radial | T-RTC-02 ✅ |
| `CombatTargeting` | `Scripts/Combat/CombatTargeting.cs` | Raycast-прицеливание (наводить на врага по R) | T-RTC-03 ✅ |
| `WeaponCatalog` (SO) | `Data/Combat/WeaponCatalog.asset` | SO каталог оружия | T-RTC-04 ✅ |
| `ArmorCatalog` (SO) | `Data/Combat/ArmorCatalog.asset` | SO каталог брони | T-RTC-04 ✅ |
| `TechniqueCatalog` (SO) | `Data/Combat/TechniqueCatalog.asset` | SO каталог техник | T-RTC-04 ✅ |

#### Skill System (T-CB / T-INP):

| Компонент | Файл / Path | Назначение | Статус |
|-----------|-------------|------------|--------|
| `SkillNodeConfig` (SO) | `Data/Combat/Skills/` (27+ файлов) | 4 типа: weapon/armor/technique/passive | T-CB-05 ✅ |
| `SkillTreeConfig` (SO) | `Data/Combat/Skills/SkillTreeConfig.asset` | Дерево навыков: связи, позиции, иконки | T-CB-06 ✅ |
| `SkillTreeWindow` (UIDocument) | `UI/Resources/UI/SkillTreeWindow.{uxml,uss}` | Интерактивный граф (zoom/pan/badges/tooltip) | T-CB-07 ✅ |
| `SkillManager` | `Scripts/Combat/SkillManager.cs` | Singleton: tree, node state, points, learn/unlearn | T-CB-08 ✅ |
| `SkillAnimationPlayer` | `Scripts/Combat/SkillAnimationPlayer.cs` | Override controller по SkillType, runtime swap | T-CB-09 ✅ |
| `SkillModifier` | `Scripts/Combat/SkillModifier.cs` | DamageModifier → DamageCalculator интеграция | T-CB-11 ✅ |
| `DamageEventArgs` | `Scripts/Combat/DamageEvents.cs` | events: OnDealDamage/TakeDamage/SkillUsed | T-CB-13 ✅ |
| `WeaponItemData` | `Scripts/Items/WeaponItemData.cs` | Подкласс ItemData (damage/range/skillType) | T-CB-19 ✅ |

**Stats:** 24+ C# файла, ~35 KB кода, 27+ SkillNodeConfig SO.

**Key design decisions:**
- `DamageCalculator` — **server-authoritative**, damage deal via NetworkRPC
- Skill tree — **client-predicted** (immediate UI response), validated server-side on use
- `SkillAnimationPlayer` использует runtime `AnimatorOverrideController` — swap по `SkillType`
- Inventory integration: `EquipmentWindow` → `SkillManager` → `SkillTreeWindow`
- `DamageCalculator` вызывает `SkillModifier` chain (damage + armor penetration + etc.)

**Документация:** `docs/Character/Skills/`, `docs/Character/Skills/real-time-combat/90_RANGED_AND_THROWABLES.md`, `100_TARGET_HIGHLIGHT_AND_SWITCHING.md`, `110_DAMAGE_NUMBERS.md`, `docs/Character/Skills/Battle/85_VFX_DESIGN.md`, `docs/dev/retrospective_d1850f6c_to_HEAD.md`.

> ⚠️ **Обновление 0.3.0 (декабрь 2026):**
> - **T-CB20 S0–S6:** серверные гейты скиллов (`learned + known + weaponMask + throwRange/NoAmmo`, `SkillVisibility`), фикс хост-self-damage; анимационный контракт (`hitMomentSeconds`, `castDurationSeconds`, `applyRootMotion`, честная `attackClipSpeed`, watchdog fallback-impact, cast VFX на clip-пути); сервер владеет hit-moment по снапшоту, бродкаст `SkillCastStarted`, `skillId` в `DamageResultDto`, презентация не-owner; UX CN (E=Interact, Tab=цикл, I=инвентарь, Esc-стек, тосты отказов/промах-цифры); RNG+тост потери знаний при смерти (`KnowledgeLossConfig`, skill=0), сброс `primed` при реконнекте.
> - **T-STATS-REV01:** единый серверный расчёт эффективных STR/DEX/INT; XP за диалоги/торговлю/крафт/добычу/пилотирование/бой; вклад STR → HP/скорость добычи, DEX → попадание/криты/кулдауны, INT → соц-навыки/крафт/знания/антигравий; фикс `PlayerId==0` (хост не получал XP).
> - **T-SOC-50:** **50 социальных навыков** в 5 ветках (BasicTalk, Barter, Persuasion, Leadership, Stargazer), эффекты в 15 системах (торговля, контракты, знания, крафт, добыча, пилотирование, связь, компаньоны, ремонт модулей и др.).
> - **Статус:** Compile 0; **Play Mode NOT RUN**; анимации скиллов — placeholder-клипы до Mixamo-вехи; отложено: унификация кулдаунов, ресурсная цена каста, лечение, `CombatConfig`, единый AOE, аллокации hot-path, NPC-презентер, реконсиляция predicted-каста, `rangedMaxRange` для single-target без цели.
> - Доки: `docs/Character/Skills/E2E_REVIEW_T-CB20.md`, `docs/Character/Social-skills/`, `docs/UI/CHARACTER_WINDOW_STATS.md`.

---

### 1.16 NPC Enemy System (T-NPC) ✅ P0-P2 + Unified Behavior Architecture + Skills + Spawn/Loot (Июнь–Июль 2026)

**Цель:** Добавить враждебных NPC (goblins) с FSM, спавном, лутом, анимациями и базовым AI.

| Компонент | Файл / Path | Назначение | Статус |
|-----------|-------------|------------|--------|
| `NpcBrain` | `Scripts/NPC/NpcBrain.cs` | FSM: Idle→Chase→Attack→Dead, 3 типа (passive/aggressive/neutral) | P0 ✅ |
| `NpcBrain.Config` | nested struct | aggroRange, attackRange, moveSpeed, damage, hp, lootTable, respawnTime | P0 ✅ |
| `NpcSpawner` | `Scripts/NPC/NpcSpawner.cs` | SurfaceNav validation, rate-limit, server-authoritative leash (30m) | P1 ✅ |
| `Goblin` prefab | `Prefabs/NPC/Goblin.prefab` | NetworkObject + NpcBrain + NavMeshAgent + Animator + CapsuleCollider | P1 ✅ |
| `NpcAnimatorController` | `Animations/NPC/NpcAnimator.controller` | 5 states: Idle/Walk/Run/Attack/Dead | P2 ✅ |
| `NpcAttackAnimationEvent` | `Scripts/NPC/NpcAttackAnimationEvent.cs` | AnimationEvent → NpcBrain.OnAttackHit → DamageCalculator | P2 ✅ |
| Loot — `NpcLootTable` (SO) | `Data/NPC/LootTables/` | Нода лута: массив предметов + вес | P2 ✅ |
| Pickup on death | `NpcBrain.Dead()` | Server-spawn PickupItem при смерти + loot roll | P2 ✅ |

**Stats:** +8 C# файлов, ~2.5 KB Goblin prefab, 12 материалов (URP/Lit).

**Scene placement (WorldScene_0_0):**
- `[NpcSpawner_Test]` @ (40060, 2502, 40060) — спавнит goblin с пассивным/агрессивным режимом
- Goblin spawn на платформе в ПРИМУМ-регионе

**Key decisions:**
- NavMeshAgent на сервере (host-authoritative) — NPC движется на хосте, клиент видит через NetworkTransform
- `surfaceValidation` — проверяет, что NavMeshAgent.SamplePosition успешен перед спавном
- Leash 30m — NPC возвращается при отдалении от точки спавна
- LootTable — SO с weighted random, спавн PickupItem при смерти

**Известные ограничения:**
- ⏳ Multiplayer sync: NPC позиция синхронизируется через NetworkTransform, но анимации — только на хосте
- ⏳ P3: Pathfinding sync (NavMesh только на хосте)

---

### 1.17 Character Customisation (T-CUS) ✅ L1+L3+L4 ЗАВЕРШЁН (2026-06-28..30)

**Цель:** Позволить игроку изменять внешность персонажа: пол, пресет тела, рост/ширину, цвета кожи/волос/одежды, стиль волос.

| Компонент | Файл | Назначение | Статус |
|-----------|------|------------|--------|
| `CharacterBodyType` (enum) | `Customisation/CharacterBodyType.cs` | Male/Female | L1 ✅ |
| `BodyPresetId` (enum) | `Customisation/BodyPresetId.cs` | 6 пресетов: Default/Athletic/Heavy/Slim/Elder/Young | L1 ✅ |
| `HairStyleId` (enum) | `Customisation/HairStyleId.cs` | 2 стиля: Bald/Short | L3 ✅ |
| `CustomisationSave` | `Customisation/CustomisationSave.cs` | JsonUtility DTO: colors, presets, clothing overrides | L1+L3+L4 ✅ |
| `CustomisationClientState` | `Customisation/CustomisationClientState.cs` | Singleton + events + ApplyCustomisationSnapshot | L3 ✅ |
| `ClothingOverrideData` | `Customisation/ClothingOverrideData.cs` | per-item color override (not implemented in UI yet) | L4 ✅ |
| `CustomisationWindow` (UI) | `Customisation/CustomisationWindow.cs` | Full-screen overlay, 3 секции: тело/лицо/одежда | L1+L3+L4 ✅ |
| `UICustomisationManager` | `Customisation/UI/CustomisationManager.cs` | UI → CustomisationSave → Applier | L3+L4 ✅ |
| `CharacterCustomisationApplier` | `Customisation/CharacterCustomisationApplier.cs` | Применяет snapshot на MeshRenderer + AnimatorOverrideController | L3+L4 ✅ |
| `AnimatorOverrideController` импорт | — | Load(CharacterBodyType + BodyPresetId + HairStyleId) → runtime | L3 ✅ |
| `CharacterWindow` таб "Персонаж" | — | T-P01..T-P18: STR/DEX/INT статистика + экипировка + навыки | L1 ✅ |

**Bug #1 (фикс:** Domain reload → `CustomisationClientState.CurrentSnapshot` = struct default (heightScale=0) → `_visualRoot.localScale` = (0,0,0) → персонаж невидим. Исправлен: nullable fallback + `OnBeforeSerialize` guard.

**Stats:** +15 C# файлов, ~6 документов дизайна (`docs/Character/Customisation/`).

---

### 1.18 Equipment Visual (T-EV) ✅ Phase 2 ЗАВЕРШЁН (2026-06-27)

**Цель:** Визуальное отображение экипированного оружия и брони на персонаже (bone mapping, visual sockets).

| Компонент | Файл | Назначение | Статус |
|-----------|------|------------|--------|
| `CharacterEquipmentVisualApplier` | `Scripts/Customisation/CharacterEquipmentVisualApplier.cs` | Bone mapping: Weapon/Shield/Helmet/Chest (+7 bone slots) | T-EV-01 ✅ |
| `EquipmentVisualSocket` | `Scripts/Items/EquipmentVisualSocket.cs` | Определение socket на скелете (HumanBodyBones) | T-EV-02 ✅ |
| `visualPrefab` on ItemData | `Scripts/Items/ItemData.cs` | GameObject reference + attach params | T-EV-03 ✅ |
| `EquipmentChangedHandler` | `Scripts/Customisation/EquipmentChangedHandler.cs` | OnEquipmentChanged → Instantiate/Destroy visual | T-EV-04 ✅ |
| Equip bug fix | `CharacterWindow.ChangeEquipmentSlot` | Rate-limit N callback предотвращает duplicate equip | T-EV-05 ✅ |

**Key decisions:**
- Visual prefab живёт как child анимированного bone — следует за анимацией skeleton
- `CharacterCustomisationApplier` — единая точка входа для customisation + equipment visual
- Socket mapping через `HumanBodyBones` enum (стандарт Unity Avatar)

**Stats:** +5 C# файлов, ~15 KB кода.

---

### 1.19 Input System (Phase 1-2.5) ✅ ЗАВЕРШЁН (2026-06-25..26)

**Цель:** Централизованное управление привязкой клавиш: EscMenu, rebinding UI, save/load/reset.

| Компонент | Файл | Назначение | Статус |
|-----------|------|------------|--------|
| `InputBindingsConfig` (SO) | `Data/Input/InputBindingsConfig.asset` | 31 биндинг: move/action/combat/UI | Phase 1 ✅ |
| `EscMenuWindow` (UIDocument) | `Scripts/UI/EscMenuWindow.cs` | Overlay-пауза, кнопки: Settings/Controls/Quit | Phase 1 ✅ |
| `InputRebindingPanel` (UIDocument) | `Scripts/UI/InputRebindingPanel.cs` | Listen → Assign → Save/Reset workflow | Phase 2 ✅ |
| `PlayerPrefsInputRepository` | `Scripts/Player/PlayerPrefsInputRepository.cs` | Сериализация override → PlayerPrefs | Phase 2.5 ✅ |
| `DefaultInputRestorer` | `Scripts/Player/DefaultInputRestorer.cs` | Сброс на заводские defaults | Phase 2.5 ✅ |
| EscMenu → Rebinding → Save flow | Integrated | Close on Apply, Cancel возвращает предыдущие | Phase 2 ✅ |

**Stats:** +6 C# файлов, ~2 UXML/USS, 1 SO.

### 1.20 Игровой календарь (TimeManager) ✅ v0.0.70 (T-TIME01, 2026-07-27)

**Цель:** Игровое время с календарём, персистентностью, UI и квестовыми триггерами.

| Компонент | Назначение | Статус |
|-----------|-----------|--------|
| `TimeManager` | Игровой календарь, персистенция, UI, квестовые триггеры | ✅ |
| `CalendarConfig` (SO) | Имена и правила календаря в Editor | ✅ |

**Документация:** `docs/dev/RETROSPECTIVE_0.0.70.md` §10.

---

### 1.21 Локализация (Localization) ✅ v0.1.21 (LOC-01..17, T-LOC-ESC; базовая реализация 5–7 августа 2026)

**Цель:** Полная локализация игры на 9 языков с runtime-переключением и инструментами переводчика.

**Архитектура:** 9 языков из текущего `LocaleSelector`: `RU/ZH/EN/ES/DE/FR/PT/JA/HI` (`ru`, `zh`, `en`, `es`, `de`, `fr`, `pt`, `ja`, `hi`), 4 таблицы (UI/System/Dialogue/Static), runtime-переключение через `SettingsManager.Locale`, SO-мигратор для статических данных.

**Фазы:**

| Фаза | Содержание | Статус |
|------|-----------|--------|
| Phase 0-1 | Инфраструктура: 9 языков, 4 таблицы, runtime-переключение | ✅ |
| Phase 2 | System-сообщения: 49 `sys.*` ключей, удаление серверных строк | ✅ |
| Phase 3 | EscMenu + KeybindingsWindow + 30 UI-ключей (character/contract/market/toast/dialog) | ✅ |
| Phase 4 | SO-мигратор: 119 ключей `Static_Table` (TradeItem 113, NPC 4, Quest 2) | ✅ |
| Phase 5 | Диалоги: 14 `dialogue.*` ключей + DialogWindow fixes | ✅ |
| Phase 6 | Инструмент переводчика: CSV Export/Import + валидация покрытия | ✅ |
| Phase 8 (LOC-11) | Глубокая UI-локализация: 87 новых ключей в 7 C# файлах | ✅ |
| T-LOC-12..17 | Финальная вычистка hardcode-строк | ✅ |
| T-LOC-ESC | Дропдаун языков в ESC-меню: адаптивный попап, ScrollView fix, синхронизация с `SettingsManager.Locale` (6 коммитов) | ✅ |

**Документация:** `docs/dev/ITERATIONS.md` (все фазы 0-6 + 9-10), `POSTMORTEM-LOC-10` (анализ ошибки CSV-экспорта).

---

### 1.22 Главное меню (Main Menu) ✅ v0.1.0 (T-UI04, 7 августа 2026)

**Цель:** Замена legacy `NetworkTestCanvas` на UI Toolkit главное меню с панелью настроек.

| Компонент | Назначение | Статус |
|-----------|-----------|--------|
| Главное меню UI Toolkit | Замена `NetworkTestCanvas`, полноценное меню | ✅ |
| Панель настроек | Вёрстка (фон, border, скрытие заголовков) | ✅ |
| Фикс открытия | Панель не добавлялась в визуальное дерево | ✅ |

---

### 1.23 Системы, добавленные/переработанные в 0.3.0 (декабрь 2026) — сводно

> Детали, коммиты и цифры — в `docs/dev/RETRO_v0.2.10_to_v0.3.0_2026-12-19.md` и `docs/dev/PROJECT_STATE_v0.3.0_2026-12-19.md`. Общий статус: **код+контент+Edit-Mode, Play Mode NOT RUN** (проверка за пользователем).

| Система | Что сделано на 0.3.0 | Ключевые файлы/классы | Статус/хвосты |
|---|---|---|---|
| **Крафт GT01** (88 коммитов) | 622 GT-предмета, **3 354 рецепта** (3 306 GT + 46 легаси; спека 622/3 308), 13 станций (6 легаси + 7 GT: Crusher, Smelter, FormingPress, Lathe, Wiremill, Assembler, ChemicalReactor), 7 чертежей-предметов, OR/ANY-слоты, химия (125 рецептов), molten/IL-тиры, one-screen UI (браузер/карточка/цепочка), 34 иконки (`PF_Item_*`), 1 627 предметов с иконками, 622/622 достижимость, 7 станций у мастерской Миры | `Scripts/Crafting/**` (21 `.cs`, 7 606 строк; `CraftingQualityEngine`, `CraftingWindow` 3 762, `CraftingStationAudio`, `StationMechanismAnimator`), `Editor/Crafting/**` (5, 2 725), `Resources/Crafting` (3 354 рецепта + 13 станций), `Trade/Data` (+138 товаров, +61 рынок), `docs/dev/T-GT01_*`, `docs/dev/gtnh/` (59) | ✅/🟡; skill-гейт — Phase 2 (заглушка); ручной Play-тест пути новичка/Bake/F8-F9/станций; temp-генераторы спеки; 58 рецептов с дублями выходов; 21 предмет компаньонов без visualPrefab; `.meta`/gitignore-риск |
| **Воксельная шахта T-VOX** (41 коммит) | `MineScene_0_0` (вне сетки, портал у Миры), общий мир (seed + журнал дельт, late-join снапшот), блок 1×1×1 м/чанк 16³; ядро (потенциал, GT-жилы v2: 10 активных + 3 disabled, 20 сидов, reveal, обвалы, `VoxelLight` 0..15, формы, `VoxelBeamSnap`); `VoxelWorldHost` (журнал+seq, валидация копки/балок/модулей, дропы, broadcast, снапшот); формы клетки (Full/BeamX/Y/Z/Slab/Corner), mesh-модули (Ящик, Бочка, Рельсы 4 м, Упор рельсов), прогресс разрушения/VFX (`VoxelBreakOverlay`), тёмный SSAO-рендерер `ProjectC_URP_Renderer_Mine`, карманный свет, предметы «Камень» (2954), «Каска с фонарём» (2955), «Поясной фонарь» (2956), `VoxelMine.json` v2, респавн у mine-якоря, звук по материалам + F11, co-shift с FO, каталог 313 entries (MineScene 2) | `Scripts/World/VoxelMine/**` (26 `.cs`, 8 245 строк: `VoxelMineWorldView` 2 198, `MinePortalService` 1 510, `VoxelWorldHost` 1 087, `VoxelMineLighting` 607, `VoxelMineBlockFx` 541, `VoxelMesher` 246, `VoxelMineSaveStore` 226), `Core/` 9, `Editor/World/VoxelMine*`, `Resources/World/VoxelMine`, `docs/world/voxel_mine/` | 🔄 **dormant до T-VOX10/11** (релизный гейт 0.3.0); T-VOX20d/33/34 открыты; T-VOX30b (атлас) отменён; электрика T-VOX40–45 после 0.3.x; Play Mode NOT RUN |
| **Звук T-SOUND01–18** (38 коммитов) | `ProjectMixer` (Master/Music/SFX/Voice/UI) + `AudioMixProfile`/Router/DefaultsApplier; F11-тюнер + пресеты + VU; 555 клипов в `_Project` (495 `Resources/Audio` + 60 Companions) + 30 WAV Steamworks; шаги по поверхностям/костям, эмбиент/город/ночь, порт/диспетчер (26 линий), 120 реплик толпы, многоязычные голоса города/ферм, музыка меню/мира/дальняя, дальний металл (2×24), звуки персонажа (M/F голос/дыхание/удары/урон/смерть), высотные предупреждения корабля/ИИ, звуки станций (9 множителей GlobalVolume), антигравий с доплером, `AudioShutdownGuard`; перф: `LoadAsync` по 2 клипа/кадр, `LoadAudioData`, Loaded-гард | `Scripts/Audio/**` (26 `.cs`, 7 133 строки + `Tools/RuntimeAudioTuner.cs` 1 263), `Editor/Audio` (5), `Resources/Audio/ProjectMixer.mixer`, `Resources/AudioMixProfile.asset`, `docs/world/sound/` (22 файла) | ✅/🟡; **Play Mode NOT RUN** |
| **Cloud Navigator / UI** (T-UI22 17 + MCN 21 + RCN 11 + DCN 10 + CN/CN-EQUIP) | CN на `P` (легаси выключен): Карта/Атлас/Навыки/Рынок/Ремонт/Диалог/Крафт/Журнал/Корабль/Календарь/Кастомизация/Роза; `CnDataFeed` (0,5 с), `CnActions` (диплинки), `CnItemDrag`/`CnItemCompare`; единый экран рынка (3 колонки, поиск/фильтры/карточка/анимации), секции Ремонт/Диалог/Крафт; T-UI22 Liquid Cloud ~25 окон (стекло-вуаль, motion, reduced-motion, focus-гарды, sorting-таблица, ScaleMode 1920×1080 Match 0.5); T-UI21 `CloudToastView`/`CloudToastLane` (9 типов); T-UI23 радиальный HUD `PickupNotification*` (4 `.cs`, 75%/75%) | `Assets/Aura/Mods/ProjectCCloudyNavigator/**` (44 файла; `CnMarketPanel` 606, `CnRepairPanel` 574, `CnDialogPanel` 451, `CnCraftPanel` 650, `CnItemDrag` 732, `CnItemCompare` 312, `CnCustomisationPanel` 274), `Scripts/UI/LiquidGlass.cs`, `UiMotion.cs`, `GameplayUiFont.cs`, `UI/Toast/CloudToastView.cs` (544), `UI/PickupNotification/*` (1 074), `docs/dev/T-UI22_LIQUID_CLOUD_UNIFIED.md`, `docs/UI/{market-window-CN,repair-window-CN,Dialog-window-CN,pickup-notification}` | ✅/🟡; **Play Mode NOT RUN**; P2-долги (CommPanel, ShipCargoConsole, InventoryWheel, QuestTracker, Keybindings/RebindPrompt, Customisation standalone), два шрифта, «настоящий blur» отклонён; остатки MCN #10/#12/#14/#15; SkillTree в Bootstrap «визуально развалено — NOT RUN» |
| **Бой/знания/квесты E2E** (T-CB20, T-QKN01, T-KNFACT01) | серверные гейты скиллов, hit-moment, бродкаст каста, анимационный контракт, UX CN; серверный трекинг квестов, честные unlock, fallback-диалог, broadcast наград; знания о заводах VEIL (`knownFactories`, радиус 500 м, `UnlockVeilFactory=57`, слой на карте/Атласе/CN); 50 соц-навыков; Stats-rev01 | `Skills/SkillVisibility.cs`, `Skills/Social/*` (4), `Skills/SkillsServer.cs`, `Knowledge/FactoryKnowledgeClientState.cs`, `Knowledge/VeilFactoryDiscoveryWatcher.cs`, `Quests/Core/QuestWorld.cs`, `Combat/CombatServer.cs` | ✅/🟡; **Play Mode NOT RUN**; часть условий-заглушек (`KillEntity`, `CargoHasItem`, `PlayerInZone`, `WasNodeVisited`) всегда false; нет маркера цели на карте/hotkeys 1–9/награды в журналах/поиска по знаниям |
| **Экономика 2.0 + контракты** (T-ECON01–16, T-CON01/02, T-MKT-PRICE01) | 143 товара / 79 рынков / 20 NPC-судов; 1000-дневная симуляция baseline −1,23 млрд → tuned +10,30 млн CR (2 404 рейса); 72 точки контрактов на всех фермах (дистанционный срок, генерация производитель→потребитель, миграция сейва, живой таймер); рынок Free Traders на мегаферме; канонические цены/комиссии/ассортимент; репутационные цены −75%…+100%; стабильный GUID кораблей; досборка рынков догруженных сцен; миграция markets 1→2; `sell-all` тестовый режим | `Trade/**` (71 `.cs`, 17 550 строк; `TradeWorld`, `MarketServer`, `MarketState`, `ContractWorld`, `ContractServer`, `ContractCatalog`, `ExchangeWorld`, `ServerFileRepository`), `docs/world/economics/` (17) | ✅/🟡; **Play Mode NOT RUN**; MP: идемпотентность `requestId`/транзакции — P0/P1; T-MKT-PRICE01 вне области — пустые `MarketConfig` Secundus/Tertius/Quartus и `PRIMIUM_TEST_ZONE` |
| **Торговцы/кузнецы/Variation** (T-MERCH80/81/REP01/DIAG, T-SMITH01/20, T-VAR01) | 80 именных торговцев PRIMUM (фракции, модели по полу, личные таблицы, магазин в диалоге, репутация +0,1/100 CR); 20 именных кузнецов (апгрейд на `ItemVariation`: Bronze/Steel/Composite/Antigrav, две формы оплаты, +0,2 реп/100 CR, side-by-side UI); детерминированный `ItemVariationGenerator` (SplitMix64, профили, редкость/качество/статы/цена/durability, Editor-окно, Server API, JSON-кэш, self-test) | `Quests/Merchants/NpcMerchantTable.cs` (597), `NpcBlacksmithConfig.cs` (782), `Items/Variation/**` (12 файлов ~3 062 строки), `Tools/MerchantPrimumn80` (1 463), `Tools/BlacksmithPrimumn20` (1 382), `docs/pickble_items/variation_generator/` (6) | ✅/🟡; **Play Mode NOT RUN**; Variation не подключён к `PickupItem`/`LootTable`/магазинам |
| **Фермы/Гималаи/опоры/генератор шахт** (T-FARMPARTS01, T-FARMGEN01–07, T-SUPPORT-TRUSS01, T-HIMALAYA01, T-FARMLIGHT01, T-MINE-GEN, T-MINE-REV01) | `Farm_parts` (18 префабов / 47 всего), процедурный генератор фермы (9 специализаций, 1F/2F, склады/дворы, пады, торговцы, толпа) → **60 `FARM_GEN`**; адаптивные опоры до террейна (2 276 ассетов `Generated/Supports`, `FarmSupportCard`); **HimalayaEast**: 59 ферм на башнях, 826 жителей, 59 станций, паромы Branch_1..10, навмеши, FO-бейк; T-FARMLIGHT01 — 4 845 ламп в 60 префабах, пул **6 982** источника, группа ALIC `PRIMUM_FARMLIGHT`; наземные шахты: 23 префаба `Mining_parts`, 4 сайта, глубокий ствол 150 м + грот, лифт со старта сверху, Fall-анимация; инструменты/звуки | `Editor/FarmGenerator/**` (4, 3 473; `FarmGenerator.cs` 2 558, `GeneratedFarmLighting.cs` 672), `Editor/FarmParts` (2 069), `Editor/World/HimalayaEast/**` (5, 2 131), `Editor/World/SupportTruss*` (2 874 + 799), `Scripts/World/Generation/SupportTruss/PlatformSupportTruss.cs`, `Editor/MiningParts/**` (3, 3 193), `Scripts/World/Mining/**` (8, 1 139), `docs/world/{farm_generator,mining_generator}`, `docs/dev/{FarmParts,T-HIMALAYA01}` | ✅/🟡; **Play Mode NOT RUN**; цена пула 6 982 источников (3,4–14,3 мс — неизвестно); диета объектов `HimalayaEast_Generated`/StwFill отложена |
| **Steamworks-квартал + StwFill** (T-STEAM50–54, T-STWFILL01–03, T-STLOD01, T-CITYPROP01) | 50 процедурных зданий `STW_01…50` (жилые/производство/металлообработка/гражданские/инфраструктура/торговля), 190 механизмов `MECH_*`, 65 дверей, 30 процедурных WAV, 1 255 MeshCollider, LOD1 50 зданий (`STW_HLOD_L1`); StwFill — 2 069 домов с уникальными номерами A–N и 3D-пластинами, замена навмеша `PrimumNavFrame`; 100 городских пропсов; LOD1 39–40 префабов станций (`STN_HLOD_L1`) | `Scripts/World/Steamworks/**` (6, 860), `Editor/Steamworks/**` (5, 2 871), `Editor/StwFill/**` (8, 4 033), `Editor/CityProps/CityPropsPrefabBuilder.cs` (770), `Editor/Stations/StationLodBaker.cs`, `Generated/{Steamworks,StwFill,Stations}`, `Prefabs/Steamworks` (50), `Prefabs/City/props` (100), `docs/dev/steamworks/` | ✅/🟡; **Play Mode NOT RUN**; это игровой район, не Valve Steam |
| **Промышленные станции/сооружения** (T-VEIL01, T-WINDMILL01, T-LIFE50, T-AIRP01, T-WTRP01, T-WST01, T-SATD01, T-COMMT10, T-DOCKCRANE01) | VeilFactory 4 варианта (A 60×44×66 м/46 802 tris, B/C/D; 39 заводов в сцене Y 650–1 125, 867 коллайдеров); ветряк-мельница v3 (42,9 м, ротор 32,6 м, 33 170 tris, молнии/аудио); **50 LifeSupport** (101 движущаяся деталь, 18 WAV, 9 VFX-наборов); воздухоочиститель (17,1 м), водоочиститель (21×18×21 м), накопитель воды (26×20×16 м), тарелка Mega (~256 м), 10 башен связи (127–163 м, LOD, связь по T, ≥650 м), рельсовый кран (32 м, 42 узла) | `Scripts/World/{VeilFactory,WindTurbine,LifeSupport,AirPurifier,WaterPurifier,WaterStorage,Communications,CommTowers,DockCrane}/**` (~45 новых `.cs`), `Editor/Stations/**` (26), `Editor/World/Clouds`, `Prefabs/Stations` (85), `Prefabs/City/props`, `docs/dev/T-{VEIL01,WINDMILL01,LIFE50,AIRP01,WTRP01,SATD01,COMMTOWERS,DOCKCRANE01}` | ✅/🟡; **Play Mode NOT RUN**; LOD1 40 ассетов станций |
| **Глобальная вода T-WATER01–06** | SEA = 450 м; ремап террейна origin/size 600/4400 → 0/5000, 55 котловин (~2,7% суши); `GlobalWaterSurfaceController` — непрозрачная unlit-плоскость-follower (квант 200 м, `GlobalWaterUnlit.shader`), FO-хук `RefreshWaterPlane`/`WaterShifted`; VeilFactory/CommTowers ≥650 м; руины 496/496 ok; `deathY=0`; бэкапы TerrainData/сцены | `Scripts/World/Water/GlobalWaterSurfaceController.cs` (173), `Shaders/GlobalWaterUnlit.shader`, `Editor/World/{TerrainWaterAudit,TerrainWaterDeepen,TerrainRuinsReconcile}.cs`, `docs/world/global_water/` (12) | ✅/🟡; **Play Mode NOT RUN**; нет плавания/плавучести/отражений/волн/рек; швы террейнов отложены |
| **Облака/атмосфера** (T-CLOUD52–65, T-MOON01, T-CONST01, T-SNOW01/02, T-WIND04) | Облака v4 + 3.5: градиентный шейдер ближних облаков (холодный ambient + тёплое солнце), шторма-рефакторинг (автоспавн, keep-out, молнии, турбулентность, FBM/seed, far LOD, рост геометрии 0.07→1 за 16 с, стаггер 7 с); луна (`MoonController` + `MoonSkyRenderFeature`, фазы/окклюзия по глубине); созвездия (рефакторинг `RebuildSkyDome`, навык «Звёздочёт»); снег (10 Гц, `SnowOcclusionMap`, `SnowOverlayRenderFeature`); визуальные штрихи ветра (`WindVisualStreaks`) | `Scripts/World/Clouds/**` (15), `Scripts/World/Snow/**` (4), `Scripts/Rendering/{MoonSky,SnowOverlay}RenderFeature.cs`, `Scripts/Core/DayNight/MoonController.cs`, `Constellation*`, `Scripts/World/Wind/WindVisualStreaks.cs`, `docs/world/{CLOUD_system/3.5,snow,Calendar/Day-Night,constellations,Winds}` | 🔄/🟡; Compile/шейдеры 24/24; визуальная приёмка/GPU-замеры/**Play Mode NOT RUN** |
| **Компаньоны T-COMP01–03** | 2 базовых (летающая сфера id 2166, наземный краулер id 2167) + 20 mid-poly компаньонов (Blender, анимации частей, процедурное аудио/VFX), 2 архетипа, редкость, вариации, бонусы персонажу/кораблю, прогрессия (12 `.cs`), `CompanionBench` (тип станции 5), 20 рецептов; 60 аудиоклипов | `Scripts/Companions/**` (23, 2 824), `Companions/Progression/*` (12), `Editor/Companions/**` (8, 2 820), `Resources/Companions/Archetypes` (20), `Resources/Items/Companions` (43), `docs/companions/` (9+5) | ✅/🟡; **Play Mode NOT RUN**; 21 легаси-предмет без visualPrefab |
| **Cable Studio / провода T-WIRE01** | Визуал без физики/коллайдеров: `CableNetwork` (сеть = один компонент, массивы точек/пролётов), `CableGeometryBuilder` → чанк-меши `WIRE_CHUNK_x_y` (200 м, 1 материал/тип), `CableRibbon.shader` (billboard/фейк-нормаль/ветер/SH), 3 `CableProfile` (Rope/Cable/Wire), толстые жгуты (per-vertex толщина, spread, per-run overrides, мультиселект, хаотичная скрутка), `CableWireSparks` (молнии/треск), Cable Studio (кисть/точки/правка/связи); 3 сети/22 чанка | `Scripts/World/Wires/*` (4, 817), `Editor/World/Wires/*` (5, 1 983; `CablePainterWindow` 926, `CableGeometryBuilder` 669), `Shaders/Wires/CableRibbon.shader`, `Generated/Wires`, `Data/World/Wires`, `docs/world/wiresandcabbles/{README,AUTHORING}.md` | ✅/🟡; **Play Mode NOT RUN**; нет фурнитуры/автозаполнения/кондуитов/свивки (T-WIRE02–05) |
| **Экипировка/оружие/визуал предметов** (T-ARM01–05, T-WPN03a/04, T-ITEM-VIS01/02) | 76 предметов брони из decimated-арта (зеркальные пары, measure-based fitting, скиннинг 2–3 кости), 53 префаба оружия/гаджетов, 20 low-poly архетипов пикапов, немедленный дроп/сетевая синхронизация `itemId`, дроп на поверхность/пол | `Editor/Equipment/ArmorKitBuilder.cs` (3 904), `WeaponGadgetKitBuilder.cs` (817), `Resources/Equipment` (192), `Generated/Armor` (157), `Scripts/Equipment/Visual/*`, `Items/Network/PickupItemNetworkState.cs`, `docs/dev/ARMOR_*`, `WEAPONS_*`, `T-ITEM-VIS01` | ✅/🟡; **Play Mode NOT RUN**; `T-MPREV01`: Equip/Unequip/Replace нетранзакционны, late-join/restore race |
| **Прочее** | Админка F12 (выдача предметов/кредиты/«Статы»/телепорты на 5 ферм, мегаферму и 59 HimalayaEast/«Wipe: Шахта»/«Открыть все рецепты»/вкладка «Тесты»); заборы (арки T-FENCE-ARCH01–07, фикс краша T-FENCE-CRASH01) и SplineRoad; `T-EDITOR-SCENEVIEW-COMFORT`, `T-EDITOR-NET01` (`NetworkPlayModeReloadGuard`); `T-NAMES01`; загрузка T-LOAD02/03; чистка консоли T-CONSOLE01; 20 капитанов, палубные навмеши; высотные коридоры/радио; **T-MPREV01** (только доки: pure client не стартует, посадка мертва, FO только от хоста, админ-RPC, pickup/drop, транзакции, NT кораблей, сцены) | `Scripts/Admin/**` (7), `Scripts/World/Generation/SplineFence/*`, `Editor/FloatingOrigin/BakePilotSceneCatalog.cs`, `Editor/NetworkPlayModeReloadGuard.cs`, `docs/dev/T-MPREV01_2PLUS_REVIEW/` (9), `docs/dev/global_needtotest/` (не пополнялся с 06.11: 201 `[ ]`, 0 `[x]`) | — |

---

## Этап 2: Сетевой фундамент (Недели 7-10) ✅ ЗАВЕРШЁН
**Цель:** Реализовать клиент-серверное взаимодействие.

### Задачи:
1. **Серверная часть:** ✅
   - ✅ Архитектура: Авторитарный сервер (клиент только отправляет ввод)
   - ✅ Dedicated Server режим (кнопка в UI + `-server` build arg)
   - ✅ Headless режим: `-batchmode -nographics -server`
   - ⏳ WebSocket сервер на .NET 8 (Этап 5+)
   - ⏳ Система комнат/лобби для групп до 4 игроков (Этап 5+)

2. **Клиентская интеграция:** ✅
   - ✅ Сетевой контроллер (NetworkBehaviour)
   - ✅ Client-side Prediction (базовое — коррекция позиции при рассинхронизации)
   - ✅ Интерполяция других игроков (NetworkTransform Lerp 0.1s)
   - ✅ Сохранение/восстановление инвентаря при реконнекте (PlayerPrefs)
   - ✅ Синхронизация подбора (HidePickupRpc, OpenChestRpc — SendTo.Everyone)

3. **Тестирование сети:** ✅
   - ✅ Локальный запуск: Host + Client (1 сервер + 1 клиент)
   - ✅ Синхронизация физики кораблей (кооп-пилотирование)
   - ✅ Обработка разрывов соединения (авто-реконнект + ручная кнопка)
   - ✅ Player Count (обновляется в реальном времени)
   - ⏳ Тестирование 1 сервер + 2-3 клиента (нужен 2й компьютер)

**Результат:** Работающий мультиплеер с Host+Client, реконнект, сохранение инвентаря, Dedicated Server.

**⏳ Отложено на Этап 5+:**
- Отдельный серверный билд (.NET 8 / Master-сервер)
- Система лобби/комнат
- Полная серверная валидация инвентаря (anti-cheat)

---

## Этап 2.1: Масштабный мир (24 сцены) ✅ базовая архитектура / ⚠️ runtime completion pending
**Цель:** Реализовать распределённый мир на основе 24 сцен для поддержки MMO-масштаба.

### Задачи:

1. **Архитектура мира:** ✅
   - ✅ **24 сцены в сетке 4×6** (GridColumns=6, GridRows=4)
   - ✅ Размер каждой сцены: **79,999 × 79,999 units**
   - ✅ Общий размер мира: ~480,000 × ~320,000 units
   - ✅ Именование: `WorldScene_{GridX}_{GridZ}` (e.g., `WorldScene_0_0`)

2. **Система загрузки сцен:** ✅
   - ✅ **ClientSceneLoader** — загрузка/выгрузка сцен на клиенте
   - ✅ **ServerSceneManager** — отслеживание позиций клиентов на сервере
   - ✅ **SceneID** — структура координат (GridX, GridZ)
   - ✅ **SceneRegistry** — ScriptableObject с метаданными сцен
   - ✅ Стратегия **"1+1"**: текущая сцена + 1 предзагруженная соседняя
   - ✅ Предзагрузка при приближении к границе (10,000 units)
   - ✅ Выгрузка при удалении >10,000 units
   - ✅ Максимум 4 загруженные сцены одновременно

3. **Интеграция с сетевой подсистемой:** ⚠️ базовые связи готовы; controlled rebase runtime pending
   - ✅ Синхронизация позиции через **FloatingOriginMP**
   - ✅ **PlayerSpawner** отслеживает мировую позицию
   - ✅ **NetworkPlayer** отслеживает локальную позицию
   - ✅ RPC для перехода между сценами (`LoadSceneTransitionClientRpc`)
   - ✅ Корректная работы с кораблём и персонажем
   - ⚠️ **Floating Origin / controlled rebase (v0.1.60 → v0.1.85):** реализованы slice, ordered transaction boundary и rollback contracts; частичный runtime capture подтверждает baseline, NGO, physics, camera и deck/passenger observations. Concrete adapters, runtime installation в `BootstrapScene`, live manifest/participant admission, фактические `Apply/Rebuild/Validate/Publish`, controlled rebase и native rollback пока не доказаны; `runtimeRebaseReadiness = NOT_READY`. Детали: `docs/world/floatingorigin/06AP_CONSOLIDATED_INTEGRATION_STATUS.md`.

4. **Фиксы и стабилизация:** ✅
   - ✅ Singleton для ClientSceneLoader (предотвращение дубликатов)
   - ✅ Sentinel значение `-1,-1` вместо `0,0` для определения текущей сцены
   - ✅ Поиск Player через тег "Player" (PlayerSpawner)
   - ✅ Отключена коррекция позиции (порог 99,999 units)
   - ✅ Исправлена X/Z оси в именах сцен

### Ключевые компоненты:

| Компонент | Файл | Назначение |
|-----------|------|------------|
| `ClientSceneLoader` | `Scripts/World/Scene/ClientSceneLoader.cs` | Основной загрузчик сцен |
| `ServerSceneManager` | `Scripts/World/Scene/ServerSceneManager.cs` | Серверное отслеживание |
| `SceneID` | `Scripts/World/Scene/SceneID.cs` | Координаты сцены |
| `SceneRegistry` | `Scripts/World/Scene/SceneRegistry.cs` | Метаданные сцен |
| `WorldSceneManager` | `Scripts/World/WorldSceneManager.cs` | Центральный координатор |

### Документация:
- [`docs/world/LargeScaleMMO/2_iteration_scene-mode/SYSTEM_OVERVIEW.md`](world/LargeScaleMMO/2_iteration_scene-mode/SYSTEM_OVERVIEW.md) — Overview системы
- [`docs/world/LargeScaleMMO/2_iteration_scene-mode/INDEX.md`](world/LargeScaleMMO/2_iteration_scene-mode/INDEX.md) — Навигация по документации
- [`docs/world/LargeScaleMMO/2_iteration_scene-mode/COMPLETION_REPORT.md`](world/LargeScaleMMO/2_iteration_scene-mode/COMPLETION_REPORT.md) — Полный отчёт
- [`docs/world/LargeScaleMMO/2_iteration_scene-mode/SCENE_ARCHITECTURE_DECISION.md`](world/LargeScaleMMO/2_iteration_scene-mode/SCENE_ARCHITECTURE_DECISION.md) — ADR

### Известные ограничения (pending):
- ✅ Визуальная задержка загрузки чанков в новых сценах
- ⏳ Коррекция позиции отключена — требует полноценной реализации для мультиплеера
- ✅ WorldSceneManager / ServerSceneManager / WorldStreamingManager / WorldChunkManager / FloatingOriginMP — написаны, но **не развёрнуты в сцене**. Фокус проекта сейчас — `WorldScene_0_0`, остальные 23 сцены — на потом.
- ✅ **NPC+Quest v2 scene-placement rule (2026-06-07):** BootstrapScene = server infra ONLY (NetworkManager, [QuestServer], [QuestClientState], [ContractMetaBridge], ScenePlacedObjectSpawner, [QuestTracker], [QuestToast], [MarketWindow], [DialogWindow]). Game-world objects → `WorldScene_X_Z` (NPC `[Mira]`, chest, pickup, market zone, ships). Иначе scene-placed NetworkObject с `InScenePlacedSourceGlobalObjectIdHash == 0` → не спавнится NGO → NRE в RPC. Подробнее: `docs/Ships/INTEGRATION_SHIPS_TO_WORLD_0_0.md`.

**Обновление 0.3.0 (декабрь 2026) — фактическое состояние:**
- ✅ **Портальная сцена шахты `MineScene_0_0`** (вне сетки 6×4, Build Settings [26]) + портал у Миры в `WorldScene_0_0`; каталог пилота: **313 entries** (Bootstrap 67 + WorldScene_0_0 244 + MineScene_0_0 2), missing=0.
- ✅ **`WorldScene_0_0`** — 26,83 МБ бинарная Mixed (после T-PERF66/67; в git не хранится с 11.12 — `.gitignore`); `PRIMUM_CITY_BAKED`, 59 ферм HimalayaEast + 59 станций + 826 жителей, 62 CrowdLayouts (2 848 записей), 80 торговцев + 20 кузнецов, 39 заводов VEIL, 71 док-пад, 22 чанка кабелей, 3 сети, 11 маршрутов парома.
- 🔄 **Floating Origin:** рабочий хостовой F8/F9/авто-ребейз (`GlobalMotionControlledRebaseSlice`), новый пайплайн 09S (`BakePilotSceneCatalog` + 53 валидатора, DDOL-автоклассификация, co-shift `MineScene_0_0`); **`runtimeRebaseReadiness = NOT_READY`** (не объявлялся READY), `Respawn_Default` в воздухе, `Physics.WriteColliderPoses` 499 мс.
- ⚠️ **Мультиплеер 2+ клиента (T-MPREV01, 13.12, только доки):** pure client не стартует (`PrepareGlobalMotionStart(Client)` yield break), посадка чистого клиента мертва, FO-фокус только от хост-игрока, клиентский handler неполон, late-join без кумулятива, scope только `WorldScene_0_0`; Build Settings: 16 сцен `X 0..3 × Z 0..3` включены, 8 `X_4/X_5` выключены/отсутствуют, мёртвая запись `Assets/BootstrapScene.unity`; `unloadDistance=10000` при шаге 79999 → thrashing; `ServerSceneManager` в сцене не размещён.
- ✅ Облака v4/3.5 (шторма T-CLOUD52–65), глобальная вода SEA=450 (T-WATER01–06), снег/луна/созвездия/ветер.
- Доки: `docs/world/floatingorigin/{README,09S_NEW_CONTENT_PIPELINE,06AP}`, `docs/dev/T-MPREV01_2PLUS_REVIEW/` (9), `docs/world/voxel_mine/` (9), `docs/world/global_water/` (12), `docs/world/CLOUD_system/3.5/`.

---

## Этап 2.5: Визуальный прототип (Недели 11-14) 🔄 В ПРОЦЕССЕ
**Цель:** Заменить примитивы на модели, создать визуальную идентичность Sci-Fi + западные комиксы: мягкие переходы, outline и читаемая симплификация форм.

### Задачи:
1. **URP-совместимость:** ✅
   - ✅ Исправлены материалы: Standard → URP/Lit (WorldGenerator.cs)
   - ✅ Создан URP fallback для пиков и облаков
   - ✅ MaterialURPConverter — авто-конвертация при запуске
   - ✅ Созданы URP-материалы (CloudMaterial_URP, character_URP)

2. **Облака (comic-book стиль):** ✅
   - ✅ CloudGhibli.shader — кастомный URP Unlit шейдер
   - ✅ ⭐ **Cloud Ocean 3.0 (v0.0.85)** — volumetric raymarch + RenderFeature, 4 слоя, штормовые ячейки, displacement (см. §1.1)
   - ✅ **Cloud Ocean v4 (T-CLOUD43…51, 0.2.10)** — dual-HG + multi-scatter, form/detail/stable-слои, half-res + depth-aware upscale, temporal reprojection, sun-space self-shadow, FO-safe высоты (T-FO09T) — `docs/world/CLOUD_system/3.0/STATUS.md`
   - ✅ Noise + rim glow + vertex displacement (морфинг форм)
   - ✅ ProceduralNoiseGenerator — FBM noise текстуры (512×512)
   - ✅ Авто-интеграция в CloudLayer.cs

3. **Арт-библия:** ✅
   - ✅ docs/ART_BIBLE.md — полная визуальная спецификация
   - ✅ Цветовая палитра, освещение, post-processing настройки
   - ✅ Спецификации кораблей, персонажей, окружения, UI
   - ✅ Пайплайн ассетов, конвенция имён, референсы

4. **Модели кораблей (приоритет): 🔄 в процессе (0.2.0):
   - ✅ NPC-корабли: визуальный грейфт 17 кораблей + rebake навмешей палубы (Heavy/Medium/Light/HeavyII) — `SHIPS/NPC`
   - ✅ «Лорейн» (класс S) и «Альбатрос»: палитра `M_PC_*`, мерж статики, LOD — `SHIPS/LOR`, `SHIPS/ALB`
   - ✅ Корабль «Гигант» (плавучий город на 300+ человек) — префаб `Assets/_Project/Prefabs/Ships/Гигант.prefab`
   - ✅ Паром + паром-ферма: визуальный merge, `M_PC_*` — `SHIPS/PAROM`
    - ✅ Shadow budget / LOD для `Ship_havyII_base` (LOD0 1538 / LOD1 235 / LOD2 104 DC) — T-CULL01/H2
    - ⏳ Лёгкий корабль игрока (торообразный, 5-8k tri) — примитив пока не заменён
    - ⏳ Ветровые лопасти, антиграв-двигатели (emissive + bloom) — частично (EngineThrusterVisual, T-ENG02)
    - ⏳ Интеграция в ShipController (замена примитива) — в работе

5. **Окружение:** 🔄 в процессе (0.2.0)
   - ✅ Город Примум: merged-префабы, 10 811 коллайдеров, 2 363 двери, 2 087 источников света, HLOD L1/L2 (5.41M → 267k), процедурные материалы (0 URP/Lit), Y-up rebase 22 чанка — `docs/world/primum_city/`
   - ✅ Фермы 0-0…0-4 + MEGA_REFINERY_1: материалы/двери/свет/коллайдеры/мердж (90–121 батчей) — `FARMS/*`
   - ✅ Посадочные площадки/доки: `PRIMUM_DOORS` layer, layer cull distance, shadow budget
   - ✅ Порт Примума v2/v3 (0.2.10): `PRIMUM_PORT_V3` 216 рендереров / 15 материалов, `urpLit=0`, разметен в `WorldScene_0_0` — `docs/world/primum_city/09_MATERIALS/`
   - ✅ FENCE + SplineRoad (0.2.10): генератор заборов (Bar/Masonry, self-check 25/25) и сплайн-дороги с привязкой к рельефу — `docs/world/spline_assets/00_DESIGN_SplineFence.md`
   - ⏳ Мосты между пиками (процедурные) — не начато
    - ⏳ Мегаферма — pending FO-размещение в сцене

6. **Персонаж:** ✅ (2026-06-25..28)
   - ✅ **Character Animations v0.5.1** — BlendTree directional movement (MoveX/MoveY), combat clips (idle/walk/run/attack/death), female override controller
   - ✅ NetworkPlayer интеграция — capsule заменён анимированным мешем, синхронизация анимаций
   - ✅ AnimatorOverrideController импорт через ScriptableObject (L3/L4 кастомизация)
   - ✅ **Humanoid-риги (T-CHAR-RIG01/02, 0.2.10):** 106/106 персонажей + NPC 12k/40k, 51 маппинг костей incl. пальцы — `docs/dev/character_rig_automation.md`

7. **UI и предметы:** 🔄 в процессе (0.2.0)
   - ✅ UIv2: порт MainMenu (v4-2) и Cloudy Navigator (шаги 0–9 + A7–A13), 168 иконок (379 файлов, 17 категорий) — `UIv2`, `Assets/_Project/UI/Icons/`
   - ⏳ Модели ресурсов (мезий, антигравий, МНП) — не начато
    - ⏳ 3D модель сундука (low-poly, анимация открытия) — не начато

8. **Post-Processing + Day-Night Cycle:** ✅ ЗАВЕРШЕНО
   - ✅ URP Volume: Bloom, ColorAdjustments, Vignette
   - ✅ 3 VolumeProfiles: DayVolumeProfile, NightVolumeProfile, TwilightVolumeProfile
   - ✅ ServerWeatherController — timeOfDay + temperature sync
   - ✅ DayNightController — 5 phases (Morning/Midday/Evening/Twilight/Night), smooth transitions
   - ✅ Temperature filter via dedicated Volume (priority 200, aggressive color grading)
   - ✅ Fog + Ambient lighting per phase
   - ✅ Skybox materials: Day/Night/Twilight (material swap)
   - ✅ Sun directional light animation (position follows server time)
   - ✅ Moon mesh + phase material (MoonController)
   - ✅ ConstellationController (215 stars, 24 constellations, sky dome radius 900000)
   - ✅ Runtime profile instantiation (prevents asset reset on play/stop)
   - ✅ **Edge Detection** (T-VFX01, 2026-07-29) — Borderlands-style пост-процесс: distance falloff, adaptive color, pencil stroke (`EdgeDetection.shader` + `EdgeDetectionRenderFeature`)
   - ✅ **Освещение мира (v0.1.60, T-LIGHT01–09):** доп. источники на Per Pixel, Lighting Settings + baseline, realtime-свет фонарей, фикс ночной экспозиции volume, глобальный контроль доп. света. Доки: `docs/world/lights/`
   - ⏳ Moon orbit angle fine-tuning (low priority — mesh visible, phases work)

**Результат:** Визуально различимый прототип — корабли, облака, пики, персонаж с анимациями.

**Документы:**
- [`docs/ART_BIBLE.md`](ART_BIBLE.md) — визуальная спецификация
- `Assets/_Project/Art/Shaders/CloudGhibli.shader` — cloud shader (техническое имя ассета)
- `Assets/_Project/Scripts/Core/ProceduralNoiseGenerator.cs` — noise текстуры
- `Assets/_Project/Scripts/Core/MaterialURPConverter.cs` — конвертация материалов

**Обновление 0.3.0 (декабрь 2026):**
- ✅ **Корабли/модули/экипировка:** low-poly визуалы 49 модулей (`Prefabs/Ships/Modules`), 76 предметов брони (decimated, зеркальные пары, скинный фитинг), 53 префаба оружия/гаджетов, «Гигант» (5 групп, остекление, коллайдеры), 20 капитанов, 20 low-poly архетипов пикапов.
- ✅ **Станции/город/фермы:** 50 зданий Steamworks (190 механизмов, 65 дверей), 2 069 домов StwFill (адресные 3D-пластины), 100 городских пропсов, 4 варианта VeilFactory (39 в сцене), 50 LifeSupport, ветряк v3, воздухо/водоочиститель, накопитель, тарелка Mega, рельсовый кран, 10 башен связи, 39–40 LOD1 станций, 23 `Mining_parts` + глубокие шахты; 59 генеративных ферм HimalayaEast + 2 276 ассетов опор.
- ✅ **Природа/атмосфера:** глобальная вода (`GlobalWaterUnlit`), облака v4+3.5 (градиент, шторма, молнии), луна (`MoonLunarPhase`), 24 созвездия, снег (`SnowOverlay`), визуальные штрихи ветра, провода (`CableRibbon`, 22 чанка), тёмный SSAO-рендерер шахты (`ProjectC_URP_Renderer_Mine`), `VoxelBreakOverlay`, 236 новых материалов (Armor 84, Weapons 37, LifeSupport 23, Gadgets 16, DockCrane 12, Wires 5 и др.), 34 новых иконки `PF_Item_*` → 202 иконки.
- 🔄 **Ещё не сделано:** кастомизация корабля (цвет/геометрия/сборка), полные анимации боевых навыков (placeholder до Mixamo), часть VFX/атмосферы — визуальная приёмка/GPU-замеры за пользователем.
- Источник: `docs/dev/PROJECT_STATE_v0.3.0_2026-12-19.md` §6.

---

## Этап 3: Ролевая система и Торговля (Недели 9-14) ✅ ЗАВЕРШЁН
**Цель:** Добавить RPG-элементы, сохранение данных и **полную систему торговли «Дальнобойщики над облаками»**.

### 3.1 Характеристики и навыки (RPG) ✅ + Stats Architecture Refactoring (июнь–июль 2026)
1. **Система прокачки:** ✅
   - ✅ **SkillNodeConfig (ScriptableObject)** — 27+ навыков: weapon, armor, technique, passive типы
   - ✅ **SkillTreeWindow** (UI Toolkit) — интерактивный граф: zoom/pan, learned/available/locked узлы, badge-счётчики, tooltip
   - ✅ **SkillAnimationPlayer** — runtime override controller для анимаций навыков
   - ✅ **DamageCalculator** — hit/miss/crit/armor/skills интеграция с SkillModifier
   - ✅ **Weapon/Armor/Technique catalogs** — 3 SO каталога с боевыми параметрами
   - ✅ Балансировка чисел через ScriptableObject (SkillConfig, SkillTreeConfig)

2. **Stats Architecture Refactoring (T-STAT01..05, июль 2026):** ✅
   - ✅ **Аудит (T-STAT01):** 10 структурных проблем (P0-P10) — дублирование статов в 21 файле, equip bonuses не работали, две системы Player/NPC
   - ✅ **T-STATS02:** P0 fix — Combat использует effective stats (tier + equip + skill bonuses)
   - ✅ **T-STATS03:** StatsConfig разделён на 3 SO: `ExperienceConfig`, `StatSourceMapConfig`, `StatDebugConfig`
   - ✅ **P1:** `PlayerStats` flat struct → `StatBucket` + static ref accessors (PlayerStatsRef удалён)
   - ✅ **P8:** Equipment multipliers applied: `effective = (StatsToFlat(tier) + flatBonus) * (1.0 + sumMultipliers)`
   - ✅ **T-STATS04 (P3/P9):** Единая формула Player/NPC: `StatsToFlat(tier) = tier * 5 + 10`
   - ✅ **T-STATS05:** StatsServer config wiring + full playtest guide (P0-P10)
   - 📋 См. `docs/Character/11_STATS_ARCHITECTURE_AUDIT.md`, `12_STATS_ARCHITECTURE_AUDIT_V2.md`, `13_SESSION_CONTINUATION.md`, `14_PLAYTESTS_STATS_AUDIT.md`, `docs/Character/CHANGELOG.md`

### 3.2 Базовая торговля (Недели 9-11) ✅ ЗАВЕРШЕНО (Сессии 1-5)
1. **TradeItemDefinition (ScriptableObject):** ✅
   - ✅ Определение всех товаров: id, цена, вес, объём, иконка
   - ✅ Флаги: опасный, хрупкий, контрабанда
2. **CargoSystem — груз корабля:** ✅ (Trade v2, 2026-06-17 + рефакторинг 2026-07-03)
   - ✅ `CargoData` POCO + `TradeWorld._cargoCache[shipId]` — единый источник правды
   - ✅ `ShipCargoRegistry.GetEffectiveLimits()` — per-instance лимиты + модульные бонусы (T-CARGO-06)
   - ✅ Скоростной штраф: `GetSpeedPenalty` → `_serverCargoPenalty` NetworkVariable<float>
   - ✅ Столкновения: `ShipController.OnCollisionEnter` → `TradeWorld.TryDamageCargo` (dangerous leak 5%×10%, fragile marked)
   - ✅ `ShipCollisionDamageConfig` SO (`Resources/ShipCollisionDamage.asset`)
   - ✅ Штраф от столкновений **наложен на HP корпуса** (ShipHull.ApplyCollisionDamage, 2026-07-05)
   - ✅ **NPC Cargo (2026-07-03):** `NpcCargoService` + `TryNpcBuy`/`TryNpcSell` + `NpcCargoTradeListConfig`
   - ✅ **Cargo UI (2026-07-02..03):** детальный список в CharacterWindow + Cargo Manager консоль + 3D визуал
    - ✅ **Cargo ownership guard (2026-07-06):** `IsOwnerOfShip` в ShipCargoServer + MarketServer (P5)
    - ✅ **T-CARGO-UI-03 Phase 1 (v0.1.91, 23.09.2026):** детали трюма по приватному запросу владельца вместо broadcast-NV (targeted snapshot по ключу). Дизайн: `docs/Ships/T-CARGO-UI-03_CARGO_DETAIL_PRIVACY.md`. Код: `ShipCargoServer` (+38), `ShipCargoClientState` (+52), `ShipCargoConsoleWindow` (±74).
   - ❌ Legacy `CargoSystem.cs` MonoBehaviour — **удалён (P2, 2026-07-05)**
   - ❌ 3 broken-refs в `WorldScene_0_0.unity` — **убраны**
3. **LocationMarket — рынок локации:** ✅
   - ✅ demand_factor, supply_factor, текущие цены
   - ✅ ScriptableObject с начальными данными
4. **TradeUI — базовый интерфейс:** ✅ ЗАВЕРШЕНО + UI Спринты 1-3
   - ✅ Отображение цен, покупка, продажа
   - ✅ ServerRpc: BuyItem, SellItem
   - ✅ Защита от двойных RPC (_tradeLocked)
   - ✅ Склад игрока + трюм корабля
   - ✅ ⭐ Миграция на TextMeshPro (UnityEngine.UI.Text → TextMeshProUGUI)
   - ✅ ⭐ UITheme интеграция (40+ цветов → UITheme.Default)
   - ✅ ⭐ UIFactory интеграция (убран boilerplate код)
   - ✅ ⭐ Semantic labels для типов товаров
   - ✅ ⭐ Cursor management при открытии/закрытии
5. **Серверная валидация:** ✅
   - ✅ Все транзакции только на сервере
   - ✅ Валидация: quantity > 0, locationId, currentPrice > 0
   - ✅ Rate limiting (отключён для отладки)
   - ✅ Clamp факторов (0.0 … 1.5)

### 3.3 Контракты НП (Недели 11-13) ✅ ЗАВЕРШЕНО (Сессия 7 + UI Спринты 1-3 + Contract Core Refactor v0.1.20, 17 августа 2026)
1. **ContractSystem:** ✅
   - ✅ Разделены board offers, active contracts и terminal history.
   - ✅ Receipt flow: принять контракт → забрать груз → перевезти → сдать (`Accept → Claim Cargo → Transport → Submit`).
   - ✅ Система «под расписку» (туториал-крючок, первые 2 часа).
   - ✅ Долговая система: не доставил = долг × 1.5 + штраф репутации.
2. **NPC-агент НП:** ✅ + UI Спринты 1-3
   - ✅ Доска контрактов в городах
   - ✅ Туториал: первый контракт «под расписку»
   - ✅ ⭐ ContractBoardUI миграция на TextMeshPro
   - ✅ ⭐ UITheme интеграция (15+ цветов → UITheme.Default)
   - ✅ ⭐ UIFactory интеграция (убран boilerplate код)
   - ✅ ⭐ Эмодзи устранены (📋📦⚡📝 → [Контракт] [Груз] [Срочный])
   - ✅ ⭐ Cursor management при открытии/закрытии
   - ✅ ⭐ Input priority через UIManager
3. **✅ Мост в квестовую систему (T-X5 + T-Q15, 2026-06-08):**
   - ✅ `ContractServer` публикует 3 events: `ContractAcceptedEvent` / `ContractCompletedEvent` / `ContractFailedEvent`
   - ✅ `ContractMetaBridge` (server-side singleton, scene-placed в BootstrapScene, DontDestroyOnLoad) подписан на events → `QuestWorld.MarkContractAccepted/MarkContractCompleted`. Вызов устаревшего `QuestTriggerService.Evaluate()` удалён (T-C7).
   - ✅ Квесты могут следить за состоянием контрактов через `HasContractAccepted`/`HasContractCompleted` objectives.
**Обновление v0.1.20 (17 августа 2026):**
- ✅ `ContractWorld` разделяет предложения доски, активные контракты и историю терминала.
- ✅ Завершение доставки авторитативно выполняется сервером: проверяются Receipt, владелец, корабль и целевая зона.
- ✅ Контрактный груз нельзя отдельно продать или выгрузить; предусмотрен отдельный RPC получения груза Receipt.
- ✅ При ошибке persistence выполняется общий rollback для груза, кредитов, долга, активных индексов и метаданных Receipt.
- ✅ Таймеры контрактов перенесены в `ContractCatalog`; граф расстояний построен для 12 `MarketZone` (две локации остаются отключёнными до полной готовности).

4. **⏳ Серверная база данных:** (Этап 5+)
   - PostgreSQL для хранения аккаунтов, прогресса, инвентаря, долгов
   - Redis для кэширования сессионных данных
   - API для безопасного обмена данными (авторизация через JWT)

### 3.4 Динамическая экономика (Недели 13-14) ✅ ЗАВЕРШЕНО (Сессия 6 + 8D-8F)
1. **Tick-система:** ✅
   - ✅ Каждые N минут (зависит от режима): обновление рынка
   - ✅ NPC-трейдеры перемещают товары (4 трейдера: ГосКонвой, Ветер, Караванщик, Челнок)
   - ✅ Затухание спроса/предложения — ELASTIC "КАЧЕЛИ" (0.92x/тик, возврат из пика за ~80 мин)
   - ✅ Пассивная регенерация стока (+8% от базового за тик)
   - ✅ Глобальные события: "Мезиевая лихорадка" (триггер от спроса)
   - ✅ Delta-отправка обновлений (только изменённые предметы)
2. **Влияние игроков на рынок:** ✅
   - ✅ Каждая покупка/продажа меняет demand/supply
   - ✅ Массовая скупка → дефицит → цены растут
3. **PlayerDataStore — единый источник данных:** ✅ (Сессия 8F)
   - ✅ Кредиты ОБЩИЕ для всех локаций
   - ✅ Склады привязаны к локациям
   - ✅ Кэш в памяти + PlayerPrefs (P0: заменить на БД для legacy player/market state)
   - ✅ Готов к замене на PostgreSQL (интерфейс абстракции)
4. **Сохранение состояния рынка:** ⏳ (по-прежнему отложено; не относится к реализованному persistence контрактов/Receipt)
   - Сохранение: demand/supply факторы, active events, tick-таймер.
   - Восстановление при перезагрузке сервера.
   - Формат: JSON или БД.
   - **Референс:** в NPC+Quests v2 сделан `JsonQuestStateRepository` (T-Q18) — atomic JSON в `Application.persistentDataPath`, immediate save на каждый state change, единый JSON на игрока. Для market state этот паттерн ещё не внедрён.

**Результат:** ✅ Сохранение прогресса между сессиями, **ПОЛНАЯ система торговли с динамической экономикой, контрактами НП и долговой системой**.

### 3.4.5 Июль 2026: Crew, Market Refactor, Repair Manager, Engine, Damage, Refactor ✅ ЗАВЕРШЕНО (1–6 июля)

**Цель:** Закрыть критические пробелы: NPC на палубе, товарооборот NPC-кораблей, доковый менеджер модулей, двигатель ON/OFF, повреждения корабля, большой рефакторинг Key/Cargo/документации.

#### 3.4.5.1 NPC Crew на движущемся корабле (T-CREW) — 1–2 июля

| Компонент | Назначение | Статус |
|-----------|-----------|--------|
| `PlatformRideHelper` | Общий хелпер probe + carry-формула | ✅ |
| `NetworkPlayer.ApplyPlatformCarry` | Единый Move: `motion*dt + _platformDelta` (не 2 Move за кадр) | ✅ |
| `groundedForMovement` | `_isGrounded \|\| _onPlatform` — без подскоков | ✅ |
| `NpcBrain.DriveDeckNav` | Прокси-агент: относительное смещение через `DeckLocalToWorld` | ✅ |
| `PickupDeckRide` | L3 carry для pickup'ов: carry-формула + `RefreshWorldBase()` (4 попытки) | ✅ |

**Документация:** `docs/NPC_others_peacfull/npc_ship/09_MOVING_PLATFORM_CHARACTER_PHYSICS.md`.

#### 3.4.5.2 MARKET-ID-REFACTOR — 3 июля

**Проблема → Решение:**
- `locationId` в разных регистрах (primium vs PRIMIUM) → `ToUpperInvariant()` везде
- Ручной список MarketConfig в BootstrapScene → `MarketConfigCollector.CollectFromLoadedScenes()` — авто-сбор
- 5 ручных шагов для добавления рынка → «Разместил MarketZone → рынок работает»

**Документация:** `docs/Markets/MARKET_ID_REFACTOR_DESIGN.md`.

#### 3.4.5.3 Repair Manager + Ship Customisation — 4–5 июля

| Компонент | Назначение | Статус |
|-----------|-----------|--------|
| `ModuleShopEntry` / `ModuleShopDatabase` | SO: модуль + цена + ресурсы | ✅ |
| `ShipModuleServer` | NetworkBehaviour: RPC install/remove/sell/repaint/repair-hull | ✅ |
| `RepairManagerWindow` | UI Toolkit окно (CustomDropdown, qty-кнопки, скролбары) | ✅ |
| `ShipObservationCamera` | FlyToShip + орбита (▲▼◀▶), отдельная Camera без AudioListener | ✅ |
| Ship Repainting | Цвет из палитры → credit payment, `ShipTelemetryState.shipColorR/G/B` | ✅ |
| Module Visual Preview | Editor tool: ▶ Preview с `HideFlags.DontSave` | ✅ |

**Документация:** `docs/Ships/Modul_system/01_ARCHITECTURE.md`, `02_REPAIR_MANAGER.md`, `03_REPAINT_PLAN.md`.

#### 3.4.5.4 Engine ON/OFF + IDLE — 5 июля

- `_netEngineRunning` NetworkVariable<bool> — сервер-авторитативный
- Enter — включить/выключить (только когда пилот в кресле)
- IDLE: без пилота — antiGravity работает, idle-расход 0.05 fuel/s
- Выход (F) разрешён всегда, на любой скорости
- При `fuel == 0` — авто-выключение
- NPC всегда ENGINE ON

**Документация:** `docs/Ships/ENGINE_POWER_STATE.md`.

#### 3.4.5.5 Ship Damage Subsystem — 5 июля

- `ShipHull` (NetworkBehaviour, `IDamageTarget`) — `NetworkVariable<int>` hull/maxHull
- `ShipDamageConfig` SO: maxHull по классам (100/200/400/600), armorHull=5
- Два источника урона: столкновения + боевое оружие (через CombatServer)
- 0 HP = «сломан»: скорости ×0.1, груз обнулён, `IsAlive()=true`
- Три защиты от ложных ударов при стыковке/отстыковке
- Ремонт в доке: `ключ + IsDocked + TryModifyCredits(-300)` → `RepairFull()`

**Документация:** `docs/Ships/damage_subsystem/00_DESIGN.md`, `01_ARCHITECTURE.md`, `02_INTEGRATION_AND_REPAIR.md`.

#### 3.4.5.6 SHIP_REFACTOR_PLAN P1–P5 — 5–6 июля

| Фаза | Описание | Статус |
|------|----------|--------|
| **P1** | Рефакторинг Key Subsystem: -1139/+651 строк, 7 файлов удалено, 0 reflection | ✅ |
| **P2** | Удаление legacy CargoSystem.cs + speed penalty fix | ✅ |
| **P3** | Актуализация документации (CargoSystem, Key-subsystem, roadmap) | ✅ |
| **P4** | L1 Customisation — Module Visual (visualPrefab + Editor preview) | ✅ |
| **P5** | Cargo ownership guard (4 метода в ShipCargoServer + MarketServer) | ✅ |

**Документация:** `docs/Ships/SHIP_REFACTOR_PLAN_2026-07-21.md`, `docs/Ships/ITERATIONS.md`.

#### 3.4.5.7 Speed-run: Editor Tools, Navigation, Persistence, Wind — 14–21 июля

> **134 коммита, 21 рабочий поток.** Полная ретроспектива: `docs/dev/RETROSPECTIVE_2026-07-14_2026-07-21.md`.

**🏗️ Editor Tools — кастомные редакторы для всех подсистем**

| Компонент | Назначение | Статус |
|-----------|-----------|--------|
| `MarketConfig` editor | Кастомный Inspector + новые параметры рынка | T-TRADE01 ✅ |
| `GlobalBuyPriceConfig` + `TradeDatabase` editors | Редакторы прайсов и базы товаров | T-TRADE02 ✅ |
| `MarketZoneEditor` | Inline редактирование MarketConfig прямо из сцены | T-TRADE03 ✅ |
| `regenMultiplier` | Глобальный множитель регенерации стока | T-TRADE04 ✅ |
| `ModuleShopDatabase` + `RepairManager` editors | Инспекторы модульного магазина и менеджера починки | T-MOD01 ✅ |
| `AddModuleWindow` + `MassAddModulesWindow` | Массовое добавление модулей | T-MOD02 ✅ |
| `ModuleShopEntry` объединён с `ShipModule` | Устранение дублирования классов | T-MOD03 ✅ |
| `DockStationController` editor + Duplicate | Inline Definition + Duplicate tools | T-DOCK-Editor ✅ |
| `ShipController` custom editor | 8 foldout-групп + Runtime Info панель | T-SHIP01 ✅ |
| `ShipPresetCreator` | Универсальный Editor-тул создания кораблей по пресетам | T-SHIP01 ✅ |
| `ShipSummaryWindow` | Сводный редактор всех кораблей в проекте | T-SHIP07 ✅ |
| `NpcShipScheduleOverviewWindow` | 3-вкладочный обзор расписаний NPC-кораблей | T-NS-TOOL01 ✅ |
| `NpcShipController` / `NpcShipSchedule` editors | Кастомные редакторы NPC-кораблей | T-NPCEDIT01 ✅ |
| `NpcShipController.RandomDwell` | Случайный dwell-интервал (M3.2.15) | T-NPCEDIT02 ✅ |
| `NpcSpawnerConfig` editor | Chunk/debug поля перенесены из кода в SO | T-NPC02 ✅ |
| `NpcBrain` / `NpcSocialBrain` editors | Expose hardcoded tuning params, Collapse/Expand | T-NPC-S01-EDITOR / T-NPC-01-EDITOR / T-NPC-EDITOR ✅ |
| Tools/Project C унификация | Чистка старых editor-скриптов, единый путь меню | T-EDITOR01 ✅ |
| `NpcWorldInspector` | Унифицированный NPC инспектор по всем WorldScene | feat ✅ |

**🚢 NPC Navigation (T-NS-N01, T-NS-BZ01-07, T-NS11)**

| Компонент | Назначение | Статус |
|-----------|-----------|--------|
| Class-based speed variation | Скорость NPC-кораблей по классам | T-NS-N01 ✅ |
| Speed override toggle | Дизайнер может задать абсолютные значения | T-NS-N01 ✅ |
| Ship-to-Build avoidance | Обход зданий NPC-кораблями | T-NS-BZ01..04 ✅ |
| `AvoidancePriority` | Приоритет расхождения кораблей | T-NS-BZ05 ✅ |
| `ZoneShape` (Sphere\|Box) | Выбор формы avoidance-зоны | T-NS-BZ06 ✅ |
| Raycast escape corridor | Выход из Π-образных доков | T-NS-BZ07 ✅ |
| Berthing comment | Явный комментарий: билд-коллайдеры игнорируются при заходе | T-NS-BZ07 ✅ |
| `detectCollisions=false` fix | Баг ломал коллайдер платформы NPC-корабля | T-NS11 ✅ |

**💾 Persistence (T-PERSIST, T-PLAYER-PERSIST)**

| Компонент | Назначение | Статус |
|-----------|-----------|--------|
| Ship Position Persistence | Freeze → save → restore базовой позиции корабля | T-PERSIST ✅ |
| `_nextSaveTime` init | Предотвращение пустого save на первом кадре | T-PERSIST-FIX ✅ |
| Player-ship persistence | freeze при даунтайме, save DTO, restore при перезаходе | T-PLAYER-PERSIST ✅ |
| `isEngineRunning` в DTO | Сохранение и восстановление состояния двигателя | fix ✅ |
| `LastShip` вместо `IsInShip` | Respawn в правильный корабль | fix ✅ |
| Save-before-restore timing race | Player restore до загрузки данных | fix ✅ |
| UXML-артефакты `=======` | Восстановление RepairManagerWindow.uxml | fix ✅ |
| `restoreDelaySec` 6s + диагностика | Debug-логи в RestoreCoroutine | debug ✅ |
| Кнопка «СПАСЕНИЕ» | Аварийный респавн на дефолтную точку из EscMenu | ✅ |
| Кнопка «Вызвать корабль» | Телепорт на ближайший свободный пад за кредиты в RepairManager | ✅ |
| **Deadlock fix (T-PERSIST-FIX, v0.0.70)** | `_restoreCompleted` + ThreadPool persistentDataPath | ✅ |

**🌬️ Spline Wind Corridors (T-WIND02)**

| Компонент | Назначение | Статус |
|-----------|-----------|--------|
| `SplineWindZone` | Сплайновые ветровые коридоры (параллельно с WindZone) | ✅ |
| Perf fix: 1 GetNearestPoint + троттлинг | Один запрос на корабль, throttle детекции | ✅ |
| `reverseDirection` toggle | Разворот потока на 180° вдоль сплайна | ✅ |
| `centeringStrength` | Сила центрирующей силы удержания в трубе | ✅ |
| HUD K4 displayName | Отображение имени сплайнового коридора | ✅ |
| **T-WIND03 (v0.0.70)** | Централизованный процессинг в WindManager с round-robin + per-zone throttling | ✅ |
| **T-WIND03 perf** | AABB-предфильтр перед GetNearestPoint (ленивый Bounds сплайна + corridorRadius) | ✅ |
| **T-WIND03 fix** | ZoneRuntimeState struct→class (счётчик не сохранялся в словарь) | ✅ |

**🏛️ Faction Unification (T-FACTION-UNIFY, T-FACT01)**

| Компонент | Назначение | Статус |
|-----------|-----------|--------|
| `NpcFaction` → `FactionDefinition` | Объединение двух классов фракций (этапы A-D) | ✅ |
| Этап F (очистка) | Выпадающий список фракций в редакторах | ✅ |
| Удалены тулзы миграции | CreateFactionAssets + FactionMigrationTool (чистка техдолга) | ✅ |
| Таб «🏛 Factions» в NpcWorldInspector | Сканирование, редактирование и создание FactionDefinition SO | T-FACT01 ✅ |

**🧠 Knowledge System (T-KNOW, T-KNOWLEDGE-V2, T-KNOW-V3)**
- Server-authoritative faction/NPC knowledge with UI filtering — ✅
- **v2 Phase A (2026-08-01):** skills/recipes knowledge, death loss, CraftingWorld/SkillsWorld гейты, NetworkPlayer RPC + CraftingServer broadcast, KnowledgeLossConfig.asset — ✅
- **v3 (2026-08-01..02):** строковый recipeId, KnowledgeManager фасад, KnowledgeRevealTrigger (server-authoritative), knowledge-фильтры SkillTreeWindow, KnowledgeToast, кастомный SkillNodeConfig editor, SocialSkillTreeWindow — ✅

**👤 Civilian NPC [Mira] (T-CNPC-01)**

| Компонент | Назначение | Статус |
|-----------|-----------|--------|
| AI+Quest через репутацию | Атакующий и квестовый NPC на одном GO | ✅ |
| Mira — CharacterController + HumanM_Model + Animator | Как у атакующих NPC | ✅ |
| Руководство по настройке NPC | Чеклист, пошаговая инструкция, data flow | ✅ |
| Фикс атрибуции `attackerClientId` | Точное списание репутации + снапшоты клиенту | ✅ |

**🚶 NPC Activity Anchors (T-NPC-S23, 2026-07-29)**

| Компонент | Назначение | Статус |
|-----------|-----------|--------|
| Activity Anchors v2 | Transform-якоря Work/Sit/Sleep/Socialize, циклический обход | ✅ |
| AnchorState FSM | NeedMove→Moving→Active + random выбор следующей точки | ✅ |
| Fixes | remainingDistance вместо Vector3.Distance, таймеры активностей, nested FoldoutHeaderGroup fix | ✅ |

**🎮 Ship Presets & Visual Fixes (T-SHIP04-08, T-ENG02, T-SHIP-SHAKE)**

| Компонент | Назначение | Статус |
|-----------|-----------|--------|
| ShipPresetCreator — Medium/Heavy/HeavyII | 3 пресета с кастомной физикой | T-SHIP06/SHIP08 ✅ |
| NavMesh по имени корабля | Папка — имя, не класс | T-SHIP06 ✅ |
| ShipRootReference return to root | По эталону Гигант.prefab | T-SHIP06 ✅ |
| Фикс розовых материалов | sharedMaterial напрямую из ассета (URP Lit) | T-SHIP06 ✅ |
| Deck collision (Floor Y=0), solid door | Коллизия палубы, дверь не trigger | T-SHIP07 ✅ |
| Проверка дубликата имени префаба | Защита от двух кораблей с одним именем | T-SHIP08 ✅ |
| Light preset fix | Правка лёгких кораблей | T-SHIP08 ✅ |
| Engine visuals after disembark | WASD не триггерит визуалы после выхода | T-ENG02 ✅ |
| ShipInputReader.Awake gate | Нет пилота — нет ввода | T-SHIP-SHAKE fix 4 ✅ |
| NPC Fallback — визуалы на Rigidbody | Визуалы работают на автопилоте | T-ENG02/SHIP-SHAKE fix 5 ✅ |

**💰 Prices Refactoring & Ship Recall (T-MOD04, T-MODUL)**

| Компонент | Назначение | Статус |
|-----------|-----------|--------|
| Все цены → NPC RepairManager | Централизация цен, устранение разброса | T-MOD04 ✅ |
| Кнопка «Вызвать» в RepairManagerWindow | Ship recall + документация | T-MODUL ✅ |

**🔧 Core fix**
- `T-CORE`: Загрузка сцен по полным путям вместо имён — решение проблемы коллизии имён — ✅

---

#### 3.4.5.8 Обновление v0.1.60 → v0.1.85 — 14–21 сентября 2026

- ✅ **Корабль:** server-authoritative fixes T-SHIP-FIX01…12: ввод через RPC, pilot membership, серверные цены и Recall, корректировка meziy thrust, telemetry fuel, event-driven cargo detail, module notifications, runtime refresh, cargo console и effective cargo limits.
- ✅ **Мир:** ParomRoute_01, ViewDistanceConfig с `fogScale`, VeilController → CLOUD_system, единый terrain WorldScene_0_0 и генеративные руины низин (60 hamlets / 496 instances).
- ✅ **Навигация и инструменты:** world map на M, ручные метки и треки с persistence/FO hooks, compass rose/HDG, AdminRuntimeWindow F12, AdminFacade/MoveCheats/LogBus и ESC Effects. `ProjectCPerfHUD` присутствует в dev/editor-контуре, но его фактическая активность требует отдельной runtime-проверки.
- ✅ **NPC-корабли и экипаж:** berthing watchdog, holding/divert, departure chimney, avoidance cooldown/escalation, multi-leg routes, berthing corridor; crew manifests, anchors, spawner и captain configuration.
- ✅ **Графика:** DistantFocus DF-001 rev.1…10, включая autofocus, auto-diaphragm, far-field и Volume-Gaussian path; отдельные LOD/ViewDistance и terrain documentation.
- ⚠️ **Приёмка:** код и документация обновлены, но ручные Play Mode-проверки для T-SHIP-FIX и полного NPC roundtrip остаются отдельным шагом; для Floating Origin runtime readiness остаётся `NOT_READY`.
- **Источники:** `docs/dev/RETRO_v0.1.60_to_v0.1.85_2026-09-21.md`, `docs/NPC_others_peacfull/npc_ship/ITERATIONS.md`, `docs/world/floatingorigin/06AP_CONSOLIDATED_INTEGRATION_STATUS.md`.

#### 3.4.5.9 Обновление v0.1.85 → v0.1.91 — 22–28 сентября 2026 (118 коммитов, `b39549b8..c7e11be9`)

- ✅ **Паром (T-PAROM-05…22 + T-DIAG-FERRY):** серия 05…12 откачена (`abb682f7` → `2d8c4d67`) + постмортем `docs/world/parom_road/02_PAROM_RIDE_POSTMORTEM.md` (движковый SmoothStep не нормализует диапазон; bias −2 = сигнал `isGrounded`; сон RB в движении доказан логом). DIAG Фаза 1 — инструменты без смены поведения (366 промахов/с). T-PAROM-13…22: sleepThreshold=0 + yaw-only replay, кэп carry 0.1 м, WakeUp каждый кадр, снят IsSleeping-гейт, доворот 360°/с, персистентность веток (routeId в том же JSON/тике), игрок на живую кабинку при ресторре (platformRouteId + bind carry), platform-rescue падающих. Тесты — в `global_needtotest`.
- ✅ **NPC-навигация (T-NS-WF01…18, NAV11…16, ALT01, GATE04, COORD01/DOCK01/GRAPH01):** лидар-веер ±60°/15° + VFH-скоринг вместо бампера; слоты теснин + hover-wait; scatter/retreat; leg-план + hotspot-память; PeakRegistry (диски пиков из heightmap) + tangent-bypass; границы 1100/4500 (FO-safe); RouteGraph (Дейкстра по гейтам); эшелоны 150 м + разнос вылетов ON на 20 кораблях в WorldScene_0_0.
- ✅ **NPC-логи и магистрали (LOG01…02g, R16, MESH01, VERDICT, AIR01…03e → v0.1.90):** CSV NavLog с CODE-версией нав-кода; вотчдоги cruise-slow / goal-progress / lift-chimney / rolling; R16 — 17 сессий, плато LOS 60–80%, 5 структурных причин; MESH01 — бейк MeshCollider ≥200 м в диски; VERDICT «не нужны» (LOS 92%) → AIR01…03e за kill-switch: `AirwaySegment` + `AirwayDirectory` (Дейкстра по боксам, FO-safe, no-op без боксов), боксы primum-farm (триггеры, stationIds-ссылки), входы до объёма, LinkGap 600 м; длинный прогон 7.6 мин — air ×21, LOS 97%, фатального ноль (`bde58d10`). Ноты 12–18 + ITERATIONS +871: `docs/NPC_others_peacfull/npc_ship/`.
- ✅ **Тишина и перф (T-NS-PERF01/PERF02b, T-PERF02):** 119 точек логов загейчены (`NavLog.Enabled=false`); Фаза 1 — десинхрон поллов 22 зон + переиспользование буферов (зоны CPU −7%, GC −27%); Фаза 5a/5b — тишина Storm/LocalDensity/SceneExecutor + downgrade спавн-варнингов; счётчики причин AddNavMeshData и rebase-сбросов; диагноз налога авто-сдвигов. Доки `docs/world/optimization/25092026/` + ITERATIONS 301 строка. Дальше — сужение маски `OverlapSphere r=1000` (Фаза 2) + спайк старта хоста 1370 мс (Фаза 7).
- ✅ **Камера (T-CAM17/18 → v0.1.91):** см. §1.2.
- ✅ **Чанки (T-CHUNK01):** ресёрч `docs/world/chunk_system/` (7 файлов) — legacy 2K-чанки deprecated, клиентский чанк-лоадер не нужен (мир — один authored Terrain 80×80 км); дальше LOD/импосторы + interest-hardening.
- ✅ **Админка (T-ADM-08/09):** F12 Маршрут — все NPC-корабли со стадией + телепорт; вкладка Тесты читает `global_needtotest` из git (`NeedToTestParser`).
- ✅ **Арт (смоделено, сентябрь 2026, со слов автора):** фермерские поселения 0-0 и 0-2, мегаферма-рефайнери, корабль «Гигант» (самый большой в игре, плавучий город на 300+ человек) — см. 🎨 Визуальные задачи (Окружение, Корабли NPC).
- ⚠️ **Приёмка:** Play Mode-проверки — за пользователем (`manual-playtest-only`, агент помечает NOT RUN); B2-персистентность hotspot отложена; терминальные доки NPC — следующий фокус.
- **Источники:** `docs/dev/RETRO_v0.1.85_to_v0.1.91_2026-09-28.md`.

---

**Известные проблемы (P0-P1):**
- [`docs/TRADE_SYSTEM_RAG.md`](TRADE_SYSTEM_RAG.md) — ⭐⭐ RAG документация (архитектура, потоки, формулы)
- [`docs/TRADE_DEBUG_GUIDE.md`](TRADE_DEBUG_GUIDE.md) — отладка (симптомы → решения)
- [`docs/gdd/GDD_22_Economy_Trading.md`](gdd/GDD_22_Economy_Trading.md) — GDD экономики (v3.0)
- [`docs/gdd/GDD_INDEX.md`](gdd/GDD_INDEX.md) — каталог всех GDD (включая GDD_25 Trade Routes, в работе)
- [`docs/QWEN-UI-AGENTIC-SUMMARY.md`](QWEN-UI-AGENTIC-SUMMARY.md) — ⭐ UI система: полный отчёт спринтов 1-3

**Известные проблемы (P0-P1):**
- 🔴 P0: PlayerPrefs → заменить на IPlayerDataRepository + БД (Сессия 10). **Частично сделано:**
  - **Inventory:** `JsonInventoryRepository` (T-X0, 2026-06-05) — atomic JSON save/load per-client в `Application.persistentDataPath`.
  - **Quests:** `JsonQuestStateRepository` (T-Q18, 2026-06-08) — atomic JSON, immediate save.
  - **Не покрывает:** Trade/Cargo/Contract state.
- 🔴 P0: FindAnyObjectByType → PlayerRegistry (Сессия 10) — частично решено кэшированием в PeakNavigationUI. **Полностью решён в NPC+Quests v2** (`QuestServer.Instance` singleton, `QuestClientState` RuntimeInitializeOnLoadMethod) **и в Inventory v2** (`InventoryClientState` singleton + `RuntimeInitializeOnLoadMethod`).
- 🔴 P0: ScriptableObject state → MarketConfig + MarketState (Сессия 10). **В NPC+Quests v2 — решён частично:** `QuestDatabase` SO (registry, не state) + `ItemRegistry` SO (id↔item mapping, не state).
- 🟡 P1: Валидация позиции в RPC (Сессия 10)
- 🟡 P1: Clamp quantity + rate limit (Сессия 10) — **В NPC+Quests v2 — решён:** QuestServer rate limit 30 ops/min/client.
- ✅ **R3-INV-DROP-001 (Drop visual):** исправлен — `PickupDeckRide` + `RefreshWorldBase()` (2026-07-02). Pickup'ы больше не прыгают при отлипании от палубы.
- 🟢 **MetaRequirement TODO (R2-META-REQ-001, Этап 2):** частично закрыто P1 рефакторингом (удалены 7 obsolete файлов, 0 reflection). Оставшиеся пункты: `_consumeOnUse` логика, `ProgressInfo` UI, disconnect-reconnect race fix (см. `docs/MetaRequirement/50_KNOWN_ISSUES.md`).
- ✅ **Contract cargo delivery (v0.1.20):** груз Receipt нельзя продавать или выгружать отдельно; сдача проходит через server-authoritative submit flow.

---

## Этап 3.5: Торговые фракции и Контент 🔜 ЗАПЛАНИРОВАН (Недели 14-16)
**Цель:** Расширить торговлю мануфактурами, подпольем и военными анклавами.

### Задачи:
1. **Мануфактуры (4 фракции):**
   - Аврора (двигатели), Титан (военные), Гермес (латекс), Прометей (МНП)
   - Репутация мануфактур → скидки, эксклюзивные контракты
   - Перекрёстное влияние с НП
2. **Свободные торговцы (чёрный рынок):**
   - Вступление через контрабанду (репутация +30)
   - Чёрные рынки на заброшенных платформах
   - Без налога, но риск обнаружения СОЛ
3. **Военные анклавы:**
   - Опасные маршруты, ×2-3 награда
   - Военные контракты: доставка оружия, сопровождение
4. **Торговые маршруты (карта):**
   - 6 основных маршрутов НП-конвоев
   - 4 независимых маршрута (чёрные рынки)
   - Статус маршрутов: открыт/заблокирован
5. **Глобальные события рынка:**
   - Дефицит мезия, бум антигравия, блокада, эпидемия, война гильдий
   - Визуальное оповещение игроков

### ✅ Фундамент фракций (реализован в NPC+Quests v2, 2026-06-08)
> Технический фундамент для Этапа 3.5 уже есть (M5, T-Q01, T-Q13). Контент и lore-связи — на этапе 3.5.
> - ✅ `ProjectC.Factions.FactionId` enum (12 lore значений: GuildOfThoughts, GuildOfCreation, GuildOfSecrets, ..., Pirates, Neutral)
> - ✅ `ReputationClientState` (singleton) — per-faction репутация игрока
> - ✅ `NpcAttitudeClientState` (singleton) — per-NPC отношение
> - ✅ `FactionDefinition` SO с cross-faction influence (MVP stub)
> - ✅ Dialog actions `AddReputation` / `AddNpcAttitude` (T-Q16) — NPC диалоги меняют репутацию
> - ⏳ **M5 в roadmap NPC+Quests:** сама Rep-таблица (12 guilds, tier thresholds, display messages) — на этапе 3.5
> - ⏳ Кросс-фракционные influence — MVP stub, полная реализация → v2
> - ⏳ Display HUD репутации в header (деферред с T-Q10)
> - ⏳ T-X2 (DEFERRED): `TradeItemDefinition.Faction` (8 manufacturer factions) vs `FactionId` (12 lore guilds) — разные концепции, нужен design discussion (см. `docs/NPC_quests/08_ROADMAP.md` §8.0 «DEFERRED»).

**Результат:** Живой мир торговли — НП vs мануфактуры, чёрный рынок, военные маршруты, динамические события.

---

## Этап 4: Контент и полировка (Недели 16-22) 🔄 В ПРОЦЕССЕ
**Цель:** Наполнить мир контентом, улучшить визуал и **интегрировать торговлю в Core Loop**.

### Задачи:
1. **Миссии и квесты:** ✅ подсистема реализована; ⚠️ авторский контент и runtime-приёмка продолжаются (см. `docs/NPC_quests/08_ROADMAP.md`)
   - ✅ **NPC + Quests v2 подсистема** (50+ тикетов, 19 milestones, ~8400 строк кода)
   - ✅ Серверная логика выполнения: `QuestServer` (NetworkBehaviour) + `QuestWorld` (POCO) + 9 RPC
   - ✅ Диалоги с NPC (ветвящиеся сюжеты): `DialogTree` SO + `DialogueNode`/`Edge`/`Condition`/`Action` + UI Toolkit `DialogWindow` (typewriter, F-skip, mouse-click skip)
   - ✅ **Mira end-to-end quest** (M11) — полный playthrough с pickup, dialog tree, reputation, attitude, credits
   - ✅ Multi-stage квесты (M13) — `onEnter`/`onComplete` actions, stage transitions
   - ✅ Проверка целей на сервере в `QuestWorld.TryTurnIn` через `AreAllRequiredComplete`; action/event handling (`EmitEvent`, `FailQuest`, `DiscoverQuest`) реализовано. Legacy `QuestTriggerService` удалён после аудита.
   - ✅ Persistence (M8) — `JsonQuestStateRepository`, immediate save на каждом state change.
   - ✅ Editor tooling: `QuestDatabaseWindow` (M16), `QuestNodeGraph` (M17), **Editable** (M18), **CSV Import/Export** (M19), **Unified Quest Graph v5** (T-QEDIT, 2026-07-31), **DialogTreeEditor v2** (T-DLG01, 2026-07-30), **QuestDefinitionEditor** (T-QUEDIT, 2026-07-30)
   - ✅ Quest toast notifications (M15): "📜 Accepted", "💚 +5", "💰 +200 CR", "✨ Найден квест"
   - ✅ Item ID single source of truth (M14): `ItemRegistry` SO + 32 items
   - ✅ **Торговые квесты:** ✅ **Quest ↔ Contract мост** — `ContractMetaBridge` (M7): NPC dialog actions `GiveItem`/`TakeItem` + `ContractServer` events (`ContractAcceptedEvent`/`ContractCompletedEvent`/`ContractFailedEvent`) → `QuestWorld.MarkContractAccepted/MarkContractCompleted`
   - ✅ **M19 CSV pipeline — финал** (T-Q19.1–T-Q19.3, 2026-06-13):
     - ✅ T-Q19.1 Авто-заполнение `questTurnIns` у NPC (последний stage + TalkToNpc → NPC)
     - ✅ T-Q19.2 Авто-link `defaultDialogTree` (DialogTree `{npcId}_default` → NPC)
     - ✅ T-Q19.3 `npcs.csv` — 9 колонок (services, attitudeLinks, attitudeMin/Max, greeting, voice, radius, showGreeting)
   - ✅ **DialogCsvImporter** — 15 колонок treeId/fromNodeId/fromText/fromSpeaker/edgeLabel/toNodeId/conditions/actions. Создаёт DialogTree + auto-link к NPC.
   - ✅ **NpcCsvImporter** — 9 колонок, batch-update существующих NPC.
   - ✅ **Текущие данные после 0.3.0:** `Quests/Data` — 3 294 ассета: 907 квестов (7 базовых + 900 в `NPCPool`), 1 134 `NpcDefinition`, 1 132 `DialogTree`, 100 торговых столов (80 торговцев + 20 кузнецов); прежняя статистика 106 NPC / 802 квеста / 6 CSV относилась к bulk-импорту.
   - ✅ Writer-документация: `docs/NPC_quests/M19_CSV_PIPELINE_v2.md` (26 KB, 7 разделов).
   - ⚠️ **Runtime-приёмка Q001:** статические проверки и локализация диалогов завершены, но ручной Play Mode RU → EN → RU, шесть NPC, успешные/провальные ветки и одноразовые награды ещё не закрыты. Источники: `docs/NPC_quests/Quests/001/001_ASH_UNDER_GLASS_DRAFT.md`, `docs/NPC_quests/Quests/001/001_DIALOGUE_LOCALIZATION_REPAIR_REPORT_03_ADDITIVE_TRANSLATIONS.md`.
   - ⏳ **Ежедневные испытания** — не начато (post-MVP).

2. **Визуальные улучшения:**
   - Финальные шейдеры для облаков и воды
   - Анимации персонажей и кораблей (Mixamo/Custom)
   - Пост-обработка: bloom, color grading, хроматическая аберрация
   - **Визуал торговли:** 3D модели грузов, NPC-торговцы, торговые посты
   - ✅ **Ветер для персонажа (реализация):**
     - Адаптация WindZone из кораблей для CharacterController
     - Визуальный эффект: развевание одежды, волос, плащей
     - Звук ветра в ушах при нахождении в зоне
     - Геймплейное влияние: снос на узких мостах, усиление прыжка по ветру
     - Тестовая сцена: персонаж проходит через 3 зоны ветра (Constant, Gust, Shear)

3. **Звук и музыка:**
   - Динамический саундтрек (меняется от ситуации)
   - 3D-звуки двигателей, ветра, шагов
   - Голосовой чат (интеграция Vivox/Discord SDK)

4. **⏳ P2P торговля между игроками:** (Этап 3.5 или 4)
   - UI обмена, серверная валидация, налог 5%

5. **⏳ Рефакторинг P0 проблем торговой системы:** (Сессия 10)
   - IPlayerDataRepository вместо PlayerPrefs
   - PlayerRegistry вместо FindAnyObjectByType
   - MarketConfig + MarketState разделение

**Результат:** Вертикальный срез игры с основным циклом геймплея, **работающая торговля «Дальнобойщики над облаками»**, подготовка к MMO.

**Обновление 0.3.0 (декабрь 2026) — что фактически закрыто по Этапу 4:**
- ✅ **Квесты/диалоги/NPC:** 907 квестов (900 NPC-пула: 500/300/100, 100 цепочек × 9, 300 предметных, 2 ветки провала), 1 132 диалога на 1 133 NPC, 80 именных торговцев + 20 кузнецов PRIMUM; Play Mode NOT RUN; 1 остаточный major + P1 minor.
- ✅ **Звук и музыка (T-SOUND01–18):** `ProjectMixer`+`AudioMixProfile`, F11-тюнер с пресетами/VU, шаги, эмбиент/город/ночь/порт, 120 реплик толпы, музыка меню/мира, дальний металл, голоса/звуки персонажа, высотные предупреждения, станции, ~555 клипов; Play Mode NOT RUN; голосовой чат (Vivox/Discord) — не начат.
- ✅ **Визуал/контент:** облака v4/3.5 (градиент, шторма, молнии), луна/созвездия, снег, глобальная вода SEA=450, 59 ферм HimalayaEast + 826 жителей, Steamworks-квартал (50 зданий, 2 069 домов StwFill), 4 варианта VeilFactory, 50 LifeSupport, ветряк v3, воздухо/водоочиститель, тарелка, кран, 10 башен связи, 100 пропсов, 76 брони, 53 оружия/гаджета, 49 модулей кораблей, 20 компаньонов; 202 иконки; Play Mode NOT RUN/визуальная приёмка частично за пользователем.
- ✅ **Крафт/экономика/торговля:** T-GT01 — 622 предмета, 3 354 рецепта, 7 GT-станций; T-ECON01–16 / T-CON01–02 — 72 точки контрактов, Free Traders, репутационные цены; T-MKT-PRICE01; ItemVariation T-VAR01; Play Mode NOT RUN; P2P-торговля и голосовой чат — не начаты.
- ✅ **Бой/навыки:** T-CB20 (серверные гейты, hit-moment, бродкаст каста), 50 социальных навыков, Stats-rev01; анимации боевых навыков — placeholder до Mixamo-вехи.
- ⚠️ **Ежедневные испытания, P2P-обмен, голосовой чат** — не начаты; рефакторинг P0 торговой системы закрыт частично (JSON-репозитории, реестры вместо `FindAnyObjectByType`).

---

## Этап 5: Масштабирование и оптимизация (Недели 22-28)
**Цель:** Подготовить инфраструктуру для большого онлайна.

### Задачи:
1. **Серверная масштабируемость:**
   - Шардинг мира (разделение на зоны/сервера)
   - Оркестрация через Kubernetes (автомасштабирование под нагрузкой)
   - Мониторинг: Prometheus + Grafana (метрики нагрузки, лаги)

2. **Оптимизация клиента:**
   - LOD-системы для кораблей и островов
   - Occlusion Culling для сложных сцен
    - Пулинг объектов (пули, эффекты, NPC)
    - ✅ **T-PERF02 (v0.1.91, 22–28.09.2026):** расследование по захвату 2026-09-25 — десинхрон поллов 22 зон + переиспользование буферов (зоны CPU −7%, GC −27%), тишина Storm/LocalDensity/SceneExecutor, счётчики причин AddNavMeshData и rebase-сбросов, диагноз налога авто-сдвигов и дрейфа load-bearing. Найдено 54 МБ / 30% мусора логов. Доки: `docs/world/optimization/25092026/` + ITERATIONS (301 строка). Следующие шаги: сужение маски `OverlapSphere r=1000` (Фаза 2), спайк старта хоста 1370 мс (Фаза 7).
   - ✅ **T-PERF26–70 (v0.3.0, 26.11–18.12.2026):** 43 коммита — фиксы регрессий после 0.2.10, сцена `WorldScene_0_0` 716 МБ → 26,8 МБ (бинарная сериализация, `PRIMUM_CITY_BAKED`), `FarmSupportCard` (опоры ферм 254k→2,6k вершин), HLOD 1000 м/`SignDistanceCuller`/`GameplayCameraProvider`, GTA-стриминг толпы (62 раскладки / 2 848 записей, кольца 60/180 м, пулы 96/256), `ZonePollHub` (72 MarketZone + 69 OuterCommZone), асинхронная загрузка аудио (`LoadAsync` 2 клипа/кадр, `LoadAudioData`), снятие спайков `CombatServer`/`DockingWorld`/FO-rebase, `SteadyProbeIntact` O(1). Итог по замерам: Editor avg 68,25 → ожидание 63–66 мс, билд −1,5…−3 мс/кадр; **Play Mode NOT RUN**; вход/выход Play (≈74–118 с) не сокращены; отложены ленивый `ItemRegistry`, диета `HimalayaEast_Generated`/StwFill, `EnterPlayModeOptions (Reload Scene)` (ProjectSettings — с одобрения), flat-бейк 8 469 префабов, `Physics.WriteColliderPoses` 499 мс, `ShipDeckNav` AddNavMeshData 51 мс, `MinePortalService.BuildWorld` 43 мс, `Canvas.SendWillRenderCanvases` 2,2 мс. Доки: `docs/dev/T-PERF57…70_*.md`, `docs/world/optimization/` (ITERATIONS застрял на T-PERF28).
   - ⚠️ **T-MPREV01 (13.12, только доки):** аудит «хост + 2+ клиента» — pure client не стартует, посадка чистого клиента мертва, FO только от хост-игрока, админ-RPC без привилегий, pickup/drop/chest — Everyone-RPC без атомарности/идемпотентности, admission движения `_ => true`, NT кораблей не ServerAuthority, сцены без серверной координации (`unloadDistance=10000` → thrashing; 8 сцен `X_4/X_5` выключены), транзакции экономики/экипировки нетранзакционны, модули/груз при late-join без снапшота. План P0–P3 есть, код не правился. Доки: `docs/dev/T-MPREV01_2PLUS_REVIEW/` (9).
   - ⚠️ **Тесты/CI:** собственных тестов нет (`Assets/_Project/Tests/` пуст, тестовых asmdef нет); фактически «тесты» — Edit-валидаторы и бенчи; CI — только деплой `docs/` на GitHub Pages; ручные проверки копятся в `docs/dev/global_needtotest/` (201 открытый `[ ]`, 0 закрытых; не пополнялся с 06.11.2026).

3. **Античит:**
   - Серверная валидация всех критичных действий
   - Обнаружение аномалий (скорость, урон, телепорты)
   - Репорты игроков + автоматические баны

**Результат:** Стабильная работа при 100+ одновременных игроках на шард.

---

## Этап 6: Закрытое бета-тестирование (Недели 25-28)
**Цель:** Выявить проблемы перед публичным релизом.

### Задачи:
1. **Сбор фидбека:**
   - Закрытая группа тестеров (50-100 человек)
   - Сбор метрик: время сессии, точки выхода, баги
   - Опросы по балансу и удобству управления

2. **Итерации по фидбеку:**
   - Хотфиксы критичных багов
   - Балансировка экономики и прокачки
   - Улучшение туториала и первого впечатления

3. **Подготовка к релизу:**
   - Локализация (минимум: EN, RU)
   - Страницы в магазинах (Steam, Epic)
   - Маркетинг: трейлер, скриншоты, пресс-кит

**Результат:** Готовый к раннему доступу продукт.

> **Статус на 0.3.0 (19.12.2026):** не начат — проект находится в стадии внутренней альфы/прототипа. Ближайшие предпосылки: верификация Play Mode всего контента 0.3.x, исправление MP-блокеров T-MPREV01, снятие релизного гейта шахты T-VOX10/11, сокращение времени входа/выхода Play, затем закрытая бета и подготовка магазинов.

---

## Этап 7: Ранний доступ и поддержка (Постоянно)
**Цель:** Постепенный рост аудитории и контента.

### Задачи:
1. **Релиз в Early Access:**
   - Публикация на платформах
   - Поддержка сообщества (Discord, форумы)
   - Регулярные патчи (раз в 2 недели)

2. **План контента:**
   - Новые острова, корабли, сюжетные линии
   - Сезонные события и ивенты
   - Расширение кооператива (рейды, гильдии)

3. **Монетизация (если нужна):**
   - Косметические предметы (скины, эффекты)
   - Боевой пропуск (без pay-to-win)
   - Донаты за поддержку развития

---

## Инструменты и зависимости:
- **Клиент:** Unity 6000.5.2f1, URP 17.5.0, Netcode for GameObjects 2.13.0, New Input System 1.19.0, Cinemachine 3.1.7, VFX Graph 17.5.0, ProBuilder 6.1.2, Unity Localization 1.5.12, UI Toolkit (uGUI/TMPro — остатки); Aura-фреймворк (Cloudy Navigator/PCMM); DOTween (анимации) — по историческим докам
- **Сервер:** .NET 8, WebSocket/Netty, PostgreSQL, Redis, Docker/K8s
- **DevOps:** GitHub Actions (CI/CD), Sentry (ошибки), Prometheus (мониторинг)
- **Ассеты:**
  - Blender (3D-модели) → FBX → Unity
  - Poly Haven / AmbientCG (CC0 текстуры)
  - Mixamo (персонажи + анимации)
  - game-icons.net (UI-иконки, CC BY 3.0)
  - Krita / Materialize (текстуры)
  - FMOD/Wwise (звук)
- **Кастомные шейдеры:** cloud shader (техническое имя `CloudGhibli`, URP Unlit + noise + rim glow), VolumetricClouds (URP volumetric raymarch, Cloud Ocean 3.0)
- **Система ветров (Сессия 3 + 2026-07-01):** ShipWindZone (бывш. WindZone, T-FIX01 2026-07-29 — конфликт со встроенным Unity WindZone), WindZoneData — объёмные триггеры с профилями (Constant, Gust, Shear)
  - ✅ Реализовано для кораблей (ShipController v2.2)
  - ✅ Реализовано для персонажа (2026-07-01) — `NetworkPlayer.ProcessMovement`, правила по состоянию
- **Art Bible:** [`docs/ART_BIBLE.md`](docs/ART_BIBLE.md)

### Критические риски и меры:
1. **Сложность сетевой синхронизации физики**
   → Начать с упрощенной модели, тестировать с первых недель.

2. **Читеры в экономике**
   → Вся критичная логика только на сервере, логирование действий.

3. **Высокие требования к инфраструктуре**
   → Использовать облачные решения (AWS GameLift, Azure PlayFab) для старта.

4. **Перегрузка контентом**
   → Фокус на минимально жизнеспособный продукт (MVP) для раннего доступа.

5. **Ограниченность арт-ресурсов (1 человек)**
   → Приоритет: корабли → облака → пики → остальное. Mixamo + CC0 текстуры.

6. **URP-совместимость шейдеров**
   → Все новые материалы — только URP Lit/Unlit. Standard → авто-конвертация.

---

## 📋 Game Design Documents (GDD)

Полная спецификация всех игровых систем разработана в формате GDD:

### Core — Фундаментальные документы
| Документ | Описание |
|----------|----------|
| [GDD_00: Game Overview](gdd/GDD_00_Overview.md) | Концепция, пиллары, USP, целевая аудитория |
| [GDD_01: Core Gameplay](gdd/GDD_01_Core_Gameplay.md) | Core Loop, управление, физика, режимы |
| [GDD_02: World & Environment](gdd/GDD_02_World_Environment.md) | Мир, 15 пиков, 4 города, Завеса, погода |

### Systems — Технические системы
| Документ | Описание |
|----------|---------|
| [GDD_10: Ship System](gdd/GDD_10_Ship_System.md) | 4 класса кораблей, физика, кооп-пилотирование. **✅ Ship Key MVP (R2-SHIP-KEY-001) + MetaRequirement v1 (R2-META-REQ-001) реализованы (2026-06-06), см. `docs/Ships/Key-subsystem/00_OVERVIEW.md` + `docs/MetaRequirement/00_OVERVIEW.md`. ✅ Docking Stations MVP (2026-06-20), см. `docs/Docking_stations/00_README.md`.** |
| [GDD_11: Inventory & Items](gdd/GDD_11_Inventory_Items.md) | 8 типов, круговое колесо, LootTable, сундуки. **✅ sub_inventory-tab (P-таб) + MetaRequirement extensions (HasAllItems/HasAnyItem/CountOf/GetMissingItems) реализованы, см. `docs/Character-menu/sub_inventory-tab/00_OVERVIEW.md` + `docs/MetaRequirement/30_RUNTIME_FLOW.md`.** |
| [GDD_12: Network & Multiplayer](gdd/GDD_12_Network_Multiplayer.md) | NGO, RPC, реконнект, Dedicated Server |
| [GDD_12.1: Scene-Based World Streaming](gdd/GDD_12_1_Scene_World_Streaming.md) | 24 сцены, 4×6 grid, boundary-based loading |
| [GDD_13: UI/UX System](gdd/GDD_13_UI_UX_System.md) | HUD, comic-book стиль, мягкие переходы и адаптивность. **✅ CharacterWindow v2 (5+ табов) реализован (2026-06-05), см. `docs/Character-menu/00_OVERVIEW.md`.** |
| [GDD_14: Visual & Art Pipeline](gdd/GDD_14_Visual_Art_Pipeline.md) | URP, cloud shaders, outline и постобработка |
| [GDD_15: Audio System](gdd/GDD_15_Audio_System.md) | AudioMixer, SFX, музыка, 3D звук |

### Content — Контентные системы
| Документ | Описание |
|----------|----------|
| [GDD_20: Progression & RPG](gdd/GDD_20_Progression_RPG.md) | XP, уровни 1-50, деревья навыков. ✅ T-P01..T-P18 (2026-06-17) |
| [GDD_21: Quest & Mission System](gdd/GDD_21_Quest_Mission_System.md) | 5 типов квестов, цепочки гильдий. **✅ Реализовано в NPC+Quests v2** (2026-06-07..09). |
| [GDD_22: Economy & Trading](gdd/GDD_22_Economy_Trading.md) | Кредиты, ресурсы, спрос/предложение |
| [GDD_23: Faction & Reputation](gdd/GDD_23_Faction_Reputation.md) | 5 Гильдий, подполье, СОЛ, репутация. **✅ Reputation+NpcAttitude подсистема реализована в NPC+Quests v2.** |
| [GDD_24: Narrative & World Lore](gdd/GDD_24_Narrative_World_Lore.md) | Хронология, глоссарий, сюжетные арки |

**Полный каталог:** [`docs/gdd/GDD_INDEX.md`](gdd/GDD_INDEX.md)

### Связь GDD с этапами разработки

| Этап | Связанные GDD |
|------|--------------|
| Этап 1 (Прототип ядра) | GDD_01, GDD_10, GDD_11 |
| **Этап 1.4 + 1.9 (корабли + meta-требования)** | GDD_10, GDD_11, `docs/Ships/Key-subsystem/`, `docs/MetaRequirement/` |
| Этап 2 (Сетевой фундамент) | GDD_12, GDD_12.1, GDD_13 |
| Этап 2.1 (Масштабный мир) | GDD_12.1, GDD_02 |
| Этап 2.5 (Визуальный прототип) | GDD_02, GDD_14, GDD_15 |
| Этап 3 (RPG + Базовая торговля) | GDD_20, GDD_22, GDD_25 |
| Этап 3.5 (Торговые фракции) | GDD_22, GDD_23, GDD_25 |
| Этап 4 (Контент и полировка) | GDD_21, GDD_23, GDD_24, GDD_25 |
| Этап 5+ (Масштабирование) | GDD_12 (Future Architecture) |

---

## 🎨 Визуальные задачи (Visual Tasks)

Полный перечень визуального контента, необходимого для минимальной версии игры. Каждая «штука» требует набора компонентов: 3D-модель, материал(ы), текстура(ы), VFX, анимация.

**Прогресс:** исторический чек-лист (оценка ~11% / 36 из 332 на v0.1.85) полностью не пересчитывался. На 0.3.0 фактически закрыты/расширены: 49 модулей кораблей с визуалами, 76 предметов брони, 53 префаба оружия/гаджетов, 20 low-poly архетипов пикапов, 50 зданий Steamworks, 50 LifeSupport, 4 варианта VeilFactory (39 в сцене), ветряк v3, воздухо/водоочиститель, накопитель, тарелка, кран, 10 башен связи, 100 городских пропсов, 39–40 LOD1 станций, 59 ферм HimalayaEast + 2 276 ассетов опор, 20 компаньонов, 20 капитанов, 202 UI-иконки (168+34), 236 новых материалов, облака v4/3.5, глобальная вода, снег, луна, созвездия, провода. Не сделаны: кастомизация корабля (цвет/геометрия/сборка), полные боевые анимации (Mixamo-веха), часть VFX/окружения; визуальная приёмка/GPU-замеры — за пользователем. Подробнее: `docs/dev/PROJECT_STATE_v0.3.0_2026-12-19.md` §5–6.

---

### 🚢 Корабли игрока (4 класса × 5 компонентов = 20)

#### Light Ship
- [ ] 3D-модель (FBX, 5-8k tri)
- [ ] Материалы (корпус, стекло, emissive)
- [ ] Текстуры (Albedo, Normal, Emissive, AO)
- [ ] VFX (антиграв-свечение двигателей)
- [ ] Анимация (ветровые лопасти)

#### Medium Ship
- [ ] 3D-модель (FBX, 8-12k tri)
- [ ] Материалы (корпус, окна, emissive)
- [ ] Текстуры (Albedo, Normal, Emissive, AO)
- [ ] VFX (антиграв-свечение)
- [ ] Анимация (ветровые лопасти)

#### Heavy Ship
- [ ] 3D-модель (FBX, 12-18k tri)
- [ ] Материалы (корпус, окна, emissive, детали)
- [ ] Текстуры (Albedo, Normal, Emissive, AO)
- [ ] VFX (антиграв-свечение, выхлоп)
- [ ] Анимация (ветровые лопасти)

#### Heavy-II Ship
- [x] 3D-модель (FBX, 15-20k tri) — NPC_Ship_HeavyII_03.prefab
- [ ] Материалы (корпус, окна, emissive)
- [ ] Текстуры (Albedo, Normal, Emissive, AO)
- [ ] VFX (антиграв-свечение, выхлоп)
- [ ] Анимация (ветровые лопасти)

---

### 🚢 Корабли NPC (4 фракции × 3 компонента = 12)

#### Trader Ship
- [ ] 3D-модель (FBX)
- [ ] Материалы
- [ ] Текстуры

#### Pirate Ship
- [ ] 3D-модель (FBX)
- [ ] Материалы
- [ ] Текстуры

#### Guard Ship
- [ ] 3D-модель (FBX)
- [ ] Материалы
- [ ] Текстуры

#### Cultist Ship
- [ ] 3D-модель (FBX)
- [ ] Материалы
- [ ] Текстуры
- [x] **Смоделено (сентябрь 2026, со слов автора):** корабль **«Гигант»** — самый большой в игре, плавучий город на 300+ человек (в проекте: `Assets/_Project/Prefabs/Ships/Гигант.prefab` + `NpcShipSchedule_Гигант` + ключ `Key_Гигант`; материалы/VFX/анимации — следующим шагом по чек-листу выше)

---

### 🏙 Города (5 городов, ~31 задача)

#### Primus
- [ ] 3D-модели зданий (5 типов: жилое, торговое, административное, док, храм)
- [ ] Материалы (кирпич, металл, стекло, дерево)
- [ ] Текстуры (Albedo, Normal)
- [ ] Платформы и мосты (модели + материалы)
- [ ] Визуальные детали (флаги, огни, трубы)

#### Tertius
- [ ] 3D-модели зданий (5 типов)
- [ ] Материалы
- [ ] Текстуры
- [ ] Платформы и мосты
- [ ] Визуальные детали

#### Quartus
- [ ] 3D-модели зданий (4 типа)
- [ ] Материалы
- [ ] Текстуры
- [ ] Платформа
- [ ] Визуальные детали

#### Kilimanjaro
- [ ] 3D-модели зданий (4 типа)
- [ ] Материалы
- [ ] Текстуры
- [ ] Платформа
- [ ] Визуальные детали

#### Secundus
- [ ] 3D-модели зданий (3 типа)
- [ ] Материалы
- [ ] Текстуры
- [ ] Док
- [ ] Визуальные детали

---

### 🌍 Окружение (8 задач)

- [x] Облака (3 слоя: Upper/Middle/Lower) — cloud shader (техническое имя CloudGhibli), генерация, движение
- [ ] Skybox (материал + шейдер, закатный градиент)
- [ ] Террасы и фермы (модели + материалы)
- [x] Фоновые пики (ProceduralNoiseGenerator, IslandMaterial)
- [x] Единый terrain WorldScene_0_0 — T-TERR-01, база ~600 м, пики по FBX до ~5000 м
- [x] Низинные руины — T-TERR-02, 60 hamlets / 496 GPU-instanced объектов
- [x] **Смоделено (сентябрь 2026, со слов автора):** фермерское поселение **0-0** (в WorldScene_0_0: `Market_zone_farm_0_0`, корень `Primum_farms`, `Средняя 0_0`), фермерское поселение **0-2** (в сцене: `Market_zone_Premium_farm_0_2`), **мегаферма-рефайнери** (именованный объект в сцене поиском не найден — имя корня уточнить при следующей правке сцены)
- [ ] Дальние платформы (модели + материалы)
- [ ] Завеса (VeilRaymarch.shader + VFX)

---

### 👤 Персонаж игрока (84 задачи)

#### Базовая модель
- [x] 3D-модель (Mixamo FBX) — есть character_URP.mat
- [ ] 4 базовые анимации (Idle, Walk, Run, Jump)
- [x] Материал (character_URP.mat)
- [ ] Текстуры персонажа (Albedo, Normal, Emissive)

#### Боевые анимации (21 тип)
- [ ] Melee: LightAttack01, LightAttack02, HeavyAttack, ComboFinisher
- [ ] Ranged: Shoot_Bow, Shoot_Crossbow, Shoot_Rifle, Reload
- [ ] Throw: Throw_Grenade, Throw_Knife
- [ ] Magic/Skills: Cast_01..Cast_04
- [ ] Defensive: Block, Dodge, Parry, Roll
- [ ] Stun, Death, GetUp

#### VFX навыков (21 скилл × cast + impact = 42)
- [x] VFX Impact_Melee — PF_VFX_Impact_Melee.prefab
- [x] VFX Impact_Explosion — PF_VFX_Impact_Explosion.prefab
- [x] VFX MuzzleFlash_Basic — PF_VFX_MuzzleFlash_Basic.prefab
- [x] VFX Projectile_Arrow — PF_VFX_Projectile_Arrow.prefab
- [ ] VFX Cast_Heal, Cast_Buff, Cast_Shield
- [ ] VFX Slash, Pierce, Crush
- [ ] VFX Fire, Ice, Lightning
- [ ] VFX Poison, Bleed, Vampire
- [ ] VFX Silence, Stun, Fear
- [ ] VFX Teleport, Invisibility, Slow
- [ ] VFX AOE: Explosion, Shockwave, HolyGround

#### Кастомизация (8 задач)
- [ ] 6 пресетов тела (Default, Athletic, Heavy, Slim, Elder, Young) — 3D-модели
- [ ] 2 причёски (Bald, Short) — 3D-модели
- [ ] Текстуры кожи (3 тона)
- [ ] Текстуры волос (3 цвета)
- [ ] UI preview для пресетов
- [ ] UI preview для причёсок
- [ ] Color picker UI
- [ ] Синхронизация кастомизации по сети (через NetworkPlayer)

#### Equipment Visual (8 слотов)
- [ ] Weapon — 3D-модели (меч, топор, булава, кинжал, лук, арбалет, ружьё)
- [ ] Shield — модель щита
- [ ] Helmet — модель шлема
- [ ] Chest — модель нагрудника
- [ ] Shoulders — модель наплечников
- [ ] Gloves — модель перчаток
- [ ] Boots — модель сапог
- [ ] Belt — модель пояса

---

### ⚔ Оружие и броня (24 задачи)

#### Melee (4 × 2 = 8)
- [ ] Sword: модель + материал
- [ ] Axe: модель + материал
- [ ] Mace: модель + материал
- [ ] Dagger: модель + материал

#### Ranged (4 × 2 = 8)
- [ ] Bow: модель + материал
- [ ] Crossbow: модель + материал
- [ ] Pneumatic Rifle: модель + материал
- [ ] Mesium Rifle: модель + материал

#### Throwables (2 × 3 = 6)
- [ ] Grenade Basic: модель + материал + VFX взрыва
- [ ] Grenade Antigrav: модель + материал + VFX взрыва

#### Armor Sets (5 сетов)
- [ ] Light armor set
- [ ] Medium armor set
- [ ] Heavy armor set
- [ ] Merchant armor set
- [ ] Cultist armor set

---

### 👾 Враги (4 фракции × 6 = 24)

#### Goblin
- [x] 3D-модель (Npc_Goblin.prefab)
- [x] Материал (Npc_Goblin)
- [x] Анимации placeholder (Idle, Walk, Run, Attack, Death)
- [ ] VFX спавна
- [ ] VFX смерти
- [ ] Оружие гоблина (модель)

#### Bandit
- [ ] 3D-модель
- [ ] Материал
- [ ] Анимации (Idle, Walk, Run, Attack, Death)
- [ ] VFX спавна
- [ ] VFX смерти
- [ ] Оружие бандита

#### Pirate
- [ ] 3D-модель
- [ ] Материал
- [ ] Анимации (Idle, Walk, Run, Attack, Death)
- [ ] VFX спавна
- [ ] VFX смерти
- [ ] Оружие пирата

#### Cultist
- [ ] 3D-модель
- [ ] Материал
- [ ] Анимации (Idle, Walk, Run, Attack, Death)
- [ ] VFX спавна
- [ ] VFX смерти
- [ ] Оружие культиста

---

### ✨ VFX и частицы (12 задач)

- [ ] Ship Light — антиграв-свечение (Particle System)
- [ ] Ship Medium — антиграв-свечение
- [ ] Ship Heavy — антиграв-свечение
- [ ] Ship Heavy-II — антиграв-свечение
- [x] Молнии Завесы (VeilRaymarch.shader + VeilRaymarchMesh.shader)
- [ ] Пыль при беге по платформе
- [ ] Дождь (Particle System)
- [ ] Посадка/взлёт корабля (облако пыли/пара)
- [ ] God rays — лучи сквозь облака (Fake или URP Volume)
- [ ] Ветер (трава, флаги) — Shader Graph
- [ ] Огоньки в городах (ночью)
- [ ] Пар/дым из труб зданий

---

### 🔮 Кастомные шейдеры (6 задач)

- [x] CloudGhibli.shader — облака (техническое имя; noise + rim glow + vertex displacement)
- [ ] URP Character shader — персонаж (Mixamo + skin)
- [ ] URP Ship shader — корабль (металл, свечение)
- [ ] Water/Ocean shader — вода/Завеса
- [ ] Building shader — здания (градиент, детали)
- [ ] Holographic shader — голографические элементы
- [ ] Terrain shader — террасы, фермы

---

### 🎛 Пост-процессинг и графические эффекты (10 задач)

- [x] Bloom (Threshold: 0.8, Intensity: 0.5)
- [ ] Tonemapping (Mode: ACE)
- [x] Vignette (Intensity: 0.2)
- [ ] Film Grain (Intensity: 0.05)
- [ ] Chromatic Aberration (Intensity: 0.03)
- [x] Color Grading (Temperature, Tint)
- [x] Fog (Exponential, цвет Завесы)
- [x] DistantFocus DF-001 — Bokeh/autofocus, auto-diaphragm, far-field и Volume-Gaussian path
- [x] Edge Detection — T-VFX01, пост-процесс с distance falloff
- [x] ESC Effects — фокус, edge и temperature toggles (T-ESC05)

---

### 🖼 UI иконки (~80 задач)

- [ ] Иконки ресурсов (34 товара: древесина, металл, мезий, еда и т.д.)
- [ ] Иконки навыков (27 скиллов)
- [ ] Иконки оружия (9 видов)
- [ ] Иконки брони (5 сетов)
- [ ] Иконки расходников (зелья, гранаты, патроны)
- [ ] Иконки квестов (5 типов)
- [ ] Иконки фракций (5 гильдий)
- [ ] UI спрайты: кнопки, панели, фоны
- [ ] UI спрайты: рамки предметов (по редкости)
- [ ] UI спрайты: портреты NPC (4 фракции)
- [ ] UI спрайты: миникарта, компас
- [ ] UI спрайты: загрузочные экраны (5 городов)

---

## Мини-игра CloudTrader ✅

В рамках прототипирования разработана standalone HTML-игра **CloudTrader** (v1.1.11) — `docs/Fun/index.html`. Полный цикл: торговля, корабли, контракты, контрабанда, пиратский комбат. Реализовано.

---

*Примечание: План ориентировочный. Длительность этапов может меняться в зависимости от размера команды, фидбека и технических сложностей. Рекомендуется использовать спринты по 2 недели с демонстрацией результатов.*
