// CraftingWindow.cs (T-C06) - player-facing UIDocument window.
// Pattern: DialogWindow (T-Q11c). Subscribes to CraftingClientState events.
//   - OnSnapshotUpdated -> rebuild UI (recipe list, buffer, progress, buttons)
//   - OnCraftingDenied -> show message in MessageLabel
// MVP: no drag-and-drop. +1/+All buttons рядом с каждым ингредиентом.

using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;
using ProjectC.Localization;
using ProjectC.Items;
using ProjectC.Items.Client;
using ProjectC.Items.Dto;
using ProjectC.Equipment;
using ProjectC.Stats;
using ProjectC.UI;

namespace ProjectC.Crafting.UI
{
    [RequireComponent(typeof(UIDocument))]
    public class CraftingWindow : MonoBehaviour
    {
        public static CraftingWindow Instance { get; private set; }

        [Header("UI Assets")]
        [SerializeField] private VisualTreeAsset craftingWindowUxml;
        [SerializeField] private StyleSheet craftingWindowUss;
        [SerializeField] private PanelSettings craftingPanelSettings;

        // runtime refs
        private UIDocument _doc;
        private VisualElement _root;
        private VisualElement _panel;
        private Label _stationNameLabel;
        private Label _stationSubtitleLabel;
        private Label _stationDescriptionLabel;
        private Label _stationKnowledgeBadge;
        private Label _stationIntBadge;
        private Label _intForecastLabel;
        private Button _toggleLockedBtn;
        private VisualElement _categoryChipsContainer;
        private ScrollView _recipeScroll;
        private VisualElement _recipeIcon;
        private Label _recipeTitleLabel;
        private Label _recipeMetaLabel;
        private Label _recipeDescLabel;
        private Label _recipeStatsPreviewLabel;
        private Label _recipeUnlockHintLabel;
        private Button _unlockNavBtn; // T-CN01 K4: переход в навигатор при «нет знания»
        private string _unlockNavFocusName;
        private Button _fillAllBtn;
        private Button _clearBufferBtn;
        private VisualElement _ingredientsContainer;
        private VisualElement _bufferGrid;
        private VisualElement _craftedResultBanner;
        private Label _craftedResultLabel;
        private ProgressBar _progressBar;
        private Label _messageLabel;
        private Button _startBtn;
        private Button _cancelBtn;
        private Button _collectBtn;
        private Button _closeBtn;
        private ListView _recipeList;

        // T-GT01 UI фаза1: браузер рецептов (поиск/фильтры/группировка по выходу, виртуализация)
        private TextField _searchField;
        private VisualElement _searchModeChipsContainer;
        private Label _recipeEmptyLabel;
        private int _searchMode; // 0 = Сделать (выход), 1 = Используется для (вход), 2 = Везде
        private readonly List<BrowserRow> _browserRows = new List<BrowserRow>();
        private bool _suppressBrowserSelection;

        // T-GT01 UI фаза1: hover-слой (CraftingTip) + шина подсветки связей
        private CraftingTip _tip;
        private ItemData _hoverSubjectItem;
        private readonly List<(VisualElement row, RecipeIngredient ing)> _ingredientHoverRows = new List<(VisualElement, RecipeIngredient)>();
        private readonly List<(VisualElement chip, ItemData item)> _bufferHoverChips = new List<(VisualElement, ItemData)>();
        private string _lastSnapshotSignature; // T-GT01: guard от ребилдов UI по неизменным снапшотам

        // T-GT01 UI фаза2: one-screen зоны (Имею / выходы / вариант / шаги / полоса цепочки)
        private VisualElement _haveContainer;
        private VisualElement _outputsContainer;
        private VisualElement _variantBarContainer;
        private VisualElement _stationStepsContainer;
        private VisualElement _chainStepsRow;
        private Label _chainRawLabel;
        private readonly List<(VisualElement row, RecipeIngredient ing)> _haveHoverRows = new List<(VisualElement, RecipeIngredient)>();
        private Dictionary<string, StationType> _recipeStationTypes;

        // T-GT01 UI фаза0: идентичность станции (акцент/глиф/machine-rail)
        private Label _stationGlyphLabel;
        private VisualElement _machineRail;
        private readonly List<VisualElement> _machineRailSegments = new List<VisualElement>();
        private IVisualElementScheduledItem _machineRailSchedule;
        private StationType _machineRailType;
        private float _machineRailSpeedMul = 1f;

        private sealed class BrowserRow
        {
            public bool IsGroup;
            public ItemData Output;
            public RecipeData Recipe;
            public string RecipeId;
            public int VariantsCount;
            public int KnownInGroup;
            public bool IsKnown;
            public bool IntOk;
            public bool HasMaterials;
            public string BestRecipeId; // T-GT01 UI фаза3: лучший вариант группы (знание>INT>время)
            public string Title; // T-GT01 UI фикс: человеческое имя группы (DisplayName первого рецепта)
        }

        // T-GT01 UI фаза2: карточка предмета (оверлей)
        private VisualElement _itemCard;
        private VisualElement _itemCardBody;
        private Label _itemCardTitle;
        private Button _itemCardBackBtn;
        private readonly List<ItemData> _itemCardHistory = new List<ItemData>();
        private Dictionary<string, string> _recipeStationNames;
        private ItemData _itemCardCurrentItem;
        private Button _itemCardChainBtn;

        // T-GT01 UI фаза3: цепочка цели (дерево + план, клиентский расчёт)
        private VisualElement _chainPanel;
        private VisualElement _chainBody;
        private VisualElement _chainSummaryBox;
        private Label _chainTitleLabel;
        private TextField _chainQtyField;
        private Toggle _chainNettingToggle;
        private ItemData _chainGoalItem;
        private ChainNode _chainRoot;
        private readonly List<ChainNode> _chainVisibleRows = new List<ChainNode>();
        private readonly Dictionary<ItemData, string> _chainRecipeChoices = new Dictionary<ItemData, string>();
        private readonly Dictionary<string, ItemData> _chainVariantChoices = new Dictionary<string, ItemData>();
        private Dictionary<ItemData, List<RecipeData>> _recipesByOutput;

        private sealed class ChainNode
        {
            public ItemData Item;
            public RecipeData Recipe;
            public RecipeIngredient Slot;
            public string SlotKey;
            public int NeedQty;
            public int ReceivedFromStock;
            public int NetNeed;
            public int Batches;
            public int Depth;
            public bool IsRaw;
            public bool IsCycle;
            public bool Truncated;
            public bool Expanded = true;
            public readonly List<ChainNode> Children = new List<ChainNode>();
        }

        // T-CRAFT-UI02: адаптивный размер панели, появление с анимацией, камера сборки со скроллом
        private ScrollView _ingredientsScroll;
        private Label _ingredientsTitle;
        private Label _bufferTitle;
        private Button _detailsBtn;
        private bool _detailsOpen;
        private IVisualElementScheduledItem _panelFade;
        private int _lastBufferChipCount = -1;

        // state
        private ulong _currentStationNetId;
        private CraftingStationConfig _currentConfig;
        private string _selectedRecipeKey = null;
        private int _selectedCategoryFilter = -1; // -1 = все, 1 = оружие, 2 = броня, 3 = гаджеты/модули, 4 = материалы/прочее
        private bool _showLockedRecipes = false;
        
        private bool _isLocaleSubscribed;
        private bool _built;
        private bool _subscribed;
        private bool _knowledgeSubscribed;
        private bool _statsSubscribed;
        private bool _inventorySubscribed;

        public bool IsOpen { get; private set; }

        private void Awake()
        {
            if (Instance == null) Instance = this;
            else if (Instance != this) { Destroy(gameObject); return; }

            _doc = GetComponent<UIDocument>();
            if (_doc == null) _doc = gameObject.AddComponent<UIDocument>();

            // Resources fallback
            if (craftingWindowUxml == null) craftingWindowUxml = Resources.Load<VisualTreeAsset>("UI/CraftingWindow");
            if (craftingWindowUss == null) craftingWindowUss = Resources.Load<StyleSheet>("UI/CraftingWindow");
            if (craftingPanelSettings == null) craftingPanelSettings = Resources.Load<PanelSettings>("UI/CraftingPanelSettings");
        }

private void OnEnable()
        {
            EnsureBuilt();
            TrySubscribe();
            SubscribeLocale();
        }

        private void Start() { EnsureBuilt(); }

private void OnDisable()
        {
            UnsubscribeLocale();
        }

        private void OnDestroy()
        {
            TryUnsubscribe();
            TryUnsubscribeKnowledge();
            TryUnsubscribeStatsAndInventory();
            if (Instance == this) Instance = null;
        }

private void SubscribeLocale()
        {
            if (_isLocaleSubscribed) return;
            Loc.OnLocaleChanged += HandleLocaleChanged;
            _isLocaleSubscribed = true;
            if (_built) LocalizeStaticTexts();
        }

        private void UnsubscribeLocale()
        {
            if (!_isLocaleSubscribed) return;
            Loc.OnLocaleChanged -= HandleLocaleChanged;
            _isLocaleSubscribed = false;
        }

        private void HandleLocaleChanged()
        {
            if (!_built || _root == null) return;
            LocalizeStaticTexts();
            RefreshHeaderBadgesAndForecast();

            if (_currentConfig != null)
                BuildRecipeList();

            if (!string.IsNullOrEmpty(_selectedRecipeKey))
            {
                var recipe = ResolveRecipe(_selectedRecipeKey);
                if (recipe != null) BuildIngredientsPanel(recipe);
            }

            _root.MarkDirtyRepaint();
        }

        private void LocalizeStaticTexts()
        {
            if (_startBtn != null) _startBtn.text = "Начать сборку";
            if (_cancelBtn != null) _cancelBtn.text = "✕ Отменить";
            if (_collectBtn != null) _collectBtn.text = "Забрать изделие";
            if (_toggleLockedBtn != null)
                _toggleLockedBtn.text = _showLockedRecipes ? "Скрытые: ВКЛ" : "Скрытые: ВЫКЛ";
        }

        private void TrySubscribeStatsAndInventory()
        {
            if (!_statsSubscribed && StatsClientState.Instance != null)
            {
                StatsClientState.Instance.OnStatsUpdated += HandleStatsUpdated;
                _statsSubscribed = true;
            }
            if (!_inventorySubscribed && InventoryClientState.Instance != null)
            {
                InventoryClientState.Instance.OnSnapshotUpdated += HandleInventoryUpdated;
                _inventorySubscribed = true;
            }
        }

        private void TryUnsubscribeStatsAndInventory()
        {
            if (_statsSubscribed && StatsClientState.Instance != null)
            {
                StatsClientState.Instance.OnStatsUpdated -= HandleStatsUpdated;
                _statsSubscribed = false;
            }
            if (_inventorySubscribed && InventoryClientState.Instance != null)
            {
                InventoryClientState.Instance.OnSnapshotUpdated -= HandleInventoryUpdated;
                _inventorySubscribed = false;
            }
        }

        private void HandleStatsUpdated(ProjectC.Stats.Dto.StatsSnapshotDto snap)
        {
            if (!IsOpen) return;
            RefreshHeaderBadgesAndForecast();
            if (!string.IsNullOrEmpty(_selectedRecipeKey))
            {
                var recipe = ResolveRecipe(_selectedRecipeKey);
                if (recipe != null) BuildIngredientsPanel(recipe);
            }
        }

        private void HandleInventoryUpdated(InventorySnapshotDto snap)
        {
            if (!IsOpen) return;
            BuildRecipeList();
            if (!string.IsNullOrEmpty(_selectedRecipeKey))
            {
                var recipe = ResolveRecipe(_selectedRecipeKey);
                if (recipe != null) BuildIngredientsPanel(recipe);
            }
            var stSnap = CraftingClientState.Instance != null
                ? CraftingClientState.Instance.GetSnapshot(_currentStationNetId)
                : default;
            UpdateButtonsVisibility((CraftingJobState)stSnap.jobState);
        }


        private void TryUnsubscribeKnowledge()
        {
            if (!_knowledgeSubscribed) return;
            var state = RecipeKnowledgeClientState.Instance;
            if (state != null) state.OnRecipeKnowledgeUpdated -= OnRecipeKnowledgeChanged;
            _knowledgeSubscribed = false;
        }

        private void TrySubscribe()
        {
            if (_subscribed) return;
            var state = CraftingClientState.Instance;
            if (state == null) return;
            state.OnSnapshotUpdated += HandleSnapshotUpdated;
            state.OnCraftingProgress += HandleProgress;
            state.OnCraftingCompleted += HandleCompleted;
            state.OnCraftingDenied += HandleDenied;
            state.OnCraftingCollectedSummary += HandleCollectedSummary;
            state.OnCraftingCancelled += HandleCancelled;
            state.OnCraftingInterrupted += HandleInterrupted;
            _subscribed = true;
        }

        private void TryUnsubscribe()
        {
            if (!_subscribed) return;
            var state = CraftingClientState.Instance;
            if (state == null) { _subscribed = false; return; }
            state.OnSnapshotUpdated -= HandleSnapshotUpdated;
            state.OnCraftingProgress -= HandleProgress;
            state.OnCraftingCompleted -= HandleCompleted;
            state.OnCraftingDenied -= HandleDenied;
            state.OnCraftingCollectedSummary -= HandleCollectedSummary;
            state.OnCraftingCancelled -= HandleCancelled;
            state.OnCraftingInterrupted -= HandleInterrupted;
            _subscribed = false;
        }

        private void Update()
        {
            if (!_built) EnsureBuilt();
            _tip?.Tick(UnityEngine.Time.deltaTime);
            if (!_subscribed) TrySubscribe();
            if (!_knowledgeSubscribed) TrySubscribeKnowledge();
            if (!_statsSubscribed || !_inventorySubscribed) TrySubscribeStatsAndInventory();
            // T-C06: ESC закрывает окно
            if (IsOpen && UnityEngine.InputSystem.Keyboard.current != null
                && UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                Close();
            }
            // T-GT01 UI фаза4: R/U по hover-предмету (JEI-паттерн), не в текстовом поле
            if (IsOpen && _hoverSubjectItem != null && UnityEngine.InputSystem.Keyboard.current != null)
            {
                var kb = UnityEngine.InputSystem.Keyboard.current;
                bool typing = _searchField != null && _searchField.panel != null && _searchField.panel.focusController != null
                    && _searchField.panel.focusController.focusedElement == _searchField;
                if (!typing)
                {
                    if (kb.rKey.wasPressedThisFrame) OpenItemCard(_hoverSubjectItem);
                    else if (kb.uKey.wasPressedThisFrame) OpenChain(_hoverSubjectItem);
                }
            }
        }

        private void TrySubscribeKnowledge()
        {
            var state = RecipeKnowledgeClientState.Instance;
            if (state == null) return;
            state.OnRecipeKnowledgeUpdated += OnRecipeKnowledgeChanged;
            _knowledgeSubscribed = true;
        }

        private void OnRecipeKnowledgeChanged(HashSet<string> knownIds)
        {
            // Если окно открыто и станция активна — перестроить список рецептов
            if (!IsOpen || _currentStationNetId == 0) return;
            RefreshHeaderBadgesAndForecast();
            BuildRecipeList();
            if (!string.IsNullOrEmpty(_selectedRecipeKey))
            {
                var recipe = ResolveRecipe(_selectedRecipeKey);
                if (recipe != null) BuildIngredientsPanel(recipe);
            }
        }

        private void EnsureBuilt()
        {
            if (_built) return; // без guard второй вызов (OnEnable+Start) пересоздавал дерево и уносил оверлеи в detached
            if (_doc == null) _doc = GetComponent<UIDocument>();
            if (_doc == null) return;
            if (_doc.rootVisualElement == null) return;
            if (craftingWindowUxml == null)
            {
                craftingWindowUxml = Resources.Load<VisualTreeAsset>("UI/CraftingWindow");
                if (craftingWindowUxml == null) return;
            }
            if (craftingWindowUss == null) craftingWindowUss = Resources.Load<StyleSheet>("UI/CraftingWindow");
            if (craftingPanelSettings == null) craftingPanelSettings = Resources.Load<PanelSettings>("UI/CraftingPanelSettings");

            // Auto-bind PanelSettings (как DialogWindow делает)
            if (craftingPanelSettings != null && _doc.panelSettings == null)
            {
                _doc.panelSettings = craftingPanelSettings;
            }

            _doc.rootVisualElement.Clear();
            _itemCard = null; // дерево пересоздано — старые оверлеи detached, создадим заново
            _chainPanel = null;
            if (craftingWindowUss != null) _doc.rootVisualElement.styleSheets.Add(craftingWindowUss);

            _root = craftingWindowUxml.CloneTree();
            _root.style.position = Position.Absolute;
            _root.style.left = 0; _root.style.top = 0; _root.style.right = 0; _root.style.bottom = 0;
            _root.pickingMode = PickingMode.Ignore; // пока скрыто — клики пробрасываются в game
            GameplayUiFont.Apply(_root);
            _doc.rootVisualElement.Add(_root);
            _tip = new CraftingTip();
            _tip.Mount(_root);

            _panel = _root.Q<VisualElement>("crafting-panel");
            // T-UI22 S2: внутренняя стеклянная кромка панели (overflow:hidden снаружи не даст тень).
            ProjectC.UI.LiquidGlass.ApplyInnerOnly(_panel);
            _stationNameLabel = _root.Q<Label>("station-name");
            _stationGlyphLabel = _root.Q<Label>("station-glyph");
            _machineRail = _root.Q<VisualElement>("machine-rail");
            _stationSubtitleLabel = _root.Q<Label>("station-subtitle");
            _stationDescriptionLabel = _root.Q<Label>("station-desc");
            _stationKnowledgeBadge = _root.Q<Label>("station-knowledge-badge");
            _stationIntBadge = _root.Q<Label>("station-int-badge");
            _intForecastLabel = _root.Q<Label>("int-forecast-label");
            _toggleLockedBtn = _root.Q<Button>("toggle-locked-btn");
            _categoryChipsContainer = _root.Q<VisualElement>("category-chips");
            _recipeScroll = _root.Q<ScrollView>("recipe-scroll");
            _recipeIcon = _root.Q<VisualElement>("recipe-icon");
            _recipeTitleLabel = _root.Q<Label>("recipe-title");
            _recipeMetaLabel = _root.Q<Label>("recipe-meta-line");
            _recipeDescLabel = _root.Q<Label>("recipe-description");
            _recipeStatsPreviewLabel = _root.Q<Label>("recipe-stats-preview");
            _recipeUnlockHintLabel = _root.Q<Label>("recipe-unlock-hint");
            // T-CN01 K4: кнопка перехода в навигатор (видна при «нет знания»)
            _unlockNavBtn = new Button(() => OpenNavigatorCraft(_unlockNavFocusName)) { text = "В навигаторе" };
            _unlockNavBtn.AddToClassList("crafting-mini-action-btn");
            _unlockNavBtn.style.display = DisplayStyle.None;
            _unlockNavBtn.style.marginTop = 4;
            _unlockNavBtn.style.alignSelf = Align.FlexStart;
            var hintParent = _recipeUnlockHintLabel != null ? _recipeUnlockHintLabel.parent : null;
            if (hintParent != null && _recipeUnlockHintLabel != null)
                hintParent.Insert(hintParent.IndexOf(_recipeUnlockHintLabel) + 1, _unlockNavBtn);
            _fillAllBtn = _root.Q<Button>("fill-all-btn");
            _clearBufferBtn = _root.Q<Button>("clear-buffer-btn");
            _ingredientsContainer = _root.Q<VisualElement>("ingredients-container");
            _bufferGrid = _root.Q<VisualElement>("buffer-grid");
            _craftedResultBanner = _root.Q<VisualElement>("crafted-result-banner");
            _craftedResultLabel = _root.Q<Label>("crafted-result-label");
            _progressBar = _root.Q<ProgressBar>("crafting-progress-bar");
            _messageLabel = _root.Q<Label>("message-label");
            _startBtn = _root.Q<Button>("start-btn");
            _cancelBtn = _root.Q<Button>("cancel-btn");
            _collectBtn = _root.Q<Button>("collect-btn");
            _closeBtn = _root.Q<Button>("close-btn");
            _recipeList = _root.Q<ListView>("recipe-list");
            _searchField = _root.Q<TextField>("recipe-search");
            _searchModeChipsContainer = _root.Q<VisualElement>("search-mode-chips");
            _recipeEmptyLabel = _root.Q<Label>("recipe-empty");
            _haveContainer = _root.Q<VisualElement>("have-container");
            _outputsContainer = _root.Q<VisualElement>("recipe-outputs");
            _variantBarContainer = _root.Q<VisualElement>("recipe-variant-bar");
            _stationStepsContainer = _root.Q<VisualElement>("station-steps");
            _chainStepsRow = _root.Q<VisualElement>("chain-steps-row");
            _chainRawLabel = _root.Q<Label>("chain-raw-label");
            var chainTreeBtn = _root.Q<Button>("chain-tree-btn");
            if (chainTreeBtn != null)
                chainTreeBtn.clicked += () =>
                {
                    var goal = _chainGoalItem;
                    if (goal == null)
                    {
                        var cur = ResolveRecipe(_selectedRecipeKey);
                        if (cur != null && cur.Outputs != null && cur.Outputs.Length > 0) goal = cur.Outputs[0].item;
                    }
                    if (goal != null) OpenChain(goal);
                };
            var forecastBar = _root.Q<VisualElement>("int-forecast-bar");
            if (forecastBar != null) forecastBar.style.display = DisplayStyle.None; // T-GT01 фаза2: forecast одной строкой в шапке
            if (_searchField != null)
            {
                _searchField.label = "";
                _searchField.textEdition.placeholder = "Поиск: сделать предмет / ингредиент…";
                _searchField.RegisterValueChangedCallback(_ => BuildRecipeList());
            }
            _ingredientsScroll = _root.Q<ScrollView>("ingredients-scroll");
            _ingredientsTitle = _root.Q<Label>("ingredients-title");
            _bufferTitle = _root.Q<Label>("buffer-title");
            _detailsBtn = _root.Q<Button>("recipe-details-btn");

            if (_closeBtn != null) _closeBtn.clicked += OnCloseClicked;
            if (_startBtn != null) _startBtn.clicked += OnStartClicked;
            if (_cancelBtn != null) _cancelBtn.clicked += OnCancelClicked;
            if (_collectBtn != null) _collectBtn.clicked += OnCollectClicked;
            if (_toggleLockedBtn != null) _toggleLockedBtn.clicked += OnToggleLockedClicked;
            if (_fillAllBtn != null) _fillAllBtn.clicked += OnFillAllIngredientsClicked;
            if (_clearBufferBtn != null) _clearBufferBtn.clicked += OnCancelClicked;
            if (_progressBar != null) _progressBar.style.display = DisplayStyle.None;

            if (_detailsBtn != null) _detailsBtn.clicked += OnDetailsClicked;

            // T-GT01 UI фаза2: карточка предмета + клик по иконке рецепта
            EnsureItemCard();
            if (_recipeIcon != null)
            {
                _recipeIcon.pickingMode = PickingMode.Position;
                _recipeIcon.RegisterCallback<ClickEvent>(_ =>
                {
                    var cur = ResolveRecipe(_selectedRecipeKey);
                    var outItem = (cur != null && cur.Outputs != null && cur.Outputs.Length > 0) ? cur.Outputs[0].item : null;
                    if (outItem != null) OpenItemCard(outItem);
                });
            }
            if (_tip != null)
            {
                _tip.Hover(_recipeIcon, BuildOutputTip, 0.35f);
                _tip.Hover(_stationIntBadge, BuildIntTip, 0.25f);
                _tip.Hover(_stationKnowledgeBadge, BuildKnowledgeTip, 0.25f);
                _tip.Hover(_stationNameLabel, BuildStationTip, 0.45f);
            }
            if (_recipeStatsPreviewLabel != null)
                _recipeStatsPreviewLabel.style.display = _detailsOpen ? DisplayStyle.Flex : DisplayStyle.None;

            BuildCategoryChips();
            SetupBrowserListView();
            BuildSearchModeChips();
            LocalizeStaticTexts();

            // T-CRAFT-UI02: панель подстраивается под размер экрана
            if (_doc != null && _doc.rootVisualElement != null)
                _doc.rootVisualElement.RegisterCallback<GeometryChangedEvent>(OnHostGeometryChanged);
            ApplyAdaptivePanelSize();

            // Initial hidden
            if (_root != null) _root.style.display = DisplayStyle.None;
            _built = true;
        }

