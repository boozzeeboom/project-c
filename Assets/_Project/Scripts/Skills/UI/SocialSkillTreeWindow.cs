// Project C: Skills/Social — T-SOC-01
// SocialSkillTreeWindow: полноэкранный overlay для просмотра/изучения/забывания социальных навыков.
// РЕЮЗ ресурсов SkillTreeWindow (UXML+USS) — ТОЛЬКО скрываем ненужные элементы.
// Все социальные навыки пассивные → нет слотов, нет bind-кнопок, нет чипов дисциплин.

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

using ProjectC.Localization;
using ProjectC.Skills.Dto;
using UnityEngine.UIElements;

namespace ProjectC.Skills.UI
{
    [RequireComponent(typeof(UIDocument))]
    public class SocialSkillTreeWindow : MonoBehaviour
    {
        public static SocialSkillTreeWindow Instance { get; private set; }

        // T-SOC-01: реюз SkillTreeWindow ресурсов — та же вёрстка, те же стили.
        private const string UxmlPath = "UI/SkillTreeWindow";
        private const string UssPath  = "UI/SkillTreeWindow";

        private UIDocument _doc;
        private VisualElement _rootContainer;
        private bool _built;

        private readonly List<SkillNodeConfig> _allSkillConfigs = new List<SkillNodeConfig>();
        private readonly List<SkillNodeConfig> _filteredSkills = new List<SkillNodeConfig>();
        private string _selectedSkillId;
        private string _searchQuery = "";

        private VisualElement _treeContent;
        private readonly Dictionary<string, VisualElement> _treeNodeRefs = new Dictionary<string, VisualElement>();
        private ScrollView _treeScroll;
        private bool _isPanning;
        private Vector2 _panStartMouse;
        private Vector2 _panStartScroll;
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
        private TextField _searchField;
        
        private bool _isLocaleSubscribed;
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

private void OnEnable()
        {
            EnsureBuilt();
            TrySubscribeSkills();
            SubscribeLocale();
        }
private void OnDisable()
        {
            UnsubscribeSkills();
            UnsubscribeLocale();
        }
        private void OnDestroy() { if (Instance == this) Instance = null; }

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
            if (!_built || _rootContainer == null) return;
            LocalizeStaticTexts();
            if (IsOpen())
            {
                ApplyFilterAndSearch();
                if (!string.IsNullOrEmpty(_selectedSkillId))
                {
                    var cfg = _allSkillConfigs.Find(s => s != null && s.skillId == _selectedSkillId);
                    if (cfg != null) UpdateDetailPanel(cfg);
                }
            }
            _rootContainer.MarkDirtyRepaint();
        }

private void LocalizeStaticTexts()
        {
            if (_rootContainer == null) return;

            var titleLabel = _rootContainer.Q<Label>(className: "stw-title");
            if (titleLabel != null) titleLabel.text = Loc.Get("ui.skill.social_tree_title", "Социальные навыки");

            var slotsTitle = _rootContainer.Q<Label>("stw-section-slots");
            if (slotsTitle != null) slotsTitle.text = Loc.Get("ui.skill.slots", "Слоты");
            var skillsTitle = _rootContainer.Q<Label>("stw-section-skills");
            if (skillsTitle != null) skillsTitle.text = Loc.Get("ui.skill.list", "Навыки");
            var prereqTitle = _rootContainer.Q<Label>("stw-detail-prereq-title");
            if (prereqTitle != null) prereqTitle.text = Loc.Get("ui.skill.required", "Требуется:");
            var depsTitle = _rootContainer.Q<Label>("stw-detail-deps-title");
            if (depsTitle != null) depsTitle.text = Loc.Get("ui.skill.unlocks", "Откроет:");
            var learnButton = _rootContainer.Q<Label>("btn-learn");
            if (learnButton != null) learnButton.text = Loc.Get("ui.skill.learn", "Изучить");
            var forgetButton = _rootContainer.Q<Label>("btn-forget");
            if (forgetButton != null) forgetButton.text = Loc.Get("ui.skill.forget", "Забыть");
            var closeButton = _rootContainer.Q<Label>("btn-close");
            if (closeButton != null) closeButton.text = Loc.Get("ui.skill.close", "Закрыть");

            if (string.IsNullOrEmpty(_selectedSkillId) && _detailName != null)
            {
                var detailNameLabel = _detailName.Q<Label>();
                if (detailNameLabel != null) detailNameLabel.text = Loc.Get("ui.skill.select_hint", "Выберите навык слева");
            }
        }

