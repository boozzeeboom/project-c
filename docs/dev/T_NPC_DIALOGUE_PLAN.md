# T-NPC-DIALOGUE — диалоги и рассказы пула NPC (1133)

## Задача
Каждому NPC пула — систему диалогов в авторской стилистике Бруно Арендта
(корпус: `Q:\Projects\UBERAPP\content\texts\integral-author-corpus.txt`):
личная история, семейные связи (`kin`) с реальными NPC других ферм/городов/кораблей
и крючки (`hook`), мотивирующие игрока к путешествиям и встречам.

## Срезы (7 контентных агентов, модель muse-ember-1.1-free#max)
| Файл | Срез | NPC |
|---|---|---|
| dialogues_himalaya123.csv | Гималаи зоны 1–3 | 224 |
| dialogues_himalaya456.csv | Гималаи зоны 4–6 | 238 |
| dialogues_himalaya78.csv | Гималаи зоны 7–8 | 182 |
| dialogues_himalaya910_primumfarms.csv | Гималаи 9–10 + фермы Примума 0-0..0-4 | 230 |
| dialogues_primum_city.csv | Город Примум (толпа) | 100 |
| dialogues_merchants_smiths.csv | Торговцы 80 + кузнецы 20 | 100 |
| dialogues_captains_named.csv | Капитаны 20 + именные 11 | 31 |

Формат строк и стиль: `docs/dev/npc_dialogue/README_TASK.md`; выдержки корпуса:
`docs/dev/npc_dialogue/corpus_excerpts.md`; фермы: `docs/dev/npc_dialogue/farm_registry.csv`
(Гималаи 1-0..10-8 с темами из HimalayaEastBuilder.BuildLayout, дамп 2026-12-14).

## Генератор (Unity)
`Assets/_Project/Quests/Editor/NpcDialogueBuilder.cs`, меню
`Tools/Project C/Quests/Build NPC Dialogues From CSV`.
- NPC без дерева (толпа, 1002): создаёт `dlg_<npcId>.asset` в `Data/Dialogs/<папка пула>/`,
  ноды greeting/story/kin/hook, вешает на `NpcDefinition.defaultDialogTree`.
- NPC с деревом: дописывает ноды `dlg_story/dlg_kin/dlg_hook` + рёбра от корня; магазин/кузница/квесты не трогает.
- Идемпотентно; новые деревья → `QuestDatabase.dialogTrees`. Отчёт: `docs/dev/npc_dialogue/build_report.txt`.
- Откат: удалить ноды `dlg_*` / новые деревья `dlg_<npcId>` толпы, записи в QuestDatabase и ссылки в NpcDefinition.

## Приёмка
1. Покрытие CSV: 1133/1133 npcId пула, без дублей; kinName существует в пуле (или явно NEW: с предложением в families_*).
2. `Temp/validate_dialogues.py` — 0 проблем (длины, совпадения имён, дубли историй).
3. Отдельный агент-проверщик: стилистика против корпуса (не машинно), русский язык без ошибок, род глаголов по полу имени, нет противоречий существующим деревьям (Q001, Мира, капитаны, торговцы, кузнецы).
4. После генератора: Unity Console 0 ошибок по нашим файлам, выборочный прогон GetUnreachableNodes по новым деревьям, повторная выгрузка all_npcs.csv показывает defaultDialogTree у всех.
5. NEW-персонажи из families_*: активы создаются отдельным шагом после апрува списка (NpcDefinition + QuestDatabase).

Блокер на 2026-12-14: компиляция проекта красная в чужих незакоммиченных Trade-правках
(ContractWorld.cs и др.) — генератор до их фикса не запустить; контентная часть от этого не зависит.

## Проверка редактором (2026-12-14) и второй раунд
Отдельный агент-проверщик: `docs/dev/npc_dialogue/CHECK_REPORT.md` + `fixes_needed.csv`
(253 правки: 174 major / 79 minor). Вердикт: merchants_smiths и captains_named 8/10 —
в массе живые; himalaya910 7/10; primum_city 6/10 (hook-пересказы ×84);
himalaya123 5/10, himalaya78 4/10, himalaya456 3/10 — слотовые шаблоны story/kin/hook
(повторы предложений до ×34, стоковые greetingNew). Структурно все 1133 kin-ссылки валидны,
ошибки русского — точечные (род kin в 14 строках, падежи имён в himalaya123 ×50, опечатки).
Второй раунд: 6 ревизионных агентов переписывают файлы по CHECK_REPORT/fixes
(greetingNew в himalaya456 обнулён; генератор при перезапуске обновляет тексты нод dlg_*).

Сборка в Unity: тестовый срез primum_city — 100 деревьев создано, 0 недостижимых нод,
QuestDatabase.dialogTrees 131→231. Торговцы/кузнецы/капитаны/именные (129 деревьев)
дополнены нодами dlg_story/dlg_kin/dlg_hook точечным сохранением. Полная сборка —
после второго раунда текстов, одним запуском builder-а (идемпотентно).

## Финал (2026-12-14)
- Тексты прошли 5 раундов и 3 редакторские проверки (CHECK_REPORT.md → _5.md):
  вердикт «корпус целиком авторский — да, с minor-оговорками». Оценки: merchants_smiths и
  captains_named 8/10, himalaya910 и primum_city 7,5/10, himalaya78 6/10,
  himalaya123 и himalaya456 6,5/10.
- В Unity собрано 1003 новых дерева (толпа) + дополнено 129 существующих; всего 1132 дерева,
  все NPC (1133) с диалогом, QuestDatabase синхронизирован, висячих рёбер/дублей treeId нет.
- E2E-сверка: docs/dev/npc_dialogue/E2E_REPORT.md (в т.ч. чистка двух предсуществующих
  orphan-деревьев mira_default/DialogTree_New; осталась одна мёртвая нода Игнатия — вне пасса).
- NEW-персонажей не вводилось: родня — только реальные NPC пула.

Запуск builder-а в dry-режиме ДО фикса мутировал in-memory деревья существующих NPC —
они были точечно сохранены на диск (SaveAssetIfDirty по GUID), код генератора исправлен
(dry-run больше не мутирует; общее дерево MiraDefault — пропуск с предупреждением).
