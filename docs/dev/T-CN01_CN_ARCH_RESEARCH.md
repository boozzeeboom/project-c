# T-CN01: Cloud Navigator — полный разбор архитектуры как платформы для интеграции с крафтом

> **Тип документа:** research (только чтение кода, правок и Play Mode не выполнялось).
> **Объект:** `Assets/Aura/Mods/ProjectCCloudyNavigator/` — «Cloudy Navigator» (далее CN), замена легаси-окна персонажа (P).
> **Дата:** 2026-12-11. Все ссылки — `file:line` по состоянию репозитория на эту дату.

---

## 0. Главный вывод (читать первым)

**Географической карты мира в CN нет.** CN — это «бортовой прибор» персонажа: левая станция (экипировка/статы/фигура), лента квестов и контрактов, док (корабли/багаж), шкала высоты и полноэкранные попапы (задания, багаж, корабль, навыки, календарь, «Атлас связей», роза течений, внешность). Единственная «карта» — **граф связей** (`CnRelGraphView`, в UI назван «Карта связей»): узлы фракций/людей/заданий на орбитальной раскладке вокруг фокуса, без мировых координат.

Следствие для крафт-интеграции: «маркеры станций на карте мира» — задача на несуществующий подсистемный слой (см. §5.4). Минимальный и идиоматичный путь — **новая попап-секция CN** (паттерн `CnPopups.Section` + `CnCraftPanel`) со списком станций из проекции `CnDataFeed`, карточкой-подсказкой `CnTipCard` и переходом в легаси-`CraftingWindow` при клике (только рядом со станцией — сервер проверяет дистанцию). Объём MVP — ~700–1000 строк в 6–7 файлах + 1 новый файл; рисков сборки нет (asmdef у проекта нет, всё — `Assembly-CSharp`).

---

## 1. Структура мода, сборки, точка входа, жизненный цикл

### 1.1 Дерево (40 .cs, ~15 300 строк; USS — 5031 строк)

```
Assets/Aura/Mods/ProjectCCloudyNavigator/
├── Prefabs/CloudyNavigatorUI.prefab          — UIDocument + Host + Hotkey (prefab:49,71,86)
├── UI/CN_PanelSettings.asset                 — своя панель, m_SortingOrder: 200
├── UI/CN_Window.uss                          — единственный стилевой контракт окна (5031 стр.)
├── Shaders/                                  — пустая папка (шейдеров нет, только .meta)
└── Scripts/
    ├── CloudyNavigatorHost.cs     (188)      — MonoBehaviour-хост: видимость, UIManager, тик
    ├── CloudyNavigatorHotkey.cs   (70)       — клавиша «[»
    ├── CloudyNavigatorWindow.cs   (440)      — корень окна (не MonoBehaviour): дерево, Update, раскладка
    ├── Actions/CnActions.cs       (569)      — ЕДИНСТВЕННОЕ место игровых Request*-вызовов
    ├── Data/
    │   ├── CnDataFeed.cs          (1713)     — читающий слой: проекции DTO → плоские Cn*Row
    │   ├── CnNotesStore.cs        (285)      — личные записи (календарь)
    │   └── CnRelNotesStore.cs     (288)      — стикеры атласа связей
    └── UI/ (32 файла)
        ├── CnPopups.cs / CnPopup.cs          — менеджер и оболочка полноэкранных попапов
        ├── CnMainView.cs / CnLinesView.cs / CnDockView.cs — главный экран (лента + док)
        ├── CnStationView.cs / CnFigure.cs    — левая «станция» персонажа + плоская фигура
        ├── CnAltRailView.cs                  — шкала высоты (альтиметр)
        ├── CnRelGraphView.cs + .Atlas.cs     — «карта связей» (243 + 940)
        ├── CnRelPanel.cs / CnRelRing.cs      — списки репутации/отношений + кольцо шкалы
        ├── CnQuestsPanel.cs / CnBagPanel.cs / CnShipPanel.cs
        ├── CnSkillsPanel.cs / CnSkillsView.cs
        ├── CnCalendarPanel.cs / CnCurrentRose.cs (роза течений) / CnCustomisationPanel.cs
        ├── CnStyle.cs / CnTip.cs / CnHover.cs / CnMotion.cs / CnHaloFx.cs / CnRamps.cs — платформа вида
        ├── CnItemDrag.cs / CnPortDrag.cs / CnItemCompare.cs
        └── CnViewState.cs                    — состояние ВИДА (выбор корабля, фильтры; не сохраняется)
```

Панели попапов, которых формально «нет» в списке выше, создаются лениво (`??=`) в `CnPopups` — см. §3.3.

### 1.2 Сборки: asmdef отсутствует — мод компилируется в `Assembly-CSharp`