        // ==========================================================
        // Public API (вызывается из NetworkPlayer/ClientState)
        // ==========================================================
        public void Show(ulong stationNetId, CraftingStationConfig config)
        {
            if (!_built) EnsureBuilt();
            if (_root == null) return;
            _currentStationNetId = stationNetId;
            _currentConfig = config;
            RefreshStationHeaderTexts();
            RefreshHeaderBadgesAndForecast();
            BuildRecipeList();
            if (_messageLabel != null) _messageLabel.text = "";
            if (_root != null)
            {
                _root.style.display = DisplayStyle.Flex;
                _root.pickingMode = PickingMode.Position;
            }
            ApplyAdaptivePanelSize();
            PlayPanelIn();
            // T-UI22 S2: фокус сразу в поиск чертежей (клавиатура готова без клика).
            _searchField?.Focus();
            // Cursor unlock
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
            IsOpen = true;
        }

        /// <summary>
        /// T-CN01: публичный диплинк из Cloud Navigator — открыть окно на конкретной станции и рецепте.
        /// Конфиг станции резолвим по спавну; подписка — как у обычного открытия через Interact.
        /// </summary>
        public void OpenAt(ulong stationNetId, string recipeId)
        {
            if (stationNetId == 0) return;
            if (!_built) EnsureBuilt();
            if (_root == null) return;

            CraftingStationConfig cfg = null;
            var nm = Unity.Netcode.NetworkManager.Singleton;
            if (nm != null && nm.SpawnManager != null && nm.SpawnManager.SpawnedObjects.TryGetValue(stationNetId, out var netObj) && netObj != null)
            {
                var st = netObj.GetComponent<CraftingStation>();
                if (st != null) cfg = st.Config;
            }
            if (cfg == null) return;

            if (IsOpen && _currentStationNetId == stationNetId)
            {
                // уже открыты на этой станции — только выбор рецепта ниже
            }
            else if (IsOpen)
            {
                SwitchStation(stationNetId, cfg);
            }
            else
            {
                Show(stationNetId, cfg);
            }

            CraftingClientState.Instance?.RequestSubscribe(stationNetId);
            if (!string.IsNullOrEmpty(recipeId)) SelectRecipe(recipeId);
        }

        // T-CN01: открыть Cloud Navigator сразу на секции «Крафт» с фокусом на предмете
        private void OpenNavigatorCraft(string focusItemName)
        {
            var host = FindObjectOfType<ProjectCCloudyNavigator.CloudyNavigatorHost>();
            if (host == null)
            {
                SetFooterMessage("Навигатор недоступен в этой сцене", true);
                return;
            }
            host.Show();
            host.Window?.OpenCraftSection(focusItemName);
        }

        // T-CN01: метка станции на карте неба по имени конфига (живая станция из загруженных сцен)
        private void MarkStationByName(string stationDisplayName)
        {
            CraftingStation found = null;
            var list = ProjectC.Core.InteractableManager.GetCraftingStations();
            if (list != null)
            {
                foreach (var s in list)
                {
                    if (s != null && s.Config != null && s.Config.DisplayName == stationDisplayName) { found = s; break; }
                }
            }
            if (found == null)
            {
                SetFooterMessage($"Станции «{stationDisplayName}» в этой зоне нет — она не загружена", true);
                return;
            }
            var mm = ProjectC.World.ChartMarkManager.Instance;
            if (mm == null)
            {
                SetFooterMessage("Карта недоступна", true);
                return;
            }
            mm.AddMark(found.transform.position, ProjectC.World.ChartMarkType.Destination, found.Config.DisplayName);
            // T-QKN01: фокус карты на станцию (как CnActions.MarkCraftingStation); без него карта открывалась на себе.
            var chartWin = ProjectC.UI.Chart.ChartWindow.Instance;
            if (chartWin != null)
            {
                chartWin.FocusWorld(found.transform.position);
                chartWin.SetOpen(true);
            }
        }

        public void Close()
        {
            ProjectC.Crafting.CraftingStationAudio.Instance?.NotifyClosed();
            if (_root != null)
            {
                _root.pickingMode = PickingMode.Ignore;
            }
            // T-CRAFT-UI02: плавное закрытие — панель гаснет и только потом скрывается
            PlayPanelOut();
            var nm = Unity.Netcode.NetworkManager.Singleton;
            if (nm != null && nm.IsListening)
            {
                UnityEngine.Cursor.lockState = CursorLockMode.Locked;
                UnityEngine.Cursor.visible = false;
            }
            // FIX T-C07: НЕ отписываемся — подписка живёт пока станция активна.
            // Тост прогресса продолжает получать snapshot'ы даже при закрытом окне.
            _currentStationNetId = 0;
            _currentConfig = null;
            _selectedRecipeKey = null;
            if (_itemCard != null) _itemCard.style.display = DisplayStyle.None;
            if (_chainPanel != null) _chainPanel.style.display = DisplayStyle.None;
            _itemCardHistory.Clear();
            _tip?.Hide();
            SetHoverSubject(null);
            _machineRailSchedule?.Pause();
            IsOpen = false;
        }

        /// <summary>T-C07: переключиться на другую станцию (окно уже открыто). Не отписывается от старой.</summary>
        public void SwitchStation(ulong newStationNetId, CraftingStationConfig newConfig)
        {
            if (!_built) EnsureBuilt();
            if (_root == null) return;

            _currentStationNetId = newStationNetId;
            _currentConfig = newConfig;
            _selectedRecipeKey = null;

            // Reset UI
            RefreshStationHeaderTexts();
            RefreshHeaderBadgesAndForecast();
            if (_recipeTitleLabel != null) _recipeTitleLabel.text = "Выберите изученный чертёж слева";
            if (_recipeMetaLabel != null) _recipeMetaLabel.text = "";
            if (_recipeDescLabel != null) _recipeDescLabel.text = "";
            if (_recipeStatsPreviewLabel != null) _recipeStatsPreviewLabel.text = "";
            if (_recipeUnlockHintLabel != null) _recipeUnlockHintLabel.text = "";
            if (_recipeIcon != null) _recipeIcon.style.backgroundImage = null;
            if (_craftedResultBanner != null) _craftedResultBanner.style.display = DisplayStyle.None;
            if (_progressBar != null)
            {
                _progressBar.value = 0f;
                _progressBar.style.display = DisplayStyle.None;
            }
            SetFooterMessage("Выберите чертёж, загрузите компоненты и запустите сборку", false);
            if (_ingredientsContainer != null) _ingredientsContainer.Clear();
            if (_bufferGrid != null) _bufferGrid.Clear();
            if (_recipeList != null) _recipeList.Clear();
            if (_ingredientsTitle != null) _ingredientsTitle.text = "ТРЕБУЕМЫЕ КОМПОНЕНТЫ";
            if (_bufferTitle != null) _bufferTitle.text = "🧺 КАМЕРА СБОРКИ";
            _lastBufferChipCount = -1;

            BuildRecipeList();

            // Show если скрыто
            if (_root != null)
            {
                _root.style.display = DisplayStyle.Flex;
                _root.pickingMode = PickingMode.Position;
            }
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
            IsOpen = true;
        }

        // ==========================================================
        // UI Builders
        // ==========================================================
        private void RefreshStationHeaderTexts()
        {
            if (_stationNameLabel != null)
                _stationNameLabel.text = _currentConfig != null && !string.IsNullOrEmpty(_currentConfig.DisplayName)
                    ? $"{_currentConfig.DisplayName}"
                    : "Ремесленная станция";
            if (_stationSubtitleLabel != null)
            {
                string stType = _currentConfig != null ? GetStationTypeTitle(_currentConfig.StationType) : "ВЕРСТАК";
                float mult = _currentConfig != null ? _currentConfig.CraftSpeedMultiplier : 1f;
                // T-CRAFT-UI01: тип станции и скорость — отдельной строкой,
                // длинное описание станции живёт в своей строке (station-desc) и не наезжает на прогноз.
                _stationSubtitleLabel.text = $"{stType} (СКОРОСТЬ ×{mult:0.##})";
            }
            if (_stationDescriptionLabel != null)
            {
                string desc = _currentConfig != null ? _currentConfig.Description : null;
                _stationDescriptionLabel.text = string.IsNullOrEmpty(desc) ? "" : desc;
                _stationDescriptionLabel.style.display = string.IsNullOrEmpty(desc)
                    ? DisplayStyle.None : DisplayStyle.Flex;
            }
            ApplyStationIdentity();
        }

        // T-GT01 UI фаза0: идентичность станции — класс акцента на панели + глиф-плашка + machine-rail
        private static string StationIdentityClass(StationType type) => type switch
        {
            StationType.Shipyard => "st-shipyard",
            StationType.Forge => "st-forge",
            StationType.Loom => "st-loom",
            StationType.Alchemy => "st-alchemy",
            StationType.CompanionBench => "st-companion",
            StationType.Crusher => "st-crusher",
            StationType.Smelter => "st-smelter",
            StationType.FormingPress => "st-press",
            StationType.Lathe => "st-lathe",
            StationType.Wiremill => "st-wiremill",
            StationType.Assembler => "st-assembler",
            StationType.ChemicalReactor => "st-reactor",
            _ => "st-crafting-table",
        };

        private static string StationGlyphCode(StationType type) => type switch
        {
            StationType.Shipyard => "SY",
            StationType.Forge => "WA",
            StationType.Loom => "AB",
            StationType.Alchemy => "TL",
            StationType.CompanionBench => "CB",
            StationType.Crusher => "CR",
            StationType.Smelter => "SM",
            StationType.FormingPress => "PR",
            StationType.Lathe => "LT",
            StationType.Wiremill => "WM",
            StationType.Assembler => "AS",
            StationType.ChemicalReactor => "RX",
            _ => "CT",
        };

        private static readonly string[] AllStationIdentityClasses =
        {
            "st-crafting-table", "st-shipyard", "st-forge", "st-loom", "st-alchemy", "st-companion",
            "st-crusher", "st-smelter", "st-press", "st-lathe", "st-wiremill", "st-assembler", "st-reactor",
        };

        private void ApplyStationIdentity()
        {
            if (_panel == null) return;
            foreach (var cls in AllStationIdentityClasses) _panel.RemoveFromClassList(cls);
            var type = _currentConfig != null ? _currentConfig.StationType : StationType.CraftingTable;
            _panel.AddToClassList(StationIdentityClass(type));
            if (_stationGlyphLabel != null) _stationGlyphLabel.text = StationGlyphCode(type);
            _machineRailType = type;
            RebuildMachineRail();
        }

        private void RebuildMachineRail()
        {
            if (_machineRail == null) return;
            _machineRailSchedule?.Pause();
            _machineRail.Clear();
            _machineRailSegments.Clear();
            for (int i = 0; i < 7; i++)
            {
                var seg = new VisualElement { pickingMode = PickingMode.Ignore };
                seg.AddToClassList("crafting-machine-seg");
                _machineRail.Add(seg);
                _machineRailSegments.Add(seg);
            }
            _machineRailSchedule = _machineRail.schedule.Execute(() => TickMachineRail()).Every(50);
        }

        private void TickMachineRail()
        {
            if (_machineRailSegments.Count == 0) return;
            float t = (float)Time.realtimeSinceStartupAsDouble * _machineRailSpeedMul;
            for (int i = 0; i < _machineRailSegments.Count; i++)
            {
                var seg = _machineRailSegments[i];
                float ph = t * 2f + i * 0.9f;
                float tx = 0f, ty = 0f, op = 1f;
                switch (_machineRailType)
                {
                    case StationType.Crusher:
                        ty = Mathf.Sin(ph * 3f) * 1.5f;
                        break;
                    case StationType.Smelter:
                    case StationType.Forge:
                        ty = -((t * 0.35f + i * 0.17f) % 1f) * 7f;
                        op = 0.45f + 0.55f * (0.5f + 0.5f * Mathf.Sin(ph));
                        break;
                    case StationType.FormingPress:
                        float squeeze = Mathf.Sin(ph * 1.4f) * 2.5f;
                        ty = i < 3 ? -squeeze : squeeze;
                        break;
                    case StationType.Lathe:
                        tx = Mathf.Sin(ph) * 2.5f;
                        ty = Mathf.Cos(ph) * 1.8f;
                        break;
                    case StationType.Wiremill:
                        tx = ((t * 9f + i * 7f) % 28f) - 14f;
                        break;
                    case StationType.Assembler:
                        op = ((int)(t * 3f) % 7) == i ? 1f : 0.3f;
                        break;
                    case StationType.ChemicalReactor:
                        ty = -((t * 0.3f + i * 0.21f) % 1f) * 7f;
                        op = 0.5f + 0.5f * Mathf.Sin(ph * 1.7f);
                        break;
                    default:
                        op = 0.55f + 0.45f * (0.5f + 0.5f * Mathf.Sin(ph));
                        break;
                }
                seg.style.translate = new StyleTranslate(new Translate(tx, ty, 0f));
                seg.style.opacity = op;
            }
        }

        private static string GetStationTypeTitle(StationType type)
        {
            return type switch
            {
                StationType.Forge => "ОРУЖЕЙНАЯ НАКОВАЛЬНЯ",
                StationType.Loom => "БРОННАЯ И ПОРТНЯЖНАЯ МАСТЕРСКАЯ",
                StationType.Alchemy => "ЛАБОРАТОРИЯ ИМПЛАНТОВ И АНТИГРАВА",
                StationType.Shipyard => "КОРАБЕЛЬНАЯ ВЕРФЬ",
                StationType.CompanionBench => "СТОЛ СБОРКИ КОМПАНЬОНОВ",
                // T-GT01: GT-станции
                StationType.Crusher => "ДРОБИЛЬНАЯ МЕЛЬНИЦА",
                StationType.Smelter => "ТИГЕЛЬНАЯ ПЛАВИЛЬНЯ",
                StationType.FormingPress => "ПРОКАТНО-ПРЕССОВЫЙ СТАН",
                StationType.Lathe => "ТОКАРНО-ЭКСТРУЗИОННЫЙ СТАНОК",
                StationType.Wiremill => "ПРОВОЛОЧНЫЙ СТАН",
                StationType.Assembler => "СБОРОЧНЫЙ АВТОМАТ",
                StationType.ChemicalReactor => "ХИМИЧЕСКИЙ РЕАКТОР",
                _ => "ИНЖЕНЕРНЫЙ ВЕРСТАК И ПЛАВИЛЬНЯ"
            };
        }

        private void GetLocalPlayerInt(out float effInt, out int intTier)
        {
            effInt = 10f;
            intTier = 0;
            var st = StatsClientState.Instance;
            if (st != null && st.CurrentStats.HasValue)
            {
                var s = st.CurrentStats.Value;
                effInt = s.effectiveIntelligence > 0f ? s.effectiveIntelligence : Mathf.Max(10f, 10f + s.intelligenceTier * 5f);
                intTier = s.intelligenceTier;
            }
        }

        private void RefreshHeaderBadgesAndForecast()
        {
            GetLocalPlayerInt(out float effInt, out int intTier);
            var forecast = CraftingQualityEngine.CalculateForecast(effInt, intTier);

            if (_stationIntBadge != null)
            {
                _stationIntBadge.text = $"INT {effInt:F1} (T{intTier})";
            }

            if (_intForecastLabel != null)
            {
                _intForecastLabel.text =
                    $"Мастерство от ИНТ — Шансы редкости: Обычн. {forecast.chanceCommonPercent:0}% • Необычн. {forecast.chanceUncommonPercent:0}% • " +
                    $"Редк. {forecast.chanceRarePercent:0}% • Эпич. {forecast.chanceEpicPercent:0}% • Легенд. {forecast.chanceLegendaryPercent:0}%  |  " +
                    $"Качество изделий: {forecast.minQuality}–{forecast.maxQuality}% ({forecast.minAffixes}–{forecast.maxAffixes} эфф.)";
            }

            // T-GT01 UI полировка: forecast не в подзаголовке (резал текст/бейджи) — детали в hover INT-бейджа

            if (_stationKnowledgeBadge != null)
            {
                int total = _currentConfig != null && _currentConfig.AllowedRecipes != null ? _currentConfig.AllowedRecipes.Count : 0;
                int knownCount = 0;
                var knownSet = RecipeKnowledgeClientState.Instance?.KnownRecipeIds;
                if (_currentConfig != null && _currentConfig.AllowedRecipes != null && knownSet != null)
                {
                    for (int i = 0; i < _currentConfig.AllowedRecipes.Count; i++)
                    {
                        var r = _currentConfig.AllowedRecipes[i];
                        if (r != null && !string.IsNullOrEmpty(r.RecipeId) && IsKnownClientId(r.RecipeId))
                            knownCount++;
                    }
                }
                _stationKnowledgeBadge.text = $"Знания {knownCount}/{total}";
            }
        }

        private void BuildCategoryChips()
        {
            if (_categoryChipsContainer == null) return;
            _categoryChipsContainer.Clear();
            AddCategoryChip(0, "Все");
            AddCategoryChip(1, "📖 Известные");
            AddCategoryChip(2, "По INT");
            AddCategoryChip(3, "Хватает");
            // T-GT01 UI фаза1: старые category-чипы (Оружие/Броня/...) заменены браузерными фильтрами;
            // _selectedCategoryFilter теперь хранит _browserFilter (0..3)
        }

