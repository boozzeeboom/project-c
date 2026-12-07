# T-SOC-50 — 50 социальных навыков, подключённых к подсистемам

> **Дата:** 2026-12-07
> **Тикет:** T-SOC-50 (развитие T-SOC-01)
> **Статус:** реализовано, скомпилировано; Play Mode проверяет пользователь.

## 1. Принципы

1. **Один навык — один узел DAG.** Грейд (I → II → III) — отдельный узел с
   `prerequisites` на предыдущий грейд. Так видно цену каждого шага, работает
   существующий `SkillsWorld.TryLearnSkill` (проверка prereq → INT-тир → XP).
2. **Кросс-линии = «что без чего не учится».** Например, пилотаж требует
   картографии, штормовой пилот — «Чтения погоды», гильдия — «Лидерства».
3. **Механика data-driven.** Величина эффекта живёт в `SkillNodeConfig.effects`
   (`Type.PassiveEffect`, `stringParam = SocialSkillEffectId.*`, `floatValue`).
   Центральный `SocialSkillService` суммирует эффекты всех изученных навыков.
4. **Каждый навык реально подключён** к серверной или клиентской подсистеме
   (таблица §4). Никаких «затычек» и декоративных описаний.
5. **Кэш по версии.** `SkillsWorld.LearnVersion` / `SkillsClientState.Version`
   инвалидируют профиль; горячие вызовы (скорость корабля, связь, урон) не
   пересобирают набор навыков каждый кадр.

## 2. Эффекты и пределы

| id | смысл | предел в профиле |
|---|---|---|
| `social_dialog_xp` | +% INT XP за диалоги | ×1.0…×2.5 |
| `social_quest_xp` | +% INT XP за квесты | ×1.0…×2.0 |
| `social_knowledge_xp` | +% INT XP за открытие знаний | ×1.0…×2.5 |
| `trade_rep_gain` | +% к приросту отношения/репутации | ×0.2…×2.5 |
| `trade_buy_discount` | −% к цене покупки | ×0.55…×1.0 |
| `trade_sell_bonus` | +% к цене продажи | ×1.0…×1.4 |
| `trade_bulk_discount` | −% за крупную партию (qty ≥ 10, полный эффект с 50) | 0…20% |
| `contract_reward` | +% к награде контракта | +0…50% |
| `craft_int_bonus` | +плоский INT к роллу качества | 0…40 |
| `craft_speed` | +% к скорости крафта | +0…50% |
| `craft_refund` | шанс вернуть ингредиент | 0…50% |
| `mining_yield` | шанс +1 к добыче | 0…60% |
| `mining_speed` | +% к скорости сбора | +0…50% |
| `mining_rare` | шанс редкой жилы (+1) | 0…30% |
| `ship_speed` | +% к максимальной скорости | +0…25% |
| `fuel_efficiency` | −% к расходу топлива | ×0.6…×1.0 |
| `storm_resist` | −% турбулентности/шторма | 0…70% |
| `repair_discount` | −% к стоимости ремонта | ×0.5…×1.0 |
| `altitude_tolerance` | −% штрафа высотного коридора | 0…60% |
| `comm_range` | +% к радиусу связи/сканера | ×1.0…×2.5 |
| `scanner_detail` | +качество сигнала | 0…3 ступени |
| `dock_window` | +% к окну посадки | +0…100% |
| `emergency_refuel` | аварийная дозаправка 25% при пустом баке | флаг, КД 120 с |
| `companion_capacity` | +активные компаньоны | 0…3 |
| `companion_power` | +% скорости/точности спутника | +0…50% |
| `respawn_hp` | +% HP после смерти | 0…50% |
| `knowledge_loss_prot` | −% шанса потери знаний при смерти | 0…80% |
| `constellation_sight` | видны линии созвездий | флаг |

## 3. Каталог 50 навыков

Формат: `skillId` — Название — грейд — XP — INT-тир — prerequisites — эффекты.

### 3.1 Риторика (7)

