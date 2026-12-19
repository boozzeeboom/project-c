# Фоторежим (T-PHOTO01)

> Статус: реализовано в коде, Play Mode агентом **NOT RUN** — проверка за владельцем (см. §8).
> Клавиша входа/выхода по умолчанию — **F10** (переназначаемая через `InputBindingsConfig`, категория `UI`).

## 1. Главное решение по камере (что используем и что не путаем)

Фоторежим работает **поверх штатной `SpringArmCamera` игрока**, а не создаёт вторую камеру.

| Что | Где в проекте | Используется? |
|---|---|---|
| Штатная игровая камера | `NetworkPlayer.SpawnCamera()` создаёт инстанс `ThirdPersonCamera.prefab` → `SpringArmCamera` + `Camera` + `URP AdditionalCameraData` + `AudioListener` + `ShipAltitudeAudio` + `ShipAltitudeCameraFeedback` | **ДА, единственная камера фоторежима** |
| Ссылка на неё | `NetworkPlayer.DiagnosticCamera` (публичное свойство); фолбэк — поиск `SpringArmCamera`, у которой `TargetTransform` == игрок / его корабль в кресле пилота | **ДА** |
| `WorldCamera` | `Scripts/Core/WorldCamera.cs` (legacy-полёт к пикам; в рантайм-сценах его нет) | **НЕТ, не трогаем** |
| `MainCamera` из `BootstrapScene` | Статичная камера меню (парковка в `SpringArmCamera.UpdateBootstrapCamera`) | **НЕТ, не трогаем** |
| Вторая/отдельная камера | — | **НЕ создаётся** |

Почему это важно:
- Остаются работать `AudioListener`, `Billboard.ActiveCamera`, URP post-processing камеры,
  `DetailDistanceCuller`/`VisibilityDirector` и прочие системы, читающие активную камеру.
- `SpringArmCamera` — независимый корневой объект (не ребёнок игрока): Floating Origin
  двигает его штатным `TryApplyGlobalMotionCameraTranslation` при F8/F9/rebase.
- Фоторежим **не меняет внутренние поля** `SpringArmCamera` (target, yaw/pitch, lag,
  adaptive distance, collision history). На входе запоминаем FOV, на выходе возвращаем FOV,
  вызываем `Snap()` и снимаем внешний контроль.

### Важные ловушки, которые учтены

1. **`ShipAltitudeCameraFeedback` (DefaultExecutionOrder = 1000) висит на камере владельца
   всегда, даже пешком.** В каждом `LateUpdate` он вызывает `RemoveAppliedOffset()`, а тот
   при `_offsetApplied == false` принудительно возвращает `camera.fieldOfView = _baseFov`.
   Если этого не знать, слайдер FOV «не работает» (значение затирается в том же кадре).
   Решение: на входе в фоторежим компонент временно выключается (`enabled = false` →
   `OnDisable` снимает текущий offset позиции/крена/FOV и возвращает чистый base FOV),
   на выходе включается обратно. `ShipAltitudeAudio` не трогаем.
2. **`SpringArmCamera.LateUpdate` пропускает кадр при `Cursor.lockState != Locked`**,
   но во время активного драга мы сами ставим `CursorLockMode.Locked` (чтобы курсор не
   упирался в край экрана). Поэтому у `SpringArmCamera` добавлен явный флаг внешнего
   контроля `SetExternalCameraControl(bool)` — пока он `true`, `LateUpdate` пружины
   гарантированно пропускается независимо от курсора.
3. **`NetworkPlayer.Update` не проверяет `UIManager.IsGameplayInputBlocked()`** для
   движения/взаимодействий. Поэтому добавлен отдельный ранний гейт по
   `PhotoModeController.IsActive`: ввод обнуляется, но пешая физика (`ProcessMovement`
   с нулевым вводом) продолжает работать — персонаж не зависает в воздухе, если F10
   нажали в прыжке, и переходит в анимацию покоя.
