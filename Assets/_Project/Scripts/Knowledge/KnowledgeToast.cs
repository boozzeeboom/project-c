// Project C: Knowledge System V3
// KnowledgeToast: UI toast «Открыто знание» при получении новых знаний.
// Подписывается на 4 события клиентских стейтов и показывает diff.
// Design: docs/Character/Knowledges/07_KNOWLEDGE_SYSTEM_V3_INTEGRATION_PLAN.md §4 V3.8
// V3.9: UI Toolkit toast (pattern: QuestToast) — runtime-built VisualElement, queue, bottom-center.
// T-UI21: вид переведён на CloudToastView (язык Liquid Clouds), логика diff/очереди прежняя.

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using ProjectC.Skills;
using ProjectC.Crafting;
using ProjectC.Reputation;
using ProjectC.Quests.Dto;
using ProjectC.Factions;
using ProjectC.Localization;
using ProjectC.UI.Toast;

namespace ProjectC.Knowledge
{
    [RequireComponent(typeof(UIDocument))]
    public class KnowledgeToast : MonoBehaviour
    {
        public static KnowledgeToast Instance { get; private set; }

        [Header("Toast Settings")]
        [SerializeField] private float _toastDuration = 3f;
        [SerializeField] private float _queueDelay = 0.8f;
        [SerializeField] private int _maxToastLines = 3;

        // Previous state for diff
        private HashSet<string> _prevKnownSkills = new HashSet<string>();
        private HashSet<string> _prevKnownRecipes = new HashSet<string>();
        private HashSet<byte> _prevKnownFactions = new HashSet<byte>();
        private HashSet<string> _prevKnownNpcs = new HashSet<string>();
        private HashSet<string> _prevKnownFactories = new HashSet<string>(); // T-KNFACT01

        private readonly struct ToastEntry
        {
            public readonly string Kicker;
            public readonly string Value;
            public readonly string Title;
            public readonly string Sub;
            public readonly string Icon;
            public readonly CloudToastTone Tone;

            public ToastEntry(string kicker, string value, string title, string sub, string icon, CloudToastTone tone)
            {
                Kicker = kicker;
                Value = value;
                Title = title;
                Sub = sub;
                Icon = icon;
                Tone = tone;
            }
        }

        // UI Toolkit
        private UIDocument _doc;
        private CloudToastView _view;
        private bool _built;
        private bool _subscribed;
        private readonly Queue<ToastEntry> _queue = new Queue<ToastEntry>();
        private Coroutine _queueCoroutine;

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
            }
            else if (Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _doc = GetComponent<UIDocument>();
        }

        private void OnEnable()
        {
            if (Application.isPlaying)
            {
                DontDestroyOnLoad(gameObject);
            }
        }

        private void OnDisable()
        {
            TryUnsubscribe();
            _view?.HideNow();
            if (_queueCoroutine != null) { StopCoroutine(_queueCoroutine); _queueCoroutine = null; }
        }

        private void OnDestroy()
        {
            TryUnsubscribe();
            if (Instance == this) Instance = null;
        }

        // T-CB20/K12: реконнект другим персонажем в том же процессе — primed/prev от прошлого
        // персонажа давали спам или пропуск тостов. Детект по переходу IsListening true→false
        // (поллинг в Update: без хрупкой зависимости от сигнатуры disconnect-колбэков NGO).
        private bool _wasInSession;

        private void Update()
        {
            if (!_built) TryBuild();
            if (!_subscribed) TrySubscribe();

            var nm = Unity.Netcode.NetworkManager.Singleton;
            bool inSession = nm != null && nm.IsListening;
            if (_wasInSession && !inSession)
            {
                _primedSkills = _primedRecipes = _primedRep = _primedNpc = _primedFactory = false;
                _prevKnownSkills.Clear();
                _prevKnownRecipes.Clear();
                _prevKnownFactions.Clear();
                _prevKnownNpcs.Clear();
                _prevKnownFactories.Clear();
                SkillsClientState.Instance?.ClearState();
                RecipeKnowledgeClientState.Instance?.ClearState();
            }
            _wasInSession = inSession;
        }