        private void Start() { EnsureBuilt(); TrySubscribeSkills(); }

        private void EnsureBuilt()
        {
            if (_built) return;
            if (_doc == null) _doc = GetComponent<UIDocument>();
            if (_doc == null || _doc.rootVisualElement == null) return;

            var uxml = Resources.Load<VisualTreeAsset>(UxmlPath);
            var uss  = Resources.Load<StyleSheet>(UssPath);
            if (uxml == null) { Debug.LogError("[SocialSkillTreeWindow] SkillTreeWindow UXML not found"); return; }

            _doc.rootVisualElement.Clear();
            if (uss != null) _doc.rootVisualElement.styleSheets.Add(uss);

            _rootContainer = uxml.CloneTree();
            // T-SOC-01: реюз — у корня UXML имя "skill-tree-root", не меняем.
            if (uss != null && !_rootContainer.styleSheets.Contains(uss))
                _rootContainer.styleSheets.Add(uss);
            _doc.rootVisualElement.Add(_rootContainer);
            // T-UI22 S3: стеклянный объём окна (тот же .stw-root).
            ProjectC.UI.LiquidGlass.ApplyWindow(_rootContainer.Q<VisualElement>("skill-tree-root") ?? _rootContainer);

            _rootContainer.style.position = Position.Absolute;
            _rootContainer.style.left = 0;
            _rootContainer.style.top = 0;
            _rootContainer.style.right = 0;
            _rootContainer.style.bottom = 0;
            _rootContainer.pickingMode = PickingMode.Ignore;
            _rootContainer.style.display = DisplayStyle.None;

            // === T-SOC-01: скрываем ненужные элементы (реюз боевого UXML) ===
            // Slot overview column — не нужен (все социальные навыки пассивные)
            var slotCol = _rootContainer.Q<VisualElement>(className: "stw-slot-overview-col");
            if (slotCol != null) slotCol.style.display = DisplayStyle.None;

            // Filter chips row — не нужен (социальные навыки не имеют CombatDiscipline)
            var chipRow = _rootContainer.Q<VisualElement>(className: "stw-chip-row");
            if (chipRow != null) chipRow.style.display = DisplayStyle.None;

            // Bind buttons — не нужны
            var bindNames = new[] { "btn-bind-primary", "btn-bind-secondary", "btn-bind-slot1", "btn-bind-slot2", "btn-bind-slot3", "btn-bind-slot4" };
            foreach (var bn in bindNames)
            {
                var b = _rootContainer.Q<VisualElement>(bn);
                if (b != null) b.style.display = DisplayStyle.None;
            }

            // Заголовок: «Социальные навыки» вместо «Дерево навыков»
            var titleLabel = _rootContainer.Q<Label>(className: "stw-title");
            if (titleLabel != null) titleLabel.text = Loc.Get("ui.skill.social_tree_title", "Социальные навыки");

            // === Кешируем UI refs (те же имена что в SkillTreeWindow.uxml) ===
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
            _searchField = _rootContainer.Q<TextField>("skill-search");

            InitSearchField();
            InitActionButtons();

            _built = true;
            SetOpen(false);
            Debug.Log($"[SocialSkillTreeWindow] Built (reusing SkillTreeWindow UXML+USS). uxml={uxml.name} uss={(uss != null ? uss.name : "<none>")}");
        }

