# Сетевой пайплайн радиосвязи с диспетчером и капитанами кораблей

## 1. Поток связи с диспетчером станции (УВД)

```
[Игрок за штурвалом нажимает T]
       │
       ▼
CommPanelWindow.SetOpen(true)
       │
       ├──► Если корабль в OuterCommZone (DockingZoneRegistry.LocalPlayerShipStation != null):
       │      • Доступна кнопка «Запросить посадку»
       │      • Клик → DockingServer.RequestDockingRpc(stationId, shipNetId)
       │      • Сервер подбирает свободный пад по ShipFlightClass → PendingAssignment
       │      • Клиент видит курс, высоту и окно посадки: кнопки [Принял] / [Отбой]
       │      • Клик [Принял] → DockingServer.RequestConfirmAssignmentRpc(shipNetId, true)
       │      • Касание пада → NotifyTouchedDownRpc → ShipController.EnterDocked()
       │      • В состоянии Docked кнопка меняется на [Отстыковка] → RequestTakeoffRpc
       │
       └──► Если корабль ВНЕ OuterCommZone:
              • Рация всё равно открывается по T
              • Если ближайшая станция в радиусе антенны (T-COMM-02):
                  – Секция УВД показывает «ДАЛЬНЯЯ СВЯЗЬ» и дистанцию
                  – Кнопка посадки разблокирована, запрос идёт штатным RequestDockingRpc
              • Иначе показывается пеленг до станции, кнопка посадки заблокирована
```

---

## 2. Поток сканирования и радиодиалога с капитаном NPC-корабля

```
[CommPanelWindow открыта ИЛИ работает полётный HUD]
       │
       ▼
ShipRadioScanner.ScanNearbyShips(localShip, results)
       │
       ├──► Проходит по всем активным NpcShipController в NpcShipZoneRegistry.All
       ├──► Пропускает корабль самого игрока
       ├──► Вычисляет радиус связи:
       │      shipRange   = AwarenessRadius × max(CommRangeMultiplier) // T-COMM-02
       │      commRange   = Mathf.Max(playerShipRange, npcShipRange)   // база 400 м
       ├──► Если distance <= commRange:
       │      • Разрешает капитана через ShipCrewSpawner.Manifest (role == Captain)
       │        или дочерний NpcController / кэш манифестов
       │      • Формирует RadioContactInfo (имя судна, класс, капитан, дистанция, пеленг, сигнал)
       │
       ▼
[Игрок нажимает «Связаться» на карточке корабля]
       │
       ▼
NetworkPlayer.RequestTalkToNpc(contact.CaptainNpcId, null)
       │
       ▼
QuestServer.RequestTalkToNpcRpc(npcId, treeIdHint) [Server]
       │
       ├──► Проверяет IsPlayerWithinNpcOrRadioRange(clientId, npcCtrl, npcId):
       │      1) Если пешком рядом (dist <= npcCtrl.InteractionDistance) → OK
       │      2) Если игрок пилотирует корабль (np.IsInShip && np.CurrentShip != null):
       │         ShipRadioScanner.IsPlayerWithinShipRadioRangeOfNpc(np.CurrentShip, npcCtrl, npcId)
       │         Проверяет, что корабль этого капитана в радиусе AwarenessRadius (с 15% запасом) → OK
       │
       ├──► Открывает DialogSession в QuestWorld для дерева капитана (dlg_captain_<slug>)
       └──► Шлёт DialogStepDto клиенту → открывается DialogWindow с репликами капитана!
```

---

## 3. Edge Cases и защита от ошибок

1. **Выход из кресла (`F`) во время открытой рации:**
   - В `NetworkPlayer.cs` нажатие `F` автоматически закрывает `CommPanelWindow` (`SetOpen(false)`).
2. **Совместная работа курсора `CommPanelWindow` и `DialogWindow`:**
   - Когда игрок из `CommPanelWindow` вызывает капитана, открывается `DialogWindow`.
   - При закрытии `DialogWindow` курсор остаётся свободным, если `CommPanelWindow` всё ещё открыта, и блокируется обратно в полётный режим только когда закрыты оба окна.
3. **Регистрация `NpcShipController` на клиенте и сервере:**
   - `NpcShipController.OnNetworkSpawn` вычисляет `npcInstanceId` и регистрирует корабль в `NpcShipZoneRegistry` как на сервере (Host), так и на чистом клиенте, поэтому сканер эфира работает одинаково в любом сетевом режиме.
4. **Floating Origin (F8/F9):**
   - Все расчёты дистанций и пеленгов в `ShipRadioScanner` выполняются в текущем кадре по актуальным `transform.position` без кеширования мировых координат между кадрами — полностью совместимо с Floating Origin.
