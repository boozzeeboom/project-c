using UnityEngine;
using UnityEngine.UIElements;
using ProjectC.Ship;
using ProjectC.World.FloatingOrigin;

namespace ProjectC.Ship.UI
{
    /// <summary>
    /// ShipHudController — компактный полётный HUD, появляется только когда
    /// NetworkPlayer сидит в PilotSeatController. Заменяет ShipDebugHUD (F3) и
    /// MeziyStatusHUD_Legacy (F4). Только чтение из ShipController / WindManager /
    /// AltitudeCorridorSystem, никаких RPC.
    ///
    /// Архитектура: runtime-constructed VisualElement (как ShipKeyToast.cs).
    /// Не использует UXML/USS, всё в коде — проще менять, нет thin-strip багов.
    ///
    /// Иерархия root (5 колонок, см. docs/Ships/UI/HUD/00_OVERVIEW.md §3.2):
    ///   _root (top:8, height≈96, align-items:center)
    ///     └─ _centerRow (flex-row)
    ///         ├─ _colModules      (240px)   K1: модули
    ///         ├─ _colFlight       (200px)   K2: полёт (LIFT/TURN/PITCH/BANK)
    ///         ├─ _colSpeed        (180px)   K3: скорость (центр)
    ///         ├─ _colEnv       (220px)   K4: WIND + HDG + ALTITUDE
    ///         └─ _colDispatch     (200px)   K5: DISPATCHER/REGION/CORRIDOR (заглушки)
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    [DisallowMultipleComponent]
    public class ShipHudController : MonoBehaviour
    {
        [Header("Ссылки")]
        [Tooltip("UIDocument на этом GameObject. auto-cache в Awake.")]
        [SerializeField] private UIDocument _doc;

        [Header("Auto-spawn")]
        [Tooltip("Если PanelSettings не задан в Inspector, грузим по этому пути из Resources/.")]
        [SerializeField] private string _panelSettingsResourcePath = "UI/ShipHudPanelSettings";

        [Header("Размеры (см. §3.2 design doc)")]
        [SerializeField] private float _rootTopOffset = 8f;
        [SerializeField] private float _rootHeight = 62f;  // S-HUD-03b fix: 96→62 (x1.5 уменьшение)

        // Стек построения (5-step guards по project-c-ui-toolkit-runtime §0)
        private bool _built = false;
        private bool _wasShown = false;

        // Root-элементы (построены в TryBuild)
        private VisualElement _root;
        private VisualElement _centerRow;
        private IVisualElementScheduledItem _hudFade; // T-UI22 S2: кадр fade-in HUD
        private VisualElement _colModules;
        private VisualElement _colFlight;
        private VisualElement _colSpeed;
        private VisualElement _colEnv;
        private VisualElement _colDispatch;

        // S-HUD-03b: Speed column (K3)
        private Label _speedValueLabel;
        private VisualElement _speedBarFill;
        private Label _maxSpeedLabel;

        // Hull display between speed and fuel (T-HULL)
        private VisualElement _hullBarFill;
        private Label _hullLabel;

        // Fuel display under speed (K3-b)
        private VisualElement _fuelBarFill;
        private Label _fuelLabel;
        private VisualElement _refuelDot;   // зелёный кружок при заправке
        private Label _refuelLabel;          // "REFUEL +2.0/s"

        // ENGINE-STATE: статус двигателя под топливом (K3-c)
        private Label _engineStatusLabel;

        // S-HUD-03c: Flight column (K2) — 4 строки LIFT/TURN/PITCH/BANK
        // Каждый элемент — массив [lift, turn, pitch, bank]
        private Label[] _flightLabels;     // левая часть "LIFT" / "TURN" / ...
        private Label[] _flightValues;     // правая "+1.2" / "30°/s" / ...
        private VisualElement[] _flightNegFill;  // bar левый сегмент (отрицательный)
        private VisualElement[] _flightPosFill;  // bar правый сегмент (положительный)

        // S-HUD-03d: Modules column (K1) — контейнер для строк модулей
        private VisualElement _modulesContainer;

        // S-HUD-03e: Environment column (K4) — WIND + HDG + ALTITUDE
        private Label _windSpeedLabel;
        private VisualElement _windCompass;
        private float _lastCompassAngle = -999f;
        // WORLD-COMPASS fix: в штиль направления ветра нет — стрелку не рисуем
        private bool _windCalm = true;
        private bool _lastWindCalm = true;

        // WORLD-COMPASS: курс относительно мирового севера (K4, HDG row)
        private Label _headingLabel;
        private VisualElement _headingRose;
        private float _lastHeading = -999f;

        // WORLD-MAP-BEARING: пеленг на выбранную метку карты (K4, TGT row)
        private VisualElement _tgtRow;
        private Label _tgtLabel;
        private ProjectC.World.ChartMarkManager _markManager;
        private Label _altValueLabel;
        private Label _altCorridorLabel;
        private VisualElement _altBarFill; // сюда добавляются/удаляются строки

        // S-HUD-03e-v2: Wind corridor label (SplineWindZone)
        private Label _windCorridorLabel;

        // LocalPlayer (кешируем после нахождения; null если не найден)
        private ProjectC.Player.NetworkPlayer _localPlayer;

        // T-PERF42: полётный HUD пересобирался каждый кадр (тексты, модули, Q()-поиски),
        // что держало UIElements.UpdatePanels/RepaintPanels и UpdateLayout горячими всё
        // время полёта. Барометр/цифры не нужны на 60 Гц — 10 Гц достаточно.
        private const float RefreshInterval = 0.1f;
        private float _nextRefreshAt;
        private Label _windDirLabel;
        private readonly System.Text.StringBuilder _moduleSignature = new System.Text.StringBuilder(160);
        private string _lastModuleSignature = string.Empty;

        private void Awake()
        {
            // S-HUD-03a: cache UIDocument, fallback PanelSettings, persist scene
            if (_doc == null) _doc = GetComponent<UIDocument>();
            bool docFound = _doc != null;
            bool psFromInspector = docFound && _doc.panelSettings != null;

            // FALLBACK PanelSettings (как ShipKeyToast.cs — критично для не-thin-strip)
            if (_doc != null && _doc.panelSettings == null)
            {
                var ps = Resources.Load<PanelSettings>(_panelSettingsResourcePath);
                if (ps != null) _doc.panelSettings = ps;
                else Debug.LogWarning($"[ShipHudController] PanelSettings not found at Resources/{_panelSettingsResourcePath} — HUD не отрисуется.");
            }

            // DontDestroyOnLoad только для root GO (per project-c-ui-toolkit-runtime §3.2)
            if (transform.parent == null && Application.isPlaying)
            {
                DontDestroyOnLoad(gameObject);
            }
        }

        private void Update()
        {
            // S-HUD-03a: 5-step guard (panelSettings обязателен ДО построения дерева)
            if (!_built)
            {
                TryBuild();
                if (!_built) { /* guards не прошли — попробуем на следующем кадре */ return; }
                Debug.Log("[ShipHudController] TryBuild SUCCESS — HUD дерево построено.");
            }

            // 1. Найти локального игрока (race-handling: не заспавнен = HUD скрыт)
            EnsureLocalPlayer();
            if (_localPlayer == null)
            {
                if (_wasShown) SetVisible(false);
                return;
            }

            // 2. Видимость по состоянию
            bool shouldShow = _localPlayer.IsInShip && _localPlayer.CurrentShip != null;
            if (shouldShow != _wasShown)
            {
                Debug.Log($"[ShipHudController] SetVisible({shouldShow}): IsInShip={_localPlayer.IsInShip}, CurrentShip={(_localPlayer.CurrentShip != null ? _localPlayer.CurrentShip.name : "null")}");
                SetVisible(shouldShow);
            }
            if (!shouldShow) return;

            // 3. Обновить данные (T-PERF42: 10 Гц вместо каждого кадра)
            if (Time.unscaledTime < _nextRefreshAt) return;
            _nextRefreshAt = Time.unscaledTime + RefreshInterval;
            Refresh(_localPlayer.CurrentShip);
        }

