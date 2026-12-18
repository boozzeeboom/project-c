# T-NPC-QUESTS — план системы из 900 квестов

## Цель
100 цепочек × 9 квестов = **900**: 5 низших + 3 средних + 1 высший в каждой цепочке
(итого 500 / 300 / 100). Квесты — между реальными NPC пула, в стиле Бруно Арендта,
в лоре за ~20 лет до книги (2069–2071), с ветвлениями к провалу, предметами и прогрессией.

## Сетка цепочек
- Пул: 1121 NPC (1002 толпы, 80 торговцев, 20 кузнецов, 19 капитанов). Исключены 12 служебных/именных
  (11 Named — Мира, Зипун, Игнатий, Q001-именные, онбординг, пилот «Горгоны»; + `npc_reference_ship_captain_01`).
- 100 цепочек: 19 в Примуме (город+торговцы+кузнецы), 7 на фермах Примума (0-0..0-4),
  74 в Гималаях (1-0..10-8). Капитаны распределены в цепочки по домашней ферме родни.
- В составе цепочки 10–12 NPC; каждый NPC пула задействован (3–5 ролей). Гильдия цепочки циклится
  по 5 гильдиям (по 20 цепочек на гильдию; в каждом срезе из 5 цепочек — все 5 гильдий).
- Роли в каждом квесте различны: гивер, 1–3 контакта, сдача (гивер или отдельный NPC), свидетель-ловушка.
  Гиверы внутри цепочки — 9 разных NPC.

## Слоты и механика (Unity QuestWorld/QuestServer)
| Слот | Тир | Стадии | Предмет | Сдача |
|---|---|---|---|---|
| l1 | низший | Talk B | — | гивер |
| l2 | низший | Talk B → Deliver | да: B выдаёт при входе в стадию 2 | отдельный C |
| l3 | низший | Talk B → Talk D | — | гивер |
| l4 | низший | Talk B → Talk D | — | отдельный C |
| l5 | низший | Talk B → Talk D | — | гивер |
| m1 | средний | Talk B → Talk D → Talk E | — | гивер |
| m2 | средний | Talk B → Talk D → Deliver | да: D выдаёт при входе в стадию 3 | отдельный C |
| m3 | средний | Talk B → Talk D → Talk E | — | гивер |
| h1 | высший | Talk B → Talk D → Talk E → Deliver | да: E выдаёт при входе в стадию 4 | отдельный C |

Пререквизиты (внутри цепочки): l3←l1; l4←l2; l5←l3; m1←l5; m2←l4; m3←m1+m2; h1←m3.
l1 и l2 — входы без пререквизитов. Все 900 квестов достижимы, циклов нет.

## Диалоговые ветвления (в существующих DialogTree NPC)
Для каждого квеста Q в деревьях NPC добавляются узлы с префиксом `nq_<questId>_`:
- **Гивер**: edge от корня (условия — пререквизиты QuestCompleted; действие OfferQuest) → `_offer`
  (текст `offerText`); из него edge «Взяться за дело» (условие QuestStateEquals Discovered;
  действие AcceptQuest) → `_accept` (`acceptText`), «Позже» → корень.
- **Контакт каждой Talk-стадии**: edge от корня с условием QuestStateEquals(Active) → `_cN` (`contactNText`).
  Objective TalkToNpc засчитывается сервером при открытии диалога; текст остаётся доступным в течение
  всей Active-фазы (условие без привязки к стадии), поэтому его можно прочитать не торопясь.
- **Сдача (turnInNpc)**: edge от корня с условием QuestStateEquals(Completed) → `_turnin` (`turnInText`);
  из него:
  - edge `correctOption` с действием CompleteObjective(Q) → `_done` (`doneText`); сервер вызывает TryTurnIn:
    проверяет NPC, изымает DeliverItem-предмет (`ConsumeDeliverItems`), переводит в TurnedIn и выдаёт награды;
  - edge `wrongOption` → `_fail_ti` (`failTurnInText`): onEnterActions [FailQuest, AddReputation(−), AddNpcAttitude(−), TakeItem (если предметный)];
  - «Я ещё не готов» → корень.
- **Свидетель-ловушка (witnessNpc)**: два edge от корня с одной надписью `witnessOption` — условие
  QuestStateEquals(Active) и QuestStateEquals(Completed) (в каждый момент виден ровно один) → `_fail_w`
  (`witnessFailText`): onEnterActions [FailQuest, AddReputation(−), AddNpcAttitude(гиверу, −), TakeItem (если предметный)].
- Все новые узлы имеют рёбра «Понятно» → корень / «До свидания» → End; недостижимых и висячих нет.

### Почему предметы работают корректно
- Предметный квест: GiveItem кладётся в `onEnterActions` стадии DeliverItem (срабатывает ровно один раз при
  переходе в стадию, когда игрок поговорил с `itemGiver` — тот в своём тексте говорит «Вот тебе <itemName>»).
  GiveItem задаётся object-ref `itemRef` + `itemId` из ItemRegistry + `itemType` + intParam=1.
- DeliverItem-цель: `pickupItem` = ItemData, `targetNpc` = turnInNpc, qty=1; после истечения тика (5 с)
  стадия закрывается (предмет в инвентаре), квест становится Completed.
- Сдача: CompleteObjective → TryTurnIn → `ConsumeDeliverItems` изымает ровно 1 предмет (тот же itemId/itemType);
  при провале (неверный ответ / свидетель) TakeItem убирает предмет из инвентаря.
