# T-MPREV01 шаг 2 — Player: движение, посадка, смерть, скиллы, визуалы

> Источник: аудит сабагента №2; главные места перепроверены главным агентом:
> `TeleportServerRpc`/`SubmitSwitchModeRpc` Everyone (`NetworkPlayer.cs:1999,2716`),
> гейт посадки через `CanPlayerUse` (`NetworkPlayer.cs:2014-2015` +
> `MetaRequirementRegistry.cs:65` fail-closed `if (!IsServer) return false`),
> `Interpolate=false` форсится (`NetworkPlayer.cs:537`),
> `positionCorrectionThreshold = 99999f` (`:285`). `<S>` = `Assets/_Project/Scripts/`.

## 1. Карта управления и репликации

**Спавн.** NGO auto-spawn PlayerPrefab (`NetworkPlayerSpawner` — только диагностика).
`NetworkPlayer.OnNetworkSpawn` (`:502-649`): сцена-пустышка `PlayerSpawner` на хосте
гасится гардом по компоненту-маркеру (`:560-576,1090-1093`). Legacy [L]: NT в префабе
`Owner`+`Interpolate=1` на ассете, но рантайм форсит `Interpolate=false` всем и
`AuthorityMode=Owner` только owner'у (`:534-540`). Global [G]: пилотный префаб без NT —
`GlobalMotionReplicator`+`GlobalMotionPoseAdapter`. Ветка owner: камера, скилл-инпут,
компаньоны; чужие реплики: контроллер **выключен** (`:625-628`). Восстановление позиции —
корутина только на сервере (`:644-647`): [L] ждёт сейвы до 30 c (`:688-707`),
[G] ждёт корабль/паром (`:731-847`).

**Пешее движение.** `Update` гейтится `IsOwner` (`:1163`). Инпут — прямой поллинг
`Keyboard/Mouse.current` через `InputBindingsConfig` (линейный `FindActionBinding`
на каждый вызов, `InputBindingsConfig.cs:224-231`); отдельный `PlayerInputReader`
никто не слушает, его `Update` крутится на всех пирах вхолостую.
`ProcessMovement` — **в Update, не FixedUpdate** (`:1554-1719`): platform carry,
камера — свой `SpringArmCamera` (Cinemachine в пути игрока не участвует), ветер,
прыжок (`SubmitJumpRpc`), гравитация, DEX-мультипликатор, единый `CC.Move`
с root-motion. `FixedUpdate` почти пуст: серверная коррекция отключена
(порог 99999), `Slerp(rotation,rotation)` — no-op (`:1510-1523`).

**Репликация [L].** NT Owner-authority, позиция ступеньками сетевого тика без
интерполяции на remote-пирах; серверной перепроверки нет (`ApplyServerPositionRpc` —
пустой стаб `:2686-2692`).
**Репликация [G].** Owner публикует позу → `SubmitOwnerMotionRpc` (unreliable) →
сервер `GlobalMotionAdmission` (sender/binding/seq/±time/rate 120/с burst 8) →
валидатор `ValidateCandidate` — только конечность/внутри фрейма; **лимита
скорости/дистанции нет** (`GlobalMotionAdmission.cs:51-87`,
`GlobalMotionPoseAdapter.cs:256-260`) → ретрансляция всем, reliable-keyframe 1/с.
Remote сэмплирует с задержкой 0.1 c (`:460-461`), пишет трансформ напрямую.
Предикта у owner нет: owner-CC истина.

**Корабль.** Пилот (owner, `_inShip`) → `SendShipInput` (дедуп+heartbeat 0.1 c) →
`SubmitShipInputRpc` → сервер `ShipController.FixedUpdate` только на сервере
(усреднение пилотов с таймаутом 0.4 с, топливо, силы, кламп скорости); состояния —
NV. Подробно — шаг 3.

**Посадка.** F → `MetaRequirementClientState.RequestCanUse` → ответ владельцу →
`SubmitSwitchModeRpc()` `[Rpc(SendTo.Everyone)]` (`:1999-2126`), тело — **на каждом
пире на его локальной копии**: парентинг к `ShipRoot`, CC off, `AddPilot`.
`AddPilotRpc/RemovePilotRpc` защищены эталонно (`sender==ServerClientId`).

