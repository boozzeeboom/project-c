# 04 — План: плотная интеграция Market/Contracts × Cloud Navigator (T-MCN01)

Статус: РЕАЛИЗОВАНО по фазам P0–P7 (см. README.md, коммиты 0707ee0da…bcc5beac9 + P7).
Компиляция редактора чистая; runtime-проверка — NOT RUN (Play Mode за пользователем, чек-лист в README).
Отклонение от таблицы фаз: минимальная CnMarketPanel+регистрация секции сделаны в P2 (иначе диплинк «В навигаторе» не компилировался бы), полное наполнение — P4, как запланировано по содержанию.

## Принятые решения

**D1. Один экран — честно разделённые контуры.** По эталону T-CN01 экраны не сливают: зона-рынок остаётся окном-действием, CN получает секцию «Рынок» = контекст («где это, что почём, что у меня, что нужно контрактам») + диплинки. NPC-торговец остаётся в диалоге; CN показывает его удержанным снимком (`QuestClientState.CurrentMerchantShop`) как «последний торговец» с кнопкой «Говорить». Standing пишется только там, где он есть (NPC-контур); зона-рынку фракция/скидка **не выдумываются** (в данных её нет — 01 §7).

**D2. Маркет — в стеке UIManager, взаимоисключение трёх окон.** `MarketWindowHost` регистрируется `OpenPanel("MarketWindow", 65, onClose=Hide)` при показе (CN=60, Dialog=70, EscMenu=100). Три слоя как у диалога: хоткей `[` и `CloudyNavigatorHost.Show()` не открывают CN при открытом маркете; `Host.Update()` прячется, если маркет показался поверх; показ маркета закрывает CN из стека. Собственный Esc-поллинг хоста остаётся лишь фолбэком, если регистрация не прошла. Курсор при закрытии не лочится, если открыты CN/Dialog/CommPanel. Хардкод-ветка маркета в `UIManager.IsAnyExternalWindowOpen` остаётся (как у диалога после P1 — безвредна).

**D3. Диплинки примитивами в обе стороны.**
- CN→маркет: `CnActions.OpenMarket(tab, focusItemId, focusContractId)` и `OpenMarketAtContract(contractId, fromLocationId, fromName)` — честный `Fail` вне зоны (для контракта — вне рынка отправления, с именем рынка), `ClosePanel(CN)` первым, затем `MarketWindow.OpenAt(...)`.
- Маркет→CN: кнопка «В навигаторе» в шапке (UXML) → `Hide()` → `host.Show()` → `OpenMarketSection(focusItemName)` (фокус = выбранный товар или имя локации). Если выбрана вкладка контрактов и строка — CN открывается сразу на Журнале с `c:{contractId}` (`OpenQuestsSection` зеркалит `OpenCraftSection`).
- Журнал→маркет: бирка «ОТКРЫТЬ В РЫНКЕ» на карточке контракта + `extra`-действие линии на главном экране — тем же `OpenMarketAtContract`.
- Карта: `CnActions.MarkMarket(locationId)` — метка зоны из реестра + `FocusWorld` (образец `MarkCraftingStation`); работает и вне зоны (метка ведёт к рынку).

**D4. Фокус в окне — с отложенным применением.** Публичный `MarketWindowHost.OpenAt(string tab, string focusItemId, string focusContractId)`: `Show()` + `SwitchTab(tab)` + `FocusItem/FocusContract` у контроллеров. Контроллеры хранят pending-id и применяют его на следующем снапшоте (подписка может ещё не вернуться) — один раз, затем pending сбрасывается. Не найден id — строка состояния честно говорит «не найдено в этом рынке».

**D5. Свежесть данных CN без новых RPC.** `CnDataFeed.ReadMarket()` — проекция `MarketClientState.CurrentSnapshot` (товары, склад, тик) + удержанный NPC-снимок `QuestClientState.CurrentMerchantShop`, кэш по ссылкам как `ReadContracts`. Подписки: `CnActions.SubscribeMarketHere()` / `RequestContractsHere()` (свежие `ReadZone`, не кэш-тик) зовутся при открытии секции «Рынок» и Журнала на контрактах — закрывает дыру «CN не зовёт RequestList» (01 §5).

**D6. OpenMarket из диалога не теряет зону и не закрывает диалог вслепую.** `MarketInteractor.TryOpenMarket(string preferredLocationId = null)`: сначала зона по preferred-id из реестра в радиусе, иначе прежний fallback. `DialogWindow.HandleActionResultReceived`: `TryOpenMarket(result.resultData)` — диалог закрывается **только при успехе**; при неудаче — сообщение в диалоге, разговор продолжается. Гонка «следующий шаг пере-`Show()` поверх маркета» гасится в `HandleStepReceived`: шаги не показываются, пока видимо окно маркета (шаг пришёл до закрытия маркета — диалог просто обновляет состояние под ним запрещено ровно потому, что маркет сверху; серверная сессия при этом не рвётся).