        private void AddCategoryChip(int filterCode, string label)
        {
            var btn = new Button(() =>
            {
                _selectedCategoryFilter = filterCode;
                BuildCategoryChips();
                BuildRecipeList();
            })
            {
                text = label
            };
            btn.AddToClassList("crafting-chip-btn");
            if (_selectedCategoryFilter == filterCode)
                btn.AddToClassList("crafting-chip-btn-active");
            _categoryChipsContainer.Add(btn);
        }

        private void OnToggleLockedClicked()
        {
            _showLockedRecipes = !_showLockedRecipes;
            if (_toggleLockedBtn != null)
            {
                _toggleLockedBtn.text = _showLockedRecipes ? "Скрытые: ВКЛ" : "Скрытые: ВЫКЛ";
                _toggleLockedBtn.EnableInClassList("crafting-chip-btn-active", _showLockedRecipes);
            }
            BuildRecipeList();
        }

        // ==========================================================
        // T-GT01 UI фаза1: браузер рецептов
        // Поиск (сделать/используется/везде) + фильтры (все/известные/по INT/хватает),
        // виртуализированный ListView, группировка по выходному предмету.
        // ==========================================================
        private void SetupBrowserListView()
        {
            if (_recipeList == null) return;
            _recipeList.selectionType = SelectionType.Single;
            _recipeList.fixedItemHeight = 52f;
            _recipeList.makeItem = () =>
            {
                var root = new VisualElement();
                root.AddToClassList("crafting-browser-row");
                var icon = new VisualElement();
                icon.name = "b-icon";
                icon.AddToClassList("crafting-browser-icon");
                var texts = new VisualElement();
                texts.AddToClassList("crafting-browser-texts");
                var title = new Label { pickingMode = PickingMode.Ignore, name = "b-title" };
                title.AddToClassList("crafting-browser-title");
                var sub = new Label { pickingMode = PickingMode.Ignore, name = "b-sub" };
                sub.AddToClassList("crafting-browser-sub");
                texts.Add(title);
                texts.Add(sub);
                var badge = new Button { name = "b-badge" };
                badge.AddToClassList("crafting-browser-badge-btn");
                badge.pickingMode = PickingMode.Position;
                // ListView может перехватывать Click у вложенной кнопки (захват указателя при скролле/выборе),
                // поэтому открываем карточку уже по PointerDown на самом бейдже.
                badge.RegisterCallback<PointerDownEvent>(evt =>
                {
                    if (badge.userData is BrowserRow brow && brow.Output != null)
                    {
                        OpenItemCard(brow.Output);
                        evt.StopPropagation();
                    }
                });
                badge.clicked += () =>
                {
                    if (badge.userData is BrowserRow brow && brow.Output != null)
                        OpenItemCard(brow.Output);
                };
                var chainBtn = new Button { name = "b-chain", text = "Цепочка" };
                chainBtn.AddToClassList("crafting-browser-badge-btn");
                chainBtn.pickingMode = PickingMode.Position;
                chainBtn.tooltip = "Спланировать цепочку";
                chainBtn.RegisterCallback<PointerDownEvent>(evt =>
                {
                    if (chainBtn.userData is BrowserRow crow && crow.Output != null)
                    {
                        OpenChain(crow.Output);
                        evt.StopPropagation();
                    }
                });
                root.Add(icon);
                root.Add(texts);
                root.Add(badge);
                root.Add(chainBtn);
                // Fallback зоны клика по строке: ListView может перехватывать PointerDown у вложенных
                // кнопок по-разному в зависимости от позиции; зона бейджа/цепочки ловится на уровне строки.
                root.RegisterCallback<PointerDownEvent>(evt =>
                {
                    if (root.userData is BrowserRow rrow && rrow.IsGroup && rrow.Output != null)
                    {
                        if (chainBtn.worldBound.Contains(evt.position))
                        {
                            OpenChain(rrow.Output);
                            evt.StopPropagation();
                        }
                        else if (badge.worldBound.Contains(evt.position))
                        {
                            OpenItemCard(rrow.Output);
                            evt.StopPropagation();
                        }
                    }
                });
                _tip?.Hover(root, () => root.userData is BrowserRow br ? BuildBrowserRowTip(br) : null, 0.35f);
                TrackHoverSubject(root, () => (root.userData as BrowserRow)?.Output);
                return root;
            };
            _recipeList.bindItem = (el, index) =>
            {
                if (index < 0 || index >= _browserRows.Count) return;
                var row = _browserRows[index];
                el.userData = row;
                var icon = el.Q<VisualElement>("b-icon");
                var title = el.Q<Label>("b-title");
                var sub = el.Q<Label>("b-sub");
                var badge = el.Q<Button>("b-badge");
                var chainBtnEl = el.Q<Button>("b-chain");
                var sprite = row.Output != null ? row.Output.icon : null;
                if (icon != null) icon.style.backgroundImage = sprite != null ? new StyleBackground(sprite) : null;
                if (row.IsGroup)
                {
                    el.style.paddingLeft = 6;
                    if (title != null) title.text = !string.IsNullOrEmpty(row.Title) ? row.Title : (row.Output != null ? (row.Output.itemName ?? row.Output.name) : "?");
                    if (sub != null) sub.text = $"{row.KnownInGroup}/{row.VariantsCount} известно";
                    if (badge != null) { badge.text = $"ⓘ ×{row.VariantsCount}"; badge.style.display = DisplayStyle.Flex; badge.userData = row; }
                    if (chainBtnEl != null) { chainBtnEl.style.display = DisplayStyle.Flex; chainBtnEl.userData = row; }
                }
                else
                {
                    el.style.paddingLeft = 20;
                    var r = row.Recipe;
                    if (title != null)
                        title.text = row.IsKnown ? r.DisplayName : $"{r.DisplayName} — нет знания";
                    if (sub != null)
                    {
                        float speedMult = _currentConfig != null ? Mathf.Max(0.1f, _currentConfig.CraftSpeedMultiplier) : 1f;
                        GetLocalPlayerInt(out float effInt, out _);
                        float intSpeed = 1f + Mathf.Clamp((effInt - 10f) * 0.01f, 0f, 1f);
                        float adjSec = Mathf.Max(0.5f, r.CraftSeconds / (speedMult * intSpeed));
                        sub.text = row.IntOk
                            ? $"ИНТ T{r.RequiredIntelligenceTier}+ • {adjSec:0.#}с" + (row.HasMaterials ? " • есть" : " • не хватает")
                            : $"Нужен ИНТ T{r.RequiredIntelligenceTier}+ • {adjSec:0.#}с";
                    }
                    if (badge != null) badge.style.display = DisplayStyle.None;
                    if (chainBtnEl != null) chainBtnEl.style.display = DisplayStyle.None;
                }
            };
            _recipeList.selectionChanged += items =>
            {
                if (_suppressBrowserSelection) return;
                foreach (var obj in items)
                {
                    if (obj is BrowserRow row)
                    {
                        if (row.IsGroup)
                        {
                            if (!string.IsNullOrEmpty(row.BestRecipeId))
                                SelectRecipe(row.BestRecipeId);
                        }
                        else if (!string.IsNullOrEmpty(row.RecipeId))
                        {
                            SelectRecipe(row.RecipeId);
                        }
                        break;
                    }
                }
            };
            if (_recipeScroll != null) _recipeScroll.style.display = DisplayStyle.None;
        }

        private void BuildSearchModeChips()
        {
            if (_searchModeChipsContainer == null) return;
            _searchModeChipsContainer.Clear();
            var modes = new (int code, string label)[] { (0, "Сделать"), (1, "Используется для"), (2, "Везде") };
            foreach (var (code, label) in modes)
            {
                int captured = code;
                var btn = new Button(() =>
                {
                    _searchMode = captured;
                    BuildSearchModeChips();
                    BuildRecipeList();
                }) { text = label };
                btn.AddToClassList("crafting-chip-btn");
                if (_searchMode == code) btn.AddToClassList("crafting-chip-btn-active");
                _searchModeChipsContainer.Add(btn);
            }
        }

        private Dictionary<int, int> BuildCountCache(bool buffer)
        {
            var dict = new Dictionary<int, int>();
            if (buffer)
            {
                var snap = _currentStationNetId != 0 && CraftingClientState.Instance != null
                    ? CraftingClientState.Instance.GetSnapshot(_currentStationNetId) : default;
                if (snap.buffer != null)
                    foreach (var b in snap.buffer) dict[b.itemId] = (dict.TryGetValue(b.itemId, out var c) ? c : 0) + b.quantity;
            }
            else
            {
                var invClient = InventoryClientState.Instance;
                if (invClient != null && invClient.CurrentSnapshot.HasValue && invClient.CurrentSnapshot.Value.items != null)
                {
                    foreach (var it in invClient.CurrentSnapshot.Value.items)
                        dict[it.itemId] = (dict.TryGetValue(it.itemId, out var c) ? c : 0) + Mathf.Max(1, it.quantity);
                }
            }
            return dict;
        }

        private bool HasMaterialsCached(RecipeData r, Dictionary<int, int> bagCache, Dictionary<int, int> bufCache, Dictionary<ItemData, int> idCache)
        {
            if (r.Ingredients == null) return true;
            foreach (var ing in r.Ingredients)
            {
                if (ing.item == null || ing.quantity <= 0) continue;
                int have = 0;
                foreach (var def in AcceptedItemsOf(ing))
                {
                    if (!idCache.TryGetValue(def, out int id))
                    {
                        id = CraftingClientState.Instance != null ? CraftingClientState.Instance.GetItemId(def) : -1;
                        idCache[def] = id;
                    }
                    if (id <= 0) continue;
                    if (bagCache.TryGetValue(id, out var bq)) have += bq;
                    if (bufCache.TryGetValue(id, out var uq)) have += uq;
                }
                if (have < ing.quantity) return false;
            }
            return true;
        }

        private bool MatchesSearch(RecipeData r, string query, ItemData outItem)
        {
            if (string.IsNullOrEmpty(query)) return true;
            bool outMatch =
                (outItem != null && ((outItem.itemName ?? "").IndexOf(query, System.StringComparison.OrdinalIgnoreCase) >= 0 || (outItem.name ?? "").IndexOf(query, System.StringComparison.OrdinalIgnoreCase) >= 0)) ||
                ((r.DisplayName ?? "").IndexOf(query, System.StringComparison.OrdinalIgnoreCase) >= 0);
            if (_searchMode == 0) return outMatch;
            bool inMatch = false;
            if (r.Ingredients != null)
            {
                foreach (var ing in r.Ingredients)
                {
                    foreach (var def in AcceptedItemsOf(ing))
                    {
                        if (((def.itemName ?? "").IndexOf(query, System.StringComparison.OrdinalIgnoreCase) >= 0) ||
                            ((def.name ?? "").IndexOf(query, System.StringComparison.OrdinalIgnoreCase) >= 0))
                        { inMatch = true; break; }
                    }
                    if (inMatch) break;
                }
            }
            return _searchMode == 1 ? inMatch : (outMatch || inMatch);
        }

        private void BuildRecipeBrowserList()
        {
            if (_recipeList == null) return;
            _browserRows.Clear();

            if (_currentConfig != null && _currentConfig.AllowedRecipes != null)
            {
                var known = RecipeKnowledgeClientState.Instance?.KnownRecipeIds;
                GetLocalPlayerInt(out _, out int intTier);
                string query = _searchField != null && _searchField.value != null ? _searchField.value.Trim().ToLowerInvariant() : "";
                var bagCache = BuildCountCache(false);
                var bufCache = BuildCountCache(true);
                var idCache = new Dictionary<ItemData, int>();

                var groups = new Dictionary<ItemData, List<RecipeData>>();
                var groupOrder = new List<ItemData>();
                foreach (var r in _currentConfig.AllowedRecipes)
                {
                    if (r == null) continue;
                    string recipeId = !string.IsNullOrEmpty(r.RecipeId) ? r.RecipeId : RecipeClientRegistry.GetRecipeId(r);
                    if (string.IsNullOrEmpty(recipeId)) continue;
                    bool isKnown = IsKnownClientId(recipeId);
                    if (!isKnown && !_showLockedRecipes) continue;
                    if (_selectedCategoryFilter == 1 && !isKnown) continue;
                    if (_selectedCategoryFilter == 2 && intTier < r.RequiredIntelligenceTier) continue;
                    if (_selectedCategoryFilter == 3 && !HasMaterialsCached(r, bagCache, bufCache, idCache)) continue;
                    var outItem = (r.Outputs != null && r.Outputs.Length > 0) ? r.Outputs[0].item : null;
                    if (outItem == null) continue;
                    if (!MatchesSearch(r, query, outItem)) continue;
                    if (!groups.TryGetValue(outItem, out var list))
                    {
                        list = new List<RecipeData>();
                        groups[outItem] = list;
                        groupOrder.Add(outItem);
                    }
                    list.Add(r);
                }

                groupOrder.Sort((a, b) => string.Compare(
                    !string.IsNullOrEmpty(a.itemName) ? a.itemName : a.name,
                    !string.IsNullOrEmpty(b.itemName) ? b.itemName : b.name,
                    System.StringComparison.CurrentCultureIgnoreCase));

                string firstRecipeId = null;
                foreach (var outItem in groupOrder)
                {
                    var variants = groups[outItem];
                    variants.Sort((a, b) => string.Compare(a.RecipeId ?? "", b.RecipeId ?? "", System.StringComparison.Ordinal));
                    int knownInGroup = 0;
                    foreach (var v in variants)
                    {
                        string vid = !string.IsNullOrEmpty(v.RecipeId) ? v.RecipeId : RecipeClientRegistry.GetRecipeId(v);
                        if (vid != null && IsKnownClientId(vid)) knownInGroup++;
                    }
                    _browserRows.Add(new BrowserRow { IsGroup = true, Output = outItem, VariantsCount = variants.Count, KnownInGroup = knownInGroup });
                    // T-GT01 UI фаза3: в списке только выходы; вариант выбирается полосой в центре.
                    // BestRecipeId — вариант по умолчанию (известен > INT-проходим > быстрее).
                    string bestId = null;
                    {
                        int bestScore = -1;
                        float bestSec = float.MaxValue;
                        foreach (var v in variants)
                        {
                            string vid0 = !string.IsNullOrEmpty(v.RecipeId) ? v.RecipeId : RecipeClientRegistry.GetRecipeId(v);
                            int score = (vid0 != null && IsKnownClientId(vid0) ? 2 : 0) + (intTier >= v.RequiredIntelligenceTier ? 1 : 0);
                            if (score > bestScore || (score == bestScore && v.CraftSeconds < bestSec))
                            {
                                bestScore = score;
                                bestSec = v.CraftSeconds;
                                bestId = vid0;
                            }
                        }
                    }
                    _browserRows[_browserRows.Count - 1].BestRecipeId = bestId;
                    // T-GT01 review UI: заголовок группы — от ТОГО ЖЕ рецепта, что откроется по клику (BestRecipeId)
                    string bestTitle = null;
                    foreach (var v in variants)
                    {
                        string vidT = !string.IsNullOrEmpty(v.RecipeId) ? v.RecipeId : RecipeClientRegistry.GetRecipeId(v);
                        if (vidT != null && vidT == bestId) { bestTitle = v.DisplayName; break; }
                    }
                    _browserRows[_browserRows.Count - 1].Title = bestTitle ?? (variants.Count > 0 ? variants[0].DisplayName : null);
                    if (string.IsNullOrEmpty(firstRecipeId)) firstRecipeId = bestId;
                }

                _recipeList.itemsSource = new List<BrowserRow>(_browserRows);
                _recipeList.RefreshItems();
                // (сохранение скролла ListView пропущено: SetSelection ниже сам подматывает к выбранному)

                // Синхронизация выбора с уже выбранным рецептом / автовыбор первого
                ItemData selOut = null;
                var selRec = ResolveRecipe(_selectedRecipeKey);
                if (selRec != null && selRec.Outputs != null && selRec.Outputs.Length > 0) selOut = selRec.Outputs[0].item;
                int selIdx = -1;
                if (selOut != null)
                    for (int i = 0; i < _browserRows.Count; i++)
                        if (_browserRows[i].IsGroup && _browserRows[i].Output == selOut) { selIdx = i; break; }
                if (selIdx >= 0)
                {
                    _suppressBrowserSelection = true;
                    _recipeList.SetSelection(selIdx);
                    _suppressBrowserSelection = false;
                }
                else if (string.IsNullOrEmpty(_selectedRecipeKey) && !string.IsNullOrEmpty(firstRecipeId))
                {
                    SelectRecipe(firstRecipeId);
                }
            }

            if (_recipeEmptyLabel != null)
            {
                if (_browserRows.Count == 0)
                {
                    _recipeEmptyLabel.style.display = DisplayStyle.Flex;
                    string q = _searchField != null ? (_searchField.value ?? "") : "";
                    _recipeEmptyLabel.text = !string.IsNullOrEmpty(q.Trim())
                        ? $"Ничего не найдено по запросу «{q}».\nПопробуйте другое название предмета или ингредиента."
                        : "Нет открытых знаний рецептов на этом столе.\nИзучайте чертежи у мастеров, в квестах и в мире — или включите «Скрытые» выше, чтобы посмотреть закрытые.";
                }
                else
                {
                    _recipeEmptyLabel.style.display = DisplayStyle.None;
                }
            }
        }

        // ==========================================================
        // T-GT01 UI фаза2: карточка предмета (оверлей «Как сделать / Где используется»)
        // ==========================================================
        // Оверлеи (карточка предмета/цепочка) живут внутри центровой панели, а не fullscreen-root:
        // иначе absolute right:8 уезжает к краю экрана за пределы панели и не виден.
        private VisualElement OverlayParent() => _panel != null ? _panel : _root;

        private void EnsureItemCard()
        {
            if (_itemCard != null && _itemCard.panel == null) _itemCard = null;
            if (_itemCard != null || _root == null) return;
            _itemCard = new VisualElement();
            _itemCard.AddToClassList("crafting-item-card");
            // T-UI22 S2: фон — из USS (veil .95 редкие инлайн-цвета не перебивают), плюс стеклянная кромка.
            ProjectC.UI.LiquidGlass.ApplyInnerOnly(_itemCard);
            _itemCard.style.display = DisplayStyle.None;

            var header = new VisualElement();
            header.style.flexDirection = FlexDirection.Row;
            header.style.alignItems = Align.Center;
            header.style.marginBottom = 6;

            _itemCardBackBtn = new Button(() =>
            {
                if (_itemCardHistory.Count > 1)
                {
                    _itemCardHistory.RemoveAt(_itemCardHistory.Count - 1);
                    RebuildItemCard(_itemCardHistory[_itemCardHistory.Count - 1]);
                }
            }) { text = "←" };
            _itemCardBackBtn.AddToClassList("crafting-mini-action-btn");
            header.Add(_itemCardBackBtn);

            _itemCardTitle = new Label { pickingMode = PickingMode.Ignore };
            _itemCardTitle.AddToClassList("crafting-item-card-title");
            header.Add(_itemCardTitle);

            _itemCardChainBtn = new Button(() => { if (_itemCardCurrentItem != null) OpenChain(_itemCardCurrentItem); }) { text = "Цепочка" };
            _itemCardChainBtn.tooltip = "Спланировать цепочку для этого предмета";
            _itemCardChainBtn.AddToClassList("crafting-mini-action-btn");
            header.Add(_itemCardChainBtn);

            var closeBtn = new Button(CloseItemCard) { text = "✕" };
            closeBtn.AddToClassList("crafting-mini-action-btn");
            header.Add(closeBtn);
            _itemCard.Add(header);

            var scroll = new ScrollView();
            scroll.style.flexGrow = 1;
            _itemCardBody = new VisualElement();
            scroll.Add(_itemCardBody);
            _itemCard.Add(scroll);
            OverlayParent().Add(_itemCard);
        }

        private void OpenItemCard(ItemData item)
        {
            if (item == null) return;
            EnsureItemCard();
            if (_itemCard == null) return;
            if (_itemCardHistory.Count == 0 || _itemCardHistory[_itemCardHistory.Count - 1] != item)
                _itemCardHistory.Add(item);
            try
            {
                RebuildItemCard(item);
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[CraftingWindow] OpenItemCard failed for {item.itemName}: {ex}");
                if (_itemCardBody != null)
                {
                    _itemCardBody.Clear();
                    _itemCardBody.Add(new Label($"Ошибка карточки: {ex.Message}"));
                }
            }
            _itemCard.style.display = DisplayStyle.Flex;
            _itemCard.BringToFront();
        }

        private void CloseItemCard()
        {
            if (_itemCard != null) _itemCard.style.display = DisplayStyle.None;
            _itemCardHistory.Clear();
        }