| skillId | Название | Гр. | XP | INT | prereqs | эффект |
|---|---|---|---|---|---|---|
| `social_basic_talk` | Базовый разговор | 1 | 0 | 0 | — | dialog +10% |
| `social_persuasion` | Убеждение | 2 | 100 | 2 | basic_talk | dialog +25%, buy −2%, rep +25% |
| `social_leadership` | Лидерство | 3 | 200 | 4 | barter, persuasion | dialog +15%, buy −3%, sell +3%, rep +20% |
| `social_oratory` | Ораторское искусство | 3 | 160 | 3 | persuasion | quest +10% |
| `social_diplomacy` | Дипломатия | 4 | 240 | 4 | persuasion | quest +5%, rep +20% |
| `social_intimidation` | Устрашение | 4 | 220 | 4 | barter | buy −5% |
| `social_rumors` | Слухи и сплетни | 3 | 150 | 3 | basic_talk, scholar_1 | knowledge +15% |

### 3.2 Торговля (6)

| skillId | Название | Гр. | XP | INT | prereqs | эффект |
|---|---|---|---|---|---|---|
| `social_barter` | Торговля | 2 | 100 | 2 | basic_talk | buy −5%, sell +5% |
| `social_trade_appraisal_1` | Оценка товара I | 1 | 60 | 0 | basic_talk | sell +5% |
| `social_trade_appraisal_2` | Оценка товара II | 2 | 120 | 2 | appraisal_1 | sell +5% |
| `social_trade_appraisal_3` | Оценка товара III | 3 | 180 | 3 | appraisal_2 | sell +5% |
| `social_trade_bulk` | Оптовые сделки | 3 | 170 | 3 | appraisal_2, barter | bulk −8% |
| `social_trade_contracts` | Контрактное дело | 4 | 240 | 4 | barter, persuasion | contract +12% |

### 3.3 Торговые связи (2)

| skillId | Название | Гр. | XP | INT | prereqs | эффект |
|---|---|---|---|---|---|---|
| `social_trade_merchant_guild` | Торговая гильдия | 5 | 320 | 5 | leadership, appraisal_2 | buy −4%, sell +4%, rep +30% |
| `social_trade_black_market` | Чёрный рынок | 5 | 320 | 5 | intimidation, appraisal_2 | sell +8%, rep −15% |

### 3.4 Учёность (4)

| skillId | Название | Гр. | XP | INT | prereqs | эффект |
|---|---|---|---|---|---|---|
| `social_scholar_1` | Учёность I | 1 | 70 | 1 | basic_talk | knowledge +10% |
| `social_scholar_2` | Учёность II | 2 | 130 | 2 | scholar_1 | knowledge +10% |
| `social_scholar_3` | Учёность III | 3 | 190 | 3 | scholar_2 | knowledge +10% |
| `social_lore_keeper` | Хранитель знаний | 4 | 280 | 4 | scholar_3, stargazer | knowledge +20% |

### 3.5 Картография (5)

| skillId | Название | Гр. | XP | INT | prereqs | эффект |
|---|---|---|---|---|---|---|
| `social_stargazer` | Звёздочёт | 2 | 150 | 2 | basic_talk | созвездия, comm +5% |
| `social_cartographer_1` | Картограф I | 1 | 70 | 1 | basic_talk | comm +10% |
| `social_cartographer_2` | Картограф II | 2 | 130 | 2 | cartographer_1 | comm +10% |
| `social_cartographer_3` | Картограф III | 3 | 190 | 3 | cartographer_2, stargazer | comm +10% |
| `social_route_memory` | Память маршрутов | 4 | 240 | 4 | cartographer_3 | speed +2%, fuel −3% |

### 3.6 Пилотаж (6)

| skillId | Название | Гр. | XP | INT | prereqs | эффект |
|---|---|---|---|---|---|---|
| `social_pilot_1` | Пилотаж I | 2 | 110 | 2 | cartographer_1 | speed +3% |
| `social_pilot_2` | Пилотаж II | 3 | 170 | 3 | pilot_1 | speed +3% |
| `social_pilot_3` | Пилотаж III | 4 | 230 | 4 | pilot_2 | speed +3% |
| `social_pilot_fuel` | Экономия топлива | 4 | 240 | 4 | pilot_2, scholar_1 | fuel −8% |
| `social_pilot_storm` | Штормовой пилот | 5 | 320 | 5 | pilot_2, weather_reading | storm −25% |
| `social_pilot_repair` | Полевой ремонт | 4 | 230 | 4 | pilot_1, artisan_1 | repair −20% |

