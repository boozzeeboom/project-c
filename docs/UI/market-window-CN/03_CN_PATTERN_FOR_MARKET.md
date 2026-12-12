# 03 — Эталонный паттерн CN (T-CN01 крафт + T-DCN01 диалог) применительно к маркету

Полный разбор эталона — `docs/UI/Dialog-window-CN/03_CN_CRAFT_PATTERN.md`. Здесь — только переносимый контракт и чек-лист для маркета/контрактов.

## Главный принцип

**Экраны НЕ сливаются.** CN отвечает «где это и что делать», окно рынка — действие, карта — карта. Интеграция = (а) CN-секция-контекст/поиск, (б) диплинки в обе стороны примитивами, (в) перекраска окна в язык CN, (г) взаимоисключение окон + единый стек Esc/курсор.

## Контракт диплинков (образцы 1-в-1)

**CN → легаси-окно** (`CnActions.OpenCraftingStation`, `CnActions.cs:111-129`; `CnDialogPanel.TalkToNpc` :367-402):
1. Живая цель по реестру; вне радиуса/зоны — честный `Fail` строкой, без сетевого вызова.
2. **`UIManager.ClosePanel("CloudyNavigator")` сначала** (PanelSettings CN=200 поверх окна 0).
3. Диплинк в окно: публичный `OpenAt(...)` примитивами (у крафта `stationNetId+recipeId`, у маркета — `tab + focusItemId + focusContractId`).

**Легаси-окно → CN** (`CraftingWindow.OpenNavigatorCraft` :620-630; `DialogWindow.OnContextOpenInNavigatorClicked` :1005-1013):
4. `FindObjectOfType<CloudyNavigatorHost>()` (единственная обратная ссылка `_Project → мод`) → при серверной сессии сначала честно завершить её (у маркета сессии нет — просто `Hide()`) → `host.Show()` → `host.Window.OpenXSection(focus)`.

**Обратные кнопки** в легаси-окне видны только в релевантном состоянии (K4 крафта — при неизвестном рецепте). Метка на карте: `ChartMarkManager.AddMark(pos, Destination, label)` + `ChartWindow.FocusWorld/SetOpen` — метка едет с floating-origin сама.

**Данные CN**: только существующие клиентские снапшоты, проекции в `CnDataFeed`, без новых RPC; панель — signature-guard от перестроений (`CnCraftPanel.ComputeSignature`); действия панели — матрица приоритетов с честной причиной отказа.

## Чек-лист секции CN «Рынок» (рецепт из 5 мест, CnPopups.cs)

1. Enum `Section.Market = 12`.
2. Поле `CnMarketPanel _market`, `OpenMarket(focusItemName)` по образцу `OpenCraft` (:184-190): `_market ??= new(...); _section=Market; _market.Open(focus); _popup.Show("Рынок", ..., _market.Build(), ResetSection, 10)`.
3. Ветка в `Refresh`: `else if (_section == Section.Market) _market.Refresh(feed);`.
4. Курс в `CnCurrentRose.Courses` (10-й, индекс 9) + ветка в `OpenCourses`-switch + **глиф** `Marks[9]` (глифов должно быть ≥ курсов, иначе Painter2D упадёт на индексе).
5. Публичный диплинк `CloudyNavigatorWindow.OpenMarketSection(string focusItemName)`.
6. Панель: конструктор `(CnActions, Action<CnActionResult>, CnTip, CnMotion[, callbacks])`, `Build()/Open(focus)/Refresh(feed)`. Стили — существующие классы `CN_Window.uss` (`cn-craft`/`cn-dialog` как образцы) + фабрики `CnStyle`; новый USS не плодим без нужды.

## Чек-лист окна маркета (образец диалога P1)

1. Регистрация в стеке: `PanelName="MarketWindow"`, приоритет между CN(60) и Dialog(70) — **65**; `OpenPanel` в показе, снятие в `Hide()`; флаг `_panelRegistered`; колбэк `OnPanelCloseRequested → Hide`; свой Esc-поллинг — только фолбэк при `!_panelRegistered`.
2. Взаимоисключение (три слоя диалога): хоткей `[` не открывает CN при открытом маркете; `CloudyNavigatorHost.Show()` — тот же отказ; `Host.Update()` сам прячется, если маркет показался поверх; показ маркета закрывает CN из стека.
3. Курсор: закрытие не лочит курсор, если открыты CN/Dialog/CommPanel.
4. Свои хоткеи окна обязаны проверять фокус текстового поля (в маркете текстовых полей ввода сейчас нет — поиск отсутствует; не вводить без гарда).

## Git эталона

Крафт: `f13fe4d8c` CN→крафт, `b6113214c` обратные переходы, `7b4090258` волна 2 (чипы станций, лента цели, FocusWorld). Диалог: `7a67e4164` P0 … `aeb9108e5` P7 (стек, DTO-контекст, рамка, секция, редизайн+анимации).
