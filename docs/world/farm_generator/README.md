# T-FARMGEN01 — процедурный генератор фермы из Farm_parts

> Собирает префаб новой фермы из готового набора `Assets/_Project/Prefabs/Farm_parts`,
> расставляет площадки, дома, производство, мосты, опоры, пады и обвязку рынка/доков.

## 1. Что делает скрипт

Один редакторский инструмент собирает префаб фермы по seed и настройкам:

- площадки — круглая (`⌀18`) и прямоугольные (`24×16`, `12×8`);
- мостики `6 м` / `12 м` между площадками;
- стыковочные пады `DockPad_Medium` на нижнем ярусе (`y=−3.5`), забором к кромке прямоугольной
  пром-площадки (T-FARMGEN03; круглая Hub падов не получает — только мосты);
- опор в префабе нет (T-FARMGEN03): адаптивные башни до террейна печёт `Farm Supports` в сцене;
- жилые дома (1F / 2F) — 3–10 на ферму;
- склады `20×12` и производственные корпуса `18×13` — 2–10 на ферму;
- лестницы и пропсы (ящики, бочки, контейнеры, паллеты);
- менеджер маркета (NPC) с уникальным тематическим ассортиментом;
- ремонтный менеджер (он же менеджер доков);
- `DockStationDefinition`, `DockStationController`, `OuterCommZone`, `PadStateSync`,
  `DockingPadTriggerBox`, `PadTriggerReference`, `DockPadVisualMarker` на каждом паде.

Скрипт **не запускает Play Mode** и не меняет сцены. Он создаёт префаб и ScriptableObject-ассеты.

## 2. Быстрый старт

1. Меню: `ProjectC → World → Farm Generator → Open Farm Generator…`
2. Задать:
   - **Seed** — детерминированность раскладки;
   - **Namespace ID** — уникальный id, только буквы/цифры/`_` (например `Primium_farm_gen_01`);
   - **Display Name** — читаемое имя фермы;
   - **Тема рынка** или «Случайная тема»;
   - **Домов** (3–10), **Склад/производство** (2–10), **Падов** (1–4), **Пропсов на площадку**.
3. `Preview (лог)` — только план, без создания ассетов.
4. `Сгенерировать префаб`.
5. Готовый префаб: `Assets/_Project/Prefabs/City/Farms/Generated/FARM_GEN_<Namespace>.prefab`.

Демо-ферма: меню `Generate Sample Farm (seed 1001)` →
`FARM_GEN_Primium_farm_gen_sample.prefab` + `MarketConfig_Primium_farm_gen_sample.asset`
+ `DockStation_Primium_farm_gen_sample.asset`.

## 3. Правила раскладки

Ферма — ряд площадок по `+X`:

```
Hub (круглая, yaw −45°)
  └─ мост 6/12 → Residential / Industrial (24×16) … → Annex (12×8)
```

- Hub развёрнут на `−45°`, поэтому его проходы смотрят ровно на `+X` (мост) и `+Z` (пад).
- Каждая прямоугольная площадка получает случайный `yaw` `0` или `180` — меняется сторона
  ветрозащитного забора и сторона стыковки.
- Количество прямоугольных площадок подбирается автоматически:
  1 пром-площадка на 1 склад/производство, 1 жилая площадка на 4 дома.
- Пристройка `12×8` всегда завершает ряд и служит техническим балконом с пропсами.
- Дома стоят рядами «лицом» в коридор `8 м`; перед каждой дверью резервируется `3 м` —
  двери не перекрываются.
- Пром-здание ставится одно на площадку, по центру фронта; его ворота открываются
  на лестничную площадку пада (разгрузка с корабля).

## 4. Стыковочные пады (T-FARMGEN03)

- Пад — инстанс `DockPad_Medium` на нижнем ярусе: `y = −3.5`, на оси площадки.
- Привязка — по забору пада: наружная грань `FNC_Rails` (локальный −Z, сторона носа корабля)
  ставится в `0.8` м за кромкой площадки; рут дальше на измеренное из префаба расстояние
  рут→рельсы (Medium: `8 + 0.8 + 47.14 ≈ 55.9` от центра 24×16). Формула работает для пада любого
  размера — расстояние не хардкодится. Направляющие парковки `PRK_Guides` при этом уходят под
  площадку на уровне рута — это следствие геометрии Medium-пада, так задумано.
- Лестница `PM_FRM_PT_STAIRS_35` остаётся чайлдом пада `(0,0,−6)` (как в ручной правке gen_01);
  к площадке при длине Medium она не дотягивается — известный разрыв, пешеходный переход через
  забор не спроектирован (отдельная задача). В ограждении площадки на оси пада режется проём.