- Предметы создаются генератором: `Resources/Items/QuestItems/item_<questId>.asset`, имя/описание из CSV,
  тип Resources, русские название/описание, иконка-заглушка из Q001; регистрируются в `ItemRegistry` с новым id.

## Награды
- В `QuestReward` добавляется `intelligenceXp` (INT XP); в `ApplyQuestRewards` — `StatsServer.ApplyXp(clientId, StatType.Intelligence, ...)`.
- Награда успеха: кредиты, репутация гильдии цепочки (`QuestReward.reputation`), INT XP.
  - низшие: 60–100 CR, +4…+6 реп, 3–6 INT; средние: 160–200 CR, +9…+12 реп, 9–12 INT;
  - высшие: 450 CR, +20 реп, 20 INT.
- Провал: FailQuest (без наград) + штраф репутации гильдии (−3…−12) и отношения NPC (−5…−12);
  после провала квест закрыт навсегда (oneShot).
- В `QuestStateTransition` добавляется Completed → Failed (чтобы неверный ответ на этапе сдачи после
  выполнения целей мог провалить квест). TryFailQuest работает из Completed.

## Пайплайн
1. `Temp/gen_quest_manifest.py` → `docs/dev/npc_quests/quest_manifest.csv` (900 строк), 20 срезов
   `slices/slice_NN_manifest.csv` + `slices/slice_NN_brief.md`, `npc_profiles.csv`, `chains.md`.
2. 20 контентных субагентов (модель `opencode-go/deepseek-v4.1-flash#max`) пишут `quests_slice_NN.csv`
   (45 квестов × 20 = 900) по `README_TASK.md`, `LORE_BRIEF.md`, `STYLE_GUIDE.md`.
3. Автоаудит + редакторские проверки (отдельные агенты-редакторы), правки, повторный аудит.
4. Код: `QuestReward.intelligenceXp`, `QuestWorld.ApplyQuestRewards`, `QuestServer.BuildQuestRewardsSummary`,
   `QuestRewardDrawer`, `QuestDefinitionValidator`, `QuestStateTransition` (+Completed→Failed).
5. `Assets/_Project/Quests/Editor/NpcQuestBuilder.cs` — читает манифест + 20 CSV, создаёт/обновляет
   QuestDefinition (900), ItemData (300) + ItemRegistry, дописывает DialogTree (идемпотентно, префикс `nq_`),
   обновляет NpcDefinition.questOfferRefs/questTurnInRefs, регистрирует квесты в QuestDatabase.
   Меню `Tools/Project C/Quests/Build NPC Quests From CSV` + `Validate NPC Quests`.
6. Сборка в Unity (unityMCP execute_code), структурная валидация, Console 0 errors.
7. Отдельный верификатор (E2E отчёт) + `E2E_REPORT.md`, `ITERATIONS.md`, коммит Git CLI (без push).

## Проверки приёмки
- 900 квестов: 500 low / 300 medium / 100 high; 100 цепочек × 9; все пререквизиты валидны,
  нет циклов; каждый средний/высший достижим.
- 300 предметных квестов: GiveItem в onEnterActions стадии DeliverItem, DeliverItem-objective с тем же ItemData,
  turnIn NPC совпадает с targetNpc, предмет в ItemRegistry, ConsumeDeliverItems изымает его.
- У каждого квеста: offer/accept/contact/turnin/done/fail_ti/fail_w узлы; 2 ветки провала (неверный ответ +
  свидетель); все условия/действия валидны; все новые узлы достижимы, висячих рёбер нет.
- Все 1121 NPC задействованы; 1132 существующих дерева (кроме исключённых 12 NPC) получают ветки; старые
  узлы/рёбра не удаляются.
- Тексты: русский, без дублей, стиль и лор проверены редактором.

## Итог (2026-12-18)
- Тексты: 20 срезов × 45 = 900 квестов (500/300/100); 100 цепочек; 300 предметных; 5 гильдий × 180.
  Автоаудит 0/0; 10 редакторских отчётов (564 замечания: 268 major / 296 minor) — major закрыты все;
  пост-контроль подтвердил 292/293 выборочных пункта, остаток P0/P1 закрыт точечно; независимый
  верификатор — «принято» (`VERIFY_REPORT.md`, `FINAL_REVIEW.md`, `E2E_REPORT.md`).
- Unity: 900 `npcq_*` QuestDefinition (всего 907), QuestDatabase.quests=907 (null 0), 300 предметов
  (+300 записей ItemRegistry, дублей id 0), 1121 дерево дополнено: 7300 узлов, 22800 рёбер; старые
  4897 узлов и 12301 ребро сохранены; висячих 0, дублей nodeId 0, недостижимо 1 дерево (предсуществующая
  нода Игнатия); `ValidateAll()` errors=0 warnings=0; компиляция 0 ошибок.
- Награды: кредиты + репутация гильдии + INT XP (`QuestReward.intelligenceXp` → `StatsServer.ApplyXp`);
  провал: FailQuest (разрешён `Completed→Failed`) + штрафы репутации/отношения + TakeItem.
- Особенности: ассеты сохраняются в Mixed-формате (выбор владельца, коммит 2971ec47f); `Data/Quests`,
  `Resources/Items`, часть `Data/Npcs` в `.gitignore` — на диске созданы, пересборка из CSV идемпотентна;
  исправлены метаданные ферм капитанов в манифесте (корабль вместо домашней фермы).
