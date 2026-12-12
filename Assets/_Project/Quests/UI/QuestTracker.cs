// T-Q12: QuestTracker — singleton HUD overlay (top-right corner).
// Показывает отслеживаемый квест (имя + текущая цель + кнопка "Скрыть").
// T-QKN01: трекинг синхронизируется с сервером (QuestServer.RequestTrackQuestRpc →
// QuestWorld.SetTracked → сейв): раньше был чисто локальный Variant C, серверный
// isTracked никто не выставлял, и после релога ведущая цель терялась.
//
// Pattern: как DialogWindow / MarketWindow — UIDocument singleton, scene-placed
// в BootstrapScene [QuestTracker] GameObject, DontDestroyOnLoad.
//
// Документация: docs/NPC_quests/old_session_log/T-Q12_DESIGN_NOTE.md.

using UnityEngine;
using UnityEngine.UIElements;
using ProjectC.Quests.Client;
using ProjectC.Quests.Dto;
using ProjectC.Localization;

namespace ProjectC.Quests.UI
{
 [RequireComponent(typeof(UIDocument))]
 public class QuestTracker : MonoBehaviour
 {
 public static QuestTracker Instance { get; private set; }

 [Header("UI Assets (можно Resources fallback)")]
 [SerializeField] private VisualTreeAsset questTrackerUxml;
 [SerializeField] private StyleSheet questTrackerUss;
 [SerializeField, Tooltip("DontDestroyOnLoad для переживания scene loads.")]
 private bool dontDestroyOnLoad = true;

 private UIDocument _doc;
 private VisualElement _root;
 private VisualElement _panel;
 private IVisualElementScheduledItem _panelFade; // T-UI22 S2: кадр fade-in трекера
 private Label _nameLabel;
 private VisualElement _objectivesContainer;
 private Button _hideBtn;

 private bool _built;
 private bool _subscribed;

 // MVP local tracking state (Variant C).
 private string _trackedQuestId;

 public string TrackedQuestId => _trackedQuestId;
 public bool HasTrackedQuest => !string.IsNullOrEmpty(_trackedQuestId);

 // T-Q21 fix: event чтобы CharacterWindow обновил кнопки "Следить"/"Не следить" при изменении tracking state.
 public event System.Action OnTrackChanged;

 // T-Q21: lazy Instance init — fallback для случая когда [QuestTracker] есть в сцене,
 // но Awake не отработал к моменту UI click.
 private static QuestTracker _cachedInstance;
 public static QuestTracker GetOrFindInstance()
 {
     // T-Q21 fix: не вызываем GameObject.Find во время shutdown (Assertion failed on go.IsActive()).
     if (Instance != null) return Instance;
     if (_cachedInstance != null) return _cachedInstance;
     // Application.isPlaying == false означает edit mode или shutdown — Find небезопасен.
     if (!Application.isPlaying) return null;
     try {
         var go = GameObject.Find("[QuestTracker]");
         if (go != null) {
             _cachedInstance = go.GetComponent<QuestTracker>();
             if (_cachedInstance != null) return _cachedInstance;
         }
     } catch (System.Exception) {
         return null;
     }
     return null;
 }

 private void Awake()
 {
 if (Instance == null) Instance = this;
 else if (Instance != this) { Destroy(gameObject); return; }

 _doc = GetComponent<UIDocument>();
 if (_doc == null) _doc = gameObject.AddComponent<UIDocument>();

 if (questTrackerUxml == null)
 questTrackerUxml = Resources.Load<VisualTreeAsset>("UI/QuestTracker");
 if (questTrackerUss == null)
 questTrackerUss = Resources.Load<StyleSheet>("UI/QuestTracker");

 if (dontDestroyOnLoad) DontDestroyOnLoad(gameObject);
 }

 private void OnEnable()
 {
 EnsureBuilt();
 TrySubscribe();
 }

 // T-Q12-fix: UIDocument.OnEnable может сработать ПОСЛЕ QuestTracker.OnEnable. Start() гарантирует
 // второй проход EnsureBuilt ПОСЛЕ всех OnEnable.
 private void Start()
 {
 EnsureBuilt();
 }

 private void OnDisable()
 {
 TryUnsubscribe();
 }