- Ни одного `.asmdef` в `Assets/Aura/**` (glob — 0 совпадений); во всём проекте asmdef есть только у Graphy (`Assets/Graphy - Ultimate Stats Monitor/{Runtime,Editor}/*.asmdef`). Весь игровой код проекта — одна сборка `Assembly-CSharp`, что подтверждает сам префаб: `m_EditorClassIdentifier: Assembly-CSharp::ProjectCCloudyNavigator.CloudyNavigatorHost` (`CloudyNavigatorUI.prefab:71`), аналогично Hotkey (`:86`).
- **Направления зависимостей.** CN → игра: 31 namespace `ProjectC.*` только в `CnDataFeed.cs:16-41` (`ProjectC.Combat/Core/Admin/Equipment/Factions/Items{,.Client,.Dto,.Network}/Knowledge/Localization/Player/Quests{,.Client,.Dto,.UI}/Reputation/Ship{,.Key}/Skills/Stats/Trade{.Client,.Config,.Core,.Dto,.Network}/UI{.Client}/World.FloatingOrigin{,.Network}`), плюс `CnActions.cs:21-34`. CN → соседний мод: `ProjectCMainMenu` — палитра/гамма `ProjectCMainMenuPalette/Gamma` (`CnStyle.cs:21-38,64-69`), шрифт `ProjectCMainMenuFonts` (`CnStyle.cs:54`), снос подписей `ProjectCMainMenuTextBlower` (`CnMotion.cs:73-74`).
- **Обратных ссылок нет:** поиск `ProjectCCloudyNavigator` / `CloudyNavigatorWindow` / `CnDataFeed` по `Assets/_Project/**/*.cs` — 0 совпадений. Единственная связь снаружи — инстанс префаба в `BootstrapScene.unity:3665-3716` (guid префаба `50448fc363f12fd4480b743dcda5fa88`, `CloudyNavigatorUI.prefab.meta`) и строковое имя панели `"CloudyNavigator"` в стеке `UIManager` (§1.3). Т.е. игра не знает о CN; CN знает об игре только через публичные singleton-состояния (`*.Instance.CurrentSnapshot`) и публичные RPC.

### 1.3 Точка входа и открытие/закрытие

Префаб стоит в `BootstrapScene` (корень, не DDOL-специфика CN — хост обычный MonoBehaviour). Состав: `UIDocument` (PanelSettings = `CN_PanelSettings.asset`, sortingOrder 200; `CloudyNavigatorUI.prefab:49-52`) + `CloudyNavigatorHost` (`:71-74`, со ссылкой на `CN_Window.uss`) + `CloudyNavigatorHotkey` (`:86-87`, `toggleKey: 11` = LeftBracket).

- **Хоткей:** `CloudyNavigatorHotkey.Update` (`CloudyNavigatorHotkey.cs:35-44`) читает `Keyboard.current[toggleKey]` напрямую, без `InputBindingsConfig`; `CanToggle` (`:47-54`) требует `NetworkManager.IsListening` + локального `PlayerObject`, не срабатывает при наборе текста (`:56-68`). P остаётся за легаси.
- **Show/Hide:** `CloudyNavigatorHost.Show()` (`:95-112`) — ленивое монтирование `EnsureMounted()` (`:135-155`: создаёт `CloudyNavigatorWindow`, вешает USS, `Mount(root)`, `_window.OnRequestHide = Hide` `:150`), прячет легаси-`CharacterWindow` (`:100-101`), регистрируется в менеджере панелей: `UIManager.Instance.OpenPanel("CloudyNavigator", 60, Hide, gameObject)` (`:28,31,107`). `Hide()` (`:114-127`) — `ClosePanel` + `Window.RequestClose()`; корень скрывается в `Update`, когда затихнет анимация ухода (`:65-77`). Esc закрывает через общий стек `UIManager` (комментарий `CloudyNavigatorHost.cs:10`); обратно, если по P открылось легаси при открытом CN — CN закрывается сам (`:81-86`).
- **Тик:** `Host.Update` (`:61-93`) зовёт `_window.Update(min(unscaledDeltaTime, 0.1))` (`:92`) только когда панель готова (`panel != null`, `:90`); закрытое окно каждый кадр подтверждает `DisplayStyle.None`/`PickingMode.Ignore` (`:157-168`), чтобы прозрачный корень не ел клики.
- **Жизненный цикл окна** (`CloudyNavigatorWindow.cs`): конструктор связывает слои (`:59-97` — feed, actions, viewState, motion создаётся ДО видов `:71-73`, drag, tip/hover-шина, popups, station/main/altrail; колбэки `_popups.OnResult = _main.Report` `:85`, `_station.OnOpenSkills/Calendar/Rel` `:89-93`, `_station.OnSlotClick` `:96`); `Mount` (`:102-157`) строит дерево `cn-root`: station → main → altrail → popups → drag → tip → motion-layer (порядок детей = z-порядок, `:119-125`) + плоская фигура в нишу станции (`:132-133`); `Update(dt)` (`:160-206`): запрос снимка инвентаря с повтором 1 с (`EnsureInventorySnapshot`, `:263-277`), Backspace = назад на главный экран из попапа (`:168-172`), reveal-анимация показа (`:176-186`), `_feed.Tick` + `_actions.Tick` (`:191-193`), `Refresh` всех видов (`:198-201`), motion/halo/tip (`:203-205`); `RequestOpen` (`:241-257`) / `RequestClose` (`:282-300`, корень в `PickingMode.Ignore` сразу `:291`) / `Dispose` (`:416-438`), который дёргает хост в `OnDestroy` (`CloudyNavigatorHost.cs:170-181`).
- Раскладка колонок — `ApplyLayout` (`CloudyNavigatorWindow.cs:363-384`): homeW 152/164/clamp(0.17·W,186…226), altW 44/46/48, классы `is-narrow` (colW<720) / `is-dock-narrow` (<660).

### 1.4 Принципы слоёв (важно для любой интеграции)

1. **Чтение:** единственный владелец данных игры — `CnDataFeed` (`CloudyNavigatorWindow.cs:52`). Это проекции (плоские struct `Cn*Row` без Unity-объектов и без DTO) поверх клиентских снапшотов; опрос по таймерам внутри `Tick(dt)`: персонаж/экипировка/квесты/контракты/багаж — каждый кадр по ссылке снапшота, репутация+граф и корабли+высота — 0.2 с, время — 2 с (`CnDataFeed.cs:248-251,408-440`).
2. **Запись:** единственный вызывающий игровых `Request*` — `CnActions` («ЕДИНСТВЕННОЕ место порта», `CnActions.cs:3-20`). Возвращает `CnActionResult{ok,message}` (`:41-48`), результат показывается строкой-сигналом попапа/главного экрана.
3. **Своих таймеров/планировщиков нет:** всё время окна — `dt` из `Host.Update`, зажатый в 0.1 с (`CnTip.cs:8`, `CnMotion.cs:4-5`, `CnDataFeed.cs:13`).
4. **Виды не знают игру:** панели получают `CnDataFeed` в `Refresh(feed)` и действия — `CnActions`/колбэки; состояние вида (выбранный корабль, вкладка, фильтры) — `CnViewState`, живёт только в памяти (`CnViewState.cs:1-5,11-43`).

