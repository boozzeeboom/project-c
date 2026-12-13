# T-MPREV01 шаг 4 — Trade / Gathering / Knowledge / Skills / Equipment: серверный авторитет экономики

> Источник: аудит сабагента (Trade-домен), выборочно перепроверено главным
> агентом чтением кода: админ-RPC (`MarketServer.cs:764-816`,
> `InventoryServer.cs:153-160`) — подтверждено дословно; Pickup без netId
> (`InventoryServer.cs:169,189`, `InventoryWorld.cs:445-453`,
> `PickupItem.cs:341`) — подтверждено; Sell без проверки результата
> (`TradeWorld.cs:794`) — подтверждено. Остальные ссылки — по отчёту аудитора.
> Код не правился.

## 0. Итог одной фразой

Ядро торговли/контрактов/скиллов серверно-авторитетно: клиент нигде не
присылает цену/награду/«у меня есть предмет», всё пересчитывается из
серверного состояния, а в главном потоке гонок check-then-act между двумя
RPC нет. **Периметр** при этом открыт: Pickup не привязан к мировому объекту
(минт и бесконечный дубль), админ-RPC без проверки привилегий, ShipCargo без
проверки зоны, а Sell/Equip не проверяют результаты персистентности
(тихие потери и дубли при сбоях). Чинить надо периметр и транзакционность,
а не формулы цен.

## 1. Карта транзакций

### 1.1 Buy
Клиент `MarketClientState.cs:140` → `[Rpc(SendTo.Server, Owner)]`
`MarketServer.cs:144-147` (clientId из сендера) → rate-limit 30/мин
(`:148,733-757`) → зона (`:149-153,726-731`) → `TradeWorld.TryBuy`
(`TradeWorld.cs:643-650`): валидация qty/id, режим рынка, цена
пересчитывается **на сервере** (`:675-679`), комиссия+соцпрофиль+bulk+фракция
(`:683-692`), кредиты, `warehouse.TryAdd` до списания с откатом `TryRemove`
при провале (`:693-710`), сток/цена/склад/`SaveAll()` (`:713-723`),
TargetRPC-снапшот только покупателю + событие (`MarketServer.cs:154-169`).

### 1.2 Sell
Зеркально (`MarketServer.cs:172-198` → `TradeWorld.cs:732-805`), но:
сначала `TryRemove` товара (`:782-786`), затем начисление — **результат
`TryModifyCredits` игнорируется** (`:794`, подтверждено), результаты
`SetWarehouse`/`SaveAll` тоже не проверяются (`:796-801`), клиенту уходит
`TradeResult.Ok` безусловно (`:804`).

### 1.3 Load/Unload warehouse ↔ cargo
`MarketServer.cs:200-254`: зона + `IsShipInZone` + ownership
`KeyRodInstanceWorld.IsOwnerOfShip` (`:216,244`) → ядро
`TradeWorld.cs:817-854,964-989` (pre-check лимитов трюма `:871-922`, откат
при отказе) → `SetWarehouse`+`SetCargo` (**результаты не проверяются**,
`:848-849,983-984`).
Параллельный путь `ShipCargoServer` (курс обмена инвентарь↔трюм,
`:86-215,221-350`): владелец проверяется, **зоны/дистанции нет вообще** → P1-4.
`ExchangeServer` зону проверяет (`:127,204,319-324`).

### 1.4 Контракты — образец для остальных
`ContractServer.cs:157-389` (Owner-RPC, зона по локациям, владелец корабля).
Ядро: Accept с полным откатом при провале `SaveAll`
(`ContractWorld.cs:641-689`); ReceiveCargo идемпотентен по кораблю
(`:725-738`); Complete: повтор → `Ok` без двойной выплаты (`:827-828`),
груз списывается до награды, при провале `SetCredits`/`SaveAll` — откат
(`:921-981,997-1094`). Самый аккуратный код экономики.

### 1.5 Gather
F → MetaRequirement → `GatheringClientState` → `[Rpc(SendTo.Server, Everyone)]`
`GatheringServer.cs:317-318` → rate-limit 30/мин → повторный F по своему узлу
= **отмена** сбора (`:328-341`) → дистанция по серверной позиции игрока
`sqrMagnitude <= (GatherRange+0.75)²` (`:349-355`), тик 0.5 c с допуском `+2.5`
(`:179-187`) → `ResourceNode.CompleteGather` (`ResourceNode.cs:456-537`):
yield+bонусы, выдача по 1 шт. через `AddItemDirect` (частичная допустима),
снапшот собирателю, узел в `Idle`/`Depleted`.