        private void TryBuild()
        {
            if (_doc == null) _doc = GetComponent<UIDocument>();
            if (_doc == null) return;
            if (_doc.rootVisualElement == null) return;
            if (_doc.panelSettings == null) return;

            var root = _doc.rootVisualElement;
            var old = root.Q<VisualElement>("knowledge-toast");
            if (old != null) old.RemoveFromHierarchy();

            _view?.Dispose();
            _view = new CloudToastView("knowledge-toast", 500f);
            root.Add(_view.Root);
            ProjectC.UI.GameplayUiFont.ApplyTree(_view.Root);
            _built = true;
        }

        private void TrySubscribe()
        {
            // T-QKN01: подписки по источникам отдельно. Раньше _subscribed=true
            // выставлялся при первом же заходе: стейты, появившиеся позже, не
            // подписывались никогда (пропуск тостов знаний по этим типам).
            if (!_subSkills)
            {
                var skillsState = SkillsClientState.Instance;
                if (skillsState != null)
                {
                    skillsState.OnSkillsUpdated += OnSkillsUpdated;
                    _prevKnownSkills = new HashSet<string>(skillsState.KnownSkillIds ?? new HashSet<string>());
                    _subSkills = true;
                }
            }

            if (!_subRecipes)
            {
                var recipeState = RecipeKnowledgeClientState.Instance;
                if (recipeState != null)
                {
                    recipeState.OnRecipeKnowledgeUpdated += OnRecipesUpdated;
                    _prevKnownRecipes = new HashSet<string>(recipeState.KnownRecipeIds ?? new HashSet<string>());
                    _subRecipes = true;
                }
            }

            if (!_subRep)
            {
                var repState = ReputationClientState.Instance;
                if (repState != null)
                {
                    repState.OnReputationUpdated += OnReputationUpdated;
                    _prevKnownFactions = new HashSet<byte>(repState.KnownFactionIds ?? new HashSet<byte>());
                    _subRep = true;
                }
            }

            if (!_subNpc)
            {
                var npcState = NpcAttitudeClientState.Instance;
                if (npcState != null)
                {
                    npcState.OnNpcAttitudeUpdated += OnNpcAttitudeUpdated;
                    _prevKnownNpcs = new HashSet<string>(npcState.KnownNpcIds ?? new HashSet<string>());
                    _subNpc = true;
                }
            }

            // T-KNFACT01: заводы — пятый источник (стейт автоспавнится на старте приложения).
            if (!_subFactory)
            {
                var factoryState = FactoryKnowledgeClientState.Instance;
                if (factoryState != null)
                {
                    factoryState.OnFactoryKnowledgeUpdated += OnFactoryKnowledgeUpdated;
                    _prevKnownFactories = new HashSet<string>(factoryState.Known.Keys);
                    _subFactory = true;
                }
            }

            _subscribed = _subSkills && _subRecipes && _subRep && _subNpc && _subFactory;
        }

        // T-QKN01: флаги по источникам (см. TrySubscribe).
        private bool _subSkills, _subRecipes, _subRep, _subNpc, _subFactory;

        private void TryUnsubscribe()
        {
            if (_subSkills && SkillsClientState.Instance != null) SkillsClientState.Instance.OnSkillsUpdated -= OnSkillsUpdated;
            if (_subRecipes && RecipeKnowledgeClientState.Instance != null) RecipeKnowledgeClientState.Instance.OnRecipeKnowledgeUpdated -= OnRecipesUpdated;
            if (_subRep && ReputationClientState.Instance != null) ReputationClientState.Instance.OnReputationUpdated -= OnReputationUpdated;
            if (_subNpc && NpcAttitudeClientState.Instance != null) NpcAttitudeClientState.Instance.OnNpcAttitudeUpdated -= OnNpcAttitudeUpdated;
            if (_subFactory && FactoryKnowledgeClientState.Instance != null) FactoryKnowledgeClientState.Instance.OnFactoryKnowledgeUpdated -= OnFactoryKnowledgeUpdated;
            _subSkills = _subRecipes = _subRep = _subNpc = _subFactory = false;
            _subscribed = false;
        }