        /// <summary>
        /// TryBuild — 5-step guard per project-c-ui-toolkit-runtime §0.
        /// Шаги 1-3: doc + rootVE + panelSettings (без panelSettings рендер невозможен).
        /// Шаг 4: styleSheets (нет — runtime-constructed, USS не используем).
        /// Шаг 5: Inspector binding (делается в scene placement S-HUD-04).
        /// </summary>
        private void TryBuild()
        {
            // S-HUD-03a debug guard chain
            if (_doc == null) { Debug.LogWarning("[ShipHudController] TryBuild BLOCKED: _doc == null (Awake не нашёл UIDocument?)"); return; }
            if (_doc.rootVisualElement == null) { Debug.LogWarning("[ShipHudController] TryBuild BLOCKED: rootVisualElement == null (UIDocument не инициализирован)"); return; }
            if (_doc.panelSettings == null) { Debug.LogWarning("[ShipHudController] TryBuild BLOCKED: panelSettings == null (ShipHudPanelSettings не загружен)"); return; }

            // Root — absolute-positioned overlay, top-anchored, центрированный по горизонтали
            _root = new VisualElement { name = "ship-hud-root", pickingMode = PickingMode.Ignore };
            _root.style.position = Position.Absolute;
            _root.style.top = _rootTopOffset;
            _root.style.left = 0;
            _root.style.right = 0;
            _root.style.height = _rootHeight;
            _root.style.alignItems = Align.Center;      // горизонтальное центрирование centerRow
            _root.style.justifyContent = Justify.Center;
            _root.style.display = DisplayStyle.None;     // по умолчанию скрыт — покажется когда IsInShip

            // CenterRow — flex-row, все 5 колонок внутри
            _centerRow = new VisualElement { name = "ship-hud-row" };
            _centerRow.style.flexDirection = FlexDirection.Row;
            _centerRow.style.height = Length.Percent(100);
            _centerRow.style.alignItems = Align.Center;
            // T-UI22 S2: veil-подложка под колонки — на ярком небе белый текст без подложки не читался.
            _centerRow.style.backgroundColor = new StyleColor(new Color(12f / 255f, 20f / 255f, 32f / 255f, 0.72f));
            _centerRow.style.borderTopWidth = 1; _centerRow.style.borderBottomWidth = 1;
            _centerRow.style.borderLeftWidth = 1; _centerRow.style.borderRightWidth = 1;
            var plateLine = new StyleColor(new Color(70f / 255f, 89f / 255f, 112f / 255f, 0.5f));
            _centerRow.style.borderTopColor = plateLine; _centerRow.style.borderBottomColor = plateLine;
            _centerRow.style.borderLeftColor = plateLine; _centerRow.style.borderRightColor = plateLine;
            _centerRow.style.borderTopLeftRadius = 14; _centerRow.style.borderTopRightRadius = 4;
            _centerRow.style.borderBottomLeftRadius = 4; _centerRow.style.borderBottomRightRadius = 14;
            _centerRow.style.paddingLeft = 10; _centerRow.style.paddingRight = 10;
            _centerRow.style.paddingTop = 4; _centerRow.style.paddingBottom = 4;

            // 5 колонок
            _colModules   = MakeColumn("col-modules",   240f, flexShrink: 1f);
            _colFlight    = MakeColumn("col-flight",    200f, flexShrink: 0f);  // критические данные — не сжимаем
            _colSpeed     = MakeColumn("col-speed",     180f, flexShrink: 0f);
            _colEnv       = MakeColumn("col-env",       220f, flexShrink: 1f);
            _colDispatch  = MakeColumn("col-dispatch",  200f, flexShrink: 1f);

            // S-HUD-03b: наполнить _colSpeed (K3 — скорость, центр)
            BuildSpeedColumn();

            // S-HUD-03c: наполнить _colFlight (K2 — полёт, левая)
            BuildFlightColumn();

            // S-HUD-03d: наполнить _colModules (K1 — модули, самая левая)
            BuildModulesColumn();

            // S-HUD-03e: наполнить _colEnv (K4 — WIND + ALTITUDE)
            BuildEnvColumn();

            // S-HUD-03f: наполнить _colDispatch (K5 — заглушки)
            BuildDispatchColumn();

            _centerRow.Add(_colModules);
            _centerRow.Add(_colFlight);
            _centerRow.Add(_colSpeed);
            _centerRow.Add(_colEnv);
            _centerRow.Add(_colDispatch);
            _root.Add(_centerRow);

            _doc.rootVisualElement.Add(_root);

            _built = true;
            Debug.Log("[ShipHudController] TryBuild: built (5 empty columns). Колонки пустые до S-HUD-03b..f.");
        }

        private VisualElement MakeColumn(string name, float widthPx, float flexShrink)
        {
            var col = new VisualElement { name = name };
            col.style.width = widthPx;
            col.style.height = Length.Percent(100);
            col.style.flexShrink = flexShrink;
            col.style.flexDirection = FlexDirection.Column;
            col.style.justifyContent = Justify.FlexStart;
            col.style.alignItems = Align.Stretch;          // дети заполняют по ширине
            col.style.marginLeft = 4;
            col.style.marginRight = 4;
            return col;
        }

        private void SetVisible(bool visible)
        {
            if (_root == null) return;
            _root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            // T-UI22 S2: корень HUD — всегда Ignore: полноширинный прозрачный корень с Position
            // перехватывал клики мира сквозь HUD (HUD неинтерактивен, кликабельны только дети).
            _root.pickingMode = PickingMode.Ignore;
            _wasShown = visible;
            if (visible)
            {
                _nextRefreshAt = 0f;
                PlayHudIn();
            }
        }

        // T-UI22 S2: появление HUD — короткий fade .18с (reduced — мгновенно).
        private void PlayHudIn()
        {
            _hudFade?.Pause();
            if (ProjectC.UI.UiMotion.Reduced || _root.panel == null)
            {
                _root.style.opacity = 1f;
                return;
            }
            _root.style.opacity = 0f;
            float t = 0f;
            const float duration = 0.18f;
            _hudFade = _root.schedule.Execute(() =>
            {
                t += 0.016f;
                float k = Mathf.Clamp01(t / duration);
                float e = 1f - (1f - k) * (1f - k) * (1f - k);
                _root.style.opacity = e;
                if (k >= 1f)
                {
                    _hudFade?.Pause();
                    _root.style.opacity = 1f;
                }
            }).Every(16);
        }

        /// <summary>
        /// Найти локального NetworkPlayer (того, чьим IsOwner=true).
        /// Кешируем после первого нахождения. Если singleton ещё не спавнен (race при
        /// scene transition), возвращаем null → HUD скрыт.
        /// </summary>
        private void EnsureLocalPlayer()
        {
            if (_localPlayer != null) return;
            var nm = Unity.Netcode.NetworkManager.Singleton;
            if (nm == null || !nm.IsListening) return;
            var players = nm.SpawnManager?.PlayerObjects;
            if (players == null) return;
            foreach (var no in players)
            {
                if (no == null) continue;
                var np = no.GetComponent<ProjectC.Player.NetworkPlayer>();
                if (np != null && np.IsOwner) { _localPlayer = np; return; }
            }
        }

        /// <summary>
        /// Refresh — обновляет цифры/бары в колонках. S-HUD-03a: пустой.
        /// S-HUD-03b..f добавят UpdateSpeedColumn, UpdateFlightColumn, и т.д.
        /// </summary>
        private void Refresh(ProjectC.Player.ShipController ship)
        {
            UpdateSpeedColumn(ship);
            UpdateFlightColumn(ship);
            UpdateModulesColumn(ship);
            UpdateEnvColumn(ship);
            UpdateDispatchColumn(ship);  // T-DOCK-HUD-2 / T-COMM-01: docking + ship radio status
        }

        // ==================== S-HUD-03b: Speed (K3) ====================

