// CraftingProgressController.cs (T-C05 / T-CRAFT-REV01) - runtime UI Toolkit HUD-попап прогресса крафта
// в стиле Cloudy Navigator ([). Показывает активный прогресс сборки и готовность изделия.

using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;
using ProjectC.Localization;
using ProjectC.UI;
using ProjectC.Crafting.UI;

namespace ProjectC.Crafting
{
    [RequireComponent(typeof(UIDocument))]
    public class CraftingProgressController : MonoBehaviour
    {
        [Header("Settings")]
        [Tooltip("Длительность показа финального тоста (Completed) в секундах.")]
        [SerializeField] private float _completeDuration = 0.6f;

        [Tooltip("Длительность показа тоста при прерывании/отказе в секундах.")]
        [SerializeField] private float _interruptDuration = 1.8f;

        private UIDocument _doc;
        private VisualElement _container;
        private VisualElement _card;
        private VisualElement _topCap;
        private Label _badgeLabel;
        private Label _percentLabel;
        private Label _label;
        private Label _subLabel;
        private VisualElement _trackElement;
        private VisualElement _fillElement;
        private ProgressBar _progressBar;
        private Coroutine _activeCoroutine;
        private bool _built = false;
        private bool _subscribed = false;
        private ulong _currentStationNetId;

