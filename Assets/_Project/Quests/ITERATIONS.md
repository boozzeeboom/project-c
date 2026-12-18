# Iterations

## Итерация от 2026-07-31

**Задача:** Unified Quest Graph v5 — единый нодовый редактор, связывающий NpcDefinition + DialogTree + QuestDefinition в одном GraphView. Архитектура: промежуточный QuestGraphModel (write-through адаптер), семантические порты, 6 типов нод.

**Коммит:** `c2b6494db8a2a962239a9de7b83820c7339fb6c3` — T-QEDIT: Unified Quest Graph v5

**Изменения:**
- `Assets/_Project/Quests/ARCHITECTURE_PLAN.md` — архитектурный план (новый)
- `Assets/_Project/Quests/Editor/QuestGraphModel.cs` — модель-адаптер (новый)
- `Assets/_Project/Quests/Editor/GraphNodes.cs` — 6 классов нод (новый)
- `Assets/_Project/Quests/Editor/UnifiedQuestGraphView.cs` — GraphView + Window (переписан)
- `Assets/_Project/Quests/Editor/UnifiedQuestGraphView_DEPRECATED.txt` — старый v4 (архивирован)

## Итерация от 2026-11-27 — T-MERCH80

**Задача:** 80 именных торговцев PRIMUM на базе канонического префаба Миры: свои `NpcDefinition`, свои `NpcMerchantTable`, живые диалоги, расстановка в `WorldScene_0_0` группой `NPC_PRIMUM_MERCHANTS`, FO-регистрация.

**Коммит:** T-MERCH80 (см. `git log`).

**Изменения:**
- `Assets/_Project/Quests/Data/Npcs/Merchants/` — 80 `NpcDefinition`.
- `Assets/_Project/Quests/Data/Merchants/` — 80 `NpcMerchantTable`.
- `Assets/_Project/Quests/Data/Dialogs/Merchants/` — 80 `DialogTree`.
- `Assets/_Project/Quests/Data/QuestDatabase.asset` — аддитивная регистрация.
- `Assets/_Project/Scenes/World/WorldScene_0_0.unity` — группа `NPC_PRIMUM_MERCHANTS` (80 экземпляров).
- `Assets/_Project/Prefabs/FloatingOrigin/GlobalMotionPilotSceneCatalog.asset`, `GlobalMotionPilotProfile.asset` — FO-записи и digest.
- `docs/dev/T_MERCH80_PRIMUM_MERCHANTS.md` — описание, группы, проверка.

## Итерация от 2026-11-27 — T-MERCH80b

**Задача:** задать торговцам из T-MERCH80 правильные фракции (только `GuildOfSuccess` / `FreeTraders` / `Villagers`) и подобрать по полу/профилю модель из `Assets/Generated_Models_Rigged_NPC`, вместо одинаковой модели Миры.

**Коммит:** T-MERCH80b (см. `git log`).

**Изменения:**
- `Assets/_Project/Quests/Data/Npcs/Merchants/Merchant_001..080.asset` — `factionRef` + legacy `faction` по группе товара (30 Guild of Success, 21 Free Traders, 29 Villagers).
- `Assets/_Project/Scenes/World/WorldScene_0_0.unity` — у 80 экземпляров обновлён `NpcSocialBrain.faction`, модель `Visual/HumanM_Model` заменена на gender-matched `Model_*` из каталога; ANIMATOR `NpcAnimator_Goblin`, root motion off, humanoid avatar.
- `Assets/_Project/Prefabs/FloatingOrigin/GlobalMotionPilotSceneCatalog.asset`, `GlobalMotionPilotProfile.asset` — перепечён каталог после смены вложенных префабов (210 entries, digest сходится).
- `Tools/MerchantPrimumn80/Generator.cs` — `PreviewModels`, `ApplyFactionsAndModels`, `ProbeModelBounds`, `VerifyFactionsAndModels`, `AuditAllTradeNpcs`.
- `docs/dev/T_MERCH80_PRIMUM_MERCHANTS.md` — таблица фракций и моделей.