        /// <summary>
        /// Построить визуальные элементы колонки скорости (вызывается 1 раз в TryBuild).
        /// _colSpeed уже создан как flex-контейнер. Добавляем дочерние VEs.
        /// </summary>
        private void BuildSpeedColumn()
        {
            if (_colSpeed == null) return;

            // SPEED цифра (крупный текст)
            _speedValueLabel = new Label { name = "speed-value" };
            _speedValueLabel.text = "SPEED\n0 км/ч";
            _speedValueLabel.style.fontSize = 18;                  // 26→18 (x1.5)
            _speedValueLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _speedValueLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            _speedValueLabel.style.color = Color.white;
            _speedValueLabel.style.marginBottom = 3;
            _colSpeed.Add(_speedValueLabel);

            // Progress bar (горизонтальный)
            var barTrack = new VisualElement { name = "speed-bar-track" };
            barTrack.style.height = 4;                              // 6→4
            barTrack.style.minHeight = 4;
            barTrack.style.backgroundColor = new Color(0.08f, 0.10f, 0.14f, 0.8f);
            barTrack.style.borderTopLeftRadius = 2;
            barTrack.style.borderTopRightRadius = 2;
            barTrack.style.borderBottomLeftRadius = 2;
            barTrack.style.borderBottomRightRadius = 2;
            barTrack.style.overflow = Overflow.Hidden;
            barTrack.style.flexShrink = 0;

            _speedBarFill = new VisualElement { name = "speed-bar-fill" };
            _speedBarFill.style.height = Length.Percent(100);
            _speedBarFill.style.width = Length.Percent(0);
            _speedBarFill.style.backgroundColor = new Color(0.31f, 0.78f, 0.47f); // зелёный
            barTrack.Add(_speedBarFill);
            _colSpeed.Add(barTrack);

            // MAX текст
            _maxSpeedLabel = new Label { name = "speed-max" };
            _maxSpeedLabel.text = "MAX 0 км/ч";
            _maxSpeedLabel.style.fontSize = 8;                     // 10→8
            _maxSpeedLabel.style.color = new Color(1, 1, 1, 0.5f);
            _maxSpeedLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            _maxSpeedLabel.style.marginTop = 1;
            _colSpeed.Add(_maxSpeedLabel);

            // ── HULL bar (T-HULL: между скоростью и топливом) ──
            var hullTrack = new VisualElement { name = "hull-bar-track" };
            hullTrack.style.height = 3;
            hullTrack.style.minHeight = 3;
            hullTrack.style.marginTop = 2;
            hullTrack.style.backgroundColor = new Color(0.08f, 0.10f, 0.14f, 0.8f);
            hullTrack.style.borderTopLeftRadius = 2;
            hullTrack.style.borderTopRightRadius = 2;
            hullTrack.style.borderBottomLeftRadius = 2;
            hullTrack.style.borderBottomRightRadius = 2;
            hullTrack.style.overflow = Overflow.Hidden;
            hullTrack.style.flexShrink = 0;

            _hullBarFill = new VisualElement { name = "hull-bar-fill" };
            _hullBarFill.style.height = Length.Percent(100);
            _hullBarFill.style.width = Length.Percent(100);
            _hullBarFill.style.backgroundColor = new Color(0.55f, 0.75f, 0.85f); // стально-голубой
            hullTrack.Add(_hullBarFill);
            _colSpeed.Add(hullTrack);

            // HULL текст
            _hullLabel = new Label { name = "hull-label" };
            _hullLabel.text = "HULL 100/100";
            _hullLabel.style.fontSize = 8;
            _hullLabel.style.color = new Color(1, 1, 1, 0.85f);
            _hullLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            _hullLabel.style.marginTop = 1;
            _colSpeed.Add(_hullLabel);

            // ── FUEL bar (под MAX) ──
            var fuelTrack = new VisualElement { name = "fuel-bar-track" };
            fuelTrack.style.height = 3;
            fuelTrack.style.minHeight = 3;
            fuelTrack.style.marginTop = 2;
            fuelTrack.style.backgroundColor = new Color(0.08f, 0.10f, 0.14f, 0.8f);
            fuelTrack.style.borderTopLeftRadius = 2;
            fuelTrack.style.borderTopRightRadius = 2;
            fuelTrack.style.borderBottomLeftRadius = 2;
            fuelTrack.style.borderBottomRightRadius = 2;
            fuelTrack.style.overflow = Overflow.Hidden;
            fuelTrack.style.flexShrink = 0;

            _fuelBarFill = new VisualElement { name = "fuel-bar-fill" };
            _fuelBarFill.style.height = Length.Percent(100);
            _fuelBarFill.style.width = Length.Percent(100);
            _fuelBarFill.style.backgroundColor = new Color(0.2f, 0.6f, 1.0f); // синий
            fuelTrack.Add(_fuelBarFill);
            _colSpeed.Add(fuelTrack);

            // FUEL текст + refuel строка
            _fuelLabel = new Label { name = "fuel-label" };
            _fuelLabel.text = "FUEL 100/100";
            _fuelLabel.style.fontSize = 8;
            _fuelLabel.style.color = new Color(1, 1, 1, 0.85f);
            _fuelLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            _fuelLabel.style.marginTop = 1;
            _colSpeed.Add(_fuelLabel);

            // REFUEL строка (скрыта, показывается только при isRefueling)
            var refuelRow = new VisualElement { name = "refuel-row" };
            refuelRow.style.flexDirection = FlexDirection.Row;
            refuelRow.style.justifyContent = Justify.Center;
            refuelRow.style.alignItems = Align.Center;
            refuelRow.style.marginTop = 1;
            refuelRow.style.display = DisplayStyle.None;

            _refuelDot = new VisualElement { name = "refuel-dot" };
            _refuelDot.style.width = 6;
            _refuelDot.style.height = 6;
            _refuelDot.style.minWidth = 6;
            _refuelDot.style.minHeight = 6;
            _refuelDot.style.borderTopLeftRadius = 3;
            _refuelDot.style.borderTopRightRadius = 3;
            _refuelDot.style.borderBottomLeftRadius = 3;
            _refuelDot.style.borderBottomRightRadius = 3;
            _refuelDot.style.backgroundColor = new Color(0.31f, 0.78f, 0.47f); // зелёный
            _refuelDot.style.flexShrink = 0;
            _refuelDot.style.marginRight = 3;
            refuelRow.Add(_refuelDot);

            _refuelLabel = new Label { name = "refuel-label" };
            _refuelLabel.text = "REFUEL +2.0/s";
            _refuelLabel.style.fontSize = 7;
            _refuelLabel.style.color = new Color(0.31f, 0.78f, 0.47f);
            _refuelLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            refuelRow.Add(_refuelLabel);

            _colSpeed.Add(refuelRow);

            // ── ENGINE STATUS (под FUEL/REFUEL) ──
            _engineStatusLabel = new Label { name = "engine-status" };
            _engineStatusLabel.text = "ENGINE OFF";
            _engineStatusLabel.style.fontSize = 8;
            _engineStatusLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            _engineStatusLabel.style.marginTop = 2;
            _colSpeed.Add(_engineStatusLabel);
        }

        /// <summary>
        /// Обновить данные скорости (вызывается каждый кадр когда IsInShip == true).
        /// </summary>
        private void UpdateSpeedColumn(ProjectC.Player.ShipController ship)
        {
            if (_speedValueLabel == null || ship == null) return;

            // Только forward component (W/S) → км/ч
            float speedKmh = Mathf.Abs(ship.ForwardSpeedMps) * 3.6f;
            float maxSpeedKmh = ship.MaxSpeed * 3.6f;

            _speedValueLabel.text = $"SPEED\n{speedKmh:F0} км/ч";
            _maxSpeedLabel.text = $"MAX {maxSpeedKmh:F0} км/ч";

            float fill = maxSpeedKmh > 1f ? Mathf.Clamp01(speedKmh / maxSpeedKmh) : 0f;
            _speedBarFill.style.width = Length.Percent(fill * 100f);

            Color barColor;
            if (fill < 0.5f) barColor = new Color(0.31f, 0.78f, 0.47f);
            else if (fill < 0.8f) barColor = new Color(0.94f, 0.78f, 0.31f);
            else barColor = new Color(0.86f, 0.31f, 0.31f);
            _speedBarFill.style.backgroundColor = barColor;

            // ── HULL: bar + label (T-HULL) ──
            var hull = ship.Hull;
            if (hull != null && _hullBarFill != null)
            {
                int cur = hull.CurrentHull;
                int max = hull.MaxHull;
                float hullPct = max > 0 ? Mathf.Clamp01((float)cur / max) : 0f;
                _hullBarFill.style.width = Length.Percent(hullPct * 100f);

                // Цвет: зелёный > 0.5, жёлтый > 0.25, красный ≤ 0.25 (0 = сломан)
                Color hullColor;
                if (hullPct > 0.5f) hullColor = new Color(0.31f, 0.78f, 0.47f);
                else if (hullPct > 0.25f) hullColor = new Color(0.94f, 0.78f, 0.31f);
                else hullColor = new Color(0.86f, 0.31f, 0.31f);
                _hullBarFill.style.backgroundColor = hullColor;

                _hullLabel.text = hull.IsBroken ? $"HULL СЛОМАН" : $"HULL {cur}/{max}";
                _hullLabel.style.color = hull.IsBroken
                    ? new Color(0.86f, 0.31f, 0.31f)
                    : new Color(1, 1, 1, 0.85f);
            }
            else if (_hullBarFill != null)
            {
                // Нет ShipHull — скрываем полоску
                _hullBarFill.style.width = Length.Percent(0);
                if (_hullLabel != null) _hullLabel.text = "HULL —";
            }

            // ── FUEL: bar + label + refuel indicator ──
            // T-SHIP-FIX06: telemetry-first — локальная копия FuelSystem на клиенте stale
            // (сервер мутирует только свою). Fallback на локальную — host-edge / телеметрия не пришла.
            var fs = ship.FuelSystem;
            var teleClient = ProjectC.Ship.Client.ShipTelemetryClientState.Instance;
            var tstate = teleClient != null
                ? teleClient.GetShipState(ship.NetworkObjectId)
                : (ProjectC.Ship.Network.ShipTelemetryState?)null;
            if (tstate.HasValue || fs != null)
            {
                float fuelPct, fuelCur, fuelMaxV, refuelRate;
                bool isRefuel;
                if (tstate.HasValue)
                {
                    fuelPct = Mathf.Clamp01(tstate.Value.fuelNormalized);
                    fuelMaxV = tstate.Value.fuelMax;
                    fuelCur = fuelPct * fuelMaxV;
                    isRefuel = (tstate.Value.flags & ProjectC.Ship.Network.ShipTelemetryState.FlagRefueling) != 0;
                    refuelRate = fs != null ? fs.AtmosphericRefuelRate : 0f;
                }
                else
                {
                    fuelPct = fs.FuelPercent;
                    fuelCur = fs.CurrentFuel;
                    fuelMaxV = fs.MaxFuel;
                    isRefuel = fs.isRefueling;
                    refuelRate = fs.AtmosphericRefuelRate;
                }

                _fuelBarFill.style.width = Length.Percent(fuelPct * 100f);

                // Цвет fuel bar: зелёный > 0.4, жёлтый > 0.2, красный
                Color fuelColor;
                if (fuelPct > 0.4f) fuelColor = new Color(0.31f, 0.78f, 0.47f);
                else if (fuelPct > 0.2f) fuelColor = new Color(0.94f, 0.78f, 0.31f);
                else fuelColor = new Color(0.86f, 0.31f, 0.31f);
                _fuelBarFill.style.backgroundColor = fuelColor;

                _fuelLabel.text = $"FUEL {fuelCur:F0}/{fuelMaxV:F0}";

                // REFUEL indicator
                var refuelRow = _colSpeed?.Q("refuel-row");
                if (refuelRow != null)
                {
                    refuelRow.style.display = isRefuel ? DisplayStyle.Flex : DisplayStyle.None;
                    if (isRefuel && _refuelLabel != null)
                    {
                        _refuelLabel.text = $"REFUEL +{refuelRate:F1}/s";
                    }
                }
            }

            // ── ENGINE STATUS ──
            if (_engineStatusLabel != null)
            {
                bool engineOn = ship.IsEngineRunning;
                _engineStatusLabel.text = engineOn ? "ENGINE ON" : "ENGINE OFF";
                _engineStatusLabel.style.color = engineOn
                    ? new Color(0.31f, 0.78f, 0.47f)   // зелёный
                    : new Color(0.86f, 0.31f, 0.31f);   // красный
            }
        }