        private void Awake()
        {
            _doc = GetComponent<UIDocument>();
            // T-C07: auto-bind panelSettings если не задан в Inspector
            if (_doc != null && _doc.panelSettings == null)
            {
                var ps = Resources.Load<PanelSettings>("UI/CraftingPanelSettings");
                if (ps != null) _doc.panelSettings = ps;
            }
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
            var state = CraftingClientState.Instance;
            if (state != null)
            {
                state.OnCraftingProgress -= HandleProgress;
                state.OnCraftingCompleted -= HandleCompleted;
                state.OnCraftingInterrupted -= HandleInterrupted;
                state.OnCraftingDenied -= HandleDenied;
                state.OnCraftingCancelled -= HandleCancelled;
                state.OnSnapshotUpdated -= HandleSnapshotForToast;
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
            var existing = root.Q<VisualElement>("crafting-progress-toast");
            if (existing != null) existing.RemoveFromHierarchy();

            _container = new VisualElement
            {
                name = "crafting-progress-toast",
                pickingMode = PickingMode.Ignore
            };
            _container.style.position = Position.Absolute;
            _container.style.bottom = 36;
            _container.style.left = 0;
            _container.style.right = 0;
            _container.style.alignItems = Align.Center;
            _container.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.None);

            _card = new VisualElement
            {
                name = "crafting-progress-toast-inner",
                pickingMode = PickingMode.Ignore
            };
            _card.style.width = 430;
            _card.style.backgroundColor = new StyleColor(new Color(0.05f, 0.08f, 0.13f, 0.96f));
            _card.style.borderTopLeftRadius = 6;
            _card.style.borderTopRightRadius = 6;
            _card.style.borderBottomLeftRadius = 6;
            _card.style.borderBottomRightRadius = 6;
            _card.style.borderTopWidth = 1;
            _card.style.borderBottomWidth = 1;
            _card.style.borderLeftWidth = 1;
            _card.style.borderRightWidth = 1;
            _card.style.borderTopColor = new StyleColor(new Color(0.27f, 0.35f, 0.44f, 1f));
            _card.style.borderBottomColor = new StyleColor(new Color(0.27f, 0.35f, 0.44f, 1f));
            _card.style.borderLeftColor = new StyleColor(new Color(0.27f, 0.35f, 0.44f, 1f));
            _card.style.borderRightColor = new StyleColor(new Color(0.27f, 0.35f, 0.44f, 1f));
            _card.style.overflow = Overflow.Hidden;
            _card.style.flexDirection = FlexDirection.Column;

            _topCap = new VisualElement
            {
                name = "crafting-progress-top-cap",
                pickingMode = PickingMode.Ignore
            };
            _topCap.style.height = 2;
            _topCap.style.backgroundColor = new StyleColor(new Color(0.73f, 0.57f, 0.35f, 1f));

            var body = new VisualElement
            {
                name = "crafting-progress-body",
                pickingMode = PickingMode.Ignore
            };
            body.style.paddingTop = 10;
            body.style.paddingBottom = 10;
            body.style.paddingLeft = 14;
            body.style.paddingRight = 14;
            body.style.flexDirection = FlexDirection.Column;

            var headerRow = new VisualElement
            {
                name = "crafting-progress-header-row",
                pickingMode = PickingMode.Ignore
            };
            headerRow.style.flexDirection = FlexDirection.Row;
            headerRow.style.justifyContent = Justify.SpaceBetween;
            headerRow.style.alignItems = Align.Center;
            headerRow.style.marginBottom = 4;

            _badgeLabel = new Label
            {
                name = "crafting-progress-badge",
                text = "РЕМЕСЛЕННЫЙ КОНТУР • СБОРКА",
                pickingMode = PickingMode.Ignore
            };
            _badgeLabel.style.fontSize = 10;
            _badgeLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _badgeLabel.style.color = new StyleColor(new Color(0.90f, 0.74f, 0.49f, 1f));

            _percentLabel = new Label
            {
                name = "crafting-progress-percent",
                text = "0%",
                pickingMode = PickingMode.Ignore
            };
            _percentLabel.style.fontSize = 12;
            _percentLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _percentLabel.style.color = new StyleColor(new Color(0.90f, 0.74f, 0.49f, 1f));

            headerRow.Add(_badgeLabel);
            headerRow.Add(_percentLabel);

            _label = new Label
            {
                name = "crafting-progress-label",
                text = Loc.Get("ui.crafting.progress_label", "Crafting…"),
                pickingMode = PickingMode.Ignore
            };
            _label.style.color = new StyleColor(new Color(0.93f, 0.95f, 0.98f, 1f));
            _label.style.fontSize = 14;
            _label.style.unityFontStyleAndWeight = FontStyle.Bold;
            _label.style.unityTextAlign = TextAnchor.MiddleLeft;
            _label.style.whiteSpace = WhiteSpace.Normal;
            _label.style.marginBottom = 6;

            _trackElement = new VisualElement
            {
                name = "crafting-progress-track",
                pickingMode = PickingMode.Ignore
            };
            _trackElement.style.height = 10;
            _trackElement.style.backgroundColor = new StyleColor(new Color(0.08f, 0.13f, 0.20f, 1f));
            _trackElement.style.borderTopLeftRadius = 3;
            _trackElement.style.borderTopRightRadius = 3;
            _trackElement.style.borderBottomLeftRadius = 3;
            _trackElement.style.borderBottomRightRadius = 3;
            _trackElement.style.borderTopWidth = 1;
            _trackElement.style.borderBottomWidth = 1;
            _trackElement.style.borderLeftWidth = 1;
            _trackElement.style.borderRightWidth = 1;
            _trackElement.style.borderTopColor = new StyleColor(new Color(0.21f, 0.28f, 0.37f, 1f));
            _trackElement.style.borderBottomColor = new StyleColor(new Color(0.21f, 0.28f, 0.37f, 1f));
            _trackElement.style.borderLeftColor = new StyleColor(new Color(0.21f, 0.28f, 0.37f, 1f));
            _trackElement.style.borderRightColor = new StyleColor(new Color(0.21f, 0.28f, 0.37f, 1f));
            _trackElement.style.overflow = Overflow.Hidden;
            _trackElement.style.marginBottom = 5;

            _fillElement = new VisualElement
            {
                name = "crafting-progress-fill",
                pickingMode = PickingMode.Ignore
            };
            _fillElement.style.height = Length.Percent(100f);
            _fillElement.style.width = Length.Percent(0f);
            _fillElement.style.backgroundColor = new StyleColor(new Color(0.84f, 0.65f, 0.38f, 1f));
            _trackElement.Add(_fillElement);

            // Скрытый совместимый ProgressBar для внешних проверок по имени "crafting-progress-bar"
            _progressBar = new ProgressBar
            {
                name = "crafting-progress-bar",
                lowValue = 0f,
                highValue = 1f,
                value = 0f,
            };
            _progressBar.style.display = DisplayStyle.None;

            _subLabel = new Label
            {
                name = "crafting-progress-sublabel",
                text = "Технологическая сборка на станции…",
                pickingMode = PickingMode.Ignore
            };
            _subLabel.style.color = new StyleColor(new Color(0.62f, 0.70f, 0.80f, 1f));
            _subLabel.style.fontSize = 11;
            _subLabel.style.whiteSpace = WhiteSpace.Normal;

            body.Add(headerRow);
            body.Add(_label);
            body.Add(_trackElement);
            body.Add(_progressBar);
            body.Add(_subLabel);
            _card.Add(_topCap);
            _card.Add(body);
            _container.Add(_card);
            root.Add(_container);
            GameplayUiFont.Apply(_container);
            _built = true;
        }