### 3.7 Связь и стыковка (5)

| skillId | Название | Гр. | XP | INT | prereqs | эффект |
|---|---|---|---|---|---|---|
| `social_comm_etiquette_1` | Этикет связи I | 1 | 60 | 0 | basic_talk | comm +15% |
| `social_comm_etiquette_2` | Этикет связи II | 2 | 120 | 2 | etiquette_1 | comm +15% |
| `social_radio_operator` | Радист | 3 | 180 | 3 | etiquette_2, cartographer_1 | comm +10%, сигнал +1 |
| `social_dock_priority` | Приоритет стыковки | 4 | 240 | 4 | etiquette_2, pilot_1 | окно посадки +50% |
| `social_distress` | Сигнал бедствия | 5 | 320 | 5 | radio_operator, leadership | аварийная дозаправка |

### 3.8 Крафт (5)

| skillId | Название | Гр. | XP | INT | prereqs | эффект |
|---|---|---|---|---|---|---|
| `social_craft_artisan_1` | Мастерство I | 2 | 120 | 2 | basic_talk, appraisal_1 | craft INT +5 |
| `social_craft_artisan_2` | Мастерство II | 3 | 180 | 3 | artisan_1 | craft INT +5 |
| `social_craft_artisan_3` | Мастерство III | 4 | 240 | 4 | artisan_2 | craft INT +5 |
| `social_craft_speed` | Поточная работа | 3 | 180 | 3 | artisan_1 | craft speed +10% |
| `social_craft_materials` | Бережливый мастер | 5 | 320 | 5 | artisan_2, scholar_1 | refund 15% |

### 3.9 Добыча (5)

| skillId | Название | Гр. | XP | INT | prereqs | эффект |
|---|---|---|---|---|---|---|
| `social_mining_prospector_1` | Старатель I | 1 | 70 | 1 | cartographer_1 | yield +12% |
| `social_mining_prospector_2` | Старатель II | 2 | 130 | 2 | prospector_1 | yield +12% |
| `social_mining_prospector_3` | Старатель III | 3 | 190 | 3 | prospector_2 | yield +12% |
| `social_mining_speed` | Быстрая добыча | 2 | 120 | 2 | prospector_1 | mining speed +10% |
| `social_mining_rare` | Редкие жилы | 5 | 330 | 5 | prospector_3, scholar_2 | rare 8% |

### 3.10 Компаньоны (2)

| skillId | Название | Гр. | XP | INT | prereqs | эффект |
|---|---|---|---|---|---|---|
| `social_animal_handling` | Дрессировка | 2 | 120 | 2 | basic_talk | +1 компаньон |
| `social_companion_command` | Командование спутником | 4 | 240 | 4 | animal_handling, leadership | companion +15% |

### 3.11 Выживание (3)

| skillId | Название | Гр. | XP | INT | prereqs | эффект |
|---|---|---|---|---|---|---|
| `social_weather_reading` | Чтение погоды | 2 | 120 | 2 | stargazer | storm −10% |
| `social_altitude_permits` | Высотные допуски | 4 | 240 | 4 | pilot_1, etiquette_1 | altitude −30% |
| `social_medic` | Медик | 3 | 190 | 3 | scholar_1 | respawn HP +20%, knowledge loss −30% |

## 4. Куда подключено (реальные хуки)

