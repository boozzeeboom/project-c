// =====================================================================================
// RepairManagerWindow.cs — UI Toolkit окно ремонтного менеджера (док)
// =====================================================================================
// Паттерн: канон из docs/UI/UI_TOOLKIT_GUIDE.md §3.
//
// Функции:
//   - Выбор корабля игрока (по ключам в инвентаре)
//   - Выбор слота модуля из дропдауна
//   - Список совместимых модулей из каталога (занимает основную площадь)
//   - Установка / продажа модуля через ShipModuleServer RPC
//   - Камера наблюдения корабля (ShipObservationCamera)
// =====================================================================================

using System.Collections;
using System.Collections.Generic;using System.Linq;

using UnityEngine;
using UnityEngine.UIElements;
using ProjectC.Localization;
using ProjectC.Player;
using ProjectC.Ship.Key;
using ProjectC.UI.Client;
using ProjectC.Core;

namespace ProjectC.Ship.UI
{
    [RequireComponent(typeof(UIDocument))]
    public class RepairManagerWindow : MonoBehaviour
    {
        public static RepairManagerWindow Instance { get; private set; }

        // T-RCN01 P1: регистрация в стеке UIManager (CN 60 < Repair/Market 65 < Dialog 70).
        public const string PanelName = "RepairManagerWindow";
        public const int PanelPriority = 65;
        private const string CnPanelName = "CloudyNavigator";
        private bool _panelRegistered;
        // T-RCN02 R3 (F8/F16): wiring по идентичности элементов + шрифт применён к этому root.
        private VisualElement _wiredSearchField;
        private VisualElement _wiredPanel;
        private VisualElement _wiredHullBtn;
        private VisualElement _fontRoot;
        private int _sessionGen; // F12: поколение сессии Show/Hide для DelayedRefresh

        [Header("UI Assets (назначить в Inspector ОБЯЗАТЕЛЬНО)")]
        [SerializeField] private VisualTreeAsset repairUxml;
        [SerializeField] private StyleSheet repairUss;

        [Header("Каталог модулей")]
        [SerializeField] private ModuleShopDatabase shopDatabase;

        // UI refs
        private UIDocument _doc;
        private VisualElement _root;
        private VisualElement _container;
        private Button _closeBtn;
        private VisualElement _shipDropdownContainer;
        private VisualElement _slotDropdownContainer;
        private Label _installedLabel;
        private VisualElement _installedActions;
        private Label _shipClassLabel;
        private Label _shipPowerLabel;
        private Label _hullLabel;          // T-HULL
        private VisualElement _hullBarFill;
        private Button _hullBtn;
        private VisualElement _modulesContainer;
        private Label _modulesHeader;
        private Label _creditsLabel;
        private Label _statusLabel;

        // T-RCN01 P4: unified screen — панель (motion), кнопка в навигатор, поиск модулей, ховер-карточки.
        private VisualElement _panel;
        private VisualElement _modulesSection;
        private Button _navBtn;
        private TextField _searchField;
        private Label _headerHull;
        private RepairTip _tip;
        private string _modulesSearchText = string.Empty;
        private float _animOpenStart = -1f;
        private float _animCloseStart = -1f;

        // Camera observation
        private ShipObservationCamera _obsCamera;
        private Camera _playerCam;
        private VisualElement _cameraArrows;

        // Ship repainting
        private int _repaintCost;
        private int _hullRepairCost;
        private Color? _selectedPaintColor;
        private VisualElement _paintSection;
        private Button _paintApplyBtn;
        private Label _paintCostLabel;

        // Ship Recall
        private VisualElement _recallSection;
        private Button _recallBtn;
        private Label _recallCostLabel;
        private int _shipRecallCost = 500;

        // State

        private bool _built;
        private ModuleShopDatabase _activeDatabase;

        // Корабли игрока
        private readonly List<int> _keyInstanceIds = new List<int>();
        private readonly Dictionary<int, ShipController> _shipByKeyId = new Dictionary<int, ShipController>();
        private int _selectedKeyId = -1;

        // Выбранный слот
        private string _selectedSlotName;

        // T-RCN01 P1: pending-фокус диплинка OpenAt (применяется один раз на следующем рендере).
        private string _pendingSlotName;
        private string _pendingModuleId;

        public bool IsOpen { get; private set; }

        /// <summary>T-ALT02: доступ к каталогу для серверной инициализации ShipModuleCatalog.</summary>
        public ModuleShopDatabase ShopDatabase => shopDatabase;

        // ============================================================
        // Lifecycle
        // ============================================================

        private void Awake()
        {
            if (Instance == null) Instance = this;
            else if (Instance != this) { Destroy(gameObject); return; }

            _doc = GetComponent<UIDocument>();
            if (_doc == null) _doc = gameObject.AddComponent<UIDocument>();

            if (repairUxml == null)
                repairUxml = Resources.Load<VisualTreeAsset>("UI/RepairManagerWindow");

            // Создать камеру наблюдения если ещё нет
            if (_obsCamera == null)
            {
                var camGo = new GameObject("[ShipObservationCamera]");
                camGo.transform.SetParent(transform, false);
                _obsCamera = camGo.AddComponent<ShipObservationCamera>();
            }

            // Кэшировать камеру игрока
            CachePlayerCamera();
        }

private void OnEnable()
        {
            if (_doc == null) _doc = GetComponent<UIDocument>();
            EnsureBuilt();
            SubscribeLocale();
            SubscribeOwnedModules(); // T-MODQ01
        }

private void OnDisable()
        {
            UnsubscribeLocale();
            UnsubscribeOwnedModules(); // T-MODQ01
            if (IsOpen) SetOpen(false);
            // T-RCN02 R3 (F15): Update у disabled не тикает — close-анимацию доводим сразу.
            if (_animCloseStart >= 0f) FinishCloseVisualNow();
            // T-RCN01 P1: отключённое окно не остаётся в стеке UIManager (образец MarketWindowHost).
            if (_panelRegistered)
            {
                _panelRegistered = false;
                var ui = ProjectC.UI.UIManager.Instance;
                if (ui != null && ui.IsPanelOpen(PanelName)) ui.ClosePanel(PanelName);
            }
        }

private void OnDestroy()
        {
            UnsubscribeLocale();
            UnsubscribeOwnedModules(); // T-MODQ01
            if (_panelRegistered)
            {
                _panelRegistered = false;
                var ui = ProjectC.UI.UIManager.Instance;
                if (ui != null && ui.IsPanelOpen(PanelName)) ui.ClosePanel(PanelName);
            }
            if (Instance == this) Instance = null;
        }

                private bool _isLocaleSubscribed;

        private void SubscribeLocale()
        {
            if (_isLocaleSubscribed) return;
            Loc.OnLocaleChanged += HandleLocaleChanged;
            _isLocaleSubscribed = true;
            if (_built) HandleLocaleChanged();
        }

        private void UnsubscribeLocale()
        {
            if (!_isLocaleSubscribed) return;
            Loc.OnLocaleChanged -= HandleLocaleChanged;
            _isLocaleSubscribed = false;
        }

        // T-MODQ01: снапшот квестовых прав (сервер → клиентский кэш ShipModuleServer) — перерендер каталога.
        private bool _isOwnedSubscribed;

        private void SubscribeOwnedModules()
        {
            if (_isOwnedSubscribed) return;
            ShipModuleServer.OnOwnedModulesUpdated += HandleOwnedModulesUpdated;
            _isOwnedSubscribed = true;
        }

        private void UnsubscribeOwnedModules()
        {
            if (!_isOwnedSubscribed) return;
            ShipModuleServer.OnOwnedModulesUpdated -= HandleOwnedModulesUpdated;
            _isOwnedSubscribed = false;
        }

        private void HandleOwnedModulesUpdated()
        {
            if (!IsOpen) return;
            if (!string.IsNullOrEmpty(_selectedSlotName))
                RenderCompatibleModules(_selectedSlotName);
        }

        /// <summary>T-MODQ01: запросить у сервера свои активные права через ShipModuleServer выбранного корабля.</summary>
        private void RequestOwnedModulesForSelectedShip()
        {
            if (_selectedKeyId <= 0) return;
            if (_shipByKeyId.TryGetValue(_selectedKeyId, out var sc) && sc != null)
            {
                var server = sc.GetComponent<ShipModuleServer>();
                if (server != null) server.RequestOwnedModules();
            }
        }

