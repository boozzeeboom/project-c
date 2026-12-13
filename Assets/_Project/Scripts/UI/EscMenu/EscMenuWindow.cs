// Project C: Input System — Phase 3 (safe refactoring)
// EscMenuWindow — сохраняет Clear+CloneTree паттерн, добавляет стек-навигацию.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using Unity.Netcode;
using ProjectC.UI;

namespace ProjectC.UI.EscMenu
{
    /// <summary>
    /// EscMenu с поддержкой подменю через Stack&lt;VisualElement&gt;.
    /// DefaultExecutionOrder = -150: запасной Esc-handler для submenu,
    /// бежит между UIManager(-200) и CharacterWindow(default 0).
    /// </summary>
    [DefaultExecutionOrder(-150)]
    [RequireComponent(typeof(UIDocument))]
    public class EscMenuWindow : MonoBehaviour
    {
        public static EscMenuWindow Instance { get; private set; }

        [Header("UI Assets")]
        [SerializeField] private VisualTreeAsset escUxml;
        [SerializeField] private StyleSheet escUss;
        [SerializeField] private StyleSheet escSettingsUss;

        private UIDocument _doc;
        private VisualElement _root;
        private Button _backBtn;
        private Label _titleLabel;
        private ScrollView _contentScroll;
        private bool _built = false;

        /// <summary>Стек экранов: корень меню + подменю.</summary>
        private readonly Stack<VisualElement> _menuStack = new Stack<VisualElement>();
        private VisualElement _currentPanel;
        private bool _exitInProgress = false;


        // ==================== Lifecycle ====================

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            _doc = GetComponent<UIDocument>();
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }
        private void OnEnable() { EnsureBuilt(); }
        private void Start() { EnsureBuilt(); }

        // ==================== Build (Clear+CloneTree — рабочий паттерн) ====================

        public void EnsureBuilt()
        {
            if (_built) return;
            if (_doc == null || _doc.rootVisualElement == null) return;

            if (escUxml == null) escUxml = Resources.Load<VisualTreeAsset>("UI/EscMenuWindow");
            if (escUss  == null) escUss  = Resources.Load<StyleSheet>("UI/EscMenuStyles");
            if (escUxml == null) { Debug.LogError("[EscMenuWindow] UXML not found"); return; }

            _doc.rootVisualElement.Clear();
            if (escUss != null) _doc.rootVisualElement.styleSheets.Add(escUss);
            if (escSettingsUss == null) escSettingsUss = Resources.Load<StyleSheet>("UI/EscMenuSettingsStyles");
            if (escSettingsUss != null) _doc.rootVisualElement.styleSheets.Add(escSettingsUss);
            _root = escUxml.CloneTree();
            _root.style.position = Position.Absolute;
            _root.style.left = 0; _root.style.top = 0; _root.style.right = 0; _root.style.bottom = 0;
            _root.pickingMode = PickingMode.Ignore;
            _doc.rootVisualElement.Add(_root);
            // T-UI22 S2: стеклянный объём Esc-панели (тень + внутренняя кромка, как CN-попап).
            ProjectC.UI.LiquidGlass.ApplyWindow(_root.Q<VisualElement>(className: "esc-root") ?? _root);

            // Query UI elements
            _backBtn = _root.Q<Button>("esc-back-btn");
            _titleLabel = _root.Q<Label>("esc-title");
            _contentScroll = _root.Q<ScrollView>("esc-content");

            // Root menu (buttons are in UXML inside esc-buttons)
            var rootPanel = _root.Q<VisualElement>("esc-buttons");
            if (rootPanel != null)
            {
                WireRootButtons(rootPanel);
                _menuStack.Push(rootPanel);
                _currentPanel = rootPanel;
            }

            // Back button handler
            if (_backBtn != null)
            {
                _backBtn.clicked += NavigateBack;
                _backBtn.text = ProjectC.Localization.Loc.Get("ui.esc_menu.button.back", _backBtn.text);
            }
            if (_titleLabel != null)
                _titleLabel.text = ProjectC.Localization.Loc.Get("ui.esc_menu.root_title", _titleLabel.text);

            _built = true;
            SetOpen(false);
            Debug.Log($"[EscMenuWindow] Built (refactored). uss={escUss?.name}");
        }