        // T-QKN01: первый снапшот каждого источника только «праймит» prev-сет без тоста —
        // иначе ветеран при логине видит «ОТКРЫТО ЗНАНИЕ» по всем уже известным записям.
        private bool _primedSkills, _primedRecipes, _primedRep, _primedNpc;

        private void OnSkillsUpdated(HashSet<string> learnedSkills)
        {
            var state = SkillsClientState.Instance;
            if (state == null) return;
            var current = state.KnownSkillIds ?? new HashSet<string>();
            if (!_primedSkills) { _primedSkills = true; _prevKnownSkills = new HashSet<string>(current); return; }
            // T-CB20/UX-02: тост знания скилла ведёт игрока в дерево (P) — раньше только «ОТКРЫТО».
            DiffAndToast(Loc.Get("ui.knowledge.category_skill", "Skill"), _prevKnownSkills, current, GetSkillDisplayName,
                subHint: Loc.Get("ui.knowledge.toast_skill_hint", "P — изучить навык"));
            _prevKnownSkills = new HashSet<string>(current);
        }

        private void OnRecipesUpdated(HashSet<string> knownRecipes)
        {
            var current = knownRecipes ?? new HashSet<string>();
            if (!_primedRecipes) { _primedRecipes = true; _prevKnownRecipes = new HashSet<string>(current); return; }
            DiffAndToast(Loc.Get("ui.knowledge.category_recipe", "Recipe"), _prevKnownRecipes, current, GetRecipeDisplayName);
            _prevKnownRecipes = new HashSet<string>(current);
        }

        private void OnReputationUpdated(ReputationSnapshotDto dto)
        {
            var state = ReputationClientState.Instance;
            if (state == null) return;
            var current = state.KnownFactionIds ?? new HashSet<byte>();
            if (!_primedRep) { _primedRep = true; _prevKnownFactions = new HashSet<byte>(current); return; }
            DiffAndToastByte(Loc.Get("ui.knowledge.category_faction", "Faction"), _prevKnownFactions, current, GetFactionDisplayName);
            _prevKnownFactions = new HashSet<byte>(current);
        }

        private void OnNpcAttitudeUpdated(NpcAttitudeSnapshotDto dto)
        {
            var state = NpcAttitudeClientState.Instance;
            if (state == null) return;
            var current = state.KnownNpcIds ?? new HashSet<string>();
            if (!_primedNpc) { _primedNpc = true; _prevKnownNpcs = new HashSet<string>(current); return; }
            DiffAndToast(Loc.Get("ui.knowledge.category_npc", "NPC"), _prevKnownNpcs, current, GetNpcDisplayName);
            _prevKnownNpcs = new HashSet<string>(current);
        }

        // T-KNFACT01: тост «открыто: завод N» — имя из клиентского стейта (снапшот сервера).
        private bool _primedFactory;

        private void OnFactoryKnowledgeUpdated(ProjectC.Quests.Dto.FactoryKnowledgeSnapshotDto dto)
        {
            var state = FactoryKnowledgeClientState.Instance;
            if (state == null) return;
            var current = new HashSet<string>(state.Known.Keys);
            if (!_primedFactory) { _primedFactory = true; _prevKnownFactories = new HashSet<string>(current); return; }
            DiffAndToast(Loc.Get("ui.knowledge.category_factory", "Завод"), _prevKnownFactories, current, GetFactoryDisplayName);
            _prevKnownFactories = new HashSet<string>(current);
        }

        private string GetFactoryDisplayName(string factoryId)
        {
            var state = FactoryKnowledgeClientState.Instance;
            if (state != null && state.TryGet(factoryId, out var entry) && !string.IsNullOrEmpty(entry.displayName))
                return entry.displayName;
            return factoryId;
        }

        private void DiffAndToast(string category, HashSet<string> prev, HashSet<string> current,
            System.Func<string, string> getName, string subHint = null)
        {
            var newItems = new List<string>();
            foreach (var id in current)
            {
                if (!prev.Contains(id))
                    newItems.Add(getName(id));
            }
            if (newItems.Count > 0) ShowToast(category, newItems, subHint);
        }