## Итерация от 2026-11-27 — T-MERCH-REP01

**Задача:** динамическое ценообразование торговцев и кузнецов от личного отношения NPC (`NpcAttitude`) и репутации фракции (`FactionReputation`): 8 геймплейных ступеней (`MerchantStandingTier`), скидка вплоть до 75% при высокой репутации, наценка до +100% при отрицательной и полный отказ от торговли при сильной вражде (`❤ <= -50`, `⚑ <= -60` или индекс `<= -50`).

**Коммит:** T-MERCH-REP01 (см. `git log`).

**Изменения:**
- `Assets/_Project/Quests/Merchants/NpcMerchantTable.cs` — `MerchantStandingTier`, расчёт `StandingScore` (60% NPC + 40% фракция), кусочно-линейная шкала скидок до `-75%` и наценок до `+100%`, влияние на цену скупки с анти-эксплойт потолком, проверка отказа `EvaluateTradeRefusal`, бесшовная миграция существующих таблиц (`0.20 → 0.75`).
- `Assets/_Project/Quests/Merchants/NpcBlacksmithConfig.cs` — синхронизация потолка скидки до 75%, наценки до +100% и флага отказа кузнеца при низкой репутации.
- `Assets/_Project/Quests/Dto/MerchantDtos.cs`, `Assets/_Project/Quests/Dto/BlacksmithDtos.cs` — код результата `TradeRefused`, поля `standingTier`, `standingScore`, `isTradeRefused`, `tradeRefusedReason` в снапшотах.
- `Assets/_Project/Quests/Core/QuestWorld.cs` — серверная блокировка сделок при бойкоте (`TradeRefused`), заполнение тира и причины отказа в снапшотах магазина и кузницы.
- `Assets/_Project/Quests/UI/DialogWindow.cs` — отображение ступени отношений (`[★ Свой человек]`, `[Уважаемый]`, `[🚫 Бойкот]` и т.д.), баннера причины отказа и блокировки кнопок покупки/продажи/ковки.
- `Assets/_Project/Quests/Editor/NpcMerchantTableEditor.cs`, `Assets/_Project/Quests/Editor/NpcBlacksmithConfigEditor.cs`, `Tools/MerchantPrimumn80/Generator.cs` — поля настройки наценки и порогов отказа в инспекторе и генераторе.
- `docs/NPC_quests/merchants/README.md`, `00_NPC_MERCHANT_GUIDE.md`, `01_NPC_BLACKSMITH_GUIDE.md`, `docs/dev/T_MERCH80_PRIMUM_MERCHANTS.md` — документация формул и таблицы уровней.

## Итерация от 2026-11-30 — T-MERCH81

**Задача:** расставить 80 именных торговцев из `NPC_PRIMUM_MERCHANTS` по торговым домам трёх аллей: 1 торговец = 1 дом, дома обеих сторон улицы.

**Коммит:** T-MERCH81 (см. `git log`).

**Изменения:**
- `Assets/_Project/Scenes/World/WorldScene_0_0.unity` — 80 торговцев перенесены с временной сетки в дома `S2_TRD_P1_28H` (28), `S3_TRD_P2_26H` (26), `S4_TRD_P3_26H` (26); позиция на 3 м вглубь от витрины, на NavMesh, лицом к улице.
- `Assets/_Project/Editor/Npc/MerchantHousePlacement.cs` — идемпотентный инструмент расстановки и проверки (меню `ProjectC → World → PRIMUM`), отчёт в `docs/world/primum_city/data/merchant_house_placement.csv`.
- `docs/dev/T_MERCH80_PRIMUM_MERCHANTS.md` — правила постановки, карта аллей, результат проверки 80/80.

## Итерация от 2026-12-03 — T-SMITH20