        // ==================== Root Menu Buttons ====================

        private void WireRootButtons(VisualElement rootPanel)
        {
            // ПРОДОЛЖИТЬ — закрыть меню
            var continueBtn = rootPanel.Q<Button>("esc-continue-btn");
            if (continueBtn != null)
            {
                continueBtn.clicked += Hide;
                continueBtn.text = ProjectC.Localization.Loc.Get("ui.esc_menu.button.continue", continueBtn.text);
                ProjectC.Localization.Loc.OnLocaleChanged += () => continueBtn.text = ProjectC.Localization.Loc.Get("ui.esc_menu.button.continue");
            }

            // НАСТРОЙКИ — открыть подменю настроек
            var settingsBtn = rootPanel.Q<Button>("esc-settings-btn");
            if (settingsBtn != null)
            {
                settingsBtn.clicked += NavigateToSettingsMenu;
                settingsBtn.text = ProjectC.Localization.Loc.Get("ui.esc_menu.button.settings", settingsBtn.text);
                ProjectC.Localization.Loc.OnLocaleChanged += () => settingsBtn.text = ProjectC.Localization.Loc.Get("ui.esc_menu.button.settings");
            }

            // СПАСЕНИЕ — респавн на дефолтную точку если застрял
            var rescueBtn = rootPanel.Q<Button>("esc-rescue-btn");
            if (rescueBtn != null)
            {
                rescueBtn.clicked += OnRescueClicked;
                rescueBtn.text = ProjectC.Localization.Loc.Get("ui.esc_menu.button.rescue", rescueBtn.text);
                ProjectC.Localization.Loc.OnLocaleChanged += () => rescueBtn.text = ProjectC.Localization.Loc.Get("ui.esc_menu.button.rescue");
            }

            // ВЫХОД В МЕНЮ
            var exitBtn = rootPanel.Q<Button>("esc-exit-btn");
            if (exitBtn != null)
            {
                exitBtn.clicked += OnExitToMenuClicked;
                exitBtn.text = ProjectC.Localization.Loc.Get("ui.esc_menu.button.exit", exitBtn.text);
                ProjectC.Localization.Loc.OnLocaleChanged += () => exitBtn.text = ProjectC.Localization.Loc.Get("ui.esc_menu.button.exit");
            }
        }

        // ==================== Public API (КРАСНЫЕ ЛИНИИ — НЕ МЕНЯТЬ СИГНАТУРЫ) ====================

        public void Toggle()
        {
            if (IsOpen()) { SetOpen(false); return; }
            // EscMenu не должен открываться в BootstrapScene (экран загрузки)
            if (!IsInGame()) return;
            SetOpen(true);
        }

        /// <summary>Игрок в игре: живая сессия и заспавненный локальный игрок.
        /// Загруженной WorldScene недостаточно: global-пилот оставляет её в памяти после
        /// «ВЫХОДА В МЕНЮ», и Esc-меню открывалось прямо в главном меню.</summary>
        private static bool IsInGame() => UIManager.HasLiveGameplaySession;
        public void Show() => SetOpen(true);
        public void Hide() => SetOpen(false);

        private void SetOpen(bool open)
        {
            if (!_built) EnsureBuilt();
            if (_root == null) return;
            _root.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            _root.pickingMode = open ? PickingMode.Position : PickingMode.Ignore;
            if (open)
            {
                UnityEngine.Cursor.lockState = CursorLockMode.None; UnityEngine.Cursor.visible = true;
                _root.MarkDirtyRepaint();
                _root.schedule.Execute(() => _root.MarkDirtyRepaint()).StartingIn(50);
                UIManager.EnsureExists().OpenPanel("EscMenu", 100, Hide, gameObject);
                // Возврат на корень при каждом открытии
                NavigateToRoot();
                // T-UI22 S2: фокус на первую кнопку корня — клавиатура готова сразу.
                _root.Q<Button>(null, "esc-btn")?.Focus();
            }
            else
            {
                ProjectC.UI.Client.CustomDropdown.CloseAllPopups();
                // T-UI22 S1: закрытие снимает панель со стека (раньше Hide этого не делал —
                // запись EscMenu оставалась, IsGameplayInputBlocked залипал при закрытом меню).
                // Курсором владеет только стек (UIManager.ClosePanel), не лочимся сами поверх соседей.
                if (UIManager.Instance != null && UIManager.Instance.IsPanelOpen("EscMenu"))
                    UIManager.Instance.ClosePanel("EscMenu");
            }
        }