---

## 2. «Карта мира» и маркеры: что есть на самом деле

### 2.1 Географической карты и мировых маркеров в CN нет

Поиск по `Marker/Map/WorldScene/ScenePlaced` по всему моду даёт только: маркер альтиметра (§2.4), `ProfilerMarker` и комментарий про floating origin у фигуры (§2.5). Сцены, объекты мира и их позиции CN **не сканирует**; мировые `Vector3` в кэше держит только один ряд — корабль (§2.5).

### 2.2 «Карта связей» (`CnRelGraphView`) — сортамент узлов

- Узел: `CnGraphNode` (`CnDataFeed.cs:176-188`) — `key` вида `"f:1" / "n:mira_01" / "q:onboarding_alfa"` (`:178`), `kind`: 0 фракция, 1 человек, 2 квест (`:179`), `name`, `value` (репутация/отношение; у квеста 0), шкала+цвет+пороги тиров для кольца (`:184-187`). Карточка узла в UI — кнопка `.cn-atlas-node` с точкой `.cn-atlas-dot` и двумя строками (подпись вида/ребра + имя), класс вида `is-f/is-n/is-q` (`CnRelGraphView.Atlas.cs:17-18,518-527,533`); **иконок-спрайтов у узлов нет** — только CSS-точка (цвета — `CN_Window.uss:3994-4011`).
- Источники узлов (`CnDataFeed.ReadGraph`, `:1088-1153`): фракции из `CnFactionRow` (снапшот `ReputationClientState`, отфильтрованы по `KnownFactionIds`, `:981-1031,998`), люди из `CnNpcRow` (`NpcAttitudeClientState` + `KnownNpcIds`, `:1035-1064,1055`), квесты из `QuestClientState.CurrentSnapshot.quests` (`:604-650`), имёны NPC — `QuestDatabase` через `QuestWorld.Instance.Database` (`:1413-1417`) + резолверы (`:1348-1361`). Принцип видимости жёсткий: «скрытое знание окно не раскрывает» (`:173-174,1082`), админ-исключение — `AdminRuntimeWindow.ShowAllKnowledge` (`:1067-1071`).
- Рёбра: `CnGraphEdge` шесть типов 1..6 (`CnDataFeed.cs:195-203`), все — реальные поля ассетов, собирает `ReadGraph` (`:1155-1280`): NPC→фракция и `attitudeLinks` (`:1173-1187`), вражда/союз фракций из `FactionDefinition.combatRelations` (`:1196-1208`), выдача/сдача квестов `GetQuestOfferIds/GetQuestTurnInIds` (`:1218-1229`), фракция квеста, награда репутацией и предпосылки из `QuestDefinition` (`:1240-1279`; `HaveItem/FlagIsSet` намеренно пропускаются, `:1278`).
- Пересборка только по сигнатуре видимого знания (`GraphSignature`, `:1325-1346`), опрос графа — 0.2 с и только когда секция Rel реально открыта (`CnDataFeed.cs:416-423`; гейт `CnPopups.RelationGraphActive`, `CnPopups.cs:54`; прокинут из `CloudyNavigatorWindow.Update:191-192`).
- **Раскладка не географическая:** `Refresh` строит `_byKey/_adjacency` (`CnRelGraphView.Atlas.cs:245-288`), `Arrange()` (`:595-629`) ставит фокус в центр, ≤8 соседей на орбитальные слоты (`Orbit`, `:21-25`), страницы орбиты по 8 (`:12,475-496`), камера pan/zoom `_pan/_zoom/_fit/_offset` (`:84-91,793-812`); рёбра рисуются `Painter2D` (`OnGenerate`, `:631-667`), попадание по ребру — `EdgeAt` (`:715-741`).

### 2.3 Слои/группы и их тогглы в UI

- **Фасеты (группы по kind):** чипы «Все/Фракции/Люди/Задания» (`FacetNames`, `CnRelGraphView.Atlas.cs:19`), строятся в конструкторе (`:140-149`), `SetFacet` (`:353-359`) + `FilterIndex` (`:361-369`) — фильтр `node.kind == _facet-1` AND поиск по имени. Это ближайший аналог «слой-тоггл» в моде.
- **Стикеры:** второй слой — заметки `CnRelNotesStore` со своим тогглом «Стикеры · N» (`ShowNotes`, `:827-835`), кабели заметка↔узел рисует `CnRelGraphView.OnGenerateCables` (`CnRelGraphView.cs:217-234`), заметка привязывается к узлу kind<2 (`CnRelGraphView.cs:94,128`).
- **Листы на узких экранах:** «Указатель»/«Досье» (`Sheet`, `:421-429`, порог 690 px — `:213-218`).

### 2.4 Прочие «маркеры»

- **Маркер высоты** на шкале альтиметра: `CnAltRailView.PlaceMarker` (`CnAltRailView.cs:201-208`) — 1D-маркер текущего значения в домене коридора; материалы — `feed.altitude/corridor*` (`CnDataFeed.cs:371-382`).
- **Корабли:** позиция — только числом в карточке (`CnShipPanel.cs:325-326`; снимок `CnDataFeed.cs:508-510`). Никаких пинов на карте нет (карты нет).