        private void HandleLocaleChanged()
        {
            if (!_built) return;
            LocalizeStaticTexts();
            BuildShipDropdown();
            BuildPaintPalette();
            UpdatePaintUI();
            RefreshCredits();

            if (_selectedKeyId > 0 && _shipByKeyId.TryGetValue(_selectedKeyId, out var sc) && sc != null)
            {
                string selectedSlot = _selectedSlotName;
                RenderShip();
                if (!string.IsNullOrEmpty(selectedSlot))
                {
                    _selectedSlotName = selectedSlot;
                    BuildSlotDropdown(sc);
                    UpdateInstalledInfo();
                    RenderCompatibleModules(selectedSlot);
                }
            }
            else
            {
                ClearShipView();
            }
        }

        private void LocalizeStaticTexts()
        {
            if (_root == null) return;

            var title = _root.Q<Label>("repair-title");
            if (title != null) title.text = Loc.Get("ui.repair.title", "Ремонтный Менеджер");

            int sectionIndex = 0;
            foreach (var label in _root.Query<Label>(className: "repair-section-label").ToList())
            {
                // T-RCN01 P4: paint/modules заголовки именованы — их ставит код ниже по name, не порядком.
                if (label.name == "repair-paint-title" || label.name == "repair-modules-header") continue;
                switch (sectionIndex++)
                {
                    case 0: label.text = Loc.Get("ui.repair.section.ship", "Корабль:"); break;
                    case 1: label.text = Loc.Get("ui.repair.section.slot", "Слот модуля:"); break;
                    case 2: label.text = Loc.Get("ui.repair.available_modules", "Доступные модули:"); break;
                    case 3: label.text = Loc.Get("ui.repair.section.paint", "Цвет корабля:"); break;
                }
            }

            // T-RCN01 P4: именованные заголовки и новые элементы шапки/поиска.
            var paintTitle = _root.Q<Label>("repair-paint-title");
            if (paintTitle != null) paintTitle.text = Loc.Get("ui.repair.section.paint", "Цвет корабля:");
            if (_navBtn != null) _navBtn.text = Loc.Get("ui.repair.nav", "В навигаторе");
            if (_searchField != null) _searchField.textEdition.placeholder = Loc.Get("ui.repair.search_modules", "Поиск по модулям…");

            if (_recallBtn != null) _recallBtn.text = Loc.Get("ui.repair.call", "Вызвать");
            if (_hullBtn != null && _selectedKeyId <= 0) _hullBtn.text = Loc.Get("ui.repair.btn.repair", "Починить");
            if (_paintCostLabel != null && _repaintCost <= 0) _paintCostLabel.text = Loc.Get("ui.repair.cost_empty", "Стоимость: —");
        }
private void Update()
        {
            // T-RCN01 P4: motion-тики и подсказки идут и во время close-анимации (IsOpen уже false).
            TickAnimations();
            if (!IsOpen || !_built) return;

            _tip?.Tick(Time.deltaTime);

            // T-RCN01 P1: Esc основного пути — стек UIManager (CloseTopPanel → OnPanelCloseRequested).
            // Собственный поллинг — только фолбэк, если панель не зарегистрирована (иначе Esc дважды).
            // T-RCN01 P4: в текстовом поле Esc не закрывает окно (как гарды крафта).
            if (!_panelRegistered && !IsTextFocused() && UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                Hide();
                return;
            }

            // Вращение камеры наблюдения при зажатых стрелках (не в поиске)
            if (!IsTextFocused()) HandleCameraArrowHeld();
        }

        // T-RCN01 P4: фокус в текстовом поле (поиск модулей) — хоткеи окна не перехватываем.
        private bool IsTextFocused()
        {
            var focused = _root != null && _root.panel != null ? _root.panel.focusController.focusedElement as VisualElement : null;
            for (var ve = focused; ve != null; ve = ve.parent)
            {
                if (ve is TextField || ve.ClassListContains("unity-text-field")) return true;
            }
            return false;
        }

        // T-RCN02 R3 (F7): поиск модулей в фокусе — UIManager по этому признаку не закрывает окно по Esc.
        public bool IsModuleSearchFocused()
        {
            if (_searchField == null || !IsTextFocused()) return false;
            var focused = _root != null && _root.panel != null ? _root.panel.focusController.focusedElement as VisualElement : null;
            for (var ve = focused; ve != null; ve = ve.parent)
            {
                if (ve == _searchField) return true;
            }
            return false;
        }

        public void BlurModuleSearch()
        {
            _searchField?.Blur();
        }

        // T-RCN01 P4: анимации окна (образец DialogWindow.TickDialogAnimations / Market T-MCN03 P3).
        private static float AnimDuration(float baseDuration)
        {
            // Тот же PlayerPrefs-флаг reduced-motion, что у CN, диалога и маркета.
            return PlayerPrefs.GetInt("ProjectC.CloudyNavigator.ReducedMotion", 0) == 1 ? 0.01f : baseDuration;
        }

        private void SetPanelTranslateY(float yPx)
        {
            if (_panel == null) return;
            _panel.style.translate = new StyleTranslate(new Translate(Length.Pixels(0f), Length.Pixels(yPx)));
        }

        private void TickAnimations()
        {
            if (_panel == null) return;
            float now = Time.unscaledTime;

            if (_animCloseStart >= 0f)
            {
                float dur = AnimDuration(0.16f);
                float t = dur <= 0.001f ? 1f : Mathf.Clamp01((now - _animCloseStart) / dur);
                float e = 1f - (1f - t) * (1f - t);
                _panel.style.opacity = 1f - e;
                SetPanelTranslateY(e * 10f);
                if (t >= 1f) FinishCloseVisualNow();
                return;
            }

            if (_animOpenStart >= 0f)
            {
                float dur = AnimDuration(0.24f);
                float t = dur <= 0.001f ? 1f : Mathf.Clamp01((now - _animOpenStart) / dur);
                float e = 1f - (1f - t) * (1f - t);
                _panel.style.opacity = e;
                SetPanelTranslateY((1f - e) * 16f);
                if (t >= 1f)
                {
                    _animOpenStart = -1f;
                    _panel.style.opacity = 1f;
                    SetPanelTranslateY(0f);
                }
            }
        }

        private void FinishCloseVisualNow()
        {
            _animCloseStart = -1f;
            _animOpenStart = -1f;
            var target = _container != null ? _container : _root;
            if (target != null)
            {
                target.style.display = DisplayStyle.None;
                target.pickingMode = PickingMode.Ignore;
            }
            if (_panel != null)
            {
                _panel.style.opacity = 1f;
                SetPanelTranslateY(0f);
                _panel.pickingMode = PickingMode.Position;
            }
            _tip?.Hide();
        }

        // ============================================================
        // Build
        // ============================================================