        public bool IsOpen() => _built && _root != null && _root.style.display.value == DisplayStyle.Flex;

        // ==================== Submenu Navigation ====================

        /// <summary>Показать новый экран в esc-content, спрятав текущий.</summary>
        public void NavigateTo(VisualElement panel, string title = null)
        {
            if (panel == null) return;

            // Закрываем все открытые дропдауны перед сменой экрана
            ProjectC.UI.Client.CustomDropdown.CloseAllPopups();

            // Прячем текущий
            if (_currentPanel != null)
                _currentPanel.style.display = DisplayStyle.None;

            // Добавляем новый в ScrollView
            if (panel.parent != _contentScroll)
                _contentScroll.Add(panel);
            panel.style.display = DisplayStyle.Flex;
            panel.style.flexGrow = 1;

            _menuStack.Push(panel);
            _currentPanel = panel;

            if (title != null && _titleLabel != null)
                _titleLabel.text = ProjectC.Localization.Loc.Get(title, title);
            UpdateBackButton();

            // Stagger-анимация для кнопок/строк нового экрана
            AnimateEntrance(panel);
            // T-UI22 S2: фокус на первый контрол нового экрана (настройки/бинды — с клавиатуры).
            panel.Q<Button>()?.Focus();
        }

        private void AnimateEntrance(VisualElement panel)
        {
            // T-UI22 S1: reduced-motion — без stagger (элементы и так в видимом состоянии USS).
            if (ProjectC.UI.UiMotion.Reduced) return;
            var children = panel.Children();
            float delay = 0f;
            foreach (var child in children)
            {
                var childClass = child.ClassListContains("esc-btn") ? "esc-btn-stagger" : "esc-row-stagger";
                var visibleClass = child.ClassListContains("esc-btn") ? "esc-btn-visible" : "esc-row-visible";
                child.AddToClassList(childClass);
                float d = delay;
                child.schedule.Execute(() =>
                {
                    child.AddToClassList(visibleClass);
                }).StartingIn((long)(d * 1000));
                delay += 0.04f;
            }
        }

        /// <summary>Вернуться на уровень выше.</summary>
        public void NavigateBack()
        {
            if (_menuStack.Count <= 1) return;

            ProjectC.UI.Client.CustomDropdown.CloseAllPopups();

            var old = _menuStack.Pop();
            if (old != null) old.style.display = DisplayStyle.None;

            _currentPanel = _menuStack.Peek();
            if (_currentPanel != null)
                _currentPanel.style.display = DisplayStyle.Flex;

            if (_menuStack.Count == 1 && _titleLabel != null)
                _titleLabel.text = ProjectC.Localization.Loc.Get("ui.esc_menu.root_title");
            UpdateBackButton();
        }

        /// <summary>Сброс на корень меню.</summary>
        public void NavigateToRoot()
        {
            ProjectC.UI.Client.CustomDropdown.CloseAllPopups();
            while (_menuStack.Count > 1)
            {
                var old = _menuStack.Pop();
                if (old != null) old.style.display = DisplayStyle.None;
            }

            if (_menuStack.Count > 0)
            {
                _currentPanel = _menuStack.Peek();
                if (_currentPanel != null) _currentPanel.style.display = DisplayStyle.Flex;
            }

            if (_titleLabel != null) _titleLabel.text = ProjectC.Localization.Loc.Get("ui.esc_menu.root_title");
            UpdateBackButton();
        }

