# T-MODQ01 — Квест-гранты корабельных модулей (вариант A: право на бесплатную установку)

**Дата:** 2026-12-14
**Статус:** реализация по решению владельца проекта.
**Связано:** `docs/Ships/Modul_system/01_ARCHITECTURE.md`, `04_CODE_REVIEW_AND_TIERS_DESIGN.md` (P0 sell/trade-in), `Assets/_Project/Scripts/Ship/ShipModuleServer.cs`, `Assets/_Project/Quests/`.

## 1. Решение и продуктовые правила (от владельца)

- Модуль **не** становится pickable предметом. Квест выдаёт серверную запись права
  на конкретный модуль, привязанную к аккаунту (clientId).
- Устанавливает модуль по-прежнему только Repair Manager (док, ключ, `IsDocked`).
- Правила:
  1. Квестовый модуль **не продаётся** (sell = 0 навсегда, trade-in при замене = 0).
  2. Снятие модуля **сжигает** право (грант не возвращается; как и платный модуль сейчас, предмет не материализуется).
  3. Право покрывает **и кредиты, и ресурсы** (`requiredResources` сейчас нигде не списываются — waiver закладывается на будущее: бесплатный путь не должен требовать ресурсов).
  4. **Один грант одного moduleId на аккаунт за всё время** (повторная выдача того же модуля — пропуск с логом; разные модули копить можно).
  5. Архитектурно разрешён любой тир; какой тир давать в конкретном квесте — продуктовое решение на будущее.
  6. Право **бессрочно**.

## 2. Почему не «ключ на модуль» и не постоянный unlock

- Ключ корабля — строго 1:1 (`KeyRodInstanceWorld._primaryInstanceByShipId`), модулей нужно 1:N; выдача ключа адресуется по `itemId` и при чужом владельце форсированно отнимает владение. Для модулей нужен реестровый паттерн `knownRecipes`, а не instance-ключ.
- Постоянный unlock («знаю модуль = ставлю бесплатно всегда») отклонён: обесценивает доковый сервис и ломает правило 4. Право — **расходуемое**.

## 3. Архитектура

```
QuestDefinition.rewards.shipModules[] (ShipModule SO)
  → QuestWorld.ApplyQuestRewards (шаг 6, после unlocks)
  → ShipModuleOwnershipWorld.GrantShipModule(clientId, moduleId, questId)
      grantId = "{questId}:{moduleId}", once-per-account-per-moduleId, немедленный SavePlayer
  → персист: QuestSaveData.ownedShipModules (список, включая consumed — история для правила 4)
  → RepairManagerWindow: pull-on-open список активных прав (target-RPC), бейдж «◆ Квест», цена 0
  → ShipModuleServer.RequestInstallModuleRpc:
      после валидаций ключ/док/слот/каталог/совместимость:
      has по тому же moduleId уже в этом слоте → отказ (грант не трогаем)
      grant = PeekActiveGrant(senderClientId, moduleId)   // только сервер, клиентскому isFree не верим
      useGrant → netCost=0, tradeIn старого = 0 если старый quest
      иначе платный путь; Repository==null → fail-closed отказ (был fail-open)
      ReplaceModule(..., provenance) → при успехе ConsumeGrant + provenance слота
      при фейле грант цел, кредиты возвращены (как сейчас)
```

### Provenance установленного модуля (анти-кран)

- `ModuleProvenance { Paid=0, QuestReward=1 }` (`ShipModule.cs`).
- Runtime: `ModuleSlot.installedProvenance/installedSourceQuestId`; очистка в `RemoveModule`.
- `ShipModuleManager.InstallModule/ReplaceModule` принимают provenance (default `Paid` — старые вызовы не ломаются);
  rollback в `ReplaceModule` восстанавливает provenance старого модуля (иначе quest-модуль «отмывается» в продаваемый).
- Репликация: byte provenance в `OnModuleChangedClientRpc`.
- Персист: `ModuleLoadoutEntry.source/sourceQuestId` (`ShipPositionSaveData`), запись в `CollectModuleLoadout`,
  восстановление в `ApplySavedModules` (грант при restore не потребляется; старые сейвы source=0 = Paid).