        private Dictionary<string, string> RecipeStationNames()
        {
            if (_recipeStationNames != null) return _recipeStationNames;
            _recipeStationNames = new Dictionary<string, string>();
            _recipeStationTypes = new Dictionary<string, StationType>();
            var configs = Resources.LoadAll<CraftingStationConfig>("Crafting/Stations");
            foreach (var cfg in configs)
            {
                if (cfg == null || cfg.AllowedRecipes == null) continue;
                foreach (var r in cfg.AllowedRecipes)
                    if (r != null && !string.IsNullOrEmpty(r.RecipeId) && !_recipeStationNames.ContainsKey(r.RecipeId))
                    {
                        _recipeStationNames[r.RecipeId] = cfg.DisplayName;
                        _recipeStationTypes[r.RecipeId] = cfg.StationType;
                    }
            }
            return _recipeStationNames;
        }

        private Button MakeCardButton(string text, System.Action onClick, Sprite icon = null)
        {
            var btn = new Button(onClick) { text = text };
            btn.AddToClassList("crafting-item-card-row");
            btn.style.backgroundColor = new Color(0.13f, 0.17f, 0.24f);
            btn.style.borderTopWidth = 0; btn.style.borderBottomWidth = 0;
            btn.style.borderLeftWidth = 0; btn.style.borderRightWidth = 0;
            btn.style.paddingLeft = 8; btn.style.paddingRight = 8;
            btn.style.paddingTop = 5; btn.style.paddingBottom = 5;
            btn.style.marginBottom = 3;
            btn.style.unityTextAlign = TextAnchor.MiddleLeft;
            btn.style.justifyContent = Justify.FlexStart;
            btn.style.whiteSpace = WhiteSpace.Normal;
            btn.style.color = new StyleColor(new Color(0.95f, 0.97f, 1f));
            var lbl = btn.Q<Label>();
            if (lbl != null)
            {
                lbl.style.whiteSpace = WhiteSpace.Normal;
                lbl.style.unityTextAlign = TextAnchor.MiddleLeft;
                lbl.style.color = new StyleColor(new Color(0.95f, 0.97f, 1f));
                lbl.style.fontSize = 12;
                lbl.style.flexGrow = 1;
                lbl.style.flexShrink = 1;
                lbl.style.minWidth = 0;
            }
            // T-GT01 UI полировка окон: иконка предмета справа в строке рецепта
            if (icon != null)
            {
                btn.style.flexDirection = FlexDirection.Row;
                btn.style.alignItems = Align.Center;
                var ic = new VisualElement { pickingMode = PickingMode.Ignore };
                ic.AddToClassList("crafting-card-row-icon");
                ic.style.backgroundImage = new StyleBackground(icon);
                btn.Add(ic);
            }
            return btn;
        }

        private void RebuildItemCard(ItemData item)
        {
            if (_itemCardBody == null || item == null) return;
            _itemCardCurrentItem = item;
            if (_itemCardTitle != null) _itemCardTitle.text = item.itemName ?? item.name;
            if (_itemCardBackBtn != null) _itemCardBackBtn.SetEnabled(_itemCardHistory.Count > 1);
            _itemCardBody.Clear();

            var meta = new Label($"Тип: {item.itemType} • Вес: {item.weightKg:0.##} кг • Стек: x{item.maxStack} • Цена: {item.basePrice} CR")
            { pickingMode = PickingMode.Ignore };
            meta.AddToClassList("crafting-item-card-meta");
            meta.style.color = new StyleColor(new Color(0.78f, 0.84f, 0.92f));
            _itemCardBody.Add(meta);
            if (!string.IsNullOrEmpty(item.description))
            {
                var desc = new Label(item.description) { pickingMode = PickingMode.Ignore };
                desc.AddToClassList("crafting-item-card-meta");
                desc.style.color = new StyleColor(new Color(0.78f, 0.84f, 0.92f));
                _itemCardBody.Add(desc);
            }

            var stationNames = RecipeStationNames();
            var all = RecipeClientRegistry.GetAllRecipes();
            GetLocalPlayerInt(out _, out int intTier);

            // --- Как сделать ---
            var makeRecipes = new List<RecipeData>();
            var useRecipes = new List<RecipeData>();
            foreach (var r in all)
            {
                if (r == null) continue;
                bool makes = false, uses = false;
                if (r.Outputs != null)
                    foreach (var o in r.Outputs) if (o.item == item) { makes = true; break; }
                if (r.Ingredients != null)
                    foreach (var ing in r.Ingredients)
                        foreach (var def in AcceptedItemsOf(ing))
                            if (def == item) { uses = true; break; }
                if (makes) makeRecipes.Add(r);
                if (uses) useRecipes.Add(r);
            }

            var makeTitle = new Label($"Как сделать ({makeRecipes.Count})") { pickingMode = PickingMode.Ignore };
            makeTitle.AddToClassList("crafting-item-card-section");
            makeTitle.style.color = new StyleColor(new Color(0.94f, 0.78f, 0.48f));
            _itemCardBody.Add(makeTitle);
            if (makeRecipes.Count == 0)
            {
                var none = new Label("Нет рецептов: предмет только добывается/продаётся.") { pickingMode = PickingMode.Ignore };
                none.AddToClassList("crafting-item-card-meta");
                _itemCardBody.Add(none);
            }
            int shownMake = 0;
            foreach (var r in makeRecipes)
            {
                if (shownMake >= 30) break;
                shownMake++;
                string rid = r.RecipeId;
                bool known = IsKnownClientId(rid);
                string station = stationNames.TryGetValue(rid, out var sn) ? sn : "—";
                // T-GT01 UI полировка окон: заголовок строки различается входом, статус знания — суффиксом (эмодзи-замок налезал на первую букву)
                string firstInput = "";
                int extraInputs = 0;
                if (r.Ingredients != null && r.Ingredients.Length > 0)
                {
                    var first = r.Ingredients[0];
                    if (first.item != null)
                        firstInput = $" ← {first.item.itemName ?? first.item.name} ×{first.quantity}";
                    extraInputs = Mathf.Max(0, r.Ingredients.Length - 1);
                }
                string sub = $"Станция: {station} • ИНТ T{r.RequiredIntelligenceTier}+ • {r.CraftSeconds:0.#}с" +
                    (extraInputs > 0 ? $" • ещё входов: {extraInputs}" : "") +
                    (known ? "" : " • нет знания");
                var btn = MakeCardButton((r.DisplayName ?? rid) + firstInput + "\n" + sub, () =>
                {
                    CloseItemCard();
                    SelectRecipe(rid);
                }, item.icon);
                // T-CN01 K1: чужая станция — кнопка «карта» рядом со строкой рецепта
                if (!string.IsNullOrEmpty(station) && (_currentConfig == null || station != _currentConfig.DisplayName))
                {
                    var wrap = new VisualElement();
                    wrap.style.flexDirection = FlexDirection.Row;
                    wrap.style.alignItems = Align.FlexStart;
                    btn.style.flexGrow = 1;
                    btn.style.flexShrink = 1;
                    btn.style.minWidth = 0;
                    wrap.Add(btn);
                    string capturedStation = station;
                    var mapBtn = MakeChainSmallButton("карта", () => MarkStationByName(capturedStation));
                    mapBtn.tooltip = "Показать станцию «" + capturedStation + "» на карте";
                    wrap.Add(mapBtn);
                    _itemCardBody.Add(wrap);
                }
                else
                {
                    _itemCardBody.Add(btn);
                }
            }
            if (makeRecipes.Count > shownMake)
            {
                var more = new Label($"+ ещё {makeRecipes.Count - shownMake} рецептов — уточните запрос в браузере") { pickingMode = PickingMode.Ignore };
                more.AddToClassList("crafting-item-card-meta");
                _itemCardBody.Add(more);
            }

            // --- Где используется ---
            var useTitle = new Label($"Где используется ({useRecipes.Count})") { pickingMode = PickingMode.Ignore };
            useTitle.AddToClassList("crafting-item-card-section");
            useTitle.style.color = new StyleColor(new Color(0.94f, 0.78f, 0.48f));
            _itemCardBody.Add(useTitle);
            if (useRecipes.Count == 0)
            {
                var none = new Label("Не встречается как ингредиент в известных рецептах.") { pickingMode = PickingMode.Ignore };
                none.AddToClassList("crafting-item-card-meta");
                _itemCardBody.Add(none);
            }
            int shownUse = 0;
            foreach (var r in useRecipes)
            {
                if (shownUse >= 30) break;
                shownUse++;
                var outFirst = (r.Outputs != null && r.Outputs.Length > 0) ? r.Outputs[0].item : null;
                if (outFirst == null) continue;
                string station = stationNames.TryGetValue(r.RecipeId, out var sn2) ? sn2 : "—";
                var capturedOut = outFirst;
                bool knownUse = IsKnownClientId(r.RecipeId);
                var btn = MakeCardButton($"{outFirst.itemName ?? outFirst.name}" + (knownUse ? "" : " — нет знания") + $"\nСтанция: {station} • ИНТ T{r.RequiredIntelligenceTier}+",
                    () => OpenItemCard(capturedOut), outFirst.icon);
                _itemCardBody.Add(btn);
            }
            if (useRecipes.Count > shownUse)
            {
                var more = new Label($"+ ещё {useRecipes.Count - shownUse} использований") { pickingMode = PickingMode.Ignore };
                more.AddToClassList("crafting-item-card-meta");
                _itemCardBody.Add(more);
            }
        }

        // ==========================================================
        // T-GT01 UI фаза3: цепочка цели (дерево зависимостей + план по станциям)
        // MVP: клиентский расчёт (неттинг по рюкзаку/буферу/побочным выходам),
        // исполнение — существующий StartCraft по одному шагу на открытой станции.
        // ==========================================================
        private Dictionary<ItemData, int> _chainPool;
        private HashSet<string> _chainCurrentStationIds;

        private Dictionary<ItemData, List<RecipeData>> RecipesByOutputIndex()
        {
            if (_recipesByOutput != null) return _recipesByOutput;
            _recipesByOutput = new Dictionary<ItemData, List<RecipeData>>();
            foreach (var r in RecipeClientRegistry.GetAllRecipes())
            {
                if (r == null || r.Outputs == null) continue;
                var seen = new HashSet<ItemData>();
                foreach (var o in r.Outputs)
                {
                    if (o.item == null || !seen.Add(o.item)) continue;
                    if (!_recipesByOutput.TryGetValue(o.item, out var list))
                    {
                        list = new List<RecipeData>();
                        _recipesByOutput[o.item] = list;
                    }
                    list.Add(r);
                }
            }
            return _recipesByOutput;
        }

        private void EnsureChainPanel()
        {
            if (_chainPanel != null && _chainPanel.panel == null) _chainPanel = null;
            if (_chainPanel != null || _root == null) return;
            _chainPanel = new VisualElement();
            _chainPanel.AddToClassList("crafting-chain-panel");
            // T-UI22 S2: стеклянная кромка оверлея цепочки (фон — veil из USS).
            ProjectC.UI.LiquidGlass.ApplyInnerOnly(_chainPanel);
            _chainPanel.style.bottom = new StyleLength(StyleKeyword.Auto);
            _chainPanel.style.maxHeight = 640;
            _chainPanel.style.display = DisplayStyle.None;

            var header = new VisualElement();
            header.style.flexDirection = FlexDirection.Row;
            header.style.alignItems = Align.Center;
            header.style.marginBottom = 6;
            var title = new Label("Цепочка") { pickingMode = PickingMode.Ignore };
            title.style.flexShrink = 1;
            title.style.minWidth = 0;
            _chainTitleLabel = title;
            title.AddToClassList("crafting-chain-title");
            header.Add(title);

            _chainQtyField = new TextField("×") { value = "1" };
            _chainQtyField.style.width = 84;
            _chainQtyField.style.flexShrink = 0;
            _chainQtyField.RegisterValueChangedCallback(_ => { if (_chainGoalItem != null) RebuildChain(); });
            header.Add(_chainQtyField);

            _chainNettingToggle = new Toggle("Рюкзак/буфер") { value = true };
            _chainNettingToggle.style.color = new StyleColor(new Color(0.93f, 0.95f, 0.98f));
            _chainNettingToggle.style.flexShrink = 0;
            _chainNettingToggle.RegisterValueChangedCallback(_ => { if (_chainGoalItem != null) RebuildChain(); });
            header.Add(_chainNettingToggle);

            var closeBtn = new Button(CloseChain) { text = "✕" };
            closeBtn.AddToClassList("crafting-mini-action-btn");
            header.Add(closeBtn);
            _chainPanel.Add(header);

            var scroll = new ScrollView();
            scroll.style.flexGrow = 1;
            _chainBody = new VisualElement();
            scroll.Add(_chainBody);
            _chainPanel.Add(scroll);

            _chainSummaryBox = new VisualElement();
            _chainSummaryBox.AddToClassList("crafting-chain-summary-box");
            _chainPanel.Add(_chainSummaryBox);

            OverlayParent().Add(_chainPanel);
        }

        private void OpenChain(ItemData goal)
        {
            if (goal == null) return;
            try { EnsureChainPanel(); }
            catch (System.Exception ex)
            {
                Debug.LogError($"[CraftingWindow] EnsureChainPanel failed: {ex}");
                _chainPanel = null; // не оставлять полусозданную панель в кеше
                return;
            }
            if (_chainPanel == null) { Debug.LogError("[CraftingWindow] OpenChain: panel null after Ensure"); return; }
            _chainGoalItem = goal;
            _chainRecipeChoices.Clear();
            _chainVariantChoices.Clear();
            if (_itemCard != null) _itemCard.style.display = DisplayStyle.None;
            if (_chainQtyField != null && _chainQtyField.value != "1") _chainQtyField.SetValueWithoutNotify("1");
            _chainPanel.style.display = DisplayStyle.Flex;
            _chainPanel.BringToFront();
            try { RebuildChain(); }
            catch (System.Exception ex)
            {
                Debug.LogError($"[CraftingWindow] RebuildChain failed: {ex}");
                if (_chainBody != null)
                {
                    _chainBody.Clear();
                    _chainBody.Add(new Label($"Ошибка цепочки: {ex.Message}"));
                }
            }
        }

        private void CloseChain()
        {
            if (_chainPanel != null) _chainPanel.style.display = DisplayStyle.None;
        }

        private RecipeData ChooseChainRecipe(ItemData item)
        {
            var index = RecipesByOutputIndex();
            if (!index.TryGetValue(item, out var candidates) || candidates.Count == 0) return null;
            if (_chainRecipeChoices.TryGetValue(item, out var chosenId))
                foreach (var c in candidates)
                    if (c.RecipeId == chosenId) return c;

            GetLocalPlayerInt(out _, out int intTier);
            RecipeData best = null;
            int bestKnown = -1, bestInt = -1, bestStation = -1, bestIngCount = int.MaxValue;
            float bestSec = float.MaxValue;
            foreach (var c in candidates)
            {
                int known = IsKnownClientId(c.RecipeId) ? 1 : 0;
                int intOk = intTier >= c.RequiredIntelligenceTier ? 1 : 0;
                int onStation = _chainCurrentStationIds != null && c.RecipeId != null && _chainCurrentStationIds.Contains(c.RecipeId) ? 1 : 0;
                int ingCount = c.Ingredients != null ? c.Ingredients.Length : 0;
                bool better =
                    known > bestKnown ||
                    (known == bestKnown && intOk > bestInt) ||
                    (known == bestKnown && intOk == bestInt && onStation > bestStation) ||
                    (known == bestKnown && intOk == bestInt && onStation == bestStation && ingCount < bestIngCount) ||
                    (known == bestKnown && intOk == bestInt && onStation == bestStation && ingCount == bestIngCount && c.CraftSeconds < bestSec);
                if (better)
                {
                    best = c; bestKnown = known; bestInt = intOk; bestStation = onStation;
                    bestIngCount = ingCount; bestSec = c.CraftSeconds;
                }
            }
            return best;
        }

        private ItemData ChooseSlotVariant(RecipeIngredient slot, string slotKey)
        {
            var accepted = AcceptedItemsOf(slot);
            if (accepted.Count == 0) return slot.item;
            if (_chainVariantChoices.TryGetValue(slotKey, out var manual) && manual != null && accepted.Contains(manual))
                return manual;
            ItemData best = accepted[0];
            int bestHave = _chainPool != null && _chainPool.TryGetValue(best, out var b0) ? b0 : 0;
            foreach (var def in accepted)
            {
                int have = _chainPool != null && _chainPool.TryGetValue(def, out var h) ? h : 0;
                if (have > bestHave) { best = def; bestHave = have; }
            }
            return best;
        }

        private ChainNode BuildChainNode(ItemData item, int needQty, RecipeIngredient slot, string slotKey, int depth, HashSet<ItemData> ancestors)
        {
            var node = new ChainNode
            {
                Item = item,
                Slot = slot,
                SlotKey = slotKey,
                NeedQty = needQty,
                Depth = depth,
            };
            if (item == null) { node.IsRaw = true; return node; }
            if (ancestors.Contains(item)) { node.IsCycle = true; return node; }

            var recipe = ChooseChainRecipe(item);
            node.Recipe = recipe;

            int fromStock = 0;
            if (_chainPool != null && _chainPool.TryGetValue(item, out var avail) && avail > 0)
            {
                fromStock = Mathf.Min(avail, needQty);
                _chainPool[item] = avail - fromStock;
            }
            node.ReceivedFromStock = fromStock;
            node.NetNeed = Mathf.Max(0, needQty - fromStock);

            if (recipe == null)
            {
                node.IsRaw = node.NetNeed > 0;
                return node;
            }

            int outQty = 0;
            if (recipe.Outputs != null)
                foreach (var o in recipe.Outputs)
                    if (o.item == item) outQty += Mathf.Max(1, o.quantity);
            if (outQty <= 0) outQty = 1;
            node.Batches = node.NetNeed <= 0 ? 0 : Mathf.CeilToInt((float)node.NetNeed / outQty);

            if (depth >= 8) { node.Truncated = true; return node; }

            ancestors.Add(item);
            if (recipe.Ingredients != null)
            {
                for (int i = 0; i < recipe.Ingredients.Length; i++)
                {
                    var childSlot = recipe.Ingredients[i];
                    if (childSlot.item == null || childSlot.quantity <= 0) continue;
                    string childKey = (recipe.RecipeId ?? "") + ":" + i;
                    var variant = ChooseSlotVariant(childSlot, childKey);
                    int childNeed = childSlot.quantity * node.Batches;
                    node.Children.Add(BuildChainNode(variant, childNeed, childSlot, childKey, depth + 1, ancestors));
                }
            }
            ancestors.Remove(item);

            if (node.Batches > 0 && recipe.Outputs != null)
            {
                foreach (var o in recipe.Outputs)
                {
                    if (o.item == null || o.item == item) continue;
                    _chainPool.TryGetValue(o.item, out int cur);
                    _chainPool[o.item] = cur + Mathf.Max(1, o.quantity) * node.Batches;
                }
            }
            return node;
        }

        private void FlattenChain(ChainNode node)
        {
            if (node == null || _chainVisibleRows.Count >= 400) return;
            _chainVisibleRows.Add(node);
            if (!node.Expanded) return;
            foreach (var child in node.Children)
            {
                FlattenChain(child);
                if (_chainVisibleRows.Count >= 400) return;
            }
        }

        private void CollectChainStats(ChainNode node, Dictionary<ItemData, int> raw, Dictionary<string, List<string>> byStation, ref float totalSeconds)
        {
            if (node == null) return;
            if (node.IsRaw && node.NetNeed > 0 && node.Item != null)
            {
                raw.TryGetValue(node.Item, out var cur);
                raw[node.Item] = cur + node.NetNeed;
            }
            if (node.Recipe != null && node.Batches > 0)
            {
                string station = RecipeStationNames().TryGetValue(node.Recipe.RecipeId, out var sn) ? sn : "—";
                if (!byStation.TryGetValue(station, out var lines))
                {
                    lines = new List<string>();
                    byStation[station] = lines;
                }
                lines.Add($"{node.Recipe.DisplayName ?? node.Recipe.RecipeId} ×{node.Batches}");
                totalSeconds += node.Batches * node.Recipe.CraftSeconds;
            }
            foreach (var child in node.Children) CollectChainStats(child, raw, byStation, ref totalSeconds);
        }

