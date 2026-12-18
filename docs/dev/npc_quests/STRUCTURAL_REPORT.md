# T-NPC-QUESTS — структурная сверка Unity (по состоянию сборки)

## Покрытие и сетка (манифест)
- 900 квестов: low 500 / medium 300 / high 100.
- 100 цепочек × 9 слотов (l1..l5, m1..m3, h1); у всех цепочек одинаковый проверенный каркас пререквизитов:
  `l3←l1, l4←l2, l5←l3, m1←l5, m2←l4, m3←m1+m2, h1←m3`. Корней 200 (l1,l2); достижимы все 900; циклов 0.
- Все 5 гильдий: по 180 квестов (20 цепочек × 9).
- Регионы: Гималаи 666, Примум-город 171, фермы Примума 63.
- Роли: 1121 NPC пула задействован (3–5 ролей на NPC, 0 NPC вне ролей); гиверов 900 уникальных,
  сдач 609 уникальных, свидетелей 679, контактов 961; 12 служебных/именных NPC исключены.
- 300 предметных квестов (по 3 на цепочку: l2, m2, h1); 300 уникальных `itemName`.

## Ассеты Unity (после NpcQuestBuilder.Build(true))
- QuestDefinition: 907 всего, из них `npcq_*` = 900 (Data/Quests/NPCPool), 7 старых не тронуты.
- QuestDatabase.quests = 907 (900 npcq + 7 старых), null = 0; npcs = 1133; dialogTrees = 1132.
- ItemData: 300 новых в Resources/Items/QuestItems; ItemRegistry: +300 записей, дублей id = 0,
  все 300 предметов зарегистрированы; itemType Resources.
- DialogTree: 1132 ассета; затронуто 1121 (у каждого NPC пула свой), 7300 новых узлов `nq_*`:
  - 900 offer + 900 accept;
  - 1900 контактных узлов `_c1.._c3` (по 19 TalkToNpc-стадий на цепочку);
  - 900 `_turnin`, 900 `_done`, 900 `_fail_ti`, 900 `_fail_w`.
- Рёбра: +5500 корневых (offer 900, contact 1900, turnin 900, witness 1800=2×900),
  +17300 внутренних; всего новых 22800.
- Старые данные сохранены: узлов до сборки 4897 (в HEAD) = 4897 сейчас; рёбер старых 12301 = 12301;
  nodesRemoved = 0.
- Граф деревьев: висячих рёбер (target не существует) — 0 по всем 1132; недостижимых деревьев — 1
  (предсуществующее `dlg_recipe_master_ignatius.asset`, нода `unlocked_all`, не из пасса).
- `NpcQuestBuilder.ValidateAll()`: manifest=900, questsNpcq=900, content=900, **errors=0, warnings=0**.

## Ветвления и действия (проверено валидатором по каждому квесту)
- Гивер: корневое ребро → `_offer` (OfferQuest, условия QuestCompleted по всем пререквизитам) →
  «Взяться за дело» (AcceptQuest, условие QuestStateEquals(Discovered)) → `_accept`; также «Позже»/«До свидания».
- Каждая TalkToNpc-стадия: ребро от корня контакта (условие QuestStateEquals(Active)) → `_cN`.
- Сдача: ребро от корня turn-in NPC (условие QuestStateEquals(Completed)) → `_turnin`:
  - `correctOption` → CompleteObjective(Q) → `_done` (TryTurnIn: consume DeliverItem, TurnedIn, награды);
  - `wrongOption` → `_fail_ti` (onEnterActions: FailQuest + AddReputation(−) + AddNpcAttitude(−) + TakeItem для предметных);
  - «Я ещё не готов» → корень; «До свидания» → End.
- Свидетель-ловушка: два корневых ребра с одной надписью `witnessOption` (условия Active и Completed;
  видно ровно одно) → `_fail_w` (FailQuest + AddReputation(−) + AddNpcAttitude(−) + TakeItem для предметных).
- Переход Completed→Failed добавлен в QuestStateTransition (T-NPC-QUESTS) — неверный ответ на сдаче
  выполненного квеста реально проваливает его.

## Предметы
- В `onEnterActions` стадии DeliverItem — GiveItem(itemRef, itemId из ItemRegistry, itemType, intParam=1),
  срабатывает один раз при входе в стадию (после разговора с itemGiver).
- Цель DeliverItem: pickupItem = тот же ItemData, targetNpc = turnIn NPC, qty=1; при сдаче
  `ConsumeDeliverItems` изымает 1 предмет; при провале TakeItem убирает его из инвентаря.
- Имена/описания предметов — из CSV (русские), itemName в реплике itemGiver присутствует (без учёта регистра;
  в stageDesc допускается склонение — проверяется по pickupItem).

## Награды и провал
- `QuestReward.intelligenceXp` (новое поле) выдаётся в `ApplyQuestRewards` через StatsServer.ApplyXp(Intelligence);
  отображается в `BuildQuestRewardsSummary` («INT +N») и в кастомном инспекторе.
- Награды успеха: кредиты + репутация гильдии цепочки (factionRef) + INT XP:
  low 60–100 CR / +4…+6 реп / INT 3–6; medium 160–200 / +9…+12 / 9–12; high 450 / +20 / 20.
- Провал (FailQuest): штраф репутации гильдии (−3…−12) и отношения NPC (−5…−12); награды не выдаются;
  квест закрыт навсегда (oneShot).