        private void ApplyVisualTheme(Color accentColor, string badgeText, string percentText, string subText, bool showProgressTrack, float progress01)
        {
            if (_topCap != null) _topCap.style.backgroundColor = new StyleColor(accentColor);
            if (_badgeLabel != null)
            {
                _badgeLabel.text = badgeText;
                _badgeLabel.style.color = new StyleColor(accentColor);
            }
            if (_percentLabel != null)
            {
                _percentLabel.text = percentText;
                _percentLabel.style.color = new StyleColor(accentColor);
                _percentLabel.style.display = string.IsNullOrEmpty(percentText) ? DisplayStyle.None : DisplayStyle.Flex;
            }
            if (_trackElement != null)
            {
                _trackElement.style.display = showProgressTrack ? DisplayStyle.Flex : DisplayStyle.None;
            }
            float clamped = Mathf.Clamp01(progress01);
            if (_fillElement != null)
            {
                _fillElement.style.width = Length.Percent(clamped * 100f);
                _fillElement.style.backgroundColor = new StyleColor(accentColor);
            }
            if (_progressBar != null)
            {
                _progressBar.value = clamped;
            }
            if (_subLabel != null)
            {
                _subLabel.text = subText ?? "";
                _subLabel.style.display = string.IsNullOrEmpty(subText) ? DisplayStyle.None : DisplayStyle.Flex;
            }
        }

        private void TrySubscribe()
        {
            var state = CraftingClientState.Instance;
            if (state == null) return;
            state.OnCraftingProgress += HandleProgress;
            state.OnCraftingCompleted += HandleCompleted;
            state.OnCraftingInterrupted += HandleInterrupted;
            state.OnCraftingDenied += HandleDenied;
            state.OnCraftingCancelled += HandleCancelled;
            state.OnSnapshotUpdated += HandleSnapshotForToast;
            _subscribed = true;
        }

        private void HandleProgress(ulong stationNetId, float progress, string resultItemName)
        {
            if (!_built) TryBuild();
            if (_container == null || _progressBar == null) return;
            _currentStationNetId = stationNetId;
            if (_activeCoroutine != null)
            {
                StopCoroutine(_activeCoroutine);
                _activeCoroutine = null;
            }

            float p = Mathf.Clamp01(progress);
            string itemTitle = string.IsNullOrEmpty(resultItemName)
                ? Loc.Get("ui.crafting.progress_label", "Сборка изделия…")
                : $"⚒ {resultItemName}";
            _label.text = itemTitle;
            ApplyVisualTheme(
                new Color(0.90f, 0.74f, 0.49f, 1f),
                "РЕМЕСЛЕННЫЙ КОНТУР • В РАБОТЕ",
                $"{Mathf.RoundToInt(p * 100f)}%",
                "Идёт производственный цикл на ремесленной станции…",
                showProgressTrack: true,
                progress01: p);
            _container.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.Flex);
        }