4. **Пилот в корабле.** `ShipInputReader` читает WASD/QE/CV напрямую и включён на корабле.
   На входе в фоторежим он выключается, а кораблю один раз уходит нулевой `HelmInput`
   (`SendShipInput(0,...,false)`), иначе сервер удерживал бы последний ввод (heartbeat)
   и корабль продолжал бы тягу. На выходе `ShipInputReader` возвращается в исходное
   состояние. Мир/сеть при этом не ставятся на паузу.
5. **Floating Origin.** При rebase (F8/F9/серверный сдвиг) `SpringArmCamera` сдвигает
   свой `transform.position` через `TryApplyGlobalMotionCameraTranslation`. Контроллер
   в `LateUpdate` сравнивает фактическую позицию камеры с последней записанной и
   подхватывает дельту в `_orbitPivot` / `_freePos` — кадр сохраняется, камера не
   возвращается в досдвиговые координаты.
6. **Пост-эффекты DayNight.** Нельзя просто добавить свой `ColorAdjustments` с
   priority 600: URP смешивает Volume по `overrideState` каждого параметра, и
   перекрытие `colorFilter`/`hueShift` убило бы фазовый грейдинг и температуру.
   Наш Volume перекрывает только `postExposure`/`contrast`/`saturation`, и только когда
   пользователь реально сдвинул слайдер: значение = базовое значение активных чужих
   Volume (повторяем порядок URP) + поправка фоторежима. При нулевых поправках
   `overrideState = false` — картинка на входе 1:1 как в игре.
   DoF фоторежима (priority 600) штатно перекрывает `FocusVolume` (priority 300):
   Bokeh с ручными focusDistance/aperture или `Off`.

## 2. Управление

| Действие | Клавиша/кнопка |
|---|---|
| Войти / выйти из фоторежима | **F10** (или кнопка «Выйти», или **Esc** — панель снимается со стека `UIManager`) |
| Вращение камеры (орбита вокруг цели / обзор в свободной) | **ПКМ + мышь** (на время драга курсор Locked, чтобы не упираться в край окна) |
| Приближение/отдаление орбиты | **Колесо мыши** (дистанция 0.6–80 м) |
| Сдвиг кадра в орбите | **СКМ + мышь** (панорама пивота) |
| Свободная камера (вкл/выкл) | **V** или тумблер «Свободная камера» |
| Полёт (в свободной камере) | **WASD** — вперёд/назад/стрейф по взгляду, **Q/E** — вниз/вверх, **Shift** — ускорение ×3 |
| Поле зрения в свободной камере | **Колесо мыши** (20–110°) или слайдер «Поле зрения» |
| Скрыть персонажа | **C** или тумблер «Скрыть персонажа» |
| Скрыть весь интерфейс (чистый кадр) | **H** (панель скрывается, курсор Confined/невидим; H — вернуть) |
| Снимок | **Space** или кнопка «СДЕЛАТЬ СНИМОК» |
| Сброс настроек и кадра к входному состоянию | кнопка «СБРОС» |
| Открыть папку снимков | кнопка «ОТКРЫТЬ ПАПКУ СНИМКОВ» |

Мышь уважает `SettingsManager.MouseSensitivity` (масштаб от 3.0) и `InvertY`.

## 3. Что умеет панель

Строится в рантайме на uGUI (`PhotoModeCanvas`, ScreenSpaceOverlay, sortOrder 5000),
ассеты/префабы/UXML не нужны. Стиль — тёмное «стекло» в палитре liquid glass
(`ControlHintsUI`/UIv2): панель справа, авто-высота по контенту.

- **КАМЕРА:** поле зрения 20–110°, крен -45…45°, тумблер свободной камеры.
- **ПЕРСОНАЖ:** скрыть локального персонажа (все `Renderer` под корнем игрока;
  исходные `enabled` запоминаются и возвращаются точно).