        private void EnsureBuilt()
        {
            if (_doc == null) _doc = GetComponent<UIDocument>();
            if (_doc == null || _doc.rootVisualElement == null) return;

            if (repairUxml == null)
            {
                Debug.LogError("[RepairManagerWindow] UXML не назначен ни в Inspector, ни в Resources/UI/", this);
                return;
            }

            _root = _doc.rootVisualElement;

            // USS должен быть и на _root (основное дерево), и на panel.visualTree (попапы дропдаунов)
            if (repairUss != null)
            {
                if (!_root.styleSheets.Contains(repairUss))
                    _root.styleSheets.Add(repairUss);

                var panelRoot = _root.panel?.visualTree;
                if (panelRoot != null && panelRoot != _root && !panelRoot.styleSheets.Contains(repairUss))
                    panelRoot.styleSheets.Add(repairUss);
            }

            // T-UI22 S1: единая таблица sorting (окна — 100), как в Market-ассете панели.
            _doc.sortingOrder = 100;

            // T-RCN02 R3 (F17): фолбэк шрифта (эмодзи/глифы ⚒🛠🚀 есть только в Segoe fallback) — как DialogWindow.
            if (_fontRoot != _root)
            {
                _fontRoot = _root;
                ProjectC.UI.GameplayUiFont.ApplyTree(_root);
            }

            _container = _root.Q<VisualElement>("repair-root");
            _closeBtn = _root.Q<Button>("repair-close-btn");
            _shipDropdownContainer = _root.Q<VisualElement>("repair-ship-dropdown-container");
            _slotDropdownContainer = _root.Q<VisualElement>("repair-slot-dropdown-container");
            _installedLabel = _root.Q<Label>("repair-installed-label");
            _installedActions = _root.Q<VisualElement>("repair-installed-actions");
            _shipClassLabel = _root.Q<Label>("repair-ship-class");
            _shipPowerLabel = _root.Q<Label>("repair-ship-power");
            _hullLabel = _root.Q<Label>("repair-hull-label");
            _hullBarFill = _root.Q<VisualElement>("repair-hull-bar-fill");
            _hullBtn = _root.Q<Button>("repair-hull-btn");
            _modulesContainer = _root.Q<VisualElement>("repair-modules-container");
            _modulesHeader = _root.Q<Label>("repair-modules-header");
            _creditsLabel = _root.Q<Label>("repair-credits-label");
            _statusLabel = _root.Q<Label>("repair-status-label");

            // T-RCN01 P4: unified screen — новые элементы (query по name; старые имена сохранены).
            _panel = _root.Q<VisualElement>("main-container");
            // T-UI22 S2: внутренняя стеклянная кромка панели (overflow:hidden снаружи не даст тень).
            ProjectC.UI.LiquidGlass.ApplyInnerOnly(_panel);
            _modulesSection = _root.Q<VisualElement>("repair-modules-section");
            _navBtn = _root.Q<Button>("repair-nav-btn");
            _searchField = _root.Q<TextField>("repair-modules-search");
            _headerHull = _root.Q<Label>("repair-header-hull");
            // T-RCN02 R3 (F16): карточка — потомок .repair-root, иначе токены --rcn-* не наследуются.
            if (_tip == null) _tip = new RepairTip();
            _tip.Mount(_container != null ? _container : _root);
            if (_navBtn != null)
            {
                _navBtn.clicked -= OpenNavigatorRepair;
                _navBtn.clicked += OpenNavigatorRepair;
            }
            // T-RCN02 R3 (F8): регистрируемся только при смене инстанса элемента (EnsureBuilt зовётся из OnEnable).
            if (_searchField != null && _wiredSearchField != _searchField)
            {
                _wiredSearchField = _searchField;
                _searchField.textEdition.placeholder = Loc.Get("ui.repair.search_modules", "Поиск по модулям…");
                _searchField.RegisterValueChangedCallback(evt =>
                {
                    _modulesSearchText = (evt.newValue ?? string.Empty).Trim().ToLowerInvariant();
                    if (!string.IsNullOrEmpty(_selectedSlotName))
                        RenderCompatibleModules(_selectedSlotName);
                });
            }
            if (_panel != null && _wiredPanel != _panel)
            {
                _wiredPanel = _panel;
                _panel.RegisterCallback<GeometryChangedEvent>(evt =>
                {
                    // T-RCN01 P4: narrow <860 — одна колонка со скроллом (образец T-MCN03 D7).
                    _panel.EnableInClassList("repair-narrow", evt.newRect.width > 1f && evt.newRect.width < 860f);
                });
            }
            if (_hullBtn != null && _wiredHullBtn != _hullBtn)
            {
                _wiredHullBtn = _hullBtn;
                // T-RCN01 P4: ховер кнопки корпуса — одна регистрация, контент по текущему состоянию.
                _tip.Hover(_hullBtn, () =>
                {
                    if (_selectedKeyId <= 0 || !_shipByKeyId.TryGetValue(_selectedKeyId, out var sc) || sc == null)
                        return RepairTipCard.Make(Loc.Get("ui.repair.btn.repair", "Починить корпус"));
                    var hull = sc.Hull;
                    if (hull == null) return RepairTipCard.Make("Корпус", "не найден");
                    if (!sc.IsDocked)
                        return RepairTipCard.Make("Корпус", hull.CurrentHull + " / " + hull.MaxHull)
                            .FootText(Loc.Get("ui.repair.dock_required", "Корабль должен быть в доке"), 2);
                    if (hull.CurrentHull >= hull.MaxHull)
                        return RepairTipCard.Make("Корпус", hull.CurrentHull + " / " + hull.MaxHull)
                            .FootText(Loc.Get("ui.repair.hull_ok_btn", "Корпус целый"));
                    return RepairTipCard.Make("Корпус", hull.CurrentHull + " / " + hull.MaxHull)
                        .Row("ремонт", GetSocialHullRepairCost() + " CR")
                        .FootText("клик — починить корпус до максимума");
                }, 0.25f);
            }

            // Camera arrows
            _cameraArrows = _root.Q<VisualElement>("camera-arrows");

            // Paint section
            _paintSection = _root.Q<VisualElement>("repair-paint-section");
            _paintApplyBtn = _root.Q<Button>("repair-paint-apply-btn");
            _paintCostLabel = _root.Q<Label>("repair-paint-cost-label");

            if (_closeBtn != null)

            {
                _closeBtn.clicked -= OnCloseClicked;
                _closeBtn.clicked += OnCloseClicked;
            }

            if (_hullBtn != null)
            {
                _hullBtn.clicked -= OnRepairHullClicked;
                _hullBtn.clicked += OnRepairHullClicked;
            }

            // Ship Recall
            _recallSection = _root.Q<VisualElement>("repair-recall-section");
            _recallBtn = _root.Q<Button>("repair-recall-btn");
            _recallCostLabel = _root.Q<Label>("repair-recall-cost-label");

            if (_recallBtn != null)
            {
                _recallBtn.clicked -= OnRecallShipClicked;
                _recallBtn.clicked += OnRecallShipClicked;
            }

            WireCameraArrows();
            BuildPaintPalette();
            WirePaintApplyButton();

            _built = true;

            SetOpen(false);

            if (shopDatabase != null)
                ShipModuleCatalog.Initialize(shopDatabase);

            Debug.Log($"[RepairManagerWindow] Built: rootVE.children={_root.childCount}, " +
                $"recallSection={(_recallSection != null)}, recallBtn={(_recallBtn != null)}, " +
                $"recallCostLabel={(_recallCostLabel != null)}");
        }

        // ============================================================
        // Show / Hide
        // ============================================================

        public void SetOpen(bool open)
        {
            if (!_built) EnsureBuilt();
            if (!_built) return;

            var target = _container != null ? _container : _root;
            bool wasOpen = IsOpen;
            // T-RCN01 P4: close-анимация держит корень видимым до FinishCloseVisualNow (picking сразу Ignore).
            // T-RCN02 R3 (F9): второй SetOpen(false) из колбэка стека не должен мгновенно гасить анимацию.
            bool closingAnimated = !open && (wasOpen || _animCloseStart >= 0f) && _panel != null && AnimDuration(0.16f) > 0.011f;
            if (target != null)
            {
                target.style.display = (open || closingAnimated) ? DisplayStyle.Flex : DisplayStyle.None;
                target.pickingMode = open ? PickingMode.Position : PickingMode.Ignore;
            }

            IsOpen = open;

            if (open)
            {
                UnityEngine.Cursor.lockState = CursorLockMode.None;
                UnityEngine.Cursor.visible = true;

                // T-RCN01 P4: open-анимация (fade+slide, как DialogWindow P7); повторный показ поверх close — отменяем.
                // T-RCN02 R3: повторный Show поверх уже открытого окна анимацию не перезапускает.
                _animCloseStart = -1f;
                if (!wasOpen && _panel != null && AnimDuration(0.24f) > 0.011f)
                {
                    _panel.style.opacity = 0f;
                    SetPanelTranslateY(16f);
                    _animOpenStart = Time.unscaledTime;
                }
                else if (_animOpenStart < 0f)
                {
                    if (_panel != null) { _panel.style.opacity = 1f; SetPanelTranslateY(0f); }
                }
                // else: повторный Show посреди open-анимации — даём ей докатиться (F16-ревью).

                // Кэшируем камеру игрока при открытии
                CachePlayerCamera();
            }
            else
            {
                // Возвращаем камеру к игроку
                if (_obsCamera != null && _obsCamera.IsActive)
                    _obsCamera.ReturnToPlayer();

                // T-RCN01 P4: старт close-анимации; без анимации — сразу финал (не залипнуть видимыми).
                _tip?.Hide();
                _animOpenStart = -1f;
                if (closingAnimated)
                {
                    if (_animCloseStart < 0f) _animCloseStart = Time.unscaledTime;
                }
                else if (wasOpen)
                {
                    _animCloseStart = -1f;
                }

                ApplyCloseCursor();
            }
        }

        // T-RCN01 P1: не лочить курсор, если поверх открыто ещё одно окно (CN/диалог/маркет/рация) —
        // как в DialogWindow.Close / MarketWindowHost (T-DCN01 P1, T-MCN01 P1).
        private void ApplyCloseCursor()
        {
            var networkManager = Unity.Netcode.NetworkManager.Singleton;
            var uiNow = ProjectC.UI.UIManager.Instance;
            bool cnOpen = uiNow != null && uiNow.IsPanelOpen(CnPanelName);
            var dialogNow = ProjectC.Quests.UI.DialogWindow.Instance;
            bool dialogOpen = dialogNow != null && dialogNow.IsOpen;
            bool marketOpen = uiNow != null && uiNow.IsPanelOpen("MarketWindow");
            bool commOpen = ProjectC.Docking.UI.CommPanelWindow.Instance != null
                && ProjectC.Docking.UI.CommPanelWindow.Instance.IsOpen;
            if (networkManager != null && networkManager.IsListening && !cnOpen && !dialogOpen && !marketOpen && !commOpen)
            {
                UnityEngine.Cursor.lockState = CursorLockMode.Locked;
                UnityEngine.Cursor.visible = false;
            }
        }