        private Button MakeChainSmallButton(string text, System.Action onClick)
        {
            var btn = new Button(onClick) { text = text };
            btn.style.flexShrink = 0;
            btn.style.marginLeft = 4;
            btn.style.backgroundColor = new Color(0f, 0f, 0f, 0f);
            btn.style.borderTopWidth = 1; btn.style.borderBottomWidth = 1;
            btn.style.borderLeftWidth = 1; btn.style.borderRightWidth = 1;
            btn.style.borderTopColor = new Color(0.27f, 0.35f, 0.44f);
            btn.style.borderBottomColor = new Color(0.27f, 0.35f, 0.44f);
            btn.style.borderLeftColor = new Color(0.27f, 0.35f, 0.44f);
            btn.style.borderRightColor = new Color(0.27f, 0.35f, 0.44f);
            btn.style.borderTopLeftRadius = 5; btn.style.borderTopRightRadius = 5;
            btn.style.borderBottomLeftRadius = 5; btn.style.borderBottomRightRadius = 5;
            btn.style.color = new StyleColor(new Color(0.70f, 0.76f, 0.85f));
            btn.style.fontSize = 11;
            btn.style.unityFontStyleAndWeight = FontStyle.Bold;
            btn.style.minWidth = 72;
            btn.style.paddingLeft = 8; btn.style.paddingRight = 8;
            btn.style.paddingTop = 4; btn.style.paddingBottom = 4;
            btn.style.unityTextAlign = TextAnchor.MiddleCenter;
            return btn;
        }

        // T-GT01 UI полировка окон: экспандер ветки — крупная квадратная кнопка +/- (глифы ▸/▾ шрифт не тянет)
        private Button MakeChainExpander(bool expanded, System.Action onClick)
        {
            var btn = new Button(onClick) { text = expanded ? "-" : "+" };
            btn.tooltip = expanded ? "Свернуть ветку" : "Развернуть ветку";
            btn.style.width = 28;
            btn.style.height = 28;
            btn.style.flexShrink = 0;
            btn.style.marginRight = 6;
            btn.style.backgroundColor = new Color(0f, 0f, 0f, 0f);
            btn.style.borderTopWidth = 1; btn.style.borderBottomWidth = 1;
            btn.style.borderLeftWidth = 1; btn.style.borderRightWidth = 1;
            btn.style.borderTopColor = new Color(0.35f, 0.44f, 0.55f);
            btn.style.borderBottomColor = new Color(0.35f, 0.44f, 0.55f);
            btn.style.borderLeftColor = new Color(0.35f, 0.44f, 0.55f);
            btn.style.borderRightColor = new Color(0.35f, 0.44f, 0.55f);
            btn.style.borderTopLeftRadius = 6; btn.style.borderTopRightRadius = 6;
            btn.style.borderBottomLeftRadius = 6; btn.style.borderBottomRightRadius = 6;
            btn.style.color = new StyleColor(new Color(0.85f, 0.89f, 0.95f));
            btn.style.fontSize = 16;
            btn.style.unityFontStyleAndWeight = FontStyle.Bold;
            btn.style.unityTextAlign = TextAnchor.MiddleCenter;
            btn.style.paddingLeft = 0; btn.style.paddingRight = 0;
            btn.style.paddingTop = 0; btn.style.paddingBottom = 0;
            return btn;
        }

        private void RenderChainRows()
        {
            if (_chainBody == null) return;
            _chainBody.Clear();
            _chainVisibleRows.Clear();
            FlattenChain(_chainRoot);

            foreach (var node in _chainVisibleRows)
            {
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.style.paddingLeft = 6 + node.Depth * 16;
                row.style.paddingRight = 8;
                row.style.paddingTop = 5;
                row.style.paddingBottom = 5;
                row.style.marginBottom = 0;
                // T-GT01 UI полировка окон: единые полосы-группы вместо блоков разной темноты по глубине
                row.style.backgroundColor = new Color(1f, 1f, 1f, 0.03f);
                row.style.borderBottomWidth = 1;
                row.style.borderBottomColor = new Color(0.47f, 0.55f, 0.67f, 0.12f);

                if (node.Children.Count > 0)
                {
                    var captured = node;
                    var exp = MakeChainExpander(node.Expanded, () =>
                    {
                        captured.Expanded = !captured.Expanded;
                        RenderChainRows();
                    });
                    row.Add(exp);
                }
                else
                {
                    var spacer = new VisualElement { pickingMode = PickingMode.Ignore };
                    spacer.style.width = 34;
                    spacer.style.flexShrink = 0;
                    row.Add(spacer);
                }

                if (node.Item != null && node.Item.icon != null)
                {
                    var nodeIcon = new VisualElement { pickingMode = PickingMode.Ignore };
                    nodeIcon.AddToClassList("crafting-chain-icon");
                    nodeIcon.style.backgroundImage = new StyleBackground(node.Item.icon);
                    row.Add(nodeIcon);
                }

                var texts = new VisualElement();
                texts.style.flexDirection = FlexDirection.Column;
                texts.style.flexGrow = 1;
                texts.style.flexShrink = 1;
                texts.style.minWidth = 0;
                string titleText = $"{node.Item.itemName ?? node.Item.name} ×{node.NeedQty}";
                var titleLbl = new Label(titleText) { pickingMode = PickingMode.Position };
                titleLbl.style.color = new StyleColor(new Color(0.93f, 0.95f, 0.98f));
                titleLbl.style.fontSize = 12;
                titleLbl.style.whiteSpace = WhiteSpace.Normal;
                var capturedItem = node.Item;
                titleLbl.RegisterCallback<ClickEvent>(_ => OpenItemCard(capturedItem));
                // T-GT01 review UI: hover-tip предмета на строке дерева цепочки (клик - карточка)
                if (_tip != null) _tip.Hover(titleLbl, () => BuildItemTip(capturedItem, "Цепочка"), 0.35f);
                texts.Add(titleLbl);

                var sub = new Label { pickingMode = PickingMode.Ignore };
                sub.style.fontSize = 10;
                sub.style.whiteSpace = WhiteSpace.Normal;
                sub.style.flexShrink = 1;
                sub.style.minWidth = 0;
                if (node.IsCycle)
                {
                    sub.text = "цикл в цепочке";
                    sub.style.color = new StyleColor(new Color(0.88f, 0.54f, 0.45f));
                }
                else if (node.IsRaw)
                {
                    sub.text = $"сырьё • не хватает {node.NetNeed} (в наличии {node.ReceivedFromStock})";
                    sub.style.color = new StyleColor(new Color(0.90f, 0.74f, 0.49f));
                }
                else if (node.Recipe != null)
                {
                    bool known = IsKnownClientId(node.Recipe.RecipeId);
                    string station = RecipeStationNames().TryGetValue(node.Recipe.RecipeId, out var sn) ? sn : "—";
                    sub.text = node.Batches > 0
                        ? $"крафт ×{node.Batches} • {station} • ИНТ T{node.Recipe.RequiredIntelligenceTier}+ • {node.Recipe.CraftSeconds:0.#}с/шт" +
                          (known ? "" : " • нет знания") +
                          (node.ReceivedFromStock > 0 ? $" • из запасов {node.ReceivedFromStock}" : "")
                        : $"из запасов ({node.ReceivedFromStock})";
                    sub.style.color = known ? new StyleColor(new Color(0.47f, 0.82f, 0.58f)) : new StyleColor(new Color(0.88f, 0.54f, 0.45f));
                }
                else if (node.Truncated)
                {
                    sub.text = "глубже не раскрываем (лимит глубины)";
                }
                texts.Add(sub);
                row.Add(texts);

                // Выбор варианта ИЛИ-слота
                if (node.Slot.item != null && node.Slot.alternatives != null && node.Slot.alternatives.Length > 0)
                {
                    var accepted = AcceptedItemsOf(node.Slot);
                    if (accepted.Count > 1)
                    {
                        var capturedNode = node;
                        var varBtn = MakeChainSmallButton($"вариант: {node.Item.itemName ?? node.Item.name} >", () =>
                        {
                            int idx = accepted.IndexOf(capturedNode.Item);
                            var next = accepted[(idx + 1) % accepted.Count];
                            _chainVariantChoices[capturedNode.SlotKey] = next;
                            RebuildChain();
                        });
                        var allNames = new List<string>();
                        foreach (var def in accepted) allNames.Add(def.itemName ?? def.name);
                        varBtn.tooltip = "Можно любой вариант: " + string.Join(", ", allNames);
                        row.Add(varBtn);
                    }
                }

                // Выбор рецепта получения
                var byOut = RecipesByOutputIndex();
                if (node.Item != null && byOut.TryGetValue(node.Item, out var cands) && cands.Count > 1 && !node.IsCycle)
                {
                    var capturedNode2 = node;
                    var capturedCands = cands;
                    int curIdx = 0;
                    for (int i = 0; i < capturedCands.Count; i++)
                        if (capturedCands[i] == capturedNode2.Recipe) curIdx = i;
                    var recBtn = MakeChainSmallButton($"рецепт {curIdx + 1}/{capturedCands.Count} >", () =>
                    {
                        int idx = capturedCands.IndexOf(capturedNode2.Recipe);
                        var next = capturedCands[(idx + 1) % capturedCands.Count];
                        _chainRecipeChoices[capturedNode2.Item] = next.RecipeId;
                        RebuildChain();
                    });
                    var tips = new List<string>();
                    foreach (var c in capturedCands)
                    {
                        string st = RecipeStationNames().TryGetValue(c.RecipeId, out var sn3) ? sn3 : "—";
                        tips.Add($"{c.DisplayName ?? c.RecipeId} ({st}, ИНТ T{c.RequiredIntelligenceTier}+)");
                    }
                    recBtn.tooltip = string.Join("\n", tips);
                    row.Add(recBtn);
                }

                if (node.Recipe != null && node.Batches > 0 && _chainCurrentStationIds != null &&
                    node.Recipe.RecipeId != null && _chainCurrentStationIds.Contains(node.Recipe.RecipeId))
                {
                    var capturedRecipe = node.Recipe;
                    row.Add(MakeChainSmallButton("Здесь", () =>
                    {
                        CloseChain();
                        SelectRecipe(capturedRecipe.RecipeId);
                    }));
                }

                _chainBody.Add(row);
            }

            if (_chainVisibleRows.Count >= 400)
            {
                var cap = new Label("Дерево обрезано на 400 узлах — уменьшите количество цели или сверните ветки.") { pickingMode = PickingMode.Ignore };
                cap.AddToClassList("crafting-item-card-meta");
                _chainBody.Add(cap);
            }
        }

        private void RebuildChain()
        {
            if (_chainGoalItem == null || _chainBody == null) return;

            int qty = 1;
            if (_chainQtyField != null && int.TryParse(_chainQtyField.value, out var parsed))
                qty = Mathf.Clamp(parsed, 1, 999);

            if (_chainTitleLabel != null)
                _chainTitleLabel.text = $"Цепочка: {_chainGoalItem.itemName ?? _chainGoalItem.name} ×{qty}";

            _chainCurrentStationIds = new HashSet<string>();
            if (_currentConfig != null && _currentConfig.AllowedRecipes != null)
                foreach (var r in _currentConfig.AllowedRecipes)
                    if (r != null && !string.IsNullOrEmpty(r.RecipeId)) _chainCurrentStationIds.Add(r.RecipeId);

            _chainPool = new Dictionary<ItemData, int>();
            bool netting = _chainNettingToggle == null || _chainNettingToggle.value;
            if (netting)
            {
                var bagCache = BuildCountCache(false);
                var bufCache = BuildCountCache(true);
                var clientState = CraftingClientState.Instance;
                if (clientState != null)
                {
                    foreach (var kv in bagCache)
                    {
                        var def = clientState.GetItem(kv.Key);
                        if (def != null) _chainPool[def] = (_chainPool.TryGetValue(def, out var c) ? c : 0) + kv.Value;
                    }
                    foreach (var kv in bufCache)
                    {
                        var def = clientState.GetItem(kv.Key);
                        if (def != null) _chainPool[def] = (_chainPool.TryGetValue(def, out var c) ? c : 0) + kv.Value;
                    }
                }
            }

            _chainRoot = BuildChainNode(_chainGoalItem, qty, default, null, 0, new HashSet<ItemData>());
            RenderChainRows();

            if (_chainSummaryBox != null)
            {
                _chainSummaryBox.Clear();
                var raw = new Dictionary<ItemData, int>();
                var byStation = new Dictionary<string, List<string>>();
                float totalSeconds = 0f;
                CollectChainStats(_chainRoot, raw, byStation, ref totalSeconds);

                // T-GT01 UI полировка окон: сводка блоками с чипами вместо стены текста
                var head = new Label("Сводка плана") { pickingMode = PickingMode.Ignore };
                head.AddToClassList("crafting-summary-head");
                _chainSummaryBox.Add(head);

                var rawHead = new Label(raw.Count == 0 ? "Сырьё к добыче: ничего (всё закрыто запасами)" : $"Сырьё к добыче ({raw.Count}):") { pickingMode = PickingMode.Ignore };
                rawHead.AddToClassList("crafting-summary-subhead");
                _chainSummaryBox.Add(rawHead);
                if (raw.Count > 0)
                {
                    var chipsWrap = new VisualElement();
                    chipsWrap.style.flexDirection = FlexDirection.Row;
                    chipsWrap.style.flexWrap = Wrap.Wrap;
                    foreach (var kv in raw)
                    {
                        var def = kv.Key;
                        if (def == null) continue;
                        var chip = new VisualElement();
                        chip.AddToClassList("crafting-chain-chip");
                        chip.style.flexDirection = FlexDirection.Row;
                        chip.style.alignItems = Align.Center;
                        if (def.icon != null)
                        {
                            var ic = new VisualElement { pickingMode = PickingMode.Ignore };
                            ic.AddToClassList("crafting-chain-chip-icon");
                            ic.style.backgroundImage = new StyleBackground(def.icon);
                            chip.Add(ic);
                        }
                        chip.Add(new Label($"{def.itemName ?? def.name} ×{kv.Value}") { pickingMode = PickingMode.Ignore });
                        chipsWrap.Add(chip);
                    }
                    _chainSummaryBox.Add(chipsWrap);
                }

                var timeLbl = new Label($"~ времени крафта всего: {totalSeconds:0.#}с (без модулей/навыков)") { pickingMode = PickingMode.Ignore };
                timeLbl.AddToClassList("crafting-summary-line");
                _chainSummaryBox.Add(timeLbl);

                foreach (var kv in byStation)
                {
                    var stLbl = new Label($"{kv.Key}: {string.Join("; ", kv.Value)}") { pickingMode = PickingMode.Ignore };
                    stLbl.AddToClassList("crafting-summary-station");
                    _chainSummaryBox.Add(stLbl);
                }
            }
            RefreshChainStrip();
        }

        // ==========================================================
        // T-GT01 UI фаза1: hover-шина подсветки + билдеры tip-карточек
        // ==========================================================
        private void TrackHoverSubject(VisualElement el, ItemData item) => TrackHoverSubject(el, () => item);

        private void TrackHoverSubject(VisualElement el, Func<ItemData> getItem)
        {
            if (el == null || getItem == null) return;
            el.RegisterCallback<PointerEnterEvent>(_ => SetHoverSubject(getItem()));
            el.RegisterCallback<PointerLeaveEvent>(_ => SetHoverSubject(null));
        }

        private void SetHoverSubject(ItemData item)
        {
            if (_hoverSubjectItem == item) return;
            _hoverSubjectItem = item;
            ApplyHoverHighlights();
        }

        private void ApplyHoverHighlights()
        {
            foreach (var (row, ing) in _ingredientHoverRows)
            {
                bool hl = _hoverSubjectItem != null && AcceptedItemsOf(ing).Contains(_hoverSubjectItem);
                row.EnableInClassList("is-hl", hl);
                row.EnableInClassList("is-dim", _hoverSubjectItem != null && !hl);
            }
            foreach (var (chip, chipItem) in _bufferHoverChips)
            {
                bool hl = _hoverSubjectItem != null && chipItem == _hoverSubjectItem;
                chip.EnableInClassList("is-hl", hl);
                chip.EnableInClassList("is-dim", _hoverSubjectItem != null && !hl);
            }
            foreach (var (row, ing) in _haveHoverRows)
            {
                bool hl = _hoverSubjectItem != null && AcceptedItemsOf(ing).Contains(_hoverSubjectItem);
                row.EnableInClassList("is-hl", hl);
                row.EnableInClassList("is-dim", _hoverSubjectItem != null && !hl);
            }
        }

        private CraftingTipCard BuildItemTip(ItemData item, string sub)
        {
            if (item == null) return null;
            return CraftingTipCard.Make(item.itemName ?? item.name, sub, item.icon)
                .Row("Тип", item.itemType.ToString())
                .Row("Вес", $"{item.weightKg:0.##} кг")
                .Row("Стек", $"×{item.maxStack}")
                .Row("Цена", $"{item.basePrice} CR");
        }

        private CraftingTipCard BuildSlotTip(RecipeIngredient ing)
        {
            var primary = ing.item;
            if (primary == null) return null;
            var accepted = AcceptedItemsOf(ing);
            var card = CraftingTipCard.Make(primary.itemName ?? primary.name,
                $"Слот ×{ing.quantity}" + (accepted.Count > 1 ? $" • вариантов: {accepted.Count}" : ""), primary.icon);
            int buf = GetAcceptedBufferCount(ing);
            int bag = GetAcceptedBagCount(ing);
            card.Row("На столе", $"{Mathf.Min(buf, ing.quantity)}/{ing.quantity}");
            card.Row("В рюкзаке", bag.ToString());
            if (accepted.Count > 1)
            {
                int shown = 0;
                foreach (var def in accepted)
                {
                    if (def == primary || shown >= 5) continue;
                    shown++;
                    card.Row(def.itemName ?? def.name, $"буф {GetBufferCount(def)} • рюкзак {GetBagCount(def)}");
                }
            }
            if (buf >= ing.quantity) card.FootText("На столе достаточно", 0);
            else if (buf + bag >= ing.quantity) card.FootText("Можно загрузить из рюкзака", 0);
            else card.FootText($"Не хватает: {(primary.itemName ?? primary.name)} ×{ing.quantity - buf - bag}", 2);
            return card;
        }

        private CraftingTipCard BuildRecipeTip(RecipeData r)
        {
            if (r == null) return null;
            bool known = IsKnownClientId(r.RecipeId);
            GetLocalPlayerInt(out _, out int intTier);
            var outItem = (r.Outputs != null && r.Outputs.Length > 0) ? r.Outputs[0].item : null;
            string station = RecipeStationNames().TryGetValue(r.RecipeId, out var sn) ? sn : "—";
            var card = CraftingTipCard.Make(r.DisplayName ?? r.RecipeId, station, outItem != null ? outItem.icon : null);
            card.Row("ИНТ", $"T{r.RequiredIntelligenceTier}+ (у вас T{intTier})");
            card.Row("Время", $"{r.CraftSeconds:0.#}с");
            card.Row("Знание", known ? "известно" : "закрыто (нет знания)");
            bool allHave = true;
            if (r.Ingredients != null)
            {
                int shown = 0;
                foreach (var ing in r.Ingredients)
                {
                    if (ing.item == null) continue;
                    int have = GetAcceptedBufferCount(ing) + GetAcceptedBagCount(ing);
                    if (have < ing.quantity) allHave = false;
                    if (shown < 5)
                    {
                        card.Row($"Вход: {ing.item.itemName ?? ing.item.name}", $"{have}/{ing.quantity}");
                        shown++;
                    }
                }
            }
            if (!known) card.FootText("Сначала изучите знание этого чертежа", 1);
            else if (intTier < r.RequiredIntelligenceTier) card.FootText($"Нужен ИНТ T{r.RequiredIntelligenceTier}+", 2);
            else if (allHave) card.FootText("Можно собрать", 0);
            else card.FootText("Не хватает материалов", 2);
            return card;
        }

        private CraftingTipCard BuildBrowserRowTip(BrowserRow row)
        {
            if (row == null) return null;
            if (row.IsGroup)
            {
                var card = BuildItemTip(row.Output, "Выход");
                if (card != null)
                {
                    card.Row("Рецептов", row.VariantsCount.ToString());
                    card.Row("Известно", row.KnownInGroup.ToString());
                }
                return card;
            }
            return BuildRecipeTip(row.Recipe);
        }

        private CraftingTipCard BuildOutputTip()
        {
            var r = ResolveRecipe(_selectedRecipeKey);
            if (r == null || r.Outputs == null || r.Outputs.Length == 0) return null;
            var outItem = r.Outputs[0].item;
            var card = BuildItemTip(outItem, "Выход рецепта");
            if (card == null) return null;
            card.Row("Рецепт", r.DisplayName ?? r.RecipeId);
            if (RecipeStationNames().TryGetValue(r.RecipeId, out var sn)) card.Row("Станция", sn);
            return card;
        }

        private CraftingTipCard BuildIntTip()
        {
            GetLocalPlayerInt(out float effInt, out int intTier);
            var forecast = CraftingQualityEngine.CalculateForecast(effInt, intTier);
            var card = CraftingTipCard.Make("Интеллект", $"T{intTier} • effective {effInt:0.#}", null);
            card.Row("Чистый тир", $"T{intTier}");
            var r = ResolveRecipe(_selectedRecipeKey);
            if (r != null) card.Row("Для рецепта нужно", $"T{r.RequiredIntelligenceTier}+");
            card.Row("Скорость крафта", $"+{forecast.speedBonusPercent:0}%");
            card.Row("Качество", $"{forecast.minQuality}–{forecast.maxQuality}%");
            card.Row("Шанс легендарного", $"{forecast.chanceLegendaryPercent:0}%");
            if (r != null && intTier < r.RequiredIntelligenceTier)
                card.FootText($"Нужен тир {r.RequiredIntelligenceTier}+ для выбранного рецепта", 2);
            return card;
        }

