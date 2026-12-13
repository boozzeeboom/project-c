// Project C: Skills/Battle — T-INP-09
// SkillTreeWindow: полноэкранный overlay для просмотра/изучения/забывания навыков.
// В CharacterWindow показываются только LEARNED (компактный список).
// Design: docs/Character/Skills/Battle/60_SKILL_TREE_WINDOW_DESIGN.md

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using ProjectC.Skills.Dto;
using ProjectC.Localization;

namespace ProjectC.Skills.UI
{
    [RequireComponent(typeof(UIDocument))]
    public class SkillTreeWindow : MonoBehaviour
    {
        public static SkillTreeWindow Instance { get; private set; }

        [Header("Resources paths")]
        [SerializeField] private string _uxmlResourcePath = "UI/SkillTreeWindow";
        [SerializeField] private string _ussResourcePath = "UI/SkillTreeWindow";

        private UIDocument _doc;
        private VisualElement _rootContainer;
        private VisualElement _rootInner;
        private bool _built = false;

        private readonly List<SkillNodeConfig> _allSkillConfigs = new List<SkillNodeConfig>();
        private readonly List<SkillNodeConfig> _filteredSkills = new List<SkillNodeConfig>();
        private string _selectedSkillId;
        private SkillDisciplineFilter _activeFilter = SkillDisciplineFilter.All;
        private string _searchQuery = "";

        private VisualElement _skillListContainer;
        private VisualElement _treeContent;
        private readonly Dictionary<string, VisualElement> _treeNodeRefs = new Dictionary<string, VisualElement>();
        // T-INP-10: slot overview (read-only индикатор 6 биндов слева)
        private VisualElement _slotOverviewContainer;
        private static readonly Skills.SkillInputSlot[] _overviewSlotsOrdered = new[]
        {
            Skills.SkillInputSlot.Primary, Skills.SkillInputSlot.Secondary,
            Skills.SkillInputSlot.Slot1, Skills.SkillInputSlot.Slot2, Skills.SkillInputSlot.Slot3, Skills.SkillInputSlot.Slot4,
        };
        // Pan (T-INP-12): minimal drag-to-pan, no zoom/fit. Only changes scrollOffset.
        private ScrollView _treeScroll;
        private bool _isPanning = false;
        private Vector2 _panStartMouse;
        private Vector2 _panStartScroll;
        // Zoom (T-INP-13): plain wheel. transform.scale on _treeContent. No fit, no layout changes.
        private float _zoom = 1.0f;
        private VisualElement _detailName;
        private Label _detailDesc;
        private Label _detailEffects;
        private Label _detailCost;
        private Label _detailTier;
        private VisualElement _detailPrereqContainer;
        private VisualElement _detailDepsContainer;
        private VisualElement _btnLearn;
        private VisualElement _btnForget;
        // Phase 3: BindSlot buttons (like _btnLearn/_btnForget)
        private VisualElement _btnBindPrimary;
        private VisualElement _btnBindSecondary;
        private VisualElement _btnBindSlot1;
        private VisualElement _btnBindSlot2;
        private VisualElement _btnBindSlot3;
        private VisualElement _btnBindSlot4;
        // Phase 3: BindSlot buttons
                private TextField _searchField;
        private readonly Dictionary<SkillDisciplineFilter, VisualElement> _chipRefs = new Dictionary<SkillDisciplineFilter, VisualElement>();

        private enum SkillDisciplineFilter { All, Melee, Ranged, Defense, Placed }
        private bool _isSkillsSubscribed;

        private void Awake()
        {
            if (Instance == null) Instance = this;
            else if (Instance != this) { Destroy(gameObject); return; }
            if (_doc == null) _doc = GetComponent<UIDocument>();
            if (_doc != null && _doc.panelSettings == null)
            {
                var ps = Resources.Load<PanelSettings>("UI/SkillTreePanelSettings");
                if (ps != null) _doc.panelSettings = ps;
            }
        }

        private void OnEnable() { EnsureBuilt(); TrySubscribeSkills(); Loc.OnLocaleChanged += HandleLocaleChanged; }
        private void OnDisable() { UnsubscribeSkills(); Loc.OnLocaleChanged -= HandleLocaleChanged; }
        private void OnDestroy() { if (Instance == this) Instance = null; }
        private void Start() { EnsureBuilt(); TrySubscribeSkills(); }