**D7. Визуал — токены CN без смены раскладки.** `--mcn-*` в `MarketWindow.uss` со значениями палитры CN (как `--dcn-*` в диалоге P7); инлайн-стили кода (fallback фона/рамки хоста) приводятся к тем же значениям. Раскладку/размеры не трогаем. CN-секция строится фабриками `CnStyle` + классами `CN_Window.uss` (`cn-market*`), анимации — существующий `CnMotion.Swap` попапа.

## Фазы и коммиты

| Фаза | Содержание | Файлы (ключевые) | Коммит |
|---|---|---|---|
| P0 | Ресёрч + план | `docs/UI/market-window-CN/01..04`, README | `T-MCN01: ресёрч и план интеграции маркета/контрактов с Cloud Navigator` |
| P1 | Стек UIManager (приоритет 65), взаимоисключение CN↔Market, Esc/курсор | `MarketWindowHost.cs`, `CloudyNavigatorHost.cs`, `CloudyNavigatorHotkey.cs` | `T-MCN01 P1: маркет в стеке UIManager, взаимоисключение с CN` |
| P2 | Диплинки: `OpenAt`+фокусы контроллеров, `TryOpenMarket(preferred)`, кнопка «В навигаторе», `CnActions.OpenMarket*/MarkMarket`, `OpenMarketSection/OpenQuestsSection` | `MarketWindowHost.cs`, `MarketTabController.cs`, `ContractsMarketTabController.cs`, `MarketInteractor.cs`, `DialogWindow.cs`, `CnActions.cs`, `CloudyNavigatorWindow.cs`, `MarketWindow.uxml` | `T-MCN01 P2: диплинки CN↔маркет/контракты в обе стороны` |
| P3 | Проекция рынка в CnDataFeed + подписки при открытии | `CnDataFeed.cs`, `CnActions.cs`, `CnPopups.cs` (OpenQuests) | `T-MCN01 P3: проекция маркета в CnDataFeed, подписка при открытии секции` |
| P4 | CN-секция «Рынок»: панель, регистрация, курс+глиф, USS-классы | `CnMarketPanel.cs` (новый), `CnPopups.cs`, `CnCurrentRose.cs`, `CloudyNavigatorWindow.cs`, `CN_Window.uss`, `CnDialogPanel.cs` (Talk internal) | `T-MCN01 P4: секция «Рынок» в Cloud Navigator` |
| P5 | Журнал→рынок (бирка карточки + линия главного экрана); минимальный фикс индекса legacy ContractsTab | `CnQuestsPanel.cs`, `CnMainView.cs`, `ContractsTab.cs` | `T-MCN01 P5: переходы журнал↔рынок по контрактам` |
| P6 | CN-токены в MarketWindow.uss + инлайн-палитра хоста | `MarketWindow.uss`, `MarketWindowHost.cs` | `T-MCN01 P6: маркет в палитре CN (токены --mcn-*)` |
| P7 | Статусные доки | `docs/UI/market-window-CN/README.md`, 04 | `T-MCN01: статус интеграции маркета с CN` |

## Проверка (пользователь, Play Mode агентом не запускается)

1. E в зоне рынка → окно; `[` во время открытого маркета — CN не открывается; Esc закрывает только маркет (курсор корректен).
2. `[` → CN; открыть маркет через E/секцию → CN закрылся, маркет сверху. CN→«Открыть рынок» вне зоны — честный отказ строкой, CN остаётся открыт.
3. CN секция «Рынок»: товары зоны (цена/сток/«у меня»), поиск, бейдж «нужен контракту», блок контрактов здесь, последний NPC-торговец (тир/скидка/бойкот), «Говорить» рядом открывает диалог с магазином.
4. Журнал → карточка контракта → «ОТКРЫТЬ В РЫНКЕ» (в нужной зоне) → окно на вкладке контрактов с выбранной строкой; в чужой зоне — отказ с именем рынка отправления.
5. В маркете: «В навигаторе» → CN секция «Рынок» с фокусом; на вкладке контрактов с выбранным контрактом → CN Журнал на `c:{id}`.
6. Диалог с действием «Рынок»: диалог закрылся только при найденной зоне; без зоны — остался открыт с сообщением.
7. F8/F9 floating origin — метки/дистанция рынка не ломаются (живые позиции зоны).

## Риски

- Порядок `Update` хоста маркета vs UIManager (exec −200): свой Esc-поллинг только при `!_panelRegistered` — как в диалоге P1.
- `CnPopups.cs`/`CnCurrentRose.cs` в working tree пользователя могут иметь чужие правки — стейджим только свои ханки (`git diff` перед каждым коммитом; чужие modified-ассеты FloatingOrigin/Audio не трогаем).
- Глиф 10-го курса: `Marks` расширить до 10 записей до добавления курса, иначе Painter2D упадёт (урок T-DCN01).
- USS маркета в рантайме применяется ненадёжно (инлайн-стили) — P6 не должен ломать fallback: токены только в USS-классах + синхронные значения в инлайн-коде хоста.
- Перенос NPC-снимка в CN: снимок может быть устаревшим (давний разговор) — подпись «последний разговор» обязательна; живые exact-значения при открытом диалоге не нужны (CN и диалог взаимоисключены).
