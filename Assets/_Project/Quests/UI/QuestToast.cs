// =====================================================================================
// QuestToast.cs — T-Q23: UI-компонент тоста для quest events.
// =====================================================================================
// По аналогии с ShipKeyToast (DEPRECATED, но полезен как reference pattern):
//   - Runtime-constructed VisualElement (без UXML/USS files)
//   - Bottom-center positioned
//   - Singleton subscribed to QuestClientState events
//   - 2.5 sec display, 0.3 sec cooldown
// T-UI21: вид — CloudToastView (Liquid Clouds), события/очередь прежние.
// =====================================================================================

using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;
using ProjectC.Quests.Client;
using ProjectC.Quests.Dto;
using ProjectC.Localization;
using ProjectC.UI.Toast;

namespace ProjectC.Quests.UI
{
    [RequireComponent(typeof(UIDocument))]
    public class QuestToast : MonoBehaviour
    {
        [Header("Settings")]
        [Tooltip("Длительность показа тоста в секундах.")]
        [SerializeField] private float _duration = 2.5f;

        [Tooltip("T-Q25 fix: delay между последовательными toast'ами в queue (несколько rewards подряд).")]
        [SerializeField] private float _queueDelay = 1.2f;

        private readonly struct ToastEntry
        {
            public readonly string Kicker;
            public readonly string Title;
            public readonly string Sub;
            public readonly string Icon;
            public readonly CloudToastTone Tone;

            public ToastEntry(string kicker, string title, string sub, string icon, CloudToastTone tone)
            {
                Kicker = kicker;
                Title = title;
                Sub = sub;
                Icon = icon;
                Tone = tone;
            }
        }

        private UIDocument _doc;
        private CloudToastView _view;
        private Coroutine _queueCoroutine;
        private readonly System.Collections.Generic.Queue<ToastEntry> _queue = new System.Collections.Generic.Queue<ToastEntry>();
        private bool _built = false;
        private bool _subscribed = false;

        private void Awake()
        {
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
            Unsubscribe();
            _view?.HideNow();
            if (_queueCoroutine != null) { StopCoroutine(_queueCoroutine); _queueCoroutine = null; }
        }

        private void OnDestroy()
        {
            Unsubscribe();
        }

        private void Unsubscribe()
        {
            if (!_subscribed) return;
            var qs = QuestClientState.Instance;
            if (qs != null)
            {
                qs.OnDialogActionResultReceived -= HandleDialogActionResult;
                qs.OnQuestResult -= HandleQuestResult;
                qs.OnQuestDiscovered -= HandleQuestDiscovered;
            }
            _subscribed = false;
        }

        private void Update()
        {
            if (!_built) TryBuild();
            if (!_subscribed) TrySubscribe();
        }

        private void TryBuild()
        {
            if (_doc == null) _doc = GetComponent<UIDocument>();
            if (_doc == null) return;
            if (_doc.rootVisualElement == null) return;
            if (_doc.panelSettings == null) return;

            var root = _doc.rootVisualElement;
            var old = root.Q<VisualElement>("quest-toast");
            if (old != null) old.RemoveFromHierarchy();

            _view?.Dispose();
            _view = new CloudToastView("quest-toast", 500f);
            root.Add(_view.Root);
            ProjectC.UI.GameplayUiFont.ApplyTree(_view.Root);
            _built = true;
        }

        private void TrySubscribe()
        {
            var qs = QuestClientState.Instance;
            if (qs == null) return;
            qs.OnDialogActionResultReceived += HandleDialogActionResult;
            qs.OnQuestResult += HandleQuestResult;
            qs.OnQuestDiscovered += HandleQuestDiscovered;
            _subscribed = true;
        }

        private void HandleQuestDiscovered(string questId, string displayName)
        {
            string name = string.IsNullOrEmpty(displayName) ? questId : displayName;
            ShowToast(new ToastEntry(
                GetKicker("ui.toast.quest_kicker", "ЖУРНАЛ • КВЕСТ"),
                Loc.Format("ui.quest.toast_discovered", name),
                string.Empty,
                string.Empty,
                CloudToastTone.Brass));
        }

