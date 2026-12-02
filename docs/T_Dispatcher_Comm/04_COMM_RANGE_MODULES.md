# Модули дальности бортовой радиосвязи (`T-COMM-02`)

> **Статус:** ✅ Реализовано
> **Тип модуля:** `ModuleType.Utility` (утилитарный слот `SlotType.Utility`)
> **Формула:** `CommRange = BaseRange × max(CommRangeMultiplier)`, тир 4 дополнительно даёт покрытие всей сцены

---

## 1. Зачем это нужно

Базовая дальность бортовой рации равна радиусу корабельной комм-связи
`NpcProximityZone.AwarenessRadius` (по умолчанию **400 м**). Этого достаточно для
ближнего эфира, но не для вызова диспетчера дальней станции или связи с бортом на
встречном курсе. Модуль-антенна ставится в корабль и расширяет дальность сразу для
всех контуров рации:

- **Канал I — диспетчер порта:** станция считается доступной, если она в радиусе
  антенны (даже вне `OuterCommZone`); кнопка «Запросить посадку» разблокируется.
- **Канал II — эфир пилотов:** в список попадают NPC-корабли на всей новой дистанции.
- **Радиодиалог с капитаном:** `QuestServer` принимает вызов через
  `ShipRadioScanner.IsPlayerWithinShipRadioRangeOfNpc` на той же дальности.
- **Полётный HUD (K5):** показывает дальность связи и станцию, удерживаемую по радио.

Антенна не меняет физические зоны порта (`OuterCommZone`), не трогает навигацию и
не влияет на сервер стыковки: `DockingServer` по-прежнему назначает пад по классу
корабля, а посадка выполняется штатным `LandingApproachController`.

---

## 2. Каталог модулей

Все четыре модуля взаимно несовместимы (`incompatibleModules`), поэтому на корабле
может стоять **только одна антенна**. Дальность ниже указана для базовых 400 м.

| ID | Название | Тир | Множитель | Дальность (база 400 м) | Энергия | Цена |
|---|---|---:|---:|---:|---:|---:|
| `MODULE_COMM_RANGE_T1` | Антенна связи Mk I | 1 | ×2.5 | 1 000 м | 2 | 600 |
| `MODULE_COMM_RANGE_T2` | Антенна связи Mk II | 2 | ×6 | 2 400 м | 4 | 1 800 |
| `MODULE_COMM_RANGE_T3` | Антенна связи Mk III | 3 | ×15 | 6 000 м | 8 | 5 000 |
| `MODULE_COMM_RANGE_T4` | Антенна связи «Горизонт» | 4 | ×1 + сцена | ≈ 120 000 м | 16 | 14 000 |

Ассеты лежат в `Assets/_Project/Data/Modules/` и зарегистрированы в
`ModuleShopDatabase.asset`, поэтому появляются в ремонтном менеджере
(`RepairManagerWindow`) без дополнительной настройки.

Тир 4 использует флаг `commRangeCoversScene`: дальность поднимается до
`ShipRadioScanner.FullSceneCommRange = SceneID.SCENE_SIZE × 1.5`
(79 999 × 1.5 ≈ 120 км), что перекрывает диагональ grid-сцены 80×80 км
(≈ 113 км) с запасом.

---

## 3. Формула и приоритет

```
BaseRange        = NpcProximityZone.AwarenessRadius (если > 1) иначе 400 м
ModuleMultiplier = max(1, все установленные commRangeMultiplier)
Range            = BaseRange × ModuleMultiplier
если есть commRangeCoversScene:
    Range = max(Range, SceneID.SCENE_SIZE × 1.5)
```

- Берётся **максимум**, а не произведение: антенны не стакаются, даже если
  правила каталога когда-нибудь ослабят.
- Между двумя кораблями действует `EffectiveRange = max(CommRange(A), CommRange(B))`:
  мощная антенна одного борта слышит слабый борт.
- NPC-корабли без `ShipModuleManager` продолжают работать на `AwarenessRadius`.

---

## 4. Точки интеграции

| Файл | Роль |
|---|---|
| `Assets/_Project/Scripts/Ship/ShipModule.cs` | Поля `commRangeMultiplier`, `commRangeCoversScene` |
| `Assets/_Project/Scripts/Ship/ShipModuleManager.cs` | `GetCommRangeMultiplier()`, `HasSceneWideCommRange()` |
| `Assets/_Project/Scripts/Docking/Client/ShipRadioScanner.cs` | `GetShipCommRange`, `FullSceneCommRange`, `FormatRange`, `TryResolveDispatcherStation` |
| `Assets/_Project/Scripts/Docking/UI/CommPanelWindow.cs` | Радиус в шапке, выбор станции, гейт кнопок посадки, статус «ДАЛЬНЯЯ СВЯЗЬ» |
| `Assets/_Project/Scripts/Ship/UI/ShipHudController.cs` | K5: дальность и станция по радио |
| `Assets/_Project/Quests/Network/QuestServer.cs` | Серверная проверка радиодиалога (использует `GetShipCommRange`) |
| `Assets/_Project/Editor/Ships/CommRangeModuleBuilder.cs` | Генератор ассетов и регистрация в `ModuleShopDatabase` |

### Сохранение и сеть

Модули уже входят в `ShipPositionSaveData.modules` (`T-ALT02`): после загрузки
сервер восстанавливает их через `ShipPositionServer.ApplySavedModules`, а установка
в доке синхронизируется клиентам `ShipModuleServer.OnModuleChangedClientRpc`.
Дальность на сервере и клиенте считается из одного и того же набора слотов.

---

## 5. Установка и настройка

1. Игрок ставит модуль в свободный `SlotType.Utility` через ремонтный менеджер
   (корабль должен быть в доке, нужен ключ владельца и свободная энергия).
2. Цена и потребление энергии заданы в ассетах модулей; правки — в инспекторе.
3. Чтобы пересоздать/обновить ассеты: меню
   `ProjectC/Ship/Radio/Generate Comm Range Modules` (идемпотентно).
4. Порог «всю сцену» — константа `ShipRadioScanner.FullSceneCommRange`;
   множители тиров — поля `commRangeMultiplier` в ассетах.

---

## 6. Ручная проверка (Play Mode выполняет пользователь)

1. В доке поставить `Антенна связи Mk III` в утилитарный слот; HUD K5 должен
   показать дальность `6 км` вместо `400 м`.
2. Отлететь от порта на 2–3 км: в шапке рации (`T`) радиус — `6 км`, Канал I
   показывает «ДАЛЬНЯЯ СВЯЗЬ» и позволяет запросить посадку; кнопка пада
   отрабатывает штатно.
3. На той же дистанции в Канале II появляются NPC-корабли, которых не было видно
   на базовых 400 м; «Связаться» открывает диалог капитана.
4. Поставить `Антенна связи «Горизонт»`: дальность ≈ `120 км`, в эфире видны все
   активные борта сцены; повторная установка второй антенны отклоняется
   (`incompatibleModules`).
5. Перезапустить мир: модуль и увеличенная дальность восстанавливаются из сейва.
