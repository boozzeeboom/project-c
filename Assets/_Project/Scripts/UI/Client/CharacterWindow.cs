// =====================================================================================
// CharacterWindow.cs — окно "Персонаж" игрока (Project C: The Clouds)
// =====================================================================================
// Документация:
//   • docs/Character-menu/00_OVERVIEW.md       — общий план
//   • docs/Character-menu/10_DESIGN.md         — UXML/USS дизайн
//   • docs/Character-menu/20_IMPLEMENTATION_PLAN.md — пошаговый план (Фазы 0-3)
//   • docs/Character-menu/30_VERIFICATION.md   — чек-листы проверки
//
// Паттерн скопирован с MarketWindow.cs (Assets/_Project/Trade/Scripts/Client/MarketWindow.cs):
//   • UI Toolkit окно (UIDocument + VisualTreeAsset)
//   • 4 FIX'а: pickingMode=Ignore при Hide / Position при Show,
//     ApplyInlineFallbackStyles() на 1-м кадре,
//     Cursor.lockState на Show/Hide,
//     MarkDirtyRepaint() + schedule.Execute(StartingIn(50))
//
// Отличия от MarketWindow:
//   • 5 табов вместо 3: ПЕРСОНАЖ / КОРАБЛЬ / РЕПУТАЦИЯ / КОНТРАКТЫ / ИНВЕНТАРЬ
//   • Контракты и инвентарь РЕЮЗЯТ данные (ContractClientState, NetworkPlayer.Inventory)
//     — single source of truth, ничего не дублируется.
//   • Корабль и Репутация — read-only плейсхолдеры (серверные системы в разработке).
//
// Namespace:  ProjectC.UI.Client  (см. AGENTS.md coding conventions).
// Создание GO:  вручную или через MCP — рядом с [MarketWindow] в BootstrapScene.
//                Компоненты: UIDocument (PanelSettings=MarketPanelSettings, SourceAsset=CharacterWindow.uxml)
//                            + CharacterWindow. Resources fallback покрывает случай пустого SourceAsset.
// =====================================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UIElements;
using ProjectC.Items;
using ProjectC.Items.Client;
using ProjectC.Items.Dto;
using ProjectC.Factions;
using ProjectC.Network;
using ProjectC.Player;
using ProjectC.Quests;
using ProjectC.Quests.Client;
using ProjectC.Quests.Dto;
using ProjectC.Quests.UI;
using ProjectC.Reputation;
using ProjectC.Skills;
using ProjectC.Crafting;
using ProjectC.Trade.Client;
using ProjectC.Localization;

namespace ProjectC.UI.Client
{
    [RequireComponent(typeof(UIDocument))]
    public class CharacterWindow : MonoBehaviour
    {
        private static readonly ProfilerMarker RefreshReputationMarker = new("UI.Character.Knowledge.RefreshReputation");
        private static readonly ProfilerMarker RefreshNpcAttitudeMarker = new("UI.Character.Knowledge.RefreshNpcAttitude");

        public static CharacterWindow Instance { get; private set; }

        // ============================================================
        // Inspector
        // ============================================================
        [Header("UI Assets (можно Resources fallback)")]
        [SerializeField] private VisualTreeAsset characterWindowUxml;
        [SerializeField] private StyleSheet       characterWindowUss;

        [Header("Behavior")]
        [SerializeField] private bool visibleOnStart = false;

        [Header("Debug")]
        [Tooltip("Verbose logging для CharacterWindow. Выключи для тишины в консоли.")]
        [SerializeField] private bool _debugLogging = false;

        // ============================================================
        // Runtime refs
        // ============================================================
        private UIDocument _doc;
        private VisualElement _root;
        private VisualElement _mainContainer;
        
        private bool _isLocaleSubscribed;
private bool _built;

        // --- Header / info ---
        private Label _characterNameLabel;
        private Label _timeInfoLabel;
        private Label _creditsLabel;
        private Label _locationLabel;
        private Label _messageLabel;

        // --- Sections (6 табов) ---
        private VisualElement _characterSection;
        private VisualElement _shipSection;
        private VisualElement _knowledgeSection;
        private VisualElement _contractsSection;
        private VisualElement _inventorySection;
        private VisualElement _questsSection;
        private VisualElement _filtersRow;

        // --- Tab buttons ---
        private Button _tabCharacter;
        private Button _tabShip;
        private Button _tabKnowledge;
        private Button _tabContracts;
        private Button _tabInventory;
        private Button _tabQuests;
        // T-P16: 4 sub-tab buttons (now unused — removed in UXML refactor)

        // --- ListViews ---
        private ListView _knowledgeFactionsList;
        private ListView _knowledgeNpcList;
        private ListView _knowledgeSkillsList;
        private ListView _knowledgeRecipesList;
        private ListView _knowledgeFactoriesList; // T-KNFACT01
        private ListView _inventoryList;  // Сессия 2 ROLLBACK: обратно на ListView
        private ListView _questsActiveList;
        private ListView _questsCompletedList;
        private ListView _questsFailedList;
        private ListView _questsDiscoveredList;
        // Quest journal redesign: one filtered master list and one selected quest detail pane.
        private ListView _questsList;
        private Button _questsFilterActive;
        private Button _questsFilterCompleted;
        private Button _questsFilterDiscovered;
        private bool _showActiveQuests = true;
        private bool _showCompletedQuests = false;
        private bool _showDiscoveredQuests = true;
        private Button _questTrackBtn;
        private Button _questRejectBtn;
        private Button _questAcceptBtn;
        private Label _questDetailTitle;
        private Label _questDetailState;
        private Label _questDetailProgress;
        private VisualElement _questObjectivesContainer;
        private QuestListItem _selectedQuest;
        private bool _hasSelectedQuest;
        private readonly List<QuestListItem> _questsVisibleCache = new List<QuestListItem>();

        private VisualElement _statStrBarFill;
        private Label _statStrValue;
        private VisualElement _statDexBarFill;
        private Label _statDexValue;
        private VisualElement _statIntBarFill;
        private Label _statIntValue;
        private VisualElement _statStrRow;
        private VisualElement _statDexRow;
        private VisualElement _statIntRow;
        // T-HP01: HP bar elements
        private VisualElement _statHpBarFill;
        private Label _statHpValue;

        // --- Action buttons ---
        // T-P19: Quests buttons
        private Button _acceptQuestBtn;
        private Button _rejectQuestBtn;
        private Button _closeBtn;

        // --- Filters (Контракты / Инвентарь) ---
        private DropdownField _filterSource;
        private DropdownField _filterState;
        private TextField     _filterSearch;

        // --- Stats: character section ---
        private Label _statName;
        private Label _statLevel;
        private Label _statXp;
        private Label _statCredits;
        private Label _statDebt;
        private Label _statActiveContracts;

        // --- Stats: ship section ---
        private Label _shipName;
        private Label _shipState;
        private Label _shipSpeed;
        private Label _shipFuel;
        private Label _shipCargo;

        // ============================================================
        // State
        // ============================================================
        // Допустимые значения _activeTab: "character" | "ship" | "knowledge" | "contracts" | "inventory".
        // Новый таб = добавить Button + Section + case в SwitchTab.
        private string _activeTab = "character";
        /// <summary>T-P19: публичный геттер для InventoryTab и других табов.</summary>
        public string GetActiveTab() => _activeTab;

        // T-P19: InventoryTab — вынесенная вкладка инвентаря
                private InventoryTab _inventoryTab;
                // T-KEY-08: MyShipsTab — вынесенная вкладка "Мои корабли"
                private MyShipsTab _myShipsTab;

        // T-P19: ContractsTab — вынесенная вкладка контрактов
        private ContractsTab _contractsTab;
        private List<ReputationListItem> _reputationCache = new List<ReputationListItem>();
        private List<NpcAttitudeListItem> _npcAttitudeCache = new List<NpcAttitudeListItem>(); // T-Q13
        private List<SkillKnowledgeItem> _skillsKnowledgeCache = new List<SkillKnowledgeItem>();
        private List<RecipeKnowledgeItem> _recipesKnowledgeCache = new List<RecipeKnowledgeItem>();
        private List<FactoryKnowledgeItem> _factoriesKnowledgeCache = new List<FactoryKnowledgeItem>(); // T-KNFACT01
        private List<QuestListItem> _questsActiveCache = new List<QuestListItem>();
        private List<QuestListItem> _questsCompletedCache = new List<QuestListItem>();
        private List<QuestListItem> _questsFailedCache = new List<QuestListItem>();
        private List<QuestListItem> _questsDiscoveredCache = new List<QuestListItem>();
        private int _selectedDiscoveredQuest = -1;

        // T-P17: Clothing/Modules ListView refs + caches + per-row fields
        private VisualElement _clothingContainer;   // SESSION 2: container instead of ListView
        private VisualElement _modulesContainer;    // SESSION 2: container instead of ListView
        private List<EquipRow> _clothingCache = new List<EquipRow>();
        private List<EquipRow> _modulesCache = new List<EquipRow>();
        private bool _isEquipmentSubscribed = false;
        private Label _equipRowItem;
        private Label _equipRowBonuses;
        private Button _equipRowBtn;

        // SESSION 2: Inventory detail labels (правая панель с описанием предмета)
        private Label _invDetailName;
        private Label _invDetailType;
        private Label _invDetailWeight;
        private Label _invDetailStat;
        private Label _invDetailDesc;

        /// <summary>
        /// T-P17: Row DTO для clothing/modules ListView. IsModule=true для modules-list (icon/type вариация).
        /// </summary>
        private struct EquipRow
        {
            public ProjectC.Equipment.EquipSlot Slot;
            public int ItemId;          // inventory id; 0 = пусто
            public ProjectC.Items.ItemData Data; // T-INV-ICON01: точное определение (для иконки)
            public string ItemName;
            public string SlotName;     // "Head" / "Chest" / "Module1" — для удобства
            public string Bonuses;      // "+3 STR" / "+1 STR, +1 INT" / etc
            public string TierText;     // "T2"
            public bool IsModule;
        }

        // ============================================================
        // Cached state-проекции (НЕ создаём свои singleton'ы)
        // ============================================================
        private NetworkPlayer       _localPlayer;

        // ============================================================
        // DTO-проекции для ListView
        // ============================================================
        private struct ReputationListItem
        {
        public string factionId;
        public string displayName;
        public int value; // -100..+100 (GDD-23)
        public Color color;
        }

        // T-Q13: NpcAttitude row projection для под-секции "Отношения к NPC".
        private struct NpcAttitudeListItem
        {
        public string npcId;
        public string displayName;
        public int value; // -100..+200 (NpcAttitude.MinValue..MaxValue)
        public Color color;
        }

        // T-KNOWLEDGE-V2: skill knowledge row
        private struct SkillKnowledgeItem
        {
            public string skillId;
            public string displayName;
            public string unlockHint; // «как узнать» из knowledgeUnlockDescription
        }

        // T-KNOWLEDGE-V2: recipe knowledge row
        private struct RecipeKnowledgeItem
        {
            public string recipeId;
            public string displayName;
        }

        // T-KNFACT01: factory knowledge row (клик строки → карта на заводе)
        private struct FactoryKnowledgeItem
        {
            public string factoryId;
            public string displayName;
            public string hint; // «вариант · дистанция»
        }

        // T-Q11: quest log projection для4 под-секций (Active/Completed/Failed/Discovered).
        private struct QuestListItem
        {
        public string questId;
        public string displayName;
        public byte state; // ProjectC.Quests.QuestState
        public string stateLabel; // "ACTIVE" / "COMPLETED" / "FAILED" / "DISCOVERED"
        public string stateBadge; // .quest-row-state-* CSS class
        public string objectivesSummary; // "3/5 objectives" или пусто
        public int objectiveCompletedCount;
        public int objectiveTotalCount;
        // T-Q21: per-objective detail list (для рендера в row под quest'ом). Lazy-initialized.
        public System.Collections.Generic.List<ObjectiveRowItem> objectives;
        }

        /// <summary>T-Q21: per-objective row data for the nested objectives list.</summary>
        public class ObjectiveRowItem
        {
            public string description;
            public bool completed;
            public int currentValue;
            public int requiredQuantity;
        }

        // ============================================================
        // Lifecycle
        // ============================================================

        private void Awake()
        {
            _doc = GetComponent<UIDocument>();
            if (characterWindowUxml == null) characterWindowUxml = Resources.Load<VisualTreeAsset>("UI/CharacterWindow");
            // T-INV-ICON01 fix: Resources.Load<StyleSheet>("UI/CharacterWindow") возвращает
            // inline-под-ассет UXML (name="inlineStyle"), а НЕ сам CharacterWindow.uss —
            // из-за этого при незаполненном поле USS не применялся и иконки были 0x0.
            if (characterWindowUss  == null) characterWindowUss  = LoadCharacterWindowStyleSheet();
            if (Instance == null) Instance = this;
            // T-KNOWLEDGE-V2: инициализируем каталог фракций
            if (ProjectC.Knowledge.FactionCatalog.Instance == null)
                new ProjectC.Knowledge.FactionCatalog();

            // BUGFIX: Loc.Get() нельзя вызывать в field initializer (конструктор MonoBehaviour)
            InitFilterOptionCaches();
        }

        private void InitFilterOptionCaches()
        {
            _inventoryFilterStateOptions = new List<string> { Loc.Get("ui.character.filter.all_types") };
        }

private void OnEnable()
        {
            if (_doc == null) _doc = GetComponent<UIDocument>();
            if (_doc == null)
            {
                Debug.LogError("[CharacterWindow] нет UIDocument на GameObject");
                return;
            }
            EnsureBuilt();
            SubscribeLocale();
        }

        private void Start()
        {
            // FIX: после всех OnEnable (включая UIDocument, который мог подвесить свой
            // UXML-auto-load поверх нашего дерева) — перепроверяем состояние. Если
            // main-container потерял ширину, пересобираем.
            if (!_built || !IsLayoutValid())
            {
                Debug.LogWarning("[CharacterWindow] Start(): layout invalid, rebuilding");
                EnsureBuilt();
            }
        }

private void OnDisable()
        {
            UnsubscribeLocale();
            // BUGFIX2026-06-05: используем флаг-версию (UnsubscribeInventory).
            // Старая версия делала bare -=, и если подписки не было — flag оставался неверным.
            // T-P19: Inventory переехал в InventoryTab.
            if (_inventoryTab != null) _inventoryTab.Unsubscribe();
            // T-P19: Contracts переехал в ContractsTab.
            if (_contractsTab != null) _contractsTab.Unsubscribe();
            // T-Q11: Unsubscribe QuestClientState (3 события).
            UnsubscribeQuestState();
            // T-Q13: Unsubscribe Reputation + NpcAttitude singletons.
            UnsubscribeReputation();
            UnsubscribeNpcAttitude();
            // T-P14: Unsubscribe SkillsClientState (2 события).
            UnsubscribeSkills();
            // T-P16: Unsubscribe StatsClientState (1 событие).
            UnsubscribeStats();
            // T-P17: Unsubscribe EquipmentClientState (2 события).
            UnsubscribeEquipment();
            // T-QKN01: knowledge-подписки тоже отписываем (раньше не отписывались никогда),
            // T-KNFACT01: + заводы.
            UnsubscribeSkillsKnowledge();
            UnsubscribeRecipeKnowledge();
            UnsubscribeFactoryKnowledge();
        }

        private bool _isInventorySubscribed = false;
        // T-Q13: subscribe flags для ReputationClientState и NpcAttitudeClientState.
        private bool _isReputationSubscribed = false;
        private bool _isNpcAttitudeSubscribed = false;
        // T-KNOWLEDGE-V2: subscribe flags
        private bool _isSkillsKnowledgeSubscribed = false;
        private bool _isRecipeKnowledgeSubscribed = false;
        private bool _isFactoryKnowledgeSubscribed = false; // T-KNFACT01

        // BUGFIX 2026-06-05: lazy-subscribe встроен в Update ниже (строка 255+).
        // Helpers Subscribe/Unsubscribe оставлены для идемпотентности.

        private void SubscribeInventory()
        {
            if (_isInventorySubscribed) return;
            var invState = ProjectC.Items.Client.InventoryClientState.Instance;
            if (invState == null) return;
            invState.OnSnapshotUpdated += HandleInventorySnapshotUpdated;
            invState.OnInventoryResult += HandleInventoryResultReceived;
            _isInventorySubscribed = true;
        }

        private void UnsubscribeInventory()
        {
        if (!_isInventorySubscribed) return;
        var invState = ProjectC.Items.Client.InventoryClientState.Instance;
        if (invState == null) { _isInventorySubscribed = false; return; }
        invState.OnSnapshotUpdated -= HandleInventorySnapshotUpdated;
        invState.OnInventoryResult -= HandleInventoryResultReceived;
        if (_inventoryList != null) _inventoryList.selectionChanged -= OnInventorySelectionChanged;
        _isInventorySubscribed = false;
        }

        // T-Q13: Reputation subscribe/unsubscribe (lazy race-condition fix по аналогии с InventoryClientState).
        private void SubscribeReputation()
        {
        if (_isReputationSubscribed) return;
        var repState = ReputationClientState.Instance;
        if (repState == null) return;
        repState.OnReputationUpdated += HandleReputationSnapshot;
        _isReputationSubscribed = true;
        }
        private void UnsubscribeReputation()
        {
        if (!_isReputationSubscribed) return;
        var repState = ReputationClientState.Instance;
        if (repState == null) { _isReputationSubscribed = false; return; }
        repState.OnReputationUpdated -= HandleReputationSnapshot;
        _isReputationSubscribed = false;
        }

        // T-Q13: NpcAttitude subscribe/unsubscribe.
        private void SubscribeNpcAttitude()
        {
        if (_isNpcAttitudeSubscribed) return;
        var attState = NpcAttitudeClientState.Instance;
        if (attState == null) return;
        attState.OnNpcAttitudeUpdated += HandleNpcAttitudeSnapshot;
        _isNpcAttitudeSubscribed = true;
        }
        private void UnsubscribeNpcAttitude()
        {
        if (!_isNpcAttitudeSubscribed) return;
        var attState = NpcAttitudeClientState.Instance;
        if (attState == null) { _isNpcAttitudeSubscribed = false; return; }
        attState.OnNpcAttitudeUpdated -= HandleNpcAttitudeSnapshot;
        _isNpcAttitudeSubscribed = false;
        }

        // T-KNOWLEDGE-V2: Skills knowledge subscription
        private void SubscribeSkillsKnowledge()
        {
            if (_isSkillsKnowledgeSubscribed) return;
            var state = SkillsClientState.Instance;
            if (state == null) return;
            state.OnSkillsUpdated += HandleSkillsKnowledgeSnapshot;
            _isSkillsKnowledgeSubscribed = true;
        }
        private void UnsubscribeSkillsKnowledge()
        {
            if (!_isSkillsKnowledgeSubscribed) return;
            var state = SkillsClientState.Instance;
            if (state == null) { _isSkillsKnowledgeSubscribed = false; return; }
            state.OnSkillsUpdated -= HandleSkillsKnowledgeSnapshot;
            _isSkillsKnowledgeSubscribed = false;
        }

        // T-KNOWLEDGE-V2: Recipe knowledge subscription
        private void SubscribeRecipeKnowledge()
        {
            if (_isRecipeKnowledgeSubscribed) return;
            var state = Crafting.RecipeKnowledgeClientState.Instance;
            if (state == null) return;
            state.OnRecipeKnowledgeUpdated += HandleRecipeKnowledgeSnapshot;
            _isRecipeKnowledgeSubscribed = true;
        }
        private void UnsubscribeRecipeKnowledge()
        {
            if (!_isRecipeKnowledgeSubscribed) return;
            var state = Crafting.RecipeKnowledgeClientState.Instance;
            if (state == null) { _isRecipeKnowledgeSubscribed = false; return; }
            state.OnRecipeKnowledgeUpdated -= HandleRecipeKnowledgeSnapshot;
            _isRecipeKnowledgeSubscribed = false;
        }

        // T-KNFACT01: Factory knowledge subscription (паттерн RecipeKnowledge выше).
        private void SubscribeFactoryKnowledge()
        {
            if (_isFactoryKnowledgeSubscribed) return;
            var state = ProjectC.Knowledge.FactoryKnowledgeClientState.Instance;
            if (state == null) return;
            state.OnFactoryKnowledgeUpdated += HandleFactoryKnowledgeSnapshot;
            _isFactoryKnowledgeSubscribed = true;
        }
        private void UnsubscribeFactoryKnowledge()
        {
            if (!_isFactoryKnowledgeSubscribed) return;
            var state = ProjectC.Knowledge.FactoryKnowledgeClientState.Instance;
            if (state == null) { _isFactoryKnowledgeSubscribed = false; return; }
            state.OnFactoryKnowledgeUpdated -= HandleFactoryKnowledgeSnapshot;
            _isFactoryKnowledgeSubscribed = false;
        }

        private void OnDestroy()
        {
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
            if (_contractsTab != null) _contractsTab.RefreshLocalization();
            if (_inventoryTab != null) _inventoryTab.RefreshLocalization();
            if (_myShipsTab != null) _myShipsTab.RefreshLocalization();

            if (_knowledgeFactionsList != null) _knowledgeFactionsList.Rebuild();
            if (_knowledgeNpcList != null) _knowledgeNpcList.Rebuild();
            if (_knowledgeSkillsList != null) _knowledgeSkillsList.Rebuild();
            if (_knowledgeRecipesList != null) _knowledgeRecipesList.Rebuild();
            if (_questsActiveList != null) _questsActiveList.Rebuild();
            if (_questsCompletedList != null) _questsCompletedList.Rebuild();
            if (_questsFailedList != null) _questsFailedList.Rebuild();
            if (_questsDiscoveredList != null) _questsDiscoveredList.Rebuild();
            if (_questsList != null) _questsList.Rebuild();
            RefreshQuestDetail();
            RebuildEquipmentListView();
            RebuildSkillsListView();
            _doc?.rootVisualElement?.MarkDirtyRepaint();
        }

        private void LocalizeStaticTexts()
        {
            if (_tabCharacter != null) _tabCharacter.text = Loc.Get("ui.character.tab.character");
            if (_tabShip != null) _tabShip.text = Loc.Get("ui.character.tab.ship");
            if (_tabKnowledge != null) _tabKnowledge.text = Loc.Get("ui.character.tab.knowledge");
            if (_tabContracts != null) _tabContracts.text = Loc.Get("ui.character.tab.contracts");
            if (_tabInventory != null) _tabInventory.text = Loc.Get("ui.character.tab.inventory");
            if (_tabQuests != null) _tabQuests.text = Loc.Get("ui.character.tab.quests");
            if (_characterNameLabel != null) _characterNameLabel.text = Loc.Get("ui.character.label.player");
            if (_locationLabel != null) _locationLabel.text = Loc.Get("ui.character.location");
            if (_closeBtn != null) _closeBtn.text = Loc.Get("ui.character.btn.close");
            if (_acceptQuestBtn != null) _acceptQuestBtn.text = Loc.Get("ui.character.btn.accept");
            if (_rejectQuestBtn != null) _rejectQuestBtn.text = Loc.Get("ui.character.btn.reject");
            if (_questTrackBtn != null && _hasSelectedQuest)
                _questTrackBtn.text = Loc.Get("ui.quest.track");
            if (_questRejectBtn != null) _questRejectBtn.text = Loc.Get("ui.character.btn.reject");
            if (_questAcceptBtn != null) _questAcceptBtn.text = Loc.Get("ui.character.btn.accept");
            OverrideSectionTitles();

            var skillBtn = _root.Q<Label>("open-skill-tree-btn");
            if (skillBtn != null) skillBtn.text = Loc.Get("ui.character.btn.learn_skill");
            var socialBtn = _root.Q<Label>("open-social-skill-tree-btn");
            if (socialBtn != null) socialBtn.text = Loc.Get("ui.character.btn.learn_skill");
            var customisationBtn = _root.Q<Label>("open-customisation-btn");
            if (customisationBtn != null) customisationBtn.text = Loc.Get("ui.character.btn.customisation");
        }


