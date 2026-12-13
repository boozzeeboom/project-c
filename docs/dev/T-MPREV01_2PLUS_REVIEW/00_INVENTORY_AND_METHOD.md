# T-MPREV01 — шаг 0. Инвентаризация и метод ревью «хост + 2+ клиента»

> Статус: инвентаризация выполнена напрямую (команды ниже воспроизводимы).
> Код НЕ правился. Play Mode НЕ запускался. Все выводы аудиторов помечены
> «подтверждено кодом» (есть file:line) или «гипотеза» (требует рантайм-проверки).
> Дата среза: 2026-12-13. HEAD на момент среза: `6d9700dd5`
> (`T-UI22 S6+S7: ...`). В рабочем дереве было чужое незакоммиченное изменение
> `Assets/_Project/Data/World/Terrain_0_0_TerrainData (версия от 20.09.2026 13_47_38).asset` —
> в этот ревью-коммит оно НЕ входит.

## 1. Что именно проверяется

Целевая топология — не «хост как игрок в одиночку», а:

- **1 хост** = сервер NGO + локальный игрок + рендер в одном процессе
  (платит CPU/GPU за себя, за симуляцию для всех и за свой обзор);
- **клиент-1 / клиент-2** = отдельные процессы (билд или ParrelSync/MPPM),
  владелец своего аватара, наблюдатель чужих;
- сценарии-маркеры для каждой находки: поздний вход, реконнект,
  клиент-пилот корабля, 2 игрока в одной зоне торговли/добычи/боя,
  floating-origin rebase во время сессии, рестарт хоста.

## 2. Метод (шаг за шагом)

1. Инвентаризация дерева и метрик (этот файл) — команды воспроизводимы.
2. Параллельные аудиты по доменам (6 сабагентов, модель
   `opencode-go/muse-ember-1.1-free#max`): сеть/бутстрап/сцены; Player/Skills/Equipment;
   Ship; Trade/Knowledge/Gathering; World/FloatingOrigin/NPC/механизмы; сквозной перфоманс/UI/архитектура.
3. Перекрёстная сверка: каждая находка аудитора, вошедшая в сводный план,
   перепроверена чтением указанного файла/строки главным агентом.
4. Сводный план (`06_CONSOLIDATED_PLAN.md`): единый ранжированный список
   P0→P3 с зависимостями, порядком внедрения и критериями приёмки на 2 клиентах.
5. Никаких правок кода, сцен, префабов и ProjectSettings в этом тикете.

## 3. Инвентаризация (команды и результат)

### 3.1. Объём кода

| Что | Значение |
|---|---|
| `.cs` в `Assets/_Project` | **1164** |
| строк C# в `Assets/_Project` | **365 895** (пересчитано `[IO.File]::ReadAllLines`; первоначальный подсчёт `Measure-Object -Line` занижал пустые строки) |

Раскладка по верхним папкам `Assets/_Project`:

| Папка | .cs |
|---|---|
| Scripts | 720 |
| Editor | 237 |
| Quests | 74 |
| Trade | 71 |
| AI-смежные внутри Scripts/World — см. ниже | — |
| Items | 28 |
| UIv2 | 28 |
| Core (корень _Project) | 3 |
| Reputation | 2 |
| UI (корень _Project) | 1 |
| Tests | **0** |

Раскладка `Assets/_Project/Scripts` (подсистема → .cs):

| Подсистема | .cs | | Подсистема | .cs |
|---|---|---|---|---|
| World | 239 | | Ship | 54 |
| Core | 65 | | Combat | 33 |
| AI | 31 | | UI | 33 |
| PeacefulShip | 33 | | ResourceNode | 5 |
| Audio | 26 | | Skills | 25 |
| Animation | 7 | | Equipment | 13 |
| Crafting | 21 | | Docking | 21 |
| Companions | 23 | | Stats | 15 |
| Player | 12 | | Network | **2** |
| Input | 2 | | Admin | 7 |

Вывод уже на этом шаге: папка `Scripts/Network` почти пустая — сеть
распределена по доменам (`*Server`, `*World`, `*ClientState` в каждой подсистеме),
единого сетевого слоя нет. Это не дефект само по себе, но делает аудит
«только папки Network» бессмысленным — аудит идёт по доменам.

