# T-MPREV01 шаг 1 — Сеть, Bootstrap, сцены: хост + 2+ клиента

> Источник: аудит сабагента №1; ключевые места перепроверены главным агентом
> чтением: `_globalSessionCoordinator = {fileID: 0}` (`BootstrapScene.unity:5997`),
> `_enforceGlobalContracts: 1` (`GlobalMotionPilotProfile.asset:15`),
> `PrepareGlobalMotionStart` (`NetworkManagerController.cs:44-71`, клиентский
> гейт `:1172`), отсутствие `StartPilotClient` в проекте (rg — 0),
> `FloatingOriginMP : MonoBehaviour` (`FloatingOriginMP.cs:39`),
> `preload/unloadDistance = 10000` (`BootstrapScene.unity:733-734`),
> `InScenePlacedSourceGlobalObjectIdHash == 0` у 18 объектов Bootstrap и 29/31 в WorldScene_0_0.
> Пути ниже — от корня проекта, если не указано `<S>` = `Assets/_Project/Scripts/`.

## 1. Карта потока подключения

### 1.0 Bootstrap-контур (сериализация сцены — факт)
Один `NetworkManager` (`BootstrapScene.unity:5960-5977`) + `NetworkManagerController`
(`:5989`, `serverIp=127.0.0.1/7777` `:5990-5991`). Конфиг: legacy `PlayerPrefab`
(`:6045`); `NetworkPrefabsLists` **назначен** (`:6047-6048`, ассет `DefaultNetworkPrefabs`,
58 записей) — утверждение AGENTS.md «список не присвоен» **устарело**;
`TickRate 30` (`:6049`), `EnableSceneManagement: 1` (`:6056`), `ForceSamePrefabs: 1` (`:6057`),
`AutoSpawnPlayerPrefabClientSide: 1` (`:6066`), `ProtocolVersion: 61446 = 0xF006`
(reserved-диапазон `0xF000`) (`:6043`). Профиль пилота включён и enforce
(`GlobalMotionPilotProfile.asset:15`, ровно 1 префаб, 1-entry registry), но
`_globalSessionCoordinator = {fileID: 0}` (`BootstrapScene.unity:5997`, подтверждено).
На том же GO — `GlobalMotionPilotRuntime` (`_autoStartHost: 0`), `GlobalMotionPilotSpawnSource`,
`GlobalMotionControlledRebaseSlice` (скоуп `WorldScene_0_0`, `_autoRebaseEnabled: 1`).
Лоадеры: `ClientSceneLoader` на GO `Runtime` (`playerTransform` → префаб-ассет,
`preload/unload = 10000`, `maxLoadedScenes = 4`, `:725-735`); `ScenePlacedObjectSpawner`
(`:8876-8894`, `showDebugLogs: 0` — все его логи молчат).
В Bootstrap 18 `NetworkObject` с хэшем 0 → NGO SceneManager сам их не заспавнит:
legacy-пути обязателен `ScenePlacedObjectSpawner`, пилоту — `GlobalSceneNativeExecutor`.

### 1.1 ХОСТ (пилотный путь — единственный живой)
MainMenu host-клик → найден `GlobalMotionPilotRuntime` → `StartPilotHost()`
(`MainMenuWindow.cs:505-516`; fallback `NMC.StartHost()` недостижим, см. ниже) →
`PrepareAndStartHost` (`GlobalMotionPilotRuntime.cs:58-69`):
`RetireLegacySceneLoadersForPilot()` (`:86-90,355-386`) → аддитивная загрузка
**только** `WorldScene_0_0` (`:97-125`) → `Prepare()` спавн-соурса, аудит DDOL-корней
(`:145-185`) → `GlobalMotionNetworkStartup.TryPrepare(...,Host,...)` (`:237-246`):
подмена registry на 1-entry + `PlayerPrefab` на пилотный spatial в **живой** конфиг
(`GlobalMotionNetworkStartup.cs:60-94`), hello, `ConnectionApprovalCallback`,
подписки (`:152-171`) → прямой `_manager.StartHost()` в обход контроллера (`:248-258`).
Approval: `CreatePlayerObject=false`, игрока создаёт серверный бутстрап вручную
(`:196-214`); `PeerConnected` → очередь → бюджет 4 спавна/кадр →
`SpawnAsPlayerObject(clientId,false)` (`GlobalMotionPlayerBootstrap.cs:145-155,205-315`).
Legacy-хост через `NetworkManagerController.StartHost` (`:1033-1080`) в текущей
сериализации **недостижим**: `PrepareGlobalMotionStart` при enforce-профиле требует
не-null coordinator на том же GO (`NetworkManagerController.cs:55-64`, подтверждено
главным агентом) — а он null; сам координатор пишет «legacy game has neither this
component nor its configuration installed» (`GlobalMotionSessionCoordinator.cs:13-15`);
плюс reserved-протокол без профиля запрещает старт (`NetworkManagerController.cs:57-59`).