### 1.6 Learn/Forget
`SkillsServer.cs:108-134` (Owner, rate-limit 5/сек) → `SkillsWorld.TryLearnSkill`
(`:214-313`): существует → не изучен (`:228-232`) → серверный гейт знания
`SkillVisibility.IsVisible` (`:236-242`) → пререквизиты → тиры STR/DEX/INT →
списание XP (`:287-302`) → `SaveCharacter` сразу (`SkillsServer.cs:127-133`).
Forget (`SkillsWorld.cs:317-336`): только «существует+изучен», XP не возвращается,
**без каскада на зависимые скиллы** → P1-3.
`SocialSkillService`: профиль из серверных изученных, множители клампятся на
сервере (`:143-180`) — скидки клиент не подделывает. Но кэш инвалидируется
глобальным `LearnVersion` любого игрока (`SocialSkillService.cs:35-48`).

### 1.7 Equip/Unequip/Replace
Equip (`EquipmentServer.cs:182-225`): `TryEquip` (`EquipmentWorld.cs:212-284`,
включая «предмет в инвентаре именно этого клиента» `:276`) → только после
этого `RemoveItems`, результат **лишь логируется** (`:213`). Unequip
(`:286-341`): слот чистится, `AddItemDirect` при полном инвентаре — провал
только в лог (`:325-329`), `SaveCharacter` безусловно → **предмет уничтожается**
(P1-2). Replace (`:233-284`): откат слота при провале возврата есть
(`:254-265`), финальное списание нового не проверяется (`:272-277`) → дубль.

### 1.8 Knowledge
Прямых клиентских RPC нет (grep пуст). Серверная выдача
`KnowledgeManager.UnlockAll` (`KnowledgeManager.cs:126-168`), источники:
pickup-предметы (`InventoryWorld.cs:1011-1024`), зоны-триггеры
(`KnowledgeRevealTrigger.cs:47-85`), VEIL-фабрики: клиент просит,
сервер перепроверяет завод и `dist<=500` (`QuestServer.cs:1657-1681`).

## 2. Подтверждённые дефекты

### P0-1. Админ-RPC без проверки привилегий (подтверждено главным агентом)
`RequestAdminSetCreditsRpc` (`MarketServer.cs:804-809`): только `IsServer` +
`AdminSetCredits(SenderClientId, amount)` (`:764-785`, кламп только снизу).
`RequestAdminInfiniteCreditsRpc` (`:811-816`) → `Update()` раз в секунду
доводит баланс до `999999999` (`:818-850`). `RequestAdminGiveItemRpc`
(`InventoryServer.cs:153-160`) → до 500 предметов за вызов, без rate-limit.
**Сценарий:** клиент-2 (не хост) шлёт `RequestAdminSetCreditsRpc(1e9)`.
Оговорка аудитора: доступность не-хосту зависит от owner-семантики NGO на
конкретных NetworkObject сцены (проект сам фиксирует, что `Owner` пропускал
любого игрока, `MarketServer.cs:308-314`), но явной проверки привилегий нет —
это дефект в любом случае; в релизе админ-RPC надо вырезать.

### P0-2. Pickup не привязан к мировому объекту: минт + бесконечный дубль (подтверждено)
- В `RequestPickupRpc` нет `pickupNetId`: клиент шлёт `itemId, typeByte,
  instanceId, worldPos, quantity` (`InventoryServer.cs:169`). Сервер не знает,
  какой объект подбирают, и **никого не потребляет**: picking-клиент делает
  только локальный `SetActive(false)` (`PickupItem.cs:341`).
- `TryPickup`: дистанция `worldPos↔playerPos > 5м` → отказ
  (`InventoryWorld.cs:441-447`), но `worldPos` — клиентский; `quantity<1` →
  клампится в 1, **верхней границы нет** (`:449`); `HasRoomForAdd` при
  свободных слотах всегда `true` (`:407-412`).
- `InventoryData.AddItem` режет на стеки в цикле без учёта `_maxSlots`
  (`InventoryData.cs:282-289`): `quantity=1e6`, `maxStack=50` → 20 000 стеков
  мимо лимита; `int.MaxValue` → ~43 млн итераций главного потока (фриз/OOM).
- **Сценарии:** (а) два легальных клиента у одного стака — оба подбирают его
  по кругу; (б) поддельный RPC с `worldPos`=своя позиция,
  `quantity=100000` — минт любого стакаемого предмета, далее продажа на рынок.
- **Drop** симметрично фиктивен: `worldPos` и `playerPos` оба от клиента
  (`InventoryServer.cs:221,225`), сервер спавнит PickupItem ровно в клиентской
  точке (`:242-268`) — дроп в любую точку мира.
