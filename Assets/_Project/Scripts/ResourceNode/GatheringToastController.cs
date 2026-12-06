// =====================================================================================
// GatheringToastController.cs — UI-компонент тоста с ProgressBar (T-G04, v2)
// =====================================================================================
// Паттерн скопирован из ShipKeyToast (работает снизу): position Absolute bottom=48.
// ВЕРСИЯ 2: стили на самом _container, без inner — 1:1 как ShipKeyToast.
// =====================================================================================

using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;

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
        private VisualElement _container;
        private Label _label;
        private ProgressBar _progressBar;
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
            if (!_built || _container == null || _container.panel == null)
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

            // Контейнер: только позиционирование — absolute, bottom 48, растянут по ширине.
            // Без фона, без padding. Внутри — inner с реальным оформлением.
            _container = new VisualElement
            {
                name = "gathering-toast",
                pickingMode = PickingMode.Ignore
            };
            _container.style.position = Position.Absolute;
            _container.style.bottom = 72;
            _container.style.left = 0;
            _container.style.right = 0;
            _container.style.alignItems = Align.Center;
            _container.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.None);

            // Inner: сам тост-бокс фиксированной ширины с фоном.
            var inner = new VisualElement
            {
                name = "gathering-toast-inner",
                pickingMode = PickingMode.Ignore
            };
            inner.style.width = 480;
            inner.style.backgroundColor = new StyleColor(new Color(0.05f, 0.06f, 0.11f, 0.94f));
            inner.style.borderTopLeftRadius = 8;
            inner.style.borderTopRightRadius = 8;
            inner.style.borderBottomLeftRadius = 8;
            inner.style.borderBottomRightRadius = 8;
            inner.style.borderTopWidth = 1;
            inner.style.borderBottomWidth = 1;
            inner.style.borderLeftWidth = 1;
            inner.style.borderRightWidth = 1;
            inner.style.borderTopColor = new StyleColor(new Color(0.90f, 0.74f, 0.42f, 0.85f));
            inner.style.borderBottomColor = new StyleColor(new Color(0.90f, 0.74f, 0.42f, 0.85f));
            inner.style.borderLeftColor = new StyleColor(new Color(0.90f, 0.74f, 0.42f, 0.85f));
            inner.style.borderRightColor = new StyleColor(new Color(0.90f, 0.74f, 0.42f, 0.85f));
            inner.style.paddingTop = 12;
            inner.style.paddingBottom = 12;
            inner.style.paddingLeft = 16;
            inner.style.paddingRight = 16;
            inner.style.marginLeft = 32;
            inner.style.marginRight = 32;

            _label = new Label
            {
                name = "gathering-toast-label",
                text = "Сбор ресурса…",
                pickingMode = PickingMode.Ignore
            };
            _label.style.color = new StyleColor(Color.white);
            _label.style.fontSize = 16;
            _label.style.unityFontStyleAndWeight = FontStyle.Bold;
            _label.style.unityTextAlign = TextAnchor.MiddleCenter;
            _label.style.whiteSpace = WhiteSpace.Normal;
            _label.style.marginBottom = 6;

            _progressBar = new ProgressBar
            {
                name = "gathering-progress-bar",
                lowValue = 0f,
                highValue = 1f,
                value = 0f,
            };
            _progressBar.style.height = 14;
            _progressBar.style.flexGrow = 1; // растягивается на всю ширину inner

            inner.Add(_label);
            inner.Add(_progressBar);
            _container.Add(inner);
            root.Add(_container);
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
            if (!_built || _container == null || _container.panel == null) TryBuild();
            if (_container == null || _progressBar == null) return;
            if (_activeCoroutine == null)
            {
                _progressBar.value = 0f;
                _container.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.Flex);
            }
            string nodeName = GatheringClientState.Instance != null ? GatheringClientState.Instance.CurrentNodeName : "";
            int pct = Mathf.RoundToInt(Mathf.Clamp01(progress) * 100f);
            _label.text = !string.IsNullOrEmpty(nodeName)
                ? $"⛏ Добыча: {nodeName} ({pct}%)  [F — отмена]"
                : $"⛏ Сбор ресурса… ({pct}%)  [F — отмена]";
            _progressBar.value = Mathf.Clamp01(progress);
        }

        private void HandleCompleted(string itemName, int quantity, bool isDepleted)
        {
            if (!_built || _container == null || _container.panel == null) TryBuild();
            if (_container == null || _progressBar == null) return;
            if (_activeCoroutine != null) StopCoroutine(_activeCoroutine);
            _activeCoroutine = StartCoroutine(ShowCompletedAndHide(itemName, quantity, isDepleted));
        }

        private void HandleInterrupted(string reason)
        {
            if (!_built || _container == null || _container.panel == null) TryBuild();
            if (_container == null || _progressBar == null) return;
            if (_activeCoroutine != null) StopCoroutine(_activeCoroutine);
            _activeCoroutine = StartCoroutine(ShowInterruptAndHide("⚠️ " + (reason ?? "Сбор прерван")));
        }

        private void HandleDenied(string reason)
        {
            if (!_built || _container == null || _container.panel == null) TryBuild();
            if (_container == null || _progressBar == null) return;
            if (_activeCoroutine != null) StopCoroutine(_activeCoroutine);
            _activeCoroutine = StartCoroutine(ShowInterruptAndHide("❌ " + (reason ?? "Отказано в доступе"), extended: true));
        }

        private void HandleCancelled()
        {
            if (!_built) TryBuild();
            if (_container == null) return;
            if (_activeCoroutine != null) StopCoroutine(_activeCoroutine);
            _container.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.None);
            _activeCoroutine = null;
        }

        private IEnumerator ShowCompletedAndHide(string itemName, int quantity, bool isDepleted)
        {
            string nameText = string.IsNullOrEmpty(itemName) ? "Ресурс" : itemName;
            var state = GatheringClientState.Instance;
            string remSuffix = "";
            if (isDepleted)
            {
                remSuffix = " (истощено)";
            }
            else if (state != null && state.LastMaxHarvests > 0)
            {
                remSuffix = $" (запас: {state.LastRemainingHarvests}/{state.LastMaxHarvests})";
            }
            _label.text = $"✅ Добыто: {nameText} ×{quantity}{remSuffix}";
            _progressBar.value = 1f;
            _container.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.Flex);
            yield return new WaitForSecondsRealtime(_completeDuration);
            _container.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.None);
            _activeCoroutine = null;
        }

        private IEnumerator ShowInterruptAndHide(string reason, bool extended = false)
        {
            _label.text = reason;
            float elapsed = 0f;
            float start = _progressBar.value;
            while (elapsed < _interruptFlashFill)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / _interruptFlashFill);
                _progressBar.value = Mathf.Lerp(start, 1f, t);
                yield return null;
            }
            _progressBar.value = 1f;
            _container.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.Flex);
            yield return new WaitForSecondsRealtime(extended ? 3.2f : _interruptDuration);
            _container.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.None);
            _activeCoroutine = null;
        }
    }
}