**Смерть/респавн.** Урон только сервер (`PlayerTarget.ApplyDamage`, HP — NV).
`SetInputEnabled(false)` и триггер `Death` — только на копии, где исполнился урон
(сервер). Респавн: `TeleportToClientRpc` всем пирам + HP 30% (`PlayerRespawnTracker.cs:270-525`).
Падение в пустоту — серверный трекер (`:83-220`).

**Бой.** `SkillInputService` (owner-only) поллит биндинги; цель — локинг или
`TargetFinder` (raycast 30 м / ближайшая видимая 15 м с LOS). Презентация и RPC —
сразу (T-CB20 S3). Сервер `CombatServer`: Owner + rate 10/с, learned/weapon-mask/
throwRange+боезапас (списание до резолва), `PendingSkillCast` по hit-moment,
перепроверка range/LOS по **текущим** позициям в момент резолва, бродкаст
`SkillCastStarted` всем; владелец свой бродкаст игнорирует. Это сильная часть.

**Камера/MotionBricks/визуалы.** Камера — только owner `SpringArmCamera`
(platform SphereCast каждый LateUpdate). MotionBricks runtime — `#if UNITY_EDITOR`,
owner-only, по сети не реплицируется (UDP локально, аллокации каждый Update).
Equipment/Skills снапшоты — **только owner'у** (`NetworkPlayer.cs:2995-3024`).

## 2. Дефекты

### P0-1. Посадка чистого клиента мертва [подтверждено главным агентом]
В теле Everyone-RPC посадка гейтится `MetaRequirementRegistry.CanPlayerUse`
(`NetworkPlayer.cs:2014-2015`), а тот на не-сервере всегда `false`
(`MetaRequirementRegistry.cs:65`). Client1: локальное исполнение возвращает,
`_inShip=false`, WASD ходит пешком. Host-исполнение на копии Client1: ключ ок →
сервер считает Client1 пилотом, копия парентится. Client2 — как Client1, заблокирован.
Итог: три пира — три состояния игрока; если Host пилотирует тот же корабль — host-копия
Client1 уезжает, а NT/Global тянет её обратно каждый тик (двойная позиция/рывки).

### P0-2. Авторство движения всецело у клиента
[L] NT Owner + `Interpolate=false` + коррекция отключена (99999 + пустой стаб).
[G] admission без displacement-лимита; после выхода с корабля валидатор буквально
`_ => true` (`:2295`). Модифицированный клиент двигает CC ×5/сквозь стены — Host и
Client2 видят ровно это, а `CombatServer` считает range/LOS по той же позиции.
Нормальный клиент с лагом на [L] — ступеньки тика без сглаживания у наблюдателей.

### P0-3. `TeleportServerRpc` — Everyone, без проверки владельца
`NetworkPlayer.cs:2715-2787` (подтверждено). В [G] блокируется
`RejectLegacyCoordinateWrite`, в [L] защиты нет. Потребители легитимные — первичный
спавн и админка. Сценарий: self-teleport чит; вызов на чужом объекте — позиция жертвы
фликает между серверной точкой и owner-потоком.

### P1-1. `SubmitSwitchModeRpc` любым клиентом на любом игроке
Нет `InvokePermission=Owner`, нет `sender==OwnerClientId`; корабль ищется по локальной
позиции копии на каждом пире; выход ключей не требует. Client2 может высадить/посадить
Client1 (ключ проверяется по отправителю). Детали — шаг 3 (P0-1 там же).

### P1-2. Респавн любого игрока любым клиентом
`PlayerRespawnTracker.cs:380-394` — оба ServerRpc `Everyone` без sender==owner:
спам `ForceDefaultRespawn` на чужом трекере = непрерывные телепорты жертвы.

### P1-3. Смерть не отключает movement owner'а и не видна remote-пирам
`SetInputEnabled(false)` и Death-триггер — только серверная копия; owner продолжает
двигаться 1.5 c и реплицировать ходьбу всем (стоп только на скиллах).
`IsAlive()` fail-open при неинициализированном HP (`PlayerTarget.cs:286`).

### P1-4. Чекпоинт респавна не живёт на сервере; телепорт включает CC на репликах
`_currentRespawnIndex` — plain без репликации; триггер чекпоинта срабатывает только
там, где CC включён (owner/хост-игрок) → серверный респавн берёт fallback index 0.
`TeleportToClientRpc` безусловно `_controller.enabled=true` на **всех** пирах,
включая remote-реплики, где CC по дизайну выключен, — чужое тело оживает в физике.