        private void EnsureBuilt()
        {
            if (_built) return;
            if (_doc == null) _doc = GetComponent<UIDocument>();
            if (_doc == null || _doc.rootVisualElement == null) return;

            var uxml = Resources.Load<VisualTreeAsset>(_uxmlResourcePath);
            var uss = Resources.Load<StyleSheet>(_ussResourcePath);
            if (uxml == null) { Debug.LogError("[SkillTreeWindow] UXML not found"); return; }

            // UI_TOOLKIT_GUIDE §0a.4b: Clear + Clone + Add
            _doc.rootVisualElement.Clear();
            if (uss != null) _doc.rootVisualElement.styleSheets.Add(uss);

            _rootContainer = uxml.CloneTree();
            _rootContainer.name = "skill-tree-container";
            // USS directly on TemplateContainer (cascade from parent may not reach it)
            if (uss != null && !_rootContainer.styleSheets.Contains(uss))
                _rootContainer.styleSheets.Add(uss);
            _doc.rootVisualElement.Add(_rootContainer);

            // DEBUG: background fallback if USS doesn't load
            // (убрано — .stw-root из USS задаёт свой фон)
            // Stretch positioning (USS will refine)
            _rootContainer.style.position = Position.Absolute;
            _rootContainer.style.left = 0;
            _rootContainer.style.top = 0;
            _rootContainer.style.right = 0;
            _rootContainer.style.bottom = 0;
            _rootContainer.pickingMode = PickingMode.Ignore;
            _rootContainer.style.display = DisplayStyle.None;

            // Cache UI refs
            _rootInner = _rootContainer.Q<VisualElement>("skill-tree-root");
            // T-UI22 S3: стеклянный объём окна дерева (тень + кромка, как CN-попап).
            ProjectC.UI.LiquidGlass.ApplyWindow(_rootInner);
            _skillListContainer = _rootContainer.Q<VisualElement>("skill-list-container");
            _treeContent = _rootContainer.Q<VisualElement>("tree-content");
            _treeContent.generateVisualContent += OnTreePaintEdges;
            _treeScroll = _rootContainer.Q<ScrollView>("tree-canvas-scroll");
            RegisterTreePan();
            _detailName = _rootContainer.Q<VisualElement>("detail-name");
            _detailDesc = _rootContainer.Q<Label>("detail-desc");
            _detailEffects = _rootContainer.Q<Label>("detail-effects");
            _detailCost = _rootContainer.Q<Label>("detail-cost");
            _detailTier = _rootContainer.Q<Label>("detail-tier");
            _detailPrereqContainer = _rootContainer.Q<VisualElement>("detail-prereq-container");
            _detailDepsContainer = _rootContainer.Q<VisualElement>("detail-deps-container");
            _btnLearn = _rootContainer.Q<VisualElement>("btn-learn");
            _btnForget = _rootContainer.Q<VisualElement>("btn-forget");
            _btnBindPrimary   = _rootContainer.Q<VisualElement>("btn-bind-primary");
            _btnBindSecondary = _rootContainer.Q<VisualElement>("btn-bind-secondary");
            _btnBindSlot1     = _rootContainer.Q<VisualElement>("btn-bind-slot1");
            _btnBindSlot2     = _rootContainer.Q<VisualElement>("btn-bind-slot2");
            _btnBindSlot3     = _rootContainer.Q<VisualElement>("btn-bind-slot3");
            _btnBindSlot4     = _rootContainer.Q<VisualElement>("btn-bind-slot4");
            _searchField = _rootContainer.Q<TextField>("skill-search");
            // T-INP-10: slot overview container
            _slotOverviewContainer = _rootContainer.Q<VisualElement>("slot-overview-container");

            InitFilterChips();
            InitSearchField();
            InitActionButtons();
            BindStaticLabels();

            // SetOpen может вызвать EnsureBuilt (по guard) → рекурсия. Ставим _built ДО.
            _built = true;
            SetOpen(false);
            Debug.Log($"[SkillTreeWindow] Built. uxml={uxml.name} uss={(uss != null ? uss.name : "<none>")}");
        }

        public void Toggle() { if (IsOpen()) SetOpen(false); else SetOpen(true); }
        public void Show() => SetOpen(true);
        public void Hide() => SetOpen(false);

        // T-UI22 S3: появление дерева — fade .18с (reduced — мгновенно).
        private void PlayTreeIn()
        {
            if (_rootInner == null) return;
            if (ProjectC.UI.UiMotion.Reduced || _rootInner.panel == null)
            {
                _rootInner.style.opacity = 1f;
                return;
            }
            _rootInner.style.opacity = 0f;
            float t = 0f;
            const float duration = 0.18f;
            IVisualElementScheduledItem item = null;
            item = _rootInner.schedule.Execute(() =>
            {
                t += 0.016f;
                float k = Mathf.Clamp01(t / duration);
                float e = 1f - (1f - k) * (1f - k) * (1f - k);
                _rootInner.style.opacity = e;
                if (k >= 1f)
                {
                    item?.Pause();
                    _rootInner.style.opacity = 1f;
                }
            }).Every(16);
        }

        private void SetOpen(bool open)
        {
            if (!_built) EnsureBuilt();
            if (_rootContainer == null) return;
            if (open)
            {
                _rootContainer.style.display = DisplayStyle.Flex;
                _rootContainer.pickingMode = PickingMode.Position;
                UnityEngine.Cursor.lockState = CursorLockMode.None;
                UnityEngine.Cursor.visible = true;
                _rootContainer.MarkDirtyRepaint();
                _rootContainer.schedule.Execute(() => _rootContainer.MarkDirtyRepaint()).StartingIn(50);
                PlayTreeIn(); // T-UI22 S3: fade появления (раньше мгновенный display-тоггл)
                // T-CB20/UX-13: стек UIManager — курсор/Esc владеет только стек (раньше лочили
                // курсор при закрытии поверх открытого CharacterWindow).
                if (ProjectC.UI.UIManager.Instance != null)
                    ProjectC.UI.UIManager.Instance.OpenPanel("SkillTreeWindow", 300, () => SetOpen(false), gameObject);
                LoadAllSkills();
                ApplyFilterAndSearch();
                RebuildSlotOverview();  // T-INP-10
                _searchField?.Focus(); // T-UI22 S3: клавиатура сразу в поиске
            }
            else
            {
                _rootContainer.style.display = DisplayStyle.None;
                _rootContainer.pickingMode = PickingMode.Ignore;
                // Курсором владеет стек (ClosePanel сам лочит, только если никого не осталось).
                if (ProjectC.UI.UIManager.Instance != null && ProjectC.UI.UIManager.Instance.IsPanelOpen("SkillTreeWindow"))
                    ProjectC.UI.UIManager.Instance.ClosePanel("SkillTreeWindow");
            }
        }

