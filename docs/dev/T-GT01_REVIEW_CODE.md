# T-GT01 — аудит крафтового кода и рантайм-контрактов (сервер/клиент/сеть/знания/INT/админка)

Аудитор: субагент (только чтение). Дата: 2026-12-11. Play Mode не запускался, код не правился.
Область: `Assets/_Project/Scripts/Crafting/**`, RPC приёма снапшотов в
`Assets/_Project/Scripts/Player/NetworkPlayer.cs`, `Assets/_Project/Scripts/Admin/AdminRuntimeWindow.cs`
(+ точечно `AdminFacade.cs`, `AdminBootstrap.cs`, `CraftingWorld`-вызывающие в `Quests/` и `Knowledge/` —
иначе карта путей знаний неполна).

---

## 1. Знания: серверный гейт и все пути обхода

### Подтверждено OK

- **Главный гейт — в `StartCraftRpc`, серверный**: `CraftingServer.cs:300-305` —
  `!CraftingWorld.IsRecipeKnown(clientId, recipeId) && !_adminOpenAllRecipeClients.Contains(clientId)`
  → `MetaReqDenied`. Проверка идёт **до** INT (`:314`) и **до** любого списания предметов (`:325`).
- Рецепт null/неизвестный отсекается раньше: `CraftingServer.cs:297-298` + `CraftingWorld.cs:116-121`.
- Других точек старта крафта нет: `CraftingStation.ServerStartCraft` (`CraftingStation.cs:149`) вызывается
  только из `CraftingServer.cs:400`; `CompleteCraft` (`CraftingStation.cs:198`) — только из
  `CraftingWorld.OnTick` (`CraftingWorld.cs:175`). Прямой вызов `RequestStartCraft`
  (`CraftingClientState.cs:123-130`) с любым recipeId всё равно упирается в серверный гейт `:301`.
- Легитимные пути выдачи знаний все серверные и с персистом: `CraftingWorld.UnlockRecipeKnowledge`
  (`CraftingWorld.cs:220-230`, сразу `PersistRecipeKnowledge` `:236-248` → `QuestWorld.SavePlayer`),
  вызыватели: NPC-диалоги `QuestServer.cs:2101-2131` (в т.ч. `UnlockAllRecipes` по ключу `"all"`),
  `KnowledgeManager.cs:52`. Клиентская проекция — только DTO (`RecipeKnowledgeClientState.cs:47-57`),
  клиентский `IsKnownClientId` (`CraftingWindow.cs:2649-2656`) на серверный гейт не влияет.

### Проблемы

**P1 [HIGH] Админский байпас знания доступен любому игроку, включая release-сборку.**
`AdminSetAllRecipesKnownRpc` — `[Rpc(SendTo.Server, InvokePermission = Everyone)]` без какой-либо
проверки прав (`CraftingServer.cs:734-739`): любой клиент может сам положить свой `SenderClientId`
в `_adminOpenAllRecipeClients` (`:724-732`). Хуже: F12-панель автосоздаётся во всех сборках —
`AdminBootstrap.cs:13-14` (`RuntimeInitializeOnLoadMethod`, без `#if DEVELOPMENT_BUILD`) →
штатный тоггл `AdminRuntimeWindow.cs:1051-1056` → `AdminFacade.cs:595` (remote RPC). Т.е. моддинг
не нужен: любой игрок открывает F12 и включает «Открыть все рецепты». INT-гейт при этом сохраняется
(см. §2) — обходится только знание.
*Рекомендация:* серверная проверка прав в `AdminSetAllRecipesKnownRpc` (хост/оператор-allowlist
либо `#if DEVELOPMENT_BUILD || UNITY_EDITOR` на бутстрапе и RPC); как минимум — не спавнить
AdminRuntimeWindow в release.

**P2 [MEDIUM] F12-байпас «протекает» в сейв через авто-анлок после старта крафта.**
Заявленный контракт — сессионный флаг без записи в сейв (`AdminRuntimeWindow.cs:91-94`,
`CraftingServer.cs:720-723`). Но успешный `StartCraftRpc` безусловно вызывает
`CraftingWorld.UnlockRecipeKnowledge(clientId, recipeId)` (`CraftingServer.cs:420-422`), а тот
персистит немедленно (`CraftingWorld.cs:228` → `:242`). Итог: рецепт, скрафченный под F12,
остаётся известным **навсегда**, а выключение флага (`:730` — только `Remove` из HashSet)
его не закрывает. `CraftingWorld.LockGtRecipes` (`CraftingWorld.cs:278-287`) для этого существует,
но вызывателей не имеет.
*Рекомендация:* пропускать авто-анлок, если старт разрешён только по админ-флагу; либо при
выключении флага вызывать `LockGtRecipes` и честно документировать семантику. Попутно:
doc-комментарий `AdminFacade.cs:575-578` («unlock всех / lock только GT») не соответствует
текущей реализации (сессионный HashSet) — устарел.

