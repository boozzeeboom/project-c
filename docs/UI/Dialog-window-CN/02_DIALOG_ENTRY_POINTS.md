# 02 — Карта точек входа в диалоги NPC

Вывод аудита: в проекте **один** UI-диалог NPC (`DialogWindow`, UI Toolkit), **один** серверный тракт и **три** внешних точки входа. Отдельных uGUI/IMGUI-диалогов NPC и префаба окна нет.

## Три точки входа

| # | Триггер | Место | Что передаётся |
|---|---|---|---|
| 1 | **E пешком** (основной) | `NetworkPlayer.cs:1433-1444` → `TryInteractNearestNpc()` `:2527-2538` | `nearest.NpcId`, `treeIdHint=null`. Пропускается в корабле (`_inShip`). Ближайший NPC — реестром `NpcController.FindNearest` (`Quests/NpcController.cs:160-177`, дистанция 2.5) |
| 2 | **Рация → капитан корабля** | `CommPanelWindow.cs:1151-1159` кнопка «Связаться» → `HailShipCaptain()` `:1168-1184` | `captainNpcId` из `ShipRadioScanner.RadioContactInfo`. Клавиша T только в кресле пилота |
| 3 | **Рация → башня связи** | `CommPanelWindow.cs:1020-1029` кнопка «Разговор» → `OpenTowerDialogue()` `:1076-1083` | `tower.NpcDialogueId` из конфига. ⚠️ В текущем `CommTowerContacts.asset` поле пусто у всех → кнопка не появляется |

Обёртки на игроке: `RequestTalkToNpc(npcId, treeIdHint)` (`NetworkPlayer.cs:3108-3111`), `RequestAdvanceDialogue`, `RequestEndConversation`. Других вызывающих нет. `treeIdHint` никем не передаётся non-null — пока мёртвый шов под альтернативное дерево.

Подсказка игроку: `HasNearbyNpcForInteraction` → `InteractionHintKind.Talk` (`ControlHintsUI.cs:14,628`).

## Серверный тракт (единственный)

```
QuestServer.RequestTalkToNpcRpc (QuestServer.cs:549-648)
  → проверка дистанции (пешком / радиус радио с ×1.15)
  → stale-сессия закрывается, открывается заново
  → ResolveNpcDefinition (рантайм-id толпы → базовый)
  → выбор дерева: hint → QuestDatabase → npc.defaultDialogTree → fallback-строитель
  → QuestWorld.OpenDialog (DialogSession, не персистится)
  → MarkNpcTalked + DialogVisitedEvent (INT XP, TalkToNpc-цели)
  → BuildDialogStep → SendDialogStepToClient
  → NetworkPlayer.ReceiveDialogStepTargetRpc [Rpc(SendTo.Owner)]
  → QuestClientState.RaiseOnDialogStepReceived
  → DialogWindow.HandleStepReceived → Show() + BuildUI()
```

Нюансы:
- `onEnterActions` стартовой ноды при открытии **не** срабатывают (только у следующей в advance).
- Если у NPC есть торговля/кузница — первый шаг уходит на кадр позже снапшотов услуг (`SendInitialDialogWithServices`).
- **Fallback-дерево** (`BuildFallbackDialogTree`, `QuestServer.cs:269-424`) — путь PRIMUM-толпы (`defaultDialogTree=null` у билдеров): корень = `greetingText`, рёбра «Взять квест: X» (доступные; Locked — серое с причиной), «Сдать квест: X» (только реально сдаваемые), последнее «До свидания». Runtime-ассет `HideAndDontSave`.

## Продвижение и действия

Advance: кнопка → `DialogWindow.SendAdvance` → сервер валидирует сессию и `visibleEdges`, перепроверяет условия, стреляет действие ребра, шлёт следующий шаг.