- На каждом паде — компоненты внутри префаба `DockPad_Medium` (триггер-зона по классу,
  `DockingPadTriggerBox` с `padId` и всеми 4 классами, табло-цифра по порядковому номеру).
- Пады раздаются только по прямоугольным пром-платформам (`IndustrialYard`/`Industrial`):
  сначала наружные +Z кромки пром-пар по порядку плана, затем наружные −Z, последним — Annex.
  Круглая Hub падов не получает (только мосты; в будущем возможен паромный причал).

## 5. Маркет-ферма

У каждой фермы один рынок с уникальной темой. `MarketConfig` создаётся в
`Assets/_Project/Trade/Data/Markets/MarketConfig_<Namespace>.asset`.

Логика ассортимента (буквально «продаёт своё, покупает всё остальное»):

| Товары темы | Остальные товары |
|---|---|
| `allowBuy = true`, `allowSell = false` (продаёт только игроку) | `allowBuy = false`, `allowSell = true` (только скупает) |
| сток `80`, реген `0.08`, цена `0.9 × basePrice` | сток `20`, реген `0.03`, цена `0.8 × basePrice` |

Товары с `isContraband` и с `requiredFaction != None` в рынок не попадают.
`buyAnyItem` выключен: серверная логика проверяет `allowSell` каждого товара,
поэтому «всё, кроме своего» работает через явный список.

Темы:

| Тема | Товары |
|---|---|
| `Timber` | древесина, пиломатериалы, бумага, воск, чай, книги |
| `Food` | крупы, масло, мука, вино, провизия |
| `Metal` | железо, медь, сталь, бронза, крепёж |
| `Chemistry` | мезий, растворители, герметики, кислоты |
| `Antigrav` | антиграв-сырьё, слитки, пластины, чипы |
| `Textile` | войлок, ткань, брезент, одежда |
| `Technical` | магазины, инструмент, расходники |

## 6. Менеджеры

- **Менеджер маркета** — NPC из `Npc_peacfull_market_zone Variant.prefab` на хабе,
  `MarketZone` с `tradeRadius = 14`, `shipDockRadius = 240`, свой `MarketConfig`.
- **Ремонтный менеджер** — капсула на хабе у пада: `RepairManager` +
  `StationRootReference`, `ModuleShopDatabase`, триггерные коллайдеры.

## 7. Ассеты и что попадает в git

| Артефакт | Путь | В git |
|---|---|---|
| Скрипты генератора | `Assets/_Project/Editor/FarmGenerator/` | да |
| Префаб фермы | `Assets/_Project/Prefabs/City/Farms/Generated/` | **нет** (`*.prefab`) |
| FBX набора | `Assets/_Project/Art/Models/FarmParts/` | **нет** (`Assets/_Project/Art/*`) |
| `DockStationDefinition` | `Assets/_Project/Docking/Resources/Data/` | да |
| `MarketConfig` | `Assets/_Project/Trade/Data/Markets/` | да |

Префабы и FBX в проекте ведутся локально (Lore VCS), поэтому в git попадают скрипт,
документация и ScriptableObject-ассеты. `.meta` руками не правятся — Unity генерирует сам.

## 8. Проверка

После генерации автоматически выполняется аудит и пишется строка:

```
[FarmAudit] FARM_GEN_…: Итог: площадок 7, домов 6, пром 3, падов 2, опор 33, мостов 6, пропсов 56 | дверей=… | замечаний=0
```

Аудит проверяет:

- наличие вложенного визуала площадки; фиксированных опор в префабе быть не должно
  (T-FARMGEN03: адаптивные башни печёт `Farm Supports` в сцене, их наличие в префабе — замечание);
- что каждое здание не выходит за площадку;
- привязку пада к кромке площадки забором (`y = −3.5`, рут на `halfZ + 0.8 + рут→FNC_Rails`,
  yaw забором к площадке; пад на круглой Hub — замечание);
- наличие `BoxCollider trigger`, `DockingPadTriggerBox`, лестницы и её разворота;
- `RepairManager` + `StationRootReference`, `MarketZone` + `MarketConfig`;
- `DockStationController`, `NetworkObject`, `OuterCommZone` на корне;
- количество домов/пром-зданий/падов.

Отдельное меню: `ProjectC → World → Farm Generator → Audit Selected Prefab`
(выбрать префаб фермы в Project).

## 9. Постановка в сцену и Floating Origin

