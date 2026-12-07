// =====================================================================================
// GatheringToastController.cs — тост добычи (T-G04) в едином языке Liquid Clouds (T-UI21).
// =====================================================================================
// Вид и нижнюю «дорожку» даёт CloudToastView: глубокая подложка, подпись капсом,
// значение справа и полоса прогресса. Логика событий/таймингов прежняя.
// =====================================================================================

using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;
using ProjectC.Localization;
using ProjectC.UI.Toast;

namespace ProjectC.ResourceNode
{
    [RequireComponent(typeof(UIDocument))]
    public class GatheringToastController : MonoBehaviour
    {
        [Header("Settings")]
        [Tooltip("Длительность показа финального тоста (Completed) в секундах.")]
        [SerializeField] private float _completeDuration = 1.6f;

        [Tooltip("Длительность показа тоста при прерывании/отказе в секундах.")]
        [SerializeField] private float _interruptDuration = 2.8f;

        [Tooltip("Длительность flash-fill (progress 0→1) при Interrupted/Denied в секундах.")]
        [SerializeField] private float _interruptFlashFill = 0.2f;

        private UIDocument _doc;
        private CloudToastView _view;
        private Coroutine _activeCoroutine;
        private bool _built = false;
        private bool _subscribed = false;
        private float _nextBuildRetryTime;

        private void Awake()
        {
            _doc = GetComponent<UIDocument>();

            // T-MINE-REV01: в сцене/префабе могли остаться старые значения 0.5/1.0 c —
            // причину отказа («нужен инструмент») игрок физически не успевал прочитать.
            _completeDuration = Mathf.Max(_completeDuration, 1.4f);
            _interruptDuration = Mathf.Max(_interruptDuration, 2.4f);
            _interruptFlashFill = Mathf.Max(_interruptFlashFill, 0.1f);
        }

        private void OnEnable()
        {
            if (transform.parent == null && Application.isPlaying)
                DontDestroyOnLoad(gameObject);
        }

        private void OnDisable()
        {
            Unsubscribe();
            if (_activeCoroutine != null) { StopCoroutine(_activeCoroutine); _activeCoroutine = null; }
        }

        private void OnDestroy() { Unsubscribe(); }

        private void Unsubscribe()
        {
            if (!_subscribed) return;
            var state = GatheringClientState.Instance;
            if (state != null)
            {
                state.OnGatherProgress -= HandleProgress;
                state.OnGatherCompleted -= HandleCompleted;
                state.OnGatherInterrupted -= HandleInterrupted;
                state.OnGatherDenied -= HandleDenied;
                state.OnGatherCancelled -= HandleCancelled;
            }
            _subscribed = false;
        }

        private void Update()
        {
            if (!_built || _view == null || _view.Root.panel == null)
            {
                // Пересборка не чаще 2 раз в секунду: если UIDocument ещё не в панели,
                // не аллоцируем контейнер каждый кадр.
                if (Time.unscaledTime >= _nextBuildRetryTime)
                {
                    _nextBuildRetryTime = Time.unscaledTime + 0.5f;
                    TryBuild();
                }
            }
            if (!_subscribed) TrySubscribe();
        }

        private void TryBuild()
        {
            if (_doc == null) _doc = GetComponent<UIDocument>();
            if (_doc == null) return;
            if (_doc.rootVisualElement == null) return;
            if (_doc.panelSettings == null) return;

            var root = _doc.rootVisualElement;
            var old = root.Q<VisualElement>("gathering-toast");
            if (old != null) root.Remove(old);
            _view?.Dispose();
            _view = new CloudToastView("gathering-toast", 520f, "gathering-progress-bar");
            root.Add(_view.Root);
            ProjectC.UI.GameplayUiFont.ApplyTree(_view.Root);
            _built = true;
        }

        private void TrySubscribe()
        {
            var state = GatheringClientState.Instance;
            if (state == null) return;
            state.OnGatherProgress += HandleProgress;
            state.OnGatherCompleted += HandleCompleted;
            state.OnGatherInterrupted += HandleInterrupted;
            state.OnGatherDenied += HandleDenied;
            state.OnGatherCancelled += HandleCancelled;
            _subscribed = true;
        }

