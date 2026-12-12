# T-CONSOLE01 — чистка консоли после плейтеста 2026-12-12

Разбор захвата `Unity Console Logs` (503 строки, экспорт 2026-12-12 13:15:19).
Настоящих Error — 4 записи (3 места); остальное — варнинги и инфо-шум.

## P0. RecipeKnowledge: OverflowException на 3187 recipe id

`RecipeKnowledgeDto` шлётся одним RPC (`CraftingServer.SendRecipeKnowledgeToClient`),
3187 строк не влезают в FastBufferWriter → исключение, клиент знания не получает,
retry-корутина умирает на том же месте.

Решение: постраничная передача.
- DTO: `chunkIndex` / `chunkCount` (chunkCount ≤ 0 у старых вызовов трактуется как
  одиночная посылка — обратная совместимость).
- Сервер: `RecipeKnowledgeChunkSize = 64`, общий хелпер `SendRecipeKnowledgeInChunks`
  для обоих путей (прямого и retry).
- Клиент: аккамулятор в `RecipeKnowledgeClientState`; chunkIndex==0 сбрасывает
  накопление, последняя страница публикует `KnownRecipeIds` и событие.
  Пустое знание = одна пустая страница (chunkCount=1).
- NGO RPC надёжны и упорядочены → порядок страниц гарантирован; повторный полный
  сенд (reconnect/unlock) начинается с index 0 и сбрасывает остаток.

## P1. NavMesh-агенты после ребейза (51 warning)

`NpcBrain.EnsureProxy` (строка 1082): реактивация `_proxyAgent` без проверки меша.
Прокси — корневой GO, ребейз его не двигает, палубный нейвмеш уезжает с кораблём.
У наземной толпы парковка уже сделана правильно (`PrimumCrowdNpc`).
Решение: перед `enabled=true` — `NavMesh.SamplePosition` + телепорт прокси на меш
(та же позиция, что считает `WarpProxyToNpc`); не нашёлся меш — не включать,
поставить retry-cooldown (механизм уже есть у пути создания).

## P2. SAVE-GUARD спам при ноклипе (~45 warning)

`PlayerPositionServer.cs:129`: варнинг на каждый тик сбора (5 с). В ноклипе
CharacterController выключен → `grounded` всегда false, штатный спуск неотличим
от падения. Решение: (а) варнинг раз на эпизод падения (HashSet, чистится на
валидном сэмпле); (б) активный `AdminMoveCheats.Noclip` у игрока = валидный
сэмпл (обновляем lastGood, как grounded). Кэш lastGood при ребейзе сдвигается
корректно (`ApplyRebaseTranslation`) — не трогаем.

## P2. PadStateSync: обрезка stationId (Error → Warning)

`DockStation_Primium_farm_mega_1` = 31 байт > 29 (`FixedString32Bytes`).
Решение: `stationId` снимка → `FixedString64Bytes` (лимит 61 байт, padId остаются 32),
обрезка логируется Warning вместо Error (только если когда-нибудь >61).

## P3. Прочий шум

- `AdminMoveCheats`: CharacterController не кэшировать в общий список коллайдеров
  (он переключается отдельно — двойной enable и ошибка валидации на teardown);
  перед enable в `SetNoclip(false)` клампить stepOffset под lossyScale.
- `ContractsTab`/`InventoryTab`: Instance==null на BuildUI — штатная lazy-подписка,
  Warning → Log.
- `QuestWorld`: идемпотентный re-init по контракту — Warning → Log.
- `SkillInputService`: замена Instance ghost→клон при спавне — ожидаемо, Log.
- `GlobalMotionPilotRuntime`: меню уже скрыл ProjectCMainMenu до проверки —
  если меню-объекты в BootstrapScene присутствуют (хоть и скрыты), handoff считать
  подтверждённым (Log вместо Warning).
- `DoorVisibilityBudget`: варнинг «нет рендереров двери» только если загружена
  какая-то `WorldScene_*` (в BootstrapScene дверей ещё нет физически).
- `MarketInteractor`: DIAG-дамп всех зон — под `ProjectLog.Verbose`
  (нажатия E вне зоны — не ошибка; зоны и игрок сравниваются в живых координатах).
- `PrimumCrowdDirector.logStats`: дефолт false (периодическая стата — отладка),
  сценовое значение перевыставить в WorldScene_0_0.
- Создать ассет `Resources/ShipDamage` (убрать warning про hardcoded-дефолты).
- `MarketClientState` в BootstrapScene — в корень (иначе NMC каждый старт
  создаёт root-замену и варнит).

## Проверка (ручная, пользователем)

1. Compile: Console → 0 errors.
2. Play: спавн хоста — нет OverflowException, в CharacterWindow знания рецептов
   заполнены (3187), в CraftingWindow гейты знаний согласованы с сервером.
3. F8/F9 и авто-ребейз на ноклипе: нет пачек «Failed to create agent»,
   SAVE-GUARD не спамит (один варнинг на эпизод максимум; в ноклипе — нет).
4. Выход из Play при включённом ноклипе: нет StepOffset-ошибки.
5. Станция DockStation_Primium_farm_mega_1: нет Error про обрезку.
