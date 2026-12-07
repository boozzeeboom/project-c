# T-CONST01 — созвездия: ревью, рефакторинг и геймплейная связка

Дата: 2026-12-07. Зона: `Assets/_Project/Scripts/Core/DayNight`, `Assets/_Project/Shaders/Stars`, `BootstrapScene`.

## 1. Что было не так

Старый `ConstellationController` формально работал, но фактически был отладочным прототипом:

| Симптом | Причина | Что сделано |
|---|---|---|
| В `BootstrapScene` лежали 12 старых куполов `SkyDome_Stars` и 108 `Orion_Line` (`LineRenderer`), примерно 20 тыс. строк YAML | Купол когда-то собирали прямо в сцене; контроллер потом создавал ещё один купол в рантайме | Старые объекты удалены через Unity Editor; в сцене остался один `ConstellationController` без детей |
| Радиус купола 900 000 м при `camera.farClipPlane` 1 000 → 120 000 | Геометрия уходила за дальнюю плоскость; `ZTest Off` не спасает от клиппинга по far plane | Радиус купола = `0.85 × camera.farClipPlane`, пересчитывается при смене пресета дальности |
| Звёзды были видны днём и ночью | В сцене стоял `forceFullVisibility = true`; `DayNightController` считал `_starVisibility`, но никуда его не передавал; у фаз `Night`/`Twilight` в ассетах было `starsVisible = false` | `forceFullVisibility = false`; контроллер считает видимость по времени суток и плавно гасит небо; флаги ночной и сумеречной фаз исправлены |
| Звёзды — квадраты, `temperature` не использовалась | Меш из неутеплённых квадов, цвет всегда белый; мерцание запекалось в vertex color один раз при старте | Новый шейдер: круглый диск с ядром и ореолом, цвет по температуре, мерцание на GPU |
| 108 вызовов `LineRenderer` | Каждый отрезок — отдельный `GameObject` + `LineRenderer` | Один меш линий: 376 вершин / 188 треугольников на все 94 отрезка, один draw call |
| Линии не имели собственного материала и анимации | В качестве материала линий использовался `StarMaterial` | Новый шейдер `ConstellationLines`: `_Reveal`, мягкие края, бегущий блик, затухание у горизонта |
| Два шейдера с именем `Project C/Stars/Stars` | `Shaders/Stars.shader` и `Shaders/Stars/Stars.shader`; материал ссылался на корневой, а код искал `_StarColor` | Корневой шейдер переписан; второй переименован в `Project C/Stars/Stars (Legacy Unused)` |
| `DontDestroyOnLoad` вызывался в `Awake` для ещё не созданного купола | Купол создавался позже в `OnEnable` | Купол создаётся в `Initialize`, `DontDestroyOnLoad` — только для реального корневого объекта |
| Звёзды ниже горизонта рисовались | Не было horizon-фейда | В шейдере считается `worldDir.y`: звёзды и линии гаснут ниже `horizonCutDegrees` |
| `isNavigable` нигде не использовался | Не было геймплейного слоя | Добавлен навык «Звёздочёт» и HUD небесной навигации |

## 2. Новая архитектура

### Данные

`ConstellationData` расширена без поломки старых ассетов:

- `displayNameRu`, `abbreviation`, `lore` — для HUD и будущих квестов;
- `lineColor` — цвет линий конкретного созвездия (alpha 0 = авто-палитра);
- `lookRadiusDegrees` — радиус «взгляда на созвездие» для HUD.

Русские имена 21 созвездия и двух фоновых групп зашиты в словарь `GetDisplayName`, поэтому ассеты `ConstellationData_FullSky` не пришлось переписывать.

### Купол

- Купол строится в единичной сфере и масштабируется под far clip камеры. Угловые размеры звёзд и линий сохраняются при любом пресете дальности.
- Купол каждый кадр ставится в позицию камеры. Мировые координаты не кэшируются — Floating Origin безопасен.
- `skyTiltDegrees` (в сцене 32°) наклоняет ось вращения: созвездия восходят и заходят, а не просто кружат по горизонтали.
- Шейдер получает `unity_ObjectToWorld`, поэтому horizon-фейд работает и при наклоне купола.

### Звёзды

- 215 звёзд из `ConstellationData_FullSky` → 860 вершин, 430 треугольников, один `MeshRenderer`.
- Размер зависит от звёздной величины, цвет — от температуры (приближение чёрного тела).
- Мерцание — синус с индивидуальной фазой на звезду, без обновления меша на CPU.

### Линии созвездий

- 21 созвездие, 94 отрезка → 376 вершин, 188 треугольников, один `MeshRenderer`.
- Каждый отрезок хранит окно появления в `UV1`; при `_Reveal = 0..1` шейдер «прорисовывает» линии слева направо.
- После прорисовки по линиям бежит мягкий блик; цвет берётся из `lineColor` или авто-палитры.