        // ==================== S-HUD-03c: Flight (K2) ====================

        /// <summary>
        /// Имена строк и их единицы измерения для Flight колонки.
        /// </summary>
        private static readonly string[] FlightNames = { "LIFT", "TURN", "PITCH", "BANK" };

        private void BuildFlightColumn()
        {
            if (_colFlight == null) return;
            int n = FlightNames.Length;

            _flightLabels   = new Label[n];
            _flightValues   = new Label[n];
            _flightNegFill  = new VisualElement[n];
            _flightPosFill  = new VisualElement[n];

            // Header
            var hdr = new Label { name = "flight-header", text = "FLIGHT" };
            hdr.style.fontSize = 8;
            hdr.style.color = new Color(1, 1, 1, 0.6f);
            hdr.style.unityTextAlign = TextAnchor.MiddleLeft;
            hdr.style.marginBottom = 1;
            hdr.style.marginLeft = 2;
            _colFlight.Add(hdr);

            for (int i = 0; i < n; i++)
            {
                var row = new VisualElement { name = FlightNames[i] };
                row.style.flexDirection = FlexDirection.Column;
                // Каждая строка: [label  |  value] + [bar: neg│pos]
                row.style.height = 13;
                row.style.flexShrink = 0;
                row.style.marginBottom = 0;
                row.style.marginLeft = 2;
                row.style.marginRight = 2;

                // Верхняя строка: имя + число
                var topLine = new VisualElement { name = FlightNames[i] + "-top" };
                topLine.style.flexDirection = FlexDirection.Row;
                topLine.style.justifyContent = Justify.SpaceBetween;
                topLine.style.width = Length.Percent(100);
                topLine.style.height = 10;

                var nameLabel = new Label { name = FlightNames[i] + "-label" };
                nameLabel.text = FlightNames[i];
                nameLabel.style.fontSize = 9;
                nameLabel.style.color = new Color(1, 1, 1, 0.85f);
                nameLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
                nameLabel.style.unityTextAlign = TextAnchor.MiddleLeft;
                nameLabel.style.flexShrink = 0;
                _flightLabels[i] = nameLabel;
                topLine.Add(nameLabel);

                var valLabel = new Label { name = FlightNames[i] + "-val" };
                valLabel.text = "0.0";
                valLabel.style.fontSize = 9;
                valLabel.style.color = new Color(1, 1, 1, 0.85f);
                valLabel.style.unityTextAlign = TextAnchor.MiddleRight;
                valLabel.style.flexShrink = 0;
                _flightValues[i] = valLabel;
                topLine.Add(valLabel);

                row.Add(topLine);

                // Bar line: center-zero (neg│pos)
                var barLine = new VisualElement { name = FlightNames[i] + "-bar" };
                barLine.style.flexDirection = FlexDirection.Row;
                barLine.style.height = 3;
                barLine.style.minHeight = 3;
                barLine.style.backgroundColor = new Color(0.08f, 0.10f, 0.14f, 0.6f);
                barLine.style.borderTopLeftRadius = 1;
                barLine.style.borderTopRightRadius = 1;
                barLine.style.borderBottomLeftRadius = 1;
                barLine.style.borderBottomRightRadius = 1;
                barLine.style.overflow = Overflow.Hidden;
                barLine.style.flexShrink = 0;
                barLine.style.width = Length.Percent(100);

                // neg fill (red, left side)
                var neg = new VisualElement { name = FlightNames[i] + "-neg" };
                neg.style.height = Length.Percent(100);
                neg.style.width = Length.Percent(0);
                neg.style.backgroundColor = new Color(0.86f, 0.31f, 0.31f, 0.9f);
                _flightNegFill[i] = neg;
                barLine.Add(neg);

                // center marker (always visible)
                var ctr = new VisualElement { name = FlightNames[i] + "-ctr" };
                ctr.style.width = 2;
                ctr.style.height = Length.Percent(100);
                ctr.style.backgroundColor = new Color(1, 1, 1, 0.35f);
                ctr.style.flexShrink = 0;
                barLine.Add(ctr);

                // pos fill (green, right side)
                var pos = new VisualElement { name = FlightNames[i] + "-pos" };
                pos.style.height = Length.Percent(100);
                pos.style.width = Length.Percent(0);
                pos.style.backgroundColor = new Color(0.31f, 0.78f, 0.47f, 0.9f);
                _flightPosFill[i] = pos;
                barLine.Add(pos);

                row.Add(barLine);
                _colFlight.Add(row);
            }
        }

        /// <summary>
        /// Обновить 4 строки полётных данных каждый кадр.
        /// </summary>
        private void UpdateFlightColumn(ProjectC.Player.ShipController ship)
        {
            if (_flightLabels == null || ship == null) return;

            // LIFT: VerticalSpeed (м/с), range ±10
            UpdateFlightRow(0, ship.VerticalSpeed, 10f, " м/с");

            // TURN: angularVelocity.y (rad/s → deg/s), range ±180
            float yawDeg = ship.AngularVelocity.y * Mathf.Rad2Deg;
            UpdateFlightRow(1, yawDeg, 180f, "°/с");

            // PITCH: nose up/down in deg, range ±20 (maxPitchAngle)
            UpdateFlightRow(2, ship.PitchAngleDegrees, 20f, "\u00B0");

            // BANK: roll in deg, range ±90
            UpdateFlightRow(3, ship.RollAngleDegrees, 90f, "\u00B0");
        }

        private void UpdateFlightRow(int idx, float value, float range, string unit)
        {
            if (idx < 0 || idx >= _flightLabels.Length) return;

            string sign = value >= 0f ? "+" : "";
            _flightValues[idx].text = $"{sign}{value:F1}{unit}";
            _flightLabels[idx].text = FlightNames[idx];

            // Center-zero bar: value от -range до +range
            float clamped = Mathf.Clamp(value, -range, range);
            float pct = range > 0.01f ? clamped / range : 0f; // -1..+1

            if (pct >= 0f)
            {
                _flightNegFill[idx].style.width = Length.Percent(0);
                _flightPosFill[idx].style.width = Length.Percent(pct * 50f);
            }
            else
            {
                _flightNegFill[idx].style.width = Length.Percent(Mathf.Abs(pct) * 50f);
                _flightPosFill[idx].style.width = Length.Percent(0);
            }
        }

        // ==================== S-HUD-03d: Modules (K1) ====================

        private void BuildModulesColumn()
        {
            if (_colModules == null) return;

            // Header
            var hdr = new Label { name = "modules-header", text = "MODULES" };
            hdr.style.fontSize = 8;
            hdr.style.color = new Color(1, 1, 1, 0.6f);
            hdr.style.unityTextAlign = TextAnchor.MiddleLeft;
            hdr.style.marginBottom = 1;
            hdr.style.marginLeft = 2;
            _colModules.Add(hdr);

            // Container for rows (ребуилдится каждый кадр в UpdateModulesColumn)
            _modulesContainer = new VisualElement { name = "modules-rows" };
            _modulesContainer.style.flexDirection = FlexDirection.Column;
            _modulesContainer.style.alignItems = Align.Stretch;
            _modulesContainer.style.overflow = Overflow.Hidden;
            _modulesContainer.style.flexShrink = 1;
            _modulesContainer.style.flexGrow = 1;
            _colModules.Add(_modulesContainer);

            // "+N more" label (скрыт, показывается если слотов > 4)
            // Создаётся в Build, текст обновляется в Update
            var moreLabel = new Label { name = "modules-more", text = "" };
            moreLabel.style.fontSize = 7;
            moreLabel.style.color = new Color(1, 1, 1, 0.4f);
            moreLabel.style.display = DisplayStyle.None;
            _modulesContainer.Add(moreLabel);
        }