### 2.5 Система координат и floating origin при ребейзе

CN ребейз **не слушает**: подписок на события сдвига в моде нет (по `Rebase|GlobalMotion|FloatingOrigin` — 2 места: `CnDataFeed.cs:40-41,944` и комментарий `CloudyNavigatorWindow.cs:129`). Работает это так:

- **Высота** переводится в глобальную (мировую) систему на чтении: `WorldAltitude.FromRuntimeY(position.y)` (`CnDataFeed.cs:943`), где `FromRuntimeY = runtimeY − CumulativeRebaseOffset.y` (`WorldAltitude.cs:7-8`); сам оффсет — `GlobalMotionControlledRebaseSlice.CumulativeRebaseOffset` (`CnDataFeed.cs:944`). Позиция игрока — `NetworkPlayer.AltitudeReferencePosition` (фолбэк `transform.position`, `:940-942`).
- **Позиция корабля** в ряду — `t.position` телеметрии (`CnDataFeed.cs:853`), а сервер пишет туда `transform.position` (`ShipController.cs:1210`, троттлинг 5 Гц — `ShipTelemetryState.cs:14`), т.е. **runtime (уже ребейзнутые) координаты**, не global. CN перечитывает корабли каждые 0.2 с (`CnDataFeed.cs:427-433`), поэтому после ребейза ряд чинится ≤0.2 с; между опросами значение — устаревший runtime-`Vector3`. По `docs/world/floatingorigin/09S_NEW_CONTENT_PIPELINE.md:31,69-71` это «жёлтая» зона кэшей `Vector3` — для кораблей поллинг её закрывает, для статичных объектов кэш вообще не нужен (см. §5).
- **Прецедент-антипример:** 3D-вьюер фигуры снят именно из-за floating origin: GameObject-корень в мировой сцене стал участником ребейза, и дубль id `WORLD_SCENE_ROOT/[CN] Preview Stage` валил транзакцию (`CloudyNavigatorWindow.cs:127-133`, `CnFigure.cs:6-11`). Вывод для интеграции: **CN не должен создавать мировые GameObject'ы** и не должен кэшировать мировые позиции между тиками без поллинга/конвертации.

---

## 3. Панель/карточка объекта и поиск

### 3.1 Клик по «маркеру» атласа

Клик по карточке узла (или по ребру на канвасе) → `Focus(key)` (`CnRelGraphView.Atlas.cs:410-419`): ключ уходит в историю (`_history`), камера сбрасывается, `RefreshFocus` (`:443-473`) пересобирает соседей и перерисовывает орбиту (`RenderOrbit`, `:483-514`: фокус в центре + до 8 соседей с подписями «вид · N связей» или глаголом ребра) и досье (`RenderDetail`). Клик по ребру: `EdgeAt` на `PointerUp` без панорамы (`:222-228`).

### 3.2 Досье (карточка объекта)

`RenderDetail` (`CnRelGraphView.Atlas.cs:541-593`) строит жёстко зашитый набор секций:

1. Заголовок «ДОСЬЕ», имя (`cn-atlas-detail-name`), подпись вида.
2. Для kind<2 — метрика: кольцо `CnRelRing` (значение, шкала `scaleMin…scaleMax`, цвет/тиры узла) + текст «Репутация −100…+100» / «Отношение −100…+200» (`:555-566`; шкалы задаёт фид: фракции `CnDataFeed.cs:1115-1116`, люди `:1134-1135`).
3. «ПРЯМЫЕ СВЯЗИ N» (`:568`): по каждому соседу — кнопка-ссылка `DisplayName ›` (клик = `Focus` соседа) и факты «→ Исходящая · ← Входящая» + глагол ребра + label, цветом по типу/негативности (`:574-591,861-874`).

**Расширяемости секциями нет:** ни списка «секций», ни хуков, ни биндингов на карточку; данные узла — только поля `CnGraphNode`. Добавление секции «крафт» сюда = правка `RenderDetail` (место вставки естественное — после метрики `:566`, до связей `:568`) + новые данные в фиде (либо новое поле узла, либо словарь рядом с графом по `node.key`).

Режим списков (`CnRelPanel`, вкладка «02 Репутация» — `CnRelPanel.cs:64-90`): строки фракций/людей с барами (`:174-252`); кликабельности у строк нет, только hover-подсказка (§4.2). Зато «объектной карточкой» в полном смысле в CN является окно корабля: `CnShipPanel.BuildOverview` (`CnShipPanel.cs:302-332`) — `DetailRow` «позиция/топливо/двигатель/модули/ключ корабля» (`:325-330,515-524`) + вкладки обзор/модули/груз (`BuildTabs :261, BuildBody :284`). Это ближайший прецедент «карточки объекта с секциями».

### 3.3 Поиск по имени (`CnRelGraphView`)

- Поле `TextField` «Поиск по имени» (`CnRelGraphView.Atlas.cs:126-138`): `RegisterValueChangedCallback` → `_query` (trim) → `FilterIndex`.
- `FilterIndex(bool)` (`:361-369`): подстрока `DisplayName(node).IndexOf(_query, CurrentCultureIgnoreCase) >= 0` AND фасет по kind; сортировка `CompareNodes` (kind → имя → key, `:345-351`). **Ищет только по имени** — не по описанию, тегам или id.
- Указатель: постраничный список по 18 (`IndexPageSize :11`, `RenderIndex :377-408`), счётчик «НАЙДЕНО x / y» (`:386`), кнопка записи = `CardButton` → `Focus` (`:394,529-539`).

### 3.4 Как открываются связанные окна (паттерн для крафта)