| Подсистема | Файл / метод | Что читает из профиля |
|---|---|---|
| Диалоги/квесты (INT XP) | `Stats/StatsServer.cs` → `GetSocialXpMultiplier`, `GetQuestXpMultiplier` | `DialogXpMult`, `QuestXpMult` |
| Торговцы/репутация | `Quests/Core/QuestWorld.cs` → `GetPlayerSocialTradeModifiers` | `TradeBuyMult`, `TradeSellMult`, `TradeRepMult` |
| Рынки станций | `Trade/Scripts/Core/TradeWorld.cs` → `TryBuyCore`, `TrySellCore` | `TradeBuyMult`, `TradeSellMult`, `BulkBuyDiscount` |
| Контракты | `Trade/Scripts/Core/ContractWorld.cs` → оба `TryComplete*Core` | `ContractRewardMult` |
| Знания | `Knowledge/KnowledgeManager.cs` → `UnlockAll` | `KnowledgeXpMult` (2 INT XP за новое знание) |
| Крафт | `Crafting/CraftingServer.cs` → `StartCraft`, `Collect` | `CraftSpeedMult`, `CraftIntBonus`, `CraftRefundChance` |
| Добыча | `ResourceNode/ResourceNode.cs` → `TryStartGather`, `CompleteGather` | `MiningSpeedMult`, `MiningYieldChance`, `MiningRareChance` |
| Скорость/топливо | `Player/ShipController.cs` → `ClampVelocity`, `ToggleEngineServerRpc`, `FixedUpdate`, `ShipFuelSystem.ConsumeFuelPerSecond` | `ShipSpeedMult`, `FuelConsumptionMult`, `EmergencyRefuelReady` |
| Шторм/высота | `Player/ShipController.cs` → `ValidateAndApplyAltitudeEffects` | `StormResist`, `AltitudeTolerance` |
| Ремонт корпуса | `Ship/ShipModuleServer.cs` → `RequestRepairHullRpc`; `Ship/UI/RepairManagerWindow.cs` | `RepairCostMult` |
| Радио/сканер | `Docking/Client/ShipRadioScanner.cs` → `GetShipCommRange`, `ScanNearbyShips` | `CommRangeMult`, `ScannerDetail` |
| Стыковка | `Docking/Network/DockingServer.cs` → `RequestDockingRpc` | `DockWindowMult` |
| Компаньоны | `Companions/CompanionInventoryBinder.cs`, `CompanionAgent.ApplyOwnerSkillBoost` | `CompanionCapacityBonus`, `CompanionPowerMult` |
| Смерть/респавн | `Combat/Implementations/PlayerTarget.cs` → `TriggerDeathRespawn` | `RespawnHpBonus`, `KnowledgeLossProtection` |
| Созвездия | `Core/DayNight/ConstellationController.cs` (по `social_stargazer`) | `HasConstellationSight` / skill id |
| Дерево навыков | `Skills/UI/SocialSkillTreeWindow.cs` | видимость грейдов, описания эффектов из `SocialSkillService.DescribeEffect` |

## 5. Проверка

- [x] Компиляция без ошибок (`check_compile_errors`).
- [x] 50 ассетов `Skill_Social*.asset`, 50 уникальных `skillId`, каталог совпадает с ассетами.
- [x] У каждого ассета есть эффект; у всех, кроме корня `social_basic_talk`, есть prerequisites.
- [x] Валидатор `ProjectC/Skills/Validate Social Skill Assets (50)` — DAG без циклов, все ассеты на месте.
- [ ] Ручная проверка в Play Mode (пользователь): выучить 2–3 грейда, увидеть рост цены/скорости/добычи; «Забыть» возвращает базовые значения.

## 6. Совместимость и баланс

- Старые id навыков сохранены (`social_basic_talk`, `barter`, `persuasion`, `leadership`, `stargazer`) — сейвы не ломаются.
- Заглушечные `StatMod` (INT +2/+3/+1), которые висели на старых 4 навыках, заменены
  реальными социальными эффектами (диалоги/торговля/репутация/созвездия). Это осознанная
  балансная правка T-SOC-50: старые значения были плейсхолдерами «Tactical bonus».
- Новые ассеты — в `Resources/Skills`, подхватываются `SkillsWorld.LoadAllSkills` без правок загрузчика.
- Эффекты ограничены сверху/снизу в `SocialSkillService.BuildProfile`, поэтому стаки грейдов и будущие навыки не ломают баланс.
- Старые параметры `dialog_xp_10pct` / `recruit_npc` поддержаны как legacy в `SocialSkillEffectId` (на случай старых сборок/ассетов).