        private void UpdateModulesColumn(ProjectC.Player.ShipController ship)
        {
            if (_modulesContainer == null || ship == null) return;

            var mm = ship.ShipModuleManager;
            if (mm == null || mm.slots == null)
            {
                if (_lastModuleSignature.Length > 0)
                {
                    _modulesContainer.Clear();
                    _lastModuleSignature = string.Empty;
                }
                return;
            }

            var activator = ship.MeziyModuleActivator;

            // T-PERF42: строки модулей пересобирались каждый кадр (Clear + новые
            // VisualElement/Label = GC и полный layout UI Toolkit). Пересборка только
            // при смене состава/состояния/перегрева — на 10 Гц это заметно дешевле.
            System.Text.StringBuilder signature = _moduleSignature;
            signature.Clear();
            const int maxVisible = 4;
            int occupiedCount = 0;
            int visibleCount = 0;
            for (int i = 0; i < mm.slots.Count; i++)
            {
                var slot = mm.slots[i];
                if (slot == null || !slot.isOccupied) continue;
                occupiedCount++;
                if (visibleCount >= maxVisible) continue;
                visibleCount++;
                var module = slot.installedModule;
                if (module == null) continue;
                signature.Append(module.moduleId).Append('|');
                var state = activator != null ? activator.GetState(module.moduleId) : null;
                if (state != null)
                {
                    signature.Append(state.isActive ? 'A' : 'a').Append(state.isOnCooldown ? 'C' : 'c');
                    if (state.isActive)
                        signature.Append(Mathf.RoundToInt(activator.GetOverheatProgress(module.moduleId) * 100f));
                }
            }
            signature.Append('#').Append(occupiedCount);
            string currentSignature = signature.ToString();
            if (currentSignature == _lastModuleSignature) return;
            _lastModuleSignature = currentSignature;

            // Состав/состояние изменились — перестраиваем строки заново
            _modulesContainer.Clear();

            // "+N more" создаётся заново после Clear
            var moreLabel = new Label { name = "modules-more", text = "" };
            moreLabel.style.fontSize = 7;
            moreLabel.style.color = new Color(1, 1, 1, 0.4f);
            moreLabel.style.display = DisplayStyle.None;

            // Счётчики из сигнатуры уже посчитаны — здесь пересчитываем заново под сборку.
            occupiedCount = 0;
            visibleCount = 0;

            foreach (var slot in mm.slots)
            {
                if (slot == null || !slot.isOccupied) continue; // NOTE: slot.isOccupied
                occupiedCount++;
                if (visibleCount >= maxVisible) continue; // за лимитом — только считаем

                visibleCount++;

                var module = slot.installedModule;
                if (module == null) continue;

                // Короткий читаемый тег для полётного HUD (T-MOD05)
                string shortName = module.GetHudShortTag();

                // Состояние через MeziyModuleActivator
                var state = activator != null ? activator.GetState(module.moduleId) : null;

                // Цвет кружка
                Color circleColor;
                if (state == null) circleColor = new Color(0.47f, 0.47f, 0.47f); // серый (не мезий)
                else if (state.isOnCooldown) circleColor = new Color(0.86f, 0.31f, 0.31f); // красный
                else if (state.isActive) circleColor = new Color(0.94f, 0.63f, 0.24f);    // оранжевый
                else circleColor = new Color(0.31f, 0.78f, 0.47f);                         // зелёный

                var row = new VisualElement { name = "mod-" + shortName };
                row.style.flexDirection = FlexDirection.Row;
                row.style.height = 12;
                row.style.minHeight = 12;
                row.style.flexShrink = 0;
                row.style.alignItems = Align.Center;
                row.style.marginLeft = 2;
                row.style.marginRight = 2;
                row.style.marginBottom = 0;

                // Кружок
                var dot = new VisualElement { name = shortName + "-dot" };
                dot.style.width = 8;
                dot.style.height = 8;
                dot.style.borderTopLeftRadius = 4;
                dot.style.borderTopRightRadius = 4;
                dot.style.borderBottomLeftRadius = 4;
                dot.style.borderBottomRightRadius = 4;
                dot.style.backgroundColor = circleColor;
                dot.style.flexShrink = 0;
                dot.style.marginRight = 4;
                row.Add(dot);

                // Имя
                var label = new Label { name = shortName + "-name", text = shortName };
                label.style.fontSize = 9;
                label.style.color = new Color(1, 1, 1, 0.85f);
                label.style.unityTextAlign = TextAnchor.MiddleLeft;
                label.style.flexShrink = 1;
                row.Add(label);

                // Процент перегрева
                if (state != null && state.isActive)
                {
                    float heat = activator != null ? activator.GetOverheatProgress(module.moduleId) : 0f;
                    if (heat > 0.01f)
                    {
                        var pct = new Label { name = shortName + "-heat" };
                        pct.text = $"{heat * 100f:F0}%";
                        pct.style.fontSize = 7;
                        pct.style.color = new Color(0.94f, 0.63f, 0.24f);
                        pct.style.unityTextAlign = TextAnchor.MiddleRight;
                        pct.style.flexShrink = 0;
                        pct.style.marginLeft = 2;
                        row.Add(pct);
                    }
                }

                _modulesContainer.Add(row);
            }

            // "+N more" если есть скрытые
            string moreText = "";
            int hidden = occupiedCount - maxVisible;
            if (hidden > 0) moreText = $"+{hidden} more";
            bool hasMore = hidden > 0;

            if (moreLabel != null)
            {
                moreLabel.text = moreText;
                moreLabel.style.display = hasMore ? DisplayStyle.Flex : DisplayStyle.None;
                if (hasMore) _modulesContainer.Add(moreLabel);
            }

            // Грязный хак: если слотов всего 0 — покажем "—"
            if (occupiedCount == 0)
            {
                var emptyLabel = new Label { name = "mods-empty", text = "—" };
                emptyLabel.style.fontSize = 9;
                emptyLabel.style.color = new Color(1, 1, 1, 0.3f);
                emptyLabel.style.marginLeft = 2;
                _modulesContainer.Add(emptyLabel);
            }
        }

        // ==================== S-HUD-03e: Environment (K4 — WIND + ALTITUDE) ====================