**P3 [MEDIUM] `AddIngredientRpc` не знает про рецепт вообще — гейт не применим на входе в буфер.**
`CraftingServer.cs:207-278`: проверяются rate-limit, `quantity>0`, job/state, владелец, наличие
предмета в инвентаре (`:242-248`) — но ни знания, ни INT, ни привязки к рецепту. Следствия:
игрок может уложить в буфер (и списать у себя из рюкзака) компоненты **неизученного** рецепта и
захватить станцию как владелец (`:252-253` — первый положивший становится owner), заблокировав
станцию для других до ручной отмены. Предметы при этом не теряются (Cancel возвращает, `:453-472`),
старт крафта по-прежнему закрыт гейтом `:301` — т.е. это не эксплойт крафта, а grief/UX-дыра.
Отдельного RPC `LoadBuffer` в коде нет: «Загрузить всё» — это серия `AddIngredientRpc` с клиента
(`CraftingWindow.cs:3029-3067`), серверной пакетной загрузки нет.
*Рекомендация:* как минимум не делать положившего владельцем до первого успешного StartCraft,
либо проверять на AddIngredient, что itemId входит в хоть один известный+INT-доступный рецепт
станции (дороже; на усмотрение дизайна).

**P4 [LOW] Защита в глубину отсутствует в `ServerStartCraft`/`CompleteCraft`.**
`CraftingStation.cs:149-167` и `:198-206` — публичные, без `IsServer`-guard и без перепроверки
знания/INT внутри; безопасность держится только на единственном вызывающем. Сейчас вызывающих
других нет (grep по `Assets/_Project`), но контракт хрупкий. *Рекомендация:* `Debug.Assert(IsServer)`
или документировать «server-only, только CraftingServer» в XML-doc (частично есть на `:148,:169,:183`).

---

## 2. INT-гейт и F12-флаг

### Подтверждено OK

- **Серверный INT-гейт**: `CraftingServer.cs:307-321` — эффективный INT через
  `StatsServer.GetEffectiveStat`, тир — `PlayerStats.GetTier(StatsWorld.GetOrCreateStats(...))`
  (`PlayerStats.cs:121` — бакетный tier), отказ `MetaReqDenied` с текстом «Требуется Интеллект Тир N+».
  Проверка стоит **после** знания и **до** списания предметов — отказы по INT ничего не списывают.
- **F12 обходит только знание — факт подтверждён**: админ-флаг OR-ится только в знание
  (`CraftingServer.cs:301`); INT-блок `:314-321` безусловен. Клиент симметричен:
  `IsKnownClientId` (`CraftingWindow.cs:2653`) открывает только знание, INT-проверки в
  `OnStartClicked` (`CraftingWindow.cs:3539-3544`) и `RefreshIdleFooterStatus` (`:2805-2810`) от флага не зависят.
- **Флаг сессионный**: клиент — статик `bool` (`AdminRuntimeWindow.cs:95-101`, только setter+лог);
  сервер — `HashSet<ulong>` в памяти (`CraftingServer.cs:724-732`). Записи в сейв у самого флага нет
  (оговорка — P2 выше).
- Клиентский INT для UI берётся из реплицированного снапшота статов
  (`CraftingWindow.cs:809-820`), серверный — из `StatsWorld` бакета; при живом снапшоте совпадают,
  при отсутствии `CurrentStats` клиент показывает T0 (только текст, сервер решает).

### Замечания

- **P5 [LOW]** тир при `StatsWorld == null` считается фолбэком от effective INT
  (`CraftingServer.cs:311-313`: `(effInt-10)/5`), а в норме — из бакета. Если когда-нибудь
  effective будет включать шмотки, фолбэк начнёт пропускать иначе, чем основной путь. Сейчас
  `StatsWorld` на сервере всегда есть — риск теоретический, но фолбэк лучше выкинуть/залогировать.
- `_adminOpenAllRecipeClients` и `_lastPushedSnapshots` не чистятся ни при дисконнекте, ни в
  `OnNetworkDespawn` (`CraftingServer.cs:95-106` чистятся только `_opTimestamps`/`_subscribers`).
  В долгой сессии — медленная утечка по записям на clientId. См. также P8.