        private CraftingTipCard BuildKnowledgeTip()
        {
            int total = _currentConfig != null && _currentConfig.AllowedRecipes != null ? _currentConfig.AllowedRecipes.Count : 0;
            int knownCount = 0;
            if (_currentConfig != null && _currentConfig.AllowedRecipes != null)
                foreach (var rr in _currentConfig.AllowedRecipes)
                    if (rr != null && IsKnownClientId(rr.RecipeId)) knownCount++;
            var card = CraftingTipCard.Make("Знания рецептов", _currentConfig != null ? _currentConfig.DisplayName : null, null);
            card.Row("На столе", $"{knownCount}/{total}");
            var r = ResolveRecipe(_selectedRecipeKey);
            if (r != null)
            {
                card.Row("Выбранный рецепт", IsKnownClientId(r.RecipeId) ? "известен" : "закрыт (нет знания)");
                if (!IsKnownClientId(r.RecipeId) && !string.IsNullOrEmpty(r.KnowledgeUnlockDescription))
                    card.FootText(r.KnowledgeUnlockDescription, 1);
            }
            return card;
        }

        private CraftingTipCard BuildStationTip()
        {
            if (_currentConfig == null) return null;
            int knownCount = 0;
            if (_currentConfig.AllowedRecipes != null)
                foreach (var rr in _currentConfig.AllowedRecipes)
                    if (rr != null && IsKnownClientId(rr.RecipeId)) knownCount++;
            return CraftingTipCard.Make(_currentConfig.DisplayName, GetStationTypeTitle(_currentConfig.StationType), _currentConfig.Icon)
                .Row("Скорость", $"×{_currentConfig.CraftSpeedMultiplier:0.##}")
                .Row("Рецептов", (_currentConfig.AllowedRecipes != null ? _currentConfig.AllowedRecipes.Count : 0).ToString())
                .Row("Известно", knownCount.ToString());
        }

        private CraftingTipCard BuildBufferChipTip(ItemData item, int qty, bool committed)
        {
            if (item == null) return null;
            var card = CraftingTipCard.Make(item.itemName ?? item.name, committed ? "В работе (committed)" : "На столе (буфер)", item.icon);
            card.Row("Количество", $"×{qty}");
            var recipe = ResolveRecipe(_selectedRecipeKey);
            string slotName = null;
            if (recipe != null && recipe.Ingredients != null)
            {
                foreach (var ing in recipe.Ingredients)
                {
                    if (ing.item != null && AcceptedItemsOf(ing).Contains(item))
                    {
                        slotName = $"{ing.item.itemName ?? ing.item.name} ×{ing.quantity}";
                        break;
                    }
                }
            }
            if (slotName != null) card.Row("Слот", slotName);
            else card.FootText("Лишний — не входит в выбранный рецепт", 2);
            return card;
        }

        // ==========================================================
        // T-GT01 UI фаза2: one-screen зоны (Имею / выходы / вариант / шаги / полоса цепочки)
        // ==========================================================
        private void BuildHavePanel(RecipeData recipe)
        {
            if (_haveContainer == null) return;
            _haveContainer.Clear();
            _haveHoverRows.Clear();
            if (recipe == null || recipe.Ingredients == null || recipe.Ingredients.Length == 0)
            {
                var empty = new Label("—") { pickingMode = PickingMode.Ignore };
                empty.AddToClassList("crafting-have-name");
                _haveContainer.Add(empty);
                return;
            }
            foreach (var ing in recipe.Ingredients)
            {
                if (ing.item == null || ing.quantity <= 0) continue;
                var row = new VisualElement();
                row.AddToClassList("crafting-have-row");

                int have = GetAcceptedBufferCount(ing) + GetAcceptedBagCount(ing);
                bool ok = have >= ing.quantity;
                var def = ing.item;
                if (def != null && def.icon != null)
                {
                    var haveIcon = new VisualElement { pickingMode = PickingMode.Ignore };
                    haveIcon.AddToClassList("crafting-have-icon");
                    haveIcon.style.backgroundImage = new StyleBackground(def.icon);
                    row.Add(haveIcon);
                }
                else if (def != null)
                {
                    var havePh = new VisualElement { pickingMode = PickingMode.Ignore };
                    havePh.AddToClassList("crafting-have-icon");
                    row.Add(havePh);
                }
                var nameLbl = new Label((def.itemName ?? def.name) + AltHintOf(ing)) { pickingMode = PickingMode.Position };
                nameLbl.AddToClassList("crafting-have-name");
                nameLbl.RegisterCallback<ClickEvent>(_ => OpenItemCard(def));
                row.Add(nameLbl);

                var qtyLbl = new Label($"{have}/{ing.quantity}") { pickingMode = PickingMode.Ignore };
                qtyLbl.AddToClassList("crafting-have-qty");
                qtyLbl.style.color = new StyleColor(ok ? new Color(0.47f, 0.82f, 0.58f) : new Color(0.88f, 0.54f, 0.45f));
                row.Add(qtyLbl);

                _haveHoverRows.Add((row, ing));
                if (_tip != null) _tip.Hover(row, () => BuildSlotTip(ing), 0.35f);
                TrackHoverSubject(row, ing.item);
                _haveContainer.Add(row);
            }
        }

        private void BuildOutputsRow(RecipeData recipe)
        {
            if (_outputsContainer == null) return;
            _outputsContainer.Clear();
            if (recipe == null || recipe.Outputs == null) return;
            foreach (var o in recipe.Outputs)
            {
                if (o.item == null) continue;
                var def = o.item;
                int qty = Mathf.Max(1, o.quantity);
                string chipText = (recipe.Outputs.Length == 1 && !string.IsNullOrEmpty(recipe.DisplayName))
                    ? recipe.DisplayName
                    : (def.itemName ?? def.name);
                var chip = new Button(() => OpenItemCard(def)) { text = $"{chipText} ×{qty}" };
                chip.AddToClassList("crafting-output-chip");
                // T-GT01 review UI: иконка выхода в чипе шапки (в tip она уже была)
                if (def.icon != null)
                {
                    chip.style.flexDirection = FlexDirection.Row;
                    chip.style.alignItems = Align.Center;
                    var chipIc = new VisualElement { pickingMode = PickingMode.Ignore };
                    chipIc.AddToClassList("crafting-chain-chip-icon");
                    chipIc.style.backgroundImage = new StyleBackground(def.icon);
                    chip.Add(chipIc);
                }
                if (_tip != null) _tip.Hover(chip, () => BuildItemTip(def, $"Выход ×{qty}"), 0.35f);
                _outputsContainer.Add(chip);
            }
        }

        private void BuildVariantBar(RecipeData recipe)
        {
            if (_variantBarContainer == null) return;
            _variantBarContainer.Clear();
            _variantBarContainer.style.display = DisplayStyle.None;
            if (recipe == null || _currentConfig == null || _currentConfig.AllowedRecipes == null ||
                recipe.Outputs == null || recipe.Outputs.Length == 0) return;
            var outItem = recipe.Outputs[0].item;
            if (outItem == null) return;

            var variants = new List<RecipeData>();
            int idx = -1;
            foreach (var r in _currentConfig.AllowedRecipes)
            {
                if (r == null || r.Outputs == null || r.Outputs.Length == 0) continue;
                if (r.Outputs[0].item != outItem) continue;
                if (r.RecipeId == recipe.RecipeId) idx = variants.Count;
                variants.Add(r);
            }
            if (variants.Count <= 1 || idx < 0) return;

            _variantBarContainer.style.display = DisplayStyle.Flex;
            var lbl = new Label($"Вариант {idx + 1}/{variants.Count}") { pickingMode = PickingMode.Ignore };
            lbl.style.color = new StyleColor(new Color(0.90f, 0.74f, 0.49f));
            lbl.style.fontSize = 11;
            lbl.style.marginRight = 6;
            _variantBarContainer.Add(lbl);

            int curIdx = idx;
            var prevBtn = new Button(() => { if (curIdx > 0) SelectRecipe(variants[curIdx - 1].RecipeId); }) { text = "<" };
            prevBtn.AddToClassList("crafting-mini-action-btn");
            prevBtn.tooltip = "Предыдущий вариант рецепта";
            prevBtn.SetEnabled(curIdx > 0);
            _variantBarContainer.Add(prevBtn);
            var nextBtn = new Button(() => { if (curIdx < variants.Count - 1) SelectRecipe(variants[curIdx + 1].RecipeId); }) { text = ">" };
            nextBtn.AddToClassList("crafting-mini-action-btn");
            nextBtn.tooltip = "Следующий вариант рецепта";
            nextBtn.SetEnabled(curIdx < variants.Count - 1);
            _variantBarContainer.Add(nextBtn);

            var info = new Label($"ИНТ T{recipe.RequiredIntelligenceTier}+ • {recipe.CraftSeconds:0.#}с") { pickingMode = PickingMode.Ignore };
            info.style.color = new StyleColor(new Color(0.70f, 0.76f, 0.85f));
            info.style.fontSize = 11;
            info.style.marginLeft = 6;
            _variantBarContainer.Add(info);
        }

        private void CollectStepNodes(ChainNode node, List<ChainNode> acc)
        {
            if (node == null) return;
            if (node.Recipe != null && node.Batches > 0) acc.Add(node);
            foreach (var child in node.Children) CollectStepNodes(child, acc);
        }

        private void RefreshChainStrip()
        {
            if (_chainStepsRow == null) return;
            _chainStepsRow.Clear();
            if (_stationStepsContainer != null) _stationStepsContainer.Clear();

            if (_chainRoot == null)
            {
                if (_chainRawLabel != null) _chainRawLabel.text = "не построена — откройте цепочку у предмета";
                if (_stationStepsContainer != null)
                {
                    var none = new Label("Нет плана цепочки") { pickingMode = PickingMode.Ignore };
                    none.AddToClassList("crafting-have-name");
                    _stationStepsContainer.Add(none);
                }
                return;
            }

            RecipeStationNames();
            var steps = new List<ChainNode>();
            CollectStepNodes(_chainRoot, steps);

            var currentStationName = _currentConfig != null ? _currentConfig.DisplayName : null;
            bool anyHere = false;
            int shown = 0;
            foreach (var node in steps)
            {
                if (shown >= 40) break;
                shown++;
                string rid = node.Recipe.RecipeId;
                string stationName = _recipeStationNames != null && _recipeStationNames.TryGetValue(rid, out var sn) ? sn : "—";
                string code = _recipeStationTypes != null && _recipeStationTypes.TryGetValue(rid, out var st) ? StationGlyphCode(st) : "?";
                var capturedNode = node;
                System.Action selectStep = () =>
                {
                    if (_chainCurrentStationIds != null && _chainCurrentStationIds.Contains(rid))
                    {
                        CloseChain();
                        SelectRecipe(rid);
                    }
                    else OpenItemCard(capturedNode.Item);
                };
                var chip = new Button(selectStep) { text = $"{code} {node.Item.itemName ?? node.Item.name} ×{node.Batches}" };
                chip.AddToClassList("crafting-chain-step");
                if (_recipeStationTypes != null && _recipeStationTypes.TryGetValue(rid, out var st2))
                    chip.AddToClassList(StationIdentityClass(st2));
                // T-GT01 UI полировка окон: иконка шага в чипе полосы цепочки
                if (node.Item != null && node.Item.icon != null)
                {
                    chip.style.flexDirection = FlexDirection.Row;
                    chip.style.alignItems = Align.Center;
                    var chipIc = new VisualElement { pickingMode = PickingMode.Ignore };
                    chipIc.AddToClassList("crafting-chain-chip-icon");
                    chipIc.style.backgroundImage = new StyleBackground(node.Item.icon);
                    chip.Add(chipIc);
                }
                if (_tip != null) _tip.Hover(chip, () => BuildRecipeTip(capturedNode.Recipe), 0.35f);
                _chainStepsRow.Add(chip);

                if (_stationStepsContainer != null && currentStationName != null && stationName == currentStationName)
                {
                    anyHere = true;
                    var stepBtn = new Button(selectStep) { text = $"{node.Item.itemName ?? node.Item.name} ×{node.Batches}" };
                    stepBtn.AddToClassList("crafting-chain-step");
                    stepBtn.style.marginBottom = 3;
                    if (node.Item != null && node.Item.icon != null)
                    {
                        stepBtn.style.flexDirection = FlexDirection.Row;
                        stepBtn.style.alignItems = Align.Center;
                        var stepIc = new VisualElement { pickingMode = PickingMode.Ignore };
                        stepIc.AddToClassList("crafting-chain-chip-icon");
                        stepIc.style.backgroundImage = new StyleBackground(node.Item.icon);
                        stepBtn.Add(stepIc);
                    }
                    if (_tip != null) _tip.Hover(stepBtn, () => BuildRecipeTip(capturedNode.Recipe), 0.35f);
                    _stationStepsContainer.Add(stepBtn);
                }
            }

            if (_stationStepsContainer != null && !anyHere)
            {
                var none = new Label("Шагов для этой станции в плане нет") { pickingMode = PickingMode.Ignore };
                none.AddToClassList("crafting-have-name");
                _stationStepsContainer.Add(none);
            }

            if (_chainRawLabel != null)
            {
                var raw = new Dictionary<ItemData, int>();
                var byStation = new Dictionary<string, List<string>>();
                float tsec = 0f;
                CollectChainStats(_chainRoot, raw, byStation, ref tsec);
                if (raw.Count == 0)
                {
                    _chainRawLabel.text = "сырьё: всё в запасах";
                }
                else
                {
                    var parts = new List<string>();
                    foreach (var kv in raw)
                    {
                        if (parts.Count >= 6) break;
                        parts.Add($"{kv.Key.itemName ?? kv.Key.name} ×{kv.Value}");
                    }
                    _chainRawLabel.text = "сырьё: " + string.Join(", ", parts) + (raw.Count > 6 ? $" +{raw.Count - 6}…" : "");
                }
            }
        }

        private void BuildRecipeList()
        {
            RefreshHeaderBadgesAndForecast();
            // T-GT01 UI фаза1: браузер вместо плоского списка (legacy-путь ниже сохранён для отката)
            BuildRecipeBrowserList();
            return;
        }

        private void SelectRecipe(string recipeId)
        {
            _selectedRecipeKey = recipeId;
            BuildRecipeList();
            var recipe = ResolveRecipe(_selectedRecipeKey);
            if (recipe != null)
                BuildIngredientsPanel(recipe);
            var snap = CraftingClientState.Instance != null
                ? CraftingClientState.Instance.GetSnapshot(_currentStationNetId)
                : default;
            UpdateButtonsVisibility((CraftingJobState)snap.jobState);
            RefreshIdleFooterStatusForSelectedRecipe(recipe, (CraftingJobState)snap.jobState);
        }

        private RecipeData ResolveRecipe(string recipeId)
        {
            if (string.IsNullOrEmpty(recipeId)) return null;
            var r = RecipeClientRegistry.GetRecipe(recipeId);
            if (r != null) return r;
            if (CraftingClientState.Instance != null)
            {
                r = CraftingClientState.Instance.GetRecipe(recipeId);
                if (r != null) return r;
            }
            if (_currentConfig != null && _currentConfig.AllowedRecipes != null)
            {
                for (int i = 0; i < _currentConfig.AllowedRecipes.Count; i++)
                {
                    var cand = _currentConfig.AllowedRecipes[i];
                    if (cand != null && cand.RecipeId == recipeId) return cand;
                }
            }
            return CraftingWorld.GetRecipe(recipeId);
        }

        private int GetBagCount(ItemData item)
        {
            if (item == null || CraftingClientState.Instance == null) return 0;
            int itemId = CraftingClientState.Instance.GetItemId(item);
            if (itemId <= 0) return 0;
            var invClient = InventoryClientState.Instance;
            if (invClient != null && invClient.CurrentSnapshot.HasValue && invClient.CurrentSnapshot.Value.items != null)
            {
                int count = 0;
                var items = invClient.CurrentSnapshot.Value.items;
                for (int i = 0; i < items.Length; i++)
                {
                    if (items[i].itemId == itemId)
                        count += Mathf.Max(1, items[i].quantity);
                }
                return count;
            }
            if (InventoryWorld.Instance != null && Unity.Netcode.NetworkManager.Singleton != null)
            {
                return InventoryWorld.Instance.CountOf(Unity.Netcode.NetworkManager.Singleton.LocalClientId, itemId);
            }
            return 0;
        }

        private int GetBufferCount(ItemData item)
        {
            if (item == null || CraftingClientState.Instance == null || _currentStationNetId == 0) return 0;
            int itemId = CraftingClientState.Instance.GetItemId(item);
            if (itemId <= 0) return 0;
            var snap = CraftingClientState.Instance.GetSnapshot(_currentStationNetId);
            if (snap.buffer == null) return 0;
            int count = 0;
            for (int i = 0; i < snap.buffer.Length; i++)
            {
                if (snap.buffer[i].itemId == itemId)
                    count += snap.buffer[i].quantity;
            }
            return count;
        }

        // T-GT01 (§9): ИЛИ-слоты — принятые варианты и суммы по ним
        private static List<ItemData> AcceptedItemsOf(RecipeIngredient ing)
        {
            var list = new List<ItemData>();
            if (ing.item != null) list.Add(ing.item);
            if (ing.alternatives != null)
                foreach (var a in ing.alternatives)
                    if (a != null && !list.Contains(a)) list.Add(a);
            return list;
        }

        private static string AltHintOf(RecipeIngredient ing)
        {
            if (ing.alternatives == null || ing.alternatives.Length == 0) return "";
            var names = new List<string>();
            foreach (var a in ing.alternatives)
                if (a != null) names.Add(!string.IsNullOrEmpty(a.itemName) ? a.itemName : a.name);
            return names.Count > 0 ? $" — или: {string.Join(", ", names)}" : "";
        }

        // T-GT01: знание рецепта на клиенте = серверный KnownRecipeIds ИЛИ админ-сессия F12
        private static bool IsKnownClientId(string recipeId)
        {
            if (string.IsNullOrEmpty(recipeId)) return false;
            if (ProjectC.Admin.AdminRuntimeWindow.OpenAllRecipes) return true;
            // T-CB20/K06: тип None виден всегда без знания (зеркало серверного гейта).
            var recipeDef = CraftingWorld.GetRecipe(recipeId);
            if (recipeDef != null && recipeDef.KnowledgeUnlockType == RecipeKnowledgeUnlockType.None) return true;
            var ks = RecipeKnowledgeClientState.Instance?.KnownRecipeIds;
            return ks != null && ks.Contains(recipeId);
        }

        private int GetAcceptedBagCount(RecipeIngredient ing)
        {
            int sum = 0;
            foreach (var def in AcceptedItemsOf(ing)) sum += GetBagCount(def);
            return sum;
        }

        private int GetAcceptedBufferCount(RecipeIngredient ing)
        {
            int sum = 0;
            foreach (var def in AcceptedItemsOf(ing)) sum += GetBufferCount(def);
            return sum;
        }

        // Лучший вариант для кнопок +1/▸: максимум в рюкзаке, при равенстве — основной предмет слота
        private ItemData PickBestBagVariant(RecipeIngredient ing)
        {
            ItemData best = null;
            int bestCount = -1;
            foreach (var def in AcceptedItemsOf(ing))
            {
                int c = GetBagCount(def);
                if (c > bestCount) { best = def; bestCount = c; }
            }
            return best;
        }

        private bool CanCraftFromBagOrBuffer(RecipeData recipe)
        {
            if (recipe == null || recipe.Ingredients == null) return false;
            for (int i = 0; i < recipe.Ingredients.Length; i++)
            {
                var ing = recipe.Ingredients[i];
                if (ing.item == null) continue;
                int totalHave = GetAcceptedBagCount(ing) + GetAcceptedBufferCount(ing);
                if (totalHave < ing.quantity) return false;
            }
            return true;
        }