- Частичная защита есть только у Key-предметов (`HasKeyInstance`,
  `InventoryWorld.cs:457-568`).

### P0-1 дополнение главного агента (AdminFacade/AdminBootstrap)
Тот же паттерн повторён на клиентской стороне: `AdminFacade.AdminGiveItem`
(`AdminFacade.cs:406-418`), `AdminSetCredits` (`:461-482`) и `SetInfiniteCredits`
(`:488-499`) при `!IsServer` **осознанно шлют те самые RPC** — то есть это не
случайно торчащий эндпоинт, а спроектированный путь «клиентская админка →
сервер», без проверки привилегий ни в фасаде, ни в обработчиках. Окно админки
открывается по F12 (`AdminRuntimeWindow.cs:151`) и без гейта хоста.
Смягчение, найденное главным агентом: `AdminBootstrap.cs:15-25` создаёт
админ-слой только `#if UNITY_EDITOR || DEVELOPMENT_BUILD`, в Release-билде
окна нет. Но: (1) серверные RPC-эндпоинты в Release остаются — модифицированный
клиент может слать их напрямую (доступность упирается в owner-семантику NGO,
см. гипотезы); (2) тесты двумя клиентами обычно идут именно в Editor/Dev —
там F12-админка доступна **любому** подключённому клиенту. Итоговая тяжесть:
P0 для dev/тестовой топологии, P0/P1 для Release в зависимости от проверки
сценовых владельцев — подтвердить в шаге 1.

### P1-1. Sell/Load/Unload: результаты персистентности игнорируются
Sell: `TradeWorld.cs:794,800-801,804` (см. 1.2). Buy: `SetWarehouse` не
проверяется (`:715`), `Ok` уходит даже при падении `SaveAll` (`:716-726`).
Load/Unload: сбой второго `Set*` = потеря; сбой первого при успешном втором =
**дубль после рестарта**. Граница зафиксирована в дизайне:
`RepositoryTransactionScope` — «не делает несколько файлов/ключей
crash-атомарно» (`RepositoryTransactionScope.cs:9-11`).

### P1-2. Equip/Unequip неатомарны
Unequip при полном инвентаре уничтожает предмет (`EquipmentServer.cs:325-329`
+ `SaveCharacter` `:337`). Equip: провал `RemoveItems` = предмет и надет,
и в инвентаре; путь есть (`InventoryWorld.Instance==null` → пропуск `:200-201`;
fallback `correctId` берёт первый предмет слота `:205-212` — может списаться
чужой). Replace — тот же финальный риск (`:272-277`).

### P1-3. Skills: forget без каскада; learn fail-open
Forget пререквизита оставляет зависимый скилл с бонусами
(`SkillsWorld.cs:317-336,421-441`); force-unequip — заглушка-лог
(`SkillsServer.cs:265-274`). Learn: нет статов → тиры пропускаются; нет
`StatsServer` → XP не списывается, скилл выучен (`SkillsWorld.cs:257-306`).
Триггер fail-open зависит от порядка инициализации — гипотеза, путь подтверждён.

### P1-4. ShipCargo без зоны
`ShipCargoServer.cs:86,221`: владелец есть, зоны/дистанции/дока нет —
упаковка своего трюма из любой точки мира, если корабль заспавнен.

### P1-5. Снапшот рынка сливает cargo чужих кораблей
`SendSnapshotToClient` шлёт `shipCargos` **всех** кораблей зоны любому
подписанту (`MarketServer.cs:397-408,427-456`); `SetSelectedShipRpc` владения
не проверяет (`:279-282`). При этом приватный `RequestCargoDetailRpc`
владение проверяет (`ShipCargoServer.cs:357-388`) — приватность задумана,
но снапшотный путь её обходит. Плюс цена/сосед: после чужой сделки обновлённый
сток уходит только участнику, соседу — до тика 5 мин (`MarketTimeService.cs:33`).

### P2-1. Нет идемпотентности (requestId) нигде, кроме контрактов
Ни один экономический RPC не принимает идентификатор операции. Двойной клик
Buy при лаге = две покупки (rate-limit 30/мин не спасает). Двойной Sell/Learn/
Equip безопасны по состоянию. Контракты идемпотентны осознанно (1.4) — образец.

### P2-2. Цены без версии
RPC не возвращает версию рынка из снапшота (`MarketServer.cs:432,647`):
другой клиент двигает цену между снапшотом и RPC — сервер спишет по новой, без
отказа «цена изменилась». Bulk-превью в снапшоте скидку не учитывает
(`:652`), списание учитывает (`TradeWorld.cs:684-692`) — клиент видит сумму выше.

