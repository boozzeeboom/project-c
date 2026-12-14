# T-ECON06 — стабильный ship-id для персистентности груза/бюджетов (дизайн)

> Статус: **РЕАЛИЗОВАНО (2026-12-14), вариант A без миграции**. Решения владельца: состав кораблей
> в сцене до внедрения не трогали; старые сейвы — тестовые, потеря не страшна, поэтому read-through
> миграция (§5) НЕ реализовывалась — старые cargo/credits-ключи просто осиротеют, NPC-бюджеты
> пересидятся автоматически. Реализовано: поле `_economyShipId` + `ResolveEconomyKey()` на
> `ShipController`; кэш груза TradeWorld переключён на стабильные ключи; репозитории — строго
> строковые cargo-ключи; `npcInstanceId` — от FNV-1a хэша стабильного ключа; расписки контрактов —
> по стабильному ключу (`receiptCargoShipKey` в ContractData/ContractDto, грузовые операции через
> `GetOrLoadCargoByStableKey`/`SaveCargoByStableKey`); эдитор-патчер
> `ProjectC/Trade/Ship Economy GUID/{Validate,Assign Missing GUIDs}` (`Editor/Ships/ShipEconomyIdPatcher.cs`)
> назначил GUID всем 23 кораблям сцены (валидатор чист: empty=0, duplicates=0, префабы пусты).
> Сцена `WorldScene_0_0.unity` в репозитории gitignored — оверрайды живут на диске этой машины;
> на свежей копии сцены патчер перепрогоняется одним пунктом меню. `DeleteCredits` из §6 не
> потребовался: credits-API не менялся (ключ выводится из хэша), легаси-копирование не нужно.

## 1. Проблема

Груз кораблей и бюджеты NPC ключуются по сетевому `NetworkObjectId`
(`TradeWorld._cargoCache`, ключи репозиториев `PD2_Cargo_{id}` / `cargo_{id}.json`,
`PD2_Credits_{npcClientId}` / `credits_{id}.txt`, где `npcClientId = NetworkObjectId | sentinel`
— `NpcShipController.cs:174-176`). `NetworkObjectId` детерминирован порядком сцены: любое
добавление/удаление/дублирование инстансов кораблей в `WorldScene_0_0` сдвигает id —
груз и оборотка NPC «переезжают» на другой hull, а внутри cargo-данных идентичности корабля нет
(только список предметов), поэтому задним числом это не чинится (см. §5).

## 2. Инвентаризация ключей (аудит)

- **Репозиторий — единственная точка записи ключей.** Интерфейс:
  `Trade/Scripts/Repository/IPlayerDataRepository.cs` (груз `ulong`-ключом :53-55, кредиты :43-47).
  Реализации: `PlayerPrefsRepository` (host, дефолт; `PD2_Cargo_{id}`, `PD2_Credits_{id}`) и
  `ServerFileRepository` (dedicated; `ServerData/cargo_{id}.json`, `credits_{id}.txt`).
  Форматы груза (`WarehouseSaveData.items` / `SaveData.items`) идентичности не содержат.
- **Груз:** единый кэш `TradeWorld._cargoCache` + `GetOrLoadCargo`. Писатели: игрок
  (load/unload/доставка/урон), NPC (`TryNpcBuyCore`/`TryNpcSellCore`), обмен
  (`ShipCargoServer`), контракты (`ContractWorld`, ~10 сайтов), спавн (`ShipController` реестрит
  cargo при готовности). Чтение для снапшотов — `MarketZone`/`MarketServer`.
- **Бюджеты NPC:** `NpcCargoService.EnsureNpcBudget` (сид по классу, топ-ап <20% — T-ECON02 §10)
  по `npcInstanceId`; генерация — `NetworkObjectId | 0x8000…UL` при нулевом поле
  (`NpcShipController.cs:50,174-176`; во всех 20 префабах поле пустое).
- **Расписки контрактов:** `receiptCargoShipNetworkObjectId` в `ContractData` персистится внутри
  снапшота контрактов и используется как ключ груза — при сдвиге id укажет на чужой корабль
  (координировать с контрактной работой, см. §6 шаг 6).
- **НЕ персистентность (не трогаем):** `ShipCargoRegistry`, клиентские кэши, все RPC/DTO с
  `shipNetworkObjectId`, реестры трафика/зон по `npcInstanceId`, событие `OnCargoChanged`.
  Склад/кредиты **игрока** ключуются по NGO clientId — отдельный account-вопрос, не этот тикет.

## 3. Ключевой факт: стабильный слой уже есть, Trade — outlier

`ShipController._shipPersistentId` (`ShipController.cs:82,89-98`, T-PERSIST): если поле пусто —
fallback `{scene.name}/{gameObject.name}`. Уже используется для позиций кораблей
(`ShipPositionServer`), посадки игрока и ключей-стержней (`KeyRodInstanceWorld` прямо фиксирует:
«`registeredShipId` НЕстабилен — для persistence использовать `persistentShipId`»).
Во всех префабах кораблей поле пусто, оверрайдов в сцене нет — работает fallback на имя.

Сущности: **динамического спавна кораблей сейчас нет.** Все 20 именных NPC и 3 игровых корабля —
scene-placed инстансы префабов в `WorldScene_0_0` (по 1 инстансу на префаб), спавн через
`ScenePlacedObjectSpawner`. GUID в префабе поэтому не подходит (префаб переиспользуется —
дубли id); id нужен **инстансу сцены**.