### 1.2 КЛИЕНТ-1 (pure client) — сломан в точке старта [P0-1]
Connect по IP (`MainMenuWindow.cs:519`, `NetworkTestMenu.cs:108-114`) →
`ConnectToServerCoroutine` (`NetworkManagerController.cs:1141-1172`):
`PrepareGlobalMotionStart(Client)` → coordinator null → **false → `yield break`,
`StartClient` не вызывается** (`:1172`). Отдельного пилотного клиентского входа
нет (grep `StartPilotClient` — 0 совпадений, подтверждено главным агентом).
Даже legacy-старт мимо профиля отобьётся о пилотного хоста: hello-валидация +
`ForceSamePrefabs` (58 префабов vs 1 на хосте).

### 1.3 КЛИЕНТ-2 (позднее подключение)
Та же блокировка старта. Серверная сторона пилота к N-му клиенту готова
(approval по hello + `CanAcceptScenePeer` `GlobalMotionNetworkStartup.cs:207-210`,
очередь планов, план на каждого из `TryGetPlayerPlan`),
но клиентского пути к ней нет. Все новые игроки получают **один и тот же**
`_spawnPosition`, если нет legacy-сейва на этот (транзиентный NGO) clientId
(`GlobalMotionPilotSpawnSource.cs:83-132`).

### 1.4 Legacy-путь (как задуман; где рвётся на 2+)
Хост: `NMC.StartHost` → локальный коннект → `OnPlayerConnected` (`:932-943`) →
`ClientSceneLoader` (подписка `ClientSceneLoader.cs:129-146`) → только если `IsHost`
грузит 3×3 вокруг (0,0) и телепортирует локального игрока в центр
(`:372-486`, ветка `:404-409`, телепорт `:436-467`), ожидание restore до 30 c (`:415-422`).
Scene-placed спавнит `ScenePlacedObjectSpawner` только по событиям **хостового** лоадера
(`ScenePlacedObjectSpawner.cs:28-42,105-111,135-207`, `destroyWithScene: true` `:198`).
Pure client начальную сцену с сервера не получает: `ServerSceneManager` нигде не
размещён (GUID-поиск: 0), его RPC начальной сцены (`ServerSceneManager.cs:272-305`) мёртв;
клиент спасается само-загрузкой в `Update` (`ClientSceneLoader.cs:180-228`).

### 1.5 Сцены при 2+ клиентах [P0-2]
Сцены грузит каждый пир по своему локальному игроку, а серверный спавн объектов —
только когда сцена загрузилась **на хосте**. Клиент в сцене, которую хост не грузил,
остаётся без серверных объектов (RPC → NRE/not spawned); выгрузка сцены хостом
уничтожает спавнённые с `destroyWithScene: true` объекты **для всех**, включая
стоящего там клиента-2 (`ScenePlacedObjectSpawner.cs:198`, `ClientSceneLoader.cs:988-1017`).
Серверной координации «кто в какой сцене» в живом пути нет.

### 1.6 Floating Origin: два параллельных мира [P0-3]
Legacy `FloatingOriginMP` — `MonoBehaviour` (`FloatingOriginMP.cs:39`, подтверждено),
его «RPC» (`BroadcastWorldShiftRpc :497`, `RequestWorldShiftRpc :549-602`) NGO по сети
не доставляет; префаб камеры — режим Local: каждый пир сдвигает свои roots по имени
(`GameObject.Find :815`), порог по локальному игроку. Пилотный rebase — серверная
транзакция именным сообщением `FO06_REBASE_SHIFT` (`GlobalMotionControlledRebaseSlice.cs:103-104,756-775`),
клиентский F8 отклоняется (`:241-256`), автотриггер только по серверному локальному
игроку (`:164-184`), скоуп — только `WorldScene_0_0`.

## 2. Дефекты

### P0-1. Pure-клиент не стартует; пилотного клиентского входа не существует
`NetworkManagerController.cs:55-64,1172` + `BootstrapScene.unity:5997` (null) +
`GlobalMotionPilotProfile.asset:15` (enforce) + reserved protocol (`61446`).
Single-player/хост-пилот работают и маскируют; клиент-1 упирается в `yield break`
до `StartClient`. Это незавершённая миграция, а не случайный null.