        private void HandleQuestResult(QuestResultDto result)
        {
            // T-QKN01: раньше любой code != 0 молча резался — игрок из журнала/CN
            // жал «принять/сдать» и не получал НИКАКОГО ответа при отказе сервера.
            // Discovered (7) по-прежнему без тоста здесь: отдельный discovered-тост есть.
            if (result.code == (byte)QuestResultCode.Discovered) return;

            string displayName = LookupQuestDisplayName(result.questId);
            string namePart = string.IsNullOrEmpty(displayName) || displayName == result.questId
                ? string.Empty : displayName;

            if (result.code != 0)
            {
                string reason = !string.IsNullOrEmpty(result.message)
                    ? result.message
                    : Loc.Get("ui.quest.toast_failed", "Не удалось выполнить действие с квестом");
                string deniedText = string.IsNullOrEmpty(namePart) ? reason : reason + ": " + namePart;
                ShowToast(new ToastEntry(GetKicker("ui.toast.quest_denied_kicker", "ЖУРНАЛ • ОТКАЗ"), deniedText, string.Empty, "🔒", CloudToastTone.Danger));
                return;
            }

            if (string.IsNullOrEmpty(result.message)) return;
            // T-QKN01: трекинг теперь синхронизируется с сервером и шлёт Tracking/Untracked —
            // HUD трекера и есть feedback, тост на каждый тоггл — спам.
            if (result.message.StartsWith("Tracking") || result.message.StartsWith("Untracked")) return;

            string icon = "📜";
            CloudToastTone tone = CloudToastTone.Brass;
            string text;
            if (result.message.StartsWith("Turned"))
            {
                icon = "✅";
                tone = CloudToastTone.Good;
                text = FormatQuestToast("ui.quest.toast_turned_in", "Квест сдан: {0}", displayName);
            }
            else if (result.message.StartsWith("Already"))
            {
                icon = "ℹ";
                tone = CloudToastTone.Ice;
                text = FormatQuestToast("ui.quest.toast_already", "Квест уже у тебя: {0}", displayName);
            }
            else if (result.message.StartsWith("Accepted"))
            {
                text = FormatQuestToast("ui.quest.toast_accepted", "Квест принят: {0}", displayName);
            }
            else
            {
                // Неизвестный серверный текст — как раньше (фолбэк, не норма).
                text = $"{result.message}{(string.IsNullOrEmpty(namePart) ? "" : ": " + namePart)}";
            }
            ShowToast(new ToastEntry(GetKicker("ui.toast.quest_kicker", "ЖУРНАЛ • КВЕСТ"), text, string.Empty, icon, tone));
        }

        // T-QKN01: шаблон из Loc (ключ может отсутствовать в таблице — тогда fallback),
        // подстановка имени одной строкой без SmartString-магии.
        private static string FormatQuestToast(string key, string fallbackTemplate, string arg)
        {
            string template = Loc.Get(key, fallbackTemplate);
            try { return string.Format(template, arg ?? string.Empty); }
            catch (System.Exception) { return template; }
        }

        private static string LookupQuestDisplayName(string questId)
        {
            if (string.IsNullOrEmpty(questId)) return "";
            var qs = QuestClientState.Instance;
            if (qs == null) return questId;
            var snap = qs.CurrentSnapshot;
            if (snap == null || !snap.HasValue || snap.Value.quests == null) return questId;
            var arr = snap.Value.quests;
            for (int i = 0; i < arr.Length; i++)
            {
                if (arr[i].questId == questId)
                {
                    return string.IsNullOrEmpty(arr[i].displayName) ? questId : arr[i].displayName;
                }
            }
            return questId;
        }