Все внутренние окна — попапы внутри `cn-root` (своих `UIDocument`/`PanelSettings` не заводят — `CnPopup.cs:4-10`): `CnPopups` лениво создаёт панель (`_quests ??= …`, `CnPopups.cs:106,115,124,138,150,159,171`), ставит `Section` и зовёт `_popup.Show(title, sub, panel.Build(), ResetSection, course)` (`CnPopup.cs:107-128`: заголовок, `BringToFront`, фокус на крестик, `motion.Swap`, подпись курсора `SetCourse`). Открытие извне: станция персонажа (колбэки в `CloudyNavigatorWindow.cs:89-96`: навыки/календарь/отношения/слот кольца), роза течений (`CnPopups.OpenCourses :85-101`, список курсов — `CnCurrentRose.cs:9-16`), лента главного экрана (`CnMainView.cs:132` — клик по линии квеста/контракта открывает журнал), док (`CnMainView.cs:136`). Закрытие попапа: крестик «На станцию» (`CnPopup.cs:95`), клик по затемнению (`:64`), ПКМ по пустому месту (`:180-186`; «не пусто» — классы `HitClasses :21-25`), Backspace (`CloudyNavigatorWindow.cs:168-172` → `CnPopups.BackToMain :199-204`). Esc попап не закрывает — закрывает всё окно через стек `UIManager` (`CnPopup.cs:9-10`). Попапы не владеют данными: `Refresh(feed, dt)` раздаётся по текущей секции (`CnPopups.cs:177-194`), действия — только через `CnActions`, результат — `Report` → `CnPopup.Signal` (`CnPopups.cs:217-221`, `CnPopup.cs:156-164`) и строка главного экрана (`CloudyNavigatorWindow.cs:85`).

---

## 4. Стили и UX-паттерны

### 4.1 Токены: две палитры (USS-переменные и кодовая) и шрифт

- **USS-токены** корня: `--cn-ink #edf6f1, --cn-muted #b5c9ca, --cn-faint #92adaf, --cn-ice #92dbd2, --cn-brass #f1c789, --cn-depth #0b1820, --cn-surface #12242e, --cn-raised #20353e, --cn-line #335158, --cn-engaged #25474b` (`CN_Window.uss:15-24`). Правила платформы там же (`:3-9`): без `gap/grid/z-index/@keyframes/text-transform/calc` (зазор — margin ребёнка, порядок — порядок детей, капс делает код), letter-spacing в px, полупрозрачные заливки ставит только код.
- **Кодовая палитра** `CnStyle`: `Veil #0c1420, VeilMid #142031, VeilSoft #1c2a3e, VeilHi #26374e, VeilEdge #465970, Gas* #16412c/#2f7c50/#54a373, Ink #edf3fb, Muted #b2c2d8, Dim #8fa4bf, Accent #78b891, Brass #b9915a, Warn #c98a4b, Danger* (#c25b45/#e08a72/#7a2420)`, плюс атласные `AtlasBrass #e6bd7e` и `Ice #98c8e1` (`CnStyle.cs:21-41`). Значения `ice/brass` в двух источниках **расходятся** (USS `#92dbd2/#f1c789` vs код `#98c8e1/#b9915a`) — для USS-классов брать USS-токены, для `Painter2D`/инлайн-стилей — `CnStyle`. Полупрозрачность — только через гамма-коррекцию Linear: `CnStyle.A/Alpha/Fill` (`CnStyle.cs:63-79`) поверх подложки-вуали; напрямую сырым sRGB заливать нельзя (`CnStyle.cs:4-5`).
- **Шрифт: не `GameplayUiFont`.** `CnStyle.ApplyFont(root)` (`CnStyle.cs:50-61`) ставит `unityFontDefinition` из SDF-атласа `ProjectCMainMenuFonts.Load().BodyAsset` (тот же приём, что в главном меню; атлас с паддингом 24 — `CnStyle.cs:6`). В `CN_PanelSettings.asset` `textSettings` пуст — шрифт приходит только кодом на корень окна (`CloudyNavigatorWindow.cs:109`) и точечно на поля ввода (`CnRelGraphView.ApplyFieldFont`, `CnRelGraphView.cs:236-241`). Фабрики вида: `CnStyle.Label/Cap/Control/Waypoint/Box/Row/Deco` (`CnStyle.cs:81-136`), бирки мода `Tag` (`:325-355`).
- Тени/ореолы в USS запрещённым `box-shadow` не рисуются: код кладёт рампы `CnStyle.HaloShadow/HaloGlow/HaloInner/Ring/Cap/Bar` (`CnStyle.cs:144-297`, текстуры — `CnRamps`).

### 4.2 Hover-подсказки: два разных механизма

1. **`CnTip` — единственная карточка-подсказка на окно** (`CnTip.cs:63-96`): `Hover(target, Func<CnTipCard>)` (`:121-136`) — контент строится **в момент показа**, данные всегда текущие; задержка 140 мс копится тиком окна (`Delay :67`, `Tick :158-183`, вызов из `CloudyNavigatorWindow.cs:205`); размещение — справа от якоря +12 px, переворот влево/над-под, прижатие к краю с полем 8 (`Place :219-258`); карточка `PickingMode.Ignore` — кликать её нельзя (`:87-90,361`). Модель `CnTipCard` (`:19-61`): `title/sub/icon(Sprite)/rows[]/foot+tone`, плюс `Body(Func<VisualElement>, maxWidth)` (`:29,55-60`) — произвольное тело, прецедент — таблица сравнения предметов (`CnItemCompare`, показ — `CnTip.cs:341-345`). Типовые вызовы: атлас — `CnTipCard.Make(name, kind).Foot("Нажмите, чтобы поставить в центр карты")` (`CnRelGraphView.Atlas.cs:537`), списки репутации — `Make(name, "±val").Row("диапазон", …).Foot(…)` (`CnRelPanel.cs:204-207,246-250`).
2. **`CnHover` — шина наведения** (`CnHover.cs`): субъект `Line/Slot/Stat/Item` превращается в окне в подсветки станция↔лента (`CloudyNavigatorWindow.OnHoverChanged :327-356`). Своих данных шина не рисует — только связывает существующие виды.