### P0-2. Серверные сцены живут по локальному игроку хоста
См. 1.5. Клиент в чужой сцене — без объектов; выгрузка хоста убивает мир клиента-2.
`ServerSceneManager` существует только мёртвым кодом (не размещён; его
`_clientLoadedScenes` даже в мёртвом коде заполняется пустым сетом, `:166`).

### P0-3. Legacy FloatingOriginMP не синхронизируется между пирами
RPC на `MonoBehaviour` мёртв (`FloatingOriginMP.cs:39,497,549`); Local-режим:
сдвиг по каждому пиру в своё время, у позднего клиента `_totalOffset=0`, актёры
(NetworkTransform вне roots) остаются на серверных координатах — разрыв до шага 10000.

### P1-1. `unloadDistance = 10000` при шаге сцен 79999 — thrashing
`BootstrapScene.unity:733-734` (подтверждено) против `ClientSceneLoader.cs:216-257`:
прелоад соседа у границы тут же выгружается как «дальше 10000 от центра». Гарантированный
preload→unload цикл у каждой границы, жёсткий кат сцены под игроком.

### P1-2. Pure client: начальная сцена не приходит с сервера
Загрузка 3×3 — только ветка `IsHost` (`ClientSceneLoader.cs:404-409`); клиент зависит
от само-загрузки по уже восстановленной позиции и от `FindLocalPlayer` (защита от
scene-placed пустышки `:488-564`). Гонка при позднем подключении/restore в чужую сцену.

### P1-3. Build Settings: сцен 4_*/5_* нет, 0_4…3_5 — disabled-фантомы
Реестр заявляет 6×4 (`SceneRegistry.cs:15-18`); в билде включены только `0_0…3_3`
(подтверждено главным агентом чтением `EditorBuildSettings.asset`: колонки `_4`,`_5` —
`enabled: 0`, записей `4_*`/`5_*` нет вообще; файлы сцен на диске есть).
`LoadSceneAsync` вернёт null → `ClientSceneLoader.cs:956-963` молча снимает сцену
(лог выключен). В редакторе маскируется.

### P1-4. Пилотный хост = ровно 1 префаб: legacy-динамический спавн мёртв
Подмена реестра (`GlobalMotionNetworkStartup.cs:66-76`), профиль — 1 запись.
Любой legacy `Instantiate().Spawn()` в пилотной сессии клиентам не реплицируется;
`ForceSamePrefabs: 1` отсекает legacy-клиента ещё до approval.

### P1-5. Dedicated server мир не грузит
`-server` → `StartServer` (`NetworkManagerController.cs:260-264`), но загрузка начальной
сцены — только `IsHost`-ветка, спавн мира — только по хостовому `OnSceneLoaded`.
Для хост-модели не критично; для выделенного сервера — блокер.

### P1-6. Реконнект: счётчик попыток сбрасывается каждой попыткой; гонка shutdown
`ConnectToServerCoroutine` обнуляет `_reconnectAttempts` (`:1149-1150`) — лимит не работает;
при listening — фикс. ожидание 0.25 c (`:1153-1158`) против признанных в коде до 2 c
поллингом (`:1246-1266`); `TryPrepare` глобального пути требует полностью остановленную
сеть (`GlobalMotionNetworkStartup.cs:114`). Плюс `Disconnect()` (`:1191-1206`) не зовёт
`ResetForMainMenu` лоадера (это делает только `ShutdownForMainMenuCoroutine :1269-1276`)
→ stale-сцены при переподключении в том же процессе.

### P2-1. Поиск трансформов игроков: одна попытка / вечная рекурсия
`ServerSceneManager`: один `WaitForSeconds(0.5)`, не нашёл → warning (`:142-177`).
`PlayerChunkTracker`: рекурсивный перезапуск корутины без отмены при disconnect
(`:143-210`), цикл `FindObjectsByType` каждые 0.5 c.

### P2-2. Спам корутин поиска игрока каждый кадр
`ClientSceneLoader.Update` при `!_isInitialized` зовёт `FindLocalPlayer()` каждый кадр,
тот стартует новую `WaitForPlayer()` (`:163-170,525-626`) — до 60 корутин/сек.
На хосте с 3 клиентами висят лишние `UpdatePlayerTransformAfterSpawn` (`:302-316`).

### P2-3. Observer-фильтрации нет; единственный фильтр мёртв и глобально сломан
`Spawn()` без observation-прав — спавн всем и всегда. `SceneBoundNetworkObject`
не размещён и пишет **статический** `CheckObjectVisibility` на каждый объект
(`SceneBoundNetworkObject.cs:43-47`) — «побеждает» последний, применяется ко всем.