        public void Show(ModuleShopDatabase database, int repaintCost = 0, int shipRecallCost = 500, int hullRepairCost = 300)
        {
            _sessionGen++; // T-RCN02 R3 (F12)
            _activeDatabase = database ?? shopDatabase;
            _repaintCost = repaintCost;
            _shipRecallCost = shipRecallCost;
            _hullRepairCost = hullRepairCost;

            if (_activeDatabase != null)
                ShipModuleCatalog.Initialize(_activeDatabase);

            if (_recallCostLabel != null)
                _recallCostLabel.text = $"{_shipRecallCost} {Loc.Get("ui.common.credits")}";

            // T-RCN01 P1: CN (PanelSettings 200) кроет это окно (sortingOrder 10) — закрываем CN
            // из стека первым, как DialogWindow.Show / MarketWindowHost.Show.
            var uiEarly = ProjectC.UI.UIManager.Instance;
            if (uiEarly != null && uiEarly.IsPanelOpen(CnPanelName)) uiEarly.ClosePanel(CnPanelName);

            // T-RCN01 P4: поиск каталога сбрасываем на каждое открытие (pending прошлого открытия не течёт).
            _modulesSearchText = string.Empty;
            _searchField?.SetValueWithoutNotify(string.Empty);
            _modulesSection?.RemoveFromClassList("repair-col--focus"); // T-RCN02 R3 (F10): акцент прошлого диплинка не течёт

            RefreshShipList();
            RequestOwnedModulesForSelectedShip(); // T-MODQ01: освежить квестовые права
            RefreshCredits();
            SetOpen(true);
            RegisterPanel();
            UpdatePaintUI(); // T-RCN02 R3 (F25): цена покраски этого NPC видна сразу, не сотая клика по цвету
            ApplyPendingFocus();
        }

        // T-RCN01 P1: зарегистрироваться в стеке UIManager один раз на показ.
        // Если UIManager недоступен — НЕ регистрируемся: сработает фолбэк-Esc в Update().
        private void RegisterPanel()
        {
            if (_panelRegistered) return;
            var ui = ProjectC.UI.UIManager.Instance ?? ProjectC.UI.UIManager.EnsureExists();
            if (ui == null) return;
            ui.OpenPanel(PanelName, PanelPriority, OnPanelCloseRequested, gameObject);
            _panelRegistered = ui.IsPanelOpen(PanelName);
        }

        // T-RCN01 P1: стек закрыл нас по Esc/CloseAllPanels. ClosePanel уже снял панель до колбэка.
        private void OnPanelCloseRequested()
        {
            _panelRegistered = false;
            Hide();
        }

        /// <summary>T-RCN01 P1: публичный диплинк из CN (образец CraftingWindow.OpenAt / MarketWindowHost.OpenAt).
        /// Фокусы примитивами; pending слот/модуль применяются один раз на ближайшем рендере.</summary>
        public void OpenAt(ModuleShopDatabase database, int repaintCost, int shipRecallCost, int hullRepairCost,
            int preselectKeyInstanceId, string focusSlotName, string focusModuleId)
        {
            if (preselectKeyInstanceId > 0) PreselectShip(preselectKeyInstanceId);
            _pendingSlotName = focusSlotName;
            _pendingModuleId = focusModuleId;
            Show(database, repaintCost, shipRecallCost, hullRepairCost);
        }

        private void ApplyPendingFocus()
        {
            if (string.IsNullOrEmpty(_pendingSlotName)) return;
            string slot = _pendingSlotName;
            _pendingSlotName = null;
            if (_selectedKeyId > 0 && _shipByKeyId.ContainsKey(_selectedKeyId))
            {
                OnSlotSelected(slot);
                // T-RCN01 P4: акцент колонки каталога на время диплинк-фокуса (снимается ручным выбором слота).
                _modulesSection?.AddToClassList("repair-col--focus");
            }
            else
            {
                // T-RCN02 R3 (F10): корабль не найден — pending-модуль не протекает в следующую сессию.
                _pendingModuleId = null;
            }
            // _pendingModuleId применяется снэпшотом в RenderCompatibleModules (класс фокуса строки).
        }

        private void RefreshCredits()
        {
            if (_creditsLabel == null) return;
            float credits = 0f;
            var trade = ProjectC.Trade.Core.TradeWorld.Instance;
            if (trade?.Repository != null)
            {
                ulong myId = Unity.Netcode.NetworkManager.Singleton != null
                    ? Unity.Netcode.NetworkManager.Singleton.LocalClientId : 0;
                credits = trade.Repository.GetCredits(myId);
            }
            _creditsLabel.text = Loc.Format("ui.repair.credits_label", $"{credits:F0}");
        }


        public void Hide()
        {
            _sessionGen++; // T-RCN02 R3 (F12): отложенные рефреши прошлой сессии не стреляют в новую
            SetOpen(false);

            // T-RCN01 P1: снять панель стека. ClosePanel вызовет OnPanelCloseRequested → Hide()
            // повторно, но _panelRegistered к этому моменту уже false — рекурсии нет.
            if (_panelRegistered)
            {
                _panelRegistered = false;
                var ui = ProjectC.UI.UIManager.Instance;
                if (ui != null && ui.IsPanelOpen(PanelName)) ui.ClosePanel(PanelName);
            }
        }

        public bool IsVisible() => IsOpen;

        private void OnCloseClicked() => Hide();

        // T-RCN01 P4: обратный диплинк в CN (образец CraftingWindow.OpenNavigatorCraft / маркет).
        // Хост ищем ДО Hide — иначе отказ писался бы в скрытое окно.
        private void OpenNavigatorRepair()
        {
            string focus = _selectedKeyId > 0 ? _selectedKeyId.ToString() : null;
            var host = FindAnyObjectByType<ProjectCCloudyNavigator.CloudyNavigatorHost>();
            if (host == null)
            {
                if (_statusLabel != null)
                    _statusLabel.text = Loc.Get("ui.repair.navigator_unavailable", "Навигатор сейчас недоступен");
                return;
            }
            Hide();
            host.Show();
            // T-RCN02 R3 (F14): CN отказал (диалог/маркет поверх, первый показ не смонтировался) —
            // возвращаем окно дока с прежними ценами и честным статусом, игрок не остаётся без UI.
            if (!host.IsOpen)
            {
                Show(_activeDatabase, _repaintCost, _shipRecallCost, _hullRepairCost);
                if (_statusLabel != null)
                    _statusLabel.text = Loc.Get("ui.repair.navigator_unavailable", "Навигатор сейчас недоступен");
                return;
            }
            if (host.Window == null) return;
            host.Window.OpenRepairSection(focus);
        }

        public void PreselectShip(int keyInstanceId)
        {
            _selectedKeyId = keyInstanceId;
        }

        // ============================================================
        // Ship List
        // ============================================================

        private void RefreshShipList()
        {
            _keyInstanceIds.Clear();
            _shipByKeyId.Clear();

            ulong myId = Unity.Netcode.NetworkManager.Singleton != null
                ? Unity.Netcode.NetworkManager.Singleton.LocalClientId : 0;

            var invWorld = ProjectC.Items.InventoryWorld.Instance;
            if (invWorld != null)
            {
                var myShips = invWorld.GetMyShips(myId);
                foreach (var (instanceId, shipNetId) in myShips)
                {
                    if (!Unity.Netcode.NetworkManager.Singleton.SpawnManager.SpawnedObjects
                        .TryGetValue(shipNetId, out var netObj)) continue;
                    var sc = netObj.GetComponent<ShipController>();
                    if (sc == null) continue;

                    _keyInstanceIds.Add(instanceId);
                    _shipByKeyId[instanceId] = sc;
                }
            }

            if (_keyInstanceIds.Count == 0 && KeyRodInstanceWorld.IsInitialized)
            {
                var instanceIds = KeyRodInstanceWorld.GetInstancesForPlayer(myId);
                foreach (int id in instanceIds)
                {
                    var inst = KeyRodInstanceWorld.GetInstance(id);
                    if (inst == null || inst.registeredShipId == 0) continue;
                    if (!Unity.Netcode.NetworkManager.Singleton.SpawnManager.SpawnedObjects
                        .TryGetValue(inst.registeredShipId, out var netObj)) continue;
                    var sc = netObj.GetComponent<ShipController>();
                    if (sc == null) continue;

                    _keyInstanceIds.Add(id);
                    _shipByKeyId[id] = sc;
                }
            }

            BuildShipDropdown();

            if (_keyInstanceIds.Count > 0)
            {
                int idx = _selectedKeyId > 0 ? _keyInstanceIds.IndexOf(_selectedKeyId) : -1;
                if (idx < 0) idx = 0;
                SelectShip(idx);
            }
            else
            {
                _selectedKeyId = -1;
                ClearShipView();
            }
        }