### P2-3. Exchange/ShipCargo вне транзакционной границы
`ExchangeWorld`/`ShipCargoServer` не используют `RepositoryTransactionScope`:
pack сначала удаляет с персистом, откат — лог-Warning (`ExchangeWorld.cs:72-88`);
откаты ShipCargo теряют предметы молча (`ShipCargoServer.cs:320,472-485`).

### P2-4. Gathering fail-open по инструменту
Нерезолвящийся `RequiredToolId` → `HasMatchingTool==true` (`ResourceNode.cs:368-377`).
Дистанция «растягивается»: старт `+0.75`, тик `+2.5` (`GatheringServer.cs:466,475`).

### P2-5. Identiy привязана к эфемерным id; disconnect-очистки нет
Хранение ключуется по `clientId` (кредиты/склад/инвентарь) и
`shipNetworkObjectId` (cargo). Подписок на disconnect в Market/Contract/
Inventory/Equipment/Skills серверах нет, `EquipmentWorld.RemovePlayer`
сервером не вызывается — кэши текут. **Если** реконнект даёт новый clientId —
старые сейвы невидимы, игрок получает стартовые 1000 и пустой склад.
Маппинга persistent-id в прочитанной экономике нет; поведение спавнера не
проверено (пробел аудита) — гипотеза с подтверждённой кодовой привязкой.
Дополнение главного агента: `NetworkPlayerSpawner` прочитан целиком —
это diagnostic-only монитор, спавнит только NGO auto-spawn по
`NetworkConfig.PlayerPrefab` (`NetworkPlayerSpawner.cs:7-26,83-95`),
persistent-identity там нет. Остаётся проверить `ConnectionApproval`-обработчик
в `NetworkManagerController` (шаг 1) — единственное место, где маппинг мог бы жить.
Позитив: Gathering при disconnect освобождает узел (`GatheringServer.cs:439-455`).

### P2-6. Reentrancy на хосте
`RepositoryTransactionScope` — реентерабельный `Monitor` (`:17-21`); события
`OnCargoChanged` стреляют внутри операций (`TradeWorld.cs:216,851,986`) и
синхронно дёргают подписчиков (ShipController → NetworkVariable) до выхода из
скопа. Конкретный вложенный экономический вызов аудитором не найден — структура
подтверждена, триггер — гипотеза.

### P2-7. Float-кредиты: NaN/Infinity проходят
`SetCredits` клампит только снизу (`PlayerPrefsRepository.cs:46`);
`TryModifyCredits` проверяет `target<0` — для NaN это false, NaN запишется
навсегда. Цепочка: P0-2 минт → продажа огромного количества → `Infinity` →
вечный баланс. Int-переполнения: `CargoData.cs:94`, `ExchangeWorld.cs:69,128`,
`ShipCargoServer.cs:163,291`, `PriceFormula.cs:88` (сток без капа),
`Warehouse.cs:101`, `CargoData.cs:112` — эксплуатируются цепочками через минт.
Отрицательные количества закрыты везде (см. §4).

### P3-1. Зональное окно 0.75 c
Поллинг 0.25 c + удаление после 3 промахов (`MarketZone.cs:176-311`) против
мгновенного `OnTriggerExit` (`:348-362`) — две гоняющиеся логики присутствия.

### P3-2. Rate-limit фрагментирован
Лимиты по подсистемам раздельные (30-60/мин, 5/сек) — суммарно ~240 операций/мин;
админ-RPC без лимита вовсе.

## 3. Репликация и рассинхрон UI

| Данные | Как едут | Проблема |
|---|---|---|
| Warehouse/cargo/кредиты/цены | TargetRPC-снапшоты; NetworkVariable в Trade нет | соседи видят чужую сделку до тика 5 мин |
| Cargo кораблей зоны | всем в `shipCargos[]` | утечка P1-5; обрезка по бюджету молча режет с флагом `truncated` (`MarketServer.cs:451,491-613`) |
| ResourceNode | `state`/`remainingHarvests` — всем; собиратель — TargetRPC | «кто собирает» не реплицируется (by design) |
| PickupItem | NetworkVariable id/qty есть, `consumed` — нет | корень P0-2 |
| Инвентарь | owner-снапшот после мутаций; при connect грузится, но **не отсылается** (`InventoryServer.cs:494-500`) — клиент сам запрашивает refresh | спавнер/UI не попросил — пустой инвентарь |
| Equipment/Skills/Knowledge | owner-snapshot; чужим клиентам не достаётся | визуал чужих — вне проверенного |
| Кредиты | снапшот рынка + `newCredits` в инвентарном DTO с sentinel `-1` при фейле (`InventoryServer.cs:415-423`) | клиент обязан игнорить `-1` |
| Contract snapshot при внешнем пуше | `locationId=""` (`ContractServer.cs:461-474`) | «мигание» доски — гипотеза (клиентский приём не проверялся) |

