# Iterations

## 12 декабря 2026

## 14 декабря 2026

**Тикет:** T-UI22 S2 (Dialog fit-fix) — посадка «диалог + торговец» в экран (по скрину владельца).

- Диагноз: narrow-колонка <1500px (`dialog-narrow-workspace`) складывала диалог и лавку вертикально с `height:auto` — сумма не влазила по высоте, деталь товара и кнопка покупки уезжали под край экрана (внутренний скролл списка при auto-высоте панели не ограничивал высоту); `dialog-short` при этом считал % от shrink-to-fit workspace, а не от экрана, т.е. фактически не работал.
- Фикс: workspace всегда definite — `height:560px; max-height:88%` экрана, панели `height:100%`; ширина 1100–1500px — новый `dialog-fluid-workspace`: ряд сохраняется, workspace 96% (max 1460), панели сжимаются (flex-shrink, min-width диалог 290 / лавка+кузница 360 / контекст 230), поиск сжимается, имена/меты строк с ellipsis. <1100px — `dialog-stack-workspace`: колонка со скроллом, но лавка bounded 560px (деталь+«Купить» всегда в панели), диалог ужа́т (текст ≤140, опции ≤150), контекстная рамка скрыта. `dialog-short` (<660px) теперь сжимает списки/текст внутри definite-панелей.
- Проверка: компиляция 0 errors, USS без предупреждений (Console по DialogWindow пуст); визуал — NOT RUN агентом (Play Mode не запускался), проверка владельца: торговец на 1280×720 и в узком окне Game View — диалог и лавка рядом, деталь и «Купить» видны без скролла экрана.

## 13 декабря 2026

**Тикет:** T-UI22 S3 — CN-панели Market/Repair/Dialog/Craft/Bag/Skills/Rel приведены к эталону Quests/Ship.

- Общая фабрика `CnStyle.TagAction` (disabled-причина типсом и Fail по клику — одна семантика); четыре байт-в-байт копии Tag в Quests/Market/Repair/Craft удалены.
- Market (CN): motion больше не выбрасывается — Swap на ручной поиск/выбор; строки товаров/контрактов получили `cn-hit` (ПКМ по строке раньше закрывал попап как «пустое место»), иконки предметов и типс-карточки строк; деталь — карточка с HaloInner и лимитом 240px; hover отделён от selected.
- Repair (CN): motion подключён; корпус — бар с порогами цвета и пульсом CnHaloFx на реальной смене HP; модули — строки слот/имя/цена с типсами; выбранный класс унифицирован в `is-sel`.
- Dialog (CN): инлайн-стили заменены классами `.cn-dialog*` в USS (карточка квеста, заголовки, фракция/полоса репутации), эмодзи убраны, Swap при смене собеседника/шага.
- Craft (CN): motion оживлён, `cn-hit` и типс на строках рецептов, compact-стакинг колонок в узком попапе.
- Bag/Skills/Rel (CN): motion подключён в конструкторы; Swap на ручные смену фокуса/фильтра/сортировки, ветки навыков и вкладки атласа (граф при этом без изменений).
- Проверка: компиляция 0 CS errors; Bootstrap-direct — CN и все панели открываются без исключений, пустые состояния и стеклянные карточки деталей на скринах (`_shots/tui22_cn/`). Данные в строках, типсы при наведении и пульс корпуса — NOT RUN, проверка владельца в живой сессии (`[`).

**Тикет:** T-UI22 S2 (SkillTree USS) — палитра CN для обоих деревьев умений; кодовая часть отложена за параллельной T-CB20.

- Общий SkillTreeWindow.uss обоих окон: вуаль .94, призрачные кнопки (газ/опасность/лёд), узлы дерева в veil с семантикой состояний, мёртвый gap заменён марджинами, латунный скролл, фокусы/disabled.
- Код окон (fade, стекло, ScaleMode) не тронут: файлы заняты незакоммиченной параллельной работой T-CB20; в Bootstrap сейчас видна сломанная раскладка этого WIP, не USS. Конвертация PanelSettings откачена до их коммита, чтобы не мешать.
- Проверка: компиляция 0 CS errors (USS-only); визуал — NOT RUN до завершения T-CB20.

**Тикет:** T-UI22 S2 (ShipHud+QuestTracker) — подложка HUD, фикс кликов ShipHud, вуаль трекера.

- ShipHud: veil-подложка .72 с волосяной рамкой под колонками (контраст на ярком небе), корень всегда Ignore (полноширинный корень с Position перехватывал клики мира), fade-in .18с; PanelSettings Match .5. Визуал в Bootstrap не строится (нужен корабль) — NOT RUN, проверка владельца в кресле пилота.
- QuestTracker: вуаль .88 вместо зелёной рамки, выполненные цели газовым, призрачная кнопка «Скрыть», починены невалидные паддинги (молча отбрасывались), fade-in при появлении, кромка LiquidGlass; Match .5.
- Проверка: компиляция 0 CS errors; QuestTracker — Bootstrap-direct форсированный скрин (`_shots/tui22_hud/`).

**Тикет:** T-UI22 S2 (InventoryWheel) — полный проход TAB-колеса: вуаль, секторы в палитре CN, fade-in без срыва центрирования.

- Контейнер: вуаль .94, волосяная рамка, асимметричный радиус, стекло LiquidGlass.
- Секторы в veil-палитре: пустые приглушены, с предметами — газовая кромка, hover — лёд, выбранный — engaged+латунь (вместо салатовых/жёлтых заливок); центр тёмный с латунным счётчиком; sublist в veil с латунным заголовком.
- Кнопки действий призрачные (лёд/опасность/нейтрал) вместо сплошных; disabled .42, фокус-рамки.
- Появление fade+slide .2с с сохранением USS translate -50% по X; ScaleMode ConstantPhysical→ScaleWithScreenSize 1920×1080 Match .5.
- Проверка: компиляция 0 CS errors; Bootstrap-direct скриншоты (`_shots/tui22_wheel/`). Предметы в секторах с живым инвентарём — NOT RUN, проверка владельца по TAB в игре.

**Тикет:** T-UI22 S2 (ShipCargo) — полный проход грузового отсека: вуаль, призрачные кнопки, плейсхолдер «Пусто», fade.

- Панель: вуаль .94 + волосяная рамка + асимметричный радиус вместо solid-синего с ярко-синей обводкой; стекло LiquidGlass; кнопки действий призрачные (лёд/латунь), qty-ряд единым тёмным вместо красно-зелёно-синего; крестик закрытия — призрак опасности.
- Появление fade+slide с сохранением USS-центрирования панели (-50% по X): инлайн translate без процента срывал панель вбок — поймано и исправлено по скриншоту приёмки.
- Пустые списки трюма/инвентаря: плейсхолдер-строка «Пусто» источником списка (оверлей встроенный текст ListView не перекрывал надёжно); клик по плейсхолдеру гардится существующими проверками индексов.
- ScaleMode: ConstantPixel → ScaleWithScreenSize 1920×1080 Match .5 (px не пересчитывались).
- Проверка: компиляция 0 CS errors; Bootstrap-direct скриншоты (`_shots/tui22_cargo/`), Play остановлен до правок, сцена возвращена. Грузы с данными — NOT RUN, проверка владельца у корабля.

**Тикет:** T-UI22 S2 (Comm) — полный проход CommPanel: единый ScaleMode, палитра CN, fade-in, стекло.

- PanelSettings: ScaleWithScreenSize 1200×800 → 1920×1080 Match .5; USS пересчитан ×1.6 (физический размер на 1080p сохранён).
- Палитра CN оверрайдами: вуаль .94, асимметричный радиус, призрачные кнопки (primary лёд, secondary/close рамка, hail газ, scan лёд) вместо ярко-синих/зелёных заливок, единые рамки секций и карточек бортов (активная — газовая), латунные заголовки и скроллбар, ледяные фокусы, disabled .42.
- Появление: fade+slide .18с ease-out без scale (reduced — мгновенно); стекло LiquidGlass на панели рации.
- Проверка: компиляция 0 CS errors; Bootstrap-direct скриншот с принудительным показом (компонент временно отключён против автозакрытия без пилота в кресле, `_shots/tui22_comm/`); в редакторе панель обрезана по высоте вьюпорта, на 1080p влезает по числам. Живой эфир пилотов — NOT RUN, проверка владельца из кресла пилота (T).

**Тикет:** T-UI22 S2 (Chart) — обёртка карты в CN-вуали, пергамент карты сохранён.

- Рама: скрим .66, veil .96, волосяная рамка, асимметричный радиус 16/4, тень LiquidGlass, паддинг листа; шапка/подвал на вуали светлым текстом; карта и легенда — пергаментный лист внутри рамы (исключение по дизайну карты).
- Анимация открытия/закрытия fade+slide .22/.16 (reduced — мгновенно), фокус кнопки закрытия при открытии; PanelSettings Match .5.
- Проверка: компиляция 0 CS errors (поправлен тип IVisualElementScheduledItem); Bootstrap-direct скриншот (`_shots/tui22_chart/`). Карта с живыми данными (порты/метки в мире) — NOT RUN, проверка владельца в игре (M).

**Тикет:** T-UI22 S6+S7 — остатки CN, SkillTree-код, Customisation, финал: CN на P, легаси-P выключено; исправлен маппинг ScaleMode.

- SkillTree (код, после освобождения файлов параллельной T-CB20): стекло LiquidGlass, fade-in, фокус поиска, emoji в чипсах UXML убраны, PanelSettings → ScaleWithScreenSize 1920 Match .5. Визуал в Bootstrap по-прежнему развален их кодом (USS-правила корня не применяются в этом режиме — было до моих правок): NOT RUN.
- CN остатки: CnPopup.Close — fade через CnMotion.Close с гардом повторного Show; маркер альтиметра сглажен (Lerp .45/тик, сброс при потере высоты); HaloInner детали журнала; `--cn-ice` USS сведён к CnStyle.Ice `#98c8e1` (оттенки латуни оставлены ролями, зафиксировано в ноте); лампа двигателя glow уже работала по состоянию — правка не понадобилась.
- Customisation standalone: палитра CN оверрайдами + ScaleMode в стандарт.
- **ScaleMode correction:** enum PanelScaleMode — 1 это ConstantPhysicalSize, 2 это ScaleWithScreenSize (аудит №4 маппил наоборот). Esc-кластер/Comm (исходно Physical 72dpi) пересчитаны нетто ×1.33 и переведены в mode=2; InventoryWheel (исходно настоящий ScaleWithScreen 1200) — ×1.6 в mode=2; ShipCargo/SkillTree/Customisation (ConstantPixel) — mode=2 без пересчёта px; ShipHud/Chart оставлены ConstantPhysicalSize-исключениями (Match инертен). Esc-скриншот после фикса: панель снова проектного размера.
- **S7:** Cloud Navigator теперь на физической клавише P (CloudyNavigatorHotkey), легаси-окно персонажа на P выключено константой `LegacyCharacterWindowEnabled=false` в NetworkPlayer (код не удалён), подпись в шапке CN — «P / Esc В игру».
- Проверка: компиляция 0 CS errors; Bootstrap-direct финальные скрины CN (легенда P) и Esc после фикса масштаба (`_shots/tui22_final/`). Полный проход с живыми данными и проверка P→CN в игре — за владельцем (чек-лист в T-UI22 §6).

**Тикет:** T-UI22 S2 (EscMenu+настройки) — полный проход Esc-кластера: единый ScaleMode 1920, палитра CN, стекло, фокус, PCMM-выход.

- ScaleMode унифицирован по решению владельца: PanelSettings Esc/Keybindings/Rebind/SkillBinding → ScaleWithScreenSize 1920×1080 Match .5; все пять USS кластера пересчитаны ×1.6 (физический размер на 1080p сохранён), инлайн-px в коде кластера ×1.6 вручную.
- Палитра CN оверрайдами поверх легаси: вуаль .94, волосяные рамки, призрачные кнопки (danger-пара «Выход» отдельной рамкой), латунные слайдеры/скроллбары, газовые тогглы, дропдауны в veil, embedded-бинды и standalone Keybindings в одном языке (scoped-фикс дубля `.kb-action-btn`), RebindPrompt — стеклянная модалка с fade-in, SkillBinding — вуаль-окно и модалка навыка.
- Стекло от LiquidGlass на Esc/Keybindings/SkillBinding/Rebind. Фокус первой кнопки корня и первого контрола каждого подэкрана EscMenu.
- «В МЕНЮ»: OnReturnedToMainMenu показывает живой PCMM-хост напрямую (поиск по имени типа), легаси MainMenuWindow остался только фолбэком.
- Проверка: компиляция 0 CS errors; Bootstrap-direct скриншоты корня и страницы «Геймплей» (`_shots/tui22_esc/`), Play остановлен до правок (следующая сессия), сцена возвращена.

**Тикет:** T-UI22 S2 (Craft) — полный визуальный проход Craft standalone: стекло оверлеев, без zoom, narrow-складка, без emoji.

- Панель и оверлеи (карточка предмета, цепочка, типсы): вуаль .94-.95 + асимметричный радиус, внутренние кромки от LiquidGlass; инлайн-фон карточки предмета заменён на USS-вуаль.
- CTA призрачные (латунь/газ рамками вместо сплошных заливок); scale-zoom открытия .975→1 удалён (остались opacity + slide 16px; reduced мгновенно — с S1).
- Адаптив: минимум клампа панели 900→320 (+высота 584→420), класс `crafting-narrow` при ширине <1100 — три колонки в одну со скроллом (раньше центр давился). Фокус поиска при открытии, видимые `:focus`/`:disabled`, единая disabled-альфа .42 у старта вместо инлайн .55.
- Emoji вычищены из UXML, кода (кнопки, footer-сообщения, подсказки, статы оружия, мешок ингредиентов, 🧠 INT) и RU/EN-таблиц; семантика ошибок/успеха осталась цветом.
- Проверка: компиляция 0 CS errors; Bootstrap-direct скриншоты (`_shots/tui22_craft/`), resolvedStyle: панель 1280×818, колонки 288+662+280. Рецепты/цепочка с данными станции — NOT RUN, проверка владельца у крафт-стола.

**Тикет:** T-UI22 S2 (Dialog) — полный визуальный проход Dialog standalone: стекло, адаптив по экрану, фокус, без emoji.

- Панели диалога/торговца/кузнеца/контекста: вуаль .93, асимметричный радиус 16/4, тень главной панели и внутренние кромки от LiquidGlass (как CN-попап).
- Адаптив по реальному экрану (GeometryChanged корня): <1500px — `dialog-narrow-workspace`, одна колонка со скроллом (раньше фикс 800+640 уезжал за край на 1280); <660px высоты — `dialog-short` (панели не выше экрана, текст сжимается). По скриншоту Bootstrap-приёмки нашёлся коллапс %-ширины от shrink-to-fit контейнера — ширина перенесена на workspace.
- Фокус: первая доступная опция получает программный фокус при каждом шаге диалога; USS `:focus` ледяной рамкой и `:disabled` у всех кнопок диалога/торговца/кузнеца; фокус поисковых полей.
- Без emoji: вычищены из UXML (имя NPC, переключатель услуг, лавка/кузница, статы, вкладки, поиск, оплата), из кодовых строк (отношение, замки, кредиты, репутация, тиры, оплата, превью) и из RU/EN-таблиц (💬🛒🎒🔒🔍📦❤⚒). Отношение NPC — числом со знаком и цветом по знаку вместо сердца.
- Проверка: компиляция 0 CS errors; Bootstrap-direct скриншоты диалога на широком и узком экране (`_shots/tui22_dialog/`), Play остановлен до правок, сцена возвращена. Торговец/кузница с живыми данными в Bootstrap не видны (нет сессии) — NOT RUN, проверка владельца в живом диалоге с NPC.

**Тикет:** T-UI22 S2 (первые окна) — LiquidGlass-хелпер; полные визуальные проходы Market и Repair standalone.

- Заведён `ProjectC.UI.LiquidGlass` (свои запечённые рампы тени/внутренней кромки, без зависимости от Aura-модов): внешняя тень + кромка для окон с overflow visible, только кромка — для Repair с overflow hidden.
- Market: вуаль .94 и асимметричный радиус, призрачные action-кнопки (семантика цветом рамки/текста вместо сплошных зелёно-синих заливок), qty-ряд — единые тёмные пилюли MIN/±/MAX и тёмный чип значения (были розовые/зелёные/синие инлайн-стили в `StyleQty*` и белое поле), контракты с ellipsis вместо жёсткой обрезки, ship-selector в veil, свои empty-оверлеи «Пусто» в обменнике вместо встроенного «List is empty» (ListView рисует его не элементом — перекрыт непрозрачным оверлеем; порядок отрисовки проверен красным тестом в Play).
- Repair: вуаль .93 + внутренняя кромка, призрачные кнопки действий, стрелки камеры — монохромные ◄►▲▼ в тёмных рамках (были синие emoji), палитра краски с единой рамкой без сдвига на hover, фокус поиска ледяной рамкой. Emoji вычищены из UXML, кодовых фолбэков и RU/EN-таблиц локализации (заголовок, Починить/Вызвать/Покрасить, кредиты, слоты дропдауна).
- Проверка: компиляция 0 CS errors; Play-приёмка Bootstrap-direct по предложению владельца (окна на фоне главного меню за секунды, без загрузки мира; остановлен до правок, сцена возвращена, скриншоты `_shots/tui22_s2/`). Игровые данные в окнах (товары, контракты, корабль) — NOT RUN, финальная проверка владельца в живой сессии.