### P2-4. Фиксированные задержки вместо подтверждения загрузки
`WaitForSeconds(1)` перед показом объектов (`ServerSceneManager.cs:242-246`);
busy-poll restore до 30 c на хосте (`ClientSceneLoader.cs:417-422`).

### P2-5. Пилотный спавн: все в одну точку; ключ сейва — транзиентный clientId
Одинаковый план (`GlobalMotionPilotSpawnSource.cs:83-87`); `_legacyMissed.Add` **до**
чтения (`:98-101` — временный сбой = вечный fallback сессии); ключ `TryLoadCorrectedPlayer(clientId)`
(`:105`) — в следующей сессии другой человек под тем же NGO-id получит чужую позицию.

### P2-6. Pilot rebase: поздний клиент без кумулятива; автотриггер — только хост-игрок
Broadcast — только текущим клиентам (`GlobalMotionControlledRebaseSlice.cs:756-775`);
клиент после сдвигов стартует с кумулятивом 0 (частичная компенсация spawn-seed —
гипотеза). Скоуп пилота — только сцена 0_0.

### P2-7. Чанковые RPC — броадкаст каждому по одному (N×M)
`PlayerChunkTracker.cs:334-352` — `[ClientRpc]` без `ClientRpcParams`, фильтр внутри;
компонент мёртв, пункт — про будущее включение.

### P3
- `NetworkPlayerSpawner` теряет подписку при null Singleton, лог-сет никогда не чистится (`:47-96`).
- `NetworkManagerController.Awake` создаёт ~20 клиентских синглтонов безусловно, на сервере тоже (`:156-255`).
- Сериализованный `playerTransform` лоадера указывает на префаб-ассет (`BootstrapScene.unity:726`).
- `OnNetworkDespawn` мёртвых менеджеров без null-check Singleton (`ServerSceneManager.cs:87-93`).
- Выгрузка сцены снимает её из `_loadedScenes` до завершения unload; reload-during-unload без защиты (`ClientSceneLoader.cs:988-1017`).
- `FloatingOriginMP`: `FindObjectsByType<Transform>()` на каждый сдвиг, `FindObjectsByType<NetworkObject>` в `GetWorldPosition` (`:307,945-956`).

## 3. Гонки и порядок инициализации (кратко)

| Место | Суть | Риск |
|---|---|---|
| `NMC.Awake` (`:127-255`) | ~20 `Create*ClientState` с `FindObjectsByType`, без `DefaultExecutionOrder` | дубли roots при ином порядке Awake; цена старта на всех ролях |
| `NMC.OnEnable` (`:910-919`) | подписки только если поле уже не null | потеря подписок, если NM создан позже |
| `ClientSceneLoader.Start` (`:129-146`) | событие коннекта хоста до Start теряется | спасает ветка уже-listening + поллинг (P2-2) |
| `CSL.Awake` (`:16-42`) | дубль лоадера `Destroy(gameObject)` целиком | сносит и `GlobalSceneSourceMarker` на том же GO |
| `ScenePlacedObjectSpawner.Start` (`:28-61`) | стартовый вызов — no-op до сервера | `StartHost` до `Start` спавнера = Bootstrap-объекты не заспавнятся |
| `TryPrepare` (`GlobalMotionNetworkStartup.cs:110-184`) | реестр→hello→approval-подписки→инсталл bootstrap | порядок корректен; bootstrap при инсталле не вправе трогать конфиг |
| Approval ↔ Connected (`:196-232`) | `Connected` требует `_approved.Remove` | **гипотеза:** если NGO не дёргает approval для hostLocal — первый коннект шатдаунит всё |
| `PilotRuntime.PrepareAndStartHost` (`:72-272`) | retire→load→audit→стабилизация 120 кадров→TryPrepare→StartHost | при in-flight legacy-загрузке пилот не стартует вообще (`:86-90`) |
| `ControlledRebaseSlice.Update` (`:144-210`) | регистрация handler’а добирается поллингом | сдвиг в окне регистрации теряется (CustomMessaging не буферизуется) |

## 4. Живые и мёртвые реализации (размещение проверено по GUID в сценах/префабах)