### P1-5. Подбор прячется у всех ДО ответа сервера; гриферские Hide/Open
`Collect()` ждёт сервер, но тут же `HidePickupRpc(Everyone)` прячет ближайший предмет
в 3 м на каждом пире (`:2586-2630`). Отказ сервера (полный инвентарь) скрытие не
откатывает: предмет мёртв для всех до релоада сцены. `HidePickupRpc`/`OpenChestRpc`
без permission-гейтов. Дополняется P0-2 шага 4 (серверный минт тем же путём).

### P1-6. Визуалы Equipment и кастомизации ВСЕХ игроков = локальный игрок
Снапшоты летят только owner'у, `EquipmentClientState` — один `CurrentSnapshot` на
процесс; апплаер **каждой** реплики подписан на этот синглтон без проверки владельца
(`CharacterEquipmentVisualApplier.cs:70-134`); кастомизация так же + чтение
`customisation_<LocalClientId>.json` для каждой реплики (`:107-151`).
Client2 видит Host и Client1 в своём теле/снаряжении.

### P1-7. Remote-анимация локомоции отсутствует
Параметры аниматора ставит только owner из `ProcessMovement`; `NetworkAnimator`
в префабах нет; триггер прыжка — только owner (`SubmitJumpRpc` — только серверу);
gather-анимация — только owner'у. Наблюдатель видит «скольжение» в idle-позе.
Работает только каст-презентация по бродкасту.

### P1-8. Экономика через клиентские параметры
Pickup по клиентской точке без серверной привязки к объекту — см. шаг 4 (P0-2).
`CollectNpcLootServerRpc` (`:2633-2648`): серверная проверка существования есть,
**дистанции нет** — лут по любому наблюдаемому NetworkObjectId из любой точки карты.

### P2-1. Ship-input без серверного rate-limit
`SubmitShipInputRpc`: только membership/docked/engine + кламп осей; лимита RPC/с нет
(у combat — 10/с). Клиентский дедуп — добровольный.

### P2-2. Пассажир палубы: carry по NT-ступенькам, горизонталь без капа (гипотеза)
SphereCast каждый кадр owner'а; дельта корабля с NT; капы только по Y.
При ~40 м/с и 30 Гц шаг ~1.3 м — `CC.Move` может вытолкнуть пассажира; сервер увидит
падение → ship-rescue телепорт → рывок у наблюдателя. Настройки NT кораблей не сверялись.

### P2-3. Late-join/restore: игрок виден не на месте до 30 с (гипотеза по динамике)
До restore реплика на дефолтном спавне; [G] очередь с дедлайном 60 c.
Дропнутый PickupItem спавнится динамически — при неполном реестре префабов поздний
клиент его может не получить (legacy-состав реестра — гипотеза аудитора).

### P2-4. Jump-XP фарм
`SubmitJumpRpc` (Owner) → `StatsServer.OnJumped` без grounded/rate проверки
(`StatsServer.cs:404-410`) — спам со стоящего места фармит DEX-XP.

### P3
- `PlayerInputReader.Update` без гейтов на всех пирах, подписчиков нет.
- Легаси `PlayerController` отключён только при спавне, сам двигает любого включённого.
- `ShipInputReader` включается на каждом пире при посадке и читает **локальную** клавиатуру.
- Fallback камеры `FindAnyObjectByType<SpringArmCamera>()` может подхватить чужую камеру.
- `PlayerAttacker.CanAttack` fail-open при `CombatServer==null` (`:191`).
- `EquipmentServer.RequestEquipRpc`: результат `RemoveItems` не проверяется (`:213-217`).
- Y-guard `SkillAnimationPlayer.LateUpdate` пишет `transform.position` на любой копии —
  гипотеза конфликта писателей на remote-презентации.
- `PlayerStateMachine.cs` — параллельная легаси-машина посадки; если висит в сцене — второй писатель.

## 3. Серверный авторитет: таблица (сокращённо, детали — в отчёте аудитора)