**Тикет:** T-UI22 S1 (срез 2) — фокус-гард всех хоткеев, живой reduced-motion, звук ошибок, таблица sorting. S1 закрыт.

- Единый `UIManager.IsAnyTextInputFocused()` (UITK focusController + uGUI) подключён в NetworkPlayer (P/M + добавлен отсутствовавший гард у T/CommPanel) и в хоткей CN `[` — раньше буква в UITK-поиске закрывала навигатор, а M/P-гард покрывал только 2 поля.
- Reduced-motion: тумблер в EscMenu уже был (`SettingsManager.ReduceMotion`), но UI сидел на мёртвом отдельном ключе CnMotion (`SetReduced` никто не звал). Заведён `ProjectC.UI.UiMotion` — источник правды SettingsManager + зеркало в CN-ключ; CnMotion переведён на живой геттер. Подключены потребители: Craft (in/out без анимации), EscMenu stagger, CloudToastView, Dialog typewriter (текст сразу).
- Звук: маркер `cn-hit` добавлен в `FindUiToolkitInteractive` (CN-элементы с ClickEvent больше не тихие); `PlayError()` подключён в `CnPopup.Signal` и Market `SetMessage(isError)` — раньше не вызывался нигде в проекте.
- Sorting по таблице в ассетах PanelSettings: окна 100, промпты 300 (Keybindings/SkillBinding/Rebind), QuestTracker 40; runtime-оверрайды ShipCargo/Repair/Comm подняты 10→100. CN 200, Chart 100, ShipHud 50, ShipKey/Meta 900, legacy P — без изменений.
- Проверка: компиляция 0 CS errors (поправлены 2 ошибки в новом коде гарда); Play Mode — гард False→True→False на живом TextField, мост reduced-motion (нашёлся баг зеркала при отсутствующем ключе, починен HasKey-проверкой, перепроверен CNkey=1), sorting ассетов по всем 27 UIDocument в Play совпал с таблицей. Play остановлен до правок, сцена возвращена, скриншоты `_shots/tui22_s1b/`.

**Тикет:** T-UI22 S1 (срез 1) — утечки стека UIManager закрыты, курсор владеет только стек.

- `KeybindingsWindow.SetOpen(false)` не имел ветки закрытия: панель оставалась в стеке навсегда. `EscMenuWindow.Hide` не звал `ClosePanel` — `IsGameplayInputBlocked` залипал при закрытом меню. `SkillBindingWindow` регистрировался без `onClose` — Esc стека лочил курсор поверх видимого окна. Все три пути теперь снимают панель (`IsPanelOpen`-гард + `ClosePanel`), у SkillBinding добавлен колбэк.
- Прямые установки курсора в EscMenu/SkillBinding убраны; `UIManager.ClosePanel` не лочит курсор поверх внешних окон (Craft/Comm/Chart…) и legacy P.
- Проверка: компиляция 0 CS errors; Play Mode программная приёмка — после Hide всех трёх окон `IsPanelOpen=False`, `IsGameplayInputBlocked=False`; скриншоты базы «до» (CN-эталон и EscMenu под вуалью CN — sorting 0 против 200) в `_shots/tui22_baseline/`, Esc после среза — `_shots/tui22_s1/`. Play остановлен до правок, сцена редактора возвращена в WorldScene_0_0.
- Осталось в S1: единый фокус-гард хоткеев, reduced-motion тумблер+провайдер, `cn-hit` в маркеры звука, `PlayError` на Fail.

**Тикет:** T-UI22 — аудит всех UI-инстансов и дизайн единого Liquid Cloud стиля (этап S0).