        private void BuildEnvColumn()
        {
            if (_colEnv == null) return;

            // Header
            var hdr = new Label { name = "env-header", text = "ENV" };
            hdr.style.fontSize = 8;
            hdr.style.color = new Color(1, 1, 1, 0.6f);
            hdr.style.marginBottom = 2;
            hdr.style.marginLeft = 2;
            _colEnv.Add(hdr);

            // ── WIND row ──
            var windRow = new VisualElement { name = "env-wind" };
            windRow.style.flexDirection = FlexDirection.Row;
            windRow.style.height = 24;
            windRow.style.minHeight = 24;
            windRow.style.flexShrink = 0;
            windRow.style.alignItems = Align.Center;
            windRow.style.marginLeft = 2;
            windRow.style.marginRight = 2;

            // Левая половина WIND — цифра + направление текстом
            var windLeft = new VisualElement { name = "env-wind-left" };
            windLeft.style.flexDirection = FlexDirection.Column;
            windLeft.style.flexGrow = 1;
            windLeft.style.justifyContent = Justify.Center;

            _windSpeedLabel = new Label { name = "wind-speed" };
            _windSpeedLabel.text = "0 м/с";
            _windSpeedLabel.style.fontSize = 12;
            _windSpeedLabel.style.color = Color.white;
            _windSpeedLabel.style.unityTextAlign = TextAnchor.MiddleLeft;
            windLeft.Add(_windSpeedLabel);

            var windDirLabel = new Label { name = "wind-dir-label" };
            windDirLabel.text = "→";
            windDirLabel.style.fontSize = 9;
            windDirLabel.style.color = new Color(1, 1, 1, 0.5f);
            windDirLabel.style.unityTextAlign = TextAnchor.MiddleLeft;
            windDirLabel.style.marginTop = -1;
            windLeft.Add(windDirLabel);
            _windDirLabel = windDirLabel;
            windRow.Add(windLeft);

            // Правая половина WIND — мини-компас 28×28
            _windCompass = new VisualElement { name = "wind-compass" };
            _windCompass.style.width = 28;
            _windCompass.style.minWidth = 28;
            _windCompass.style.height = 28;
            _windCompass.style.minHeight = 28;
            _windCompass.style.flexShrink = 0;
            _windCompass.style.marginLeft = 4;
            _windCompass.generateVisualContent += OnCompassGenerateContent;
            windRow.Add(_windCompass);

            _colEnv.Add(windRow);

            // ── HDG row (WORLD-COMPASS: курс относительно мирового севера) ──
            var hdgRow = new VisualElement { name = "env-hdg" };
            hdgRow.style.flexDirection = FlexDirection.Row;
            hdgRow.style.height = 24;
            hdgRow.style.minHeight = 24;
            hdgRow.style.flexShrink = 0;
            hdgRow.style.alignItems = Align.Center;
            hdgRow.style.marginLeft = 2;
            hdgRow.style.marginRight = 2;

            var hdgLeft = new VisualElement { name = "env-hdg-left" };
            hdgLeft.style.flexDirection = FlexDirection.Column;
            hdgLeft.style.flexGrow = 1;
            hdgLeft.style.justifyContent = Justify.Center;

            _headingLabel = new Label { name = "hdg-value" };
            _headingLabel.text = "—° —";
            _headingLabel.style.fontSize = 12;
            _headingLabel.style.color = Color.white;
            _headingLabel.style.unityTextAlign = TextAnchor.MiddleLeft;
            hdgLeft.Add(_headingLabel);

            var hdgSub = new Label { name = "hdg-sub" };
            hdgSub.text = "HDG";
            hdgSub.style.fontSize = 9;
            hdgSub.style.color = new Color(1, 1, 1, 0.5f);
            hdgSub.style.unityTextAlign = TextAnchor.MiddleLeft;
            hdgSub.style.marginTop = -1;
            hdgLeft.Add(hdgSub);
            hdgRow.Add(hdgLeft);

            _headingRose = new VisualElement { name = "heading-rose" };
            _headingRose.style.width = 28;
            _headingRose.style.minWidth = 28;
            _headingRose.style.height = 28;
            _headingRose.style.minHeight = 28;
            _headingRose.style.flexShrink = 0;
            _headingRose.style.marginLeft = 4;
            _headingRose.generateVisualContent += OnHeadingGenerateContent;
            hdgRow.Add(_headingRose);

            _colEnv.Add(hdgRow);

            // ── TGT row (WORLD-MAP-BEARING: пеленг на выбранную метку карты) ──
            // Скрыта, пока нет выбора (display None — места не занимает).
            _tgtRow = new VisualElement { name = "env-tgt" };
            _tgtRow.style.flexDirection = FlexDirection.Row;
            _tgtRow.style.height = 14;
            _tgtRow.style.minHeight = 14;
            _tgtRow.style.flexShrink = 0;
            _tgtRow.style.alignItems = Align.Center;
            _tgtRow.style.marginLeft = 2;
            _tgtRow.style.marginRight = 2;
            _tgtRow.style.display = DisplayStyle.None;

            _tgtLabel = new Label { name = "tgt-value" };
            _tgtLabel.text = "";
            _tgtLabel.style.fontSize = 9;
            _tgtLabel.style.color = new Color(0.94f, 0.78f, 0.31f); // янтарный — цель
            _tgtLabel.style.unityTextAlign = TextAnchor.MiddleLeft;
            _tgtLabel.style.flexGrow = 1;
            _tgtRow.Add(_tgtLabel);

            _colEnv.Add(_tgtRow);

            // ── WIND CORRIDOR row (SplineWindZone) ──
            _windCorridorLabel = new Label { name = "wind-corridor" };
            _windCorridorLabel.text = "";
            _windCorridorLabel.style.fontSize = 9;
            _windCorridorLabel.style.color = new Color(0.31f, 0.78f, 0.47f, 0.85f);
            _windCorridorLabel.style.unityTextAlign = TextAnchor.MiddleLeft;
            _windCorridorLabel.style.marginLeft = 2;
            _windCorridorLabel.style.marginBottom = 1;
            _windCorridorLabel.style.height = 12;
            _windCorridorLabel.style.display = DisplayStyle.None; // скрыт пока нет зоны
            _colEnv.Add(_windCorridorLabel);

            // ── ALT row ──
            var altRow = new VisualElement { name = "env-alt" };
            altRow.style.flexDirection = FlexDirection.Row;
            altRow.style.height = 24;
            altRow.style.minHeight = 24;
            altRow.style.flexShrink = 0;
            altRow.style.alignItems = Align.Center;
            altRow.style.marginLeft = 2;
            altRow.style.marginRight = 2;

            // Левая половина ALT — высота + имя коридора
            var altLeft = new VisualElement { name = "env-alt-left" };
            altLeft.style.flexDirection = FlexDirection.Column;
            altLeft.style.flexGrow = 1;
            altLeft.style.justifyContent = Justify.Center;

            _altValueLabel = new Label { name = "alt-value" };
            _altValueLabel.text = "0 м";
            _altValueLabel.style.fontSize = 12;
            _altValueLabel.style.color = Color.white;
            _altValueLabel.style.unityTextAlign = TextAnchor.MiddleLeft;
            altLeft.Add(_altValueLabel);

            _altCorridorLabel = new Label { name = "alt-corridor" };
            _altCorridorLabel.text = "---";
            _altCorridorLabel.style.fontSize = 9;
            _altCorridorLabel.style.color = new Color(1, 1, 1, 0.5f);
            _altCorridorLabel.style.unityTextAlign = TextAnchor.MiddleLeft;
            _altCorridorLabel.style.marginTop = -1;
            altLeft.Add(_altCorridorLabel);
            altRow.Add(altLeft);

            // Правая половина ALT — вертикальный bar
            var altBarTrack = new VisualElement { name = "alt-bar-track" };
            altBarTrack.style.width = 6;
            altBarTrack.style.minWidth = 6;
            altBarTrack.style.height = 22;
            altBarTrack.style.minHeight = 22;
            altBarTrack.style.backgroundColor = new Color(0.08f, 0.10f, 0.14f, 0.8f);
            altBarTrack.style.borderTopLeftRadius = 3;
            altBarTrack.style.borderTopRightRadius = 3;
            altBarTrack.style.borderBottomLeftRadius = 3;
            altBarTrack.style.borderBottomRightRadius = 3;
            altBarTrack.style.overflow = Overflow.Hidden;
            altBarTrack.style.flexShrink = 0;
            altBarTrack.style.marginLeft = 4;

            _altBarFill = new VisualElement { name = "alt-bar-fill" };
            _altBarFill.style.width = Length.Percent(100);
            _altBarFill.style.height = Length.Percent(0);
            _altBarFill.style.backgroundColor = new Color(0.31f, 0.78f, 0.47f);
            _altBarFill.style.alignSelf = Align.FlexEnd; // растёт СНИЗУ вверх
            altBarTrack.Add(_altBarFill);
            altRow.Add(altBarTrack);

            _colEnv.Add(altRow);
        }