        private void HandleProgress(float progress)
        {
            if (!_built || _view == null || _view.Root.panel == null) TryBuild();
            if (_view == null) return;
            if (_activeCoroutine == null)
            {
                _view.SetProgress(true, 0f);
                _view.Show();
            }
            string nodeName = GatheringClientState.Instance != null ? GatheringClientState.Instance.CurrentNodeName : "";
            int pct = Mathf.RoundToInt(Mathf.Clamp01(progress) * 100f);
            _view.SetContent(
                Loc.Get("ui.toast.gather_progress_kicker", "ДОБЫЧА • В ПРОЦЕССЕ"),
                pct + "%",
                string.IsNullOrEmpty(nodeName) ? Loc.Get("ui.toast.gather_progress_title", "Сбор ресурса…") : nodeName,
                Loc.Get("ui.toast.gather_cancel_hint", "[F — отмена]"),
                CloudToastTone.Ice,
                "⛏");
            _view.SetProgress(true, progress);
        }

        private void HandleCompleted(string itemName, int quantity, bool isDepleted)
        {
            if (!_built || _view == null || _view.Root.panel == null) TryBuild();
            if (_view == null) return;
            if (_activeCoroutine != null) StopCoroutine(_activeCoroutine);
            _activeCoroutine = StartCoroutine(ShowCompletedAndHide(itemName, quantity, isDepleted));
        }

        private void HandleInterrupted(string reason)
        {
            if (!_built || _view == null || _view.Root.panel == null) TryBuild();
            if (_view == null) return;
            if (_activeCoroutine != null) StopCoroutine(_activeCoroutine);
            _activeCoroutine = StartCoroutine(ShowInterruptAndHide(
                Loc.Get("ui.toast.gather_interrupted_kicker", "ДОБЫЧА • ПРЕРВАНО"),
                reason ?? Loc.Get("ui.toast.gather_interrupted", "Сбор прерван"),
                CloudToastTone.Warn,
                "⚠",
                false));
        }

        private void HandleDenied(string reason)
        {
            if (!_built || _view == null || _view.Root.panel == null) TryBuild();
            if (_view == null) return;
            if (_activeCoroutine != null) StopCoroutine(_activeCoroutine);
            _activeCoroutine = StartCoroutine(ShowInterruptAndHide(
                Loc.Get("ui.toast.gather_denied_kicker", "ДОБЫЧА • ОТКАЗ"),
                reason ?? Loc.Get("ui.toast.gather_denied", "Отказано в доступе"),
                CloudToastTone.Danger,
                "⛔",
                true));
        }

        private void HandleCancelled()
        {
            if (!_built) TryBuild();
            if (_view == null) return;
            if (_activeCoroutine != null) StopCoroutine(_activeCoroutine);
            _view.HideNow();
            _activeCoroutine = null;
        }

        private IEnumerator ShowCompletedAndHide(string itemName, int quantity, bool isDepleted)
        {
            string nameText = string.IsNullOrEmpty(itemName)
                ? Loc.Get("ui.toast.gather_item_fallback", "Ресурс")
                : itemName;
            var state = GatheringClientState.Instance;
            string remSuffix = "";
            if (isDepleted)
            {
                remSuffix = Loc.Get("ui.toast.gather_depleted", "Истощено");
            }
            else if (state != null && state.LastMaxHarvests > 0)
            {
                remSuffix = Loc.Get("ui.toast.gather_remaining", "Запас: {0}/{1}")
                    .Replace("{0}", state.LastRemainingHarvests.ToString())
                    .Replace("{1}", state.LastMaxHarvests.ToString());
            }
            _view.SetContent(
                Loc.Get("ui.toast.gather_done_kicker", "ДОБЫЧА • ЗАВЕРШЕНО"),
                "×" + quantity,
                nameText,
                remSuffix,
                CloudToastTone.Good,
                "✅");
            _view.SetProgress(true, 1f);
            _view.Show();
            yield return new WaitForSecondsRealtime(_completeDuration);
            _view.Hide();
            _activeCoroutine = null;
        }

        private IEnumerator ShowInterruptAndHide(string kicker, string reason, CloudToastTone tone, string icon,
            bool extended)
        {
            _view.SetContent(kicker, string.Empty, reason, string.Empty, tone, icon);
            _view.SetProgress(true, 0f);
            _view.Show();
            float elapsed = 0f;
            while (elapsed < _interruptFlashFill)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / _interruptFlashFill);
                _view.SetProgress(true, t);
                yield return null;
            }
            _view.SetProgress(true, 1f);
            yield return new WaitForSecondsRealtime(extended ? 3.2f : _interruptDuration);
            _view.Hide();
            _activeCoroutine = null;
        }
    }
}