- **ГЛУБИНА РЕЗКОСТИ:** тумблер DoF, фокус 0.5–200 м (логарифмический слайдер),
  диафрагма f/1.4–22. При выключенном DoF перекрывает нижний FocusVolume режимом
  `Off` (полностью резко). Дефолт DoF = `SettingsManager.DepthOfField`; фокус по
  умолчанию — дистанция до цели SpringArm (персонаж/корабль), не сквозь него.
- **ЦВЕТ:** экспозиция -2…+2 EV, контраст/насыщенность/температура/оттенок -100…100
  (аддитивно к DayNight/температуре; см. §1.6).
- **СНИМОК:** PNG в `Изображения/Project C/PhotoMode` (фолбэк —
  `Application.persistentDataPath/PhotoMode`), имя `ProjectC_yyyyMMdd_HHmmss_fff.png`.
  Снимок **всегда без UI**: панель и HUD скрываются на кадры захвата, затем
  возвращаются. `ScreenCapture.CaptureScreenshot(path, superSize)` (superSize по
  умолчанию 1, поле `screenshotSuperSize`).

## 4. Архитектура и файлы

| Файл | Назначение |
|---|---|
| `Assets/_Project/Scripts/PhotoMode/PhotoModeController.cs` | DDOL-синглтон (`RuntimeInitializeOnLoadMethod(AfterSceneLoad)`, `DefaultExecutionOrder(900)`): вход/выход, состояние камеры (орбита/свободная), ввод, коллизия орбиты, скрытие UI/персонажа, снимки, Floating Origin-дельта, интеграция с кораблём/`SpringArmCamera`/`ShipAltitudeCameraFeedback` |
| `Assets/_Project/Scripts/PhotoMode/PhotoModeUI.cs` | Рантайм-панель uGUI: слайдеры/тумблеры/кнопки, `Refresh(State)` без цикла событий, проверка «курсор над панелью» |
| `Assets/_Project/Scripts/PhotoMode/PhotoModePostFX.cs` | Рантайм-Volume (priority 600): DoF/ColorAdjustments/WhiteBalance, базовый расчёт цветокоррекции без мутации ассетов |
| `Assets/_Project/Scripts/Core/SpringArmCamera.cs` | +`SetExternalCameraControl(bool)` и guard в `LateUpdate` (4 строки) |
| `Assets/_Project/Scripts/Player/NetworkPlayer.cs` | +ранний гейт `PhotoModeController.IsActive` в `Update` (обнуление ввода + нулевой `ProcessMovement`) |
| `Assets/_Project/Scripts/Input/InputBindingsConfig.cs` + `Assets/_Project/Resources/InputBindingsConfig.asset` | +`GameAction.PhotoMode` (enum в конец, значение 28), дефолтный бинд `Key.F10` (категория UI, key 103) — переназначается в KeybindingsWindow |

Сцена/префабы/`.meta`/`.asmdef` **не менялись**. Скрипты попадают в `Assembly-CSharp`
автоматически; `.meta` сгенерирует Unity при импорте.

### Пайплайн кадра

1. `PhotoModeController.Update` (order 900): F10/Esc/хоткеи, мышь/колесо/движение,
   курсор (`EnforcePhotoCursor`), принудительный `Locked` на время драга.
2. `PhotoModeController.LateUpdate` (order 900):
   - подхват внешней дельты transform (Floating Origin rebase);
   - орбита: `Quaternion.Euler(pitch, yaw, 0) * forward`, позиция = `pivot - forward * dist`,
     `SphereCastNonAlloc` от пивота к камере с игнором персонажа/цели/NPC/CharacterController;
     свободная: `_freePos`;
   - `SetPositionAndRotation`, `camera.fieldOfView = photoFov`;
   - `PhotoModePostFX.Apply(...)`.
3. `SpringArmCamera.LateUpdate` пропущен (`_externalControl = true`).
4. `ShipAltitudeCameraFeedback` выключен на время фоторежима.

### Вход / выход