---

## 3. Alternatives (OR-слоты)

### Подтверждено OK

- Модель: `RecipeIngredient.alternatives` (`RecipeData.cs:78-81`), null = старое поведение;
  регистрация id альтернатив тем же реестром (`RecipeData.cs:207-215`, `CraftingStation.cs:72-75`).
- Сервер: `AcceptedItemsOf` = primary ∪ alternatives без дублей/null (`CraftingServer.cs:798-806`).
  Резервация по слотам с общим `remaining` (`:876-891`) — один предмет не засчитывается в два слота
  дважды; избыток на столе и «лишние» предметы ловятся именами (`:864-874`, `:892-899`).
  Добир из рюкзака — по любому варианту слота, primary-first (`:917-943`), план строится
  **до** списания: при нехватке возвращается точный список «имя (или: …) (have/qty)» (`:925-930`,
  `:945-949`) и **ничего не списывается**.
- Если выбранного варианта нет в рюкзаке — корректно по всем трём путям:
  кнопки +1/▸ дизейблятся при нуле принятых (`CraftingWindow.cs:2984,2993`), а при рассинхроне
  серверный `RemoveItems` откажет `NotEnoughResources` (`CraftingServer.cs:242-248`) без списания;
  «Загрузить всё» просто пропускает отсутствующий вариант (`CraftingWindow.cs:3046-3055`).
- `ValidateBufferMatchesRecipe` (`CraftingServer.cs:998-1083`) — вторая серверная сверка по тем же
  ИЛИ-слотам с резервированием; обойти её буфером «не по рецепту» нельзя.

### Проблемы

- **P6 [LOW] Клиентский «лучший вариант» ≠ серверный порядок добора — расходуется не тот предмет,
  что ждёт UI.** `PickBestBagVariant` (`CraftingWindow.cs:2672-2683`) — максимум в рюкзаке
  (primary выигрывает только равенство); серверный добор — строго primary-first
  (`CraftingServer.cs:934-941`); клиентский «Загрузить всё» — тоже primary-first (`:3044-3046`).
  Крафт от этого не ломается (сервер резервирует сначала буфер, `:876-891`), но игрок, нажавший
  «+1» альтернативы, может увидеть, что сервер при старте предпочёл списать primary. Планировщик
  цепочки вводит третью стратегию — `ChooseSlotVariant` (`CraftingWindow.cs:1677-1691`, ручной выбор
  > максимум по пулу) — это только отображение плана, на исполнение не влияет.
  *Рекомендация:* унифицировать правило (primary-first везде или best-count везде) и продублировать
  в одном месте — сейчас три копии логики (см. §7).
- **P7 [LOW] Клиентский подсчёт «можно крафтить» не резервирует между слотами.**
  `GetAcceptedBagCount/GetAcceptedBufferCount` (`CraftingWindow.cs:2658-2670`) и
  `CanCraftFromBagOrBuffer` (`:2685-2696`) суммируют по каждому слоту независимо: если два слота
  делят альтернативу, UI покажет «хватает» при суммарном дефиците. Сервер отклонит корректно —
  ложноположителен только UI. *Рекомендация:* клиентский проход с remaining-резервом по образцу сервера.
- **P8 [LOW] Неатомарность исполнения добора**: план строится атомарно (`:917-943`), но исполнение
  (`:954-963`) при сбое `RemoveItems` на второй позиции возвращает `false`, уже списав первую.
  Предметы остаются в буфере (не теряются, Cancel вернёт), но отказ выглядит как «ничего не списалось».
  Сбой маловероятен (план сверен с `CountOf`), но контракт честнее сделать через откат или
  двухфазность. Сюда же: проверки `AllowedRecipes` (`:345-357`) и `CanStartCraft`/MetaReq (`:360-364`)
  стоят **после** добора (`:325`) — отказ по станции/инструменту оставляет предметы на столе
  (восстановимо Cancel, но неожиданно). *Рекомендация:* поднять проверки станции до `TryEnsure...`.

---

## 4. Жидкости-бутыли