### 3.2. Сетевые и хотпуть-метрики (ripgrep по `Assets/_Project/**/*.cs`)

| Метрика | Кол-во | Зачем |
|---|---|---|
| `void Update()` | 172 | каждый — потенциальная нагрузка/аллокации на хосте за всех |
| `void FixedUpdate()` | 10 | физика почти везде не в FixedUpdate — проверить |
| `void LateUpdate()` | 28 | камера/репликация |
| `[Rpc(` | 144 | поверхность сетевого API |
| `NetworkVariable<` | 56 | реплицируемое состояние |
| `IsOwner` | 111 | веток владения |
| `IsServer` | 395 | серверных проверок/серверной логики |
| `using System.Linq;` | 63 файла | LINQ-риск аллокаций в хотпути |
| `FindObjectOfType/FindFirstObjectByType/FindAnyObjectByType` | 147 | поиск в рантайме |
| `GameObject.Find(` | 73 | поиск по имени в рантайме |
| `StartCoroutine(` | 126 | корутинная нагрузка/утечки |
| `GetComponent` | 1177 | в основном нормально, опасно в Update без кэша |
| TODO/FIXME/HACK | 22 | известные незакрытые места |
| `: NetworkBehaviour` | ~60 классов | сетевых сущностей |

Детальный разбор каждого счётчика — в `05_PERFOMANCE_AND_ARCHITECTURE.md`.

### 3.3. Самые большие файлы (строк) — кандидаты в god-классы

Строки сверены `rg -c "^"` (первоначальный список занижал числа — исправлено по аудиту-6):

| Файл | Строк |
|---|---|
| Assets/_Project/Editor/BuildSettlementColliders.cs | 4256 |
| Assets/_Project/Scripts/UI/Client/CharacterWindow.cs | 4216 |
| Assets/_Project/Scripts/PeacefulShip/Stations/NpcShipController.cs | 4019 |
| Assets/_Project/Scripts/Crafting/UI/CraftingWindow.cs | 3762 |
| Assets/_Project/Quests/Core/QuestWorld.cs | 3423 |
| Assets/_Project/Scripts/Player/NetworkPlayer.cs | 3418 |
| Assets/_Project/Scripts/Player/ShipController.cs | 2626 |
| Assets/_Project/Quests/Network/QuestServer.cs | 2547 |
| Assets/_Project/Scripts/AI/NpcBrain.cs | ~1900 (по аудиту-6: в топе >1000; точное число перепроверить при распиле) |
| Assets/_Project/Trade/Scripts/Core/ContractWorld.cs | ~1650 (оценка первого подсчёта; перепроверить) |

По аудиту-6: рантайм-файлов >2000 строк — 8, >1000 — 39, >500 — 94.

Рантайм-критичны из них: `NetworkPlayer`, `ShipController`, `QuestWorld/QuestServer`,
`NpcShipController`, `NpcBrain`, `ContractWorld`, UI-окна исполнения.

### 3.4. Сборка, ассембли, тесты

- **`.asmdef` в `Assets/_Project` нет ни одного** (поиск по рекурсии пуст).
  Следствия: один гигантский `Assembly-CSharp` на весь проект — время
  компиляции, невозможность отделить Editor-код от рантайма границами
  ассемблей, `Tests` физически некуда подключить без отдельного тикета.
- `Assets/_Project/Tests` — 0 `.cs` (пуст). Автоматических тестов нет;
  вся проверка двух клиентов — ручная.
- Сцены в `ProjectSettings/EditorBuildSettings.asset` (проверено чтением файла):
  `Assets/_Project/Scenes/BootstrapScene.unity` (enabled, индекс 0) + 24
  `WorldScene_X_Z` (сетка 6×4), **из которых включены только 16**:
  колонки `_4` и `_5` каждой строки отключены (`enabled: 0`).
  В конце списка — устаревшая запись `Assets/BootstrapScene.unity`
  (`enabled: 0`, файла по этому пути в проекте **нет**, guid присутствует).
  То есть «24 стриминговые сцены» из AGENTS.md ≠ «24 сцены в билде»:
  в билд попадают 16 мировых сцен. Если код стриминга считает сетку 6×4,
  отключённые сцены — отдельный риск рассинхрона хост/клиент (шаг 1).