        private void HandleCompleted(ulong stationNetId, string resultItemName)
        {
            if (!_built) TryBuild();
            if (_container == null || _progressBar == null) return;
            // FIX T-C07: НЕ прячем тост после _completeDuration — держим до Collect (state=0)
            // Иначе каждый 1Гц snapshot перезапускает корутину, создавая мигание.
            if (_activeCoroutine != null) StopCoroutine(_activeCoroutine);
            _label.text = Loc.Format("ui.crafting.completed", string.IsNullOrEmpty(resultItemName) ? Loc.Get("ui.crafting.item_fallback", "Item") : resultItemName);
            ApplyVisualTheme(
                new Color(0.33f, 0.72f, 0.48f, 1f),
                "РЕМЕСЛЕННЫЙ КОНТУР • ЗАВЕРШЕНО",
                "100%",
                "Изделие готово — заберите результат со стола станции",
                showProgressTrack: true,
                progress01: 1f);
            _container.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.Flex);
            _activeCoroutine = null;
        }

        private void HandleInterrupted(ulong stationNetId, string reason)
        {
            if (!_built) TryBuild();
            if (_container == null || _progressBar == null) return;
            if (_activeCoroutine != null) StopCoroutine(_activeCoroutine);
            _activeCoroutine = StartCoroutine(ShowNoticeAndHide(
                "РЕМЕСЛЕННЫЙ КОНТУР • ПРЕРВАНО",
                reason ?? "Сборка прервана",
                "Проверьте состояние станции и компонентов",
                new Color(0.88f, 0.48f, 0.40f, 1f)));
        }

        private void HandleDenied(ulong stationNetId, string reason)
        {
            // T-CRAFT-REV01: когда открыто окно CraftingWindow, причина отказа уже отображается внутри окна;
            // не выбрасываем поверх окна ложный попап с прогрессбаром!
            if (CraftingWindow.Instance != null && CraftingWindow.Instance.IsOpen)
                return;

            if (!_built) TryBuild();
            if (_container == null || _progressBar == null) return;
            if (_activeCoroutine != null) StopCoroutine(_activeCoroutine);
            _activeCoroutine = StartCoroutine(ShowNoticeAndHide(
                "РЕМЕСЛЕННЫЙ КОНТУР • ОТКАЗ",
                Loc.Format("ui.crafting.denied", reason ?? Loc.Get("ui.crafting.denied_fallback", "Отказано")),
                "",
                new Color(0.88f, 0.48f, 0.40f, 1f)));
        }

        private void HandleCancelled(ulong stationNetId)
        {
            if (!_built) TryBuild();
            if (_container == null) return;
            if (_activeCoroutine != null) StopCoroutine(_activeCoroutine);
            _container.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.None);
            _activeCoroutine = null;
        }

        private IEnumerator ShowCompletedAndHide(string resultItemName)
        {
            _label.text = Loc.Format("ui.crafting.completed", string.IsNullOrEmpty(resultItemName) ? Loc.Get("ui.crafting.item_fallback", "Item") : resultItemName);
            ApplyVisualTheme(
                new Color(0.33f, 0.72f, 0.48f, 1f),
                "РЕМЕСЛЕННЫЙ КОНТУР • ЗАВЕРШЕНО",
                "100%",
                "Изделие готово",
                showProgressTrack: true,
                progress01: 1f);
            _container.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.Flex);
            yield return new WaitForSecondsRealtime(_completeDuration);
            _container.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.None);
            _activeCoroutine = null;
        }

        // FIX T-C07: скрыть тост при смене state на Empty (после Collect)
        private void HandleSnapshotForToast(ProjectC.Crafting.CraftingSnapshotDto snap)
        {
            if ((ProjectC.Crafting.CraftingJobState)snap.jobState == ProjectC.Crafting.CraftingJobState.Empty
                && string.IsNullOrEmpty(snap.activeRecipeId))
            {
                if (_activeCoroutine != null) StopCoroutine(_activeCoroutine);
                _container.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.None);
                _activeCoroutine = null;
            }
        }

        private IEnumerator ShowNoticeAndHide(string badgeTitle, string mainText, string subText, Color accentColor)
        {
            _label.text = mainText;
            ApplyVisualTheme(
                accentColor,
                badgeTitle,
                "",
                subText,
                showProgressTrack: false,
                progress01: 0f);
            _container.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.Flex);
            yield return new WaitForSecondsRealtime(_interruptDuration);
            _container.style.display = new StyleEnum<DisplayStyle>(DisplayStyle.None);
            _activeCoroutine = null;
        }
    }
}