        private void BuildShipDropdown()
        {
            if (_shipDropdownContainer == null) return;
            _shipDropdownContainer.Clear();

            var dd = new CustomDropdown();
            var choices = new List<string>();
            foreach (int id in _keyInstanceIds)
            {
                if (_shipByKeyId.TryGetValue(id, out var sc))
                    choices.Add($"🚀 {ResolveDisplayName(sc)}");
                else
                    choices.Add(Loc.Format("ui.repair.key_fallback", id));
            }
            dd.SetChoices(choices, -1);
            dd.OnSelectionChanged += (idx) =>
            {
                if (idx >= 0 && idx < _keyInstanceIds.Count)
                    SelectShip(idx);
            };

            _shipDropdownContainer.Add(dd);
        }

        // ============================================================
        // Slot Dropdown
        // ============================================================

        private void BuildSlotDropdown(ShipController sc)
        {
            if (_slotDropdownContainer == null) return;
            _slotDropdownContainer.Clear();

            var mm = sc.ShipModuleManager;
            if (mm == null || mm.slots == null || mm.slots.Count == 0) return;

            var dd = new CustomDropdown();
            var choices = new List<string>();
            var slotNames = new List<string>();
            foreach (var slot in mm.slots)
            {
                if (slot == null) continue;
                string name = slot.gameObject.name;
                string suffix = slot.isOccupied
                    ? Loc.Format("ui.repair.slot_occupied_suffix", ResolveModuleName(slot.installedModule))
                    : Loc.Get("ui.repair.slot_empty_suffix", " [пусто]");
                choices.Add($"{name}{suffix}");
                slotNames.Add(name);
            }

            dd.SetChoices(choices, -1);
            dd.OnSelectionChanged += (idx) =>
            {
                if (idx >= 0 && idx < slotNames.Count)
                    OnSlotSelected(slotNames[idx]);
            };

            _slotDropdownContainer.Add(dd);
        }

        // ============================================================
        // Ship Selection
        // ============================================================

        private void SelectShip(int index)
        {
            if (index < 0 || index >= _keyInstanceIds.Count) return;
            _selectedKeyId = _keyInstanceIds[index];

            // Камера: переключиться на выбранный корабль
            if (_shipByKeyId.TryGetValue(_selectedKeyId, out var sc) && sc != null)
            {
                CachePlayerCamera();
                if (_obsCamera != null && _playerCam != null)
                    _obsCamera.FlyToShip(sc.transform, _playerCam);
            }

            RenderShip();
            RequestOwnedModulesForSelectedShip(); // T-MODQ01
        }

        private void RenderShip()
        {
            if (!_shipByKeyId.TryGetValue(_selectedKeyId, out var sc) || sc == null) return;

            if (_shipClassLabel != null)
                _shipClassLabel.text = Loc.Format("ui.repair.ship_class", sc.ShipFlightClass.ToString());

            var mm = sc.ShipModuleManager;
            if (_shipPowerLabel != null && mm != null)
                _shipPowerLabel.text = Loc.Format("ui.repair.ship_power", mm.currentPowerUsage, mm.availablePower);

            UpdateHullInfo(sc);

            BuildSlotDropdown(sc);
            _selectedSlotName = null;
            UpdateInstalledInfo();
            ClearModulesView();
        }

        // ============================================================
        // T-HULL: Hull durability + repair
        // ============================================================

        private void UpdateHullInfo(ShipController sc)
        {
            var hull = sc != null ? sc.Hull : null;

            if (hull == null)
            {
                if (_headerHull != null) { _headerHull.text = string.Empty; _headerHull.style.display = DisplayStyle.None; }
                if (_hullLabel != null) _hullLabel.text = Loc.Get("ui.ship.hull_empty");
                if (_hullBarFill != null) _hullBarFill.style.width = Length.Percent(0);
                if (_hullBtn != null)
                {
                    _hullBtn.SetEnabled(false);
                    _hullBtn.text = Loc.Get("ui.repair.btn.repair", "Починить"); // F13: не старый ценник прошлого корабля
                }
                return;
            }

            int cur = hull.CurrentHull;
            int max = hull.MaxHull;
            float pct = max > 0 ? Mathf.Clamp01((float)cur / max) : 0f;

            if (_hullBarFill != null)
            {
                _hullBarFill.style.width = Length.Percent(pct * 100f);
                Color c;
                if (pct > 0.5f) c = new Color(0.47f, 0.86f, 0.59f, 0.9f);
                else if (pct > 0.25f) c = new Color(0.94f, 0.78f, 0.31f, 0.9f);
                else c = new Color(0.86f, 0.31f, 0.31f, 0.9f);
                _hullBarFill.style.backgroundColor = c;
            }

            if (_hullLabel != null)
            {
                _hullLabel.text = hull.IsBroken
                    ? Loc.Format("ui.repair.hull_broken", cur, max)
                    : Loc.Format("ui.repair.hull_normal", cur, max);
            }

            if (_hullBtn != null)
            {
                bool needsRepair = cur < max;
                bool isDocked = sc.IsDocked;
                _hullBtn.SetEnabled(needsRepair && isDocked);
                int socialCost = GetSocialHullRepairCost();
                _hullBtn.text = needsRepair
                    ? Loc.Format("ui.repair.hull_repair_btn", socialCost)
                    : Loc.Get("ui.repair.hull_ok_btn");
                // T-RCN01 P4: причина недоступности — hover-карточка (_tip в EnsureBuilt), не нативный tooltip.
            }

            if (_headerHull != null)
            {
                int pctInt = Mathf.RoundToInt(pct * 100f);
                // T-RCN02 R3: чип через Loc-ключи с русским фолбэком (таблицы — X6 в 05_E2E_REVIEW).
                string dockText = sc.IsDocked
                    ? Loc.Get("ui.repair.docked", "в доке")
                    : Loc.Get("ui.repair.not_docked", "не в доке");
                string chipFmt = Loc.Get("ui.repair.header_hull", "Корпус {0}% · {1}");
                _headerHull.text = string.Format(chipFmt, pctInt, dockText);
                _headerHull.style.display = DisplayStyle.Flex;
            }
        }

        private void OnRepairHullClicked()
        {
            if (_selectedKeyId <= 0) return;
            if (!_shipByKeyId.TryGetValue(_selectedKeyId, out var sc)) return;

            var server = sc.GetComponent<ShipModuleServer>();
            if (server != null)
            {
                server.RequestRepairHull(_selectedKeyId, GetSocialHullRepairCost());
                if (_statusLabel != null)
                    _statusLabel.text = Loc.Get("ui.repair.hull_request");
                StartCoroutine(DelayedRefresh(0.5f, _sessionGen));
            }
        }

        /// <summary>T-SOC-50: «Полевой ремонт» — та же скидка, что и на сервере.</summary>
        private int GetSocialHullRepairCost()
        {
            float mult = ProjectC.Skills.SocialSkillService.GetLocalProfile().RepairCostMult;
            return Mathf.Max(0, Mathf.RoundToInt(_hullRepairCost * mult));
        }

        // ═══════════════════════════════════════════════════════════
        // Ship Recall — вызвать корабль на ближайший свободный пад
        // ═══════════════════════════════════════════════════════════