- Деньги: `ComputeServerSellPrice(..., provenance)` → quest = 0 (покрывает sell и trade-in :142);
  `RequestSellModuleRpc` отказывает quest-модулю **до** снятия.

### Реестр прав (`ShipModuleOwnershipWorld`, по образцу `CraftingWorld`)

- `Dictionary<clientId, List<Grant>>`, грант = `{grantId, moduleId, sourceQuestId, grantedAtUnix, consumed}`.
- `GrantShipModule` / `PeekActiveGrant` / `ConsumeGrant` / `GetActiveGrantModuleIds` /
  `BuildSave` / `Load` / `ClearPlayer` / `GetPlayersWithOwnedModules`. Persist — немедленный `QuestWorld.SavePlayer`
  (образец `CraftingWorld.PersistRecipeKnowledge`): `TurnedIn` ставится до наград (`QuestWorld.cs:1833`),
  краш между Apply и сейвом иначе теряет право молча.
- Репликация в UI: `ShipModuleServer.RequestOwnedModules` → target-RPC со списком moduleId →
  клиентский статический кэш + событие; окно перерисовывается. Кэш — только подсказка, сервер перепроверяет реестр.

## 4. Файлы диффов

| Файл | Изменение |
|---|---|
| `Scripts/Ship/ShipModule.cs` | enum `ModuleProvenance` |
| `Scripts/Ship/ModuleSlot.cs` | provenance поля, Install/Remove |
| `Scripts/Ship/ShipModuleManager.cs` | provenance в Install/Replace + rollback |
| `Scripts/Ship/ShipModuleOwnershipWorld.cs` | **новый**: реестр прав |
| `Scripts/Ship/ShipModuleServer.cs` | grant-путь в install, fail-closed, sell/trade-in gate, provenance RPC, owned-modules snapshot |
| `Scripts/Ship/UI/RepairManagerWindow.cs` | бейдж/цена 0/гейт кнопки, quest installed info, подписка на снапшот |
| `Scripts/Core/ShipPosition/ShipPositionSaveData.cs` | `ModuleLoadoutEntry.source/sourceQuestId` |
| `Scripts/Core/ShipPosition/ShipPositionServer.cs` | collect/apply provenance |
| `Quests/Quests/QuestReward.cs` | `shipModules[]` |
| `Quests/Core/QuestWorld.cs` | выдача шага 6, Build/Load/Shutdown сейва |
| `Quests/Persistence/QuestSaveData.cs` | `OwnedShipModuleSaveEntry` + поле |
| `Quests/Network/QuestServer.cs` | summary наград |
| `Quests/Editor/QuestRewardDrawer.cs` | секция Ship Modules |

## 5. Известные ограничения / вне скоупа

- Модуль обязан быть в `ModuleShopDatabase.entries` (каталог строится только оттуда): без этого откажут установка и restore. Quest-only модули вне магазина — отдельный флаг, не в MVP.
- Серверной проверки дистанции до RepairManager нет (существующий долг, не этого тикета).
- Fail-open `Repository==null` в repaint/hull-repair RPC — тот же класс бага, отдельный тикет.
- Пул «любой модуль до тира», возврат гранта при снятии, передача прав, склад экземпляров (вариант B) — будущее поверх той же таблицы.

## 6. Проверка (пользователь, вручную)

1. Compile → 0 errors. Создать тест-квест с `rewards.shipModules=[модуль X]`, сдать.
2. Лог: грант выдан; рестарт → в доке у X бейдж «Квест», цена «Бесплатно», кредиты не изменились; повторная установка X платная.
3. Продажа quest-модуля: кнопка недоступна, forged sell-RPC → отказ, модуль на месте; замена quest→платный без trade-in скидки.
4. Снятие quest-модуля → слот пуст, право не вернулось; рестарт с установленным quest-модулем → по-прежнему не продаётся.
5. Повторная сдача/второй квест с тем же X → второго права нет (лог skip); чужие корабли/ключи — отказ как раньше.