- Четыре параллельных аудита (все — muse-ember-1.1-free#max): CN-внутренности, UITK-окна вне CN, HUD/uGUI/UIv2, сквозной UX/адаптив. Главный вывод: настоящего backdrop-blur в UITK нет нигде (включая CN/PCMM) — «стекло» проекта = гамма-вуаль (Linear-коррекция `ProjectCMainMenuGamma`) + запечённые halo-рампы `CnRamps` + `CnMotion`.
- CN market/repair отстают P0: motion выброшен/отброшен в конструкторах панелей, у рынка строки без `cn-hit` (ПКМ закрывает попап), нет типсов/иконок строк, деталь плоская; в ремонте корпус текстом вместо бара. Внутри CN диалог целиком вне USS (инлайн-стили) — P0.
- Standalone: EscMenu — главный должник (старая синяя палитра, фикс 480×440, панель 1200×800); Chart (M) — P0 обёртка в CN-вуаль (карта-пергамент остаётся исключением); Dialog standalone — P0 адаптив по ширине (фикс 800+640 уезжает за край).
- Инфраструктура P0: утечки стека UIManager у Keybindings/EscMenu/SkillBinding, две системы Esc, фокус-гарды только на 2 полях, reduced-motion флаг мёртв (нет ни одного `SetReduced`), `PlayError` не вызывается нигде, PanelSettings — 3 ScaleMode на 28 ассетов и sorting ≠ Esc-порядку.
- Решения владельца: стекло доказанным способом CN без blur-спайка; шрифт не трогаем (GameplayUiFont у _Project, Inter у CN/PCMM); полируем обе поверхности дублей; ScaleMode унифицируем сразу (стандарт ScaleWithScreenSize 1920×1080 Match 0.5, перевод поокнно со скриншотами). Legacy P/CharacterWindow — excluded до финального этапа.
- Документация: `docs/dev/T-UI22_LIQUID_CLOUD_UNIFIED.md` (норма стиля, карта всех инстансов, этапы S1–S7 с визуальными приёмками). Код на этом этапе не менялся; Play Mode NOT RUN.

## 11 декабря 2026

**Тикет:** T-SOUND18 — «Сохранить пресет» печёт всё в билд-профиль; правки больше не слетают при перезаходе.

- Диагноз: цепочка Save → `AudioMixProfile.asset` (Resources) → `AudioMixDefaultsApplier` в релизе работала, но ползунок «Общая (AudioListener)» в профиль не попадал вообще (только PlayerPrefs): в свежем билде мастер был 1.0 вместо настроенных в F11 0.6453488. Плюс несохранённые правки жили только в полях тюнера и умирали при domain reload/выходе из Play Mode; «Сброс» не писал PlayerPrefs, поэтому следующий запуск снова поднимал старый пресет поверх профиля.
- Фикс: `AudioMixProfile.masterListenerVolume` (сентинел −1 для старых ассетов; в ассете запечено текущее значение 0.6453488), тюнер Load/Store профиля, апплаер ставит мастер из профиля только при отсутствии сохранённого пользователем (`SettingsManager.HasSavedMasterVolume`).
- Тюнер автосохраняет пресет игрока при закрытии F11 и в `OnDestroy`, если были правки (`_presetDirty`; «Сброс» помечает dirty, «Загрузить»/Save — сбрасывают). Кнопка «Сохранить пресет» — единственная пишет билд-профиль (в dev-билде честно предупреждает тостом «только игрок»).
- Апплаер: сброс `_directorApplied` при пересоздании `WorldAmbienceDirector`.
- Сознательно не пекутся: Mute эмбиента (сессионный A/B) и канальные громкости Esc (Music/SFX/Voice/UI) — пользовательские настройки `SettingsManager`.
- Проверка: компиляция 0 CS errors; в редакторе профиль отдаёт `masterListenerVolume = 0.6453488`. Play Mode в момент проверки запустил пользователь — агентом не останавливался; ручная проверка: F11 покрутить → остановить Play → снова Play — значения на месте; «Сохранить пресет» → ассет профиля обновился.
- Документация: `docs/dev/T-SOUND18_PRESET_BAKE.md`.

## 11 декабря 2026

**Тикет:** T-SOUND17 — звуки станций (пул `Prefabs/Stations`) в F11 «Город».

- Станционных аудио в `RuntimeAudioTuner` (F11) не было: громкости жили только в префабах (`[Header("Громкость (F11)")]` врал — `MasterVolume` на станциях никто не выставлял, а у мельниц/водонакопителей акценты его и не учитывали).
- В 9 классов (`WindTurbine/VeilFactory/AirPurifier/WaterPurifier/WaterStorage/SatelliteDish/CommTower/DockCrane/LifeSupport`Audio) добавлен статический `GlobalVolume` + реестр живых экземпляров по образцу `SteamworksAmbientAudio`: сеттер сразу переприменяет громкости играющих петель; fade-in петель пересчитывает цель каждый кадр; акценты умножаются на месте. Эффективная громкость = префабная × инстансный `MasterVolume` × `GlobalVolume`, дефолт 1 = прежнее поведение.
- F11, раздел «ГОРОД»: 9 ползунков «Станции: … ×» (0…2) + строка живых счётчиков по типам. Значения едут обычным путём: PlayerPrefs-пресет тюнера, «Сохранить пресет» пишет поля `station*Volume` в `AudioMixProfile`, в релизе их применяет `AudioMixDefaultsApplier`.
- Крафт-столы в F11 уже были (T-CRAFT-AUDIO01); у `ParomStation` своего звука нет; префабы станций не трогались.
- Проверка: компиляция 0 errors (консоль — только прежние предупреждения и шум MCP-моста), профиль в редакторе отдаёт все `station*Volume = 1`. Play Mode **NOT RUN** — за пользователем: F11 → «ГОРОД» → «Станции: мельницы ×» убавить к мельнице на слух.
- Документация: `docs/dev/T-SOUND17_STATION_AUDIO_F11.md`.

## 7 декабря 2026

**Тикет:** T-UI21 — тосты в языке Liquid Clouds.

- Все легаси-тосты (знания, квесты, добыча, крафт, отказ доступа) переведены на один конструктор `CloudToastView`: подложка `#0B1820`, волосяные рамки, латунная кромка, левый акцент 3 px, асимметричные радиусы 2/10/8/2, подпись капсом с разрядкой, значение справа и полоса прогресса. Акценты: Ice/Brass/Good/Warn/Danger.
- Нижняя «дорожка» `CloudToastLane` ставит одновременные тосты друг над другом от `bottom = 96 px` с зазором 8 px — раньше они перекрывались (48/72/80 px).
- Тексты подписей новые через `Loc.Get` с русским фолбэком; таблица локализации, сцены и префабы не менялись. Корневые имена тостов и скрытые `gathering-progress-bar` / `crafting-progress-bar` сохранены, diff-логика и тайминги прежние.
- Проверка: компиляция 0 errors. Play Mode **NOT RUN** — за пользователем; [сценарии](T-UI21_TOASTS.md#ручная-приёмка).

## 7 декабря 2026

**Тикет:** T-LOD01b — ревизия дистанционного куллинга руин.

- Факт по сцене: `WorldRoot_0_0/RuinsValleys` — 496 **прямых** детей (обломков), а не 60 хамлетов. Прежний `DetailDistanceCuller` группировал по детям корня, то есть делал 496 групп по одному рендереру, и лишь переключал `Renderer.enabled`: все 496 объектов оставались в графе сцены.
- Куллер переписан: детали кластеризуются в чанки по сетке `chunkSize` (300 м → ~180 чанков), дальние чанки отключаются `GameObject.SetActive(false)` и полностью уходят из списка рендеринг-кандидатов; расстояние считается до AABB чанка, а не до пивота.
- Найден и убран реальный CPU-баг: пока `RuinsValleys` не было в сцене (Bootstrap/меню), куллер каждые 0.5 с делал `FindObjectsByType<Transform>` по всей сцене. Теперь `GameObject.Find` по имени с backoff 0.5→8 с.
- Проверка расстояния не идёт, пока камера не проехала 20 м и пресет дальности не сменился (при простое — раз в 5 с); `detailCullDistance = 0` теперь означает «показывать всё», а не «оставить выключенным навсегда».
- FO: центры чанков хранятся в локальных координатах корня и пересчитываются через `TransformPoint` каждый чек — после ребейза bounds не устаревают.
- Метрики по YAML: 496 детей, 5 общих мешей по 19–24 вершины, 2 instanced-материала → память руин ничтожна; экономия здесь по CPU/рендеру, а не по мегабайтам.
- Проверка: компиляция 0 errors. Play Mode **NOT RUN** — за пользователем (F8/F9 + визуальная проверка дальности).
- Документация: `docs/world/terrain/README.md` (раздел куллинга).

## 7 декабря 2026

**Тикет:** T-VEIL01 — процедурная раскладка заводов VEIL в WorldScene_0_0.

- Префабы четырёх заводов (Mega/B/C/D) расставляются по низинам террейна детерминированно (сид в конфиге), без правок сцены и FO-каталога: контейнер `WorldRoot_0_0/RuntimeVeilFactories` создаётся в рантайме через `[RuntimeInitializeOnLoadMethod]`.
- Найден корневой баг: `TerrainData.GetInterpolatedHeight` у Terrain_0_0 возвращает константу ~530.8 м в любой точке, поэтому первый прогон дал 0 низин. Введён `VeilFactoryTerrainSampler` — билинейный сэмпл по `GetHeight`; им пользуются и рантайм, и editor-превью.
- Критерий площадки: низменность ≤1150 м, чаша со средним подъёмом 8 соседей ≥70 м и худшей стороной ≥0.45·70 м, уклон пятна ≤0.16, свободное место (OverlapSphere без TerrainCollider), интервал ≥6000 м, шанс 0.6. Посадка по нижней точке пятна (`sink` 0.55 м).
- Превью на настоящем TerrainData: **34 завода**, Y 808–1148, средняя глубина чаши 157 м, средний перепад пятна 10 м, варианты 10/9/9/6. CSV — `Temp/veil_sites_preview.csv`.
- Стриминг: в памяти до подхода только список площадок; префаб грузится `Resources.LoadAsync` на 1200 м, уничтожается за 1700 м, не больше 3 одновременно, через 30 с простоя — `Resources.UnloadUnusedAssets`. Для сравнения: `RuinsValleys` (496 объектов) запечены в сцену и грузятся всегда.
- Дым в мире перенастраивается на 900/780 м (в префабе было 190/165 м), тени сохранены, под пятно ставится бетонный цоколь из `M_VEIL_Steel_Soot` (рельеф иначе прорезал бы фасад).
- Меню: `8. Sync World Resources` (копии в Resources + конфиг с версией дефолтов, также перед билдом), `9. Preview World Sites (log)`.
- Проверка: компиляция 0 errors по изменённым скриптам, превью-раскладка прогнана. Play Mode **NOT RUN** — за пользователем.
- Документация: `docs/dev/T-VEIL01/WORLD_SPAWNING.md`, обновлён `REPORT.md`.

## 7 декабря 2026

**Тикет:** T-WINDMILL01 — ветряная мельница для электрогенерации (steampunk + dieselpunk).

- Blender-модель v3: 8-ярусная башня 22.2 м с ротором **32.6 м** и полной высотой **42.9 м**; кирпичный низ, клёпаный стальной верх, фахверк, галерея, поворотная корона, медный капот, машинный зал, пристройка, трансформатор и трубы. **33 170 трис**, топология чистая.
- Пересборка композиции: корпус — **одна связная компонента** из 954 островков (BVH-граф), висящих деталей нет; все накладки/заклёпки/поручни/трубы утоплены в несущие поверхности. Ротор не пересекает корпус ни на одном из 72 проверенных углов; статический редуктор-обтекатель и вал связывают ступицу с подшипником.
- Ротор и анемометр — отдельные объекты с пивотами на осях; корпус — один меш. FBX импортирован 1:1, материалы — процедурная палитра проекта плюс 5 вариантов `M_WIND_*`.
- Префаб `WindMill_Mega_01`: механика вращения (ротор **8.5 об/мин**, анемометр 120 об/мин), **10 BoxCollider**, 6 пространственных AudioSource.
- Звук: 3 петли (ротор/генератор/электрика) и 7 one-shot (3 скрипа, 2 стона, 2 реле), линейное затухание 2–95 м, группа Master/SFX.
- VFX разрядов: `WindTurbineLightningVfx` на префабе — 3 дуги пулом `LineRenderer` (ядро + свечение) с процедурной ломаной (17 точек) и одной вспышкой `Light` без теней; 16 зон (изоляторы трансформатора, зубчатое кольцо, подшипник, генератор, кабельный канал, выхлопные трубы), серия каждые 4–11 с, жизнь 0.10–0.22 с. Без VFX Graph и аллокаций; линии в локальном пространстве (floating origin safe).
- Проверка: standalone-компиляция изменённых C# 0 errors; prefab — renderers=3, tris=33170, colliders=10, материалы все назначены, клипы и источники на месте. Play Mode **NOT RUN** — за пользователем.
- Документация: `docs/dev/T-WINDMILL01/REPORT.md`, генератор `build_windmill_v3.py`, QA `qa_windmill_v3.py`.

## 5 декабря 2026

**Тикет:** T-MERCH-DIAG — NPC_PRIMUM_MERCHANTS / NPC_PRIMUM_BLACKSMITHS стояли на месте и не преследовали.

- Причина: 73 из 100 NPC стояли **под полом домов** (пол на 3.15–4.4 м выше ступней) в изолированных карманах навмеша размером 6–8 м, ещё 5 кузнецов были вообще вне меша. Второй причиной было агро Passive: 25% HP или 3 попадания за 60 с.
- Все 100 переставлены на ближайшую улицу того же уровня: `NavMesh.SamplePosition` + проверка «отсюда можно пройти ≥16 м». Поворот сохранён; 27 торговцев уже стояли на улице и не двигались. Сдвиг 3–5 м, дистанция между NPC и домами не менялась.
- FO-каталог перепечён после переноса: `stale=77`, `entries=239`, digest обновлён, проверка «всё чисто».
- `NpcSocialBrain.ExecuteWander`: цель блуждания берётся только с полным путём (`NavMeshPathStatus.PathComplete`) и дальше 1.2 м; на время блуждания `stoppingDistance` = 0.35 (раньше 2.25 при радиусе 3 м — агент считал цель достигнутой и не двигался). `NpcBrain.EnterChase/EnterAttack` возвращают боевую дистанцию (`attackRange * 0.9`).
- `_maxHitsPerMinute = 1` (per-instance) для всех 100 NPC: одно попадание переводит Passive в Chase.
- Корень в `Editor/Npc/MerchantHousePlacement.cs`: скрытые двери `PRIMUM_DOORS` стоят на уровне платформы (y≈2493.6), а пол дома выше на 3.1–4.4 м, поэтому `NavMesh.SamplePosition` от точки «3 м вглубь» цеплял подполье. Теперь торговец ставится у витрины со стороны улицы (`StorefrontOffset = 1.5`), проверка принимает и старую постановку; `VerifyPlacement` — 80/80, 0 вне NavMesh.
- Проверка редактора: 80/80 торговцев и 20/20 кузнецов на улице, 0 вне навмеша, все пары ≤25 м связаны полными путями, компиляция 0 errors. Play Mode **NOT RUN** — runtime-проверка за пользователем.
- Изменены: `WorldScene_0_0.unity`, `NpcBrain.cs`, `NpcSocialBrain.cs`, `MerchantHousePlacement.cs`, `GlobalMotionPilotSceneCatalog.asset`, `GlobalMotionPilotProfile.asset`.

## 4 декабря 2026

**Тикет:** T-UI20 — Cloudy Navigator: «Роза течений» и прямое управление.

- Семь подписанных курсов, выбор от центра жестом или нажатием, компактный список. Шапки реагируют на указатель изобарами, без дыма; обратная связь об операции видна внутри панели.
- Атлас подсвечивает конкретное ребро, показывает направление и имена; на узком поле карта, указатель и досье открываются по отдельности. Переносы добавлены в док, багаж, навыки, журнал, календарь и привязку стикеров. Игровые команды и форматы сохранения прежние.
- Компиляция и структурная проверка трёх размеров поля розы пройдены. Play Mode и визуальная приёмка **NOT RUN**; [сценарии](T-UI20_LIQUIDCLOUDS.md#приёмка-вручную).

**Тикет:** T-UI19 — Cloudy Navigator: бортовой атлас и визуальная переработка.

- Убрано измерение текста до подключения к панели — причина DPI-предупреждения. Атлас строит карту выбранной сущности и её прямых связей, с поиском, фильтрами, страницами и досье вместо общего полотна.
- Боевой и социальный графы разнесены; перекрёстные предпосылки доступны через досье. Обновлены навигация, станция, ленты, док, журнал, календарь, репутация и альтиметр.
- Изменено только представление Cloudy Navigator; игровые сервисы, сцены и меню на `P` не менялись.

**Проверено:** компиляция Unity без ошибок. **Не проверено:** Play Mode и визуальная приёмка; [чек-лист](T-UI19_CLOUDY_NAVIGATOR_ATLAS.md#приёмка-пользователем).

## 3 декабря 2026

**Тип:** T-WPN04 — оружие и гаджеты из decimated-арта

**Тема:** 53 модели `03_Weapons` + `04_Gadgets` (прогон T-WPN03a) превращены в пикапы.

**Что сделано:**
- 53 FBX: `globalScale = 100` (меш нормализован в 0.01), без `isReadable`.
- 53 материала URP/Lit из `*_Dec_BaseColor` и 53 visual-префаба (`-90° X`, равномерный масштаб под габарит класса).
- 51 `ItemData`: 33 `WeaponItemData` (8 семейств × 4 линии + стальной арбалет), 2 детали арбалета (Tech), 16 гаджетов.
- Иконки — существующие `Assets/Generated_Images/CL_F_*`, импортированы как Sprite 256, alpha, mips off.
- `ItemRegistry` дополнен append-only: id 2113…2163.

**Документация:** `docs/dev/WEAPON_GADGET_ITEMS_BUILD_REPORT.md`.

**Проверка:** `Tools/Project C/Weapons/Verify Weapon & Gadget Kits` — ok=53, problems=0; compile errors 0. Play Mode не запускался.

## 16 ноября 2026

**Тип:** MotionBricks — отказ от offline transition pack, переход к runtime

**Тема:** Зафиксировано, что baked-переходы не лучше исходного Animator и требуют сопоставимого объёма ручной отладки.

**Решение:**
- 22-переходный offline pack отклонён: 0/22 validator PASS, 9/22 foot slide ≤2, требуется speed/state coupling.
- Offline-направление остановлено; новые клипы/IK-полировка не производятся.
- Следующий этап — **T-MB06**: полноценный runtime-порт NVIDIA (engine + recorder + target generation + playback), затем замеры на host-client 1/2/4 игрока.
- Runtime-код в этом шаге не писался.

**Очистка:**
- удалены generated-артефакты `locomotion_*`, `official_*`, `walk_forward`, старые `walk_to_jog` (кроме tracked manifest), playtest controller, preview scene и `tmp_tmb04_*.bat`;
- `.gitignore` дополнен общими MotionBricks-правилами;
- baseline 12/12; `mode=0`.

**Документация:** `docs/world/MOTIONBRICK_animations/16_OFFLINE_REJECTED_RUNTIME_NEXT.md`, обновлены `15`, `HANDOFF`, `README`.

## 16 ноября 2026

**Тип:** MotionBricks locomotion transition pack v1 (manifest batch)

**Тема:** 22 перехода одним прогоном вместо поштучных клипов; продуктовая рамка — host-client co-op до 4 игроков.

**Что сделано:**
- Инвентаризован `PlayerAnimation.controller`: 8-направленные Walk/Run, 5 Sprint, Turn L/R уже есть — дубли cycling-клипов не генерировались.
- Manifest `batches/locomotion_v1.json`: 13 source clips, 22 transition jobs (Idle↔Walk 8 направлений, Walk↔Run, Run↔Sprint, Walk→Turn).
- `MotionBricksLocomotionSourceExporter` — batch-экспорт KL pose packs.
- `locomotion_pack.py` — inverse SOMA, target placement, официальный TensorRT batch, sidecar'ы для baker.
- Испечено 22 generic (91 curve) + 22 Humanoid (102 curve); contact 0.10–0.15 см, penetration ≤0.05; 9/22 foot slide ≤2 см.
- В Animator/controller/baseline ничего не внедрялось; visual pending.
- Добавлен безопасный preview на персонаже без Play Mode: сцена `MotionBricksTransitionPreview` + EditorWindow через `AnimationMode`.
- Добавлен обратимый WASD-стенд: runtime-копия `PlayerAnimation.controller` с clip-transition states, подмена только owner-игрока в Play Mode, оригинал не меняется.

**Файлы:**
- `Assets/_Project/Scripts/Editor/Animation/MotionBricksLocomotionSourceExporter.cs`
- `Assets/_Project/Scripts/Editor/Animation/MotionBricksTransitionPreviewWindow.cs`
- `Assets/_Project/Scripts/Editor/Animation/MotionBricksLocomotionPlaytestWindow.cs`
- `docs/world/MOTIONBRICK_animations/batches/locomotion_v1.json`
- `docs/world/MOTIONBRICK_animations/tools/locomotion_pack.py`
- `docs/world/MOTIONBRICK_animations/15_LOCOMOTION_TRANSITION_PACK_V1.md`
- `docs/dev/MOTIONBRICKS_LOCOMOTION_PACK_DESIGN.md`

**Проверено:** batch generation/bake, baseline. **Не проверено:** визуал пакета, Play Mode, runtime-порт. Следующий этап после visual — runtime NVIDIA + замеры для 4-player host-client.

## 16 ноября 2026

**Тип:** MotionBricks official vertical slice (без нового production-тикета)

**Тема:** Проверка официального TensorRT backend на собственном moving context и минимальный Unity import.

**Что сделано:**
- `MotionBricksOfficialSliceExporter` — Edit Mode экспорт KL `Walk01_Forward [RM]` → pose pack без изменения сцен/префабов/контроллера.
- `official_vertical_slice.py` — inverse SOMA retarget с roundtrip ≤2.4×10⁻⁶°, официальный `MotionBricksSOMAEngine`, A/B с `sa-inbetween`, raw-метрики.
- Контекст — 4 последовательных кадра движения, target — 4 кадра через 1.214 м; 6 токенов, endpoint correction.
- TensorRT: 18 кадров, **2.142 м/с**, yaw drift ~0; CPU backend совпал по траектории, max joint difference 13.3 мм / 2.6°.
- Unity: generic 91 curve - 2.142 м/с, 1.214 м по +Z; humanoid 102 curve без T-pose. Валидатор contact FAIL - намеренный `groundFeet:false`/root motion, не обратное движение.
- **Пользователь принял `OfficialWalk_Male_Humanoid.anim` визуально в Animation Window.**
- Baseline 12/12; settings `mode:0`; Play Mode не запускался.

**Файлы:**
- `Assets/_Project/Scripts/Editor/Animation/MotionBricksOfficialSliceExporter.cs`
- `docs/world/MOTIONBRICK_animations/tools/official_vertical_slice.py`
- `docs/world/MOTIONBRICK_animations/14_OFFICIAL_VERTICAL_SLICE.md`
- `docs/dev/MOTIONBRICKS_OFFICIAL_VERTICAL_SLICE_DESIGN.md`, `HANDOFF.md`, `README.md`

**Проверено:** официальный TensorRT, community CPU A/B, Unity Edit Mode bake/import, визуальная приёмка Humanoid-клипа в Animation Window. **Не проверено:** Play Mode, переходы, network/FO/equipment.

## 15 ноября 2026

**Тикет:** T-MB04c

**Тема:** Baked root motion внутри движения `NetworkPlayer` (bridge, один Move).

**Что сделано:**
- `MotionBricksLocomotionBridge` — реестр активных источников + `TryConsumeDisplacement(NetworkPlayer)`; гейт fail-closed, одноразовое чтение.
- `MotionBricksBakedRootMotion` на `NetworkPlayer` не вызывает `Move`, публикует displacement; `[DefaultExecutionOrder(-100)]`; `ConfigureForReview`.
- `NetworkPlayer.ProcessMovement` +11 строк: горизонталь кадра = baked displacement + платформа; вертикаль/гравитация сохранены; `_controller.Move` остался один.
- Review-меню: attach/root motion 2.00 м/с, замер поездки игрока, harness-лог `canDrivePlayer/bridgeSources`.
- Runtime (один прогон по разрешению): 33.126 м / 16.563 с = 2.00 м/с; Stop→стоп; body swap Female→Male с перепривязкой; 0 errors.
- Baseline `NetworkPlayer.cs` обновлён отдельным коммитом: `a9a89c46…` → `9cc44bf7…`; после — 12/12.

**Файлы:**
- `Assets/_Project/Scripts/Animation/MotionBricks/MotionBricksLocomotionBridge.cs`, `MotionBricksBakedRootMotion.cs`
- `Assets/_Project/Scripts/Player/NetworkPlayer.cs`
- `Assets/_Project/Scripts/Editor/Animation/MotionBricksReviewMenu.cs`
- `docs/world/MOTIONBRICK_animations/12_T-MB04C_ROOT_MOTION_IN_PLAYER.md`, `HANDOFF.md`, `README.md`, `11`, `BASELINE_MANIFEST.md`

**Проверено:** Play Mode (агент по разрешению); визуал T-pose/экипировки — за пользователем; 2 clients/F8-F9/каст — T-MB08; Play Mode сохранил позицию в `ShipPositions.json` (side effect).

## 15 ноября 2026

**Тикет:** T-MB03

**Тема:** MotionBricks baker без хардкода, batch/validation, pelvis IK, applyRootMotion guard.

**Что сделано:**
- `MotionBricksBakeJob` — discovery по диску (`<primitive>/<body>/<ClipBase>_30fps.f32` + `soma_bind.f32`), sidecar `.bake.config.json`, batch/validate/list.
- `MotionBricksBakeReport` — `*.bake.report.json` с SHA256, настройками, foot-IK-трассой, метриками, GUID.
- `MotionBricksFootIk` — `PelvisSmooth` (таз 15.7 → 11.7 см, hover 4 / penetration 1 / slide 1.82); self-test 4/4.
- `MotionBricksBakedPlayback` — `applyRootMotion` guard (6/6 self-test), body swap, SkillAnimationPlayer.
- `SaveClipInPlace`: GUID стабилен, ссылка `MB_Probe_Player._clip` жива; baseline 12/12.

**Файлы:**
- `Assets/_Project/Scripts/Editor/Animation/MotionBricksBakeJob.cs`, `MotionBricksBakeReport.cs`, `MotionBricksFootIk.cs`, `MotionBricksGuardSelfTest.cs`, `MotionBricksSpikeBaker.cs`, `MotionBricksClipValidator.cs`
- `Assets/_Project/Scripts/Animation/MotionBricks/MotionBricksBakedPlayback.cs`
- `docs/world/MOTIONBRICK_animations/11_T-MB03_BAKER_AND_GUARDS.md`, `HANDOFF.md`, `09`, `10`, baseline

**Проверено:** Edit Mode self-tests; Play Mode не запускался; оба текущих клипа FAIL по оси/асимметрии/развороту — контент, не пайплайн.

## 15 ноября 2026

**Тикет:** T-MB04b

**Тема:** MotionBricks root motion на probe, body swap и стенд приёмки.

**Что сделано:**
- Root motion: `MotionBricksBakedRootMotion` — `LateUpdate` для `HipsDelta`, ребind после `BodySwapped`, guard против второго `CharacterController.Move` (`NetworkPlayer`).
- Приёмка: probe едет 2.00 м/с (`30,42 м / 15,21 s`), `Stop`→baseline; body swap Male→Female→Male на живом игроке (1/1, без reflection); body swap при активном playback на probe (playback/hips перепривязаны, 18.8°/29.6°).
- Baseline 12/12; сцена после теста чистая, `git diff` по сцене пуст; compile 0 errors.
- Найдено: фактический игрок — `NetworkPlayer_GlobalPilot.prefab` (не в baseline); новое тело после свапа несёт `applyRootMotion=true`; root motion в `NetworkPlayer` не интегрирован.

**Файлы:**
- `Assets/_Project/Scripts/Animation/MotionBricks/MotionBricksBakedRootMotion.cs`, `MotionBricksBakedPlayback.cs`
- `Assets/_Project/Scripts/Editor/Animation/MotionBricksReviewMenu.cs`
- `docs/world/MOTIONBRICK_animations/10_T-MB04B_RUNTIME_HARNESS.md`, `HANDOFF.md`, `README.md`, `09_T-MB02_ANALYSIS_AND_NEXT.md`

**Проверено:** Play Mode (пользователь + один прогон агента по разрешению); 2 clients/F8-F9 от нуля/equipment — отложены в T-MB08.

## 15 ноября 2026

**Тикет:** T-MB02 / T-MB04a

**Тема:** MotionBricks: baked playback, retarget, KL walk, root motion; перенос кода/docs в main.

**Что сделано:**
- T-MB02: CPU-бейк SOMA → Humanoid `.anim`, `PlayableGraph` playback; ретаргет world-delta; baseline restore; Play Mode-приёмка пользователя.
- T-MB04a: рабочая ходьба — KL `HumanM@Walk01_Forward` (2.00 м/с); метрики foot slide 0.07/0.11 см/кадр, подъём 0.036 м, руки 23.7°; `MotionBricksBakedRootMotion` (ClipSpeed/HipsDelta, `_clipSpeed=0` по умолчанию, в сцену не подключён).
- Код/docs импортированы в main коммитом `934ecdf6`; `MotionBricksRuntimeSettings.asset` в main — `mode: 0` (Disabled). `feature/motionbricks` — backup; в ветке `mode: 1`.
- Docs: 07/08/09, HANDOFF/README/06/baseline обновлены; `check_baseline.ps1` получил `-SkipContent` для worktree.

**Файлы:**
- `Assets/_Project/Scripts/Animation/MotionBricks/MotionBricksBakedPlayback.cs`
- `Assets/_Project/Scripts/Animation/MotionBricks/MotionBricksBakedRootMotion.cs`
- `Assets/_Project/Scripts/Editor/Animation/MotionBricksSpikeBaker.cs`, `MotionBricksClipProbe.cs`, `MotionBricksClipValidator.cs`, `MotionBricksReviewMenu.cs`
- `docs/world/MOTIONBRICK_animations/07-09`, `HANDOFF.md`, `README.md`, `06_SAFE_ROLLOUT_AND_ROLLBACK.md`, `baseline/*`

**Проверено:** compile — no errors; baseline 10/10; Play Mode root motion **NOT RUN**; body swap — блокер (playback на пробе, applier на персонаже); 2 clients/F8/F9 — за пользователем.

## 15 ноября 2026

**Тикет:** T-MB01B

**Тема:** Безопасная интеграция MotionBricks: baseline-хэши, режимы/feature flag, откат, handoff.

**Что сделано:**
- `baseline_hashes.tsv` — SHA256 12 ключевых файлов (контроллеры, M/F override, `NetworkPlayer.prefab`, `Npc_Goblin`, `SkillAnimationPlayer`, `NpcBrain`, `Packages/*`).
- `check_baseline.ps1` — read-only проверка baseline (PASS 12/12 на текущем дереве).
- `06_SAFE_ROLLOUT_AND_ROLLBACK.md` — режимы `Disabled/BakedClips/NeuralExperimental`, feature flag, изоляция ассетов/кода, body swap, `PlayableGraph` вместо `CrossFade` произвольного клипа, уровни отката, тест-матрица.
- `HANDOFF.md` — саммари для следующего агента с абсолютными ссылками.
- Обновлены `README.md`, `02_PIPELINE.md`, `05_LOCAL_RESOURCES.md` (ссылки на 06/handoff/baseline).

**Файлы:**
- `docs/world/MOTIONBRICK_animations/baseline/BASELINE_MANIFEST.md`
- `docs/world/MOTIONBRICK_animations/baseline/baseline_hashes.tsv`
- `docs/world/MOTIONBRICK_animations/baseline/check_baseline.ps1`
- `docs/world/MOTIONBRICK_animations/06_SAFE_ROLLOUT_AND_ROLLBACK.md`
- `docs/world/MOTIONBRICK_animations/HANDOFF.md`
- `docs/world/MOTIONBRICK_animations/README.md`, `02_PIPELINE.md`, `05_LOCAL_RESOURCES.md`

**Проверено:** `check_baseline.ps1` — 12/12 OK; Play Mode не запускался.

## 15 ноября 2026

**Тикет:** T-MB01A

**Тема:** Offline-пакет MotionBricks для агента интеграции (без сети) + локальные ссылки в доках.

**Что сделано:**
- Скачан официальный `NVlabs/motionbricks` + Git LFS (ONNX SOMA/G1 FP32/FP16, sample motions, docs, tools) — ~2.3 GB code/artifacts.
- Скачаны SafeTensors SOMA/G1 с Hugging Face — ~1.47 GB; paper/agreement PDF; checksums SHA256.
- Скачаны community-референсы: `motionbricks-unity-bridge`, `sa-inbetween` (+ win-x64 releases), `Unity6_motionbricks_test`, `motion-bricks.cpp`.
- Скачаны Unity tarballs: Sentis 2.6.1 + Burst/Collections/Newtonsoft/App UI.
- Собраны окружения: официальный `uv`/TensorRT (Python 3.12) и CPU ONNX Runtime venv (Python 3.13); Python 3.12 и `uv.exe` забандлены в `tools\python312` и `tools\uv`.
- Проверки: официальный `generate_once.py` — PASS (RTX 3090, 26 + 50 кадров); CPU smoke-test — PASS (55–71 ms, `[1,64,366]`).
- Добавлен `docs/world/MOTIONBRICK_animations/05_LOCAL_RESOURCES.md`; в README/01/02/03/04 добавлены offline-ссылки на `C:\Projects\motion_bricks`.
**Файлы:**
- `docs/world/MOTIONBRICK_animations/05_LOCAL_RESOURCES.md` (новый)
- `docs/world/MOTIONBRICK_animations/README.md`, `01_RESEARCH.md`, `02_PIPELINE.md`, `03_ALTERNATIVES.md`, `04_SOURCES.md`
- `C:\Projects\motion_bricks\` (вне git: repo, models, community, unity, tools, papers, checksums)

**Проверено:** TensorRT `generate_once.py` PASS (26 + 50 кадров); CPU ONNX Runtime PASS (55–71 ms); `sa-inbetween` CLI `generate` PASS (50 frames) + `inspect` OK; Sentis import/Play Mode не запускались.

## 15 ноября 2026

**Тикет:** T-MB01  
**Тема:** Research NVIDIA MotionBricks — применимость к Project C, альтернативы и пайплайн интеграции.  
**Что сделано:**
- Прочитаны официальные paper/docs/ONNX-манифест/лицензии; разобрана архитектура (SOMA 30 joints, root/pose/decoder, Smart Primitives).
- Сделан статический аудит ONNX-графа: opset 17, 6993 узла, 434 initializer, 51 тип операторов; все типы есть в Sentis 2.6.1 (импорт не проверялся).
- Локальный CPU benchmark ONNX Runtime (i7-8700): 73–77 ms N=1, 146–157 ms N=4, 252–279 ms N=8 (random input, без качества).
- Сверен с текущим пайплайном проекта: Humanoid Avatar, `applyRootMotion=0`, `CharacterController`, NPC `NavMeshAgent`, `T-INP-08` Animation Events, FO-контракты.
- Решение: runtime-модель в MMO-клиент не тащить; применимо как offline baker + hybrid Smart Primitives; runtime neural — только experimental/feature flag.
**Файлы:**
- `docs/world/MOTIONBRICK_animations/README.md`
- `docs/world/MOTIONBRICK_animations/01_RESEARCH.md`
- `docs/world/MOTIONBRICK_animations/02_PIPELINE.md`
- `docs/world/MOTIONBRICK_animations/03_ALTERNATIVES.md`
- `docs/world/MOTIONBRICK_animations/04_SOURCES.md`

**Проверено:** статический аудит ONNX + CPU benchmark; Play Mode/Unity Sentis/официальный TensorRT не запускались (правило `dont-start-play`).

## 06 ноября 2026

**Тикет:** T-HOUSE01  
**Тема:** Нумерация домов Примума + discovery на карте (WorldScene_0_0).  
**Что сделано:** 
- `HouseMarker` (MonoBehaviour) — маркер дома/фермы для карты.
- `HouseDiscovery` + `HouseDiscoveryStore` — per-player список открытых домов (радиус 15 м), save/load, Floating Origin hook.
- `ChartWindow` — слой «Дома» (открытые) + «Фермы» (всегда).
- `HouseNumberingGenerator` (Editor, меню) — парсит `PRIMUM_DOORS`, группирует по дому, создаёт `HOUSE_SIGNS` (534 маркера с плавающим текстом).
- Документация: `docs/world/world_map/house_numbering/00_HOUSE_NUMBERING_DISCOVERY.md`.

**Файлы:**
- `Assets/_Project/Scripts/World/HouseMarker.cs`
- `Assets/_Project/Scripts/World/HouseDiscovery.cs`
- `Assets/_Project/Scripts/World/HouseDiscoveryStore.cs`
- `Assets/_Project/Scripts/UI/Chart/ChartWindow.cs`
- `Assets/_Project/Editor/HouseNumbering/HouseNumberingGenerator.cs`
- `Assets/_Project/Scenes/World/WorldScene_0_0.unity`

**Проверено:** Compile (MCP) — 0 ошибок. Play Mode — за пользователем.

## 05 ноября 2026

**Тикет:** T-CAM25
**Тема:** На высокой скорости (админ-бег/noclip) камера не успевает за персонажем и прыгает.
**Причина:** отставание складывалось из трёх слоёв, каждый ∝ скорости — задержка интерполяции цели (0.07 с) + лаг (0.15 с) + сглаживание позиции (0.04 с) = 12.5 м на 48 м/с. Плюс снап `Distance(lagTarget, target) > 10 м` на скорости срабатывал каждый кадр и **телепортировал** лаг-цель — визуально «прыгает».
**Что сделано:** секция `High Speed` в `SpringArmCamera`: `maxLagDistance` 2.5 м (потолок отставания по дистанции), снап только на телепорт по кадровому шагу цели, задержка интерполяции гасится к 25 м/с, сглаживание ужимается к 30 м/с до 25%, старый клэмп 10 м удалён.
**Замер:** 48 м/с — отставание 12.88 → 6.43 м (5.85 м из них — плечо), разброс шага камеры 3842 → 0 мм, снапов 9 → 0; 120 м/с — 71 снап → 0; 12 м/с — без изменений.
**Файлы:**
- `Assets/_Project/Scripts/Core/SpringArmCamera.cs`
- `docs/dev/T-CAM25_CAMERA_HIGH_SPEED.md` (новая нота), `docs/dev/tools/cam_highspeed_sim.js`
- `docs/Character/ThirdpersonCamera/CHANGELOG.md`

**Проверено:** Compile (MCP) — 0 ошибок, 0 предупреждений из файла. Play Mode — за пользователем.

## 05 ноября 2026

**Тикет:** T-PAROM-27
**Тема:** Паром «летит по прямой», а тросы провисают.
**Причина:** `EaseEnds` (T-PAROM-15) гасил провис у станций **долей 15% сегмента**. На сегментах 5–9.4 км (route 2 в `WorldScene_0_0`) это ~1.4 км почти прямой кабины, тогда как тросы рисуются по чистой синусоиде: на 472 м от станции трос ниже хорды на 32 м, кабина — на 8 м, т.е. **кабина на 24 м выше троса**.
**Что сделано:** гашение краёв теперь в метрах — новое поле `_sagEaseEndMeters` (дефолт 30 м), `EaseEnds(t, segLen)`. После фикса кабина и трос идут по одной кривой уже с 30 м от станции (разница < 1 мм), анти-рывок на стыке сохраняется (30 м при 9 м/с = 3.3 с входа).
**Файлы:**
- `Assets/_Project/Scripts/World/Parom/ParomRoute.cs`
- `docs/world/parom_road/02_PAROM_RIDE_POSTMORTEM.md` (§16)

**Проверено:** Compile (MCP) — 0 ошибок; профиль посчитан численно на реальных якорях сцены (до/после). Play Mode — за пользователем.

## 05 ноября 2026

**Тикет:** T-PAROM-26
**Тема:** Коллайдер палубы парома отстаёт от трансформа кабинки на шаг физики → микродрожь персонажа и камеры.
**Причина:** кабинка — кинематический `Rigidbody`, двигаемый трансформом; `Physics.autoSyncTransforms` выключен, PhysX видит новую позицию только на шаге физики (при 9 м/с расхождение до 0.18 м). Carry ведёт персонажа по свежему трансформу, а `CharacterController` резолвит по старому коллайдеру → прижим/выталкивание каждый кадр.
**Что сделано:** `Physics.SyncTransforms()` в конце `ParomRoute.ApplyTrolley` (флаг `_syncPhysicsOnMove`, дефолт вкл) — керри и физика видят одну палубу в одном кадре.
**Дополнительно:** `SpringArmCamera.ProbePlatform` берёт `CharacterController` цели приоритетно (раньше `GetComponentInChildren<Collider>()` мог вернуть коллайдер снаряжения → зонд платформы уходил не туда и `platformFollow` молча не включался).
**Файлы:**
- `Assets/_Project/Scripts/World/Parom/ParomRoute.cs`
- `Assets/_Project/Scripts/Core/SpringArmCamera.cs`
- `docs/world/parom_road/02_PAROM_RIDE_POSTMORTEM.md` (§15)

**Проверено:** Compile (MCP) — 0 ошибок. Play Mode — за пользователем.

## 05 ноября 2026

**Тикет:** T-CAM24
**Тема:** Пробник дрожи камеры + фикс сломанного зума в префабе `ThirdPersonCamera`.
**Найдено:** в префабе `zoomStepPercent: 50` при коде T-CAM21, который ждёт долю (0.2 = +20%/щелчок). Один щелчок колеса уводил камеру в 0.5 м (внутрь персонажа) или 50 м — на движущемся пароме читается как «камеру мотает». Исправлено через редактор (`SerializedObject`): `zoomStepPercent 50→0.2`, `zoomChaseSpeed 50→8` (код-дефолты).
**Добавлено:** `debugJitterProbe` (секция Diagnostics, выкл) — раз в секунду строка `[CAM-JITTER]` с `targetStepMax / camStepMax / dist spread / platStepMax / dtMax / hitches / follow / colliding`. По ней однозначно видно: дрожит источник (позиция персонажа) или камера (фильтр/коллизия). Поведение не меняет.
**Файлы:**
- `Assets/_Project/Scripts/Core/SpringArmCamera.cs`
- `Assets/_Project/Prefabs/ThirdPersonCamera.prefab`
- `docs/dev/T-CAM24_CAMERA_JITTER_PROBE.md` (новая нота)

**Проверено:** Compile (MCP) — 0 ошибок. Play Mode — за пользователем.

## 05 ноября 2026

**Тикет:** T-PAROM-25
**Тема:** Паром на клиенте едет ступеньками сетевых тиков — камера «не успевает» и дёргается.
**Причина:** `ParomRoute.Update()` у клиента брал `s = _netS.Value` напрямую. `NetworkVariable` приходит тиками (30 Гц): 33 мс стоит, потом прыжок 0.15–0.3 м (9 м/с). Кабинку телепортирует трансформом, персонаж наследует через `ApplyPlatformCarry` (дельта трансформа), камера идёт за персонажем — ступенька в мире, а не в камере. Поэтому T-CAM22/T-CAM23 (фильтры камеры) её убрать не могли.
**Что сделано:** `SampleClientProgress()` — snapshot-интерполятор в источнике: история `(time, _netS.Value)`, рендер на `now − _clientInterpDelay` (0.07 с ≥ 1 тика), `_clientInterpSnapDistance` 25 м (restore/телепорт — сброс истории). Сервер и оффлайн-превью не затронуты. Камера T-CAM23 едет с уже гладкой платформой.
**Файлы:**
- `Assets/_Project/Scripts/World/Parom/ParomRoute.cs`
- `docs/world/parom_road/02_PAROM_RIDE_POSTMORTEM.md` (§14)

**Проверено:**
- Compile (MCP): 0 ошибок.
- Play Mode / ручная проверка — за пользователем. Клиент: кабинка/персонаж/камера едут плавно; хост: без изменений.

## 05 ноября 2026

**Тикет:** T-CAM23
**Тема:** SpringArm на пароме: камера едет с платформой 1:1, паром больше не надо «догонять».
**Причина:** позиция персонажа на палубе = движение платформы (9 м/с) + локальные микроколебания относительно палубы (палуба-физика отстаёт от трансформа кинематика, кэп/остаток вертикали carry T-PAROM-14/16, прижим CharacterController). Лаг спринг-арма применялся к сумме, а `dynamicLag` по этой же сумме укорачивал лаг до 0.045 с — сглаживание выключалось там, где нужнее.
**Что сделано:** секция `Moving Platform` в `SpringArmCamera` — зонд платформы под целью (коллайдер с Rigidbody) + кадровое смещение платформы прибавляется ко всему мировому состоянию рига (`transform`, `_lagTargetPos`, `_smoothLookPos`, collision-точки, история сэмплов цели). Лаг применяется только к локальному остатку; `_platformLocalVelocity` (по палубе) идёт в dynamic lag / vert-boost. Защиты: `platformGraceTime` (фликер зонда), `platformMoveLatch` (тики клиента), `platformMaxDelta` (restore/rebase). При follow задержка сэмпла T-CAM22 не используется.
**Файлы:**
- `Assets/_Project/Scripts/Core/SpringArmCamera.cs`
- `docs/dev/T-CAM23_CAMERA_PLATFORM_FOLLOW.md` (новая нота)
- `docs/Character/ThirdpersonCamera/CHANGELOG.md`

**Проверено:**
- Compile (MCP): 0 ошибок (только предсуществующие CS0618-варнинги).
- Play Mode / ручная проверка — за пользователем (агент Play Mode не запускает). Шаги — в §5 ноты.

## 05 ноября 2026

**Тикет:** T-CAM22
**Тема:** SpringArm дёргается на движущейся платформе (паром) — персонаж ровно, камеру мотает.
**Причина:** (1) на клиенте кабинку двигает `NetworkVariable<float> _netS` тиком сети (30 Гц) → позиция цели ступенчатая; `UpdateLag` считал скорость как остаток пружины (`0↔18 м/с` каждый тик) → дребезг `dynamicLag`/`vertBoost` + каскад exp-фильтров; (2) anti-pop держал точку в мировых координатах — на 9 м/с она уезжает от игрока, а stale-guard 0.35 м истекает за 40 мс → камера прыгала между стеной и свободной позицией каждый кадр.
**Что сделано:** лаг читает интерполированный по истории сэмпл цели (`targetSignalInterpolation`, `targetSignalDelay` 0.07 с ≥ 1 тика); скорость цели — по сглаженному сэмплу, а не по остатку пружины; anti-pop держится относительно цели (`antiPopFollowTarget`) и только окном по времени. Ship-режим — без задержки. FO-контракт: история едет в `TryApplyGlobalMotionCameraTranslation`, сбрасывается на restore, новые точки в finite-check.
**Файлы:**
- `Assets/_Project/Scripts/Core/SpringArmCamera.cs`
- `docs/dev/T-CAM22_CAMERA_MOVING_PLATFORM.md` (новая нота)
- `docs/Character/ThirdpersonCamera/CHANGELOG.md`

**Проверено:**
- Compile (MCP): 0 ошибок компиляции.
- Play Mode / ручная проверка — за пользователем (агент Play Mode не запускает). Шаги — в §5 ноты.

## 05 ноября 2026

**Тикет:** T-PAROM-24
**Тема:** Отладочный предвизуал кабинки на станциях — чтобы настраивать высоту точек маршрута и строить платформы посадки.
**Что сделано:** в инспекторе `ParomRoute` блок «Предвизуал кабинки (отладка)»: кнопка «👁 Показать префаб на станциях (пересоздать)» ставит инстансы `Trolley Prefab` на каждую станцию в игровой позиции (`якорь + Cabin Hang Depth`, yaw вдоль сегмента), повторное нажатие пересоздаёт; «Убрать предвизуал» удаляет. Дублируется пунктами меню `ProjectC → Ships → Parom (Ferry) → Предвизуал … (Selection)`.
**Безопасность:** превью — дети `__ParomPreview` с `HideFlags.DontSave` (в сцену/билд не попадают, сцена не dirty), коллайдеры выключены, `ParomTrolley` не добавляется (рантайм не подхватит). В Console печатаются `y` якоря, `y` кабинки и точка посадки (верх BoxCollider + 0.3).
**Файлы:**
- `Assets/_Project/Scripts/World/Parom/Editor/ParomRoutePreview.cs` (новый)
- `Assets/_Project/Scripts/World/Parom/Editor/ParomRouteEditor.cs`
- `docs/world/parom_road/00_PAROM_DESIGN.md`

**Проверено:** на `WorldScene_0_0` / `ParomRoute_01` — создались 2 превью (start/end), повторное нажатие даёт те же 2 (без дублей), `Clear` удаляет, сцена остаётся не dirty; компиляция 0 ошибок.

## 05 ноября 2026

**Тикет:** T-PAROM-23
**Тема:** `Trolley Prefab` игнорировался — на маршруте оставалась кубическая заглушка.
**Причина:** `ParomRoute.EnsureTrolley()` сначала подхватывал любого ребёнка с `ParomTrolley` и выходил, не глядя на `_trolleyPrefab`. В `WorldScene_0_0` такая заглушка запечена у `ParomRoute_01` и `ParomRoute_02`: `Box_cargo_Parom` (built-in Cube, scale 3.58×1.41×7.71, материал `M_PC_Concrete`, kinematic Rigidbody, BoxCollider) — отсюда «просто куб блок с материалом» в Play.
**Исправление:** поле `Trolley Prefab` теперь в приоритете — если оно непустое, запечённая кабинка-ребёнок отключается и удаляется в `Awake` (+ warning в консоль); запечённая используется только при пустом поле. `ParomRouteEditor` предупреждает о таком дубле.
**Изменённые файлы:**
- `Assets/_Project/Scripts/World/Parom/ParomRoute.cs`
- `Assets/_Project/Scripts/World/Parom/Editor/ParomRouteEditor.cs`
- `docs/world/parom_road/00_PAROM_DESIGN.md`

**Проверки:**
- Compile (MCP): 0 ошибок компиляции.
- Play Mode / визуал: за пользователем (агент Play Mode не запускает).

## Материалы от 04 октября 2026

**Тикет:** T-STEELV2
**Задача:** Сделать сталь v2 нодовым Shader Graph (рядом с `Steel.shadergraph`): процедурные потёртости на гранях через шум, ржавчина через шум и переходные состояния; создать материал и назначить граф-шейдер.
**Результат:** Создан `Steel_v2.shadergraph` (`Shader Graphs/Steel_v2`). Ядро шума — **Custom Function `ProceduralSteelNoise`** (object-space **3D** fbm 3 октавы + Voronoi 27 ячеек + domain warp) — корректный шум на всех 6 гранях (без растяжения 2D UV-нод) и с хаосом; остальное — ноды (маски worn/transition/rust, кромочная маска, цвета, металлик/гладкость). **18 параметров выведены в Blackboard** (4 цвета, Metallic/Smoothness/Rust/Worn Smoothness, Noise Scale/Detail/Cell/Warp/Seed, Rust Amount/Threshold, Transition Threshold, Wear Amount, Edge Width); граф 68 связей. Материал `M_PC_Steel_v2.mat` с дефолтами.
**Изменённые файлы:**
- `Assets/_Project/Materials/Steel/Steel_v2.shadergraph` (+ `.meta`)
- `Assets/_Project/Materials/Steel/M_PC_Steel_v2.mat` (+ `.meta`)
- `Assets/_Project/Shaders/ProceduralSteelNoise.hlsl`
- `docs/Materials/SteelGraphV2/README.md`
- `docs/Materials/README.md`

**Проверки:**
- Импорт через anklebreaker MCP: шейдер `supported=True`, `ShaderHasError=false`, 0 warnings.
- Visual и F8/F9 — NOT RUN (агент Play Mode и скриншоты не делает), за пользователем.
- Свойства материала выведены в инспектор (18 шт.): заданы в ассете графа, Property-ноды подключены через graph-инструменты (сам Blackboard инструмент создавать не умеет).
- Исправлен баг первой сборки: цветовые Vector4-ноды были сдвинуты на компонент (X=0) → материал отдавал зелёный; заменены на Property-ноды с корректными дефолтами.
- Ядро шума переведено с 2D Noise-нод на Custom Function 3D (fbm+Voronoi+domain warp): устранено растяжение шума на 4 гранях куба и «ровность» паттерна; добавлены настройки шума (Scale/Detail/Cell/Warp/Seed).
- Устранены артефакты-«сетка/тайлы»: хеш без `sin` (Hoskins) + гладкий domain warp (интерполированный, не `floor`); ядро вынесено в `Assets/_Project/Shaders/ProceduralSteelNoise.hlsl` (Custom Function в режиме File → `#include`).

## Завершение от 25 августа 2026

**Тикет:** T-UI10
**Коммит:** `fd960e6a` — T-UI10: Добавить контекстные подсказки взаимодействия
**Задача:** Добавить контекстные подсказки взаимодействия для NPC и F-flow объектов без изменения существующей input/network логики и без повторной перестройки локализации.
**Результат:** Реализованы `Talk`/`Use` hints в runtime HUD; resolver работает owner-only и сохраняет приоритеты текущего `NetworkPlayer.Update`. Добавлены только `ui.interaction_hint.talk` и `ui.interaction_hint.use` через официальный Localization API.
**Изменённые файлы:**
- `Assets/_Project/Scripts/UI/ControlHintsUI.cs`
- `Assets/_Project/Scripts/Player/NetworkPlayer.cs`
- `Assets/_Project/Settings/Localization/UI_Table Shared Data.asset`
- `Assets/_Project/Settings/Localization/UI_Table_ru.asset`
- `Assets/_Project/Settings/Localization/UI_Table_en.asset`

**Проверки:**
- Unity compile check: `No compile errors`.
- `UI_Table Shared Data`: 421 → 423; существующие UI ID сохранены.
- `Static_Table`, `System_Table`, `Dialogue_Table`: без изменений и без rebuild.
- RU/EN lookup для обеих новых строк возвращает ожидаемые значения.
- Play Mode и screenshots подтверждены пользователем.

## Итерация от 15 августа 2026

**Задача:** Настройка первого квеста-гайда Onboarding alfa для проверки NPC, диалогов, квестовых стадий, локализации и выдачи ключа корабля.
**Коммит:** `f9eac76d7149ec33bd97c31fdb6a9bdc4cd1e275` — T-QST01: Добавлен первый квест-гайд Onboarding alfa
**Изменения:**
- Созданы QuestDefinition `onboarding_alfa`, NpcDefinition `OnboardingAlfa` и DialogTree `OnboardingAlfaDialog`.
- Onboarding alfa размещён на крыше `Ангар1 средняя часть.001` как экземпляр канонического NPC-префаба.
- Обновлён `MiraDefault`: маршрут через `RepairManager`, `MarketZone_Primium` и возвраты к Мира.
- Зарегистрированы новые NPC, диалог и квест в `QuestDatabase`.
- Добавлены русские и английские строки в `Dialogue_Table`.
- Исправлена выдача квестовых предметов с сохранением `ItemType`, включая `Key`.
- Серверный диалог теперь локализует текст реплик, имена NPC и варианты ответа.
- Проверка графов и компиляции пройдена без ошибок.

## Коррекция от 16 августа 2026

**Задача:** Перевести возвраты к перемещающейся Mira на `TalkToNpc` и обновить внутренний гайдлайн первого onboarding-квеста.
**Коммит:** `ddfa001c08bf184a4fa0df0e0f9817eb65f01e5b` — T-QST02: Исправлен возврат к Mira через TalkToNpc
**Изменения:**
- В `onboarding_alfa` этапы `return_from_repair` и `return_from_market` используют `TalkToNpc` с `mira_01` и `Mira.asset`.
- Статичные точки `RepairManager` и `MarketZone_Primium` оставлены на `ReachLocation`.
- Гайдлайн сохранён в `docs/dev/TESTS/first-auto-quest/README.md` и дополнен правилом выбора objective по типу цели.
- Статическая проверка Unity: `No compile errors`.

## Исправление от 16 августа 2026

**Задача:** Исправить выдачу квестового ключа корабля, уникальность ключей кораблей и runtime-загрузку ItemRegistry.
**Коммит:** `cae0591bf121a9578124b492d2d66f42a02a962c` — T-KEY01: Исправлена выдача ключей кораблей и runtime-регистрация
**Изменения:**
- Key-награды теперь передают уникальный `KeyRodInstance` игроку и сохраняют `instanceId` в инвентаре.
- Добавлена миграция legacy-слотов с `instanceId=0` и защита от неоднозначной привязки ключа к кораблю.
- `NPC_Ship_HeavyII_03` получил отдельный `Key_heavyII_ship`; `Key_light_ship` остался только у `Ship_Light_root`.
- `ItemRegistry.asset` перемещён в `Resources/Items/Data` и зарегистрирован новый ключ с ID 2012.
- Проверка Unity: `No compile errors`; статическая проверка ассетов пройдена.

## Исправление от 16 августа 2026

**Задача:** Исправить выход из сетевой игры в главное меню без перезагрузки BootstrapScene и сохранить позицию игрока при следующем `StartHost()`.
**Коммит:** `f208134d5dc9aa6019b89dd6cc838ce1b483fcc9` — T-PERSIST01: Исправить сохранение позиции при выходе в меню
**Изменения:**
- Убран возврат через повторную загрузку `BootstrapScene`; выход теперь останавливает NGO, сбрасывает `ClientSceneLoader` и показывает bootstrap-resident `MainMenuWindow`.
- Добавлено принудительное сохранение `ShipPositionServer.SaveNow()` до `NetworkManager.Shutdown()`, пока объекты игрока и кораблей ещё существуют.
- Сохранение игрока и кораблей вынесено в общий `SaveCurrentState()`, чтобы периодический и принудительный save использовали один поток данных.
- При каждом новом старте сервера сбрасываются `_restoreCompleted`, `PlayerPositionServer.DataLoaded` и старый кэш сохранённых игроков; ранняя запись до завершения restore блокируется.
- Исправлен сброс состояния потоковой загрузки мировых сцен и ожидание завершения teardown перед возвратом в меню.
- Добавлено предупреждение о остановке host-сервера в `ui.esc_menu.exit_confirm` для 9 локалей; обновлены `LocalizationTableRepair` и локализационные YAML-таблицы.
- Исправлены compile-проблемы с `Scene` namespace/type и неоднозначным `Cursor`.
- Изменённые скрипты: `NetworkManagerController.cs`, `ShipPositionServer.cs`, `PlayerPositionServer.cs`, `EscMenuWindow.cs`, `MainMenuWindow.cs`, `ClientSceneLoader.cs`.
- Изменённые данные локализации: `LocalizationTableRepair.cs`, `UI_Table_de/en/es/fr/hi/ja/pt/ru/zh.asset`.
- Проверка Unity: `No compile errors`; ручная проверка полного runtime-цикла выхода и повторного запуска хоста ожидает подтверждения пользователя.

## Исправление от 16 августа 2026

**Задача:** Исправить ситуацию, когда позиция игрока загружается из `ShipPositions.json`, но затем перезаписывается стандартным телепортом `ClientSceneLoader` или stale-состоянием предыдущего host-сеанса.
**Коммит:** `d409c0e4b44357df5baa1394c6fe7c404fbc656a` — T-PERSIST02: Исправить порядок восстановления позиции игрока
**Изменения:**
- Перед каждым новым `StartHost()`/`StartServer()` сбрасываются `_restoreCompleted`, `DataLoaded`, сохранённый список игроков и pending-состояние.
- `NetworkPlayer` теперь ждёт завершения полного restore кораблей и игроков, а не только загрузки списка игроков.
- `ClientSceneLoader` после загрузки стартовых сцен ждёт server restore и пропускает default spawn, если для текущего clientId найдена сохранённая позиция.
- Устранена гонка, подтверждённая логами: после корректного `Player 0 restored to position (39821.23, 2532.83, 39999.52)` выполнялся последующий `Teleport to (39999.50, 3000.00, 39999.50)`.
- Проверка Unity: `No compile errors`. Runtime-проверку после нового коммита необходимо повторить.

## Фича от 7 декабря 2026

**Задача:** Добавить процедурное воздухоочистительное сооружение с анимированными роторами/заслонками и ближним звуком.
**Тикет:** `T-AIRP01`
**Изменения:**
- В Blender собран слоистый Air Purifier Mega 15.4 × 12.45 × 17.1 м: приёмный ярус с сетками, кассеты фильтров, трубная обвязка, верхняя палуба, три турбины.
- FBX импортирован 1:1; корпус и 7 движимых мешей (3 ротора, 4 заслонки) пришли с пивотами из Blender.
- Собраны процедурные варианты `M_AIRP_Steel_Green` / `M_AIRP_Steel_Blue` из `M_PC_Steel_v2`; остальные слоты — существующая палитра `M_PC_*`.
- `AirPurifierMechanism` вращает роторы и качает заслонки, автоопределяя оси по bounds меша (FBX приходит с `-90° X` и scale 100).
- Сгенерированы 5 пространственных звуков (три петли + лязг заслонки + сброс давления), группа `Master/SFX`, линейное затухание 2–58 м.
- Префаб `Purifier_AirMega_01`: 8 рендереров, ~23 900 трис, 4 BoxCollider.
- Проверка Unity: `No compile errors`; меню `ProjectC/Stations/Air Purifier/3. Validate Prefab` — `Проверка пройдена`.

## Фича от 7 декабря 2026

**Задача:** Добавить многоярусное водоочистительное сооружение с градирнями, верхним ротором, заслонками, процедурными материалами и ближним звуком.
**Тикет:** `T-WTRP01`
**Изменения:**
- В Blender собран Water Purifier Mega 21.10 × 17.93 × 21.02 м: нижние трубные эстакады с насосами и вентилями, фильтровый зал, две градирни, верхняя палуба с кожухом турбины и главным ротором 9.66 м, два вспомогательных ротора.
- FBX импортирован 1:1; тело и 7 движимых мешей (3 ротора, 4 заслонки) пришли с пивотами из Blender. Добавлены 6 грязевых патрубков (2 верхних перелива с падением ~2 м) и 3 маркера пара/лужи.
- Собраны процедурные варианты `M_WTRP_Steel_Teal` / `M_WTRP_Steel_Deep` из `M_PC_Steel_v2`; остальные слоты — существующая палитра `M_PC_*`.
- `WaterPurifierMechanism` вращает главный ротор 42 rpm и Aux 330/-285 rpm, качает 4 заслонки с разными фазами; оси определяются по самым тонким bounds меша (FBX приходит с `-90° X` и scale 100).
- Сгенерированы 8 процедурных звуков: 4 бесшовные петли (вода, фильтры, турбины, пар) и 4 one-shot (2 клапана, сброс пара, хлопок заслонки), группа `Master/SFX`, 3D-линейное затухание 2–70 м.
- Префаб `Purifier_WaterMega_01`: 8 рендереров, ~37 220 трис, 9 BoxCollider, 9 FX-маркеров, 7 AudioSource.
- Вода реализована визуальными лентами без брызг: шейдер `ProjectC/WaterRibbon`, материал `M_WTRP_WaterRibbon`, две ленты на верхних переливах `FX_Outlet_Dirty_05/06` (18 вершин / 16 трис каждая), UV-прокрутка, без коллайдеров и частиц.
- Проверка Unity: `No compile errors`; меню `ProjectC/Stations/Water Purifier/4. Validate Prefab` — `Проверка пройдена`; `2. Verify Audio` — `OK: 8/8 клипов`. Play Mode не запускался (правило проекта).
- Отчёт и план визуальной воды: `docs/dev/T-WTRP01_WATER_PURIFIER.md`.

## Фича от 7 декабря 2026

**Задача:** Добавить лёгкую визуализацию потока воздухоочистителя — зелёный газ входит в нижние заслонки, чистый воздух выходит из верхних стояков.
**Тикет:** `T-AIRP01` (продолжение)
**Изменения:**
- В префабе `Purifier_AirMega_01` появился дочерний `VFX`: система всасывания (BoxShell 22 × 3.2 × 18 м, радиальная скорость внутрь) и три выхлопа над стояками (конус 10° вверх).
- Бюджет: 4 Shuriken-системы, 174 частицы, общий материал `M_AIRP_VFX_AirPuff`, 4 draw call; `Simulation Space = Local`, без `Update`.
- `AirPurifierFlowVfx` включает поток по событию `AirPurifierMechanism.RunningChanged`.
- Шейдер `ProjectC/VFX/AirPurifierPuff` и процедурная текстура `T_AIRP_PuffSoft` 128×128 (alphaIsTransparency, без мипмапов и сжатия).
- Исправлено зеркало оси Z от FBX: `Collider_Catwalk` (−5.9 → +5.9), источник лязга заслонки (−5.6 → +5.6), сброс давления — к устьям стояков (0, 15.9, −2.1).
- Проверка Unity: `No compile errors`; `3. Validate Prefab` — `Проверка пройдена`, `VFX: 4 систем, бюджет 174 частиц`; симуляция в редакторе подтвердила всасывание (радиус 11.94 → 8.54 м за 0.75 с) и подъём факелов (+1.75 м за 0.9 с). Play Mode не запускался.

## Фича от 7 декабря 2026

**Задача:** Добавить 10 вариантов башен связи в стилистике steampunk + dieselpunk: сооружения большие, с отдельными движимыми частями, процедурными материалами, ближним звуком и лампами разных цветов, плюс генеративный спавн на возвышенностях с дешёвым LOD.
**Тикет:** `T-COMMT10`
**Изменения:**
- Blender-генератор `docs/dev/T-COMMTOWERS/build_comm_towers.py`, сцена `CommTowers_Kit.blend` и заметка `docs/dev/T-COMMTOWERS/T-COMMT10.md`.
- 10 FBX `Assets/_Project/Art/Models/Stations/CommTowers/FBX/CTW_CommTower_01..10.fbx`: 92–163 м высотой, 5.3–15k трис в LOD0, 1–3 движимых узла на башню.
- 10 префабов `Assets/_Project/Prefabs/Stations/CommTowers/` и рантайм-копии в `Assets/_Project/Resources/World/CommTowers/`; материалы — палитра `M_PC_*` плюс процедурные варианты `M_COMMT_Steel_Oxide` / `M_COMMT_Steel_Painted` (суффикс `.001` от FBX снимается при маппинге).
- Движимые части вынесены отдельными объектами `CTW_CommTower_XX_Rotor_*` с пивотами из Blender; `CommTowerAnimator` вращает их вокруг мировой вертикали (учтены −90° X и scale 100 после FBX) и останавливается дальше 1600 м.
- 8 процедурных звуков в `Assets/_Project/Resources/Audio/Machines/CommTowers/`: 3 петли (hum, diesel, servo) и 5 one-shot (relay, horn, steam, creak, radio static); 3D-затухание 5–130 м, акценты не планируются дальше 260 м.
- Лампы 4 групп — красный маяк (мигает), янтарный (дышит), зелёный (постоянный), циан (пульс); цвет через `MaterialPropertyBlock`, дальше 1500 м не тикают.
- LODGroup на 4 уровня: screen height 0.160 / 0.052 / 0.018 / cull 0.006; LOD1 — `_ProxyMid`, LOD2 — `_ProxyFar` на 168 трис, поэтому средне-дальняя дистанция почти бесплатна. По 3 BoxCollider и компонент `CommTowerFootprint`.
- `CommTowerWorldSpawner` цепляется через `RuntimeInitializeOnLoadMethod`, сканирует `Terrain_0_0` билинейно (`GetInterpolatedHeight` сломан), отбирает локальные пики (prominence ≥80 м, Y ≥900 м, уклон ≤0.30, шаг 3200 м) и ставит до 24 башен под `WorldRoot_0_0` локальными координатами — FO-безопасно, сцена не правится.
- Меню `ProjectC/Stations/Comm Towers/`: `0. Build All`, `1/1b` пересборка и материалы, `2` звуки, `3` синк Resources, `4` валидация, `5/5b` превью площадок и очистка.
- Проверка Unity: `No compile errors`; `4. Validate Prefabs` — 10/10 (`Проверка префабов пройдена`); превью — 68 площадок, поставлено 24, затем очищено. Play Mode не запускался (правило проекта).

## Фича от 7 декабря 2026

**Задача:** Башен связи почти не видно в полёте — сделать их плотность рабочей, добавить связь с башней через T (диалог, подвязка NPC/перехода) и отметку в зоне связи на карте M.
**Тикет:** `T-COMMT10` (доработка)
**Изменения:**
- Раскладка стала плотнее: конфиг версии 2 — шаг скана 500 м, до 80 башен, интервал 1200 м, высота ≥350 м, prominence ≥60 м. Было 24 башни на 80×80 км только на вершинах выше 900 м.
- `CommTowerSiteScanner.SelectByElevationBands` набирает башни по высотным полосам 350 м по кругу (общий код спавнера и превью). Превью: 216 площадок → 80 башен, высоты <1 км 1, 1–2 км 58, 2–3 км 5, 3+ км 16, ближайшая к `Respawn_Default` — 3.4 км.
- Новые `CommTowerInstance`, `CommTowerRegistry`, `CommTowerComms`, `CommTowerContactsConfig`; спавнер навешивает контакт на каждый инстанс.
- Ассет `Resources/World/CommTowers/CommTowerContacts.asset` (10 записей: позывной, частота, оператор, приветствие, сводка, ссылки на NPC-диалог и точку перехода), меню `6. Create Contact Config`.
- Рация T: канал «БАШНИ СВЯЗИ» — список башен в зоне 7 км с дистанцией и пеленгом, «Связаться» открывает карточку канала (приветствие, сводка по кнопке, отбой), при пустой зоне подсказывает ближайшую башню в мире.
- Карта M: при входе в зону связи появляются ромбы с позывными и строка легенды «◆ Башни связи (в зоне)», при выходе — исчезают.
- Точки расширения под квесты: `CommTowerComms.Contacted`, `NpcDialogueId` → `RequestTalkToNpc`, `TravelHandler` под FO-безопасный переход (по умолчанию не задан).
- Проверка Unity: `No compile errors`; превью площадок прогнано и очищено. Play Mode не запускался (правило проекта).

## Фича от 10 декабря 2026

**Задача:** SpringArm-камера: колесо мыши почти не приближает к персонажу / очень медленно.
**Тикет:** `T-CAM26`
**Изменения:**
- Найдена регрессия T-CAM17: Input System нормализует скролл в −1..1 (1 нотч = 1.0), а код делил на 120 — шаг зума был в 120 раз меньше расчётного (~8 мм/нотч на 5 м). Убрано деление (страховка для native-режима при модуле >10).
- Шаг колеса мультипликативный (`exp`): при `zoomStepPercent=0.2` и чувств. 3 — ×0.82 внутрь / ×1.22 наружу за нотч; одна шкала на walk (0.5–50 м) и ship (2–350 м).
- Приближение больше не блокируется `_wasColliding`/probe: догонялка внутрь безусловная, у стены позицию клампит `ResolveCollision`; отдаление — прежний gated-путь (probe + adaptive SHRINK/REST/RECOVER), «мячик» не возвращается.
- `zoomActiveWindow` (0.2 с) / `zoomActiveFollowScale` (0.35): follow дистанции ускоряется, пока колесо крутится; `UpdateZoom` перенесён перед `UpdateModeTransition`.
- Нота: `docs/dev/T-CAM26_CAMERA_ZOOM_FIX.md`; секция в `docs/Character/ThirdpersonCamera/CHANGELOG.md`. Префаб не тронут (новые поля — код-дефолты).
- Проверка Unity: `validate_script` — 0 errors / 0 warnings. Play Mode агентом не запускался; ручная проверка зума — за пользователем.

## Фича от 15 декабря 2026

**Задача:** выход из Play Mode занимает десятки секунд; в плей-тесте поднялся лаг.
**Тикет:** `T-PERF57` (+58/59/60)
**Изменения:**
- Разобран захват `ProfilerCaptures/..._2026-12-15_08-25-14.data` (947 кадров) через ProfilerDriver API; нота: `docs/dev/T-PERF57_EXIT_PLAYMODE_AND_LAG.md`.
- Корень долгого выхода — не OnDestroy: `WorldScene_0_0.unity` 716 МБ YAML, из них 606 МБ — 237 зашитых мешей «Steel» (10.58M вершин); восстановление бэкап-сцены при выходе — Deserialize 48.3 с + Integration 12.5 с; загрузка проекта целиком 195 с.
- T-PERF60: инструмент `ProjectC/World/Scene Health/Extract Embedded Meshes (Preview|Apply)` — вынос embedded-мешей в ассеты + дедуп по хэшу геометрии, Apply пишет бэкап `.bak-T-PERF60-<дата>.unity`. Apply не запускался (за пользователем).
- T-PERF58: спавн толпы — ротация стартовых слотов трёх директоров (0/6/12 кадров) + кап бюджета 2 мс (было 3×4 мс одновременно, шаг ~9.8 мс в профайлере).
- T-PERF59: `ShadowBudget`/`DoorVisibilityBudget` — перестройка только при смене набора загруженных сцен (сигнатура), а не на каждый стриминговый `sceneLoaded`.
- Стационарный лаг по захвату: скрипты ≈13 мс/кадр (толпа/NpcBrain, корабли NPC, FO-слайс, бюджеты), GC стационара всего 8.4 КБ/кадр; спайки 287/879 — FO-ребейз (`WriteColliderPoses` ~0.5 с). GPU-времени в захвате нет.
- Проверка Unity: 0 compile errors; Preview T-PERF60 прогнан — 61 крупный embedded-меш ≥10k вершин (10.31M вершин, дублей по хэшу нет). Play Mode агентом не запускался (NOT RUN) — шаги проверки в ноте T-PERF57.

## Фича от 15 декабря 2026

**Задача:** решётчатые опоры ферм (слитые в меши «Steel» по ~200k вершин на ферму) заменить текстурными карточками.
**Тикет:** `T-PERF61` (пилот)
**Изменения:**
- Разобрано: гигантские «Steel» — это `FarmPlatformSupportV2Tool.Build` (все башни фермы в один меш); `StationPylonSteel` — та же башня ×1 под станцией. Коллайдеров у опор нет — паритет карточек.
- `BoxMeshBuilder`: UV-канал + `AddTexturedFrustum` (сужающийся бокс, vRepeat = высота/3.5); `AppendTower` при `UseCards` эмитит карточку вместо балок, бетон/плита без изменений. Материал стоек переключается флагом и в `HimalayaEastFarms`.
- Бейкер `FarmSupportCardBaker` (меню Farm Supports V2 → Bake Support Card Texture): программный растеризатор пролёта 3.5 м (рендер камеры в RT в редакторе пуст — проверено на кубе) → `Materials/World/FarmSupportCard.png` + `M_FarmSupportCard.mat` (URP Lit cutout, Cull Off).
- Пилот: ферма `Farm_1_0` перебейкана (48 башен): Steel 201 312 → 2 112 вершин. **Сцена не сохранена** — пилот виден в открытом редакторе; бэкап — `WorldScene_0_0.bak-T-PERF61-pilot.unity`.
- Нота: `docs/dev/T-PERF61_SUPPORT_CARD_PILOT.md`. Проверка Unity: 0 compile errors; материал после переноса PNG цел (cutoff 0.42). Play Mode не запускался (NOT RUN) — визуальная проверка пилота и решение о батче на 59 ферм (T-PERF62) — за пользователем.

## Фича от 15 декабря 2026

**Задача:** раскатать карточки опор на все фермы (пилот одобрен владельцем) + шум/ржавчина на текстуру.
**Тикет:** `T-PERF62`
**Изменения:**
- Текстура карточки: тайл 7 м (2 пролёта, 512×1024), пятна ржавчины в палитре `M_PC_IronRust` (deep/bright) тайлящимся value-noise + фактура + зерно, база железа (0.42, 0.43, 0.46).
- Батч: все 59 ферм перебейканы (28–52 башен, ~2760 всего) — SupportsV2 Steel 117 568 вершин суммарно (было ~10.26M), все группы на `M_FarmSupportCard`; `StationPylonSteel` конвертированы по bounds (254 472 → 2 596).
- Сироты старых мешей уничтожены (60 шт.), сцена сохранена: **751 МБ → 130 МБ**, embedded-вершин 185 732. Бэкап перед батчем: `WorldScene_0_0.bak-T-PERF62-batch.unity`.
- Проверка Unity: 0 compile errors; счётчики после батча — скан в ноте T-PERF61. Play Mode не запускался (NOT RUN) — замер выхода из Play и визуал на фермах — за пользователем.

## Фича от 15 декабря 2026

**Задача:** комплексный аудит лагов и выхода из Play Mode (~2 мин) по новому профайлеру 09:15 + 4 субагента (модель muse-ember-1.1-free#max).
**Тикет:** `T-PERF63`
**Изменения:**
- Разобран захват 09:15 (1447 кадров, self/GC/хвост): выход — кадр 113.1 с, 99.8% нативный EditorLoop; стационар p50 98 мс (состав кадра другой — спавн 888 кадров); EditorLoop self ~24 мс/кадр и профайлер ~5 мс/кадр — редактор-only цены; GC стационара 4.5 КБ/кадр.
- Аудиты субагентов (отчёты в `docs/dev/T-PERF63_*.md`): выход упирается в 87 332 документа/1.6M объектов (PRIMUM_CITY — 34.3 МБ, 174k правок) и 46 `*_meshes.asset` на 1070 МиБ YAML вне сцены; гард T-PERF59 не работает (сигнатура включает новую сцену); сканы камер ×4 дают спайк 30–60 мс/с; ~175 вечных аудио-голосов; SceneDebugHUD в Bootstrap; 5065 TMP-вывесок без куллинга; HLOD города не срабатывает (3 км при городе <1 км); окклюзии нет, LODGroup — 0; толпа без дистанционного гейта (агенты всех 2022 тел включены всегда).
- Синтез и план: `docs/dev/T-PERF63_SYNTHESIS.md` — Фазы 0 (быстрые победы), 1 (инкрементальные бюджеты, дистанционные тики толпы/NpcBrain, лидары кораблей), 2 (бинарные меши, перегенерация PRIMUM_CITY — выход 113 с → цель 20–40 с), 3 (GTA-стриминг толпы T-PERF64).
- Код не менялся; Play Mode не запускался (NOT RUN). Реализации фаз — по отдельному согласованию владельца.

## Фича от 15 декабря 2026

**Задача:** реализовать Фазы 0 и 1 из T-PERF63 (быстрые победы + директора/тики).
**Тикет:** `T-PERF64`
**Изменения:**
- Фаза 0: единый `GameplayCameraProvider` (Camera.allCameras 1 Гц) для Shadow/City/Door/Visibility/Ship + фазовые сдвиги тиков; `ReachesCity` через AABB города O(1); `SceneDebugHUD` выключен в Bootstrap (YAML) + кэш рефлексии/игрока и гарды текстов в коде; `StationAudioDirector` — дистанционный гейт 8 станционных классов (~175 → ~40 голосов вдали); HLOD L1 3000 → 1000 м (дефолт кода, инстансов в сценах нет); новый `SignDistanceCuller` — вывески HouseSign* гаснут дальше 400 м (гистерезис 320 м).
- Фаза 1: бюджеты переведены на инкрементальную регистрацию по сценам (sceneLoaded/sceneUnloaded, пурж групп сцены) вместо гарда T-PERF59 — Shadow/Door/City пересканируют только новую сцену, VisibilityDirector перестраивается только при смене сцены WorldRoot; толпа — дистанционные множители интервала тиков (×2/×8) и парковка агентов дальше visualRadius существующей ребейз-машиной; `NpcBrain` — сон тел >300 м (×4 период тика, аниматор/агент стоп, пробуждение <250 м); корабли — далёкие (>2 км) NavTick раз в 5 тиков с накопленным dt, опрос дока 2 Гц, лидар-центр двухстадийный (луч → капсула в зоне реакции).
- Не сделано осознанно: `GraphicRaycaster.blockingObjects`, Δ-скип ShipShadowBudget (fast-path сферы уже есть), центральный директор-реестр NpcBrain (рефактор после замера).
- Проверка Unity: 0 compile errors (после `EntityId`-замены и квалификации Scene). Play Mode не запускался (NOT RUN) — проверка по шагам в синтезе T-PERF63 за пользователем. GTA-стриминг толпы — будущий T-PERF65 (Фаза 3).

## Фича от 15 декабря 2026

**Задача:** повторный аудит сабагентами после T-PERF64 + исправление блокеров ревью; подготовка Фазы 2.
**Тикет:** `T-PERF65`
**Изменения:**
- Отчёты: `T-PERF65_REVIEW_PHASE01.md` (ревью T-PERF64), `T-PERF65_REMAINING_STEADY.md` (остаточные горячие места), `T-PERF65_PHASE2_PREFLIGHT.md` (инвентарь 44 мешей: YUP 23 файла/1015 МиБ + LAMPS 21/55 МиБ; монстр — SaveAsPrefabAssetAndConnect на новый префаб, FO-каталог не содержит монстра, навмеш не привязан к инстансу), `T-PERF65_EXIT_TIMELINE.md` (выход: измерено 72.3 с + нетимируемый teardown ~40–50 с).
- Блокеры ревью исправлены: лидар-центр двухстадийный с условием боковой близости (слепоты к углам нет); децимация NavTick далёких кораблей откачена (dt в хэндлерах не используется — yaw замедлялся в 5 раз); force-rebuild бюджетов с предварительным Restore; NpcBrain: пробуждение снимает isStopped у не-Idle, wake по урону/отношению, сброс сна в EnterDead/EnterSurrendered/респавне, защита от сна без камер; толпа: агро-тела без множителя интервала; провайдер камер троттлится по времени и при пустом кэше.
- Аудио-регрессия спама `Can not play a disabled audio source` закрыта гардами `enabled` во всех Play-хелперах 8 классов + `IsAudible`; жизненный цикл директора: Unregister возвращает источники, Register также в OnEnable (переживает disable/enable).
- Остаточные быстрые фиксы из аудита: аниматоры толпы `CullUpdateTransforms` вместо `AlwaysAnimate`; капсулы толпы гасятся при парковке; hostile-скан NpcBrain 10 Гц → 2 Гц; `GlobalWaterSurfaceController` ре-резолв игрока не чаще 1 Гц (был FindObjectsByType каждый кадр после переспавна в шахте, ~10 мс self в замере 10:02).
- Новый профайлер 10:02 (912 кадров, разбор главным агентом): NpcBrain.Update 2.09→0.53, корабли 1.30→0.40 мс/кадр, выход по-прежнему 115.8 с (Фаза 2 не сделана).
- Проверка Unity: 0 compile errors. Play Mode не запускался (NOT RUN).

## Фича от 15 декабря 2026

**Задача:** реализовать Фазу 2 после пре-флайта T-PERF65 (бинарные меши + монстр PRIMUM_CITY).
**Тикет:** `T-PERF66`
**Изменения:**
- Часть (a) СДЕЛАНА: все 46 ассетов Rebased/ пересохранены в бинарь (1070 → 516 МиБ; мешей 16 809, вершин 11 953 751 — сошлось с манифестом до единицы), `.meta` хэши не изменились (GUID целы), сцена/префаб/каталог при конверсии не тронуты (SHA-256). Конечный режим по выбору владельца — Mixed (0): EditorSettings.asset и QuestDatabase.asset теперь бинарные файлы. Бэкап: `_local_backups/T-PERF65_phase2_2026-12-15/` (манифест внутри).
- Часть (b) монстр: `SaveAsPrefabAssetAndConnect` в `PRIMUM_CITY_BAKED.prefab` выполнен — дамп поддерева идентичен до байта (SHA-256 совпал, 7655 трансформов, трисов 6 335 634), сцена 130→28 МБ бинарем. НО: 10 сетевых участников FO-каталога под городом поглощены префабом → DryRun missing=10 (blocked, managed). По пре-флайту это NO-GO для пилота — монстр ОТКАЧЕН целиком (сцена и каталог восстановлены из бэкапа, BAKED-префаб удалён), каталог после отката перебейкан штатно (контрольный скан чист, entries=357). Переделка монстра: сначала отцепить 10 сетевых инстансов под WorldRoot с сохранением мировых трансформов, затем SaveAs — отдельным тикетом.
- Открытие сцены после (a): 51.5 с (текст, 130 МБ), повторное с бинаря (откаченный монстр) — 38.6 с; выход из Play Фазой 2(a) не лечится (Deserialize бэкапа упирается в 87 332 документа).
- Проверка: хэши/дампы по ходу выше; FO DryRun после отката+ребейка — чисто. Play Mode не запускался (NOT RUN) — пилот-старт, F8/F9 и визуал города за пользователем.

## Фича от 15 декабря 2026

**Задача:** повторный аудит сабагентами после Фазы 2 (диалоги? остаточный стационар? teardown?) + мелкие фиксы.
**Тикет:** `T-PERF68`
**Изменения:**
- Гипотеза «диалоги тормозят вход/выход» опровергнута кодом: коммит диалогов без runtime-кода, деревья грузятся лениво по ссылке, выход чистый (`T-PERF68_DIALOGUES.md`). Корреляция — GENERATED_FARM_CROWD днём раньше.
- Теardown выхода v3 (`T-PERF68_EXIT_V3.md`): измерено 74.2 с + нетимируемый остаток ~46 с; монстр на Deserialize почти не повлиял (48.7 с против 52.1) — цена за число объектов (Loaded Objects 1 719 204), не байты. Главный остаток — нативное уничтожение ~250–350 тыс. GO. Вход в Play по захвату 11:12 — ~100 с на кадрах загрузки (`Loading.LockPersistentManager`, `AwakeFromLoad`).
- Починены мелочи из аудитов: аудио-флуд на выходе (151 LogError) — Unregister без Play + гарды `enabled` во всех Play-хелперах 8 классов; `LightGroupPlayModeCapture` сканирует только загруженные сцены вместо FindObjectsOfTypeAll ×2; `AltitudeUI` цвета с гардом по изменению; `NpcBrain` аниматоры `CullUpdateTransforms`; `NetworkPlayer.FindNearestInteractable` троттлинг 10 Гц (E/F — форсированный скан); `SignDistanceCuller` кэш позиций через дельту якоря; `GlobalWater` ре-резолв игрока 1 Гц (был FindObjectsByType каждый кадр после шахты, ~10 мс self).
- Проверка Unity: 0 compile errors. Play Mode не запускался (NOT RUN). Крупные оставшиеся рычаги: стриминг толпы (teardown −15…−28 с и стационар), снижение числа объектов сцены (Deserialize), воркфлоу редактора (SceneView+Profiler = −11…−19 мс в редакторе без кода).

## Фича от 15 декабря 2026

**Задача:** переделать монстр PRIMUM_CITY правильно (T-PERF67): 10 сетевых станций отцеплены под WorldRoot до SaveAs.
**Тикет:** `T-PERF67`
**Изменения:**
- Бэкап в `_local_backups/T-PERF67_monster_2026-12-15/` + SHA-манифест. 10 сетевых инстансов станций найдены по классам (NetworkObject под чанками города) и отцеплены под WorldRoot_0_0 с сохранением мировых TRS (7 — SetParent, 3 закрытых под префаб-частями зданий — прямой `m_Father` через SerializedObject). DryRun после отцепки: missing=0 (каталогный родитель у всех и был WorldRoot).
- Ребейк каталога (layoutHash станций), дамп города без станций (7543 трансформов, трисов 6 303 636), `SaveAsPrefabAssetAndConnect` → `PRIMUM_CITY_BAKED.prefab`; дамп «после» идентичен до байта (SHA-256 `8389FBF2…`), внешние не-сетевые дети поглощены префабом без потерь.
- Каталог: DryRun показал 3 дубля старых записей тех же станций (пересозданы с новыми id) — удалены вручную через SerializedObject (2 копии × 3 id), финальный ребейк: entries=357, контрольный скан чист («можно запускать Play Mode»).
- Сцена теперь бинарная (Mixed): размер ~28 МБ, переоткрытие с диска 29.5 с (было 51.5 с текстом с монстром), null-мешей 0, инстанс подключён к BAKED.
- Проверка: хэши дампов, DryRun/ребейк выше; Play Mode не запускался (NOT RUN) — пилот-старт, F8/F9 (город+станции едут), замер выхода из Play за пользователем (ожидается падение Deserialize бэкапа с ~52 с).

## Фича от 18 декабря 2026

**Задача:** реализовать оптимизацию толпы по аналогии с GTA — запечённая раскладка, пул и кольца вокруг камеры (Фаза 3 из `T-PERF63_SYNTHESIS.md`).
**Тикет:** `T-PERF69`
**Изменения:**
- Новый `PrimumCrowdLayout` (ScriptableObject) + редакторский бейк `PrimumCrowdStreamingBaker` (меню `Tools/Project C/NPC/Crowd Streaming/1) Bake layouts for open scene` и `2) Audit layouts in open scene (no Play Mode)`). Бейк использует тот же детерминированный алгоритм размещения, что старый `SpawnRoutine`, без `Instantiate` тел; координаты `homeLocal/spawnLocal/routeLocal` — в локальных координатах `WorldRoot_0_0` (FO-инвариантно), маршрут кинематики — 4 точки на навмеше вокруг дома.
- В `WorldScene_0_0` запечено **62 директора / 2848 записей** (город 1000, `GENERATED_FARM_CROWD` 826, ручная ферма 196, 59 farm-директоров по 10–20; `pinned=0`, ошибок 0), 62 бинарных ассета в `Assets/_Project/Data/NPC/CrowdLayouts/WorldScene_0_0/` (0.81 МБ), ссылки `bakedLayout` назначены директорам; аудит `withLayout=62 missing=0 mismatch=0 entries=2848 badDef=0 badModel=0 badRoute=0`.
- Runtime-стриминг в `PrimumNpcCrowdDirector`: ≤60 м — полное тело (агент, аниматор, `NpcController`, `PrimumCrowdNpc`, `CrowdHitProxy`, коллайдер); 60–180 м — кинематика по запечённому маршруту без агента/интеракта (визуал + до 12 ближайших аниматоров); >180 м — тела нет. Пулы по моделям, ленивое создание с бюджетом 2 мс/кадр, потолки 96 полных / 256 кинематик; план колец пересобирается 4 Гц, при смене тира — fallback на старый полный спавн. Квестовые/сервисные определения пиннятся (`pinned` + `SetCrowdNpcPinned`), смерть помечает запись мёртвой и возвращает тело в пул после трупа.
- `PrimumCrowdNpc`: `BuildVisual` один раз, повторный `Initialize` из пула (сброс агента/триггеров/`Animator.Rebind`, пере-выдача личности и прокси), `DeactivateForPool`, `LayoutIndex`/`PoolModelIndex`, общий кэш параметров аниматора. `CrowdHitProxy.Deactivate()` снимает цель/атакующего с `CombatServer` и из `AliveProxies`; `NpcController.SetDefinition` снимает старый runtime-id, добавлен `ResetInteractionState()`. `PrimumCrowdConfig` — секция стриминга (`disableStreaming` негативный флаг, радиусы 60/180, refresh 0.25, бюджет 2 мс, потолки 96/256, 12 аниматоров). `CrowdBarkEmitter` считает плотность walla по `PopulationCount`.
- Прикидка без Play Mode: в городе в среднем ~16 полных + ~86 кинематик тел на точку (макс 30/146), вместо 1000+826 тел на старте — порядка ~100–200 активных у камеры; далёкие фермы не создают тел. Ожидается снятие спавн-фронта 2848 `Instantiate`, кратное сокращение активных агентов/аниматоров/тиков и уменьшение teardown толпы; Deserialize сцены (город) не затрагивается.
- Проверка Unity: 0 compile errors; бейк и аудит выполнены в Edit Mode. Play Mode не запускался (NOT RUN) — детали, ограничения и чек-лист в `docs/dev/T-PERF69_CROWD_STREAMING.md`; бэкап сцены/конфигов в `_local_backups/T-PERF69_streaming_2026-12-18/`.

## Фича от 18 декабря 2026

**Задача:** пакет оптимизаций по свежему захвату `ProfilerCaptures/ProjectC_client_2026-12-18_06-48-23.data` (1455 gameplay-кадров, avg 68.25 мс) — снятие спайков загрузки/аудио/FO-rebase, троттлинг покадровой нагрузки, аудит выхода/входа и диеты объектов.
**Тикет:** `T-PERF70`
**Изменения:**
- Спайки загрузки: `CombatServer.RecoverExistingEntities` через `SpawnManager.SpawnedObjects` вместо 4× `FindObjectsByType` (f146 74 мс); `DockingWorld.ScanExistingOccupants` через `ZoneActorSnapshot.Ships` + `BoxCollider.bounds` вместо 189× `Physics.OverlapBox` (f147 36 мс); `DistantMetalAudio` и `WorldAmbienceDirector.LoadVoiceFolders` — `Resources.LoadAsync` по 2 клипа за кадр по непрерывным именам `Amb_Metal_*_NN`/`Amb_Voice_<Folder>_NN` с `LoadAudioData()` сразу при загрузке (сняты 2×~259 мс и ~20×~37 мс); `WorldOneShotBudget` — `Unloaded`-клип лишь запускает `LoadAudioData()` и пропускается, `Loaded` играет сразу (сняты ~5 мс×36 синхронных чтений).
- FO-rebase: `PublishNetworkTeleport` через `SpawnedObjects` + `PublishNetworkTeleportOne`; `ShiftCarryCaches`/`ClearShiftedParticles` через `FindObjectsByType(Exclude)` вместо `Resources.FindObjectsOfTypeAll` (−60…−70 мс на rebase, f1349; `Physics.WriteColliderPoses` 499 мс остаётся архитектурной ценой). `GlobalSceneNativeExecutor.SteadyProbeIntact` — без обхода сцен каждый кадр, полная проверка в `Advance()` ≤0.25 с. `GlobalMotionWorld.Update` — `PrepareBaseline` только для `!IsBaselineReady`.
- Толпа/трансформы: `PrimumNpcCrowdDirector` — дистанционный stride кинематики 1/2/3 с фазой по `recordIndex`, позиция от абсолютного `now`, rotation только при dot<0.999995; исправлены 93 предупреждения `Animator is not playing an AnimatorController` (Speed ставится после enable). `LifeSupportMechanism` — не писать трансформы механизмов дальше 120 м (время копится, static reset при SubsystemRegistration); `CityShadowBudget` — накопитель сдвига камеры (полный проход только при reset/≥1 м, иначе срез 4096); `SignDistanceCuller` — пропуск среза при неизменных камерах после полного прохода (сброс в OnEnable/OnDisable/scene events); `NpcBrain` — ранние выходы Update/FixedUpdate до marker/FO-гейта, скип сна и `distFromSpawn` только активным тикам, `UpdateAnimator` спящих пропускается.
- Директоры/мелочь: `StormCellDirector` — статические `SetGlobal*` один раз, массивы/интенсивность 10 Гц, flash-вектор гасится при окончании, debug markers только при флаге, фокус O(1) через NGO-игрока; пады (`DockPadPlatformMover`/`DockPadVisualMarker`) — опрос 8 Гц с фазой (анимация при `_animating` покадровая); `MarketZone` (72) + `OuterCommZone` (69) — общий `ZonePollHub` (`ZonePollHub.cs`, `IZonePollable`, DDOL-хаб, static reset, без 141 собственных `Update`); `ParomRoute` — один `AnchorsMoved()` за кадр; `ItemRegistry` — guard от повторного `BuildCache`, `InventoryWorld.RegisterAllItems` — `HashSet` вместо O(P×M) по pickup'ам.
- Аудит входа/выхода (`T-PERF70_EXIT_LOAD_AUDIT.md`): выход/вход упираются в один и тот же backup-граф сцены (Deserialize 52.8 + Integration 12.6 + GC 8.4 + teardown ≈40.7 с на выходе; вход 117.8 с); 68% объектов дают `HimalayaEast_Generated` (100 387 T / 43 510 MR) и 14 районов StwFill (2 069 домов, 87 801 T / 60 808 MR). Подготовлен поэтапный план диеты с бейками/навмешами. **Probe через Unity MCP опроверг быстрый −7 с от ленивого `ItemRegistry`:** один `Resources.Load<ItemRegistry>` сам загружает 1 916 `ItemData` (Unity загружает ссылки ассета сразу) — нужен перебейк реестра в id→путь/метаданные, отдельный тикет (средний риск).
- Ожидания (оценка, не замер): Editor avg 68.25 → ~63–66 мс + снятые спайки (без `Canvas.SendWillRenderCanvases` 2.2 мс — писатель не найден, нужен A/B; без `Physics.WriteColliderPoses` 499 мс); билд −1.5…−3.0 мс/кадр. Выход/вход из Play этим батчем не сокращаются (сцена/префабы/ассеты не менялись; `ProjectSettings` не трогались).
- Проверка Unity: `refresh_unity` + `read_console` — 0 ошибок `error CS`; новых deprecated-строк в добавленном коде нет. Play Mode не запускался (NOT RUN) — подробности, отложенные пункты и чек-лист в `docs/dev/T-PERF70_SUMMARY.md`; входные отчёты `docs/dev/T-PERF70_GAMEPLAY_AUDIT.md`, `docs/dev/T-PERF70_EXIT_LOAD_AUDIT.md`.

## Фикс от 18 декабря 2026

**Задача:** отладка Cloud Navigator (клавиша `[`): не открывались секции внутри (багаж, корабль и др.) после правок T-UI22 S6; не работали надевание двойным кликом и перетаскивание предметов на поле персонажа.
**Тикет:** `T-UI22 fix` + `T-CN-EQUIP04`
**Изменения:**
- `CnPopup`: после `Close` (fade T-UI22 S6 через `CnMotion.Close(_root)`) корень попапа оставался с `opacity = 0`, и любой следующий `Show` (Багаж, Корабль, Задания и т.д.) шёл невидимым. `Show` теперь снимает старый fade (`CnMotion.Cancel`), возвращает `opacity = 1`, `display: Flex` и приём указателя; на время fade всё поддерево попапа снимается с picking (чтобы гаснущее окно не съедало клики), `CnPopup.Dispose` сбрасывает `IsOpen`.
- `CnItemDrag`: у `CnDropTarget` появились свои `OnHot`/`OnLeave` и флаг `AllowCovered` (дроп «сквозь» попап по геометрии по умолчанию выключен); добавлен `IsDragging` и отложенный одиночный `tap` (0.25 с), чтобы одиночный клик и двойной клик не конфликтовали.
- `CnStationView`: вся станция персонажа — одна зона экипировки. При наведении предмета из багажа раскрывается его слот (латунная рамка 2 px, свечение, остальные слоты приглушены, подсказка «НАТЬ: …» / «ЗАМЕНИТЬ: …» / «УЖЕ НАДЕТО»), сброс в любом месте поля надевает предмет; точные цели-слоты 36×36 убраны, клик слота не срабатывает во время драга.
- `CnDockView`: двойной клик по надеваемой плитке дока надевает предмет (как в полном багаже), одиночный клик по-прежнему кладёт упаковку в трюм (отложен на 0.25 с); тултип объясняет оба жеста; шапка корабля открывает реально показанный корабль (`_lastShipIndex`), листание заблокировано у консоли трюма; док не пересобирается во время драга.
- `CnBagPanel`/`CnShipPanel`: список/тело не пересобираются, пока идёт перетаскивание (не отцепляется источник). `CnFigure`: клик по фигуре только если нажатие началось на ней (отпускание после драга больше не открывает окно внешности). `CloudyNavigatorWindow.RequestOpen` возвращает `cn-root.pickingMode = Position` (раньше после переоткрытия корень навсегда оставался Ignore). Легенда шапки снова показывает «[ / Esc В игру» — как реальная клавиша в префабе.
- `CN_Window.uss`: правила раскрытия слота под драгом (`.cn-drop-slot`, `.cn-drop-ok`, `.cn-drop-blocked`, `.is-drop-fade`) и подсказки `.cn-drop-hint`.
- Проверка Unity: 0 compile errors; Play Mode не запускался (NOT RUN) — проверка открытия попапов, двойного клика и драга на персонажа за пользователем.

## Фича от 18 декабря 2026

**Задача:** снятие надетых предметов в Cloud Navigator (клавиша `[`): драг со слота, кнопка «Снять» по ЛКМ, двойной ЛКМ и ПКМ.
**Тикет:** `T-CN-UNEQUIP01`
**Изменения:**
- `CnActions.UnequipItem` — единственный вызов `EquipmentServer.RequestUnequipRpc` + запрос свежего снимка багажа (`InventoryClientState.RequestRefresh`), как при надевании; сообщения «снято» / «слот пуст» / «нечего снять».
- `CnItemDrag`: `CnDragPayload.fromEquip`; надетый предмет не ищет зон приёма — отпускание в любом месте, кроме правой 10 % зоны сброса, снимает его; правая зона при драге надетого показывает «ОТМЕНА» и отменяет снятие (не выбрасывает на землю). ПКМ (`rightTap`) в манипуляторе срабатывает сразу, без захвата указателя и драга. Цели приёма багажа/трюма/корабля не принимают `fromEquip`.
- `CnStationView`: занятый слот получает манипулятор (`tap` — меню, `doubleTap`/`rightTap` — снять, перетаскивание — снять); пустой слот по-прежнему ведёт в багаж/модули. Меню слота (`.cn-slot-menu` абсолютом внутри кольца `.cn-fig`): имя предмета, кнопка «СНЯТЬ» и переход «В БАГАЖ» / «МОДУЛИ КОРАБЛЯ»; закрывается кликом мимо, драгом, сменой данных слота и открытием/закрытием окна. `RefreshEquipment` синхронизирует payload и манипуляторы, а также не стирает подсветку дропа при обновлении данных.
- `CnItemCompare.SlotCard`: подсказка занятого слота описывает новые жесты (ЛКМ — меню, 2×ЛКМ или ПКМ — снять, потянуть слот — снять, перетащить предмет — заменит).
- `CloudyNavigatorWindow`: `_station.OnResult = _main.Report` (результат снятия по клику/меню идёт в строку «СЕЙЧАС»), `CloseSlotMenu` в `RequestOpen`/`RequestClose`. `CN_Window.uss`: стили меню слота.
- Проверка Unity: 0 compile errors; Play Mode не запускался (NOT RUN) — проверка за пользователем: ЛКМ по надетому → меню → «СНЯТЬ»; 2×ЛКМ; ПКМ; перетаскивание слота в любое место, кроме правой зоны «ОТМЕНА»; предмет возвращается в багаж.

## Фикс от 19 декабря 2026

**Задача:** после перестройки шахты в `WorldScene_0_0` пилот FO снова падал на старте: `scene_preparation:catalog_markers_bound_mismatch:catalog=357;markers=311;bound=311;missingSourceId=837a3910185f2b9478ce71df025ccc7c:1334246185813415076:1509794190`; кнопка «Ребейк (сделать всё автоматически)» отказывала.
**Тикет:** `T-FO09S` follow-up (`T-FO06L`)
**Изменения:**
- `BakePilotSceneCatalog.ScanCatalog`: защита «не удалять родителя, на которого ссылается живая запись» теперь проверяет только живых children (`missingIds` пропускаются). Раньше пропавший родитель `…:654695914:0` блокировался ссылкой на собственного пропавшего ребёнка `…:5886009066709116313:1417069060`, и ребейк отказывал на каждом прогоне.
- Ребейк `WorldScene_0_0`: удалены 46 фантомных записей (в т.ч. 2 инстанса `NetworkChestContainer_Test` и 18 префабных сетевых участников под удалённым корнем), добавлены 2 новых корня шахты (`PM_MINE_SHAFT_6F`, `PM_MINE_TUNNEL_SEGMENT_4M`) с маркерами, обновлены 84 хэша и digest; `entries=313`. Контрольный скан: `new=0 missing=0 stale=0 errors=0 digest=match`, `spawnOrder=313` (Bootstrap 67 + WorldScene_0_0 244 + MineScene_0_0 2).
- Проверка Unity: 0 compile errors; Play Mode не запускался (NOT RUN) — старт хоста за пользователем.

## Фича от 19 декабря 2026

**Задача:** генеративные фермы `Assets/_Project/Prefabs/City/Farms/Generated` (`FARM_GEN_*`, 60 префабов) ночью тёмные — в префабах нет источников света. Расставить лампы внутри префабов и настроить их одной группой как PRIMUM-свет в `WorldScene_0_0` (день/ночь).
**Тикет:** `T-FARMLIGHT01`
**Изменения:**
- Новый редакторский `GeneratedFarmLighting` (`Assets/_Project/Editor/FarmGenerator/GeneratedFarmLighting.cs`): собирает приборы по субмешам `M_PC_Lantern*` (меши через `AcquireReadOnlyMeshData`, кластеризация треугольников 1.8 м → центр прибора), пропускает `DPME_*` и `/Dockings/`; в контейнер `PRIMUM_FARMLIGHT` (identity, слой 8, static=0) ставит nested-инстансы `PM_LIGHT_STREET_WALL` на площадки (range 9, int 2.2) и `PM_LIGHT_FACADE_WALL` на здания (range 6, int 1.6) с именами `PRIMUM_FARMLIGHT_<key>_<NN>`; `Light.enabled=false`, тени None. Меню `ProjectC/World/Farm Generator/Свет: …` (ALL / группа ALIC / verify); `ApplyToFarmRoot` вызывается в `FarmGenerator.Generate()` до `SavePrefab`, поэтому перегенерация ферм сохраняет лампы.
- `PrimumLightPool`: `Rebuild()` собирает источники из `lightsRoot`, `extraLightRoots[]` и автоматически из соседа `WorldRoot_0_0/HimalayaEast_Generated` (`includeGeneratedFarmsRoot=true`), дедуп `HashSet<Light>`; в чеке `_applied[i]` вместо нативного геттера `Light.enabled` (семантика `TryHoldForFade` сохранена), свойство `ExtraRootsUsed`. `KindFarm` по подстроке `PRIMUM_FARMLIGHT` уже был.
- ALIC в `BootstrapScene`: группа `PRIMUM_FARMLIGHT` (index 3/5, перед catch-all) — клон `PRIMUM_OUTLIGHT`: множитель 20, кривая 0–5=1 / 6–17=0 / 19=0.25 / 21–24=1, overrides выкл, flicker выкл. Сцена сохранена (326 080 → 326 480 Б, бинарь как был). `WorldScene_0_0` не сохранялась.
- Применено: **60** префабов, **4845** источников (площадки 3559, здания 1286; 43–101 на префаб). В сцене `HimalayaEast_Generated`: 59 инстансов ферм (+59 `*_SupportsV2`), **4744** источника, enabled=0. Итог в игре: 2238 + 4744 = **6982** источника в пуле. `Verify()` — OK (0 нарушений), `AuditPrefab` на 2 фермах — problems=0, структура `FARM_GEN_Himalaya_1_0` с бэкапом совпала (tr/mr/mf/col/mb/nested/names).
- Префабы пересохранены Unity в бинарь — штатно для `Mixed` (с 15.12, `2971ec47f`); `*.prefab`/`*.meta` в git не входят. Бэкап: `_local_backups/T-FARMLIGHT01_2026-12-19/`. Риск на замер: чек пула теперь по 6982 источникам (ориентир `LIGHTS.md` §8.4 — 5–10 тыс. = 3.4–14.3 мс/чек); при заметных спайках — пространственный индекс отдельным тикетом.
- Проверка Unity: компиляция чистая; Play Mode не запускался (NOT RUN) — ночь/день на ферме, F8/F9 и замер за пользователем; детали в `docs/dev/T-FARMLIGHT01_GENERATED_FARMS.md`.

## Фича от 19 декабря 2026

**Задача:** доработка генератора шахт `Assets/_Project/Prefabs/Mining_parts`: масштаб импорта ×1.07, проверка коллайдеров, рабочий лифт со стартом на верхней площадке, глубокая шахта «поверхность → грот» (150 м, без промежуточных этажей) и закрытая комната-грот с атрибутикой и якорем портала.
**Тикет:** `T-MINE-GEN02`
**Изменения:**
- Масштаб: `MiningPartsPrefabBuilder.ModelScale = 1.07`, `ModelImporter.globalScale = 1.07`; эталоны `ExpectedBounds` и все отступы генератора пересчитаны на ×1.07; шаг шахты и тоннельных сегментов `4.28 м`; `YardRadius 9.63`, `HouseRadius 12.305`, рельсы `1.391/1.926`, пропсы `1.4445/1.819`.
- Коллайдеры: новый `MiningPartsColliderValidator` (слои 8/10, non-convex `StaticCollider` и совпадение с геометрией ≤0.30 м, подвижные пивоты ≤0.25 м, trigger только `BoxCollider` на слое 10, kinematic `Rigidbody` без гравитации, декор без коллайдера); вызывается из `2. Validate Prefabs` и `ValidateGrotto`.
- Лифт: `MiningElevatorShaft` — `stopHeights`, `StartFloor`, `TopFloor/BottomFloor`, `Depth`, `TryResolveFloorForActor`, `FindNearestForActor`; `MiningElevatorCar` — старт на `StartFloor` с открытием ворот, закрытие всех ворот и пауза `doorCloseDelay = 0.9 с` до движения, `IsBusy`, `RequestFromOutsideAt`, безопасные скорости с пассажиром (`riderUpSpeed 4.4`, `riderDownSpeed 7` под лимиты moving-platform carry `0.08/0.25 м/кадр`, порожняя 8), уточнён `IsPlayerInside` (не захватывает порог площадки); `MiningElevatorCallPanel` и `MiningElevatorInteractor` работают с верхней площадкой при кабине сверху и снизу; `MiningSiteInfo` получил `ShaftDepth`, `SurfaceLanding`, `GrottoLanding`, `Grotto`, `GrottoPortalAnchor`.
- Генератор: `BuildDeepShaft` — `Base` на `-ShaftDepth`, `Segment_Surface` на 0, сегменты через 4.28 до `ceil(depth/4.28)`, `Landing_0_Grotto` на `-depth`, `Landing_1_Surface` на 0, `Head` на `+4.28`, `Car` на 0, `Grotto` на `LandingFrontZ + GrottoHalfOuterDepth`; `startFloor = 1`, `floorCount = 2`, панели `floorIndex 0/1`; `ShaftDepth` 10…300 (по умолчанию 150); меню `3b. Regenerate Existing Sites`. Пересечения считаются по надземному габариту ствола (`ComputeShaftSurfaceBounds`), грот исключён.
- Грот: новый префаб `PM_MINE_GROTTO_ROOM` (`BuildGrottoRoom`) — закрытая комната 10.17 × 5.46 × 10.18 (внутри 9.63 × 4.815 × 9.63), проём 2.354 × 2.782, стальная обвязка, 4 ребра, 3 балки, 5 вложенных пропсов, 2 тёплых точечных света (исправлен двойной ×1.07 по Y у ламп), `PortalPad` и `PortalAnchor` (`MinePortalAnchor`, `_side = Surface`, пустые `_pairId/_anchorId`, scale 1), общий `StaticCollider`.
- Проверки: `ValidateShaft` (2 остановки, верх/низ, паспорт, кабина на старте, ворота/панели, оголовок, сегменты, грот, свет, якорь) и `ValidateSitePassability` (капсула 0.30 × 1.80, `stepClearance 0.35`; верх площадка → ворота → кабина, низ кабина → площадка → проём грота → якорь; исправлено раздувание верха капсулы на клиренс).
- Проверка Unity: 0 ошибок компиляции; `1. Import FBX + Build Prefabs` — 23/23 `[ok]`; `2. Validate Prefabs` — все `[ok]`; `3b. Regenerate Existing Sites` — 4/4; `4. Validate Generated Sites` — 4/4 `[ok]` (`MINE_SITE_5150`, `424242`, `777001`, `20261207`: 2 тоннеля, 2 остановки, 150 м, 8 пропсов). Play Mode не запускался (NOT RUN) — ручная проверка за пользователем. Сцены не изменялись (`WorldScene_0_0` со старым `PM_MINE_SHAFT_6F` не трогалась; префаб пересобран на месте). Документация: `docs/world/mining_generator/README.md`, `01_IMPORT_AND_PREFABS.md`, `02_COLLIDERS_AND_GENERATOR.md`, `03_DEEP_SHAFT_GROTTO.md`.

## Фикс от 19 декабря 2026

**Задача:** после T-MINE-GEN02 персонаж по-прежнему не мог зайти в кабину лифта при открытых воротах.
**Тикет:** `T-MINE-GEN02a`
**Изменения:**
- Причина найдена замером собранного сайта и проходом `CharacterController` в Edit Mode: торцевая коробка `PM_MINE_SHAFT_SEGMENT_4M` в общем `StaticCollider` имела порог `y≈0.04…0.21` и перекладину `y≈2.05…2.23` (просвет 1.84 м). Капсула игрока (height 1.80, skin 0.08, stepOffset 0.30) шагала на порог 0.21 и упиралась в перекладину; ворота при этом были открыты.
- `MiningPartsPrefabBuilder`: добавлен `ShaftDoorwayColliderCarve` и фильтр треугольников по центроиду в `CombineToAsset`; из `StaticCollider` сегмента вырезана центральная часть торцевой коробки, боковые стойки, верхний пояс и визуальная геометрия сохранены. Пересобран `PM_MINE_SHAFT_SEGMENT_4M_StaticCollider.asset` (548 треугольников, AABB не изменился).
- `MiningSiteGenerator.ValidateSitePassability`: приблизительная `CheckCapsuleAtFeet`/`PathClear` заменена на реальный проход `CharacterController` (height 1.80, radius 0.30, center Y 0.90, stepOffset 0.30, skinWidth 0.08) по трём полосам `x = 0, ±0.35`: верх площадка → ворота → кабина и низ кабина (на время проверки перенесена на нижнюю остановку) → площадка → грот → якорь портала; закрытые ворота обеих площадок проверяются отдельно. Старая проверка не моделировала шаг на порог и поэтому пропускала блокер.
- Проверка Unity: 0 ошибок компиляции; `1. Import FBX + Build Prefabs` — 23/23 `[ok]`; `2. Validate Prefabs` — 23/23 `[ok]` (`PM_MINE_SHAFT_SEGMENT_4M` — 548 треугольников); `3b. Regenerate Existing Sites` — 4/4; `4. Validate Generated Sites` — 4/4 `[ok]`, проход `CharacterController` пройден на всех полосах сверху и снизу. Play Mode не запускался (NOT RUN) — вход в кабину проверяет пользователь. Сцены не изменялись.
