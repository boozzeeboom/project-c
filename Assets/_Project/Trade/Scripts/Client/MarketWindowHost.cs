using System;
using ProjectC.Localization;
using ProjectC.Trade.Core;
using ProjectC.Trade.Network;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectC.Trade.Client
{
    /// <summary>
    /// Общий host для окна рынка.
    /// Отвечает только за жизненный цикл UIDocument, общую шапку, навигацию,
    /// modal visibility и shared feedback. Логика вкладок находится в отдельных
    /// контроллерах.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class MarketWindowHost : MonoBehaviour
    {
        [Header("UI Assets (можно Resources fallback)")]
        [SerializeField] protected VisualTreeAsset marketWindowUxml;
        [SerializeField] protected StyleSheet marketWindowUss;

        [Header("Behavior")]
        [SerializeField] protected bool visibleOnStart = false;

        protected UIDocument _doc;
        protected VisualElement _root;
        protected VisualElement _mainContainer;
        protected Label _locationLabel;
        protected Label _creditsLabel;
        protected Label _warehouseInfoLabel;
        protected Label _timeInfoLabel;
        protected Label _messageLabel;

        protected MarketTabController _marketTab;
        protected ContractsMarketTabController _contractsTab;
        protected ExchangeTabController _exchangeTab;

        private bool _built;
        private bool _visibilityInitialized;
        private bool _visible;
        private string _activeTab = "market";

        // T-MCN01 P1: регистрация в стеке UIManager (как DialogWindow/CN) — Esc закрывает только
        // верхнее окно, единый input-lock и курсор. Приоритет 65: выше CN (60), ниже диалога (70).
        public const string PanelName = "MarketWindow";
        public const int PanelPriority = 65;
        private const string CnPanelName = "CloudyNavigator";
        private bool _panelRegistered;

        protected bool LifecycleDisabled { get; private set; }
        public string ActiveTab => _activeTab;
        public bool IsWindowVisible => _visible;
        public MarketClientState MarketState => _marketTab != null ? _marketTab.State : MarketClientState.Instance;
        public string CurrentLocationId => _marketTab != null && !string.IsNullOrEmpty(_marketTab.CurrentLocationId)
            ? _marketTab.CurrentLocationId
            : MarketZoneRegistry.LocalPlayerZone != null ? MarketZoneRegistry.LocalPlayerZone.LocationId : null;

        protected virtual void AwakeWindow()
        {
        }

        protected virtual void DestroyWindow()
        {
        }

        protected void DisableLifecycle()
        {
            LifecycleDisabled = true;
        }

        private void Awake()
        {
            _doc = GetComponent<UIDocument>();
            AwakeWindow();
        }

        private void OnEnable()
        {
            if (LifecycleDisabled) return;
            if (_doc == null) _doc = GetComponent<UIDocument>();
            if (_doc == null)
            {
                Debug.LogError("[MarketWindowHost] нет UIDocument на GameObject");
                return;
            }

            EnsureBuilt();
            SubscribeControllers();
        }

        private void Start()
        {
            if (LifecycleDisabled) return;
            if (!_built || !IsLayoutValid())
            {
                Debug.LogWarning("[MarketWindowHost] Start(): layout invalid, rebuilding");
                EnsureBuilt();
                SubscribeControllers();
            }
        }

        private void OnDisable()
        {
            // T-MCN02 P13 (m1): отключённый хост не должен оставаться в стеке UIManager
            // (иначе IsVisible()=true блокирует CN/диалог при невидимом окне).
            if (_panelRegistered) Hide();
            UnsubscribeControllers();
        }

        private void OnDestroy()
        {
            // T-MCN01 P1: не оставлять висящую панель в стеке UIManager.
            if (_panelRegistered)
            {
                _panelRegistered = false;
                var ui = ProjectC.UI.UIManager.Instance;
                if (ui != null && ui.IsPanelOpen(PanelName)) ui.ClosePanel(PanelName);
            }
            UnsubscribeControllers();
            DestroyWindow();
        }

        private void Update()
        {
            if (LifecycleDisabled) return;

            // T-MCN01 P1: Esc основного пути — стек UIManager (CloseTopPanel → OnPanelCloseRequested).
            // Собственный поллинг — только фолбэк, если панель не зарегистрирована;
            // иначе Esc срабатывал дважды: закрывал и CN, и маркет.
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (!_panelRegistered && keyboard != null && keyboard.escapeKey.wasPressedThisFrame && IsVisible())
            {
                Hide();
            }
        }

        private bool IsLayoutValid()
        {
            return _built && _root != null && _mainContainer != null;
        }

        private void EnsureBuilt()
        {
            if (_doc == null || _doc.rootVisualElement == null) return;
            if (IsLayoutValid()) return;

            UnsubscribeControllers();
            _built = false;

            if (marketWindowUxml == null)
                marketWindowUxml = Resources.Load<VisualTreeAsset>("UI/MarketWindow");
            if (marketWindowUss == null)
                marketWindowUss = Resources.Load<StyleSheet>("UI/MarketWindow");
            if (marketWindowUxml == null)
            {
                Debug.LogError("[MarketWindowHost] UXML не найден в Resources/UI/");
                return;
            }

            _doc.rootVisualElement.Clear();
            if (marketWindowUss != null)
                _doc.rootVisualElement.styleSheets.Add(marketWindowUss);

            _root = marketWindowUxml.CloneTree();
            _root.style.position = Position.Absolute;
            _root.style.left = 0;
            _root.style.top = 0;
            _root.style.right = 0;
            _root.style.bottom = 0;
            _root.pickingMode = PickingMode.Ignore;
            _doc.rootVisualElement.Add(_root);

            _mainContainer = _root.Q<VisualElement>("main-container");
            _locationLabel = _root.Q<Label>("location-label");
            _creditsLabel = _root.Q<Label>("credits-label");
            _warehouseInfoLabel = _root.Q<Label>("warehouse-info-label");
            _timeInfoLabel = _root.Q<Label>("time-info-label");
            _messageLabel = _root.Q<Label>("message-label");

            ConfigureSharedUi();

            _marketTab = new MarketTabController(this);
            _marketTab.BuildUI(_root, _locationLabel, _creditsLabel, _warehouseInfoLabel, _timeInfoLabel, _messageLabel);

            _contractsTab = new ContractsMarketTabController(this);
            _contractsTab.BuildUI(_root, _creditsLabel, _messageLabel);

            _exchangeTab = new ExchangeTabController(this, _messageLabel);
            _exchangeTab.BuildUI(_root);

            _built = true;
            if (!_visibilityInitialized)
            {
                _visibilityInitialized = true;
                _visible = visibleOnStart;
            }

            SwitchTab(_activeTab);
            SetVisible(_visible);
            _doc.rootVisualElement.MarkDirtyRepaint();
            Debug.Log($"[MarketWindowHost] Built: root.children={_doc.rootVisualElement.childCount}, styleSheets={_doc.rootVisualElement.styleSheets.count}");
        }

        private void ConfigureSharedUi()
        {
            if (_messageLabel != null)
                _messageLabel.text = Loc.Get("ui.market.label.welcome");

            var marketTabButton = _root.Q<Button>("tab-market");
            var warehouseTabButton = _root.Q<Button>("tab-warehouse");
            var contractsTabButton = _root.Q<Button>("tab-contracts");
            var exchangeTabButton = _root.Q<Button>("tab-exchanger");
            var closeButton = _root.Q<Button>("close-btn");

            if (marketTabButton != null)
            {
                marketTabButton.text = Loc.Get("ui.market.tab.market");
                marketTabButton.clicked += () => SwitchTab("market");
            }
            if (warehouseTabButton != null)
            {
                warehouseTabButton.text = Loc.Get("ui.market.tab.warehouse");
                warehouseTabButton.clicked += () => SwitchTab("warehouse");
            }
            if (contractsTabButton != null)
            {
                contractsTabButton.text = Loc.Get("ui.market.tab.contracts");
                contractsTabButton.clicked += () => SwitchTab("contracts");
            }
            if (exchangeTabButton != null)
            {
                exchangeTabButton.text = Loc.Get("ui.market.tab.exchanger");
                exchangeTabButton.clicked += () => SwitchTab("exchange");
            }
            if (closeButton != null)
            {
                closeButton.text = Loc.Get("ui.market.btn.close");
                closeButton.clicked += Hide;
            }

            // T-MCN01 P2: обратный диплинк в CN (текст — литерал, как у CraftingWindow).
            var navCnButton = _root.Q<Button>("open-cn-btn");
            if (navCnButton != null)
            {
                navCnButton.text = Loc.Get("ui.market.btn.navigator", "В навигаторе");
                navCnButton.clicked += OpenNavigatorMarket;
            }

            var sectionTitle = _root.Q<VisualElement>("item-section")?.Q<Label>(className: "section-title");
            if (sectionTitle != null) sectionTitle.text = Loc.Get("ui.market.section.items");
            sectionTitle = _root.Q<VisualElement>("warehouse-section")?.Q<Label>(className: "section-title");
            if (sectionTitle != null) sectionTitle.text = Loc.Get("ui.market.section.warehouse");
            sectionTitle = _root.Q<VisualElement>("cargo-section")?.Q<Label>(className: "section-title");
            if (sectionTitle != null) sectionTitle.text = Loc.Get("ui.market.section.cargo");
            sectionTitle = _root.Q<VisualElement>("contracts-section")?.Q<Label>(className: "section-title");
            if (sectionTitle != null) sectionTitle.text = Loc.Get("ui.market.section.contracts");
            sectionTitle = _root.Q<VisualElement>("exchange-section")?.Q<Label>(className: "section-title");
            if (sectionTitle != null) sectionTitle.text = Loc.Get("ui.market.section.exchange");

            var qtyLabels = _root.Query<Label>(className: "qty-label").ToList();
            foreach (var label in qtyLabels) label.text = Loc.Get("ui.market.label.qty");

            var shipLabel = _root.Q<VisualElement>("ship-selector-container")?.Q<Label>(className: "ship-selector-label");
            if (shipLabel != null) shipLabel.text = Loc.Get("ui.market.label.ship");

            var exchangeTitles = _root.Q<VisualElement>("exchange-section")?.Query<Label>(className: "exchange-panel-title").ToList();
            if (exchangeTitles != null && exchangeTitles.Count >= 2)
            {
                exchangeTitles[0].text = Loc.Get("ui.market.exchange.inventory");
                exchangeTitles[1].text = Loc.Get("ui.market.exchange.warehouse");
            }
        }

        private void SubscribeControllers()
        {
            if (!_built) return;
            _marketTab?.Subscribe();
            _contractsTab?.Subscribe();
            _exchangeTab?.Subscribe();
        }

        private void UnsubscribeControllers()
        {
            _marketTab?.Unsubscribe();
            _contractsTab?.Unsubscribe();
            _exchangeTab?.Unsubscribe();
        }

        public void SwitchTab(string tab)
        {
            if (string.IsNullOrEmpty(tab)) tab = "market";
            _activeTab = tab;

            _marketTab?.SetTabVisible(tab);
            _contractsTab?.SetTabVisible(tab == "contracts");
            _exchangeTab?.SetTabVisible(tab == "exchange");
        }

        internal void SetMessage(string message, bool isError = false)
        {
            if (_messageLabel == null) return;
            _messageLabel.text = message;
            _messageLabel.style.color = isError
                ? new StyleColor(new Color(0.95f, 0.4f, 0.4f))
                : new StyleColor(new Color(0.9f, 0.9f, 0.9f));
        }

        internal void RequestMarketRefresh()
        {
            var state = MarketState ?? MarketClientState.Instance;
            // T-MCN02 P13 (M4): свежая зона приоритетнее протухшего снимка старой зоны
            // (CurrentSnapshot при выходе из зоны не чистится).
            var freshZone = MarketZoneRegistry.LocalPlayerZone;
            string locationId = freshZone != null ? freshZone.LocationId : CurrentLocationId;
            if (state != null && !string.IsNullOrEmpty(locationId))
                state.RequestSubscribeMarket(locationId);
        }

        internal void RequestInventoryRefresh()
        {
            var inventoryState = ProjectC.Items.Client.InventoryClientState.Instance;
            if (inventoryState != null) inventoryState.RequestRefresh();
        }

        private void SetVisible(bool value)
        {
            if (_mainContainer == null) _mainContainer = _root?.Q<VisualElement>("main-container");
            if (_mainContainer != null)
            {
                _mainContainer.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
                if (value) ApplyInlineFallbackStyles(_mainContainer);
            }

            _visible = value;
            if (value)
            {
                UnityEngine.Cursor.lockState = CursorLockMode.None;
                UnityEngine.Cursor.visible = true;
            }
            else
            {
                // T-MCN01 P1: не лочить курсор, если поверх открыто ещё одно окно (CN/диалог/рация) —
                // как в DialogWindow.Close (T-DCN01 P1). CN и маркет взаимоисключены, но CN мог
                // открыться диплинком из маркета уже после Hide.
                var networkManager = Unity.Netcode.NetworkManager.Singleton;
                var uiNow = ProjectC.UI.UIManager.Instance;
                bool cnOpen = uiNow != null && uiNow.IsPanelOpen(CnPanelName);
                var dialogNow = ProjectC.Quests.UI.DialogWindow.Instance;
                bool dialogOpen = dialogNow != null && dialogNow.IsOpen;
                bool commOpen = ProjectC.Docking.UI.CommPanelWindow.Instance != null
                    && ProjectC.Docking.UI.CommPanelWindow.Instance.IsOpen;
                if (networkManager != null && networkManager.IsListening && !cnOpen && !dialogOpen && !commOpen)
                {
                    UnityEngine.Cursor.lockState = CursorLockMode.Locked;
                    UnityEngine.Cursor.visible = false;
                }
            }
        }

        private static void ApplyInlineFallbackStyles(VisualElement main)
        {
            main.style.position = Position.Absolute;
            main.style.top = new Length(5, LengthUnit.Percent);
            main.style.left = new Length(50, LengthUnit.Percent);
            main.style.translate = new StyleTranslate(new Translate(new Length(-50, LengthUnit.Percent), 0));
            main.style.width = 640;
            main.style.maxWidth = new Length(90, LengthUnit.Percent);
            main.style.maxHeight = new Length(90, LengthUnit.Percent);
            // T-MCN01 P6: fallback-значения = токены --mcn-* (veil #0c1420 / line #465970).
            main.style.backgroundColor = new Color(0.047f, 0.078f, 0.125f, 0.95f);
            main.style.borderTopWidth = 2;
            main.style.borderRightWidth = 2;
            main.style.borderBottomWidth = 2;
            main.style.borderLeftWidth = 2;
            main.style.borderTopColor = new Color(0.273f, 0.349f, 0.439f, 0.8f);
            main.style.borderRightColor = new Color(0.273f, 0.349f, 0.439f, 0.8f);
            main.style.borderBottomColor = new Color(0.273f, 0.349f, 0.439f, 0.8f);
            main.style.borderLeftColor = new Color(0.273f, 0.349f, 0.439f, 0.8f);
            main.style.borderTopLeftRadius = 8;
            main.style.borderTopRightRadius = 8;
            main.style.borderBottomLeftRadius = 8;
            main.style.borderBottomRightRadius = 8;
            main.style.paddingTop = 12;
            main.style.paddingRight = 12;
            main.style.paddingBottom = 12;
            main.style.paddingLeft = 12;
            main.style.color = new Color(0.929f, 0.953f, 0.984f); // --mcn-ink #edf3fb
            main.style.fontSize = 14;
            main.style.flexDirection = FlexDirection.Column;
            main.style.alignItems = Align.Stretch;
        }

        public void Toggle()
        {
            // T-MCN01 P1: через Show/Hide, чтобы регистрация в стеке UIManager всегда была в синхроне.
            if (IsVisible()) Hide();
            else Show();
        }

        public void Show()
        {
            // T-MCN02 P13 (m2): повторный E по видимому окну не дёргает подписки заново;
            // OpenAt после Show всё равно зовёт SwitchTab/Focus.
            if (IsVisible()) return;
            _marketTab?.ClearPendingFocus(); // T-MCN02 P13 (m3): pending прошлого открытия не течёт в новое
            _contractsTab?.ClearPendingFocus();
            if (!_built || !IsLayoutValid())
            {
                EnsureBuilt();
                SubscribeControllers();
            }

            // T-MCN01 P1: CN поверх маркета (PanelSettings 200 > 0) — сначала закрываем CN из стека,
            // как DialogWindow.Show (T-DCN01 P1).
            var uiEarly = ProjectC.UI.UIManager.Instance;
            if (uiEarly != null && uiEarly.IsPanelOpen(CnPanelName)) uiEarly.ClosePanel(CnPanelName);

            if (_root != null) _root.pickingMode = PickingMode.Position;
            SetVisible(true);
            RegisterPanel();

            if (MarketState == null || !MarketState.CurrentSnapshot.HasValue)
                SetMessage(Loc.Get("ui.market.loading"));

            _doc?.rootVisualElement?.MarkDirtyRepaint();
            if (_doc?.rootVisualElement != null)
                _doc.rootVisualElement.schedule.Execute(() => _doc.rootVisualElement.MarkDirtyRepaint()).StartingIn(50);

            RequestInventoryRefresh();
            RequestMarketRefresh();
            _exchangeTab?.RefreshData();
        }

        // T-MCN01 P1: зарегистрироваться в стеке UIManager один раз на показ.
        // Если UIManager недоступен — НЕ регистрируемся: сработает фолбэк-Esc в Update().
        private void RegisterPanel()
        {
            if (_panelRegistered) return;
            var ui = ProjectC.UI.UIManager.Instance ?? ProjectC.UI.UIManager.EnsureExists();
            if (ui == null) return;
            ui.OpenPanel(PanelName, PanelPriority, OnPanelCloseRequested, gameObject);
            _panelRegistered = ui.IsPanelOpen(PanelName);
        }

        // T-MCN01 P1: стек закрыл нас по Esc/CloseAllPanels. ClosePanel уже снял панель до колбэка,
        // поэтому просто прячем окно (повторный Hide идемпотентен).
        private void OnPanelCloseRequested()
        {
            _panelRegistered = false;
            Hide();
        }

        // T-MCN01 P2: публичный диплинк из CN (образец CraftingWindow.OpenAt, T-CN01).
        // Пустые focus* = просто открыть вкладку; фокус применится на следующем снимке (pending).
        public void OpenAt(string tab, string focusItemId, string focusContractId)
        {
            Show();
            if (!string.IsNullOrEmpty(focusContractId)) tab = "contracts";
            SwitchTab(string.IsNullOrEmpty(tab) ? _activeTab : tab);
            if (!string.IsNullOrEmpty(focusContractId)) _contractsTab?.FocusContract(focusContractId);
            else if (!string.IsNullOrEmpty(focusItemId)) _marketTab?.FocusItem(focusItemId);
        }

        // T-MCN01 P2: обратный диплинк в CN (образец CraftingWindow.OpenNavigatorCraft).
        // Серверной сессии у маркета нет — сначала честно прячем окно, потом показываем CN.
        private void OpenNavigatorMarket()
        {
            string focusItemName = _marketTab?.SelectedItemName;
            string focusContractId = _activeTab == "contracts" ? _contractsTab?.SelectedContractId : null;
            // T-MCN02 P13 (m6): хост ищем ДО Hide — иначе сообщение об отказе пишется в скрытое окно.
            var host = FindAnyObjectByType<ProjectCCloudyNavigator.CloudyNavigatorHost>();
            if (host == null)
            {
                SetMessage(Loc.Get("ui.market.navigator_unavailable", "Навигатор сейчас недоступен"), true);
                return;
            }
            Hide();
            host.Show();
            if (host.Window == null) return;
            if (!string.IsNullOrEmpty(focusContractId)) host.Window.OpenQuestsSection("c:" + focusContractId, true);
            else host.Window.OpenMarketSection(focusItemName);
        }

        public void Hide()
        {
            if (_root != null) _root.pickingMode = PickingMode.Ignore;
            SetVisible(false);

            // T-MCN01 P1: снять панель стека. ClosePanel вызовет OnPanelCloseRequested → Hide()
            // повторно, но _panelRegistered к этому моменту уже false — рекурсии нет.
            if (_panelRegistered)
            {
                _panelRegistered = false;
                var ui = ProjectC.UI.UIManager.Instance;
                if (ui != null && ui.IsPanelOpen(PanelName)) ui.ClosePanel(PanelName);
            }
        }

        public bool IsVisible()
        {
            return _visible && _mainContainer != null && _mainContainer.style.display == DisplayStyle.Flex;
        }
    }
}