        private void Update()
        {
            // T-P19: lazy-subscribe для InventoryClientState переехал в InventoryTab.TryLazySubscribe.
            if (_built && _inventoryTab != null)
            {
                _inventoryTab.TryLazySubscribe();
            }

            // T-Q13: lazy-subscribe Reputation + NpcAttitude singletons.
            if (_built && !_isReputationSubscribed)
            {
                var repState = ReputationClientState.Instance;
                if (repState != null)
                {
                    SubscribeReputation();
                    Debug.Log("[CharacterWindow] Lazy-subscribed to ReputationClientState.OnReputationUpdated");
                }
            }
            if (_built && !_isNpcAttitudeSubscribed)
            {
                var attState = NpcAttitudeClientState.Instance;
                if (attState != null)
                {
                    SubscribeNpcAttitude();
                    Debug.Log("[CharacterWindow] Lazy-subscribed to NpcAttitudeClientState.OnNpcAttitudeUpdated");
                }
            }

            // T-KNOWLEDGE-V2: lazy-subscribe Skills + Recipe knowledge
            if (_built && !_isSkillsKnowledgeSubscribed)
            {
                var skillsState = SkillsClientState.Instance;
                if (skillsState != null)
                {
                    SubscribeSkillsKnowledge();
                    Debug.Log("[CharacterWindow] Lazy-subscribed to SkillsClientState.OnSkillsUpdated");
                }
            }
            if (_built && !_isRecipeKnowledgeSubscribed)
            {
                var recipeState = Crafting.RecipeKnowledgeClientState.Instance;
                if (recipeState != null)
                {
                    SubscribeRecipeKnowledge();
                    Debug.Log("[CharacterWindow] Lazy-subscribed to RecipeKnowledgeClientState.OnRecipeKnowledgeUpdated");
                }
            }
            if (_built && !_isFactoryKnowledgeSubscribed) // T-KNFACT01
            {
                var factoryState = ProjectC.Knowledge.FactoryKnowledgeClientState.Instance;
                if (factoryState != null)
                {
                    SubscribeFactoryKnowledge();
                    Debug.Log("[CharacterWindow] Lazy-subscribed to FactoryKnowledgeClientState.OnFactoryKnowledgeUpdated");
                }
            }

            // SESSION 1 fix: lazy-subscribe для Stats/Skills/Equipment ClientStates.
            // В EnsureBuilt Instance мог быть null если client state создан позже (race condition).
            if (_built && !_isStatsSubscribed)
            {
                var statsState = ProjectC.Stats.StatsClientState.Instance;
                if (statsState != null)
                {
                    SubscribeStats();
                    Debug.Log("[CharacterWindow] Lazy-subscribed to StatsClientState.OnStatsUpdated");
                    // Триггерим немедленный refresh — если CurrentStats уже есть, отобразим
                    if (statsState.CurrentStats.HasValue) RefreshStatsDisplay(statsState.CurrentStats.Value);
                }
            }
            if (_built && !_isEquipmentSubscribed)
            {
                var eqState = ProjectC.Equipment.EquipmentClientState.Instance;
                if (eqState != null)
                {
                    SubscribeEquipment();
                    Debug.Log("[CharacterWindow] Lazy-subscribed to EquipmentClientState");
                }
            }
            if (_built && !_isSkillsSubscribed)
            {
                var skState = ProjectC.Skills.SkillsClientState.Instance;
                if (skState != null)
                {
                    SubscribeSkills();
                    Debug.Log("[CharacterWindow] Lazy-subscribed to SkillsClientState");
                }
            }

            // R4 (ARCHITECTURE_AUDIT): прямой опрос HP из PlayerTarget NetworkVariable
            // каждый кадр когда окно видимо — первичный источник HP для UI.
            if (_built && IsVisible() && _activeTab == "character")
            {
                RefreshHpFromNetworkVariable();
            }

            // Time info refresh — throttled inside method
            if (_built && IsVisible())
            {
                RefreshTimeInfo();
            }

            // BUGFIX T-P19: Esc проверяем ДО guard'а NetworkManager, чтобы закрытие
            // работало независимо от состояния сети (был баг: Esc не закрывал окно).
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame && IsVisible())
            {
                // T-QKN01: Esc в поисковом поле сначала снимает фокус, а не закрывает окно.
                if (IsFilterSearchFocused()) { _filterSearch?.Blur(); return; }
                // T-CB20/UX-13: поверх открыто дерево навыков — Esc закрывает только его (стек UIManager
                // или его собственный обработчик), а не оба окна в одном кадре.
                if (ProjectC.Skills.UI.SkillTreeWindow.Instance != null && ProjectC.Skills.UI.SkillTreeWindow.Instance.IsOpen()) return;
                if (ProjectC.Skills.UI.SocialSkillTreeWindow.Instance != null && ProjectC.Skills.UI.SocialSkillTreeWindow.Instance.IsOpen()) return;
                Hide();
                return;
            }

            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening) return;
            if (!nm.IsClient && !nm.IsServer) return;
            // P-handler реализован в NetworkPlayer.Update (P = "Press" / "Profile" / "Person"),
            // см. docs/Character-menu/00_OVERVIEW.md §7. Здесь — только Esc для закрытия.
        }

        // ============================================================
        // Layout / build helpers
        // ============================================================

        private bool IsLayoutValid()
        {
            // Реюз правила из MarketWindow.IsLayoutValid():
            // resolvedStyle.width может быть NaN/0 на 1-м кадре — НЕ полагаемся.
            return _built && _root != null && _mainContainer != null;
        }

        /// <summary>
        /// T-INV-ICON01 fix: корректная загрузка CharacterWindow.uss из Resources.
        /// ВАЖНО: Resources.Load&lt;StyleSheet&gt;("UI/CharacterWindow") находит inline-стиль
        /// UXML-ассета (name="inlineStyle", 8 правил), а не сам .uss (249 правил).
        /// Поэтому ищем по имени среди всех StyleSheet в Resources/UI.
        /// </summary>
        private static StyleSheet LoadCharacterWindowStyleSheet()
        {
            var sheets = Resources.LoadAll<StyleSheet>("UI");
            if (sheets != null)
            {
                foreach (var sheet in sheets)
                {
                    if (sheet != null && sheet.name == "CharacterWindow") return sheet;
                }
            }
            Debug.LogError("[CharacterWindow] CharacterWindow.uss не найден в Resources/UI/");
            return null;
        }

        private void EnsureBuilt()
        {            if (_doc.rootVisualElement == null) return;
            if (characterWindowUxml == null) characterWindowUxml = Resources.Load<VisualTreeAsset>("UI/CharacterWindow");
            // T-INV-ICON01 fix: см. Awake — не Resources.Load<StyleSheet> (возвращает inlineStyle UXML).
            if (characterWindowUss  == null) characterWindowUss  = LoadCharacterWindowStyleSheet();
            if (characterWindowUxml == null)
            {
                Debug.LogError("[CharacterWindow] UXML не найден в Resources/UI/");
                return;
            }

            _doc.rootVisualElement.Clear();
            if (characterWindowUss != null) _doc.rootVisualElement.styleSheets.Add(characterWindowUss);
            _root = characterWindowUxml.CloneTree();
            ProjectC.UI.GameplayUiFont.ApplyTree(_root);
            // FIX: TemplateContainer (НЕ VisualElement) с дефолт 0×0 → нужно явно растянуть.
            _root.style.position = Position.Absolute;
            _root.style.left = 0;
            _root.style.top = 0;
            _root.style.right = 0;
            _root.style.bottom = 0;
            // FIX: невидимый _root перехватывает клики → ставим Ignore до Show().
            _root.pickingMode = PickingMode.Ignore;
            _doc.rootVisualElement.Add(_root);

            // DIAG снят в v2: USS подключён корректно через Inspector (см. refactor_log_2026-06-05.md).
            Debug.Log("[CharacterWindow] Built");

            // ---- Element refs ----
            _mainContainer         = _root.Q<VisualElement>("main-container");
            _characterNameLabel    = _root.Q<Label>("character-name-label");
            _timeInfoLabel         = _root.Q<Label>("time-info-label");
            _creditsLabel          = _root.Q<Label>("credits-label");
            _locationLabel         = _root.Q<Label>("location-label");
            _messageLabel          = _root.Q<Label>("message-label");

            _characterSection = _root.Q<VisualElement>("character-section");
            _shipSection = _root.Q<VisualElement>("ship-section");
            _knowledgeSection = _root.Q<VisualElement>("knowledge-section");
            _contractsSection = _root.Q<VisualElement>("contracts-section");
            _inventorySection = _root.Q<VisualElement>("inventory-section");
            _questsSection = _root.Q<VisualElement>("quests-section");
            _filtersRow = _root.Q<VisualElement>("filters-row");

            // T-P16: stat-row-progress refs (3 stat bars + 3 value labels) — custom fill VisualElements
            _statStrBarFill = _root.Q<VisualElement>("stat-str-bar-fill");
            _statStrValue = _root.Q<Label>("stat-str-value");
            _statDexBarFill = _root.Q<VisualElement>("stat-dex-bar-fill");
            _statDexValue = _root.Q<Label>("stat-dex-value");
            _statIntBarFill = _root.Q<VisualElement>("stat-int-bar-fill");
            _statIntValue = _root.Q<Label>("stat-int-value");
            _statStrRow = _statStrBarFill != null ? _statStrBarFill.parent?.parent as VisualElement : null;
            _statDexRow = _statDexBarFill != null ? _statDexBarFill.parent?.parent as VisualElement : null;
            _statIntRow = _statIntBarFill != null ? _statIntBarFill.parent?.parent as VisualElement : null;

            // T-HP01: HP bar refs
            _statHpBarFill = _root.Q<VisualElement>("stat-hp-bar-fill");
            _statHpValue = _root.Q<Label>("stat-hp-value");

            // Per-stat bar colors now via USS classes (stat-bar-fill-str/dex/int) — no inline overrides needed.

            // T-P17: clothing/modules containers (SESSION 2: ручные rows вместо ListView)
            _clothingContainer = _root.Q<VisualElement>("clothing-container");
            _modulesContainer = _root.Q<VisualElement>("modules-container");

            _tabCharacter = _root.Q<Button>("tab-character");
            _tabShip = _root.Q<Button>("tab-ship");
            _tabKnowledge = _root.Q<Button>("tab-knowledge");
            _tabContracts = _root.Q<Button>("tab-contracts");
            _tabInventory = _root.Q<Button>("tab-inventory");
            _tabQuests = _root.Q<Button>("tab-quests");

            // LOC: set tab button text via localization
            if (_tabCharacter != null) _tabCharacter.text = Loc.Get("ui.character.tab.character");
            if (_tabShip != null) _tabShip.text = Loc.Get("ui.character.tab.ship");
            if (_tabKnowledge != null) _tabKnowledge.text = Loc.Get("ui.character.tab.knowledge");
            if (_tabContracts != null) _tabContracts.text = Loc.Get("ui.character.tab.contracts");
            if (_tabInventory != null) _tabInventory.text = Loc.Get("ui.character.tab.inventory");
            if (_tabQuests != null) _tabQuests.text = Loc.Get("ui.character.tab.quests");
            if (_characterNameLabel != null) _characterNameLabel.text = Loc.Get("ui.character.label.player");
            if (_locationLabel != null) _locationLabel.text = Loc.Get("ui.character.location");
            if (_closeBtn != null) _closeBtn.text = Loc.Get("ui.character.btn.close");
            if (_acceptQuestBtn != null) _acceptQuestBtn.text = Loc.Get("ui.character.btn.accept");
            if (_rejectQuestBtn != null) _rejectQuestBtn.text = Loc.Get("ui.character.btn.reject");
            if (_messageLabel != null) _messageLabel.text = Loc.Get("ui.character.welcome");
            // Section title overrides — query by className
            OverrideSectionTitles();

            _knowledgeFactionsList = _root.Q<ListView>("knowledge-factions-list");
            _knowledgeNpcList = _root.Q<ListView>("knowledge-npc-list");
            _knowledgeSkillsList = _root.Q<ListView>("knowledge-skills-list");
            _knowledgeRecipesList = _root.Q<ListView>("knowledge-recipes-list");
            _knowledgeFactoriesList = _root.Q<ListView>("knowledge-factories-list"); // T-KNFACT01
            _inventoryList = _root.Q<ListView>("inventory-list");
            _questsActiveList = _root.Q<ListView>("quests-active-list");
            _questsCompletedList = _root.Q<ListView>("quests-completed-list");
            _questsFailedList = _root.Q<ListView>("quests-failed-list");
            _questsDiscoveredList = _root.Q<ListView>("quests-discovered-list");

            // Quest journal redesign: compact master list on the left, detail pane on the right.
            _questsList = _root.Q<ListView>("quests-list");
            _questsFilterActive = _root.Q<Button>("quests-filter-active");
            _questsFilterCompleted = _root.Q<Button>("quests-filter-completed");
            _questsFilterDiscovered = _root.Q<Button>("quests-filter-discovered");
            _questTrackBtn = _root.Q<Button>("quest-track-btn");
            _questRejectBtn = _root.Q<Button>("quest-reject-btn");
            _questAcceptBtn = _root.Q<Button>("quest-accept-btn");
            _questDetailTitle = _root.Q<Label>("quest-detail-title");
            _questDetailState = _root.Q<Label>("quest-detail-state");
            _questDetailProgress = _root.Q<Label>("quest-detail-progress");
            _questObjectivesContainer = _root.Q<VisualElement>("quest-objectives-container");

            _acceptQuestBtn = _root.Q<Button>("accept-quest-btn");
            _rejectQuestBtn = _root.Q<Button>("reject-quest-btn");
            _closeBtn = _root.Q<Button>("close-btn");

            _filterSource          = _root.Q<DropdownField>("filter-source");
            _filterState           = _root.Q<DropdownField>("filter-state");
            _filterSearch          = _root.Q<TextField>("filter-search");

            _statName              = _root.Q<Label>("stat-name");
            _statLevel             = _root.Q<Label>("stat-level");
            _statXp                = _root.Q<Label>("stat-xp");
            _statCredits           = _root.Q<Label>("stat-credits");
            _statDebt              = _root.Q<Label>("stat-debt");
            _statActiveContracts   = _root.Q<Label>("stat-active-contracts");

            _shipName              = _root.Q<Label>("ship-name");
            _shipState             = _root.Q<Label>("ship-state");
            _shipSpeed             = _root.Q<Label>("ship-speed");
            _shipFuel              = _root.Q<Label>("ship-fuel");
            _shipCargo             = _root.Q<Label>("ship-cargo");

            // ---- Tab subscriptions ----
            if (_tabCharacter != null) _tabCharacter.clicked += () => SwitchTab("character");
            if (_tabShip != null) _tabShip.clicked += () => SwitchTab("ship");
            if (_tabKnowledge != null) _tabKnowledge.clicked += () => SwitchTab("knowledge");
            if (_tabContracts != null) _tabContracts.clicked += () => SwitchTab("contracts");
            if (_tabInventory != null) _tabInventory.clicked += () => SwitchTab("inventory");
            if (_tabQuests != null) _tabQuests.clicked += () => SwitchTab("quests");

            // ---- Action buttons ----
            if (_closeBtn != null) _closeBtn.clicked += OnCloseClicked;
            if (_acceptQuestBtn != null) _acceptQuestBtn.clicked += OnAcceptQuestClicked;
            if (_rejectQuestBtn != null) _rejectQuestBtn.clicked += OnRejectQuestClicked;
            // T-P19: Accept/Complete/Fail для контрактов переехали в ContractsTab.BuildUI

            // T-P19: ContractsTab вынесен — BuildUI делает ListView setup + подписку + кнопки.
            _contractsTab = new ContractsTab();
            _contractsTab.BuildUI(this, _root, _filterSource, _filterState, _filterSearch,
                _creditsLabel, _messageLabel);

            // T-P19: InventoryTab вынесен — BuildUI делает ListView + detail labels + подписку.
                        _inventoryTab = new InventoryTab();
                        _inventoryTab.BuildUI(this, _root, _filterSource, _filterState, _filterSearch,
                            _creditsLabel, _messageLabel, _statCredits);

                        // T-KEY-08: MyShipsTab вынесен — вкладка "Мои корабли"
                        _myShipsTab = new MyShipsTab();
                        _myShipsTab.BuildUI(this, _root);

            // T-KNOWLEDGE-V2: Knowledge listviews (Фракции, NPC, Навыки, Рецепты)
            if (_knowledgeFactionsList != null)
            {
                _knowledgeFactionsList.makeItem = MakeReputationRow;
                _knowledgeFactionsList.bindItem = BindReputationRow;
                _knowledgeFactionsList.fixedItemHeight = 32;
            }
            if (_knowledgeNpcList != null)
            {
                _knowledgeNpcList.makeItem = MakeNpcAttitudeRow;
                _knowledgeNpcList.bindItem = BindNpcAttitudeRow;
                _knowledgeNpcList.fixedItemHeight = 28;
            }
            if (_knowledgeSkillsList != null)
            {
                _knowledgeSkillsList.makeItem = MakeKnowledgeSkillRow;
                _knowledgeSkillsList.bindItem = BindKnowledgeSkillRow;
                _knowledgeSkillsList.fixedItemHeight = 28;
            }
            if (_knowledgeRecipesList != null)
            {
                _knowledgeRecipesList.makeItem = MakeKnowledgeRecipeRow;
                _knowledgeRecipesList.bindItem = BindKnowledgeRecipeRow;
                _knowledgeRecipesList.fixedItemHeight = 28;
            }
            if (_knowledgeFactoriesList != null) // T-KNFACT01
            {
                _knowledgeFactoriesList.makeItem = MakeKnowledgeFactoryRow;
                _knowledgeFactoriesList.bindItem = BindKnowledgeFactoryRow;
                _knowledgeFactoriesList.fixedItemHeight = 28;
                _knowledgeFactoriesList.selectionType = SelectionType.Single;
                _knowledgeFactoriesList.selectionChanged += selectedItems =>
                {
                    // Клик по строке завода → карта на заводе (как диплинк CN «НА КАРТЕ»).
                    var idx = FindSelectedItemIndex<FactoryKnowledgeItem>(_knowledgeFactoriesList, selectedItems);
                    if (idx >= 0 && idx < _factoriesKnowledgeCache.Count)
                        OpenFactoryOnChart(_factoriesKnowledgeCache[idx].factoryId);
                };
            }

            // ---- Quest journal: filtered master list + selected detail pane ----
            SetupQuestJournal();

            // ---- ListView: legacy quest lists (kept for backward compatibility) ----
            // These references are null with the redesigned UXML and are intentionally no-op.
            // T-Q11: каждый список (active/completed/failed/discovered) имеет один factory.
            // per-row state badge CSS class берётся из QuestListItem.stateBadge.
            SetupQuestListView(_questsActiveList, ref _questsActiveCache);
            SetupQuestListView(_questsCompletedList, ref _questsCompletedCache);
            SetupQuestListView(_questsFailedList, ref _questsFailedCache);
            // Discovered — отдельный ListView с selectionChanged (Accept-кнопка работает per row).
            if (_questsDiscoveredList != null)
            {
            _questsDiscoveredList.makeItem = MakeQuestRow;
            _questsDiscoveredList.bindItem = BindQuestRow;
            _questsDiscoveredList.unbindItem = UnbindQuestRow;
            _questsDiscoveredList.fixedItemHeight =64;  // T-Q21 fix: см. SetupQuestListView.
            _questsDiscoveredList.selectionType = SelectionType.Single;
            _questsDiscoveredList.selectedIndex = -1;
            _questsDiscoveredList.selectionChanged += selectedItems =>
            {
            _selectedDiscoveredQuest = FindSelectedItemIndex<QuestListItem>(_questsDiscoveredList, selectedItems);
            if (_questsDiscoveredList != null) _questsDiscoveredList.Rebuild();
            };
            }

            // T-P17: clothing/modules containers setup + pre-populate
            // SESSION 2: InitEquipmentContainers удалён — containers используются напрямую из UXML
            // (ScrollView НЕ оборачиваем — каждый container уже имеет flex-grow: 1; min-height: 0).
            // T-P17: subscribe to EquipmentClientState (M2) for live updates
            SubscribeEquipment();

            // SESSION 2: pre-populate caches + rebuild containers
            InitEquipmentCache(_clothingCache, 0, 10, false);
            InitEquipmentCache(_modulesCache, 10, 3, true);
            RebuildEquipmentListView();
            // Skills: Resources.LoadAll -> LOCKED state.
            InitSkillsCache();
            RebuildSkillsListView();
            // T-INP-08: filter chip handlers (вызов пропущен в прошлой сессии — fix сейчас)
            InitSkillFilterChips();
            // T-INP-09: кнопка [ИЗУЧИТЬ НАВЫК] → SkillTreeWindow overlay
            InitOpenSkillTreeButton();
            // T-SOC-01: кнопка [ИЗУЧИТЬ НАВЫК] (социальные) → SocialSkillTreeWindow overlay
            InitOpenSocialSkillTreeButton();
            // T-CUS-06: кнопка [ИЗМЕНИТЬ ВНЕШНОСТЬ] → CustomisationWindow overlay (выбор М/Ж + L3/L4)
            InitOpenCustomisationButton();

            // ---- Filter change callback (общий для Contracts и Inventory) ----
            if (_filterSearch != null)
            {
                _filterSearch.RegisterValueChangedCallback(evt =>
                {
                    if (_activeTab == "contracts" && _contractsTab != null) _contractsTab.ApplyFilters();
                    else if (_activeTab == "inventory" && _inventoryTab != null) _inventoryTab.ApplyFilters();
                });
            }
            // T-P19: dropdown source (тип предмета) — триггерит ApplyFilters для инвентаря
            if (_filterSource != null)
            {
                _filterSource.RegisterValueChangedCallback(evt =>
                {
                    if (_activeTab == "inventory" && _inventoryTab != null) _inventoryTab.ApplyFilters();
                });
            }

            // T-P19: ContractClientState subscription переехал в ContractsTab.BuildUI.
            // InventoryClientState subscription — в InventoryTab.BuildUI.

            // T-Q13: subscribe to ReputationClientState + NpcAttitudeClientState (idempotent).
            // Синглтоны создаются scene-placed в BootstrapScene (рядом с [QuestClientState]).
            // Если null — Update() lazy-подпишется.
            SubscribeReputation();
            SubscribeNpcAttitude();
            if (ReputationClientState.Instance == null)
            {
            Debug.LogWarning("[CharacterWindow] ReputationClientState.Instance == null на момент EnsureBuilt — Update() lazy-подпишется");
            }
            if (NpcAttitudeClientState.Instance == null)
            {
            Debug.LogWarning("[CharacterWindow] NpcAttitudeClientState.Instance == null на момент EnsureBuilt — Update() lazy-подпишется");
            }

            // ---- T-Q11: Subscribe to QuestClientState (Quest log + Discovered events) ----
            // QuestClientState singleton создаётся через RuntimeInitializeOnLoadMethod в его AutoSpawn,
            // плюс scene-placed в BootstrapScene — всегда есть к моменту EnsureBuilt.
            SubscribeQuestState();
            // T-Q21 fix: подписаться на QuestTracker.OnTrackChanged чтобы кнопки "Следить"/"Не следить" в списке
            // обновлялись когда игрок жмёт "Скрыть" прямо в HUD (или наоборот).
            SubscribeQuestTracker();

            // T-P14: Subscribe to SkillsClientState (M3) — refresh skill rows on snapshot/result.
            // T-P15 создаст UXML refs `skills-combat-list`/`skills-social-list`; T-P14 логика готова.
            SubscribeSkills();
            // T-P16: Subscribe to StatsClientState (M1) — refresh stat-row-progress on snapshot.
            SubscribeStats();
            if (QuestClientState.Instance == null)
            {
            Debug.LogWarning("[CharacterWindow] QuestClientState.Instance == null на момент EnsureBuilt — таб 'КВЕСТЫ' не будет обновляться (нормально до StartHost)");
            }

            // ---- Initial state ----
            SwitchTab(_activeTab);
            // BUGFIX: окно должно быть скрыто при старте (visibleOnStart=false),
            // но НЕ через SetVisible() — та дёргает Cursor.lockState.
            // Просто ставим display:none на main-container напрямую.
            if (_mainContainer != null)
                _mainContainer.style.display = visibleOnStart ? DisplayStyle.Flex : DisplayStyle.None;
            _doc.rootVisualElement.MarkDirtyRepaint();
            if (_doc.rootVisualElement != null)
            {
                _doc.rootVisualElement.schedule.Execute(() => _doc.rootVisualElement.MarkDirtyRepaint()).StartingIn(50);
            }
            _built = true;
        }

        // ============================================================
        // Tab switching
        // ============================================================

        private void SwitchTab(string tab)
        {
        _activeTab = tab;
        bool isCharacter = tab == "character";
        bool isShip = tab == "ship";
        bool isKnowledge = tab == "knowledge";
        bool isContracts = tab == "contracts";
        bool isInventory = tab == "inventory";
        bool isQuests = tab == "quests";

        // ---- Sections visibility ----
        if (_characterSection != null) _characterSection.style.display = isCharacter ? DisplayStyle.Flex : DisplayStyle.None;
        if (_shipSection != null) _shipSection.style.display = isShip ? DisplayStyle.Flex : DisplayStyle.None;
        if (_knowledgeSection != null) _knowledgeSection.style.display = isKnowledge ? DisplayStyle.Flex : DisplayStyle.None;
        // T-P19: Contracts/Inventory/Quests display переехали в табы
        if (_contractsSection != null) _contractsSection.style.display = isContracts ? DisplayStyle.Flex : DisplayStyle.None;
        if (_inventorySection != null) _inventorySection.style.display = isInventory ? DisplayStyle.Flex : DisplayStyle.None;
        if (_questsSection != null) _questsSection.style.display = isQuests ? DisplayStyle.Flex : DisplayStyle.None;

        // BUGFIX: display: none → flex — MarkDirtyRepaint через табы
        if (isContracts && _contractsTab != null) {
            _contractsTab.OnTabShown();
        }
        if (isInventory && _inventoryTab != null) {
            _inventoryTab.OnTabShown();
        }
        if (isQuests)
        {
        if (_questsActiveList != null) _questsActiveList.MarkDirtyRepaint();
        if (_questsCompletedList != null) _questsCompletedList.MarkDirtyRepaint();
        if (_questsFailedList != null) _questsFailedList.MarkDirtyRepaint();
        if (_questsDiscoveredList != null) _questsDiscoveredList.MarkDirtyRepaint();
        }
        SetActiveTabVisual(_tabCharacter, isCharacter);
        SetActiveTabVisual(_tabShip, isShip);
        SetActiveTabVisual(_tabKnowledge, isKnowledge);
        SetActiveTabVisual(_tabContracts, isContracts);
        SetActiveTabVisual(_tabInventory, isInventory);
        SetActiveTabVisual(_tabQuests, isQuests);

        // ---- Filters visibility + options ----
        // T-P19: фильтры показаны для контрактов И для инвентаря
        if (_filtersRow != null)
        {
            bool showFilters = isContracts || isInventory;
            _filtersRow.style.display = showFilters ? DisplayStyle.Flex : DisplayStyle.None;
        }
        // T-P19: Contract and inventory filters are owned by their tab controllers.

        // ---- Action buttons ----
        // T-P19: accept/complete/fail кнопки — переехали в ContractsTab.BuildUI
        // Quest actions now live in the right-hand detail pane.
        if (_acceptQuestBtn != null) _acceptQuestBtn.style.display = DisplayStyle.None;
        if (_rejectQuestBtn != null) _rejectQuestBtn.style.display = DisplayStyle.None;
        if (_closeBtn != null) _closeBtn.style.display = DisplayStyle.Flex; // всегда

        // ---- Refresh data for the active tab ----
        if (isCharacter) RefreshCharacterStats();
        if (isShip) {
            if (_myShipsTab != null) _myShipsTab.OnTabShown();
        }
        if (isKnowledge) { RefreshReputationCache(); RefreshNpcAttitudeCache(); RefreshSkillsKnowledgeCache(); RefreshRecipesKnowledgeCache(); RefreshFactoriesKnowledgeCache(); } // T-KNFACT01: +заводы
        // T-P19: Contracts/Inventory refresh — в OnTabShown табов
        if (isQuests) RefreshQuestsCache();
        }

        private static void SetActiveTabVisual(Button btn, bool isActive)
        {
            if (btn == null) return;
            if (isActive) btn.AddToClassList("active");
            else          btn.RemoveFromClassList("active");
        }

        // ============================================================
        // Filter configuration per tab
        // ============================================================

        // Initialized lazily in Awake() — Loc.Get() нельзя вызывать в field initializer (конструкторе)
        private List<string> _inventoryFilterSourceOptionsCache;  // динамически по ItemType
        private List<string> _inventoryFilterStateOptions;



        private void ConfigureInventoryFilters()
        {
            // Build dynamic options: "Все типы" + все 8 ItemType (ItemTypeNames)
            if (_inventoryFilterSourceOptionsCache == null)
            {
                _inventoryFilterSourceOptionsCache = new List<string> { Loc.Get("ui.character.filter.all_types") };
                foreach (ItemType t in Enum.GetValues(typeof(ItemType)))
                {
                    _inventoryFilterSourceOptionsCache.Add(ItemTypeNames.GetDisplayName(t));
                }
            }
            if (_filterSource != null)
            {
                _filterSource.choices = _inventoryFilterSourceOptionsCache;
                if (!_inventoryFilterSourceOptionsCache.Contains(_filterSource.value))
                    _filterSource.value = Loc.Get("ui.character.filter.all_types");
            }
            if (_filterState != null)
            {
                // Для инвентаря state-фильтр не имеет смысла — скрываем.
                _filterState.style.display = DisplayStyle.None;
            }
        }

        // ============================================================
        // Section refresh: character
        // ============================================================

        // ────────────────────────────────
        //  Time Info (header label)
        // ────────────────────────────────

        private float _lastTimeInfoRefresh = -999f;
        private const float TIME_INFO_REFRESH_INTERVAL = 2f;

        private void RefreshTimeInfo()
        {
            if (_timeInfoLabel == null) return;
            if (Time.time - _lastTimeInfoRefresh < TIME_INFO_REFRESH_INTERVAL) return;
            _lastTimeInfoRefresh = Time.time;

            var swc = ProjectC.Core.ServerWeatherController.Instance;
            if (swc == null)
            {
                _timeInfoLabel.text = "—";
                return;
            }

            var gt = swc.CurrentGameTime;
            int hour = Mathf.FloorToInt(swc.TimeOfDay);
            int minute = Mathf.FloorToInt((swc.TimeOfDay - hour) * 60f);

            string weekdayName = swc.GetWeekdayName(gt.Weekday);
            string monthName = swc.GetMonthName(gt.Month);

            string phaseName = "";
            var dc = ProjectC.Core.DayNightController.Instance;
            if (dc != null && dc.CurrentPhase != null)
                phaseName = $" | {dc.CurrentPhase.phaseName}";

            _timeInfoLabel.text =
                $"{weekdayName}, {gt.Day}-й день {monthName}, год {gt.Year} | {hour:D2}:{minute:D2}{phaseName}";
        }

        private void RefreshCharacterStats()
        {
            if (_localPlayer == null) FindLocalPlayer();

            // Имя
            if (_statName != null)
            {
                _statName.text = _localPlayer != null
                    ? (_localPlayer.IsLocalPlayer ? Loc.Get("ui.character.player_owner") : Loc.Get("ui.character.player"))
                    : Loc.Get("ui.character.no_data");
            }
            // Уровень / опыт — плейсхолдеры (отдельный тикет: серверная модель уровней)
            if (_statLevel != null) _statLevel.text = "1";
            if (_statXp    != null) _statXp.text    = "0";

            // Кредиты — берём из MarketClientState (single source of truth, как в MarketWindow)
            if (_statCredits != null)
            {
                var ms = MarketClientState.Instance;
                if (ms != null && ms.CurrentSnapshot.HasValue)
                    _statCredits.text = $"{ms.CurrentSnapshot.Value.credits:F0} CR";
                else
                    _statCredits.text = "0 CR";
            }

            // Долг — из ContractClientState.CurrentSnapshot
            if (_statDebt != null)
            {
                var cs = ContractClientState.Instance;
                float debt = (cs != null && cs.CurrentSnapshot.HasValue) ? cs.CurrentSnapshot.Value.debtAmount : 0f;
                _statDebt.text = $"{debt:F0} CR";
                _statDebt.RemoveFromClassList("debt-warn");
                _statDebt.RemoveFromClassList("debt-danger");
                if (debt > 1000f)       _statDebt.AddToClassList("debt-danger");
                else if (debt > 100f)   _statDebt.AddToClassList("debt-warn");
            }

            // Активные контракты
            if (_statActiveContracts != null)
            {
                var cs = ContractClientState.Instance;
                int active = (cs != null && cs.CurrentSnapshot.HasValue)
                    ? (cs.CurrentSnapshot.Value.active?.Length ?? 0)
                    : 0;
                _statActiveContracts.text = active.ToString();
            }
        }

        // ============================================================
        // Section refresh: ship
        // ============================================================

        private void RefreshShipStats()
                {
                    // T-KEY-08: делегировано в MyShipsTab.OnTabShown. Метод оставлен как no-op
                    // для backward compat с возможными вызывающими (если есть).
                }

        // ============================================================
        // T-Q13: Section refresh: reputation (read from ReputationClientState)
        // ============================================================

        private void RefreshReputationCache()
        {
            using var refreshScope = RefreshReputationMarker.Auto();
            _reputationCache.Clear();
            var repState = ReputationClientState.Instance;

            if (repState == null || !repState.CurrentReputation.HasValue)
            {
                // Snapshot ещё не пришёл — показываем пусто (knowledge-based, нет смысла в fallback)
                if (Debug.isDebugBuild) Debug.Log("[CharacterWindow] RefreshReputationCache: no snapshot yet, showing empty");
            }
            else
            {
                var entries = repState.CurrentReputation.Value.entries;
                var knownIds = repState.KnownFactionIds;
                if (entries != null && knownIds != null)
                {
                    for (int i = 0; i < entries.Length; i++)
                    {
                        var e = entries[i];
                        byte factionByte = e.faction;
                        // T-KNOW: only known factions
                        if (!knownIds.Contains(factionByte)) continue;

                        var factionDef = ProjectC.Knowledge.FactionCatalog.Instance?.GetByWireId(factionByte);
                        _reputationCache.Add(new ReputationListItem
                        {
                            factionId = factionDef != null ? factionDef.EffectiveFactionKey : factionByte.ToString(),
                            displayName = factionDef != null ? factionDef.displayName : factionByte.ToString(),
                            value = e.value,
                            color = factionDef != null ? factionDef.color : new Color(0.5f, 0.5f, 0.5f)
                        });
                    }
                }

                if (_reputationCache.Count == 0)
                {
                    // Если после фильтрации пусто — показываем Neutral через registry mapping.
                    var neutralDef = ProjectC.Knowledge.FactionCatalog.Instance?.Get(FactionId.Neutral);
                    int neutralWireId = neutralDef != null ? neutralDef.EffectiveWireId : 0;
                    _reputationCache.Add(new ReputationListItem
                    {
                        factionId = neutralDef != null ? neutralDef.EffectiveFactionKey : "Neutral",
                        displayName = neutralDef != null ? neutralDef.displayName : "Neutral",
                        value = GetRepValueForFaction(repState.CurrentReputation.Value.entries, (byte)neutralWireId),
                        color = neutralDef != null ? neutralDef.color : new Color(0.5f, 0.5f, 0.5f)
                    });
                }
            }
            if (_knowledgeFactionsList != null)
            {
                _knowledgeFactionsList.itemsSource = _reputationCache;
                _knowledgeFactionsList.Rebuild();
            }
        }

        /// <summary>T-KNOW: найти значение репутации для конкретной фракции в массиве entries.</summary>
        private static int GetRepValueForFaction(ReputationEntryDto[] entries, byte factionId)
        {
            if (entries == null) return 0;
            for (int i = 0; i < entries.Length; i++)
            {
                if (entries[i].faction == factionId) return entries[i].value;
            }
            return 0;
        }

        // T-KNOWLEDGE-V2: handlers + refresh для NpcAttitude под-секции.
        private void HandleReputationSnapshot(ReputationSnapshotDto snapshot)
        {
            if (_activeTab != "knowledge" || !IsVisible()) return;
            RefreshReputationCache();
            if (_messageLabel != null)
            {
                _messageLabel.text = snapshot.entries != null
                    ? Loc.Format("ui.character.factions_count", snapshot.entries.Length)
                    : Loc.Get("ui.character.no_reputation");
                _messageLabel.style.color = new StyleColor(new Color(0.9f, 0.9f, 0.9f));
            }
        }

        private void HandleNpcAttitudeSnapshot(NpcAttitudeSnapshotDto snapshot)
        {
            if (_activeTab != "knowledge" || !IsVisible()) return;
            RefreshNpcAttitudeCache();
            if (_messageLabel != null)
            {
                _messageLabel.text = snapshot.entries != null
                    ? Loc.Format("ui.character.attitudes_count", snapshot.entries.Length)
                    : Loc.Get("ui.character.no_attitude");
                _messageLabel.style.color = new StyleColor(new Color(0.9f, 0.9f, 0.9f));
            }
        }

        private void RefreshNpcAttitudeCache()
        {
            using var refreshScope = RefreshNpcAttitudeMarker.Auto();
            _npcAttitudeCache.Clear();
            var attState = NpcAttitudeClientState.Instance;
            if (attState != null && attState.CurrentNpcAttitude.HasValue)
            {
                var entries = attState.CurrentNpcAttitude.Value.entries;
                var knownNpcIds = attState.KnownNpcIds;
                if (entries != null && knownNpcIds != null)
                {
                    for (int i = 0; i < entries.Length; i++)
                    {
                        var e = entries[i];
                        // T-KNOW: only known NPC
                        if (!knownNpcIds.Contains(e.npcId)) continue;

                        // T-P19: красивое имя вместо raw npcId
                        string displayName = FormatNpcDisplayName(e.npcId);
                        Color c = e.value > 0
                            ? new Color(0.5f, 0.85f, 0.5f)
                            : (e.value < 0 ? new Color(0.95f, 0.4f, 0.4f) : new Color(0.7f, 0.7f, 0.7f));
                        _npcAttitudeCache.Add(new NpcAttitudeListItem
                        {
                            npcId = e.npcId,
                            displayName = displayName,
                            value = e.value,
                            color = c
                        });
                    }
                }
            }
            if (_knowledgeNpcList != null)
            {
                _knowledgeNpcList.itemsSource = _npcAttitudeCache;
                _knowledgeNpcList.Rebuild();
            }
            // T-QKN01: пустое состояние (раньше — молча пустой список).
            SetKnowledgeEmptyNote("knowledge-npc-empty", _npcAttitudeCache.Count == 0,
                "ui.character.knowledge.npc_empty", "Знакомых людей пока нет — заговорите с кем-нибудь (E).");
        }

        // T-P19/T-NAME01: единый резолвер имени (снапшот → локальный NPC → ассет → короткий fallback).
        private static string FormatNpcDisplayName(string npcId)
        {
            return ProjectC.Quests.NpcNameResolver.GetDisplayName(npcId);
        }

        // ============================================================
        // Section refresh: inventory (read from InventoryClientState — v2)
        // ============================================================
        //
        // ⚠️ T-P19 / T-INV-STACK01: ЭТОТ БЛОК — LEGACY, НЕ ПОДКЛЮЧЁН.
        // Вкладка ИНВЕНТАРЬ живёт в InventoryTab.cs (свои подписки + кэш + строки).
        // Методы ниже оставлены только для истории; не вызывать их: они группируют
        // предметы по itemId и игнорируют стаки (см. docs .../90_ICONS_AND_STACKS.md).
        // Удаление — отдельный cleanup-тикет.

        private void RefreshInventoryCache()
        {
            _inventoryTab.InventoryCache.Clear();
            if (_localPlayer == null) FindLocalPlayer();

            var invState = ProjectC.Items.Client.InventoryClientState.Instance;
            if (invState == null || !invState.CurrentSnapshot.HasValue)
            {
                // Данных ещё нет — пустой кэш. UI покажет пустой список.
                // СESSION 2 ROLLBACK: вернулись к ListView (было рабочее)
                if (_inventoryList != null)
                {
                    if (!ReferenceEquals(_inventoryList.itemsSource, _inventoryTab.InventoryCache))
                        _inventoryList.itemsSource = _inventoryTab.InventoryCache;
                    _inventoryList.RefreshItems();
                }
                return;
            }

            var snap = invState.CurrentSnapshot.Value;
            var items = snap.items;
            if (items == null)
            {
                if (_inventoryList != null)
                {
                    if (!ReferenceEquals(_inventoryList.itemsSource, _inventoryTab.InventoryCache))
                        _inventoryList.itemsSource = _inventoryTab.InventoryCache;
                    _inventoryList.RefreshItems();
                }
                return;
            }

            // Группируем по (itemId) — если несколько стеков одного предмета,
            // суммируем quantity.
            var groups = new Dictionary<int, (int totalQty, InventoryItemDto first)>();
            foreach (var dto in items)
            {
                if (dto.itemId <= 0) continue;
                if (groups.TryGetValue(dto.itemId, out var existing))
                {
                    groups[dto.itemId] = (existing.totalQty + dto.quantity, existing.first);
                }
                else
                {
                    groups[dto.itemId] = (dto.quantity, dto);
                }
            }

            // T-P19 refactor: сортировка по (ItemType, displayName) — категории сгруппированы,
            // внутри категории — алфавитный порядок. Потерялась при рефакторе f136fd5.
            // Dictionary не гарантирует порядка, поэтому сортируем явно.
            var sortedGroups = groups
                .Select(kvp => new { kvp.Key, Value = kvp.Value })
                .OrderBy(x => (int)x.Value.first.type)
                .ThenBy(x =>
                {
                    var def = invState.GetItemDefinition(x.Value.first.itemId);
                    return def != null ? def.itemName : $"Item#{x.Value.first.itemId}";
                }, System.StringComparer.OrdinalIgnoreCase);

            foreach (var entry in sortedGroups)
            {
                var first = entry.Value.first;
                ItemData def = invState.GetItemDefinition(first.itemId);
                _inventoryTab.InventoryCache.Add(new InventoryTab.InventoryListItem
                {
                    itemId      = first.itemId.ToString(),
                    displayName = def != null ? def.itemName : $"Item#{first.itemId}",
                    type        = (ItemType)first.type,
                    quantity    = entry.Value.totalQty,
                    icon        = def != null ? def.icon : null,
                });
            }

            // СESSION 2 ROLLBACK: ListView itemsSource
            if (_inventoryList != null)
            {
                if (!ReferenceEquals(_inventoryList.itemsSource, _inventoryTab.InventoryCache))
                    _inventoryList.itemsSource = _inventoryTab.InventoryCache;
                _inventoryList.RefreshItems();
            }
        }

        /// <summary>
        /// Phase 5 (INVENTORY_V2_REFACTOR.md): реакция на новый snapshot инвентаря.
        /// Если активен таб "Инвентарь" — обновляем UI (cache + filters + rebuild).
        /// </summary>
        private void HandleInventorySnapshotUpdated(InventorySnapshotDto snap)
        {
            // DIAG (bug report 2026-06-05): P-таб пуст при chest-add, но TAB обновляется.
            // Логируем чтобы понять — cache заполняется, _inventoryList != null?
            Debug.Log($"[CharacterWindow] HandleInventorySnapshotUpdated: items={(snap.items!=null?snap.items.Length:0)}, activeTab={_activeTab}, _inventoryList={(_inventoryList!=null?"OK":"NULL")}, cacheBefore={_inventoryTab.InventoryCache.Count}");

            // Cross-tab: обновляем общий credits в header, если есть
            if (_creditsLabel != null)
            {
                _creditsLabel.text = Loc.Format("ui.character.credits_label", snap.credits);
            }
            if (_statCredits != null)
            {
                _statCredits.text = $"{snap.credits:F0} CR";
            }

            // FIX (bug report 2026-06-05): refresh cache UNCONDITIONALLY, не только при _activeTab == "inventory".
            // Причина: cache читает InventoryClientState.CurrentSnapshot (он ВСЕГДА обновлён).
            // Если не обновлять при неактивном табе, при следующем SwitchTab("inventory")
            // мы прочитаем stale cache. (ApplyInventoryFilters будет применять фильтры, RefreshInventoryCache перечитает.)
            // Сейчас безусловный refresh — SwitchTab всё равно пересоздаст UI.
            RefreshInventoryCache();
            if (_activeTab == "inventory")
            {
                ApplyInventoryFilters();
            }
        }

        /// <summary>
        /// Phase 5 (INVENTORY_V2_REFACTOR.md): реакция на результат операции (Pickup/Drop/Move/Use).
        /// Показываем feedback в message label — UNCONDITIONALLY (cross-tab, см. pitfall #11
        /// unity-v2-subsystem-migration skill).
        /// </summary>
        private void HandleInventoryResultReceived(InventoryResultDto result)
        {
            if (_messageLabel == null) return;

            if (!IsVisible()) return;  // не спамим в скрытом окне

            string msg = !string.IsNullOrEmpty(result.message)
                ? result.message
                : ProjectC.Items.Client.InventoryClientState.LocalizeResultCode(
                    (ProjectC.Items.Dto.InventoryResultCode)result.code);

            _messageLabel.text = msg;
            _messageLabel.style.color = result.IsSuccess
                ? new StyleColor(new Color(0.4f, 0.95f, 0.4f))
                : new StyleColor(new Color(0.95f, 0.4f, 0.4f));
        }

        // ============================================================
        // Row factories: contracts (реюз MarketWindow)
        // ============================================================





        // ============================================================
        // Row factories: inventory (legacy MakeInventoryRow/BindInventoryRow
        // заменены на MakeManualInventoryRow для ScrollView-based render)
        // ============================================================
        /// <summary>
        /// SESSION 2 fix: equip item прямо из inventory через reflection RPC.
        /// Принимает ItemData (уже резолвленный из _itemDatabase), а не string-id,
        /// потому что ID из InventoryClientState может НЕ совпадать с EquipmentServer ID.
        /// </summary>
        private void OnEquipFromInventoryClicked(ProjectC.Items.ItemData def)
        {
            try
            {
                if (def == null) { Debug.LogWarning("[CharacterWindow] item is null"); return; }
                ProjectC.Equipment.EquipSlot slot = ProjectC.Equipment.EquipSlot.None;
                if (def is ProjectC.Equipment.ClothingItemData c) slot = c.slot;
                else if (def is ProjectC.Equipment.ModuleItemData m) slot = m.slot;
                if (slot == ProjectC.Equipment.EquipSlot.None) { Debug.LogWarning("[CharacterWindow] item not equipable"); return; }

                // Резолвим EquipmentServer ID — ищем в _itemDatabase по ItemData reference.
                int itemId = -1;
                var invDbField = typeof(ProjectC.Items.InventoryWorld).GetField("_itemDatabase", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                var invDb = invDbField?.GetValue(ProjectC.Items.InventoryWorld.Instance) as System.Collections.Generic.Dictionary<int, ProjectC.Items.ItemData>;
                if (invDb != null)
                {
                    foreach (var kvp in invDb)
                    {
                        if (kvp.Value == def) { itemId = kvp.Key; break; }
                    }
                }
                if (itemId <= 0) { Debug.LogWarning("[CharacterWindow] item not found in db"); return; }

                var t = System.Type.GetType("ProjectC.Equipment.EquipmentServer, Assembly-CSharp");
                if (t == null) { Debug.LogWarning("[CharacterWindow] EquipmentServer type not found"); return; }
                var inst = t.GetProperty("Instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.GetValue(null);
                if (inst == null) { Debug.LogWarning("[CharacterWindow] EquipmentServer.Instance is null"); return; }
                var mi = t.GetMethod("RequestEquipRpc");
                if (mi == null) { Debug.LogWarning("[CharacterWindow] RequestEquipRpc not found"); return; }
                var rpcParams = System.Activator.CreateInstance(typeof(Unity.Netcode.RpcParams));
                mi.Invoke(inst, new object[] { itemId, slot, rpcParams });
                Debug.Log($"[CharacterWindow] RequestEquipRpc from inventory: itemId={itemId} slot={slot} name={def.itemName}");
            }
            catch (System.Exception ex) { Debug.LogWarning($"[CharacterWindow] OnEquipFromInventoryClicked error: {ex.Message}"); }
        }

        // SESSION 2: при выборе предмета в инвентаре — обновить detail panel справа.
        private void OnInventorySelectionChanged(System.Collections.Generic.IEnumerable<object> selectedItems)
        {
            if (selectedItems == null) return;
            if (_inventoryList == null) return;
            int selectedIdx = _inventoryList.selectedIndex;
            if (selectedIdx < 0 || selectedIdx >= _inventoryTab.InventoryCache.Count)
            {
                ClearInventoryDetail();
                return;
            }
            var item = _inventoryTab.InventoryCache[selectedIdx];
            UpdateInventoryDetail(item);
        }

        private void ClearInventoryDetail()
        {
            if (_invDetailName != null) _invDetailName.text = Loc.Get("ui.character.select_item_left");
            if (_invDetailType != null) _invDetailType.text = "—";
            if (_invDetailWeight != null) _invDetailWeight.text = "—";
            if (_invDetailStat != null) _invDetailStat.text = "—";
            if (_invDetailDesc != null) _invDetailDesc.text = "—";
        }

        private void UpdateInventoryDetail(InventoryTab.InventoryListItem item)
        {
            // Резолвим ItemData для деталей
            ProjectC.Items.ItemData def = null;
            if (int.TryParse(item.itemId, out int parsedId))
            {
                def = ProjectC.Items.InventoryWorld.Instance?.GetItemDefinition(parsedId);
            }
            if (def == null)
            {
                var invDbField = typeof(ProjectC.Items.InventoryWorld).GetField("_itemDatabase", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                var invDb = invDbField?.GetValue(ProjectC.Items.InventoryWorld.Instance) as System.Collections.Generic.Dictionary<int, ProjectC.Items.ItemData>;
                if (invDb != null)
                {
                    foreach (var kvp in invDb)
                    {
                        if (kvp.Value != null && kvp.Value.itemName == item.displayName) { def = kvp.Value; break; }
                    }
                }
            }

            if (_invDetailType != null) _invDetailType.text = Loc.Format("ui.character.inv_type", ItemTypeNames.GetDisplayName(item.type));
            if (_invDetailWeight != null) _invDetailWeight.text = Loc.Format("ui.character.inv_weight", (def != null ? def.weightKg : 0));
            if (_invDetailDesc != null) _invDetailDesc.text = def != null && !string.IsNullOrEmpty(def.description) ? def.description : "";

            // Stat bonuses для ClothingItemData/ModuleItemData
            if (_invDetailStat != null)
            {
                if (def is ProjectC.Equipment.ClothingItemData c)
                {
                    string sb = Loc.Get("ui.character.bonuses");
                    if (c.strengthBonus != 0) sb += $"STR {(c.strengthBonus>=0?"+":"")}{c.strengthBonus:F0} ";
                    if (c.dexterityBonus != 0) sb += $"DEX {(c.dexterityBonus>=0?"+":"")}{c.dexterityBonus:F0} ";
                    if (c.intelligenceBonus != 0) sb += $"INT {(c.intelligenceBonus>=0?"+":"")}{c.intelligenceBonus:F0} ";
                    if (c.strengthMultiplier != 0) sb += $"\nSTR ×{(c.strengthMultiplier):F2} ";
                    if (c.dexterityMultiplier != 0) sb += $"\nDEX ×{(c.dexterityMultiplier):F2} ";
                    if (c.intelligenceMultiplier != 0) sb += $"\nINT ×{(c.intelligenceMultiplier):F2} ";
                    _invDetailStat.text = sb;
                }
                else if (def is ProjectC.Equipment.ModuleItemData m)
                {
                    string sb = Loc.Get("ui.character.bonuses");
                    if (m.strengthBonus != 0) sb += $"STR {(m.strengthBonus>=0?"+":"")}{m.strengthBonus:F0} ";
                    if (m.dexterityBonus != 0) sb += $"DEX {(m.dexterityBonus>=0?"+":"")}{m.dexterityBonus:F0} ";
                    if (m.intelligenceBonus != 0) sb += $"INT {(m.intelligenceBonus>=0?"+":"")}{m.intelligenceBonus:F0} ";
                    if (m.weaponDamageBonus != 0) sb += $"\nWeapon DMG +{m.weaponDamageBonus:F0}";
                    if (m.sensorRangeBonus != 0) sb += $"\nSensor +{m.sensorRangeBonus:F0}";
                    if (m.craftingSpeedMultiplier != 0) sb += $"\nCraft ×{m.craftingSpeedMultiplier:F2}";
                    _invDetailStat.text = sb;
                }
                else
                {
                    _invDetailStat.text = "—";
                }
            }
        }

        // ============================================================
        // Row factories: inventory (восстановлено)
        // ============================================================

        private VisualElement MakeInventoryRow()
        {
            var row = new VisualElement();
            row.AddToClassList("inventory-row");
            var icon = new VisualElement { name = "row-icon" }; icon.AddToClassList("inventory-icon"); row.Add(icon);
            var name = new Label { name = "row-name" }; name.AddToClassList("inventory-name"); row.Add(name);
            var type = new Label { name = "row-type" }; type.AddToClassList("inventory-type"); row.Add(type);
            var qty  = new Label { name = "row-qty"  }; qty.AddToClassList("inventory-qty");   row.Add(qty);
            var equipBtn = new VisualElement { name = "row-equip-btn" };
            equipBtn.AddToClassList("inventory-equip-btn");
            var equipLabel = new Label { name = "row-equip-label", text = Loc.Get("ui.character.equip") };
            equipLabel.AddToClassList("inventory-equip-label");
            equipBtn.Add(equipLabel);
            row.Add(equipBtn);
            return row;
        }

        private void BindInventoryRow(VisualElement row, int index)
        {
            if (_inventoryList == null) return;
            var src = _inventoryList.itemsSource;
            if (src is List<InventoryTab.InventoryListItem> list)
            {
                if (index < 0 || index >= list.Count) return;
                var item = list[index];
                var icon = row.Q<VisualElement>("row-icon");
                if (item.icon != null)
                    icon.style.backgroundImage = new StyleBackground(item.icon);
                else
                    icon.style.backgroundImage = new StyleBackground(StyleKeyword.Null);
                row.Q<Label>("row-name").text = item.displayName;
                row.Q<Label>("row-type").text = ItemTypeNames.GetDisplayName(item.type);
                row.Q<Label>("row-qty").text  = $"×{item.quantity}";

                // SESSION 2: [НАДЕТЬ] для всех Equipment items
                var equipBtn = row.Q<VisualElement>("row-equip-btn");
                if (equipBtn == null) return;

                ProjectC.Items.ItemData def = null;
                if (int.TryParse(item.itemId, out int parsedItemId))
                {
                    def = ProjectC.Items.InventoryWorld.Instance?.GetItemDefinition(parsedItemId);
                }
                if (def == null && !string.IsNullOrEmpty(item.displayName))
                {
                    var invDbField = typeof(ProjectC.Items.InventoryWorld).GetField("_itemDatabase", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    var invDb = invDbField?.GetValue(ProjectC.Items.InventoryWorld.Instance) as System.Collections.Generic.Dictionary<int, ProjectC.Items.ItemData>;
                    if (invDb != null)
                    {
                        foreach (var kvp in invDb)
                        {
                            if (kvp.Value != null && (kvp.Value.itemName == item.displayName ||
                                kvp.Value.itemName.Contains(item.displayName) ||
                                item.displayName.Contains(kvp.Value.itemName)))
                            {
                                if (kvp.Value is ProjectC.Equipment.ClothingItemData || kvp.Value is ProjectC.Equipment.ModuleItemData)
                                { def = kvp.Value; break; }
                            }
                        }
                    }
                }
                bool isEquipable = def is ProjectC.Equipment.ClothingItemData || def is ProjectC.Equipment.ModuleItemData;
                if (!isEquipable && item.type == ProjectC.Items.ItemType.Equipment) isEquipable = true;

                if (isEquipable)
                {
                    equipBtn.style.display = DisplayStyle.Flex;
                    var capturedDef = def;
                    string capturedDisplayName = item.displayName;
                    // SESSION 2 fix: unregister old handler to avoid duplicates (ListView recycling)
                    equipBtn.UnregisterCallback<ClickEvent>(OnInventoryEquipBtnClick);
                    equipBtn.RegisterCallback<ClickEvent>(evt => {
                        Debug.Log("!!!!! EQUIP FROM INVENTORY !!!!! name=" + capturedDisplayName);
                        OnEquipFromInventoryClicked(capturedDef);
                        evt.StopPropagation();
                    });
                }
                else
                {
                    equipBtn.style.display = DisplayStyle.None;
                }
            }
        }

        private void OnInventoryEquipBtnClick(ClickEvent evt) { /* placeholder for Unregister */ }

        // ============================================================
        // Row factories: reputation (новый)
        // ============================================================

        private VisualElement MakeReputationRow()
        {
            var row = new VisualElement();
            row.AddToClassList("reputation-row");
            // T-INV-ICON01: иконка фракции (FactionDefinition.iconSprite)
            var icon = new VisualElement { name = "rep-icon" };
            icon.AddToClassList("knowledge-icon");
            row.Add(icon);
            var faction = new Label { name = "rep-faction" };
            faction.AddToClassList("rep-faction");
            row.Add(faction);
            var bar = new VisualElement { name = "rep-bar" };
            bar.AddToClassList("rep-bar");
            row.Add(bar);
            var negFill = new VisualElement { name = "rep-neg" };
            negFill.AddToClassList("rep-bar-neg");
            bar.Add(negFill);
            var center = new VisualElement { name = "rep-center" };
            center.AddToClassList("rep-bar-center");
            bar.Add(center);
            var posFill = new VisualElement { name = "rep-pos" };
            posFill.AddToClassList("rep-bar-pos");
            bar.Add(posFill);
            var spacer = new VisualElement();
            spacer.AddToClassList("rep-bar-spacer");
            bar.Add(spacer);
            var value = new Label { name = "rep-value" };
            value.AddToClassList("rep-value");
            row.Add(value);
            return row;
        }

        private void BindReputationRow(VisualElement row, int index)
        {
            if (_knowledgeFactionsList == null) return;
            var src = _knowledgeFactionsList.itemsSource as List<ReputationListItem>;
            if (src == null || index < 0 || index >= src.Count) return;
            var r = src[index];

            row.Q<Label>("rep-faction").text = r.displayName;
            row.Q<Label>("rep-value").text   = (r.value > 0 ? "+" : "") + r.value.ToString();

            // T-INV-ICON01: иконка фракции по factionId (fallback — пусто).
            var repIcon = row.Q<VisualElement>("rep-icon");
            if (repIcon != null)
                ItemIconResolver.Apply(repIcon, ItemIconResolver.GetFactionIcon(r.factionId));

            // Bar: center-zero, negative=red (left), positive=green (right).
            // Диапазон -100..+100 → 200 единиц, 0 = 50% от ширины бара.
            var negFill = row.Q<VisualElement>("rep-neg");
            var posFill = row.Q<VisualElement>("rep-pos");
            if (r.value < 0)
            {
                float negPct = Mathf.Clamp01(Mathf.Abs(r.value) / 100f) * 50f;
                negFill.style.width = new Length(negPct, LengthUnit.Percent);
                negFill.style.backgroundColor = new Color(0.85f, 0.2f, 0.2f);
                posFill.style.width = new Length(0, LengthUnit.Percent);
            }
            else
            {
                negFill.style.width = new Length(0, LengthUnit.Percent);
                float posPct = Mathf.Clamp01(r.value / 100f) * 50f;
                posFill.style.width = new Length(posPct, LengthUnit.Percent);
                posFill.style.backgroundColor = new Color(0.2f, 0.85f, 0.2f);
            }
        }

        // T-Q13: NpcAttitude row factory + binder.
        private VisualElement MakeNpcAttitudeRow()
        {
            var row = new VisualElement();
            row.AddToClassList("npc-attitude-row");
            var name  = new Label { name = "npc-att-name" }; name.AddToClassList("npc-att-name"); row.Add(name);
            // Center-zero bar (как reputation, но диапазон -100..+200)
            var bar = new VisualElement { name = "npc-att-bar" };
            bar.AddToClassList("rep-bar");
            row.Add(bar);
            var negFill = new VisualElement { name = "npc-att-neg" };
            negFill.AddToClassList("rep-bar-neg");
            bar.Add(negFill);
            var center = new VisualElement { name = "npc-att-center" };
            center.AddToClassList("rep-bar-center");
            bar.Add(center);
            var posFill = new VisualElement { name = "npc-att-pos" };
            posFill.AddToClassList("rep-bar-pos");
            bar.Add(posFill);
            var spacer = new VisualElement();
            spacer.AddToClassList("rep-bar-spacer");
            bar.Add(spacer);
            var value = new Label { name = "npc-att-value" };
            value.AddToClassList("rep-value");
            row.Add(value);
            return row;
        }

        private void BindNpcAttitudeRow(VisualElement row, int index)
        {
            if (_knowledgeNpcList == null) return;
            var src = _knowledgeNpcList.itemsSource as List<NpcAttitudeListItem>;
            if (src == null || index < 0 || index >= src.Count) return;
            var r = src[index];

            row.Q<Label>("npc-att-name").text = r.displayName;
            row.Q<Label>("npc-att-value").text = (r.value > 0 ? "+" : "") + r.value.ToString();

            // Bar: -100..+200 → 300 единиц, 0 = 33.33% от ширины.
            var negFill = row.Q<VisualElement>("npc-att-neg");
            var posFill = row.Q<VisualElement>("npc-att-pos");
            float total = 300f;
            float zeroPct = 100f / total; // 33.33%
            if (r.value < 0)
            {
                float negPct = Mathf.Clamp01(Mathf.Abs(r.value) / total) * 100f;
                negFill.style.width = new Length(negPct, LengthUnit.Percent);
                negFill.style.backgroundColor = new Color(0.85f, 0.25f, 0.25f);
                posFill.style.width = new Length(0, LengthUnit.Percent);
            }
            else
            {
                negFill.style.width = new Length(0, LengthUnit.Percent);
                float posPct = Mathf.Clamp01(r.value / total) * 100f;
                posFill.style.width = new Length(posPct, LengthUnit.Percent);
                posFill.style.backgroundColor = new Color(0.25f, 0.85f, 0.25f);
            }
        }

        // ============================================================
        // T-KNOWLEDGE-V2: Knowledge skill row factory
        // ============================================================

        private VisualElement MakeKnowledgeSkillRow()
        {
            var row = new VisualElement();
            row.AddToClassList("knowledge-row");
            var icon = new VisualElement { name = "ks-icon" };
            icon.AddToClassList("knowledge-icon");
            row.Add(icon);
            var name = new Label { name = "ks-name" }; name.AddToClassList("knowledge-name"); row.Add(name);
            var hint = new Label { name = "ks-hint" }; hint.AddToClassList("knowledge-hint"); row.Add(hint);
            return row;
        }

        private void BindKnowledgeSkillRow(VisualElement row, int index)
        {
            if (_knowledgeSkillsList == null) return;
            var src = _knowledgeSkillsList.itemsSource as List<SkillKnowledgeItem>;
            if (src == null || index < 0 || index >= src.Count) return;
            var item = src[index];
            // T-INV-ICON01: иконка навыка (SkillNodeConfig.icon).
            ItemIconResolver.Apply(row.Q<VisualElement>("ks-icon"), ItemIconResolver.GetSkillIcon(item.skillId));
            var name = row.Q<Label>("ks-name");
            if (name != null) name.text = item.displayName;
            var hint = row.Q<Label>("ks-hint");
            if (hint != null) hint.text = item.unlockHint;
        }

        private VisualElement MakeKnowledgeRecipeRow()
        {
            var row = new VisualElement();
            row.AddToClassList("knowledge-row");
            var icon = new VisualElement { name = "kr-icon" };
            icon.AddToClassList("knowledge-icon");
            row.Add(icon);
            var name = new Label { name = "kr-name" }; name.AddToClassList("knowledge-name"); row.Add(name);
            return row;
        }

        private void BindKnowledgeRecipeRow(VisualElement row, int index)
        {
            if (_knowledgeRecipesList == null) return;
            var src = _knowledgeRecipesList.itemsSource as List<RecipeKnowledgeItem>;
            if (src == null || index < 0 || index >= src.Count) return;
            var item = src[index];
            // T-INV-ICON01: иконка рецепта (RecipeData.Icon).
            ItemIconResolver.Apply(row.Q<VisualElement>("kr-icon"), ItemIconResolver.GetRecipeIcon(item.recipeId));
            var name = row.Q<Label>("kr-name");
            if (name != null) name.text = item.displayName;
        }

        // T-KNFACT01: factory knowledge rows (имя + вариант/дистанция; клик — в картине selectionChanged).
        private VisualElement MakeKnowledgeFactoryRow()
        {
            var row = new VisualElement();
            row.AddToClassList("knowledge-row");
            var glyph = new Label { name = "kf-glyph" }; glyph.AddToClassList("knowledge-name"); row.Add(glyph);
            var name = new Label { name = "kf-name" }; name.AddToClassList("knowledge-name"); row.Add(name);
            var hint = new Label { name = "kf-hint" }; hint.AddToClassList("knowledge-hint"); row.Add(hint);
            return row;
        }

        private void BindKnowledgeFactoryRow(VisualElement row, int index)
        {
            if (_knowledgeFactoriesList == null) return;
            var src = _knowledgeFactoriesList.itemsSource as List<FactoryKnowledgeItem>;
            if (src == null || index < 0 || index >= src.Count) return;
            var item = src[index];
            var glyph = row.Q<Label>("kf-glyph");
            if (glyph != null) glyph.text = "▣";
            var name = row.Q<Label>("kf-name");
            if (name != null) name.text = item.displayName;
            var hint = row.Q<Label>("kf-hint");
            if (hint != null) hint.text = item.hint;
        }

        private void HandleFactoryKnowledgeSnapshot(ProjectC.Quests.Dto.FactoryKnowledgeSnapshotDto snapshot)
        {
            RefreshFactoriesKnowledgeCache();
        }

        /// <summary>T-KNFACT01: кэш подгруппы «Заводы» (имя + вариант/дистанция, сортировка по имени).</summary>
        private void RefreshFactoriesKnowledgeCache()
        {
            _factoriesKnowledgeCache.Clear();
            var state = ProjectC.Knowledge.FactoryKnowledgeClientState.Instance;
            if (state != null)
            {
                Vector3? playerPos = null;
                var nm = NetworkManager.Singleton;
                var localObj = nm != null && nm.LocalClient != null ? nm.LocalClient.PlayerObject : null;
                var localPlayer = localObj != null ? localObj.GetComponent<NetworkPlayer>() : null;
                if (localPlayer != null) playerPos = localPlayer.GetEffectivePosition();

                foreach (var kv in state.Known)
                {
                    var e = kv.Value;
                    string distText = "—";
                    if (playerPos.HasValue && state.TryGetRuntimePosition(e, out Vector3 pos))
                    {
                        float d = Vector3.Distance(playerPos.Value, pos);
                        distText = d < 1000f ? d.ToString("0") + " м" : (d / 1000f).ToString("0.0") + " км";
                    }
                    string variantLabel = ProjectC.World.VeilFactory.VeilFactoryWorldSpawner.VariantLabel(e.variant);
                    _factoriesKnowledgeCache.Add(new FactoryKnowledgeItem
                    {
                        factoryId = e.factoryId,
                        displayName = string.IsNullOrEmpty(e.displayName) ? e.factoryId : e.displayName,
                        hint = variantLabel + " · " + distText,
                    });
                }
            }

            _factoriesKnowledgeCache.Sort((a, b) => string.Compare(a.displayName, b.displayName, System.StringComparison.Ordinal));

            if (_knowledgeFactoriesList != null)
            {
                _knowledgeFactoriesList.itemsSource = _factoriesKnowledgeCache;
                _knowledgeFactoriesList.Rebuild();
            }
            SetKnowledgeEmptyNote("knowledge-factories-empty", _factoriesKnowledgeCache.Count == 0,
                "ui.character.knowledge.factories_empty", "Заводов пока не знаю — подлетайте ближе к заводам VEIL в низинах.");
        }

        /// <summary>T-KNFACT01: клик по строке завода → метка Destination + карта с фокусом на заводе.</summary>
        private void OpenFactoryOnChart(string factoryId)
        {
            var state = ProjectC.Knowledge.FactoryKnowledgeClientState.Instance;
            if (state == null || !state.TryGet(factoryId, out var entry)) return;
            if (!state.TryGetRuntimePosition(entry, out Vector3 pos)) return;

            Hide(); // T-QKN01: окна взаимоисключены — игрок увидит чистую карту
            var mm = ProjectC.World.ChartMarkManager.Instance;
            mm?.AddMark(pos, ProjectC.World.ChartMarkType.Destination,
                string.IsNullOrEmpty(entry.displayName) ? entry.factoryId : entry.displayName);
            var chart = ProjectC.UI.Chart.ChartWindow.Instance;
            if (chart != null)
            {
                chart.FocusWorld(pos);
                chart.SetOpen(true);
            }
        }

        // ============================================================
        // Snapshot handlers (реюз MarketWindow логики)
        // ============================================================





        // ============================================================
        // Filters: contracts
        // ============================================================



        // ============================================================
        // Filters: inventory
        // ============================================================

        private void ApplyInventoryFilters()
        {
            if (_inventoryList == null) return;
            IEnumerable<InventoryTab.InventoryListItem> src = _inventoryTab.InventoryCache;

            string source = _filterSource != null ? _filterSource.value : Loc.Get("ui.character.filter.all_types");
            if (source != Loc.Get("ui.character.filter.all_types"))
            {
                src = src.Where(i => ItemTypeNames.GetDisplayName(i.type) == source);
            }
            string search = _filterSearch != null ? (_filterSearch.value ?? "").ToLowerInvariant() : "";
            if (!string.IsNullOrEmpty(search))
            {
                src = src.Where(i => (i.displayName ?? "").ToLowerInvariant().Contains(search));
            }

            // BUGFIX2026-06-05: то же что в RefreshInventoryCache — RefreshItems() + null-trick.
            var filteredList = src.ToList();
            if (!ReferenceEquals(_inventoryList.itemsSource, filteredList)) {
            _inventoryList.itemsSource = filteredList;
            }
            _inventoryList.RefreshItems();
            }

            // ============================================================
            // T-KNOWLEDGE-V2: Skills & Recipes knowledge cache + handlers
            // ============================================================

            private void HandleSkillsKnowledgeSnapshot(HashSet<string> learnedSkills)
            {
                RefreshSkillsKnowledgeCache();
            }

            private void HandleRecipeKnowledgeSnapshot(HashSet<string> knownRecipes)
            {
                RefreshRecipesKnowledgeCache();
            }

            // T-QKN01: пустое состояние подсписка знаний (UXML-лейбл по имени).
            private void SetKnowledgeEmptyNote(string labelName, bool show, string locKey, string fallback)
            {
                var lbl = _root != null ? _root.Q<Label>(labelName) : null;
                if (lbl == null) return;
                lbl.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                if (show) lbl.text = Loc.Get(locKey, fallback);
            }

            private void RefreshSkillsKnowledgeCache()
            {
                _skillsKnowledgeCache.Clear();
                var state = SkillsClientState.Instance;

                // T-QKN01: без early-return — пустой набор обязан перерисовать список
                // (раньше после потери всех знаний висяли старые строки).
                if (state != null)
                {
                    var knownIds = state.KnownSkillIds;
                    if (knownIds != null)
                    {
                        foreach (var skillId in knownIds)
                        {
                            if (!state.TryGetSkillConfig(skillId, out var cfg)) continue;
                            _skillsKnowledgeCache.Add(new SkillKnowledgeItem
                            {
                                skillId = skillId,
                                displayName = cfg.displayName ?? skillId,
                                unlockHint = cfg.knowledgeUnlockDescription ?? "",
                            });
                        }
                    }
                }

                // T-QKN01: порядок HashSet случаен — сортируем по имени для игрока.
                _skillsKnowledgeCache.Sort((a, b) => string.Compare(a.displayName, b.displayName, System.StringComparison.Ordinal));

                if (_knowledgeSkillsList != null)
                {
                    _knowledgeSkillsList.itemsSource = _skillsKnowledgeCache;
                    _knowledgeSkillsList.Rebuild();
                }
                SetKnowledgeEmptyNote("knowledge-skills-empty", _skillsKnowledgeCache.Count == 0,
                    "ui.character.knowledge.skills_empty", "Знаний о навыках пока нет — изучайте чертежи, книги и людей.");
            }

            private void RefreshRecipesKnowledgeCache()
            {
                _recipesKnowledgeCache.Clear();
                var state = Crafting.RecipeKnowledgeClientState.Instance;

                // T-QKN01: без early-return (см. RefreshSkillsKnowledgeCache).
                if (state != null)
                {
                    Crafting.RecipeClientRegistry.EnsureLoaded();

                    var knownIds = state.KnownRecipeIds;
                    if (knownIds != null)
                    {
                        foreach (var recipeId in knownIds)
                        {
                            var recipe = Crafting.RecipeClientRegistry.GetRecipe(recipeId);
                            if (recipe == null) continue;
                            _recipesKnowledgeCache.Add(new RecipeKnowledgeItem
                            {
                                recipeId = recipeId,
                                displayName = recipe.DisplayName ?? recipeId,
                            });
                        }
                    }
                }

                _recipesKnowledgeCache.Sort((a, b) => string.Compare(a.displayName, b.displayName, System.StringComparison.Ordinal));

                if (_knowledgeRecipesList != null)
                {
                    _knowledgeRecipesList.itemsSource = _recipesKnowledgeCache;
                    _knowledgeRecipesList.Rebuild();
                }
                SetKnowledgeEmptyNote("knowledge-recipes-empty", _recipesKnowledgeCache.Count == 0,
                    "ui.character.knowledge.recipes_empty", "Рецептов пока нет — ищите чертежи и мастеров.");
            }

            // ============================================================
            // T-Q11: Quest log таб — Subscribe/Unsubscribe + Cache + Handlers + Accept action
            // ============================================================

            private bool _isQuestStateSubscribed = false;
            private bool _isQuestTrackerSubscribed = false;

            // ============================================================
            // T-P14: Skills subscription state (M3) — lazy-subscribe pattern как 5 других state'ов
            // ============================================================

            private bool _isSkillsSubscribed = false;
            private List<SkillRow> _skillsCombatCache = new List<SkillRow>();
            private List<SkillRow> _skillsSocialCache = new List<SkillRow>();

            /// <summary>
            /// Row DTO для skill list (skillId, displayName, category, state, cost, prereqs).
            /// State = "LEARNED" | "AVAILABLE" | "LOCKED" (per skill tree UI states).
            /// </summary>
            private struct SkillRow
            {
                public string SkillId;
                public string DisplayName;
                public SkillCategory Category;
                public string State;          // LEARNED / AVAILABLE / LOCKED
                public float XpCost;
                public int RequiredTier;
                public string PrereqNames;    // comma-separated "Нужно: A, B"
                public string EffectsText;    // T-INP-08: human-readable effects (e.g. "STR+2 x1.15")
                public int TreeX;             // T-INP-08: layout X для indent
                public int TreeY;             // T-INP-08: layout Y для сортировки
            }

            private void SubscribeQuestState()
            {
            if (_isQuestStateSubscribed) return;
            var qs = QuestClientState.Instance;
            if (qs == null) return;
            qs.OnSnapshotUpdated += HandleQuestSnapshotUpdated;
            qs.OnQuestResult += HandleQuestResult;
            qs.OnQuestDiscovered += HandleQuestDiscovered;
            _isQuestStateSubscribed = true;
            Debug.Log("[CharacterWindow] Subscribed to QuestClientState (snapshot/result/discovered)");
            }

            // T-Q21 fix: подписка на QuestTracker.OnTrackChanged для sync кнопок "Следить"/"Не следить".
            private void SubscribeQuestTracker()
            {
            if (_isQuestTrackerSubscribed) return;
            var trk = QuestTracker.GetOrFindInstance();
            if (trk == null) return;
            trk.OnTrackChanged += HandleQuestTrackerChanged;
            _isQuestTrackerSubscribed = true;
            }

            private void UnsubscribeQuestTracker()
            {
            if (!_isQuestTrackerSubscribed) return;
            // T-Q21 fix: используем только Instance (не Find) чтобы не дёргать GameObject.Find во время shutdown.
            var trk = QuestTracker.Instance;
            if (trk != null) trk.OnTrackChanged -= HandleQuestTrackerChanged;
            _isQuestTrackerSubscribed = false;
            }

            private void HandleQuestTrackerChanged()
            {
            // Tracking state изменился — перестроить quest cache чтобы кнопки обновились.
            RefreshQuestsCache();
            }

            private void UnsubscribeQuestState()
            {
            if (!_isQuestStateSubscribed) return;
            // T-Q21 fix: also unsubscribe QuestTracker.
            UnsubscribeQuestTracker();
            var qs = QuestClientState.Instance;
            if (qs == null) { _isQuestStateSubscribed = false; return; }
            qs.OnSnapshotUpdated -= HandleQuestSnapshotUpdated;
            qs.OnQuestResult -= HandleQuestResult;
            qs.OnQuestDiscovered -= HandleQuestDiscovered;
            _isQuestStateSubscribed = false;
            }

            // ============================================================
            // T-P14: Skills subscription + row factories (M3)
            // ============================================================

            private void SubscribeSkills()
            {
                if (_isSkillsSubscribed) return;
                var sk = ProjectC.Skills.SkillsClientState.Instance;
                if (sk == null) return;
                sk.OnSkillsUpdated += HandleSkillsSnapshot;
                sk.OnSkillResult += HandleSkillResult;
                _isSkillsSubscribed = true;
                Debug.Log("[CharacterWindow] Subscribed to SkillsClientState (snapshot/result)");
            }

            private void UnsubscribeSkills()
            {
                if (!_isSkillsSubscribed) return;
                var sk = ProjectC.Skills.SkillsClientState.Instance;
                if (sk == null) { _isSkillsSubscribed = false; return; }
                sk.OnSkillsUpdated -= HandleSkillsSnapshot;
                sk.OnSkillResult -= HandleSkillResult;
                _isSkillsSubscribed = false;
            }

            // ============================================================
            // T-P16: Stats subscription + display (M1 stats → M4 UI)
            // ============================================================

            private bool _isStatsSubscribed = false;

            private void SubscribeStats()
            {
                if (_isStatsSubscribed) return;
                var st = ProjectC.Stats.StatsClientState.Instance;
                if (st == null) return;
                st.OnStatsUpdated += HandleStatsSnapshot;
                _isStatsSubscribed = true;
                Debug.Log("[CharacterWindow] Subscribed to StatsClientState (snapshot)");
            }

            private void UnsubscribeStats()
            {
                if (!_isStatsSubscribed) return;
                var st = ProjectC.Stats.StatsClientState.Instance;
                if (st == null) { _isStatsSubscribed = false; return; }
                st.OnStatsUpdated -= HandleStatsSnapshot;
                _isStatsSubscribed = false;
            }

            private void HandleStatsSnapshot(ProjectC.Stats.Dto.StatsSnapshotDto snap)
            {
                // T-PERF41: когда окно скрыто, не мутировать style.width / text / CSS-классы на каждый
                // метр ходьбы игрока (убирает 156 КБ GC и 0.20 мс/кадр в CharacterPanelSettings.ValidateLayout).
                // При открытии окна Show() -> SwitchTab("character") обновит актуальные статы из CurrentStats.
                if (!IsVisible()) return;
                if (_debugLogging) Debug.Log($"[CharacterWindow] HandleStatsSnapshot: STR={snap.strength:F2} DEX={snap.dexterity:F2} INT={snap.intelligence:F2} | refs: strBar={_statStrBarFill!=null} dexBar={_statDexBarFill!=null} intBar={_statIntBarFill!=null} strVal={_statStrValue!=null}");
                RefreshStatsDisplay(snap);
            }

            /// <summary>
            /// Обновить 3 stat-row-progress (label+ProgressBar+value) по snapshot.
            /// tier-low/mid/high/master CSS classes на fill bar (per Q4.3).
            /// </summary>
            private void RefreshStatsDisplay(ProjectC.Stats.Dto.StatsSnapshotDto snap)
            {
                // STR — bar uses current XP / XP-for-next-tier (within-tier progress)
                if (_statStrBarFill != null)
                {
                    float maxXp = snap.strengthXpForNextTier > 0 ? snap.strengthXpForNextTier : 100f;
                    float pct = Mathf.Clamp01(snap.strength / maxXp) * 100f;
                    _statStrBarFill.style.width = new StyleLength(new Length(pct, LengthUnit.Percent));
                    ApplyTierClass(_statStrRow, snap.strengthTier);
                }
                if (_statStrValue != null)
                {
                    float baseStr = ProjectC.Stats.PlayerStats.StatsToFlat(snap.strengthTier);
                    float diffStr = snap.effectiveStrength - baseStr;
                    string bonusStr = Mathf.Abs(diffStr) > 0.05f ? (diffStr > 0f ? $" (+{diffStr:F0})" : $" ({diffStr:F0})") : "";
                    _statStrValue.text = $"{snap.effectiveStrength:F1} {snap.strength:F0}/{snap.strengthXpForNextTier:F0} T{snap.strengthTier}{bonusStr}";
                }

                // DEX
                if (_statDexBarFill != null)
                {
                    float maxXp = snap.dexterityXpForNextTier > 0 ? snap.dexterityXpForNextTier : 100f;
                    float pct = Mathf.Clamp01(snap.dexterity / maxXp) * 100f;
                    _statDexBarFill.style.width = new StyleLength(new Length(pct, LengthUnit.Percent));
                    ApplyTierClass(_statDexRow, snap.dexterityTier);
                }
                if (_statDexValue != null)
                {
                    float baseDex = ProjectC.Stats.PlayerStats.StatsToFlat(snap.dexterityTier);
                    float diffDex = snap.effectiveDexterity - baseDex;
                    string bonusDex = Mathf.Abs(diffDex) > 0.05f ? (diffDex > 0f ? $" (+{diffDex:F0})" : $" ({diffDex:F0})") : "";
                    _statDexValue.text = $"{snap.effectiveDexterity:F1} {snap.dexterity:F0}/{snap.dexterityXpForNextTier:F0} T{snap.dexterityTier}{bonusDex}";
                }

                // INT
                if (_statIntBarFill != null)
                {
                    float maxXp = snap.intelligenceXpForNextTier > 0 ? snap.intelligenceXpForNextTier : 100f;
                    float pct = Mathf.Clamp01(snap.intelligence / maxXp) * 100f;
                    _statIntBarFill.style.width = new StyleLength(new Length(pct, LengthUnit.Percent));
                    ApplyTierClass(_statIntRow, snap.intelligenceTier);
                }
                if (_statIntValue != null)
                {
                    float baseInt = ProjectC.Stats.PlayerStats.StatsToFlat(snap.intelligenceTier);
                    float diffInt = snap.effectiveIntelligence - baseInt;
                    string bonusInt = Mathf.Abs(diffInt) > 0.05f ? (diffInt > 0f ? $" (+{diffInt:F0})" : $" ({diffInt:F0})") : "";
                    _statIntValue.text = $"{snap.effectiveIntelligence:F1} {snap.intelligence:F0}/{snap.intelligenceXpForNextTier:F0} T{snap.intelligenceTier}{bonusInt}";
                }

                // T-HP01: HP bar
                if (_statHpBarFill != null)
                {
                    float hpPct = snap.maxHp > 0 ? Mathf.Clamp01((float)snap.currentHp / snap.maxHp) * 100f : 0f;
                    _statHpBarFill.style.width = new StyleLength(new Length(hpPct, LengthUnit.Percent));
                }
                if (_statHpValue != null)
                {
                    _statHpValue.text = $"{snap.currentHp}/{snap.maxHp}";
                }
            }

            /// <summary>
            /// Apply tier-based CSS class to the stat row (border glow, no fill-color override).
            /// Thresholds: low=T0-T2, mid=T3-T5, high=T6-T9, master=T10+.
            /// Per-stat fill colors (red/green/blue) come from USS and are never overridden.
            /// </summary>
            private void ApplyTierClass(VisualElement row, int tier)
            {
                if (row == null) return;
                string cls = tier switch
                {
                    <= 2 => "stat-row-tier-low",
                    <= 5 => "stat-row-tier-mid",
                    <= 9 => "stat-row-tier-high",
                    _    => "stat-row-tier-master",
                };
                if (row.ClassListContains(cls)) return;
                row.RemoveFromClassList("stat-row-tier-low");
                row.RemoveFromClassList("stat-row-tier-mid");
                row.RemoveFromClassList("stat-row-tier-high");
                row.RemoveFromClassList("stat-row-tier-master");
                row.AddToClassList(cls);
            }

            // ApplyRowClass removed — merged into ApplyTierClass above.

            /// <summary>
            /// FIX 2026-06-17: pre-fill equipment cache с пустыми слотами (до первого snapshot).
            /// </summary>
            private void InitEquipmentCache(System.Collections.Generic.List<EquipRow> cache, int startIdx, int count, bool isModule)
            {
                cache.Clear();
                for (int i = startIdx; i < startIdx + count; i++)
                {
                    var slot = ProjectC.Equipment.EquipmentData.IndexToSlot(i);
                    cache.Add(new EquipRow
                    {
                        Slot = slot,
                        ItemId = 0,
                        Data = null,
                        ItemName = "—",
                        SlotName = slot.ToString(),
                        Bonuses = "",
                        TierText = "",
                        IsModule = isModule,
                    });
                }
            }

            /// <summary>
            /// FIX 2026-06-17: pre-fill skills cache из Resources (все LOCKED до первого snapshot).
            /// </summary>
            private void InitSkillsCache()
            {
                var all = Resources.LoadAll<ProjectC.Skills.SkillNodeConfig>("Skills");
                _skillsCombatCache.Clear();
                _skillsSocialCache.Clear();
                if (all == null) return;
                foreach (var skill in all)
                {
                    if (skill == null || string.IsNullOrEmpty(skill.skillId)) continue;
                    var row = new SkillRow
                    {
                        SkillId = skill.skillId,
                        DisplayName = !string.IsNullOrEmpty(skill.displayName) ? skill.displayName : skill.skillId,
                        Category = skill.category,
                        State = "LOCKED",
                        XpCost = skill.LearnXpCost,
                        RequiredTier = skill.RequiredIntelligenceTier,
                        PrereqNames = "",
                    };
                    if (skill.category == ProjectC.Skills.SkillCategory.Combat) _skillsCombatCache.Add(row);
                    else _skillsSocialCache.Add(row);
                }
            }

            private void HandleSkillsSnapshot(System.Collections.Generic.HashSet<string> learned)
            {
                RefreshSkillsCache(learned);
                RebuildSkillsListView();
            }

            private void HandleSkillResult(ProjectC.Skills.Dto.SkillResultDto result)
            {
                // Toast-стиль log для отладки (UI toast появится в T-P15/M4 если roadmap расширится)
                if (Debug.isDebugBuild)
                {
                    Debug.Log($"[CharacterWindow] Skill result: code={result.code} skillId='{result.skillId}' reason='{result.reason}'");
                }
                // Snapshot перепридёт через SendSnapshotToOwner после learn/forget, так что cache обновится.
            }

            /// <summary>
            /// Заполняет _skillsCombatCache + _skillsSocialCache из Resources/Skills/ + learned set.
            /// Состояние каждой строки: LEARNED / AVAILABLE / LOCKED (по roadmap §4.3).
            /// </summary>
            private void RefreshSkillsCache(System.Collections.Generic.HashSet<string> learned)
            {
                _skillsCombatCache.Clear();
                _skillsSocialCache.Clear();
                var all = Resources.LoadAll<ProjectC.Skills.SkillNodeConfig>("Skills");
                if (all == null) return;
                // INT tier нужен для LOCKED check. Из StatsClientState (lazy).
                int intTier = 0;
                var statsSt = ProjectC.Stats.StatsClientState.Instance;
                if (statsSt != null && statsSt.CurrentStats.HasValue)
                {
                    intTier = statsSt.CurrentStats.Value.intelligenceTier;
                }
                // T-INP-09: combat-список = ТОЛЬКО LEARNED. Управление изучением — в SkillTreeWindow overlay.
                // Сохраняем сортировку по treeY/treeX для читаемого порядка.
                var combatList = new System.Collections.Generic.List<SkillRow>();
                foreach (var skill in all)
                {
                    if (skill == null || string.IsNullOrEmpty(skill.skillId)) continue;
                    if (skill.category == ProjectC.Skills.SkillCategory.Combat)
                    {
                        if (learned == null || !learned.Contains(skill.skillId)) continue;
                        combatList.Add(new SkillRow
                        {
                            SkillId = skill.skillId,
                            DisplayName = !string.IsNullOrEmpty(skill.displayName) ? skill.displayName : skill.skillId,
                            Category = skill.category,
                            State = "LEARNED",
                            XpCost = skill.LearnXpCost,
                            RequiredTier = skill.RequiredIntelligenceTier,
                            PrereqNames = "",
                            EffectsText = FormatEffectsText(skill),
                            TreeX = skill.treeX,
                            TreeY = skill.treeY,
                        });
                    }
                    else
                    {
                        // Social — V3: knowledge gate
                        if (skill.knowledgeUnlockType != ProjectC.Skills.KnowledgeUnlockType.AlwaysVisible)
                        {
                            var knownIds = ProjectC.Skills.SkillsClientState.Instance?.KnownSkillIds;
                            bool isKnown = knownIds != null && knownIds.Contains(skill.skillId);
                            bool learnedCheck = learned != null && learned.Contains(skill.skillId);
                            if (!learnedCheck && !isKnown) continue;
                        }
                        bool isLearned = learned != null && learned.Contains(skill.skillId);
                        string state = isLearned ? "LEARNED" : (CanLearn(skill, learned, intTier) ? "AVAILABLE" : "LOCKED");
                        _skillsSocialCache.Add(new SkillRow
                        {
                            SkillId = skill.skillId,
                            DisplayName = !string.IsNullOrEmpty(skill.displayName) ? skill.displayName : skill.skillId,
                            Category = skill.category,
                            State = state,
                            XpCost = skill.LearnXpCost,
                            RequiredTier = skill.RequiredIntelligenceTier,
                            PrereqNames = GetMissingPrereqNames(skill, learned),
                            EffectsText = FormatEffectsText(skill),
                            TreeX = skill.treeX,
                            TreeY = skill.treeY,
                        });
                    }
                }
                // Сортировка combat: по Y, потом по X. Без layout (0,0) — в конец.
                combatList.Sort((a, b) => {
                    int yA = (a.TreeY == 0 && a.TreeX == 0) ? int.MaxValue : a.TreeY;
                    int yB = (b.TreeY == 0 && b.TreeX == 0) ? int.MaxValue : b.TreeY;
                    if (yA != yB) return yA.CompareTo(yB);
                    return a.TreeX.CompareTo(b.TreeX);
                });
                _skillsCombatCache.AddRange(combatList);
            }

            /// <summary>T-INP-08: skill.effects[] в human-readable строку.</summary>
            private static string FormatEffectsText(ProjectC.Skills.SkillNodeConfig skill)
            {
                if (skill.effects == null || skill.effects.Length == 0) return string.Empty;
                var parts = new System.Collections.Generic.List<string>();
                foreach (var e in skill.effects)
                {
                    if (e.type == ProjectC.Skills.SkillEffect.Type.StatMod)
                    {
                        if (e.floatValue > 0f) parts.Add($"{e.statType}+{e.floatValue:F0}");
                        if (e.multiplier > 0f) parts.Add($"x{e.multiplier:F2}");
                    }
                    else if (e.type == ProjectC.Skills.SkillEffect.Type.PassiveEffect)
                    {
                        // T-SOC-50: человекочитаемое описание социальных эффектов.
                        string desc = ProjectC.Skills.SocialSkillService.DescribeEffect(e.stringParam, e.floatValue);
                        if (!string.IsNullOrEmpty(desc)) parts.Add(desc);
                        else if (!string.IsNullOrEmpty(e.stringParam)) parts.Add($"[{e.stringParam}]");
                    }
                    else if ((int)e.type >= 3)
                    {
                        if (!string.IsNullOrEmpty(e.stringParam)) parts.Add($"[{e.stringParam}]");
                    }
                }
                return string.Join(" ", parts);
            }

            private bool CanLearn(ProjectC.Skills.SkillNodeConfig skill, System.Collections.Generic.HashSet<string> learned, int intTier)
            {
                if (learned == null) return false;
                if (skill.prerequisites != null)
                {
                    foreach (var p in skill.prerequisites)
                    {
                        if (p != null && !learned.Contains(p.skillId)) return false;
                    }
                }
                if (intTier < skill.RequiredIntelligenceTier) return false;
                return true;
            }

            private string GetMissingPrereqNames(ProjectC.Skills.SkillNodeConfig skill, System.Collections.Generic.HashSet<string> learned)
            {
                if (skill.prerequisites == null || skill.prerequisites.Length == 0) return string.Empty;
                var missing = new System.Collections.Generic.List<string>();
                foreach (var p in skill.prerequisites)
                {
                    if (p == null) continue;
                    if (learned == null || !learned.Contains(p.skillId))
                    {
                        missing.Add(!string.IsNullOrEmpty(p.displayName) ? p.displayName : p.skillId);
                    }
                }
                return string.Join(", ", missing);
            }

            private void RebuildSkillsListView()
                        {
                            // SESSION 2: manual rebuild into skill containers (no ListView).
                            var combatContainer = _root?.Q<VisualElement>("skills-combat-container");
                            var socialContainer = _root?.Q<VisualElement>("skills-social-container");
                            if (combatContainer == null || socialContainer == null) return;
                            combatContainer.Clear();
                            socialContainer.Clear();
                            // T-INP-07: фильтрация combat-строк по _activeCombatFilter.
                            foreach (var sk in _skillsCombatCache)
                            {
                                if (!MatchesCombatFilter(sk.SkillId, _activeCombatFilter)) continue;
                                var ve = MakeManualSkillRow(sk);
                                if (ve != null) combatContainer.Add(ve);
                            }
                            foreach (var sk in _skillsSocialCache)
                            {
                                var ve = MakeManualSkillRow(sk);
                                if (ve != null) socialContainer.Add(ve);
                            }
                        }

                        // T-INP-07: фильтр по combat-дисциплинам (substring по skillId prefix).
                        public enum CombatFilter { All = 0, Melee = 1, Ranged = 2, Explosives = 3, Antigrav = 4, Defense = 5, }
                        private CombatFilter _activeCombatFilter = CombatFilter.All;
                        public void SetCombatFilter(CombatFilter filter)
                        {
                            if (_activeCombatFilter == filter) return;
                            _activeCombatFilter = filter;
                            RebuildSkillsListView();
                            UnityEngine.Debug.Log($"[CharacterWindow] SetCombatFilter: {filter}");
                        }
                        public CombatFilter GetCombatFilter() => _activeCombatFilter;
                        private static bool MatchesCombatFilter(string skillId, CombatFilter filter)
                        {
                            if (filter == CombatFilter.All) return true;
                            if (string.IsNullOrEmpty(skillId)) return false;
                            switch (filter)
                            {
                                case CombatFilter.Melee:      return skillId.StartsWith("melee") || skillId == "combat_basic_strike" || skillId == "combat_heavy_swing" || skillId == "combat_precision_strike";
                                case CombatFilter.Ranged:     return skillId.StartsWith("ranged");
                                case CombatFilter.Explosives: return skillId.StartsWith("expl") || skillId.StartsWith("explosives");
                                case CombatFilter.Antigrav:   return skillId.StartsWith("antigrav");
                                case CombatFilter.Defense:    return skillId.StartsWith("defense");
                                default: return true;
                            }
                        }

            /// <summary>
            /// SESSION 2: ручная skill row — простой, всегда видна.
            /// </summary>
            private VisualElement MakeManualSkillRow(SkillRow data)
            {
                var row = new VisualElement();
                row.AddToClassList("skill-row");

                // State-класс для подсветки (LEARNED/AVAILABLE/LOCKED)
                row.AddToClassList("skill-row-" + data.State.ToLower());

                // 1) state badge
                var state = new Label { name = "skill-row-state", text = data.State switch { "LEARNED" => "✓", "AVAILABLE" => "○", _ => "✕" } };
                state.AddToClassList("skill-row-state");
                row.Add(state);

                // 1b) T-INV-ICON01: иконка навыка (SkillNodeConfig.icon)
                var skillIcon = new VisualElement { name = "skill-row-icon" };
                skillIcon.AddToClassList("knowledge-icon");
                skillIcon.pickingMode = PickingMode.Ignore;
                ItemIconResolver.Apply(skillIcon, ItemIconResolver.GetSkillIcon(data.SkillId));
                row.Add(skillIcon);

                // 2) title
                var title = new Label { name = "skill-row-title", text = data.DisplayName };
                title.AddToClassList("skill-row-title");
                row.Add(title);

                // 3) effects (stat bonuses) — если есть
                if (!string.IsNullOrEmpty(data.EffectsText))
                {
                    var eff = new Label { name = "skill-row-effects", text = data.EffectsText };
                    eff.AddToClassList("skill-row-effects");
                    row.Add(eff);
                }

                // 4) cost
                var cost = new Label { name = "skill-row-cost", text = data.XpCost > 0 ? $"{data.XpCost:F0}XP" : "Free" };
                cost.AddToClassList("skill-row-cost");
                row.Add(cost);

                // 5) tier badge
                var tier = new Label { name = "skill-row-tier", text = $"T{data.RequiredTier}" };
                tier.AddToClassList("skill-row-tier");
                row.Add(tier);

                // 6) action button — [Изучить] / [Забыть] / none
                string btnText = data.State switch { "LEARNED" => Loc.Get("ui.skill.forget"), "AVAILABLE" => Loc.Get("ui.skill.learn"), _ => null };
                string btnClass = data.State switch { "LEARNED" => "skill-btn-forget", "AVAILABLE" => "skill-btn-learn", _ => null };
                if (btnText != null)
                {
                    var btn = new Label { name = "skill-action-btn", text = btnText };
                    btn.AddToClassList("skill-action-btn");
                    btn.AddToClassList(btnClass);
                    var capturedId = data.SkillId;
                    var capturedState = data.State;
                    btn.RegisterCallback<ClickEvent>(evt => {
                        if (capturedState == "AVAILABLE") OnLearnSkillClicked(capturedId);
                        else OnForgetSkillClicked(capturedId);
                        evt.StopPropagation();
                    });
                    row.Add(btn);
                }

                // 7) prereq line под строкой (только для LOCKED/AVAILABLE)
                if (!string.IsNullOrEmpty(data.PrereqNames))
                {
                    var prereq = new Label { name = "skill-row-prereq", text = "→ " + data.PrereqNames };
                    prereq.AddToClassList("skill-row-prereq");
                    row.Add(prereq);
                }

                // 8) treeX indent (для combat-навыков). clamp 0..32 px.
                int indent = data.TreeX > 0 ? System.Math.Min(data.TreeX / 5, 32) : 0;
                if (indent > 0) row.style.paddingLeft = indent;

                return row;
            }

            private void OnLearnSkillClicked(string skillId)
            {
                // Reflection-based RPC to SkillsServer.RequestLearnSkillRpc(string, RpcParams)
                try
                {
                    var t = System.Type.GetType("ProjectC.Skills.SkillsServer, Assembly-CSharp");
                    if (t == null) { Debug.LogWarning("[CharacterWindow] SkillsServer type not found"); return; }
                    var inst = t.GetProperty("Instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.GetValue(null);
                    if (inst == null) { Debug.LogWarning("[CharacterWindow] SkillsServer.Instance is null"); return; }
                    var mi = t.GetMethod("RequestLearnSkillRpc");
                    if (mi == null) { Debug.LogWarning("[CharacterWindow] RequestLearnSkillRpc not found"); return; }
                    var rpcParams = System.Activator.CreateInstance(typeof(Unity.Netcode.RpcParams));
                    mi.Invoke(inst, new object[] { skillId, rpcParams });
                    Debug.Log($"[CharacterWindow] RequestLearnSkillRpc: skillId={skillId}");
                }
                catch (System.Exception ex) { Debug.LogWarning($"[CharacterWindow] OnLearnSkillClicked error: {ex.Message}"); }
            }

            /// <summary>T-INP-08: инициализирует чипы фильтра дисциплин. Клик → SetCombatFilter().</summary>
            private void InitSkillFilterChips()
            {
                var root = _root;
                if (root == null) return;
                BindChipClick(root, "chip-all", CombatFilter.All);
                BindChipClick(root, "chip-melee", CombatFilter.Melee);
                BindChipClick(root, "chip-ranged", CombatFilter.Ranged);
                BindChipClick(root, "chip-explosives", CombatFilter.Explosives);
                BindChipClick(root, "chip-antigrav", CombatFilter.Antigrav);
                BindChipClick(root, "chip-defense", CombatFilter.Defense);
            }

            private void BindChipClick(VisualElement root, string chipName, CombatFilter filter)
            {
                var chip = root.Q<VisualElement>(chipName);
                if (chip == null) return;
                chip.RegisterCallback<ClickEvent>(_ =>
                {
                    SetCombatFilter(filter);
                    var chipRow = root.Q<VisualElement>("skill-combat-chip-row");
                    if (chipRow == null) return;
                    foreach (var child in chipRow.Children())
                    {
                        child.RemoveFromClassList("skill-chip-active");
                    }
                    chip.AddToClassList("skill-chip-active");
                });
            }

            /// <summary>T-INP-09: кнопка [ИЗУЧИТЬ НАВЫК] в CharacterWindow → открывает SkillTreeWindow overlay.</summary>
            private void InitOpenSkillTreeButton()
            {
                var root = _root;
                if (root == null) return;
                var btn = root.Q<VisualElement>("open-skill-tree-btn");
                if (btn == null) return;
                // T-CB20/UX-03: боевая и социальная кнопки раньше были одинаково подписаны одним ключом.
                if (btn is Label lbl) lbl.text = Loc.Get("ui.character.btn.learn_combat_skill", "БОЕВЫЕ НАВЫКИ");
                btn.RegisterCallback<ClickEvent>(_ => {
                    var stw = ProjectC.Skills.UI.SkillTreeWindow.Instance;
                    if (stw != null)
                    {
                        stw.Show();
                    }
                    else
                    {
                        Debug.LogWarning("[CharacterWindow] SkillTreeWindow.Instance==null (auto-spawn not yet run)");
                        ProjectC.Knowledge.KnowledgeToast.Instance?.ShowSystemToast("Окно боевых навыков ещё не готово");
                    }
                });
            }

            /// <summary>T-SOC-01: кнопка [ИЗУЧИТЬ НАВЫК] в social-колонке → открывает SocialSkillTreeWindow overlay.</summary>
            private void InitOpenSocialSkillTreeButton()
            {
                var root = _root;
                if (root == null) return;
                var btn = root.Q<VisualElement>("open-social-skill-tree-btn");
                if (btn == null) return;
                if (btn is Label lbl) lbl.text = Loc.Get("ui.character.btn.learn_social_skill", "СОЦИАЛЬНЫЕ НАВЫКИ");
                btn.RegisterCallback<ClickEvent>(_ => {
                    var sstw = ProjectC.Skills.UI.SocialSkillTreeWindow.Instance;
                    if (sstw != null)
                    {
                        sstw.Show();
                    }
                    else
                    {
                        Debug.LogWarning("[CharacterWindow] SocialSkillTreeWindow.Instance==null (auto-spawn not yet run)");
                        ProjectC.Knowledge.KnowledgeToast.Instance?.ShowSystemToast("Окно социальных навыков ещё не готово");
                    }
                });
            }

            /// <summary>T-CUS-06: кнопка [ИЗМЕНИТЬ ВНЕШНОСТЬ] в CharacterWindow header → открывает CustomisationWindow overlay.</summary>
            private void InitOpenCustomisationButton()
            {
                var root = _root;
                if (root == null) return;
                var btn = root.Q<VisualElement>("open-customisation-btn");
                if (btn == null) return;
                if (btn is Label lbl) lbl.text = Loc.Get("ui.character.btn.customisation");
                btn.RegisterCallback<ClickEvent>(_ =>
                {
                    var cw = ProjectC.Customisation.UI.CustomisationWindow.Instance;
                    if (cw != null)
                    {
                        cw.Show();
                    }
                    else if (Debug.isDebugBuild)
                    {
                        Debug.LogWarning("[CharacterWindow] CustomisationWindow.Instance==null (auto-spawn not yet run)");
                    }
                });
            }

            /// <summary>T-INP-08: кнопка [Забыть]. Шлёт RequestForgetSkillRpc (free respec по Q3.4).</summary>
            private void OnForgetSkillClicked(string skillId)
            {
                try
                {
                    var t = System.Type.GetType("ProjectC.Skills.SkillsServer, Assembly-CSharp");
                    if (t == null) { Debug.LogWarning("[CharacterWindow] SkillsServer type not found"); return; }
                    var inst = t.GetProperty("Instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.GetValue(null);
                    if (inst == null) { Debug.LogWarning("[CharacterWindow] SkillsServer.Instance is null"); return; }
                    var mi = t.GetMethod("RequestForgetSkillRpc");
                    if (mi == null) { Debug.LogWarning("[CharacterWindow] RequestForgetSkillRpc not found"); return; }
                    var rpcParams = System.Activator.CreateInstance(typeof(Unity.Netcode.RpcParams));
                    mi.Invoke(inst, new object[] { skillId, rpcParams });
                    Debug.Log($"[CharacterWindow] RequestForgetSkillRpc: skillId={skillId}");
                }
                catch (System.Exception ex) { Debug.LogWarning($"[CharacterWindow] OnForgetSkillClicked error: {ex.Message}"); }
            }

            private UnityEngine.UIElements.ListView _skillsCombatList;  // SESSION 2: unused (manual rebuild)
            private UnityEngine.UIElements.ListView _skillsSocialList;  // SESSION 2: unused (manual rebuild)

            /// <summary>VisualElement factory: state badge + title + cost + prereq + status.</summary>
            private UnityEngine.UIElements.VisualElement MakeSkillRow()
            {
                var row = new UnityEngine.UIElements.VisualElement();
                row.AddToClassList("skill-row");

                var stateBadge = new UnityEngine.UIElements.Label { name = "skill-row-state" };
                stateBadge.AddToClassList("skill-row-state");
                row.Add(stateBadge);

                var title = new UnityEngine.UIElements.Label { name = "skill-row-title" };
                title.AddToClassList("skill-row-title");
                row.Add(title);

                var cost = new UnityEngine.UIElements.Label { name = "skill-row-cost" };
                cost.AddToClassList("skill-row-cost");
                row.Add(cost);

                var desc = new UnityEngine.UIElements.Label { name = "skill-row-desc" };
                desc.AddToClassList("skill-row-desc");
                row.Add(desc);

                var prereq = new UnityEngine.UIElements.Label { name = "skill-row-prereq" };
                prereq.AddToClassList("skill-row-prereq");
                row.Add(prereq);

                return row;
            }

            private void BindSkillRow(UnityEngine.UIElements.VisualElement row, int index, System.Collections.Generic.List<SkillRow> cache)
            {
                if (index < 0 || index >= cache.Count) return;
                var data = cache[index];

                var stateLabel = row.Q<UnityEngine.UIElements.Label>("skill-row-state");
                var titleLabel = row.Q<UnityEngine.UIElements.Label>("skill-row-title");
                var costLabel = row.Q<UnityEngine.UIElements.Label>("skill-row-cost");
                var descLabel = row.Q<UnityEngine.UIElements.Label>("skill-row-desc");
                var prereqLabel = row.Q<UnityEngine.UIElements.Label>("skill-row-prereq");

                if (stateLabel != null)
                {
                    stateLabel.text = data.State switch
                    {
                        "LEARNED"   => "✅",
                        "AVAILABLE" => "○",
                        "LOCKED"    => "✕",
                        _ => "?",
                    };
                }
                if (titleLabel != null) titleLabel.text = data.DisplayName;
                if (costLabel != null)
                {
                    costLabel.text = data.XpCost > 0
                        ? $"{data.XpCost:F0} XP"
                        : "Free";
                }
                if (descLabel != null) descLabel.text = $"Tier ≥ {data.RequiredTier}";
                if (prereqLabel != null)
                {
                    prereqLabel.text = !string.IsNullOrEmpty(data.PrereqNames)
                        ? Loc.Format("ui.character.skill_prereq", data.PrereqNames)
                        : string.Empty;
                }

                row.RemoveFromClassList("skill-row-learned");
                row.RemoveFromClassList("skill-row-available");
                row.RemoveFromClassList("skill-row-locked");
                switch (data.State)
                {
                    case "LEARNED":   row.AddToClassList("skill-row-learned"); break;
                    case "AVAILABLE": row.AddToClassList("skill-row-available"); break;
                    case "LOCKED":    row.AddToClassList("skill-row-locked"); break;
                }
            }

            // ---- Quest journal redesign ----
            private void SetupQuestJournal()
            {
                if (_questsList == null) return;

                _questsList.makeItem = MakeQuestJournalRow;
                _questsList.bindItem = BindQuestJournalRow;
                _questsList.fixedItemHeight = 44;
                _questsList.selectionType = SelectionType.Single;
                _questsList.selectedIndex = -1;
                _questsList.selectionChanged += OnQuestJournalSelectionChanged;

                if (_questsFilterActive != null)
                {
                    _questsFilterActive.clicked += () =>
                    {
                        _showActiveQuests = !_showActiveQuests;
                        SetQuestFilterButtonState(_questsFilterActive, _showActiveQuests);
                        ApplyQuestJournalFilters();
                    };
                    SetQuestFilterButtonState(_questsFilterActive, _showActiveQuests);
                }
                if (_questsFilterCompleted != null)
                {
                    _questsFilterCompleted.clicked += () =>
                    {
                        _showCompletedQuests = !_showCompletedQuests;
                        SetQuestFilterButtonState(_questsFilterCompleted, _showCompletedQuests);
                        ApplyQuestJournalFilters();
                    };
                    SetQuestFilterButtonState(_questsFilterCompleted, _showCompletedQuests);
                }
                if (_questsFilterDiscovered != null)
                {
                    _questsFilterDiscovered.clicked += () =>
                    {
                        _showDiscoveredQuests = !_showDiscoveredQuests;
                        SetQuestFilterButtonState(_questsFilterDiscovered, _showDiscoveredQuests);
                        ApplyQuestJournalFilters();
                    };
                    SetQuestFilterButtonState(_questsFilterDiscovered, _showDiscoveredQuests);
                }
                if (_questTrackBtn != null) _questTrackBtn.clicked += OnQuestTrackClicked;
                if (_questAcceptBtn != null) _questAcceptBtn.clicked += OnQuestAcceptClicked;
                if (_questRejectBtn != null) _questRejectBtn.clicked += OnQuestRejectClicked;

                ClearQuestDetail();
            }

            private static void SetQuestFilterButtonState(Button button, bool active)
            {
                if (button == null) return;
                if (active) button.AddToClassList("quest-filter-active");
                else button.RemoveFromClassList("quest-filter-active");
            }

            private VisualElement MakeQuestJournalRow()
            {
                var row = new VisualElement();
                row.AddToClassList("quest-list-row");
                var state = new Label { name = "journal-state" };
                state.AddToClassList("quest-list-row-state");
                row.Add(state);
                var content = new VisualElement { name = "journal-content" };
                content.AddToClassList("quest-list-row-content");
                var title = new Label { name = "journal-title" };
                title.AddToClassList("quest-list-row-title");
                content.Add(title);
                var progress = new Label { name = "journal-progress" };
                progress.AddToClassList("quest-list-row-progress");
                content.Add(progress);
                row.Add(content);
                return row;
            }

            private void BindQuestJournalRow(VisualElement row, int index)
            {
                if (index < 0 || index >= _questsVisibleCache.Count) return;
                var q = _questsVisibleCache[index];
                var state = row.Q<Label>("journal-state");
                var title = row.Q<Label>("journal-title");
                var progress = row.Q<Label>("journal-progress");
                if (state != null)
                {
                    state.text = q.state == (byte)QuestState.Active ? "●" :
                        (q.state == (byte)QuestState.Discovered || q.state == (byte)QuestState.Offered ? "◆" : "✓");
                    state.RemoveFromClassList("quest-row-state-active");
                    state.RemoveFromClassList("quest-row-state-completed");
                    state.RemoveFromClassList("quest-row-state-discovered");
                    state.RemoveFromClassList("quest-row-state-failed");
                    if (!string.IsNullOrEmpty(q.stateBadge)) state.AddToClassList(q.stateBadge);
                }
                if (title != null) title.text = !string.IsNullOrEmpty(q.displayName) ? Loc.Get(q.displayName, q.displayName) : q.questId ?? "(unknown)";
                if (progress != null)
                {
                    progress.text = q.objectiveTotalCount > 0
                        ? $"{q.stateLabel}  ·  {q.objectiveCompletedCount}/{q.objectiveTotalCount}"
                        : q.stateLabel ?? "";
                }
                row.RemoveFromClassList("selected");
                if (_hasSelectedQuest && _selectedQuest.questId == q.questId) row.AddToClassList("selected");
            }

            private void OnQuestJournalSelectionChanged(IEnumerable<object> selectedItems)
            {
                _hasSelectedQuest = false;
                if (_questsList == null || _questsList.selectedIndex < 0 || _questsList.selectedIndex >= _questsVisibleCache.Count)
                {
                    ClearQuestDetail();
                    return;
                }
                _selectedQuest = _questsVisibleCache[_questsList.selectedIndex];
                _hasSelectedQuest = true;
                RefreshQuestDetail();
                _questsList.RefreshItems();
            }

            private void ApplyQuestJournalFilters()
            {
                _questsVisibleCache.Clear();
                if (_questsFilterActive == null || _questsFilterCompleted == null || _questsFilterDiscovered == null)
                    return;

                if (_showActiveQuests) _questsVisibleCache.AddRange(_questsActiveCache);
                if (_showCompletedQuests)
                {
                    _questsVisibleCache.AddRange(_questsCompletedCache);
                    _questsVisibleCache.AddRange(_questsFailedCache);
                }
                if (_showDiscoveredQuests) _questsVisibleCache.AddRange(_questsDiscoveredCache);

                if (_questsList != null)
                {
                    int selected = -1;
                    if (_hasSelectedQuest && !string.IsNullOrEmpty(_selectedQuest.questId))
                        selected = _questsVisibleCache.FindIndex(q => q.questId == _selectedQuest.questId);
                    if (selected < 0)
                    {
                        _hasSelectedQuest = false;
                    }
                    else
                    {
                        // Snapshot обновил прогресс: заменяем выбранный объект свежей проекцией,
                        // иначе detail pane продолжает показывать старое значение completed.
                        _selectedQuest = _questsVisibleCache[selected];
                    }
                    _questsList.itemsSource = _questsVisibleCache;
                    _questsList.selectedIndex = selected;
                    _questsList.RefreshItems();
                }
                if (_hasSelectedQuest) RefreshQuestDetail();
                else ClearQuestDetail();
            }

            private void RefreshQuestDetail()
            {
                if (!_hasSelectedQuest)
                {
                    ClearQuestDetail();
                    return;
                }
                if (_questDetailTitle != null) _questDetailTitle.text = !string.IsNullOrEmpty(_selectedQuest.displayName) ? Loc.Get(_selectedQuest.displayName, _selectedQuest.displayName) : _selectedQuest.questId;
                if (_questDetailState != null) _questDetailState.text = _selectedQuest.stateLabel ?? "";
                if (_questDetailProgress != null)
                {
                    _questDetailProgress.text = _selectedQuest.objectiveTotalCount > 0
                        ? Loc.Format("ui.character.quests_progress", _selectedQuest.objectiveCompletedCount, _selectedQuest.objectiveTotalCount)
                        : "";
                }
                if (_questObjectivesContainer != null)
                {
                    _questObjectivesContainer.Clear();
                    if (_selectedQuest.objectives != null)
                    {
                        foreach (var objective in _selectedQuest.objectives)
                        {
                            var label = new Label();
                            label.AddToClassList("quest-detail-objective");
                            if (objective.completed) label.AddToClassList("quest-detail-objective-done");
                            string counter = objective.requiredQuantity > 1
                                ? $" ({objective.currentValue}/{objective.requiredQuantity})"
                                : "";
                            string objectiveText = Loc.Get(objective.description, objective.description);
                            label.text = $"{(objective.completed ? "☑" : "☐")} {objectiveText}{counter}";
                            _questObjectivesContainer.Add(label);
                        }
                    }
                }

                var tracker = QuestTracker.Instance;
                bool tracked = tracker != null && tracker.TrackedQuestId == _selectedQuest.questId;
                if (_questTrackBtn != null)
                {
                    _questTrackBtn.text = tracked ? Loc.Get("ui.quest.untrack") : Loc.Get("ui.quest.track");
                    _questTrackBtn.style.display = _selectedQuest.state == (byte)QuestState.Active ? DisplayStyle.Flex : DisplayStyle.None;
                }
                if (_questRejectBtn != null)
                    _questRejectBtn.style.display = _selectedQuest.state == (byte)QuestState.Active ? DisplayStyle.Flex : DisplayStyle.None;
                if (_questAcceptBtn != null)
                    _questAcceptBtn.style.display = (_selectedQuest.state == (byte)QuestState.Discovered || _selectedQuest.state == (byte)QuestState.Offered)
                        ? DisplayStyle.Flex : DisplayStyle.None;
            }

            private void ClearQuestDetail()
            {
                if (_questDetailTitle != null) _questDetailTitle.text = Loc.Get("ui.character.select_quest", "Выберите квест");
                if (_questDetailState != null) _questDetailState.text = "—";
                if (_questDetailProgress != null) _questDetailProgress.text = "—";
                if (_questObjectivesContainer != null) _questObjectivesContainer.Clear();
                if (_questTrackBtn != null) _questTrackBtn.style.display = DisplayStyle.None;
                if (_questRejectBtn != null) _questRejectBtn.style.display = DisplayStyle.None;
                if (_questAcceptBtn != null) _questAcceptBtn.style.display = DisplayStyle.None;
            }

            private void OnQuestTrackClicked()
            {
                if (!_hasSelectedQuest) return;
                var tracker = QuestTracker.GetOrFindInstance();
                if (tracker == null)
                {
                    SetMessage(Loc.Get("ui.system.questtracker_unavailable"), true);
                    return;
                }
                tracker.Toggle(_selectedQuest.questId);
                RefreshQuestDetail();
                if (_questsList != null) _questsList.RefreshItems();
            }

            private void OnQuestAcceptClicked()
            {
                if (!_hasSelectedQuest) return;
                var state = QuestClientState.Instance;
                if (state == null)
                {
                    SetMessage(Loc.Get("ui.system.queststate_unavailable"), true);
                    return;
                }
                state.RequestAcceptQuest(_selectedQuest.questId, "");
                SetMessage(Loc.Format("ui.character.accept_request", _selectedQuest.displayName ?? ""));
            }

            private void OnQuestRejectClicked()
            {
                if (_hasSelectedQuest) SetMessage(Loc.Get("ui.quest.reject_unavailable"));
            }

            // ---- ListView setup helper ----
            private void SetupQuestListView(ListView list, ref List<QuestListItem> cacheRef)
            {
            if (list == null) return;
            list.makeItem = MakeQuestRow;
            list.bindItem = BindQuestRow;
            list.unbindItem = UnbindQuestRow;  // T-Q21: cleanup nested objectives container (prevent leak).
            // T-Q21 fix: variable heights (fixedItemHeight=0) + RefreshItems race → ArgumentOutOfRangeException
            // в UI Toolkit 6.0 (PostRefresh.ReleaseItem). Use fixedItemHeight=64 — fits badge row + 3 objectives.
            // Если у quest >3 objectives — последние могут быть clipped, но стабильность важнее.
            list.fixedItemHeight =64;
            list.itemsSource = cacheRef;
            }

            // ============================================================
            // T-P17: Clothing/Modules ListView (M2 equipment в M4 UI)
            // ============================================================

            /// <summary>
            /// SESSION 2 rewrite: ручное построение equip rows (вместо ListView).
            /// ListView НЕ использовался — только клиппинг и проблемы с click.
            /// Строим rows напрямую как children container, все rows видны всегда.
            /// </summary>
            private void RebuildEquipmentListView()
            {
                // Clothing: rebuild в контейнер _clothingContainer (VisualElement)
                if (_clothingContainer != null)
                {
                    _clothingContainer.Clear();
                    foreach (var row in _clothingCache)
                    {
                        var ve = MakeManualEquipRow(row);
                        _clothingContainer.Add(ve);
                    }
                }
                // Modules
                if (_modulesContainer != null)
                {
                    _modulesContainer.Clear();
                    foreach (var row in _modulesCache)
                    {
                        var ve = MakeManualEquipRow(row);
                        _modulesContainer.Add(ve);
                    }
                }
            }

            /// <summary>
            /// SESSION 2: ручная row без ListView. Всегда видна, click работает.
            /// Используем VisualElement как кнопку + RegisterCallback<ClickEvent>
            /// вместо Button.clicked (которое требует focusable=true).
            /// </summary>
            private VisualElement MakeManualEquipRow(EquipRow data)
            {
                var row = new VisualElement();
                row.AddToClassList("equip-slot-row");

                // T-INV-ICON01: иконка надетого предмета (скрыта для пустого слота).
                var icon = new VisualElement { name = "equip-slot-icon" };
                icon.AddToClassList("equip-slot-icon");
                icon.pickingMode = PickingMode.Ignore;
                if (data.ItemId > 0)
                {
                    if (data.Data != null) ItemIconResolver.Apply(icon, data.Data.icon);
                    else ItemIconResolver.Apply(icon, data.ItemId, ProjectC.Items.ItemType.Equipment, data.ItemName);
                }
                else
                {
                    icon.AddToClassList("icon-empty");
                }
                row.Add(icon);

                var slot = new Label { name = "equip-slot-name", text = data.SlotName };
                slot.AddToClassList("equip-slot-name");
                row.Add(slot);

                var item = new Label { name = "equip-slot-item", text = data.ItemName };
                item.AddToClassList("equip-slot-item");
                row.Add(item);

                var bonuses = new Label { name = "equip-slot-bonuses" };
                bonuses.AddToClassList("equip-slot-bonuses");
                string bonusText = !string.IsNullOrEmpty(data.Bonuses) ? data.Bonuses : "—";
                if (!string.IsNullOrEmpty(data.TierText)) bonusText += $" ({data.TierText})";
                bonuses.text = bonusText;
                row.Add(bonuses);

                // Кнопка — VisualElement с RegisterCallback<ClickEvent> (нативный UI Toolkit click).
                // В отличие от Button.clicked, срабатывает на любой click без focusable.
                var btn = new VisualElement { name = "equip-slot-btn" };
                btn.AddToClassList("equip-slot-btn");
                var btnLabel = new Label { text = data.ItemId > 0 ? Loc.Get("ui.character.unequip") : Loc.Get("ui.character.no_data") };
                btnLabel.AddToClassList("equip-slot-btn-label");
                btnLabel.style.flexGrow = 1;
                btnLabel.style.unityTextAlign = UnityEngine.TextAnchor.MiddleCenter;
                btn.Add(btnLabel);
                if (data.ItemId > 0)
                {
                    var capturedData = data;
                    btn.RegisterCallback<ClickEvent>(evt => {
                        Debug.Log("!!!!! EQUIP CLICKED !!!!! slot=" + capturedData.SlotName + " id=" + capturedData.ItemId);
                        OnUnequipClicked(capturedData);
                        evt.StopPropagation();
                    });
                }
                else
                {
                    btn.SetEnabled(false);
                }
                row.Add(btn);

                return row;
            }

            /// <summary>
            /// SESSION 2 final: handler получает EquipRow напрямую (уже извлечено из userData).
            /// </summary>
            private void OnUnequipClicked(EquipRow data)
            {
                // RequestUnequipRpc(slot) → EquipmentServer
                var eqSvrType = System.Type.GetType("ProjectC.Equipment.EquipmentServer, Assembly-CSharp");
                if (eqSvrType == null) { Debug.LogWarning("[CharacterWindow] EquipmentServer not found"); return; }
                var inst = eqSvrType.GetMethod("GetStaticInstance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.Invoke(null, null)
                           ?? eqSvrType.GetProperty("Instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.GetValue(null);
                if (inst == null) { Debug.LogWarning("[CharacterWindow] EquipmentServer.Instance is null"); return; }
                var mi = eqSvrType.GetMethod("RequestUnequipRpc");
                if (mi == null) { Debug.LogWarning("[CharacterWindow] RequestUnequipRpc method not found"); return; }
                var defaultRpcParams = System.Activator.CreateInstance(typeof(Unity.Netcode.RpcParams));
                mi.Invoke(inst, new object[] { data.Slot, defaultRpcParams });
                if (Debug.isDebugBuild) Debug.Log($"[CharacterWindow] RequestUnequipRpc: slot={data.Slot} itemId={data.ItemId}");
            }

            // ----- Equipment subscription + refresh (M2 → M4) -----

            private void SubscribeEquipment()
            {
                if (_isEquipmentSubscribed) return;
                var eq = ProjectC.Equipment.EquipmentClientState.Instance;
                if (eq == null) return;
                eq.OnEquipmentUpdated += HandleEquipmentSnapshot;
                eq.OnEquipResult += HandleEquipResult;
                _isEquipmentSubscribed = true;
                Debug.Log("[CharacterWindow] Subscribed to EquipmentClientState (snapshot/result)");
            }

            private void UnsubscribeEquipment()
            {
                if (!_isEquipmentSubscribed) return;
                var eq = ProjectC.Equipment.EquipmentClientState.Instance;
                if (eq == null) { _isEquipmentSubscribed = false; return; }
                eq.OnEquipmentUpdated -= HandleEquipmentSnapshot;
                eq.OnEquipResult -= HandleEquipResult;
                _isEquipmentSubscribed = false;
            }

            private void HandleEquipmentSnapshot(ProjectC.Equipment.Dto.EquipmentSnapshotDto snap)
            {
                RefreshEquipmentCache(snap);
                RebuildEquipmentListView();
            }

            private void HandleEquipResult(ProjectC.Equipment.Dto.EquipResultDto result)
            {
                if (Debug.isDebugBuild)
                {
                    string msg = result.code switch
                    {
                        ProjectC.Equipment.Dto.EquipResultCode.Equipped   => $"✅ Надето: {result.itemId} ({result.slot})",
                        ProjectC.Equipment.Dto.EquipResultCode.Unequipped => $"✅ Снято: {result.slot}",
                        ProjectC.Equipment.Dto.EquipResultCode.Denied     => $"❌ {result.reason}",
                        _ => $"? unknown code={result.code}",
                    };
                    Debug.Log($"[CharacterWindow] OnEquipResult: {msg}");
                }
            }

            /// <summary>
            /// Fill _clothingCache + _modulesCache из EquipmentSnapshotDto (server-side per-player state).
            /// Показываем 13 clothing slots (Head..Accessory2, WeaponMain, WeaponOff) + 3 module slots.
            /// T-P17 MVP: показываем все 13 + 3 всегда (пустые слоты = "—" + disabled button).
            /// </summary>
            private void RefreshEquipmentCache(ProjectC.Equipment.Dto.EquipmentSnapshotDto snap)
            {
                _clothingCache.Clear();
                _modulesCache.Clear();

                // 13 clothing slots (Head..Accessory2, WeaponMain, WeaponOff) — заполняем всегда
                // (10 clothing + Module1..3 = 13, но Module1..3 относятся к modules)
                // Per EquipmentData.SLOT_COUNT=13: Head=0, Chest=1, ..., Module3=12
                // "clothing" = indices 0..9 (Head..WeaponOff), "modules" = indices 10..12 (Module1..3)

                // Clothing rows (10 slots)
                for (int idx = 0; idx < 10; idx++)
                {
                    var slot = ProjectC.Equipment.EquipmentData.IndexToSlot(idx);
                    int itemId = 0;
                    ProjectC.Items.ItemData itemData = null;
                    string itemName = "—";
                    string bonuses = "";
                    string tierText = "";
                    if (idx < snap.equip.slotOccupied.Length && snap.equip.slotOccupied[idx] == 1)
                    {
                        itemId = snap.equip.slotItemIds[idx];
                        itemName = LookupItemName(itemId);
                        itemData = LookupItemData(itemId);
                        if (itemData != null)
                        {
                            bonuses = FormatBonuses(itemData);
                            if (itemData is ProjectC.Equipment.ClothingItemData cd) tierText = $"T{cd.tier}";
                        }
                    }
                    _clothingCache.Add(new EquipRow
                    {
                        Slot = slot,
                        ItemId = itemId,
                        Data = itemData,
                        ItemName = itemName,
                        SlotName = slot.ToString(),
                        Bonuses = bonuses,
                        TierText = tierText,
                        IsModule = false,
                    });
                }

                // Module rows (3 slots)
                for (int idx = 10; idx < 13; idx++)
                {
                    var slot = ProjectC.Equipment.EquipmentData.IndexToSlot(idx);
                    int itemId = 0;
                    ProjectC.Items.ItemData itemData = null;
                    string itemName = "—";
                    string bonuses = "";
                    string tierText = "";
                    string moduleType = "";
                    if (idx < snap.equip.slotOccupied.Length && snap.equip.slotOccupied[idx] == 1)
                    {
                        itemId = snap.equip.slotItemIds[idx];
                        itemName = LookupItemName(itemId);
                        itemData = LookupItemData(itemId);
                        if (itemData != null)
                        {
                            bonuses = FormatBonuses(itemData);
                            if (itemData is ProjectC.Equipment.ModuleItemData md)
                            {
                                moduleType = md.moduleType.ToString();
                                tierText = $"T{md.tier}";
                            }
                        }
                    }
                    string fullBonuses = !string.IsNullOrEmpty(moduleType) ? $"[{moduleType}] {bonuses}" : bonuses;
                    _modulesCache.Add(new EquipRow
                    {
                        Slot = slot,
                        ItemId = itemId,
                        Data = itemData,
                        ItemName = itemName,
                        SlotName = slot.ToString(),
                        Bonuses = fullBonuses,
                        TierText = tierText,
                        IsModule = true,
                    });
                }
            }

            /// <summary>Lookup ItemData по itemId (InventoryWorld API). T-P17: best-effort — null если не найден.</summary>
            private ProjectC.Items.ItemData LookupItemData(int itemId)
            {
                if (itemId == 0) return null;
                var inv = ProjectC.Items.InventoryWorld.Instance;
                if (inv == null) return null;
                return inv.GetItemDefinition(itemId);
            }

            private string LookupItemName(int itemId)
            {
                var d = LookupItemData(itemId);
                return d != null && !string.IsNullOrEmpty(d.itemName) ? d.itemName : $"#{itemId}";
            }

            /// <summary>Format stat bonuses clothing/module → "+3 STR" / "+1 STR, +1 INT".</summary>
            private string FormatBonuses(ProjectC.Items.ItemData itemData)
            {
                if (itemData is ProjectC.Equipment.ClothingItemData cd)
                {
                    var parts = new System.Collections.Generic.List<string>();
                    if (cd.strengthBonus != 0) parts.Add($"{(cd.strengthBonus > 0 ? "+" : "")}{cd.strengthBonus:F0} STR");
                    if (cd.dexterityBonus != 0) parts.Add($"{(cd.dexterityBonus > 0 ? "+" : "")}{cd.dexterityBonus:F0} DEX");
                    if (cd.intelligenceBonus != 0) parts.Add($"{(cd.intelligenceBonus > 0 ? "+" : "")}{cd.intelligenceBonus:F0} INT");
                    if (cd.strengthMultiplier > 0) parts.Add($"STR×{1f + cd.strengthMultiplier:F2}");
                    if (cd.dexterityMultiplier > 0) parts.Add($"DEX×{1f + cd.dexterityMultiplier:F2}");
                    if (cd.intelligenceMultiplier > 0) parts.Add($"INT×{1f + cd.intelligenceMultiplier:F2}");
                    return parts.Count > 0 ? string.Join(", ", parts) : "—";
                }
                if (itemData is ProjectC.Equipment.ModuleItemData md)
                {
                    var parts = new System.Collections.Generic.List<string>();
                    if (md.strengthBonus != 0) parts.Add($"{(md.strengthBonus > 0 ? "+" : "")}{md.strengthBonus:F0} STR");
                    if (md.dexterityBonus != 0) parts.Add($"{(md.dexterityBonus > 0 ? "+" : "")}{md.dexterityBonus:F0} DEX");
                    if (md.intelligenceBonus != 0) parts.Add($"{(md.intelligenceBonus > 0 ? "+" : "")}{md.intelligenceBonus:F0} INT");
                    if (md.sensorRangeBonus > 0) parts.Add($"Sensor+{md.sensorRangeBonus:F0}m");
                    if (md.craftingSpeedMultiplier > 0) parts.Add($"Craft×{1f + md.craftingSpeedMultiplier:F2}");
                    if (md.weaponDamageBonus > 0) parts.Add($"DMG+{md.weaponDamageBonus:F0}");
                    return parts.Count > 0 ? string.Join(", ", parts) : "—";
                }
                return "—";
            }

            // ---- Row factory ----
            private VisualElement MakeQuestRow()
            {
            var row = new VisualElement();
            row.AddToClassList("quest-row");
            // T-Q21 fix: top-line (badge+title+counter+track) в одном horizontal row.
            // Раньше всё было column → track-btn уезжал за границу 64px фиксированной высоты.
            var topLine = new VisualElement { name = "row-top-line" };
            topLine.AddToClassList("quest-row-top-line");
            row.Add(topLine);

            var badge = new Label { name = "row-state" };
            badge.AddToClassList("quest-row-state");
            topLine.Add(badge);
            var title = new Label { name = "row-title" };
            title.AddToClassList("quest-row-title");
            topLine.Add(title);
            var obj = new Label { name = "row-objectives" };
            obj.AddToClassList("quest-row-objectives");
            topLine.Add(obj);
            // T-Q12: per-row "Следить" / "Не следить" button (toggle).
            var trackBtn = new Button { name = "row-track-btn" };
            trackBtn.AddToClassList("quest-row-track-btn");
            trackBtn.text = Loc.Get("ui.quest.track");
            trackBtn.RegisterCallback<ClickEvent>(OnQuestRowTrackClicked);
            topLine.Add(trackBtn);

            // T-Q21: nested objectives list (vertical container, populated в BindQuestRow).
            var objContainer = new VisualElement { name = "row-objectives-container" };
            objContainer.AddToClassList("quest-row-objectives-container");
            row.Add(objContainer);
            return row;
            }

            private void BindQuestRow(VisualElement row, int index)
            {
            if (row == null) return;
            var src = row.userData as List<QuestListItem>;
            // resolve source via parent list traversal (UI Toolkit quirk)
            if (src == null) src = ResolveQuestRowList(row);
            if (src == null || index <0 || index >= src.Count) return;
            var q = src[index];
            row.userData = q.questId; // T-Q12: store for track-btn handler.
            var badge = row.Q<Label>("row-state");
            var title = row.Q<Label>("row-title");
            var obj = row.Q<Label>("row-objectives");

            // badge — чистим все state-классы, добавляем текущий
            badge.RemoveFromClassList("quest-row-state-active");
            badge.RemoveFromClassList("quest-row-state-completed");
            badge.RemoveFromClassList("quest-row-state-failed");
            badge.RemoveFromClassList("quest-row-state-discovered");
            if (!string.IsNullOrEmpty(q.stateBadge)) badge.AddToClassList(q.stateBadge);
            badge.text = q.stateLabel ?? "";

            title.text = q.displayName ?? q.questId ?? "(unknown)";

            obj.text = (q.objectiveTotalCount >0)
            ? $"{q.objectiveCompletedCount}/{q.objectiveTotalCount}"
            : "";

            // T-Q12: track button toggle (текст обновляется при каждом bind).
            var trackBtn = row.Q<Button>("row-track-btn");
            if (trackBtn != null)
            {
            var trkInst = QuestTracker.Instance;
            bool isTracked = trkInst != null && trkInst.TrackedQuestId == q.questId;
            trackBtn.text = isTracked ? Loc.Get("ui.quest.untrack") : Loc.Get("ui.quest.track");
            }

            // T-Q21: render objectives list under the quest row.
            var objContainer = row.Q<VisualElement>("row-objectives-container");
            if (objContainer != null)
            {
                objContainer.Clear();
                if (q.objectives != null)
                {
                    for (int k = 0; k < q.objectives.Count; k++)
                    {
                        var o = q.objectives[k];
                        var lbl = new Label();
                        lbl.AddToClassList("quest-row-objective-line");
                        if (o.completed) lbl.AddToClassList("quest-row-objective-line-done");
                        // Format: ☐/☑ Description (current/total) или просто description
                        string bullet = o.completed ? "☑" : "☐";
                        string counter = "";
                        if (o.requiredQuantity > 1)
                        {
                            counter = $" ({o.currentValue}/{o.requiredQuantity})";
                        }
                        lbl.text = $"  {bullet} {o.description}{counter}";
                        objContainer.Add(lbl);
                    }
                }
            }
            }

            // T-Q21: cleanup nested objectives container (prevent VisualElement leak).
            private void UnbindQuestRow(VisualElement row, int index)
            {
            if (row == null) return;
            var objContainer = row.Q<VisualElement>("row-objectives-container");
            if (objContainer != null) objContainer.Clear();
            }
            private void OnQuestRowTrackClicked(ClickEvent evt)
            {
            var btn = evt.target as Button;
            if (btn == null) return;
            // T-Q21 fix: кнопка теперь внутри row-top-line, ищем parent с userData (row).
            VisualElement row = btn.parent;
            while (row != null && row.userData == null) row = row.parent;
            if (row == null) {
                Debug.LogWarning("[CharacterWindow] OnQuestRowTrackClicked: row not found (no parent with userData)");
                return;
            }
            var questId = row.userData as string;
            if (string.IsNullOrEmpty(questId)) {
                Debug.LogWarning($"[CharacterWindow] OnQuestRowTrackClicked: questId is null (userData type={row.userData?.GetType().Name ?? "null"})");
                return;
            }
            Debug.Log($"[CharacterWindow] OnQuestRowTrackClicked: questId={questId}");
            var trk = QuestTracker.GetOrFindInstance();
            if (trk == null)
            {
            SetMessage(Loc.Get("ui.system.questtracker_unavailable"), true);
            return;
            }
            if (trk.TrackedQuestId == questId) trk.Untrack();
            else trk.Track(questId);
            // Обновить текст кнопок в обоих списках (active/discovered).
            RefreshQuestsCache();
            }

            private static List<QuestListItem> ResolveQuestRowList(VisualElement row)
            {
            // Walk up parent chain до ListView, читаем itemsSource.
            var cur = row?.parent;
            while (cur != null)
            {
            if (cur is ListView lv && lv.itemsSource is List<QuestListItem> q) return q;
            cur = cur.parent;
            }
            return null;
            }

            // ---- Refresh cache (single source of truth: QuestClientState.CurrentSnapshot) ----
            private void RefreshQuestsCache()
            {
            _questsActiveCache.Clear();
            _questsCompletedCache.Clear();
            _questsFailedCache.Clear();
            _questsDiscoveredCache.Clear();

            var qs = QuestClientState.Instance;
            if (qs == null || !qs.CurrentSnapshot.HasValue)
            {
            ApplyQuestListRefresh();
            ApplyQuestJournalFilters();
            return;
            }

            var snap = qs.CurrentSnapshot.Value;
            var quests = snap.quests;
            if (quests == null)
            {
            ApplyQuestListRefresh();
            ApplyQuestJournalFilters();
            return;
            }

            foreach (var q in quests)
            {
            var item = BuildQuestListItem(q);
            // Discovered=0, Offered=1, Active=2, Completed=3, Failed=4, TurnedIn=5.
            switch (q.state)
            {
            case (byte)QuestState.Active:
            _questsActiveCache.Add(item);
            break;
            case (byte)QuestState.Completed:
            case (byte)QuestState.TurnedIn:
            _questsCompletedCache.Add(item);
            break;
            case (byte)QuestState.Failed:
            _questsFailedCache.Add(item);
            break;
            case (byte)QuestState.Discovered:
            case (byte)QuestState.Offered:
            _questsDiscoveredCache.Add(item);
            break;
            }
            }

            ApplyQuestListRefresh();
            ApplyQuestJournalFilters();
            UpdateQuestMessage();
            }

            private static QuestListItem BuildQuestListItem(QuestProgressDto q)
            {
            var item = new QuestListItem
            {
            questId = q.questId ?? "",
            displayName = !string.IsNullOrEmpty(q.displayName) ? q.displayName : (q.questId ?? "(unknown)"),
            state = q.state,
            stateLabel = GetQuestStateLabel(q.state),
            stateBadge = GetQuestStateBadgeClass(q.state),
            objectiveCompletedCount =0,
            objectiveTotalCount =0,
            };

            var objs = q.objectives;
            if (objs != null)
            {
            item.objectiveTotalCount = objs.Length;
            foreach (var o in objs) if (o.completed) item.objectiveCompletedCount++;
            // T-Q21: populate nested objectives list (description + current/required for UI).
            if (item.objectives == null) item.objectives = new System.Collections.Generic.List<ObjectiveRowItem>(objs.Length);
            else item.objectives.Clear();
            for (int j = 0; j < objs.Length; j++)
            {
                var o = objs[j];
                item.objectives.Add(new ObjectiveRowItem
                {
                    description = o.description ?? o.objectiveId ?? "",
                    completed = o.completed,
                    currentValue = o.currentValue,
                    requiredQuantity = o.requiredQuantity > 0 ? o.requiredQuantity : 1
                });
            }
            }
            else if (item.objectives != null)
            {
                item.objectives.Clear();
            }
            item.objectivesSummary = item.objectiveTotalCount >0
            ? $"{item.objectiveCompletedCount}/{item.objectiveTotalCount}"
            : "";
            return item;
            }

            private static string GetQuestStateLabel(byte state)
            {
            switch (state)
            {
            case (byte)QuestState.Discovered: return Loc.Get("ui.quest.state.discovered");
            case (byte)QuestState.Offered: return Loc.Get("ui.quest.state.offered");
            case (byte)QuestState.Active: return Loc.Get("ui.quest.state.active");
            case (byte)QuestState.Completed: return Loc.Get("ui.quest.state.completed");
            case (byte)QuestState.TurnedIn: return Loc.Get("ui.quest.state.turned_in");
            case (byte)QuestState.Failed: return Loc.Get("ui.quest.state.failed");
            default: return state.ToString();
            }
            }

            private static string GetQuestStateBadgeClass(byte state)
            {
            switch (state)
            {
            case (byte)QuestState.Active: return "quest-row-state-active";
            case (byte)QuestState.Completed:
            case (byte)QuestState.TurnedIn: return "quest-row-state-completed";
            case (byte)QuestState.Failed: return "quest-row-state-failed";
            case (byte)QuestState.Discovered:
            case (byte)QuestState.Offered: return "quest-row-state-discovered";
            default: return "quest-row-state";
            }
            }

            private void ApplyQuestListRefresh()
            {
            // T-Q21: schedule на next frame — fixedItemHeight=0 (variable) layout update + bindItem
            // могут race с одновременным RefreshItems → ArgumentOutOfRangeException в ReleaseItem.
            // Отложенный вызов гарантирует что предыдущий layout pass завершился.
            if (_pendingQuestRefresh) return;
            _pendingQuestRefresh = true;
            StartCoroutine(DeferredQuestRefresh());
            }

            private bool _pendingQuestRefresh;

            private System.Collections.IEnumerator DeferredQuestRefresh()
            {
            yield return null;  // wait one frame
            _pendingQuestRefresh = false;
            ApplyQuestListRefreshImmediate();
            }

            private void ApplyQuestListRefreshImmediate()
            {
            // Rebuild only if reference changed (RefreshItems — UI Toolkit pitfall R3-005).
            if (_questsActiveList != null)
            {
            if (!ReferenceEquals(_questsActiveList.itemsSource, _questsActiveCache))
            _questsActiveList.itemsSource = _questsActiveCache;
            _questsActiveList.RefreshItems();
            }
            if (_questsCompletedList != null)
            {
            if (!ReferenceEquals(_questsCompletedList.itemsSource, _questsCompletedCache))
            _questsCompletedList.itemsSource = _questsCompletedCache;
            _questsCompletedList.RefreshItems();
            }
            if (_questsFailedList != null)
            {
            if (!ReferenceEquals(_questsFailedList.itemsSource, _questsFailedCache))
            _questsFailedList.itemsSource = _questsFailedCache;
            _questsFailedList.RefreshItems();
            }
            if (_questsDiscoveredList != null)
            {
            if (!ReferenceEquals(_questsDiscoveredList.itemsSource, _questsDiscoveredCache))
            _questsDiscoveredList.itemsSource = _questsDiscoveredCache;
            _questsDiscoveredList.RefreshItems();
            }
            }

            private void UpdateQuestMessage()
            {
            if (_messageLabel == null || _activeTab != "quests") return;
            int a = _questsActiveCache.Count;
            int c = _questsCompletedCache.Count;
            int f = _questsFailedCache.Count;
            int d = _questsDiscoveredCache.Count;
            if (a + c + f + d ==0)
            {
            _messageLabel.text = Loc.Get("ui.character.no_quests", "No quests in journal. Server model in development (T-Q15+)");
            _messageLabel.style.color = new StyleColor(new Color(0.7f,0.7f,0.9f));
            }
            else
            {
            _messageLabel.text = Loc.Format("ui.character.quests_summary", a, c, f, d);
            _messageLabel.style.color = new StyleColor(new Color(0.9f,0.9f,0.9f));
            }
            }

            // ---- Handlers (R3-005 cross-tab: unconditional refresh, gated UI rebuild) ----
            private void HandleQuestSnapshotUpdated(QuestSnapshotDto snap)
            {
            // cache — ALWAYS refresh (projection of server state).
            RefreshQuestsCache();
            if (Debug.isDebugBuild) Debug.Log($"[CharacterWindow] HandleQuestSnapshotUpdated: {snap.quests?.Length ?? 0} quests, tab={_activeTab}, discovered={_questsDiscoveredCache.Count}");
            }

            private void HandleQuestResult(QuestResultDto result)
            {
            if (_messageLabel == null || !IsVisible()) return;
            bool isOk = result.code == (byte)QuestResultCode.Ok;
            if (isOk)
            {
            _messageLabel.text = result.message ?? "OK";
            _messageLabel.style.color = new StyleColor(new Color(0.4f,0.95f,0.4f));
            }
            else
            {
            _messageLabel.text = result.message ?? $"Ошибка ({result.code})";
            _messageLabel.style.color = new StyleColor(new Color(0.95f,0.4f,0.4f));
            }
            // После Accept-кнопки сервер пришлёт snapshot — RefreshQuestsCache уже вызван через OnSnapshotUpdated.
            }

            private void HandleQuestDiscovered(string questId, string displayName)
            {
            // EventDriven push. Refresh cache + покажем в message (не gated, cross-tab).
            RefreshQuestsCache();
            if (_messageLabel != null && IsVisible())
            {
            _messageLabel.text = Loc.Format("ui.character.new_quest", displayName);
            _messageLabel.style.color = new StyleColor(new Color(0.9f,0.85f,0.5f));
            }
            }

            // ---- Accept action ----
            private void OnAcceptQuestClicked()
            {
            if (_questsDiscoveredList == null)
            {
            SetMessage(Loc.Get("ui.quest.discovered_unavailable"), true);
            return;
            }
            var src = _questsDiscoveredList.itemsSource as List<QuestListItem>;
            if (src == null || _selectedDiscoveredQuest <0 || _selectedDiscoveredQuest >= src.Count)
            {
            SetMessage(Loc.Get("ui.character.select_discovered", "Select a quest in the 'Discovered' section to accept"));
            return;
            }
            var q = src[_selectedDiscoveredQuest];
            var qs = QuestClientState.Instance;
            if (qs == null)
            {
            SetMessage(Loc.Get("ui.system.queststate_unavailable"), true);
            return;
            }
            // T-Q15 stub: сервер пока не делает TryAccept, но RPC дойдёт, rate-limit OK.
            qs.RequestAcceptQuest(q.questId, "");
            SetMessage(Loc.Format("ui.character.accept_request", q.displayName ?? ""));
            }

            // T-P19: Отказаться от квеста (reject/abandon — заглушка, серверная часть не реализована)
            private void OnRejectQuestClicked()
            {
            SetMessage(Loc.Get("ui.quest.reject_unavailable"));
            }


            // Actions: contracts (реюз MarketWindow логики)
            // ============================================================









        private void OnCloseClicked() => SetVisible(false);

        /// <summary>Override UXML hardcoded section titles with Loc.Get() after build.</summary>
        private void OverrideSectionTitles()
        {
            // Character tab: section titles
            var titles = _characterSection?.Query<Label>(className: "progression-col-title").ToList();
            if (titles != null && titles.Count >= 5)
            {
                titles[0].text = Loc.Get("ui.character.section.clothing");      // "Одежда"
                titles[1].text = Loc.Get("ui.character.section.modules");       // "Модули"
                titles[2].text = Loc.Get("ui.character.section.stats");         // "Характеристики"
                titles[3].text = Loc.Get("ui.character.section.combat_skills"); // "Изученные боевые навыки"
                titles[4].text = Loc.Get("ui.character.section.social_skills"); // "Социальные навыки"
            }
            // Skill tree buttons
            var skillBtn = _characterSection?.Q<Label>("open-skill-tree-btn");
            if (skillBtn != null) skillBtn.text = Loc.Get("ui.character.btn.skill_tree");
            var socialBtn = _characterSection?.Q<Label>("open-social-skill-tree-btn");
            if (socialBtn != null) socialBtn.text = Loc.Get("ui.character.btn.skill_tree");

            // Ship tab
            var shipTitle = _shipSection?.Q<Label>(className: "section-title");
            if (shipTitle != null) shipTitle.text = Loc.Get("ui.character.section.my_ships");
            var shipEmpty = _shipSection?.Q<Label>("ship-empty-label");
            if (shipEmpty != null) shipEmpty.text = Loc.Get("ui.character.ship_empty");
            var cargoHeader = _shipSection?.Q<Label>(className: "ship-info-header");
            if (cargoHeader != null) cargoHeader.text = Loc.Get("ui.character.section.cargo");
            var modulesHeader = _shipSection?.Q<Label>(className: "ship-col-header");
            if (modulesHeader != null) modulesHeader.text = Loc.Get("ui.character.section.installed_modules");

            // Knowledge tab
            var knowledgeTitle = _knowledgeSection?.Q<Label>(className: "section-title");
            if (knowledgeTitle != null) knowledgeTitle.text = Loc.Get("ui.character.section.knowledge");
            var kTitles = _knowledgeSection?.Query<Label>(className: "knowledge-section-title").ToList();
            if (kTitles != null && kTitles.Count >= 4)
            {
                kTitles[0].text = Loc.Get("ui.character.knowledge.factions");
                kTitles[1].text = Loc.Get("ui.character.knowledge.npc");
                kTitles[2].text = Loc.Get("ui.character.knowledge.skills");
                kTitles[3].text = Loc.Get("ui.character.knowledge.recipes");
                // T-KNFACT01: пятая подгруппа
                if (kTitles.Count >= 5)
                    kTitles[4].text = Loc.Get("ui.character.knowledge.factories", "Заводы");
            }

            // Inventory tab
            var invDetailTitle = _inventorySection?.Q<Label>(className: "detail-title");
            if (invDetailTitle != null) invDetailTitle.text = Loc.Get("ui.character.section.item_desc");
            var invDetailName = _inventorySection?.Q<Label>("inventory-detail-name");
            if (invDetailName != null) invDetailName.text = Loc.Get("ui.character.select_item_left");

            // Quests tab
            var questsTitle = _questsSection?.Q<Label>(className: "section-title");
            if (questsTitle != null) questsTitle.text = Loc.Get("ui.character.section.quests");
            var qTitles = _questsSection?.Query<Label>(className: "quests-section-title").ToList();
            if (qTitles != null && qTitles.Count >= 4)
            {
                qTitles[0].text = Loc.Get("ui.character.quests.active");
                qTitles[1].text = Loc.Get("ui.character.quests.completed");
                qTitles[2].text = Loc.Get("ui.character.quests.failed");
                qTitles[3].text = Loc.Get("ui.character.quests.discovered");
            }
        }

        // ============================================================
        // Visibility (4 FIX'а из MarketWindow)
        // ============================================================

        private bool _showInProgress;

        public void Show()
        {
            // Guard: prevent recursive Show→EnsureBuilt→Show loop
            if (_showInProgress) return;
            _showInProgress = true;

            try
            {
                // Defensive guard: если _doc == null (Awake не успел), инициализируем лениво.
                if (_doc == null) _doc = GetComponent<UIDocument>();
                if (_doc == null)
                {
                    Debug.LogError("[CharacterWindow] Show(): нет UIDocument на GameObject");
                    return;
                }
                // FIX: idempotent — если по какой-то причине дерево потеряно, пересоберём.
                bool rebuild = !_built || _mainContainer == null || !IsLayoutValid();
                bool refreshKnowledge = !rebuild && _activeTab == "knowledge" && !IsVisible();
                if (rebuild)
                {
                    Debug.LogWarning("[CharacterWindow] Show(): UI not built or layout invalid, rebuilding");
                    EnsureBuilt();
                }
                // FIX: Включаем приём pointer events на root, чтобы клики по окну работали.
                if (_root != null) _root.pickingMode = PickingMode.Position;
                SetVisible(true);
                if (_activeTab == "inventory") _inventoryTab?.RefreshIfDirty();
                if (refreshKnowledge)
                {
                    // T-QKN01: все подсписки, а не только rep+NPC (раньше skills/recipes
                    // освежались только при SwitchTab).
                    RefreshReputationCache();
                    RefreshNpcAttitudeCache();
                    RefreshSkillsKnowledgeCache();
                    RefreshRecipesKnowledgeCache();
                    RefreshFactoriesKnowledgeCache(); // T-KNFACT01
                }
            }
            finally
            {
                _showInProgress = false;
            }

            RefreshTimeInfo();

            // FIX: race с RPC — если данные ещё не пришли, показываем placeholder.
            if (ContractClientState.Instance == null || !ContractClientState.Instance.CurrentSnapshot.HasValue)
            {
                if (_messageLabel != null && _activeTab == "contracts")
                {
                    _messageLabel.text = Loc.Get("ui.character.loading_contracts");
                    _messageLabel.style.color = new StyleColor(new Color(0.7f, 0.7f, 0.9f));
                }
            }

            _doc?.rootVisualElement?.MarkDirtyRepaint();
            if (_doc?.rootVisualElement != null)
            {
                _doc.rootVisualElement.schedule.Execute(() => _doc.rootVisualElement.MarkDirtyRepaint()).StartingIn(50);
            }
        }

        public void Hide()
        {
            // FIX: Выключаем pointer events — иначе невидимый _root перехватывает клики.
            if (_root != null) _root.pickingMode = PickingMode.Ignore;
            SetVisible(false);
        }

        public void Toggle()
        {
            bool currentVisible = _mainContainer != null && _mainContainer.style.display == DisplayStyle.Flex;
            bool newVisible = !currentVisible;
            if (newVisible) Show(); else Hide();
        }

        public bool IsVisible()
        {
            return _mainContainer != null && _mainContainer.style.display == DisplayStyle.Flex;
        }

        /// <summary>T-QKN01: фокус в поисковом поле фильтра (NetworkPlayer не должен тогглить окно по P во время печати).</summary>
        public bool IsFilterSearchFocused()
        {
            return _filterSearch != null && _filterSearch.panel != null && _filterSearch.panel.focusController != null
                && _filterSearch.panel.focusController.focusedElement == _filterSearch;
        }

        private void SetVisible(bool v)
        {
            if (_mainContainer == null) _mainContainer = _root?.Q<VisualElement>("main-container");
            if (_mainContainer != null)
            {
                _mainContainer.style.display = v ? DisplayStyle.Flex : DisplayStyle.None;
                if (v) ApplyInlineFallbackStyles(_mainContainer);
            }
            // FIX: Cursor — flight-режим держит курсор залоченным. При открытом UI отпускаем.
            if (v)
            {
                UnityEngine.Cursor.lockState = CursorLockMode.None;
                UnityEngine.Cursor.visible = true;
            }
            else
            {
                var nm = NetworkManager.Singleton;
                if (nm != null && nm.IsListening)
                {
                    UnityEngine.Cursor.lockState = CursorLockMode.Locked;
                    UnityEngine.Cursor.visible = false;
                }
            }
        }

        private static void ApplyInlineFallbackStyles(VisualElement main)
        {
            // FIX: на 1-м кадре resolvedStyle=initial (USS не успел примениться) — задаём
            // только позиционирование и размеры inline. Всё остальное (фон, рамка, шрифт,
            // padding, цвет) теперь в CharacterWindow.uss с !important, который перебивает
            // UnityDefaultRuntimeTheme. Дублировать эти свойства inline больше не нужно.
            main.style.position = Position.Absolute;
            main.style.top    = new Length(4,  LengthUnit.Percent);
            main.style.left   = new Length(50, LengthUnit.Percent);
            main.style.translate = new StyleTranslate(new Translate(new Length(-50, LengthUnit.Percent), 0));
            main.style.width      = 720;
            main.style.maxWidth   = new Length(90, LengthUnit.Percent);
            main.style.maxHeight  = new Length(92, LengthUnit.Percent);
        }

        // ============================================================
        // Utils
        // ============================================================

        private void SetMessage(string msg, bool isError = false)
        {
            if (_messageLabel == null) return;
            _messageLabel.text = msg;
            _messageLabel.style.color = isError
                ? new StyleColor(new Color(0.95f, 0.4f, 0.4f))
                : new StyleColor(new Color(0.9f, 0.9f, 0.9f));
        }

        private static int FindSelectedItemIndex<T>(ListView list, IEnumerable<object> selectedItems)
        {
            // Копия из MarketWindow.cs (UI Toolkit 6.x selectionChanged даёт IEnumerable<object>).
            if (selectedItems == null) return -1;
            object first = null;
            foreach (var o in selectedItems) { first = o; break; }
            if (first == null) return -1;
            var src = list.itemsSource;
            if (src is T[] arr) return Array.IndexOf(arr, (T)first);
            if (src is IList<T> listT)
            {
                for (int i = 0; i < listT.Count; i++)
                    if (EqualityComparer<T>.Default.Equals(listT[i], (T)first)) return i;
            }
            return -1;
        }

        private void FindLocalPlayer()
        {
            // Копия логики из MarketInteractor.FindLocalPlayer — тот же ghost-фильтр (сцен-placed PlayerSpawner).
            var players = FindObjectsByType<NetworkPlayer>(FindObjectsInactive.Exclude);
            for (int i = 0; i < players.Length; i++)
            {
                if (players[i] == null || !players[i].IsOwner) continue;
                if (players[i].GetComponent<NetworkPlayerSpawner>() != null) continue;
                _localPlayer = players[i];
                return;
            }
        }

        /// <summary>
        /// R4 (ARCHITECTURE_AUDIT): читать HP напрямую из NetworkVariable PlayerTarget,
        /// а не только из StatsSnapshotDto. Устраняет дуальную синхронизацию.
        /// </summary>
        private void RefreshHpFromNetworkVariable()
        {
            if (_statHpBarFill == null && _statHpValue == null) return;
            if (_localPlayer == null) FindLocalPlayer();
            if (_localPlayer == null) return;

            var pt = _localPlayer.GetComponent<ProjectC.Combat.PlayerTarget>();
            if (pt == null) return;

            int curHp = pt.GetCurrentHp();
            int maxHp = pt.GetMaxHp();

            if (_statHpBarFill != null)
            {
                float hpPct = maxHp > 0 ? Mathf.Clamp01((float)curHp / maxHp) * 100f : 0f;
                _statHpBarFill.style.width = new StyleLength(new Length(hpPct, LengthUnit.Percent));
            }
            if (_statHpValue != null)
            {
                _statHpValue.text = $"{curHp}/{maxHp}";
            }
        }

        // ============================================================
        // Contract helpers (статические — копия из MarketWindow.cs)
        // ============================================================








    }
}