- Вход разрешён только в живой сессии: `UIManager.HasLiveGameplaySession`,
  курсор `Locked`, нет открытых панелей/внешних окон/текстового фокуса/админки F12,
  `NetworkPlayer.InputEnabled`, камера инициализирована.
- Вход: запоминается FOV/поза/рендеры/UI, выключается `ShipAltitudeCameraFeedback`,
  чужие uGUI-`Canvas` отключаются (`enabled=false`), а корни UI Toolkit-документов
  прячутся через `rootVisualElement.style.visibility = Hidden` + `pickingMode = Ignore`
  (без `UIDocument.enabled = false`: disable/re-enable сбрасывает панель/стили UI Toolkit
  и все окна всплывают без вёрстки; исходные `visibility`/`pickingMode` сохраняются и
  возвращаются). Далее создаётся `PhotoModeVolume` и панель,
  `UIManager.OpenPanel("PhotoMode", 1000, OnClose, canvas)` (блокирует
  `SkillInputService`/`IsGameplayInputBlocked`, Esc закрывает верхнюю панель).
- Выход (F10/Esc/кнопка/потеря сессии/смерть/деспавн): панель снимается через
  `UIManager.ClosePanel`, возвращаются `Canvas`/`visibility` UI Toolkit-корней, рендеры
  персонажа, `ShipInputReader`, FOV, `_springArm.SetExternalCameraControl(false)` +
  `Snap()`, `ShipAltitudeCameraFeedback` возвращается, Volume/UI уничтожаются. Курсор
  после `ClosePanel` штатно лочится в живой сессии (или остаётся свободным вне её).
- Принудительный выход при `!IsSpawned`/`!InputEnabled`/исчезновении панели из стека —
  очистка без исключений (null-safe).

## 5. Ограничения и осознанные решения

- **Мир не ставится на паузу** (`Time.timeScale` не меняется): MMO/сеть продолжают
  жить; локальный игрок не двигается и не взаимодействует, но гравитация/платформа
  продолжают работать. Смерть/респавн/деспавн автоматически закрывают фоторежим.
- **Отладочные OnGUI-оверлеи** (`ProjectCPerfHUD`, `DayNightController.showDebugOverlay`,
  Graphy и т.п.) не являются `Canvas`/`UIDocument` и не скрываются автоматически —
  выключите их перед съёмкой, если они включены.
- **Локализация:** строки панели — русские (как `ControlHintsUI`); ключи `Loc` не
  добавлялись, чтобы не трогать таблицы локализации в этом чейнже.
- **Снимки** сохраняются в исходном разрешении окна (опционально ×2 через
  `screenshotSuperSize` в инспекторе контроллера, которого нет в сцене — значение по
  умолчанию 1; при необходимости меняется в коде/дефолте).
- **Коллизия орбиты** — сфера 0.25 м от пивота, игнорирует персонажа/цель/NPC;
  свободная камера — noclip (без коллизии), как принято в фоторежимах.
- **F10 + Ctrl/Alt** игнорируется (Ctrl+F10 занят MotionBricks); переназначенная
  клавиша работает без этого исключения (кроме самого Key.F10).
- **Пилот в корабле:** фоторежим работает, но камера орбиты стартует вокруг
  `TargetTransform` (= `ShipRoot`) с высотой 4 м (как `lookAtHeightShip`); ввод корабля заглушен.

## 6. Изменённые/новые файлы (сводка)

- NEW `Assets/_Project/Scripts/PhotoMode/PhotoModeController.cs`
- NEW `Assets/_Project/Scripts/PhotoMode/PhotoModeUI.cs`
- NEW `Assets/_Project/Scripts/PhotoMode/PhotoModePostFX.cs`
- MOD `Assets/_Project/Scripts/Core/SpringArmCamera.cs` — внешний контроль (T-PHOTO01)
- MOD `Assets/_Project/Scripts/Player/NetworkPlayer.cs` — гейт ввода в `Update`
- MOD `Assets/_Project/Scripts/Input/InputBindingsConfig.cs` — `GameAction.PhotoMode` + дефолтный бинд
- MOD `Assets/_Project/Resources/InputBindingsConfig.asset` — запись action 28 / key F10 (103), категория UI (5)
- NEW `docs/world/photo_mode/README.md` (этот файл)