        private void DiffAndToastByte(string category, HashSet<byte> prev, HashSet<byte> current,
            System.Func<byte, string> getName)
        {
            var newItems = new List<string>();
            foreach (var id in current)
            {
                if (!prev.Contains(id))
                    newItems.Add(getName(id));
            }
            if (newItems.Count > 0) ShowToast(category, newItems);
        }

        private void ShowToast(string category, List<string> names, string subHint = null)
        {
            int count = Mathf.Min(names.Count, _maxToastLines);
            string displayNames = string.Join(", ", names.GetRange(0, count));
            string sub = names.Count > _maxToastLines
                ? Loc.Get("ui.knowledge.toast_and_more", "и ещё {0}").Replace("{0}", (names.Count - _maxToastLines).ToString())
                : string.Empty;
            if (!string.IsNullOrEmpty(subHint))
                sub = string.IsNullOrEmpty(sub) ? subHint : sub + " • " + subHint;

            string kicker = Loc.Get("ui.toast.knowledge_kicker", "ОТКРЫТО ЗНАНИЕ") + " • " + category.ToUpperInvariant();
            string value = names.Count > 1 ? "×" + names.Count : string.Empty;
            if (ProjectC.Core.ProjectLog.Verbose) Debug.Log($"[KnowledgeToast] {category}: {displayNames}");
            EnqueueToast(new ToastEntry(kicker, value, displayNames, sub, "📖", CloudToastTone.Ice));
        }

        private void EnqueueToast(ToastEntry entry)
        {
            if (!_built) TryBuild();
            if (_view == null) return;
            _queue.Enqueue(entry);
            if (_queueCoroutine == null) _queueCoroutine = StartCoroutine(ProcessQueue());
        }

        /// <summary>
        /// T-CONST01: системное сообщение вне «знаний» (например, подсказка «Звёздочёта»).
        /// Использует ту же очередь и стиль, что и тосты знаний.
        /// </summary>
        public void ShowSystemToast(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            EnqueueToast(new ToastEntry(
                Loc.Get("ui.toast.system_kicker", "СООБЩЕНИЕ"),
                string.Empty,
                message,
                string.Empty,
                string.Empty,
                CloudToastTone.Ice));
        }

        private IEnumerator ProcessQueue()
        {
            while (_queue.Count > 0)
            {
                ToastEntry entry = _queue.Dequeue();
                _view.SetContent(entry.Kicker, entry.Value, entry.Title, entry.Sub, entry.Tone, entry.Icon);
                _view.Show();
                yield return new WaitForSecondsRealtime(_toastDuration);
                if (_queue.Count == 0)
                {
                    _view.Hide();
                    yield return new WaitForSecondsRealtime(_queueDelay);
                }
            }
            _queueCoroutine = null;
        }

        private string GetSkillDisplayName(string skillId)
        {
            var state = SkillsClientState.Instance;
            if (state != null && state.TryGetSkillConfig(skillId, out var cfg))
            {
                // T-CB20/UX-02: локализованное имя как в дереве (раньше сырой RU displayName и в EN-клиенте).
                string fallback = !string.IsNullOrEmpty(cfg.displayName) ? cfg.displayName : skillId;
                return Loc.Get($"static.skill.{skillId}.displayName", fallback);
            }
            return skillId;
        }

        private string GetRecipeDisplayName(string recipeId)
        {
            var recipe = RecipeClientRegistry.GetRecipe(recipeId);
            return recipe != null ? recipe.DisplayName : recipeId;
        }

        private string GetFactionDisplayName(byte factionIdByte)
        {
            var catalog = FactionCatalog.Instance;
            if (catalog != null) return catalog.GetDisplayName((int)factionIdByte);
            return factionIdByte.ToString();
        }

        private string GetNpcDisplayName(string npcId) => ProjectC.Quests.NpcNameResolver.GetDisplayName(npcId);
    }
}