        public bool IsOpen() => _rootContainer != null && _rootContainer.style.display.value == DisplayStyle.Flex;

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame && IsOpen()) { SetOpen(false); return; }
            if (!_isSkillsSubscribed) TrySubscribeSkills();
        }

        private void TrySubscribeSkills()
        {
            if (_isSkillsSubscribed) return;
            var s = SkillsClientState.Instance;
            if (s == null) return;
            s.OnSkillsUpdated += HandleSkillsUpdated;
            s.OnSkillResult += HandleSkillResult; // T-CB20/UX-07
            _isSkillsSubscribed = true;
        }

        private void UnsubscribeSkills()
        {
            if (!_isSkillsSubscribed) return;
            var s = SkillsClientState.Instance;
            if (s != null) { s.OnSkillsUpdated -= HandleSkillsUpdated; s.OnSkillResult -= HandleSkillResult; }
            _isSkillsSubscribed = false;
        }

        // T-CB20/UX-07 (P0): результат Learn/Forget виден игроку. Раньше Denied от сервера
        // уходил только в Debug.Log, кнопка «Изучить» выглядела мёртвой; успеха тоже не было видно.
        private void HandleSkillResult(SkillResultDto result)
        {
            var toast = ProjectC.Knowledge.KnowledgeToast.Instance;
            if (toast == null) return;
            string skillName = GetDisplayNameForSkillId(result.skillId);
            switch (result.code)
            {
                case SkillResultCode.Learned:
                    toast.ShowSystemToast(Loc.Get("ui.skill.toast_learned", "Изучено: {0}").Replace("{0}", skillName));
                    break;
                case SkillResultCode.Forgotten:
                    toast.ShowSystemToast(Loc.Get("ui.skill.toast_forgotten", "Забыто: {0}").Replace("{0}", skillName));
                    break;
                case SkillResultCode.Denied:
                    toast.ShowSystemToast(!string.IsNullOrEmpty(result.reason)
                        ? result.reason
                        : Loc.Get("ui.skill.toast_denied", "Не удалось изменить навык"));
                    break;
            }
        }

        private void HandleSkillsUpdated(HashSet<string> learned)
        {
            if (IsOpen()) ApplyFilterAndSearch();
            if (IsOpen()) RebuildSlotOverview();  // T-INP-10: новый изученный скилл — обновить ячейки
            if (!string.IsNullOrEmpty(_selectedSkillId))
            {
                var cfg = _allSkillConfigs.Find(s => s != null && s.skillId == _selectedSkillId);
                if (cfg != null) UpdateDetailPanel(cfg);
            }
        }

        private void LoadAllSkills()
        {
            _allSkillConfigs.Clear();
            var all = Resources.LoadAll<SkillNodeConfig>("Skills");
            foreach (var s in all)
                if (s != null && !string.IsNullOrEmpty(s.skillId) &&
                    s.category == SkillCategory.Combat && !s.skillId.StartsWith("social_"))
                    _allSkillConfigs.Add(s);
            _allSkillConfigs.Sort((a, b) =>
            {
                int yA = (a.treeY == 0 && a.treeX == 0) ? int.MaxValue : a.treeY;
                int yB = (b.treeY == 0 && b.treeX == 0) ? int.MaxValue : b.treeY;
                if (yA != yB) return yA.CompareTo(yB);
                return a.treeX.CompareTo(b.treeX);
            });
        }

        private void ApplyFilterAndSearch()
        {
            _filteredSkills.Clear();
            var learned = SkillsClientState.Instance?.CurrentSkills ?? new HashSet<string>();
            var knownIds = SkillsClientState.Instance?.KnownSkillIds ?? new HashSet<string>();
            foreach (var s in _allSkillConfigs)
            {
                if (s == null) continue;
                if (!MatchesDiscipline(s)) continue;
                if (!MatchesSearch(s)) continue;
                // V3: knowledge gate
                if (!IsSkillVisible(s, learned, knownIds)) continue;
                _filteredSkills.Add(s);
            }
            RebuildSkillList();
        }

        private bool IsSkillVisible(SkillNodeConfig s, HashSet<string> learned, HashSet<string> knownIds)
        {
            // T-CB20/K04: единый предикат с серверным гейтом TryLearnSkill.
            // Корень без источника знания видим всегда (платный — через XP/тиры на сервере).
            // T-CB20/K16: F12 «все знания» — только клиентская видимость для тестирования
            // (серверный learn-гейт знанием не обходится).
            if (ProjectC.Admin.AdminRuntimeWindow.ShowAllKnowledge) return true;
            return SkillVisibility.IsVisible(s, learned, knownIds);
        }

        private bool MatchesDiscipline(SkillNodeConfig s)
        {
            if (_activeFilter == SkillDisciplineFilter.All) return true;
            if (s == null) return false;
            return _activeFilter switch
            {
                SkillDisciplineFilter.Melee   => s.discipline == CombatDiscipline.Melee,
                SkillDisciplineFilter.Ranged  => s.discipline == CombatDiscipline.Ranged,
                SkillDisciplineFilter.Defense => s.discipline == CombatDiscipline.Defense,
                SkillDisciplineFilter.Placed  => s.discipline == CombatDiscipline.Placed,
                _ => true
            };
        }

        private bool MatchesSearch(SkillNodeConfig s)
        {
            if (string.IsNullOrEmpty(_searchQuery)) return true;
            var q = _searchQuery.ToLower();
            if (s.skillId?.ToLower().Contains(q) == true) return true;
            if (s.displayName?.ToLower().Contains(q) == true) return true;
            if (s.effects != null)
            {
                foreach (var e in s.effects)
                {
                    if (e.statType.ToString().ToLower().Contains(q)) return true;
                    if (e.floatValue > 0 && e.floatValue.ToString("F0").Contains(q)) return true;
                    if (e.multiplier > 0 && e.multiplier.ToString("F2").Contains(q)) return true;
                }
            }
            return false;
        }

        private void InitFilterChips()
        {
            BindChip("chip-all", SkillDisciplineFilter.All);
            BindChip("chip-melee", SkillDisciplineFilter.Melee);
            BindChip("chip-ranged", SkillDisciplineFilter.Ranged);
            BindChip("chip-defense", SkillDisciplineFilter.Defense);
            BindChip("chip-placed", SkillDisciplineFilter.Placed);
        }

        private void BindChip(string chipName, SkillDisciplineFilter filter)
        {
            var chip = _rootContainer.Q<VisualElement>(chipName);
            if (chip == null) return;
            _chipRefs[filter] = chip;
            chip.RegisterCallback<ClickEvent>(_ => SetActiveFilter(filter));
        }

        private void SetActiveFilter(SkillDisciplineFilter filter)
        {
            if (_activeFilter == filter) return;
            _activeFilter = filter;
            foreach (var kv in _chipRefs) kv.Value.RemoveFromClassList("stw-chip-active");
            if (_chipRefs.TryGetValue(filter, out var c)) c.AddToClassList("stw-chip-active");
            ApplyFilterAndSearch();
        }

        private void InitSearchField()
        {
            if (_searchField == null) return;
            _searchField.RegisterValueChangedCallback(evt => { _searchQuery = evt.newValue ?? ""; ApplyFilterAndSearch(); });
        }

        private void InitActionButtons()
        {
            var btnClose = _rootContainer.Q<VisualElement>("btn-close");
            if (btnClose != null) btnClose.RegisterCallback<ClickEvent>(_ => SetOpen(false));
            if (_btnLearn != null) _btnLearn.RegisterCallback<ClickEvent>(_ => OnLearnClicked());
            if (_btnForget != null) _btnForget.RegisterCallback<ClickEvent>(_ => OnForgetClicked());
            if (_btnBindPrimary   != null) _btnBindPrimary  .RegisterCallback<ClickEvent>(_ => OnBindSlotClicked(Skills.SkillInputSlot.Primary));
            if (_btnBindSecondary != null) _btnBindSecondary.RegisterCallback<ClickEvent>(_ => OnBindSlotClicked(Skills.SkillInputSlot.Secondary));
            if (_btnBindSlot1     != null) _btnBindSlot1    .RegisterCallback<ClickEvent>(_ => OnBindSlotClicked(Skills.SkillInputSlot.Slot1));
            if (_btnBindSlot2     != null) _btnBindSlot2    .RegisterCallback<ClickEvent>(_ => OnBindSlotClicked(Skills.SkillInputSlot.Slot2));
            if (_btnBindSlot3     != null) _btnBindSlot3    .RegisterCallback<ClickEvent>(_ => OnBindSlotClicked(Skills.SkillInputSlot.Slot3));
            if (_btnBindSlot4     != null) _btnBindSlot4    .RegisterCallback<ClickEvent>(_ => OnBindSlotClicked(Skills.SkillInputSlot.Slot4));
            
        }

        // LOC-13: привязка статических UXML-лейблов к ключам локализации.
        private void BindStaticLabels()
        {
            if (_rootContainer == null) return;
            Loc.Bind(_rootContainer.Q<Label>(className: "stw-title"), "ui.skill.tree_title");
            Loc.Bind(_rootContainer.Q<Label>("chip-all"), "ui.character.filter.all");
            Loc.Bind(_rootContainer.Q<Label>("chip-melee"), "ui.skill.filter.melee");
            Loc.Bind(_rootContainer.Q<Label>("chip-ranged"), "ui.skill.filter.ranged");
            Loc.Bind(_rootContainer.Q<Label>("chip-defense"), "ui.skill.filter.defense");
            Loc.Bind(_rootContainer.Q<Label>("chip-placed"), "ui.skill.filter.placed");
            Loc.Bind(_rootContainer.Q<Label>("stw-section-slots"), "ui.skill.slots");
            Loc.Bind(_rootContainer.Q<Label>("stw-section-skills"), "ui.skill.list");
            Loc.Bind(_rootContainer.Q<Label>("stw-detail-prereq-title"), "ui.skill.required");
            Loc.Bind(_rootContainer.Q<Label>("stw-detail-deps-title"), "ui.skill.unlocks");
            Loc.Bind(_rootContainer.Q<Label>("btn-learn"), "ui.skill.learn");
            Loc.Bind(_rootContainer.Q<Label>("btn-forget"), "ui.skill.forget");
            Loc.Bind(_rootContainer.Q<Label>("btn-close"), "ui.skill.close");
            // Placeholder text is set in UXML via placeholder-text attribute
        }

        // LOC-13: смена языка — перерендер дерева и детальной панели.
        private void HandleLocaleChanged()
        {
            if (!IsOpen()) return;
            ApplyFilterAndSearch();
            RebuildSlotOverview();
            // Placeholder text is set in UXML
            if (_detailName != null)
            {
                if (!string.IsNullOrEmpty(_selectedSkillId))
                {
                    var cfg = _allSkillConfigs.Find(s => s != null && s.skillId == _selectedSkillId);
                    if (cfg != null) UpdateDetailPanel(cfg);
                }
                else
                {
                    _detailName.Q<Label>()!.text = Loc.Get("ui.skill.select_hint");
                }
            }
        }

        private void RebuildSkillList() => RebuildSkillTree();

        private void RebuildSkillTree()
        {
            if (_treeContent == null) return;
            _treeContent.Clear();
            _treeNodeRefs.Clear();

            var learned = SkillsClientState.Instance?.CurrentSkills ?? new HashSet<string>();

            // Position scale: treeX*2.5 + offset for 140x28 node center
            const float SCALE = 2.5f;
            const float PAD_X = 10f;
            const float PAD_Y = 10f;
            const float NODE_W = 140f;
            const float NODE_H = 28f;

            float maxX = 1000f, maxY = 1000f;
            foreach (var s in _filteredSkills)
            {
                var node = MakeTreeNode(s, learned);
                node.style.left = s.treeX * SCALE + PAD_X;
                node.style.top = s.treeY * SCALE + PAD_Y;
                if (node.style.left.value.value + NODE_W > maxX) maxX = node.style.left.value.value + NODE_W + 100f;
                if (node.style.top.value.value + NODE_H > maxY) maxY = node.style.top.value.value + NODE_H + 100f;
                _treeContent.Add(node);
                _treeNodeRefs[s.skillId] = node;
            }

            // T-CB20/UX-04: empty-state вместо пустого канваса (скрытые скиллы просто отсутствуют).
            if (_filteredSkills.Count == 0)
            {
                var emptyLabel = new Label(Loc.Get("ui.skill.empty_list", "Нет известных навыков в этой категории"));
                emptyLabel.AddToClassList("tree-empty-label");
                emptyLabel.style.position = Position.Absolute;
                emptyLabel.style.left = PAD_X;
                emptyLabel.style.top = PAD_Y;
                _treeContent.Add(emptyLabel);
            }

            // Resize content to fit
            _treeContent.style.width = maxX;
            _treeContent.style.height = maxY;

            // Trigger edge repaint
            _treeContent.MarkDirtyRepaint();
        }

        private VisualElement MakeTreeNode(SkillNodeConfig s, HashSet<string> learned)
        {
            var node = new VisualElement();
            node.AddToClassList("tree-node");
            bool isLearned = learned.Contains(s.skillId);
            bool isAvailable = !isLearned && CanLearn(s, learned);
            node.AddToClassList(isLearned ? "tree-node-learned" : (isAvailable ? "tree-node-available" : "tree-node-locked"));

            // T-INP-05: Active vs Passive accent на весь узел
            node.AddToClassList(s.isActive ? "tree-node-active" : "tree-node-passive");

            node.name = "tree-node-" + s.skillId;

            var badge = new Label { text = isLearned ? "✓" : (isAvailable ? "○" : "✕") };
            badge.AddToClassList("tree-node-badge");
            node.Add(badge);

            var title = new Label { text = Loc.Get($"static.skill.{s.skillId}.displayName", s.displayName ?? s.skillId) };
            title.AddToClassList("tree-node-title");
            node.Add(title);

            // T-INP-05: badge [A]/[P] справа — показывает тип навыка
            var typeBadge = new Label { text = s.isActive ? "A" : "P" };
            typeBadge.AddToClassList("tree-node-type-badge");
            typeBadge.AddToClassList(s.isActive ? "tree-node-type-active" : "tree-node-type-passive");
            typeBadge.tooltip = s.isActive ? Loc.Get("ui.skill.type_active") : Loc.Get("ui.skill.type_passive");
            node.Add(typeBadge);

            var capturedId = s.skillId;
            node.RegisterCallback<ClickEvent>(_ => SelectSkill(capturedId));
            return node;
        }

        // Paint edges (prereq -> skill) as straight lines.
        // Called by UI Toolkit when _treeContent needs repaint (e.g. MarkDirtyRepaint).
        private void OnTreePaintEdges(MeshGenerationContext ctx)
        {
            if (_treeContent == null || _treeNodeRefs.Count == 0) return;
            var learned = SkillsClientState.Instance?.CurrentSkills ?? new HashSet<string>();
            var painter = ctx.painter2D;
            if (painter == null) return;
            painter.lineWidth = 2f;

            foreach (var s in _filteredSkills)
            {
                if (s.prerequisites == null) continue;
                foreach (var prereq in s.prerequisites)
                {
                    if (prereq == null) continue;
                    if (!_treeNodeRefs.TryGetValue(prereq.skillId, out var fromNode)) continue;
                    if (!_treeNodeRefs.TryGetValue(s.skillId, out var toNode)) continue;
                    // Edge from bottom-center of prereq to top-center of dependent
                    var fromLayout = fromNode.layout;
                    var toLayout = toNode.layout;
                    float x1 = fromLayout.x + fromLayout.width * 0.5f;
                    float y1 = fromLayout.y + fromLayout.height;
                    float x2 = toLayout.x + toLayout.width * 0.5f;
                    float y2 = toLayout.y;

                    // Color: green if prereq learned, gray if not (dim the connection)
                    bool fromLearned = learned.Contains(prereq.skillId);
                    painter.strokeColor = fromLearned
                        ? new Color(0.4f, 0.85f, 0.5f, 0.9f)
                        : new Color(0.4f, 0.4f, 0.45f, 0.5f);
                    painter.BeginPath();
                    painter.MoveTo(new Vector2(x1, y1));
                    painter.LineTo(new Vector2(x2, y2));
                    painter.Stroke();
                }
            }
        }

        private void SelectSkill(string skillId)
        {
            // T-CB20/UX-05,UX-10: без guard — повторный клик перерисовывает деталь (после бинда/отвязки),
            // класс .tree-node-selected реально выставляется (был в USS, но никем не ставился).
            _selectedSkillId = skillId;
            foreach (var kvp in _treeNodeRefs)
                kvp.Value.EnableInClassList("tree-node-selected", kvp.Key == skillId);
            var cfg = _allSkillConfigs.Find(s => s != null && s.skillId == skillId);
            if (cfg != null) UpdateDetailPanel(cfg);
        }

        private void UpdateDetailPanel(SkillNodeConfig s)
        {
            if (s == null) return;
            var learned = SkillsClientState.Instance?.CurrentSkills ?? new HashSet<string>();
            bool isLearned = learned.Contains(s.skillId);
            bool canLearn = CanLearn(s, learned);
            if (_detailName != null) _detailName.Q<Label>()!.text = Loc.Get($"static.skill.{s.skillId}.displayName", s.displayName ?? s.skillId);
            if (_detailDesc != null) _detailDesc.text = Loc.Get($"static.skill.{s.skillId}.description", s.description ?? Loc.Get("ui.skill.no_description"));

            // T-INP-05: тип навыка (A/P) — первая строка в stats
            // + AOE зона (если есть)
            string typeStr = s.isActive ? Loc.Get("ui.skill.type_active") : Loc.Get("ui.skill.type_passive");
            string typeLine = Loc.Format("ui.skill.type_line", typeStr);

            string aoeStr = FormatAoeText(s);
            string effectsLine = Loc.Format("ui.skill.effects_line", FormatEffectsText(s));

            // T-CB20/UX-06,K05: честные строки детали — кулдаун, требуемое оружие, подсказка знания.
            var extraLines = new List<string>();
            if (s.isActive)
                extraLines.Add($"Кулдаун: {s.cooldownSeconds:F1} с");
            if (s.requiredWeaponMask != ProjectC.Equipment.WeaponClassMask.None)
                extraLines.Add($"Оружие: {DescribeMaskShort(s.requiredWeaponMask)}");
            var knownNow = SkillsClientState.Instance?.KnownSkillIds;
            if (!isLearned && (knownNow == null || !knownNow.Contains(s.skillId)) &&
                !string.IsNullOrEmpty(s.knowledgeUnlockDescription))
                extraLines.Add(s.knowledgeUnlockDescription);
            if (!s.isActive && isLearned)
                extraLines.Add("Применяется автоматически (без привязки к слоту)");

            string typeAndAoe = aoeStr.Length > 0
                ? $"{typeLine}\n{aoeStr}\n{effectsLine}"
                : $"{typeLine}\n{effectsLine}";
            if (extraLines.Count > 0) typeAndAoe += "\n" + string.Join("\n", extraLines);
            if (_detailEffects != null) _detailEffects.text = typeAndAoe;

            if (_detailCost != null) _detailCost.text = Loc.Format("ui.skill.cost",
                s.LearnXpCost > 0 ? $"{s.LearnXpCost:F0} XP" : Loc.Get("ui.skill.free"));
            if (_detailTier != null)
            {
                var parts = new System.Collections.Generic.List<string>();
                if (s.RequiredStrengthTier > 0) parts.Add($"STR {s.RequiredStrengthTier}+");
                if (s.RequiredDexterityTier > 0) parts.Add($"DEX {s.RequiredDexterityTier}+");
                if (s.RequiredIntelligenceTier > 0) parts.Add($"INT {s.RequiredIntelligenceTier}+");
                _detailTier.text = parts.Count > 0
                    ? Loc.Format("ui.skill.requirements", string.Join(", ", parts))
                    : Loc.Get("ui.skill.requirements_none");
            }
            if (_detailPrereqContainer != null) RebuildPrereqList(s, learned);
            if (_detailDepsContainer != null) RebuildDependentsList(s);
            if (_btnLearn != null) _btnLearn.style.display = (canLearn && !isLearned) ? DisplayStyle.Flex : DisplayStyle.None;
            if (_btnForget != null) _btnForget.style.display = isLearned ? DisplayStyle.Flex : DisplayStyle.None;
            // Phase 3: bind buttons — только изученные АКТИВНЫЕ (T-CB20/UX-09: пассивку привязать нельзя,
            // активация молча умирала). Подписи — реальные комбинации (UX-08: «→ 1..4» врали, цифровых клавиш нет).
            var showBinds = isLearned && s.isActive;
            if (_btnBindPrimary   != null) _btnBindPrimary  .style.display = showBinds ? DisplayStyle.Flex : DisplayStyle.None;
            if (_btnBindSecondary != null) _btnBindSecondary.style.display = showBinds ? DisplayStyle.Flex : DisplayStyle.None;
            if (_btnBindSlot1     != null) _btnBindSlot1    .style.display = showBinds ? DisplayStyle.Flex : DisplayStyle.None;
            if (_btnBindSlot2     != null) _btnBindSlot2    .style.display = showBinds ? DisplayStyle.Flex : DisplayStyle.None;
            if (_btnBindSlot3     != null) _btnBindSlot3    .style.display = showBinds ? DisplayStyle.Flex : DisplayStyle.None;
            if (_btnBindSlot4     != null) _btnBindSlot4    .style.display = showBinds ? DisplayStyle.Flex : DisplayStyle.None;
            if (showBinds) RefreshBindButtonLabels(s);
        }

        // T-CB20/UX-08,UX-10: подпись кнопки слота = реальная комбинация клавиш; ✓ — слот уже привязан к этому скиллу.
        private void RefreshBindButtonLabels(SkillNodeConfig s)
        {
            var sis = Skills.SkillInputService.Instance;
            var bindings = sis != null ? sis.GetAllBindings() : null;
            var runtime = ProjectC.Input.InputBindingsRuntime.Instance;
            SetBindButtonText(_btnBindPrimary,   Skills.SkillInputSlot.Primary,   s, bindings, runtime);
            SetBindButtonText(_btnBindSecondary, Skills.SkillInputSlot.Secondary, s, bindings, runtime);
            SetBindButtonText(_btnBindSlot1,     Skills.SkillInputSlot.Slot1,     s, bindings, runtime);
            SetBindButtonText(_btnBindSlot2,     Skills.SkillInputSlot.Slot2,     s, bindings, runtime);
            SetBindButtonText(_btnBindSlot3,     Skills.SkillInputSlot.Slot3,     s, bindings, runtime);
            SetBindButtonText(_btnBindSlot4,     Skills.SkillInputSlot.Slot4,     s, bindings, runtime);
        }

        private static void SetBindButtonText(VisualElement el, Skills.SkillInputSlot slot, SkillNodeConfig s,
            IReadOnlyDictionary<Skills.SkillInputSlot, string> bindings, ProjectC.Input.InputBindingsRuntime runtime)
        {
            if (el == null) return;
            string keyName = runtime != null ? runtime.GetSkillDisplayName(slot) : slot.ToString();
            bool boundHere = bindings != null && bindings.TryGetValue(slot, out var boundId) && boundId == s.skillId;
            string text = (boundHere ? "✓ " : "→ ") + keyName;
            if (el is Button btn) btn.text = text;
            else { var lbl = el.Q<Label>(); if (lbl != null) lbl.text = text; }
        }

        // Короткое описание маски оружия для детали скилла (UX-06). Алиасы проверяем до отдельных битов.
        private static string DescribeMaskShort(ProjectC.Equipment.WeaponClassMask mask)
        {
            if (mask == ProjectC.Equipment.WeaponClassMask.AnyWeapon) return "любое оружие";
            if (mask == ProjectC.Equipment.WeaponClassMask.AnyMelee) return "ближнее оружие";
            if (mask == ProjectC.Equipment.WeaponClassMask.AnyRanged) return "дальнобойное оружие";
            var parts = new List<string>();
            if ((mask & ProjectC.Equipment.WeaponClassMask.Sword) != 0) parts.Add("меч");
            if ((mask & ProjectC.Equipment.WeaponClassMask.Dagger) != 0) parts.Add("кинжал");
            if ((mask & ProjectC.Equipment.WeaponClassMask.Spear) != 0) parts.Add("копьё");
            if ((mask & ProjectC.Equipment.WeaponClassMask.Mace) != 0) parts.Add("булава");
            if ((mask & ProjectC.Equipment.WeaponClassMask.Crossbow) != 0) parts.Add("арбалет");
            if ((mask & ProjectC.Equipment.WeaponClassMask.Pneumatic) != 0) parts.Add("пневматика");
            if ((mask & ProjectC.Equipment.WeaponClassMask.AntigravBlade) != 0) parts.Add("антиграв клинок");
            if ((mask & ProjectC.Equipment.WeaponClassMask.MesiumRifle) != 0) parts.Add("мезиевая винтовка");
            if ((mask & ProjectC.Equipment.WeaponClassMask.Throwable) != 0) parts.Add("метательное");
            return parts.Count == 0 ? mask.ToString() : string.Join(" или ", parts);
        }

        private void OnBindSlotClicked(Skills.SkillInputSlot slot)
        {
            var skillId = _selectedSkillId;
            if (string.IsNullOrEmpty(skillId)) return;
            var sis = Skills.SkillInputService.Instance;
            if (sis == null) return;
            // T-CB20/UX-10: повторный клик по привязанному слоту — отвязка (раньше только перепривязка туда же).
            if (sis.GetAllBindings().TryGetValue(slot, out var currentBound) && currentBound == skillId)
            {
                sis.BindSlot(slot, "");
                Debug.Log($"[SkillTreeWindow] Unbound {skillId} ← {slot}");
                SelectSkill(skillId);
                RebuildSlotOverview();
                return;
            }
            // Если этот навык уже привязан к другому слоту — отвязываем оттуда
            Skills.SkillInputSlot? oldSlot = null;
            foreach (var kvp in sis.GetAllBindings())
                if (kvp.Value == skillId) { oldSlot = kvp.Key; break; }
            if (oldSlot.HasValue && oldSlot.Value != slot) sis.BindSlot(oldSlot.Value, "");
            sis.BindSlot(slot, skillId);
            Debug.Log($"[SkillTreeWindow] Bound {skillId} → {slot}");
            // Re-render to update button text
            var learned = SkillsClientState.Instance?.CurrentSkills ?? new HashSet<string>();
            foreach (var sk in _filteredSkills)
            {
                if (sk.skillId == skillId)
                {
                    SelectSkill(skillId);
                    break;
                }
            }
            RebuildSlotOverview();  // T-INP-10: обновить ячейку бинда слева
        }

        private bool CanLearn(SkillNodeConfig s, HashSet<string> learned)
        {
            if (learned.Contains(s.skillId)) return false;
            if (s.prerequisites != null)
                foreach (var p in s.prerequisites)
                    if (p != null && !learned.Contains(p.skillId)) return false;
            return true;
        }

        /// <summary>
        /// T-INP-05: Форматирует AOE-параметры навыка в человекочитаемую строку.
        /// Cone → "Конус 60°×2.5м". Sphere → "Сфера 8м радиус". Line → "Линия 3.5м×0.4м". Box → "Бокс...".
        /// SingleTarget → "" (не показываем секцию).
        /// </summary>
        private string FormatAoeText(SkillNodeConfig s)
        {
            if (!s.isActive) return "";  // пассивные не имеют AOE
            switch (s.aoeFormula)
            {
                case AoeFormula.SingleTarget:
                    return "";
                case AoeFormula.Cone:
                    return Loc.Format("ui.skill.aoe_cone", s.aoeConeAngleDeg, s.aoeSize);
                case AoeFormula.Sphere:
                    return Loc.Format("ui.skill.aoe_sphere", s.aoeSize);
                case AoeFormula.Line:
                    return Loc.Format("ui.skill.aoe_line", s.aoeSize, s.aoeWidth);
                case AoeFormula.Box:
                    return Loc.Format("ui.skill.aoe_box", s.aoeSize, s.aoeWidth);
                default:
                    return "";
            }
        }

        private string FormatEffectsText(SkillNodeConfig s)
        {
            if (s.effects == null || s.effects.Length == 0) return Loc.Get("ui.skill.none");
            var parts = new List<string>();
            foreach (var e in s.effects)
            {
                if (e.type == SkillEffect.Type.StatMod)
                {
                    if (Mathf.Abs(e.floatValue) > 0.001f)
                        parts.Add($"{e.statType}{(e.floatValue > 0f ? "+" : "")}{e.floatValue:F0}");
                    if (e.multiplier > 0f) parts.Add($"x{1f + e.multiplier:F2}");
                    else if (e.multiplier < 0f) parts.Add($"Цены {e.multiplier * 100f:F0}%");
                }
                else if (!string.IsNullOrEmpty(e.stringParam))
                    parts.Add($"[{e.stringParam}]");
            }
            return parts.Count > 0 ? string.Join(" ", parts) : Loc.Get("ui.skill.none");
        }

        // =================== T-INP-10: Slot Overview (read-only слева) ===================
        // 6 ячеек по числу SkillInputSlot (Primary/Secondary/Slot1-4).
        // Каждая: 2 строки — название бинда (из InputBindingsConfig.displayName) + имя привязанного скилла.
        // Пустой слот = "(пусто)" italic gray. Назначение — через существующие bind-кнопки справа.

        private void RebuildSlotOverview()
        {
            if (_slotOverviewContainer == null) return;
            _slotOverviewContainer.Clear();

            var sis = Skills.SkillInputService.Instance;
            var bindings = sis != null ? sis.GetAllBindings() : new Dictionary<Skills.SkillInputSlot, string>();
            var inputRuntime = ProjectC.Input.InputBindingsRuntime.Instance;

            foreach (var slot in _overviewSlotsOrdered)
            {
                var cell = new VisualElement();
                cell.AddToClassList("stw-slot-cell");

                var keyLabel = new Label();
                keyLabel.AddToClassList("stw-slot-cell-key");
                // Берём displayName из InputBindingsConfig (тот же источник, что и при rebind).
                // Fallback на enum.ToString() если config ещё не загрузился.
                keyLabel.text = inputRuntime != null
                    ? inputRuntime.GetSkillDisplayName(slot)
                    : slot.ToString();
                cell.Add(keyLabel);

                var skillLabel = new Label();
                skillLabel.AddToClassList("stw-slot-cell-skill");
                if (bindings.TryGetValue(slot, out var skillId) && !string.IsNullOrEmpty(skillId))
                {
                    skillLabel.text = GetDisplayNameForSkillId(skillId);
                }
                else
                {
                    skillLabel.text = Loc.Get("ui.skill.empty");
                    skillLabel.AddToClassList("stw-slot-cell-empty");
                }
                cell.Add(skillLabel);

                _slotOverviewContainer.Add(cell);
            }
        }

        private string GetDisplayNameForSkillId(string skillId)
        {
            if (string.IsNullOrEmpty(skillId)) return Loc.Get("ui.skill.empty");
            var cfg = _allSkillConfigs.Find(s => s != null && s.skillId == skillId);
            if (cfg != null && !string.IsNullOrEmpty(cfg.displayName)) return Loc.Get($"static.skill.{skillId}.displayName", cfg.displayName);
            return skillId;  // fallback на raw id
        }

        private void RebuildPrereqList(SkillNodeConfig s, HashSet<string> learned)
        {
            _detailPrereqContainer.Clear();
            if (s.prerequisites == null || s.prerequisites.Length == 0)
            {
                _detailPrereqContainer.Add(new Label { text = Loc.Get("ui.skill.none") });
                return;
            }
            foreach (var p in s.prerequisites)
            {
                if (p == null) continue;
                var l = new Label { text = $"{(learned.Contains(p.skillId) ? "✓" : "✕")} {Loc.Get($"static.skill.{p.skillId}.displayName", p.displayName ?? p.skillId)}" };
                l.AddToClassList(learned.Contains(p.skillId) ? "stw-prereq-have" : "stw-prereq-missing");
                _detailPrereqContainer.Add(l);
            }
        }

        private void RebuildDependentsList(SkillNodeConfig s)
        {
            _detailDepsContainer.Clear();
            var deps = new List<string>();
            foreach (var other in _allSkillConfigs)
            {
                if (other == null || other == s) continue;
                if (other.prerequisites != null)
                    foreach (var p in other.prerequisites)
                        if (p != null && p.skillId == s.skillId) { deps.Add(Loc.Get($"static.skill.{other.skillId}.displayName", other.displayName ?? other.skillId)); break; }
            }
            if (deps.Count == 0)
                _detailDepsContainer.Add(new Label { text = Loc.Get("ui.skill.nothing") });
            else
                foreach (var d in deps)
                    _detailDepsContainer.Add(new Label { text = "→ " + d });
        }

        private void OnLearnClicked()
        {
            if (string.IsNullOrEmpty(_selectedSkillId)) return;
            try
            {
                var t = Type.GetType("ProjectC.Skills.SkillsServer, Assembly-CSharp");
                if (t == null) { Debug.LogWarning("[SkillTreeWindow] SkillsServer type not found"); return; }
                var inst = t.GetProperty("Instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.GetValue(null);
                if (inst == null) { Debug.LogWarning("[SkillTreeWindow] SkillsServer.Instance is null"); return; }
                var mi = t.GetMethod("RequestLearnSkillRpc");
                if (mi == null) { Debug.LogWarning("[SkillTreeWindow] RequestLearnSkillRpc not found"); return; }
                var rpcParams = System.Activator.CreateInstance(typeof(Unity.Netcode.RpcParams));
                mi.Invoke(inst, new object[] { _selectedSkillId, rpcParams });
                Debug.Log($"[SkillTreeWindow] RequestLearnSkillRpc: skillId={_selectedSkillId}");
            }
            catch (Exception ex) { Debug.LogWarning($"[SkillTreeWindow] OnLearnClicked error: {ex.Message}"); }
        }

        private void OnForgetClicked()
        {
            if (string.IsNullOrEmpty(_selectedSkillId)) return;
            try
            {
                var t = Type.GetType("ProjectC.Skills.SkillsServer, Assembly-CSharp");
                if (t == null) { Debug.LogWarning("[SkillTreeWindow] SkillsServer type not found"); return; }
                var inst = t.GetProperty("Instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.GetValue(null);
                if (inst == null) { Debug.LogWarning("[SkillTreeWindow] SkillsServer.Instance is null"); return; }
                var mi = t.GetMethod("RequestForgetSkillRpc");
                if (mi == null) { Debug.LogWarning("[SkillTreeWindow] RequestForgetSkillRpc not found"); return; }
                var rpcParams = System.Activator.CreateInstance(typeof(Unity.Netcode.RpcParams));
                mi.Invoke(inst, new object[] { _selectedSkillId, rpcParams });
                Debug.Log($"[SkillTreeWindow] RequestForgetSkillRpc: skillId={_selectedSkillId}");
            }
            catch (Exception ex) { Debug.LogWarning($"[SkillTreeWindow] OnForgetClicked error: {ex.Message}"); }
        }

        // =================== Pan (T-INP-12) ===================
        // Minimal drag-to-pan: pointer down on _treeContent background → drag → updates scrollOffset.
        // No zoom, no fit, no CapturePointer. Works with native ScrollView.

        private void RegisterTreePan()
        {
            if (_treeContent == null || _treeScroll == null) return;
            _treeContent.RegisterCallback<PointerDownEvent>(OnCanvasPointerDown);
            _treeContent.RegisterCallback<PointerMoveEvent>(OnCanvasPointerMove);
            _treeContent.RegisterCallback<PointerUpEvent>(OnCanvasPointerUp);
            // Zoom: register on ScrollView so we can stopPropagation cleanly
            _treeScroll.RegisterCallback<WheelEvent>(OnCanvasWheel);
        }

        private void OnCanvasPointerDown(PointerDownEvent evt)
        {
            if (evt.button != 0) return;  // only LMB
            if (_treeScroll == null || _treeContent == null) return;
            _isPanning = true;
            _panStartMouse = evt.position;
            _panStartScroll = _treeScroll.scrollOffset;
            evt.StopPropagation();
        }

        private void OnCanvasPointerMove(PointerMoveEvent evt)
        {
            if (!_isPanning) return;
            if (_treeScroll == null) return;
            Vector2 delta = (Vector2)evt.position - _panStartMouse;
            _treeScroll.scrollOffset = _panStartScroll - delta;
            evt.StopPropagation();
        }

        private void OnCanvasPointerUp(PointerUpEvent evt)
        {
            if (!_isPanning) return;
            if (evt.button != 0 && evt.button != -1) return;
            _isPanning = false;
        }

        // =================== Zoom (T-INP-13) ===================
        // Ctrl+wheel only. Plain wheel = native scroll. transform.scale on _treeContent.

        private const float MIN_ZOOM = 0.5f;
        private const float MAX_ZOOM = 2.0f;
        private const float ZOOM_STEP = 0.1f;

        private void OnCanvasWheel(WheelEvent evt)
        {
            // Plain wheel = zoom (no Ctrl modifier)
            if (_treeContent == null) return;
            evt.StopPropagation();
            float delta = evt.delta.y > 0 ? -ZOOM_STEP : ZOOM_STEP;
            float newZoom = Mathf.Clamp(_zoom + delta, MIN_ZOOM, MAX_ZOOM);
            if (Mathf.Approximately(newZoom, _zoom)) return;
            _zoom = newZoom;
            _treeContent.style.scale = new UnityEngine.UIElements.Scale(new Vector3(_zoom, _zoom, 1f));
            _treeContent.MarkDirtyRepaint();
        }
    }
}