        public void Toggle() { if (IsOpen()) SetOpen(false); else SetOpen(true); }
        public void Show() => SetOpen(true);
        public void Hide() => SetOpen(false);

        // T-UI22 S3: появление дерева — fade .18с (reduced — мгновенно).
        private void PlayTreeIn()
        {
            var target = _rootContainer.Q<VisualElement>("skill-tree-root") ?? _rootContainer;
            if (target == null) return;
            if (ProjectC.UI.UiMotion.Reduced || target.panel == null)
            {
                target.style.opacity = 1f;
                return;
            }
            target.style.opacity = 0f;
            float t = 0f;
            const float duration = 0.18f;
            IVisualElementScheduledItem item = null;
            item = target.schedule.Execute(() =>
            {
                t += 0.016f;
                float k = Mathf.Clamp01(t / duration);
                float e = 1f - (1f - k) * (1f - k) * (1f - k);
                target.style.opacity = e;
                if (k >= 1f)
                {
                    item?.Pause();
                    target.style.opacity = 1f;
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
                PlayTreeIn(); // T-UI22 S3: fade появления
                // T-CB20/UX-13: стек UIManager владеет курсором/Esc (как боевое дерево).
                if (ProjectC.UI.UIManager.Instance != null)
                    ProjectC.UI.UIManager.Instance.OpenPanel("SocialSkillTreeWindow", 300, () => SetOpen(false), gameObject);
                LoadAllSkills();
                ApplyFilterAndSearch();
                _searchField?.Focus(); // T-UI22 S3: клавиатура сразу в поиске
            }
            else
            {
                _rootContainer.style.display = DisplayStyle.None;
                _rootContainer.pickingMode = PickingMode.Ignore;
                if (ProjectC.UI.UIManager.Instance != null && ProjectC.UI.UIManager.Instance.IsPanelOpen("SocialSkillTreeWindow"))
                    ProjectC.UI.UIManager.Instance.ClosePanel("SocialSkillTreeWindow");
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

        // T-CB20/UX-07: результат изучения виден игроку (раньше Denied — только Debug.Log).
        private void HandleSkillResult(SkillResultDto result)
        {
            var toast = ProjectC.Knowledge.KnowledgeToast.Instance;
            if (toast == null) return;
            var cfg = _allSkillConfigs.Find(x => x != null && x.skillId == result.skillId);
            string skillName = cfg != null
                ? Loc.Get($"static.skill.{result.skillId}.displayName", cfg.displayName ?? result.skillId)
                : result.skillId;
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
            {
                if (s != null && !string.IsNullOrEmpty(s.skillId) &&
                    (s.category == SkillCategory.Social || s.skillId.StartsWith("social_")))
                    _allSkillConfigs.Add(s);
            }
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
                if (!MatchesSearch(s)) continue;
                // V3: knowledge gate
                if (!IsSkillVisible(s, learned, knownIds)) continue;
                _filteredSkills.Add(s);
            }
            RebuildSkillTree();
        }

        private bool IsSkillVisible(SkillNodeConfig s, HashSet<string> learned, HashSet<string> knownIds)
        {
            // T-CB20/K04: единый предикат с серверным гейтом TryLearnSkill
            // (раньше здесь был any-prereq fallback — другой, чем в боевом дереве).
            // T-CB20/K16: F12 «все знания» — клиентская видимость для тестирования; learn по-прежнему серверный.
            if (ProjectC.Admin.AdminRuntimeWindow.ShowAllKnowledge) return true;
            return SkillVisibility.IsVisible(s, learned, knownIds);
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
        }

        private void RebuildSkillTree()
        {
            if (_treeContent == null) return;
            _treeContent.Clear();
            _treeNodeRefs.Clear();

            var learned = SkillsClientState.Instance?.CurrentSkills ?? new HashSet<string>();

            const float SCALE = 2.5f;
            const float PAD_X = 10f;
            const float PAD_Y = 34f;
            const float NODE_W = 140f;
            const float NODE_H = 28f;
            const float HEADER_TOP = 8f;

            // T-SOC-50: подписи 11 линий над колонками.
            string[] lineNames =
            {
                "Риторика", "Торговля", "Связи", "Учёность", "Картография", "Пилотаж",
                "Связь", "Крафт", "Добыча", "Спутники", "Выживание"
            };
            for (int c = 0; c < lineNames.Length; c++)
            {
                var header = new Label(lineNames[c]);
                header.style.position = Position.Absolute;
                header.style.left = c * SocialSkillCatalog.TreeColumnStep * SCALE + PAD_X;
                header.style.top = HEADER_TOP;
                header.style.fontSize = 12;
                header.style.unityFontStyleAndWeight = FontStyle.Bold;
                header.style.color = new Color(0.78f, 0.84f, 0.92f, 1f);
                _treeContent.Add(header);
            }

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

            _treeContent.style.width = maxX;
            _treeContent.style.height = maxY;
            _treeContent.MarkDirtyRepaint();
        }

        private VisualElement MakeTreeNode(SkillNodeConfig s, HashSet<string> learned)
        {
            var node = new VisualElement();
            node.AddToClassList("tree-node");
            bool isLearned = learned.Contains(s.skillId);
            bool isAvailable = !isLearned && CanLearn(s, learned);
            node.AddToClassList(isLearned ? "tree-node-learned" : (isAvailable ? "tree-node-available" : "tree-node-locked"));
            node.AddToClassList("tree-node-passive");

            node.name = "tree-node-" + s.skillId;

            var badge = new Label { text = isLearned ? "✓" : (isAvailable ? "○" : "✕") };
            badge.AddToClassList("tree-node-badge");
            node.Add(badge);

            var title = new Label { text = Loc.Get($"static.skill.{s.skillId}.displayName", s.displayName ?? s.skillId) };
            title.AddToClassList("tree-node-title");
            node.Add(title);

            var typeBadge = new Label { text = "P" };
            typeBadge.AddToClassList("tree-node-type-badge");
            typeBadge.AddToClassList("tree-node-type-passive");
            typeBadge.tooltip = Loc.Get("ui.skill.type_passive");
            node.Add(typeBadge);

            var capturedId = s.skillId;
            node.RegisterCallback<ClickEvent>(_ => SelectSkill(capturedId));
            return node;
        }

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
                    var fromLayout = fromNode.layout;
                    var toLayout = toNode.layout;
                    float x1 = fromLayout.x + fromLayout.width * 0.5f;
                    float y1 = fromLayout.y + fromLayout.height;
                    float x2 = toLayout.x + toLayout.width * 0.5f;
                    float y2 = toLayout.y;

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
            if (_selectedSkillId == skillId) return;
            _selectedSkillId = skillId;
            var cfg = _allSkillConfigs.Find(s => s != null && s.skillId == skillId);
            if (cfg != null) UpdateDetailPanel(cfg);
        }

private void UpdateDetailPanel(SkillNodeConfig s)
        {
            if (s == null) return;
            var learned = SkillsClientState.Instance?.CurrentSkills ?? new HashSet<string>();
            bool isLearned = learned.Contains(s.skillId);
            bool canLearn = CanLearn(s, learned);
            string displayName = Loc.Get($"static.skill.{s.skillId}.displayName", s.displayName ?? s.skillId);
            if (_detailName != null) _detailName.Q<Label>()!.text = displayName;
            if (_detailDesc != null) _detailDesc.text = Loc.Get($"static.skill.{s.skillId}.description", s.description ?? Loc.Get("ui.skill.no_description"));

            string typeStr = Loc.Get("ui.skill.type_passive", "Passive");
            string typeLine = Loc.Format("ui.skill.type_line", typeStr);
            string effectsLine = Loc.Format("ui.skill.effects_line", FormatEffectsText(s));
            // T-CB20/K05: подсказка «как открыть», если знание ещё не получено.
            string detailText = $"{typeLine}\n{effectsLine}";
            var knownNow = SkillsClientState.Instance?.KnownSkillIds;
            if (!isLearned && (knownNow == null || !knownNow.Contains(s.skillId)) &&
                !string.IsNullOrEmpty(s.knowledgeUnlockDescription))
                detailText += $"\n{s.knowledgeUnlockDescription}";
            if (_detailEffects != null) _detailEffects.text = detailText;

            if (_detailCost != null)
            {
                _detailCost.text = Loc.Format("ui.skill.cost",
                    s.LearnXpCost > 0 ? $"{s.LearnXpCost:F0} XP" : Loc.Get("ui.skill.free", "Free"));
            }
            if (_detailTier != null)
            {
                var parts = new List<string>();
                if (s.RequiredStrengthTier > 0) parts.Add($"STR {s.RequiredStrengthTier}+");
                if (s.RequiredDexterityTier > 0) parts.Add($"DEX {s.RequiredDexterityTier}+");
                if (s.RequiredIntelligenceTier > 0) parts.Add($"INT {s.RequiredIntelligenceTier}+");
                string requirements = parts.Count > 0
                    ? Loc.Format("ui.skill.requirements", string.Join(", ", parts))
                    : Loc.Get("ui.skill.requirements_none", "Requirements: none");
                // T-SOC-50: явный грейд линии.
                if (s.socialGrade > 0) requirements += $" · Грейд {s.socialGrade}";
                _detailTier.text = requirements;
            }
            if (_detailPrereqContainer != null) RebuildPrereqList(s, learned);
            if (_detailDepsContainer != null) RebuildDependentsList(s);
            if (_btnLearn != null) _btnLearn.style.display = (canLearn && !isLearned) ? DisplayStyle.Flex : DisplayStyle.None;
            if (_btnForget != null) _btnForget.style.display = isLearned ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private bool CanLearn(SkillNodeConfig s, HashSet<string> learned)
        {
            if (learned.Contains(s.skillId)) return false;
            if (s.prerequisites != null)
                foreach (var p in s.prerequisites)
                    if (p != null && !learned.Contains(p.skillId)) return false;
            return true;
        }

private string FormatEffectsText(SkillNodeConfig s)
        {
            if (s.effects == null || s.effects.Length == 0) return Loc.Get("ui.skill.none", "(none)");
            var parts = new List<string>();
            foreach (var e in s.effects)
            {
                if (e.type == SkillEffect.Type.StatMod)
                {
                    if (Mathf.Abs(e.floatValue) > 0.001f)
                        parts.Add($"{e.statType}{(e.floatValue > 0f ? "+" : "")}{e.floatValue:F0}");
                    if (e.multiplier > 0f) parts.Add($"x{1f + e.multiplier:F2}");
                    else if (e.multiplier < 0f) parts.Add($"Скидка {Mathf.Abs(e.multiplier) * 100f:F0}%");
                }
                else if (!string.IsNullOrEmpty(e.stringParam))
                {
                    // T-SOC-50: единое описание эффектов из SocialSkillService.
                    string desc = SocialSkillService.DescribeEffect(e.stringParam, e.floatValue);
                    parts.Add(desc ?? $"[{e.stringParam}]");
                }
            }
            return parts.Count > 0 ? string.Join(" ", parts) : Loc.Get("ui.skill.none", "(none)");
        }

private void RebuildPrereqList(SkillNodeConfig s, HashSet<string> learned)
        {
            _detailPrereqContainer.Clear();
            if (s.prerequisites == null || s.prerequisites.Length == 0)
            {
                _detailPrereqContainer.Add(new Label { text = Loc.Get("ui.skill.none", "(none)") });
                return;
            }
            foreach (var p in s.prerequisites)
            {
                if (p == null) continue;
                bool isLearned = learned.Contains(p.skillId);
                string displayName = Loc.Get($"static.skill.{p.skillId}.displayName", p.displayName ?? p.skillId);
                var l = new Label { text = $"{(isLearned ? "✓" : "✕")} {displayName}" };
                l.AddToClassList(isLearned ? "stw-prereq-have" : "stw-prereq-missing");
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
                {
                    foreach (var p in other.prerequisites)
                    {
                        if (p != null && p.skillId == s.skillId)
                        {
                            deps.Add(Loc.Get($"static.skill.{other.skillId}.displayName", other.displayName ?? other.skillId));
                            break;
                        }
                    }
                }
            }
            if (deps.Count == 0)
                _detailDepsContainer.Add(new Label { text = Loc.Get("ui.skill.nothing", "(nothing)") });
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
                if (t == null) { Debug.LogWarning("[SocialSkillTreeWindow] SkillsServer type not found"); return; }
                var inst = t.GetProperty("Instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.GetValue(null);
                if (inst == null) { Debug.LogWarning("[SocialSkillTreeWindow] SkillsServer.Instance is null"); return; }
                var mi = t.GetMethod("RequestLearnSkillRpc");
                if (mi == null) { Debug.LogWarning("[SocialSkillTreeWindow] RequestLearnSkillRpc not found"); return; }
                var rpcParams = System.Activator.CreateInstance(typeof(Unity.Netcode.RpcParams));
                mi.Invoke(inst, new object[] { _selectedSkillId, rpcParams });
                Debug.Log($"[SocialSkillTreeWindow] RequestLearnSkillRpc: skillId={_selectedSkillId}");
            }
            catch (Exception ex) { Debug.LogWarning($"[SocialSkillTreeWindow] OnLearnClicked error: {ex.Message}"); }
        }

        private void OnForgetClicked()
        {
            if (string.IsNullOrEmpty(_selectedSkillId)) return;
            try
            {
                var t = Type.GetType("ProjectC.Skills.SkillsServer, Assembly-CSharp");
                if (t == null) { Debug.LogWarning("[SocialSkillTreeWindow] SkillsServer type not found"); return; }
                var inst = t.GetProperty("Instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.GetValue(null);
                if (inst == null) { Debug.LogWarning("[SocialSkillTreeWindow] SkillsServer.Instance is null"); return; }
                var mi = t.GetMethod("RequestForgetSkillRpc");
                if (mi == null) { Debug.LogWarning("[SocialSkillTreeWindow] RequestForgetSkillRpc not found"); return; }
                var rpcParams = System.Activator.CreateInstance(typeof(Unity.Netcode.RpcParams));
                mi.Invoke(inst, new object[] { _selectedSkillId, rpcParams });
                Debug.Log($"[SocialSkillTreeWindow] RequestForgetSkillRpc: skillId={_selectedSkillId}");
            }
            catch (Exception ex) { Debug.LogWarning($"[SocialSkillTreeWindow] OnForgetClicked error: {ex.Message}"); }
        }

        // =================== Pan ===================
        private void RegisterTreePan()
        {
            if (_treeContent == null || _treeScroll == null) return;
            _treeContent.RegisterCallback<PointerDownEvent>(OnCanvasPointerDown);
            _treeContent.RegisterCallback<PointerMoveEvent>(OnCanvasPointerMove);
            _treeContent.RegisterCallback<PointerUpEvent>(OnCanvasPointerUp);
            _treeScroll.RegisterCallback<WheelEvent>(OnCanvasWheel);
        }

        private void OnCanvasPointerDown(PointerDownEvent evt)
        {
            if (evt.button != 0) return;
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

        // =================== Zoom ===================
        private const float MIN_ZOOM = 0.5f;
        private const float MAX_ZOOM = 2.0f;
        private const float ZOOM_STEP = 0.1f;

        private void OnCanvasWheel(WheelEvent evt)
        {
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