        private void UpdateEnvColumn(ProjectC.Player.ShipController ship)
        {
            if (_windSpeedLabel == null || ship == null) return;

            // === WIND ===
            float speed = 0f;
            Vector3 windDir = Vector3.forward;
            var wm = ProjectC.Core.WindManager.Instance;
            if (wm != null)
            {
                speed = wm.CurrentWindSpeed;
                windDir = wm.CurrentWindDirection;
            }
            _windSpeedLabel.text = $"{speed:F1} м/с";

            // Компас: угол ветра относительно носа корабля.
            // WORLD-COMPASS fix: в штиль (<0.5 м/с) направления нет — стрелку не рисуем (○).
            float compassAngle = 0f;
            _windCalm = true;
            if (wm != null && speed > 0.5f)
            {
                _windCalm = false;
                Vector3 shipForward = ship.transform.forward;
                shipForward.y = 0; // проекция на горизонталь
                if (shipForward.sqrMagnitude > 0.001f)
                {
                    Vector3 windFlat = windDir;
                    windFlat.y = 0;
                    if (windFlat.sqrMagnitude > 0.001f)
                    {
                        compassAngle = Vector3.SignedAngle(shipForward.normalized, windFlat.normalized, Vector3.up);
                    }
                }
            }

            // Стрелка компаса — текстовая
            string arrow;
            float absAng = Mathf.Abs(compassAngle);
            if (absAng < 22.5f) arrow = "↑";
            else if (absAng < 67.5f) arrow = compassAngle > 0 ? "↗" : "↖";
            else if (absAng < 112.5f) arrow = compassAngle > 0 ? "→" : "←";
            else if (absAng < 157.5f) arrow = compassAngle > 0 ? "↘" : "↙";
            else arrow = "↓";
            if (_windCalm) arrow = "○"; // штиль — не врём стрелкой «вперёд»
            if (_windDirLabel != null) _windDirLabel.text = arrow;

            // Компас repaint: угол > 1° или смена штиля
            if (Mathf.Abs(compassAngle - _lastCompassAngle) > 1f || _windCalm != _lastWindCalm)
            {
                _lastCompassAngle = compassAngle;
                _lastWindCalm = _windCalm;
                _windCompass?.MarkDirtyRepaint();
            }

            // === HEADING (WORLD-COMPASS: курс относительно мирового севера) ===
            float heading = ProjectC.World.WorldNorth.GetHeadingDegrees(ship.transform.forward);
            if (_headingLabel != null)
                _headingLabel.text = $"{heading:F0}° {ProjectC.World.WorldNorth.GetCardinalLabel(heading)}";
            if (Mathf.Abs(heading - _lastHeading) > 0.5f)
            {
                _lastHeading = heading;
                _headingRose?.MarkDirtyRepaint();
            }

            // === TARGET (WORLD-MAP-BEARING: пеленг на выбранную метку карты) ===
            // Честно: только своя выбранная метка, на неизведанное не ведём.
            if (_markManager == null)
                _markManager = ProjectC.World.ChartMarkManager.Instance;
            bool hasTarget = false;
            if (_tgtRow != null && _markManager != null && _markManager.SelectedId >= 0
                && _markManager.TryGetMark(_markManager.SelectedId, out var target))
            {
                Vector3 toTgt = target.worldPos - ship.transform.position;
                toTgt.y = 0f;
                float dist = toTgt.magnitude;
                if (dist > 1f)
                {
                    float bearing = ProjectC.World.WorldNorth.GetHeadingDegrees(toTgt);
                    string rumba = ProjectC.World.WorldNorth.GetCardinalLabel(bearing);
                    string distStr = dist < 1000f ? $"{dist:F0} м" : $"{dist / 1000f:F1} км";
                    string name = target.text.Length > 14 ? target.text.Substring(0, 14) + "…" : target.text;
                    if (_tgtLabel != null)
                        _tgtLabel.text = $"→ {name} {bearing:F0}° {rumba} • {distStr}";
                    hasTarget = true;
                }
            }
            if (_tgtRow != null)
                _tgtRow.style.display = hasTarget ? DisplayStyle.Flex : DisplayStyle.None;

            // === ALTITUDE ===
            var altitudeTelemetry = ship.TelemetryState;
            float alt = altitudeTelemetry.altitudeWorld;
            string altStr = alt >= 10000f ? $"{alt / 1000f:F1}k" : $"{alt:F0}";
            _altValueLabel.text = $"{altStr} м";

            string corrName = "---";
            float fillPct = 0f;
            Color fillColor = new Color(0.55f, 0.55f, 0.55f);

            if (altitudeTelemetry.hasAltitudeCorridor)
            {
                corrName = string.IsNullOrEmpty(altitudeTelemetry.altitudeCorridorName)
                    ? altitudeTelemetry.altitudeCorridorId : altitudeTelemetry.altitudeCorridorName;

                // T-ALT02: снятые пределы показываем как ∞, а не как ложный Safe внутри коридора.
                bool lowerUnlimited = altitudeTelemetry.altitudeLowerUnlimited;
                bool upperUnlimited = altitudeTelemetry.altitudeUpperUnlimited;
                bool upperOverridden = altitudeTelemetry.altitudeUpperLimitOverridden;

                float minAlt = lowerUnlimited ? alt - 500f : altitudeTelemetry.altitudeMin;
                float maxAlt = upperUnlimited ? alt + 500f : altitudeTelemetry.altitudeEffectiveMax;
                if (!float.IsInfinity(maxAlt) && !float.IsNaN(maxAlt) &&
                    !float.IsInfinity(minAlt) && !float.IsNaN(minAlt))
                {
                    float range = maxAlt - minAlt;
                    if (range > 1f)
                    {
                        // Позиция в коридоре: 0 = min, 1 = max
                        fillPct = Mathf.Clamp01((alt - minAlt) / range) * 100f;
                    }
                }

                if (lowerUnlimited) corrName += " ↓∞";
                if (upperUnlimited) corrName += " ↑∞";
                else if (upperOverridden) corrName += $" ↑{altitudeTelemetry.altitudeEffectiveMax:F0}м";

                // Цвет по статусу
                var status = (AltitudeStatus)altitudeTelemetry.altitudeStatus;
                switch (status)
                {
                    case AltitudeStatus.WarningLower:
                    case AltitudeStatus.WarningUpper:
                        fillColor = new Color(0.94f, 0.78f, 0.31f);
                        corrName += status == AltitudeStatus.WarningLower ? " ↓" : " ↑";
                        break;
                    case AltitudeStatus.DangerLower:
                    case AltitudeStatus.DangerUpper:
                        fillColor = new Color(0.86f, 0.31f, 0.31f);
                        corrName += status == AltitudeStatus.DangerLower ? " ↓!" : " ↑!";
                        break;
                    default:
                        fillColor = new Color(0.31f, 0.78f, 0.47f);
                        break;
                }
            }

            _altCorridorLabel.text = corrName;
            _altBarFill.style.height = Length.Percent(fillPct);
            _altBarFill.style.backgroundColor = fillColor;

            // === WIND CORRIDOR (SplineWindZone) ===
            if (_windCorridorLabel != null)
            {
                string windZone = SplineWindZone.GetZoneDisplayName(ship);
                if (!string.IsNullOrEmpty(windZone))
                {
                    _windCorridorLabel.text = $"⇴ {windZone}";
                    _windCorridorLabel.style.display = DisplayStyle.Flex;
                }
                else
                {
                    _windCorridorLabel.style.display = DisplayStyle.None;
                }
            }
        }

        // ==================== S-HUD-03f: Dispatch (K5 — docking system) ====================

        // T-DOCK-HUD-1: ссылки на labels для обновления в Update()
        private Label _dispatchDot;   // ● — индикатор: красный/зелёный
        private Label _dispatcherLabel;
        private Label _regionLabel;
        private Label _corridorLabel;
        private readonly System.Collections.Generic.List<ProjectC.Docking.Client.ShipRadioScanner.RadioContactInfo> _hudRadioContacts
            = new System.Collections.Generic.List<ProjectC.Docking.Client.ShipRadioScanner.RadioContactInfo>(8);
        private float _nextHudRadioScanAt;
        private int _cachedRadioCount;
        private string _cachedNearestShipName = "";
        private float _cachedNearestShipDist;

        private void BuildDispatchColumn()
        {
            if (_colDispatch == null) return;

            var hdr = new Label { name = "dispatch-header", text = "RADIO / DISPATCH" };
            hdr.style.fontSize = 8;
            hdr.style.color = new Color(1, 1, 1, 0.6f);
            hdr.style.marginBottom = 6;
            hdr.style.marginLeft = 2;
            _colDispatch.Add(hdr);

            // T-DOCK-HUD-1: 3 строки, по макету из docs/Ships/UI/HUD/00_OVERVIEW.md §3.6,
            // но живые — Dispatcher (●), Region (station id), Corridor (comm range).
            // Когда игрок в OuterCommZone:
            //   • ● зелёный
            //   • DISPATCHER: stationId
            //   • REGION: "T — связь" (подсказка нажать T)
            // Вне зоны:
            //   • ● красный
            //   • DISPATCHER: "---"
            //   • REGION: "---"

            _dispatchDot = new Label { text = "●" };
            _dispatchDot.style.fontSize = 10;
            _dispatchDot.style.color = new Color(1f, 0.3f, 0.3f, 0.9f); // красный = не в зоне
            _dispatchDot.style.unityFontStyleAndWeight = FontStyle.Bold;
            _dispatchDot.style.marginBottom = 2;
            _dispatchDot.style.marginLeft = 2;
            _colDispatch.Add(_dispatchDot);

            _dispatcherLabel = new Label { text = "DISPATCHER  ---" };
            _dispatcherLabel.style.fontSize = 9;
            _dispatcherLabel.style.color = new Color(1, 1, 1, 0.5f);
            _dispatcherLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _dispatcherLabel.style.marginBottom = 2;
            _dispatcherLabel.style.marginLeft = 2;
            _colDispatch.Add(_dispatcherLabel);

            _regionLabel = new Label { text = "REGION      ---" };
            _regionLabel.style.fontSize = 9;
            _regionLabel.style.color = new Color(1, 1, 1, 0.5f);
            _regionLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _regionLabel.style.marginBottom = 2;
            _regionLabel.style.marginLeft = 2;
            _colDispatch.Add(_regionLabel);

            _corridorLabel = new Label { text = "CORRIDOR    ---" };
            _corridorLabel.style.fontSize = 9;
            _corridorLabel.style.color = new Color(1, 1, 1, 0.5f);
            _corridorLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _corridorLabel.style.marginBottom = 2;
            _corridorLabel.style.marginLeft = 2;
            _colDispatch.Add(_corridorLabel);
        }