### 4.3 Анимации

Один общий слой `CnMotion` на окно (`CnMotion.cs:36-75`): тайминги мода `Lead .12 / Reveal .22 / Disperse .32 / SwapIn .24 / SwapLead .06 / Fade .15` (`:24-30`), кривая `ProjectCMainMenuPalette.EaseOut` (`:174`), методы `Open/Close/Swap` (`:103-142`); снос подписей по буквам — `ProjectCMainMenuTextBlower` (`:73-74,145-152`); `Reduced` — `PlayerPrefs "ProjectC.CloudyNavigator.ReducedMotion"` (`:38,62,88-92`), при reduced только fade. Никаких `@keyframes`/своих таймеров: `CnHaloFx.Tick` и `CnTip.Tick` идут тем же кадром окна (`CloudyNavigatorWindow.cs:203-205`).

---

## 5. Точки расширения для крафт-слоя

### 5.1 Что уже есть в крафте игры (клиентский API, всё публично)

- **Станция:** `CraftingStation : NetworkBehaviour, IInteractable` (`CraftingStation.cs:13`), `Position => transform.position` runtime (`:45`), `DisplayName/InstanceId` (`:42-43`), реплицируемые `CurrentState/CurrentOwner/ActiveRecipeId` (`:37-39`), конфиг `Config` (`:36`). Конфиг: `DisplayName/Icon/Description/StationType/AllowedRecipes/InteractRadius` (`CraftingStationConfig.cs:89-99`), тип станции — enum `StationType` (13 значений, `CraftingStationConfig.cs:27-44`). Станции стоят сценами в `WorldScene_*` (напр. 4 шт. в `WorldScene_0_0.unity:364899,400072,943248,2005635` — `[CraftingStation_Weaponsmith]` и др.), т.е. под корнями сцен и едут при ребейзе бесплатно.
- **Реестров станций для клиента НЕТ:** серверный `CraftingWorld._stations` приватный (`CraftingWorld.cs:29`), публично только `GetStationRaw(netId)` (`:143-147`) — на удалённом клиенте пуст. `InteractableManager.GetCraftingStations()` (`InteractableManager.cs:280`) возвращает только станции, в чей триггер игрок уже зашёл (`RegisterCraftingStation :270`, `CraftingStation.OnTriggerEnter :116-120`). **Вывод: перечислять через `NetworkManager.Singleton.SpawnManager.SpawnedObjects` с фильтром `CraftingStation` (прецедент — `CnDataFeed.CollectShipControllers :874-922`) или `FindObjectsByType<CraftingStation>` по загруженным сценам.**
- **Рецепты и знания:** каталог клиента — `RecipeClientRegistry.EnsureLoaded/GetAllRecipes/GetRecipe` (`RecipeClientRegistry.cs:17,42-54`, источник `Resources/Crafting/Recipes :22`); известные рецепты — `RecipeKnowledgeClientState.KnownRecipeIds` (`RecipeKnowledgeClientState.cs:15,20`) с событием `OnRecipeKnowledgeUpdated :23`. У `RecipeData` есть `Icon/Ingredients/Outputs/KnowledgeUnlockType` (`RecipeData.cs:157-167`) — прямой аналог навыкового `knowledgeUnlockType` в фиде (`CnDataFeed.cs:1551-1552`).
- **Открытие окна крафта:** легаси-поток — `NetworkPlayer.TryInteractNearestCraftingStation` (`NetworkPlayer.cs:2414-2445`): `CraftingWindow.Instance.SwitchStation(netId, config)` или `Show(netId, config)` (`CraftingWindow.cs:549-570`), `CraftingStationAudio.NotifyOpened`, `CraftingClientState.RequestSubscribe(netId)` (`CraftingClientState.cs:98-105`). Все серверные операции (subscribe/start/add/cancel/collect) гейтятся `CheckDistance` (`CraftingServer.cs:183-185,316,467,531`, реализация `:1129-1135`, обе позиции runtime — FO-консистентно): **удалённо крафт не открывается, сервер отвечает Denied «Слишком далеко от станции».**

### 5.2 Рекомендуемый MVP: попап-секция «Крафт» внутри CN (не граф и не гео-карта)