        private void OnRecallShipClicked()
        {
            if (_selectedKeyId <= 0) return;
            if (!_shipByKeyId.TryGetValue(_selectedKeyId, out var sc)) return;

            // Проверить credits
            float credits = 0f;
            var trade = ProjectC.Trade.Core.TradeWorld.Instance;
            if (trade?.Repository != null)
            {
                ulong myId = Unity.Netcode.NetworkManager.Singleton != null
                    ? Unity.Netcode.NetworkManager.Singleton.LocalClientId : 0;
                credits = trade.Repository.GetCredits(myId);
            }

            if (credits < _shipRecallCost)
            {
                if (_statusLabel != null)
                    _statusLabel.text = Loc.Format("ui.repair.insufficient_funds", _shipRecallCost, $"{credits:F0}");
                return;
            }

            // Найти ближайший свободный пад
            var pads = FindObjectsByType<ProjectC.Docking.Stations.DockingPadTriggerBox>(
                FindObjectsInactive.Exclude);

            ProjectC.Docking.Stations.DockingPadTriggerBox nearestPad = null;
            float nearestDist = float.MaxValue;

            foreach (var pad in pads)
            {
                if (pad.IsShipInside) continue; // занят

                float dist = Vector3.Distance(
                    _playerCam != null ? _playerCam.transform.position : Vector3.zero,
                    pad.transform.position);

                if (dist < nearestDist)
                {
                    nearestDist = dist;
                    nearestPad = pad;
                }
            }

            if (nearestPad == null)
            {
                if (_statusLabel != null)
                    _statusLabel.text = Loc.Get("ui.repair.no_pads");
                return;
            }

            // Отправить RPC на корабль
            if (sc.IsSpawned)
            {
                sc.RecallShipToPadServerRpc(nearestPad.transform.position, _shipRecallCost);
                if (_statusLabel != null)
                    _statusLabel.text = Loc.Format("ui.repair.recalled", nearestPad.PadId);
                StartCoroutine(DelayedRefresh(1f, _sessionGen));
            }
            else
            {
                if (_statusLabel != null)
                    _statusLabel.text = Loc.Get("ui.repair.not_spawned");
            }
        }

        private void ClearShipView()
        {
            if (_shipClassLabel != null) _shipClassLabel.text = Loc.Get("ui.repair.ship_class_empty", "Class: —");
            if (_shipPowerLabel != null) _shipPowerLabel.text = Loc.Get("ui.repair.power_empty", "Power: —");
            if (_hullLabel != null) _hullLabel.text = Loc.Get("ui.ship.hull_empty");
            if (_hullBarFill != null) _hullBarFill.style.width = Length.Percent(0);
            if (_hullBtn != null) _hullBtn.SetEnabled(false);
            // T-RCN02 R3 (F13): чип корпуса и цвет установленного не переживают сброс списка кораблей.
            if (_headerHull != null) { _headerHull.text = string.Empty; _headerHull.style.display = DisplayStyle.None; }
            if (_installedLabel != null)
            {
                _installedLabel.text = Loc.Format("ui.repair.installed_label", Loc.Get("ui.character.no_data"));
                _installedLabel.style.color = new StyleColor(new Color(0.702f, 0.761f, 0.851f));
            }
            if (_slotDropdownContainer != null) _slotDropdownContainer.Clear();
            if (_installedActions != null) _installedActions.Clear();
            ClearModulesView();
        }

        // ============================================================
        // Installed Module Info + Sell Button
        // ============================================================

        private void UpdateInstalledInfo()
        {
            if (_installedLabel == null || _installedActions == null) return;
            _installedActions.Clear();

            if (string.IsNullOrEmpty(_selectedSlotName) || _selectedKeyId <= 0)
            {
                _installedLabel.style.color = new StyleColor(new Color(0.702f, 0.761f, 0.851f)); // T-RCN02 R3 (F22): сброс цвета редкости
                _installedLabel.text = Loc.Format("ui.repair.installed_label", Loc.Get("ui.character.no_data"));
                return;
            }

            if (!_shipByKeyId.TryGetValue(_selectedKeyId, out var sc)) return;
            var mm = sc.ShipModuleManager;
            if (mm == null)
            {
                _installedLabel.style.color = new StyleColor(new Color(0.702f, 0.761f, 0.851f));
                _installedLabel.text = Loc.Format("ui.repair.installed_label", Loc.Get("ui.character.no_data"));
                return;
            }

            ModuleSlot targetSlot = null;
            foreach (var slot in mm.slots)
            {
                if (slot != null && slot.gameObject.name == _selectedSlotName)
                { targetSlot = slot; break; }
            }

            if (targetSlot == null || !targetSlot.isOccupied)
            {
                _installedLabel.style.color = new StyleColor(new Color(0.702f, 0.761f, 0.851f)); // T-RCN02 R3 (F22)
                _installedLabel.text = Loc.Get("ui.repair.slot_empty");
                return;
            }

            var mod = targetSlot.installedModule;
            string installedSummary = mod.BuildEffectsSummary();
            // T-MODQ01: квестовый модуль помечаем в подписи и не предлагаем продажу (сервер всё равно откажет).
            bool isQuestInstalled = targetSlot.installedProvenance == ModuleProvenance.QuestReward;
            string questSuffix = isQuestInstalled
                ? " — " + Loc.Get("ui.repair.quest_installed", "квестовая награда, продать нельзя")
                : "";
            _installedLabel.text = Loc.Format("ui.repair.installed_label",
                $"{ResolveModuleName(mod)} [T{mod.tier} · {mod.GetRarityDisplayName()}] — {installedSummary}{questSuffix}");
            _installedLabel.style.color = new StyleColor(mod.GetRarityColor());

            if (isQuestInstalled) return;

            // Найти цену продажи
            int sellPrice = ComputeSellPrice(mod.moduleId);

            var sellBtn = new Button(() => OnSellClicked(_selectedSlotName, sellPrice));
            sellBtn.text = Loc.Format("ui.repair.sell_btn", sellPrice);
            sellBtn.AddToClassList("repair-btn");
            sellBtn.AddToClassList("repair-btn-sell");
            _installedActions.Add(sellBtn);
        }

        private int ComputeSellPrice(string moduleId)
        {
            if (_activeDatabase == null) return 0;
            foreach (var mod in _activeDatabase.entries)
            {
                if (mod != null && mod.moduleId == moduleId)
                    return Mathf.Max(1, mod.costCredits / 2);
            }
            return 0;
        }

        private void OnSellClicked(string slotName, int sellCredits)
        {
            if (_selectedKeyId <= 0) return;

            if (!_shipByKeyId.TryGetValue(_selectedKeyId, out var sc)) return;
            var server = sc.GetComponent<ShipModuleServer>();
            if (server != null)
            {
                server.RequestSellModule(_selectedKeyId, slotName, sellCredits);
                if (_statusLabel != null)
                    _statusLabel.text = Loc.Format("ui.repair.sell_status", slotName, sellCredits);
                StartCoroutine(DelayedRefresh(0.5f, _sessionGen));
            }
            else
            {
                Debug.LogWarning("[RepairManagerWindow] ShipModuleServer not found on ship");
            }
        }

        // ============================================================
        // Slot Selection → Modules
        // ============================================================

        private void OnSlotSelected(string slotName)
        {
            _modulesSection?.RemoveFromClassList("repair-col--focus"); // T-RCN01 P4
            _selectedSlotName = slotName;
            UpdateInstalledInfo();
            RenderCompatibleModules(slotName);
        }

        // ============================================================
        // Compatible Modules
        // ============================================================