### Геймплейная связка

Добавлен социальный навык **«Звёздочёт»** (`social_stargazer`):

- требует «Базовый разговор»;
- стоимость 150 XP, INT tier 2;
- пассивный эффект `constellation_sight`;
- в `Resources/Skills` виден в социальном древе после изучения «Базового разговора».

Поведение:

- **без навыка** — на небе только звёзды; линии, подписи и навигация отсутствуют;
- **с навыком** — линии созвездий проявляются анимацией; при взгляде на созвездие `ConstellationStargazerOverlay` показывает имя, румб, азимут и высоту над горизонтом;
- первый раз навык даёт toast «Звёздочёт: вы различаете линии созвездий» через `KnowledgeToast.ShowSystemToast`;
- при «Забыть» линии плавно исчезают в обратном порядке.

### Небесная навигация

`ConstellationController` отдаёт публичное API:

- `TryGetLookedAtConstellation(...)` — созвездие в центре взгляда;
- `GetBearingDegrees(view)` — азимут относительно `WorldNorth` (учитывает `CompassRose` сцены);
- `GetAltitudeDegrees(view)` — высота над горизонтом.

Это уже используется HUD, а дальше может быть подключено к компасу корабля, квестам и картам без изменения неба.

## 3. Файлы

Код:

- `Assets/_Project/Scripts/Core/DayNight/ConstellationData.cs`
- `Assets/_Project/Scripts/Core/DayNight/ConstellationController.cs`
- `Assets/_Project/Scripts/Core/DayNight/ConstellationStargazerOverlay.cs`
- `Assets/_Project/Scripts/Knowledge/KnowledgeToast.cs` (`ShowSystemToast`)

Шейдеры и материалы:

- `Assets/_Project/Shaders/Stars.shader`
- `Assets/_Project/Shaders/Stars/ConstellationLines.shader`
- `Assets/_Project/Materials/Stars/ConstellationLineMaterial.mat`
- `Assets/_Project/Shaders/Stars/Stars.shader` (переименован, не используется)

Ассеты:

- `Assets/_Project/Resources/Skills/Skill_Social_Stargazer.asset`
- `Assets/_Project/ScriptableObjects/DayNight/{Morning,Twilight,Night}Phase.asset` — флаги видимости звёзд

Сцена:

- `Assets/_Project/Scenes/BootstrapScene.unity` — удалены 12 старых куполов и 108 линий; `ConstellationController` настроен; добавлен `ConstellationStargazerOverlay`.

## 4. Проверка (Play Mode — за пользователем)

Агент не запускал Play Mode. Проверено в Editor:

- компиляция C# — 0 ошибок;
- оба шейдера импортированы, `isSupported = True`, сообщений компиляции шейдеров нет;
- сборка мешей на реальном `ConstellationData_FullSky`: 215 звёзд (860 вершин), 21 созвездие (94 отрезка, 376 вершин);
- все индексы `linePairs` в диапазоне `stars[]`;
- в `BootstrapScene` остался один `ConstellationController`, детей нет, `LineRenderer` нет.

Ручной сценарий:

1. Войти в Play Mode ночью (22:00–04:00) или выставить время через существующие админ-инструменты.
2. Без `social_stargazer`: звёзды — точки разного цвета/размера, линий нет.
3. Изучить «Базовый разговор», затем «Звёздочёт» в социальном древе.
4. В течение ~3.2 с линии созвездий должны прорисоваться; появится toast.
5. Навести камеру на Орион/Кассиопею/Большую Медведицу — HUD покажет имя, румб, азимут и высоту.
6. Дождаться утра: звёзды и линии гаснут, к 06:30 неба нет.
7. «Забыть» навык — линии уходят.
8. F8/F9 (Floating Origin): купол остаётся вокруг камеры, ошибок в консоли нет.

Отладка:

- `showConstellationLines` — показать линии без навыка;
- `forceFullVisibility` — показать звёзды днём;
- `showDebugGizmos` — сфера купола в Scene view.

## 5. Ограничения и следующий шаг

- `DayNightController._starVisibility` по-прежнему считается, но не влияет на небо: контроллер созвездий считает видимость сам. Публичный `SetStarVisibilityFactor(float)` уже готов — его можно подключить, когда завершится текущая работа по луне/фазам.
- Поле `lore` у созвездий пустое: готово под лор и квесты, но тексты не заполнены.
- Нет серверного события «игрок наблюдал созвездие». Если понадобится квест, логичный путь — локальный `WorldEventBus`/quest trigger по `ConstellationView.Data.constellationName`.
- Небо клиентское: у каждого игрока свой навык и свой HUD; синхронизация не требуется.
- Палитра линий общая с авто-вариацией; индивидуальный цвет задаётся в `ConstellationData.Constellation.lineColor`.

Коммит: `T-CONST01: рефакторинг неба созвездий и навык «Звёздочёт»`.