        private void InspectRecipeIngredients(
            RecipeData recipe,
            out bool allOnTable,
            out bool canCraftWithBag,
            out bool canPullAnyFromBag,
            out bool hasExtraItemsOnTable,
            out string missingText)
        {
            allOnTable = false;
            canCraftWithBag = false;
            canPullAnyFromBag = false;
            hasExtraItemsOnTable = false;
            missingText = "";

            if (recipe == null || recipe.Ingredients == null || recipe.Ingredients.Length == 0)
                return;

            allOnTable = true;
            canCraftWithBag = true;
            var missingParts = new List<string>();
            var requiredByItemId = new Dictionary<int, int>();

            for (int i = 0; i < recipe.Ingredients.Length; i++)
            {
                var ing = recipe.Ingredients[i];
                if (ing.item == null || ing.quantity <= 0) continue;

                // T-GT01: потребность по каждому принятому варианту слота (для UI-подсказки о лишнем на столе)
                foreach (var def in AcceptedItemsOf(ing))
                {
                    int aid = CraftingClientState.Instance != null ? CraftingClientState.Instance.GetItemId(def) : -1;
                    if (aid > 0)
                    {
                        requiredByItemId.TryGetValue(aid, out int prevReq);
                        requiredByItemId[aid] = prevReq + ing.quantity;
                    }
                }

                int inBuf = GetAcceptedBufferCount(ing);
                int inBag = GetAcceptedBagCount(ing);
                int totalHave = inBuf + inBag;
                int neededOnTable = Mathf.Max(0, ing.quantity - inBuf);

                if (neededOnTable > 0)
                {
                    allOnTable = false;
                    if (inBag > 0)
                        canPullAnyFromBag = true;
                }

                if (totalHave < ing.quantity)
                {
                    canCraftWithBag = false;
                    string itemName = !string.IsNullOrEmpty(ing.item.itemName) ? ing.item.itemName : ing.item.name;
                    missingParts.Add($"{itemName}{AltHintOf(ing)} ({totalHave}/{ing.quantity})");
                }
            }

            if (CraftingClientState.Instance != null && _currentStationNetId != 0)
            {
                var snap = CraftingClientState.Instance.GetSnapshot(_currentStationNetId);
                if (snap.buffer != null)
                {
                    for (int i = 0; i < snap.buffer.Length; i++)
                    {
                        var b = snap.buffer[i];
                        if (!requiredByItemId.TryGetValue(b.itemId, out int reqQty) || b.quantity > reqQty)
                        {
                            hasExtraItemsOnTable = true;
                            allOnTable = false;
                            break;
                        }
                    }
                }
            }

            missingText = string.Join(", ", missingParts);
        }

        private void SetFooterMessage(string text, bool isError)
        {
            if (_messageLabel == null) return;
            _messageLabel.text = text ?? "";
            _messageLabel.style.color = isError
                ? new StyleColor(new Color(0.95f, 0.48f, 0.42f))
                : new StyleColor(new Color(0.90f, 0.74f, 0.49f));
        }

        private void RefreshIdleFooterStatusForSelectedRecipe(RecipeData recipe, CraftingJobState state)
        {
            if (state == CraftingJobState.InProgress || state == CraftingJobState.Completed)
                return;

            if (recipe == null)
            {
                SetFooterMessage("Выберите чертёж слева, чтобы увидеть требуемые компоненты", false);
                return;
            }

            var known = RecipeKnowledgeClientState.Instance?.KnownRecipeIds;
            bool isKnown = IsKnownClientId(recipe.RecipeId);
            if (!isKnown)
            {
                SetFooterMessage($"Чертёж «{recipe.DisplayName}» не изучен — сначала откройте это знание", true);
                return;
            }

            GetLocalPlayerInt(out _, out int intTier);
            if (intTier < recipe.RequiredIntelligenceTier)
            {
                SetFooterMessage($"Недостаточный Интеллект для «{recipe.DisplayName}»: нужен Тир {recipe.RequiredIntelligenceTier}+ (сейчас T{intTier})", true);
                return;
            }

            InspectRecipeIngredients(recipe, out bool allOnTable, out bool canCraftWithBag, out _, out bool hasExtraItemsOnTable, out string missingText);
            if (hasExtraItemsOnTable)
            {
                SetFooterMessage("На столе лежат лишние предметы от другого рецепта — нажмите «Вернуть в рюкзак»", true);
                return;
            }
            if (!canCraftWithBag)
            {
                SetFooterMessage($"Не хватает ингредиентов для «{recipe.DisplayName}»: {missingText}", true);
                return;
            }
            if (allOnTable)
            {
                SetFooterMessage($"Все компоненты для «{recipe.DisplayName}» на столе — нажмите «Начать сборку»", false);
            }
            else
            {
                SetFooterMessage($"Компоненты для «{recipe.DisplayName}» есть в рюкзаке — нажмите «Загрузить всё» или «Начать сборку»", false);
            }
        }

        private void BuildIngredientsPanel(RecipeData recipe)
        {
            if (_ingredientsContainer == null || _recipeTitleLabel == null) return;
            _ingredientsContainer.Clear();
            _ingredientHoverRows.Clear();
            BuildHavePanel(recipe);
            BuildOutputsRow(recipe);
            BuildVariantBar(recipe);
            RefreshChainStrip();

            var known = RecipeKnowledgeClientState.Instance?.KnownRecipeIds;
            bool isKnown = IsKnownClientId(recipe.RecipeId);
            GetLocalPlayerInt(out float effInt, out int intTier);
            var forecast = CraftingQualityEngine.CalculateForecast(effInt, intTier);
            InspectRecipeIngredients(recipe, out bool allOnTable, out bool canCraftWithBag, out bool canPullAnyFromBag, out bool hasExtraItemsOnTable, out string missingText);

            _recipeTitleLabel.text = isKnown ? recipe.DisplayName : $"{recipe.DisplayName} — нет знания";
            _recipeDescLabel.text = recipe.Description ?? "";

            var outItem = (recipe.Outputs != null && recipe.Outputs.Length > 0) ? recipe.Outputs[0].item : null;
            Sprite iconSprite = recipe.Icon != null ? recipe.Icon : (outItem != null ? outItem.icon : null);
            if (_recipeIcon != null)
            {
                _recipeIcon.style.backgroundImage = iconSprite != null ? new StyleBackground(iconSprite) : null;
            }

            if (_recipeMetaLabel != null)
            {
                float speedMult = _currentConfig != null ? Mathf.Max(0.1f, _currentConfig.CraftSpeedMultiplier) : 1f;
                float intSpeed = 1f + Mathf.Clamp((effInt - 10f) * 0.01f, 0f, 1f);
                float adjSec = Mathf.Max(0.5f, recipe.CraftSeconds / (speedMult * intSpeed));
                string slotStr = outItem != null && outItem.equipSlot != EquipSlot.None ? $"Слот: {outItem.equipSlot} • " : "";
                string intReq = recipe.RequiredIntelligenceTier > 0 ? $"Требуется ИНТ Тир {recipe.RequiredIntelligenceTier}+" : "Доступно с ИНТ Тир 0+";
                _recipeMetaLabel.text = $"{slotStr}Время: {adjSec:0.#}с (база {recipe.CraftSeconds:0.#}с) • {intReq}";
            }

            if (_recipeStatsPreviewLabel != null)
            {
                _recipeStatsPreviewLabel.text = BuildOutputItemStatsPreview(outItem, forecast);
                // T-CRAFT-UI02: статы изделия — под кнопкой ⓘ, чтобы карточка не съедала высоту
                _recipeStatsPreviewLabel.style.display =
                    _detailsOpen && !string.IsNullOrEmpty(_recipeStatsPreviewLabel.text)
                        ? DisplayStyle.Flex : DisplayStyle.None;
            }

            if (_recipeUnlockHintLabel != null)
            {
                if (!isKnown)
                {
                    _recipeUnlockHintLabel.text = !string.IsNullOrEmpty(recipe.KnowledgeUnlockDescription)
                        ? $"📖 Как получить знание: {recipe.KnowledgeUnlockDescription}"
                        : "📖 Как получить знание: обратитесь к Мастеру Игнатию рядом с Мирой, выполните квест или найдите чертёж.";
                    _recipeUnlockHintLabel.style.color = new StyleColor(new Color(0.90f, 0.62f, 0.38f));
                }
                else if (intTier < recipe.RequiredIntelligenceTier)
                {
                    _recipeUnlockHintLabel.text = $"Для сборки этого чертежа требуется Интеллект Тир {recipe.RequiredIntelligenceTier}+ (сейчас T{intTier}).";
                    _recipeUnlockHintLabel.style.color = new StyleColor(new Color(0.95f, 0.48f, 0.42f));
                }
                else if (hasExtraItemsOnTable)
                {
                    _recipeUnlockHintLabel.text = "На столе лежат лишние предметы от другого рецепта — нажмите «Вернуть в рюкзак».";
                    _recipeUnlockHintLabel.style.color = new StyleColor(new Color(0.95f, 0.56f, 0.42f));
                }
                else if (!canCraftWithBag)
                {
                    _recipeUnlockHintLabel.text = $"Не хватает ингредиентов: {missingText}";
                    _recipeUnlockHintLabel.style.color = new StyleColor(new Color(0.95f, 0.48f, 0.42f));
                }
                else if (allOnTable)
                {
                    _recipeUnlockHintLabel.text = "Все требуемые компоненты загружены на стол — готово к сборке.";
                    _recipeUnlockHintLabel.style.color = new StyleColor(new Color(0.47f, 0.82f, 0.58f));
                }
                else
                {
                    _recipeUnlockHintLabel.text = "Все компоненты есть в рюкзаке — нажмите «Загрузить всё по рецепту» или «Начать сборку».";
                    _recipeUnlockHintLabel.style.color = new StyleColor(new Color(0.90f, 0.74f, 0.49f));
                }
                // T-CN01 K4: при «нет знания» — переход в навигатор за подсказкой, где брать чертёж/стол
                if (_unlockNavBtn != null)
                {
                    bool showNav = !isKnown;
                    _unlockNavBtn.style.display = showNav ? DisplayStyle.Flex : DisplayStyle.None;
                    if (showNav && outItem != null) _unlockNavFocusName = outItem.itemName ?? outItem.name;
                }
            }

            if (_fillAllBtn != null)
                _fillAllBtn.SetEnabled(isKnown && canPullAnyFromBag);

            // T-CRAFT-UI02: чек-лист компонентов — статус, полоса заполнения, счётчики и +1/+N
            int totalIngredients = 0;
            int readyIngredients = 0;
            foreach (var ing in recipe.Ingredients)
            {
                if (ing.item == null) continue;
                totalIngredients++;

                var row = new VisualElement();
                row.AddToClassList("crafting-ingredient-row");

                int inBuf = GetAcceptedBufferCount(ing);
                int inBag = GetAcceptedBagCount(ing);
                int needed = Mathf.Max(0, ing.quantity - inBuf);
                bool onTable = inBuf >= ing.quantity;
                bool canLoad = !onTable && inBuf + inBag >= ing.quantity;
                if (onTable) readyIngredients++;

                var fill = new VisualElement { pickingMode = PickingMode.Ignore };
                fill.AddToClassList("crafting-ingredient-fill");
                if (onTable) fill.AddToClassList("crafting-ingredient-fill-done");
                fill.style.width = Length.Percent(ing.quantity > 0
                    ? Mathf.Clamp01((float)inBuf / ing.quantity) * 100f
                    : 0f);
                row.Add(fill);

                // T-GT01 UI полировка: иконка предмета в строке слота (раньше был только статус-глиф)
                if (ing.item != null && ing.item.icon != null)
                {
                    var ingIcon = new VisualElement { pickingMode = PickingMode.Ignore };
                    ingIcon.AddToClassList("crafting-ingredient-icon");
                    ingIcon.style.backgroundImage = new StyleBackground(ing.item.icon);
                    row.Add(ingIcon);
                }
                else
                {
                    // T-GT01 review UI: плейсхолдер места иконки — строки не «прыгают» при пустом спрайте
                    var ingPh = new VisualElement { pickingMode = PickingMode.Ignore };
                    ingPh.AddToClassList("crafting-ingredient-icon");
                    row.Add(ingPh);
                }

                var stateLbl = new Label(onTable ? "✓" : (canLoad ? "~" : "×")) { pickingMode = PickingMode.Ignore };
                stateLbl.style.fontSize = 14;
                stateLbl.style.unityFontStyleAndWeight = FontStyle.Bold;
                stateLbl.AddToClassList("crafting-ingredient-state");
                stateLbl.AddToClassList(onTable
                    ? "crafting-ingredient-state-ok"
                    : (canLoad ? "crafting-ingredient-state-part" : "crafting-ingredient-state-bad"));
                row.Add(stateLbl);

                // T-GT01: сразу видно варианты ИЛИ
                var nameLbl = new Label { text = (ing.item.itemName ?? ing.item.name) + AltHintOf(ing), pickingMode = PickingMode.Position };
                nameLbl.AddToClassList("crafting-ingredient-name");
                var nameDef = ing.item;
                nameLbl.RegisterCallback<ClickEvent>(_ => OpenItemCard(nameDef));
                row.Add(nameLbl);

                var qtyLbl = new Label { text = $"{inBuf}/{ing.quantity}", pickingMode = PickingMode.Ignore };
                qtyLbl.AddToClassList("crafting-ingredient-qty");
                qtyLbl.style.color = onTable
                    ? new StyleColor(new Color(0.47f, 0.82f, 0.58f))
                    : (canLoad ? new StyleColor(new Color(0.90f, 0.74f, 0.49f)) : new StyleColor(new Color(0.88f, 0.50f, 0.45f)));
                row.Add(qtyLbl);

                var bagLbl = new Label { text = $"{inBag}", pickingMode = PickingMode.Ignore };
                bagLbl.AddToClassList("crafting-ingredient-sub");
                row.Add(bagLbl);

                // T-GT01 UI фаза1: alternatives показывает CraftingTip слота (BuildSlotTip), не нативный tooltip

                // T-GT01: кнопки кладут лучший доступный вариант слота (пересчёт в момент клика)
                var plusBtn = new Button(() => { var v = PickBestBagVariant(ing); if (v != null) OnAddIngredientClicked(v, 1); }) { text = "+1" };
                plusBtn.AddToClassList("crafting-step-btn");
                plusBtn.SetEnabled(inBag >= 1 && needed > 0);
                row.Add(plusBtn);

                var allBtn = new Button(() => { var v = PickBestBagVariant(ing); if (v != null) OnAddIngredientClicked(v, Mathf.Min(GetBagCount(v), Mathf.Max(1, needed))); })
                {
                    text = needed > 0 ? $"+{needed}" : "✓"
                };
                allBtn.AddToClassList("crafting-step-btn");
                allBtn.AddToClassList("crafting-step-btn-strong");
                allBtn.SetEnabled(inBag > 0 && needed > 0);
                row.Add(allBtn);

                _ingredientHoverRows.Add((row, ing));
                if (_tip != null) _tip.Hover(row, () => BuildSlotTip(ing), 0.35f);
                TrackHoverSubject(row, ing.item);
                _ingredientsContainer.Add(row);
            }

            if (_ingredientsTitle != null)
            {
                _ingredientsTitle.text = totalIngredients > 0
                    ? $"Компоненты {readyIngredients}/{totalIngredients}"
                    : "Компоненты";
            }
        }

        private static string BuildOutputItemStatsPreview(ItemData outItem, CraftingIntQualityForecast forecast)
        {
            if (outItem == null) return "";
            string randomTail = $"🎲 При сборке (ИНТ {forecast.effectiveInt:0}): случайная редкость, качество {forecast.minQuality}–{forecast.maxQuality}% и {forecast.minAffixes}–{forecast.maxAffixes} случайных бонуса.";
            if (outItem is WeaponItemData w)
            {
                return $"Базовые статы оружия: Куб {w.damageDice} + {w.baseDamage} урон ({w.damageType}) • Крит +{w.critModifier}% • Дальность {(w.handling == WeaponHandling.Thrown ? w.throwRange : w.range):0.#}м\n{randomTail}";
            }
            if (outItem is ClothingItemData c)
            {
                return $"🛡 Базовые статы брони ({c.slot}): Защита +{c.armorDefense} • СИЛ +{c.strengthBonus:0.#} • ЛОВ +{c.dexterityBonus:0.#} • ИНТ +{c.intelligenceBonus:0.#}\n{randomTail}";
            }
            if (outItem is ModuleItemData m)
            {
                return $"⚙ Базовые статы импланта ({m.slot}): ИНТ +{m.intelligenceBonus:0.#} • ЛОВ +{m.dexterityBonus:0.#} • Скор. крафта +{m.craftingSpeedMultiplier * 100f:0}% • Дальность +{m.sensorRangeBonus:0.#}м\n{randomTail}";
            }
            return $"Предмет ({outItem.itemType}): Вес {outItem.weightKg:0.##} кг • Базовая ценность {outItem.basePrice} CR\n{randomTail}";
        }

        private void OnFillAllIngredientsClicked()
        {
            if (string.IsNullOrEmpty(_selectedRecipeKey) || _currentStationNetId == 0) return;
            var recipe = ResolveRecipe(_selectedRecipeKey);
            if (recipe == null || recipe.Ingredients == null) return;

            InspectRecipeIngredients(recipe, out bool allOnTable, out bool canCraftWithBag, out _, out _, out string missingText);
            int sent = 0;
            for (int i = 0; i < recipe.Ingredients.Length; i++)
            {
                var ing = recipe.Ingredients[i];
                if (ing.item == null) continue;
                int inBuf = GetAcceptedBufferCount(ing);
                int needed = ing.quantity - inBuf;
                if (needed <= 0) continue;
                // T-GT01: добираем по любому доступному варианту слота, основной первым
                int remainingNeed = needed;
                foreach (var variant in AcceptedItemsOf(ing))
                {
                    if (remainingNeed <= 0) break;
                    int take = Mathf.Min(remainingNeed, GetBagCount(variant));
                    if (take > 0)
                    {
                        OnAddIngredientClicked(variant, take);
                        sent++;
                        remainingNeed -= take;
                    }
                }
            }
            if (sent == 0 && _messageLabel != null)
            {
                if (allOnTable)
                    SetFooterMessage("Все необходимые компоненты уже лежат на столе", false);
                else if (!canCraftWithBag)
                    SetFooterMessage($"Не хватает ингредиентов в рюкзаке: {missingText}", true);
                else
                    SetFooterMessage("Все доступные компоненты уже на столе", false);
            }
        }

        private void OnAddIngredientClicked(ProjectC.Items.ItemData item, int qty)
        {
            if (item == null || qty <= 0) return;
            // T3: используем CraftingClientState для получения itemId (InventoryWorld на клиенте)
            if (CraftingClientState.Instance == null) return;
            int itemId = CraftingClientState.Instance.GetItemId(item);
            if (itemId < 0) return;
            if (_currentStationNetId == 0) return;
            CraftingClientState.Instance?.RequestAddIngredient(_currentStationNetId, itemId, qty);
            if (_messageLabel != null) _messageLabel.text = $"Загружено на стол: {item.itemName ?? item.name} ×{qty}";
        }

        private void BuildBufferPanel(CraftingSnapshotDto snap)
        {
            if (_bufferGrid == null) return;
            _bufferGrid.Clear();
            _bufferHoverChips.Clear();
            int chipCount = 0;
            if (snap.buffer != null)
            {
                for (int i = 0; i < snap.buffer.Length; i++)
                {
                    var b = snap.buffer[i];
                    // T3: используем CraftingClientState (InventoryWorld через него)
                    var item = CraftingClientState.Instance?.GetItem(b.itemId);
                    AddBufferChip(item, b.quantity, false, chipCount);
                    chipCount++;
                }
            }
            if (chipCount == 0 && snap.committed != null && snap.committed.Length > 0)
            {
                for (int i = 0; i < snap.committed.Length; i++)
                {
                    var c = snap.committed[i];
                    var item = CraftingClientState.Instance?.GetItem(c.itemId);
                    AddBufferChip(item, c.quantity, true, chipCount);
                    chipCount++;
                }
            }
            if (chipCount == 0)
            {
                var emptyLbl = new Label("Пусто — загрузите компоненты выбранного чертежа") { pickingMode = PickingMode.Ignore };
                emptyLbl.AddToClassList("crafting-buffer-empty");
                _bufferGrid.Add(emptyLbl);
            }
            // T-CRAFT-UI02: счётчик загруженного в шапке камеры — видно, сколько всего лежит на столе
            if (_bufferTitle != null)
                _bufferTitle.text = chipCount > 0 ? $"Буфер — {chipCount}" : "Буфер";
            _lastBufferChipCount = chipCount;
            if (_clearBufferBtn != null)
                _clearBufferBtn.SetEnabled(snap.buffer != null && snap.buffer.Length > 0 && (CraftingJobState)snap.jobState == CraftingJobState.Buffered);
        }