        private void UpdateBackButton()
        {
            if (_backBtn == null) return;
            _backBtn.style.display = _menuStack.Count > 1 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // ==================== Esc Handling ====================

        /// <summary>UIManager делегирует Esc только если мы в подменю (иначе CloseTopPanel сам всё сделает).</summary>
        public bool IsInSubmenu() => _menuStack.Count > 1;

        // ==================== Settings Submenu ====================

        private void NavigateToSettingsMenu()
        {
            var panel = new VisualElement();
            panel.style.flexDirection = FlexDirection.Column;

            var header = new Label("ui.esc_menu.title");
            ProjectC.Localization.Loc.Bind(header, "ui.esc_menu.title");
            header.AddToClassList("esc-section-header");
            panel.Add(header);

            panel.Add(MakeSettingsButton("ui.esc_menu.button.controls", OpenKeybindingsSubPage));
            panel.Add(MakeSettingsButton("ui.esc_menu.button.graphics", NavigateToGraphics));
            panel.Add(MakeSettingsButton("ui.esc_menu.button.audio", NavigateToAudio));
            panel.Add(MakeSettingsButton("ui.esc_menu.button.gameplay", NavigateToGameplay));

            NavigateTo(panel, "ui.esc_menu.settings");
        }

        private static Button MakeSettingsButton(string locKey, System.Action onClick)
        {
            var btn = new Button(onClick) { text = ProjectC.Localization.Loc.Get(locKey, locKey) };
            ProjectC.Localization.Loc.OnLocaleChanged += () => btn.text = ProjectC.Localization.Loc.Get(locKey);
            btn.AddToClassList("esc-btn");
            return btn;
        }

        // ==================== Placeholder Sub-pages (Этапы 3a-3d) ====================

        private void OpenKeybindingsSubPage()
        {
            var kbw = Settings.KeybindingsWindow.Instance;
            if (kbw == null)
            {
                Debug.LogError("[EscMenuWindow] KeybindingsWindow.Instance == null");
                return;
            }
            kbw.OnBackRequested = NavigateBack;
            var page = kbw.BuildEmbeddedContent();
            if (page != null)
                NavigateTo(page, "ui.esc_menu.controls");
        }

        private void NavigateToGraphics()
        {
            NavigateTo(GraphicsSettingsSection.Create(), "ui.esc_menu.graphics");
        }

        private void NavigateToAudio()
        {
            NavigateTo(AudioSettingsSection.Create(), "ui.esc_menu.audio");
        }

        private void NavigateToGameplay()
        {
            NavigateTo(GameplaySettingsSection.Create(), "ui.esc_menu.gameplay");
        }

        // ==================== Rescue ====================

        private void OnRescueClicked()
        {
            Debug.Log("[EscMenuWindow] Rescue requested");
            Hide();

            // Найти локального игрока
            if (NetworkManager.Singleton == null || NetworkManager.Singleton.LocalClient == null)
            {
                Debug.LogError("[EscMenuWindow] Rescue: no NetworkManager or LocalClient");
                return;
            }

            var playerObj = NetworkManager.Singleton.LocalClient.PlayerObject;
            if (playerObj == null)
            {
                Debug.LogError("[EscMenuWindow] Rescue: LocalClient.PlayerObject is null");
                return;
            }

            var tracker = playerObj.GetComponent<ProjectC.Player.PlayerRespawnTracker>();
            if (tracker == null)
            {
                Debug.LogError("[EscMenuWindow] Rescue: PlayerRespawnTracker not found on player");
                return;
            }

            tracker.ForceDefaultRespawnServerRpc();
        }

        // ==================== Exit to Menu ====================

        private void OnExitToMenuClicked()
        {
            ShowExitConfirmation();
        }

        private void ShowExitConfirmation()
        {
            var panel = new VisualElement();
            panel.style.flexDirection = FlexDirection.Column;
            panel.style.alignItems = Align.Center;
            panel.style.justifyContent = Justify.Center;
            panel.style.flexGrow = 1;

            var message = new Label("ui.esc_menu.exit_confirm");
            ProjectC.Localization.Loc.Bind(message, "ui.esc_menu.exit_confirm");
            message.style.color = new Color(0.85f, 0.85f, 0.85f);
            message.style.fontSize = 18; // T-UI22 S2: ×1.33 под единый PanelSettings 1920×1080
            message.style.marginBottom = 27;
            message.style.unityTextAlign = TextAnchor.MiddleCenter;
            message.style.whiteSpace = WhiteSpace.Normal;
            panel.Add(message);

            var btnRow = new VisualElement();
            btnRow.style.flexDirection = FlexDirection.Row;
            btnRow.style.justifyContent = Justify.Center;

            var confirmBtn = new Button(ExecuteExitToMenu) { text = ProjectC.Localization.Loc.Get("ui.esc_menu.button.confirm_exit") };
            confirmBtn.AddToClassList("esc-btn");
            confirmBtn.AddToClassList("esc-btn-warning");
            confirmBtn.style.width = 187; // T-UI22 S2: ×1.33 под единый PanelSettings 1920×1080
            confirmBtn.style.marginRight = 16;
            btnRow.Add(confirmBtn);

            var cancelBtn = new Button(NavigateBack) { text = ProjectC.Localization.Loc.Get("ui.esc_menu.button.cancel") };
            cancelBtn.AddToClassList("esc-btn");
            cancelBtn.style.width = 187;
            btnRow.Add(cancelBtn);

            panel.Add(btnRow);

            NavigateTo(panel, "ui.esc_menu.exit");
        }

        private void ExecuteExitToMenu()
        {
            if (_exitInProgress) return;
            _exitInProgress = true;

            Debug.Log("[EscMenuWindow] Exit to menu confirmed");

            // Сначала закрываем EscMenu, затем ждём полного завершения NGO shutdown
            // и выгружаем additive WorldScene через штатный lifecycle.
            Hide();

            var networkController = FindAnyObjectByType<ProjectC.Core.NetworkManagerController>();
            if (networkController != null)
            {
                networkController.ShutdownForMainMenu(OnReturnedToMainMenu, OnExitToMenuBlocked);
                return;
            }

            // Fallback для случаев, когда контроллер уже уничтожен.
            var sceneLoader = ProjectC.World.Scene.ClientSceneLoader.Instance;
            if (sceneLoader != null)
            {
                sceneLoader.ResetForMainMenu(OnReturnedToMainMenu);
                return;
            }

            OnReturnedToMainMenu();
        }

        private void OnExitToMenuBlocked(string reason)
        {
            _exitInProgress = false;
            Debug.LogWarning("[EscMenuWindow] Session remains active: final checkpoint was not confirmed. " + reason);
            Show(); // Existing menu only: no automatic abandon or false 'returned to main menu' callback.
        }

        private void OnReturnedToMainMenu()
        {
            _exitInProgress = false;

            // T-UI22 S2: живое главное меню — PCMM-хост (ProjectCMainMenuUiHost.Show).
            // Раньше звали отключённый в Bootstrap легаси MainMenuWindow и показ зависел
            // от handoff-костыля MenuBridge. Ищем хост по имени типа (без жёсткой ссылки на мод).
            System.Type hostType = null;
            foreach (var asm in System.AppDomain.CurrentDomain.GetAssemblies())
            {
                try { foreach (var t in asm.GetTypes()) if (t.Name == "ProjectCMainMenuUiHost") { hostType = t; break; } }
                catch (System.Exception) { }
                if (hostType != null) break;
            }
            if (hostType != null)
            {
                var hosts = FindObjectsByType(hostType, FindObjectsInactive.Include, FindObjectsSortMode.None);
                if (hosts != null && hosts.Length > 0)
                {
                    hostType.GetMethod("Show", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)?.Invoke(hosts[0], null);
                    Debug.Log("[EscMenuWindow] Returned to main menu (PCMM host shown); host lifecycle is idle");
                    return;
                }
            }

            var mainMenu = FindAnyObjectByType<ProjectC.UI.MainMenu.MainMenuWindow>();
            if (mainMenu != null)
            {
                mainMenu.Show();
                Debug.Log("[EscMenuWindow] Returned to main menu (legacy fallback); host lifecycle is idle");
            }
            else
            {
                Debug.LogWarning("[EscMenuWindow] No main menu host found after returning to menu");
            }
        }
    }
}