## 4. Что точно НЕ сломано (факты)

- Отрицательное количество не проходит: `quantity<=0` → отказ в Buy/Sell/Load/
  Unload, Warehouse/Cargo, Exchange, ShipCargo, Inventory (`TradeWorld.cs:653,741,819,966`;
  `Warehouse.cs:79,114`; `CargoData.cs:83,185`; `ExchangeWorld.cs:52,111`;
  `ShipCargoServer.cs:101,236`; `InventoryWorld.cs:948,613,703`).
- Подделка чужого playerId не работает: везде `clientId=SenderClientId`,
  целевой id параметром не принимается; контракты дополнительно проверяют
  `assignedPlayerId==clientId` (`ContractWorld.cs:717,833`).
- Два клиента на последний стак рынка / один Pending-контракт / один узел:
  второй получает отказ (`InsufficientStock`, `ContractNotPending`, `Occupied`) —
  синхронный главный поток не прерывается между проверкой и списанием.

## 5. Производительность экономики

1. Полный `SaveAll()` рынка (DTO+JSON+`PlayerPrefs.Save()`) на **каждую**
   сделку + отдельные персисты склада/кредитов — 3+ записи на операцию
   (`TradeWorld.cs:399-447,716,801`; `PlayerPrefsRepository.cs:48,105`).
2. `AddItemDirect` сейвится на каждый предмет (`InventoryWorld.cs:822`) —
   циклы добычи/unpack/откатов делают N записей на главном потоке
   (`ResourceNode.cs:485-502`; `ExchangeWorld.cs:174-190`; `ShipCargoServer.cs:314-327`).
   Размер операции rate-limit не ограничивает — ещё и DoS-вектор.
3. Снапшот рынка пересобирается на каждый RPC и на каждого игрока зоны —
   O(игроки×корабли×cargo) + O(n²) обрезка по одному элементу
   (`MarketServer.cs:330-344,364-448,500-571`) + безусловный `Debug.Log` (`:372`).
4. Двойной пересчёт лимитов трюма (`TradeWorld.cs:904-906` + `CargoData.cs:92-98`).
5. Reflection (`GetMethod`+`Activator`+`Invoke`) на каждый equip/learn-результат
   без кэша (`EquipmentServer.cs:353-379`; `SkillsServer.cs:173-202`).
6. Поллинг зон 0.25 c — буферы переиспользуются, снимок шарится (сделано правильно).
7. LINQ в тиках нет — честный негативный результат этого аудита.

## 6. Гипотезы и пробелы аудита

Гипотезы (путь в коде есть, триггер не подтверждён): доступность P0-1 не-хосту
(семантика Owner на сцене), learn fail-open (порядок спавна), reconnect=id
(P2-5, спавнер не читан), reentrancy (P2-6, вложенный вызов не найден),
«мигание» контрактной доски, movement-античит (вне области).
Пробелы: клиентские обработчики TargetRPC в `NetworkPlayer`, `NetworkPlayerSpawner`
и FO persistent identity, `StatsServer.SaveCharacter` изнутри, `CraftingWorld`,
scene-владельцы хабов в Bootstrap, жизненный цикл scene-placed PickupItem.

## 7. План hardening (шаги) — детали в сводном `07_CONSOLIDATED_PLAN.md`

1. Админ-поверхность: проверка привилегий, finite/range, rate-limit, аудит-лог;
   в релизе RPC-пути вырезать.
2. Pickup/Drop как серверная транзакция над netId объекта: атомарное
   потребление ↔ выдача ровно серверного количества; кап на quantity.
3. `requestId` + серверный кэш результатов в каждый экономический RPC.
4. Единая транзакционная граница: проверять каждый `Set*`/`TryModify*`,
   компенсации по образцу `ContractWorld.TryComplete`, события — после скопа.
5. Checked/long-арифметика, капы стака/слотов/стока, кредиты — не-NaN,
   рассмотреть int-тип вместо float.
6. Дистанция/зоны/приватность: ShipCargo проверка зоны, cargo в снапшоте —
   только своё, `SetSelectedShip` — ownership.
7. Skills fail-closed; forget с каскадом.
8. Persistent identity вместо clientId; disconnect-очистка везде.
9. Перфоманс: bulk-инвентарь с одним сейвом, дебаунс `SaveAll`, дельта-снапшоты
   зоны, кэш reflection, убрать лог из снапшот-пути.