| Шаг | Куда | Что сделать | Прецедент в моде |
|---|---|---|---|
| 1. Проекции | `CnDataFeed.cs` | `CnCraftStationRow{netId, displayName, stationType, icon, description, state, activeRecipeId, allowedCount, knownCount}` + `CnRecipeRow{recipeId, displayName, icon, known, alwaysVisible}` по образцу `CnSkillNodeRow :219-239` | навыки `:1440-1603` |
| 2. Чтение станций | `CnDataFeed.Tick` (`:408-440`) | `ReadCraftingStations()` в поллинг-группу кораблей (0.2 с, `:427-433`) или своим таймером 0.5–1 с (станции статичны): перебор `SpawnedObjects`/`FindObjectsByType<CraftingStation>`, поля из `station.Config/CurrentState`; `known` рецептов из `RecipeClientRegistry + RecipeKnowledgeClientState` | `ReadShips :782-868`, `CollectShipControllers :874-922` |
| 3. Действие | `CnActions.cs` | `OpenCraftingStation(ulong netId)`: дистанция-чек клиентом → `CraftingWindow.SwitchStation/Show + NotifyOpened + RequestSubscribe`; вне радиуса — честный `CnActionResult.Fail("подойди к станции")` | зона обменника `:117-151,351-372`; `OpenCustomisation :101-108`; поток `NetworkPlayer.cs:2436-2443` |
| 4. Панель | новый `CnCraftPanel.cs` + `CnPopups.cs` | `Section.Craft = 10` (append в enum `:21-33`), ленивая панель как `OpenRel :157-163`, ветка в `Refresh :177-194`; строки станций с иконкой конфига, hover — `CnTipCard` с рецептами/состоянием | `CnRelPanel`-списки, фасеты атласа |
| 5. Фильтр-тоггл | панель + `CnViewState.cs` | чипы по `StationType` + тоггл «только известные рецепты»; состояние — поля в `CnViewState :11-43` (в памяти, не сейв) | фасеты `CnRelGraphView.Atlas.cs:140-149,353-359`; фильтры багажа `CnBagPanel` |
| 6. Вход в секцию | `CnPopups.OpenCourses`/`CnCurrentRose.cs:9-16` или кнопка на станции | строка курса «Крафт» в розу течений; (станция персонажа семантически не про крафт — не вешать туда) | курсы `CnPopups.cs:85-101` |
| 7. Стили | `CN_Window.uss` | классы строк/чипов — переиспользовать `.cn-relp__*`/`.cn-atlas-facet` где возможно; новый `.is-c` цвет точки, если нужен в атласе | `CN_Window.uss:3913-3920,3994-4011` |

- **Клик-действие обязательно начинается с `Hide()`:** PanelSettings CN — sortingOrder 200, легаси-крафта — `CraftingPanelSettings` sortingOrder 0 (`Assets/_Project/UI/Resources/UI/CraftingPanelSettings.asset`), т.е. вуаль CN накроет окно крафта; плюс панель CN priority 60 держит блокировку ввода. Для этого в хосте уже есть `OnRequestHide = Hide` (`CloudyNavigatorHost.cs:148-150`) — новый вызов делать тем же путём (`Actions` не знает хоста: пробросить колбэк из `CloudyNavigatorWindow`, как `_popups.OnResult` и `_station.OnOpen*`).
- **Каталожная часть (рецепты без станции)** может жить в той же панели второй вкладкой (паттерн `CnRelPanel.SetMode :81-90`): список из `RecipeClientRegistry.GetAllRecipes()` с флагами `known` по `RecipeKnowledgeClientState` — окно ничего не открывает, только показывает (`Navigate`/`CnTipCard`). Серверных вызовов для чтения не нужно.

### 5.3 Вариант «станции как узлы атласа связей» (kind = 3) — возможен, но семантически пуст

Цепочка правок: `KindNames/KindClasses/FacetNames` (`CnRelGraphView.Atlas.cs:17-20`, фасетная математика `kind == facet-1 :365` для kind=3 сработает при 5-м фасете), гарды `kind < 2` (`:525,555`; `CnRelGraphView.cs:94,128`), USS `.is-c` точка (`CN_Window.uss:4003-4011`), узел в `ReadGraph` (`CnDataFeed.cs:1105-1153`). Проблемы: (а) **рёбер у станции в данных нет** — ни фракция-владелец, ни локация в `CraftingStationConfig` не заданы; узел будет изолированным: виден в указателе/поиске, но в орбиту не попадает и в центре показывает только имя; (б) иконки у карточки узла нет (только точка); (в) позиция узла — орбитальная, не мировая: «маркеры на карте» это не даст. Вариант оправдан лишь как «поисковый указатель станций» внутри атласа, и то хуже отдельной секции §5.2.

### 5.4 Вариант «настоящая гео-карта» — отсутствует как слой

Чтобы вешать маркеры по мировым координатам, пришлось бы строить с нуля: канвас с проекцией `GlobalPosition` (6×4 сцен по 79 999 м) → экран, кластеризацию/пагинацию, слой за загруженными сценами, live-обновление при стриминге и ребейзе (конвертация runtime↔global по образцу `WorldAltitude.cs:7-11`, для XZ — уточнить API слайса), клик-хит-тест. Это отдельный эпик (2k+ строк и свой дизайн-документ), не часть крафт-интеграции.

### 5.5 Оценка объёма MVP (§5.2)

`CnDataFeed` +~200 (2 проекции + poll-чтение + join знаний), `CnActions` +~40, `CnCraftPanel` новый ~300, `CnPopups` +~20, `CnViewState` +~10, `CloudyNavigatorWindow` проводка +~10, USS +~150–200 (при переиспользовании классов меньше). Итого **~700–1000 строк, 6 файлов правок + 1 новый**, без правок `Assets/_Project` вообще.

---

## 6. Существующие связи мода с крафтом / предметами / знаниями