## 7. Проверка компиляции

- Агент: новые файлы прогнаны через Roslyn `csc` (Unity 6000.5.2f1 assemblies):
  **0 errors / 0 warnings** (в проверочной копии `GameAction.PhotoMode` подменялся на
  существующее значение, т.к. проверка шла против прошлой сборки `Assembly-CSharp.dll`).
- Полная компиляция в Unity — **за владельцем** (Editor MCP в момент работы не был
  подключён; Play Mode агент не запускает по правилам `dont-start-play` /
  `manual-playtest-only`).

## 8. Чек-лист ручной проверки (Play Mode — пользователь)

1. **Компиляция:** открыть Unity → дождаться импорта/компиляции → Console: 0 errors.
2. **Вход/выход:** встать на персонажа, `F10` → панель справа, HUD скрыт, курсор
   свободен; `F10` или `Esc` → панель закрыта, HUD вернулся, курсор снова захвачен,
   камера плавно вернулась к штатному spring-arm виду.
3. **Блокировка ввода:** в фоторежиме WASD/Space/F/E не двигают/не взаимодействуют;
   персонаж стоит (проверить также вход в прыжке — должен приземлиться, не висеть).
4. **Кадр:** ПКМ-драг вращает вокруг персонажа без упора в край экрана; колесо меняет
   дистанцию; СКМ-драг сдвигает пивот; орбита не проходит сквозь стены/пол.
5. **Свободная камера:** `V` → кадр не прыгает; WASD/Q/E/Shift летят, ПКМ обзор,
   колесо и слайдер меняют FOV; `V` обратно — кадр не прыгает.
6. **FOV:** слайдер «Поле зрения» меняет FOV и не затирается `ShipAltitudeCameraFeedback`
   (проверить и пешком, и в кресле пилота).
7. **Персонаж/UI:** `C` скрывает/возвращает персонажа (включая экипировку); `H` прячет
   панель (чистый вид), `H` возвращает; `Esc` из чистого вида закрывает фоторежим.
8. **Цвет/DoF:** выключить/включить DoF, покрутить фокус (по умолчанию резкий персонаж,
   фон размыт), диафрагму; экспозиция/контраст/насыщенность/температура/оттенок
   накладываются поверх дня/ночи/заката/температуры, при нулях картинка не меняется.
9. **Снимок:** `Space` / кнопка → файл появляется в `Изображения/Project C/PhotoMode`
   (или иной папке из статуса/кнопки «Открыть папку»), на снимке нет HUD/панели;
   кнопка «Открыть папку» открывает проводник.
10. **Floating Origin:** в фоторежиме нажать F8 (и F9) → кадр не дёргается/не улетает,
    консоль без ошибок новой логики; выйти — камера у игрока.
11. **Крайние случаи:** смерть/деспавн в фоторежиме → авто-выход, HUD/рендеры/курсор
    восстановлены; повторный вход работает; `F10` на главном меню/при открытом
    EscMenu/окне персонажа игнорируется; переназначение F10 в настройках работает.
12. **Корабль (опционально):** сесть в корабль, `F10` → корабль не реагирует на WASD
    (нулевой HelmInput), камера вокруг корабля; выход → управление вернулось.

## 9. История

| Дата | Автор | Изменения |
|---|---|---|
| 2026-12-19 | Mavis | T-PHOTO01: реализован фоторежим F10 поверх штатной SpringArmCamera (орбита/свободная камера, коллизия, скрытие персонажа/UI, DoF+цвет через рантайм-Volume, скриншоты PNG, интеграция с UI/вводом/кораблём/Floating Origin); Play Mode NOT RUN |