        private void HandleDialogActionResult(DialogActionResultDto result)
        {
            // T-Q28 fix: при success=false И type=OfferQuest/AcceptQuest — показать toast с reason.
            // Раньше игрок кликал 🔒-кнопку → диалог закрывался без feedback, юзер не понимал почему.
            // result.resultData содержит server-side message (ru), e.g. "Сначала выполните квест «q_002_0»".
            if (!result.success)
            {
                if (result.actionType == (byte)ProjectC.Dialogue.DialogueActionType.OfferQuest
                    || result.actionType == (byte)ProjectC.Dialogue.DialogueActionType.AcceptQuest)
                {
                    string reason = string.IsNullOrEmpty(result.resultData) ? Loc.Get("ui.quest.cant_accept") : result.resultData;
                    ShowToast(new ToastEntry(
                        GetKicker("ui.toast.quest_denied_kicker", "ЖУРНАЛ • ОТКАЗ"),
                        reason,
                        string.Empty,
                        "🔒",
                        CloudToastTone.Danger));
                }
                return;
            }

            // result.actionType: 20=GiveItem, 21=TakeItem, 22=GiveCredits, 23=AddReputation,
            //                   24=AddNpcAttitude, 60=CompleteObjective
            string msg = FormatActionMessage(result);
            if (!string.IsNullOrEmpty(msg))
            {
                ShowToast(new ToastEntry(
                    GetKicker("ui.toast.quest_reward_kicker", "ЖУРНАЛ • СОБЫТИЕ"),
                    msg,
                    string.Empty,
                    "✦",
                    CloudToastTone.Brass));
            }
        }

        private static string GetKicker(string key, string fallback) => Loc.Get(key, fallback);

        private string FormatActionMessage(DialogActionResultDto r)
        {
            string data = r.resultData ?? "";
            // T-Q25: intParam приоритетнее (delta value), fallback на resultData.
            int delta = r.intParam;
            // Action type IDs: GiveCredits=30, AddReputation=31, AddNpcAttitude=32, CompleteObjective=11
            switch (r.actionType)
            {
                case 20: return string.IsNullOrEmpty(data) ? Loc.Get("ui.quest.give_item") : Loc.Format("ui.quest.give_item_named", data);
                case 21: return string.IsNullOrEmpty(data) ? Loc.Get("ui.quest.take_item") : Loc.Format("ui.quest.take_item_named", data);
                case 30: return Loc.Format("ui.quest.credits_gained", delta);
                case 31:
                    if (string.IsNullOrEmpty(data)) return Loc.Format("ui.quest.reputation_gained", delta);
                    var fparts = data.Split(':');
                    if (fparts.Length == 2) return Loc.Format("ui.quest.reputation_faction_gained", fparts[0], delta);
                    return Loc.Format("ui.quest.reputation_gained", data);
                case 32:
                    if (string.IsNullOrEmpty(data)) return Loc.Format("ui.quest.attitude_gained", delta);
                    var parts = data.Split(':');
                    if (parts.Length == 2) return Loc.Format("ui.quest.attitude_npc_gained", parts[0], delta);
                    return Loc.Format("ui.quest.attitude_gained", data);
                case 11: return string.IsNullOrEmpty(data) ? Loc.Get("ui.quest.objective_done") : Loc.Format("ui.quest.objective_done_named", data);
                default: return data;
            }
        }

        private void ShowToast(ToastEntry entry)
        {
            if (!_built) TryBuild();
            if (_view == null) return;
            // T-Q25 fix: queue-based. Все toast'ы показываются по очереди.
            // Cooldown убран — он дропал reward'ы. Дубли в одном frame крайне редки.
            _queue.Enqueue(entry);
            if (_queueCoroutine == null) _queueCoroutine = StartCoroutine(ProcessQueue());
        }

        private System.Collections.IEnumerator ProcessQueue()
        {
            while (_queue.Count > 0)
            {
                ToastEntry entry = _queue.Dequeue();
                _view.SetContent(entry.Kicker, string.Empty, entry.Title, entry.Sub, entry.Tone, entry.Icon);
                _view.Show();
                yield return new WaitForSecondsRealtime(_duration);
                if (_queue.Count == 0)
                {
                    _view.Hide();
                    yield return new WaitForSecondsRealtime(_queueDelay);
                }
            }
            _queueCoroutine = null;
        }
    }
}
