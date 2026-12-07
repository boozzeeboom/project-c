// CraftingProgressController.cs (T-C05 / T-CRAFT-REV01 / T-UI21) — HUD-попап прогресса крафта
// в едином языке Liquid Clouds (CloudToastView): глубокая подложка, латунная кромка,
// подпись капсом, значение справа и полоса прогресса.

using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;
using ProjectC.Localization;
using ProjectC.UI;
using ProjectC.UI.Toast;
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
        private CloudToastView _view;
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

            _view?.Dispose();
            // Имя скрытого ProgressBar сохранено для внешних проверок по имени "crafting-progress-bar".
            _view = new CloudToastView("crafting-progress-toast", 480f, "crafting-progress-bar");
            root.Add(_view.Root);
            GameplayUiFont.ApplyTree(_view.Root);
            _built = true;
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
            if (_view == null) return;
            _currentStationNetId = stationNetId;
            if (_activeCoroutine != null)
            {
                StopCoroutine(_activeCoroutine);
                _activeCoroutine = null;
            }

            float p = Mathf.Clamp01(progress);
            string itemTitle = string.IsNullOrEmpty(resultItemName)
                ? Loc.Get("ui.crafting.progress_label", "Сборка изделия…")
                : resultItemName;
            _view.SetContent(
                Loc.Get("ui.toast.craft_progress_kicker", "РЕМЕСЛЕННЫЙ КОНТУР • В РАБОТЕ"),
                $"{Mathf.RoundToInt(p * 100f)}%",
                itemTitle,
                Loc.Get("ui.toast.craft_progress_hint", "Идёт производственный цикл на ремесленной станции…"),
                CloudToastTone.Brass,
                "⚒");
            _view.SetProgress(true, p);
            _view.Show();
        }

        private void HandleCompleted(ulong stationNetId, string resultItemName)
        {
            if (!_built) TryBuild();
            if (_view == null) return;
            // FIX T-C07: НЕ прячем тост после _completeDuration — держим до Collect (state=0)
            // Иначе каждый 1Гц snapshot перезапускает корутину, создавая мигание.
            if (_activeCoroutine != null) StopCoroutine(_activeCoroutine);
            _view.SetContent(
                Loc.Get("ui.toast.craft_done_kicker", "РЕМЕСЛЕННЫЙ КОНТУР • ЗАВЕРШЕНО"),
                "100%",
                Loc.Format("ui.crafting.completed", string.IsNullOrEmpty(resultItemName)
                    ? Loc.Get("ui.crafting.item_fallback", "Item")
                    : resultItemName),
                Loc.Get("ui.toast.craft_done_hint", "Изделие готово — заберите результат со стола станции"),
                CloudToastTone.Good,
                "✅");
            _view.SetProgress(true, 1f);
            _view.Show();
            _activeCoroutine = null;
        }

        private void HandleInterrupted(ulong stationNetId, string reason)
        {
            if (!_built) TryBuild();
            if (_view == null) return;
            if (_activeCoroutine != null) StopCoroutine(_activeCoroutine);
            _activeCoroutine = StartCoroutine(ShowNoticeAndHide(
                Loc.Get("ui.toast.craft_interrupted_kicker", "РЕМЕСЛЕННЫЙ КОНТУР • ПРЕРВАНО"),
                reason ?? Loc.Get("ui.toast.craft_interrupted", "Сборка прервана"),
                Loc.Get("ui.toast.craft_interrupted_hint", "Проверьте состояние станции и компонентов"),
                CloudToastTone.Warn,
                "⚠"));
        }

        private void HandleDenied(ulong stationNetId, string reason)
        {
            // T-CRAFT-REV01: когда открыто окно CraftingWindow, причина отказа уже отображается внутри окна;
            // не выбрасываем поверх окна ложный попап с прогрессбаром!
            if (CraftingWindow.Instance != null && CraftingWindow.Instance.IsOpen)
                return;

            if (!_built) TryBuild();
            if (_view == null) return;
            if (_activeCoroutine != null) StopCoroutine(_activeCoroutine);
            _activeCoroutine = StartCoroutine(ShowNoticeAndHide(
                Loc.Get("ui.toast.craft_denied_kicker", "РЕМЕСЛЕННЫЙ КОНТУР • ОТКАЗ"),
                Loc.Format("ui.crafting.denied", reason ?? Loc.Get("ui.crafting.denied_fallback", "Отказано")),
                string.Empty,
                CloudToastTone.Danger,
                "⛔"));
        }

        private void HandleCancelled(ulong stationNetId)
        {
            if (!_built) TryBuild();
            if (_view == null) return;
            if (_activeCoroutine != null) StopCoroutine(_activeCoroutine);
            _view.HideNow();
            _activeCoroutine = null;
        }

        private IEnumerator ShowCompletedAndHide(string resultItemName)
        {
            _view.SetContent(
                Loc.Get("ui.toast.craft_done_kicker", "РЕМЕСЛЕННЫЙ КОНТУР • ЗАВЕРШЕНО"),
                "100%",
                Loc.Format("ui.crafting.completed", string.IsNullOrEmpty(resultItemName)
                    ? Loc.Get("ui.crafting.item_fallback", "Item")
                    : resultItemName),
                Loc.Get("ui.toast.craft_done_hint_short", "Изделие готово"),
                CloudToastTone.Good,
                "✅");
            _view.SetProgress(true, 1f);
            _view.Show();
            yield return new WaitForSecondsRealtime(_completeDuration);
            _view.Hide();
            _activeCoroutine = null;
        }

        // FIX T-C07: скрыть тост при смене state на Empty (после Collect)
        private void HandleSnapshotForToast(ProjectC.Crafting.CraftingSnapshotDto snap)
        {
            if ((ProjectC.Crafting.CraftingJobState)snap.jobState == ProjectC.Crafting.CraftingJobState.Empty
                && string.IsNullOrEmpty(snap.activeRecipeId))
            {
                if (_activeCoroutine != null) StopCoroutine(_activeCoroutine);
                _view?.HideNow();
                _activeCoroutine = null;
            }
        }

        private IEnumerator ShowNoticeAndHide(string kicker, string mainText, string subText, CloudToastTone tone,
            string icon)
        {
            _view.SetContent(kicker, string.Empty, mainText, subText, tone, icon);
            _view.SetProgress(false, 0f);
            _view.Show();
            yield return new WaitForSecondsRealtime(_interruptDuration);
            _view.Hide();
            _activeCoroutine = null;
        }
    }
}