**В рантайм-коде объёмов в мл нет вообще — ни ceil на входе, ни round на выходе, ни минимума 1.**
Проверено по Crafting/**: все количества — `int` (`RecipeData.cs:76` ингредиенты, `:92` выходы;
`BufferedIngredientDto.cs:8,24`; `AddIngredientRpc` — int, `CraftingServer.cs:208`).
Единственный `CeilToInt` во всём Crafting — батчи цепочки в UI (`CraftingWindow.cs:1729`, не жидкости);
`RoundToInt` — прогресс/качество. `ItemData` полей объёма/жидкости не имеет
(`ItemType.cs:36-48` — только maxStack/weight/цена). Дизайн «бутыли 1000 мл» живёт на этапе
генерации ассетов: `GT01PilotContentBuilder.cs:63` прямо документирует «жидкости-бутыли 1000 мл…
Тара не используется», `CraftingStationConfig.cs:42` — комментарий станции. Рантайм дробную
 typed-жидкость выразить не может и округления не перепроверяет — если генератор ошибётся,
сервер примет как есть.

**Возврата пустой тары нет нигде.** Grep по `Crafting/**` и всему `Assets/_Project`:
`EmptyBottle/пустая бутылка/empty_bottle` — 0 совпадений; упоминания «тара» — только строка
билдера выше. Единственные возвраты предметов в крафте: Cancel возвращает сами
Buffer+Committed (`CraftingServer.cs:453-472`) и навык «Бережливый мастер» возвращает +1
ингредиент-копию (`:769-790`) — это не тара. Легаси-кода возврата контейнов не найдено — ок.

Расхождение минимума: клиентский планировщик цепочки клампит выходы в `Max(1, quantity)`
(`CraftingWindow.cs:1727,1754`), сервер выдаёт ровно `output.quantity` раз (`CraftingServer.cs:533`) —
при `quantity=0` в данных сервер молча сбросит крафт без выдачи (finally `:602-606`), а UI-плано
пообещает 1. Ингредиенты с `quantity<=0` сервер пропускает (`:847`). **[LOW]** — данные билдятся
генератором, но серверу стоит валидировать `quantity>=1` при регистрации рецепта.

---

## 5. Снапшоты: троттлинг и прогресс

### Подтверждено OK

- Серверный троттлинг по сигнатуре: `CraftingServer.cs:40-52` (state/owner/recipe/progress%-целое/
  результат/буфер/committed) + пропуск неизменных в тике `:128-135` (коммит e8dab063).
- Клиентский guard: `CraftingWindow.cs:3170-3182,3219-3226` — та же сигнатура, неизменный снапшот
  уходит в `UpdateProgressOnly` без ребилдов списка/ингредиентов/буфера.
- Прогресс серверный 0..1: `CraftingServer.cs:1100-1110` (`Clamp01((serverTime-Start)/Duration)`,
  Completed=1), клиент использует как есть (`CraftingClientState.cs:252`, `CraftingWindow.cs:3191`).
  Тик 1 Гц (`CraftingTimeService.cs:71-84`) — завершение может опаздывать до ~1 с, это гранулярность дизайна.

### Оставшиеся причины спама/ребилдов

- **P9 [MEDIUM] Guard окна не заканчивается на «неизменный» — процент прогресса в сигнатуре
  гарантирует полный ребилд каждую смену процента.** Сигнатура обеих сторон включает
  `RoundToInt(progress*100)` (`CraftingServer.cs:44`, `CraftingWindow.cs:3174`); при смене процента
  `HandleSnapshotUpdated` идёт полным путём: `BuildBufferPanel + BuildIngredientsPanel + BuildRecipeList`
  (`CraftingWindow.cs:3227-3235`) — во время InProgress это ребилд раз в тик (до 100 раз за крафт),
  при том что ингредиенты на экране вообще скрыты (`:3240-3244`). Плюс `CraftingClientState` не имеет
  собственного guard: каждое событие снапшота дёргает `OnCraftingProgress` (`:249-254`) →
  `CraftingWindow.HandleProgress` (`:3261-3276`) и `CraftingProgressController.HandleProgress`
  (`CraftingProgressController.cs:111-135`, StopCoroutine+SetContent+Show на каждый чих) — без сигнатурной
  проверки. Серверный троттлинг это ограничивает процентом-в-секунду-тиком, но не убирает.
  *Рекомендация:* прогресс вынести из «ребилд-сигнатуры» в отдельный progress-only путь на клиенте;
  в `CraftingClientState`/`ProgressController` — дедуп по целому проценту.
- **Прямые отправки обходят серверный троттлинг и не обновляют `_lastPushedSnapshots`** —
  Subscribe (`:176`), AddIngredient (`:276`), StartCraft (`:418`), Cancel (`:485`), Collect (`:639`)
  шлют безусловно; следующий тик пришлёт тот же снапшот ещё раз (сигнатура в словаре не обновлена).
  Один дубль на операцию — **[LOW]**, но в паре с P10 это важно.
- Спам логов: `_debugMode=true` по умолчанию (`CraftingServer.cs:28`) → `SendSnapshotToClient`
  логирует каждый пуш (`:664`); `NetworkPlayer.cs:3007` логирует каждый снапшот при
  `Debug.isDebugBuild`. При 1%-гранулярности во время крафта это ≤100 строк/крафт — терпимо,
  но именно тот шум, от которого уходили. **[LOW]**
- Сигнатуры (обе) не включают `craftedRarityColorHex`: смена только цвета (без summary) не
  триггерит обновление — на практике summary меняется вместе с цветом при Collect (`:607-611`). **[INFO]**

---

## 6. Сеть

### Подтверждено OK

- `CraftingSnapshotDto.NetworkSerialize` (`Dto/CraftingSnapshotDto.cs:22-55`): порядок полей
  writer/reader симметричен — stationNetId, jobState, ownerClientId, activeRecipeId (null↔""),
  startTime, duration, progress, buffer (len+элементы), committed (len+элементы), resultItemName,
  craftedItemSummary, craftedRarityColorHex. `buffer/committed` null → len 0, ридер аллоцирует
  пустые массивы — клиент null не получит (локальный default в `CraftingClientState.cs:70` — null, но обёрнут guard'ами, см. §8).
- `BufferedIngredientDto/CommittedIngredientDto` (`Dto/BufferedIngredientDto.cs:12-32`) и
  `CraftingResultDto` (`Dto/CraftingResultDto.cs:13-27`) — симметричны.
- Приёмники все на новом API: `[Rpc(SendTo.Owner)]` — `NetworkPlayer.cs:2995` (result),
  `:3004` (snapshot), `:3122` (knowledge). В `Crafting/**` только `[Rpc(SendTo.Server, Everyone)]`
  ×7 (`CraftingServer.cs:145,181,207,281,428,490,734`). Греп `[ServerRpc]|[ClientRpc]` по
  `Crafting/**` и по `NetworkPlayer.cs` — **0 совпадений**, устаревших атрибутов в крафте нет.
- Второго `NetworkManager` в Crafting нет (grep `new NetworkManager|AddComponent<NetworkManager>` — 0);
  `CraftingServer` использует унаследованный (`:114,377,687`), `CraftingWorld` — `NetworkManager.Singleton`
  (`CraftingWorld.cs:238`). `CraftingTimeService` создаёт обычный GameObject (`CraftingServer.cs:86-88`) — не сеть.
- Rate-limit 30/мин (`CraftingServer.cs:25,150,211,285,1129-1146`) на основных RPC есть.
  Owner-guards: Add `:220-224`, Start `:289-293`, Cancel `:442-446`, Collect `:503-508`.

### Проблемы

- **P10 [HIGH] Дистанция проверяется только при подписке.** Единственный вызов `CheckDistance` —
  `CraftingServer.cs:164` (Subscribe). Мутации — `AddIngredientRpc` (`:208`), `StartCraftRpc`
  (`:282`), `CancelCraftRpc` (`:429`), `CollectRpc` (`:491`) — дистанцию **не проверяют**.
  Любой клиент прямым RPC может с другого конца карты (owner-гаранты спасают чужие станции,
  но пустая станция — своя): положить → стартовать → забрать, минуя поездку к станции и UI-триггер.
  Вместе с P1 это полный удалённый доступ к крафту. *Рекомендация:* `CheckDistance` в начале
  всех четырёх мутаций (станция уже получается через `GetStationRaw`, в Add/Start добавить).
- **P11 [LOW] Тихие отказы Cancel/Collect при rate-limit** — `return` без `SendResultToClient`
  (`CraftingServer.cs:432,494`); клиент не получает ни результата, ни отказа (в Unsubscribe
  rate-limit вообще нет, `:182`). UI в этот момент не висит критично (нет ожидания снапшота),
  но кнопка выглядит «нажатой в пустоту». *Рекомендация:* Denied RateLimited как в остальных RPC.
- **P12 [LOW] Снапшот станции виден любому подписчику в радиусе, без owner-фильтра.**
  `BuildSnapshot` (`:1095-1127`) не знает, кто спрашивает; подписка любому в радиусе
  (`:164-176`) отдаёт буфер/committed/owner чужого крафта. Станция — общий объект, риск чисто
  информационный. *Рекомендация:* если буфер считается приватным — фильтровать/маскировать для не-владельцев.
- `InvokePermission = Everyone` на всех RPC крафта — норма для NGO с `SenderClientId`-проверками;
  единственное опасное место — админский RPC (P1).

---

## 7. Технический долг

**TODO/FIXME/HACK: 0 совпадений во всём `Crafting/**`** (case-insensitive grep по todo/fixme/hack — пусто).
Это зафиксированный факт, а не «не искали».

### Мёртвый код (проверено grep'ом вызывателей по `Assets/_Project`)

| Что | Где | Статус |
|---|---|---|
| `CraftingWorld.LockGtRecipes` | `CraftingWorld.cs:278` | вызывателей нет (в отличие от живых `UnlockAllRecipes/ClearAll…` из `QuestServer.cs:2110,2135`) |
| `RecipeData.ResolveItemIds` + кэши `IngredientItemIds/OutputItemIds/IngredientAlternativeItemIds` | `RecipeData.cs:154-158,180-183,190-233` | `RegisterRecipe` его не зовёт (`CraftingWorld.cs:88-114`), сервер резолвит id на лету; кэши всегда null |
| `CraftingJob.Progress01` | `Dto/CraftingJob.cs:43-50` | вызывателей нет, прогресс считается инлайн в `BuildSnapshot` |
| `CraftingStationDto` целиком | `Dto/CraftingStationDto.cs:11-33` | использований нет |
| `CraftingWorld.GetAllRecipes` | `CraftingWorld.cs:123` | вызывателей нет (UI ходит в `RecipeClientRegistry`) |
| `CraftingServer.RemoveSubscriberForStation` | `CraftingServer.cs:194-204` | вызывателей нет |
| `CraftingClientState.RequestUnsubscribe` / `GetRecipeDisplayName` | `CraftingClientState.cs:110-115,167-171` | вызывателей нет (окно сознательно не отписывается — `CraftingWindow.cs:587-589`) |
| `CraftingTimeService.OnServerStopped`, `SecondsUntilNextTick`, `TotalTicksFired` (только запись), сеттер `CraftingTimeMultiplier` | `CraftingTimeService.cs:32,33,56-69` | внешних читателей нет |
| `RecipeClientRegistry.TryResolveLegacyId` | `RecipeClientRegistry.cs:70-81` | вызывателей нет |
| `RecipeKnowledgeClientState.ClearState` | `RecipeKnowledgeClientState.cs:59-62` | вызывателей нет |
| `CraftingStation.OnInteracted` — заглушка-лог | `CraftingStation.cs:211-217` | реальный путь — `NetworkPlayer.cs:2414-2444` |
| Мёртвая переменная `csNotCompleted` | `CraftingServer.cs:629` | пустая ветка else |
| Skill-гейт: `RequiredSkillLevel/_requiredSkill` | `RecipeData.cs:147-152,169-170` | объявлены, **нигде не проверяются** (ни сервер, ни UI) — данные с ненулевым skill молча крафтятся; комментарии помечают Phase 2, но поле в сериализованных ассетах — ловушка |

### Дублирование клиент↔сервер (риск дрейфа семантики)

- `AcceptedItemsOf`: сервер `CraftingServer.cs:798-806` ≡ клиент `CraftingWindow.cs:2630-2638`.
- `AltHintOf`: сервер `:808-815` ≡ клиент `:2640-2647` (различается только префиксом разделителя).
- `SnapshotSignature`: сервер `:40-52` ≡ клиент `CraftingWindow.cs:3170-3182` (байт-в-байт логика).
- Подсчёт предметов: сервер резервирует по слотам (`:876-899`), клиент суммирует независимо (P7).
- Возврат ресурсов при Cancel: два идентичных цикла Buffer/Committed (`CraftingServer.cs:453-462,464-472`).
*Рекомендация:* вынести AcceptedItemsOf/AltHintOf/Signature в общий статик (например, в
`Crafting/Dto` или `Core`), оставив адаптеры на сторонах.

---

## 8. Потенциальные NRE / гонки

- **P13 [MEDIUM] Потеря снапшота при позднем спавне NetworkPlayer.**
  `SendSnapshotToClient` при `netPlayer==null` запускает retry 1+10 кадров (~0.16 c,
  `CraftingServer.cs:653-683`), после чего `LogError` и **give up**. Тик при этом уже записал
  сигнатуру в `_lastPushedSnapshots` (`:133`) **до** отправки — неизменный впоследствии снапшот
  больше никогда не уйдёт (прямые отправки словарём не пользуются, но тик — единственный
  периодический источник). Сценарий: подписка до спавна PlayerObject дольше чем на 10 кадров
  на статичной (Buffered/Empty) станции → окно показывает пустой дефолт до следующего изменения
  состояния. Тот же паттерн у знаний: 15 кадров (`:741-759`) без периодического репуша — клиент
  до следующего unlock-события видит пустой `KnownRecipeIds` (гейт на сервере не страдает, UI — страдает).
  *Рекомендация:* записывать сигнатуру только после успешной доставки (или сбрасывать при провале
  retry), retry — экспоненциальный/длинный, не 10 кадров.
- **P14 [MEDIUM] Отключённые клиенты не чистятся никогда.** Нет обработчика disconnect:
  `_subscribers`, `_opTimestamps`, `_lastPushedSnapshots`, `_adminOpenAllRecipeClients` не чистятся
  при выходе игрока (и частично при despawn сервера, `:95-106`). На каждую смену процента мёртвой
  подписки тик строит снапшот, зовёт `SendSnapshotToClient` → null → новая retry-корутина →
  `LogError` раз в секунду на крафт. Плюс окно сознательно не отписывается при закрытии
  (`CraftingWindow.cs:587-589`), а `SwitchStation` не отписывает старую (`:601`) — подписки
  копятся по числу посещённых станций на живого игрока тоже.
  *Рекомендация:* `NetworkManager.OnClientDisconnectedCallback` → чистка всех словарей по clientId;
  при диспауне станции — уже есть `RemoveSubscriberForStation`, но она никем не зовётся (подключить
  в `CraftingStation.OnNetworkDespawn`, `CraftingStation.cs:103-111`).
- **Станция не найдена при Subscribe — подписка теряется молча.** `CraftingServer.cs:152-161`:
  шлёт пустой Empty-снапшот, но в `_subscribers` не добавляет — клиент «подписан», обновлений
  не будет до повторного F. Сама регистрация станции имеет гонку старта:
  `CraftingStation.cs:86-99` при `CraftingServer.Instance==null` предупреждает 1 раз и
  **не регистрируется никогда**; восстановление — скан в `CraftingServer.OnNetworkSpawn`
  (`:71-80`), срабатывает только если станция уже `IsSpawned` к этому моменту. **[LOW-MEDIUM]**
  *Рекомендация:* ретрай регистрации станции (как минимум повторный скан по таймеру/следующему тику).
- **Пустой рецепт в снапшоте — NRE нет, но есть латентная мина.**
  `GetRecipe(null)` после десериализации: ридер превращает "" в null (`CraftingSnapshotDto.cs:29`).
  Живые пути защищены: `CraftingWindow.ResolveRecipe` гвардит `IsNullOrEmpty` (`:2570`),
  `RecipeClientRegistry.GetRecipe` тоже (`:45`), `GetBufferCount` гвардит null-buffer (`:2619`),
  `BuildBufferPanel` — (`:3087`). **Но** `CraftingClientState.GetRecipe` (`CraftingClientState.cs:159-164`)
  гварда не имеет: `Dictionary.TryGetValue(null)` бросает `ArgumentNullException`. Сейчас единственный
  вызыватель — `ResolveRecipe:2575` (уже за гвардом), достижимости нет; API при этом публичный.
  **[LOW]** *Рекомендация:* добавить `IsNullOrEmpty` в `CraftingClientState.GetRecipe` (1 строка).
- **Мёртвая ветка отмены на клиенте.** `CraftingClientState.cs:241` перезаписывает `_snapshots[station]`
  новым снапшотом, а проверка «был InProgress → Cancel» (`:265`) читает тот же словарь — prev всегда
  равен текущему, `OnCraftingCancelled` **никогда не стреляет**. Тост прячется через фолбэк
  `CraftingProgressController.cs:217-226`, поэтому визуально чинится; событие мертво.
  **[LOW]** *Рекомендация:* читать prev до перезаписи.
- **Старый summary переживает крафт.** `CraftingJob.Reset` (`Dto/CraftingJob.cs:31-41`) не чистит
  `LastCraftedItemSummary/ColorHex` (намеренно — Collect ставит их после Reset,
  `CraftingServer.cs:602-611`), но поэтому в следующих снапшотах висит прошлый результат:
  баннер может показаться на чужом/следующем крафте (`CraftingWindow.cs:3250-3254`), а Collect
  не-Completed отвечает `Ok` со старым summary (`CraftingServer.cs:633-638`).
  **[LOW]** *Рекомендация:* чистить Last* при старте нового крафта (`ServerStartCraft`), не в Reset.
- **Таймер-ватчер клиента может ложно срабатывать.** `RequestSubscribe` стартует
  `ServerTimeoutWatcher` без остановки предыдущего (`CraftingClientState.cs:106`), поле
  `_serverTimeoutCoroutine` перезаписывается — старые корутины не остановить через `StopTimeoutWatcher`
  (останавливает только последнюю), при повторных F-подписках возможен ложный
  `OnCraftingInterrupted` через 5 c. **[LOW]**
- `RetrySendSnapshotNextFrame` запущен на `CraftingServer`-поведении: при despawn сервера корутина
  умирает молча — приемлемо, соединения всё равно нет.

---

## 9. Итог

### Подтверждённые OK-контракты

1. Серверный гейт знания в `StartCraftRpc` — единственная точка старта, обходов через публичные
   серверы-API не найдено; AddIngredient без гейта крафт не запускает (§1).
2. Серверный INT-гейт безусловен, F12 его не обходит — ни на сервере, ни на клиенте (§2).
3. OR-слоты: серверная резервация с остатками, атомарный план добора, именованные ошибки
   нехватки, списание отсутствующего варианта невозможно (§3).
4. Жидкости — целочисленные бутыли на уровне ассетов; «тара не используется» — кода возврата
   тары в проекте нет (§4).
5. Троттлинг снапшотов по сигнатуре (сервер+клиент, e8dab063) и серверный прогресс 0..1 — работают (§5).
6. Сеть: сериализация DTO симметрична, только новый `[Rpc(...)]`, второго NetworkManager нет (§6).
7. TODO/FIXME/HACK в `Crafting/**` — ноль (§7).

### Проблемы по severity

| Sev | # | Суть | Ключевые места |
|---|---|---|---|
| HIGH | P1 | F12 + RPC `Everyone` без проверки прав: любой игрок в release обходит гейт знаний | `CraftingServer.cs:734-739`, `AdminBootstrap.cs:13-14`, `AdminRuntimeWindow.cs:1051-1056` |
| HIGH | P10 | Нет проверки дистанции на Add/Start/Cancel/Collect — удалённый крафт на пустых станциях | единственный вызов `CraftingServer.cs:164` |
| MEDIUM | P2 | F12-крафт перманентно пишет знание в сейв (авто-анлок), выключение не откатывает | `CraftingServer.cs:420-422`, `CraftingWorld.cs:228` |
| MEDIUM | P9 | Ребилд окна на каждую смену процента прогресса; progress-события без дедупа на клиенте | `CraftingWindow.cs:3227-3235`, `CraftingClientState.cs:249-254` |
| MEDIUM | P13 | Потеря статичных снапшотов при позднем спавне PlayerObject (сигнатура записана до доставки, retry 10 кадров) | `CraftingServer.cs:128-135,653-683` |
| MEDIUM | P14 | Нет чистки подписок/флагов при дисконнекте → вечные retry-корутины и Error-спам по мёртвым клиентам | `CraftingServer.cs:95-106`, отсутствие disconnect-обработчика |
| LOW-MED | P3, P8 | AddIngredient без контекста рецепта захватывает станцию; проверки станции после добора предметов; неатомарное исполнение добора | `CraftingServer.cs:207-278,325,345-364,954-963` |
| LOW | P5–P7, P11–P12, §4, §7–§8 | Фолбэк INT-типа; клиентский best-variant ≠ серверный primary-first; клиентский подсчёт без резерва между слотами; тихие rate-limit отказы; утечка буфера подписчикам; мёртвый cancel-event; протухший summary; null-мина в `GetRecipe`; стек врачеров; кластер мёртвого кода; unenforced skill-гейт; дубли Accepted/Signalature ×3 | см. разделы выше |

### Рекомендуемый порядок фиксов (без правок в этом аудите)

1. **P1+P10 одним заходом** — закрыть периметр: права на админ-RPC (или DEVELOPMENT_BUILD-only
   админка) + `CheckDistance` во все мутации. Это два сетевых контракта, ломающих гейты.
2. **P2** — не авто-анлочить рецепты, стартовавшие по админ-байпасу (или `LockGtRecipes` при выключении).
3. **P13+P14** — доставка/чистка: сигнатура после доставки, disconnect-очистка словарей,
   подключение `RemoveSubscriberForStation` при despawn станции.
4. **P9** — прогресс из ребилд-сигнатуры окна (progress-only путь уже есть — расширить его на смену процента).
5. Остальное (P3/P5–P8/P11/P12, мёртвый код §7, дубли §7) — одним техдолговым проходом:
   общие `AcceptedItemsOf/SnapshotSignature`, проверки станции до добора, чистка Last* при старте.

*Аудит выполнен чтением кода; Play Mode и тесты не запускались (по заданию). Все file:line —
состояние рабочей копии на 2026-12-11.*