        /// <summary>T-CRAFT-UI02: компактная фишка содержимого камеры; новые появляются плавно.</summary>
        private void AddBufferChip(ItemData item, int qty, bool committed, int index)
        {
            string itemName = item != null ? (item.itemName ?? item.name) : "?";
            bool isNew = _lastBufferChipCount >= 0 && index >= _lastBufferChipCount;

            var chip = new VisualElement { pickingMode = PickingMode.Position };
            chip.AddToClassList("crafting-buffer-chip");
            if (committed) chip.AddToClassList("crafting-buffer-chip-committed");

            // T-GT01 review UI: иконка предмета в фишке буфера
            if (item != null && item.icon != null)
            {
                var bufIcon = new VisualElement { pickingMode = PickingMode.Ignore };
                bufIcon.AddToClassList("crafting-chain-chip-icon");
                bufIcon.style.backgroundImage = new StyleBackground(item.icon);
                chip.Add(bufIcon);
            }

            var nameLbl = new Label(itemName) { pickingMode = PickingMode.Ignore };
            nameLbl.AddToClassList("crafting-buffer-chip-label");
            chip.Add(nameLbl);

            var qtyLbl = new Label($"×{qty}") { pickingMode = PickingMode.Ignore };
            qtyLbl.AddToClassList("crafting-buffer-chip-qty");
            chip.Add(qtyLbl);

            if (isNew)
            {
                chip.style.opacity = 0f;
                chip.style.translate = new StyleTranslate(new Translate(0f, 6f, 0f));
            }

            // T-GT01 UI фаза1: hover по фишке буфера + подсветка связанного слота
            if (item != null)
            {
                _bufferHoverChips.Add((chip, item));
                if (_tip != null) _tip.Hover(chip, () => BuildBufferChipTip(item, qty, committed), 0.35f);
                TrackHoverSubject(chip, item);
            }

            _bufferGrid.Add(chip);

            if (isNew)
            {
                chip.schedule.Execute(() =>
                {
                    chip.style.opacity = 1f;
                    chip.style.translate = new StyleTranslate(new Translate(0f, 0f, 0f));
                }).StartingIn(16);
            }
        }

        // ==========================================================
        // Event handlers
        // ==========================================================
        // T-GT01: сигнатура снапшота для РЕБИЛДОВ — прогресс сюда НЕ входит (иначе полный ребилд
        // списка на каждый процент); прогресс обновляется progress-only путём в HandleSnapshotUpdated
        private static string SnapshotSignature(CraftingSnapshotDto snap)
        {
            var sb = new StringBuilder();
            sb.Append(snap.stationNetId).Append('|').Append(snap.jobState).Append('|').Append(snap.ownerClientId)
              .Append('|').Append(snap.activeRecipeId ?? "")
              .Append('|').Append(snap.resultItemName ?? "").Append('|').Append(snap.craftedItemSummary ?? "");
            if (snap.buffer != null)
                foreach (var b in snap.buffer) sb.Append('|').Append(b.itemId).Append('x').Append(b.quantity).Append(':').Append(b.source);
            sb.Append('#');
            if (snap.committed != null)
                foreach (var c in snap.committed) sb.Append('|').Append(c.itemId).Append('x').Append(c.quantity);
            return sb.ToString();
        }

        private void UpdateProgressOnly(CraftingSnapshotDto snap)
        {
            var state = (CraftingJobState)snap.jobState;
            if (_progressBar != null)
            {
                if (state == CraftingJobState.InProgress)
                {
                    float p = Mathf.Clamp01(snap.progress);
                    _progressBar.style.display = DisplayStyle.Flex;
                    _progressBar.value = p;
                    string itemTitle = !string.IsNullOrEmpty(snap.resultItemName) ? snap.resultItemName : "Изделие";
                    _progressBar.title = $"Сборка: {itemTitle} — {Mathf.RoundToInt(p * 100f)}%";
                    if (_recipeTitleLabel != null && !string.IsNullOrEmpty(snap.resultItemName))
                        _recipeTitleLabel.text = snap.resultItemName;
                }
                else if (state == CraftingJobState.Completed)
                {
                    _progressBar.style.display = DisplayStyle.Flex;
                    _progressBar.value = 1f;
                    string itemTitle = !string.IsNullOrEmpty(snap.resultItemName) ? snap.resultItemName : "Изделие";
                    _progressBar.title = $"Готово к выдаче: {itemTitle} (100%)";
                }
                else
                {
                    _progressBar.value = 0f;
                    _progressBar.title = "";
                    _progressBar.style.display = DisplayStyle.None;
                }
            }
        }

        private void HandleSnapshotUpdated(CraftingSnapshotDto snap)
        {
            if (!_built) EnsureBuilt();
            if (snap.stationNetId != _currentStationNetId) return;
            // T-GT01: неизменный снапшот — только прогресс, без пересборок (иначе мигание и срыв hover)
            string sig = SnapshotSignature(snap);
            if (sig == _lastSnapshotSignature)
            {
                UpdateProgressOnly(snap);
                return;
            }
            _lastSnapshotSignature = sig;
            BuildBufferPanel(snap);
            RecipeData selRecipe = null;
            if (!string.IsNullOrEmpty(_selectedRecipeKey))
            {
                selRecipe = ResolveRecipe(_selectedRecipeKey);
                if (selRecipe != null) BuildIngredientsPanel(selRecipe);
            }
            BuildRecipeList();
            UpdateButtonsVisibility((CraftingJobState)snap.jobState);
            // FIX T-C07: показать что крафтится + прогресс
            var state = (CraftingJobState)snap.jobState;
            UpdateProgressOnly(snap);
            // T-C07: прячем чек-лист компонентов при InProgress (сервер блокирует добавление)
            if (_ingredientsScroll != null)
            {
                _ingredientsScroll.style.display = (state == CraftingJobState.InProgress)
                    ? DisplayStyle.None : DisplayStyle.Flex;
            }
            // Message при Completed
            if (state == CraftingJobState.Completed && _messageLabel != null)
            {
                SetFooterMessage("Готово: " + snap.resultItemName + " — нажмите «Забрать изделие»", false);
            }
            if (!string.IsNullOrEmpty(snap.craftedItemSummary) && _craftedResultBanner != null && _craftedResultLabel != null)
            {
                _craftedResultLabel.text = snap.craftedItemSummary;
                _craftedResultBanner.style.display = DisplayStyle.Flex;
            }
            if ((state == CraftingJobState.Empty || state == CraftingJobState.Buffered) && string.IsNullOrEmpty(snap.craftedItemSummary))
            {
                RefreshIdleFooterStatusForSelectedRecipe(selRecipe, state);
            }
        }

        private void HandleProgress(ulong stationNetId, float progress, string resultItemName)
        {
            if (stationNetId != _currentStationNetId) return;
            float p = Mathf.Clamp01(progress);
            if (_progressBar != null)
            {
                _progressBar.style.display = DisplayStyle.Flex;
                _progressBar.value = p;
                string itemTitle = !string.IsNullOrEmpty(resultItemName) ? resultItemName : "Изделие";
                _progressBar.title = $"Сборка: {itemTitle} — {Mathf.RoundToInt(p * 100f)}%";
            }
            SetFooterMessage($"Идёт сборка «{resultItemName}» ({Mathf.RoundToInt(p * 100f)}%)…", false);
            // FIX T-C07: обновляем название рецепта при каждом тике прогресса
            if (_recipeTitleLabel != null && !string.IsNullOrEmpty(resultItemName))
                _recipeTitleLabel.text = resultItemName;
        }

        private void HandleCompleted(ulong stationNetId, string resultItemName)
        {
            if (stationNetId != _currentStationNetId) return;
            SetFooterMessage("Готово: " + resultItemName + " — нажмите «Забрать изделие»", false);
            if (_progressBar != null)
            {
                _progressBar.style.display = DisplayStyle.Flex;
                _progressBar.value = 1f;
                _progressBar.title = $"Готово к выдаче: {resultItemName} (100%)";
            }
        }

        private void HandleDenied(ulong stationNetId, string reason)
        {
            if (stationNetId != _currentStationNetId) return;
            SetFooterMessage(Loc.Format("ui.crafting.denied", reason ?? Loc.Get("ui.crafting.denied_fallback", "Отказано")), true);
        }

        private void HandleCollectedSummary(ulong stationNetId, string summary)
        {
            if (stationNetId != _currentStationNetId) return;
            if (_craftedResultBanner != null && _craftedResultLabel != null && !string.IsNullOrEmpty(summary))
            {
                _craftedResultLabel.text = summary;
                _craftedResultBanner.style.display = DisplayStyle.Flex;
            }
            if (_messageLabel != null && !string.IsNullOrEmpty(summary))
            {
                SetFooterMessage(summary, false);
            }
        }

        private void HandleCancelled(ulong stationNetId)
        {
            if (stationNetId != _currentStationNetId) return;
            SetFooterMessage(Loc.Get("ui.crafting.cancelled", "Крафт отменён"), false);
            if (_progressBar != null)
            {
                _progressBar.value = 0f;
                _progressBar.style.display = DisplayStyle.None;
            }
        }

        private void HandleInterrupted(ulong stationNetId, string reason)
        {
            if (stationNetId != _currentStationNetId) return;
            SetFooterMessage(Loc.Format("ui.crafting.interrupted", reason ?? Loc.Get("ui.crafting.interrupted_fallback", "Прервано")), true);
            if (_progressBar != null)
            {
                _progressBar.value = 0f;
                _progressBar.style.display = DisplayStyle.None;
            }
        }

        // T-GT01 UI фаза4: класс состояния окна (матрица приоритетов locked>INT>extra/missing>job>completed)
        private static readonly string[] WindowStateClasses =
        {
            "state-locked", "state-int", "state-missing", "state-ready", "state-job", "state-completed",
        };

        private void ApplyWindowStateClass(CraftingJobState state, RecipeData recipe, bool isKnown, bool intOk, bool hasIngredients, bool hasExtra)
        {
            if (_panel == null) return;
            string cls = null;
            if (state == CraftingJobState.InProgress) cls = "state-job";
            else if (state == CraftingJobState.Completed) cls = "state-completed";
            else if (recipe != null && !isKnown) cls = "state-locked";
            else if (recipe != null && !intOk) cls = "state-int";
            else if (recipe != null && (hasExtra || !hasIngredients)) cls = "state-missing";
            else if (recipe != null) cls = "state-ready";
            foreach (var c in WindowStateClasses) _panel.RemoveFromClassList(c);
            if (cls != null) _panel.AddToClassList(cls);
        }

        private void UpdateButtonsVisibility(CraftingJobState state)
        {
            if (_startBtn == null || _cancelBtn == null || _collectBtn == null) return;
            // T-GT01 UI фаза0: machine-rail ускоряется на ходу станции
            _machineRailSpeedMul = state == CraftingJobState.InProgress ? 2f
                : state == CraftingJobState.Completed ? 1.5f : 1f;
            var known = RecipeKnowledgeClientState.Instance?.KnownRecipeIds;
            bool isSelectedKnown = !string.IsNullOrEmpty(_selectedRecipeKey) && IsKnownClientId(_selectedRecipeKey);
            var recipe = ResolveRecipe(_selectedRecipeKey);
            GetLocalPlayerInt(out _, out int intTier);
            bool intOk = recipe == null || intTier >= recipe.RequiredIntelligenceTier;
            bool hasIngredients = false;
            bool hasExtraOnTable = false;
            if (recipe != null)
            {
                InspectRecipeIngredients(recipe, out _, out hasIngredients, out _, out hasExtraOnTable, out _);
            }
            bool canActuallyStart = isSelectedKnown && intOk && hasIngredients && !hasExtraOnTable;
            _startBtn.style.opacity = canActuallyStart ? 1f : 0.42f; // T-UI22 S2: единая disabled-альфа CN
            // T-GT01 UI фаза4: контекстный главный CTA + класс состояния окна
            _startBtn.text = recipe != null && !isSelectedKnown ? "Нет знания"
                : recipe != null && !intOk ? $"Нужен INT T{recipe.RequiredIntelligenceTier}+"
                : "Начать сборку";
            ApplyWindowStateClass(state, recipe, isSelectedKnown, intOk, hasIngredients, hasExtraOnTable);

            switch (state)
            {
                case CraftingJobState.Empty:
                    _startBtn.style.display = DisplayStyle.Flex;
                    _cancelBtn.style.display = DisplayStyle.None;
                    _collectBtn.style.display = DisplayStyle.None;
                    _startBtn.SetEnabled(!string.IsNullOrEmpty(_selectedRecipeKey));
                    break;
                case CraftingJobState.Buffered:
                    _startBtn.style.display = DisplayStyle.Flex;
                    _cancelBtn.style.display = DisplayStyle.Flex;
                    _collectBtn.style.display = DisplayStyle.None;
                    _startBtn.SetEnabled(!string.IsNullOrEmpty(_selectedRecipeKey));
                    break;
                case CraftingJobState.InProgress:
                    _startBtn.style.display = DisplayStyle.None;
                    _cancelBtn.style.display = DisplayStyle.Flex;
                    _collectBtn.style.display = DisplayStyle.None;
                    break;
                case CraftingJobState.Completed:
                    _startBtn.style.display = DisplayStyle.None;
                    _cancelBtn.style.display = DisplayStyle.None;
                    _collectBtn.style.display = DisplayStyle.Flex;
                    break;
            }
        }

        // ==========================================================
        // T-CRAFT-UI02: адаптивный размер и плавное появление окна
        // ==========================================================
        private void OnHostGeometryChanged(GeometryChangedEvent evt) => ApplyAdaptivePanelSize();

        /// <summary>Панель занимает почти весь экран, но не больше 1280x880 и не меньше 900x584.</summary>
        private void ApplyAdaptivePanelSize()
        {
            if (_panel == null || _doc == null) return;
            var host = _doc.rootVisualElement;
            if (host == null) return;
            float w = host.resolvedStyle.width;
            float h = host.resolvedStyle.height;
            if (float.IsNaN(w) || float.IsNaN(h) || w < 200f || h < 200f) return;
            // T-UI22 S2: минимум клампа ниже порога narrow (раньше min 900 при складке <1100 —
            // на узких экранах панель упиралась в минимум и давила центральную колонку).
            float pw = Mathf.Clamp(w - 40f, 320f, 1280f);
            float ph = Mathf.Clamp(h - 24f, 420f, 880f);
            _panel.style.width = pw;
            _panel.style.height = ph;
            _panel.EnableInClassList("crafting-narrow", pw < 1100f);
        }

        private void PlayPanelIn()
        {
            if (_panel == null) return;
            // T-UI22 S1: reduced-motion — мгновенный показ без slide/zoom (раньше Craft флаг игнорировал).
            if (ProjectC.UI.UiMotion.Reduced)
            {
                _panelFade?.Pause();
                _panel.style.display = DisplayStyle.Flex;
                if (_root != null) _root.style.opacity = 1f;
                _panel.style.opacity = 1f;
                _panel.style.translate = new StyleTranslate(new Translate(0f, 0f, 0f));
                _panel.style.scale = new StyleScale(new Scale(Vector2.one));
                return;
            }
            // Если панель ещё не в иерархии UI Toolkit, анимация не запустится — не оставляем окно прозрачным
            if (_panel.panel == null)
            {
                if (_root != null) _root.style.opacity = 1f;
                _panel.style.opacity = 1f;
                _panel.style.translate = new StyleTranslate(new Translate(0f, 0f, 0f));
                _panel.style.scale = new StyleScale(new Scale(Vector2.one));
                return;
            }
            _panelFade?.Pause();
            _panel.style.display = DisplayStyle.Flex;
            if (_root != null) _root.style.opacity = 0f;
            // T-UI22 S2: без scale-zoom (норма CN/Market/Repair: opacity + slide 16px).
            _panel.style.translate = new StyleTranslate(new Translate(0f, 16f, 0f));
            _panel.style.scale = new StyleScale(new Scale(Vector2.one));

            float t = 0f;
            const float duration = 0.20f;
            _panelFade = _panel.schedule.Execute(() =>
            {
                t += 0.016f;
                float k = Mathf.Clamp01(t / duration);
                float e = 1f - (1f - k) * (1f - k) * (1f - k); // ease-out cubic
                if (_root != null) _root.style.opacity = e;
                _panel.style.translate = new StyleTranslate(new Translate(0f, Mathf.Lerp(16f, 0f, e), 0f));
                if (k >= 1f)
                {
                    _panelFade?.Pause();
                    if (_root != null) _root.style.opacity = 1f;
                    _panel.style.translate = new StyleTranslate(new Translate(0f, 0f, 0f));
                    _panel.style.scale = new StyleScale(new Scale(Vector2.one));
                }
            }).Every(16);
        }

        private void PlayPanelOut()
        {
            if (_root == null) return;
            if (_panel == null || _root.resolvedStyle.display == DisplayStyle.None)
            {
                HidePanelImmediate();
                return;
            }
            // T-UI22 S1: reduced-motion — уход без анимации.
            if (ProjectC.UI.UiMotion.Reduced)
            {
                _panelFade?.Pause();
                HidePanelImmediate();
                return;
            }
            _panelFade?.Pause();
            float startOpacity = _root.resolvedStyle.opacity;
            if (float.IsNaN(startOpacity) || startOpacity <= 0.01f) startOpacity = 1f;

            float t = 0f;
            const float duration = 0.13f;
            _panelFade = _panel.schedule.Execute(() =>
            {
                t += 0.016f;
                float k = Mathf.Clamp01(t / duration);
                float e = k * k; // ease-in
                _root.style.opacity = Mathf.Lerp(startOpacity, 0f, e);
                _panel.style.translate = new StyleTranslate(new Translate(0f, Mathf.Lerp(0f, 10f, e), 0f));
                if (k >= 1f)
                {
                    _panelFade?.Pause();
                    HidePanelImmediate();
                }
            }).Every(16);
        }

        private void HidePanelImmediate()
        {
            if (_root != null) _root.style.opacity = 1f;
            if (_panel != null)
            {
                _panel.style.opacity = 1f;
                _panel.style.translate = new StyleTranslate(new Translate(0f, 0f, 0f));
                _panel.style.scale = new StyleScale(new Scale(Vector2.one));
            }
            if (_root != null) _root.style.display = DisplayStyle.None;
        }

        private void OnDetailsClicked()
        {
            _detailsOpen = !_detailsOpen;
            if (_detailsBtn != null)
                _detailsBtn.EnableInClassList("crafting-icon-btn-active", _detailsOpen);
            if (_recipeStatsPreviewLabel != null)
                _recipeStatsPreviewLabel.style.display = _detailsOpen ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void OnCloseClicked()
        {
            Close();
        }

        private void OnStartClicked()
        {
            if (_currentStationNetId == 0) return;
            if (string.IsNullOrEmpty(_selectedRecipeKey))
            {
                SetFooterMessage("Сначала выберите изученный чертёж в списке слева", true);
                return;
            }

            var recipe = ResolveRecipe(_selectedRecipeKey);
            if (recipe == null)
            {
                SetFooterMessage("Выбранный чертёж не найден", true);
                return;
            }

            var known = RecipeKnowledgeClientState.Instance?.KnownRecipeIds;
            bool isKnown = IsKnownClientId(recipe.RecipeId);
            if (!isKnown)
            {
                SetFooterMessage($"Невозможно начать сборку: знание чертежа «{recipe.DisplayName}» ещё не изучено", true);
                return;
            }

            GetLocalPlayerInt(out _, out int intTier);
            if (intTier < recipe.RequiredIntelligenceTier)
            {
                SetFooterMessage($"Недостаточный Интеллект для «{recipe.DisplayName}»: требуется Тир {recipe.RequiredIntelligenceTier}+ (сейчас T{intTier})", true);
                return;
            }

            InspectRecipeIngredients(recipe, out _, out bool canCraftWithBag, out _, out bool hasExtraItemsOnTable, out string missingText);
            if (hasExtraItemsOnTable)
            {
                SetFooterMessage("На столе лежат лишние предметы от другого рецепта — нажмите «Вернуть в рюкзак»", true);
                return;
            }
            if (!canCraftWithBag)
            {
                SetFooterMessage($"Не хватает ингредиентов для «{recipe.DisplayName}»: {missingText}", true);
                if (_recipeUnlockHintLabel != null)
                {
                    _recipeUnlockHintLabel.text = $"Не хватает ингредиентов: {missingText}";
                    _recipeUnlockHintLabel.style.color = new StyleColor(new Color(0.95f, 0.48f, 0.42f));
                }
                return;
            }

            if (_craftedResultBanner != null) _craftedResultBanner.style.display = DisplayStyle.None;
            CraftingClientState.Instance?.RequestStartCraft(_currentStationNetId, _selectedRecipeKey);
            SetFooterMessage(Loc.Get("ui.crafting.started", "Запуск технологической сборки…"), false);
        }

        private void OnCancelClicked()
        {
            if (_currentStationNetId == 0) return;
            CraftingClientState.Instance?.RequestCancelCraft(_currentStationNetId);
        }

        private void OnCollectClicked()
        {
            if (_currentStationNetId == 0) return;
            CraftingClientState.Instance?.RequestCollect(_currentStationNetId);
            if (_messageLabel != null) _messageLabel.text = Loc.Get("ui.crafting.collecting", "Collecting result…");
        }
    }
}