- Пакеты (Packages/manifest.json + packages-lock.json): Unity
  `6000.5.2f1`, URP 17.5.0, **NGO 2.13.0**, New Input System 1.19.0.
  Нюансы lockfile, требующие внимания при обновлении/аудите транспорта:
  зависимость NGO объявляет `com.unity.transport: 2.6.0`, а разрешённая
  версия в lockfile — `6.5.0` (builtin, depth 1) — расхождение проверить при
  любом апгрейде. `com.unity.cinemachine 3.1.7` присутствует в lockfile
  как транзитивная зависимость (в manifest.json прямой записи нет).

### 3.4б. QualitySettings (прямое чтение `ProjectSettings/QualitySettings.asset`)

- Текущий уровень: `m_CurrentQuality: 2` (третий тир из шести).
- Тир Ultra (последний): `shadowDistance: 500000`, `lodBias: 5` —
  выглядит как незаполненный плейсхолдер; при ручном переключении качества
  клиентом тени/LOD поведут себя непредсказуемо (аудит-6).
- По коду `Assets/_Project`: ни одного `Application.targetFrameRate` /
  `QualitySettings.vsyncCount` в рантайме не найдено (rg) — FPS хоста ничем
  не ограничен на уровне кода, полагается на VSync тира.

### 3.5. Известные проблемы из канона проекта (AGENTS.md), требующие перепроверки кодом

1. `NetworkPrefabsList` не присвоен → динамический спавн сломан.
   Уточнение по сцене (главный агент, прямым чтением): в инстансе
   `NetworkManager` сцены `BootstrapScene.unity:6047` список префабов
   **присвоен** (1 guid `47e0edea8caccef4a9991014881e9d20`), а в префабе
   `Assets/_Project/Prefabs/NetworkManager.prefab:54` — пустой `[]`.
   Что реально внутри того ассета-списка и покрывает ли он все динамически
   спавнящиеся префабы — предмет аудита шага 1. Там же в сцене:
   `TickRate: 30`, `EnableTimeResync: 0`, `ConnectionApproval: 1`,
   `EnableSceneManagement: 1` (при том что загрузка сцен идёт в обход
   `NetworkSceneManager` — противоречие проверить), `EnableNetworkLogs: 1`,
   `NetworkProfilingMetrics: 1`, `RunInBackground: 1`.
2. `ClientSceneLoader` грузит сцены обычным `SceneManager`, не через
   `NetworkSceneManager`; есть `ScenePlacedObjectSpawner` как костыль-фикс.
3. Есть альтернативные не развёрнутые менеджеры (`WorldSceneManager`,
   `WorldStreamingManager` и др.) — не удалять без явного запроса.

Аудит шага 1 должен подтвердить/опровергнуть каждый пункт актуальным кодом,
а не пересказом AGENTS.md.

## 4. Файлы этого ревью

| Файл | Содержание | Статус |
|---|---|---|
| 00_INVENTORY_AND_METHOD.md | этот файл | готов |
| 01_NETWORK_BOOTSTRAP_SCENES.md | бутстрап, NGO, сцены, стриминг | готов, ключевые места перепроверены главным агентом |
| 02_PLAYER_SKILLS_EQUIPMENT.md | игрок, движение, скиллы, экипировка | готов, ключевые места перепроверены главным агентом |
| 03_SHIP_NETWORK.md | корабль, пилот, палуба, модули | готов, ключевые места перепроверены главным агентом |
| 04_TRADE_ECONOMY_AUTHORITY.md | торговля, знания, добыча, авторитет | готов, P0-места перепроверены главным агентом |
| 05_WORLD_FLOATINGORIGIN_NPC.md | мир, FO, NPC, механизмы, куллинг | готов, ключевые места перепроверены главным агентом |
| 06_PERFORMANCE_AND_ARCHITECTURE.md | хотпути, GC, UI, asmdef/тесты | готов, ключевые места перепроверены главным агентом |
| 07_CONSOLIDATED_PLAN.md | сводный ранжированный план P0→P3 + приёмка на 2 клиентах | готов (фазы 0–6 по аудитам 1–6) |
| 08_TWO_CLIENT_TEST_MATRIX.md | матрица ручных проверок host+2 clients | готов (разделы A–F) |