## 4. Варианты и рекомендация

| Вариант | Суть | Вердикт |
|---|---|---|
| **A** | Отдельное GUID-поле на `ShipController` (рядом с `_shipPersistentId`), ключ репо = оно, fallback = `ShipPersistentId`; GUID ставится патчером на инстансы сцены, префабы пусты | **Рекомендуется**: blast radius только Trade; позиционные/KeyRod-сейвы не замечают изменений |
| B | GUID в существующий `_shipPersistentId` | Отклонён: ломает `ShipPositions.json` (restore не найдёт корабли), ребанд ключей, посадку — нужны шимы в 3 потребителях, самый рискованный дифф |
| C | GUID в префабах | Отклонён: гранулярность ассета, не инстанса |
| D | Новый компонент-маркер | Отклонён: второй источник правды, избыточно |
| E/F | ScriptableObject / `scheduleId` как ключ | Отклонены: лишние ассеты; пресеты расписаний не уникальны |

Для NPC-кошельков: `npcInstanceId = FNV1a64(stableId) | sentinel` вместо `NetworkObjectId|sentinel`
(`NpcShipController.cs:176`) — API репозитория/DTO/реестров не меняется, все runtime-потребители
`npcInstanceId` сессионны. Альтернатива — строковый credits API (тянет игровые кредиты, большой дифф) — отклонена.

## 5. Миграция ключей — честно про окно

Механика: ключ меняется только в репозитории. При первом `GetOrLoadCargo` — read-through:
miss по стабильному ключу → hit по легаси `PD2_Cargo_{текущийNetworkObjectId}` → записать под
стабильный, удалить легаси (пустой `SetCargo` уже удаляет ключ), лог `[T-ECON06] migrated …`.
Для кредитов — копирование легаси-ключа в `EnsureNpcBudget` (+ новый `DeleteCredits` в обе реализации).

**Если id уже сдвинулся до миграции — восстановить нельзя:** ни в cargo, ни в credits-файлах
идентичности корабля нет, исторического маппинга netId→hull система не хранит; read-through тогда
молча пришьёт чужой груз новому владельцу ключа. Тогда единственная честная стратегия — бросить
сиротские ключи (бюджеты пересидятся по классу; груз потерян). **Окно миграции — до следующего
редактирования инстансов кораблей в `WorldScene_0_0`.**

Fallback для кораблей без GUID (новые инстансы до патчера, будущий динамический спавн):
санитизированный `ShipPersistentId` (`scene/name`; `/` недопустим в имени файла dedicated-репо)
с разовым warning — не падать обратно на ulong, это тихо вернёт баг.

## 6. Поэтапный план (мелкие диффы)

1. Эта нота + read-only валидатор: все `ShipController`-инстансы `WorldScene_0_0` с пустым/дублем GUID.
2. Патчер GUID по инстансам сцены (20 NPC + 3 игровых): идемпотентен, ассертит уникальность и
   пустоту префабов, пишет только propertyPath-оверрайды сцены.
3. Репозиторий: строковые `TryGetCargo/SetCargo(string,…)` + `DeleteCredits` в интерфейс и обе
   реализации; ulong-методы остаются до шага 7. Хелпер `TradeWorld.ResolveStableShipKey(ulong)`.
4. `TradeWorld.GetOrLoadCargo` — стабильный ключ + легаси read-through (§5); все SetCargo-сайты
   (Trade ~7, ShipCargoServer 2, ContractWorld ~10, урон) на строковый ключ через хелпер.
   Кэш/RPC/DTO не меняются.
5. NPC-кредиты: `npcInstanceId` от хэша stable id + легаси-копирование в `EnsureNpcBudget`.
6. Расписки контрактов: поле `receiptCargoShipStableId` в `ContractData`/`ContractDto`, грузовые
   операции по стабильному; легаси без поля — резолв по текущему netId, при промахе orphan-лог.
7. Чистка отдельным коммитом: удалить ulong-методы груза и легаси-чтения; валидатор дублей — гейт
   перед коммитом правок сцены с кораблями.

Риски: окно миграции (§5); дубль GUID при копипасте инстанса (валидатор шага 1 + рантайм-лог);
merge-конфликты 716-МБ сцены при патче; параллельная работа над ContractWorld (шаг 6 синхронизировать).
Не трогаем: NGO `NetworkObjectId`/`GlobalObjectIdHash`, `ScenePlacedObjectSpawner`, runtime-ключи
§2, игровые кредиты/склад, `ShipPosition`-персистентность (при варианте A не замечает изменений).

## 7. Открытые вопросы владельцу

1. Были ли после последнего запуска с экономическими сейвами добавления/удаления/дублирования
   инстансов кораблей в `WorldScene_0_0`? (Жива ли ещё легаси-миграция или сразу fresh-start.)
2. Вариант A (отдельный экономический GUID) vs B (один id на всё + шимы)? Аудит рекомендует A.
3. `ServerFileRepository` (dedicated) — реальный прод-путь или только host PlayerPrefs?
4. Расписки контрактов (§2) — в этом тикете (шаг 6) или follow-up?
5. Хэш-64 для NPC-кошельков приемлем, или нужен строковый credits API (отдельный account-тикет)?
6. Фиксируем ли в пайплайне контента обязательный прогон патчера+валидатора перед коммитом сцены с кораблями?