| Система | Размещена? | Статус |
|---|---|---|
| `ClientSceneLoader` | да (Bootstrap `Runtime`) | живой legacy-лоадер, хост-центричный (P0-2) |
| `ScenePlacedObjectSpawner` | да | живой legacy-спавнер; в пилоте сам себя отключает |
| `NetworkPlayerSpawner` | да | только диагностика; имя вводит в заблуждение |
| Пилот (`GlobalMotionPilotRuntime/Startup/PlayerBootstrap/NativeExecutor`) | да, на NM GO | живой хост; клиентского входа нет (P0-1) |
| `ServerSceneManager` | **нет** | мёртв: координация сцен по клиентам, начальная сцена, NetworkHide/Show |
| `SceneBoundNetworkObject` | **нет** | мёртв + сломанный статический фильтр (P2-3) |
| `WorldSceneManager` | **нет** | мёртв: посредник scene↔chunk |
| Чанковый стек `WorldStreamingManager/WorldChunkManager/ChunkLoader/PlayerChunkTracker/ChunkNetworkSpawner/ProceduralChunkGenerator/StreamingTest*` | **нет** (ни один) | мёртв; включение как есть = двойной стриминг поверх сцен 80k |
| `FloatingOriginMP` | только префаб камеры (Local) | legacy; сеть мертва (P0-3) |
| NGO `NetworkSceneManager` компонент | отсутствует при `EnableSceneManagement: 1` | автосоздание в NGO 2.13 — **гипотеза**; экзекутор пилота опирается на `manager.SceneManager` |
| Спавн игрока | NGO auto / пилотный ручной | взаимоисключающие; утверждение AGENTS.md «NetworkPrefabsList не присвоен» устарело |

## 5. Оптимизация спавнов/трафика

- Пилот: хост грузит сцену один раз до `StartHost`, экзекутор переиспользует инстансы —
  **двойной загрузки нет**. Legacy: хост грузит 3×3, но P1-1 тут же выгружает/перегружает
  соседей у границ; клиенты грузят свои копии сами.
- Спавн: legacy спавнит **все** объекты сцены разом в одном кадре
  (`ScenePlacedObjectSpawner.cs:182-207`); пилот режет бюджетом 4 кадр для игроков.
  Поздний клиент получает полный спавн-снапшот всех ранее заспавненных объектов.
- Observer/AOI нет: всё реплицируется всем клиентам независимо от сцены/дистанции;
  хост платит трафик всех сцен всем. Ограничитель — только `TickRate 30`.
- Rebase-телепорт: `Teleport` на **всех** NetworkTransform сцены после сдвига
  (`GlobalMotionControlledRebaseSlice.cs:594-620`) — разовый всплеск на каждый автосдвиг.

## 6. Гипотезы (требуют 2 клиентов, ParrelSync/MPPM или 2 билда)

1. Approval hostLocal: дёргает ли NGO колбэк для локального хоста, или первый коннект шатдаунит NM.
2. Автосоздание `NetworkSceneManager` при отсутствии компонента в сцене.
3. Тайминг `OnClientConnectedCallback` vs `PlayerObject` при позднем коннекте.
4. Дубли authored-копий сцен на pure client (локальные hash=0 объекты vs реплики).
5. Компенсация кумулятива rebase позднему клиенту через spawn-seed — для каких именно пересчётов.
6. Потеря rebase-сообщения в окне регистрации handler’а.
7. Reload-during-unload и NetworkShow раньше загрузки сцены.
8. Dedicated server: дыра или осознанная неподдержка.

## 7. План шагов (детали и приёмка — в `07`/`08`)

0. Базовая линия: хост-пилот + pure client → подтвердить `yield break` на
   `PrepareGlobalMotionStart(Client)`.
1. P0-1: `StartPilotClient` (retire→load 0_0→refresh→TryPrepare(Client)→StartClient)
   **или** честный legacy-клиент без enforce-профиля. Варианты взаимоисключающие — выбор владельца.
2. P0-2/P1-1/P1-2: серверный refcount сцен по клиентам; выгрузка только пустых;
   `unloadDistance > SCENE_SIZE`; начальная сцена — серверным RPC.
3. P1-3: включить сцены `4_*`/`5_*` в Build Settings, убрать фантомы.
4. P0-3: FloatingOriginMP — либо только локальный визуальный сдвиг, либо честный
   `NetworkBehaviour` с серверным триггером и снапшотом кумулятива позднему клиенту.
5. P1-4: расширить пилотный реестр legacy-префабами или явно задокументировать «пилот = только каталог».
6. P1-6/P2-2: реконнект без сброса счётчика, ожидание teardown поллингом,
   `Disconnect` = `ShutdownForMainMenu` по сбросу лоадера, один поиск игрока без спавна корутин.
7. P2-5/P2-6: спавн по кольцу + стабильный playerId в ключе сейва; snapshot кумулятива
   новому клиенту при коннекте; автотриггер по всем игрокам.
8. Наблюдаемость: включить логи спавнера/лоадера на время тестов; лог «clientId →
   PlayerObject → сцена → кумулятив» на сервере.