**Задача:** 20 именных кузнецов PRIMUM рядом с Мирой: уникальные имена, диалоги с заготовкой под квесты, фракции (13 Мысли / 5 Созидания / 2 свободных), ровно один материал на мастера (6 бронза, 7 сталь, 6 композит, 1 антигравий), продажа своего металла и изделий своего тира втрое дороже рынка; антигравийный мастер не продаёт сырой антигравий.

**Изменения:**
- `Assets/_Project/Quests/Data/Npcs/Blacksmiths/` — 20 `NpcDefinition`.
- `Assets/_Project/Quests/Data/Merchants/Blacksmiths/` — 20 `NpcMerchantTable`.
- `Assets/_Project/Quests/Data/Blacksmiths/` — 20 `NpcBlacksmithConfig`.
- `Assets/_Project/Quests/Data/Dialogs/Blacksmiths/` — 20 `DialogTree`.
- `Assets/_Project/Resources/Equipment/Blacksmith/` — 3 слитка, 28 именованных частей комплектов брони, 20 именных работ.
- `Assets/_Project/Quests/Data/QuestDatabase.asset` — аддитивная регистрация 20 NPC и 20 деревьев.
- `Assets/_Project/Scenes/World/WorldScene_0_0.unity` — корневая коллекция `NPC_PRIMUM_BLACKSMITHS` (20 экземпляров) в 8.5–21.6 м от Миры, на NavMesh.
- `Assets/_Project/Prefabs/FloatingOrigin/GlobalMotionPilotSceneCatalog.asset`, `GlobalMotionPilotProfile.asset` — 21 новая FO-запись, digest сходится.
- `Tools/BlacksmithPrimumn20/Generator.cs` — идемпотентный генератор и проверки.
- `docs/dev/T_SMITH20_PRIMUM_BLACKSMITHS.md` — таблица кузнецов, фракций, цен, диалогов и проверки.

## Итерация от 2026-12-13 — T-Q19.4 (NPC CSV экспорт пула)

**Задача:** выгрузить весь пул NPC с историей в одну таблицу и проверить, что ни один NPC не теряется (старый `NpcCsvImporter` искал ассет плоско по `{npcId}.asset` в корне и не знал сервис `Blacksmith`).

**Изменения:**
- `Assets/_Project/Quests/Editor/NpcCsvExporter.cs` — новый экспортер (меню `Tools/Project C/Quests/Export All NPCs to CSV`): все `t:NpcDefinition` проекта, тип по папке пула (Crowd/Merchant/Blacksmith/Captain/Named) + отдельные флаги `isMerchant`/`isBlacksmith`, сверка с `QuestDatabase.npcs`, сводка рядом с CSV. UTF-8 BOM — русские имена читаются в Excel.
- `Assets/_Project/Quests/Editor/NpcCsvImporter.cs` — поиск NPC по `npcId` среди всех подпапок пула (+чип по имени файла), добавлен сервис `Blacksmith` в `ParseServices` (T-Q19.3 доработан под полный ввод).
- `Assets/_Project/Quests/Import/all_npcs.csv` + `all_npcs.summary.txt` — выгрузка: 1133 NPC (Crowd 1002 = PrimumCrowd 100 + PrimumFarmCrowd 76 + GeneratedFarmCrowd 826; Merchant 80; Blacksmith 20; Captain 20; Named 11 = корень 5 + Q001 6), 31 колонка, дублей/пустых `npcId` нет, в QuestDatabase 1133/1133. Не-NPC `BlacksmithConfig_*.asset` в папке Merchants корректно не попадает в таблицу.

## Итерация от 2026-12-14 — T-NPC-DIALOGUE (диалоги и рассказы пула)

**Задача:** каждому из 1133 NPC — диалог в авторской стилистике Бруно Арендта (корпус `integral-author-corpus.txt`): личная история, родня на других фермах/в городе/на кораблях, крючки к исследованию. 7 контентных агентов по срезам пула + редакторские проверки (CHECK_REPORT_1–5).