        private void RenderCompatibleModules(string slotName)
        {
            if (_modulesContainer == null) return;
            // T-RCN02 R3 (F10): pending-модуль потребляется первым рендером (снэпшот), не протекает между сессиями.
            string pendingModule = _pendingModuleId;
            _pendingModuleId = null;
            _modulesContainer.Clear();

            if (_modulesHeader != null)
                _modulesHeader.text = Loc.Format("ui.repair.modules_for_slot", slotName);

            if (_activeDatabase == null)
            {
                var err = new Label(Loc.Get("ui.repair.no_database"));
                err.AddToClassList("repair-empty-label");
                _modulesContainer.Add(err);
                return;
            }

            if (!_shipByKeyId.TryGetValue(_selectedKeyId, out var sc))
            {
                _modulesContainer.Add(new Label(Loc.Get("ui.repair.no_ship")));
                return;
            }

            var mm = sc.ShipModuleManager;
            ModuleSlot targetSlot = null;
            if (mm != null)
            {
                foreach (var s in mm.slots)
                {
                    if (s != null && s.gameObject.name == slotName) { targetSlot = s; break; }
                }
            }

            bool any = false;
            float playerCredits = GetPlayerCredits();
            // T-MODQ01: quest-модуль в слоте зачёта не даёт (сервер занулит в любом случае).
            int tradeInCredits = (targetSlot != null && targetSlot.isOccupied && targetSlot.installedModule != null
                    && targetSlot.installedProvenance != ModuleProvenance.QuestReward)
                ? ComputeSellPrice(targetSlot.installedModuleId)
                : 0;

            foreach (var mod in _activeDatabase.entries)
            {
                if (mod == null) continue;

                // Совместимость со слотом
                if (targetSlot != null && !targetSlot.ValidateCompatibility(mod))
                    continue;

                // Совместимость с классом корабля
                if (!mod.IsCompatibleWithClass(sc.ShipFlightClass))
                    continue;

                // Уже установлен в этом слоте
                if (targetSlot != null && targetSlot.isOccupied &&
                    targetSlot.installedModuleId == mod.moduleId)
                    continue;

                // T-RCN01 P4: поиск по каталогу (имя/id/эффекты), текст — из шапки каталога.
                if (_modulesSearchText.Length > 0)
                {
                    string hay = (ResolveModuleName(mod) + " " + mod.moduleId + " " + mod.BuildEffectsSummary()).ToLowerInvariant();
                    if (!hay.Contains(_modulesSearchText)) continue;
                }

                any = true;

                // T-MODQ01: право на бесплатную установку (клиентский кэш; сервер перепроверит по SenderClientId).
                bool hasQuestGrant = ShipModuleServer.ClientHasOwnedModule(mod.moduleId);

                var row = new VisualElement();
                row.AddToClassList("repair-module-row");

                // Tier
                string tierStr = $"T{mod.tier} " + new string('★', Mathf.Clamp(mod.tier, 1, 4));
                var tierLbl = new Label(tierStr);
                tierLbl.AddToClassList("repair-module-tier");
                tierLbl.style.color = new StyleColor(mod.GetRarityColor());
                row.Add(tierLbl);

                // Info
                var infoCol = new VisualElement();
                infoCol.AddToClassList("repair-module-info");

                var nameLbl = new Label($"{ResolveModuleName(mod)} [{mod.GetRarityDisplayName()}]"
                    + (hasQuestGrant ? " ◆ " + Loc.Get("ui.repair.badge_quest", "Квест") : ""));
                nameLbl.AddToClassList("repair-module-name");
                nameLbl.style.color = new StyleColor(mod.GetRarityColor());
                infoCol.Add(nameLbl);

                // Effects summary (T-MOD05)
                var effectsLbl = new Label(mod.BuildEffectsSummary());
                effectsLbl.AddToClassList("repair-module-price");
                effectsLbl.style.color = new StyleColor(new Color(0.76f, 0.88f, 0.98f, 0.95f));
                // T-RCN01 P4: описание/цена — hover-карточка строки ниже, не нативный tooltip.
                infoCol.Add(effectsLbl);

                // Price + power (T-MODQ01: по праву — 0 кр., ресурсы не требуются)
                int netCost = hasQuestGrant ? 0 : Mathf.Max(0, mod.costCredits - tradeInCredits);
                string priceStr = hasQuestGrant
                    ? Loc.Get("ui.repair.quest_free", "Бесплатно · квестовая награда")
                    : tradeInCredits > 0
                        ? $"{netCost} кр. (база {mod.costCredits}, зачёт −{tradeInCredits})"
                        : Loc.Format("ui.repair.price_credits", mod.costCredits);
                if (!hasQuestGrant && mod.requiredResources != null && mod.requiredResources.Length > 0)
                {
                    var resParts = new List<string>();
                    foreach (var rr in mod.requiredResources)
                        resParts.Add($"{rr.itemId} ×{rr.amount}");
                    priceStr += " + " + string.Join(", ", resParts);
                }

                if (mod.powerConsumption > 0)
                {
                    int avail = mm != null ? mm.GetAvailablePower() : 0;
                    // Если слот занят — старый модуль освободит энергию
                    if (targetSlot != null && targetSlot.isOccupied)
                        avail += targetSlot.installedModule.powerConsumption;
                    priceStr += Loc.Format("ui.repair.power_avail", mod.powerConsumption, avail);
                }

                var priceLbl = new Label(priceStr);
                priceLbl.AddToClassList("repair-module-price");
                infoCol.Add(priceLbl);

                row.Add(infoCol);

                // Install button
                var installBtn = new Button(() => OnInstallClicked(slotName, mod.moduleId));
                installBtn.text = hasQuestGrant
                    ? Loc.Get("ui.repair.install_free", "Установить бесплатно")
                    : Loc.Get("ui.repair.install");
                installBtn.AddToClassList("repair-btn");
                installBtn.AddToClassList("repair-btn-install");

                string failReason = string.Empty;
                bool canInstall = mm != null && mm.CanInstallModule(targetSlot, mod, out failReason);
                if (canInstall && playerCredits < netCost)
                {
                    canInstall = false;
                    failReason = $"Недостаточно кредитов (нужно {netCost}, есть {playerCredits:F0})";
                }
                if (canInstall && !sc.IsDocked)
                {
                    canInstall = false;
                    failReason = Loc.Get("ui.repair.dock_required", "Корабль должен быть в доке");
                }

                if (!canInstall)
                {
                    installBtn.SetEnabled(false);
                    // T-RCN02 R3 (F11): вложенный hover на кнопку ломал карточку строки —
                    // причина отказа уже несёт карточка строки (danger-foot ниже).
                }

                row.Add(installBtn);
                // T-RCN01 P1: pending-фокус модуля из диплинка CN (снэпшот выше, один раз).
                if (!string.IsNullOrEmpty(pendingModule) && pendingModule == mod.moduleId)
                {
                    row.AddToClassList("repair-module-row--focus");
                }
                // T-RCN01 P4: hover-карточка строки модуля (эффекты/цена/описание), контент — в момент показа.
                {
                    string capturedName = ResolveModuleName(mod);
                    string capturedSub = mod.GetRarityDisplayName();
                    string capturedEffects = mod.BuildEffectsSummary();
                    string capturedPrice = priceStr;
                    string capturedDesc = mod.description;
                    string capturedFail = canInstall ? null : failReason;
                    _tip?.Hover(row, () =>
                    {
                        var card = RepairTipCard.Make(capturedName, capturedSub)
                            .Row("эффекты", capturedEffects)
                            .Row("цена", capturedPrice);
                        if (!string.IsNullOrEmpty(capturedFail)) card.FootText(capturedFail, 2);
                        else if (!string.IsNullOrEmpty(capturedDesc)) card.FootText(capturedDesc, 0);
                        return card;
                    });
                }
                _modulesContainer.Add(row);
            }

            if (!any)
            {
                // T-RCN02 R3 (F26): пустой поиск — не «нет совместимых», а честное «не найдено по запросу».
                var none = new Label(_modulesSearchText.Length > 0
                    ? Loc.Get("ui.repair.search_empty", "По запросу ничего не найдено")
                    : Loc.Get("ui.repair.no_modules"));
                none.AddToClassList("repair-empty-label");
                _modulesContainer.Add(none);
            }
        }

        private void OnInstallClicked(string slotName, string moduleId)
        {
            if (_selectedKeyId <= 0) return;

            if (!_shipByKeyId.TryGetValue(_selectedKeyId, out var sc)) return;
            var server = sc.GetComponent<ShipModuleServer>();
            if (server != null)
            {
                server.RequestInstallModule(_selectedKeyId, slotName, moduleId);
                server.RequestOwnedModules(); // T-MODQ01: право могло списаться — освежить кэш после установки
                if (_statusLabel != null)
                    _statusLabel.text = Loc.Format("ui.repair.install_request", moduleId, slotName);
                StartCoroutine(DelayedRefresh(0.5f, _sessionGen));
            }
            else
            {
                Debug.LogWarning("[RepairManagerWindow] ShipModuleServer not found on ship");
            }
        }

        private void ClearModulesView()
        {
            if (_modulesContainer != null) _modulesContainer.Clear();
            if (_modulesHeader != null) _modulesHeader.text = Loc.Get("ui.repair.available_modules");
        }

        private static float GetPlayerCredits()
        {
            var trade = ProjectC.Trade.Core.TradeWorld.Instance;
            if (trade?.Repository == null) return float.MaxValue;
            ulong myId = Unity.Netcode.NetworkManager.Singleton != null
                ? Unity.Netcode.NetworkManager.Singleton.LocalClientId : 0;
            return trade.Repository.GetCredits(myId);
        }

        private IEnumerator DelayedRefresh(float delay, int gen)
        {
            yield return new WaitForSeconds(delay);
            // T-RCN02 R3 (F12): рефреш прошлой сессии (закрыли/переоткрыли за задержку) не стреляет в новую;
            // слот восстанавливаем после RenderShip (паттерн HandleLocaleChanged) — иначе список модулей пустел.
            if (IsOpen && gen == _sessionGen && _selectedKeyId > 0)
            {
                RefreshCredits();
                string slot = _selectedSlotName;
                RenderShip();
                if (!string.IsNullOrEmpty(slot))
                    OnSlotSelected(slot);
                if (_statusLabel != null)
                    _statusLabel.text = Loc.Get("ui.repair.done");
            }
        }

        // ============================================================
        // Helpers
        // ============================================================

        private static string ResolveDisplayName(ShipController sc)
        {
            if (sc == null) return "—";
            string n = sc.CustomDisplayName;
            if (!string.IsNullOrEmpty(n)) return n;
            return sc.GetType().Name;
        }