 private void OnDestroy()
 {
 TryUnsubscribe();
 if (Instance == this) Instance = null;
 if (_cachedInstance == this) _cachedInstance = null;  // T-Q21 fix: clear cache.
 }

 private void Update()
 {
 // Lazy-subscribe (race с NMC.Awake и QuestClientState.AutoSpawn).
 if (!_subscribed) TrySubscribe();
 }

 private void EnsureBuilt()
 {
 if (_doc == null) _doc = GetComponent<UIDocument>();
 if (_doc == null)
 {
 Debug.LogError("[QuestTracker] нет UIDocument на GameObject");
 return;
 }
 if (_doc.rootVisualElement == null) return;
 if (_root != null && _root.parent == _doc.rootVisualElement) return;

 if (questTrackerUxml == null)
 questTrackerUxml = Resources.Load<VisualTreeAsset>("UI/QuestTracker");
 if (questTrackerUss == null)
 questTrackerUss = Resources.Load<StyleSheet>("UI/QuestTracker");
 if (questTrackerUxml == null)
 {
 Debug.LogError("[QuestTracker] UXML не найден ни в Inspector, ни в Resources/UI/");
 return;
 }

 // КРИТИЧНО (T-Q11c fix): clear + styleSheets.Add + CloneTree.
 _doc.rootVisualElement.Clear();
 if (questTrackerUss != null && !_doc.rootVisualElement.styleSheets.Contains(questTrackerUss))
 _doc.rootVisualElement.styleSheets.Add(questTrackerUss);

 _root = questTrackerUxml.CloneTree();
 ProjectC.UI.GameplayUiFont.ApplyTree(_root);
 _root.style.position = Position.Absolute;
 _root.style.left =0;
 _root.style.top =0;
 _root.style.right =0;
 _root.style.bottom =0;
 _root.pickingMode = PickingMode.Ignore;
 _doc.rootVisualElement.Add(_root);

 _panel = _root.Q<VisualElement>("panel");
 ProjectC.UI.LiquidGlass.ApplyInnerOnly(_panel); // T-UI22 S2: стеклянная кромка HUD-плашки
 _nameLabel = _root.Q<Label>("quest-name");
 _objectivesContainer = _root.Q<VisualElement>("quest-objectives-container");
 _hideBtn = _root.Q<Button>("hide-btn");

 if (_hideBtn != null) { _hideBtn.clicked += OnHideClicked; ProjectC.UI.GameplayUiFont.SetText(_hideBtn, Loc.Get("ui.quest.btn.hide")); }

 // Initially hidden (no tracked quest).
 if (_root != null) _root.style.display = DisplayStyle.None;

 _built = true;
 if (Debug.isDebugBuild)
 Debug.Log($"[QuestTracker] Built: rootVE.children={_doc.rootVisualElement.childCount}");
 }

 private void OnHideClicked()
 {
 Untrack();
 }

 // ============================================================
 // Public API (UI → QuestTracker)
 // ============================================================

 public void Track(string questId)
 {
 if (string.IsNullOrEmpty(questId))
 {
 Debug.LogWarning("[QuestTracker] Track: questId is empty");
 return;
 }
 bool changed = _trackedQuestId != questId;
 _trackedQuestId = questId;
 Debug.Log($"[QuestTracker] Track: questId={questId} _built={_built}");
 if (changed) NotifyServerTrack(questId, true);
 OnTrackChanged?.Invoke();
 RefreshDisplay();
 }

 public void Untrack()
 {
 if (string.IsNullOrEmpty(_trackedQuestId))
 {
 RefreshDisplay(); // и так ничего не показываем
 return;
 }
 if (Debug.isDebugBuild) Debug.Log($"[QuestTracker] Untrack: questId={_trackedQuestId}");
 string untracked = _trackedQuestId;
 _trackedQuestId = null;
 NotifyServerTrack(untracked, false);
 OnTrackChanged?.Invoke();
 RefreshDisplay();
 }

 // T-QKN01: зеркалим локальный трекинг на сервер (только пользовательские пути;
 // adopt из снапшота идёт без нотификации, чтобы не зацикливаться).
 private void NotifyServerTrack(string questId, bool track)
 {
 if (string.IsNullOrEmpty(questId)) return;
 var nm = Unity.Netcode.NetworkManager.Singleton;
 if (nm == null || !nm.IsListening) return;
 var server = ProjectC.Quests.QuestServer.Instance;
 if (server == null) return;
 server.RequestTrackQuestRpc(questId, track);
 }