**Условия ребра** (сервер): HasItem, QuestState/Stage/Completed/Discovered, ReputationAtLeast/AtMost, NpcAttitudeAtLeast, FlagIsSet, TimeOfDayIn — работают. **Заглушки `false`**: CargoHasItem, PlayerInZone, WasNodeVisited (`QuestServer.cs:1684-1688`).

**Действия ребра** (`FireDialogAction`): OfferQuest, AcceptQuest, DiscoverQuest, FailQuest, CompleteObjective→TryTurnIn, GiveItem/TakeItem, GiveCredits, AddReputation, AddNpcAttitude, UnlockRecipe, ResetRecipes, EmitEvent — работают. OpenMarket — обёртка (клиент: закрыть диалог + `MarketInteractor.TryOpenMarket`). OpenService — стаб. **Стабы**: SetFlag, SwitchDialogTree (смена дерева рантайм не работает, возвращает success), EndConversation.

**Закрытие** (все пути): `isEnd`-шаг с сервера; ESC (`DialogWindow.Update` → `EndConversation`); синтетическая кнопка «Конец» при пустых опциях; повторное E/другой NPC (сервер закрывает stale); радиодиалог не трогает рацию (курсор остаётся свободным, проверка `CommPanelWindow.IsOpen`). После OpenMarket диалог не возобновляется.

## Вложенные сервисы внутри того же окна

Торговля/кузница — не отдельные окна, а правые блоки `DialogWindow` (`merchant-panel`, `blacksmith-panel` в том же UIDocument), включаются флагами `DialogStepDto.hasMerchant/hasBlacksmith` ← `NpcDefinition.IsMerchant/IsBlacksmith`. Активация со следующего кадра (`PresentServices` → снапшоты магазинов → лейаут Both/Only).

## Модель графа (данные)

- `DialogTree` (SO): `treeId`, `rootNodeId="greeting"`, `nodes[]`. 131 ассет в `Quests/Data/Dialogs/` (11 корень, 80 Merchants, 20 Blacksmiths, 20 Captains). ⚠️ Дубль `treeId` у `MiraDefault.asset` и `mira_default.asset`.
- `DialogueNode`: `nodeId`, `speaker`, `text`, `portraitEmotion` (в DTO/UI **не попадает** — портрета в UXML нет), `edges[]`, `onEnterActions[]`.
- `DialogueEdge`: `label`, `targetNodeId` (пусто = конец), условия (AND), одно атомарное действие, `hideIfUnavailable`.
- `SpeakerRef`: Npc/Player/Narrator; на проводе резолвится только Npc — Player/Narrator теряются (спикером становится NPC сессии).
- DTO: `DialogStepDto` (treeId, nodeId, speaker*, speakerText, options[], isEnd, hasMerchant, hasBlacksmith), `DialogOptionDto` (index, label, available, unavailableReason), `DialogActionResultDto` (→ тост).
- Реестр: `QuestDatabase` SO — `npcs/dialogTrees/quests/factions`.

## Данные NPC

308 `NpcDefinition` в `Quests/Data/Npcs/`: `npcId`, `displayName`, `factionRef/faction`, `portrait`, `defaultDialogTree`, `questOffers/questTurnIns` (+Ref-варианты), `services`, merchant/blacksmith поля, `greetingText`. Тела: инлайн в `WorldScene_0_0`, префаб Миры, шаблон PRIMUM-толпы (definition выставляется рантайм, уникальный runtime-id).

## Редакторские тулзы

`DialogTreeEditor` (карточки нод + «Unified Graph»), `UnifiedQuestGraphView` (окно графа квест↔диалог), legado `QuestGraphWindow`, дроуперы действий/условий/спикера, `DialogCsvImporter`, генераторы контента (`CaptainSetupTool`, `CraftingContentBuilder` для Игнатия, внешние генераторы Merchants/Blacksmiths), локализация деревьев.

## Не диалоги (проверено)

`ConfirmationDialog.cs` — uGUI-подтверждение без NPC-данных, не размещён. `NpcDialogueManager` — только план в docs, в коде отсутствует.
