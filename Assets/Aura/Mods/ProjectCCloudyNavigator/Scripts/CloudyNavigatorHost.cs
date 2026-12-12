// Cloudy Navigator — шаг 2 плана переноса (docs/UI/full rebuild plans/Cloudy_redesign/04_PORT_RULES_AND_PLAN.md §4).
//
// Окно живёт собственной папкой и ничего вне неё не меняет: UIDocument + CN_PanelSettings принадлежат окну,
// легаси-окно персонажа (P) продолжает работать как было. Пока окно скрыто, его корень в DisplayStyle.None —
// иначе прозрачный контейнер перехватывал бы клики поверх игры.
//
// Регистрация в UIManager — не правка UIManager, а его публичный API (см. 02 §6):
//   OpenPanel("CloudyNavigator", priority, onClose: Hide, gameObject) при показе,
//   ClosePanel("CloudyNavigator") при скрытии.
// Это даёт блокировку игрового ввода, разблокировку курсора и Esc → CloseTopPanel → наш Hide.
//
// Тик окна идёт отсюда, а не из собственного планировщика: элементы до попадания в панель не планируются,
// поэтому монтирование ленивое (первый Update, когда у UIDocument уже есть panel).
using ProjectC.UI;
using ProjectC.UI.Client;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectCCloudyNavigator
{
    [RequireComponent(typeof(UIDocument))]
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-100)]
    public class CloudyNavigatorHost : MonoBehaviour
    {
        /// <summary>Имя панели в стеке UIManager — единственная строка, по которой нас находят Esc и блокировка ввода.</summary>
        public const string PanelName = "CloudyNavigator";

        /// <summary>Приоритет в стеке: выше HUD и легаси-окна, ниже модальных подтверждений.</summary>
        public const int PanelPriority = 60;

        private static readonly ProfilerMarker MountMarker = new("UI.CN.Mount");

        [Header("References")]
        [Tooltip("Defaults to the UIDocument on this GameObject.")]
        [SerializeField] private UIDocument document;

        [Tooltip("CN_Window.uss — единственный источник вида окна. Назначается префабом (шаг 8), не грузится самим окном.")]
        [SerializeField] private StyleSheet styleSheet;

        [Header("Diagnostics")]
        [Tooltip("Пишет [CN] в консоль при показе и скрытии — для сверки с легаси в Play Mode (02 §8).")]
        [SerializeField] private bool debugLogging;

        private CloudyNavigatorWindow _window;
        private bool _open;
        // T-PERF23: закрытое окно не переписывает style/pickingMode каждый кадр.
        private VisualElement _visibilityRoot;
        private bool _visibilityVisible;

        public bool IsOpen => _open;
        public CloudyNavigatorWindow Window => _window;

        private void Awake()
        {
            if (document == null) document = GetComponent<UIDocument>();
            ApplyVisibility(false);
        }

        private void Update()
        {
            // Корень UIDocument создаётся в его собственном OnEnable, то есть позже нашего Awake: пока окно закрыто,
            // видимость подтверждаем каждый кадр, иначе прозрачный контейнер останется поверх игры и съест клики.
            if (!_open)
            {
                // Пока идёт рассеивание, корень ещё видим: кадр двигает только движение, данные уже не читаются.
                if (_window != null && _window.Motion.Busy)
                {
                    _window.Motion.Tick(Mathf.Min(Time.unscaledDeltaTime, 0.1f));
                    if (!_window.Motion.Busy) ApplyVisibility(false);
                    return;
                }

                ApplyVisibility(false);
                return;
            }

            // Пока окно открыто, оно не сосуществует с легаси: если по P открылось старое окно — закрываемся сами.
            // Только публичные IsVisible()/Hide(), файл легаси не правится (02 §6, решение пользователя №3).
            var legacy = CharacterWindow.Instance;
            if (legacy != null && legacy.IsVisible())
            {
                Hide();
                return;
            }

            // T-DCN01 P1: та же защита для диалога NPC — если он показался поверх нас
            // (серверный шаг), закрываемся сами, как в случае легаси-окна выше.
            var dialog = ProjectC.Quests.UI.DialogWindow.Instance;
            if (dialog != null && dialog.IsOpen)
            {
                Hide();
                return;
            }

            // T-MCN01 P1: та же защита для маркета — если он показался поверх нас, закрываемся сами.
            var market = ProjectC.Trade.Client.MarketWindow.Instance;
            if (market != null && market.IsVisible())
            {
                Hide();
                return;
            }

            // T-RCN01 P1: и для окна ремонта в доке (E у NPC при открытом CN).
            var repair = ProjectC.Ship.UI.RepairManagerWindow.Instance;
            if (repair != null && repair.IsVisible())
            {
                Hide();
                return;
            }

            if (_window == null) return;
            if (document == null || document.rootVisualElement == null) return;
            if (document.rootVisualElement.panel == null) return;

            _window.Update(Mathf.Min(Time.unscaledDeltaTime, 0.1f));
        }

        public void Show()
        {
            if (_open) return;

            // T-DCN01 P1: диалог NPC и навигатор не открыты одновременно. Диалог идёт серверным
            // разговором (сессия на сервере); CN поверх него = невидимый живой диалог под вуалью.
            // Серверный шаг диалога сам закроет CN из стека при показе (DialogWindow.RegisterPanel).
            var dialog = ProjectC.Quests.UI.DialogWindow.Instance;
            if (dialog != null && dialog.IsOpen) return;

            // T-MCN01 P1: и поверх открытого маркета не открываемся — маркет взаимоисключён с навигатором.
            var market = ProjectC.Trade.Client.MarketWindow.Instance;
            if (market != null && market.IsVisible()) return;

            // T-RCN01 P1: и поверх открытого окна ремонта не открываемся.
            var repair = ProjectC.Ship.UI.RepairManagerWindow.Instance;
            if (repair != null && repair.IsVisible()) return;

            if (!EnsureMounted()) return;

            var legacy = CharacterWindow.Instance;
            if (legacy != null && legacy.IsVisible()) legacy.Hide();

            _open = true;
            ApplyVisibility(true);

            var ui = UIManager.Instance;
            if (ui != null && !ui.IsPanelOpen(PanelName)) ui.OpenPanel(PanelName, PanelPriority, Hide, gameObject);

            if (_window != null) _window.RequestOpen();

            Log("открыто");
        }

        public void Hide()
        {
            if (!_open) return;
            _open = false;

            var ui = UIManager.Instance;
            if (ui != null && ui.IsPanelOpen(PanelName)) ui.ClosePanel(PanelName);

            // Ввод разблокирован сразу (ClosePanel выше), а корень прячется в Update — когда затихнет рассеивание.
            if (_window != null) _window.RequestClose();
            else ApplyVisibility(false);

            Log("закрыто");
        }

        public void Toggle()
        {
            if (_open) Hide();
            else Show();
        }

        private bool EnsureMounted()
        {
            if (_window != null) return true;
            if (document == null) document = GetComponent<UIDocument>();
            if (document == null) return false;

            var root = document.rootVisualElement;
            if (root == null) return false;

            using var mountScope = MountMarker.Auto();
            if (styleSheet != null && !root.styleSheets.Contains(styleSheet)) root.styleSheets.Add(styleSheet);

            _window = new CloudyNavigatorWindow(debugLogging);
            // Окно может попросить закрыть себя (легаси-переходы наружу, например в окно P).
            // Закрытие идёт тем же путём, что Esc и хоткей: ClosePanel + рассеивание, никаких обходных путей.
            _window.OnRequestHide = Hide;
            _window.Mount(root);

            ApplyVisibility(_open);
            return true;
        }

        private void ApplyVisibility(bool visible)
        {
            if (document == null) return;
            var root = document.rootVisualElement;
            if (root == null) return;
            if (ReferenceEquals(_visibilityRoot, root) && _visibilityVisible == visible) return;

            _visibilityRoot = root;
            _visibilityVisible = visible;
            root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            root.pickingMode = visible ? PickingMode.Position : PickingMode.Ignore;
        }

        private void OnDestroy()
        {
            if (_open)
            {
                var ui = UIManager.Instance;
                if (ui != null && ui.IsPanelOpen(PanelName)) ui.ClosePanel(PanelName);
                _open = false;
            }

            _window?.Dispose();
            _window = null;
        }

        private void Log(string message)
        {
            if (debugLogging) Debug.Log("[CN] " + message);
        }
    }
}