- **Крафт-системы: связей нет.** Поиск `Crafting|Blueprint|Recipe` (без учёта регистра) по `Scripts/**/*.cs` мода — 0 совпадений по системе. Единственное упоминание: подпись стата модуля процессора «Крафт, %» = `ModuleItemData.craftingSpeedMultiplier` (`CnItemCompare.cs:250-252`) — стат предмета, не крафт.
- **Знания:** `using ProjectC.Knowledge` в фиде один — `KnowledgeUnlockType.AlwaysVisible` для skill-узлов (`CnDataFeed.cs:25,1552`); навигатор уже умеет «известное/неизвестное» для навыков (`known = learned ∪ known`, `:1551`) и для связей фильтрует по серверным `KnownFactionIds/KnownNpcIds` с админ-обходом `ShowAllKnowledge` (`:998,1055,1067-1071`). Для рецептов аналогичный see-all флага в `RecipeKnowledgeClientState` нет (только `KnownRecipeIds`, `RecipeKnowledgeClientState.cs:20`) — поведение «показывать каталог с замками» прецедентно навыками (`:1551-1552`, `CnSkillsPanel.cs:459`).
- **Предметы: связи глубокие** (это главный актив для крафта): проекция багажа `CnBagItem` (`CnDataFeed.cs:92-105`) + чтение с иконкой/стеком (`:716-764`, иконка — `ItemData.icon` или фолбэк `ItemIconResolver :744-746`), экипируемые по `EffectiveEquipSlot` (`:771-778`, учитывает `ClothingItemData.slot`/`ModuleItemData.slot`); действия `CnActions` — equip/replacing/drop/store/retrieve (`CnActions.cs:351-463`). Для ingredient-чеков в карточке рецепта достаточно джойна `feed.bagItems` (itemId→qty) с `RecipeData.Ingredients[].item` (`ItemData` ассет) тем же путём, что `InventoryClientState.GetItemDefinition` (`CnDataFeed.cs:742`) / регистрация id в `CraftingStation.OnNetworkSpawn` (`CraftingStation.cs:69-78`).

---

## 7. Риски

1. **asmdef/циклы — сейчас отсутствуют, но и защиты нет.** Проект без asmdef ⇒ циклических ссылок на уровне сборок быть не может, а `using ProjectC.Crafting` в моде соберётся бесплатно. Обратная сторона: границы `Assembly-CSharp` не существует — CN уже висит на 31 namespace `ProjectC.*` и на моде `ProjectCMainMenu` (`CnStyle.cs:11`, `CnMotion.cs:15`); если когда-либо введут asmdef по правилам проекта (руками `.asmdef` не пишем — отдельный план с одобрения), CN придётся выносить в свою сборку целиком, иначе крафт-код внутри мода станет причиной циклических `references`. Держать крафт-код внутри папки мода и не добавлять ссылок из `Assets/_Project` в CN (сейчас обратных ссылок ноль, §1.2).
2. **Два UIDocument / sortingOrder:** CN (200) поверх `CraftingWindow` (0) — переход в легаси-крафт только через `Hide()` CN (§5.2); иначе окно крафта визуально под вуалью и ввод заблокирован панелью priority 60.
3. **Серверная проверка дистанции:** удалённый «маркер» кликабелен быть не может (`CraftingServer.CheckDistance`); UI обязан честно показывать «подойди к станции» (паттерн зоны обменника `CnActions.cs:354-355`), а не открывать пустое окно.
4. **Floating origin:** позиции станций брать живьём на поллинге (как корабли, `CnDataFeed.cs:427-433,853`) или хранить `netId` и пересчитывать дистанцию в момент показа; мировые GameObject'ы из CN не создавать (прецедент падения транзакции ребейза — `CloudyNavigatorWindow.cs:127-133`); кэш `Vector3` между кадрами — только с конвертацией `runtime − CumulativeRebaseOffset` (образец `WorldAltitude.cs:7-8`; для XZ сверить API `GlobalMotionControlledRebaseSlice` перед использованием в дистанциях).
5. **Перечисление станций:** глобального клиентского реестра нет (§5.1) — перебор `SpawnedObjects`/`FindObjectsByType` на поллинге со стримингом сцен нужно держать редким (0.5–1 с) и кэшировать по `netId`; `CraftingWorld` звать из фида нельзя (server-only статика, на удалённом клиенте пуста, на хосте — протечёт серверное состояние в клиентский слой в обход паттерна `CnDataFeed`).
6. **Видимость знаний:** станции/рецепты вне загруженных сцен и вне `KnownRecipeIds` показывать по навыковой модели (каталог виден, известность — флаг), не выдумывая серверных полей; админского see-all для рецептов нет (§6).

---

## 8. Краткая сводка

- **Платформа:** CN = хост `CloudyNavigatorHost` (префаб в `BootstrapScene`, `[`, `UIManager` priority 60) → `CloudyNavigatorWindow` (дерево станция/лента/док/альтиметр + попапы) → `CnDataFeed` (read-only проекции, поллинг) и `CnActions` (единственная запись). Стиль: USS-токены + кодовая палитра `CnStyle`, шрифт SDF из `ProjectCMainMenuFonts` (не GameplayUiFont), одна подсказка `CnTip` на окно (140 мс, неинтерактивна), один слой движения `CnMotion` без своих таймеров.
- **«Карты мира» нет:** есть атлас связей (узлы фракция/человек/квест, фасеты-тогглы, поиск по имени, орбитальная раскладка) и цифровые позиции кораблей/игрока. Маркеры станций на гео-карте потребовали бы новой подсистемы.
- **Точки расширения для крафта:** `CnDataFeed.ReadCraftingStations` (проекция из `CraftingStation` по netId, поллинг 0.5–1 с) + `CnActions.OpenCraftingStation` (Hide CN → `CraftingWindow.Show/SwitchStation` + `RequestSubscribe`, только в радиусе) + новая попап-секция `CnPopups.Section.Craft`/`CnCraftPanel` (список станций, чипы по `StationType`, карточка-`CnTipCard` с иконкой конфига и рецептами; вход — роза течений). Знания рецептов — `RecipeKnowledgeClientState` по навыковой модели фида.
- **Объём интеграции (MVP):** ~700–1000 строк (6 файлов + 1 новый), ноль правок в `Assets/_Project`.
- **Риски:** sortingOrder/приоритет панелей при переходе в легаси-окно; серверный дистанс-гейт; отсутствие клиентского реестра станций; FO-кэши позиций (только живой поллинг, никаких мировых GameObject из CN); отсутствие asmdef как такового — сегодня циклов нет, но будущая сборка потребует выноса мода целиком.