1. Перетащить префаб под `WorldRoot_0_0` (например, в `Primum_farms`) в
   `Assets/_Project/Scenes/World/WorldScene_0_0.unity`, выставить Y и имя инстанса.
2. На корне префаба уже есть `NetworkObject`, поэтому объект — **сетевой**:
   обязательна регистрация в FO-каталоге.
3. Собрать адаптивные опоры до террейна: выделить корень фермы →
   `Tools/ProjectC/World/Farm Supports/2. Dry run selected farm` (оценка просветов,
   ничего не создаёт) → `1. Build/Rebuild under selected farm`. У новых ферм (T-FARMGEN03)
   сегментов в префабе нет: forced-точки инструмент выводит из геометрии `Visual` холдеров
   (углы rect, 3 точки хаба, центр Annex); у старых ферм берёт живые `Support_*`-дети.
   Башни пекутся под группой-сиблингом `<Ферма>_AdaptiveSupports`.
   Подробно: `docs/dev/farm-support-truss.md`, `docs/dev/T-FARMGEN03_PADS_AND_SUPPORTS.md`.
4. Сохранить сцену, затем запустить `ProjectC → World → Floating Origin → Bake Pilot Catalog (Preview + Apply)`
   → «Ребейк (сделать всё автоматически)».
5. Проверить консоль: 0 errors; Host стартует.

Маркер `GlobalSceneSourceMarker` ставится только на корень с `NetworkObject`.
Не добавлять маркер на вложенные префабы — это даёт `invalid_or_duplicate_observation`.
Подробнее: `docs/world/floatingorigin/09S_NEW_CONTENT_PIPELINE.md`.

## 9.1. Свет фермы (T-FARMLIGHT01)

- В каждом префабе `FARM_GEN_*` генератор (и инструмент из меню) собирает контейнер
  `PRIMUM_FARMLIGHT` с nested-инстансами `PM_LIGHT_STREET_WALL` (площадки) и
  `PM_LIGHT_FACADE_WALL` (здания) — по одной лампе на прибор `M_PC_Lantern*`.
- Лампы выключены в префабе; в игре их включает `PrimumLightPool` на `WorldRoot_0_0/PRIMUM_LIGHTS`
  (контейнер `HimalayaEast_Generated` подключается автоматически), яркость по времени суток
  ведёт ALIC группой `PRIMUM_FARMLIGHT` в `BootstrapScene` (как `PRIMUM_OUTLIGHT`).
- Меню: `ProjectC → World → Farm Generator → Свет: …` (расставить во всех / группа ALIC / verify).
- Подробности: `docs/dev/T-FARMLIGHT01_GENERATED_FARMS.md`.

## 10. Ограничения и известные предупреждения

- Префаб фермы не содержит `NetworkPrefabsList`-регистрации: он рассчитан на
  scene-placed спавн через `ScenePlacedObjectSpawner`, как остальные док-станции.
- NPC рынка инстанцируется в **выключенной** ветке: у эталонного
  `Npc_peacfull_market_zone Variant.prefab` корень по умолчанию отмасштабирован
  ~`0.005`, и `CharacterController` ругается `Step Offset must be less or equal…`
  до того, как генератор выставит `scale = 1` (как во всех инстансах сцены).
  Выключенная ветка убирает эту ошибку из консоли.
- Один пром-корпус на площадку: `20×12` / `18×13` не помещаются по два в `24×16`.
  Нужно больше производства — генератор добавит площадки (до 16 в ряду).
- Длинная ферма (10 домов + 10 пром) вытягивается вдоль `+X` примерно на 400–500 м.
- Правки геометрии площадок/домов делать в Blender-исходнике
  `docs/dev/FarmParts/build_farm_parts.py` и пересобирать набор через
  `ProjectC → World → Farm Parts`.

## 11. Файлы

| Файл | Назначение |
|---|---|
| `Assets/_Project/Editor/FarmGenerator/FarmGenerator.cs` | план, сборка, аудит, меню |
| `Assets/_Project/Editor/FarmGenerator/GeneratedFarmLighting.cs` | лампы `PRIMUM_FARMLIGHT` в префабах, группа ALIC, verify (T-FARMLIGHT01) |
| `Assets/_Project/Editor/FarmGenerator/FarmGeneratorAssets.cs` | `DockStationDefinition` + `MarketConfig` |
| `Assets/_Project/Editor/FarmGenerator/FarmGeneratorWindow.cs` | окно настроек |
| `docs/dev/FarmParts/build_farm_parts.py` | Blender-генератор набора Farm_parts |
| `docs/dev/FarmParts/T-FARMPARTS01_FARM_PARTS.md` | паспорт набора подпрефабов |