        /// <summary>T-ALT02: модуль без displayName показываем его moduleId.</summary>
        private static string ResolveModuleName(ShipModule module)
        {
            if (module == null) return "—";
            return string.IsNullOrEmpty(module.displayName) ? module.moduleId : module.displayName;
        }

        // ============================================================
        // Camera Observation Helpers
        // ============================================================

        /// <summary>Найти и закэшировать камеру игрока (ThirdPersonCamera).</summary>
        private void CachePlayerCamera()
        {
            if (_playerCam != null) return;

            var tpc = FindAnyObjectByType<SpringArmCamera>();
            if (tpc != null)
                _playerCam = tpc.GetComponent<Camera>();
        }

        /// <summary>Подписаться на PointerDown/PointerUp для стрелок камеры.</summary>
        private void WireCameraArrows()
        {
            if (_cameraArrows == null) return;

            WireArrowButton("cam-arrow-up");
            WireArrowButton("cam-arrow-down");
            WireArrowButton("cam-arrow-left");
            WireArrowButton("cam-arrow-right");
        }

        private void WireArrowButton(string btnName)
        {
            var btn = _cameraArrows.Q<Button>(btnName);
            if (btn == null) return;

            btn.RegisterCallback<PointerDownEvent>(OnArrowDown, TrickleDown.TrickleDown);
            btn.RegisterCallback<PointerUpEvent>(OnArrowUp, TrickleDown.TrickleDown);
            btn.RegisterCallback<PointerLeaveEvent>(OnArrowLeave, TrickleDown.TrickleDown);
        }

        // Отслеживание зажатых стрелок
        private bool _arrowUpHeld;
        private bool _arrowDownHeld;
        private bool _arrowLeftHeld;
        private bool _arrowRightHeld;

        private void OnArrowDown(PointerDownEvent evt)
        {
            var btn = evt.target as Button;
            if (btn == null) return;
            SetArrowHeld(btn.name, true);
        }

        private void OnArrowUp(PointerUpEvent evt)
        {
            var btn = evt.target as Button;
            if (btn == null) return;
            SetArrowHeld(btn.name, false);
        }

        private void OnArrowLeave(PointerLeaveEvent evt)
        {
            var btn = evt.target as Button;
            if (btn == null) return;
            SetArrowHeld(btn.name, false);
        }

        private void SetArrowHeld(string btnName, bool held)
        {
            switch (btnName)
            {
                case "cam-arrow-up":    _arrowUpHeld = held; break;
                case "cam-arrow-down":  _arrowDownHeld = held; break;
                case "cam-arrow-left":  _arrowLeftHeld = held; break;
                case "cam-arrow-right": _arrowRightHeld = held; break;
            }
        }

        private void HandleCameraArrowHeld()
        {
            if (_obsCamera == null || !_obsCamera.IsActive) return;

            float yawDelta = 0f;
            float pitchDelta = 0f;

            if (_arrowLeftHeld)  yawDelta -= 1f;
            if (_arrowRightHeld) yawDelta += 1f;
            if (_arrowUpHeld)    pitchDelta += 1f;
            if (_arrowDownHeld)  pitchDelta -= 1f;

            if (Mathf.Approximately(yawDelta, 0f) && Mathf.Approximately(pitchDelta, 0f))
                return;

            float speed = 60f; // градусов/сек
            _obsCamera.Rotate(yawDelta * speed * Time.deltaTime, pitchDelta * speed * Time.deltaTime);
        }

        // ============================================================
        // Ship Repainting — Color Palette
        // ============================================================

        private static readonly (string name, Color color)[] PaintPresets =
        {
            ("⚪ Белый",     new Color(0.9f, 0.9f, 0.9f)),
            ("🔘 Серый",     new Color(0.5f, 0.5f, 0.5f)),
            ("⚫ Чёрный",    new Color(0.15f, 0.15f, 0.15f)),
            ("🔴 Красный",   new Color(0.85f, 0.2f, 0.2f)),
            ("🔵 Синий",     new Color(0.2f, 0.4f, 0.85f)),
            ("🟢 Зелёный",   new Color(0.2f, 0.75f, 0.35f)),
            ("🟡 Жёлтый",    new Color(0.9f, 0.8f, 0.15f)),
            ("🟠 Оранжевый", new Color(0.9f, 0.5f, 0.1f)),
            ("🟣 Фиолетовый",new Color(0.6f, 0.2f, 0.8f)),
            ("🔷 Бирюзовый", new Color(0.1f, 0.7f, 0.7f)),
        };

        private void BuildPaintPalette()
        {
            if (_paintSection == null) return;

            // Найти или создать контейнер для кнопок-цветов
            var paletteContainer = _paintSection.Q<VisualElement>("repair-paint-palette");
            if (paletteContainer == null) return;
            paletteContainer.Clear();

            foreach (var (name, color) in PaintPresets)
            {
                var btn = new Button();
                string localizedName = LocalizePaintPreset(name);
                btn.text = localizedName;
                btn.AddToClassList("paint-color-btn");
                btn.style.backgroundColor = new StyleColor(color);
                // T-RCN01 P4: имя цвета — hover-карточка, не нативный tooltip.
                string capturedColorName = localizedName;
                _tip?.Hover(btn, () => RepairTipCard.Make(capturedColorName, "цвет корабля")
                    .FootText("клик — выбрать цвет"), 0.25f);
                btn.userData = color;

                btn.clicked += () =>
                {
                    _selectedPaintColor = (Color)btn.userData;
                    UpdatePaintUI();
                };

                paletteContainer.Add(btn);
            }

            UpdatePaintUI();
        }

        private void WirePaintApplyButton()
        {
            if (_paintApplyBtn != null)
            {
                _paintApplyBtn.clicked -= OnPaintClicked;
                _paintApplyBtn.clicked += OnPaintClicked;
            }
        }

                private static string LocalizePaintPreset(string fallback)
        {
            switch (fallback)
            {
                case "⚪ Белый": return Loc.Get("ui.repair.color.white", fallback);
                case "🔘 Серый": return Loc.Get("ui.repair.color.gray", fallback);
                case "⚫ Чёрный": return Loc.Get("ui.repair.color.black", fallback);
                case "🔴 Красный": return Loc.Get("ui.repair.color.red", fallback);
                case "🔵 Синий": return Loc.Get("ui.repair.color.blue", fallback);
                case "🟢 Зелёный": return Loc.Get("ui.repair.color.green", fallback);
                case "🟡 Жёлтый": return Loc.Get("ui.repair.color.yellow", fallback);
                case "🟠 Оранжевый": return Loc.Get("ui.repair.color.orange", fallback);
                case "🟣 Фиолетовый": return Loc.Get("ui.repair.color.purple", fallback);
                case "🔷 Бирюзовый": return Loc.Get("ui.repair.color.turquoise", fallback);
                default: return fallback;
            }
        }

private void UpdatePaintUI()
        {
            if (_paintCostLabel != null)
                _paintCostLabel.text = _repaintCost > 0 ? Loc.Format("ui.repair.paint_cost", _repaintCost) : Loc.Get("ui.repair.free");

            if (_paintApplyBtn != null)
            {
                _paintApplyBtn.SetEnabled(_selectedPaintColor.HasValue && _selectedKeyId > 0);
                string label = _selectedPaintColor.HasValue ? Loc.Format("ui.repair.paint_btn", _repaintCost) : Loc.Get("ui.repair.paint_select");
                _paintApplyBtn.text = label;
            }

            // Подсветка активного цвета
            var paletteContainer = _paintSection?.Q<VisualElement>("repair-paint-palette");
            if (paletteContainer != null)
            {
                foreach (var child in paletteContainer.Children())
                {
                    var btn = child as Button;
                    if (btn == null) continue;
                    bool isSelected = _selectedPaintColor.HasValue &&
                        ((Color)btn.userData) == _selectedPaintColor.Value;
                    btn.EnableInClassList("paint-color-btn--selected", isSelected);
                }
            }
        }

        private void OnPaintClicked()
        {
            if (!_selectedPaintColor.HasValue || _selectedKeyId <= 0) return;
            if (!_shipByKeyId.TryGetValue(_selectedKeyId, out var sc)) return;

            var server = sc.GetComponent<ShipModuleServer>();
            if (server != null)
            {
                server.RequestRepaintShip(_selectedKeyId, _selectedPaintColor.Value, _repaintCost);
                if (_statusLabel != null)
                    _statusLabel.text = Loc.Get("ui.repair.paint_request");
                StartCoroutine(DelayedRefresh(0.5f, _sessionGen));
            }
            else
            {
                Debug.LogWarning("[RepairManagerWindow] ShipModuleServer not found on ship");
            }
        }
    }
}