        /// <summary>
        /// T-DOCK-HUD-2 / T-COMM-01: обновляет K5 (Radio / Dispatch) — показывает состояние связи
        /// с портом (OuterCommZone) + сканер соседних кораблей в эфире + подсказку [T].
        /// </summary>
        private void UpdateDispatchColumn(ProjectC.Player.ShipController ship)
        {
            if (_dispatchDot == null || _dispatcherLabel == null) return;

            if (Time.time >= _nextHudRadioScanAt)
            {
                _nextHudRadioScanAt = Time.time + 0.35f;
                _cachedRadioCount = ProjectC.Docking.Client.ShipRadioScanner.ScanNearbyShips(ship, _hudRadioContacts, includeOutOfRange: false);
                if (_cachedRadioCount > 0)
                {
                    _cachedNearestShipName = _hudRadioContacts[0].ShipDisplayName;
                    _cachedNearestShipDist = _hudRadioContacts[0].DistanceMeters;
                }
                else
                {
                    _cachedNearestShipName = "";
                    _cachedNearestShipDist = 0f;
                }
            }

            // Берём ближайшую станцию — LocalPlayerShipStation (для игрока в корабле)
            // или LocalPlayerStation (для пешего).
            var station = ProjectC.Docking.Network.DockingZoneRegistry.LocalPlayerShipStation
                          ?? ProjectC.Docking.Network.DockingZoneRegistry.LocalPlayerStation;

            // T-COMM-02: вне OuterCommZone станцию может держать антенна.
            bool stationFromRadio = false;
            if (station == null && ship != null
                && ProjectC.Docking.Client.ShipRadioScanner.TryResolveDispatcherStation(
                    ship, out var radioStation, out _, out _))
            {
                station = radioStation;
                stationFromRadio = true;
            }

            bool inStationZone = station != null && !string.IsNullOrEmpty(station.StationId);
            bool isDocked = ship != null && ship.IsDocked;
            bool commOpen = ProjectC.Docking.UI.CommPanelWindow.Instance != null
                            && ProjectC.Docking.UI.CommPanelWindow.Instance.IsOpen;

            if (isDocked)
            {
                _dispatchDot.style.color = new Color(0.25f, 0.95f, 0.65f, 1f);
                string stTitle = station != null && !string.IsNullOrEmpty(station.DisplayName) ? station.DisplayName : "ДОК";
                _dispatcherLabel.text = "ПОРТ   DOCKED • " + stTitle;
                _dispatcherLabel.style.color = new Color(0.35f, 0.95f, 0.65f, 0.95f);
            }
            else if (inStationZone)
            {
                float stDist = ship != null ? Vector3.Distance(ship.transform.position, station.transform.position) : 0f;
                string stName = !string.IsNullOrEmpty(station.DisplayName) ? station.DisplayName : station.StationId;
                if (stationFromRadio)
                {
                    _dispatchDot.style.color = new Color(0.35f, 0.80f, 1f, 1f);
                    _dispatcherLabel.text = $"ПОРТ   {stName} (радио {stDist:F0}м)";
                    _dispatcherLabel.style.color = new Color(0.45f, 0.82f, 1f, 0.95f);
                }
                else
                {
                    _dispatchDot.style.color = new Color(0.3f, 1f, 0.4f, 1f);
                    _dispatcherLabel.text = $"ПОРТ   {stName} ({stDist:F0}м)";
                    _dispatcherLabel.style.color = new Color(0.3f, 1f, 0.4f, 0.95f);
                }
            }
            else
            {
                _dispatchDot.style.color = _cachedRadioCount > 0
                    ? new Color(0.38f, 0.78f, 1f, 0.95f)
                    : new Color(1f, 0.45f, 0.35f, 0.85f);
                _dispatcherLabel.text = "ПОРТ   нет связи";
                _dispatcherLabel.style.color = new Color(1, 1, 1, 0.5f);
            }

            if (_cachedRadioCount > 0)
            {
                _regionLabel.text = $"ЭФИР   {_cachedRadioCount} борт. • {_cachedNearestShipName} ({_cachedNearestShipDist:F0}м)";
                _regionLabel.style.color = new Color(0.48f, 0.86f, 1f, 0.95f);
            }
            else
            {
                float range = ProjectC.Docking.Client.ShipRadioScanner.GetShipCommRange(ship);
                _regionLabel.text = $"ЭФИР   0 бортов (рад. {ProjectC.Docking.Client.ShipRadioScanner.FormatRange(range)})";
                _regionLabel.style.color = new Color(1, 1, 1, 0.45f);
            }

            if (commOpen)
            {
                _corridorLabel.text = "[T] Рация открыта";
                _corridorLabel.style.color = new Color(0.95f, 0.85f, 0.45f, 0.95f);
            }
            else if (isDocked)
            {
                _corridorLabel.text = "[T] Рация • Отстыковка";
                _corridorLabel.style.color = new Color(1, 1, 1, 0.8f);
            }
            else if (inStationZone || _cachedRadioCount > 0)
            {
                _corridorLabel.text = "[T] Рация • Посадка / Вызов";
                _corridorLabel.style.color = new Color(1, 1, 1, 0.85f);
            }
            else
            {
                _corridorLabel.text = "[T] Бортовая рация";
                _corridorLabel.style.color = new Color(1, 1, 1, 0.55f);
            }
        }

        /// <summary>
        /// Callback для рендеринга мини-компаса через Painter2D (UI Toolkit).
        /// </summary>
        private void OnCompassGenerateContent(MeshGenerationContext ctx)
        {
            var rect = _windCompass?.contentRect ?? new Rect(0, 0, 28, 28);
            var painter = ctx.painter2D;

            // Фон круга
            painter.fillColor = new Color(0.06f, 0.08f, 0.12f, 0.9f);
            painter.BeginPath();
            painter.Arc(new Vector2(rect.width / 2, rect.height / 2), rect.width / 2 - 1, 0, 360);
            painter.Fill();

            // Обводка
            painter.strokeColor = new Color(0.4f, 0.4f, 0.5f, 0.6f);
            painter.lineWidth = 1f;
            painter.BeginPath();
            painter.Arc(new Vector2(rect.width / 2, rect.height / 2), rect.width / 2 - 1, 0, 360);
            painter.Stroke();

            // Стрелка ветра (в штиль не рисуем — направления нет)
            float cx = rect.width / 2;
            float cy = rect.height / 2;

            if (!_windCalm)
            {
                float angleRad = _lastCompassAngle * Mathf.Deg2Rad;
                float radius = rect.width / 2 - 4;

                float ex = cx + Mathf.Sin(angleRad) * radius;
                float ey = cy - Mathf.Cos(angleRad) * radius;

                painter.strokeColor = new Color(0.86f, 0.31f, 0.31f, 0.9f);
                painter.lineWidth = 2f;
                painter.BeginPath();
                painter.MoveTo(new Vector2(cx, cy));
                painter.LineTo(new Vector2(ex, ey));
                painter.Stroke();
            }

            // Маленький кружок в центре
            painter.fillColor = new Color(0.86f, 0.31f, 0.31f, 0.6f);
            painter.BeginPath();
            painter.Arc(new Vector2(cx, cy), 1.5f, 0, 360);
            painter.Fill();
        }

        /// <summary>
        /// WORLD-COMPASS: роза курса. Карта румбов вращается на −heading,
        /// метка носа (белая риска) всегда сверху. Painter2D не умеет в текст,
        /// поэтому буквы заменены рисками: N — длинная красная, E/S/W — серые,
        /// промежуточные — короткие тусклые. Цифры и румб — в _headingLabel.
        /// </summary>
        private void OnHeadingGenerateContent(MeshGenerationContext ctx)
        {
            var rect = _headingRose?.contentRect ?? new Rect(0, 0, 28, 28);
            var painter = ctx.painter2D;
            float cx = rect.width / 2f;
            float cy = rect.height / 2f;
            float outer = rect.width / 2f - 1f;

            // Фон круга
            painter.fillColor = new Color(0.06f, 0.08f, 0.12f, 0.9f);
            painter.BeginPath();
            painter.Arc(new Vector2(cx, cy), outer, 0, 360);
            painter.Fill();

            // Обводка
            painter.strokeColor = new Color(0.4f, 0.4f, 0.5f, 0.6f);
            painter.lineWidth = 1f;
            painter.BeginPath();
            painter.Arc(new Vector2(cx, cy), outer, 0, 360);
            painter.Stroke();

            // Риски румбов: экранный угол = мировой румб − курс (0 = сверху)
            for (int i = 0; i < 8; i++)
            {
                float screenRad = (i * 45f - _lastHeading) * Mathf.Deg2Rad;
                float sx = Mathf.Sin(screenRad);
                float sy = -Mathf.Cos(screenRad);
                bool isNorth = i == 0;
                bool isCardinal = i % 2 == 0;
                float inner = isNorth ? 5f : (isCardinal ? 8f : 10f);
                painter.strokeColor = isNorth
                    ? new Color(0.86f, 0.31f, 0.31f, 0.95f)
                    : (isCardinal
                        ? new Color(0.75f, 0.75f, 0.8f, 0.8f)
                        : new Color(0.5f, 0.5f, 0.55f, 0.5f));
                painter.lineWidth = isNorth ? 2f : 1f;
                painter.BeginPath();
                painter.MoveTo(new Vector2(cx + sx * inner, cy + sy * inner));
                painter.LineTo(new Vector2(cx + sx * (outer - 1f), cy + sy * (outer - 1f)));
                painter.Stroke();
            }

            // Метка носа — белая риска сверху (не вращается)
            painter.strokeColor = new Color(1f, 1f, 1f, 0.95f);
            painter.lineWidth = 2f;
            painter.BeginPath();
            painter.MoveTo(new Vector2(cx, 1f));
            painter.LineTo(new Vector2(cx, 5f));
            painter.Stroke();

            // Центр — точка корабля
            painter.fillColor = new Color(1f, 1f, 1f, 0.8f);
            painter.BeginPath();
            painter.Arc(new Vector2(cx, cy), 1.5f, 0, 360);
            painter.Fill();
        }
    }
}