 public void Toggle(string questId)
 {
 if (_trackedQuestId == questId) Untrack();
 else Track(questId);
 }

 // ============================================================
 // Subscribe + refresh
 // ============================================================

 private void TrySubscribe()
 {
 if (_subscribed) return;
 var qs = QuestClientState.Instance;
 if (qs == null) return;
 qs.OnSnapshotUpdated += HandleQuestSnapshotUpdated;
 _subscribed = true;
 if (Debug.isDebugBuild) Debug.Log("[QuestTracker] Subscribed to QuestClientState.OnSnapshotUpdated");
 }

 private void TryUnsubscribe()
 {
 if (!_subscribed) return;
 var qs = QuestClientState.Instance;
 if (qs == null) { _subscribed = false; return; }
 qs.OnSnapshotUpdated -= HandleQuestSnapshotUpdated;
 _subscribed = false;
 }

 // R3-005 cross-tab pattern: cache ALREADY updated в QuestClientState; UI refresh gated on `_built`.
 private void HandleQuestSnapshotUpdated(QuestSnapshotDto snap)
 {
 // Обновляем отображение (quest мог быть Completed → перестать показывать).
 RefreshDisplay();
 }

 // T-UI22 S2: появление трекера — fade .15с (reduced — мгновенно).
 private void PlayTrackerIn()
 {
 if (_panel == null) return;
 _panelFade?.Pause();
 if (ProjectC.UI.UiMotion.Reduced || _panel.panel == null)
 {
 _panel.style.opacity = 1f;
 return;
 }
 _panel.style.opacity = 0f;
 float t = 0f;
 const float duration = 0.15f;
 _panelFade = _panel.schedule.Execute(() =>
 {
 t += 0.016f;
 float k = Mathf.Clamp01(t / duration);
 float e = 1f - (1f - k) * (1f - k) * (1f - k);
 _panel.style.opacity = e;
 if (k >= 1f)
 {
 _panelFade?.Pause();
 _panel.style.opacity = 1f;
 }
 }).Every(16);
 }