**Изменения:**
- `docs/dev/npc_dialogue/` — авторские CSV по срезам (`dialogues_*.csv`, 1133 строки: story/kin/hook), деревья родства (`families_*.md`, кланы по фамилиям с ветками по фермам), реестр ферм, план и отчёты проверок. NEW-персонажей не заведено — родня только реальные NPC пула.
- `Assets/_Project/Quests/Editor/NpcDialogueBuilder.cs` — генератор деревьев из CSV (меню `Tools/Project C/Quests/Build NPC Dialogues From CSV`): толпе создаёт `dlg_<npcId>` (greeting/story/kin/hook), существующим деревьям дописывает `dlg_*`, общие деревья пропускает с предупреждением, регистрирует в QuestDatabase. Идемпотентен, обновляет тексты нод.
- Ассеты: +1003 новых дерева толпы (100 город + 76 фермы Примума + 826 Гималаи + Горгона), +129 существующих дополнено нодами dlg_*; QuestDatabase.dialogTrees = 1132. E2E-чистка: удалены orphan-деревья `mira_default`/`DialogTree_New`. Детали и вердикты редактора — `docs/dev/T_NPC_DIALOGUE_PLAN.md`, `docs/dev/npc_dialogue/E2E_REPORT.md`, `CHECK_REPORT_5.md` (корпус авторский — да, с minor-оговорками).


## Итерация от 2026-12-18 — T-NPC-QUESTS (900 квестов между NPC пула)

**Задача:** 100 высших + 300 средних + 500 низших квестов (100 цепочек × 9) между реальными NPC пула в стиле Бруно Арендта; лор за ~20 лет до книги (2069–2071); награды — кредиты, репутация гильдий, INT; ветвления к провалу; прогрессия низшие→средние→высшие; предметы с корректной выдачей/изъятием; без висящих веток; редакторская проверка и верификация.

**Изменения:**
- `docs/dev/npc_quests/` — авторские CSV 20 срезов (900 квестов: offer/accept/контакты/сдача/верные и неверные ответы/свидетели/предметы), `quest_manifest.csv` (роли 1121 NPC, 300 предметных квестов, пререквизиты, награды), `slices/`, `editor_reports/` (10 редакторов, 564 замечания: 268 major/296 minor — закрыты), `VERIFY_REPORT.md`, `FINAL_REVIEW.md`, `E2E_REPORT.md`, `PLAN.md`, `LORE_BRIEF.md`, `STYLE_GUIDE.md`, `README_TASK.md`.
- `Assets/_Project/Quests/Editor/NpcQuestBuilder.cs` — генератор из CSV (меню `Tools/Project C/Quests/Build NPC Quests From CSV` и `Validate NPC Quests`): 900 `QuestDefinition` (`Data/Quests/NPCPool/npcq_*`) со стадиями/целями/наградами/пререквизитами, 300 `ItemData` (`Resources/Items/QuestItems`) + 300 записей `ItemRegistry`, ветки в 1121 `DialogTree` (префикс `nq_`: offer/accept, контакты, turnin/done/fail_ti, fail_w с условиями Active/Completed), `NpcDefinition.questOfferRefs/questTurnInRefs`, `QuestDatabase.quests`; идемпотентен.
- Код наград/провала: `QuestReward.intelligenceXp` + выдача через `StatsServer.ApplyXp(Intelligence)` (`QuestWorld.ApplyQuestRewards`), строка награды в `QuestServer.BuildQuestRewardsSummary` (`INT +N`), поле в `QuestRewardDrawer`, валидация в `QuestDefinitionValidator`; `QuestStateTransition`: добавлен переход `Completed→Failed` (неверный ответ на сдаче проваливает выполненный квест).
- Итог: 900 квестов (500/300/100), 300 предметных, 1121 NPC задействован (3–5 ролей), 5 гильдий ×180; 7300 новых узлов, 22800 новых рёбер; старые 4897 узлов и 12301 ребро сохранены; висячих 0, дублей 0, недостижимо 1 дерево (предсуществующая нода Игнатия). `ValidateAll()` 0 ошибок/0 предупреждений; аудит 0/0; независимый верификатор — принято.
