# Iterations

## Итерация от 2026-12-09 (T-PERF40 — захват 12:27:53, район Steamworks)

Устойчивый кадр f120–420: игровой CPU p50/p95/p99 89,0/131,9/138,6 мс при рендере камер 7,8 мс и GPU p95 49,3 мс — кадр держат скрипты района. 7 234 `SteamworksMover.Update` и 4 138 одновременно играющих `AudioSource` домов давали 6,2 мс движимых частей, +5 мс перепросчёта габаритов рендереров/GRD и пики `Flush DSP connections` 152–161 мс; `CityShadowBudget` читал `Renderer.bounds` у 50+ тыс. рендереров (7,1 мс/кадр). Добавлены `SteamworksMotionDirector` (анимация только частей ближе 120 м, срезы дистанций) и `SteamworksAudioDirector` (петля и акценты только у домов рядом с игроком), `CityShadowBudget` кэширует центры габаритов, `HouseDiscovery` ищет маркеры без сортировки. Компиляция чистая (`Assembly-CSharp` пересобран), Play Mode и новый захват — за пользователем. Разбор: `docs/dev/T-PERF40_CAPTURE_122753.md`.

## 2026-12-07 (4) — T-UI21: тосты в языке Liquid Clouds

Легаси-тосты (знания, квесты, добыча, крафт, отказ доступа) переведены на общий конструктор `CloudToastView` в языке Cloudy Navigator: подложка `#0B1820`, волосяные рамки, латунная кромка, левый акцент 3 px, асимметричные радиусы 2/10/8/2, подпись капсом с разрядкой, значение справа, полоса прогресса и иконка в плашке 20×20. Акценты Ice/Brass/Good/Warn/Danger. Нижняя дорожка `CloudToastLane` ставит одновременные тосты друг над другом от `bottom = 96 px` с зазором 8 px вместо прежнего перекрытия на 48/72/80 px. Новые подписи — через `Loc.Get` с русским фолбэком; локализация, сцены и префабы не менялись, имена корней и скрытых `gathering-progress-bar`/`crafting-progress-bar` сохранены, diff и тайминги прежние. Compile: 0 errors; Play Mode — NOT RUN. Документация: `docs/dev/T-UI21_TOASTS.md`.

## 2026-12-07 (3) — T-CONST01: созвездия — ревью, рефакторинг и навык «Звёздочёт»

Старый `ConstellationController` был прототипом: в `BootstrapScene` лежали 12 сериализованных куполов и 108 `LineRenderer`, купол радиусом 900 000 уходил за `camera.farClipPlane`, звёзды были квадратами и горели днём (`forceFullVisibility = true`). Контроллер переписан: один меш звёзд (215 звёзд, 860 вершин), один меш линий (94 отрезка, 376 вершин), радиус = 0.85 × far clip, наклон оси 32°, horizon-фейд и мерцание в шейдере, температурный цвет, анимация прорисовки линий. Добавлен социальный навык `social_stargazer` («Звёздочёт», prerequisite — «Базовый разговор»): без него видны только звёзды, с ним проявляются линии и HUD `ConstellationStargazerOverlay` показывает имя созвездия, румб, азимут и высоту. Исправлены `starsVisible` у ночной/сумеречной/утренней фаз. Проверено в Editor: compile 0 errors, шейдеры supported, меши и индексы `linePairs` валидны, сцена без старых куполов. Play Mode — NOT RUN, проверяет пользователь. Документация: `docs/world/constellations/T-CONST01_CONSTELLATION_SYSTEM.md`.

## 2026-12-07 (2) — T-INV-ICON01/T-INV-STACK01 в LiquidClouds (`[`, Cloudy Navigator)

Уточнено: второй интерфейс — не `CharacterWindow` на `P`, а окно **Cloudy Navigator** по `Key.LeftBracket` (шапка «LIQUIDCLOUDS / СВЕДЕНИЯ»). В нём добавлены иконки предметов и стаки: `CnDataFeed` проецирует `Sprite icon`/`maxStack` для `CnBagItem` и `icon` для `CnCargoRow` (через `ProjectC.UI.Client.ItemIconResolver`, для груза — по имени); `CnBagPanel` показывает иконку в строке, поддерживает Shift+ЛКМ (половина) / Ctrl+ЛКМ (1 шт.) через `InventoryClientState.RequestSplit`, попап наведения получил иконку и строку «деление»; `CnDockView` — иконки плитки багажа/строки груза и те же жесты; `CnShipPanel` — иконки груза/модулей; `CnStationView` — иконка в слоте экипировки; `CnTip` — опциональная иконка в шапке карточки. USS-блок в `CN_Window.uss`, `scale-to-fit` для всех иконок. Документация: `docs/Character/Character-menu/sub_inventory-tab/91_LIQUIDCLOUDS_BAG_ICONS_STACKS.md`. Проверено в Editor CSS-пробником с реальным USS; Compile: 0 errors; Play Mode — NOT RUN.

## 2026-12-07 — T-INV-ICON01 + T-INV-STACK01: иконки предметов в меню `P` и реальные стаки

Иконки не показывались ни в одной под-вкладке CharacterWindow: `Resources.Load<StyleSheet>("UI/CharacterWindow")` возвращал inline-под-ассет UXML (8 правил) вместо `CharacterWindow.uss` (249 правил) — `.inventory-icon` оставался `0×0` (подтверждено EditorWindow-пробником `resolvedStyle.width=560/height=0`). Исправлено: загрузка USS по имени через `Resources.LoadAll` (`LoadCharacterWindowStyleSheet` в `CharacterWindow`, `LoadInventoryWheelStyleSheet` в `InventoryUI`), единый `ItemIconResolver` (ItemRegistry → InventoryWorld → InventoryServer → имя → иконка категории) и `-unity-background-scale-mode: scale-to-fit`; иконки добавлены в инвентарь (строка + detail-pane), одежду/модули, навыки, знания (фракции/навыки/рецепты), груз и модули корабля.

Стаки: `InventoryData` получил параллельные списки количеств (`*Qtys`), `AddItem(qty,maxStack)`, `RemoveQuantityAt`, `SplitStack`, `CountOfItem`, `ConsolidateStacks` (миграция старых сейвов); `InventoryWorld` доливает/списывает стеки, `CountOf` суммирует штуки, добавлен `TrySplit`; `InventoryServer.RequestSplitRpc`; `InventorySaveData.*Qtys`; `PickupItem`/`PickupItemNetworkState.Quantity` — дропнутый стек подбирается целиком. UI: одна строка = стек, `Shift+ЛКМ` — разделить пополам, `Ctrl+ЛКМ` — отделить 1 шт., кастомный hover-попап с иконкой/весом/подсказками; `×1` скрыт. Проверено в Editor (без Play Mode): математика стаков, цикл pickup→split→drop→pickup→remove, резолвер иконок, CSS-пробник. Документация: `docs/Character/Character-menu/sub_inventory-tab/90_ICONS_AND_STACKS.md`. Compile: 0 errors. Play Mode — NOT RUN, проверяет пользователь.

## 2026-12-02 — T-SHIP-FLIGHT01: курс, модульные наклоны и накат барж

Исправлены единицы yaw, состояние ввода пилотов между физическими тиками и разделение осей; физическая масса палубы и NPC NavTick сохранены. Руль задаётся прямым числом °/с, добавлено классовое сцепление против бокового сноса. Ускорение и накат видны в инспекторе. Расчёт четырёх классов и сценарий проверки: `docs/dev/T-SHIP-FLIGHT01_HELM.md`. Unity C# — 0 ошибок компиляции; Play Mode — NOT RUN.

## Итерация от 2026-12-02 (T-COMM-02 — модули-антенны дальности бортовой связи)

Добавлены 4 модуля-антенны (`MODULE_COMM_RANGE_T1..T4`, `ModuleType.Utility`, взаимно несовместимы) с множителями дальности ×2.5/×6/×15 и тиром 4 «вся сцена» (`ShipRadioScanner.FullSceneCommRange = SceneID.SCENE_SIZE × 1.5 ≈ 120 км`). `ShipRadioScanner.GetShipCommRange` теперь умножает базовый `NpcProximityZone.AwarenessRadius` на лучший установленный модуль и используется сканером, `QuestServer`-валидацией радиодиалога и Каналом I рации: `TryResolveDispatcherStation` держит диспетчера на связи вне `OuterCommZone`, разблокируя запрос посадки в радиусе антенны. HUD K5 и шапка рации показывают фактическую дальность (`FormatRange`), статус — «ДАЛЬНЯЯ СВЯЗЬ». Ассеты созданы и зарегистрированы в `ModuleShopDatabase` редакторным генератором `ProjectC/Ship/Radio/Generate Comm Range Modules`. Документация: `docs/T_Dispatcher_Comm/04_COMM_RANGE_MODULES.md`. Compile: 0 errors. Play Mode — NOT RUN, проверяет пользователь.

## Итерация от 2026-12-02 (T-ALT04 — камера высотных коридоров)

Добавлен `ShipAltitudeCameraFeedback` на `ThirdPersonCamera.prefab`, привязка из `NetworkPlayer.SpawnCamera` после `InitializeCamera`. Компонент с `DefaultExecutionOrder(1000)` добавляет кадровый offset поверх `SpringArmCamera` и снимает его в `Update` до следующего кадра пружины; target/distance/collision/lag не меняются. Предупреждения дают roll 0.15° и FOV-пульс 0.3–0.5°; нижняя опасность — 7–9 Гц, позиция 0.03–0.10 м, roll/pitch 0.3–1.5°, FOV +1…2°; верхняя — 10–14 Гц, 0.02–0.08 м, 0.5–2.0°, FOV −0.5…−1.5° с дрожью. Docked/frozen/без пилота/меню/не в корабле сбрасывают эффекты мгновенно; `bypassLower`/`bypassUpper` отключают соответствующую сторону. Severity берётся только из `ShipTelemetryState.altitudeSeverity`, без RPC. Настройки `ShipCameraShake` и `ReduceMotion` добавлены в Esc-меню. Сцены, Bootstrap MainCamera и Cinemachine не трогались. Compile: 0 errors. Play Mode / сеть / визуал: NOT RUN — проверяет пользователь.

## Итерация от 2026-12-02 (T-COMM-01 — Бортовая рация на T: Диспетчер городов + Радиосканер пилотов и связь с капитанами)

Переработан интерфейс корабельной радиосвязи по клавише `T` (`CommPanelWindow`, `CommPanel.uxml/uss`) и колонка K5 полётного HUD (`ShipHudController`). Рация открывается из кресла пилота в любой точке мира: Канал I сохраняет полный цикл работы с диспетчером порта (запрос пада, подтверждение, таймер окна посадки, отстыковка, а вне зоны порта — пеленг и дистанция до ближайшей станции), Канал II (`ShipRadioScanner`) сканирует NPC-корабли в радиусе корабельной комм-связи (`NpcProximityZone.AwarenessRadius`) и позволяет вызвать капитана судна (`ShipCrewManifest` / `DialogWindow`) через `QuestServer` (`IsPlayerWithinNpcOrRadioRange`). Создан полный каталог документации `docs/T_Dispatcher_Comm/`. Проверка: `check_compile_errors` — 0 errors; Play Mode — за пользователем.

## Итерация от 2026-12-02 (T-CLOUD52 — объёмные облака и след корабля)

Восстановлена текстура формы; обновлены освещение, half-res и история глубины, локализован кильватер. Существующие высоты и сцены не менялись кодом этапа. Ручной маршрут и границы проверки: `docs/dev/T-CLOUD52_CLOUD_RECONSTRUCTION.md`.

## Итерация от 2026-12-01 (T-ALT01 — коридоры высот)

Серверная оценка мировых высот, XZ-зоны с гистерезисом и fail-closed доступом, телеметрия HUD и восстановимые физические эффекты; глобальные границы 1200–4450 м и зона PRIMUM предварительные. Компиляция без ошибок, 27 проверок Edit Mode. Каталог Floating Origin устарел для обеих рабочих сцен; ребейк отложен до решения по несохранённым изменениям пользователя. Play Mode, сеть, NPC и баланс — NOT RUN. Ограничения и ручная приёмка: `docs/world/altitude_corridors/ITERATIONS.md`.

## Итерация от 2026-12-01 (T-PERF39 — захват 18:42:42)

За 1998 игровых кадров CPU p95/p99 44,33/49,40 мс, GPU p95 59,13 мс; длительной поздней просадки нет. Оптимизированы первый показ Cloudy Navigator, проекции игровых снапшотов и работа дока; снят повторный прямой запрос коллизий на синхронном fallback NPC. Городской металл всё ещё впервые читает файл при воспроизведении (12,33 мс в f132); импорт не менялся. Сцены, настройки физики и графики не затронуты. Компиляция чистая; проверены 7 разделов CN и 672 синтетических маршрута в Edit Mode. Play Mode и новый замер не запускались. Разбор и приёмка: `docs/dev/T-PERF39_CAPTURE_184242.md`.

## Итерация от 2026-12-01 (T-FO09W — единая высота мира)

Около `[Mira]` контрольная высота пивота `2481.035 м`, несмотря на отрицательный локальный Y под родителем. Приборы показывают метры мира; настройки коридоров не меняются при F8/F9; Veil, шторм и объёмные облака переводят границы для рендера, а шум привязан к исходному миру. Сцены, пороги, координаты карты XZ, транзакция сдвига и сейвы не переписаны. Компиляция чистая, 60 синтетических численных проверок пройдены. Скоуп и ручная приёмка: `docs/dev/T-FO09W_ALTITUDE_SCOPE.md`. Play Mode — NOT RUN.

## Итерация от 2026-12-01 (T-PERF38 — захват 10:47:19)

Длительная просадка из 10:04 не повторилась: игровой CPU в f60–1346 — p95/p99 51,70/83,48 мс, три кадра >100 мс. Самый большой фриз при входе — 2,58 с, из них 1,98 с нативной записи поз коллайдеров при первом ребейзе. Лидар выбирает курс только там, где он нужен; скрытая вкладка знаний не перестраивает списки на каждый снимок; переключение целей не дублирует работу с материалами и штатные логи отключены по умолчанию. Компиляция чистая, результаты 3072 полных сканов и 261 решения о входе совпали в синтетической проверке. Сцены, синхронизация физики и импорт звука не менялись. Play Mode и новый захват — за пользователем. Разбор и приёмка: `docs/dev/T-PERF38_CAPTURE_104719.md`.

## Итерация от 2026-12-01 (T-PERF37 — захват 10:04:24)

Поздний провал f660–899: медиана игрового CPU около 87 мс, пятишаговые кадры PhysX и рост стоимости шага; память записи профайлера превышает 2 ГиБ. Фризы продолжаются без F11, у аудио — отдельные пики первой загрузки. Сокращены работа F11, боевые info-логи и аллокации проверки маршрута; разнесены загрузки дальнего металла, ограничены одновременные потенциально холодные фоновые запуски. Компиляция без ошибок, Play Mode не запускался. Правила интеграции: `docs/world/sound/12_AUDIO_PERFORMANCE.md`. Разбор, ограничения и A/B: `docs/dev/T-PERF37_CAPTURE_100424.md`.

## Итерация от 2026-12-01 (T-PERF36 — захват 01:49:51)

После входа игровой CPU p95/p99 53,83/67,24 мс; обход ферм теперь до 1,61 мс на порцию вместо пика 216,98 мс. Убран повторный preflight при установке хоста, подготовка услуг первого диалога вынесена в следующий кадр, временные списки и штатные логи посадки сокращены. Главный оставшийся пик: первый ребейз 1,14 с, включая 1,07 с записи поз коллайдеров. Компиляция без ошибок, Play Mode и послепатчевый замер не запускались. Разбор и сценарий: `docs/dev/T-PERF36_CAPTURE_014951.md`.

## Итерация от 2026-12-01 (T-PERF35 — захват 01:27:07)

956 кадров после раннего старта: игровой CPU p95/p99 59,70/88,38 мс; худший игровой кадр 250,76 мс, из них 216,98 мс — поиск зданий для фермерского эмбиента. Поиск разнесён по кадрам, ускорен точный расчёт ветровых сплайнов, сокращены чтения `Scene.path` и штатный вывод восстановления флота. Нативный пик первого ребейза (1,51 с записи поз коллайдеров) и нагрузку графики правки не затрагивают. Компиляция и сравнение 768 запросов пройдены в Edit Mode; игровая приёмка за пользователем. Разбор и A/B: `docs/dev/T-PERF35_CAPTURE_012707.md`.

## Итерация от 2026-11-30 (T-PERF34 — захват 19:46:13)

1664 кадра прогулки: игровой CPU p99 52,31 мс, максимум 63,25 мс, кадров >100 мс нет. При входе кадр 1275 мс: 354 вызова консоли внутри StartHost заняли 416 мс. Изменены штатные логи регистраций, прогрев цифр урона, поиск групп света и повторный поиск ближайшей точки сплайна для неподвижных кораблей. Компиляция чистая; эффект изменений нужно измерить вручную. Разбор: `docs/dev/T-PERF34_CAPTURE_194613.md`.

## Итерация от 2026-11-30 (T-PERF33 — ошибки Advanced Text)

`GameplayAlphabet(Clone)` и `Liberation Sans` в парных сообщениях Console — один статический шрифт UI Toolkit. Атлас переведён в `Dynamic` с исходным TTF и сохранёнными 435 символами; бейкер больше не создаёт несовместимый ресурс. В Edit Mode движок принял основной шрифт и оба fallback, добавление глифа на копии не изменило исходную текстуру. Play Mode — **NOT RUN**. Ручной сценарий: `docs/dev/T-PERF33_PRIMUM_WALK.md`.

## Итерация от 2026-11-30 (T-PERF33 — бег, двери и разговоры в PRIMUM)

Захват 18:31:56: за 1998 игровых кадров три пика свыше 100 мс — сдвиг мира (1112 мс) и два разговора (140/114 мс). Повторная автоцентровка пешком теперь от 1024 м, сохранены первый сдвиг, полёт и F8/F9. Исправлены поиск двери по F, путь первого показа текста и услуг, лишние снимки/логи торговли и обновление скрытого инвентаря. Нативная синхронизация при обязательном ребейзе и GPU-пики остаются; свежего A/B нет. Компиляция и проверки данных прошли без Play Mode. Разбор и маршрут проверки: `docs/dev/T-PERF33_PRIMUM_WALK.md`.

## Итерация от 2026-11-30 (T-PERF32 — захват 17:57:57)

1369 кадров: после спавна игровой CPU p95/p99 39,46/47,12 мс; пик ребейза 1117,05 мс, в том числе 1022,31 мс записи поз коллайдеров. Убраны двойной рендер парковочной камеры при обычной игре, создание трёх URP-проходов на камеру, повторные аудиосканы и две дублирующие проверки мира при старте пилота. Сокращены аллокации FO/треков и разнесено создание бытовых эмиттеров. Синхронизацию физики не убирали, главный нативный фриз остаётся. Код игры отдельно компилируется; каталог 218/218, digest совпадает. Play Mode и послепатчевый замер — **NOT RUN**. Разбор, ограничения и протокол A/B: `docs/dev/T-PERF32_CAPTURE_175757.md`.

## Итерация от 2026-11-30 (T-PERF31 — пики после спавна)

Расчёт восстановленных маршрутов разбит по кадровому бюджету, экипаж спавнится по одному NPC за кадр, банки эмбиента грузятся небольшими порциями. Квестовый трекер рисует чекбоксы без fallback-шрифта; диалог подготавливает глифы без запроса OpenType. Меню, сцены, сетевой спавн игрока и настройки качества не менялись. Проверка `Assembly-CSharp` — 0 ошибок; обычная компиляция Unity заблокирована прежней ошибкой Autopilot. Play Mode, визуальная проверка и новый замер — **NOT RUN**. Подробности: `docs/dev/T-PERF31_GAMEPLAY_SPIKES.md`.

## Итерация от 2026-11-30 (T-PERF30 — диалог, трекер и restore флота)

Повторный захват подтвердил разнос аудио. Убраны пересборка дерева на каждой реплике и двойные снимки услуг NPC; трекер переиспользует строки и задаёт шрифт самим текстовым элементам. Загрузка флота пропускает преждевременный расчёт маршрута для дока/взлёта, проверка захвата цели не сканирует сцену. Меню, сцены и настройки физики не менялись. Кадры, маркеры и повторный сценарий — в `docs/dev/T-PERF30_GAMEPLAY_CAPTURE_FOLLOWUP.md`. Play Mode — **NOT RUN**.

## Итерация от 2026-11-30 (T-PERF29 — пики внутри игры)

Общий шрифт диалога и трекера без сбора OpenType, реестр объектов для взаимодействия, распределение аудиомаршрутизации и загрузки реплик по кадрам, оптимизация восстановления кораблей. Сцены, меню, настройки физики и рендера не менялись. Исходные кадры, ограничения и сценарий повторного захвата — в `docs/dev/T-PERF29_GAMEPLAY_HITCHES.md`. Play Mode — **NOT RUN**, за пользователем.

## Итерация от 2026-11-30 (T-LOAD03 — первый кадр загрузки и эмбиент)

Экран загрузки рисует полосу без динамического шрифта. `WorldAmbienceDirector` собирает звук после появления локального игрока по одному этапу `ProjectC.Startup.Audio.*` на кадр; банки дня и ночи разнесены. Сцены, FO и готовность управления не менялись.

Компиляция — без ошибок. Play Mode и Windows-билд агентом не запускались. Ручной сценарий и сравнение с исходным Windows Player: `docs/dev/T-LOAD03_STARTUP_OVERLAY_AMBIENCE.md`.

## Итерация от 2026-11-30 (T-LOAD02 — базовый замер старта)

**Изменения:** `Play From Bootstrap Only` переключает стартовую сцену для ручного Play Mode, не меняя открытые сцены в Edit Mode. Метки `ProjectC.Startup.*` разделяют работу меню, загрузки мира, хоста и каталога предметов. Порядок загрузки и сетевой спавн не менялись.

**Проверка:** компиляция — 0 ошибок. A/B-прогоны с чистым `BootstrapScene` и редакторским additive-миром описаны в `docs/dev/T-LOAD02_STARTUP_BASELINE.md`. Play Mode / Windows-билд — **NOT RUN**, за пользователем.

**Ручной A/B, 10:45–10:46:** оба захвата доходят до игрового кадра. До клика `PlayerLoop` p50 **3.84 мс** без мира против **21.74 мс** с открытым миром. В A после клика **8.16 с** неразмеченного `EditorLoop` и **3.66 с** интеграции сцены; B интеграцию пропускает. Оставляем чистый Bootstrap; контрольный замер перед изменением загрузки — холодный Windows Player. Подробности в разделе «Результат A/B» базового протокола.

**Холодный Windows Player, 16:23:** рабочее меню p95 **16.92 мс**, клик → снятие оверлея **7.18 с**. Кадры активации и старта хоста по **1.33–1.34 с**; сразу после спавна — до **736 мс**, в том числе **271 мс** сборки эмбиента. Старт процесса — отдельный замер обычного `.exe`; в Development-профиле f0 содержит **11.12 с** загрузки сборок. Приоритет — первый кадр оверлея и некритичная инициализация после спавна, без переноса меню и ослабления FO.

## Итерация от 2026-11-28 (T-JITTER-NPC — причина: дребезг Speed → Idle↔Walk)

**Замер (второй прогон, события, 8 торговцев в 8–11 м от игровой камеры):** `rootMax=0 мм`, `rotMax=0,00°` у всех стоящих, `anim×0`, `rend×0`, но **кость головы ходит 3,9–5,6 мм каждый кадр** — и одинаково у всех. Игрок и канонический `[Mira]` не дрожат, торговцев «трясёт чуть», толпу — сильнее. Название-плейт (на корне) стоит ровно.

**Причина:** `NpcAnimatorController` переключает Idle↔Walk по условию `Speed < 0.05`, а `Speed` в него пишется «сырой» скоростью агента:
- `NpcBrain.UpdateAnimator` — `_agent.velocity.magnitude` на каждом тике (10 Гц);
- `PrimumCrowdNpc.Tick` — `velocity / walkAnimReferenceSpeed` (порог ≈ 0.07 м/с).

У стоящего `NavMeshAgent` velocity — шум 0.0–0.1 м/с, он пересекает порог 10 раз в секунду, Animator беспрерывно кросс-фейдит Idle↔Walk. Корень и поворот при этом неподвижны, поэтому «трясётся» только поза. Толпа дрожит сильнее, потому что её порог ниже (нормализация на 1.4 м/с).

**Правка:** в оба драйвера добавлены мёртвая зона 0.12 м/с и экспоненциальное сглаживание (12 1/с). В толпе скорость берётся только в состоянии `Moving`, в `Idle` — ноль.

**Проверка:** компиляция 0 errors. Зонд дополнен счётчиками `speed×` (пересечения порога 0.05) и `state×` (смены состояния), в логе — события `STATE`. Runtime-прогон — **за пользователем**: ожидание `speed×=0..1`, `state×=0` у стоящих торговцев, поза головы в покое < 1 мм/кадр.

## Итерация от 2026-11-28 (T-JITTER-NPC — зонд: джиттер не в позиции NPC)

**Задача:** после T-FO09U (навмеш в кадре города) пользователь сообщил, что джиттер `PRIMUM_NPC_CROWD` и `NPC_PRIMUM_MERCHANTS` сохранился.

**Замер (Play Mode, 35 с, зонд `ProjectC.DebugTools.NpcMotionProbe`):** корень NPC **не двигается** — у неподвижных `idleMove=1` за 35 с, и это единственный кадр FO (`maxIdle=56 717 140 мм` = ровно сдвиг мира −39 936/−2 560/−40 192). Без него `meanIdle=0`. `visΔ=0.00 мм` — `Visual.localPosition` не меняется. Значит FO, навмеш и `NavMeshAgent` позицию не трясут.

**Что ещё видно в том же замере:**
- пики `headRel` 528–556 мм у пяти торговцев возникли в одном кадре FO и далее не росли; у второй партии поза менялась один раз на 6–65 мм (обычный переход анимации);
- у части толпы `headRel=0.00 мм` при ходьбе 1.0–1.4 м/с — скелет в эти моменты не считается (замороженный Animator);
- `maxMove` 70–113 мм/кадр при 1.19 м/с означает кадры по 60–95 мс; зонд насчитал ~33 fps;
- у неподвижных торговцев переключались рендереры (2–14 раз за 35 с) и не переключался агент — это не смерть/респавн.

**Вывод:** «джиттер» — не смещение объекта. Дальше меряется локальная поза кости (BONE), `Visual`, LOD-переключения и длительность кадров, только для NPC в 40 м от игровой камеры (`SpringArmCamera`), кадр FO пропускается. Play Mode — **NOT RUN** (за пользователем).

## Итерация от 2026-11-28 (T-JITTER-NPC — джиттер толпы и торговцев после перепека навмеша)

**Задача:** после T-FO09U (навмеш PRIMUM в кадре города) пользователь сообщил, что джиттер `PRIMUM_NPC_CROWD` и `NPC_PRIMUM_MERCHANTS` сохранился.

**Что установлено по логу `Logs/Editor.log`:** FO работает — `[T-FO06CY] Controlled rebase completed: translation=(-39936,-2560,-39936)`, мир у нуля (`[PRIMUM/Lights]` печатает локальную позицию камеры, `localFocus=(126,-79,171)`). Толпа спавнится 100/100, `PerfNavAudit` держит торговцев на меше (off-mesh только 6 неактивных Q001). Тогда было записано «джиттер не от координат» — **вывод оказался неверным**: 29.11 замером найдено, что тряску даёт большой (`~40 км`) предок в цепочке меша, а не world-позиция NPC (см. итерацию T-JITTER-NPC от 2026-11-29).

**Найденный дефект:** `NpcBrain.ApplyRebaseTranslation` делал `_agent.Warp(transform.position)` до того, как `NavMeshSurface` пере-добавит данные (`NavMesh.onPreUpdate`, следующий кадр). За сессию 90 нативных `Failed to create agent ... not close enough to the NavMesh`; агент оставался с досдвиговой внутренней позицией. Теперь тело на ребейзе паркуется (`_agent.enabled=false` + `_agentParkedOffMesh`), а возврат делает существующий `MaintainOffMeshAgentPark` — агент создаётся уже на сдвинутом меше под телом. Палуба/платформа/мёртвый исключены.

**Диагностика:** добавлен временный runtime-зонд `ProjectC.DebugTools.NpcMotionProbe` (`Scripts/Debug/`). В Play Mode сам замеряет 35 с у 5 NPC толпы, 5 торговцев и игрока: дельту корня, `NavMeshAgent` (onMesh/enabled/updatePosition/velocity), смещение кости головы относительно корня, `Visual.localPosition`, переключения агента/рендереров/аниматора, а также `WorldRoot_0_0` и FO-сдвиги. Строки `[NPCMOTION]` раз в 5 с — по ним видно, дрожит трансформ, поза или LOD. Play Mode — **NOT RUN** (за пользователем). После приёмки 29.11 зонд удалён.

## Итерация от 2026-11-28 (T-FO09U — навмеш PRIMUM в кадре города: джиттер NPC и торговцев)

**Задача:** `PRIMUM_NPC_CROWD` и `NPC_PRIMUM_MERCHANTS` дрожат тем сильнее, чем дальше от (0,0,0); FO-ребейз джиттер не убирает.

**Причина:** `NavMeshSurface` стоял на `WorldRoot_0_0` в (0,0,0) → вершины `NavMesh-WorldRoot_0_0.asset` лежат на 40 км, шаг float 3.9 мм. FO переносит инстанс данных, но не пересчитывает вершины, поэтому точность после сдвига не меняется. Замер: после FO-сдвига `SamplePosition` ошибается на 1.494 мм в среднем (max 2.602 мм).

**Правка:** поверхность перенесена на `WorldRoot_0_0/PrimumNavFrame` (local `(40000,2500,40000)`), `CollectObjects=All`, маска PRIMUM, voxel 0.3; ассет перепечён на прежний путь (GUID сохранён), компонент с корня снят. Локальные вершины стали −1139…+696 м (шаг float 0.122 мм).

**Проверка (edit-mode):** точность после FO-сдвига mean/max = **0.0000 мм**; 534/534 `HouseMarker` и 80/80 торговцев на меше; шов запад→восток по-прежнему `PathPartial`; покрытие сеткой 2 м совпало на 99.9 %; контрольная печь в кадре (0,0,0) на текущей сцене даёт ту же геометрию (23 639 трис / 990 016 м²), т.е. дрейф от старым ассетом — это правки сцены. FO-каталог пере-запечён (217 записей, digest `7eaf36e2…`). Play Mode — **NOT RUN, за пользователем**. [Детали](../../../docs/world/floatingorigin/09U_PRIMUM_NAV_CITY_FRAME.md).

## Итерация от 2026-11-28 (T-FO09S — долгий Apply авторебейка)

Поиск объектов для устаревших layout-хэшей заменён с повторного обхода всей сцены на разрешение `GlobalObjectId`. ID для хэша считываются пакетно, формат сохранён. В окне виден текущий этап. Синтаксис проверен; компиляция и замер в Unity не выполнены, редактор не отвечает. [Детали](../../../docs/dev/T-FO09S-rebake-performance.md).

## Итерация от 2026-11-28 (T-FO09S — новый родитель в пакете ребейка)

После выноса `NPC_PRIMUM_MERCHANTS` в корень сцены бейк блокировал перепривязку NPC к родителю, который ещё не был в каталоге. Новый корень и переносы теперь проходят одним пакетом; неполный выбор отклоняется до изменения сцен. Проверка в Edit Mode: 1 новый корень, 80 переносов, модель каталога из 217 записей компилируется. Применение и Play Mode — за пользователем. [Детали](../../../docs/dev/T-FO09S-new-parent-rebake.md).

## Итерация от 2026-11-28 (T-FO09S — физика паромов до подготовки FO)

`ParomRoute_01` и `ParomRoute_02` создают кабинку с `Rigidbody` в `Awake`. Бейк теперь учитывает явно объявленную стартовую физику, а FO проверяет настоящее тело. Восстановлены обе записи `ShipOrRigidbodyRoot`, обновлены layout-хэши и digest. Компиляция и сверка 216 записей чистые; сцены не сохранялись, Play Mode — NOT RUN. [Детали](../../../docs/dev/T-FO09S-runtime-rigidbody.md).

## Итерация от 2026-11-28 (T-FO09S — DDOL выключенного SceneDebugHUD)

Бейк ошибочно записывал активный `DEBUG_UI_MANAGER` как `PersistentBootstrapService`: его выключенный `SceneDebugHUD` не выполняет `Start()`. Бейк отличает прямые вызовы в `Start`/`OnEnable` от `Awake`. Исправлены ownership и digest без сохранения сцен. Компиляция и контрольный скан чистые, Play Mode — NOT RUN. Ручная проверка и детали: [T-FO09S](../../../docs/dev/T-FO09S-ddol-lifecycle.md).

## Итерация от 2026-11-23 (T-SHIPDECK-02 + T-SHIPDECK-01-fix — управление после F-выхода и достижимость палубы пробой)

**Задача:** 1) После F-выхода в полёте (двигатель ON) игрок на палубе, но WASD/F/E мертвы, камера мышью крутится. 2) Ретест персистенции: после рестарта игрок всё равно падает вместо посадки на палубу. Play Mode не запускать.

**Причина 1 (мёртвый ввод):** `SetParent(null)` в ветке выхода → `NetworkObject.OnTransformParentChanged` (NGO) → `GlobalMotionReplicator.OnNetworkObjectParentChanged` → `if (IsServer && _serverControl.IsActive) StopServer()`. Никто не реактивирует: `GlobalMotionWorld.ReactivateFromCurrentPose` имел **0 вызовов** репо-wide (только initial spawn и rebind передают `StartWorldStream`). `TryResolveRole` требует `control.IsActive` → `IsReadyForSimulation=false` → `CanSimulateInCurrentCoordinates=false` → гейт в `Update` (при `!_inShip`) режет WASD/F, а `FixedUpdate`/`ProcessMovement` — гравитацию: поэтому игрок не падал и висел в точке `GetExitPosition`.

**Правка 1:** `NetworkPlayer.ReactivateGlobalMotionAfterExit()` — вызов в ветке выхода после `_inShip = false`, когда `IsServer && UsesGlobalCoordinates`; `world.ReactivateFromCurrentPose(adapter, GlobalMotionAuthority.Owner, _ => true)`. Лямбда обязательна: `GlobalMotionReplicator.ActivateServer` отказывает при `publisher != ServerClientId && validator == null`, при этом `WrapRules` уже добавляет `actor.ValidateCandidate`. Логи `[NetworkPlayer] T-SHIPDECK-02: ...`.

**Причина 2 (падение после рестарта):** лог `ProfilerCaptures/console.txt` (23.11 21:18): `[T-FO-PERSIST03] PilotSpawnRestored` ставит игрока ровно в точку палубы из сейва (40200.72, 2509.62, 40154.98), но строки `[NetworkPlayer] T-FO09H: boarded restored ship` нет вовсе → в загруженном сейве `platformShipId=""`; корабли приезжают через 6 с (`RestoreCoroutine: waiting 6s` → `Restored 23/23 ships`), игрок уходит вниз → `_deathY` → `ForceDefaultRespawn` index=0. Проба не записала палубу: верх `BARGE_MAIN_DECK` = **+0.46** от корня `Ship_Light_root`, а игрок висел на **+3.48** (следствие причины 1: ступни в 2.12 м над палубой), старый луч от `pos+1` вниз 2.5 м останавливался на +1.98; плюс ложный фильтр `attachedRigidbody` (Rigidbody только на корне корабля).

**Правка 2:** `ShipController.TryResolveDeckShipId` — старт `pos + up*0.5`, радиус 0.35, вниз **6 м**, `QueryTriggerInteraction.Ignore`, требование `attachedRigidbody` снято (решает `GetComponentInParent<ShipController>()` + `IsSpawned`).

**Проверка:** `check_compile_errors` — 0 errors. Замер в edit mode (те же лучи, без Play Mode): центр капсулы корень+1.36 — оба варианта hit `BARGE_MAIN_DECK` (dist 1.05); корень+3.48 — старый **промах**, новый hit dist 3.17; корень+5.00 — старый промах, новый hit dist 4.69. Play Mode — **NOT RUN, за пользователем**. Ловушка прогона: текущий сейв (21:17) снова без `platformShipId` — нужен один тик сейва (5 с) с игроком, стоящим на палубе, затем рестарт. Ожидание: `[NetworkPlayer] T-FO09H: boarded restored ship 'WorldScene_0_0/Ship_Light_root'`.

## Итерация от 2026-11-23 (T-SHIPDECK-01 — игрок пешком на палубе корабля после рестарта)

**Задача:** Корабль висит в воздухе с двигателем ON, игрок вышел по F и стоит пешком на палубе → выход/рестарт игры → игрок загружается и падает в пустоту, вернуться на корабль нельзя. Ожидание: система возвращает игрока на палубу его корабля (как паром — T-PAROM-21, с учётом FO и порядка загрузки). Play Mode не запускать.

**Результат (аудит):** три звена. 1) `PlayerPositionServer.CollectPlayers` различал только `inShip` (пилот в кресле) и `platformRouteId` (кабинка парома); пеший на палубе — это `inShip=false`, `shipPersistentId=""`, `platformRouteId=""` (проба `ParomRoute.TryResolveRouteId` палубы кораблей не трогает по контракту). Факт из `ShipPositions.json` репро: `players:[{clientId:0, inShip:false, shipPersistentId:"", platformRouteId:""}]` при живом `Ship_Light_root` с `engine=true`. 2) Порядок загрузки: `GlobalMotionPilotSpawnSource` (T-FO-PERSIST03) ставит игрока на скорректированную точку сейва сразу при спавне, а `ShipPositionServer.RestoreCoroutine` ресторит корабли позже (`restoreDelaySec = 6` в BootstrapScene); мост `NetworkPlayer.WaitForShipAndBoard` (T-FO09H) ждёт `RestoreCompleted` и сажает на exit живого корабля, но вызывался только для `inShip=true` → за 6 с палубы нет, игрок падает, ловит `_deathY` и уходит на дефолтный респавн. 3) Спасения нет: `PlayerRespawnTracker.TryResolveShipRescuePosition` — `LastShip` после свежего процесса `null`, «ближайший owned» считается в 3D с радиусом 200 м, а корабль в воздухе далеко по Y.

**Правки:** `PlayerPositionSaveData.platformShipId` (T-SHIPDECK-01); `ShipController.TryResolveDeckShipId(feetPos, out id)` — server-side SphereCast вниз (зеркало паромной пробы, требует Rigidbody на хите) → `ShipPersistentId`; `PlayerPositionServer.CollectPlayers` пишет `platformShipId` при `!inShip`, `RestorePlayer` (legacy-путь) — ветка на палубу живого корабля (`GetExitPosition` + `BindRiddenPlatform`) перед fallback'ом на позицию; `ShipPositionServer.TryLoadPlayerShip` отдаёт корабль и для `inShip=false + platformShipId` → FO-путь переиспользует `WaitForShipAndBoard` (ждёт restore, телепорт на палубу, `rebase reconnect_board`).

**Проверка:** `check_compile_errors` — 0 errors. Play Mode — **NOT RUN, за пользователем**. Ловушка прогона: старый `ShipPositions.json` без `platformShipId` восстановит по-старому — нужен один тик сейва (5 с) в новой сборке, стоя на палубе, затем рестарт. Ожидание в логе: `[PlayerPositionServer] … restored to deck of ship …` / `[NetworkPlayer] T-FO09H: boarded restored ship …`.

## Итерация от 2026-11-22 (DayNight — тонирование окружения: `colorFilter` и изоляция Volume-профилей)

**Задача:** Убрать пересыщение цветовым тоном, из-за которого объекты теряют цвет материала, и объяснить, почему картинка со временем деградирует («сначала легкая вариативность, потом всё розовее»). Play Mode не запускать — визуальную оценку делает пользователь.

**Результат (аудит):** тонирование складывалось из трёх слоёв. 1) `ColorAdjustments.colorFilter` фазовых профилей — мультипликативный фильтр, который не подкрашивает, а гасит каналы: Day (0.9434, 0.7298, 0.3693), Twilight (0.5306, 0.3968, 0.9245), Night (0.1407, 0.1588, 0.9623) — ночью R/G падают до ~15%, лист (0.2, 0.5, 0.2) превращается в (0.028, 0.079, 0.19). 2) Температурный оверлей (priority 200 против 100 у фазовых): `temperatureEffectStrength = 0.75` при рекомендованных тултипом 0.2–0.4, а пороги `TemperatureFilterConfig` = 0/25 °C дают при 20 °C `tempFactor = 0.8` → вес 0.6, то есть том включён практически всегда и лерпит фазовый грейдинг на 60–75% в сторону своего. 3) `ApplyTemperatureFilter` безусловно перезаписывает `fogColor` и `ambientSkyColor` абсолютным `Lerp(cold, hot, tempFactor)` **после** `ApplyFogSmooth`/`ApplyAmbientLightingSmooth`, выбрасывая авторские значения фазы (при 20 °C туман ≈ (0.72, 0.58, 0.46), ambient ≈ (0.49, 0.42, 0.32)).

**Результат (главная причина дрейфа):** `Object.Instantiate(VolumeProfile)` не клонирует `VolumeComponent` — `components[i]` указывают на те же объекты, что и в ассете (`sameRef = True`), поэтому `WriteHueShift` и `ApplyPostProcessing` писали прямо в `ColorAdjustments`/`Bloom` исходных профилей и ближайший `AssetDatabase.SaveAssets` запекал это на диск. В git HEAD `hueShift: 0` у всех трёх, на диске было Day **−180** (упёрлось в кламп = полный разворот hue на 180°), Twilight −100.57, Night −29.37. В edit mode `ServerWeatherController.Instance == null` → `GetDaySeed() = 0`, поэтому `seededRand(0 + 0.13, (−5, 5))` всегда даёт **−4.196556**: шаг на каждый домен-релоад, 0 → −4.1966 → −8.393 → … → −180. Отсюда и «лёгкая вариативность → всё розовее».

**Правки:**
- `DayVolumeProfile.asset` / `TwilightVolumeProfile.asset` / `NightVolumeProfile.asset` — только `ColorAdjustments.colorFilter`: Day (1.00, 0.92, 0.78), Twilight (0.72, 0.62, 1.00), Night (0.50, 0.56, 1.00). `postExposure`/`saturation`/`contrast` не тронуты; настроение фазы остаётся за ними и за авторскими `sun/ambient/fog` из фазовых ассетов.
- `DayNightController.InitializeVolumeProfileInstances` больше не делает `Instantiate(profile)`: добавлен `CreateIsolatedProfileCopy` — `CreateInstance<VolumeProfile>()` (`hideFlags = DontSave`) + `Instantiate(sourceComponent)` на каждый компонент (сериализационный round-trip даёт новые `VolumeParameter`). Тем же фиксом перестал мутировать ассеты `ApplyPostProcessing` (`Bloom.intensity/threshold` при `useCustomBloom`).
- `hueShift` всех трёх профилей возвращён в авторский `0`.

**Проверка:** `check_compile_errors` — 0 errors. Изоляция подтверждена в редакторе без Play Mode: `same ColorAdjustments object? False`, `same parameter object? False`; запись `hueShift = −77` и `colorFilter` в копию не меняет ассет (`isDirty = False`); имитация домен-релоада (`InitializeVolumeProfileInstances` на контроллере из сцены) — копия получает `hueShift = −4.196556`, ассет остаётся `0`, `isDirty = False`. Play Mode — **NOT RUN, за пользователем**.

**Отложено:** шаги 2 и 3 (температурный оверлей: `temperatureEffectStrength` → 0.3, пороги 10/30, замешивание fog/ambient по весу тома вместо перезаписи) ждут визуальной оценки шага 1.

## Итерация от 2026-11-22 (T-PERF06, этап 7 — мусор на стороне Update; замер J)

**Задача:** По замеру `ProjectC_client_2026-11-22_14-22-32.data` (309 кадров, call stacks ON) + `console.txt` подтвердить этап 6 и снять мусор, который после него остался в Update. Play Mode не запускать.

**Результат:** Этап 6 подтверждён: `NpcShipWorld.FixedUpdate` 46.0 KB → **0 B**, весь `FixedUpdate` 4.8 KB (`ContractServer` 3.3 + `GlobalMotionWorld` 1.4). Устойчивый участок 41..304 (264 кадра): avg 31.6, медиана 19.2, p90 52.9 KB/кадр (в замере I медиана 77.6). Остаток: f150 (53.3 KB) — `AdditionalLightIntensityController.Update` **37.4 KB** (рескан `RefreshLights` каждые 2 с = `FindObjectsByType<Light>` 2 × 18.7 KB на ~2 230 источников); f200 (138.3 KB) — `ShipPositionServer.Update` **115.4 KB** (тик сейва раз в 5 с: `LogStringToConsole` 64.4 на три `Debug.Log`, `GC.Alloc` 48.5 на тело сейва + `JsonUtility.ToJson`, `GetComponentNullErrorMessage` 2.5) и `HouseDiscovery.Update` 8.4 (`FindObjectsByType<HouseMarker>` каждые 0.5 с). Пробы `[T-PERF06/4]` — 84 строки, все `primum_crowd_*`: один сдвиг мира паркует всю толпу, `enabled`/`onAfter` читаются после `ParkAgent`, поэтому у выключенного агента `isOnNavMesh` = false и ветка восстановления в `Tick` достижима.

**Правки:** `JsonShipPositionRepository.LogSaveOnce` + `VerboseLog` (сейв раз в 5 с логируется один раз за сессию) и снятая дублирующая строка в `SaveCurrentState`; `TryGetComponent` для `Rigidbody`/`NpcShipController`; `GetCachedParoms` (300 кадров) и `SceneNameCached` по `SceneHandle`; ALIC — рескан по смене состава сцен (`sceneCount` + `OnSceneLoaded`) и страховочный таймер не чаще 30 с; `HouseDiscovery` — кэш маркеров 300 кадров и `HashSet<string>` открытых домов; проба `[T-PERF06/4]` удалена.

**Методика:** суммы по узлам `HierarchyFrameDataView.GetItemColumnData(id, columnGcMemory)` верны, но привязка sample → callstack в загруженном профиле смешивает ветки кадра — в узле `ShipPositionServer.Update/GC.Alloc` первые samples приходят сразу из `GetByLocation`, `QueryNearby`, `ToUpperInvariant` и `SaveCurrentState:437`. Адрес принимается только при совпадении стека **и** арифметики по размеру узла.

**Проверка:** `check_compile_errors` — 0 errors. Play Mode — **NOT RUN, за пользователем**. Ожидание: 31.6 → **~10 KB/кадр и ниже** (остаются URP 5.0, IMGUI 2.2 в редакторе, `ContractServer` 3.3, `GlobalMotionWorld` 1.4, `NpcBrain` 1.4, JSON сейва раз в 5 с).

## Итерация от 2026-11-22 (T-PERF06, этап 6 — аллокации в `NavTick` по call stacks)

**Задача:** По замеру с Allocation Call Stacks (`ProjectC_client_2026-11-22_13-47-22.data`, 700 MB, 299 кадров) найти строки, которые дают 46.0 KB/кадр внутри `NpcShipWorld.FixedUpdate` → `NavTick`, и добить остаток null-`GetComponent`, который не закрыл этап 5. Play Mode не запускать.

**Методика (первый замер с callstacks):** `HierarchyFrameDataView.columnGcMemory` — **байты** (узел `47 088` = 45.98 KB; «узел против листьев» — ошибка формата, а не агрегации), сумма всех 1 132 `GC.Alloc` кадра = 80 779 B = 78.9 KB = ровно `rootGcKB`. `RawFrameDataView.ResolveMethodInfo` в загруженном профиле не резолвит ничего (0/300); имена даёт только `HierarchyFrameDataView.ResolveItemMergedSampleCallstack` у листьев `GC.Alloc` (callstacks пишутся только для аллокаций).

**Результат:** все 639 аллокаций `NavTick` дали ровно три строки: `NpcShipZoneRegistry.cs:97` — 350 алл. / 26.4 KB (`new List<NpcShipController>(16)` в каждом `QueryNearby` ← `FindClosestConflict` ← `NavTick:842`); `MarketConfigCollector.cs:20` — 229 / 16.9 KB (`id.Trim().ToUpperInvariant()` в каждом `GetByLocation` ← `ResolveCommZone:1620` ← `TickCruise:1190` ← `NavTick:877`); `NpcProximityZone.cs:285` — 60 / 2.7 KB (`foreach` по `IReadOnlyList` боксит энумератор). Остаток промахов `GetComponent` — 14 выз. / 9.39 KB: `GlobalMotionWorld.cs:205` (`GetComponent<NetworkObject>`) 9 + 1, `GlobalMotionReplicator.cs:353` (`GetComponent<NetworkTransform>` в `HasCompetingWriter`) 3 внутри `GlobalMotionPoseAdapter.LateUpdate`, `OuterCommZone.cs:219` 1. Правки: `QueryNearby` заполняет буфер вызывающей стороны, `GetByLocation` — прямой lookup без нормализации, индексный обход вместо `foreach`, три `TryGetComponent`.

**Консоль того же прогона:** 548 записей, `Warning` 87 (H: 122), `Error` 0; `Failed to create agent` 18 (H: 56), `PrimumCrowdNpc` — 0 (этап 4 подтверждён), строки пробы `[T-PERF06/4]` — 52 парковки.

**Проверка:** `check_compile_errors` — 0 errors. Play Mode — **NOT RUN, за пользователем**. Ожидание: 78.9 → ~2–3 KB/кадр (снято 26.4 + 16.9 + 2.7 + 6.86 + 2.06 + 0.70 KB). Не подтверждено прогоном: возврат в движение 52 запаркованных агентов толпы после F8 (проба пишет только парковку), поэтому проба пока остаётся.

## Итерация от 2026-11-22 (T-PERF06, этап 5 — null-GetComponent в кадре)

**Задача:** По замеру H снять остаток мусора, который профайлер показал только сейчас: `GetComponentNullErrorMessage` — 18 вызовов и 11.7 KB на геймплейный кадр (20% кадра). Поведение не менять, Play Mode не запускать.

**Результат:** Разложение по узлам: `AI.NpcBrain.Update` 8 × 0.63 KB — lazy-init `_socialBrain = GetComponent<NpcSocialBrain>()` внутри `Update`, у NPC без этого компонента повторяется каждый кадр; `GlobalMotionWorld.FixedUpdate → ApplyFixedPose` 6 × 0.67, `GlobalMotionPoseAdapter.LateUpdate` 3 × 0.67, `GlobalMotionWorld.Update` 1 × 0.67 — все три через `GlobalMotionPoseAdapter.CurrentNetworkAncestor()` (`GetComponentInParent<NetworkObject>`), куда ведёт и `ContextValid → HierarchyReady`. Правки: `NpcBrain` — `TryGetComponent(out _socialBrain)` в `Update` и в `ApplyRebaseTranslation` (семантика lazy-init сохранена, промах больше не строит строку); `GlobalMotionPoseAdapter` — `CurrentNetworkAncestor()` и проверка `Rigidbody` в `SupportedStructure()` идут по родителям циклом `TryGetComponent` (`FindComponentInParent<T>`) вместо `GetComponentInParent`. Кеша нет намеренно: иерархия читается свежей, поведение 1:1.

**Проверка:** `check_compile_errors` — 0 errors. Play Mode — **NOT RUN, за пользователем**. Ожидание: `GetComponentNullErrorMessage` 18 → 0 вызовов, −11.7 KB/кадр (f120: 59.1 → ~47.4 KB).

## Итерация от 2026-11-22 (T-PERF06, этап 4 — парковка толпы при rebase; замер H)

**Задача:** По замерам `console.txt` + `ProjectC_client_2026-11-22_12-52-39.data` объяснить оставшиеся нативные `Failed to create agent` и закрыть этап 4: 38 из 56 приходили из `PrimumCrowdNpc.cs:410` (`_agent.Warp(transform.position)` при rebase Floating Origin). Play Mode не запускать; сцену и `.gitignore` не трогать.

**Результат:** Проба этапа 4 дала 38 строк одной формы — `onBefore=True enabled=True sample4m=False onAfter=False`: агент приходил на rebase «на меше», но меша в 4 м под пост-ребейз позицией не было, и `Warp` в сырую позицию отцеплял его (отсюда нативное предупреждение). Координаты дают причину: `pos` = `home` минус один и тот же сдвиг (≈39 680 / 2 562 / 39 937) — тело стоит там, где надо, а навмеш переезжает вместе с `WorldRoot_0_0` не в тот же кадр. Правка в `PrimumCrowdNpc`: `TryRefreshAgentOnNavMesh()` (SamplePosition 4 м → `Warp` только на найденный меш, иначе `ParkAgent()` с `enabled = false` и флагом), `ReLandOnNavMesh` стал no-op на выключенном агенте, `Tick` при запаркованном агенте зовёт `TryRestoreParkedAgent()` (тело садится на меш до `enabled = true`, иначе остаётся запаркован). Радиус зонда `RebaseSampleRadius = 4f` — как у прежнего `ReLandOnNavMesh`.

**Замер H (до правки):** 237 кадров, консоль 582 записи (`Warning` 122, ошибок 0); `ShipDeckNav.cs:342` 304 → 0 (этап 1 подтверждён), `NavMeshSurface.cs:221` 16 → 0. GC в установившемся режиме — медиана 67.7 KB/кадр, p90 179.7; 4 кадра из 237 дают 46.9 MB из 72.0 MB сессии. Геймплейный f120 (59.1 KB): 26.9 KB — `NpcShipWorld.FixedUpdate` → `NavTick`, 11.7 KB — 18 промахов null-`GetComponent`, 4.9 KB — `ContractServer`, 3.3 KB — `NetworkPlayer.Update` (этап 3 подтверждён: было 18.9 KB/вызов). `ShipDeckNav.LateUpdate` — 0 KB на f100/f120/f152, т.е. вывод этапа 2 подтверждён.

**Проверка:** `check_compile_errors` — 0 errors. Play Mode — **NOT RUN, за пользователем**. Ожидание: 38 предупреждений `PrimumCrowdNpc.cs:410` → 0, `Failed to create agent` 56 → ~18 (16 нативных без `Location`, 1 `NpcBrain.cs:913`, 1 `ShipCrewSpawner.cs:154`), NPC толпы не остаются запаркованными после F8. Проба `[T-PERF06/4]` оставлена до этого прогона.

## Итерация от 2026-11-22 (T-PERF06, этап 3 — мусор в горячих путях)

**Задача:** После замера G снять найденные адреса мусора, которые не меняют поведение: `NetworkPlayer.Update` 5 000 KB за сессию (18.9 KB на вызов, 15 289 `GC.Alloc`) и неохраняемые payload-строки `GlobalMotionRuntimeEvidenceProbe` в кадрах и тиках. Остальные три этапа (агенты вне меша, проба PRIMUM, ленивая регистрация палуб) — следом, отдельными коммитами; Play Mode не запускать.

**Результат:** Реестр дверей вместо `FindObjectsByType`: `InteractableManager` держит `List<DoorController>` (ёмкость 4096), `DoorController.OnEnable/OnDisable` регистрирует и снимает дверь, `FindNearestDoor` обходит список без аллокаций, `DistanceToInteraction` меряет до ближайшей точки кэшированного коллайдера (было — 2 800 дверей = массив 21.94 KB на каждый тик подсказки; 227 из 265 вызовов доходили до строки при `INTERACTION_HINT_INTERVAL` 0.2 с и кадре ~200 ms = 4 980 KB из измеренных 5 000). Кэш коллайдера посадки: `PilotSeatController.SeatCollider` из `Awake` + `Dictionary<ShipController, ShipBoardingTarget>` с повтором резолва через 60 кадров вместо `GetComponentInChildren<T>(true)` (этот overload аллоцирует массив) по 20 кораблям на каждый тик; семантика радиуса посадки сохранена 1:1. Под `GlobalMotionRuntimeEvidenceProbe.IsActive` убраны оставшиеся периодические вызовы: `NetworkPlayer` (`Update.beforeProcessMovement`, `FixedUpdate.begin/end`, `CharacterController.Move.before/after`, `PlatformCarry`), `PlayerRespawnTracker.Update.begin`, `GlobalMotionReplicator.NetworkTick`, `GlobalMotionPoseAdapter.SyncTransforms.begin/end` (каждый кадр для актёров без `Rigidbody`). Событийные вызовы пробника (спавн, baseline, телепорт, rebase, respawn) намеренно не тронуты — это доказательная база FO.

**Проверка:** `check_compile_errors` — 0 errors. Play Mode и новый замер — **NOT RUN, за пользователем**: ожидается `NetworkPlayer.Update` 18.9 KB/вызов → ~0 и −5 000 KB из установившегося мусора сессии.

**Остаток по дверям:** `O(N)` обход 2 800 дверей по CPU не изменился — снят только массив; пространственная разбивка — отдельная задача. Разбор и план — `docs/world/optimization/22112026/04_T_PERF06_GARBAGE_CLEANUP.md`.

**Этап 1 (парковка мир-агента вне навмеша).** Механизм выбран владельцем: в `NpcBrain`, как T-PERF02 уже сделал с deck-прокси, сцену не правим. `MaintainOffMeshAgentPark()` вызывается первым в `Update()` (до серверных гейтов — предупреждение нативное и шумит на любом пире), внутри троттлинг 1 с: агент включён и `isOnNavMesh` — ничего; включён и вне меша → `enabled = false` и флаг «наш парк»; выключен не нами — не трогаем (смерть/контракт/сцена); запаркован нами и `NavMesh.SamplePosition(position, height * 2)` даёт меш в пределах 0.5 м по горизонтали → `enabled = true`, а если агент не сел на меш — сразу обратно в парк. Палуба (`_deckNavActive`) и `BrainState.Dead` исключены. По контрактам FO: `HasPreparedNavigation()` уже требовал `isOnNavMesh`, т.е. вердикт потока для off-mesh NPC не меняется; меняется `CanApplyGlobalBaseline` (`_agent == null || !_agent.enabled` → `true`) — для запаркованного неподвижного NPC это безопасное направление, и именно эта строка когда-то была причиной отклонения варианта A. compile — 0 errors; Play Mode — **NOT RUN, за пользователем**. Ожидание: 304 предупреждения `ShipDeckNav.cs:342` → ~0; смотреть ещё, что легитимные NPC не остались запаркованными.

**Этап 4 (временная проба PRIMUM).** 53 предупреждения G идут с `Location PrimumCrowdNpc.cs:401` — это `_agent.Warp(transform.position)` в ветке «был на меше»; по профайлеру причину не взять. В `PrimumCrowdNpc.ApplyWorldRebase` до ветвления снимается `_agent.isOnNavMesh` и `NavMesh.SamplePosition(transform.position, 4f)`, после — `onAfter`/`state`/позиции; пишутся только аномалии (пришли вне меша или меша нет в 4 м), всё под `#if UNITY_EDITOR`, порядок веток и `return` не меняются. Нужен один прогон: Console → Clear → Play → F8 → 5–10 с → строки `[T-PERF06/4]`. После замера проба удаляется. compile — 0 errors; Play Mode — **NOT RUN**.

**Этап 2 (ленивая регистрация палуб) — закрыт как «решение требуется», кода нет.** Поправка к первому прочтению G: 42.0 KB/кадр у `ShipDeckNav.LateUpdate` — не дрейф; 19 вызовов `NotifyNavMeshAdded` — очередь первичной регистрации 20 кораблей при `MAX_REGISTRATIONS_PER_FRAME = 1` (один на f17, девятнадцать подряд на f78..f96), т.е. 9 750 KB — разовая цена входа в мир (≈513 KB на регистрацию, Editor-маршаллинг), а не протечка. Ленивая регистрация невозможна без правки FO-контракта: манифест rebase требует `IsRegistered && IsNavMeshInstanceValid && IsReady` от каждой палубы сцены (`GlobalMotionRebaseSceneRuntimeManifestSource.cs:126` → `ship_deck_nav_not_ready:<name>`; то же у `ShipDeckNav.TryCapture*` :174/:197, `GlobalMotionShipDeckCombinedTransactionHost` :216, lifecycle :83). Варианты для решения: (а) оставить как есть; (б) правка контракта + прогон rebase; (в) сначала не-Editor замер цены одной регистрации.

**Файлы:** `Assets/_Project/Scripts/AI/NpcBrain.cs`, `Assets/_Project/Scripts/World/Npc/Primum/PrimumCrowdNpc.cs`, `Assets/_Project/Scripts/Core/InteractableManager.cs`, `Assets/_Project/Scripts/Ship/DoorController.cs`, `Assets/_Project/Scripts/Ship/PilotSeatController.cs`, `Assets/_Project/Scripts/Player/NetworkPlayer.cs`, `Assets/_Project/Scripts/Player/PlayerRespawnTracker.cs`, `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionReplicator.cs`, `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionPoseAdapter.cs`, `docs/world/optimization/22112026/04_T_PERF06_GARBAGE_CLEANUP.md`, `docs/world/optimization/22112026/ITERATIONS.md`, `Assets/_Project/Docs/ITERATIONS.md`.

## Итерация от 2026-11-22 (T-PERF05 — null-GetComponent в FO-слое, разбор консоли)

**Задача:** После T-PERF04 (GC сессии 131 → 98.6 MB) снять остаток null-сообщений и разобрать сохранённую консоль, чтобы убрать самые шумные логи.

**Результат:** `GlobalMotionPoseAdapter`: `_transport`, `_body`/`_controller`/`_agent` (в `Bind` и `SupportedStructure`) и `HasCompetingWriter` переведены на `TryGetComponent` — это крупнейший остаток null-сообщений (~7.7 MB за сессию = 8% всего GC: `GlobalMotionWorld.FixedUpdate` 5 888 KB / 8 932 вызова, `GlobalMotionWorld.Update` 1 208 / 1 832, `NetworkTickSystem.Tick` 946 / 1 412). Консоль: 671 из 1 391 записи (48%) — нативное предупреждение `Failed to create agent because it is not close enough to the NavMesh`; стека нет, `Debug.unityLogger` на него не влияет, глушится только устранением причины. Шум стартовый: 815 из 1 076 log-вызовов приходятся на кадры 1..99 (пик f27 = 119, f28 = 325 — там `ShipCrewSpawner.SpawnWhenReady()` ×20), после кадра 100 — 0.68 вызова на кадр. Наши логи — 5–6 info-строк на корабль при спавне (23× `[MeziyModuleActivator]`, 23× `[KeyRodInstanceWorld] AutoSave`, 23× `[JsonKeyRodInstanceRepository]`, 14× `[PilotSeatController]`, ~20× `[EngineThrusterVisual]`, 7× автосейвы).

**Проверка:** `check_compile_errors` — 0 errors. Play Mode / новый захват — NOT RUN, за пользователем.

**Не сделано:** 671 нативное предупреждение — варианты (A) гасить `_agent.enabled` в `NpcBrain.BeginRide` (меняет инвариант `CanApplyGlobalBaseline`, FO-контракт), (B) снять `m_Enabled` у `NavMeshAgent` в префабах капитанов; (C) разовая рантайм-диагностика — сделана отдельным коммитом, см. ниже. Наши info-логи — предложен флаг `ProjectLog.Verbose`. Разбор — `docs/world/optimization/22112026/03_FO_NULL_COMPONENT_AND_CONSOLE.md`.

**Диагностика C:** `Assets/_Project/Scripts/Debug/NavMeshAgentAudit.cs` — разовый счётчик живых `NavMeshAgent`: два снимка (8 с и 20 с после старта), на каждый одна запись `[PerfNavAudit]` с всего/включённых/на навмеше/**вне навмеша**, разбивкой вне-навмеша по именам (префабам), признаком «в иерархии корабля», результатом `NavMesh.SamplePosition` в радиусе 60 м и до 5 координат. Нужна потому, что 671 сообщение нативное и без стека — профайлер его не видит. Прогон за пользователем: Console → Clear → Play → 25 с → две строки в консоли; по ним решается вариант B. Попутно уточнено по разбору префабов: капитанов **20**, не 23 (23 — число кораблей в мире), и все они — варианты одного базового `[Mira] - DON`T DELETE DEFOULT.prefab`, который используется ещё сценовыми квесторами (`[Onboarding alfa]`, `Q001_NPC_Lyra__Lyra`) и `Gorgona_Pilot` — им агент нужен, поэтому B = override `m_Enabled: 0` в файлах вариантов, а не правка базового префаба. compile — 0 errors; Play Mode для C — NOT RUN.

**Аудит C выполнен пользователем — гипотеза подтверждена.** t=8 c: `agents=25`, `OFF-MESH=16`, все `onShip=0` (капитанов ещё нет). t=20 c: `agents=113`, `OFF-MESH=30` — `onShip=14` и `world=16`; в разбивке по именам `bereg_Captain(Clone)`, `citadel_Captain(Clone)`, `gigant_Captain(Clone)` и ещё 11 — т.е. 14 капитанов на палубах; `updatePositionOff=20` при `driving=16` — у них `updatePosition=false` (`NpcBrain.BeginRide`), а `enabled` остаётся `true`. 16 мировых NPC вне навмеша — это `Npc_peacfull_market_zone` ×8, квесторы `Q001_NPC_*` ×6, `[Mira]`, `[Onboarding alfa]` (плейсмент до готовности меша, отдельная тема).

**Вариант B применён:** в 20 файлах `Assets/_Project/Prefabs/NPC/Ships/Captains/*.prefab` добавлен override `m_Enabled: 0` на `NavMeshAgent` базового префаба (fileID `6435950676967608688`); базовый `[Mira] - DON`T DELETE DEFOULT.prefab` не тронут — его агент нужен сценовым квесторам (`Q001_NPC_*`, `[Mira]`, `[Onboarding alfa]`) и `Gorgona_Pilot`. Diff — +4 строки × 20 файлов; проверка `AssetDatabase`: `NavMeshAgent.enabled == false` у 20 из 20, у базового — `true`. Безопасность проверена по коду и ассетам: 0 ссылок на guid капитанов в `*.unity`/`*.prefab` (в сцене их нет, только `ShipCrewSpawner`); `AddComponent<GlobalMotionPoseAdapter>` в проекте отсутствует, FO-компонентов в базовом префабе нет ⇒ капитаны не участники FO и `CanApplyGlobalBaseline` для них не спрашивается; все навигационные вызовы `_agent` в `NpcBrain` стоят под `_agent.isOnNavMesh`; палубная навигация — через `_proxyAgent`. Play Mode — NOT RUN, за пользователем.

**Замер E** (`ProjectC_client_2026-11-22_11-49-36.data`, 351 кадр, после T-PERF05 и до B): правка адаптера подтверждена — `GetComponentNullErrorMessage` 31.25 → **10.7 KB/кадр** (−66%), 23 047 → 5 723 вызова (−75%); GC сессии 98 622 → **77 730 KB** (−21%), медиана кадра 99.3 → **67.9 KB**; в установившемся режиме (f41+) 134.9 KB/кадр, в boot (f1..40) — 898. Среднее на кадр выросло (202.9 → 222.1) из-за доли boot-кадров: сессия короче на 136 кадров. Главный источник мусора — `LogStringToConsole` 28.2 MB (36%), из них 17.8 MB — 20 вызовов `NavMeshManager.NotifyNavMeshAdded` по ~878 KB (нативная цена `AddNavMeshData` в Editor). CPU: `PlayerLoop` медиана 68.3 → 64.8 ms, `SendTriggerEvents` 20.2 → 17.75 ms медиана (среднее 35.4, p90 55.9) — по-прежнему #1 и упирается в объём триггеров, т.е. в данные префаба.

**Замер F** (`ProjectC_client_2026-11-22_11-57-08.data`, 391 кадр, после B): B подтверждён по трём осям — консоль `Failed to create agent` **671 → 438** (−35%), записей 1 391 → 1 063; нативная цена одной регистрации палубы (`NotifyNavMeshAdded`) 891 → **515 KB/вызов** (−42%); GC сессии 77 730 → **64 870 KB** (−17%, медиана кадра 67.9 → 61.0 KB, установившийся режим 134.9 → 97.1 KB/кадр); `PlayerLoop` медиана 64.8 → **56.6 ms**; `GetComponentNullErrorMessage` 10.7 → 9.2 KB/кадр. CPU #1 — по-прежнему `SendTriggerEvents` (медиана 15.98 ms), т.е. объём триггеров, данные префаба.

**Остаток 438 разобран по `Location`** (в буфере после B он у нативных предупреждений появился, в отличие от буфера D): `PrimumCrowdNpc.cs:401` — **100 записей одним непрерывным блоком** (один проход `ApplyWorldRebase` по 100 NPC, тир 100), `NavMeshSurface.cs:221` — 16 (пере-регистрация мирового навмеша), `ShipDeckNav.cs:342` — **304** (20 регистраций палуб × ~15 off-mesh агентов), остальные 18 — нативные кадры и спавн экипажа. По причинам: 320 (73%) — 16 мировых NPC вне мирового навмеша (расстановка/бейк в сцене, правит пользователь), 100 (23%) — `PrimumCrowdNpc.ApplyWorldRebase → Warp` (наш код: `NavMeshSurface.UpdateDataIfTransformChanged` делает `RemoveData()+AddData()`, отвязывая агентов, и слепой `Warp(transform.position)` заново создаёт их вне меша; правку поведения без прогона не делал), 18 (4%) — не наш путь. Поправка: подпись аудита C `enabled by name` считала все живые компоненты (включая выключенные) — переименована в `all agents by name`.

**Вариант G — `ProjectLog.Verbose`:** причина шума одна — 5–6 info-строк на корабль при спавне, повторённые 23 раза (557 из 1 063 записей консоли, остаток `LogStringToConsole` после нативной цены палуб — 10 952 KB = 17% GC сессии). Новый `Assets/_Project/Scripts/Core/ProjectLog.cs`: мастер-флаг `Verbose` (по умолчанию `false`, сброс в `SubsystemRegistration`) + `Info(string)`; в горячих местах — guard без интерполяции. Под флаг ушли 7 мест / 159 записей: `[ShipController] Some meziy modules NOT found!`, `[JsonKeyRodInstanceRepository] Saved …`, `[MeziyModuleActivator] Initialized …` и `Registered passive …`, `[KeyRodInstanceWorld] AutoSave …`, `[CombatServer] RecoverExistingEntities …`, `[ShipFuelSystem] Initialized …`, `[PilotSeatController] … IsTrigger=true`. `Debug.LogWarning`/`LogError` не глушатся — `[ShipCargoVisual] _boxPrefabs array is empty` и `[EngineThrusterVisual]` плечо pivot→visuals остаются (реальные недоработки данных). Остальные 398 info-записей — разовые диагностики, оставлены. compile — 0 errors; Play Mode — NOT RUN.

**Замер G** (`ProjectC_client_2026-11-22_12-13-57.data` + `console.txt`, 283 кадра, после G): все 7 погашенных видов — **0 вхождений** в 878 записях консоли (F: 1 063, −18%), `Log` 421 (F: 557), `Warning` 457 (F: 506), `Error` 0; остаток — 391 нативное `Failed to create agent` (86% предупреждений), 34 `[EngineThrusterVisual]`, 23 `[ShipCargoVisual]` (недоработки данных префабов). Профайлер: GC сессии 87 549 KB (F: 64 870, +35%), но это boot — 54 053 KB за первые 41 кадр = **62% сессии**; установившийся режим (f41+, 242 кадра) 138.4 KB/кадр при **медиане 62.1** (F: 97.1 / 61.0), `PlayerLoop` медиана 60.4 ms (F: 56.6), т.е. в рабочем режиме G не изменил ничего. Ожидание «−2.2 MB» не подтвердилось: `LogStringToConsole` 21 247 → **20 191 KB (−5%)**, потому что цена вызова в профайлере агрегируется по кадрам (795 → 745 вызовов при 159 снятых строках; фактическая цена снятой записи ≈ 6.6 KB). Новые адреса мусора в установившемся режиме: `ShipDeckNav.LateUpdate` **42.0 KB/кадр** — целиком `NavMeshManager.NotifyNavMeshAdded` 9 750 KB / **19 вызовов = 513 KB на вызов** (палуба перерегистрирует навмеш раз в ~13 кадров; та же операция даёт 304 из 438 предупреждений в F по `Location`); `NetworkPlayer.Update` **18.1 KB/кадр** = `FindObjectsByType<DoorController>` (2 800 дверей, массив 21.94 KB) в `HasNearbyDoorForInteraction`, а троттлинг 5 Гц (`INTERACTION_HINT_INTERVAL = 0.2f`) при кадре ~200 ms пропускает каждый кадр (227 × 21.94 ≈ 4 980 KB из измеренных 5 000); UI Toolkit (`PCMM_PanelSettings`, главное меню) 17 526 KB за сессию (20% GC), но 74% — в первых 41 кадре, в установившемся режиме 18.7 KB/кадр. Boot — отдельный фронт: `Update.ScriptRunDelayedDynamicFrameRate` 20 465 KB / 40 вызовов, внутри `GlobalMotionPilotRuntime.PrepareAndStartHost` 13 290 KB / 4 вызова (3 322 KB на вызов). Сессии F и G несравнимы напрямую (283 кадра против 391, F-захват удалён с диска). Play Mode / новые правки — NOT RUN, за пользователем.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionPoseAdapter.cs`, `Assets/_Project/Scripts/Debug/NavMeshAgentAudit.cs`, `Assets/_Project/Prefabs/NPC/Ships/Captains/*.prefab` (20 файлов, override `m_Enabled: 0` у `NavMeshAgent`), `docs/world/optimization/22112026/03_FO_NULL_COMPONENT_AND_CONSOLE.md`, `docs/world/optimization/22112026/ITERATIONS.md`, `Assets/_Project/Docs/ITERATIONS.md`.

## Итерация от 2026-11-22 (T-PERF04 — TryGetComponent в триггер-колбэках корабля и консоли)

**Задача:** Снять P0 из двух независимых замеров (`...11-00-03.data` сессия B и `...11-18-18.data`): `other.GetComponent<CharacterController>() != null` выполнялся на каждом чужом коллайдере в `ShipController.OnTriggerEnter` (600) / `OnTriggerExit` (609) и `ShipCargoConsole.OnTriggerEnter` (89) / `OnTriggerExit` (97) и давал `GetComponentNullErrorMessage` — 70.6 MB из 131.0 MB GC сессии (54%, 111 853 вызова, из них 65.7 MB под этими четырьмя колбэками).

**Результат:** В обоих классах проверка вынесена в `private static bool IsPlayerCollider(Collider other) => other.CompareTag("Player") || other.TryGetComponent(out CharacterController _);`. Семантика 1:1: короткое замыкание по тегу сохранено, компонент ищется на том же GameObject, `InteractableManager.Register*/Unregister*` вызываются на тех же условиях — но `TryGetComponent` на отсутствующем компоненте не строит null-сообщение.

**Проверка:** `check_compile_errors` — 0 errors (первый вызов упал на domain reload, повтор чистый). Play Mode / новый захват / поведение (подсказка взаимодействия на палубе и её снятие, доступность грузовой консоли, T-клавиша и CommPanel, `ShipDeckNav.DumpStats()` → `spawn ≈ 20, drift ≈ 0`) — NOT RUN, за пользователем; протокол замера — в `docs/world/optimization/22112026/02_TRIGGER_CALLBACKS_FIX.md`.

**Ожидание на следующем замере:** `GetComponentNullErrorMessage` пропадает из-под этих четырёх колбэков (было 65.7 MB/сессию = 50% всего GC), итоговый GC сессии ~131 MB → ~65 MB, GC в среднем 376.5 → ~190 KB/кадр. `Physics.SendTriggerEvents` (27.8 ms/кадр) и `PlayerLoop` (67.5 ms медиана) почти не изменятся — это объём событий и CPU, а не мусор.

**Замер после правки** (`ProjectC_client_2026-11-22_11-31-27.data`, 486 геймплейных кадров, callstack'и выключены): правка подтверждена точно — четыре триггер-колбэка дают **0 KB GC** при 102 925 вызовах (было 65 703 KB на 99 021), `GetComponentNullErrorMessage` 202.9 → 31.25 KB/кадр (−85%), всего GC сессии 131 024 → 98 622 KB, в среднем **376.5 → 202.9 KB/кадр (−46%)**. CPU не сдвинулся, как и прогнозировалось: `PlayerLoop` 67.5 → 68.3 ms, `SendTriggerEvents` 27.8 → 27.57 ms. Новый расклад мусора: `LogStringToConsole` 61.3 KB/кадр (30%, частично Editor-артефакт), `CoroutinesDelayedCalls` 47.0 (спавн-корутины, `PrepareAndStartHost` — 4 вызова), `ShipDeckNav.LateUpdate` 34.2 (20 палуб × кадр), остаток null-сообщений FO-слоя 31.25 (`GlobalMotionWorld.FixedUpdate` 5 888 KB, `GlobalMotionPoseAdapter.LateUpdate` 1 825, `NpcBrain.Update` 1 499, `NetworkPlayer.FixedUpdate` 1 496). Медиана GC при этом выросла (85.8 → 99.3): раньше null-сообщения шли пачками под триггерами, теперь типовой кадр — не они; p90 не изменился (195.3 → 195.4).

**Файлы:** `Assets/_Project/Scripts/Player/ShipController.cs`, `Assets/_Project/Scripts/Ship/Cargo/ShipCargoConsole.cs`, `docs/world/optimization/22112026/02_TRIGGER_CALLBACKS_FIX.md`, `docs/world/optimization/22112026/ITERATIONS.md`, `Assets/_Project/Docs/ITERATIONS.md`.

## Итерация от 2026-11-22 (T-PERF03 — зоны связи, подсказка игрока, кап регистрации палуб)

**Задача:** Разобрать захват `ProjectC_client_2026-11-22_10-39-14.data` и снять найденные точки (план: `docs/world/optimization/22112026/01_FIX_PLAN.md`); Play Mode не запускать — runtime-замер за пользователем.

**Результат:** Шесть отдельных правок. (1) `OuterCommZone.Awake` больше не ставит trigger-сфере радиус `commRange`: новый `triggerRadius = 60` (было 500–1000 м в мире с 21 842 коллайдерами) — триггер остался только для мгновенной реакции, дальний детект — за поллом. (2) Два одинаковых `Physics.OverlapSphere` за тик в `OuterCommZone` заменены одним проходом по `SpawnManager.SpawnedObjects` (`_pollPlayersFound`/`_pollShipsFound`), `NonAlloc` отвергнут: буфер 64–256 при 5 304 попаданиях и маске `-1` теряет игрока. (3) `MarketZone` — `OverlapSphereNonAlloc` с per-instance `Collider[128]` (12 зон × 2 × 4 Гц = 96 массивов/с). (4) `NetworkPlayer.UpdateInteractionHint` троттлится `INTERACTION_HINT_INTERVAL = 0.2f` вместо каждого кадра: `FindObjectsByType<DoorController>` (2 800 дверей = 21.94 КБ) + `NpcController` давали 11.87 ms и ~44 КБ на кадр; строка пробника строится только при `IsActive`. (5) `ShipDeckNav.ProcessPendingRegistrations` получил метку кадра (`s_registrationsFrame`): `s_registrationsThisFrame = 0` выполнялся на `LateUpdate` каждого корабля и кап «1 Add на кадр» держался только внутри экземпляра (кадр 75: 87.05 + 62.28 ms, внутри `GC.Collect` 22.09 ms). (6) `Assets/Resources/ShipCollisionDamage.asset`: `verboseLogging 1 → 0` (кадр 76: 55.03 ms / 32.01 КБ в `LogStringToConsole`) — применено локально; `Assets/Resources/` в `.gitignore` и файл в git никогда не лежал, поэтому коммита у него нет (на чистом клоне работают дефолты кода, `false`).

**Проверка:** `check_compile_errors` — 0 errors после каждой кодовой фазы (Ф2 — после одного повтора из-за domain reload). Play Mode / новый захват / поведенческие проверки (T-клавиша и CommPanel, докинг, покупка на маркете, экипаж на палубах, урон от столкновения, `ShipDeckNav.DumpStats()` → `spawn ≈ 20, drift ≈ 0`) — NOT RUN, за пользователем; протокол замера — в `docs/world/optimization/22112026/ITERATIONS.md`.

**Замер после правок** (`ProjectC_client_2026-11-22_11-00-03.data`): файл содержит две сессии в одном буфере (`0..333` — до правок, `334..636` — после); граница доказана деревом сэмплов (`OuterCommZone.Update` → `Physics.OverlapSphere` в 123 кадрах до и 0 после; `OverlapSphereNonAlloc` в `MarketZone.Update` — 0 до и 87 после). Сравнение по кадрам `1..332` vs `335..635`: `PlayerLoop` медиана 99.0 → 78.0 ms, GC 171.1 → 101.8 KB/кадр, `NetworkPlayer.Update` 10.6 → 2.8 ms (−74%), `OuterCommZone.Update` 7.6 → 2.6 ms и 38.3 → 0.2 KB GC, `MarketZone.Update` 6.9 → 0.3 KB GC, пик GC `ShipDeckNav.LateUpdate` 16 263 → 952 KB. Ф1 дала только −12% по `Physics.SendTriggerEvents` (27.6 → 24.2 ms медиана): объём событий задают триггеры корабля и грузового консоля — 99 214 из 107 123 колбэков (356/кадр), а не зоны связи. Новый P0 — `other.GetComponent<CharacterController>()` в `ShipController.cs:600,609` и `ShipCargoConsole.cs:89,97`: 95.4 MB из 194.4 MB GC сессии (49%) — это `GetComponentNullErrorMessage`, и 60.4 MB из них приходится на эти четыре колбэка. Второй замер (`...11-18-18.data`, тот же код): `PlayerLoop` медиана 67.5 ms, GC 85.8 KB/кадр, зоны 0.15 KB и рынки 0.30 KB на кадр (без регрессий), `SendTriggerEvents` 27.8 ms/кадр, а `GetComponentNullErrorMessage` — 70.6 MB из 131.0 MB всего GC (54%) при 111 853 вызовах; вывод по P0 тот же.

**Файлы:** `Assets/_Project/Scripts/Docking/Zones/OuterCommZone.cs`, `Assets/_Project/Trade/Scripts/Network/MarketZone.cs`, `Assets/_Project/Scripts/Player/NetworkPlayer.cs`, `Assets/_Project/Scripts/Ship/ShipDeckNav.cs`, `Assets/Resources/ShipCollisionDamage.asset` (локально, вне git), `docs/world/optimization/22112026/00_CAPTURE_2026-11-22_ANALYSIS.md`, `docs/world/optimization/22112026/01_FIX_PLAN.md`, `docs/world/optimization/22112026/ITERATIONS.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-11-15 (T-FO06L follow-up — каталог пилота: репарент чинится окном bake)

**Задача:** Пилот перестал стартовать с `scene_preparation:authored_parent_binding_mismatch` после правок `WorldScene_0_0`; bake-окно такой дрейф не чинило.

**Результат:** Сверка каталога с живым деревом (146 маркеров = 61 Bootstrap + 85 WorldScene_0_0, лишних/пропавших нет): единственное расхождение — `WorldRoot_0_0/DockStation_Primium` (`837a3910…:2099880783:0`), в каталоге корень, в сцене — под `WorldRoot_0_0` (`…:14177344:0`). Исправлено `entry` + `observation` парой, освежено 50 устаревших `layoutHash` и `dependencyHash` обеих сцен, пересчитан digest профиля. Окно `BakePilotSceneCatalog` теперь получает структурный дрейф отдельным разделом и само правит `entry`+`observation` для `Unmanaged`-записей, а управляемые блокирует с причиной (родитель без записи, `Exclude`/`ReplaceWithNetworkPrefab`, цикл, `ParentLocal` без родителя).

**Проверка:** `check_compile_errors` — 0; после правки: compile=True, digestOk=True, 146/146, parent mismatch/obs drift/hash drift = 0. Round-trip тест применения в Edit Mode (искусственный «корень» для `[MetaRequirementRegistry]` → скан `reparent=1` → «Применить» вернуло живое значение, `BootstrapScene` в git не изменилась). Play Mode — NOT RUN (старт пилота за пользователем).

**Файлы:** `Assets/_Project/Editor/FloatingOrigin/BakePilotSceneCatalog.cs`, `Assets/_Project/Prefabs/FloatingOrigin/GlobalMotionPilotSceneCatalog.asset`, `Assets/_Project/Prefabs/FloatingOrigin/GlobalMotionPilotProfile.asset`, `docs/world/floatingorigin/04H_SCENE_CATALOG_AND_LIFECYCLE.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-29 (T-CROWD-00 — теория подключаемых мозгов толпы)

**Задача:** Только анализ (без кода): как наполнить «Гигант» (~150 из 300) и города (тысячи), чтобы не лечь по сети/серверу/рендеру; механизм «пнул → бьют», «поговорил → герой»; ресёрч BDO-мобов 100+ и челленджа «2000 умных NPC».

**Результат:** Новый каталог `docs/NPC_others_peacfull/crowd_brains/` (10 файлов: 00_README + 01_THEORY + 02_COMBAT_PROMOTION + 03_DIALOG_PROMOTION + 04_SERVER_ROSTER_AND_POOLS + 05_CLIENT_CROWD + 06_PROTOCOL_AND_VALIDATION + 07_FAILURES_AND_EXPLOITS + 08_ROADMAP + 09_WET_FANTASIES_2000_SMART_NPC). Теория Roster+Lease: клиент видит многих (без NetworkObject/AI), сервер хранит ростер + пулы мозгов (BrainPool 6–8, DialogPool 1+тёплые); событие игрока промоутит 1+2–7 соседей во временных героев с лизой TTL, остальные — клиентский фолбэк. Опора на существующие швы: `IDamageTarget` без GameObject (`CombatServer` — словарь), `QuestServer.RequestTalkToNpcRpc` без NetworkObject + fallback-деревья, `GrudgeTable`/attitude/якоря. BDO-ресёрч: пак+aggro-cap 8–10+лишуй+каналы; 2000-LLM вывод — существуют 2000, думают 20, говорят 5 (деньги/латентность против: 1000 активных ≈ 6–11×H100, $6–3000/час).

**Проверка:** Только доки, код не тронут — компиляция не затрагивалась. Ручные проверки расписаны в `08_ROADMAP.md` (NOT RUN, за пользователем).

**Файлы:** `docs/NPC_others_peacfull/crowd_brains/*.md` (10 новых), `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-14 (T-FO09Q — чистка кода FloatingOrigin)

**Задача:** Убрать ненужное в `Scripts/World/FloatingOrigin` (99 файлов, 17k строк).

**Результат:** Граф ссылок по всем Assets (код+сцены+префабы+ассеты). Удалены 6 строгих орфанов (ноль ссылок вообще): `...RebaseNetworkBaselineAdapterBoundary`, `...ReviewedAdmissionEvidenceIntake`, `...RuntimeDriver`, `...UserControlledEvidenceIntake`, `...UserControlledEvidencePackage`, `...UserControlledEvidenceReview` (последний — каскадно, его дёргал только удалённый Package). Остальное осознанно оставлено: живой путь (слайс/план/координатор/исполнитель/спавн/мир/пилот) + dormant-фундамент v2 (контракты 04/05/06, адаптеры, пассажиры — все покрыты доками и Editor-валидаторами, удаление сломало бы компиляцию Editor). Удалён свой временный мусор (fo_*.txt).

**Проверка:** `refresh_unity` (all, force) + `read_console` — 0 errors, 0 CS (первые CS2001 после удаления ушли повторным refresh — stale file list).

**Файлы:** 6× `Network/*.cs` (git rm, история сохранена), `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-14 (T-FO09P — уборка документации FO)

**Задача:** Разобрать ~260 файлов: архив процессного шума, читаемый главный каталог.

**Результат:** 3 параллельных инвентаря (01–05, 06-серия, 07/08/09/tools). В архив `archive_floatingoriginintegration/`: 59 md процессных (capture-серии, микрошаги readiness, superseded), 117 evidence-json, 3 csv, 7 разовых Editor-тулз (dormant). Свёртки с сохранением смысла: 07I/07J→08C, 07D/07G→09O, 09B_PLAN→09B_IMPL, 09E→09D. Новый `README.md` — точка входа (как работает, что читать, что не закрыто, что в архиве). Главный каталог: 123 md, все KEEP-вердикты.

**Проверка:** Без кода (только доки, git mv сохраняет историю). Компиляция не затрагивалась.

**Файлы:** `docs/world/floatingorigin/README.md`, `08C/09O/09B_IMPL/09D` (приложения), архив.

---

## Итерация от 2026-09-14 (T-FO09O-verify — ф8_36 штатно + аудит шумных логов)

**Задача:** ф8_36 точечно; выключить шумные FO-логи; коммит если штатно.

**Результат:** Штатно: 2× auto `Completed` (frame 2→3, все маркеры ×2 — Corridors/Wind/RespawnPoints ровно по одному на транзакцию, 09G-fix держит), `ActorRebound` 2× ok=True, 1 одиночный легитимный респаун (падение −2724 → точка, без циклов), grounded преимущественно, 0 errors. Аудит шумности: все добавленные мной логи — низкочастотные (на сдвиг/сессию/фейл); per-frame идёт только T-FO06Y probe (выключает пользователь); Wind-лог за флагом `_logWindChanges` (pre-existing). Выключать кодом нечего — без изменений кода.

**Проверка:** Точечный разбор ф8_36. Компиляция не затрагивалась.

**Файлы:** `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-14 (T-FO09O — полный ресерч и полировка)

**Задача:** Внимательный полный ресерч + код-ревью всего FO; что незакрыто (кроме v2/тестов); нестыковки — исправить.

**Результат:** Аудит Mode 2 (слайс 1243 строки целиком + executor + spawn + координатор + все Apply). CRITICAL исправлены: (1) rollback −T без +T травил кэши/ассеты/клиентов/книги — флаг `_localStateShifted` + `LocalRevertSkipped`; (2) мутация SO-ассетов коридоров на диск — clone-on-write (+SetCorridors); (3) дубли NPC ID валили транзакцию — instanceID-суффикс. MEDIUM: trails у клиента. Наблюдения (10 шт.) зафиксированы без изменений. Незакрытое/Deferred — списки в отчёте. Вердикт: код хоста закрыт, приёмка за тестами.

**Проверка:** `refresh_unity` — PASS; `read_console` — 0 errors, 0 CS; скобки 182/182, 30/30, 37/37. Play Mode retest — NOT RUN (user: F8/F9-цикл, ассеты чисты в git status).

**Файлы:** `.../Network/GlobalMotionControlledRebaseSlice.cs`, `Scripts/Ship/AltitudeCorridorSystem.cs`, `docs/world/floatingorigin/09O_FULL_REVIEW_AND_POLISH.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-14 (T-FO09M — коридоры высот едут с миром, блокер тряски кораблей)

**Задача:** После FO-интеграций все корабли дёргает «порывами» даже при отключённом влиянии ветра на корабли (`_shipWindMultiplier=0`).

**Результат:** Корень — не ветер, а турбулентность высотных коридоров. `currentAlt=transform.position.y`, global min=1200; после F8 (типовой dy=-2560) корабли оказываются на y≈-60 → severity=1 перманентно на всех кораблях (~mass·50 Н случайных сил каждые 0.05с + моменты). Множитель ветра гейтит только `ApplyGlobalWind`, турбулентность идёт отдельно — поэтому отключение ветра не помогало. Плюс `cityCenter` не ехали → неверный выбор коридора. Отброшено: `NpcTestSpeedBooster` (нет в сценах/префабах), `ApplyRestore` (обнуляет скорости), FO teleport (корректен). Фикс по аналогии с 07F/09L: `AltitudeCorridorSystem.ApplyRebaseTranslation` (min/max+=t.y, cityCenter+=t для !isGlobal, дедуп) + `ShiftAltitudeCorridors` с маркером `CorridorsShifted` в success/rollback/client-handler.

**Проверка:** `refresh_unity` — PASS; `read_console` — 0 errors (только MCP-шум). Play Mode retest — NOT RUN (user: пустые корабли стоят после F8, `CorridorsShifted(cells>=1)`, `TURBULENCE!` отсутствует).

**Файлы:** `Scripts/Ship/AltitudeCorridorSystem.cs`, `.../Network/GlobalMotionControlledRebaseSlice.cs`, `docs/world/floatingorigin/09M_ALTITUDE_CORRIDOR_SHIFT.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-14 (T-FO09L — AABB сплайн-зон ветра едут с миром)

**Задача:** Проверить смещение Spline Wind Zone (тестовые зоны в WorldScene_0_0).

**Результат:** Сами зоны чистые (всё live, кэшей нет), но `WindManager.worldBounds` защёлкнут раз и умирал после сдвига (предфильтр отсекал корабли). Фикс: `ApplyRebaseTranslation` (сдвиг center) + `ShiftWindZones` с маркером `WindShifted` в обоих путях, вызовы вне циклов. `ShipWindZone` без кэшей.

**Проверка:** `refresh_unity` — PASS; `read_console` — 0 errors, 0 CS. Play Mode retest — NOT RUN (user: корабль в зоне → F8 → ветер действует, `WindShifted(zones>0)`).

**Файлы:** `Scripts/Core/WindManager.cs`, `.../Network/GlobalMotionControlledRebaseSlice.cs`, `docs/world/floatingorigin/09L_WIND_ZONE_SHIFT.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-14 (T-FO09K — rollback возвращает книги)

**Задача:** ф8_34: циклы город→город иногда дают спавн в пустоте (global 80035 против города 40000).

**Результат:** Корень — rollback возвращал контент, но не книги: кумулятив сейва рос фантомом на каждый F9, свежий старт вычитал фантом → смещение спавна. Дизайн PERSIST01 требовал `-= T`, реализации не было. Фикс: при `restored` — `_frame = Plan.Before` + `CumulativeRebaseOffset -= T` (generation монотонна, lineage цел). Сейв атомарен, Bootstrap чист, стриминга нет — проверено и отброшено.

**Проверка:** `refresh_unity` — PASS; `read_console` — 0 errors, 0 CS. Play Mode retest — NOT RUN (user: F8→F9→выход→заход → спавн в городе).

**Файлы:** `.../Network/GlobalMotionControlledRebaseSlice.cs`, `docs/world/floatingorigin/09K_ROLLBACK_BOOKS_FIX.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-14 (T-FO09J-verify — спавн на старой позиции, PASS)

**Задача:** ф8_33: проверка персистенции позиции после 09J.

**Результат:** PASS. `PilotSpawnRestored: client`, старт `origin=(39936,2560,40192); local=(-14.86,-57.84,-69.84)` — игрок на старой позиции (не дефолт), сразу автосдвиг (frame=2, резолв до троттлинга работает), дальше ходьба до (162,-57,122), `grounded=True` 2404, движение 699, 0 errors, 0 телепортов. Замечание (не блокер): текущий сейв Y=-1210 — выход был в падении; следующий старт покажет падение→респавн (штатно) или точку (EnsureDeathBelow). Без кода.

**Проверка:** Точечный разбор ф8_33. Компиляция не затрагивалась.

**Файлы:** `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-14 (T-FO09J — экстент фрейма спавна 1M)

**Задача:** ф10_32: перезаход всегда на точку спавна, не на старую позицию (многократно).

**Результат:** Диагноз — origin вырос до ~359км за сессии, коррекция даёт 359439 > maxLocal 100000 → вечный `outside pilot frame, default spawn`. Математика sibling корректна; сломан капасити фрейма. Фикс минимальный: `PilotSpawnFrameExtent=1000000f` (оба пути спавна) + резолв игрока до троттлинга в авто (сдвиг сразу после спавна, recover 09H-fix покрывает). Origin-0 старт и коррекция не тронуты.

**Проверка:** `refresh_unity` — PASS; `read_console` — 0 errors, 0 CS. Play Mode retest — NOT RUN (user: побегать → выход → `PilotSpawnRestored` на старой позиции).

**Файлы:** `.../Pilot/GlobalMotionPilotSpawnSource.cs`, `.../Network/GlobalMotionControlledRebaseSlice.cs`, `docs/world/floatingorigin/09J_SPAWN_FRAME_EXTENT.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-14 (T-FO09H-verify — посадка+управление+F, PASS)

**Задача:** ф9_31: перезаход с управлением после посадки.

**Результат:** PASS. Полная цепочка: `boarded restored ship` → `requesting reconnect rebase after board` → `Requested(reason=reconnect_board)` → `Completed(frame=3, origin=[159744,10240,161280])`. Управление работает (со слов пользователя + `beforeProcessMovement` 815/1217 здорово), 0 errors, 0 телепортов, `inShip=True` — F-посадка тоже работает. Честно: в этот раз сработал обычный план (без `;recovered=true` — точка была внутри фрейма); recover-ветка вне фрейма в дикой природе не тестирована, но покрыта тем же путём транзакции.

**Проверка:** Точечный разбор ф9_31. Компиляция не затрагивалась.

**Файлы:** `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `docs/world/floatingorigin/09A_ACCEPTANCE_MATRIX.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-14 (T-FO09H-stale — ф8_30 на старом билде + громкий лог)

**Задача:** ф8_30: после посадки снова мёртвое управление, хотя 09H-fix уже в main.

**Результат:** В логе ровно 1 `RespawnPointsShifted` (09G-fix есть), но ноль `reconnect_board`/`recovered=true`/варнингов — running code БЕЗ 09H-fix: либо билд собран между 09G-fix и 09H-fix, либо Editor не подхватил. Сам диагноз 09H-fix (внефрейм → CanSimulate=false) в силе; позиция после посадки (120067,...) снова вне фрейма. Добавлен громкий лог вокруг запроса (`requesting reconnect rebase after board` / `slice not found`), чтобы следующий лог различил stale-билд и null-slice. Других изменений поведения нет.

**Проверка:** `refresh_unity` — PASS; `read_console` — 0 errors, 0 CS. Play Mode retest — NOT RUN (user: обновить билд/код до main, затем тест).

**Файлы:** `Scripts/Player/NetworkPlayer.cs`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO09H-fix — recover вне фрейма, управление возвращается)

**Задача:** ф8_29: после посадки на корабль — мёртвое управление, F не сажает.

**Результат:** Диагноз — телепорт вынес за фрейм адаптера (`CanSimulate=false` + `_inShip=false` → ранний return в Update до движения и F; `TryCreate` вне фрейма молчит — навсегда). Фикс: `TryCreateRecover` (аддитивный) + fallback в транзакции только вне ContainsLocal (`;recovered=true` в маркере) + предпроверка авто + немедленный `reconnect_board` после посадки. Старый `TryCreate`/отказы у origin не тронуты.

**Проверка:** `refresh_unity` — PASS; `read_console` — 0 errors, 0 CS. Play Mode retest — NOT RUN (user: `reconnect_board;recovered=true` → Completed → управление+F).

**Файлы:** `OriginRebasePlan.cs`, `.../Network/GlobalMotionControlledRebaseSlice.cs`, `Scripts/Player/NetworkPlayer.cs`, `docs/world/floatingorigin/09H_BOARD_FREEZE_FIX.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO09I — ф8_28 inconclusive + карта корабельных работ)

**Задача:** ф8_28 (выход на корабле → спавн в городе + пропажа кораблей) + вопрос «что план говорит про корабли».

**Результат:** ф8_28 ничего не тестирует: сейв на входе отравлен багом ф8_26 (−2M → `outside pilot frame, default spawn`), 09H включиться не мог, restore кораблей в логе не завершён. Текущий сейв здоров (`inShip=True`, корабль-копия, 63.4/39.4/59.9) — настоящий тест 09H впереди. Риски: conflict-имя префаба (переименовать в редакторе), restore только двигает scene-корабли (спавна из сейва нет), `SaveNow` скипается при `wasGlobal`, флот/игрок в разных порядках — ждать лог. По плану: 08C отложен, 06CM–CW dormant/BLOCKED, docking/recall — OPEN. Без кода.

**Проверка:** Разбор ф8_28 + прямой анализ сейва + статика. Компиляция не затрагивалась.

**Файлы:** `docs/world/floatingorigin/09I_SHIP_PERSISTENCE_MAP.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO09H — посадка на корабль после рестарта)

**Задача:** ф8_27: выход на корабле → перезаход: корабля рядом нет, падение, город (раньше спавн был на корабле).

**Результат:** Регрессия FO-эпохи: global-ветка restore делает `yield break` до legacy inShip-восстановления; pilot ставит по сырым координатам, корабль приходит позже. Фикс: `TryLoadPlayerShip` (ID из сейва) + `WaitForShipAndBoard` (ждать RestoreCompleted, телепорт на exit живого корабля, только сервер). Без inShip-записи и без корабля — прежнее поведение.

**Проверка:** `refresh_unity` — PASS; `read_console` — 0 errors, 0 CS. Play Mode retest — NOT RUN (user: выход на корабле → `boarded restored ship`).

**Файлы:** `Scripts/Player/NetworkPlayer.cs`, `Scripts/Core/ShipPosition/ShipPositionServer.cs`, `docs/world/floatingorigin/09H_BOARD_AFTER_RESTART.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO09G-fix — RespawnManager сдвигался 58 раз)

**Задача:** ф8_26: персонаж попадает на −2000000+ (цель `(-2276453,-145947,-2276285)`).

**Результат:** Мой баг 09G: блок `FindObjectsByType<RespawnManager>` стоял ВНУТРИ цикла по участникам — один и тот же manager сдвигался на каждой итерации: 58× `RespawnPointsShifted`, fallback `(39835,2533,40003)+58×T=(−2276453,−145947,−2276285)` — арифметика сошлась точно. Спасение телепортировало в эту точку → цикл в пустоте. Фикс: блок вынесен из цикла — один сдвиг на вызов (rollback −T покрывается как раньше). Отравление только рантайм (YAML сцены не тронут) — лечится перезапуском Play Mode.

**Проверка:** `refresh_unity` — PASS; `read_console` — 0 errors, 0 CS; скобки 165/165. Play Mode retest — NOT RUN (user: F8 → РОВНО ОДИН `RespawnPointsShifted(managers=1)` → спасение рядом со спавном).

**Файлы:** `.../Network/GlobalMotionControlledRebaseSlice.cs`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO09G — RespawnManager fallback едут с миром)

**Задача:** «Якорь — scene mismatch и там и там; телепортирует после сдвига в пустоту за километры».

**Результат:** Две вещи. (1) `_spawnAnchor` (09F) — только для стартового спавна пилота, к респавну не относится; scene mismatch у RespawnManager — ограничение Unity-инспектора (Transform-референс не даёт кросс-сцену). (2) Реальная причина километров: `RespawnManager` в BootstrapScene не покрыт обходом сдвигов (участники = корни WorldScene) — fallback-точки оставались в досдвиговых кордах. Фикс: `RespawnManager.ApplyRebaseTranslation` (fallback едут, live-якоря нет) + slice `FindObjectsByType` по всей сцене с маркером `RespawnPointsShifted`. Rollback (−T) покрывается автоматически.

**Проверка:** `refresh_unity` (force + compile) — PASS; `read_console` — 0 errors, 0 CS; скобки 165/165. Play Mode retest — NOT RUN (user: F8 → `RespawnPointsShifted` → спасение рядом со спавном).

**Файлы:** `Scripts/World/RespawnManager.cs`, `.../Network/GlobalMotionControlledRebaseSlice.cs`, `docs/world/floatingorigin/09G_RESPAWN_MANAGER_SHIFT.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO09F — якорь спавна из любой сцены)

**Задача:** «Не могу якорь из другой сцены задать — scene mismatch crosscene».

**Результат:** Новое поле `_spawnAnchor` (Transform) на `GlobalMotionPilotSpawnSource`: приоритет над поиском по имени, проверка пути worldScene для якоря смягчена (любая загруженная сцена, позиция глобальная). Без якоря — прежнее поведение. Правка CS0136 (shadowing) после первого прогона.

**Проверка:** `refresh_unity` (force + compile) — PASS; `read_console` — 0 errors, 0 CS. Editor-тест user: назначить Empty из WorldScene_0_0 на доказанной земле → в логе `local=<позиция якоря>`.

**Файлы:** `.../Pilot/GlobalMotionPilotSpawnSource.cs`, `docs/world/floatingorigin/09F_SPAWN_ANCHOR_FIELD.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO09E — fallback-точка висит в воздухе, без кода)

**Задача:** Разобрать ф8_25 («Esc-спасение переносит в пустоту», точка «в нормальном месте»).

**Результат:** 09C работает штатно: ship-цепочка не сработала (нет кораблей рядом), fallback честно телепортирует на `fallbackPosition=(39835,2533,40003)` → падение (`grounded=False`, ускорение плавное). Пилотный старт той же сессии спавнится в `(39835,2534,40003)` — `grounded=False` с первого кадра: точка висит в воздухе изначально, не после сдвига. Геометрия по YAML: ближайший хангар ≈ (40315,2502,39869), точка от него на ~480м по X. Контент: поставить fallback на верх доказанной геометрии (палуба хангара ~+1м или Deck-платформа). Без кода.

**Проверка:** Разбор ф8_25 + YAML-расчёт геометрии. Компиляция не затрагивалась.

**Файлы:** `docs/world/floatingorigin/09E_RESCUE_FALLBACK_POINT_GEOMETRY.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO09D — точка спасения висит над пустотой, без кода)

**Задача:** Разобрать ф9_24 («спасение не возвращает на спавн»).

**Результат:** Спасение сработало (2× `TeleportRpc.end(target=[39835,2533,40003])`, 09C-поведение подтверждено) — но точка не стоит на коллайдере: после телепорта `grounded=False`, тонет ~56 м/с, оба раза одна точка → цикл. Единственный [Error] — Unity Editor TextSelection GUI-шум. FO здорова (deathY едет, кэши в норме). Виноват контент: позицию точки в редакторе ставить на верх BoxCollider (hangar walls / Deck-платформы). Сцена кодом не трогается. Без кода.

**Проверка:** Точечный разбор ф9_24 + YAML. Компиляция не затрагивалась.

**Файлы:** `docs/world/floatingorigin/09D_RESCUE_POINT_VOID.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO09C — «Спасение» на корабль)

**Задача:** Баг: Esc-спасение возвращает на точку спавна (пустота); раньше падение с корабля возвращало на корабль.

**Результат:** Диагноз — `PerformDefaultRespawn` намеренно шёл мимо ship-цепочки сразу на дефолтную точку. Фикс: общий `TryResolveShipRescuePosition` (текущий → последний → ближайший), ручное спасение идёт через него, дефолт — fallback; автореспавн переведён на тот же источник (без дублирования). Позиции live → сдвиги переживают.

**Проверка:** `refresh_unity` (force + compile) — PASS; `read_console` — 0 errors, 0 CS; скобки 115/115. Play Mode retest — NOT RUN (user-controlled: падение с корабля → корабль; спасение в пустоте → `Rescue-to-ship`).

**Файлы:** `Scripts/Player/PlayerRespawnTracker.cs`, `docs/world/floatingorigin/09C_RESCUE_TO_SHIP.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO09B-verify — автосдвиг работает, PASS)

**Задача:** Разобрать ф8_23 (отлёт далеко, проверка автосдвига).

**Результат:** PASS. 6× `Requested(reason=auto_threshold)` → 6× `Completed` (frame 2→7, origins идут за полётом), 0 errors, 1 легитимный респаун (падение → точка, без циклов), `grounded=True` 12003 записей. `ActorRebound`: 2× ok=True (пешком) + 4× `stream_refused;WaitingForControl` — известный честный отказ в полёте (07J, `inShip=True` в логе), полёт продолжается, нового дефекта нет. Кулдаун держит, лишних срабатываний нет — штатно. Без кода.

**Проверка:** Точечный разбор лога. Компиляция не затрагивалась.

**Файлы:** `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `docs/world/floatingorigin/09A_ACCEPTANCE_MATRIX.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO09B-diagnose — свежий старт падает в пустоту, не FO)

**Задача:** Разобрать ф8_22 (свежий старт без сейвов: вечное падение, города нет, F8 не помогает).

**Результат:** НЕ баг FO. Факты: `grounded=False` все 2927 записей; оба сдвига штатны (`auto_threshold` frame=2 — автотриггер сработал как designed — + `user_controlled` frame=3, 0 errors); `Respawn_Default` в сцене = `(39992, 0, 40000)` — столб без земли (GroundPlane_0_0 удалён ещё в 06K, задокументированный риск). Игрок спавнится в y=1 над пустотой → падает → респаун в ту же пустоту (цель `(39992,2502,40000)` — там тоже нет земли) → падает дальше. F8/авто двигают мир штатно, но землю не создают. Доказательство: PERSIST-verify стоял в `(40121,2502,40043)` без падений — земля рядом есть, точка спавна мимо неё.
Предложение (не код, контент): перенести `Respawn_Default` в редакторе на доказанную землю (~40121,2502,40043) или восстановить граунд. Сцену кодом не трогаю. Без кода.

**Проверка:** Точечный разбор лога + YAML сцены. Компиляция не затрагивалась.

**Файлы:** `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO09B — авторебейс, реализация)

**Задача:** Реализовать авто-пороговый rebase по плану 09B + батч trails-clear.

**Результат:** `GlobalMotionControlledRebaseSlice` +53/−4: `TryAutoRebase` (сервер, проверка 5с, кулдаун 35с), reason plumbing (`auto_threshold` в маркере), метки кулдауна в Completed/Rollback, `TrailRenderer.Clear` + `LineRenderer.positionCount=0` в clear-пути. Транзакция та же; отключение галкой в инспекторе. Безопасность = F8-эквивалентность.

**Проверка:** `refresh_unity` (force + compile) — PASS; `read_console` — 0 errors, 0 CS; скобки 162/162. Play Mode retest — NOT RUN (user-controlled: отлёт >256м → авто-Completed).

**Файлы:** `.../Network/GlobalMotionControlledRebaseSlice.cs`, `docs/world/floatingorigin/09B_AUTO_REBASE_IMPLEMENTATION.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO09B-plan — остаток хост-клиента + план авторебейса)

**Задача:** Точный полный анализ плана в рамках хост-клиента (персистенция уже восстановлена sibling-треком PERSIST-verify).

**Результат:** Остаток кодового — один крупный gate (авто-порог) + один микрофикс (trails в clear-путь, батчем). Всё остальное: PASS, тесты пользователя или deferred-мультиплеер. Микро-аудиты: combat DTO транзиентны, altitude live — правок не надо. План 09B: таймер 5с + кулдаун 35с + тот же путь транзакции с `reason=auto_threshold`; гистерезис бесплатен из `TryCreate`; F8-эквивалентность по безопасности. Без кода.

**Проверка:** Чтение плана §2–§5 целиком + точечные grep (трайлы, DTO, altitude, пороги). Компиляция не затрагивалась.

**Файлы:** `docs/world/floatingorigin/09B_AUTO_REBASE_PLAN.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO-PERSIST-verify — персистенция восстановлена, PASS)

**Задача:** Подтвердить восстановление персистенции логом `т-фо-персис_2.txt`.

**Результат:** PASS. `PilotSpawnRestored: client=0 pos=(40121.59, 2502.17, 40043.23)` → план принят → `CompletePlacement ready=True`. Игрок стабильно стоит в довидовой точке до кадра 710. Падений/респавнов/телепортов — 0, ошибок/исключений — 0. Корабли `Restored 22/22` с `RebaseCorrected`. Причина поломки (зафиксировано): игра стартует pilot-путём — `GlobalMotionPilotSpawnSource` всегда отдавал `Respawn_Default + 1м`, сейв не читался, а legacy restore для global-игрока пропущен by design (`yield break`); игрок падал и улетал на спавн через `FallThresholdReached → TeleportRpc`. Плюс сейв хранил пост-F8 координаты без отметки фрейма. Лечение: `rbx/rby/rbz/rbFrame` + кумулятив slice + `ApplyRebaseCorrection` + мост `TryGetLegacySpawn` + `EnsureDeathBelow`. Без кода (только документы/матрица).

**Проверка:** Точечный разбор лога (2823, 2828, 2898, 4828–4948, кадры 700–710). Компиляция не затрагивалась.

**Файлы:** `docs/world/floatingorigin/09A_ACCEPTANCE_MATRIX.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO-PERSIST03 — мост pilot source к legacy-сейву)

**Задача:** Проверка T-FO-PERSIST01/02 rc — лог `т-фо-персис_1.txt` (простой запуск, должен был загрузить данные). Персистенция не работает.

**Диагноз (строки лога, не гипотезы):** корабли — `Restored 22/22` + `RebaseCorrected offset=(-39936,-2560,-40192) frame=2` (01 работает); но игрок спавнится как `NetworkPlayer_GlobalPilot[Clone]` через pilot-путь (`SpawnAsPlayerObject`, `InitialGateReleased`, точка `Respawn_Default + 1м` = `(39992, 1, 40000)`). `GlobalMotionPilotSpawnSource` всегда отдаёт авторскую точку, сейв не читает. Legacy-coroutine молча выходит (`UsesGlobalCoordinates` → `yield break`). Дальше падение (`grounded=False`, y 1 → −6.3) → `FallThresholdReached` → `TeleportRpc(target=[39992, 2502.77, 40000])` = спавн (строки 2888–3618). FO checkpoint-сессия не ведёт (legacy на месте → fail-closed, чекпоинты не писались). Итог: ни одна из двух персистенций игрока не работала — поправка к §1/§4 дизайн-ноты.

**Результат:** `ShipPositionServer.TryLoadCorrectedPlayer` (static, синхронное чтение + `ShiftWrapperByOffset` как единая точка коррекции) + `GlobalMotionPilotSpawnSource.TryGetLegacySpawn` (резолв раз на клиента, кэш hit/miss, проверка проекции во фрейм до выдачи плана, любой провал = тихий fallback на `Respawn_Default`; маркер `PilotSpawnRestored`) + `EnsureDeathBelow` в global-ветке coroutine перед `yield break` (placement уже применён).

**Проверка:** баланс скобок 3/3 файлов ОК; сигнатуры `FromLegacyAbsolute(Vector3)` / `TryToLocal(GlobalPosition, out Vector3)` подтверждены по исходникам. Unity-MCP недоступен (8080 молчит) — **compile NOT VERIFIED**. Retest NOT RUN (за пользователем: старт с непустым сейвом → `PilotSpawnRestored` + игрок в довидовой точке, без `FallThresholdReached`).

**Файлы:** `Assets/_Project/Scripts/Core/ShipPosition/ShipPositionServer.cs`, `Assets/_Project/Scripts/World/FloatingOrigin/Pilot/GlobalMotionPilotSpawnSource.cs`, `Assets/_Project/Scripts/Player/NetworkPlayer.cs`, `docs/world/floatingorigin/PERSIST01_REBASE_AWARE_RESTORE.md`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-13 (T-FO-PERSIST01/02 — персистенция после сдвига)

**Задача:** «Каждый заход — со спавна», сломалось при вводе FO. Восстановить персистенцию персонажа и проверить работоспособность при переподключении после сдвига. Отдельные тикеты T-FO-PERSIST.

**Диагноз (факты):** сейв пишется (`Saved 22 ships + 1 players`), restore-код активен; но сейв хранит пост-F8 координаты без отметки фрейма, а свежий старт грузит мир в исходном origin. Restore кладёт игрока/корабли в пустоту со смещением на T → падение → респавн на спавн. Живой пример: игрок сохранён на `(183, −15.6, 150)` при свежем `_deathY = 0`. FO-валидация legacy (`ValidateStart`) не при чём — живая игра идёт legacy-хостом, pilot не заспавнен. Вторичка: свежий `_deathY = 0` убивает даже валидные низкие сейвы (`ResetFallTimer` даёт лишь 0.5с).

**Результат:** T-FO-PERSIST01 — аддитивные `rbx/rby/rbz/rbFrame` в `ShipPositionListWrapper` (старые файлы = нули = без коррекции); статический кумулятив slice (только Completed; Rollback никогда не вычитает — Completed после него невозможен, F9 net zero, доказательство в note); `ApplyRebaseCorrection` в `RestoreCoroutine` (корабли вкл. cruise/liftStartY, игроки; маркер `RebaseCorrected`); запись фрейма в `SaveCurrentState`. T-FO-PERSIST02 — `PlayerRespawnTracker.EnsureDeathBelow` + вызов из `RestorePlayerPositionCoroutine` после успешного restore (только опускает порог + сброс таймера).

**Проверка:** баланс скобок 5/5 файлов ОК. Unity-MCP недоступен (порт 8080 молчит, Unity Editor не запущен) — **compile NOT VERIFIED, обязательно проверить Console (0 errors) после открытия редактора**. Retest NOT RUN (T-FO-PERSIST03 за пользователем: F8 → ходьба → выход в меню → новый заход → точка сохранена; в логе `RebaseCorrected` + `restored to position` без `FallThresholdReached`).

**Файлы:** `Assets/_Project/Scripts/Core/ShipPosition/ShipPositionSaveData.cs`, `Assets/_Project/Scripts/Core/ShipPosition/ShipPositionServer.cs`, `Assets/_Project/Scripts/Player/PlayerRespawnTracker.cs`, `Assets/_Project/Scripts/Player/NetworkPlayer.cs`, `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionControlledRebaseSlice.cs`, `docs/world/floatingorigin/PERSIST01_REBASE_AWARE_RESTORE.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO08G-verify — посадка/прыжок/бой/кулдаун)

**Задача:** Разобрать ф8_21 (посадка, прыжок, бой, кулдаун при сдвиге; визуально ок со слов пользователя).

**Результат:** PASS с оговоркой. Лог чист: 1× `Completed`, 0 errors, `ActorRebound(ok=True)`, оба `inShip` состояния, 2 одиночных респауна (легитимные смерти: падение до сдвига + бой после; циклов нет — DB держит). 34× `Rejected` — все `no_rebase_plan` у origin (честные отказы, не баг). Оговорка: это НЕ доказывает повторный дальний F8 в пределах 30с (кулдаун 06DF) — rejects здесь по близости, а не по кулдауну; far-repeat остаётся OPEN. Прыжок/бой после сдвига — визуально со слов пользователя, в логе отдельной метрики нет. Без кода.

**Проверка:** Точечный разбор лога. Компиляция не затрагивалась.

**Файлы:** `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `docs/world/floatingorigin/09A_ACCEPTANCE_MATRIX.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO08F-verify — дальние координаты, джиттер лечится F8)

**Задача:** Разобрать f8_20 (полёт на высокой скорости, отлёт 5000+, F8 в глобально разных координатах).

**Результат:** PASS, ключевое доказательство ценности FO: 4× `Completed` в сильно разных глобальных координатах (origins `[39936,0,39936]→[32000,0,36608]→[7424,0,1536]→[-38656,0,41216]`, frame 2→5), 0 errors, 0 `respawn.TeleportRpc`, 4× `ActorRebound(ok=True,placed=True)`. Локальные позиции игрока остаются сотнями метров (локальный фрейм держит), горы/мир на местах. 1× `Rejected(no_rebase_plan:localFocus=[114.86,1.00,-50.81])` — честный отказ у origin, не баг.
Ответ на вопрос про персистенцию: каждый заход со спавна — это отсутствие save/load персонажа, отдельная подсистема вне FO (матрица §5, OPEN). FO её не ломает и не чинит; фиксить отдельным треком, не в серии FO. Без кода.

**Проверка:** Точечный разбор лога. Компиляция не затрагивалась.

**Файлы:** `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `docs/world/floatingorigin/09A_ACCEPTANCE_MATRIX.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO08E — решение: мультиплеер отложен, фокус на хост-одиночку)

**Задача:** Разобрать ф8_19 («второй клиент видит пустую бутстрап-сцену»).

**Результат:** Второго игрока в логе нет вообще: единственный `HandleClientConnected: clientId=0 (IsServer+IsClient)`, `ConnectedClients.Count=1`, ни одного `REMOTE_`/`ClientShiftApplied`. Пустая сцена у второго клиента — проблема подключения/сетапа вне FO (игрок не присоединился), чинить в FO нечего. Решение пользователя: всю отладку >1 игрока отложить, концентрируемся на полностью рабочем хост-клиенте с FO. Код DH/08D остаётся dormant (NOT RUN), приёмка по нему не заявляется.
Попутно из ф8_19: F8 здоров (Completed, teleported=58, 0 errors), `ActorRebound(ok=True,placed=True)` — пеший rebind успешен. Без кода.

**Проверка:** Точечный разбор лога. Компиляция не затрагивалась.

**Файлы:** `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `docs/world/floatingorigin/09A_ACCEPTANCE_MATRIX.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO08D — broadcast отката клиентам)

**Задача:** Статический аудит клиентского пути нашёл десинк: handler второго клиента применяет +T, а F9 broadcast не слал — клиенты навсегда в +T при net-zero сервере.

**Результат:** Один вызов `BroadcastRebaseShift(-T)` в `Rollback` при `restored` + правка устаревшего комментария DH. Handler знаконезависимый, хост свои сообщения игнорирует. Без топологии второго клиента — только compile.

**Проверка:** `refresh_unity` (force + compile) — PASS; `read_console` — 0 errors, 0 CS. Runtime retest — NOT RUN (нужна связка хост+клиент).

**Файлы:** `.../Network/GlobalMotionControlledRebaseSlice.cs`, `docs/world/floatingorigin/08D_ROLLBACK_BROADCAST.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO08C-verdict — ship-adapter отложен)

**Задача:** Решить, реализуем ли ship-adapter (08C-design) сейчас.

**Результат:** ОТЛОЖЕН, со структурным доказательством по коду: `PoseAdapter.Bind` невозможен на корабле — `HasCompetingWriter` (enabled `NetworkTransform(ServerAuthority)`), риск `SupportedStructure` (joints/несколько Rigidbody), требования `Bind` (Replicator + opt-in + префабы). Это миграция репликации кораблей, не малый gate; без топологии тестов (второй клиент) вслепую не шипим. Rebind в полёте остаётся на честном стабильном `stream_refused` (07J). Без кода.

**Проверка:** Построчный аудит (`PoseAdapter.cs:52–69, 408–435`, `ShipController.cs:34,41`). Компиляция не затрагивалась.

**Файлы:** `docs/world/floatingorigin/08C_SHIP_ADAPTER_DESIGN.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO08B-verify + T-FO08C-design)

**Задача:** Верификация ф8_18 («NPC продолжили свои пути») + следующий gate по плану.

**Результат:**
- Verify PASS, но честно: `NPC_RUNTIME/*` в логе — 0, `CarryCachesShifted(npcs=36)` как раньше. Все NPC сцены уже покрыты корнями (scene-placed) — сработал фикс 08A, ветка 08B осталась dormant-страховкой для спавнерных NPC из BootstrapScene. 14 `not close enough` после Completed — benign (тот же счётчик, что в ф8_17; палубные NPC видимы). Матрица 09A обновлена (городские NPC → PASS).
- T-FO08C-design: проект ship-adapter (rebind пилота через ParentLocal). Проверено: путь `ReactivateFromCurrentPose → StartParentStream` уже написан, не хватает только регистрации корабля; `ShipController` уже `IGlobalMotionActorParticipant`, server-authoritative Rigidbody. Риски и открытый вопрос authority зафиксированы. Кода нет — реализация следующим gate после ревью.

**Проверка:** Без кода — аудит + ф8_18. Компиляция не затрагивалась.

**Файлы:** `docs/world/floatingorigin/09A_ACCEPTANCE_MATRIX.md`, `docs/world/floatingorigin/08C_SHIP_ADAPTER_DESIGN.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO08B — рантайм-NPC участники сдвига)

**Задача:** Жалоба: городские NPC пропадают после F8 (ф8_17), несмотря на 08A. Диагноз: тела NPC в BootstrapScene (спавнер инстанцирует в активную сцену) — не участники, остаются в старых кордах; навмеш уезжает (серия `not close enough` после Completed из NavMeshSurface:221).

**Результат:** 3 правки: `NPC_RUNTIME/*` участники (`NetworkGameplayRoot`, палубные отсекаются containment-проверкой), `_agent.Warp` + проброс в social, новый `NpcSocialBrain.ApplyRebaseTranslation` (печёные вейпоинты). Попутно откачен конфликтующий `using System` (CS0104 Random).

**Проверка:** `refresh_unity` (force + compile) — PASS; `read_console` — 0 errors, 0 CS. Play Mode retest — NOT RUN (user-controlled: городские NPC → F8 → на месте, гуляют).

**Файлы:** `.../Network/GlobalMotionControlledRebaseSlice.cs`, `Scripts/AI/NpcBrain.cs`, `Scripts/AI/NpcSocialBrain.cs`, `docs/world/floatingorigin/08B_RUNTIME_NPC_PARTICIPANTS.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO08A — сдвиг домашней точки NPC)

**Задача:** Жалоба: внекорабельные NPC теряются после F8. Диагноз: `_spawnPoint` ставится при спавне и не едет — leash/flee/SetDestination тянут в досдвиговые координаты.

**Результат:** Одна строка: `ApplyRebaseTranslation` сдвигает и `_spawnPoint`. Обход slice уже был (07E), изменений slice не потребовалось. Первый тикет серии T-FO08 (механики).

**Проверка:** `refresh_unity` (force + compile) — PASS; `read_console` — 0 errors, 0 CS. Play Mode retest — NOT RUN (user-controlled: NPC вне кораблей → F8 → на месте).

**Файлы:** `Assets/_Project/Scripts/AI/NpcBrain.cs`, `docs/world/floatingorigin/08A_NPC_SPAWNPOINT_SHIFT.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO09A — матрица приёмки §4)

**Задача:** Свести критерии приёмки §4 в проверяемую матрицу со статусами по всем тикетам серии.

**Результат:** `09A_ACCEPTANCE_MATRIX.md`: 8 разделов, статусы PASS/PARTIAL/OPEN/BLOCKED с доказательством (лог/тикет) на каждый подпункт. PASS: F8/F9-цикл, ходьба, палуба, полёт (визуально), палубы, respawn, rollback, пикапы, камера, discontinuity. Ближайшие достижимые: кулдаун 30с, прыжок/бой после, шторм, посадка/выход через сдвиг, замеры. Блокеры: второй клиент, late join, save/load, ship-adapter, приёмка целиком. Живой документ.

**Проверка:** Без кода — сводка по существующим отчётам и логам. Компиляция не затрагивалась.

**Файлы:** `docs/world/floatingorigin/09A_ACCEPTANCE_MATRIX.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO07J — ветвь отказа в полёте, без кода)

**Задача:** Назвать точную ветвь `stream_refused;status=WaitingForControl` из ф8_16.

**Результат:** Найдена построчно: `CanPrepareControl` → World-ветка требует убрать сетевого предка, проверка `TryGetActor(ship)` падает (корабль не registered actor) → silent `DriverBlocked` без смены статуса (leftover `WaitingForControl` после `Bind`). Легальные пути (ParentLocal через ship-adapter / unparent-rebind-reparent) — вне best-effort, зафиксированы как gates T-FO08. Текущее поведение безопасно и стабильно (повторный F8 деградации не даёт).

**Проверка:** Без кода — аудит + стабильное воспроизведение (ф8_15, ф8_16). Компиляция не затрагивалась.

**Файлы:** `docs/world/floatingorigin/07J_PILOTED_REFUSAL_BRANCH.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO07I — отказ рестарта потока в полёте)

**Задача:** Разобрать `ActorRebound(ok=False:stream_refused)` из ф8_15 (F8 при пилотировании, `inShip=True`).

**Результат:** Штатный честный отказ, не баг: preflight не пишет World-baseline посаженному пилоту (сетевой предок запрещён). После: `WaitingForControl`, полёт продолжается, телепортов 0, ошибок 0. В маркер добавлен `status=` для точной ветви в следующем прогоне. Полноценный rebind в полёте — отдельный gate (потребителя потока пока нет).

**Проверка:** `refresh_unity` (force + compile) — PASS; `read_console` — 0 errors, 0 CS. Play Mode retest — NOT RUN (user-controlled: F8 в полёте → `status=` в маркере).

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionControlledRebaseSlice.cs`, `docs/world/floatingorigin/07I_PILOTED_REBIND_REFUSAL.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO07H — гейт координат глушил ввод в кресле)

**Задача:** В кресле мёртв весь ввод (WASD/ENTER/T/P/F-выход, жив только ESC) — диагностика по `инпут_1.txt`.

**Результат:** Причина — `Update:786` гейт `CanSimulateInCurrentCoordinates`. Baseline ставит `CoordinatesRequired=true` (sticky), посадка парентит игрока к `ShipRoot` → адаптер `WaitingForParent` (103 occurrences с frame 1170) → гейт закрыт каждый кадр → весь диспетч мёртв, F-выход мёртв (софтлок). Фикс: `if (!CanSimulateInCurrentCoordinates && !_inShip)` — в кресле координаты ведёт корабль, не игрок. Пеший режим без изменений.

**Проверка:** `refresh_unity` (force + compile) — PASS; `read_console` — 0 errors, 0 CS (только MCP-шум). Play Mode retest — NOT RUN (user-controlled: сесть в кресло → WASD/ENTER/T/P/F).

**Файлы:** `Assets/_Project/Scripts/Player/NetworkPlayer.cs`, `docs/world/floatingorigin/07H_SEATED_PLAYER_INPUT_GATE.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO07G — аудит посадки/parenting, без кода)

**Задача:** Проверить взаимодействие F8 с посаженным игроком (child ShipRoot) и рантайм-парентингом NPC/груза.

**Результат:** Действий не требуется. Посаженный игрок едет с корнем-участником (отдельно не регистрируется — покрыт `IsContainedByRegisteredRoot`); сдвиги deathY/платформы ему положены и безвредны; rebind читает мировую позицию; выход — live `GetExitPosition()`; ссылки — object refs. NPC parented-ветка кэш лишь перечитывает; cargo/visuals — children.

**Проверка:** Без кода — статический аудит. Компиляция не затрагивалась.

**Файлы:** `docs/world/floatingorigin/07G_BOARDING_PARENTING_AUDIT.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO07F — сдвиг штормовых ячеек)

**Задача:** Штормовые ячейки — чистые мировые данные + шейдер: без сдвига остались бы в старых координатах на десятки км. `WindManager` кэша не имеет (live-позиции), карта/компас не найдены.

**Результат:** `StormCellDirector.ApplyRebaseTranslation` (сдвиг + re-push в шейдер); slice в обоих путях (маркер `StormShifted`); клиент в handler (счётчик `storms=`). Best-effort.

**Проверка:** `refresh_unity` (force + compile) — PASS; `read_console` — 0 errors, 0 CS. Play Mode retest — NOT RUN (user-controlled: F8 при шторме).

**Файлы:** `Assets/_Project/Scripts/World/Clouds/StormCellDirector.cs`, `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionControlledRebaseSlice.cs`, `docs/world/floatingorigin/07F_STORM_CELL_SHIFT.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO07E-verify — пикапы по ф9_14 + аудит реестра)

**Задача:** Проверить фикс carry пикапов в игре.

**Результат:** PASS. Полный success-путь (`Completed`): `CarryCachesShifted(pickups=27,npcs=36)`, `ParticlesCleared(n=1)`, `NetworkPublished(58)`, ошибок 0. Визуально подтверждено: предметы перемещаются, остаются видимыми, подбираются. Дополнительно проверен `InteractableManager`: хранит ссылки на объекты (не позиции), дистанции считает live от `transform.position` — протухшего кэша нет, действий не требуется. Без изменений кода.

**Файлы:** `docs/world/floatingorigin/07E_PICKUP_NPC_CARRY_SHIFT.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO07E — сдвиг кэшей carry пикапов/NPC)

**Задача:** Жалоба: при F8 визуально теряются pickable предметы. Диагноз: `PickupDeckRide` carry прибавляет stale-дельту ≈ translation (двойной сдвиг) — предмет улетает с палубы; тот же паттерн у NPC fallback-carry.

**Результат:** `ApplyRebaseTranslation` на `PickupDeckRide` + `NpcBrain`; slice обходит поддеревья в обоих путях (маркер `CarryCachesShifted`); клиент — scene-wide сдвиг пикапов в handler. Best-effort.

**Проверка:** `refresh_unity` (force + compile) — PASS; `read_console` — 0 errors, 0 CS. Play Mode retest — NOT RUN (user-controlled: пикапы на палубе → F8 → на месте).

**Файлы:** `Assets/_Project/Scripts/Core/PickupDeckRide.cs`, `Assets/_Project/Scripts/AI/NpcBrain.cs`, `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionControlledRebaseSlice.cs`, `docs/world/floatingorigin/07E_PICKUP_NPC_CARRY_SHIFT.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO07D — аудит Rigidbody и пулов, без кода)

**Задача:** План §2 п.4 (velocities/sleep/constraints) + пулы объектов при сдвиге.

**Результат:** Чинить нечего. Rigidbody кораблей non-kinematic + Interpolate: slice трогает только Transform + SyncTransforms, velocities/sleep/constraints сохраняются по построению; доглэйд интерполяции 1–2 fixed-кадра, сетевая сторона закрыта DA-телепортом. Пулы (`VfxObjectPool`, `DamageNumberService`, cargo) позицию берут при выдаче — протухшего кэша нет. Снаряды в полёте и joints-handoff — отдельные треки.

**Проверка:** Без кода — статический аудит. Компиляция не затрагивалась.

**Файлы:** `docs/world/floatingorigin/07D_RIGIDBODY_POOL_AUDIT.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO07C — clear частиц при сдвиге)

**Задача:** План §2 п.6 (particles/trails/lines): world-space молнии veil/storm висели бы в старых координатах до смерти частиц. Остальное VFX уже local-space (аудит).

**Результат:** `ClearShiftedParticles` (сервер, поддеревья участников, маркер `ParticlesCleared`) в обоих путях; клиент — scene-wide clear в `OnRebaseShiftMessage` (счётчик в `ClientShiftApplied`). Best-effort. Полный VFX-handoff — отдельный gate.

**Проверка:** `refresh_unity` (force + compile) — PASS; `read_console` — 0 errors, 0 CS. Play Mode retest — NOT RUN (user-controlled: F8 в грозу → `ParticlesCleared(n>0)`).

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionControlledRebaseSlice.cs`, `docs/world/floatingorigin/07C_PARTICLE_CLEAR_ON_SHIFT.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO07B-verify — перепривязка по ф8_13)

**Задача:** Проверить drain → shift → rebind на прогоне F8.

**Результат:** PASS полностью. `ActorDrained` → `WorldFrameShifted(id=1,ok=True)` → `ActorRebound(ok=True,placed=True)`; поток: `active=False` → `active=True sequence=0`, binding `.../1/1/3` (discontinuity 2→3, lineage продолжается); игрок стабилен, `baselinePlaced=True`, телепортов 0, ошибок 0. Блокер DI закрыт для host-пути. Без изменений кода.

**Файлы:** `docs/world/floatingorigin/07B_ACTOR_REBIND_ACROSS_SHIFT.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO07B — перепривязка акторов через сдвиг)

**Задача:** Закрыть отказ 07A (`frame_has_bound_actors=1`): drain пилота → сдвиг фрейма → rebind + рестарт потока с той же global (блокер DI).

**Результат:** `RebindActorsAcrossFrameShift`: сбор адаптеров игроков сервера → `Unbind` (маркер `ActorDrained`) → существующий `ShiftWorldFrameOrigins` (теперь проходит) → на актора `Bind` + `TryCaptureWorld` (новый фрейм: та же global) + `StartWorldStream(Owner, truth, null)` (discontinuity lineage) + `PrepareBaseline` (маркер `ActorRebound(ok;placed)`). Rollback акторов не трогает (binding непрерывен). Ограничения в маркерах: второй клиент (чужой owner, rules=null) — отказ `stream_refused`, его поток down до следующего gate. Только существующие публичные пути, без новых контрактов/мутаций ядра.

**Проверка:** `refresh_unity` (force + compile, повтор после MCP-дисконнекта) — PASS; `read_console` — 0 errors, 0 CS. Play Mode retest — NOT RUN (user-controlled, Host: F8 → `ActorDrained` → `WorldFrameShifted(ok=True)` → `ActorRebound(ok=True)`, ревизии растут).

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionControlledRebaseSlice.cs`, `docs/world/floatingorigin/07B_ACTOR_REBIND_ACROSS_SHIFT.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO07A-verify — подтверждение отказа по ф8_12)

**Задача:** Проверить сдвиг фрейма на прогоне F8.

**Результат:** PASS. `WorldFrameShifted(id=1,ok=False:frame_has_bound_actors=1)` — ожидаемый отказ, реестр/definition не тронуты, `FailSession` нет, телепортов 0, ошибок 0, визуально ок. Без изменений кода.

**Файлы:** `docs/world/floatingorigin/07A_WORLD_FRAME_ORIGIN_SHIFT.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO07A — сдвиг origin фрейма мира)

**Задача:** Первый executable шаг T-FO07 к блокеру DI: увести `Frame.Origin` вслед за контентом (`newOrigin = oldOrigin.Translated(-T)`), сохранив global-идентичность пилота.

**Результат:** `GlobalMotionWorld.RegisteredFrameIds()` + `TryShiftFrameOrigin` (fail-closed; при bound actors отказ `frame_has_bound_actors`, ядро immutable не тронуто, RunGeneration сохраняется); `GlobalMotionPlayerBootstrap.TryUpdateFrameDefinition` (синк definition + lease, иначе `EnsureFrames` уронит сессию); slice вызывает после `Completed` best-effort, маркер `WorldFrameShifted(id;ok=...)` на фрейм. Ожидаемо сегодня: отказ `frame_has_bound_actors=1` (пилот bound) — игра без изменений, перепривязка актора следующий слайс (07B).

**Проверка:** `refresh_unity` (force + compile) — PASS; `read_console` — 0 errors, 0 CS. Play Mode retest — NOT RUN (user-controlled: F8 → `WorldFrameShifted(...frame_has_bound_actors=1)`, без изменений игры).

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionWorld.cs`, `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionPlayerBootstrap.cs`, `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionControlledRebaseSlice.cs`, `docs/world/floatingorigin/07A_WORLD_FRAME_ORIGIN_SHIFT.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO06DF-verify2 — повторный F8 по ф8_11)

**Задача:** Проверить повторный F8 через ~10с после первого.

**Результат:** PASS. Первый F8 — полный успех (`Completed`, frame=2). Второй — корректно `Rejected(no_rebase_plan:localFocus=[50.43, -57.84, 63.82])`: игрок у origin, порог 256 не превышен, транзакция не стартовала (ни Apply, ни маркеров). Игрок стабилен, телепортов после 0, ошибок 0. Честная оговорка: путь кулдауна палуб DF этим тестом напрямую не задет (rejection до движения — дрейфа нет); для него нужен отход >256м и второй F8 в пределах 30с. Без изменений кода.

**Файлы:** `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO06DI — блокер global-фрейма, без кода)

**Задача:** Проверить инвариант global-потока пилота через F8: публикуемая global-позиция должна сохраняться (план §2.1).

**Результат:** БЛОКЕР подтверждён статически: `TryCaptureWorld → ToGlobal(local)`, а `Frame.Origin` immutable и не едет со slice → публикуемая global прыгает ровно на translation (поток жив: revision/sequence растут в ф8_10). Потребитель (checkpoint source T-FO06C) сохранил бы прыжок. Латентно: в живой игре потребителя global-потока нет (T-FO06B не подключён), single-host не страдает. Точечный фикс отклонён: требует ломки immutable-ядра + 600 pure-проверок; хак через `ReactivateFromCurrentPose` легализовал бы прыжок. Нужен gate уровня T-FO07 (замена фрейма + перепривязка акторов). Критерии приёмки зафиксированы в отчёте.

**Проверка:** Без кода — аудит + revision/sequence из ф8_10. Компиляция не затрагивалась.

**Файлы:** `docs/world/floatingorigin/06DI_GLOBAL_FRAME_ORIGIN_BLOCKER.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO06DH-verify — хост-тест по ф8_10)

**Задача:** Проверить DH-код на хосте с одним игроком (мультиплеер пока NOT RUN).

**Результат:** PASS. Полная цепочка, `BroadcastShifted(sent=True,frame=2)` при нуле клиентов, гард хост не заблокировал, телепортов 0, ошибок 0, визуально ок. Без изменений кода.

**Файлы:** `docs/world/floatingorigin/06DH_HOST_AND_SECOND_CLIENT_PREP.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO06DH — Host + второй клиент, подготовка без тестов)

**Задача:** Подготовить код под топологию Host + второй клиент, без запуска тестов (зафиксировать для будущей мультиплеер-отладки). Три дыры: участники — только локальный игрок; F8 на клиенте выполнялся бы локально без authority; client-side состояние второго клиента никто не сдвигал.

**Результат:** (1) Участники — все `ConnectedClients[].PlayerObject` (`PLAYER_FRAME/REMOTE_<id>`). (2) `RequestControlledRebase` отклоняет не-сервер (`Rejected(rebase_requires_server)`). (3) Broadcast сдвига через `CustomMessagingManager` (`FO06_REBASE_SHIFT`, `RebaseShiftMessage : INetworkSerializable`, только проверенные overloads NGO): отправка после `Completed`, приёмник в `OnEnable/OnDisable` (+ добивка в `Update`), сервер игнорирует, клиент сдвигает только локальное (камера + deathY/платформа), маркеры `BroadcastShifted`/`ClientShiftApplied`. Сцена/префабы не менялись. Late join, потери пакетов, UX-заглушка F8 на клиенте — открытые gates.

**Проверка:** `refresh_unity` (force + compile) — PASS; `read_console` — 0 errors, 0 CS. Мультиплеер Play Mode — NOT RUN по поручению.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionControlledRebaseSlice.cs`, `docs/world/floatingorigin/06DH_HOST_AND_SECOND_CLIENT_PREP.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO06DG-verify — подтверждение платформы по ф8_9)

**Задача:** Проверить сдвиг кэша платформы: F8 стоя на палубе.

**Результат:** PASS полностью. Было `[40210.81, 2504.69, 40075.14]` → стало `[18.81, -55.32, -116.86]` стабильно; `onPlatform=True` все 583 записи после; `PlatformCarry` дельты сантиметровые, флинга нет; телепортов 0, ошибок 0. Без изменений кода.

**Файлы:** `docs/world/floatingorigin/06DG_PLATFORM_CACHE_SHIFT.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO06DG — сдвиг кэша платформы)

**Задача:** Аудит `ApplyPlatformCarry`: `deltaPos = platform.position - _platformLastPos` без верхнего клампа. F8 на палубе → первый кадр даёт дельту ≈ translation (десятки км) в единый Move → флинг сквозь геометрию. Во всех логах `onPlatform=False`, баг не наблюдался — чиним заранее.

**Результат:** `NetworkPlayer.ApplyRebaseTranslation` сдвигает `_platformLastPos` + zero `_platformDelta`; `ShiftPlayerRespawnReference` расширен/переименован в `ShiftPlayerFrameReferences` (трекер + платформа за вызов, маркер/флаг прежние).

**Проверка:** `refresh_unity` (force + compile) — PASS; `read_console` — 0 errors, 0 CS. Play Mode retest — NOT RUN (user-controlled: F8 на палубе, `onPlatform=True`).

**Файлы:** `Assets/_Project/Scripts/Player/NetworkPlayer.cs`, `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionControlledRebaseSlice.cs`, `docs/world/floatingorigin/06DG_PLATFORM_CACHE_SHIFT.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO06DF-verify — подтверждение палуб по ф8_8)

**Задача:** Проверить уведомление палуб на прогоне F8.

**Результат:** PASS полностью. `DecksNotified(decks=20)`, все 20 палуб `Registered at` в сдвинутых координатах, игрок стабильно `(56.004, -57.835, 64.000)`, телепортов 0, ошибок 0. Без изменений кода.

**Файлы:** `docs/world/floatingorigin/06DF_DECK_REBASE_NOTIFICATION.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO06DF — уведомление палуб о сдвиге)

**Задача:** Аудит ShipDeckNav: дрейф-детектор сам перерегистрирует 20 палуб после F8 (подтверждено ф8_7), но 30с кулдаун проглотил бы повторный сдвиг — палубы молча остались бы на stale-навмеше. Чиним заранее: в логе такое выглядело бы как «всё ок».

**Результат:** `ShipDeckNav.NotifyWorldRebased()` (static, сервер): сброс `_nextReregistrationTime` живым инстансам; Unregister + очередь 1/кадр — штатным путём. Slice вызывает в обоих путях, маркер `DecksNotified(decks=N)`, идемпотентно, без флага.

**Проверка:** `refresh_unity` (force + compile) — PASS; `read_console` — 0 errors, 0 CS. Play Mode retest — NOT RUN (user-controlled: F8 → `DecksNotified(decks=20)`; второй F8 в пределах 30с → палубы снова Registered).

**Файлы:** `Assets/_Project/Scripts/Ship/ShipDeckNav.cs`, `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionControlledRebaseSlice.cs`, `docs/world/floatingorigin/06DF_DECK_REBASE_NOTIFICATION.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO06DE-verify — подтверждение камеры по ф8_7)

**Задача:** Проверить безусловный сдвиг collision на прогоне F8.

**Результат:** PASS полностью. `CameraShifted(ok=True)`, `collisionPos` после `Completed` — `(59.875, -57.215, 63.664)` рядом с игроком (раньше навсегда stale `(39994.99, 2502.79, 40002.47)`). Полная цепочка до `Completed`, телепортов 0, ошибок 0, «визуально всё ок» подтверждено. Без изменений кода.

**Файлы:** `docs/world/floatingorigin/06DD_CAMERA_HISTORY_SHIFT.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO06DE — безусловный сдвиг collision камеры + верификация f8_6)

**Задача:** Из `f8_6.txt`: `CameraShifted(ok=True)` работает, но `collisionPos` после `Completed` навсегда `(39994.99, 2502.79, 40002.47)` — dormant API сдвигал `_lastCollisionPos` только при `_wasColliding`. Функционально безвредно (потребляется лишь в anti-pop окне при colliding), но мусорит в evidence-лог и маскирует настоящий stale.

**Результат:** Гвард убран — сдвиг безусловный. Единственный телепорт в f8_6 — досдвиговый штатный spawn-fall респаун (y=-7.33 → точка спавна), после `Completed` телепортов 0, ошибок 0.

**Проверка:** `refresh_unity` (force + compile) — PASS; `read_console` — 0 errors, 0 CS. Play Mode retest — NOT RUN (user-controlled: F8 → `collisionPos` около игрока в новых координатах).

**Файлы:** `Assets/_Project/Scripts/Core/SpringArmCamera.cs`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO06DD — сдвиг истории камеры)

**Задача:** После F8 `collisionPos` навсегда в досдвиговых координатах (f8_3–f8_5). Dormant `TryApplyGlobalMotionCameraTranslation` (T-FO06AX) slice не вызывал. Риск: anti-pop окно после столкновения в момент F8 возвращает камеру к старой точке — поп на десятки км.

**Результат:** Slice вызывает dormant API: success `+translation` (флаг `_cameraShiftApplied`), rollback назад только при флаге. Маркер `CameraShifted(ok=...)`. lagSpeed/collisionExitTime сдвига не требуют; полный camera rollback через snapshot — отдельный gate.

**Проверка:** `refresh_unity` (force + compile) — PASS; `read_console` — 0 errors, 0 CS. f8_5 верифицирован отдельно: `Completed` + `NetworkPublished(58)` + `RespawnShifted(-2560)`, 0 телепортов, 0 ошибок — F8-путь полностью работает. Play Mode DD retest — NOT RUN (user-controlled).

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionControlledRebaseSlice.cs`, `docs/world/floatingorigin/06DD_CAMERA_HISTORY_SHIFT.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO06DC-verify — подтверждение флага по f9_5)

**Задача:** Проверить фикс DC на свежем прогоне: одно нажатие F9.

**Результат:** PASS полностью. `RollbackCompleted`, `NetworkPublished(teleported=58,skipped=0,errors=0)`, `RespawnShifted` отсутствует, `deathY=0.000` стабильно, телепортов после rollback — 0, игрок стоит на `(39992.01, 2502.17, 40000.00)`, ошибок — 0. «Ничего визуально не произошло» = корректный результат F9 (apply + restore, net zero). Изменений кода нет, только верификация.

**Файлы:** `docs/world/floatingorigin/06DC_RESPAWN_SHIFT_FLAG.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO06DC — флаг прямого сдвига deathY)

**Задача:** Из `f9_4.txt`: после F9-rollback игрок неуправляем, вечные телепорты к одной точке. Причина: прямой сдвиг deathY только на success-пути, а rollback сдвигал назад безусловно → `deathY=2560` при игроке на y=2502, условие `y <= deathY` всегда истинно.

**Результат:** Флаг `_respawnShiftApplied` (сброс в начале транзакции): success ставит `true`, rollback сдвигает назад только при `true`. Вердикты по логам: `f8 to f9` — F8 успех, затем F9 `Rejected(no_rebase_plan)` (штатно: F9 не «отмена F8», откатывать нечего); `f8_4` — полный успех, джиттер ушёл (DA+DB работают); `f9_4` — баг тикета, исправлен.

**Проверка:** `refresh_unity` (force + compile) — PASS; `read_console` — 0 errors, 0 CS. Play Mode retest — NOT RUN (user-controlled: свежий прогон → F9 → НЕТ `RespawnShifted`, deathY=0, игрок управляем).

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionControlledRebaseSlice.cs`, `docs/world/floatingorigin/06DC_RESPAWN_SHIFT_FLAG.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO06DB — rebase-aware порог падения)

**Задача:** Из `f8_3.txt`: после успешного F8 игрок «подпрыгивает на месте» — вечный цикл `respawn.Update(y=-57.8, deathY=0) → FallThresholdReached → TeleportRpc` каждые ~0.5с. Причина: `_deathY=0` абсолютный, а после сдвига -2560 легитимная земля (палубы, y≈-58) ниже порога. F9 (`f9_3.txt`) отработал штатно: `RollbackCompleted` — «нет изменений» и есть ожидаемый результат rollback.

**Результат:** `PlayerRespawnTracker.ApplyRebaseTranslation`: `_deathY += translation.y` + сброс таймера. Slice вызывает раз за транзакцию: успех `+plan.LocalTranslation`, rollback `-request.Plan.LocalTranslation` (корень в `_rollbackPlayerRoot`, очистка в `finally`). Маркер `runtimeRebase.RespawnShifted(dy=...)`. Найдено вне scope: `camera collisionPos` навсегда остаётся в досдвиговых координатах (следующий gate); повторный F8 корректно `Rejected(no_rebase_plan)`.

**Проверка:** `refresh_unity` (force + compile) — PASS; `read_console` — 0 errors, 0 CS. Play Mode retest — NOT RUN (user-controlled).

**Файлы:** `Assets/_Project/Scripts/Player/PlayerRespawnTracker.cs`, `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionControlledRebaseSlice.cs`, `docs/world/floatingorigin/06DB_REBASE_AWARE_RESPAWN_THRESHOLD.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO06DA — network teleport publication после controlled rebase)

**Задача:** Закрыть gap из 06CY («NGO baseline publication after rebase: NOT integrated»): F8 завершается `Completed`, мир сдвигается (~56 км), но stock `NetworkTransform` кораблей/станций хранят досдвиговые буферы интерполяции — клиенты интерполируют сдвиг как обычное движение (в f8_2 при этом 0 errors, разнос визуально-сетевой).

**Результат:** Новая фаза `PublishNetworkTeleport` в `GlobalMotionControlledRebaseSlice`: после `Validated` (и симметрично в `Rollback` после восстановления) на сервере для каждого участника обходятся активные `NetworkTransform` в поддереве и вызывается `nt.Teleport(t.position, t.rotation, t.localScale)` — значения не меняются, сбрасывается только флаг интерполяции. Только при `CanCommitToTransform`, иначе счётчик skipped; ошибки — в счётчик errors, транзакцию не валят (best-effort). Маркер evidence: `runtimeRebase.NetworkPublished(teleported=N;skipped=M;errors=K)`; без сервера — `skipped:no_server_authority`. Поток пилота (`GlobalMotionReplicator`, global-координаты) инвариантен к сдвигу и не трогается. Rigidbody velocities/sleep и NavMesh rebuild — вне scope (отдельные gates).

**Проверка:** `refresh_unity` (force + compile) — PASS; `read_console` — 0 errors. Play Mode F8/F9 retest — NOT RUN (user-controlled).

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionControlledRebaseSlice.cs`, `docs/world/floatingorigin/06DA_NETWORK_TELEPORT_PUBLICATION.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-13 (T-FO06CZ — rebase scope inactive roots + executor identity-drift survivability)

**Задача:** Исправить два дефекта из пользовательских логов `f8_1.txt`/`f9_1.txt`: (1) отключённый корень `SPAWN_TEST cult` ошибочно попадал в scope controlled rebase и отклонял подготовку (`stale_participant`), (2) `GlobalSceneNativeExecutor` не переживал identity mismatch и аварийно выключал NGO (`Fault → Shutdown`), из-за чего исчезал визуальный мир.

**Результат:** (1) `GlobalMotionControlledRebaseSlice.TryBuildParticipants` теперь исключает корни с `activeInHierarchy == false` из participant scope с логом `[T-FO06CZ] Inactive scene roots excluded from rebase scope: ...`. (2) `RequireIdentity` переписан на именованный диагноз (`TryDescribeIdentityChange`: `parent_changed`/`scene_changed`/`source_id_changed`/`marker_destroyed`/`activation_flag_changed`/`network_object_lost`/`frame_identity_changed` с sourceId/expected/actual; канонический префикс `Bound source/frame/scene/parent identity changed:` сохранён). Per-frame re-check уже-recorded источника маршрутизируется через `TryRequireRecordedIdentity` → `FaultSteadyState`: именованный `[T-FO06CZ]` error, `CanAcceptScenePeer=false`, ledger tickets `MarkFaulted`, **NGO session сохраняется**. `HasPreparedPlacement => _installed && (!_faulted || _networkRan)`: fault после старта сети не отзывает placement, bootstrap деградирует в существующую ветку `scene_admission_wait`, а не `FailSession → Shutdown`. Незакоммиченный перенос триггеров F8/F9 на Input System (`wasPressedThisFrame`) входит в тот же дифф.

**Границы:** Writer identity drift остаётся неустановленным — проверенные код-пути окна (`ShipPositionServer.ApplyRestore`, `EnterDocked/ExitDocked`, `ApplyPersistenceFreeze`, `NpcShipController.RestoreFromSave`, `NpcShipWorld.RestoreNpcState`, `DockingWorld.AssignPad`, `ShipDeckNav.Register`) не трогают parent/scene каталогизированных объектов. Следующий occurrence будет именованным в `[T-FO06CZ]`. Pre-admission fail-closed сохранён: drift на ещё не recorded источнике и все прочие `Fault()` пути (disable/destroy/timeout/spawn failure) по-прежнему останавливают сессию. `SPAWN_TEST cult` остаётся в сцене (тестовый контент).

**Проверка:** `refresh_unity` (force + compile) — PASS; `read_console` — 0 errors, 0 CS; `git diff BootstrapScene.unity | grep GlobalObjectIdHash` — empty (BootstrapScene не изменён). F8/F9 retest — NOT RUN (user-controlled).

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionControlledRebaseSlice.cs`, `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalSceneNativeExecutor.cs`, `docs/world/floatingorigin/06CZ_REBASE_SCOPE_AND_IDENTITY_DRIFT_FIX.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-12 (T-FO06CY — concrete controlled rebase vertical slice)

**Задача:** Прекратить расширение pure floating-origin contracts и подготовить первый реальный user-controlled runtime rebase slice без запуска Play Mode.

**Результат:** Добавлен `GlobalMotionControlledRebaseSlice` и установлен на `NetworkManager` в `BootstrapScene`. Slice явно ограничен загруженными root-объектами `WorldScene_0_0` и локальным NGO PlayerObject, если игрок не входит в уже зарегистрированный world root. Используется существующий `GlobalMotionRebaseCoordinator`, `OriginRebasePlan`, explicit freeze/capture/apply/physics-sync/validate/publish/commit и обратный путь rollback с восстановлением snapshots. Триггеры пользовательские: `F8` — успешный путь, `F9` — принудительный validation failure для проверки rollback. Evidence phases пишутся через существующий `[T-FO06Y]` probe как `runtimeRebase.*`.

**Исправление плана:** После достижения достаточных контрактных границ продолжалось дробление на новые pure contracts вместо runtime-интеграции. Это признано ошибкой планирования и зафиксировано как причина задержки первого реального rebase. Новых pure contracts в этой итерации не добавлялось.

**Границы интерпретации:** Переход `y≈0 → y≈2502` в предыдущем capture — обычный spawn teleport из `BootstrapScene` на игровую локацию, а не floating-origin rebase. Сообщения `Failed to create agent because it is not close enough to the NavMesh` остаются известной legacy-проблемой и исключены из floating-origin acceptance.

**Проверка:** `check_compile_errors` — PASS; BootstrapScene сохранён с новым component binding. Play Mode и screenshots не запускались. Успешный runtime capture, rollback capture и post-rebase NGO baseline continuity остаются `NOT RUN` / `NOT INTEGRATED` до ручного пользовательского теста.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionControlledRebaseSlice.cs`, `docs/world/floatingorigin/06CY_CONTROLLED_REBASE_VERTICAL_SLICE.md`, `Assets/_Project/Scenes/BootstrapScene.unity`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-12 (T-FO06CX — runtime capture review 02)

**Задача:** Разобрать пользовательский Play Mode capture `Q:\Project-c_logs\02.txt` точечно и определить следующий implementation gate.

**Результат:** Capture содержит `9,580` строк, `827` T-FO06Y records, `frame=257..1080`, binding `4979100810912560704/94/1/1/2`. Подтверждены initial baseline, NGO control/ticks, движение, один jump, стабильные `165/165` summary с `adapter=Ready`, `baselinePlaced=True`, `decks=20` и pointwise passenger readiness. `313` non-zero movement records, `745` grounded records; `onPlatform=True` и `inShip=True` не наблюдались.

**Негативный результат:** В capture нет `rebase`, `rollback`, `manifest`, `admission` или `runtimeRebase` markers. Ошибок и исключений нет. `240` NavMesh agent warnings отмечены пользователем как старая известная ошибка и исключены из floating-origin acceptance. Игрок начинает около `y=1`, падает ниже `deathY`, а поздние summary находятся около `y=2502`; этот файл не доказывает controlled rebase и не фиксирует полный writer transition. Camera continuity остаётся inconclusive из-за поздних `camera.LateUpdate.skip(cursor=None)`.

**Решение:** `runtimeRebaseReadiness=NOT_READY`. Не добавлять новый pure contract и не устанавливать driver. Следующий узкий этап — instrumentation writer transition `y≈0 → y≈2502` и отдельный пользовательский capture с явными user-controlled rebase markers.

**Файлы:** `docs/world/floatingorigin/06CX_RUNTIME_CAPTURE_REVIEW_02.md/.json`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-12 (T-FO06CW — ShipDeck identity publication bridge)

**Задача:** После `T-FO06CV` создать dormant explicit bridge для публикации owner-reviewed стабильной identity корабля в существующий ShipDeck lifecycle producer binding, не выполняя runtime caller binding.

**Результат:** Создан `GlobalMotionShipDeckIdentityPublicationBridge`. Bridge принимает только caller-supplied `ShipController.ShipPersistentId` и supplemental `NetworkObjectId`, требует роль `NpcShipController`, оба ingress `ShipRegistered | ShipInvalidated`, owner/server/protocol ownership и отдельное подтверждение terminal invalidation. Он проверяет `ShipCrewManifest.shipId`, публикует identity ровно один раз, forwarding registration/invalidation выполняет через `GlobalMotionShipDeckPassengerLifecycleProducerBinding` и делегирует generation source без создания generations.

**Проверка:** T-FO06CW validator `11/11 PASS`; regression T-FO06CV `11/11`, T-FO06CU `10/10`, T-FO06CT `12/12`; `check_compile_errors=No compile errors`; обе новые scripts `validate_script=0 warnings / 0 errors`; Play Mode и screenshots не запускались.

**Граница:** Bridge остаётся dormant и не подключается к `NpcShipController.OnNetworkSpawn/OnNetworkDespawn`; caller binding, provider, adapter set, runtime driver, `BootstrapScene`, сцены и prefabs не изменялись. Persistence fallback identity, terminal invalidation timing и lifecycle ordering остаются UNVERIFIED; `GlobalMotionNativeAdapterSet=EMPTY / UNSEALED`, `runtimeRebaseReadiness=NOT_READY`, search outside audited paths `INCONCLUSIVE`.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionShipDeckIdentityPublicationBridge.cs`, `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionShipDeckIdentityPublicationBridge.cs`, `docs/world/floatingorigin/06CW_SHIP_DECK_IDENTITY_PUBLICATION_BRIDGE.md/.json`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-12 (T-FO06CV — ShipDeck lifecycle stable identity/source boundary)

**Задача:** После `T-FO06CU` определить source-level stable protocol identity для ShipDeck lifecycle и зафиксировать explicit boundary до caller binding.

**Результат:** Read-only audit подтвердил `ProjectC.Player.ShipController.ShipPersistentId` как единственный source-level кандидат. При заданном `_shipPersistentId` используется explicit persistence ID; при пустом поле fallback строится из `scene.name/gameObject.name` и требует owner review для rename/pool/scene-reload сценариев. `ShipCrewManifest.shipId` используется только как explicit consistency cross-check. `NpcShipController.NpcInstanceId`, сформированный из `NetworkObjectId` с sentinel bit, отвергнут как protocol identity.

**Реализация:** Добавлены `GlobalMotionShipDeckStableIdentityBoundary` и pure validator. Boundary требует caller-supplied persistent ID, supplemental network identity, owner review, server/protocol ownership и отдельное подтверждение terminal invalidation owner-а. Generations и lifecycle receipts не создаются.

**Проверка:** Validator `11/11 PASS`; `check_compile_errors=No compile errors`; новые scripts `0 warnings / 0 errors`; Play Mode не запускался.

**Граница:** `NpcShipController`, `ShipCrewSpawner`, `NpcBrain`, `ShipDeckNav`, provider, adapter set, combined host, `BootstrapScene`, сцены и prefabs не изменялись. Identity persistence across pool/scene reload, terminal invalidation timing и lifecycle ordering остаются UNVERIFIED; `runtimeRebaseReadiness=NOT_READY`; search outside audited paths `INCONCLUSIVE`.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionShipDeckStableIdentityBoundary.cs`, `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionShipDeckStableIdentityBoundary.cs`, `docs/world/floatingorigin/06CV_SHIP_DECK_LIFECYCLE_STABLE_IDENTITY_AND_SERVER_BOUNDARY.md/.json`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-12 (T-FO06CU — ShipDeck lifecycle caller binding decision gate)

**Задача:** После `T-FO06CT` зафиксировать owner-reviewed caller boundary для `NpcShipController`, `ShipCrewSpawner`, `NpcBrain` и `ShipDeckNav`, не подключая runtime seam без stable protocol identity и terminal invalidation evidence.

**Результат:** Создан pure `GlobalMotionShipDeckLifecycleCallerBindingContract`, принимающий explicit caller role, caller-supplied stable `ShipId`, supplemental `ShipNetworkObjectId`, ingress mask, terminal invalidation support и server/protocol ownership. Contract ничего не выводит из `NetworkObjectId`, `NpcInstanceId`, object references, callback order или `ShipDeckNav.RegistrationGeneration`; generations и lifecycle receipts остаются ответственностью producer bridge/coordinator.

**Решение:** `NpcShipController` — кандидат для registration/invalidation, `ShipCrewSpawner` — candidate crew lifecycle source, `NpcBrain` — attach/detach seam, `ShipDeckNav` — readiness prerequisite. Runtime binding не выполнялся: stable protocol `ShipId`, unified producer ownership и terminal invalidation boundary не подтверждены.

**Проверка:** Validator `ValidateGlobalMotionShipDeckLifecycleCallerBindingContract`: `10/10 PASS`; `check_compile_errors=No compile errors`; новые scripts `validate_script=0 warnings / 0 errors`; Play Mode не запускался.

**Граница:** Caller scripts, combined host, provider, `GlobalMotionNativeAdapterSet`, runtime driver, `BootstrapScene`, сцены и prefabs не изменялись. `runtimeRebaseReadiness=NOT_READY`; search outside audited paths остаётся `INCONCLUSIVE`. Следующий этап — owner-reviewed stable identity/concrete server boundary, затем отдельный runtime caller binding/evidence gate.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionShipDeckLifecycleCallerBindingContract.cs`, `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionShipDeckLifecycleCallerBindingContract.cs`, `docs/world/floatingorigin/06CU_SHIPDECK_LIFECYCLE_CALLER_BINDING_DECISION_GATE.md/.json`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-12 (T-FO06CT — ShipDeck lifecycle producer binding and explicit fact-source ingress)

**Задача:** После `T-FO06CS` создать explicit binding façade между reviewed server/gameplay fact callers и producer bridge, сохранить accepted lifecycle receipts и подготовить typed active-passenger handoff без discovery, synthetic identity и runtime activation.

**Результат:** Создан `GlobalMotionShipDeckPassengerLifecycleProducerBinding`, реализующий `IGlobalMotionShipDeckPassengerGenerationSource`. Binding делегирует четыре typed ingress в T-FO06CS bridge, сохраняет только accepted downstream receipts, фиксирует stable `ShipId`/supplemental `ShipNetworkObjectId`/coordinator-owned ship lifetime generation, поддерживает active passenger roster, exact detach, terminal invalidation и deterministic sorted handoff через `GlobalMotionShipDeckPassengerLifecycleSourceBindingContract`. После invalidation дальнейшие операции fail closed; rejected ingress не мутирует state.

**Проверка:** Pure Edit Mode validator `ValidateGlobalMotionShipDeckPassengerLifecycleProducerBinding`: `12/12 PASS`. Regression T-FO06CS: `11/11 PASS`. `check_compile_errors=No compile errors`; обе новые scripts `validate_script=0 warnings / 0 errors`; Play Mode не запускался.

**Граница:** Реальные callers `NpcShipController`, `ShipCrewSpawner`, `NpcBrain`, `ShipDeckNav` не bound. Combined host, provider, `GlobalMotionNativeAdapterSet`, runtime driver, `BootstrapScene`, сцены и prefabs не изменялись. `runtimeRebaseReadiness=NOT_READY`; search outside audited paths остаётся `INCONCLUSIVE`. Следующий этап — owner-reviewed/runtime caller boundary и пользовательский evidence capture, а не автоматическая установка binding.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionShipDeckPassengerLifecycleProducerBinding.cs`, `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionShipDeckPassengerLifecycleProducerBinding.cs`, `docs/world/floatingorigin/06CT_RUNTIME_CALLER_BINDING_AND_FACT_SOURCE_INGRESS.md/.json`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-12 (T-FO06CS — ShipDeck lifecycle producer/bridge implementation gate)

**Задача:** После `T-FO06CR` реализовать concrete explicit server/protocol-owned producer/bridge, который владеет одним `GlobalMotionShipDeckPassengerLifecycleCoordinator`, принимает все четыре lifecycle ingress и возвращает T-FO06CO mapping только для accepted facts.

**Результат:** Создан runtime-independent `GlobalMotionShipDeckPassengerLifecycleProducerBridge`, реализующий `IGlobalMotionShipDeckPassengerGenerationSource` и владеющий ровно одним coordinator instance. `TryRegisterShipServerAuthorized`, `TryAttachPassengerServerAuthorized`, `TryDetachPassengerServerAuthorized` и `TryInvalidateShipServerAuthorized` требуют caller-supplied stable protocol `ShipId`/passenger identity, explicit supplemental `ShipNetworkObjectId`, ownership flags и expected lineage. Все facts проходят coordinator `TryAccept`; coordinator единолично выдаёт ship lifetime/attachment generations и ledger ordinals. Только accepted receipts преобразуются через T-FO06CO `TryMap`; rejected facts возвращают default mapping.

**Fail-closed:** missing ownership/IDs, stale or mismatched lineage, duplicate active attachment, invalid detach, out-of-order, duplicate registration и post-invalidation facts отклоняются без mapping output. Bridge не использует `IsSpawned`, `NetworkObjectId` как stable protocol identity, Unity/NGO object references, callback order, `ShipDeckNav.RegistrationGeneration` или host-local binding generation.

**Проверка:** Новый pure Edit Mode validator `ValidateGlobalMotionShipDeckPassengerLifecycleProducerBridge`: `11/11` PASS. `check_compile_errors=No compile errors`; обе новые scripts `validate_script=0 warnings / 0 errors`; Play Mode не запускался.

**Граница:** Runtime caller binding не выполнялся. `NpcShipController`, `ShipCrewSpawner`, `NpcBrain`, `ShipDeckNav`, `GlobalMotionShipDeckCombinedTransactionHost`, provider, adapter set, `BootstrapScene`, сцены и prefabs не изменялись и не связывались; `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionShipDeckPassengerLifecycleProducerBridge.cs`, `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionShipDeckPassengerLifecycleProducerBridge.cs`, `docs/world/floatingorigin/06CS_SHIP_DECK_LIFECYCLE_PRODUCER_BRIDGE_IMPLEMENTATION.md/.json`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-12 (T-FO06CR — ShipDeck lifecycle producer owner-review gate)

**Задача:** После `T-FO06CQ` провести owner-review proposed ShipDeck lifecycle producer-а и определить, существует ли один legitimate server/protocol owner для `ShipRegistered`, `PassengerAttached`, `PassengerDetached` и `ShipInvalidated`.

**Результат:** Gate закрыт как **IMPLEMENTATION-BLOCKED**: в audited paths нет legitimate single server/protocol owner со stable protocol `ShipId`/passenger identity, coordinator-issued ship/attachment generations, complete four-phase ownership, contiguous ordering и terminal invalidation. `NpcShipController`, `ShipCrewSpawner`, `NpcBrain` и `ShipDeckNav` остаются раздельными seams и не promoted в producer: registration/despawn, spawn/reuse, attach/detach и NavMesh readiness по отдельности не дают unified protocol owner. Synthetic producer creation и inference из `IsSpawned`, `NetworkObjectId`, Unity/NGO object references, `ShipDeckNav.RegistrationGeneration`, callback order и host-local binding generation явно отклонены. Требуется explicit owner evidence для всех четырёх facts, coordinator-issued generations, ordering, terminal invalidation и typed handoff через `GlobalMotionShipDeckPassengerLifecycleCoordinator.TryAccept`.

**Граница:** Только документация изменена. Proposed producer не создавался; coordinator и typed handoff остаются dormant; provider/adapter/`BootstrapScene` binding не выполнялись; сцены, префабы и runtime configuration не изменялись; Play Mode не запускался. `runtimeRebaseReadiness=NOT_READY`; search outside audited paths остаётся `INCONCLUSIVE`.

**Файлы:** `docs/world/floatingorigin/06CR_SHIP_DECK_LIFECYCLE_PRODUCER_OWNER_REVIEW_GATE.md/.json`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-12 (T-FO06CQ — ShipDeck lifecycle fact-source ownership and explicit ingress decision gate)

**Задача:** После `T-FO06CP` выполнить docs-only ownership review для четырёх ShipDeck lifecycle ingress, определить legitimate server/protocol owner, concrete source seam, required identity/generation/lineage и explicit mapping path в coordinator `TryAccept`.

**Результат:** Для `ShipRegistered`, `PassengerAttached`, `PassengerDetached` и `ShipInvalidated` зафиксированы exact seams `NpcShipController`, `ShipCrewSpawner`, `NpcBrain` и `ShipDeckNav`, но complete legitimate producer не найден. Решение остаётся **INTEGRATION-BLOCKED**: stable protocol identities, coordinator-owned ship/attachment generations, strict ledger order, server/protocol ownership и terminal invalidation должны приходить как explicit facts. Inference из `IsSpawned`, `NetworkObjectId`, Unity/NGO references, callback order, `ShipDeckNav.RegistrationGeneration` и host-local binding generation явно отклонён. Mapping определён как reviewed producer → `GlobalMotionShipDeckPassengerLifecycleCoordinator.TryAccept` → typed coordinator handoff → combined host; mapping и runtime binding не выполнялись.

**Граница:** Только документация изменена. Coordinator и handoff остаются dormant; provider/adapter/`BootstrapScene` binding не выполнялись; сцены, префабы и runtime configuration не изменялись; Play Mode не запускался. `runtimeRebaseReadiness=NOT_READY`; search outside audited paths остаётся `INCONCLUSIVE`.

**Файлы:** `docs/world/floatingorigin/06CQ_SHIP_DECK_LIFECYCLE_FACT_SOURCE_OWNERSHIP_AND_INGRESS_DECISION_GATE.md/.json`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-12 (T-FO06CP — explicit ShipDeck lifecycle coordinator fact-source binding readiness audit)

**Задача:** После `T-FO06CO` выполнить docs-only read-only audit готовности explicit fact-source binding для `GlobalMotionShipDeckPassengerLifecycleCoordinator`, зафиксировать exact source seams и four-phase ingress matrix без runtime caller binding.

**Результат:** Для `NpcShipController`, `ShipCrewSpawner`, `NpcBrain`, `ShipDeckNav` и `GlobalMotionShipDeckCombinedTransactionHost` записаны точные server/native seams и границы их доказательной роли. Matrix требует explicit stable protocol `ShipId`/passenger identity, coordinator-owned ship lifetime и passenger attachment generations, server/protocol ownership, strict ordering и terminal `ShipInvalidated`. Зафиксировано, что `NetworkObjectId` — только supplemental identity, а не stable protocol identity или generation. И inference из `IsSpawned`, `NetworkObjectId` как stable identity, Unity/NGO object references, `ShipDeckNav.RegistrationGeneration`, callback order и host-local binding generation запрещено.

**Граница:** Только документация изменена. Runtime caller binding не выполнялся; provider/adapter/`BootstrapScene`, сцены, префабы и runtime configuration не изменялись; Play Mode не запускался. `T-FO06CO` `7/7` и `T-FO06CN` `11/11` указаны как inherited pure validation evidence only, не runtime evidence. `runtimeRebaseReadiness=NOT_READY`; search outside audited paths остаётся `INCONCLUSIVE`.

**Файлы:** `docs/world/floatingorigin/06CP_SHIP_DECK_LIFECYCLE_COORDINATOR_FACT_SOURCE_BINDING_READINESS_AUDIT.md/.json`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-12 (T-FO06CO — reviewed coordinator source-binding / fact-handoff gate)

**Задача:** После `T-FO06CN` закрыть coordinator-to-downstream provenance mismatch typed explicit mapping/handoff contract-ом, не выполняя runtime caller binding.

**Результат:** Созданы `GlobalMotionShipDeckPassengerLifecycleCoordinatorBindingMapping`, `GlobalMotionShipDeckPassengerLifecycleCoordinatorBindingHandoff` и `GlobalMotionShipDeckPassengerLifecycleCoordinatorBindingHandoffContract`. Contract losslessly переносит stable protocol `ShipId`, supplemental `ShipNetworkObjectId`, coordinator-owned ship lifetime generation, passenger attachment generation, deck identity, contiguous coordinator ledger ordinal, server/protocol ownership, lifecycle event kind и invalidation reason в downstream `GlobalMotionShipDeckPassengerLifecycleReceipt`. It rejects incomplete mappings, invalid provenance, non-contiguous ledger sequence, duplicate/out-of-order/post-invalidation events and mismatched downstream conversion; it never infers identity or generations from `IsSpawned`, `NetworkObjectId`, object references, `ShipDeckNav.RegistrationGeneration`, callback order or host-local binding generation. Pure Edit Mode validator: `7/7` PASS; `check_compile_errors=No compile errors`; script validation `0 warnings / 0 errors`. Existing T-FO06CN validator remains `11/11` PASS.

**Граница:** Handoff remains dormant and source-level only. No runtime caller binding, `NpcShipController`, `ShipCrewSpawner`, `NpcBrain`, `ShipDeckNav`, `GlobalMotionShipDeckCombinedTransactionHost`, provider/adapter registration, `BootstrapScene`, scenes, prefabs or runtime driver were modified or invoked. Play Mode was not run; `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionShipDeckPassengerLifecycleCoordinatorBindingHandoffContract.cs`, `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionShipDeckPassengerLifecycleProducerContract.cs`, `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionShipDeckPassengerLifecycleCoordinatorBindingHandoffContract.cs`, `docs/world/floatingorigin/06CO_SHIP_DECK_LIFECYCLE_COORDINATOR_SOURCE_BINDING_HANDOFF.md/.json`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-12 (T-FO06CN — dormant protocol-owned ShipDeck lifecycle coordinator implementation gate)

**Задача:** После `T-FO06CM` реализовать выбранный `GlobalMotionShipDeckPassengerLifecycleCoordinator` как runtime-independent server lifecycle/ledger owner, не выполняя binding к существующим ShipDeck seams или runtime.

**Результат:** Созданы `GlobalMotionShipDeckPassengerLifecycleFact`, immutable `GlobalMotionShipDeckPassengerLifecycleCoordinatorReceipt` и sealed `GlobalMotionShipDeckPassengerLifecycleCoordinator`, реализующий `IGlobalMotionShipDeckPassengerGenerationSource`. Coordinator принимает только explicit server-authorized/protocol-owned `ShipRegistered`, `PassengerAttached`, `PassengerDetached` и terminal `ShipInvalidated`; сам выдаёт monotonic ship lifetime и passenger attachment generations, strict ledger ordinals, сохраняет invalidation terminal state и fail-closed выдаёт active passenger generation view. Stale, duplicate, mismatched, out-of-order и post-invalidation facts отклоняются. Pure Edit Mode validator: `11/11` PASS; `check_compile_errors=No compile errors`; script validation `0 warnings / 0 errors`.

**Граница:** Coordinator остаётся dormant и не связан с `NpcShipController`, `ShipCrewSpawner`, `NpcBrain`, `ShipDeckNav`, `GlobalMotionShipDeckCombinedTransactionHost`, provider, adapter set, `BootstrapScene` или runtime driver. Synthetic generation из `IsSpawned`, `NetworkObjectId`, object references, `ShipDeckNav.RegistrationGeneration` и host-local binding generation не используется. Сцены/префабы не изменялись, BootstrapScene unchanged, Play Mode не запускался; `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionShipDeckPassengerLifecycleCoordinator.cs`, `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionShipDeckPassengerLifecycleCoordinator.cs`, `docs/world/floatingorigin/06CN_SHIP_DECK_LIFECYCLE_COORDINATOR_IMPLEMENTATION.md/.json`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-12 (T-FO06CM — protocol-owned ShipDeck lifecycle coordinator design gate)

**Задача:** После `T-FO06CL` расширить read-only lifecycle census по `NpcShipController`, `ShipCrewSpawner`, `NpcBrain`, `ShipDeckNav` и NGO spawn/despawn/ownership boundaries и выбрать одного protocol-owned server lifecycle coordinator/ledger owner без реализации.

**Результат:** Зафиксирован broadened census и выбран design owner `GlobalMotionShipDeckPassengerLifecycleCoordinator`; он должен владеть monotonic ship lifetime/spawn generation, passenger attachment generation, ordered receipts `ShipRegistered`, `PassengerAttached`, `PassengerDetached`, terminal `ShipInvalidated` и fail-closed invalidation. `NpcBrain` и `ShipCrewSpawner` намеренно не выбраны как owner только из-за существующих seams; future binding path направлен через `IGlobalMotionShipDeckPassengerGenerationSource` к combined transaction host.

**Граница:** Synthetic generation из `IsSpawned`, `NetworkObjectId`, object references, `ShipDeckNav.RegistrationGeneration` и host-local binding generation запрещена. Coordinator/source implementation, provider/adapter/combined-host binding не выполнялись, `BootstrapScene` unchanged, Play Mode не запускался; `runtimeRebaseReadiness=NOT_READY`. Search за пределами audited paths остаётся inconclusive.

**Файлы:** `docs/world/floatingorigin/06CM_SHIP_DECK_LIFECYCLE_COORDINATOR_DESIGN_GATE.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06CL — ShipDeck lifecycle owner audit)

**Задача:** После `T-FO06CK` провести read-only audit legitimate server-owned lifecycle owner-а для `IGlobalMotionShipDeckPassengerGenerationSource` на существующих ShipDeck attachment/spawn seams.

**Результат:** Подтверждены server-side attachment seams `NpcBrain`, реальный server-owned crew spawn producer `ShipCrewSpawner` и ship lifecycle registration `NpcShipController`. При этом legitimate generation source implementation, monotonic generation ledger и server-owned lifecycle receipts не найдены; runtime binding отсутствует. Вердикт: **INCONCLUSIVE / INTEGRATION BLOCKED**.

**Граница:** Synthetic producer и inference из `IsSpawned` не создавались. Provider и adapter binding не выполнялись, `BootstrapScene` остался без изменений, Play Mode не запускался; `runtimeRebaseReadiness=NOT_READY`. Search за пределами audited paths остаётся inconclusive.

**Файлы:** `docs/world/floatingorigin/06CL_SHIP_DECK_LIFECYCLE_OWNER_AUDIT.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06CK — Combined snapshot lifecycle binding identity gate)

**Задача:** Явно перенести reviewed lifecycle binding identity в `GlobalMotionShipDeckCombinedSnapshot` и добавить fail-closed validation на snapshot boundary после T-FO06CJ.

**Результат:** Snapshot теперь переносит полный `GlobalMotionShipDeckPassengerLifecycleBindingReceipt`; `TryCapture` требует валидный reviewed lifecycle binding; snapshot validation повторно проверяет handoff contract и identity equality. Validator: `10/10` PASS; `check_compile_errors=No compile errors`; Play Mode не запускался.

**Граница:** Runtime producer, `IGlobalMotionShipDeckPassengerGenerationSource`, `NpcBrain`, `ShipDeckNav`, passenger ledger, adapter set, BootstrapScene и runtime driver не подключались; `runtimeRebaseReadiness=NOT_READY`. Search за пределами audited paths остаётся inconclusive.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionShipDeckCombinedTransactionHost.cs`, `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionShipDeckCombinedTransactionHost.cs`, `docs/world/floatingorigin/06CK_COMBINED_SNAPSHOT_LIFECYCLE_BINDING_IDENTITY.md/.json`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `Assets/_Project/Docs/ITERATIONS.md`.

---

## Итерация от 2026-09-12 (T-FO06CJ — Combined ShipDeck host lifecycle binding preflight)

**Задача:** Проверить фактический Edit Mode handoff reviewed passenger lifecycle receipts в `GlobalMotionShipDeckCombinedTransactionHost` после T-FO06CI.

**Результат:** Расширен pure validator временным component graph: `NpcBrain[]` roster, explicit lifecycle receipts, `TryConfigureReviewedPassengerLifecycleBinding` и последующая validation. Добавлена проверка mismatched binding generation. Validator: `9/9` PASS; `check_compile_errors=No compile errors`; script validation `0 warnings / 0 errors`.

**Граница:** Временные GameObjects уничтожаются validator-ом. Runtime producer, generation source binding, snapshot runtime operation, adapter registration, BootstrapScene и Play Mode не выполнялись; `runtimeRebaseReadiness=NOT_READY`. Search за пределами audited paths остаётся inconclusive.

**Файлы:** `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionShipDeckCombinedTransactionHost.cs`, `docs/world/floatingorigin/06CJ_COMBINED_HOST_LIFECYCLE_BINDING_PREFLIGHT.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06CI — ShipDeck passenger lifecycle binding handoff)

**Задача:** После T-FO06CH добавить explicit handoff seam между reviewed lifecycle binding и `GlobalMotionShipDeckCombinedTransactionHost`, не создавая runtime producer и не вызывая capture/rebuild/restore автоматически.

**Результат:** Добавлены `GlobalMotionShipDeckPassengerLifecycleBindingHandoffContract`, pure validator и explicit host API `TryConfigureReviewedPassengerLifecycleBinding` / `TryValidateReviewedPassengerLifecycleBinding`. Handoff проверяет passenger count, binding generation, ship lifetime identity и ownership. Validator: `8/8` PASS; `check_compile_errors=No compile errors`; script validation `0 warnings / 0 errors`.

**Граница:** Handoff принимает только explicit reviewed receipts и остаётся dormant. `NpcBrain` и `ShipDeckNav` не изменялись, runtime producer/source binding/adapter registration/BootstrapScene/Play Mode не выполнялись; `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionShipDeckPassengerLifecycleBindingHandoffContract.cs`, `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionShipDeckPassengerLifecycleBindingHandoffContract.cs`, `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionShipDeckCombinedTransactionHost.cs`, `docs/world/floatingorigin/06CI_SHIP_DECK_PASSENGER_LIFECYCLE_BINDING_HANDOFF.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06CH — ShipDeck passenger lifecycle source binding preflight)

**Задача:** После T-FO06CG зафиксировать explicit preflight binding для reviewed active-passenger lifecycle receipts одного ship lifetime, не создавая runtime producer и не подключая binding к combined host.

**Результат:** Созданы immutable binding receipt и pure contract. Проверяются active `PassengerAttached` phase, единая ship/lifetime identity, уникальные passenger IDs, binding generation, ownership и fail-closed отсутствие receipts. Validator: `8/8` PASS; `check_compile_errors=No compile errors`; script validation `0 warnings / 0 errors`.

**Граница:** Binding является pure preflight. `NpcBrain`, `ShipDeckNav`, `GlobalMotionShipDeckCombinedTransactionHost`, passenger ledger, `GlobalMotionNativeAdapterSet`, BootstrapScene и runtime driver не изменялись. Runtime binding и Play Mode не выполнялись; `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionShipDeckPassengerLifecycleSourceBindingContract.cs`, `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionShipDeckPassengerLifecycleSourceBindingContract.cs`, `docs/world/floatingorigin/06CH_SHIP_DECK_PASSENGER_LIFECYCLE_SOURCE_BINDING.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06CG — ShipDeck passenger lifecycle producer contract)

**Задача:** После T-FO06CF создать protocol-owned receipt contract для будущего server-owned ship lifetime и passenger attachment generation producer-а, не подключая его к runtime.

**Результат:** Созданы immutable lifecycle receipts и fail-closed contract с `ShipRegistered`, `PassengerAttached`, `PassengerDetached` и terminal `ShipInvalidated`. Контракт требует ship identity, explicit ship spawn generation, server/protocol ownership и monotonic attachment generation; automatic inference из `IsSpawned` запрещено. Pure validator: `8/8` PASS; `check_compile_errors=No compile errors`; script validation `0 warnings / 0 errors`.

**Граница:** Это только protocol boundary. Реальный producer не создан и не bound; `NpcBrain`, `ShipDeckNav`, passenger ledger, `GlobalMotionNativeAdapterSet`, provider, BootstrapScene и runtime driver не изменялись. Play Mode не запускался, `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionShipDeckPassengerLifecycleProducerContract.cs`, `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionShipDeckPassengerLifecycleProducerContract.cs`, `docs/world/floatingorigin/06CG_SHIP_DECK_PASSENGER_LIFECYCLE_PRODUCER_CONTRACT.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06CF — NpcBrain passenger generation source audit)

**Задача:** Проверить, может ли существующий server-only explicit attachment lifecycle `NpcBrain` быть legitimate producer-ом для `IGlobalMotionShipDeckPassengerGenerationSource` после T-FO06CE.

**Результат:** Подтверждены explicit attach/detach seams, server authority, ship `IsSpawned`, parent attachment, `ShipDeckNav.IsReady`, active passenger snapshot capture и server-only restore. При этом реализации generation source, monotonic ship lifetime/attachment generations, server-owned lifecycle receipts и reviewed editor binding не найдено. `NpcBrain` нельзя адаптировать из текущих полей без synthetic generation из object reference/`IsSpawned`; integration остаётся BLOCKED.

**Граница:** Только read-only source audit. `NpcBrain`, `ShipDeckNav`, `GlobalMotionShipDeckPassengerProtocolLedger`, `GlobalMotionNativeAdapterSet`, provider, BootstrapScene и runtime driver не изменялись; Play Mode не запускался; `runtimeRebaseReadiness=NOT_READY`. Search за пределами audited paths остаётся inconclusive.

**Файлы:** `docs/world/floatingorigin/06CF_NPC_PASSENGER_GENERATION_SOURCE_AUDIT.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06CE — ShipDeck passenger protocol ledger boundary)

**Задача:** После T-FO06CD зафиксировать protocol-owned ledger boundary для passenger/deck lifecycle transaction, не подменяя отсутствующий server-owned generation producer и не подключая ledger к runtime.

**Результат:** Созданы immutable passenger ledger receipts и fail-closed contract с transaction/frame/generation identity, server/protocol ownership, monotonic phase ordering, capture/rebuild/validate/restore lineage, early rollback path и terminal `Faulted` state. После исправлений rollback больше не требует обычных capture/rebuild/validate receipts, а `Faulted` receipt не повторяет обычные требования. Pure validator: `8/8` PASS; `check_compile_errors=No compile errors`; script validation `0 warnings / 0 errors`.

**Граница:** Ledger остаётся protocol-only и dormant. `NpcBrain`, `ShipDeckNav`, `GlobalMotionNativeAdapterSet`, provider, BootstrapScene и runtime driver не изменялись и не подключались; concrete runtime producer остаётся unbound, `GlobalMotionNativeAdapterSet=EMPTY / UNSEALED`, `runtimeRebaseReadiness=NOT_READY`. Search за пределами audited paths остаётся inconclusive.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionShipDeckPassengerProtocolLedger.cs`, `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionShipDeckPassengerProtocolLedger.cs`, `docs/world/floatingorigin/06CE_SHIP_DECK_PASSENGER_PROTOCOL_LEDGER.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06BO — protocol-owned NetworkBaseline native adapter seam)

**Задача:** Перейти от capability boundary T-FO06BN к explicit producer seam, сохранив NGO ownership/lifetime внутри protocol-owned host и не устанавливая adapter в runtime.

**Результат:** Созданы `IGlobalMotionNetworkBaselineTransactionHost` и `GlobalMotionNetworkBaselineNativeAdapter`. Adapter покрывает только `NetworkBaseline`, сообщает `NativeReady` только при полном T-FO06BN capability, проверяет participant identity до делегирования и отклоняет rollback evidence другого participant/transaction. Pure validator: `6/6` PASS; `check_compile_errors=No compile errors`.

**Граница:** Реального protocol-owned NGO host нет; adapter не зарегистрирован, provider binding не выполнялся, `GlobalMotionNativeAdapterSet=EMPTY / UNSEALED`, BootstrapScene и Play Mode не изменялись, `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionNetworkBaselineNativeAdapter.cs`, `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionNetworkBaselineNativeAdapter.cs`, `docs/world/floatingorigin/06BO_NETWORK_BASELINE_NATIVE_ADAPTER_SEAM.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06BP — protocol-owned NetworkBaseline host readiness audit)

**Задача:** Проверить, можно ли реализовать concrete `IGlobalMotionNetworkBaselineTransactionHost` поверх существующего `GlobalMotionReplicator`, не подменяя observation/reactivation API ложной rollback-семантикой.

**Результат:** Source audit подтвердил public seams для accepted baseline observation, controlled activation, acknowledgement, stop и lifecycle invalidation. Одновременно отсутствуют transaction-safe capture/restore ownership, spawn/lifetime generation, control/binding/ack lineage и server-owned rollback receipts; private `_serverControl`, `_serverSession`, `_baselineApplied` и `_ownerPoseValidator` не образуют внешний host contract.

**Граница:** Concrete protocol-owned host не создавался; `GlobalMotionNetworkBaselineNativeAdapter` остаётся `SEAM ONLY`, provider binding/registration/BootstrapScene/Play Mode не выполнялись, `GlobalMotionNativeAdapterSet=EMPTY / UNSEALED`, `runtimeRebaseReadiness=NOT_READY`. Search outside audited `GlobalMotionReplicator` paths остаётся inconclusive.

**Файлы:** `docs/world/floatingorigin/06BP_NETWORK_BASELINE_HOST_READINESS_AUDIT.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06BQ — server-owned NetworkBaseline protocol ledger boundary)

**Задача:** После T-FO06BP добавить reviewed protocol boundary для server-owned NGO transaction ledger, не создавая concrete host и не выдавая synthetic rollback readiness.

**Результат:** Созданы immutable ledger receipts и pure contract с identity/generation lineage, server/protocol ownership, monotonic ordinal, ordered capture/apply/validate/restore phases и terminal fault state. Validator: `10/10` pure checks PASS; `check_compile_errors=No compile errors`.

**Граница:** Контракт не читает и не изменяет NGO state, `GlobalMotionReplicator`, ownership, spawn/lifetime, adapter registration, provider binding, BootstrapScene или runtime. Concrete protocol-owned host отсутствует; `GlobalMotionNetworkBaselineNativeAdapter=SEAM ONLY`, `GlobalMotionNativeAdapterSet=EMPTY / UNSEALED`, `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionNetworkBaselineProtocolLedger.cs`, `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionNetworkBaselineProtocolLedger.cs`, `docs/world/floatingorigin/06BQ_NETWORK_BASELINE_PROTOCOL_LEDGER.md/.json`.

---

## Итерация от 2026-09-12 (T-FO06BR — NGO lifecycle receipt source audit)

**Задача:** Проверить, где фактически находятся NGO spawn/despawn/ownership/lifetime seams для наполнения T-FO06BQ ledger receipts, не собирая synthetic host из actor callbacks.

**Результат:** Подтверждены отдельные seams `GlobalMotionReplicator`, `NetworkPlayer`, `NpcSpawner` и `PlayerRespawnTracker`, но единого server-owned producer-а для exact spawn/lifetime generation, ownership generation, control/binding/ack lineage и reversible partial-transaction restore не найдено. Respawn direct position write отделён от NGO lifetime semantics. Full-project search вне audited paths остаётся inconclusive.

**Граница:** Concrete host, adapter registration, provider binding, BootstrapScene и Play Mode не изменялись; `GlobalMotionNetworkBaselineNativeAdapter=SEAM ONLY`, `GlobalMotionNativeAdapterSet=EMPTY / UNSEALED`, `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `docs/world/floatingorigin/06BR_NGO_LIFECYCLE_RECEIPT_SOURCE_AUDIT.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06BS — NGO ownership/lifetime producer census)

**Задача:** Расширить source census после T-FO06BR и найти прямые ownership mutation и spawn/lifetime producers для выбора server-owned NetworkBaseline host.

**Результат:** В `Assets/_Project/Scripts` найдено `0` прямых `ChangeOwnership`/`RemoveOwnership` вызовов. Найдены 11 независимых spawn/despawn producer paths в NPC, loot, combat effects, ships/crew, streaming, scene execution, global player bootstrap и chests. Общего lifecycle owner-а или protocol-atomic ledger producer-а нет.

**Граница:** Synthetic ownership host, reflection в NGO internals, despawn/recreate rollback, adapter registration, provider binding, BootstrapScene и Play Mode не выполнялись. `NetworkBaseline adapter=SEAM ONLY`, `GlobalMotionNativeAdapterSet=EMPTY / UNSEALED`, `runtimeRebaseReadiness=NOT_READY`. Package internals, generated code, serialized scene callbacks и external tooling остаются inconclusive.

**Файлы:** `docs/world/floatingorigin/06BS_NGO_OWNERSHIP_LIFETIME_PRODUCER_CENSUS.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06BT — concrete NetworkBaseline protocol host)

**Задача:** Реализовать первый concrete `IGlobalMotionNetworkBaselineTransactionHost` поверх `GlobalMotionReplicator`, сохранив fail-closed границу до появления protocol-owned ownership/lifetime/baseline-generation restore.

**Результат:** Создан `GlobalMotionNetworkBaselineProtocolHost` как реальный `MonoBehaviour` с `RequireComponent` и lazy `ResolveReplicator()`. Host читает accepted server baseline, формирует observation-only evidence/capture envelope и отслеживает transaction/lifetime identity. `Apply/Rebuild/Validate/Restore` остаются fail-closed; `IsRestorable=false`, `Restorable` capability не объявляется. Validator: `8/8` pure checks PASS; `check_compile_errors=No compile errors`.

**Граница:** Runtime registration, provider binding, `GlobalMotionNativeAdapterSet`, BootstrapScene и Play Mode не выполнялись. `NativeReady=false`, NetworkBaseline остаётся `SEAM_ONLY`, `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionNetworkBaselineProtocolHost.cs`, `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionNetworkBaselineProtocolHost.cs`, `docs/world/floatingorigin/06BT_NETWORK_BASELINE_PROTOCOL_HOST_IMPLEMENTATION.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06BU — NetworkBaseline native adapter source binding)

**Задача:** Создать concrete `MonoBehaviour` source для существующего NetworkBaseline adapter seam, не открывая `NativeReady` и не выполняя provider binding.

**Результат:** Создан `GlobalMotionNetworkBaselineNativeAdapterSource`, реализующий `IGlobalMotionNativeAdapter` и делегирующий в `GlobalMotionNetworkBaselineNativeAdapter`, связанный с `GlobalMotionNetworkBaselineProtocolHost` через `RequireComponent` и lazy resolution. Descriptor покрывает только `NetworkBaseline`; `NativeReady=false`, пока host не выдаёт reviewed `Restorable` capability. Validator: `6/6` pure checks PASS; `check_compile_errors=No compile errors`; `git diff --check=PASS`.

**Граница:** Source не регистрируется в `GlobalMotionNativeAdapterSet`, provider binding/BootstrapScene/Play Mode не выполнялись; `GlobalMotionNativeAdapterSet=EMPTY / UNSEALED`, `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionNetworkBaselineNativeAdapterSource.cs`, `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionNetworkBaselineNativeAdapterSource.cs`, `docs/world/floatingorigin/06BU_NETWORK_BASELINE_NATIVE_ADAPTER_SOURCE.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06BV — native adapter evidence source binding)

**Задача:** Добавить explicit binding API для `GlobalMotionRebaseNativeAdapterEvidenceSource`, не создавая synthetic readiness и не выполняя provider binding.

**Результат:** Добавлены `TryConfigureSources` и `TryValidateSourceBindings`. Source валидирует reviewed Transform/Rigidbody/Camera targets, camera owner identity и typed ShipDeckNav/NetworkBaseline adapter sources до построения adapter set. Частичный набор отклоняется. Validator: `6/6` pure checks PASS; `check_compile_errors=No compile errors`; `git diff --check=PASS`.

**Граница:** Binding API не создаёт/не регистрирует `GlobalMotionNativeAdapterSet`, provider binding/BootstrapScene/Play Mode не выполнялись; `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionRebaseNativeAdapterEvidenceSource.cs`, `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionRebaseNativeAdapterEvidenceSource.cs`, `docs/world/floatingorigin/06BV_NATIVE_ADAPTER_EVIDENCE_SOURCE_BINDING.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06BW — admission source handoff preflight)

**Задача:** Проверить typed handoff между `GlobalMotionRebaseNativeAdapterEvidenceSource` и `GlobalMotionRebaseAdmissionEvidenceProvider`, не создавая synthetic admission readiness и не изменяя runtime.

**Результат:** В pure Edit Mode собран временный component graph с provider, native evidence source, NetworkBaseline adapter source и typed review/proof/rollback stubs. Source bindings и provider bindings проходят; `TryGetAdmissionEvidence` остаётся fail-closed на отсутствии submitted reviewed evidence, а NetworkBaseline readiness остаётся заблокированной. Validator: `6/6` pure checks PASS; `check_compile_errors=No compile errors`; `git diff --check=PASS`.

**Граница:** Handoff является только pure preflight. `GlobalMotionNativeAdapterSet` не регистрировался, manifest publication/provider runtime binding/BootstrapScene/Play Mode не выполнялись, `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionRebaseAdmissionSourceHandoff.cs`, `docs/world/floatingorigin/06BW_ADMISSION_SOURCE_HANDOFF.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06BN — protocol-owned NetworkBaseline reversible capability)

**Задача:** После `T-FO06AZ` зафиксировать отдельную reviewed capability boundary для будущего server-coordinated reversible NGO baseline transaction, не объявляя observation-only evidence готовым adapter-ом.

**Результат:** Создан `GlobalMotionNetworkBaselineReversibleTransactionContract` и pure Edit Mode validator. Capability требует Restorable evidence, server authority, protocol ownership, explicit capture/apply/validate/restore boundaries, ownership/lifetime/baseline-generation restore и transaction identity. Receipt проверяет ordered phase lineage; `None`/`Faulted` и пропуск ранних границ отклоняются. Фактическая проверка: `16/16` pure checks PASS, `check_compile_errors=No compile errors`.

**Граница:** Контракт не читает и не меняет NGO state, `GlobalMotionReplicator`, adapter set или Unity scene. Concrete NetworkBaseline producer/adapter, ShipDeckNav adapter, provider binding, runtime installation, rollback evidence и Play Mode не выполнялись. `GlobalMotionNativeAdapterSet=EMPTY / UNSEALED`, `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionNetworkBaselineReversibleTransactionContract.cs`, `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionNetworkBaselineReversibleTransactionContract.cs`, `docs/world/floatingorigin/06BN_NETWORK_BASELINE_REVERSIBLE_CAPABILITY.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06BM — reviewed admission evidence intake)

**Задача:** Реализовать concrete owner-reviewed source для первого входа admission provider.

**Результат:** Создан `GlobalMotionRebaseReviewedAdmissionEvidenceIntake`. Он принимает только explicit owner review и три reviewed-флага identity/policy/catalog; runtime adapter/proof/rollback flags принудительно сохраняет `false`. До submit source fail closed, повторный submit требует `Clear()`. `check_compile_errors=No compile errors`.

**Граница:** Review submission и provider binding не выполнялись, полный adapter source/proof/rollback producer отсутствуют, BootstrapScene и Play Mode не изменялись. `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionRebaseReviewedAdmissionEvidenceIntake.cs`, `docs/world/floatingorigin/06BM_REVIEWED_ADMISSION_EVIDENCE_INTAKE.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---


## Итерация от 2026-09-12 (T-FO06BL — provider source binding API)

**Задача:** Выполнить реальное интеграционное действие после T-FO06BK: добавить explicit source-binding API в admission provider.

**Результат:** `GlobalMotionRebaseAdmissionEvidenceProvider` получил `TryConfigureSources` и `TryValidateSourceBindings`. Binding принимает только `MonoBehaviour`, реализующие четыре требуемых source contracts; admission chain после binding сохраняет полную проверку adapter/proof/rollback и participant/frame lineage. `check_compile_errors=No compile errors`.

**Граница:** API реализован, но вызов binding не выполнялся: concrete reviewed source, полный adapter set и rollback producer отсутствуют; BootstrapScene и Play Mode не изменялись. `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionRebaseAdmissionEvidenceProvider.cs`, `docs/world/floatingorigin/06BL_PROVIDER_SOURCE_BINDING_API.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---


## Итерация от 2026-09-12 (T-FO06BK — user-controlled structured evidence intake)

**Задача:** Реализовать concrete structured evidence intake вместо очередного audit-only этапа.

**Результат:** Создан `GlobalMotionRebaseUserControlledEvidenceIntake`, реализующий runtime-proof и rollback evidence source contracts. `TrySubmit` принимает только внешние validated evidence, explicit capture reference и `userSupplied=true`; проверяет proof/rollback contracts и participant/frame lineage. До submit источники fail closed; повторный submit запрещён без `Clear()`. `check_compile_errors=No compile errors`.

**Граница:** Пользовательский capture ещё не submitted, provider/source binding и BootstrapScene не изменялись, Play Mode не запускался, runtime readiness не открывалась. `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionRebaseUserControlledEvidenceIntake.cs`, `docs/world/floatingorigin/06BK_USER_CONTROLLED_STRUCTURED_EVIDENCE_INTAKE.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---


## Итерация от 2026-09-12 (T-FO06BJ — runtime proof/evidence producer blocker review)

**Задача:** Проверить, может ли существующий `GlobalMotionRuntimeEvidenceProbe` быть legitimate producer-ом structured runtime proof и rollback evidence.

**Результат:** Подтверждено, что probe остаётся log-only: он пишет `[T-FO06Y]` text markers, но не создаёт immutable proof/rollback envelopes, не выдаёт capture/frame lineage и не выполняет restore. Автоматический parser log → admission evidence не создавался.

**Граница:** Runtime proof/rollback producer не реализован, user-controlled intake не выполнялся, BootstrapScene и runtime не изменялись, Play Mode не запускался. Search outside audited paths остаётся inconclusive; `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `docs/world/floatingorigin/06BJ_RUNTIME_PROOF_AND_EVIDENCE_PRODUCER_BLOCKER_REVIEW.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---


## Итерация от 2026-09-12 (T-FO06BI — NetworkBaseline adapter boundary)

**Задача:** Зафиксировать protocol-owned boundary для будущего `NetworkBaseline` native adapter и не превращать observation-only baseline в rollback readiness.

**Результат:** Создан `GlobalMotionRebaseNetworkBaselineAdapterBoundary` с explicit source interface, Restorable-only classification и четырьмя обязательными boundaries: capture, restore, ownership restore и lifetime restore. `check_compile_errors=No compile errors`.

**Граница:** Concrete producer/adapter, NGO state inspection, ownership/lifetime restore, `GlobalMotionNativeAdapterSet`, BootstrapScene и Play Mode не изменялись. Observation-only baseline остаётся недостаточным; `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionRebaseNetworkBaselineAdapterBoundary.cs`, `docs/world/floatingorigin/06BI_NETWORK_BASELINE_ADAPTER_BOUNDARY.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---


## Итерация от 2026-09-12 (T-FO06BH — ShipDeckNav synchronous lifecycle contract)

**Задача:** Зафиксировать transaction-safe lifecycle boundary для будущего `ShipDeckNav` native adapter без runtime регистрации или мутации NavMesh.

**Результат:** Создан `GlobalMotionRebaseShipDeckNavLifecycleContract` с ordered phases от `Unbound` до `Restored`, generation lineage для регистрации/NavMesh/passenger attachment и fail-closed проверками synchronous rebuild/restore, capture и passenger restore. `check_compile_errors=No compile errors`.

**Граница:** Concrete adapter, runtime registration/rebuild/restore, `GlobalMotionNativeAdapterSet`, BootstrapScene и Play Mode не изменялись; synchronous lifecycle остаётся UNVERIFIED; `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionRebaseShipDeckNavLifecycleContract.cs`, `docs/world/floatingorigin/06BH_SHIP_DECK_NAV_SYNCHRONOUS_LIFECYCLE_CONTRACT.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---


## Итерация от 2026-09-12 (T-FO06BG — native adapter evidence source)

**Задача:** Создать первый concrete provenance producer для native adapter readiness без принятия неполного adapter set.

**Результат:** Создан `GlobalMotionRebaseNativeAdapterEvidenceSource`. Он строит explicit Transform/Rigidbody/CameraHistory adapters из owner-reviewed targets, требует concrete ShipDeckNav и NetworkBaseline adapter sources, затем выполняет sealing и полный `TryValidateReady`.

**Граница:** ShipDeckNav и NetworkBaseline producers отсутствуют, поэтому частичный set отклоняется. Runtime registration, BootstrapScene binding, manifest publication, Play Mode и rebase mutation не выполнялись. `check_compile_errors=No compile errors`; `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionRebaseNativeAdapterEvidenceSource.cs`, `docs/world/floatingorigin/06BG_NATIVE_ADAPTER_EVIDENCE_SOURCE.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---


## Итерация от 2026-09-12 (T-FO06BF — provenance-bearing admission provider boundary)

**Задача:** Добавить fail-closed aggregation boundary для admission evidence после аудита T-FO06BE, не создавая synthetic readiness.

**Результат:** Создан `GlobalMotionRebaseAdmissionEvidenceProvider` и четыре provenance-bearing source contracts для reviewed admission, native adapter readiness, runtime proof и rollback evidence. Provider валидирует каждый источник и требует совпадение participant/frame lineage между proof и rollback. `check_compile_errors=No compile errors`.

**Граница:** Concrete producers не созданы, provider/source binding и BootstrapScene не изменялись, native adapters не регистрировались, Play Mode не запускался, live publication и controlled rebase не наблюдались. `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionRebaseAdmissionEvidenceProvider.cs`, `docs/world/floatingorigin/06BF_PROVENANCE_ADMISSION_PROVIDER_BOUNDARY.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---


## Итерация от 2026-09-12 (T-FO06BE — runtime admission provider boundary audit)

**Задача:** Проверить наличие legitimate provider для `IGlobalMotionRebaseRuntimeAdmissionEvidenceSource` после T-FO06BD, не создавая synthetic all-true evidence.

**Результат:** В audited source paths concrete provider и runtime producers для complete adapter readiness, runtime proof и rollback evidence не найдены. Existing Transform/Rigidbody/Camera adapters остаются dormant; ShipDeckNav и NetworkBaseline заблокированы; `GlobalMotionNativeAdapterSet=EMPTY / UNSEALED`. Зафиксировано, что текущие immutable proof/rollback envelopes принимают уже полученное evidence и не являются producer-ами.

**Граница:** Provider, BootstrapScene binding, native adapter registration, live publication, `FullTransaction`, runtime mutation и Play Mode не выполнялись. Search outside audited paths остаётся inconclusive. `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `docs/world/floatingorigin/06BE_RUNTIME_ADMISSION_PROVIDER_BOUNDARY_AUDIT.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---


## Итерация от 2026-09-12 (T-FO06BD — runtime manifest source compile gate)

**Задача:** Подключить первый runtime source slice к dormant live-manifest архитектуре после T-FO06BC, сохранив fail-closed admission boundary.

**Результат:** Создан `GlobalMotionRebaseSceneRuntimeManifestSource`, который выполняет детерминированный census `22` ship roots, `20` deck-nav и `20` passengers, проверяет attachment/NavMesh readiness и делегирует admission evidence отдельному provider. Исправлен namespace для `ShipController` (`ProjectC.Player`). `check_compile_errors=No compile errors`.

**Граница:** Admission provider не реализован, synthetic all-true evidence не добавлялся, bridge/source binding и `BootstrapScene` не изменялись, Play Mode не запускался. Live manifest publication и peer agreement не наблюдались; `GlobalMotionNativeAdapterSet=EMPTY / UNSEALED`, `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionRebaseSceneRuntimeManifestSource.cs`, `docs/world/floatingorigin/06BD_RUNTIME_MANIFEST_SOURCE_COMPILE_GATE.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06BC — live manifest runtime bridge)

**Задача:** Перейти от report-only этапов к первому runtime code slice: server-authoritative publication reviewed manifest и peer digest/count acknowledgement.

**Результат:** Созданы `GlobalMotionRebaseLiveManifestRuntimeBridge` и `IGlobalMotionRebaseLiveManifestRuntimeSource`. Bridge выдаёт receipt только после existing manifest/admission gates, реплицирует digest/count/session/publication identity и принимает exact-match acknowledgements от peers. Добавлен pure Editor validator: `6/6` checks PASS.

**Граница:** Bridge остаётся dormant: runtime source не подключён, component не установлен в BootstrapScene, native adapters/driver/FullTransaction/rollback не подключались. Compile PASS; Play Mode не запускался; `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `GlobalMotionRebaseLiveManifestRuntimeBridge.cs`, `ValidateGlobalMotionRebaseLiveManifestRuntimeBridge.cs`, `docs/world/floatingorigin/06BC_LIVE_MANIFEST_RUNTIME_BRIDGE.md/.json`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06BB — live manifest/admission runtime census)

**Задача:** Проверить исходники на наличие фактического runtime bridge для participant discovery, live manifest publication и admission receipts после наблюдательного аудита `T-FO06BA`.

**Результат:** В audited source paths подтверждены только pure `TryAdmit`, receipt source/session gate, sealed adapter-set contract и plain runtime-driver contract. Concrete `MonoBehaviour`/`NetworkBehaviour` publisher/discovery/admission bridge не найден. `NetworkPlayer`, `ShipController` и `NpcBrain` являются actor participants, но не live manifest publisher-ами.

**Граница:** Runtime discovery, NGO/transport publication, peer agreement, participant admission evidence, native adapter discovery, BootstrapScene installation и Unity mutation не выполнялись. `GlobalMotionNativeAdapterSet=EMPTY / UNSEALED`; `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `docs/world/floatingorigin/06BB_LIVE_MANIFEST_ADMISSION_RUNTIME_CENSUS.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06BA — NetworkBaseline observation-only audit)

**Задача:** Сопоставить полный `[T-FO06Y]` capture с pure `T-FO06AZ` NetworkBaseline contract без создания concrete adapter или изменения `FullTransaction`.

**Результат:** Проверены `7995` строк и кадры `885–8879`; binding стабилен `4780900133407987940/94/1/1/2`; stream продолжается до `revision=198`, `sequence=5227`, `NetworkTick=5942`. Initial baseline и acknowledgement подтверждены; evidence классифицирована только как `ObservationOnly`. Restorable capability, post-rebase continuity, rollback, participant admission и native adapter installation не доказаны. `247` NavMesh warnings оставляют ShipDeckNav lifecycle blocker.

**Граница:** `GlobalMotionNetworkBaselineNativeAdapter` не создан, `GlobalMotionNativeAdapterSet` остаётся `EMPTY / UNSEALED`, `FullTransaction`, BootstrapScene, сцены, префабы и runtime adapters не изменялись; `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `docs/world/floatingorigin/06BA_NETWORK_BASELINE_OBSERVATION_AUDIT.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06AQ follow-up — full log pointwise audit)

**Задача:** Провести точечный аудит полного пользовательского лога `Q:\Project-c_logs\01.txt` без загрузки файла целиком в контекст и усилить evidence-report `T-FO06AQ`.

**Результат:** В `[T-FO06Y]` найдено `7995` строк с диапазоном кадров `885–8879`. Подтверждены baseline source line `3742`, respawn source line `3867`, jump source line `4342`, поздний stream `frame=8630/revision=191/seq=5064`. Поиск `rebase`, `rollback`, `manifest`, `admission`, `Exception` и `Error` дал `0` совпадений. Найдены `247` предупреждений `Failed to create agent because it is not close enough to the NavMesh`. Повторные `FixedUpdate`/`NetworkTick` внутри одного rendered frame подтверждены, включая `frame=886` (`16/24`).

**Граница:** Полный лог усиливает только observational evidence. Controlled rebase, post-rebase continuity, rollback, peer agreement, participant admission и native adapter installation не доказаны. Сцены, префабы, `BootstrapScene`, `GlobalMotionNativeAdapterSet`, `FullTransaction` и runtime adapters не изменялись; `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `docs/world/floatingorigin/06AQ_RUNTIME_CAPTURE_FOLLOWUP.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06AQ follow-up — pointwise Play Mode evidence review)

**Задача:** Зафиксировать частичный Host/Play Mode capture после `T-FO06AQ` без подключения runtime adapters, изменения сцен или авторизации rebase runtime.

**Результат:** Подтверждены initial baseline transition на `frame=885`, стабильный binding `4780900133407987940/94/1/1/2`, продолжение NGO/control stream, движение, jump, camera ownership/history, `20/20` deck registrations и `20/20` passenger/proxy/on-nav readiness. Падение на `frame=901` классифицировано как server-authoritative `PlayerRespawnTracker` fall-respawn. Scheduling anomaly с несколькими `FixedUpdate`/`NetworkTick` внутри одного rendered frame зафиксирована только как observation.

**Граница:** `rebase.*`, rollback, manifest publisher/peer agreement, participant admission, post-rebase continuity и native adapter installation не наблюдались. `adapter=Ready` и `baselinePlaced=True` относятся только к initial-baseline pipeline. `runtimeRebaseReadiness=NOT_READY`; `BootstrapScene`, `GlobalMotionNativeAdapterSet`, `FullTransaction`, сцены, префабы и runtime adapters не изменялись.

**Проверки:** `check_compile_errors=No compile errors`; точечный Unity MCP log query во время активного Play Mode был недоступен из-за потери TCP-соединения, поэтому отчёт опирается на предоставленный пользователем capture evidence; `git diff --check` — после подготовки коммита.

**Файлы:** `docs/world/floatingorigin/06AQ_RUNTIME_CAPTURE_FOLLOWUP.md/.json`, `Assets/_Project/Docs/ITERATIONS.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`.

---

## Iteration 2026-09-12 (T-FO06AZ - NetworkBaseline readiness/continuity contract)

Task: Add a pure fail-closed contract for NetworkBaseline identity, ownership/lifetime generations, baseline tick/sequence continuity and acknowledgement lineage without creating a misleading NGO restore adapter.

Result: Created `GlobalMotionNetworkBaselineContract` with explicit `ObservationOnly` and `Restorable` classifications. Observation-only evidence rejects restore claims; restorable evidence requires explicit complete capture/apply/validate/restore proof. Created the Edit Mode validator with `19/19` pure checks PASS.

Boundary: No concrete NetworkBaseline adapter, `FullTransaction` capability change, `GlobalMotionNativeAdapterSet` registration/seal, runtime driver connection, BootstrapScene/scene/prefab mutation, NGO state mutation, live manifest publication, participant admission or Play Mode. ShipDeckNav remains a separate deferred-NavMesh lifecycle gate; `runtimeRebaseReadiness=NOT_READY`.

Checks: check_compile_errors=No compile errors; validate_script contract=0 errors, 0 warnings; validate_script validator=0 errors, 0 warnings; menu validator=`19 pure checks PASS / 0 FAIL`; Play Mode=not run.

Files: `GlobalMotionNetworkBaselineContract.cs`, `ValidateGlobalMotionNetworkBaselineContract.cs`, `06AZ_NETWORK_BASELINE_READINESS_CONTINUITY_CONTRACT.md/.json`, `00_ARCHITECTURE_AND_PLAN.md`.

---

## Iteration 2026-09-12 (T-FO06AY - remaining adapter blocker review)

Task: Review whether ShipDeckNav and NetworkBaseline concrete adapters can be implemented safely after T-FO06AX.

Result: Source review found two blockers: ShipDeckNav registration is deferred/asynchronous and lacks a transaction-safe synchronous rebuild/restore seam; NetworkBaseline lacks a dedicated readiness/rollback capability contract and its ownership/lifetime state is protocol-owned.

Decision: Do not create partial or misleading adapters. First add a pure NetworkBaseline readiness/capability contract and separately design a reviewed ShipDeckNav synchronous lifecycle boundary. Concrete adapter registration, BootstrapScene installation, Apply/Rebuild/Validate/Publish and Play Mode remain blocked; runtimeRebaseReadiness=NOT_READY.

Checks: read-only source investigation; no code, scene, prefab or runtime mutation; Play Mode not run.

Files: docs/world/floatingorigin/06AY_REMAINING_ADAPTER_BLOCKERS.md; docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md.

---


## Iteration 2026-09-12 (T-FO06AX - CameraHistory native adapter)

Task: Add the explicit CameraHistory native adapter for one owner-reviewed SpringArmCamera without runtime installation or BootstrapScene changes.

Result: Created GlobalMotionCameraHistoryNativeAdapter and dormant SpringArmCamera capture/apply/restore/validate APIs covering camera pose, lag target/speed, collision state/history, ship mode and camera/target/billboard identity.

Boundary: The adapter does not discover, self-register, enter GlobalMotionNativeAdapterSet, install into BootstrapScene, publish live camera ownership/history evidence or run Play Mode. ShipDeckNav, NetworkBaseline, live manifest, participant admission and runtime rollback evidence remain open; runtimeRebaseReadiness=NOT_READY.

Checks: check_compile_errors=No compile errors; validate_script adapter=0 errors, 0 warnings; SpringArmCamera validation=0 errors with existing advisory warning; Play Mode=not run.

Files: Assets/_Project/Scripts/Core/SpringArmCamera.cs; Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionCameraHistoryNativeAdapter.cs; docs/world/floatingorigin/06AX_CAMERA_HISTORY_NATIVE_ADAPTER.md; docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md.

---


## Iteration 2026-09-12 (T-FO06AW - Rigidbody native adapter)

Task: Add the second explicit concrete native adapter for an owner-reviewed Rigidbody without runtime installation or BootstrapScene changes.

Result: Created GlobalMotionRigidbodyNativeAdapter with transaction-scoped capture/apply/rebuild/validate/restore for position, rotation, linear velocity and angular velocity. Rebuild calls Physics.SyncTransforms(); restore checks identity and restores physical state.

Boundary: The adapter does not discover, self-register, enter GlobalMotionNativeAdapterSet, install into BootstrapScene or run Play Mode. ShipDeckNav, CameraHistory, NetworkBaseline, live manifest, participant admission and runtime rollback evidence remain open; runtimeRebaseReadiness=NOT_READY.

Checks: check_compile_errors=No compile errors; validate_script=0 errors, 0 warnings; git diff --check=PASS; BootstrapScene mutation=none; Play Mode=not run.

Files: Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionRigidbodyNativeAdapter.cs; docs/world/floatingorigin/06AW_RIGIDBODY_NATIVE_ADAPTER.md; docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md.

---

## Итерация от 2026-09-12 (T-FO06AR — user runtime evidence package)

**Задача:** Комплексно подготовить intake boundary для пользовательского runtime evidence package и зафиксировать точный Host/Client capture protocol.

**Результат:** Созданы `GlobalMotionRebaseUserControlledEvidencePackage` и `GlobalMotionRebaseUserControlledEvidencePackageGate.TrySeal`. Package требует ready comprehensive review, явный user-supplied capture reference и не выполняет runtime work. Документирован точный capture protocol для canonical BootstrapScene и isolated pilot.

**Нужен ли тест пользователя:** Для текущей pure implementation — нет. Для следующего readiness gate — да: требуется один полный user-controlled capture; без него package остаётся `NOT_SEALED`.

**Граница:** Play Mode, scene/prefab mutation, manifest publication, adapter installation, native mutation и rollback не выполнялись. `validate_script` — PASS; compile — PASS; `git diff --check` — PASS; runtime rebase readiness остаётся `NOT_READY`.

**Файлы:** `GlobalMotionRebaseUserControlledEvidencePackage.cs`, `docs/world/floatingorigin/06AR_USER_RUNTIME_CAPTURE_PROTOCOL.md/.json`, `00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06AQ — user-controlled runtime evidence review)

**Задача:** Комплексно объединить существующие pure validators для проверки полного user-controlled runtime evidence package до создания readiness bundle и runtime installation.

**Результат:** Созданы `GlobalMotionRebaseUserControlledEvidenceReview` и `GlobalMotionRebaseUserControlledEvidenceReviewGate.TryReview`. В одном последовательном gate проверяются live manifest session, participant admission, sealed native adapters, runtime proof, rollback evidence, participant identity, frame generation и count matching.

**Граница:** Gate не собирает runtime data, не создаёт readiness bundle автоматически, не публикует manifest, не вызывает adapters, не изменяет Unity state и не запускает Play Mode. `validate_script` — PASS; compile — PASS; `git diff --check` — PASS; текущий review заблокирован отсутствием user-controlled evidence, `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `GlobalMotionRebaseUserControlledEvidenceReview.cs`, `docs/world/floatingorigin/06AQ_USER_CONTROLLED_EVIDENCE_REVIEW.md/.json`, `00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06AP — consolidated integration status)

**Задача:** Комплексно проанализировать цепочку `T-FO06AA–T-FO06AO`, зафиксировать фактически доказанное и определить следующий реальный gate вместо добавления эквивалентных pure micro-contracts.

**Результат:** Подтверждены compile/static fail-closed boundaries, provenance, readiness/installation authorization и invalidation rules. Зафиксировано, что concrete adapters, live manifest/peer evidence, participant admission, valid readiness bundle, runtime installation, native pipeline и rollback отсутствуют. Следующий этап определён как `T-FO06AQ` user-controlled runtime evidence collection and adapter-readiness review.

**Граница:** Код runtime не изменялся; сцены, префабы, BootstrapScene, native mutation и Play Mode не запускались. Documentation/source review завершён; runtime rebase readiness остаётся `NOT_READY`.

**Файлы:** `docs/world/floatingorigin/06AP_CONSOLIDATED_INTEGRATION_STATUS.md/.json`, `00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06AO — terminal failure invalidation)

**Задача:** Исключить сохранение installation authorization после terminal failure текущей rebase attempt.

**Результат:** `GlobalMotionRebaseRuntimeDriver.Fail` очищает installation intent и authorization, пишет `InstallationInvalidated`, затем terminal phase. После `Aborted/Faulted` требуется `TryReset` и новая readiness/installation authorization chain.

**Граница:** Valid bundle, concrete adapters, manifest publication, participant discovery, Unity mutation, Apply/Rebuild/Validate/Publish, rollback, BootstrapScene и Play Mode не изменялись. `validate_script` — PASS; compile — PASS; `git diff --check` — PASS; runtime rebase readiness остаётся `NOT_READY`.

**Файлы:** `GlobalMotionRebaseRuntimeDriver.cs`, `docs/world/floatingorigin/06AO_TERMINAL_FAILURE_INVALIDATION.md/.json`, `00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06AN — readiness rollover invalidation)

**Задача:** Исключить перенос старого installation intent при повторной авторизации readiness bundle.

**Результат:** `TryAuthorizeReadiness` теперь очищает installation intent и его authorization при каждом успешном readiness rollover; `ReadinessAuthorized` evidence содержит `installationInvalidated=true`. Для нового readiness требуется новая installation authorization.

**Граница:** Valid bundle, concrete adapters, manifest publication, participant discovery, Unity mutation, Apply/Rebuild/Validate/Publish, rollback, BootstrapScene и Play Mode не изменялись. `validate_script` — PASS; compile — PASS; `git diff --check` — PASS; runtime rebase readiness остаётся `NOT_READY`.

**Файлы:** `GlobalMotionRebaseRuntimeDriver.cs`, `docs/world/floatingorigin/06AN_READINESS_ROLLOVER_INVALIDATION.md/.json`, `00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06AM — driver installation identity evidence)

**Задача:** Усилить driver installation admission: сделать authorization одноразовой до reset и связать `InstallationId` с `rebase.Requested` evidence.

**Результат:** Повторная `TryAuthorizeInstallationIntent` блокируется ошибкой `installation_authorization_already_granted`; `rebase.Requested` теперь содержит `installation=<InstallationId>`. Runtime installation и native mutation не подключались.

**Граница:** Valid bundle, concrete adapters, manifest publication, participant discovery, Unity mutation, Apply/Rebuild/Validate/Publish, rollback, BootstrapScene и Play Mode не изменялись. `validate_script` — PASS; compile — PASS; `git diff --check` — PASS; runtime rebase readiness остаётся `NOT_READY`.

**Файлы:** `GlobalMotionRebaseRuntimeDriver.cs`, `docs/world/floatingorigin/06AM_DRIVER_INSTALLATION_IDENTITY_EVIDENCE.md/.json`, `00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06AL — driver installation authorization)

**Задача:** Подключить pure installation intent к runtime driver как отдельную fail-closed admission boundary, не выполняя runtime installation или native mutation.

**Результат:** `GlobalMotionRebaseRuntimeDriver` получил `TryAuthorizeInstallationIntent`, `IsInstallationIntentAuthorized` и `InstallationIntent`. User-controlled request теперь требует readiness authorization и exact match installation intent по manifest/session identity. `TryReset` очищает installation authorization.

**Граница:** Valid bundle, concrete adapters, manifest publication, participant discovery, Unity mutation, Apply/Rebuild/Validate/Publish, rollback, BootstrapScene и Play Mode не изменялись. `validate_script` — PASS; compile — PASS; `git diff --check` — PASS; runtime rebase readiness остаётся `NOT_READY`.

**Файлы:** `GlobalMotionRebaseRuntimeDriver.cs`, `docs/world/floatingorigin/06AL_DRIVER_INSTALLATION_AUTHORIZATION.md/.json`, `00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06AK — runtime installation boundary)

**Задача:** Зафиксировать pure boundary перед будущей serial runtime installation, допускающую только valid connection authorization и explicit user-controlled reason.

**Результат:** Созданы `GlobalMotionRebaseRuntimeInstallationIntent` и `GlobalMotionRebaseRuntimeInstallationBoundary.TryCreateUserControlledIntent`. Intent содержит уникальный installation ID, evidence identity и reason; automatic trigger и пустые причины блокируются. Runtime connection не устанавливается.

**Граница:** Runtime driver, coordinator, BootstrapScene, participant discovery, manifest publication, native adapters, Apply/Rebuild/Validate/Publish, rollback, Unity state и Play Mode не изменялись. `validate_script` — PASS; compile — PASS; `git diff --check` — PASS; runtime rebase readiness остаётся `NOT_READY`.

**Файлы:** `GlobalMotionRebaseRuntimeInstallationBoundary.cs`, `docs/world/floatingorigin/06AK_RUNTIME_INSTALLATION_BOUNDARY.md/.json`, `00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06AJ — runtime connection authorization gate)

**Задача:** Связать ранее созданный connection evidence token с текущими readiness bundle и sealed adapter set через pure exact-match authorization gate, не устанавливая runtime connection.

**Результат:** Созданы `GlobalMotionRebaseRuntimeConnectionAuthorization` и `GlobalMotionRebaseRuntimeConnectionAuthorizationGate.TryAuthorize`. Gate требует valid evidence, ready bundle, повторную adapter validation, ordinal-совпадение manifest digest/session identity и точное совпадение adapter count. Native adapter methods не вызываются.

**Граница:** Runtime driver, coordinator, BootstrapScene, participant discovery, manifest publication, Apply/Rebuild/Validate/Publish, rollback, Unity state и Play Mode не изменялись. `validate_script` — PASS; compile — PASS; `git diff --check` — PASS; runtime rebase readiness остаётся `NOT_READY`.

**Файлы:** `GlobalMotionRebaseRuntimeConnectionAuthorization.cs`, `docs/world/floatingorigin/06AJ_RUNTIME_CONNECTION_AUTHORIZATION.md/.json`, `00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-12 (T-FO06AI — runtime connection evidence contract)

**Задача:** Связать уже созданный readiness bundle с sealed native adapter set через отдельный pure connection evidence contract, не подключая runtime и не выполняя Unity mutation.

**Результат:** Созданы `GlobalMotionRebaseRuntimeConnectionEvidence` и `GlobalMotionRebaseRuntimeConnectionGate.TryBuildEvidence`. Gate требует `bundle.IsReady`, проверяет sealed/current/native-ready adapter set с полной capability/coverage validation и выдаёт immutable evidence token с manifest digest, session identity и adapter count. Native adapter methods не вызываются.

**Граница:** Runtime driver, coordinator, BootstrapScene, participant discovery, manifest publication, Apply/Rebuild/Validate/Publish, rollback, Unity state и Play Mode не изменялись. Compile PASS (`No compile errors`); `git diff --check` PASS; runtime rebase readiness остаётся `NOT_READY`.

**Файлы:** `GlobalMotionRebaseRuntimeConnectionGate.cs`, `docs/world/floatingorigin/06AI_RUNTIME_CONNECTION_EVIDENCE.md/.json`, `00_ARCHITECTURE_AND_PLAN.md`.

---

## Итерация от 2026-09-11 (T-FO06AH — runtime driver readiness authorization)

**Задача:** Интегрировать aggregated readiness bundle с explicit runtime driver boundary, сохранив fail-closed поведение.

**Результат:** `GlobalMotionRebaseRuntimeDriver` теперь хранит readiness bundle, предоставляет `TryAuthorizeReadiness`, требует `IsReadinessAuthorized` перед `TryRequestUserControlled` и очищает authorization при `TryReset`. Authorization возможна только в `Idle` и только для `bundle.IsReady == true`.

**Граница:** Concrete adapters, valid bundle creation, manifest publication, participant discovery, Unity mutation, Apply/Rebuild/Validate/Publish, rollback, BootstrapScene и Play Mode не изменялись. Compile PASS (`No compile errors`); текущие gates: `readinessBundle=BLOCKED`, `readinessAuthorization=NOT_GRANTED`, `nativeApplyPipeline=NOT_CONNECTED`, `runtimeRebaseReadiness=NOT_READY`.

**Следующий этап:** Получить user-controlled runtime evidence, достаточный для valid readiness bundle, до подключения concrete adapters.

**Файлы:** `GlobalMotionRebaseRuntimeDriver.cs`, `docs/world/floatingorigin/06AH_DRIVER_READINESS_AUTHORIZATION.md/.json`.

---

## Итерация от 2026-09-11 (T-FO06AG — aggregated rebase readiness bundle)

**Задача:** Безопасно объединить уже существующие независимые validators в единый read-only readiness result.

**Результат:** Созданы `GlobalMotionRebaseReadinessBundle` и `GlobalMotionRebaseReadinessBundleBuilder`. В фиксированном порядке агрегируются manifest/session evidence, native adapter readiness и runtime readiness. Первый отказ возвращается с namespaced reason `manifest_session:<reason>` или `runtime_readiness:<reason>`.

**Граница:** Новых runtime side effects нет: participant discovery, manifest publication, native adapter invocation, runtime driver, Unity mutation, Apply/Rebuild/Validate/Publish и rollback не подключались. Текущие gates остаются `manifestSessionProven=false`, `nativeAdaptersReady=false`, `runtimeReady=false`, `liveManifestPublication=NOT_PROVEN`, `runtimeRebaseReadiness=NOT_READY`. Compile PASS (`No compile errors`); Play Mode не запускался.

**Следующий этап:** Использовать bundle как единый read-only evidence result в user-controlled runtime capture.

**Файлы:** `GlobalMotionRebaseReadinessBundle.cs`, `docs/world/floatingorigin/06AG_READINESS_BUNDLE.md/.json`.

---

## Итерация от 2026-09-11 (T-FO06AF — live manifest session evidence)

**Задача:** Отделить pure receipt eligibility от фактического наблюдения participant manifest в конкретной runtime session.

**Результат:** Созданы `GlobalMotionRebaseLiveManifestSessionEvidence` и `GlobalMotionRebaseLiveManifestSessionEvidenceGate`. Gate требует valid receipt, session identity, publisher observation, server acceptance, peer digest/count match, отсутствие manifest drift и `ObservedPeerCount > 0`.

**Граница:** Runtime discovery, transport publication, runtime driver, native adapters, Unity mutation и rollback не подключались. Фактического session evidence не предоставлено; `liveManifestPublication=NOT_PROVEN`, `participantAdmission=NOT_READY`, `runtimeRebaseReadiness=NOT_READY`. Compile PASS (`No compile errors`); Play Mode не запускался.

**Следующий этап:** Получить user-controlled runtime capture с конкретными session/publisher/server/peer evidence.

**Файлы:** `GlobalMotionRebaseLiveManifestSessionEvidence.cs`, `docs/world/floatingorigin/06AF_LIVE_MANIFEST_SESSION_EVIDENCE.md/.json`.

---

## Итерация от 2026-09-12 (T-FO06BX — ShipDeckNav native adapter source)

**Задача:** Продолжить concrete adapter integration после T-FO06BW отдельным serial gate для `ShipDeckNav`, не объявляя асинхронную NavMesh-регистрацию transaction-safe и не устанавливая adapter в runtime.

**Результат:** Созданы `GlobalMotionShipDeckNavProtocolHost`, `IGlobalMotionShipDeckNavTransactionHost`, `GlobalMotionShipDeckNavNativeAdapter` и `GlobalMotionShipDeckNavNativeAdapterSource`. Host наблюдает только фактические `ShipDeckNav` registration/instance/readiness flags; passenger generation и synchronous rebuild/restore остаются недоступными. Validator: `6/6` pure checks PASS; `check_compile_errors=No compile errors`; `git diff --check=PASS`.

**Граница:** Adapter descriptor покрывает только `ShipDeckNav`, но `NativeReady=false`; source не регистрируется и не создаёт sealed set. `GlobalMotionNativeAdapterSet=EMPTY / UNSEALED`, provider runtime binding/live manifest/BootstrapScene/Play Mode не выполнялись, `runtimeRebaseReadiness=NOT_READY`.

**Следующий этап:** Отдельно доказать transaction-safe synchronous NavMesh lifecycle с passenger/proxy capture, rebuild, validation и restore.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionShipDeckNavProtocolHost.cs`, `GlobalMotionShipDeckNavNativeAdapter.cs`, `GlobalMotionShipDeckNavNativeAdapterSource.cs`, `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionShipDeckNavNativeAdapterSource.cs`, `docs/world/floatingorigin/06BX_SHIP_DECK_NAV_NATIVE_ADAPTER_SOURCE.md/.json`.

---

## Итерация от 2026-09-12 (T-FO06BY — ShipDeckNav passenger provenance binding)

**Задача:** Уточнить concrete ShipDeckNav host explicit owner-reviewed binding для passenger/proxy readiness без автоматического discovery и без открытия native readiness.

**Результат:** `GlobalMotionShipDeckNavProtocolHost` получил `_reviewedPassengers` и `TryConfigureReviewedPassengers(NpcBrain[])`. Проверяются explicit attachment, deck navigation, proxy creation, proxy `isOnNavMesh` и совпадение `DeckNavName`. Пустой список и неподготовленные пассажиры отклоняются. Validator: `7/7` pure checks PASS; `check_compile_errors=No compile errors`; `git diff --check=PASS`.

**Граница:** Passenger generation наблюдается только при явном reviewed binding; snapshot/restore, synchronous NavMesh rebuild, provider binding, adapter registration, BootstrapScene и Play Mode не выполнялись. `runtimeRebaseReadiness=NOT_READY`.

**Следующий этап:** Transaction-safe snapshot/rebuild/restore для NavMesh instance и passenger/proxy state.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionShipDeckNavProtocolHost.cs`, `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionShipDeckNavNativeAdapterSource.cs`, `docs/world/floatingorigin/06BY_SHIP_DECK_NAV_PASSENGER_PROVENANCE.md/.json`.

---

## Итерация от 2026-09-12 (T-FO06BZ — ShipDeckNav native snapshot boundary)

**Задача:** Добавить transaction-scoped boundary для native `ShipDeckNav` NavMesh snapshot/rebuild/restore без установки adapter в runtime rebase pipeline.

**Результат:** В `ShipDeckNav` добавлены `ShipDeckNavFloatingOriginSnapshot`, `RegistrationGeneration`, `TryCaptureFloatingOriginSnapshot`, `TryRebuildFloatingOriginSnapshot` и `TryRestoreFloatingOriginSnapshot`. Внутренний `RegisterAt` поддерживает explicit synchronous `Remove + AddNavMeshData`; обычная round-robin регистрация не изменялась. Validator: `8/8` pure checks PASS; `check_compile_errors=No compile errors`; `git diff --check=PASS`.

**Граница:** Passenger/proxy state, NavMeshAgent path/velocity, NpcBrain attachment lifecycle и adapter host invocation остаются не реализованы. `GlobalMotionNativeAdapterSet=EMPTY / UNSEALED`, provider binding, BootstrapScene и Play Mode не выполнялись, `runtimeRebaseReadiness=NOT_READY`.

**Следующий этап:** Связать NavMesh snapshot с explicit passenger/proxy snapshot contract в одном reviewed transaction host.

**Файлы:** `Assets/_Project/Scripts/Ship/ShipDeckNav.cs`, `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionShipDeckNavNativeAdapterSource.cs`, `docs/world/floatingorigin/06BZ_SHIP_DECK_NAV_NATIVE_SNAPSHOT_BOUNDARY.md/.json`.

---

## Итерация от 2026-09-12 (T-FO06CA — NPC ship-deck snapshot contract)

**Задача:** Связать ShipDeckNav snapshot boundary с фактическим состоянием `NpcBrain` passenger/proxy attachment через explicit server-owned capture/restore API.

**Результат:** Созданы `GlobalMotionNpcShipDeckSnapshot`, `TryCaptureFloatingOriginShipDeckSnapshot` и `TryRestoreFloatingOriginShipDeckSnapshot`. Snapshot фиксирует transaction identity, ship/deck identity, parent/local/world pose, agent flags, proxy NavMesh/path state и destination. Capture/restore не вызываются автоматически и требуют server authority. Validator: `9/9` pure checks PASS; `check_compile_errors=No compile errors`; `git diff --check=PASS`.

**Граница:** Combined NavMesh + passenger transaction host ещё не реализован; adapter host/provider/runtime driver/BootstrapScene/Play Mode не изменялись. `GlobalMotionNativeAdapterSet=EMPTY / UNSEALED`, `runtimeRebaseReadiness=NOT_READY`.

**Следующий этап:** Объединить ShipDeckNav и NpcBrain snapshots в одном ordered transaction host с fail-closed rollback.

**Файлы:** `Assets/_Project/Scripts/AI/NpcBrain.cs`, `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionNpcShipDeckSnapshot.cs`, `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionShipDeckNavNativeAdapterSource.cs`, `docs/world/floatingorigin/06CA_NPC_SHIP_DECK_SNAPSHOT_CONTRACT.md/.json`.

---

## Итерация от 2026-09-12 (T-FO06CB — combined ShipDeckNav and passenger transaction host)

**Задача:** Объединить `ShipDeckNavFloatingOriginSnapshot` и `GlobalMotionNpcShipDeckSnapshot` в одном explicit owner-reviewed host с ordered capture/rebuild/validate/restore boundary.

**Результат:** Создан `GlobalMotionShipDeckCombinedTransactionHost` с explicit `NpcBrain[]` binding и API `TryCapture`, `TryRebuild`, `TryValidate`, `TryRestore`. Исправлен compile error `CS0177` на успешном пути `ValidateIdentity(...)` явным `error = null`. Добавлен pure validator: `6/6` checks PASS; `check_compile_errors=No compile errors`.

**Граница:** Host не реализует `IGlobalMotionNativeAdapter`, не зарегистрирован в `GlobalMotionNativeAdapterSet`, provider/runtime driver/BootstrapScene/Play Mode не изменялись. Partial passenger rollback и attachment/lifetime generation ledger остаются незакрытыми. `runtimeRebaseReadiness=NOT_READY`.

**Следующий этап:** Formal rollback result и reviewed passenger attachment/lifetime generation lineage до adapter integration.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionShipDeckCombinedTransactionHost.cs`, `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionShipDeckCombinedTransactionHost.cs`, `docs/world/floatingorigin/06CB_COMBINED_SHIP_DECK_TRANSACTION_HOST.md/.json`.

---

## Итерация от 2026-09-12 (T-FO06CC — combined ShipDeckNav rollback result and binding lineage)

**Задача:** Добавить формальный результат combined transaction, explicit frame/binding lineage и best-effort rollback accounting после T-FO06CB.

**Результат:** Созданы `GlobalMotionShipDeckCombinedTransactionContract` и `GlobalMotionShipDeckCombinedTransactionResult`. Combined snapshot теперь фиксирует `FrameGeneration` и `PassengerBindingGeneration`; host проверяет transaction/deck/passenger identity, выдаёт rollback result и пытается выполнить reverse-order passenger restore после deck restore. Validator: `7/7` pure checks PASS; `check_compile_errors=No compile errors`.

**Граница:** Rollback остаётся best-effort и не является доказанным atomic Unity rollback. NGO attachment/lifetime ledger, adapter integration, provider/runtime driver/BootstrapScene и Play Mode не изменялись. `GlobalMotionNativeAdapterSet=EMPTY / UNSEALED`, `runtimeRebaseReadiness=NOT_READY`.

**Следующий этап:** Reviewed server-owned attachment/lifetime generation source перед adapter seam.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionShipDeckCombinedTransactionContract.cs`, `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionShipDeckCombinedTransactionHost.cs`, `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionShipDeckCombinedTransactionHost.cs`, `docs/world/floatingorigin/06CC_COMBINED_SHIP_DECK_ROLLBACK_LINEAGE.md/.json`.

---

## Итерация от 2026-09-12 (T-FO06CD — passenger attachment and lifetime generation source gate)

**Задача:** Зафиксировать provenance boundary для passenger attachment и ship lifetime generation перед adapter seam.

**Результат:** Source audit подтвердил explicit attachment и `NetworkObjectId`/`IsSpawned`, но не нашёл server-owned monotonic ship lifetime generation producer или protocol-owned attachment generation ledger в проверенных путях. Созданы `GlobalMotionShipDeckPassengerGeneration`, `IGlobalMotionShipDeckPassengerGenerationSource` и fail-closed contract. Validator: `5/5` pure checks PASS; `check_compile_errors=No compile errors`.

**Граница:** Concrete generation source не создан и не привязан к combined host; automatic discovery и inference из `IsSpawned` запрещены. Adapter set/provider/runtime driver/BootstrapScene/Play Mode не изменялись. `GlobalMotionNativeAdapterSet=EMPTY / UNSEALED`, `runtimeRebaseReadiness=NOT_READY`. Search за пределами audited paths остаётся inconclusive.

**Следующий этап:** Подтвердить существующий server-owned producer receipts либо отдельно спроектировать protocol-owned lifecycle ledger.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionShipDeckPassengerGenerationContract.cs`, `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionShipDeckPassengerGenerationContract.cs`, `docs/world/floatingorigin/06CD_PASSENGER_GENERATION_SOURCE_GATE.md/.json`.

---

## Итерация от 2026-09-11 (T-FO06AE — live manifest receipt source)

**Задача:** Подготовить pure evidence source для participant admission и live manifest publication, сохранив runtime discovery и публикацию отключёнными.

**Результат:** Созданы `GlobalMotionRebaseLiveManifestReceipt` и `GlobalMotionRebaseLiveManifestReceiptSource`. Receipt фиксирует manifest digest, publisher identity, session/publication generations и entry count. Выдача разрешается только после required manifest coverage и admission policy pass для каждого entry; validation повторяет digest/count/publisher checks.

**Граница:** Receipt не публикуется в NGO, не обнаруживает Unity objects, не подключён к runtime driver, native adapters, Apply/Rebuild/Validate/Publish или rollback. Текущие gates остаются `participantAdmission=NOT_READY`, `liveManifestPublication=false`, `runtimeRebaseReadiness=NOT_READY`. Compile PASS (`No compile errors`); Play Mode не запускался.

**Следующий этап:** Получить user-controlled evidence для reviewed admission и фактической live publication, затем валидировать receipt на реальной runtime session.

**Файлы:** `GlobalMotionRebaseLiveManifestReceipt.cs`, `docs/world/floatingorigin/06AE_LIVE_MANIFEST_RECEIPT_SOURCE.md/.json`.

---

## Итерация от 2026-09-11 (T-FO06AD — runtime readiness gate)

**Задача:** Добавить fail-closed gate перед подключением sealed native adapter set к runtime driver.

**Результат:** Созданы `GlobalMotionRebaseRuntimeReadinessEvidence` и `GlobalMotionRebaseRuntimeReadinessGate`. Gate требует live manifest publication, required manifest coverage, sealed/full native adapter set и admission evidence для каждого manifest entry. Текущие project gates закономерно блокируют подключение: `participantAdmission=NOT_READY`, `runtimeAdapterReady=NOT_READY`, `runtimeProofComplete=false`, `rollbackReady=false`, `liveManifestPublication=false`.

**Граница:** Unity state, runtime driver, native adapters, participant discovery, manifest publication и rollback не изменялись. Compile PASS (`No compile errors`); Play Mode не запускался.

**Следующий этап:** Подготовить evidence source для participant admission/live manifest без подключения native adapters до live receipts.

**Файлы:** `GlobalMotionRebaseRuntimeReadinessGate.cs`, `docs/world/floatingorigin/06AD_RUNTIME_READINESS_GATE.md/.json`.

---

## Итерация от 2026-09-11 (T-FO06AC — native adapter contract)

**Задача:** Зафиксировать concrete native adapter seam для Transform, Rigidbody, ShipDeckNav, CameraHistory и NetworkBaseline, сохранив participant admission и live manifest gates fail-closed.

**Результат:** Созданы `GlobalMotionNativeAdapterCapability`, `GlobalMotionNativeAdapterDescriptor`, `IGlobalMotionNativeAdapter` и sealed `GlobalMotionNativeAdapterSet`. Валидация требует явные IDs, полное непересекающееся coverage, актуальность/native readiness и полный набор Capture/Apply/Rebuild/Validate/Restore capabilities.

**Граница:** Контракт не вызывает Unity APIs, не создаёт adapter instances, не захватывает/изменяет state, не подключён к runtime driver и не реализует rollback. Compile PASS (`No compile errors`); Play Mode не запускался.

**Следующий этап:** Подключать adapter set к runtime driver только после доказанного participant admission и live manifest publication.

**Файлы:** `GlobalMotionNativeAdapterContracts.cs`, `docs/world/floatingorigin/06AC_NATIVE_ADAPTER_CONTRACT.md/.json`.

---

## Итерация от 2026-09-11 (T-FO06AB — explicit user-controlled runtime driver boundary)

**Задача:** После закрытия T-FO06AA подключить explicit user-controlled request boundary к существующему closed-world coordinator, не выполняя native rebase mutation.

**Результат:** Создан `GlobalMotionRebaseRuntimeDriver` и `IGlobalMotionRebaseRuntimeDriverAdapter`. Driver валидирует только `UserControlled` request, создаёт transaction identity, связывает request с `GlobalMotionRebaseCoordinator.TryPrepare`, пишет ordered `rebase.*` markers и fail-closed останавливается на `native_apply_pipeline_not_connected`. Reset разрешён только после `Aborted`/`Faulted`.

**Граница:** Automatic trigger, Transform/Rigidbody/NavMesh/camera/NGO mutation, native rollback и успешные `Applied/PhysicsSynchronized/Validated/Published/Completed` не подключены. Компонент в BootstrapScene не добавлялся. Compile PASS (`No compile errors`); Play Mode не запускался.

**Следующий этап:** Concrete native adapter contract при сохранении participant admission и live manifest gates в fail-closed состоянии.

**Файлы:** `GlobalMotionRebaseRuntimeDriver.cs`, `docs/world/floatingorigin/06AB_USER_CONTROLLED_RUNTIME_DRIVER.md/.json`.

---

## Итерация от 2026-09-11 (T-FO06AA — closure)

**Задача:** Закрыть diagnosis-driven slice после подтверждения порядка respawn writer и отделить его от floating-origin rebase scope.

**Итог:** Capture 02 доказал порядок `FixedUpdate → NGO NetworkTick → NetworkPlayer.Update/CharacterController.Move до y=-8.02 → PlayerRespawnTracker.Update после 0.526s ниже death threshold → TeleportToClientRpc на y=2502.77 → следующий frame movement с y=2502.77`. Историческая placement anomaly объяснена штатным server-authoritative fall respawn; unknown competing writer для перехода не требуется.

**Статус:** `initialGlobalSpawnGate=PARTIAL_RUNTIME_CONFIRMATION`, `initialPlacementAnomaly=EXPLAINED_AS_SERVER_AUTHORITATIVE_FALL_RESPAWN`, `controlledRebase=NOT_IMPLEMENTED`, `rollback=NOT_IMPLEMENTED`, `runtimeRebaseReadiness=NOT_READY`.

**Граница:** Dormant read-only instrumentation оставлена для evidence ordering; gameplay semantics не изменялись. Повторять тот же respawn capture не требуется.

**Следующий этап:** Отдельная reviewed integration explicit user-controlled rebase driver с ordered `rebase.*` markers, native adapters и fail-closed readiness gates.

**Файлы:** `docs/world/floatingorigin/06AA_CLOSURE.md/.json`.

---

## Итерация от 2026-09-11 (T-FO06AA — runtime capture 02: respawn writer order confirmed)

**Задача:** Точечно проверить пользовательский capture после instrumentation и установить фактический порядок respawn writer относительно `NetworkPlayer.Update`, `CharacterController.Move`, `FixedUpdate` и NGO tick.

**Результат:** На `frame=181` подтверждена последовательность `NetworkPlayer.Update/CharacterController.Move` на `y=-8.02`, затем `respawn.Update` после `0.526s` ниже death threshold, затем `PerformRespawn` и `TeleportToClientRpc` с прямой записью target `y=2502.77`. На `frame=182` movement уже начинается с `y=2502.77`. Историческая anomaly объяснена server-authoritative fall respawn; неизвестный competing writer для этого перехода не требуется.

**Scheduling:** Наблюдался порядок `FixedUpdate → NGO NetworkTick → Update/Move → respawn.Update/TeleportRpc → LateUpdate`. Повторные FixedUpdate/NetworkTick остаются characteristic scheduling, но не являются причиной координатного скачка.

**Warnings:** Unity errors/exceptions в точечной выборке не найдены. `Failed to create agent because it is not close enough to the NavMesh` сохраняется.

**Решение:** Не расширять T-FO06AA initial spawn gate до respawn suppression и не повторять instrumentation capture. Следующий этап — отдельный explicit user-controlled rebase driver с ordered `rebase.*` markers.

**Файлы:** `docs/world/floatingorigin/06AA_RUNTIME_CAPTURE_02.md/.json`.

---

## Итерация от 2026-09-11 (T-FO06AA — respawn writer runtime instrumentation)

**Задача:** Добавить узкие read-only markers вокруг respawn writer, `NetworkPlayer.Update`, `CharacterController.Move` и прямых position writes для следующего пользовательского capture.

**Результат:** В `PlayerRespawnTracker` добавлены markers для server `Update`, fall threshold, `PerformRespawn`, `TeleportToClientRpc` до/после записи позиции, `Physics.SyncTransforms` и завершения RPC. В `NetworkPlayer` добавлены markers для owner `Update`, входа в `ProcessMovement`, выхода из корабля и legacy teleport paths. Существующие `FixedUpdate` и `CharacterController.Move` markers сохранены.

**Граница:** Movement semantics, authority, respawn target, controller state, initial spawn gate и rebase/rollback behavior не изменялись. Compile PASS (`No compile errors`). Play Mode после instrumentation не запускался.

**Следующий этап:** Один пользовательский Play Mode capture и точечный MCP review последовательности `respawn.* → player.Update.* → movement.CharacterController.Move.* → player.FixedUpdate.*` относительно `ngo.NetworkTick` и `baseline.*`.

**Файлы:** `PlayerRespawnTracker.cs`, `NetworkPlayer.cs`, `docs/world/floatingorigin/06AA_RESPAWN_WRITER_RUNTIME_INSTRUMENTATION.md/.json`.

---

## Итерация от 2026-09-11 (T-FO06AA — respawn writer source audit)

**Задача:** После runtime capture 01 проверить исходники `PlayerRespawnTracker` и связанные position writers, не меняя runtime semantics.

**Результат:** `PlayerRespawnTracker.TeleportToClientRpc` подтверждён как реальный direct `transform.position` writer: он отключает `CharacterController`, пишет target position, включает controller, сбрасывает velocity и вызывает `Physics.SyncTransforms`. Его runtime target `(39992.00,2502.77,40000.00)` совпадает с точечной записью `PlayerRespawnTracker` из capture. Fall detection работает server-side при `y <= _deathY` после `_respawnDelay`; manual RPC и combat death имеют дополнительные пути.

**Ограничение:** Исходники не задают transaction/fence между server `PlayerRespawnTracker.Update`, ClientRpc delivery, owner `NetworkPlayer.Update/ProcessMovement`, `FixedUpdate` и `CharacterController.Move`. Единственный writer и точный callback order остаются `INCONCLUSIVE`; legacy correction фактически выключена, а global path отбрасывает legacy coordinate writes.

**Решение:** Не расширять initial spawn gate до respawn gate без отдельного решения. Следующий этап — narrow read-only runtime instrumentation callback order и всех прямых position writers, затем один пользовательский Play Mode capture.

**Файлы:** `docs/world/floatingorigin/06AA_RESPAWN_WRITER_SOURCE_AUDIT.md/.json`.

---

## Итерация от 2026-09-11 (T-FO06AA — runtime capture 01 после initial global spawn gate)

**Задача:** Точечно проверить пользовательский Play Mode capture через Unity MCP без выгрузки полного лога и определить, устраняет ли T-FO06AA историческую initial placement/writer anomaly.

**Результат:** На `frame=137` подтверждены `spawn.NetworkSpawn(... armed=True)`, `Physics.SyncTransforms.begin/end`, `baseline.ActorApplied` и `spawn.InitialGateReleased` в правильном порядке. В доступной выборке не найдены `spawn.InitialGateArmed`, `spawn.FactoryPosePrepared` и `player.FixedUpdate.blocked`; поэтому runtime proof gate ordering классифицирован как `PARTIAL`, а не полный.

**Аномалия:** После release gate переход повторился: на `frame=146` `CharacterController.Move.after` достиг `y=-9.18`, а `PlayerRespawnTracker` записал `Respawning ... pos=(39992.00,2502.77,40000.00)` и `Client teleported ...`. На следующем `frame=147` игрок был на `y=2502.77`. `rebase.*` и rollback markers не найдены. Это исключает T-FO06AA initial gate как достаточное объяснение и выделяет respawn/correction path как главный кандидат competing writer.

**Warnings:** Unity errors/exceptions в точечной выборке не найдены. Повторяется `Failed to create agent because it is not close enough to the NavMesh`; deck/passenger readiness остаётся `INCONCLUSIVE`.

**Следующий этап:** Не повторять тот же capture. Провести read-only audit и узкую instrumentation-проверку `PlayerRespawnTracker`, respawn callback order и всех teleport/set-position writers для `NetworkPlayer_GlobalPilot(Clone)`.

**Файлы:** `docs/world/floatingorigin/06AA_RUNTIME_CAPTURE_01.md/.json`.

---

## Итерация от 2026-09-11 (T-FO06AA — initial global spawn gate integration)

**Задача:** Перейти от повторного baseline/movement capture к distinct implementation slice и закрыть окно initial placement/writer anomaly, обнаруженное в T-FO06Z runtime follow-up 03.

**Причина:** `GlobalMotionSpawnLatch` ранее имел только `Released`. До первого `RecordBaseline` `GlobalMotionActorLink.Required` мог оставаться false, поэтому `NetworkPlayer.FixedUpdate` мог пройти legacy simulation и CharacterController gravity до того, как global baseline был применён. Это соответствует наблюдаемому переходу `y≈1 → y=-7.41 → y≈2502.77` без rebase markers.

**Изменения:**
- добавлен явный `Armed` state в `GlobalMotionSpawnLatch`;
- `GlobalMotionPlayerBootstrap` arms global initial gate до `SetActive(true)`;
- `NetworkPlayer.OnNetworkSpawn` сохраняет prepared armed state;
- `CanSimulateInCurrentCoordinates` и `IsGlobalMotionReady` fail-closed до exact baseline release;
- добавлены ordered evidence markers `spawn.InitialGateArmed`, `spawn.FactoryPosePrepared`, `spawn.NetworkSpawn`, `player.FixedUpdate.blocked`, `spawn.InitialGateReleased`.

**Граница:** Изменение не выполняет rebase, не добавляет automatic trigger и не реализует native rollback. Это исправление initial spawn lifecycle, а не доказательство controlled rebase.

**Проверки:** `check_compile_errors` — `No compile errors`; Play Mode после изменения не запускался, согласно пользовательскому правилу.

**Следующий этап:** Reviewed runtime driver integration с explicit user-controlled request и ordered `rebase.*` markers; не повторять baseline/movement capture до появления driver.

**Файлы:** `GlobalMotionSpawnContracts.cs`, `NetworkPlayer.cs`, `GlobalMotionPlayerBootstrap.cs`, `docs/world/floatingorigin/06AA_INITIAL_GLOBAL_SPAWN_GATE.md/.json`, roadmap.

---

## Итерация от 2026-09-11 (T-FO06Z — post-playtest follow-up 03 и закрытие повторного capture gate)

**Задача:** Проверить завершённый Play Mode capture точечно через Unity MCP, зафиксировать runtime evidence и определить, требуется ли ещё один идентичный capture.

**Результат:** После остановки Play Mode подтверждены `playMode=false`, canonical `BootstrapScene`, `hasCompilationErrors=false`, baseline на `frame=221`, стабильный binding `4872018665147106836/94/1/1/2`, post-placement movement и `20/20` deck/passenger readiness. На `frame=221` записаны `SyncTransforms`, `ActorApplied`, `AcknowledgeApplied`; позднее `ccGrounded=True` и movement до примерно `(39993.45,2502.17,40000.56)`.

**Новая anomaly:** В начале окна игрок падает с `y=1.00` до `y=-7.41` за frames `221–235`, затем на том же `frame=235` sampled state уже находится на `y=2502.77` при отсутствии explicit `ActorApplied`, `SyncTransforms` или `rebase.*` marker. Это не считается controlled rebase; initial placement или competing writer остаётся `INCONCLUSIVE`. Повторные `FixedUpdate` и пачки `NetworkTick` в одном frame также остаются `INCONCLUSIVE`.

**Граница:** Фильтры `rebase` и `rollback` вернули `0`; runtime driver не подключён. `Jump=NOT_OBSERVED` в доступном pointwise окне; NavMesh warning остаётся transient qualification. Compile errors отсутствуют; два MCP client-handler lifecycle messages не являются игровыми ошибками.

**Решение:** Повторный одинаковый capture gate закрыт. Дальше не запускаем тот же тест по кругу. Следующий этап — implementation/debugging slice для initial placement/writer boundary и reviewed runtime driver с ordered markers/native rollback; после изменения runtime потребуется один новый serial Play Mode capture.

**Файлы:** `docs/world/floatingorigin/06Z_RUNTIME_CAPTURE_FOLLOWUP_03.md/.json`; обновлены roadmap и этот журнал. Код, сцены, префабы и NavMesh не изменялись.

---

## Итерация от 2026-09-11 (T-FO06Z — reviewed controlled-rebase transaction boundary contract)

**Задача:** Продолжить интеграцию после source audit безопасным runtime-independent этапом: зафиксировать explicit user-controlled trigger, строгую последовательность rebase phases и отдельную rollback boundary до подключения concrete adapters.

**Результат:** Создан `GlobalMotionRebaseTransactionContract.cs`. Он валидирует только `UserControlled` trigger, transaction/frame identity и bounded reason; допускает forward sequence `Requested → FramePrepared → Applied → PhysicsSynchronized → Validated → Published → Completed`, а rollback sequence `RollbackBegun → Restored → RollbackCompleted`. Fail-closed `Aborted/Faulted` transitions отделены от successful completion.

**Граница:** Контракт не подключён к `GlobalMotionRebaseCoordinator`, не вызывает Unity APIs, не меняет Transform/Rigidbody/NavMesh/camera/NGO, не публикует manifest/frame и не реализует native rollback. Automatic threshold trigger намеренно не добавлялся.

**Проверки:** Unity compile — `No compile errors`. Play Mode, scene/prefab save, runtime trigger, frame mutation, rollback и screenshots не выполнялись.

**Gate:** `transactionBoundaryContract=PASS`, `runtimeTrigger=NOT_CONNECTED`, `controlledRebase=INCONCLUSIVE`, `rollback=NOT_IMPLEMENTED`, `runtimeProofComplete=false`, `runtimeAdapterReady=false`, `rollbackReady=false`, `admittedParticipants=0`, `liveManifestPublication=false`, `applyRebuildValidatePublishConnected=false`, `runtimeRebaseReadiness=NOT_READY`.

**Файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionRebaseTransactionContract.cs`, `docs/world/floatingorigin/06Z_REBASE_TRANSACTION_BOUNDARY_CONTRACT.md/.json`; обновлены roadmap и этот журнал.

**Следующий шаг:** Не подключать contract автоматически и не вызывать `Apply/Rebuild/Validate/Publish`; сначала подготовить отдельный reviewed runtime driver с ordered markers и native rollback evidence.

---

## Итерация от 2026-09-11 (T-FO06Z — source audit controlled-rebase trigger и rollback boundary)

**Задача:** Продолжить план после T-FO06Z runtime follow-up 02 и документально проверить, существует ли в проекте уже интегрированный runtime trigger controlled rebase, подключены ли `Apply/Rebuild/Validate/Publish`, и является ли rollback contract рабочим runtime restore.

**Результат:** Прямой read-only поиск по `Assets/_Project/Scripts/World/FloatingOrigin/Network`, `Assets/_Project/Scripts` и floating-origin reports подтвердил, что `GlobalMotionRebaseCoordinator` реализует только `Idle → Requested → Frozen → Preflighted → Captured` с abort cleanup. Interface-level `TryApply`, `TryRebuild`, `TryValidate` и `TryRestore` существуют, но штатная `TryPrepare` их не вызывает; publish boundary отсутствует. Интегрированный runtime trigger и ordered `rebase.*`/`rollback.*` markers в проверенных областях не найдены.

**Rollback boundary:** `UnityStateRollbackContract` остаётся runtime-independent validator: он проверяет переданное evidence envelope, но не захватывает и не восстанавливает `Transform`, `Rigidbody`, ShipDeckNav, camera history или network baseline. Последний runtime capture не содержит native rollback markers.

**Ограничение аудита:** Изолированный project-audit через Unity exploration agent завершился `network error`; поэтому утверждение «trigger не найдено» относится к прямым audited paths и точным lifecycle identifiers, а не к недоказуемому отсутствию любого внешнего вызова во всём проекте.

**Gate:** `sourceAudit=PASS_WITH_SCOPE_LIMIT`, `runtimeTrigger=NOT_FOUND_IN_AUDITED_SOURCES`, `controlledRebase=INCONCLUSIVE`, `rollback=NOT_OBSERVED`, `runtimeProofComplete=false`, `runtimeAdapterReady=false`, `rollbackReady=false`, `admittedParticipants=0`, `liveManifestPublication=false`, `applyRebuildValidatePublishConnected=false`, `runtimeRebaseReadiness=NOT_READY`.

**Изменения:** Созданы `docs/world/floatingorigin/06Z_SOURCE_AUDIT_AND_TRIGGER_ABSENCE.md` и `.json`; код, сцены, префабы, NavMesh и runtime configuration не изменялись.

**Следующий шаг:** Не подключать concrete adapters, live manifest или `Apply/Rebuild/Validate/Publish`; сначала согласовать отдельный reviewed runtime boundary с explicit user-controlled trigger, ordered phase markers и native rollback evidence.

---

## Итерация от 2026-09-11 (T-FO06Z runtime follow-up 02 — pointwise review после движения и прыжка)

**Задача:** Проверить завершённый пользовательский Play Mode capture точечно через Unity MCP после движения, прыжка и остановки теста без передачи полного Console Log.

**Результат:** После остановки Play Mode подтверждены `playMode=false`, canonical `BootstrapScene` и `hasCompilationErrors=false`. На `frame=162` зафиксированы `Physics.SyncTransforms.begin/end`, `baseline.ActorApplied`, `baseline.AcknowledgeApplied` и `adapter=Ready` с binding `5038395829736550539/94/1/1/2`.

**Movement/jump:** Player movement подтверждён изменением позиции примерно с `(39992.00,2502.17,40000.00)` до `(39988.30,2502.17,40004.43)`. Instrumented jump подтверждён на `frame=528/529` через `grounded=False`, `velocity.y=6.07/5.21` и `motion.y=0.22/0.11`; позднее подтверждено возвращение `grounded=True;ccGrounded=True`.

**Deck/passenger:** Sampled snapshots подтвердили `decks=20`, `passengerCount=20`, все deck entries `reg=True;instance=True;ready=True`, все passengers `active=True;proxy=True;onNav=True;navActive=True`. Повторные NavMesh warnings сохранены как transient startup warning.

**Граница:** Sampled revisions `1,2,20,21` сохраняли один binding identity и `adapter=Ready`, но explicit rebase markers не найдены. Фильтры `rollback`, `shutdown` и `disconnect` не нашли evidence; поздняя camera evidence содержит `LateUpdate.skip(cursor=None)`. Поэтому camera continuity, controlled rebase и rollback остаются `INCONCLUSIVE/NOT_OBSERVED`; `runtimeProofComplete=false`, `runtimeAdapterReady=false`, `rollbackReady=false`, admission/live manifest отсутствуют. Сцены, префабы, код и NavMesh не изменялись.

**Файлы:** `docs/world/floatingorigin/06Z_RUNTIME_CAPTURE_FOLLOWUP_02.md`, `docs/world/floatingorigin/06Z_RUNTIME_CAPTURE_FOLLOWUP_02.json`, обновлены `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md` и этот журнал.

**Следующий шаг:** Не включать concrete adapters, live manifest или `Apply/Rebuild/Validate/Publish`; отдельно закрыть controlled rebase transaction и rollback evidence.

---

## Итерация от 2026-09-11 (T-FO06Z runtime follow-up 01 — точечная проверка Unity MCP)

**Задача:** Проверить пользовательский Play Mode capture после T-FO06Z без загрузки полного Console Log в контекст и зафиксировать ShipDeckNav/passenger evidence.

**Результат:** Unity MCP подтвердил активный Play Mode в canonical `BootstrapScene`, отсутствие compile errors и наличие `[T-FO06Y]` records. В sampled snapshots наблюдались `decks=20`; все 20 deck entries имели `reg=True`, `instance=True`, `ready=True`, `data=NavMesh-DeckNavSurface`. Зафиксировано `passengerCount=20`; все 20 passengers имели `active=True`, `proxy=True`, `onNav=True`, `navActive=True`. Точечные фильтры `reg=False` и `onNav=False` вернули `0` совпадений.

**Rebase/player evidence:** Observed revisions `1→2→3→4→5→6`, `adapter=Ready`, `baselinePlaced=True`, после placement/rebase `grounded=True`, `ccGrounded=True`, `ccEnabled=True`; движение подтверждено изменением позиции игрока. Jump в sampled MCP window отдельно не подтверждён.

**Граница и warnings:** Повторно наблюдалось `Failed to create agent because it is not close enough to the NavMesh`; поэтому readiness классифицирована как observed с transient startup warning, а не как полностью чистый NavMesh запуск. Фильтр `navActive=False` завершился MCP timeout и помечен **INCONCLUSIVE**. `runtimeProofComplete=false`, `runtimeAdapterReady=false`, `rollbackReady=false`, `admittedParticipants=0`, `liveManifestPublication=false`, `Apply/Rebuild/Validate/Publish` не подключались. Сцены, префабы, NavMesh и runtime rebase не изменялись.

**Файлы:** `docs/world/floatingorigin/06Z_RUNTIME_CAPTURE_FOLLOWUP_01.md`, `docs/world/floatingorigin/06Z_RUNTIME_CAPTURE_FOLLOWUP_01.json`, обновлены `docs/world/floatingorigin/06Z_SHIP_DECK_RUNTIME_EVIDENCE_ADAPTER.md`, `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md` и этот журнал.

**Следующий шаг:** Отдельный serial gate для controlled rebase/post-rebase continuity, rollback evidence и participant/admission policy. До него не подключать concrete adapters, live manifest или `Apply/Rebuild/Validate/Publish`.

---

## Итерация от 2026-09-11 (T-FO06Z — dormant ShipDeckNav/passenger runtime evidence adapter)

**Задача:** Продолжить T-FO06Y после успешного baseline/movement capture и добавить read-only evidence для отдельного ShipDeckNav/passenger gate, не включая runtime rebase.

**Результат:** В `ShipDeckNav` добавлены read-only признаки регистрации и валидности native `NavMeshDataInstance`; в `NpcBrain` добавлены read-only признаки explicit attachment, deck proxy и `isOnNavMesh`. `GlobalMotionRuntimeEvidenceProbe` теперь пишет эти данные в существующие `[T-FO06Y]` строки для всех runtime `ShipDeckNav` и NPC с explicit ship attachment.

**Проверки:** Unity compile — `No compile errors`; validation трёх изменённых scripts — `0 errors` и только общий warning об аллокациях строк при runtime logging. Play Mode, screenshots, scene/prefab save, NavMesh mutation, runtime rebase, admission и live manifest не выполнялись.

**Граница:** Это dormant evidence adapter, а не исправление NavMesh и не runtime participant admission. `runtimeProofComplete=false`, `runtimeAdapterReady=false`, `rollbackReady=false`, `admittedParticipants=0`, `liveManifestPublication=false`, `applyRebuildValidatePublishConnected=false`. ShipDeckNav/passenger readiness остаются `UNVERIFIED` до пользовательского capture.

**Следующий шаг:** Пользовательский serial capture с включённым `Capture Enabled` должен подтвердить для deck/crew `reg=true`, `instance=true`, `ready=true`, `proxy=true`, `onNav=true`, active attachment и стабильную ship identity. До этого не подключать concrete adapters, `Apply/Rebuild/Validate/Publish` или общий transform shift.

**Изменения:** `Assets/_Project/Scripts/Ship/ShipDeckNav.cs`, `Assets/_Project/Scripts/AI/NpcBrain.cs`, `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionRuntimeEvidenceProbe.cs`, `docs/world/floatingorigin/06Z_SHIP_DECK_RUNTIME_EVIDENCE_ADAPTER.md`, `docs/world/floatingorigin/06Z_SHIP_DECK_RUNTIME_EVIDENCE_ADAPTER.json`, обновлены roadmap и этот журнал.

---

## Итерация от 2026-09-11 (T-FO06Y — fourth user runtime capture follow-up)

**Задача:** Точечно разобрать текущий пользовательский Play Mode capture через Unity MCP без загрузки полного Console Log в контекст.

**Результат:** В активном Play Mode подтверждены baseline transition на frame `271`, `Physics.SyncTransforms.begin/end`, `baseline.ActorApplied`, `baseline.AcknowledgeApplied`, `adapter=Ready`, jump, controlled movement, стабильный binding `5044784805265246929/94/1/1/2` и post-movement stable state. Camera после примерно frame `597` перешла в `skip(... cursor=None)` при сохранённом target.

**Граница:** Runtime rebase, post-rebase continuity, rollback, participant admission, live manifest и passenger/NavMesh readiness не подтверждены. Повторные FixedUpdate/NetworkTick остаются `INCONCLUSIVE`. Play Mode агентом не останавливался; код, сцены и префабы не изменялись.

**Файлы:** `docs/world/floatingorigin/06Y_RUNTIME_CAPTURE_FOLLOWUP_04.md`, `docs/world/floatingorigin/06Y_RUNTIME_CAPTURE_FOLLOWUP_04.json`, обновлены `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md` и этот журнал.

**Следующий шаг:** Отдельный user-controlled участок с фактическим runtime rebase/post-rebase continuity, rollback и passenger/deck readiness; не подключать concrete adapters и `Apply/Rebuild/Validate/Publish`.

---

## Итерация от 2026-09-11 (T-FO06Y — next serial runtime evidence gate)

**Задача:** Зафиксировать следующий user-controlled capture gate после source analysis 04 и подготовить дальнейшую интеграцию без преждевременного подключения runtime rebase.

**Результат:** Созданы `docs/world/floatingorigin/06Y_RUNTIME_CAPTURE_GATE_05.md/.json`. Документированы подтверждённые probe channels, отсутствующие baseline/physics/rebase/rollback/passenger evidence, точные требования к следующему serial capture и fail-closed gate values.

**Граница:** Play Mode, screenshots, сетевые сессии, scene/prefab save и runtime mutation агентом не выполнялись. `runtimeProofComplete=false`, `runtimeAdapterReady=false`, `rollbackReady=false`, `admittedParticipants=0`, `liveManifestPublication=false`, `applyRebuildValidatePublishConnected=false`. Concrete adapters, `Apply/Rebuild/Validate/Publish`, `FloatingOriginMP`, player-only shift и generic shared `SetParent` остаются заблокированы.

**Рабочее дерево:** Обнаружено отдельное незакоммиченное изменение `Assets/_Project/Prefabs/FloatingOrigin/NetworkPlayer_GlobalPilot.prefab` (`_captureEnabled=1` и Unity-пересчёт `GlobalObjectIdHash`). Оно не изменялось и не включено в этот документационный этап; требуется отдельный user review, поскольку committed contract описывает probe как выключенный по умолчанию.

**Файлы:** `docs/world/floatingorigin/06Y_RUNTIME_CAPTURE_GATE_05.md`, `docs/world/floatingorigin/06Y_RUNTIME_CAPTURE_GATE_05.json`, обновлены `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md` и этот журнал.

**Следующий шаг:** Пользовательский serial capture с baseline transition, `Physics.SyncTransforms`, movement/jump, controlled rebase/post-rebase continuity, rollback и passenger/deck readiness без NavMesh blocker.

---

## Итерация от 2026-09-11 (T-FO06Y — source analysis runtime evidence gates)

**Задача:** Проверить по исходникам probe/adapter/replicator/camera, почему третий capture содержит частичную evidence, но не содержит `Physics.SyncTransforms`, `baseline.AcknowledgeApplied` и `baseline.ActorApplied`.

**Результат:** Read-only анализ подтвердил условия записи: `AcknowledgeApplied` появляется только при переходе `_baselineApplied=false → true`; `ActorApplied` — только в ветке нового binding; `SyncTransforms.begin/end` — только при фактическом `WritePose` baseline/body-less pose. `RecordEvent` также требует активный probe и `_captureEnabled=true`, а camera `LateUpdate.begin/end` требует target и locked cursor.

**Интерпретация:** Отсутствие baseline/physics markers совместимо с тем, что initial baseline произошёл до evidence window или в окне не было нового binding/WritePose. Причина scheduling anomaly с повторными `FixedUpdate`/несколькими `NetworkTick` остаётся **INCONCLUSIVE**; NavMesh/passenger readiness также **INCONCLUSIVE**.

**Граница:** Сцены, префабы, runtime state и координатная логика не изменялись. `runtimeProofComplete=false`, `runtimeAdapterReady=false`, `rollbackReady=false`, `admittedParticipants=0`; concrete adapters и `Apply/Rebuild/Validate/Publish` остаются заблокированы.

**Файлы:** `docs/world/floatingorigin/06Y_RUNTIME_EVIDENCE_SOURCE_ANALYSIS_04.md`, `docs/world/floatingorigin/06Y_RUNTIME_EVIDENCE_SOURCE_ANALYSIS_04.json`, обновлены `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md` и этот журнал.

---

## Итерация от 2026-09-11 (T-FO06Y — третий пользовательский runtime capture follow-up)

**Задача:** Проанализировать третий предоставленный пользователем Unity Console export от `2026-09-11 18:56:49` (`1319` записей) после появления `[T-FO06Y]` evidence.

**Результат:** Probe records присутствуют в окне `frame=2958..3324`, `fixedTime=44.5200..51.9800`. Runtime pilot `NetworkPlayer_GlobalPilot(Clone)` сохраняет binding `5641052402999880809/94/1/1/2`; adapter сообщает `Ready`, `baselinePlaced=True`. Подтверждены player/CharacterController movement hooks, grounded state, Animator/root motion, NGO ticks/control/binding, camera ownership и позднее появление полноценного `camera.LateUpdate.begin/end`.

**Runtime ordering:** Зафиксированы повторные `player.FixedUpdate.begin` в отдельных frames и несколько `ngo.NetworkTick` в одном frame; это scheduling/order anomaly, но причина по capture не установлена. `camera.LateUpdate.skip` преобладает до `frame=3158`, полноценное camera update наблюдается после `frame=3159`.

**Граница:** В `[T-FO06Y]` отсутствуют `Physics.SyncTransforms.begin/end`, `baseline.AcknowledgeApplied` и `baseline.ActorApplied`. Игрок не двигался, `onPlatform=False`, `inShip=False`, `origin=(0,0,0)`, runtime rebase не выполнялся. Повторные NavMesh warnings сохраняют deck/passenger gate как **INCONCLUSIVE**; disconnect/shutdown не является rollback evidence.

**Gate:** `runtimeProofComplete=false`, `runtimeAdapterReady=false`, `rollbackReady=false`, `admittedParticipants=0`, `liveManifestPublication=false`, `applyRebuildValidatePublishConnected=false`. Concrete adapters и runtime frame mutation остаются заблокированы.

**Файлы:** `docs/world/floatingorigin/06Y_RUNTIME_CAPTURE_FOLLOWUP_03.md`, `docs/world/floatingorigin/06Y_RUNTIME_CAPTURE_FOLLOWUP_03.json`, обновлены `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md` и этот журнал. Пользовательские Play Mode, screenshots и runtime mutation автоматически не выполнялись.

---

## Итерация от 2026-09-11 (T-FO06Y — второй пользовательский runtime capture follow-up)

**Задача:** Проверить второй предоставленный пользователем Unity Console export от `2026-09-11 18:53:31` (`805` записей, `15 секунд`) после предыдущего T-FO06Y capture follow-up.

**Результат:** Во втором export снова отсутствуют строки `[T-FO06Y]`; найдено `0` probe records. Причина отсутствия instrumentation по логам остаётся **INCONCLUSIVE**. Созданы `docs/world/floatingorigin/06Y_RUNTIME_CAPTURE_FOLLOWUP_02.md` и `.json`.

**Подтверждено:** Static native/player startup PASS: `ready=True;recorded=150;pending=0;unspawned=0;retired=0;nodes=150;blocker=<none>`, `CompletePlacement ready=True;baseline=True`, `SpawnAsPlayerObject`, `origin=(0,0,0);local=(39992.00,1.00,40000.00)`. Снова наблюдались `20` ShipDeckNav registrations, `20` explicit crew attachment requests и `20` named crew spawns, но NavMesh agent failures повторяются в `ShipDeckNav.cs:200`, `NpcBrain.cs:688` и `ShipCrewSpawner.cs:154`. Дополнительно появился warning `The referenced script (Unknown) on this Behaviour is missing!`; его связь с jitter не доказана.

**Граница:** Movement/CharacterController, grounding/platform carry, Animator/root motion, NGO tick/control/baseline, physics ordering, camera ownership/history, post-rebase continuity и Unity rollback — **UNVERIFIED**. `runtimeProofComplete=false`, `runtimeAdapterReady=false`, `rollbackReady=false`, `admittedParticipants=0`; runtime rebase и live manifest не выполнялись.

**Следующий шаг:** Повторить serial capture с явным включением `Capture Enabled` на `NetworkPlayer_GlobalPilot(Clone)` и проверить появление `[T-FO06Y]` до экспорта. До этого не подключать concrete adapters, `Apply/Rebuild/Validate/Publish` или общий transform shift.

---

## Итерация от 2026-09-11 (T-FO06Y — пользовательский runtime capture follow-up)

**Задача:** Проверить предоставленный пользователем Unity Console export от `2026-09-11 18:49:19` (`768` записей, около `15 секунд`) после подготовки dormant `GlobalMotionRuntimeEvidenceProbe`.

**Результат:** В export отсутствуют строки с префиксом `[T-FO06Y]`; фактически найдено `0` probe records. Причина отсутствия не устанавливается по одному export; runtime instrumentation evidence не получено. Созданы `docs/world/floatingorigin/06Y_RUNTIME_CAPTURE_FOLLOWUP.md` и `.json`.

**Подтверждено:** Static native/player startup повторно PASS: `ready=True;recorded=150;pending=0;unspawned=0;retired=0;nodes=150;blocker=<none>`, `CompletePlacement ready=True;baseline=True`, `SpawnAsPlayerObject` и `origin=(0,0,0);local=(39992.00,1.00,40000.00)`. Наблюдались `20` ShipDeckNav registrations, `20` explicit crew attachment requests и `20` named crew spawns; повторные NavMesh agent failures в `ShipDeckNav.cs:200`, `NpcBrain.cs:688` и `ShipCrewSpawner.cs:154` сохраняют deck/passenger evidence как **INCONCLUSIVE**.

**Граница:** Player movement/CharacterController, grounding/platform carry, Animator/root motion, NGO tick/control/baseline, physics ordering, camera ownership/history, post-rebase continuity и Unity rollback — **UNVERIFIED** из-за отсутствия `[T-FO06Y]` records. `runtimeProofComplete=false`, `runtimeAdapterReady=false`, `rollbackReady=false`, `admittedParticipants=0`; runtime rebase и live manifest не выполнялись.

**Следующий шаг:** Повторить serial user-controlled capture с явным включением `Capture Enabled` на `NetworkPlayer_GlobalPilot(Clone)` и проверить наличие `[T-FO06Y]` строк перед экспортом. До этого не подключать concrete adapters, `Apply/Rebuild/Validate/Publish` или общий transform shift.

---

## Итерация от 2026-09-11 (T-FO06Y — dormant runtime instrumentation probe)

**Задача:** Подготовить отдельный user-controlled runtime capture для изоляции jitter boundaries после T-FO06X, не запуская Play Mode и не подключая runtime rebase.

**Результат:** Создан `GlobalMotionRuntimeEvidenceProbe.cs` и добавлен только в isolated `NetworkPlayer_GlobalPilot.prefab`; `_captureEnabled=false` по умолчанию. Read-only hooks в `NetworkPlayer`, `SpringArmCamera`, `GlobalMotionReplicator` и `GlobalMotionPoseAdapter` записывают ordered `[T-FO06Y]` markers для movement/CharacterController, grounding/platform carry, Animator root-motion state, NGO tick/control/baseline, `Physics.SyncTransforms()` и camera target/lag/collision history.

**Проверки:** Unity compile — **No compile errors** после исправления local-name conflict, namespace и Unity 6 obsolete API. Pilot prefab metadata подтверждает новый компонент. Play Mode, screenshots, runtime state mutation, rebase, admission и live manifest не выполнялись. Reports: `docs/world/floatingorigin/06Y_RUNTIME_INSTRUMENTATION_PROBE.md/.json`.

**Граница:** Runtime evidence ещё отсутствует. `runtimeProofComplete=false`, `runtimeAdapterReady=false`, `rollbackReady=false`, `admittedParticipants=0`; NavMesh/passenger blocker сохраняется. Runtime rebase readiness — **NOT READY**.

**Следующий шаг:** Пользователь вручную включает `Capture Enabled` на `NetworkPlayer_GlobalPilot(Clone)` в Play Mode и экспортирует `[T-FO06Y]` lines вместе с Console Log. До этого не подключать concrete adapters, `Apply/Rebuild/Validate/Publish` или общий transform shift.

---

## Итерация от 2026-09-11 (T-FO06X — новый 20-секундный Host runtime-proof follow-up)

**Задача:** Проверить новый предоставленный пользователем 20-секундный Host Play Mode log против T-FO06T/T-FO06S и зафиксировать визуально сохраняющийся jitter без преждевременного включения runtime rebase.

**Результат:** Созданы `06X_USER_PLAYTEST_RUNTIME_PROOF_FOLLOWUP.md` и `.json`. Повторно подтверждены `ready=True;recorded=150;pending=0;unspawned=0;retired=0;nodes=150;blocker=<none>`, успешные `StartHost`/`PeerConnected`, `CompletePlacement ready=True;baseline=True`, `SpawnAsPlayerObject`, скрытие двух startup menus и `origin=(0,0,0);local=(39992.00,1.00,40000.00)`. Пользователь сообщил, что визуально игра работает, но jitter персонажа сохраняется.

**Доказательства:** Наблюдались `20` `ShipDeckNav Registered`, `20` explicit crew attachment requests и `20` named crew spawns. Одновременно повторяются `Failed to create agent because it is not close enough to the NavMesh` в `ShipDeckNav.cs:200`, `NpcBrain.cs:688` и `ShipCrewSpawner.cs:154`; valid deck registration, proxy `isOnNavMesh`, completed attachment и passenger provenance не доказаны. Camera ownership/history, NGO/physics ordering, post-rebase baseline и rollback не записаны.

**Граница:** Static native/player startup — **PASS** для этого запуска. Jitter — **PRESENT по пользовательскому наблюдению**, его точный источник — **INCONCLUSIVE**. `runtimeProofComplete=false`, `runtimeAdapterReady=false`, `rollbackReady=false`, live manifest не публиковался, admitted participants `0`; `Apply/Rebuild/Validate/Publish` и frame mutation не выполнялись. Несвязанные gameplay warnings массово не исправлялись.

**Следующий шаг:** Отдельный serial user-controlled instrumentation capture для camera/player movement/Animator/CharacterController/NGO tick/physics/baseline; NavMesh/passenger blocker сохраняется. До новых records не подключать concrete adapters и не выполнять общий transform shift.

---

## Итерация от 2026-09-11 (T-FO06W — camera ownership/history и Unity-state rollback contracts)

**Задача:** Сверить продвижение с главным архитектурным планом и пакетно закрыть две независимые pure proof boundaries из T-FO06T/T-FO06N: camera ownership/history и Unity-state rollback.

**Результат:** Созданы `CameraOwnershipHistoryContract.cs`, `ValidateCameraOwnershipHistoryContract.cs`, `UnityStateRollbackContract.cs`, `ValidateUnityStateRollbackContract.cs`, отчёты `06W_CAMERA_AND_ROLLBACK_PROOF_CONTRACTS.json/.md`. Главный план дополнен актуальным статусом T-FO06N–T-FO06W. Runtime startup, `ShipDeckNav.cs`, `NpcBrain.cs`, `ShipCrewSpawner.cs`, сцены и prefabs не изменялись.

**Проверки:** Camera validator — `15 pure checks PASS / 0 FAIL`; rollback validator — `20 pure checks PASS / 0 FAIL`; Unity compile — `No compile errors`; всего `35 PASS / 0 FAIL`. Play Mode и runtime mutation не выполнялись.

**Граница:** Pure contracts — **PASS**. Runtime camera ownership/history, native rollback, NavMesh readiness, passenger provenance, NGO/physics ordering и runtime rebase — **UNVERIFIED/INCONCLUSIVE**. Runtime rebase readiness — **NOT READY**, admitted participants `0`.

**Следующий шаг:** Не подключать contracts автоматически. Получить user/owner evidence для runtime boundaries; classification 55 scene-owned gameplay roots и participant mapping остаются отдельными reviewed gates.

---

## Итерация от 2026-09-11 (T-FO06V — ShipDeckNav/NavMesh readiness gate)

**Задача:** Добавить только dormant pure fail-closed readiness contract для `ShipDeckNav`/NavMesh и completed passenger attachment после пользовательского T-FO06U capture, не исправляя runtime warnings и не меняя startup.

**Результат:** Созданы `ShipDeckNavReadinessContract.cs`, `ValidateShipDeckNavReadinessContract.cs`, `06V_SHIP_DECK_NAV_READINESS_GATE.json` и `06V_SHIP_DECK_NAV_READINESS_GATE.md`. Контракт требует отдельный valid `NavMeshDataInstance`, созданный proxy agent, `proxyAgentIsOnNavMesh`, explicit attachment request, resolved anchor, completed attachment и passenger provenance. Одна строка `ShipDeckNav Registered` или один attachment request readiness не дают.

**Проверки:** Validator содержит 15 pure checks, включая deterministic failure precedence и evidence immutability. Unity compile — `No compile errors`; menu validator — `15 pure checks PASS / 0 FAIL`. Play Mode, runtime rebase, live manifest admission, scene/prefab mutation и runtime startup changes не выполнялись.

**Граница:** Pure contract/validator — **PASS только после compile verification**. Runtime NavMeshDataInstance validity, proxy-agent readiness, `isOnNavMesh`, completed passenger attachment и provenance — **UNVERIFIED/INCONCLUSIVE**. Runtime rebase readiness — **NOT READY**, admitted participants `0`.

**Следующий шаг:** Не подключать contract автоматически и не менять `ShipDeckNav.cs`, `NpcBrain.cs` или `ShipCrewSpawner.cs`; отдельный user-controlled runtime evidence capture возможен только после согласования adapter boundary.

---

## Итерация от 2026-09-11 (T-FO06U — user Play Mode runtime-proof audit)

**Задача:** Проверить предоставленный пользователем 15-секундный Unity runtime log против dormant proof contract T-FO06T и fail-closed admission policy T-FO06S.

**Результат:** Добавлены `06U_USER_PLAYTEST_RUNTIME_PROOF_AUDIT.json` и `06U_USER_PLAYTEST_RUNTIME_PROOF_AUDIT.md`. Подтверждены `ready=True;recorded=150;pending=0;unspawned=0;retired=0;nodes=150;blocker=<none>`, успешный Host/player startup, `CompletePlacement ready=True;baseline=True`, `SpawnAsPlayerObject` и `origin=(0,0,0);local=(39992,1,40000)`.

**Подтверждено:** В логе наблюдаются 20 `ShipDeckNav Registered` и 20 named crew spawn/attachment request sequences, но рядом повторяются NavMesh agent failures в `ShipDeckNav.cs:200`, `NpcBrain.cs:688` и `ShipCrewSpawner.cs:154`; поэтому deck/NavMesh readiness и passenger provenance остаются **INCONCLUSIVE**.

**Proof result:** Camera ownership/history, NGO tick ordering, physics ordering, post-rebase baseline continuity и Unity-state rollback — **UNVERIFIED**. `runtimeProofComplete=false`, `runtimeAdapterReady=false`, `rollbackReady=false`, admitted participants `0`; live manifest не публиковался.

**Граница:** Static native preparation и initial Host/player gate — **PASS** для данного запуска. Floating-origin runtime proof и runtime rebase readiness — **NOT READY**. Несвязанные gameplay warnings не исправлялись массово.

**Следующий шаг:** Отдельно подготовить минимальный user-controlled runtime capture для camera/deck/NGO/physics/baseline boundaries и удерживать admission fail-closed до устранения NavMesh blocker и появления rollback evidence.

---

## Итерация от 2026-09-11 (T-FO06T — dormant runtime-proof contract)

**Задача:** Подготовить явный immutable contract для будущих user-controlled Play Mode runtime proof captures, не собирая Unity state и не подключая live admission.

**Результат:** Созданы `GlobalMotionRebaseRuntimeProofContract.cs` и `ValidateGlobalMotionRebaseRuntimeProofContract.cs`. Контракт фиксирует семь независимых требований: camera ownership/history, ShipDeckNav registration, passenger provenance, NGO tick ordering, physics ordering, network baseline continuity и Unity-state rollback. Добавлены отчёты `06T_RUNTIME_PROOF_CONTRACT.json` и `06T_RUNTIME_PROOF_CONTRACT.md`.

**Подтверждено:** Финальная Unity compile-проверка — `No compile errors`; menu validator выполнил `11 pure checks PASS / 0 FAIL`. Первоначальная `CS1503` ошибка byte-mask conversion исправлена до финальной проверки. Требования и verified scope валидируются fail-closed с детерминированным первым отсутствующим proof.

**Проверки:** Контракт не обращается к Unity objects, scenes, Transform, Rigidbody, NavMesh, camera или NGO; runtime probes, Play Mode, live manifest publication, automatic admission и rebase mutation не выполнялись. Catalog/profile/prefab/scene state не изменялись.

**Граница:** Dormant runtime-proof contract — **PASS**. Runtime evidence и runtime rebase readiness — **NOT READY**. Camera/history, ShipDeckNav/passenger provenance, NGO tick/baseline ordering, physics ordering и native Unity rollback остаются **INCONCLUSIVE**.

**Следующий шаг:** Использовать контракт только для отдельного user-controlled Play Mode capture после согласования конкретных probe adapters; до фактических records не менять admission policy и не публиковать live manifest.

---

## Итерация от 2026-09-11 (T-FO06S — fail-closed participant admission policy gate)

**Задача:** Добавить pure fail-closed admission policy contract для будущего reviewed participant manifest без automatic discovery, live manifest publication или runtime rebase.

**Результат:** Созданы `GlobalMotionRebaseParticipantAdmissionPolicy.cs` и `ValidateGlobalMotionRebaseParticipantAdmissionPolicy.cs`. Policy требует одновременно `IdentityReviewed`, `ExplicitPolicyReviewed`, `CatalogSpatial`, `RuntimeAdapterReady`, `RuntimeProofComplete` и `RollbackReady`; порядок отказов детерминирован. Добавлены отчёты `06S_PARTICIPANT_ADMISSION_POLICY_GATE.json` и `06S_PARTICIPANT_ADMISSION_POLICY_GATE.md`.

**Подтверждено:** Unity compile — `No compile errors`; menu validator выполнил `10 pure checks PASS / 0 FAIL`. Policy одинаково применима к `SHIP_ROOT` и `NETWORK_GAMEPLAY_ROOT`; admission не изменяет entry identity или evidence. Все текущие `96/96` NetworkObject catalog matches остаются вне admission, поскольку catalog имеет `spatial=false`; automatic manifest publication отсутствует.

**Проверки:** `git diff --check` до документационного обновления — `PASS`; Play Mode, сцены, prefabs, physics/NavMesh mutation, camera ownership mutation, NGO baseline mutation, runtime adapters, runtime proof, rollback proof и rebase не выполнялись.

**Граница:** Admission contract — **PASS** как pure policy и validator. Live participant admission и runtime rebase readiness — **NOT READY**. Camera/history, ShipDeckNav/passenger provenance, NGO tick/baseline ordering, physics ordering и native Unity rollback остаются **INCONCLUSIVE**.

**Следующий шаг:** Оставить policy dormant до появления concrete reviewed adapters, runtime evidence и rollback contracts; не публиковать live manifest и не подключать automatic discovery по одному catalog identity match.

---

## Итерация от 2026-09-11 (T-FO06R — catalog and NetworkObject policy cross-audit)

**Задача:** Сопоставить все live scene-owned NetworkObjects с reviewed `GlobalMotionPilotSceneCatalog.asset` и отделить catalog identity match от runtime participant admission.

**Результат:** Создан `AuditGlobalMotionRebaseCatalogNetworkPolicies.cs`, который в read-only Edit Mode проверяет marker/sourceId/catalog binding, ownership, treatment, spatial/pose policy и Rigidbody/ship-root boundary. Добавлен отчёт `06R_CATALOG_NETWORK_POLICY_AUDIT.json` и документация `06R_CATALOG_NETWORK_POLICY_AUDIT.md`.

**Подтверждено:** `96/96` NetworkObject candidates имеют catalog match, `0` missing entries, catalog содержит `150` entries по `2` scenes. Классификация: `19` BootstrapService, `55` SceneOwnedNetworkGameplay, `22` ShipOrRigidbodyRoot. Все `96` имеют `treatment=Unmanaged`, `spatial=false`, `poseKind=None`; автоматически admitted `0`.

**Проверки:** Unity compile — `No compile errors`; read-only menu audit выполнен; `records=96;matched=96;missing=0;admitted=0;blocked=96`. Сцены, catalog, префабы и runtime state не изменялись. Play Mode, spawn, physics/NavMesh mutation, NGO baseline mutation и rebase не выполнялись.

**Граница:** Catalog identity/ownership match — **PASS**, но runtime participant admission — **NOT READY**. Catalog ownership не доказывает NetworkObject authority/lifetime, camera/deck/runtime ordering или native rollback. `NETWORK_GAMEPLAY_ROOT` и ship entries остаются policy-review required.

**Следующий шаг:** Получить explicit policy decision для 55 world gameplay roots и 22 ship roots, либо оставить их вне live manifest до runtime evidence; не выводить spatial admission из одной catalog ownership записи.

---

## Итерация от 2026-09-11 (T-FO06Q — camera, ShipDeckNav and NGO boundary audit)

**Задача:** Закрыть source-level boundaries для camera ownership/history, runtime ShipDeckNav registration и NGO tick/physics/baseline ordering перед созданием adapters.

**Результат:** По исходникам зафиксированы `NetworkPlayer.SpawnCamera()` и `SpringArmCamera` history state, `ShipDeckNav` pending registration/re-registration/cooldown, `GlobalMotionReplicator` NetworkTickSystem subscription, существующие `Physics.SyncTransforms()` points и NetworkTransform/global baseline seams. Добавлен отчёт `06Q_CAMERA_NAV_NETWORK_BOUNDARY_AUDIT.md`.

**Подтверждено:** Camera runtime binding создаётся отдельным `ThirdPersonCamera_{OwnerClientId}` root и хранится в `NetworkPlayer._myCamera`; `ShipDeckNav` регистрируется через round-robin queue и кэширует nav origin/ship pose; global motion и physics имеют отдельные hooks; Bootstrap/spatial/ship NetworkObject ownership policies существуют в source contract.

**Проверки:** Read-only source investigation; runtime/scene/prefab state не изменялся. Play Mode, screenshots, runtime camera ownership, ShipDeckNav registration, physics ordering, NGO baseline ordering и rebase mutation не выполнялись.

**Граница:** Source hooks не доказывают exact runtime ordering, camera owner/history continuity, passenger provenance, NavMesh registration validity, Host server/client sequencing или native rollback. Все эти пункты остаются **INCONCLUSIVE**; runtime rebase readiness — **NOT READY**.

**Следующий шаг:** Подготовить только dormant explicit runtime probes/contracts для user-controlled Play Mode capture либо получить reviewed policy decision; автоматический Play Mode и runtime rebase не запускать.

---

## Итерация от 2026-09-11 (T-FO06P — reviewed participant identity mapping)

**Задача:** Перевести exact census records в deterministic candidate mapping для fixed participant IDs, определить boundary candidates и классифицировать NetworkObject candidates без automatic admission.

**Результат:** Создан `BuildGlobalMotionRebaseParticipantMapping.cs`, который читает только `06O_PARTICIPANT_IDENTITY_CENSUS.json`, проверяет canonical scene state, фиксированные counts и pairing `SHIP_DECK_NAV/01–20` с `SHIP_ROOT/03–22`. Добавлены `06P_PARTICIPANT_IDENTITY_MAPPING.json` и `06P_PARTICIPANT_IDENTITY_MAPPING.md`.

**Подтверждено:** Mapping сформировал `42` fixed candidates (`22` ship roots + `20` deck-nav), `CITY_STATIC` boundary candidate для `WorldRoot_0_0`, `WORLD_ANCHORS` для `Respawn_Default` и `CAMERA` для `BootstrapScene/MainCamera`. Все `96` NetworkObject candidates получили explicit policy classification с `admitted=false`; automatic `NETWORK_GAMEPLAY_ROOT` adoption не выполняется.

**Проверки:** Unity compile — `No compile errors`; read-only mapping menu выполнен в Edit Mode; отчет создан. Сцены, префабы и runtime state не изменялись. Play Mode, runtime rebase, transform/physics/NavMesh mutation, camera ownership mutation и NGO baseline mutation не выполнялись.

**Граница:** Deterministic ordinal mapping является candidate evidence, а не окончательным owner-reviewed gameplay order. Camera ownership/history, runtime `ShipDeckNav` registration, passenger provenance, NetworkObject authority/lifetime и live manifest digest остаются **INCONCLUSIVE**; runtime rebase readiness — **NOT READY**.

**Следующий шаг:** Получить owner-reviewed approval ordinal mapping и отдельно закрыть camera/runtime deck/network policy evidence; не создавать live manifest и не подключать `Apply/Rebuild/Validate/Publish` до закрытия этих gates.

---

## Итерация от 2026-09-11 (T-FO06O — read-only participant identity census)

**Задача:** Получить доказательные identity records для fixed participant scope в уже загруженных canonical scenes, не включая runtime discovery и не изменяя Unity state.

**Результат:** Создан `AuditGlobalMotionRebaseParticipantIdentities.cs`, который собирает `GlobalObjectId`, loaded hierarchy path, root identity, component types и диагностические candidate roles для `BootstrapScene` и `WorldScene_0_0`. Отчёт записывается в `docs/world/floatingorigin/06O_PARTICIPANT_IDENTITY_CENSUS.json`; добавлен рабочий документ `06O_PARTICIPANT_IDENTITY_CENSUS.md`.

**Подтверждено:** Canonical scenes loaded `2/2`, `BootstrapScene` — `56` roots и `isDirty=false`, `WorldScene_0_0` — `58` roots и `isDirty=false`; найдено `22` ship-root candidates, `20` `ShipDeckNav`, `1` camera candidate и `96` `NetworkObject` candidates. `WorldRoot_0_0` и `Respawn_Default` зафиксированы как root-level marker candidates.

**Проверки:** Unity compile — `No compile errors`; read-only audit выполнен в Edit Mode; сцены не сохранялись и не изменялись. Play Mode, runtime rebase, transform/physics/NavMesh mutation, camera ownership mutation, NGO baseline mutation и prefab changes не выполнялись.

**Граница:** Census является evidence report, а не serialized live manifest. Candidate discovery не даёт права на automatic adoption и не доказывает camera ownership, runtime `ShipDeckNav` registration, NetworkObject lifetime/authority или participant policy. Reviewed mapping, explicit city/anchor/network boundaries и runtime ordering остаются **INCONCLUSIVE**; runtime rebase readiness — **NOT READY**.

**Следующий шаг:** Выполнить reviewed mapping exact census records к `SHIP_ROOT/01–22` и `SHIP_DECK_NAV/01–20`, определить explicit `CITY_STATIC`/`WORLD_ANCHORS` boundaries и классифицировать scene-owned NetworkObject candidates без подключения runtime rebase.

---

## Итерация от 2026-09-11 (T-FO06N — compile-verified coordinator/preflight/snapshot skeleton)

**Задача:** Реализовать только первый fail-closed coordinator slice после design-only transaction contract, не подключая Unity objects и не выполняя runtime shift.

**Результат:** Создан `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionRebaseCoordinator.cs`. Coordinator остаётся plain C# class и реализует request validation, sealed closed-world participant set, freeze gate, participant preflight, immutable snapshot capture, reverse-order rollback и различение `Aborted/Faulted`. Фаза останавливается на `Captured`; `Apply/Rebuild/Validate/Publish` и публикация нового frame отсутствуют.

**Проверки:** Первоначальная Unity compile-проверка обнаружила `CS0165` для `restoreError` в rollback path. Ошибка исправлена явной инициализацией локальной диагностической строки; повторная проверка — `No compile errors`. `git diff --check` — без вывода/ошибок. Play Mode, сцены, префабы, catalog/profile, physics, NavMesh, camera и screenshots не выполнялись.

**Граница:** Изменены только coordinator script, рабочий документ `06N_REBASE_TRANSACTION_CONTRACT.md` и этот журнал. Concrete participant adapters, manifest digest source, camera ownership, NGO tick/physics ordering, runtime ShipDeckNav proof и доказательство Unity-state rollback остаются **INCONCLUSIVE**; runtime rebase readiness — **NOT READY**.

**Следующий шаг:** Отдельно получить доказательства и реализовать concrete adapters/manifest policy только после закрытия camera, physics, NavMesh, network baseline и dynamic participant gates.

---

## Итерация от 2026-09-11 (T-FO06N — design-only participant set и atomic rebase transaction contract)

**Задача:** Продолжить интеграционный план после успешного static pilot startup/player gate и формализовать закрытый participant set будущего rebase transaction.

**Результат:** Создан `docs/world/floatingorigin/06N_REBASE_TRANSACTION_CONTRACT.md`. Зафиксированы `CITY_STATIC`, `WORLD_ANCHORS`, 22 отдельных `SHIP_ROOT`, 20 `SHIP_DECK_NAV`, `PLAYER_FRAME`, camera participant и explicit per-root policy для scene-owned NetworkObject/NPC/crew. Запрещены implicit unknown participants, общий `SetParent`, player-only shift, `FloatingOriginMP` и восстановление `GroundPlane_0_0`.

**Контракт:** Описаны фазы `REQUEST → FREEZE → PREFLIGHT → CAPTURE → APPLY → REBUILD → VALIDATE → PUBLISH → RELEASE`, immutable transaction/frame identity, per-participant rollback snapshots, fail-closed abort и fault state при недоказанном rollback.

**Проверки и ограничения:** Этап design-only; C# runtime, сцены, префабы и settings не изменялись, Play Mode и screenshots не выполнялись. Camera owner/history, NGO tick/physics ordering, runtime ShipDeckNav registration, streamed content и moving-platform passenger state остаются **INCONCLUSIVE** и блокируют прямой runtime shift.

**Следующий шаг:** Отдельная implementation slice coordinator/preflight/snapshot skeleton с fail-closed gates; не включать `FloatingOriginMP` и не выполнять общий transform shift.

---

## Итерация от 2026-09-11 (T-FO06L.2.x follow-up 13 — успешный runtime gate после стабилизации Scene handle)

**Задача:** Закрыть пользовательский Start Host gate после отказа `loaded_scene_not_in_saved_catalog_scope` с `WorldScene_0_0;loaded=False`.

**Результат:** Пользовательский Console Log от `2026-09-11 07:36:57` подтвердил успешную стабилизацию pilot scene set и native preparation: `ready=True;recorded=150;pending=0;unspawned=0;retired=0;nodes=150;blocker=<none>`. Хост запущен, `PeerConnected` получил `worldRunning=True;scenePrepared=True;sceneReady=True`, создан и размещён `NetworkPlayer_GlobalPilot(Clone)`, а локальный игрок получил `origin=(0,0,0);local=(39992,1,40000)`.

**Подтверждено:** `StartHost`, player spawn, `CompletePlacement ready=True;baseline=True`, `SpawnAsPlayerObject`, скрытие startup menus и повторная native readiness после runtime-инициализации. Обнаружено 20 `NpcShipController`; повторной загрузки `WorldScene_0_0` или отказа по scene handle в предоставленном логе нет. Отсутствие duplicate/legacy takeover подтверждено только по отсутствию наблюдаемого отказа; отдельного handle-count instrumentation нет.

**Проверки:** Unity compile — `No compile errors`; `git diff --check` — `PASS`; пользовательский runtime startup/player gate — **PASS по Console Log**. Floating-origin rebase, grounding, movement, camera, physics, multiplayer client, jitter и screenshots остаются вне этого gate.

**Граница:** Изменены только `GlobalMotionPilotRuntime.cs`, рабочая документация и этот журнал. Catalog/profile/scenes/prefabs, `GroundPlane_0_0`, native fail-closed validation и legacy-owner contract не ослаблялись. Unrelated changes в TMP fallback, `Packages/packages-lock.json` и `ProjectSettings/EditorSettings.asset` не включать.

**Следующий шаг:** Перейти к следующему read-only boundary/rebase этапу; не считать успешный static pilot startup реализацией floating-origin rebase.

---

## Iteration 2026-09-11 (T-FO06L.2.x follow-up 12 - exclude DDOL from authored scene scope)

**Task:** Fix the user-reported Start Host refusal `scene_preparation:loaded_scene_not_in_saved_catalog_scope` after legacy-owner retirement and cataloged DDOL audit.

**Diagnosis:** `GlobalSceneNativeExecutor.BuildPreparation()` treated every `SceneManager.GetSceneAt(...)` result as an authored scene. Persistent Bootstrap roots are already in the special `DontDestroyOnLoad` scene and are audited separately; that scene must not expand the closed authored scope of `BootstrapScene + WorldScene_0_0`.

**Change:** DDOL is skipped by authored scene enumeration in `BuildPreparation()` and `InitialPreparedSceneSetIsIntact()`. DDOL markers remain under the separate ownership/identity/network census. Unknown authored scenes remain fail-closed and the diagnostic now includes `name/path/handle/isLoaded`.

**Checks:** Unity compile: `No compile errors`. User Play Mode, native preparation, `catalog=150;markers=150;bound=150`, Host/player spawn and screenshots remain **UNVERIFIED**.

**Boundary:** Catalog/profile/digest, scene assets, `GroundPlane_0_0`, ownership rules and legacy loader contract were not changed.

**Next:** User-controlled Play Mode from `Assets/_Project/Scenes/BootstrapScene.unity` -> `Start Host`; verify the 150/150/150 binding, player spawn and no duplicate/legacy scene takeover.

---

# Журнал итераций

## Итерация от 2026-09-10 (T-FO06L.2.x follow-up 11 — удержание world scene перед native preparation)

**Задача:** Исправить повторный ручной Start Host отказ `Pilot world scene is not loaded` после того, как `WorldScene_0_0` уже начал выполнять `Awake/OnEnable`.

**Диагностика:** Проверка владельцев показала, что `ClientSceneLoader` ретировался, но `WorldSceneManager` оставался активным legacy-координатором и продолжал владеть preload path. Кроме того, pilot после `LoadSceneAsync` повторно разрешал сцену только через `GetSceneByPath`, не сохраняя exact loaded-scene handle до `GlobalMotionPilotSpawnSource` и native boundary. `ServerSceneManager` имеет unload RPC только после NGO startup и первичным blocker не является.

**Результат:** Добавлен явный `WorldSceneManager.TryRetireForGlobalPilot()` с отпиской от legacy events, остановкой корутин и блокировкой Update/preload. Pilot ретирует оба legacy scene owner до additive load. `GlobalMotionPilotRuntime` теперь сохраняет exact loaded `Scene` handle через enumeration `SceneManager.GetSceneAt`, повторно проверяет его присутствие/loaded state и передаёт тот же handle в `GlobalMotionPilotSpawnSource`. Добавлен guard против параллельных pilot host requests.

**Проверки:** Unity Editor сообщает `hasCompilationErrors=false` после изменений. Play Mode, Host/player spawn, screenshots и новый ручной startup gate не выполнялись автоматически; runtime результат остаётся **UNVERIFIED**.

**Граница:** `WorldScene_0_0`, `BootstrapScene`, catalog/profile/digest, `GroundPlane_0_0`, NGO registry и rebase transaction не изменялись. Предупреждения NavMesh/ShipCargoVisual и вторичные NGO shutdown `NullReferenceException` не исправлялись как несвязанные с первичным gate.

**Следующий шаг:** Пользовательский новый Play Mode из canonical `Assets/_Project/Scenes/BootstrapScene.unity` → `Start Host`. Ожидается лог retirement legacy scene owners, отсутствие `Pilot world scene is not loaded`, затем проверка `catalog=150;markers=150;bound=150`, `StartHost`, player spawn и отсутствия duplicate/legacy scene takeover.

**Документация:** `docs/world/floatingorigin/06L_GLOBAL_STATIC_WORLD_PILOT.md`, новый раздел follow-up 11.

---

## Итерация от 2026-09-10 (T-FO06M — exact read-only city/ship/camera boundary census)

**Задача:** Закрыть доступный Edit Mode census по city render/collider bounds, `Respawn_Default`, всем 22 ship/Rigidbody roots, `ShipDeckNav` и camera prefab chain перед design-only rebase transaction.

**Результат:** Для additive-loaded `WorldScene_0_0` подтверждены `10236` descendant GameObjects под 58 roots, `6345` renderers и `1004` colliders под `WorldRoot_0_0`. Renderer AABB: center `(39995.240,2713.469,36717.140)`, size `(78866.400,5734.984,70395.140)`; collider AABB: center `(40894.710,2392.994,36170.610)`, size `(73852.910,2216.482,69762.030)`. `Respawn_Default` находится отдельно в `(39992,0,40000)` и не имеет собственного collider.

**Ship boundary:** Найдены ровно `22` ship-like `Rigidbody + NetworkObject` roots. Все имеют `mass=1000` и `Interpolate`; текущий Edit Mode snapshot показывает `Discrete`. Двадцать roots имеют `ShipDeckNav`, два light/reference roots — нет. `ShipDeckNav` использует baked data, `_registerUnderShip=true`, separation `5000m`, re-registration threshold `2500m` и cooldown `30s`.

**Camera/lifecycle:** Loaded Bootstrap `MainCamera` не содержит `SpringArmCamera`; pilot prefab ссылается на `ThirdPersonCamera.prefab`, где `SpringArmCamera` получает target runtime. Legacy `MainCamera.prefab/FloatingOriginMP` остаётся отдельным asset-level компонентом. Intended execution orders подтверждены кодом, но runtime NGO tick/physics/interpolation order и moving-platform state остаются **UNVERIFIED**.

**Граница:** Read-only Edit Mode census; новая документация `docs/world/floatingorigin/06M_REBASE_BOUNDARY_CENSUS.md` и дополнение `06L_GLOBAL_STATIC_WORLD_PILOT.md`. Сцены, префабы, catalog/profile и runtime code не изменялись; Play Mode, screenshots и origin shift не выполнялись. TMP fallback и `ProjectSettings/EditorSettings.asset` исключаются.

**Следующий шаг:** Design-only participant set и atomic transaction contract. Не включать `FloatingOriginMP`, не делать player-only shift и не использовать общий `SetParent` для city root, scene-owned `NetworkObject` или ship/Rigidbody roots.

---

## Итерация от 2026-09-10 (T-FO06 — ship prefab bounds census)

**Задача:** Получить asset-level размеры ship prefabs для оценки rebase transaction без запуска Play Mode и без предположения о runtime instance layout.

**Результат:** В `Assets/_Project/Prefabs/Ships` найдено 23 prefab assets. Для 20 именованных NPC ships зафиксированы агрегированные prefab AABB sizes: диапазон X `7.20–133.00`, Y около `2.55`, Z `18.00–272.95`. Отдельно отмечены `DONT-DELETE-NPC REFERENCE SHIP`, `Ship_Light_root (копия...)` и `Ship_Light_root_fbx_test` как reference/test assets.

**Ограничение:** Эти размеры не дают pivot offsets, instance world positions, Rigidbody center-of-mass, collider geometry или ShipDeckNav bounds. Полный runtime ship instance census остаётся **INCONCLUSIVE**; scene-owned и dynamic ship roots нельзя классифицировать только по prefab AABB.

**Граница:** Read-only asset query only; сцены, префабы, catalog/profile и runtime code не изменялись. Play Mode автоматически не запускался. TMP fallback и `ProjectSettings/EditorSettings.asset` исключаются.

**Следующий шаг:** Использовать полученный масштабный диапазон как input для instance-level ownership/bounds inspection, затем проектировать rebase transaction только для явно классифицированных groups.

---

## Итерация от 2026-09-10 (T-FO06 — exact coordinate/rebase census refinement)

**Задача:** Уточнить числовые coordinate/frame facts и существующие origin-shift contracts перед проектированием rebase transaction.

**Подтверждено:** `WorldRoot_0_0=(0,0,0)`, `Respawn_Default=(39992,0,40000)`, delta `(39992,0,40000)`, расстояние около `56571` units; `WorldRoot_0_0` имеет 8 прямых дочерних структур, но aggregate city AABB не получен. `Respawn_Default` не имеет render/collider bounds.

**Кодовые boundaries:** `NetworkPlayer_GlobalPilot` использует `GlobalMotionReplicator + GlobalMotionPoseAdapter`; legacy `NetworkPlayer` использует `NetworkTransform`. `GlobalMotionPoseAdapter` регистрируется в `GlobalMotionWorld`, где actor/frame lifetime привязан к NGO run и PhysicsScene. `MainCamera.prefab` содержит `FloatingOriginMP`; его `threshold=150000`, `shiftRounding=10000`, root-name heuristic и `ApplyWorldShift()`/`OnWorldShifted` не являются готовой closed-world rebase transaction.

**INCONCLUSIVE:** полный city AABB/collider bounds, полный список runtime ship roots/deck/navmesh/colliders, camera-follow owner и момент синхронизации rebase с NGO tick/physics/baseline. Поэтому код rebase не изменялся и Play Mode автоматически не запускался.

**Граница:** Read-only scripts/prefab metadata и docs only; сцены, префабы, catalog/profile и runtime code не изменялись. TMP fallback и `ProjectSettings/EditorSettings.asset` исключаются.

**Следующий шаг:** Получить asset-level bounds/ownership census для city meshes/colliders, ship prefabs и camera follow chain; затем отдельно спроектировать transaction.

---

## Итерация от 2026-09-10 (T-FO06 — read-only rebase boundary census)

**Задача:** Зафиксировать фактические границы следующего floating-origin этапа после успешного native startup/player gate, не переходя к общему transform shift.

**Read-only результат:** `WorldRoot_0_0` является hierarchy anchor static city render/collider content; `Respawn_Default` остаётся отдельным root-level marker около `(39992,0,40000)` и не вложен в `WorldRoot_0_0`. Pilot prefab `NetworkPlayer_GlobalPilot` использует `GlobalMotionPoseAdapter` + `GlobalMotionReplicator`, а legacy `NetworkPlayer` использует `NetworkTransform`. `MainCamera` находится в Bootstrap hierarchy; ship roots имеют отдельные Rigidbody/NetworkObject boundaries, а `ShipDeckNav` относится к соответствующей deck structure.

**Архитектурное следствие:** Общий `SetParent` для city root, ship/Rigidbody roots и scene-placed NetworkObject не принимается. В будущей transaction должны быть разделены city render/collider group, anchors, pilot/frame state, camera follow state, каждый ship root с deck/navmesh и scene-owned gameplay roots.

**Неопределённость:** Точные city AABB/collider bounds относительно `Respawn_Default`, полный ship/deck AABB census, camera-follow ownership, authored-vs-dynamic ship lifecycle и sync-момент с NGO/physics/baseline не установлены. Эти данные помечены **INCONCLUSIVE**; код rebase не изменялся, Play Mode автоматически не запускался.

**Проверки и границы:** Read-only исследование завершено без изменения сцен, префабов, catalog/profile или runtime code. Startup gate commit `28a412f5` остаётся предыдущим этапом. TMP fallback и `ProjectSettings/EditorSettings.asset` не относятся к этапу.

**Следующий шаг:** Выполнить отдельный точный read-only AABB/ownership census для city colliders, `Respawn_Default`, camera follow и всех `ShipOrRigidbodyRoot`; только после него проектировать rebase transaction.

---

## Итерация от 2026-09-10 (T-FO06L.2.x follow-up 10 — успешный native startup/player gate)

**Задача:** Закрыть ручной startup gate после исправления readiness для catalog-bound `Unmanaged` sources и подтвердить прохождение Host/player path.

**Результат пользователя:** Exported Unity Console Log от `2026-09-10 20:05:41` подтвердил `ready=True;recorded=150;pending=0;unspawned=0;retired=0;nodes=150;blocker=<none>`, запуск Host на порту `7777`, `PeerConnected(0)`, подготовленный spawn plan, вход в `SpawnPlayer`, `OnActorPostSpawn`, `CompletePlacement ready=True;baseline=True` и вызов `SpawnAsPlayerObject` для `NetworkPlayer_GlobalPilot(Clone)`. После этого зафиксировано `Local pilot player ready; startup menus hidden=2; origin=(0,0,0); local=(39992,1,40000)`.

**Quest handoff:** Ранний callback snapshot пришёл до появления PlayerObject, но bounded retry дождался игрока; затем отправлен snapshot с `1 quest`. Это подтверждает исправленный порядок initial snapshot без возврата ручного spawn.

**Границы:** В логе не обнаружены `replica_factory`, `Player prefab is null`, повторная загрузка `WorldScene_0_0` или соседних сцен. Формального loaded-scene handle counter нет, поэтому duplicate/legacy suppression отмечается как отсутствие наблюдаемого отказа, а не как отдельный instrumentation PASS. Последующий disconnect после EscMenu не классифицируется как startup failure по предоставленной последовательности.

**Незакрыто:** `origin=(0,0,0)` и local player около `(39992,1,40000)` означают, что floating-origin rebase не реализован. Grounding, движение, камера, physics, multiplayer client и jitter не проверялись; screenshots не предоставлены. В логе также остаются независимые warnings по ShipDeckNav/NavMesh, PlayerTarget HP, missing script, NpcSocialBrain Animator parameters, ShipCargoVisual, resource nodes и раннему registry order.

**Изменения этапа:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalSceneNativeExecutor.cs`, `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionPlayerBootstrap.cs`, `Assets/_Project/Scripts/Core/NetworkManagerController.cs`, `docs/world/floatingorigin/06L_GLOBAL_STATIC_WORLD_PILOT.md`, этот журнал. Catalog/profile/scenes/prefabs не изменялись; `GroundPlane_0_0` не восстанавливался. TMP fallback и `ProjectSettings/EditorSettings.asset` исключаются.

**Проверки:** Пользовательский runtime startup/player gate — **PASS по Console Log**; Unity compile — **No compile errors** до gate; `GlobalSceneNativeExecutor` diff-check исправлен до commit. Нормальный gameplay/rebase этап не закрыт.

**Следующий шаг:** Read-only classification actual city render/collider content, `Respawn_Default`, player/camera roots и ship/Rigidbody boundaries перед проектированием согласованной rebase transaction. Play Mode автоматически не запускать.

---

## Итерация от 2026-09-10 (T-FO06L.2.x follow-up 9 — server-side player factory и deferred quest snapshot)

**Задача:** Исправить ранний runtime shutdown после follow-up 8, когда `CreatePlayerObject = true` направил host/server в запрещённый client-side custom prefab handler `GlobalMotionPlayerBootstrap.CreateReplica()`.

**Диагностика:** `StartHost()` завершался на `replica_factory:InvalidOperationException` (`No prepared local frame for explicit spawn seed`) и `Player prefab is null`; это происходило до создания PlayerObject и было архитектурным конфликтом между NGO approval auto-spawn и server-side `GlobalMotionPlayerBootstrap.SpawnPlayer()`.

**Изменение:** В `GlobalMotionNetworkStartup.Approve()` восстановлено `response.CreatePlayerObject = false`; ручной spawn в `NetworkPlayerSpawner` не возвращён. В `QuestServer.OnClientConnectedForSnapshot()` initial quest snapshot получил bounded retry — 30 попыток по 0.1 секунды до фактического появления `ConnectedClients[clientId].PlayerObject`. Остальные snapshot paths, каталог, профиль, сцены и prefab assets не изменялись.

**Проверки:** Unity compile — **No compile errors**; `git diff --check` — **PASS**. Play Mode и screenshots не выполнялись; пользовательский Host gate остаётся следующим шагом. Посторонние изменения `Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF - Fallback.asset` и `ProjectSettings/EditorSettings.asset` исключаются.

**Изменённые файлы:** `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionNetworkStartup.cs`, `Assets/_Project/Quests/Network/QuestServer.cs`, `docs/world/floatingorigin/06L_GLOBAL_STATIC_WORLD_PILOT.md`, этот журнал.

---

## Итерация от 2026-09-10 (T-FO06L.2.x follow-up 8 — восстановить NGO PlayerPrefab auto-spawn)

**Задача:** Продолжить startup gate после batch ownership correction, когда Host стартовал, но `QuestServer` получил `no NetworkPlayer for client 0`, а local player/menu handoff не был подтверждён.

**Диагностика:** Read-only inspection показал, что `GlobalMotionNetworkStartup.TryApplyProfilePlayerPrefab()` корректно устанавливает единственный spatial prefab `NetworkPlayer_GlobalPilot.prefab`, но `GlobalMotionNetworkStartup.Approve()` выставлял `response.CreatePlayerObject = false`. Это запрещало NGO создать `ConnectedClients[0].PlayerObject` через `NetworkConfig.PlayerPrefab`. `NetworkPlayerSpawner` остаётся диагностическим и ручной `SpawnAsPlayerObject` не является допустимым recovery path.

**Изменение:** В `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionNetworkStartup.cs` установлено `response.CreatePlayerObject = true`; approval validation, scene admission, catalog/ownership checks и профильный PlayerPrefab path не изменялись.

**Проверки:** Unity compile — **No compile errors**. Catalog/profile/scenes/prefabs не изменялись. Play Mode и screenshots не выполнялись; следующий runtime gate выполняет пользователь.

**Следующий gate:** Новый Play Mode из canonical `Assets/_Project/Scenes/BootstrapScene.unity` → `Start Host`. Проверить NGO auto-spawn, `ConnectedClients[0].PlayerObject`, local pilot readiness, скрытие startup menus и отсутствие disconnect. Если `QuestServer` снова получит `no NetworkPlayer`, диагностировать callback order по свежему логу; ручной spawn не возвращать.

---

## Итерация от 2026-09-10 (T-FO06L.2.x follow-up 7 — batch correction Bootstrap services)

**Задача:** Исправить весь оставшийся класс authored Bootstrap network services одним ownership-анализом после отказа `scene_preparation:persistent_bootstrap_service_runtime_location_mismatch:[GatheringServer]`, не смешивая authored scene location с runtime DDOL audit.

**Read-only evidence:** В catalog было `150` entries с distribution `AuthoredSceneContent=38`, `BootstrapService=9`, `PersistentBootstrapService=26`, `SceneOwnedNetworkGameplay=55`, `ShipOrRigidbodyRoot=22`. Десять remaining persistent entries с observed `NetworkObject` были сопоставлены с authored roots `[ShipCargoServer]`, `[CombatServer]`, `[SkillsServer]`, `[DockingServer]`, `[ExchangeServer]`, `[NpcShipServer]`, `[StatsServer]`, `[GatheringServer]`, `[CraftingServer]` и `[EquipmentServer]`. `[QuestServer]` уже имел `BootstrapService` после follow-up 6.

**Решение:** Для этих десяти entries ownership изменён с `PersistentBootstrapService` на `BootstrapService`; `treatment: Unmanaged` сохранён. Scene placement, authored active state, NGO lifecycle, DDOL restoration, `SceneOwnedNetworkGameplay`, `ShipOrRigidbodyRoot`, `GroundPlane_0_0`, fail-closed native admission и legacy loader не изменялись.

**Результат:** Compiled catalog остаётся `entries=150`; distribution после batch correction — `AuthoredSceneContent=38`, `BootstrapService=19`, `PersistentBootstrapService=16`, `SceneOwnedNetworkGameplay=55`, `ShipOrRigidbodyRoot=22`. Digest catalog/profile — `f6c2a4668b1fa3432432b5ab69bf7ae7500fd98293a6106446964958a0584954`.

**Ограничение:** Переданный ранее итог `BootstrapService=20`, `PersistentBootstrapService=15` не выводится из текущего saved catalog без дополнительного source. Оставшиеся persistent entries не имеют observed `NetworkObject`, поэтому их перевод в `BootstrapService` нарушит compiler invariant; одиннадцатый root без нового доказательства не менялся.

**Проверки:** `ValidateGlobalSceneCatalog.Run()` — **58 passed / 0 failed**; `ValidateGlobalSceneExecution.Run()` — **36 passed / 0 failed**; profile digest match — `True`; Unity compile — **No compile errors**. Play Mode и screenshots не выполнялись.

**Следующий gate:** Пользовательский startup gate из `Assets/_Project/Scenes/BootstrapScene.unity` → `Start Host`. Зафиксировать `catalog=150;markers=150;bound=150`, `StartHost()`, local player spawn, duplicate `WorldScene_0_0` и legacy loader takeover. Нормальный gameplay playtest не начинать до этого результата.

---

## Итерация от 2026-09-10 (T-FO06L.2.x follow-up 6 — исправление ownership QuestServer)

**Задача:** Продолжить startup gate после фактического отказа `persistent_bootstrap_service_runtime_location_mismatch:[QuestServer]`.
**Диагностика:** Свежий пользовательский лог от 2026-09-10 18:55:14 показал `markers=16;catalogedMarkers=16;persistentBootstrapRoots=16;restored=0`; legacy loader был retired, но native preparation остановилась на `[QuestServer]`. Read-only inspection подтвердил authored root-level `NetworkObject` в canonical `Assets/_Project/Scenes/BootstrapScene.unity`, `m_Father: {fileID: 0}`, `m_IsActive: 1` и baked marker `336a190646b19bc46b22dd4e78f99800:2129841567:0`.
**Решение:** Это Bootstrap network service, а не подтверждённый persistent DDOL root. Entry сохранён как `Unmanaged`, ownership изменён с `PersistentBootstrapService` на `BootstrapService`. Объект не активировался и не перемещался; DDOL restoration и ослабление fail-closed native gate не добавлялись.
**Изменения:** `Assets/_Project/Prefabs/FloatingOrigin/GlobalMotionPilotSceneCatalog.asset`, `Assets/_Project/Prefabs/FloatingOrigin/GlobalMotionPilotProfile.asset` (digest обновлён до `75d2e9d4b6e158e0cc523a446201e1bae891521d5636bc99b904ed6e0d2aecf2`), `docs/world/floatingorigin/06L_GLOBAL_STATIC_WORLD_PILOT.md`, этот журнал.
**Проверки:** Compiled catalog `entries=150`; profile digest match — `True`; `ValidateGlobalSceneCatalog.Run()` — **58 passed / 0 failed**; `ValidateGlobalSceneExecution.Run()` — **36 passed / 0 failed**; Unity compile — `No compile errors`. Play Mode не запускался.
**Следующий gate:** Новый пользовательский startup gate из `Assets/_Project/Scenes/BootstrapScene.unity` → `Start Host`. Нормальный gameplay playtest по-прежнему не разрешён: native preparation, `catalog=150;markers=150;bound=150`, `StartHost()`, local player spawn, duplicate `WorldScene_0_0` и legacy loader takeover ещё не подтверждены.
**Граница:** Не активировать и не перемещать `[QuestServer]` только ради прохождения gate; `GroundPlane_0_0` не восстанавливать; исключить `Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF - Fallback.asset` и `ProjectSettings/EditorSettings.asset`.

---

## Итерация от 2026-09-10 (T-FO06L.2.x follow-up 5 — исправление ownership ServerWeatherController)

**Задача:** Продолжить startup gate после фактического отказа `persistent_bootstrap_service_runtime_location_mismatch:ServerWeatherController`.
**Диагностика:** Пользовательский лог, экспортированный 2026-09-10 в 18:47:03, показал `markers=16;catalogedMarkers=16;persistentBootstrapRoots=16;restored=0`, после чего native preflight отклонил `ServerWeatherController`. Read-only Bootstrap audit подтвердил root-level объект `ServerWeatherController` в canonical `Assets/_Project/Scenes/BootstrapScene.unity`, без parent, active и с baked marker `336a190646b19bc46b22dd4e78f99800:2074923228:0`; на объекте присутствуют `NetworkObject`, `ServerWeatherController` и `GlobalSceneSourceMarker`.
**Решение:** Это authored Bootstrap `NetworkObject`, а не подтверждённый DDOL root. Entry оставлен `Unmanaged`, ownership изменён с `PersistentBootstrapService` на `BootstrapService`. Объект не активировался дополнительно, DDOL restoration и ослабление native gate не добавлялись.
**Изменения:** `GlobalMotionPilotSceneCatalog.asset`, `GlobalMotionPilotProfile.asset` (digest обновлён до `d3f6617d0626a442b2134b3052942fdc19bfe31633ba9c22fd07dc302539a3e6`), этот журнал и `docs/world/floatingorigin/06L_GLOBAL_STATIC_WORLD_PILOT.md`.
**Статическая проверка:** Ownership distribution — `AuthoredSceneContent=38`, `BootstrapService=8`, `PersistentBootstrapService=27`, `SceneOwnedNetworkGameplay=55`, `ShipOrRigidbodyRoot=22`; catalog `150`; profile digest match — `True`; `ValidateGlobalSceneCatalog.Run()` — `58 passed / 0 failed`; `ValidateGlobalSceneExecution.Run()` — `36 passed / 0 failed`; Unity compile — `No compile errors`.
**Следующий gate:** Пользовательский новый Play Mode из `Assets/_Project/Scenes/BootstrapScene.unity` → `Start Host`. Нормальный gameplay playtest по-прежнему не разрешён: runtime native preparation, `catalog=150;markers=150;bound=150`, `StartHost()`, local player spawn, duplicate `WorldScene_0_0` и legacy loader takeover ещё не подтверждены.
**Граница:** Не активировать `ServerWeatherController` только ради прохождения gate; `GroundPlane_0_0` не восстанавливать; исключить `Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF - Fallback.asset` и `ProjectSettings/EditorSettings.asset`.

---

## Итерация от 2026-09-10 (T-FO06L.2.x follow-up 4 — исправление ownership CloudManager)

**Задача:** Продолжить startup gate после фактического отказа `persistent_bootstrap_service_runtime_location_mismatch:CloudManager`.
**Диагностика:** Пользовательский лог от 2026-09-10 18:43:14 показал `Cataloged DDOL audit: markers=16;catalogedMarkers=16;persistentBootstrapRoots=16;restored=0`, после чего native preflight отклонил `CloudManager`. Live Edit Mode audit подтвердил: `CloudManager` — inactive root `BootstrapScene`, без parent, с `CloudManager`, `VeilRaymarchMeshController`, `NetworkObject` и baked marker `336a190646b19bc46b22dd4e78f99800:909089444:0`.
**Решение:** В текущем сохранённом runtime состоянии `CloudManager` не достигает `Awake()`, потому что GameObject неактивен; его `DontDestroyOnLoad(gameObject)` не выполняется. Entry оставлен `Unmanaged`, ownership изменён с `PersistentBootstrapService` на `BootstrapService`, чтобы authored root оставался в canonical `BootstrapScene`. Это не добавляет DDOL restoration и не расширяет принятие обычного authored content или scene gameplay.
**Изменения:** `GlobalMotionPilotSceneCatalog.asset`, `GlobalMotionPilotProfile.asset` (digest обновлён до `4b028fe6a302e32510648f3716d86ec857bda85fb1fc77f6c6631f3aa3affce5`), этот журнал и `docs/world/floatingorigin/06L_GLOBAL_STATIC_WORLD_PILOT.md`.
**Проверки:** Unity compile — `No compile errors`; `ValidateGlobalSceneCatalog.Run()` — `58 passed / 0 failed`; `ValidateGlobalSceneExecution.Run()` — `36 passed / 0 failed`; Play Mode после изменения не выполнялся.
**Следующий gate:** Новый пользовательский Play Mode из `Assets/_Project/Scenes/BootstrapScene.unity` → `Start Host`. Ожидается прохождение CloudManager ownership check и следующий полный native startup результат. Это всё ещё startup gate, не нормальный gameplay playtest.
**Граница:** Не активировать CloudManager только ради прохождения gate; `GroundPlane_0_0` не восстанавливать; исключить `Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF - Fallback.asset` и `ProjectSettings/EditorSettings.asset`.

---

## Итерация от 2026-09-10 (T-FO06L.2.x follow-up 3 — исправление ownership PlayerSpawner)

**Задача:** Продолжить startup gate после фактического отказа `persistent_bootstrap_service_runtime_location_mismatch:PlayerSpawner`.
**Диагностика:** Свежий пользовательский лог от 2026-09-10 18:37:56 показал `Cataloged DDOL audit: markers=16;catalogedMarkers=16;persistentBootstrapRoots=16;restored=0`, после чего native preflight отклонил `PlayerSpawner`. Live Bootstrap audit подтвердил: `PlayerSpawner` — root `BootstrapScene`, `activeSelf=false`, с `NetworkObject`, `NetworkPlayer`, `NetworkPlayerSpawner` и baked marker `336a190646b19bc46b22dd4e78f99800:100000:1757335980`; ни один компонент не перемещает этот объект в DDOL.
**Решение:** Это не persistent Bootstrap service и не разрешение на DDOL restoration. Entry сохранён как `Unmanaged`, но ownership изменён с `PersistentBootstrapService` на `BootstrapService`, чтобы authored root оставался в canonical `BootstrapScene` и проходил ownership policy как Bootstrap NetworkObject. Обычный authored content, `SceneOwnedNetworkGameplay`, `ShipOrRigidbodyRoot`, unknown roots и mixed-root parenting по-прежнему не принимаются.
**Изменения:** `GlobalMotionPilotSceneCatalog.asset`, `GlobalMotionPilotProfile.asset` (digest обновлён до `dc5616f54e110d5e62063fd3273a4fd6fb3f5b1d6bd5801052fa6c1da3ab1b43`), этот журнал и `docs/world/floatingorigin/06L_GLOBAL_STATIC_WORLD_PILOT.md`.
**Проверки:** Unity compile — `No compile errors`; `ValidateGlobalSceneCatalog.Run()` — `58 passed / 0 failed`; `ValidateGlobalSceneExecution.Run()` — `36 passed / 0 failed`; Play Mode после изменения не выполнялся.
**Следующий gate:** Новый пользовательский Play Mode из `Assets/_Project/Scenes/BootstrapScene.unity` → `Start Host`. Ожидается отсутствие mismatch для `PlayerSpawner`, затем проверка native preparation, `StartHost()`, local player spawn и отсутствия duplicate/legacy scene takeover. Это всё ещё startup gate, не нормальный gameplay playtest.
**Граница:** Не запускать Play Mode автоматически; `GroundPlane_0_0` не восстанавливать; исключить `Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF - Fallback.asset` и `ProjectSettings/EditorSettings.asset`.

---

## Итерация от 2026-09-10 (T-FO06L.2.x follow-up 2 — complete known DDOL root classification)

**Задача:** Продолжить startup gate после нового отказа `cataloged_source_in_ddol;restoration_forbidden` на `[ShipHudPanel]` и убрать повторное прохождение одного и того же DDOL класса по одному root за раз.
**Диагностика:** Пользовательский лог от 2026-09-10 18:33:33 показал `sourceId=336a190646b19bc46b22dd4e78f99800:258728291:0`, `[ShipHudPanel]`, `ownership=AuthoredSceneContent`. В том же экспортированном runtime логе предыдущий DDOL audit уже перечислял девять оставшихся persistent Bootstrap roots: `ShipHudPanel`, `ConstellationController`, `PlayerPositionServer`, `KnowledgeToast`, `GatheringToast`, `ShipPositionServer`, `WindManager`, `CraftingProgressController` и `QuestToast`. Их scene components подтверждены вызовами `DontDestroyOnLoad` или фактическим runtime relocation.
**Результат:** Эти девять и только эти девять entries переклассифицированы в `PersistentBootstrapService`. Ownership distribution: `AuthoredSceneContent=38`, `BootstrapService=5`, `PersistentBootstrapService=30`, `SceneOwnedNetworkGameplay=55`, `ShipOrRigidbodyRoot=22`. Catalog remains closed-world: `catalog=150;markers=150;bound=150`.
**Контракт:** Persistent Bootstrap services могут оставаться в `DontDestroyOnLoad`; обычный authored content, `SceneOwnedNetworkGameplay`, `ShipOrRigidbodyRoot`, `GroundPlane_0_0`, restoration обратно в scene и mixed-root parenting не разрешались. Никакие runtime-created unmarked client/UI objects в каталог не добавлялись.
**Проверки:** Unity compile — `No compile errors`; `ValidateGlobalSceneCatalog.Run()` — **58 passed / 0 failed**; `ValidateGlobalSceneExecution.Run()` — **36 passed / 0 failed**; новый digest — `9f5bafcb7217fc2a692195afacceab88dc28252def241d5dfbcfa39e950bbdaa`. Play Mode после этого изменения не выполнялся.
**Следующий gate:** Пользовательский новый `Start Host` из `Assets/_Project/Scenes/BootstrapScene.unity`. Это всё ещё не нормальный gameplay-плейтест: сначала нужен один чистый startup gate без cataloged DDOL rejection, с native preparation, `StartHost`, spawn и отсутствием duplicate/legacy scene takeover. После его успешного подтверждения можно переходить к нормальному Host/player runtime-плейтесту.
**Граница:** В этап входят только девять ownership reclassifications, digest и документация. `Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF - Fallback.asset` и `ProjectSettings/EditorSettings.asset` исключаются.

---

## Итерация от 2026-09-10 (T-FO06L.2.x follow-up — runtime-confirmed persistent client/UI roots)

**Задача:** Исправить повторный пользовательский Start Host отказ `cataloged_source_in_ddol;restoration_forbidden` для пяти Bootstrap client/UI roots, которые фактически вызывают `DontDestroyOnLoad` и оставались ошибочно классифицированы как `AuthoredSceneContent`.
**Диагностика:** Edit Mode audit подтвердил пять сериализованных Bootstrap roots с baked markers и `dontDestroyOnLoad=true`: `[QuestClientState]`, `[QuestTracker]`, `[ReputationClientState]`, `[NpcAttitudeClientState]` и `[CustomisationClientState]`. Свежий runtime первым предъявил `NpcAttitudeClientState` (`sourceId=336a190646b19bc46b22dd4e78f99800:133441436:0`). Это был catalog mismatch, а не основание для DDOL restoration.
**Результат:** Эти пять и только эти пять entries переклассифицированы в `PersistentBootstrapService`. Каталог сохранён closed-world: `catalog=150;markers=150;bound=150`. Ownership distribution: `AuthoredSceneContent=47`, `BootstrapService=5`, `PersistentBootstrapService=21`, `SceneOwnedNetworkGameplay=55`, `ShipOrRigidbodyRoot=22`.
**Контракт:** Persistent Bootstrap services могут оставаться в `DontDestroyOnLoad`; обычный authored content, `SceneOwnedNetworkGameplay`, `ShipOrRigidbodyRoot`, `GroundPlane_0_0`, restoration обратно в scene и mixed-root parenting не разрешались.
**Проверки:** Unity compile — `No compile errors`; `ValidateGlobalSceneCatalog.Run()` — **58 passed / 0 failed**; `ValidateGlobalSceneExecution.Run()` — **36 passed / 0 failed**; новый digest — `a4bbb6e8cf21ca711490d7ba82811fec77ad190ddf6035bfcecbfb371727ab95`. Play Mode после этого исправления не выполнялся.
**Следующий gate:** Пользовательский новый `Start Host` из `Assets/_Project/Scenes/BootstrapScene.unity`. Нормальный плейтест ещё не начинать: сначала нужен чистый startup gate — отсутствие cataloged DDOL rejection, native preparation, `StartHost`, spawn и отсутствие duplicate/legacy scene takeover. Если этот gate пройдёт, отдельным этапом передаётся нормальный Host/player runtime плейтест; grounding, camera, physics, rebase и jitter остаются последующими gates.
**Граница:** В этап входят только пять ownership reclassifications, digest и документация. `Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF - Fallback.asset` и `ProjectSettings/EditorSettings.asset` исключаются.

---

## Итерация от 2026-09-10 (T-FO06L.2.x — PersistentBootstrapService после fail-closed DDOL gate)

**Задача:** Завершить узкий ownership-fix после runtime отказа `cataloged_source_in_ddol;restoration_forbidden`, не возвращая DDOL restoration и не расширяя ownership scene gameplay.
**Результат:** Введён и применён `PersistentBootstrapService` для ровно 16 подтверждённых Bootstrap DDOL roots: `PlayerSpawner`, `[ShipCargoServer]`, `[CombatServer]`, `NetworkManager`, `[SkillsServer]`, `[DockingServer]`, `[ExchangeServer]`, `Runtime`, `[NpcShipServer]`, `ServerWeatherController`, `[QuestServer]`, `[StatsServer]`, `[GatheringServer]`, `[CraftingServer]`, `[EquipmentServer]` и `CloudManager`. Nested `[MetaRequirementRegistry]`, `[ContractServer]` и `[ShipKeyServer]` оставлены `BootstrapService`.
**Контракт:** Persistent Bootstrap services могут оставаться в `DontDestroyOnLoad`; authored scene content, `SceneOwnedNetworkGameplay`, `ShipOrRigidbodyRoot`, `GroundPlane_0_0`, mixed-root parenting и restoration обратно в scene не изменялись. Digest пересчитан: `42ec3d9e66b1eb99365233aa6ce6949beb163db2e5f9fe1fcf9060e5cf94c046`.
**Проверки:** Unity compile — `No compile errors`; `ValidateGlobalSceneCatalog.Run()` — **58 passed / 0 failed**; `ValidateGlobalSceneExecution.Run()` — **36 passed / 0 failed**; static snapshot — `catalog=150;markers=150;bound=150`; catalog/profile digest match подтверждён. Play Mode после фикса и screenshots не выполнялись.
**Граница:** В этап входят только ownership reclassification, digest, policy/validator fixture и документация runtime fail-closed результата. `Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF - Fallback.asset` и `ProjectSettings/EditorSettings.asset` исключаются.
**Документация:** `docs/world/floatingorigin/06L_GLOBAL_STATIC_WORLD_PILOT.md`, раздел 25.

---

## Итерация от 2026-09-10 (T-FO06L.2 — scene-owned gameplay lifecycle contract)

**Задача:** Реализовать ownership-aware lifecycle contract для authored `NetworkObject` sources в `BootstrapScene` и `WorldScene_0_0`, не принимая `Unmanaged` как замену ownership и не используя DDOL restoration, partial binding или mixed-root parenting.
**Результат:** Добавлен `GlobalSceneOwnership` с категориями `AuthoredSceneContent`, `BootstrapService`, `SceneOwnedNetworkGameplay` и `ShipOrRigidbodyRoot`; `Unspecified` запрещён. Все 150 catalog entries классифицированы как `authored=54`, `bootstrap=19`, `sceneGameplay=55`, `ships=22`. Ownership проверяется компилятором, policy и native executor, включается в digest; профиль согласован с digest `d491f599e5fd9a7437a48e6d9474c53aff2320464f6851e24e08d58f68cd02b4`.
**Lifecycle:** `SceneOwnedNetworkGameplay` остаётся treatment-compatible с `Unmanaged`, но требует явного valid NGO lifetime receipt; ledger учитывает `RequiresNetworkLifecycle`, защищает network identity и stale generations, а executor не разрешает retirement spawned gameplay source. Cataloged DDOL roots отвергаются fail-closed; legacy scene loading передаётся через `ClientSceneLoader.TryRetireForGlobalPilot()`.
**Изменения:** ownership model/compiler digest, scene catalog/profile, source policy, lifecycle ledger, native executor, pilot runtime, execution/catalog validators и pure catalog fixture для ordinary content.
**Проверки:** Unity compile — `No compile errors`; `ValidateGlobalSceneExecution.Run()` — **35 passed / 0 failed**; `ValidateGlobalSceneCatalog.Run()` — **57 passed / 0 failed**; static snapshot — `catalog=150;markers=150;bound=150`; digest match — `d491f599e5fd9a7437a48e6d9474c53aff2320464f6851e24e08d58f68cd02b4`. Play Mode, Host/client, native startup, grounding, physics, camera, rebase и screenshots не выполнялись.
**Граница:** В этап входят только изменения T-FO06L.2; `Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF - Fallback.asset` и `ProjectSettings/EditorSettings.asset` исключаются как посторонние. После отдельного implementation-коммита пользовательский Play Mode gate может быть рассмотрен; static PASS не равен runtime acceptance.
**Документация:** `docs/world/floatingorigin/06L_GLOBAL_STATIC_WORLD_PILOT.md`, раздел 24.

---

## Итерация от 2026-09-10 (T-FO06L.1 — ownership/NetworkObject boundaries, read-only classification)

**Задача:** Зафиксировать границы ownership для `BootstrapScene` и `WorldScene_0_0` до нового Play Mode, не повторяя DDOL restoration как архитектурное решение.
**Результат:** Edit Mode census подтвердил `19` authored `NetworkObject` в BootstrapScene и `77` в WorldScene_0_0. World objects классифицированы как `45` scene-owned gameplay, `10` docking/network gameplay и `22` ship/Rigidbody roots; все `96` имеют `GlobalSceneSourceMarker`. Для всех в текущем snapshot: `InScenePlaced=false`, `IsSpawned=false`, `NetworkManager=<null>`, `SynchronizeTransform=true`, `AutoObjectParentSync=true`, `ActiveSceneSynchronization=false`, `SceneMigrationSynchronization=false`.
**Решение:** `Road to Quartus`, `Road to Secund`, `Road to Tertius`, пять Primium farm stations и две тестовые станции выделены в `SceneOwnedNetworkGameplay / DockingStation`. Они остаются в `WorldScene_0_0`; `Unmanaged` не считается lifecycle contract. Ship/Rigidbody roots отделены от static content и не участвуют в общем mixed-root parenting.
**DDOL audit:** Зафиксированы runtime relocation families: `NetworkManagerController`, `ClientSceneLoader`, `WorldSceneManager`, persistent client/UI factories, docking/ship services, world visual services, а также pilot restoration methods. `DockingWorld` и другие DDOL services не получают ownership authored station roots. Legacy loader retirement остаётся отдельным handoff seam.
**Проверки:** Unity compile — `No compile errors`; `Validate Native Scene Execution Contracts` — `32 passed / 0 failed`; оба floating-origin scripts validated без ошибок (у `GlobalSceneNativeExecutor.cs` сохранены 2 advisory warnings). Play Mode, screenshots, scene/catalog/digest mutation не выполнялись.
**Граница:** Текущие незакоммиченные `GlobalSceneNativeExecutor.cs` и `GlobalMotionPilotRuntime.cs`, а также посторонние `LiberationSans SDF - Fallback.asset` и `ProjectSettings/EditorSettings.asset` в коммит не входят.
**Следующий этап:** Реализовать явный lifecycle contract для `SceneOwnedNetworkGameplay`, убрать DDOL round-trip из архитектуры executor и повторить static/native validators. Только после отдельного implementation-коммита разрешается первый нормальный пользовательский Play Mode gate из `Assets/_Project/Scenes/BootstrapScene.unity`.
**Документация:** `docs/world/floatingorigin/06L_GLOBAL_STATIC_WORLD_PILOT.md`, раздел 23.

---

## Итерация от 2026-09-10 (T-FO06L — reconcile DDOL roots на native-preflight boundary)

**Результат пользователя:** Первый pilot audit восстановил 16 cataloged DDOL roots, второй audit показал 0 DDOL roots, но native sweep снова получил `Road to Quartus` с `candidate=False` и пустым `scene=`.
**Вывод:** Перемещение authored roots в DDOL происходит между внешним pilot audit и `GlobalSceneNativeExecutor.BuildPreparation`.
**Исправление:** `GlobalSceneNativeExecutor` теперь повторно восстанавливает catalog-bound DDOL roots непосредственно перед `BuildPreparation` в `ValidatePreparation` и `PrepareBeforeNetworkStart`, с fail-closed проверкой scene GUID и фактического перемещения.
**Проверки:** `GlobalSceneNativeExecutor.cs` — 0 ошибок, 2 advisory warnings; Compile — `No compile errors`. Play Mode после изменения не выполнялся.
**Следующий gate:** Свежий `Start Host`; ожидать лог `Native preflight restored cataloged DDOL root(s): ...` при повторном DDOL-переносе.
**Документация:** `docs/world/floatingorigin/06L_GLOBAL_STATIC_WORLD_PILOT.md`, раздел 22.

---

## Итерация от 2026-09-10 (T-FO06L — повторно проверить cataloged DDOL roots перед TryPrepare)

**Результат пользователя:** После восстановления cataloged DDOL roots отказ сохранился с `candidate=False`, `networkManager=NetworkManager`, `isSpawned=False` и пустым `scene=`.
**Причина для следующей проверки:** Не было подтверждения, что DDOL marker был найден restoration-проходом и что root не возвращался в DDOL после content preparation.
**Изменение:** DDOL markers ищутся через `Resources.FindObjectsOfTypeAll`; restoration повторяется после `RefreshPreparedContent()` непосредственно перед `TryPrepare`; после перемещения проверяется фактическая сцена root; добавлен audit `markers/catalogedMarkers/roots/restored`.
**Проверки:** `GlobalMotionPilotRuntime.cs` — 0 warnings / 0 errors; Compile — `No compile errors`. Play Mode после изменения не выполнялся.
**Следующий gate:** Свежий `Start Host` и полный лог `Cataloged DDOL audit` вместе с последующим отказом.
**Документация:** `docs/world/floatingorigin/06L_GLOBAL_STATIC_WORLD_PILOT.md`, раздел 21.

---

## Итерация от 2026-09-10 (T-FO06L — восстановить cataloged DDOL roots перед native preparation)

**Результат пользователя:** Диагностика `Road to Quartus` показала `catalogBound=True`, `unmanaged=True`, `candidate=False`, совпадающий `NetworkManager`, `isSpawned=False`, `inScenePlaced=True`, `scene=`.
**Причина:** Authored root оказался в `DontDestroyOnLoad`; executor собирал candidates только из loaded scene roots. Простое принятие DDOL запрещено, так как `RequireIdentity` требует исходную cataloged scene.
**Исправление:** `GlobalMotionPilotRuntime` теперь восстанавливает все catalog-bound DDOL roots в соответствующие загруженные сцены по `sourceId -> sceneGuid`. Mixed-scene root и отсутствующая целевая сцена отклоняются fail-closed.
**Проверки:** `GlobalMotionPilotRuntime.cs` — 0 warnings / 0 errors; Compile — `No compile errors`. Play Mode после изменения не выполнялся.
**Следующий gate:** Свежий ручной `Start Host` из `Assets/_Project/Scenes/BootstrapScene.unity`.
**Документация:** `docs/world/floatingorigin/06L_GLOBAL_STATIC_WORLD_PILOT.md`, раздел 20.

---

## Итерация от 2026-09-10 (T-FO06L — диагностировать uncontrolled NetworkObject Road to Quartus)

**Результат пользователя:** После исправления Bootstrap path ручной `Start Host` проходит до native preparation, затем останавливается на `uncontrolled_network_source_before_native_sweep:Road to Quartus`.
**Статическая классификация:** `Road to Quartus` имеет catalog marker и `NetworkObject` на одном GameObject; source ID присутствует в catalog, `InScenePlaced=0`.
**Изменение:** В `GlobalSceneNativeExecutor` добавлена подробная fail-closed диагностика фактических `catalogBound`, `unmanaged`, `candidate`, `NetworkManager`, `IsSpawned`, active-state, `InScenePlaced`, sync/lifetime flags и scene path. Разрешение `Unmanaged` не расширялось.
**Проверки:** `GlobalSceneNativeExecutor.cs` — 0 ошибок, 2 advisory warnings; Compile — `No compile errors`. Play Mode после изменения не выполнялся.
**Следующий gate:** Свежий Play Mode из `Assets/_Project/Scenes/BootstrapScene.unity`; прислать полный отказной лог с полями состояния `Road to Quartus`.
**Документация:** `docs/world/floatingorigin/06L_GLOBAL_STATIC_WORLD_PILOT.md`, раздел 19.

---

## Итерация от 2026-09-10 (T-FO06L — диагностировать Bootstrap scene path mismatch)

**Результат пользователя:** После ручного нажатия `Start Host` pilot остановился на `Pilot could not restore cataloged Bootstrap roots from DontDestroyOnLoad`.
**Причина:** Editor работал со сценой `Assets/BootstrapScene.unity`, тогда как catalog и Build Settings используют `Assets/_Project/Scenes/BootstrapScene.unity` с GUID `336a190646b19bc46b22dd4e78f99800`. Активный файл оказался отдельным некаталогированным дубликатом; restoration method жёстко искал только catalog path и возвращал общий `false` до проверки roots.
**Исправление:** `GlobalMotionPilotRuntime` сохраняет разрешение через cataloged Bootstrap path `Assets/_Project/Scenes/BootstrapScene.unity` (NetworkManager может уже находиться в `DontDestroyOnLoad`) и добавляет диагностику `expectedPath`, `activePath` и `managerScene`. Некаталогированный дубликат остаётся fail-closed. UI handoff также использует cataloged Bootstrap scene.
**Проверки:** `Assets/_Project/Scenes/BootstrapScene.unity` сохранена с `_autoStartHost: 0`; scene diff — ровно 1 строка. `GlobalMotionPilotRuntime.cs` — standard validation: `0 warnings / 0 errors`; Compile — `No compile errors`. Play Mode после исправления не выполнялся.
**Следующий gate:** Открыть/использовать `Assets/_Project/Scenes/BootstrapScene.unity`, нажать `Start Host` и прислать следующий свежий результат.
**Документация:** `docs/world/floatingorigin/06L_GLOBAL_STATIC_WORLD_PILOT.md`, раздел 18; исправлена запись предыдущего autostart gate.

---

## Итерация от 2026-09-10 (T-FO06L — отключить непреднамеренный pilot autostart)

**Наблюдение:** Ошибка `uncontrolled_network_source_before_native_sweep:Road to Quartus` возникала ещё до нажатия `Start Host`.
**Причина:** В `BootstrapScene` у `GlobalMotionPilotRuntime` было `_autoStartHost: 1`; `Start()` автоматически вызывал `StartPilotHost()` сразу после входа в Play Mode. Кнопки Host при этом шли в обычный `NetworkManagerController.StartHost()`, а не в pilot path.
**Изменение:** В активном на тот момент дубликате `Assets/BootstrapScene.unity` значение `_autoStartHost` было установлено в `0`. `MainMenuWindow` и `NetworkTestMenu` сначала вызывают активный `GlobalMotionPilotRuntime.StartPilotHost()`, а при отсутствии pilot сохраняют обычный NMC Host. Pilot UI не скрывается до подтверждённой готовности local player.
**Проверки:** `NetworkTestMenu.cs` и `MainMenuWindow.cs` — standard validation: `0 warnings / 0 errors`; Compile — `No compile errors`. Позже установлено, что это был некataloged duplicate scene, поэтому изменение не является исправлением cataloged Bootstrap asset. Play Mode после изменения ещё не запускался.
**Следующий gate:** Использовать `Assets/_Project/Scenes/BootstrapScene.unity`; проверить отсутствие native preparation до клика, нажать `Start Host` и прислать следующую фактическую точку startup/error.
**Документация:** `docs/world/floatingorigin/06L_GLOBAL_STATIC_WORLD_PILOT.md`, раздел 17; обновлён этот журнал.

---

## Итерация от 2026-09-10 (T-FO06L — разрешить cataloged Unmanaged source до NGO startup)

**Runtime отказ:** После отката frame bridge native preparation остановилась на `uncontrolled_network_source_before_native_sweep:Road to Quartus`.
**Read-only классификация:** `Road to Quartus` — scene-authored `DockStation` с `NetworkObject`, `OuterCommZone`, trigger collider и `GlobalSceneSourceMarker`; source ID `837a3910185f2b9478ce71df025ccc7c:1987571259:0` уже есть в `GlobalMotionPilotSceneCatalog.asset` с `treatment: 5` (`Unmanaged`), `spatial=false`, `frameId=0`. В scene YAML `InScenePlaced=0`, поэтому до NGO startup `NetworkManager=null`.
**Причина:** pre-start sweep требовал `no.NetworkManager == manager` даже для reviewed `Unmanaged` source, хотя этот treatment означает, что executor не регистрирует, не размещает, не активирует и не спавнит source.
**Исправление:** Разрешён только catalog-bound `Unmanaged` NetworkObject с `NetworkManager=null` и `IsSpawned=false`. Unknown/foreign-manager/spawned objects по-прежнему блокируют native preparation; active-state validation managed sources сохранена.
**Проверки:** Compile — `No compile errors`; catalog/digest/150 binding и GroundPlane_0_0 не изменялись. Новый Play Mode после исправления ещё не запускался.
**Следующий gate:** Пользовательский новый BootstrapScene → Start Host. Ожидается прохождение `Road to Quartus` и следующая фактическая startup-причина, если она существует. Partial binding и автоматическое принятие неизвестных NetworkObject запрещены.
**Документация:** `docs/world/floatingorigin/06L_GLOBAL_STATIC_WORLD_PILOT.md`, раздел 16; обновлён этот журнал.

---

## Итерация от 2026-09-10 (T-FO06L — откат небезопасного initial frame bridge)

**Результат пользователя:** После initial XZ frame bridge player появлялся, но карта WorldScene_0_0 не была видна/доступна, player падал; ships создавались. Поэтому jitter нельзя было оценить. Это отрицательный runtime gate, не частичный успех anti-jitter.
**Фактическая причина отказа:** `GlobalMotionPilotFrameBridge.TryPrepare()` до StartHost делал `Transform.SetParent` для mixed scene-placed NetworkObject roots. NGO выдал `networkManager is not listening ... before re-parenting` для Ship_Light_root, pickup, chest, resource, CraftingStation и DockStation roots; user stack trace указывает именно на bridge line 129. Aggregate parent не подходит как pre-NGO transaction для WorldScene_0_0. Отдельная причина отсутствия city map не измерена и не угадывается.
**Откат:** Через `git revert --no-commit 97ee4338` удалены bridge script/meta, Bootstrap component, runtime invocation и configured-frame path в spawn source. Возвращён fixed frame origin=(0,0,0); root parenting/Physics.SyncTransforms больше не вызываются. Сохранён предыдущий Host/player baseline и `6db7e78d` menu handoff. Catalog/digest/150 marker binding и GroundPlane_0_0 не изменялись.
**Проверки:** Runtime-результат подтверждён пользователем. После кода отката автоматический Play Mode/screenshots не запускались; Compile — `No compile errors`. Предшествующие CraftingStation/recipe/TMP изменения исключены.
**Следующий шаг:** Read-only T-FO06 census: отделить city render/collider content от NetworkObject/Rigidbody roots, определить actual city/collider coordinates относительно Respawn_Default, затем спроектировать fail-closed atomic placement/rebase transaction. Не повторять общий SetParent или player-only origin shift.
**Документация:** `docs/world/floatingorigin/06L_GLOBAL_STATIC_WORLD_PILOT.md`, раздел 15; обновлён этот журнал. Один commit включает кодовый откат и эту отрицательную запись.

---

## Итерация от 2026-09-10 (T-FO06L — подтверждён startup/spawn; закрытие стартового меню)

**Результат пользователя:** После `9f45d953` ошибок нет, игра запустилась и персонаж появился. Меню StartHost оставалось открытым, jitter персонажа сохранился. Это подтверждение startup/spawn, не приёмка полного floating origin. Скриншоты не предоставлены.
**Диагностика меню:** В Bootstrap включён `_autoStartHost: 1`; pilot запускает NGO напрямую в обход UI button handlers с `Hide()`. Активны `MainMenu` (`MainMenuWindow`, baked marker подтверждён) и `TestObjects/NetworkTestCanvas` (`NetworkTestMenu`). `MainMenuWindow.Start()` вызывает `Show()` независимо от состояния pilot.
**Изменение:** В `GlobalMotionPilotRuntime.cs` после успешного StartHost добавлен one-shot UI handoff: минимум один кадр ожидания, native admission, настоящий local owner PlayerObject, готовые global coordinates и baseline; затем штатный Hide только стартовых MainMenuWindow/NetworkTestMenu в Bootstrap. Failure/disposed startup меню не скрывает; timeout 60s. Диагностика содержит число обработанных меню, origin и local position; при нуле совпадений — warning. Cursor/gameplay/Esc/settings/локализация не меняются.
**Jitter:** `GlobalMotionPilotSpawnSource` всё ещё использует origin=(0,0,0) и limit=100000; сохранённый Respawn_Default=(39992,0,40000), offset=+1 Y. Поэтому начальный Unity local остаётся около 56.6 км от нуля. Согласованного rebase мира/игрока/камеры здесь нет; менять только player origin нельзя. Антиджиттер-результат — FAIL по наблюдению пользователя, реальный rebase gate ещё не выполнен.
**Проверки:** Compile — `No compile errors`; scoped `git diff --check` — PASS; read-only review readiness/hide. Play Mode и screenshots автоматически не запускались; исчезновение меню после правки — UNVERIFIED.
**Граница:** Один runtime script + `docs/world/floatingorigin/06L_GLOBAL_STATIC_WORLD_PILOT.md` (раздел 14) + этот журнал. Scene/prefab/catalog/digest, спавн, координаты, физика и анимация не изменялись. Предшествующие незакоммиченные CraftingStation/recipes/TMP не входят в этап.
**Следующий шаг:** Пользователь проверяет исчезновение меню в новом Play Mode-сеансе. Следующий отдельный T-FO06 этап — согласованное размещение reviewed world/player/camera в ненулевом local frame и дальнейший rebase, а не очередная попытка скрыть jitter сглаживанием.

---

## Итерация от 2026-09-10 (T-FO06L — остановить legacy callbacks и повторную загрузку сцен)

**Задача:** Исправить повторный отказ `Startup lease or initial scene set changed` после Start Host, не разрешая посторонние сцены или partial catalog binding.
**Диагностика:** В пользовательском Editor.log после Host connect повторно загружается `WorldScene_0_0`, затем `WorldScene_0_1`, `WorldScene_1_0`, `WorldScene_1_1`. Отключённый через `enabled=false` ClientSceneLoader сохранял подписку на `NetworkManagerController.OnPlayerConnected` и корутины; callback запускал legacy `LoadSceneWithNeighbors`. Предыдущая гипотеза о DontDestroyOnLoad не подтвердилась. Конкретный lease/singleton snapshot в момент отказа недоступен после выхода из Play Mode.
**Результат:** В `ClientSceneLoader.cs` добавлен явный `TryRetireForGlobalPilot`: отписка, остановка корутин, runtime guards на повторные load/connect входы, учёт незавершённых native AsyncOperation и отказ при in-flight operations; menu reset защищён до полного shutdown. `GlobalMotionPilotRuntime.cs` вызывает handoff до additive load и повторно после загрузки. `GlobalSceneNativeExecutor.cs` проверяет реальные Scene handles и сообщает отдельно lease/manager/scene причину с expected/actual name/path/handle/isLoaded. Retirement сохраняется до уничтожения компонента; обычный legacy startup его не вызывает.
**Проверки:** Compile — `No compile errors`; существующий чистый `ValidateGlobalSceneExecution.Run()` — `32 passed / 0 failed` (не runtime-тест handoff). Play Mode, screenshots и Host/player spawn после исправления не запускались; приёмочный gate — UNVERIFIED. Общий `git diff --check` выявил whitespace только в постороннем TMP; этот файл не исправляется и не включается в этап.
**Граница:** Scene/prefab/catalog/profile/digest не изменены, 150-source binding сохранён, `GroundPlane_0_0` не восстановлен. Предыдущие незакоммиченные crafting/recipe, TMP и Packages изменения остаются вне этапа. Не создавать отдельный коммит только для записи хеша.
**Следующий шаг:** Пользовательский новый Play Mode-сеанс из BootstrapScene → Start Host. Если отказ останется, нужен полный новый diagnostic с expected/actual. Успех Host/player spawn пока не объявляется.
**Документация:** `docs/world/floatingorigin/06L_GLOBAL_STATIC_WORLD_PILOT.md`, раздел 13; обновлён этот журнал.

---

## Итерация от 2026-09-10 (T-FO06L — вывести legacy scene loader из pilot ownership)

**Задача:** Устранить startup-блокер `legacy_scene_loader_must_be_retired_by_content_bridge`, не обходя проверку ownership и не удаляя legacy-систему из обычного режима.
**Результат:** `GlobalMotionPilotRuntime` после восстановления cataloged Bootstrap roots вызывает `RetireLegacySceneLoadersForPilot()`. Метод отключает только активные компоненты `ProjectC.World.Scene.ClientSceneLoader`, оставляя `Runtime`, `NetworkManager`, catalog, digest и legacy-код без изменений.
**Проверки:** Compile — `No compile errors`. Ручной Play Mode, Host/client, native preparation, player spawn, physics и screenshots после исправления ещё не выполнялись.
**Граница:** Независимый concave `MeshCollider` на `Ship_Light_root/.../CABIN_ENTRY_DOOR_PIVOT` не изменялся. Полный T-FO04–T-FO09 не является prerequisite текущего T-FO06L pilot.
**Следующий шаг:** Пользовательский Play Mode-запуск; проверить отсутствие `legacy_scene_loader_must_be_retired_by_content_bridge` и зафиксировать следующий фактический runtime gate.
**Документация:** `docs/world/floatingorigin/06L_GLOBAL_STATIC_WORLD_PILOT.md`, обновлён этот журнал.

---

## Итерация от 2026-09-10 (T-FO06L — восстановить Bootstrap identity перед native preparation)

**Задача:** Исправить повторный Play Mode отказ `catalog_markers_bound_mismatch:catalog=150;markers=134;bound=134`, не ослабляя closed-world binding и не восстанавливая `GroundPlane_0_0`.
**Диагностика:** На диске `BootstrapScene` и `WorldScene_0_0` содержат все 150 сериализованных markers (`61 + 89`). Во время Play Mode 16 Bootstrap markers уже были перемещены в `DontDestroyOnLoad` persistent roots, поэтому executor, который принимает только authored catalog scenes, видел 134 markers.
**Результат:** `GlobalMotionPilotRuntime` перед native preparation находит cataloged Bootstrap markers в `DontDestroyOnLoad` и переносит их корневые GameObjects обратно в загруженную `BootstrapScene`. Catalog, digest, `GlobalSceneNativeExecutor` и `Unmanaged` contract не ослаблены.
**Проверки:** Compile — `No compile errors`. Play Mode после этого исправления, Host/client, player spawn, physics и screenshots не запускались; пользовательский runtime gate остаётся `UNVERIFIED`.
**Граница:** `GroundPlane_0_0` не восстанавливался. Независимый `LiberationSans SDF - Fallback.asset` в этап не входит.
**Следующий шаг:** Пользовательский Play Mode-прогон с ожиданием `catalog=150;markers=150;bound=150` или следующей фактической причины отказа. Не принимать partial binding.
**Документация:** `docs/world/floatingorigin/06L_GLOBAL_STATIC_WORLD_PILOT.md`, обновлён этот журнал.

---

## Итерация от 2026-09-10 (T-FO06L — подготовить world scene перед pilot startup)

**Задача:** Разобрать первый пользовательский Play Mode отказ после исправления catalog binding.
**Диагностика:** Лог показал `pilot_frame_not_prepared`. При старте была загружена только `BootstrapScene`; `WorldScene_0_0` не была загружена, поэтому `GlobalMotionPilotSpawnSource.Awake()` не смог найти `Respawn_Default` и не подготовил frame.
**Результат:** `GlobalMotionPilotRuntime` теперь перед `GlobalMotionNetworkStartup.TryPrepare` additive загружает `Assets/_Project/Scenes/World/WorldScene_0_0.unity`, дожидается завершения загрузки, повторно подготавливает `GlobalMotionPilotSpawnSource` и только затем запускает Host. Если world scene уже загружена, повторная загрузка не выполняется.
**Проверки:** Compile — `No compile errors`. Новый Play Mode/native startup gate ещё не запускался пользователем после исправления.
**Граница:** `GroundPlane_0_0` остаётся удалённым; catalog/digest и scene YAML не изменялись. Независимый `LiberationSans SDF - Fallback.asset` в этап не входит.
**Следующий шаг:** Повторить ручной Play Mode Host/client запуск. Ожидаемая первая проверка — additive loaded scenes (`BootstrapScene` + `WorldScene_0_0`), затем отсутствие `pilot_frame_not_prepared` и переход к следующему фактическому startup error, если он есть.
**Документация:** `docs/world/floatingorigin/06L_GLOBAL_STATIC_WORLD_PILOT.md`, обновлён этот журнал.

---

## Итерация от 2026-09-10 (T-FO06L — исправить binding executor)

**Задача:** Продолжить T-FO06L после отказа native preparation на `catalog_source_not_bound`, не восстанавливая удалённый `GroundPlane_0_0`.
**Результат:** `GlobalSceneNativeExecutor.BuildPreparation()` теперь перечисляет все `GlobalSceneSourceMarker` внутри reviewed roots, включая marked descendants без `NetworkObject`. Добавлена обязательная проверка согласованности `catalog / markers / bound`; диагностика `catalog_source_not_bound` теперь содержит счётчики. Внешние runtime roots без marker, duplicate, wrong-scene и parent identity guards сохранены.
**Проверки:** Compile — `No compile errors`; `Validate Native Scene Execution Contracts` — `32 pure checks passed`. Runtime native preparation, Play Mode, Host/client, grounding и screenshots не запускались.
**Граница:** `GroundPlane_0_0` подтверждённо удалён и не восстанавливается. Текущий catalog/digest не изменялся. Независимый `LiberationSans SDF - Fallback.asset` в этап не входит.
**Следующий шаг:** Передать текущую сборку пользователю для ручного Host/client Play Mode-прогона. При повторном отказе использовать фактические значения `catalog=...;markers=...;bound=...`; не разрешать silent skip.
**Документация:** `docs/world/floatingorigin/06L_GLOBAL_STATIC_WORLD_PILOT.md`, обновлён этот журнал.

---

## Итерация от 2026-09-09 (T-FO06L)

**Задача:** Подготовить и зафиксировать первый global static-world pilot: `NetworkPlayer_GlobalPilot`, reviewed catalog для `BootstrapScene` + `WorldScene_0_0`, explicit `Unmanaged` treatment и native scene admission до NGO spawn.
**Результат:** Добавлен `GlobalSceneTreatment.Unmanaged` с обязательной catalog/review binding и сохранением authored state без placement/activation/spawn/retirement. Обновлены catalog compiler, policy, executor seams и protocol `0xF005 → 0xF006`. Созданы/подключены `GlobalMotionPilotSceneCatalog`, `GlobalMotionPilotProfile`, `GlobalPilotNetworkPrefabs`, `GlobalMotionPilotSpawnSource` и `GlobalMotionPilotRuntime`; global startup временно заменяет `NetworkConfig.PlayerPrefab` только в памяти и восстанавливает legacy prefab при release/failure. Каталог содержит 150 observations (`BootstrapScene=61`, `WorldScene_0_0=89`) с digest `bfe8008aa885a818b05f799799c504a1b174f87fdc0d73df2043a3ab91d93199`.
**Проверки:** Compile ранее подтверждён как `No compile errors`; pure execution validator — `32 passed / 0 failed`. Edit Mode snapshot содержит 150 уникальных live markers. Runtime native preparation остановилась до player spawn с `scene_preparation:catalog_source_not_bound:336a190646b19bc46b22dd4e78f99800:1044316355:0`; поэтому персонаж не появляется и Host/client acceptance не пройдены.
**Граница:** Play Mode, screenshots и игровые acceptance-прогоны выполняет пользователь; автоматически не запускаются. `GroundPlane_0_0` намеренно не восстанавливается. Независимый `LiberationSans SDF - Fallback.asset` в этап не входит.
**Следующий шаг:** Исправить executor candidate binding так, чтобы все 150 catalog entries связывались со всеми marked descendants reviewed roots; добавить диагностику `catalog/markers/bound`, затем передать сборку пользователю для ручного Host/client прогона. Только после пользовательского PASS проверять grounding, движение, камеру и release/restore.
**Документация:** `docs/world/floatingorigin/06L_GLOBAL_STATIC_WORLD_PILOT.md`, обновлён этот журнал.

---

## Итерация от 2026-09-09 (T-FO06K)

**Задача:** Проверить результат ручной уборки и составить каталог пилота.
**Ручная правка сцены:** Пользователь убрал мёртвые ссылки вручную. Diff шире трёх компонентов: 165 добавлений, 1996 удалений, удалено 15 объектов — `Boundaries_0_0` со всем содержимым, `GroundPlane_0_0` (локально `39999.5, 0, 39999.5`) и весь объект `[KeyRod_ShipHeavy]`. `WorldRoot_0_0`, `[Ship_Key_Container]`, `Pad_10`, `PAD-007_npc` сохранились. Земля и границы были соседями под одним родителем, поэтому удаление контейнера границ не могло удалить землю попутно — это отдельные удаления. Удаление земли под исторической точкой спавна отмечено как риск: пилотному игроку нужна опора, а восстановление после составления каталога сделает digest устаревшим.
**Блокеры каталога снялись:** missing-компонентов 0 в обеих сценах, ошибок осмотра 0, observations 150, флаги dirty сброшены сохранением идентичного содержимого без изменения байтов. Отдельно установлено: флаг dirty поднимает перезагрузка домена при компиляции, поэтому авторинг каталога обязан сбрасывать его внутри собственного запуска, иначе аудит выведет `saved = false`.
**Главный результат — каталог не покрывает эти сцены:** из 150 наблюдений поддержано 58, НЕ поддержано 92. По сценам: `BootstrapScene` 54 против 7, `WorldScene_0_0` 4 против 85. Политика допускает только три комбинации — статичный контент как spatial, статичный контент как неспатиальный и неспатиальный сетевой сервис. `Exclude` и `ReplaceWithNetworkPrefab` отвергаются (`replacement_and_exclusion_need_extended_executor`), spatial+NetworkObject отвергается (`spatial_scene_network_actor_bridge_missing`), поддерево spatial-записи ограничено Transform/MeshFilter/Renderer/Collider/маркером, а неспатиальной — запрещает Renderer/Collider/Camera/Light/Animator/ParticleSystem.
**Семь проблемных наблюдений Bootstrap:** `Clouds` (VFX), `PlayerSpawner` (NetworkPlayer/CC/Animator), `MainCamera` (Camera/AudioListener), `Sun` (Light), `Moon` (Light/MeshRenderer/MoonController), `TestObjects` (Canvas/UI/коллайдеры), `ConstellationController` (LineRenderer). В `WorldScene_0_0` поддержаны только `Crossbow`, `Throw_grenade`, `Crossbow_weapon` и `Respawn_Default`.
**Развилка контракта:** вариант A — ввести проверенную категорию «не управляется» с обязательным `reviewNote`, без маркера, позы и контроля активации; затрагивает treatment, компилятор, политику, исполнителя и версию протокола, но снимает блокировку пилота и сохраняет принцип «ничего не исключается молча». Вариант B — расширить исполнителя до spatial-сетевых актёров, что соответствует объёму T-FO07/T-FO08. Рекомендован A; ни один не реализован, так как изменение затрагивает версию протокола и согласование всех участников.
**Файлы:** `WorldScene_0_0.unity` (правка пользователя), `06K_CATALOG_FEASIBILITY_LIMIT.md`, `06K_OBSERVATION_FEASIBILITY.json`, `tools/ClassifyPilotObservations.cs`, roadmap и этот журнал.
**Проверки:** классификация выполнена повторением фактических правил политики и проверки поддерева исполнителя, а не по предположению; обе сцены загружены и совпадают с файлами на диске. No compile errors. Play Mode/physics/network/screenshots/builds/auth/save access не использовались.
**Остаток:** подтвердить вариант расширения контракта; решить судьбу удалённой земли; каталог на 150 записей; профиль с digest и ссылкой на пилотный список; markers/frames/native executor; выбор пилота как PlayerPrefab и вывод legacy position services и ClientSceneLoader; issuer/store; пользовательский Host+client gate. Global mode/world shift выключены, jitter fixed не заявляется.
**Коммит:** один scene/feasibility/docs commit; TMP fallback и Temp-скрипты исключены.

---

## Итерация от 2026-09-09 (T-FO06J)

**Задача:** Загрузить обе сцены пилота, осмотреть живьём и подготовить их к каталогу.
**Исправление оценки 06I:** живой осмотр опроверг разбор YAML. Корней в `WorldScene_0_0` — 58, а не 26; в Bootstrap — 56, а не 55; мёртвых компонентов в WorldScene_0_0 — 3, а не 1; observations — **150**, а не 95. Причины: корни prefab-инстансов в YAML сцены представлены блоками `PrefabInstance` и текстовым разбором не видны, а у двух мёртвых компонентов `m_Script` не содержит GUID, из-за чего парсер их пропускал. Авторитетная цифра — 150 записей от собственного аудита проекта на двух загруженных сценах.
**Опознание:** `WorldRoot_0_0/Boundaries_0_0/South` и `.../SouthPoleBlocker` — `Assembly-CSharp-Editor::ProjectC.Editor.PoleBlockerComponent`, класс не найден нигде в проекте и объявлен в Editor-сборке, то есть в рантайм-сцене неработоспособен по определению. `[Ship_Key_Container]/[KeyRod_ShipHeavy]` — `ProjectC.Ship.Key.KeyRodInstanceBinding`. Все три — обычные объекты сцены, не prefab-инстансы.
**Блокер:** удалить эти слоты публичными API Unity не удалось. `GameObjectUtility.RemoveMonoBehavioursWithMissingScript` не удаляет ничего, так как ссылки на скрипт нет вовсе; `SerializedObject.m_Component` не поддаётся ни `DeleteArrayElementAtIndex` (первое удаление лишь обнуляет элемент), ни изменению `arraySize`. Все попытки прерваны собственными проверками ДО сохранения; обе сцены побайтово совпадают с зафиксированными файлами.
**Почему это блокирует каталог:** аудит вычисляет `inspectedComplete` как отсутствие ошибок при осмотре сцены, а отсутствующий компонент в поддереве наблюдаемого корня даёт ошибку. Оба проблемных объекта лежат в поддеревьях `WorldRoot_0_0` и `[Ship_Key_Container]`. Компилятор отвергает источник с `inspectedComplete = false`.
**BootstrapScene готова:** ошибок осмотра 0 — уборка T-FO06H подтверждена живым аудитом. Безобидный флаг dirty сброшен сохранением идентичного содержимого, байты файла не изменились (проверено хешем). Флаг важен не косметически: аудит выводит из него `saved`, а компилятор требует `saved = true`. Установлено, что флаг поднимает перезагрузка домена при компиляции скриптов, а не правки содержимого.
**Варианты решения:** точечная правка YAML сцены (не делаю без разрешения); удаление вручную через контекстное меню Inspector (рекомендуется, несколько кликов); каталог только для Bootstrap с добавлением WorldScene позже (противоречит заявленной области пилота).
**Инфраструктура:** повреждена ссылка `refs/remotes/origin/main (копия с компьютера DESKTOP-K00O7HK)` — `git log -S` падает с `bad object`; к задаче не относится. Связь с редактором дважды обрывалась на стороне ответа инструментов при живых процессах и чистом логе Unity; состояние проверялось через файловую систему.
**Файлы:** `06J_LIVE_SCENE_REVIEW.md`, `06J_LIVE_MISSING_COMPONENTS.json`, `tools/ListMissingComponentsLive.cs`, roadmap и этот журнал. Сцены не изменены по содержимому и в коммит не входят.
**Проверки:** обе сцены побайтово равны зафиксированным файлам; аудит — `loadedInspected=2`, `uninspected=24`, observations `150`, ошибок `2`, каталогов `0`. Play Mode/physics/network/screenshots/builds/auth/save access не использовались.
**Остаток:** убрать три мёртвые ссылки; каталог на 150 записей; профиль с digest и ссылкой на пилотный список; markers/frames/native executor; выбор пилота как PlayerPrefab и вывод legacy position services и ClientSceneLoader; issuer/store; пользовательский Host+client gate. Global mode/world shift выключены, jitter fixed не заявляется.
**Коммит:** один diagnostics/docs commit; TMP fallback, Temp-скрипты и сцены исключены.

---

## Итерация от 2026-09-09 (T-FO06I)

**Задача:** Зафиксировать область пилота и измерить реальный объём работы по каталогу до его составления.
**Область:** По указанию пользователя пилот работает только с `BootstrapScene` и `WorldScene_0_0`; остальные 24 сцены содержат только разметку границ. Прежний открытый вопрос про 25 неосмотренных сцен снят: они вне пилота осознанно.
**Требование компилятора:** observation — это корневой объект ИЛИ NetworkObject, и на каждую нужна ровно одна запись с непустым `reviewNote`, иначе `review_does_not_cover_observations`. Дополнительно проверяются соответствие treatment сетевой природе объекта, совпадение parentSourceId, корректность позы, запрет spatial-потомка под неспатиальным родителем, обязательное исключение потомков retired-родителя и отсутствие циклов.
**Измеренный объём:** Bootstrap — 222 GameObject, 55 корней, 18 NetworkObject (13 корневых), 60 observations, 0 missing scripts. WorldScene_0_0 — 1191 GameObject, 26 корней, 23 NetworkObject (14 корневых), 35 observations, 1 missing script. Итого **95 проверенных записей**, а не 1413: вложенная геометрия города в каталог не попадает, объём посильный.
**Оговорка по цифрам:** прежний аудит сообщал 61 observation и 56 корней для Bootstrap против 60 и 55 здесь. Причина — способ подсчёта: аудит использует `GlobalObjectId` и учитывает prefab-instance, замер разбирает YAML. Источником для авторинга остаётся собственный аудит проекта; эти числа — оценка объёма, не окончательный состав.
**Четвёртый мёртвый компонент:** `[KeyRod_ShipHeavy]` в WorldScene_0_0 (GO fileID 1602512893, компонент 1602512899), guid `41bc0fc7a014832489bfd2db2ba89173`, класс `ProjectC.Ship.Key.KeyRodInstanceBinding`. Класс намеренно удалён: «P1-refactor: instanceId=0 (KeyRodInstanceBinding удалён)» в PickupItem.cs, а InventoryUI.cs защитно резолвит тип через `Type.GetType` и корректно работает без него. Мёртвая ссылка, не потерянная функциональность. Не удалён: сцена не загружена, удаление требует загрузки и сохранения. В Bootstrap отсутствующих скриптов теперь 0.
**Файлы:** `06I_PILOT_CATALOG_SIZING.md`, `06I_PILOT_CATALOG_SIZING.json`, `tools/SizePilotSceneCatalog.cs`, roadmap и этот журнал.
**Проверки:** замер по сохранённому YAML обеих сцен; ни одна сцена не загружалась, не изменялась и не сохранялась; каталог не создавался. No compile errors, Bootstrap не dirty. Play Mode/physics/network/screenshots/builds/auth/save access не использовались.
**Остаток:** Убрать мёртвый KeyRodInstanceBinding из WorldScene_0_0 с восстановлением исходно открытой сцены; получить черновик каталога собственным аудитом на обеих загруженных сценах; проставить 95 решений; профиль с digest и ссылкой на пилотный список; markers/frames/native executor; выбор пилота как PlayerPrefab и вывод legacy position services и ClientSceneLoader; issuer/store; пользовательский Host+client gate. Global mode/world shift выключены, jitter fixed не заявляется.
**Коммит:** один sizing/docs commit; TMP fallback, Temp-скрипты, сцены, префабы, реестры и профиль исключены.

---

## Итерация от 2026-09-09 (T-FO06H)

**Задача:** Убрать три мёртвых компонента BootstrapScene после того, как пользователь сохранил сцену.
**Несохранённые изменения:** оказались безобидными — сохранение добавило ровно три строки `_globalMotionProfile`, `_globalSpawnBootstrap`, `_globalSessionCoordinator` со значением `fileID: 0`, то есть сериализацию полей, добавленных кодом на T-FO05E. Посторонней работы в несохранённом состоянии не было.
**Результат:** Удалены три компонента через штатный `GameObjectUtility.RemoveMonoBehavioursWithMissingScript`, применённый ровно к трём опознанным объектам, без сплошной чистки сцены. Сцена сохранена.
**Подтверждение опознания:** diff показал `m_EditorClassIdentifier` удалённых компонентов — `ProjectC.Ship.Key.ShipKeyToast`, `ProjectC.Ship.Key.ShipKeyServer`, `ProjectC.Ship.Network.ShipOwnershipRegistry`. Это независимо подтверждает опознание T-FO06G по GUID и комментариям в коде. Замечание по методу: это поле стоило читать сразу в диагностике — оно даёт имя класса напрямую.
**Проверки:** скрипт отказывался работать при dirty-сцене, при числе missing-компонентов не равном трём, при неоднозначном имени и при любом отклонении счётчиков. После операции: missing `3 → 0`, количество GameObject и корней без изменений, компонентов ровно `−3`, сцена не dirty, файл на диске изменился, ни один из трёх GUID в файле не найден. Diff: 3 добавленные строки пользователя и 39 удалённых — три блока MonoBehaviour и три ссылки в `m_Component`, других изменений нет.
**Состояние редактора:** после сохранения Unity перестала отвечать на запросы инструментов; процессы живы, лог показывает успешный импорт сцены без ошибок и далее тишину. Работа проверена на файловой системе, данные не под угрозой; проверка компиляции отложена до восстановления связи.
**Файлы:** `BootstrapScene.unity`, `06H_DEAD_COMPONENT_CLEANUP.md`, roadmap и этот журнал.
**Остаток:** Восстановить связь с редактором и перепроверить компиляцию; минимальный набор сцен пилота и каталог только для него (теперь у Bootstrap есть основание для `saved = true` и нет missing-скриптов); профиль с digest и ссылкой на пилотный список; markers/frames/native executor; выбор пилота как PlayerPrefab и вывод legacy position services и ClientSceneLoader; issuer/store; пользовательский Host+client gate. Global mode/world shift выключены, jitter fixed не заявляется.
**Коммит:** один scene/docs commit; TMP fallback, Temp-скрипты, префабы, реестры и профиль исключены.

---

## Итерация от 2026-09-09 (T-FO06G)

**Задача:** Начать подготовку каталога в правильном порядке зависимостей и снять неопределённость по missing-компонентам Bootstrap.
**Порядок:** Профиль требует каталог и совпадающий digest, каталог требует осмотра сцен, поэтому начат осмотр, а не профиль. Установлено жёсткое требование компилятора: источник каталога обязан иметь `inspectedComplete` И `saved`, иначе `missing_uninspected_dirty_or_invalid_scene_source`. Каталог для несохранённой сцены невозможен, так как `dependencyHash` считается по содержимому на диске.
**Аудит сцен (собственный инструмент проекта):** 26 кандидатов, 1 осмотрена, 25 не осмотрены, 1 dirty, 61 unreviewed observation, 0 каталогов, 3 ошибки. Аудит прямо предупреждает, что dependency hash Bootstrap относится к сохранённому файлу, не к живой сцене.
**Опознание missing-скриптов:** По GUID из YAML сцены плюс подтверждение в коде установлены все три ранее UNRESOLVED компонента: `[ShipKeyToast]` `7e4592bffcae97841b2e9d1893479783` (DEPRECATED по комментарию в QuestToast.cs), `[ShipKeyServer]` `d915eb76076361f4bad13b481fe4c1cc` (CanPlayerBoard DEPRECATED, заменён MetaRequirementRegistry), `[ShipOwnershipRegistry]` `75a1a6152c04c0040b2c48c6fe27c18b` (удалён как дублирующий KeyRodInstanceWorld). Классы отсутствуют в коде, GUID отсутствуют во всех `.meta`. Вывод: мёртвые ссылки на намеренно удалённые классы, а не потерянная функциональность. Удаление не выполнялось.
**Исправление ложной диагностики:** первый прогон дал 21 «отсутствующий» компонент, но 18 оказались ссылками на встроенные объекты движка (`fileID 19102`, guid `0000…e000…`), у которых закономерно нет пути ассета. Ссылкой на скрипт считается только `fileID 11500000`. После исправления ровно 3, что совпадает с 3 ошибками собственного аудита — два независимых источника согласуются. По сохранённому файлу: 136 MonoBehaviour, 118 script refs, 18 built-in refs, 84 различных GUID.
**Файлы:** `06G_SCENE_REVIEW_AND_MISSING_SCRIPTS.md`, `06G_MISSING_SCENE_SCRIPTS.json`, `tools/DiagnoseMissingSceneScripts.cs`, roadmap и этот журнал. Сцены, префабы, реестры и runtime C# не изменялись.
**Проверки:** Диагностика выполнена по сохранённому YAML, сцена не загружалась и не сохранялась, компоненты не удалялись. No compile errors. Play Mode/physics/network/screenshots/builds/auth/save access не использовались.
**Блокеры:** Несохранённые изменения сцены (предшествуют этой работе, авторство не подтверждено) и связанная невозможность убрать мёртвые компоненты без сохранения всего текущего состояния сцены. Требуется решение пользователя.
**Остаток:** После решения по сцене — минимальный набор сцен пилота (25 world-сцен входить не обязаны), каталог только для него, профиль с digest и ссылкой на пилотный список, markers/frames/native executor, выбор пилота как PlayerPrefab, вывод legacy position services и ClientSceneLoader, issuer/store, пользовательский Host+client gate. Global mode/world shift выключены, jitter fixed не заявляется.
**Коммит:** один diagnostics/docs commit; TMP fallback, Temp-скрипты, сцены, префабы, реестры и профиль исключены.

---

## Итерация от 2026-09-09 (T-FO06F)

**Задача:** Реализовать вариант B — применять пилотный реестр только в global-пути, не меняя сцену и не ломая legacy.
**Результат:** `GlobalMotionNetworkProfile` получил декларативное `_registryLists` (пустое = конфигурация сцены без изменений, поведение по умолчанию не меняется). В подготовке запуска добавлены `TryApplyProfileRegistry`/`RestoreRegistry`: подмена только над живой конфигурацией, ни сцена, ни ассеты списков не записываются. Исходный экземпляр списка сохраняется и восстанавливается дословно — через `Release` при остановке/отмене и через `finally` на путях отказа до создания gate; владение передаётся gate в момент создания, поэтому двойного восстановления нет. Восстановление срабатывает только если текущий список — установленный нами, тем же приёмом, что уже применён для `ConnectionData`.
**Ключевая деталь:** `Prefabs.Prefabs` — агрегированный `[NonSerialized]` кэш `m_Prefabs`, пересобираемый в `Initialize()`; в редакторе он уже заполнен из default-списка через `OnValidate`. Проверка каталога перечисляет и списки, и кэш, поэтому подмена только `NetworkPrefabsLists` оставила бы старые 58 записей в эффективном реестре. После подмены и после восстановления вызывается `Prefabs.Initialize()`. Подмена выполняется до сборки hello и до снятия хеша конфигурации, поэтому защита `bootstrap_changed_network_start_ownership` продолжает проверять именно вмешательство bootstrap.
**Принятое последствие:** `Initialize()` подписывает `OnAdd`/`OnRemove` на списки без предварительной отписки, поэтому наш вызов плюс собственный вызов NGO при старте дают повторную подписку. Обработчики срабатывают только при изменении списка в рантайме, чего пилот не делает; пакет не правился.
**Валидация:** состав реестра вынесен в чистый `GlobalMotionNetworkContract.ValidateRegistryComposition` — отклоняются `null`-элементы, дубликаты и превышение предела; пустое объявление означает отсутствие подмены. Добавлен `ValidateGlobalRegistryComposition` — 13 чистых проверок на in-memory `NetworkConfig`/`NetworkPrefabsList`, без GameObject, NetworkManager, сцен, записи ассетов и Play Mode; проверяется и поведение NGO, на которое опирается подмена.
**Файлы:** изменены `GlobalMotionNetworkProfile.cs`, `GlobalMotionNetworkStartup.cs`, `GlobalMotionNetworkContract.cs`; новый `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalRegistryComposition.cs` с `.meta` (в этой папке метаданные скриптов исторически отслеживаются, общее правило `*.meta` не менялось). Отчёт `06F_GLOBAL_PATH_REGISTRY_SWAP.md`, roadmap и этот журнал.
**Проверки:** прогон всех валидаторов floating-origin — **16 из 16, 691 PASS / 0 FAIL** (678 прежних без изменений + 13 новых), регрессий нет. No compile errors. Фактическая подмена в реальном запуске НЕ проверялась: профиль не создан, запуск требует каталога, frames и executor. Play Mode/physics/network/native executor/screenshots/builds/auth/save access не использовались.
**Остаток:** Создать профиль с каталогом из одной Spatial-записи и ссылкой на пилотный список; scene catalog/markers/frames/native executor; выбрать пилота как PlayerPrefab и вывести legacy position services и ClientSceneLoader; три missing-компонента и несохранённое состояние Bootstrap; иерархия WorldScene_0_0; issuer/store; пользовательский Host+client gate. Global mode/world shift выключены, jitter fixed не заявляется.
**Коммит:** один code/validator/docs commit; TMP fallback, Temp-скрипты прогона, профиль, сцены, префабы и реестры исключены.

---

## Итерация от 2026-09-09 (T-FO06E)

**Задача:** Добавить BootstrapScene в Git и определить, как применять пилотный реестр.
**Versioning:** В `.gitignore` добавлены точечные исключения по полным путям для `BootstrapScene.unity` и её `.meta`; общее правило `*.unity` сохранено, `BootstrapScene (копия с компьютера DESKTOP-K00O7HK).unity` остаётся игнорируемой. Проверено `git check-ignore`.
**Поправка к 06C/06D:** формулировка «остальные префабы и сцены остаются за Lore VCS» была неточной. `git ls-files` показывает, что `WorldScene_0_0.unity` и 43 префаба (включая 20 капитанских) уже отслеживаются: правила игнорирования добавлялись позже и на tracked-файлы не действуют. Правила блокируют добавление нового контента, но часть существующего ведётся в Git. Утверждения об изоляции пилотных ассетов остаются верны.
**Несохранённая сцена:** В коммит вошла версия файла с диска, байты идентичны снимку 06A. Несохранённые изменения редактора (`isDirty=true`, зафиксировано ещё на 06A и предшествует этой работе) в коммит не входят; сцена не сохранялась, так как авторство изменений не подтверждено и сохранение — решение пользователя.
**Развилка реестра:** Эффективный реестр перед старом собирается из всех списков `NetworkPrefabsLists` плюс встроенных `Prefabs.Prefabs`, поэтому пилотный список обязан заменять default, а не добавляться. Вариант A — замена в сцене: ломает спавн всех 58 префабов в legacy-режиме, обратимо только откатом сцены. Вариант B — условная подмена в ветке, которая включается лишь при назначенном и включённом `_globalMotionProfile`: legacy сохраняется, требует правки кода и аккуратности с существующей проверкой хеша конфигурации при старте. Вариант C — отдельная пилотная bootstrap-сцена с дублированием. Рекомендован B; ни один вариант не реализован, так как выбор влияет на работоспособность текущей игры.
**Файлы:** `.gitignore`, `BootstrapScene.unity` + `.meta`, `06E_SCENE_TRACKING_AND_REGISTRY_FORK.md`, roadmap и этот журнал.
**Проверки:** No compile errors. Сцены, префабы, реестры, настройки и runtime C# не изменялись — этап касается только версионирования и анализа. Play Mode/physics/network/screenshots/builds/auth/save access не использовались.
**Остаток:** Global mode/world shift выключены, пилот не подключён. Далее: подтвердить вариант применения реестра, profile с каталогом из одной Spatial-записи и SceneLayoutDigest, scene catalog/markers/frames/native executor, вывод legacy position services, issuer/store, пользовательский Host+client gate. Jitter fixed не заявляется.
**Коммит:** один versioning/scene/docs commit; TMP fallback, Temp-скрипты, прочие сцены/префабы и DefaultNetworkPrefabs.asset исключены.

---

## Итерация от 2026-09-09 (T-FO06D)

**Задача:** Сократить реестр до минимального пилотного, чтобы проверить игрока раньше, и точно зафиксировать остаток.
**Результат:** Создан `Assets/_Project/Prefabs/FloatingOrigin/GlobalPilotNetworkPrefabs.asset` — ровно 1 запись (пилотный игрок, hash 3692800100), `Override=None`, `IsDefault=false`, ни одной ссылки из сцен. `DefaultNetworkPrefabs.asset` не изменён: 58 entries, serialized-содержимое и байты идентичны, пилот в него не утёк.
**Классификация 58 записей:** прогон реального валидатора контракта. Spatial-ready=0, NonSpatial-ready=1 (`NEWCHESTPREFAB`), требуют миграции=57, битых=0. Причины по Spatial: 54 `missing_global_motion_components_or_optin`, 2 `invalid_behaviour_count`, 2 `inactive_network_behaviour_object`. NonSpatial присваивался только при фактическом отсутствии пространственного содержимого, иначе запись отнесена к миграции.
**Структурный блокер:** `TestPlayer` и `PickupItem_Test` не имеют ни одного NetworkBehaviour; `NetworkChestContainer_Test` и `SPAWN_TEST` держат NetworkBehaviour на выключенном GameObject. Эти проверки выполняются до ветвления по роли, поэтому 4 записи не проходят ни одну роль — путь полного реестра блокирован структурно, а не только объёмом. Исправления не выполнялись.
**Остаток вне пилота:** спавн кораблей, NPC, торговых и квестовых зон, предметов, сундуков, pickup-объектов, ресурсных узлов, станций крафта и тестовых спавнеров не будет работать. Также остаются legacy ShipPositionServer/PlayerPositionServer, активный ClientSceneLoader, 3 неопознанных missing-компонента, неосмотренная WorldScene_0_0, issuer и store ownership.
**Чтобы пилот запустился:** пилотный список должен ЗАМЕНИТЬ default в BootstrapScene (эффективный реестр = все списки + встроенные записи, иначе станет 59 и каталог обязан описывать все 59); затем profile с каталогом из одной Spatial-записи и корректным SceneLayoutDigest, scene catalog/markers/frames/native executor, выбор пилота как PlayerPrefab, вывод legacy services, issuer/store и пользовательский Host+client gate.
**Файлы:** пилотный список + `.meta`, `.gitignore` (исключение расширено на `*.asset.meta` в пилотной папке для стабильных GUID), `06D_PILOT_REGISTRY_AND_REMAINDER.md`, `06D_REGISTRY_CLASSIFICATION.json`, `tools/AuditFo06DRegistryClassification.cs`, roadmap и этот журнал.
**Проверки:** аудит не изменил default-реестр (содержимое и байты); после создания списка перепроверены запись/override/IsDefault/hash и неизменность default-реестра; `git check-ignore` — `.meta` пилотного списка отслеживается, `NetworkPlayer.prefab.meta` по-прежнему игнорируется. No compile errors. Play Mode/physics/network/native executor/screenshots/builds/auth/save access не использовались.
**Остаток:** Global mode/world shift выключены, пилот не подключён, jitter fixed не заявляется.
**Коммит:** один asset/versioning/results/docs commit; TMP fallback, Temp-скрипты, DefaultNetworkPrefabs.asset, canonical префаб и сцены исключены.

---

## Итерация от 2026-09-09 (T-FO06C)

**Задача:** Сделать пилотный префаб floating-origin отслеживаемым в Git по указанию пользователя.
**Результат:** Общее правило `*.prefab` из блока Lore VCS сохранено; в конец `.gitignore` добавлено узкое отрицание для `Assets/_Project/Prefabs/FloatingOrigin` — сам префаб, его `.meta` и `.meta` папки. Метаданные включены осознанно: без них GUID нестабилен при клонировании. Глобальное снятие правила отклонено, так как добавило бы в Git все префабы проекта (корабли, NPC, зоны) и конфликтовало с Lore VCS. Отрицания размещены после правил `*.prefab` и `*.meta`, иначе не срабатывают. Сам `.gitignore` перечисляет себя, но остаётся tracked, поэтому правка коммитится.
**Проверки:** `git check-ignore -v` — пилотный префаб и оба `.meta` отслеживаются; `Assets/_Project/Prefabs/NetworkPlayer.prefab` и `BootstrapScene.unity` по-прежнему игнорируются. Повторная read-only верификация после правки: Spatial contract PASS, 6 NetworkBehaviour, пять NO flags = false, canonical остался legacy, 8 protected файлов побайтово равны 06A, автогенерация off, registry=58, пилот не зарегистрирован и не выбран. No compile errors. Play Mode/physics/network/screenshots/builds не запускались.
**Файлы:** `.gitignore`, пилотный префаб + `.meta`, `.meta` папки, `06C_PILOT_PREFAB_TRACKING.md`, уточнение §6 в `06B_PILOT_PLAYER_PREFAB.md`, roadmap и этот журнал.
**Остаток:** Изменение касается только версионирования; пилот не активирован, global mode/world shift выключены. Далее: классификация profile/catalog (эффективный registry должен точно совпадать с classified catalog — это все 58+ записей, не только игрок), prepared frames/markers/native executor, dirty Bootstrap с legacy position services/ClientSceneLoader/3 missing scripts, native audit WorldScene_0_0, issuer/store. Jitter fixed не заявляется.
**Коммит:** один commit versioning/asset/docs; TMP fallback, Temp-скрипты, DefaultNetworkPrefabs.asset, canonical префаб и сцены исключены.

---

## Итерация от 2026-09-09 (T-FO06B)

**Задача:** Перевести регистрацию сетевых префабов в явный режим и создать изолированный пилотный префаб игрока, не активируя global mode.
**Registration:** `GenerateDefaultNetworkPrefabs=true → false`, персистится в новом `ProjectSettings/NetcodeForGameObjects.asset` (Git его не игнорирует). `DefaultNetworkPrefabs.asset` не изменён: 58 entries, serialized-содержимое, bytes и meta идентичны, canonical player остался в списке. Список продолжает использоваться через NetworkConfig; отключён только AssetPostprocessor. Следствие: новые сетевые префабы требуют явной регистрации, а автоудаление записей больше не работает.
**Pilot prefab:** `Assets/_Project/Prefabs/FloatingOrigin/NetworkPlayer_GlobalPilot.prefab` создан независимой копией, а не variant — override мог бы вернуть удалённый NetworkTransform. Удалён NetworkTransform, добавлены PlayerAttacker, PlayerTarget, GlobalMotionReplicator и GlobalMotionPoseAdapter с `_coordinatesRequired=true`; SynchronizeTransform/AutoObjectParentSync/SceneMigrationSynchronization выставлены false, остальные два флага перепроверены. Порядок NetworkBehaviour (6) одинаков у сервера и клиентов, так как это один asset.
**Уточнение 06A:** ValidateLayout для Spatial требует **пятое** условие — baked PlayerAttacker/PlayerTarget; это совпадает с существующей ошибкой NetworkPlayer для global-игрока. Skill-компоненты, добавляемые owner-only в рантайме, — обычные MonoBehaviour и на порядок NetworkBehaviour не влияют.
**Файлы:** `06B_PILOT_PLAYER_PREFAB.md`, `06B_PILOT_PLAYER_PREFAB.json`, `tools/VerifyFo06BPilotPrefab.cs`, `ProjectSettings/NetcodeForGameObjects.asset`, roadmap и этот журнал. Runtime C# проекта не менялся.
**Проверки:** Spatial contract PASS (features включают Adapter/Replicator/CoordinatesRequired/PlayerAttacker/PlayerTarget), pilot hash `3692800100` ≠ canonical `186599647`, у пилота нет stock writers/nested NO/body/joint/nav/2D и лишних participants, canonical остался legacy, 8 protected файлов побайтово равны committed 06A baseline, автогенерация off, registry=58, pilot не зарегистрирован, выбранный PlayerPrefab по-прежнему canonical. No compile errors; 678 pure checks E не перезапускались. No Play Mode/physics/network/screenshots/builds/auth/save access.
**Остаток:** Пилот попадает под `.gitignore` `*.prefab`, существует только локально — принудительная публикация не выполнялась и требует решения. Далее: классификация profile/catalog (эффективный registry должен точно совпадать с classified catalog), prepared frames/markers/native executor, dirty Bootstrap с legacy position services/ClientSceneLoader/3 missing scripts, native audit WorldScene_0_0, issuer/store. Global mode/world shift выключены, jitter fixed не заявляется.
**Коммит:** один docs/results/tool/settings commit; пилотный префаб, TMP fallback, Temp-скрипты, DefaultNetworkPrefabs.asset и сцены исключены.

---

## Итерация от 2026-09-09 (T-FO06A)

**Задача:** Завершить read-only preflight конкретного pilot scope после E, не включая global mode и не меняя пользовательские assets/settings.
**Результат:** Проверены actual NetworkManager selection и canonical NetworkPlayer, загруженная Bootstrap, NGO default registry/settings и WorldScene_0_0 asset dependencies. Найдены 4 группы player blockers: отсутствуют replicator/opt-in adapter, присутствует stock NetworkTransform, требуются global-only NO flag overrides. CC параметры, hierarchy/NetworkBehaviour order и visual references сохранены в JSON. Bootstrap dirty=true, 56 roots, 3 missing component entries с UNRESOLVED identity, enabled legacy position services и ClientSceneLoader; ничего не удалено. WorldScene hierarchy не осмотрена, прежний полный H census не закрыт.
**Registration boundary:** GenerateDefaultNetworkPrefabs=true, active default list=58 entries. Установленный NGO processor добавляет любой импортированный prefab с root NetworkObject независимо от папки: отдельная PilotAssets не обеспечивает изоляцию. Registration сама не означает spawn/global activation. Настройка и список не изменены; proposed явная регистрация с отключением auto-generation требует отдельного подтверждения, поскольку меняет добавление будущих сетевых prefab.
**Файлы:** `docs/world/floatingorigin/06A_PILOT_SCOPE_PREFLIGHT.md`, `06A_PILOT_SCOPE_BASELINE.json`, `tools/AuditFo06APilot.cs` вне Assets, roadmap и этот журнал. Runtime C# проекта не менялся; Temp runner в коммит не входит.
**Проверки:** Сохранённый read-only audit успешно выполнен внутри Editor, nested JSON evidence прошёл round-trip. Три integrity assertions PASS: loaded scene/hierarchy/dirty fingerprint; полное serialized registry и setting/dirty; SHA256 восьми protected файлов (player/Bootstrap/World/registry + meta). No compile errors. Исторические 678 pure checks E не перезапускались и не выдаются за новую проверку. No scene open/save/preview, prefab/GameObject creation, Play Mode/screenshots/physics/network/builds/auth или actual save access.
**Остаток:** Pilot configuration BLOCKED, global mode/world shift выключены. Согласовать registration policy → isolated player variant/pilot list → dirty Bootstrap/missing scripts/legacy service ownership → native WorldScene/catalog/frames/physics → issuer/store/config → пользовательский Host+client acceptance. Полные T-FO03–09 не закрыты, jitter fixed не заявляется.
**Коммит:** один audit/results/docs commit; TMP fallback, Temp runner, engine assets/settings/packages и исторические отчёты исключены.

---

## Итерация от 2026-09-09 (T-FO05E)

**Задача:** Связать подготовленные D/G/C/B с actual NMC global-session lifecycle без активации в текущей игре и без fake account identity.
**Результат:** GlobalMotionSessionCoordinator принимает explicit prepared frames/repository/timing/trusted Host policy, конфигурирует D перед существующим startup gate, принимает session-token + actual NetworkClient trusted receipts и откладывает identity/plans до World/frame readiness. Проверяются role, source ownership, уникальный PlayerId, текущая connection и confirmed PlayerObject/spawn lifetime. Account provider в исследованном пути не подтверждён (inconclusive); approval/72-byte hello не заменяются и не объявляются auth.
**Persistence/stop:** C/B checkpoint по расписанию только для полного verified/confirmed roster, backoff при неподготовленном capture, Applied-only success и latched write fault без automatic retry/quarantine. NMC deliberate stop/reconnect/restart требуют checkpoint до Shutdown либо явного abandon API; no-live-player stop не выдумывает final snapshot. Emergency/transport teardown отмечается unplanned. Individual unexpected-disconnect final-save и same-connection respawn ещё открыты.
**Legacy/UI isolation:** Global start блокируется при любых loaded ShipPositionServer/PlayerPositionServer, даже disabled: ShipPositionServer подписывается в Awake. Компоненты не удалялись; legacy-файлы не менялись. NMC global paths пропускают old Prepare/SaveNow/ClientSceneLoader reset, global NetworkPlayer рано выходит из legacy restore coroutine. Отказ checkpoint вызывает отдельный onBlocked; EscMenu сбрасывает exit-progress и открывает существующее меню, без новой layout/localization. Global teardown timeout не вызывает false success.
**Файлы:** новые GlobalSessionPersistencePolicy.cs, GlobalMotionSessionCoordinator.cs, Editor ValidateGlobalSessionOrchestration.cs и 3 meta. Точечно изменены NetworkManagerController.cs, GlobalMotionPlayerBootstrap.cs, GlobalMotionCheckpointSpawnSource.cs, NetworkPlayer.cs и EscMenuWindow.cs. Report `05E_SESSION_ORCHESTRATION.md`, JSON, roadmap и этот журнал.
**Проверки:** No compile errors; **58 E + 620 прежних = 678 pure PASS / 0 FAIL**, после final teardown guard повторены. Pure policies/schedule/ref-token/role/stop и actual C/B с memory storage; compiled native/menu seams только inspected. Actual E/NMC/auth/GUI/NGO/disk/native readiness, реальные saves, сцены, GameObjects, Play Mode, physics, network, builds/screenshots не вызывались. Read-only prefab guard: 58 candidates; opt-in/profile/loaded profile/adapters/markers/executors/source/session=0. Wire F005 и A/B formats сохранены.
**Остаток:** Код orchestration готов, actual issuer/config/store ownership и pilot content/catalog/markers/frames/prefab/profile не подготовлены. Native disk/readiness/GUI/Host+client acceptance остаётся пользовательским. Оценка D — ориентир, не автоматический процент/обратный счётчик; полные T-FO04–09 и semantic T-FO03 открыты, global mode/world shift выключены, jitter fixed не заявляется.
**Коммит:** один code/meta/results/docs commit; TMP fallback, Temp runner, historical A–D reports/JSON, legacy save files, scene/prefab/profile/catalog и packages исключены.

---

## Итерация от 2026-09-09 (T-FO05D)

**Задача:** Реализовать explicit pre-spawn identity/restore plans и concrete source G; после этапа оценить оставшуюся интеграцию и тесты.
**Результат:** GlobalPlayerSpawnPlanResolver + GlobalMotionCheckpointSpawnSource реально реализуют G interface для fixed prepared frames. Configure до старта требует actual scene/physics definitions и explicit replica frame; actual I.ValidatePreparation остаётся обязательным. После connection/World start trusted caller назначает stable PlayerId actual NetworkClient reference/session/run, затем готовит checkpoint либо явно заданный first-spawn с pose/rules/frame/nonce/deadline. Нет account ID из clientId, implicit zero или nearest frame; ship/out-of-frame/unknown checkpoint без explicit first-spawn блокируются.
**Интеграционный код:** G factory guard до instantiate, после Awake/OnEnable до SpawnAsPlayerObject, confirm actual initial-ready player и handoff identity в C; original source/client/queue/nonce проверяются. Новое поле ReservationId — только server-memory plan, не wire/save. B readonly IsObservationCurrent проверяет raw published lineage без lease через NGO callbacks. Source не подключает startup/auth/loading/save schedule самостоятельно.
**Исправления review:** C.TryRetire немедленно запрещает доступ при retirement внутри readiness callback и откладывает dictionary cleanup до unwind; D.Clear не вызывает throwing busy Dispose. Cancel не отзывает identity Completed player. Disconnect observer не удаляет still-live/ref-matching peer по позднему ID-only сигналу; stale cleanup выполняется до capacity check. Native partial spawn failure требует halt/despawn/session shutdown, а не заявления об атомарном rollback.
**Файлы:** новые GlobalPlayerSpawnPlanResolver.cs, GlobalMotionCheckpointSpawnSource.cs, Editor ValidateGlobalCheckpointSpawn.cs и 3 Unity-generated meta. Изменены GlobalMotionSpawnContracts.cs, GlobalMotionPlayerBootstrap.cs, GlobalPlayerCheckpointRepository.cs и GlobalMotionPlayerCheckpointSource.cs. Отчёт/оценка `docs/world/floatingorigin/05D_CHECKPOINT_SPAWN_SOURCE.md`, JSON, roadmap, этот журнал.
**Проверки:** No compile errors; **60 D + 560 прежних = 620 pure PASS / 0 FAIL**. Pure lookup/projection/pose/rules/nonce/deadline/cancel policy, actual B repository с memory storage и fake-interface guard dispatch. Native Mono sources, actual identity/NGO/CC/disposal, disk/crash/network/IL2CPP UNTESTED. Guard: 58 prefab candidates; opt-in/profile/loaded profiles/adapters/markers/executors/checkpointSources=0. Ни GameObjects, ни сцены/префабы, реальные saves, Play Mode, physics, networking, builds или screenshots не использовались.
**Остаток:** Concrete fixed-frame G source теперь есть, но actual auth input (поиск inconclusive), orchestration/configuration, content/catalog/frame/prefab migration и native save lifecycle отсутствуют. Полные T-FO04–09 и semantic T-FO03 не закрыты. Оценка после D: 4–6 этапов до узкого fixed-frame Host+client прогона; 8–12 до первого реального rebase; 20–35 итераций по 10 крупным блокам до полной интеграции плюс ориентировочно 2–3 пользовательских тестовых цикла. Рубежи включают предыдущие, не суммируются; unknown native/scene scope может увеличить оценку. World shift/global mode выключены, jitter fixed не заявляется.
**Коммит:** один code/meta/results/docs commit, без TMP fallback, Temp runner, historical A/B/C report/JSON, scenes/prefabs/profile/catalog или package changes.

---

## Итерация от 2026-09-09 (T-FO05C)

**Задача:** Подготовить executable authoritative global player capture/merge и live guard перед B publication, не включая save/load в игре.
**Результат:** GlobalMotionPlayerCheckpointSource читает только latest server-accepted WORLD motion, проверяет полный connected-player roster и выдаёт ephemeral snapshots по explicit trusted stable identity leases. Lease привязана к реальным NetworkClient/PlayerObject refs и session/run/spawn; native source только на World Unity thread. Новые readonly World/Replicator APIs не меняют wire, sequence или Transform. Ship/ParentLocal/unmapped/unready players блокируют весь capture, не пропускаются.
**Evidence/liveness:** Instance-issued snapshots (weak table), bounded freshness, exact full binding/owner/identity lease/roster. Новая обычная accepted motion допустима при монотонных seq/time — сохраняется исходный свежий point-in-time. Same-sequence rewrite, teleport/authority/respawn/reconnect/expiry отвергаются. Final capture pass без participant callbacks выявляет изменения во время обхода readiness.
**Merge/commit:** Offline записи сохраняются, active IDs обновляются по global point и trusted caller UTC timestamp; clock regression не клэмпится. Single-use prepared batches, B CAS original observation и optional synchronous publicationGuard до staging и перед publish с raw-state recheck. Pending после позднего отказа явно возвращается без авто-cleanup/retry; escaped storage failure после входа не маскируется как NotApplied. Не вызываются legacy restore/Transform teleport, реальные files или auto-save loop.
**Файлы:** новые GlobalPlayerCaptureContracts.cs, GlobalMotionPlayerCheckpointSource.cs, GlobalPlayerCheckpointCapture.cs и Editor ValidateGlobalCheckpointCapture.cs, четыре Unity-generated meta. Точечно изменены GlobalMotionWorld, GlobalMotionReplicator и GlobalPlayerCheckpointRepository; A/B schemas и F005 protocol сохранены. C report/validation JSON, roadmap и этот журнал.
**Проверки:** compile PASS; **58 capture/merge/guard + 502 прежних = 560 pure PASS / 0 FAIL**. Контролируемый source, pure GlobalMotionAdmission/policy и реальный B repository against in-memory storage: ownership/freshness/sequence/identity/scope guards, offline retention, non-starvation при движении, staged expiry/teleport, explicit pending quarantine, CAS/single-use/re-entrancy/thread cases. Compiled native seams только inspected, реальные NGO actors/source/disk не запускались.
**Границы:** auth mapping до spawn и genuine G provider/restore-plan не реализованы; поиск отдельного account provider в исследованном пути inconclusive. Ship/ParentLocal/NPC/RPC, disconnect final-save, native disk/crash/network/IL2CPP и scheduling/performance acceptance открыты. Guard повторно: 58 candidates, opt-in/profile/loaded profiles/adapters/markers/executors=0. No GameObjects/Play Mode/physics/network/screenshots/builds или actual save access. Global mode/world shift выключены, jitter fixed не заявляется.
**Коммит:** один commit source/meta/results/docs. Temp/Aura runners и несвязанный LiberationSans fallback исключены; historical A/B/I reports/JSON не переписывались.

---

## Итерация от 2026-09-09 (T-FO05B)

**Задача:** Реализовать отдельный transactional global player checkpoint repository с backup/recovery, не подключая его к работающим saves и source G.
**Результат:** Immutable полный player snapshot с StoreId/revision/fresh commit/parent IDs и canonical UTF8 envelope поверх frozen A v1 records. Repository-instance observation fingerprint связывает primary/backup/pending bytes; cooperative lease сериализует чтение/публикацию. Нет persisted runtime frame/NGO ids, default save path или auth inference.
**Native adapter:** DirectoryGlobalPlayerCheckpointStorage требует явный canonical absolute local directory, использует фиксированные non-legacy filenames, FileShare.None lock, CreateNew pending + Flush(true), File.Replace с previous backup либо File.Move при первой записи. Нет File.Copy overwrite/delete-before-move fallback. Permission/IO errors не означают Empty; unknown/future/foreign schema и broken backup lineage блокируются. Native adapter фактически не вызывался.
**Recovery/guards:** Backup только как explicit RecoveryCandidate, не автоматическая загрузка; recovery сохраняет known-good backup и corrupt primary bytes в quarantine, mint-ит fresh CommitId против ABA. Pending никогда не авто-promote-ится, только явный byte-verified quarantine. После exception результат публикации перепроверяется; Applied/NotApplied/Conflict/Unavailable/Indeterminate/RecoveryRequired не маскируют partial/uncertain state. Missing offline players требуют explicit removal authorization, older timestamps отвергаются.
**Файлы:** GlobalPlayerCheckpointSnapshot.cs, GlobalPlayerCheckpointStorage.cs, GlobalPlayerCheckpointRepository.cs; Editor ValidateGlobalCheckpointTransactions.cs и четыре Unity-generated script meta. 05B_CHECKPOINT_TRANSACTIONS.md / 05B_STATIC_VALIDATION.json, roadmap и существующий журнал. A formats/legacy repository/current save-load и прочий runtime не изменялись.
**Проверки:** compile PASS; **68 transaction-model + 434 прежних = 502 pure PASS / 0 FAIL**. Golden envelope, immutable/sorted scope, staged partial/corrupt writes, exceptions before/after publication/quarantine, broken backup/head, unsupported replace, lost read access, stale/cooperative/reentrant writers, explicit recovery/ABA, offline/timestamp guards. Всё на in-memory storage model; не доказательство native disk crash atomicity.
**Границы:** user save data не читались/не писались, реальные backups не создавались. Native FS/Replace/Flush/locking/power-loss/IL2CPP acceptance, authoritative collector/merge, stable identity/auth mapping, G spawn source и ship/RPC migration открыты. Нет directory fsync/гарантии всех FS/cloud mounts или универсального recovery любых blocked файлов; quarantines не очищаются автоматически. No Play Mode/GameObjects/network/physics/screenshots/builds. Guard: 58 candidates, opt-in/profile/loaded profiles/adapters/markers/executors=0. Global mode/world shift выключены, jitter fixed не заявляется.
**Коммит:** один коммит code/meta/results/docs; Temp/Aura runners и LiberationSans fallback исключены. Исторические A/I/H reports/JSON сохранены.

---

## Итерация от 2026-09-09 (T-FO05A)

**Задача:** Подготовить безопасный global player position persistence контракт как зависимость G source, без активации save/load миграции и пересечения runtime gate T-FO04.
**Исходная граница:** PlayerPositionSaveData сохраняет float px/py/pz и NGO clientId в общем ShipPositions.json с ships. PlayerPositionServer восстанавливает по clientId, repository пишет через JsonUtility + File.WriteAllText. Постоянная account identity в исследованном пути не подтверждена; нет оснований сохранять runtime frameId или считать clientId устойчивым ключом. Старый DTO/repository/collector/restore не изменялись.
**Результат:** GlobalPlayerPositionRecord (immutable global point/persistent ID/ship affinity/timestamp); fileless GlobalPlayerPositionCodec с отдельным schema v1, invariant round-trip double strings, typed SHA256 и exact canonical JSON validation. Missing/unknown/duplicate/malformed/default inputs отклоняются. Checksum не является authentication. Persisted frame/origin/NGO ids отсутствуют, нулевая точка возможна только как явно предоставленные данные.
**Legacy import:** LegacyPlayerPositionImport создаёт all-player draft только для текущего известного compact JsonUtility wrapper. Требуются digest конкретного input text, полное взаимно-однозначное identity сопоставление и reviewed absolute либо explicit valid local-frame provenance. Нельзя угадать origin, восстановить потерянную float precision или принять новый clientId за identity. Ships не конвертируются/не отбрасываются; весь supplied text удерживается, но это НЕ disk backup. Older/pretty/reordered/extended layouts fail-closed; ошибка одной записи не публикует частичный результат.
**Файлы:** три новых runtime helper в Scripts/World/FloatingOrigin/Persistence, Editor ValidateGlobalPlayerPersistence, четыре script meta + folder meta; 05A_PLAYER_GLOBAL_PERSISTENCE.md, 05A_STATIC_VALIDATION.json; roadmap и этот журнал. Другие runtime C#, scenes/prefabs/assets/packages не изменялись.
**Проверки:** compile PASS; **69 persistence + 365 прежних = 434 pure PASS / 0 FAIL**. Frozen v1 JSON/checksum и known legacy fixture, double extremes/100 generated points, independent frames/locale, integrity/shape/size bounds, identity/provenance/timestamp guards и unchanged legacy DTO. Всё выполнено в памяти; настоящий persistentDataPath/ShipPositions.json/repository не читались и не вызывались. Guard: 58 candidates, opt-in/profile assets/loaded profiles/adapters/markers/executors=0.
**Границы:** нет transactional storage/backup/recovery, auth mapping, native restore/checkpoint collection или genuine source G; ships/RPC и дальнейшие native bridges открыты. Нельзя записывать player-only draft поверх unified legacy file. Без Play Mode, сетевых сессий, GameObject/physics тестов, screenshots и builds; actual save/reconnect/runtime UNTESTED. NGO protocol остаётся 0xF005, legacy=0; global mode/world shift выключены, jitter fixed не заявляется.
**Коммит:** один коммит кода/meta/результатов/документации. Temp/Aura runners и несвязанный LiberationSans fallback исключены; исторические I/H/G reports и JSON не переписываются.

---

## Итерация от 2026-09-09 (T-FO04I)

**Задача:** Реализовать ограниченный native scene-source binding/executor поверх H ledger, не активируя неподготовленную игру.
**Результат:** GlobalSceneSourceMarker хранит baked identity/frame/activation intent; GlobalSceneNativeExecutor проверяет каждый catalog root/NetworkObject и полный preloaded initial scene set. До NGO Start размещается только уже inactive static content по явной GlobalPosition; server Spawn NONSPATIAL scene services выполняется после native sweep с receipts после факта. Клиент включает prepared sources в OnClientStarted до NGO lookup; server public Additive synchronization сохраняет prepared scene instances. Remote approval и G player spawn ждут scene receipts; host-local approval не блокируется циклом до OnServerStarted. Protocol=0xF005, legacy=0 не изменён.
**Retirement/guards:** CanRecordRetired — read-only preflight без потребления receipt. Local child-first Despawn(false)/deactivation → receipt; unknown runtime roots/NetworkObject descendants/persistent infrastructure блокируют retire. Explicit activation, enabled/inactive source, parent/frame/scene checks и post-native callback shutdown guards. Initial receipt timeout=60s. Rollback transform только до networking, для inactive unchanged identity; partial native failure означает fault/stop, не фиктивный atomic rollback.
**Файлы:** новые GlobalSceneSourceMarker.cs (включая pure policy/admission contract), GlobalSceneNativeExecutor.cs, Editor ValidateGlobalSceneExecution.cs и три Unity-generated meta; изменены GlobalMotionPlayerBootstrap/NetworkStartup/NetworkContract, GlobalSceneLifecycleLedger, исторический H validator. Добавлены I report и два JSON, обновлены roadmap и этот журнал.
**Проверки:** compile PASS; фактически выполнено **31 I + 56 H + 44 G + 40 hierarchy + 48 startup + 26 actor + 32 application + 32 transport + 33 protocol + 23 foundation = 365 pure PASS / 0 FAIL**. В static review исправлены client inactive/IsSpawned lookup deadlock и Single-mode reload hazard. Эти проверки НЕ выполняли native executor operations, не проверяли реальный NGO lifecycle, physics или gameplay.
**Аудит/блокеры:** 58 prefab candidates, opt-in/profile assets/loaded profiles/adapters/source markers/scene executors=0; 26 scene candidates, loaded/dirty=1, uninspected=25, 61 Unreviewed observations, catalog assets=0. Прежние missing-component subtree diagnostics Inventory, Inventory/[ShipKeyServer], Toasts_and_meta не изменялись; сцены не загружались/не сохранялись.
**Границы:** только inactive static content и nonspatial scene services. Spatial scene actors, bodies/nav/CC, replacements/exclusions, DDOL, pool/streaming/distributed unload/recovery и genuine prepared-content/global-persistence source ещё не реализованы. Baking/назначение markers/catalog/profile не выполнены. Без Play Mode, игровых сетевых сессий, тестовых GameObject, physics simulation и screenshots. Global mode/world shift выключены; полный T-FO04 и jitter fix не заявляются.
**Коммит:** один коммит кода/meta/результатов/документации без собственного хеша отдельным коммитом. Temp runner и несвязанный LiberationSans fallback исключены; H/G исторические отчёты и JSON сохранены.

---

## Итерация от 2026-09-09 (T-FO04H)

**Задача:** Подготовить reviewed scene catalog и lifecycle сценовых/дочерних объектов без активации native миграции.
**Результат:** GlobalSceneCatalogCompiler проверяет замкнутость заявленного scene/observation/review набора, координатную семантику, authored parent graph, replacement/exclusion; deterministic SHA256 и immutable ordered plan. Profile/hello требуют computed catalog digest = declared digest, replacement prefab hash/role сверяются с классификацией. Protocol=0xF004, G hash-only global контракт несовместим; legacy=0 сохраняется.
**Lifecycle:** pure receipt ledger с уникальными ledger/load generations, same-parent/frame registration, duplicate/stale network identity rejection и отдельными registration tokens также для non-network content. Child-first cleanup/exclusions, indexed child lookup, no silent clear of live/unseen sources. Fault остаётся fail-closed до внешнего recovery. Это НЕ native Spawn/Despawn/SetParent/scene loader и НЕ readiness certificate.
**Файлы:** существующая untracked GlobalMotionSceneCatalog.cs сохранена без переписывания; новые GlobalSceneCatalogCompiler.cs, GlobalSceneLifecycleLedger.cs, Editor AuditGlobalSceneCatalog.cs и ValidateGlobalSceneCatalog.cs; пять Unity-generated meta. Изменены profile/PrefabInspector/NetworkContract, исторический G validator, roadmap и журнал; добавлены H report и два generated JSON.
**Проверки:** compile PASS; реально выполнены **56 catalog/lifecycle + 44 spawn + 40 hierarchy + 48 startup + 26 actor + 32 application + 32 transport + 33 protocol + 23 foundation = 334 pure PASS / 0 FAIL**. Повторный prefab guard: 58 candidates, opt-in/profile assets/loaded profiles/adapters=0.
**Реальные ограничения аудита:** 26 сцен-кандидатов, inspected=1 (dirty), uninspected=25, observations=61 (все draft entries Unreviewed), catalog assets=0. Missing-component diagnostics в трёх пересекающихся/отдельных поддеревьях: Inventory, Inventory/[ShipKeyServer], Toasts_and_meta; это не обязательно три уникальных скрипта. Находки не исправлялись, dirty scene не сохранялась, неизвестные сцены не загружались. Реальный каталог не утверждён.
**Границы:** native NGO in-scene sweep происходит до OnServerStarted; следующий executor должен контролировать pre-start placement, а не только поздний callback. Runtime binding/baked scene IDs, native bridges, pools и full source provider ещё не реализованы. Scene/prefab/profile activation, Play Mode, physics simulation, сетевые сессии и screenshots не выполнялись; world shift выключен, jitter fixed не заявляется.
**Коммит:** один коммит source/meta/результатов/документации; без собственного хеша отдельным коммитом. Temp runner, LiberationSans fallback и исторические G/F artifacts не включаются/не переписываются.

---

## Итерация от 2026-09-09 (T-FO04G)

**Задача:** Реализовать ограниченный concrete player spawn bootstrap и initial local placement, не активируя неполную миграцию.
**Результат:** GlobalMotionPlayerBootstrap + startup installation/release; approved-peer tickets с epoch/serial, bounded queue, registration подготовленных frames после World.IsRunning; NGO typed global seed до instantiation; local scene/pose и initial CC hold до Awake; PostSpawn Bind → first World baseline → exact-binding initial release → ACK. Seed не передаёт origin/frame ID клиента, обновляется на network ticks для late join. Protocol=0xF003, F/E global peers несовместимы; legacy=0 сохраняется.
**Guards:** только enabled root NetworkPlayer/CC, без stock NT даже disabled, bodies/nav/joints/других colliders и дополнительных native participants; server initial World spawn синхронный. Frame lease не пересоздаётся молча; remote plans требуют game rules; foreign handler не заменяется при установке. Unspawned failures/Despawn/Release/OnDestroy очищают bookkeeping. Ошибки initial lifecycle приводят к fail-closed shutdown, не к фиктивному игроку. HP/velocities/input intent/docking/Animator не сбрасываются; SetInputEnabled не используется как coordinate pause.
**Изменения:** новые GlobalMotionSpawnContracts.cs, GlobalMotionPlayerBootstrap.cs, Editor ValidateGlobalMotionSpawn.cs и три Unity-generated meta; NetworkPlayer, GlobalMotionNetworkStartup/World/Replicator/NetworkContract и hierarchy validator; G report/JSON, roadmap и этот журнал.
**Проверки:** исправлены Scene namespace collision и только Editor serializer accessibility/definite-assignment ошибки. Compile PASS; фактически выполнены **44 spawn + 40 hierarchy + 48 startup + 26 actor + 32 application + 32 transport + 33 protocol + 23 foundation = 278 pure PASS / 0 FAIL**. Повторный audit: 58 candidates, opt-in=0/profile assets=0/loaded enabled profiles и adapters=0. Без Play Mode, тестовых GameObject, physics, реальных сетевых сессий и screenshots; runtime UNTESTED.
**Границы:** реализация IGlobalMotionPlayerSpawnSource отсутствует намеренно: prepared content/global persistence/AOI/scene coverage должны быть настоящими, startup без них блокируется. Legacy ClientSceneLoader должен быть заменён внешним content bridge, здесь не отключается. General scene-object/child lifecycle, pools, physics/nav/ship bridges и actual late join/reconnect ещё не завершены. Scene/prefab/profile activation и world shift не выполнялись; полный T-FO04/jitter fix не заявляются.
**Коммит:** один коммит кода/meta/результатов/документации, без собственного хеша отдельным коммитом. Исторические E/F artifacts сохраняются; Temp runner и несвязанный LiberationSans fallback не включаются.

---

## Итерация от 2026-09-09 (T-FO04F)

**Задача:** Подключить limited custom parent/unparent placement к новым global baselines, не активируя неподготовленные игровые объекты.
**Результат:** GlobalMotionHierarchy pure policy; server candidate preflight до InstallServerControl; parent resolve по session/object/spawn + same frame/scene + ready/no-cycle; SetParent(false) и явная pose только при новом binding до cache callbacks/ACK. World detach использует GlobalPosition, а не старый local Vector3. Same-binding drift не исправляется reparent на каждом sample.
**Guards:** Rigidbody/joints, произвольные colliders/2D, enabled NavMeshAgent и cross-scene/frame changes блокируются. Root CC допускается при unit-scale parent с восстановлением enabled. Не переписываются velocities/HP/docking/Animator; native hierarchy/physics rollback отсутствует. Ошибка после записи → Faulted/revoke/Stop при живой сети, требуется внешний recovery. Global protocol поднят до 0xF002, F000–F0FF reserved; legacy=0 не меняется.
**Изменения:** GlobalMotionHierarchy.cs, Editor ValidateGlobalMotionHierarchy.cs и два Unity-generated meta; GlobalMotionPoseAdapter, GlobalMotionReplicator, GlobalMotionWorld, GlobalMotionNetworkContract, NetworkManagerController; F report/validation JSON, roadmap и журнал.
**Проверки:** после исправления CS1729 только в новом validator compile PASS (pose получается через public buffer без расширения production API). Финальный source review пройден. Реально выполнены **40 hierarchy + 48 startup + 26 actor + 32 application + 32 transport + 33 protocol + 23 foundation = 234 pure PASS / 0 FAIL**. Повторный asset guard: 58 candidates, opt-in=0/profile assets=0/loaded enabled profiles и adapters=0. Play Mode, GameObject-тесты, native physics/network и screenshots не запускались; runtime UNTESTED.
**Границы:** сцены/префабы/профиль не изменялись, world shift выключен. NPC/crew/player gameplay parenting пока не перенаправлен; concrete spawn/bootstrap/initial placement, child lifecycle и native bridges T-FO05–08 ещё обязательны. Полный T-FO04 и jitter fix не заявляются.
**Коммит:** один коммит кода/meta/документации, без отдельного собственного хеша. E artifacts, Temp runner и несвязанный LiberationSans fallback не изменяются/не включаются.

---

## Итерация от 2026-09-09 (T-FO04E)

**Задача:** Завершить dormant startup/layout/spawn/parent contracts без активации неполной координатной миграции.
**Результат:** Канонический SHA256 prefab catalog с выбранным PlayerPrefab и порядком NB, strict 72-byte hello; opt-in profile class (asset не создан), read-only metadata preflight, per-manager approval gate и IGlobalMotionSpawnBootstrap. Startup не перезаписывает native hash/config поля, чужой callback или непустой payload. Approval не создаёт legacy player автоматически; concrete global placement/spawn/parenting ещё не реализованы.
**Guards:** NetworkManagerController проверяет контракт до всех трёх Start; adapter Bind требует startup gate и отключённые native spawn/parent flags; global player не добавляет combat NB поздно; legacy ScenePlacedObjectSpawner уступает активной global session provider. При unassigned/disabled profile сохраняется legacy ветка. ValidateNetworkStart — read-only контракт уже подготовленного мира, не native freeze/loader.
**Изменения:** четыре новых runtime source GlobalMotionNetworkContract/Profile/PrefabInspector/NetworkStartup; два новых Editor source ValidateGlobalMotionNetworkContracts и AuditGlobalMotionPrefabContracts; шесть Unity-generated meta; четыре существующих source (NetworkManagerController, NetworkPlayer, GlobalMotionPoseAdapter, ScenePlacedObjectSpawner); `04E_NETWORK_STARTUP_CONTRACTS.md`, два generated JSON, roadmap и этот журнал.
**Проверки:** compile PASS; реально выполнены **48 startup + 26 actor + 32 application + 32 transport + 33 protocol + 23 foundation = 194 pure PASS / 0 FAIL**. Audit: один prefab list, 58 candidate prefabs, opt-in candidates=0, profile assets=0, loaded enabled profiles/adapters=0. Проверки не создавали тестовых GameObject и не выполняли Play Mode/physics/network/screenshots. Live callbacks, runtime/gameplay и performance UNTESTED.
**Границы:** текущие scenes/prefabs не редактировались, world shift выключен; scene digest — заявленный будущий manifest, не доказанная полнота сцен. Concrete spawn/parent/native bridges и T-FO05–08 ещё обязательны. T-FO04 в целом не завершён; jitter fixed не заявляется.
**Коммит:** один коммит кода, meta, audit и документации; временный Temp runner и несвязанный LiberationSans fallback не включать. Собственный хеш отдельным коммитом не фиксируется.

---

## Итерация от 2026-09-09 (T-FO04D)

**Задача:** Подключить dormant coordinate readiness/cache hooks к игровым контроллерам, не активируя неполную миграцию.
**Результат:** `GlobalMotionActorContract.cs` (interface/state/link), serialized opt-in=false, two-stage baseline placed → actor ready → publication acknowledgement. Gates в NetworkPlayer Update/Fixed/Move, ShipController input/physics, NpcBrain, NpcSocialBrain.Tick, NpcShipController.NavTick, SkillInputService и SkillAnimationPlayer. Baseline обновляет пространственные кэши, но не velocity/HP/docking/aggro. Старые Vector3 player teleports/restore/correction блокируются только в global mode.
**Native граница:** Ship/NPC требуют внешней подготовки body/nav и exact-binding Confirm API. Сам gate НЕ замораживает Rigidbody/NavMeshAgent; native bridge ещё не реализован. SetInputEnabled/ExitDocked/ForceSurrender не используются как coordinate pause. Initial placement и полная активация префабов остаются впереди.
**Изменения:** новый contract + Editor `ValidateGlobalMotionActorReadiness.cs` и два Unity-generated meta; `GlobalMotionPoseAdapter.cs`, `GlobalMotionWorld.cs`; семь игровых исходников из `04D_ACTOR_READINESS.md`; отчёт, roadmap и этот журнал.
**Проверки:** compile PASS; реально выполнены **26 actor + 32 application + 32 transport + 33 protocol + 23 foundation = 146 PASS / 0 FAIL**. Только pure/state/compiled-contract checks. Play Mode, GameObject-тесты, physics simulation, сеть и screenshots не запускались; native/gameplay результат не заявляется.
**Границы:** сцены/префабы не менялись, opt-in нигде не включён; legacy gates проходят исходное поведение. Animator не отключается; stale cast cancellation касается opt-in teleport/handoff, не будущего rebase. Тикет T-FO04 в целом не завершён. Следующий T-FO04E — согласованные spawn/parent/prefab contracts; world shift выключен.
**Коммит:** один коммит кода, meta и документации; без отдельной фиксации хеша. Несвязанный LiberationSans fallback оставлен вне этапа.

---

## Итерация от 2026-09-09 (T-FO04C)

**Задача:** Добавить session/frame coordinator и безопасно ограниченный Unity pose adapter поверх global motion transport, не включая неподготовленную игру.
**Результат:** GlobalMotionWorld с одним issuer на живую NGO-сессию и immutable PhysicsScene frame registrations; GlobalMotionPoseAdapter с explicit Bind, baseline-before-publish, role separation, parent-chain readiness, synchronous pooled despawn и guarded Transform/CC/kinematic Rigidbody writes. Authority не получает обычные echo poses; remote dynamic body, активный nav teleport, вложенная физика/joints и интерполируемый parent render pose для server replica блокируются. В transport добавлены revoke acknowledgement и безопасный sequence resume.
**Изменения:** `GlobalMotionApplication.cs`, `GlobalMotionWorld.cs`, `GlobalMotionPoseAdapter.cs`, `GlobalMotionReplicator.cs`; Editor `ValidateGlobalMotionApplication.cs`; четыре Unity-generated meta; `docs/world/floatingorigin/04C_FRAME_POSE_ADAPTER.md`, roadmap и эта запись.
**Проверки:** compile PASS; фактически вызваны Run(): **32 application + 32 transport + 33 protocol + 23 foundation = 120 PASS / 0 FAIL**. Это чистые Edit Mode проверки, не native callbacks/physics/runtime tests. Play Mode, GameObject-тесты, screenshots и реальные сетевые сессии не выполнялись.
**Lifecycle:** disable намеренно unbind/stop; повторное включение требует explicit Bind/reactivation. Coordinator сохраняет issuer при disable/re-enable внутри той же NGO-сессии; реальный shutdown его очищает. Despawn cleanup не отправляет RPC.
**Границы:** компоненты не установлены на игровые префабы/сцены; gameplay controllers пока не читают IsReadyForSimulation. NT, Animator/root-motion, RPC/persistence и world shift не подключались/не менялись. Следующий T-FO04D — dormant actor readiness/lifecycle/cache hooks и согласованная spawn/parent/prefab подготовка. Полный T-FO04 не завершён, jitter fixed не заявляется.
**Коммит:** код, meta и документация вместе; без отдельного коммита хеша. Несвязанный LiberationSans fallback не включать.

---

## Итерация от 2026-09-09 (T-FO04B)

**Задача:** Связать global motion protocol с NGO lifecycle/control/motion без преждевременного подключения к игре.
**Результат:** Добавлены GlobalMotionSession, GlobalMotionControl/Receiver, GlobalMotionAdmission и настоящий NetworkBehaviour GlobalMotionReplicator. Reliable control/initial sync/keyframes, unreliable owner→server→clients motion, sender+owner+epoch/time/rate проверки, baseline acknowledgement, stop/rebind при ownership/parent изменениях и Tick cleanup. Компонент не пишет Transform и не установлен на существующие префабы.
**Изменения:** четыре новых source в `Assets/_Project/Scripts/World/FloatingOrigin/Network/` + Unity-generated meta; Editor `ValidateGlobalMotionTransport.cs` + meta; `docs/world/floatingorigin/04B_NGO_TRANSPORT.md`, roadmap и эта запись.
**Проверки:** compile PASS; реально выполнены **32 новых + 33 protocol + 23 foundation = 88 PASS / 0 FAIL** в Edit Mode. Control payload 3/144/132 байта. Реальные RPC-сессии, Host/clients, gameplay, physics и screenshots не запускались.
**Границы:** старый NT, scene/prefab layout, gameplay RPC и сохранения не менялись. Следующий T-FO04C — frame/pose adapter и session coordinator. World shift выключен; пользователю игровой тест пока не требуется.
**Коммит:** код и документация вместе, без отдельного коммита хеша; несвязанный LiberationSans fallback не включать.

---

## Итерация от 2026-09-09 (T-FO04A)

**Задача:** Продолжить floating-origin реализацию: независимый от origin сетевой формат и receive/interpolation state machine без замены работающих компонентов.
**Результат:** Добавлены MotionStreamBinding, GlobalMotionSnapshot, GlobalMotionPose, GlobalMotionBuffer в `Assets/_Project/Scripts/World/FloatingOrigin/Network/`. Разделены World/ParentLocal, session/spawn/authority/discontinuity/parent generations; atomic decode, strict binding, stale/reordered packet rejection, bounded interpolation без хранения client origin.
**Изменения:** четыре runtime source + Unity-generated meta; `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionProtocol.cs` + meta; `docs/world/floatingorigin/04A_NETWORK_PROTOCOL_AND_BUFFER.md`, статус roadmap и эта запись.
**Проверки:** compile PASS после исправления CS0165 в новом validator; реально выполнены **33 motion + 23 foundation = 56 PASS, 0 FAIL** вне Play Mode. NGO payload world=123, parent-local=111 байт. Игровые соединения, physics и screenshots не запускались.
**Ограничения:** это готовый codec/buffer, но НЕ подключённый NGO transport. T-FO03 semantic/closed-scene gate остаётся открыт. Existing NT, gameplay RPC, saves, prefab layout и scene transforms не менялись. Следующий T-FO04B — lifecycle/control/motion integration. Пользователю игровые тесты пока не нужны.
**Коммит:** код, отчёт и журнал вместе, без дополнительного коммита хеша; несвязанный LiberationSans fallback не включать.

---

## Итерация от 2026-09-09 (T-FO03 — census)

**Задача:** Сделать воспроизводимую инвентаризацию пространственных зависимостей до runtime миграции.
**Результат:** `FloatingOriginMigrationCensus.cs` прочитал 639 C#, 48 shader-файлов, 75 prefab assets и открытую Bootstrap; 2033 source candidates, 1391 prefab records, 197 scene records, errors=0. Найдены 50 prefab NetworkTransform и дополнительные Pickup/Drop RPC за пределами Scripts/. Классифицированы 16 RPC-кандидатов и поля docking/NPC DTO. Полный semantic/closed-scene gate остаётся открытым.
**Изменения:** Editor scanner + Unity-generated meta; четыре generated census отчёта и `03_BOUNDARY_REVIEW.md` в `docs/world/floatingorigin`; статус roadmap. Дополнительно finite guard extreme rebase translation в OriginRebasePlan и regression test.
**Проверки:** compile PASS; foundation **23 PASS / 0 FAIL**; census errors=[]. Unity fake-null ошибка первого запуска scanner исправлена, повторный запуск успешен. Play Mode/сеть/физика/скриншоты не запускались. Работающие gameplay consumers не менялись, world shift не включён.
**Ограничения:** 2033 совпадения — кандидаты, не список доказанных багов. Missing scripts исходных assets отмечены, но не изменялись. Bootstrap наблюдалась dirty, не сохранялась. Один коммит кода/результатов/документации без отдельного хеша.

---

## Итерация от 2026-09-09 (T-FO02)

**Задача:** Реализовать проверяемое global-double/local-frame ядро без включения частично мигрированного мира.
**Результат:** Добавлены GlobalPosition, LocalCoordinateFrame, GlobalGridCoordinates и OriginRebasePlan в `Assets/_Project/Scripts/World/FloatingOrigin/`; Editor validator — `Assets/_Project/Editor/FloatingOrigin/ValidateFloatingOriginFoundation.cs`.
**Проверки:** Unity compile PASS; фактический вызов Run() вне Play Mode: **22 PASS, 0 FAIL**. Проверены точность на 10^9 м, независимые frames, границы сетки, repeated rebases, finite/overflow guards, NGO double serialization и JSON. Это НЕ runtime/visual/network-session PASS.
**Документация:** `docs/world/floatingorigin/02_FOUNDATION_IMPLEMENTATION.md`. Игровые consumers, сцены, префабы и сохранения не изменялись; floating origin не включён. Полная миграция продолжается отдельными этапами.
**Коммит:** код, Unity-generated meta, отчёт и эта запись вместе; отдельный коммит хеша не создаётся.

---

## Итерация от 2026-09-09 (T-FO01)

**Задача:** Начать полноценную floating-origin миграцию MMO Host + Clients после отрицательного T-JITTER18.
**Результат:** Подтверждены Unity 6000.5.2f1 / NGO 2.13.0, прочитан baseline и исходник NetworkTransform. Зафиксированы global-double/local-frame архитектура, независимые клиентские origins, необходимость серверных регионов и карта позиционных RPC/кэшей. Старые origin-компоненты не включались.
**Изменения:** `docs/world/floatingorigin/00_ARCHITECTURE_AND_PLAN.md`, `01_AUDIT_AND_SOURCES.md`, эта запись.
**Проверки:** READ-ONLY осмотр редактора и исходников; нет runtime PASS. Аудит ещё не является полной семантической проверкой всех механик. Play Mode/билд/скриншоты только пользователя.
**Порядок:** Один коммит кода/документации на этап, без последующего коммита хеша. Baseline `53c86fe2`; чужой `LiberationSans SDF - Fallback.asset` не включать. Следующий T-FO02 — изолированное ядро, не включение world shift.

---

## Итерация от 2026-09-08 (T-JITTER18)

**Задача:** Подключить character-visual эксперимент к настоящей игре/билду вместо ограниченного стенда и проверить его на реальной проблемной дистанции.
**Результат:** Near-origin skinning копии текущей локальной позы был подключён к реальному `NetworkPlayer`. В пользовательском Play Mode персонаж был проверен на координатах примерно `(39877.62, 2502.17, 40026.44)` — около 56,5 км от Unity-origin. Персонажа продолжает трясти. Эксперимент **не устраняет микроджиттер**. Кодовый эксперимент откатан к baseline `57572dc006381f9523ed8d3c7d6a68e2baf7551f`; актуальная документация сохранена.
**Изменения:**
- Временно добавленные/изменённые файлы T-JITTER18 удалены или восстановлены к baseline: `CharacterLocalSkinningExperiment.cs`, `NetworkPlayer.cs`, `EdgeDetectionRenderFeature.cs`.
- `docs/Character/IMPLEMENTATION_CHARACTER_LOCAL_SKINNING_EXPERIMENT.md` — зафиксированы runtime FAIL и выполненный откат.
- `docs/Character/INVESTIGATION_CHARACTER_MICRO_JITTER_SOLUTIONS_RESEARCH.md` — зафиксирован отрицательный результат D1/D2 и остановка эксперимента.
- `docs/Character/INVESTIGATION_CHARACTER_MICRO_JITTER.md` — актуальный статус обновлён, исторические измерения сохранены.
- `Assets/_Project/Docs/ITERATIONS.md` — эта запись.
**Проверки:** Unity compile до пользовательского прогона был PASS («No compile errors»). Runtime-проверка выполнена в реальной игре на проблемной дальней позиции; активация эксперимента подтверждалась, но визуальный джиттер сохранился. Итог теста: **FAIL**. Скриншоты/видео пользователем не предоставлялись; дополнительные регрессионные проверки после отрицательного результата не выполнялись.
**Сравнение:** проверка проводилась на штатном пути с включённым T-JITTER18; валидация показала, что локализация skinning через proxy не меняет наблюдаемый симптом на дальней позиции. Аргумент `-disableCharacterLocalSkinning` после решения об откате больше не нужен для сохранения текущего baseline.
**Откат:** код восстановлен из `57572dc006381f9523ed8d3c7d6a68e2baf7551f` без `reset --hard` и без `rebase`. Несвязанные изменения пользователя сохранены и не включаются в этап.

---

## Итерация от 2026-09-08 (T-JITTER17)

**Задача:** Задокументировать актуальную архитектуру без FloatingOrigin, проверить готовые anti-jitter решения и ограничить область исправления персонажем.
**Результат:** Docs-only этап D0 завершён. Исследованы Origin Shift, Floating Origin Network, World Streamer 2 и SAM. Готовый plug-and-play фикс для Unity 6000.5.2f1 / URP 17.5 / NGO 2.13 и нашего Humanoid не подтверждён. Масштабная миграция координат мира отложена; предложен один изолированный visual-only эксперимент A/B/C с явными условиями PASS/STOP. Эксперимент не реализован и не запускался.
**Изменения:**
- `docs/Character/INVESTIGATION_CHARACTER_MICRO_JITTER_SOLUTIONS_RESEARCH.md` — новый анализ, первоисточники, оценка пакетов и ограниченный порядок следующих этапов.
- `docs/Character/INVESTIGATION_CHARACTER_MICRO_JITTER.md` — ссылка на T-JITTER17 и отметка, что исторический §9.5 не является текущим планом внедрения; результаты прошлых тестов сохранены.
- `Assets/_Project/Docs/ITERATIONS.md` — запись этого этапа в существующем журнале T-JITTER; новый журнал не создавался.
**Проверки:** только документация; код, сцены, префабы, настройки и сохранения не изменялись. Пакеты не покупались/не импортировались. Play Mode и скриншоты не выполнялись; исправление симптома не заявляется. Перед docs-коммитом проверяется точный состав diff и `git diff --check`.
**Следующий этап:** только после согласования — отдельный character-visual стенд, затем пользовательский прогон; не автоматическая перестройка MMO.

---

## Итерация от 2026-08-17

**Задача:** Проверить гипотезу `skinnedMotionVectors` после body-swap персонажа (T-JITTER15)  
**Коммит:** `3b74ab5a8c5fd5312ad4d72b0fb69fe6f9931047` — T-JITTER15: диагностический фикс откатан после runtime-проверки  
**Результат:** Гипотеза не подтверждена — после отключения `skinnedMotionVectors` тряска сохранилась. Кодовый фикс откатан; запись оставлена как отрицательный результат теста.
**Изменения:**
- `Assets/_Project/Scripts/Player/CharacterCustomisationApplier.cs` — диагностическое изменение удалено
- Следующий шаг — runtime-зонд вершин через `SkinnedMeshRenderer.BakeMesh()`

---

## Итерация от 2026-08-17 (T-JITTER16)

**Задача:** Измерить baked-вершины персонажа в рантайме на origin и в WorldScene_0_0  
**Коммит:** `2f5191ae8917065dd421b7ceb8ca893f8c035644` — T-JITTER16: runtime vertex probe и последующая очистка  
**Результат:** Подтверждено: на `distOrigin≈56493м` local baked-vertex deltas вырастают примерно в 3–5 раз относительно origin. `local` и `relative-world` совпадают, значит источник до камеры и `NetworkTransform` — в humanoid deformation/skinning-пути при больших абсолютных координатах.
**Изменения:**
- Создан и после теста удалён временный `SkinnedVertexRuntimeProbe`.
- Удалены временные `BoneJitterRuntimeProbe`, `JitterClipProbe`, `InvestigateAnimator`.
- Компонент `ProjectC.DebugTools.SkinnedVertexRuntimeProbe` удалён из `NetworkPlayer.prefab`.
- T-JITTER15 (`skinnedMotionVectors=false` после body-swap) откатан: симптом не изменился.
- Compile check после очистки: ошибок нет.

**Историческое архитектурное решение (отложено в T-JITTER17, 2026-09-08):** перейти к local-coordinate слою для MMO: `SceneID/ChunkID + localPosition`, чтобы humanoid и физика работали рядом с Unity origin; глобальные координаты не хранить в одном float `Transform.position`. Это больше не обязательный следующий шаг устранения текущего визуального бага: сначала ограниченный character-visual эксперимент, см. запись T-JITTER17 выше.

---

## Итерация от 2026-07-14

**Задача:** Исправить баг: при перезаходе теряется доступ к кораблю (ключ в инвентаре, но корабль заблокирован)  
**Коммит:** `4b95e65` — T-KEY-FIX: persistentShipId для KeyRodInstance — фикс потери доступа к кораблю между сессиями  
**Изменения:**
- `Assets/_Project/Scripts/Ship/Key/KeyRodInstance.cs` — добавлено поле `persistentShipId`
- `Assets/_Project/Scripts/Ship/Key/KeyRodInstanceRepository.cs` — `persistentShipId` в DTO и SaveAll
- `Assets/_Project/Scripts/Ship/Key/KeyRodInstanceWorld.cs` — индекс `_instancesByPersistentId`, rebind `registeredShipId` при спавне, очистка stale-инстансов
- `Assets/_Project/Scripts/Player/ShipController.cs` — `CreateKeyInstanceWhenReady` передаёт `ShipPersistentId`

**Корень бага:** `NetworkObjectId` нестабилен между сессиями → дубликаты `KeyRodInstance` → проверка владения находила новый instance с `owner=NONE`

---

## Итерация от 2026-07 (v2)
=======


**Задача:** Исправить микротряску персонажа при standing  
**Коммит:** `3866c59` — T-JITTER01-v2: корневая причина — NetworkTransform.Interpolate конфликтует с CharacterController.Move/NavMeshAgent  
**Изменения:**
- `Assets/_Project/Scripts/Player/NetworkPlayer.cs` — `OnNetworkSpawn`: `nt.Interpolate = false` для owner; `using Unity.Netcode.Components`; фильтрация sleeping Rigidbody + delta threshold в platform carry
- `Assets/_Project/Scripts/AI/NpcBrain.cs` — `OnNetworkSpawn`: `nt.Interpolate = false` на хосте; `using Unity.Netcode.Components`
- `Assets/_Project/Docs/INVESTIGATION_CHARACTER_MICRO_JITTER.md` — полный v2-диагноз
- `Assets/_Editor/InvestigateAnimator.cs` — diagnostic tool (создан)

**Стратегия отката:** `git revert 3866c59`

## Итерация от 2026-08-14

**Задача:** Вынести номер версии в главном меню в поле инспектора (слова локализованы, цифры подставляются)
**Коммит:** `731db58` — T-UI03: версия в главном меню вынесена в поле инспектора
**Изменения:**
- `Assets/_Project/Scripts/UI/MainMenu/MainMenuWindow.cs` — добавлено поле `versionText` (секция Version), подпись через `Loc.BindFormat`
- `Assets/_Project/Scripts/Localization/Loc.cs` — добавлен `BindFormat` + `FormatWithFallback`
- `Assets/_Project/Settings/Localization/UI_Table_ru.asset` — `ui.main_menu.subtitle` → `Версия Alpha {0}`
- `Assets/_Project/Settings/Localization/UI_Table_en.asset` — `ui.main_menu.subtitle` → `Alpha {0}`
- `Assets/_Project/Editor/Localization/AddMainMenuLocKeys.cs` — seed обновлён на `{0}`

---

## Итерация от 2026-08-15

**Задача:** Исправить persistence экипировки персонажа и убрать отладочную выдачу одежды при подключении  
**Коммит:** `aff555584b6a13ccce2d319a6a205b284b6efd9b` — T-EQP01: исправить persistence экипировки и убрать debug seed  
**Изменения:**
- `Assets/_Project/Scripts/Equipment/EquipmentServer.cs` — удалена hardcoded seed-выдача тестовых предметов; добавлена загрузка экипировки при подключении; equip/unequip теперь сохраняются сразу
- `Assets/_Project/Scripts/Stats/StatsServer.cs` — добавлена загрузка equipment из общего character persistence независимо от порядка спавна серверных объектов

---

## Итерация от 2026-08-16

**Задача:** Добавить в MainMenu debug-блок для удаления отдельных состояний persistence и всех игровых сохранений  
**Коммит:** `1a354294c7c0a1810180a5cb6c3d1fe752259dbc` — T-UI04: debug-очистка persistence в MainMenu  
**Изменения:**
- `Assets/_Project/Resources/UI/MainMenuWindow.uxml` — добавлен блок Debug слева сверху с кнопками очистки состояний
- `Assets/_Project/Resources/UI/MainMenuStyles.uss` — добавлены стили debug-панели
- `Assets/_Project/Scripts/UI/MainMenu/MainMenuWindow.cs` — подключены обработчики кнопок
- `Assets/_Project/Scripts/UI/MainMenu/PersistenceDebugTools.cs` — удаление JSON/TXT persistence и trade PlayerPrefs с сохранением настроек и input bindings

## Итерация от 2026-09-11 (T-FO06N — pure validation coverage coordinator)

**Задача:** Закрыть pure validation gate для runtime-inert `GlobalMotionRebaseCoordinator` до перехода к participant-manifest design.

**Результат:** Создан `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionRebaseCoordinator.cs` с 13 in-memory checks для request validation, closed-world participant set, stale/duplicate rejection, snapshot identity, freeze/release failures, reverse-order rollback, `Aborted/Faulted` и reset lifecycle.

**Проверки:** Меню `ProjectC/World/Floating Origin/Validate Rebase Coordinator` — **13 pure checks PASS / 0 FAIL**. Unity compile — **No compile errors**. Play Mode, screenshots, scenes, prefabs, physics, NavMesh, camera, NGO baseline и runtime rebase не выполнялись.

**Граница:** Доказан только coordinator state machine на fake gate/participants/snapshots. Serialized manifest/digest source, camera ownership/history, NGO tick/physics ordering, runtime `ShipDeckNav` registration, concrete adapters и rollback реального Unity state остаются **INCONCLUSIVE**. Runtime rebase readiness — **NOT READY**.

**Документация:** `docs/world/floatingorigin/06N_COORDINATOR_VALIDATION.md`.

**Следующий шаг:** Participant-manifest design/read-only slice; без runtime discovery, scene mutation, `Apply`, `Rebuild`, `Publish` и включения `FloatingOriginMP`.

---

## Итерация от 2026-09-11 (T-FO06N — participant-manifest design/read-only slice)

**Задача:** Зафиксировать stable IDs, canonical ordering и digest contract для закрытого participant manifest без runtime discovery.

**Результат:** Созданы `Assets/_Project/Scripts/World/FloatingOrigin/Network/GlobalMotionRebaseParticipantManifest.cs` и `Assets/_Project/Editor/FloatingOrigin/ValidateGlobalMotionRebaseParticipantManifest.cs`. Fixed coverage contract включает `CITY_STATIC`, `WORLD_ANCHORS`, `PLAYER_FRAME`, `CAMERA`, 22 `SHIP_ROOT` и 20 `SHIP_DECK_NAV`; `NETWORK_GAMEPLAY_ROOT/<stable-id>` допускается только explicit entry без guessed count.

**Проверки:** Меню `ProjectC/World/Floating Origin/Validate Rebase Participant Manifest` — **10 pure checks PASS / 0 FAIL**. Unity compile — **No compile errors**. Проверены deterministic canonical bytes/digest, duplicate/invalid identities, required coverage, missing/wrong-kind entries и defensive copies.

**Граница:** Реальный source census, serialized manifest asset, camera owner/history, NGO tick/physics ordering, runtime `ShipDeckNav` registration, concrete adapters, scene mutation и runtime rebase остаются **INCONCLUSIVE/NOT READY**. Play Mode не выполнялся.

**Документация:** `docs/world/floatingorigin/06N_PARTICIPANT_MANIFEST_DESIGN.md`.

**Следующий шаг:** Read-only source census/identity mapping или отдельная runtime instrumentation slice; не подключать concrete adapters и `Apply/Rebuild`.

---

## Итерация от 2026-09-27 (T-CHUNK01 — ресёрч chunk-system: нужен ли клиентский чанк-лоадер)

**Задача:** Ответить нужен ли клиентский чанк-лоадер, поможет ли он в оптимизации, как сделать видимые
города вдали и террейн/горы, как ляжет на host-client / server-client среди N клиентов и на FO-архитектуру.
Ранние прототипы чанков (`WorldStreamingManager`, `ChunkLoader`, `ProceduralChunkGenerator`,
`PlayerChunkTracker`, `ChunkNetworkSpawner`, `FloatingOriginMP`) — считать deprecated, в сценах отсутствуют
(0 ссылок в `*.unity`).

**Результат:** Вердикт — legacy 2K-чанк-стриминг НЕ нужен (конфликт с authored `Terrain_0_0`, гейтом B FO,
NGO 2.13, бродкаст-RPC шторм); нужны импосторы городов (L1-HLOD/L2-билборд), калибровка T-LOD01,
серверный scene-interest + ACK вместо чанк-RPC. Полный ресёрч (7 файлов): `docs/world/chunk_system/`
(`README`, `01_CURRENT_STATE`, `02_DO_WE_NEED_CLIENT_CHUNK_LOADER`, `03_DISTANT_CITIES_TERRAIN`,
`04_NETWORK_TOPOLOGIES`, `05_FO_INTEGRATION`, `06_OPTIONS_AND_ROADMAP`).

**Проверки:** Compile не требуется (только `.md`); `git diff --check` — чисто. Play Mode, скриншоты,
профайлер — за пользователем (чек-листы в `06_OPTIONS_AND_ROADMAP.md` §5, NOT RUN).

**Граница:** Рекомендована опция B (калибровка → импосторы → hardening interest); L3 Ultra — при 2-й сцене;
полноценные чанки — только по 5 критериям профайлера; воскрешение legacy запрещено (E — никогда).

**Следующий шаг:** B0-калибровка ViewDistance пользователем; B1-бейк импосторов; B2-ACK-цикл interest.

---

## Итерация от 2026-11-29 (T-JITTER-NPC — тряска NPC: большой предок в цепочке меша)

**Задача:** Найти причину «тряски» NPC PRIMUM (торговцы и толпа) в `WorldScene_0_0`, которую не убрал
Floating Origin. Пользователь указал, что симптом тот же, что был у персонажа до FO.

**Диагноз (замер в эдиторе, без Play Mode):** зонд показал, что корень NPC стоит, поворота нет,
состояние/скорость/LOD не переключаются — двигается только поза (3.9–5.6 мм/кадр). Инстанс того же
меша и клипа (`HumanM@Idle01`, `AnimationMode.SampleAnimationClip`) в трёх иерархиях, дельта вершин
за кадр: вся цепочка на 40 км — mean 3.19 / max 14.09 мм; корень −39 936 + ребёнок `local` +40 062
(схема после FO) — 0.785 / 5.69 мм; предки около origin — 0.477 / 1.45 мм. Решающий фактор —
**мировая позиция предка**: у двух «плохих» вариантов меш стоит в одном и том же месте, разница
только в трансформе на −40 км выше по цепочке.

**Результат:** `ProjectC.Core.NpcRenderLocalizer` (пивот контейнера к детям с сохранением их мировых
позиций); контейнер толпы `PrimumNpcCrowdDirector.PlaceContainerAtHouses` вынесен в корень сцены мира
и ставится в центр домов до спавна; в `NpcBrain.OnNetworkSpawn` — однократная перепивотка контейнера
торговцев (только если NPC дальше 1 км от родителя); `Animator.cullingMode` у NPC переведён в
`AlwaysAnimate` (замороженная поза отпускалась рывком до 27 мм).

**Проверки:** Unity compile — **No compile errors**. Замеры — эдиторные, без Play Mode. Play Mode и
визуальная приёмка — пользователем: **тряска пропала** (торговцы и толпа), этап закрыт.
Временный зонд `NpcMotionProbe` (`[NPCMOTION]`) после приёмки удалён; при регрессии восстанавливается
из истории `f975e899`…`551ebb4f`.

**Документация:** `docs/world/floatingorigin/09U_PRIMUM_NAV_CITY_FRAME.md` (раздел «Причина тряски найдена»).

**Граница:** Изменения не трогают сцены, префабы, FO-каталог и сетевой контракт; мировые позиции NPC
не меняются. Остаётся риск: `GlobalSceneNativeExecutor.Release()` восстанавливает запечённый
`localPosition` маркеров сцены — если контейнер торговцев уже перепивотен, это сработает только на
выключенных маркерах при завершении сессии.

---

## 2026-11-29 — Шаги игрока по металлу (звук)

Добавлены вариации шага по стальной палубе, банк поверхностей и `FootstepAudioController`
на обоих игровых префабах (`NetworkPlayer.prefab` и `FloatingOrigin/NetworkPlayer_GlobalPilot.prefab`
— в Play спавнится второй): шаги синхронизированы с **реальной постановкой Humanoid-стоп**
(`LeftFoot`/`RightFoot`, контакт по высоте кости), металл определяется по
`ShipController`/`ParomTrolley`/материалам/`FootstepSurfaceMarker`, приземление на металл звучит
отдельно. Клипы шага укорочены до ~0,31 с и заглушены: `Body_01/02` (highpass 30 Гц → lowpass
700 Гц ×2, +6 дБ на 110 Гц, пик −9 dBFS); отладочный `[FOOTSTEP]`-лог удалён.
Мастер-громкость **0.08**, жёсткий лимит 0.22 с между шагами. Unity compile — **No compile errors**.
Play Mode и приёмку выполняет пользователь.

**Документация:** `docs/world/sound/01_PLAYER_FOOTSTEPS.md`, журнал — `docs/world/sound/ITERATIONS.md`.