 private void RefreshDisplay()
 {
 if (!_built || _root == null) return;
 if (string.IsNullOrEmpty(_trackedQuestId))
 {
 _root.style.display = DisplayStyle.None;
 return;
 }

 var qs = QuestClientState.Instance;
 if (qs == null || !qs.CurrentSnapshot.HasValue)
 {
 // Нет snapshot — скрываем (quest state неизвестен).
 _root.style.display = DisplayStyle.None;
 return;
 }

 var quests = qs.CurrentSnapshot.Value.quests;

 // T-QKN01: восстановить серверный isTracked после релога (локальный state пуст,
 // а сервер помнит ведущую цель из сейва).
 if (string.IsNullOrEmpty(_trackedQuestId) && quests != null)
 {
 foreach (var q in quests)
 {
 if (q.isTracked && !string.IsNullOrEmpty(q.questId))
 {
 _trackedQuestId = q.questId;
 if (Debug.isDebugBuild) Debug.Log($"[QuestTracker] Adopted server-tracked quest '{_trackedQuestId}' from snapshot");
 OnTrackChanged?.Invoke();
 break;
 }
 }
 }

 QuestProgressDto tracked = default;
 bool found = false;
 if (quests != null)
 {
 foreach (var q in quests)
 {
 if (q.questId == _trackedQuestId)
 {
 tracked = q;
 found = true;
 break;
 }
 }
 }

 if (!found)
 {
 // Quest удалён или недоступен — untrack.
 if (Debug.isDebugBuild) Debug.Log($"[QuestTracker] RefreshDisplay: tracked quest '{_trackedQuestId}' not in snapshot — auto-untrack");
 _trackedQuestId = null;
 OnTrackChanged?.Invoke(); // T-QKN01: кнопки журналов должны перерисоваться и здесь
 _root.style.display = DisplayStyle.None;
 return;
 }

 // T-QKN01: терминальный квест трекер больше не показывает (раньше панель висела
 // на выполненном/сданном); серверный isTracked тоже снимаем.
 if (tracked.state == (byte)QuestState.Completed || tracked.state == (byte)QuestState.TurnedIn || tracked.state == (byte)QuestState.Failed)
 {
 string finishedId = _trackedQuestId;
 _trackedQuestId = null;
 NotifyServerTrack(finishedId, false);
 OnTrackChanged?.Invoke();
 _root.style.display = DisplayStyle.None;
 return;
 }

 // Показываем panel с данными.
 bool wasHidden = _root.resolvedStyle.display == DisplayStyle.None;
 _root.style.display = DisplayStyle.Flex;
 if (wasHidden) PlayTrackerIn(); // T-UI22 S2: fade-in при появлении (раньше мгновенно)
 if (_nameLabel != null)
 ProjectC.UI.GameplayUiFont.SetText(_nameLabel, !string.IsNullOrEmpty(tracked.displayName)
     ? Loc.Get(tracked.displayName, tracked.displayName)
     : tracked.questId);

 // T-Q22: ВСЕ objectives — каждый на своей строке ☐/☑ (pattern: CharacterWindow quest-row, T-Q21).
 if (_objectivesContainer != null)
 {
 var objs = tracked.objectives;
 int count = objs?.Length ?? 0;
 while (_objectivesContainer.childCount > count)
 _objectivesContainer.RemoveAt(_objectivesContainer.childCount - 1);
 for (int index = 0; index < count; index++)
 {
 var o = objs[index];
 if (index == _objectivesContainer.childCount)
 _objectivesContainer.Add(new ObjectiveRow());
 var row = (ObjectiveRow)_objectivesContainer[index];
 string counter = o.requiredQuantity > 1 ? $" ({o.currentValue}/{o.requiredQuantity})" : "";
 // T-QKN01: пустое описание цели — фолбэк, а не пустая строка в HUD.
 string objText = string.IsNullOrEmpty(o.description)
     ? Loc.Get("ui.quest.objective_fallback", "Цель")
     : Loc.Get(o.description, o.description);
 row.SetObjective(objText + counter, o.completed);
 }
 }
 }

 private sealed class ObjectiveRow : VisualElement
 {
 private readonly Label _label;
 private readonly VisualElement _indicator;
 private bool _completed;

 internal ObjectiveRow()
 {
 style.flexDirection = FlexDirection.Row;
 _indicator = new VisualElement { pickingMode = PickingMode.Ignore };
 _indicator.style.width = 10;
 _indicator.style.height = 13;
 _indicator.style.marginRight = 3;
 _indicator.style.flexShrink = 0;
 _indicator.generateVisualContent += DrawIndicator;
 Add(_indicator);

 _label = new Label();
 _label.style.flexShrink = 1;
 _label.style.minWidth = 0;
 _label.AddToClassList("quest-tracker-objective-line");
 ProjectC.UI.GameplayUiFont.Apply(_label);
 Add(_label);
 }

 internal void SetObjective(string text, bool completed)
 {
 ProjectC.UI.GameplayUiFont.SetText(_label, text);
 if (_completed == completed) return;
 _completed = completed;
 _label.EnableInClassList("quest-tracker-objective-line-done", completed);
 _indicator.MarkDirtyRepaint();
 }

 private void DrawIndicator(MeshGenerationContext context)
 {
 var painter = context.painter2D;
 painter.strokeColor = _completed ? new Color32(100, 180, 100, 255) : new Color32(180, 200, 180, 255);
 painter.lineWidth = 1f;
 painter.BeginPath();
 painter.MoveTo(new Vector2(1.5f, 3.5f));
 painter.LineTo(new Vector2(8.5f, 3.5f));
 painter.LineTo(new Vector2(8.5f, 10.5f));
 painter.LineTo(new Vector2(1.5f, 10.5f));
 painter.ClosePath();
 painter.Stroke();
 if (!_completed) return;
 painter.BeginPath();
 painter.MoveTo(new Vector2(2.8f, 7f));
 painter.LineTo(new Vector2(4.5f, 8.6f));
 painter.LineTo(new Vector2(7.6f, 5.3f));
 painter.Stroke();
 }
 }

 }
}
