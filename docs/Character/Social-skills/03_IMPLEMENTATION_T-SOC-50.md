# T-SOC-50 — реализация 50 социальных навыков

> **Дата:** 2026-12-07
> **Предыдущий этап:** T-SOC-01 (окно графа, 4+1 навык)
> **Дизайн:** `02_DESIGN_50.md`

## 1. Что сделано

### Ядро

| Файл | Назначение |
|---|---|
| `Assets/_Project/Scripts/Skills/Social/SocialSkillEffectId.cs` | стабильные id эффектов (`stringParam`) |
| `Assets/_Project/Scripts/Skills/Social/SocialSkillProfile.cs` | финальные множители/флаги игрока |
| `Assets/_Project/Scripts/Skills/Social/SocialSkillService.cs` | сборка профиля из `SkillNodeConfig.effects`, серверный/клиентский кэш по версии, тексты эффектов для UI |
| `Assets/_Project/Scripts/Skills/Social/SocialSkillCatalog.cs` | единый каталог 50 навыков (id, грейд, XP, INT, prereqs, эффекты, колонка/ряд дерева) |
| `Assets/_Project/Editor/Skills/SocialSkillAssetBuilder.cs` | генератор/валидатор 50 `SkillNodeConfig`-ассетов (Unity API, без ручного YAML/meta) |

### Данные

- 50 ассетов в `Assets/_Project/Resources/Skills/Skill_Social*.asset`.
- 5 старых ассетов обновлены на месте (сохранены GUID): BasicTalk, Barter,
  Persuasion, Leadership, Stargazer.
- Новые 45 созданы средствами `AssetDatabase.CreateAsset` (Unity сам сделал .meta).
- Prerequisites связаны object reference, `treeX/treeY` задают 11 колонок и грейды.

### Интеграции (код)

| Файл | Изменение |
|---|---|
| `Scripts/Stats/StatsServer.cs` | диалоговый и квестовый XP-множители из профиля |
| `Quests/Core/QuestWorld.cs` | buy/sell/rep множители торговцев из профиля |
| `Trade/Scripts/Core/TradeWorld.cs` | скидка/надбавка и оптовая скидка на рынках станций |
| `Trade/Scripts/Core/ContractWorld.cs` | множитель награды контракта (delivery и receipt) |
| `Scripts/Knowledge/KnowledgeManager.cs` | 2 INT XP за новое знание × `KnowledgeXpMult` |
| `Scripts/Crafting/CraftingServer.cs` | скорость крафта, +INT к качеству, возврат ингредиента |
| `Scripts/ResourceNode/ResourceNode.cs` | скорость сбора, шанс лишней единицы, редкая жила |
| `Scripts/Player/ShipController.cs` | скорость, расход топлива, аварийная дозаправка, шторм/высота |
| `Scripts/Ship/ShipFuelSystem.cs` | перегрузка `ConsumeFuelPerSecond(..., efficiencyMult)` |
| `Scripts/Ship/ShipModuleServer.cs` | скидка на ремонт корпуса (сервер) |
| `Scripts/Ship/UI/RepairManagerWindow.cs` | та же скидка в цене кнопки/запроса |
| `Scripts/Docking/Client/ShipRadioScanner.cs` | радиус связи/сканера и качество сигнала |
| `Scripts/Docking/Network/DockingServer.cs` | окно посадки с приоритетом стыковки |
| `Scripts/Companions/CompanionInventoryBinder.cs` | +слот компаньона, бонус спутнику |
| `Scripts/Companions/CompanionAgent.cs` | `ApplyOwnerSkillBoost` |
| `Scripts/Combat/Implementations/PlayerTarget.cs` | HP после респавна, защита знаний при смерти |
| `Scripts/Skills/SkillsWorld.cs` | `LearnVersion`, `CollectLearnedSkillConfigs`, сброс кэшей |
| `Scripts/Skills/SkillsClientState.cs` | `Version`, `CollectLearnedSkillConfigs` |
| `Scripts/Skills/UI/SocialSkillTreeWindow.cs` | видимость следующего грейда, заголовки линий, описания эффектов |

## 2. Как проверить вручную (Play Mode делает пользователь)

1. Открыть `BootstrapScene`, войти в игру.
2. P → ПЕРСОНАЖ → «Изучить навык»: дерево из 11 колонок с заголовками.
3. Изучить `social_basic_talk` (бесплатно) → появляются первые грейды линий.
4. Изучить `social_trade_appraisal_1` → цена продажи на рынке/у торговца растёт на 5%.
5. Изучить `social_craft_artisan_1` → качество крафта ощутимо выше (эквивалент +5 INT).
6. Изучить `social_pilot_1` → максимальная скорость корабля выше; `social_pilot_fuel` — расход ниже.
7. «Забыть» навык → бонус сразу исчезает (профиль пересобирается по версии).

## 3. Валидация

- `ProjectC/Skills/Validate Social Skill Assets (50)` — 50 навыков, DAG без циклов, все ассеты на месте.
- `check_compile_errors` — без ошибок.
- Каталог и ассеты сверены скриптом: 50 файлов / 50 уникальных `skillId`, у всех есть эффекты.

## 4. Ограничения

- Баланс величин — первый проход; все значения меняются в ассетах без кода.
- Окно навыков по-прежнему использует общую вёрстку `SkillTreeWindow`; для 11 колонок
  добавлены только заголовки и прокрутка (она уже была HorizontalAndVertical).
- Сетевой анти-чит: все серверные бонусы читаются из серверного `SkillsWorld`; клиентские
  (связь, компаньоны, цена ремонта в UI) — только отображение/локальные подсистемы, сервер
  пересчитывает стоимость ремонта сам.