| RPC | Permission | Сервер проверяет | Итог |
|---|---|---|---|
| `TeleportServerRpc` | Everyone | ничего ([G] только reject legacy) | **P0-3** |
| `SubmitSwitchModeRpc` | Everyone (дефолт) | ключ отправителя; sender==owner нет | **P1-1** |
| `RequestRespawn*` | Everyone | ничего | **P1-2** |
| `HidePickupRpc`/`OpenChestRpc` | Everyone | ничего | **P1-5** |
| `SubmitJumpRpc` | Owner | только валидность id | **P2-4** |
| `CollectNpcLootServerRpc` | Owner | существование объекта, не дистанцию | **P1-8** |
| `RequestPickupRpc` | Owner | дистанцию клиентских точек, наличие места | **шаг 4 P0-2** |
| `SubmitShipInputRpc` | Server | пилот ли, docked, engine; осей кламп | OK, нет rate-limit |
| `ToggleEngineServerRpc` | Server | пилот ли | OK |
| `RecallShipToPadServerRpc` | Everyone | владение; цена/пад серверные (клиентские игнорируются) | OK — образцовый паттерн |
| `RequestAttackRpc`/`RequestSkillCast*` | Owner | learned/mask/источник/cooldown/range/LOS, rate 10/с | OK |
| `RequestLearnSkillRpc` | Owner | серверный TryLearn + rate 5/с | OK (кроме fail-open шага 4) |
| `RequestEquipRpc` | Owner | владение предметом, слот, скиллы | OK, кроме непроверенного RemoveItems |
| `AddPilotRpc/RemovePilotRpc` | Everyone-атрибут | `sender==ServerClientId` | OK — эталон |

Итог: боевой контур авторитетен; неавторитетны движение, телепорт, смена режима,
респавн, pickup/loot-видимость, XP за прыжок.

## 4. Перфоманс горячего пути игрока

- `Update` owner'а: `FindNearestInteractable()` до 3 раз за кадр
  (конец Update + F/E ветки) — реестры без аллокаций, работа есть; hint троттлится 5 Гц.
- `ProcessMovement` в Update: SphereCast платформы каждый кадр; DEX-мультипликатор
  (dict lookup + компаньоны) каждый кадр при движении; ~15 вызовов биндингов за кадр,
  каждый — линейный `FindActionBinding`; 5× `Animator.Set*`.
  Движение зависит от FPS рендера (гипотеза: туннелирование на низком FPS).
- `SkillInputService.Update`: цикл по биндингам + `TryGetComponent<PlayerTarget>`
  каждый кадр; на нажатии `FindObjectsByType<NpcTarget>()` с аллокацией массива +
  до 8 LOS-raycast; при cache-miss — `Resources.LoadAll<SkillNodeConfig>`.
- Камера (только локальный пир): SphereCast платформы каждый LateUpdate +
  `GetComponentInParent<CharacterController>` на хите.
- Global-адаптер: `GetComponentsInChildren(true)` на актёра каждый LateUpdate
  (в переиспользуемые списки) — для 3 игроков ок, для массовых дорого.
  `Physics.SyncTransforms` амортизирован координатором — хорошо.
- MotionBricks (Editor): `MemoryStream+ToArray` каждый Update + `new float[539]` на пакет.
- Редкие тяжёлые: `FindObjectsByType<ShipController>` на каждый респавн;
  `FindObjectsByType<PickupItem>` в Hide/Open RPC.

## 5. План (порядок важен)

1. Посадка как серверная транзакция: `SubmitSwitchModeRpc` → Server+Owner, корабль
   сервер ищет сам по серверной копии отправителя, валидирует ключ/дистанцию/docked,
   парентит и шлёт подтверждение всем. (P0-1, P1-1; детали шага 3.)
2. Закрыть Everyone-RPC движения: Teleport/Respawn — Owner + sender==owner в теле;
   Hide/Open удалить — скрытие только сервером по pickupId после успеха.
3. Валидация перемещения: [G] displacement-правило в OwnerRules; [L] коррекция с
   реальным порогом/снапом.
4. Реплицируемая смерть: NV `IsDead`, по нему owner гасит input/CC и играет Death.
5. Серверный чекпоинт: индекс — серверное поле, триггер шлёт серверу; Teleport не
   включает CC не-owner репликам.
6. Per-player визуалы: снапшоты по OwnerClientId (NV/broadcast с владельцем),
   апплаеры применяют только своё; remote-локомоцию — NetworkAnimator или пересчёт
   из дельты реплицированного трансфорда.
7. Серверный учёт пикапов/лута: netId, серверный collected, дистанция до объекта.
8. Rate-limits: ship-input ~20/с, jump-кулдаун/событие 0.3 c.
9. Perf: троттлинг interactable-поиска, кэш словаря биндингов, реестр NpcTarget.
10. Отдельный прогон пассажира и late-join (гипотезы P2-2/P2-3 подтвердить до фиксов).
