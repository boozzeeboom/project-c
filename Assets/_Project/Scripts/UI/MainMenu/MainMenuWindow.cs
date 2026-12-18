// Project C: Main Menu — replaces NetworkTestCanvas with full-featured main menu.
// UI Toolkit based, same pattern as EscMenuWindow: UIDocument + stack navigation.
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UIElements;
using UnityEngine.Localization.Settings;
using ProjectC.Core;
using ProjectC.Localization;
using ProjectC.UI.Client;
using ProjectC.UI.EscMenu;

namespace ProjectC.UI.MainMenu
{
    [RequireComponent(typeof(UIDocument))]
    public class MainMenuWindow : MonoBehaviour
    {
        [Header("UI Assets")]
        [SerializeField] private VisualTreeAsset mainUxml;
        [SerializeField] private StyleSheet mainUss;

        [Header("Version")]
        [Tooltip("Номер версии, подставляется в локализованную строку ui.main_menu.subtitle (например 0.1.0).")]
        [SerializeField] private string versionText = "0.1";

        [Header("Remote Changelog")]
        [Tooltip("Raw GitHub URL of docs/changelogs.md. New entries should be added at the top of the file.")]
        [SerializeField] private string changelogUrl = "https://raw.githubusercontent.com/boozzeeboom/project-c/main/docs/changelogs.md";
        [SerializeField] private int changelogTimeoutSeconds = 8;

        private const string CurrentChangelogUrl = "https://raw.githubusercontent.com/boozzeeboom/project-c/main/docs/changelogs.md";
        private const string LegacyChangelogSuffix = "/docs/UI/MainMenu/changelogs.md";
        private const string FirstLaunchDisclaimerAcceptedKey = "ProjectC.MainMenu.FirstLaunchDisclaimerAccepted";

        private UIDocument _doc;
        private VisualElement _root;
        private VisualElement _contentWindow;
        private bool _built;

        private VisualElement _rootButtons;
        private VisualElement _ipPanel;
        private TextField _ipField;
        private Button _hostBtn, _connectBtn, _settingsBtn, _quitBtn;
        private Button _ipConnectBtn, _ipBackBtn;
        private Label _titleLabel, _subtitleLabel;
        private CustomDropdown _langDropdown;

        private ScrollView _changelogScroll;
        private Label _changelogStatusLabel;
        private Button _changelogRefreshButton;
        private Coroutine _changelogCoroutine;

        private VisualElement _firstLaunchDisclaimerOverlay;

        private Label _debugStatusLabel;
        private Button _debugDeleteAllBtn;
        private Button _debugDeletePositionBtn;
        private Button _debugDeleteInventoryBtn;
        private Button _debugDeleteProgressionBtn;
        private Button _debugDeleteCustomisationBtn;
        private Button _debugDeleteQuestsBtn;
        private Button _debugDeleteSkillsBtn;
        private Button _debugDeleteKeysBtn;
        private Button _debugDeleteTimeBtn;
        private Button _debugDeleteTradeBtn;
        private Button _debugDeleteVoxelMineBtn;

        private readonly Stack<VisualElement> _menuStack = new Stack<VisualElement>();
        private VisualElement _currentPanel;

        private void Awake() { _doc = GetComponent<UIDocument>(); }
        private void OnEnable() { EnsureBuilt(); }
        private void Start() { EnsureBuilt(); Show(); ShowFirstLaunchDisclaimerIfNeeded(); RefreshChangelog(); }

        public void EnsureBuilt()
        {
            if (_built) return;
            if (_doc == null || _doc.rootVisualElement == null) return;

            if (mainUxml == null) mainUxml = Resources.Load<VisualTreeAsset>("UI/MainMenuWindow");
            if (mainUss == null) mainUss = Resources.Load<StyleSheet>("UI/MainMenuStyles");
            if (mainUxml == null) { Debug.LogError("[MainMenuWindow] UXML not found"); return; }

            _doc.rootVisualElement.Clear();
            if (mainUss != null) _doc.rootVisualElement.styleSheets.Add(mainUss);
            var sUss = Resources.Load<StyleSheet>("UI/EscMenuSettingsStyles");
            if (sUss != null) _doc.rootVisualElement.styleSheets.Add(sUss);
            _root = mainUxml.CloneTree();
            _root.style.position = Position.Absolute;
            _root.style.left = 0; _root.style.top = 0; _root.style.right = 0; _root.style.bottom = 0;
            _doc.rootVisualElement.Add(_root);

            _contentWindow = _root.Q<VisualElement>("main-menu-window");
            _titleLabel = _root.Q<Label>("main-menu-title");
            _subtitleLabel = _root.Q<Label>("main-menu-subtitle");
            _rootButtons = _root.Q<VisualElement>("main-menu-buttons");
            _ipPanel = _root.Q<VisualElement>("main-ip-panel");
            _ipField = _root.Q<TextField>("main-ip-field");
            _hostBtn = _root.Q<Button>("main-host-btn");
            _connectBtn = _root.Q<Button>("main-connect-btn");
            _settingsBtn = _root.Q<Button>("main-settings-btn");
            _quitBtn = _root.Q<Button>("main-quit-btn");
            _ipConnectBtn = _root.Q<Button>("main-ip-connect-btn");
            _ipBackBtn = _root.Q<Button>("main-ip-back-btn");

            _debugStatusLabel = _root.Q<Label>("main-debug-status");
            _debugDeleteAllBtn = _root.Q<Button>("main-debug-delete-all-btn");
            _debugDeletePositionBtn = _root.Q<Button>("main-debug-delete-position-btn");
            _debugDeleteInventoryBtn = _root.Q<Button>("main-debug-delete-inventory-btn");
            _debugDeleteProgressionBtn = _root.Q<Button>("main-debug-delete-progression-btn");
            _debugDeleteCustomisationBtn = _root.Q<Button>("main-debug-delete-customisation-btn");
            _debugDeleteQuestsBtn = _root.Q<Button>("main-debug-delete-quests-btn");
            _debugDeleteSkillsBtn = _root.Q<Button>("main-debug-delete-skills-btn");
            _debugDeleteKeysBtn = _root.Q<Button>("main-debug-delete-keys-btn");
            _debugDeleteTimeBtn = _root.Q<Button>("main-debug-delete-time-btn");
            _debugDeleteTradeBtn = _root.Q<Button>("main-debug-delete-trade-btn");
            _debugDeleteVoxelMineBtn = _root.Q<Button>("main-debug-delete-voxel-mine-btn");
            _changelogScroll = _root.Q<ScrollView>("main-changelog-scroll");
            _changelogStatusLabel = _root.Q<Label>("main-changelog-status");
            _changelogRefreshButton = _root.Q<Button>("main-changelog-refresh-btn");

            if (_hostBtn != null) _hostBtn.clicked += OnHostClicked;
            if (_connectBtn != null) _connectBtn.clicked += OnConnectClicked;
            if (_settingsBtn != null) _settingsBtn.clicked += OnSettingsClicked;
            if (_quitBtn != null) _quitBtn.clicked += OnQuitClicked;
            if (_ipConnectBtn != null) _ipConnectBtn.clicked += OnIpConnectClicked;
            if (_ipBackBtn != null) _ipBackBtn.clicked += NavigateToRoot;
            if (_ipField != null) _ipField.value = "127.0.0.1";

            if (_debugDeleteAllBtn != null) _debugDeleteAllBtn.clicked += OnDebugDeleteAllClicked;
            if (_debugDeletePositionBtn != null) _debugDeletePositionBtn.clicked += OnDebugDeletePositionClicked;
            if (_debugDeleteInventoryBtn != null) _debugDeleteInventoryBtn.clicked += OnDebugDeleteInventoryClicked;
            if (_debugDeleteProgressionBtn != null) _debugDeleteProgressionBtn.clicked += OnDebugDeleteProgressionClicked;
            if (_debugDeleteCustomisationBtn != null) _debugDeleteCustomisationBtn.clicked += OnDebugDeleteCustomisationClicked;
            if (_debugDeleteQuestsBtn != null) _debugDeleteQuestsBtn.clicked += OnDebugDeleteQuestsClicked;
            if (_debugDeleteSkillsBtn != null) _debugDeleteSkillsBtn.clicked += OnDebugDeleteSkillsClicked;
            if (_debugDeleteKeysBtn != null) _debugDeleteKeysBtn.clicked += OnDebugDeleteKeysClicked;
            if (_debugDeleteTimeBtn != null) _debugDeleteTimeBtn.clicked += OnDebugDeleteTimeClicked;
            if (_debugDeleteTradeBtn != null) _debugDeleteTradeBtn.clicked += OnDebugDeleteTradeClicked;
            if (_debugDeleteVoxelMineBtn != null) _debugDeleteVoxelMineBtn.clicked += OnDebugDeleteVoxelMineClicked;
            if (_changelogRefreshButton != null) _changelogRefreshButton.clicked += RefreshChangelog;

            LocalizeAll();
            BuildLanguageSelector();
            BuildLinkButtons();

            if (_rootButtons != null)
            {
                _rootButtons.style.display = DisplayStyle.Flex;
                _menuStack.Push(_rootButtons);
                _currentPanel = _rootButtons;
            }

            _built = true;
            Debug.Log("[MainMenuWindow] Built.");
        }

        private void LocalizeAll()
        {
            if (_titleLabel != null) Loc.Bind(_titleLabel, "ui.main_menu.title", _titleLabel.text);
            if (_subtitleLabel != null) Loc.BindFormat(_subtitleLabel, "ui.main_menu.subtitle", _subtitleLabel.text, versionText);
            if (_hostBtn != null) Loc.Bind(_hostBtn, "ui.main_menu.button.host", _hostBtn.text);
            if (_connectBtn != null) Loc.Bind(_connectBtn, "ui.main_menu.button.connect", _connectBtn.text);
            if (_settingsBtn != null) Loc.Bind(_settingsBtn, "ui.main_menu.button.settings", _settingsBtn.text);
            if (_quitBtn != null) Loc.Bind(_quitBtn, "ui.main_menu.button.quit", _quitBtn.text);
            if (_ipConnectBtn != null) Loc.Bind(_ipConnectBtn, "ui.main_menu.button.ip_connect", _ipConnectBtn.text);
            if (_ipBackBtn != null) Loc.Bind(_ipBackBtn, "ui.main_menu.button.back", _ipBackBtn.text);
        }

        private void BuildLanguageSelector()
        {
            var container = _root.Q<VisualElement>("main-lang-selector");
            if (container == null)
            {
                Debug.LogWarning("[MainMenuWindow] main-lang-selector not found in UXML.");
                return;
            }

            _langDropdown = new CustomDropdown();
            var choices = new List<string>();
            foreach (var entry in LocaleSelector.Locales)
                choices.Add(entry.nativeName);

            _langDropdown.SetChoices(choices, LocaleIndexForCode(SettingsManager.Locale));
            _langDropdown.OnSelectionChanged += idx =>
            {
                if (idx < 0 || idx >= LocaleSelector.Locales.Length) return;
                LocaleSelector.SetLocale(LocaleSelector.Locales[idx].code);
            };
            container.Add(_langDropdown);

            Loc.OnLocaleChanged += OnLocaleChangedSync;
            Debug.Log("[MainMenuWindow] Language selector built.");
        }

        private void BuildLinkButtons()
        {
            var container = _root.Q<VisualElement>("main-links");
            if (container == null)
            {
                Debug.LogWarning("[MainMenuWindow] main-links not found in UXML.");
                return;
            }

            var links = new (string label, string url)[]
            {
                ("THEGRAVITY.RU", "https://thegravity.ru"),
                ("PROJECT C", "https://thegravity.ru/project-c/"),
                ("GITHUB", "https://github.com/boozzeeboom/project-c"),
                ("TELEGRAM", "https://t.me/thegravity_ru"),
                ("VK", "https://vk.ru/thegravity_ru"),
            };

            foreach (var (label, url) in links)
            {
                var urlCopy = url;
                var btn = new Button(() => Application.OpenURL(urlCopy));
                btn.text = label;
                btn.tooltip = urlCopy;
                btn.AddToClassList("main-link-btn");
                container.Add(btn);
            }
        }

        private void ShowFirstLaunchDisclaimerIfNeeded()
        {
            if (PlayerPrefs.GetInt(FirstLaunchDisclaimerAcceptedKey, 0) == 1)
                return;

            if (_firstLaunchDisclaimerOverlay == null)
                BuildFirstLaunchDisclaimer();

            if (_firstLaunchDisclaimerOverlay == null)
                return;

            _firstLaunchDisclaimerOverlay.style.display = DisplayStyle.Flex;
            _firstLaunchDisclaimerOverlay.pickingMode = PickingMode.Position;
        }

        private void BuildFirstLaunchDisclaimer()
        {
            if (_root == null)
                return;

            _firstLaunchDisclaimerOverlay = new VisualElement
            {
                name = "main-first-launch-disclaimer-overlay"
            };
            _firstLaunchDisclaimerOverlay.AddToClassList("main-first-launch-disclaimer-overlay");

            var panel = new VisualElement
            {
                name = "main-first-launch-disclaimer-panel"
            };
            panel.AddToClassList("main-first-launch-disclaimer-panel");

            var title = new Label
            {
                name = "main-first-launch-disclaimer-title"
            };
            title.AddToClassList("main-first-launch-disclaimer-title");
            Loc.Bind(title, "ui.main_menu.disclaimer.title", "ДИСКЛЕЙМЕР");
            panel.Add(title);

            var body = new Label
            {
                name = "main-first-launch-disclaimer-body"
            };
            body.AddToClassList("main-first-launch-disclaimer-body");
            Loc.Bind(body, "ui.main_menu.disclaimer.body", "Я делаю эту игру в одиночку и понимаю, что до версии 0.5.0 она может быть неиграбельной end-to-end.\n\nСпасибо за понимание и терпение.");
            panel.Add(body);

            var okButton = new Button(OnFirstLaunchDisclaimerAccepted)
            {
                name = "main-first-launch-disclaimer-ok"
            };
            okButton.AddToClassList("main-menu-btn");
            okButton.AddToClassList("main-first-launch-disclaimer-ok");
            Loc.Bind(okButton, "ui.main_menu.disclaimer.ok", "OK");
            panel.Add(okButton);

            _firstLaunchDisclaimerOverlay.Add(panel);
            _root.Add(_firstLaunchDisclaimerOverlay);
            _firstLaunchDisclaimerOverlay.style.display = DisplayStyle.None;
            _firstLaunchDisclaimerOverlay.pickingMode = PickingMode.Ignore;
        }

        private void OnFirstLaunchDisclaimerAccepted()
        {
            PlayerPrefs.SetInt(FirstLaunchDisclaimerAcceptedKey, 1);
            PlayerPrefs.Save();

            if (_firstLaunchDisclaimerOverlay == null)
                return;

            _firstLaunchDisclaimerOverlay.style.display = DisplayStyle.None;
            _firstLaunchDisclaimerOverlay.pickingMode = PickingMode.Ignore;
        }

        private void RefreshChangelog()
        {
            var url = ResolveChangelogUrl();
            if (_changelogScroll == null || string.IsNullOrWhiteSpace(url)) return;
            if (_changelogCoroutine != null) StopCoroutine(_changelogCoroutine);
            _changelogCoroutine = StartCoroutine(LoadChangelogCoroutine(url));
        }

        private IEnumerator LoadChangelogCoroutine(string url)
        {
            SetChangelogStatus("Загрузка…");
            using (var request = UnityWebRequest.Get(url))
            {
                request.timeout = Mathf.Max(1, changelogTimeoutSeconds);
                yield return request.SendWebRequest();

                if (request.result != UnityWebRequest.Result.Success)
                {
                    var reason = string.IsNullOrEmpty(request.error)
                        ? $"HTTP {request.responseCode}"
                        : request.error;
                    SetChangelogStatus("Не удалось загрузить changelog");
                    RenderChangelogError($"Проверьте соединение с GitHub.\n{reason}");
                    Debug.LogWarning($"[MainMenuWindow] Changelog request failed ({url}): {reason}");
                }
                else
                {
                    RenderChangelog(request.downloadHandler.text);
                    SetChangelogStatus("Обновлено из GitHub");
                }
            }

            _changelogCoroutine = null;
        }

        private string ResolveChangelogUrl()
        {
            if (string.IsNullOrWhiteSpace(changelogUrl)
                || changelogUrl.EndsWith(LegacyChangelogSuffix, StringComparison.OrdinalIgnoreCase))
                return CurrentChangelogUrl;

            return changelogUrl;
        }

        private void RenderChangelog(string markdown)
        {
            var content = _changelogScroll?.contentContainer;
            if (content == null) return;

            content.Clear();
            var lines = (markdown ?? string.Empty)
                .Replace("\r\n", "\n")
                .Replace('\r', '\n')
                .Split('\n');

            foreach (var rawLine in lines)
            {
                var line = rawLine.Trim();
                if (string.IsNullOrEmpty(line))
                {
                    var spacer = new VisualElement();
                    spacer.AddToClassList("main-changelog-spacer");
                    content.Add(spacer);
                    continue;
                }

                if (line.StartsWith("---", StringComparison.Ordinal))
                {
                    var divider = new VisualElement();
                    divider.AddToClassList("main-changelog-divider");
                    content.Add(divider);
                    continue;
                }

                if (line.StartsWith("#", StringComparison.Ordinal))
                {
                    AddChangelogLabel(content, NormalizeChangelogText(line.TrimStart('#').Trim()), "main-changelog-heading");
                    continue;
                }

                var className = "main-changelog-text";
                if (line.StartsWith("•", StringComparison.Ordinal) || line.StartsWith("- ", StringComparison.Ordinal))
                    className = "main-changelog-bullet";
                else if (line.StartsWith("✅", StringComparison.Ordinal)
                         || line.StartsWith("➡", StringComparison.Ordinal)
                         || line.StartsWith("🚢", StringComparison.Ordinal)
                         || line.StartsWith("⚔", StringComparison.Ordinal)
                         || line.StartsWith("🎧", StringComparison.Ordinal)
                         || line.StartsWith("🖥", StringComparison.Ordinal)
                         || line.StartsWith("🤝", StringComparison.Ordinal)
                         || line.StartsWith("🌐", StringComparison.Ordinal)
                         || line.StartsWith("🏆", StringComparison.Ordinal))
                    className = "main-changelog-milestone";

                AddChangelogLabel(content, NormalizeChangelogText(line), className);
            }
        }

        private void RenderChangelogError(string message)
        {
            var content = _changelogScroll?.contentContainer;
            if (content == null) return;
            content.Clear();
            AddChangelogLabel(content, message, "main-changelog-error");
        }

        private void AddChangelogLabel(VisualElement parent, string text, string className)
        {
            var label = new Label(text);
            label.AddToClassList(className);
            parent.Add(label);
        }

        private static string NormalizeChangelogText(string text)
        {
            return text.Replace("**", string.Empty)
                       .Replace("__", string.Empty)
                       .Replace("`", string.Empty);
        }

        private void SetChangelogStatus(string message)
        {
            if (_changelogStatusLabel != null) _changelogStatusLabel.text = message;
        }

        private int LocaleIndexForCode(string code)
        {
            if (string.IsNullOrEmpty(code)) return 0;
            for (int i = 0; i < LocaleSelector.Locales.Length; i++)
                if (LocaleSelector.Locales[i].code.Equals(code, StringComparison.OrdinalIgnoreCase))
                    return i;
            return 0;
        }

        private void OnLocaleChangedSync()
        {
            if (_langDropdown == null) return;
            var code = LocalizationSettings.SelectedLocale != null
                ? LocalizationSettings.SelectedLocale.Identifier.Code
                : SettingsManager.Locale;
            _langDropdown.SetSelectedIndex(LocaleIndexForCode(code), fireEvent: false);
        }

        private void OnDestroy()
        {
            Loc.OnLocaleChanged -= OnLocaleChangedSync;
            if (_langDropdown != null) _langDropdown.Cleanup();
            if (_changelogRefreshButton != null) _changelogRefreshButton.clicked -= RefreshChangelog;
            if (_changelogCoroutine != null) StopCoroutine(_changelogCoroutine);
        }

        public void Show()
        {
            if (!_built) EnsureBuilt();
            if (_root == null) return;

            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
            _root.style.display = DisplayStyle.Flex;
            _root.pickingMode = PickingMode.Position;
            NavigateToRoot();
        }
        public void Hide() { if (_root == null) return; _root.style.display = DisplayStyle.None; _root.pickingMode = PickingMode.Ignore; }

        private void NavigateTo(VisualElement panel)
        {
            if (panel == null) return;
            if (_currentPanel != null) _currentPanel.style.display = DisplayStyle.None;
            SetHeaderVisible(false);
            if (panel.parent != _contentWindow && _contentWindow != null) _contentWindow.Add(panel);
            panel.style.display = DisplayStyle.Flex;
            _menuStack.Push(panel);
            _currentPanel = panel;
        }

        private void NavigateToRoot()
        {
            while (_menuStack.Count > 1) { var old = _menuStack.Pop(); if (old != null) old.style.display = DisplayStyle.None; }
            if (_menuStack.Count > 0) { _currentPanel = _menuStack.Peek(); if (_currentPanel != null) _currentPanel.style.display = DisplayStyle.Flex; }
            SetHeaderVisible(true);
        }

        private void SetHeaderVisible(bool v)
        {
            var d = v ? DisplayStyle.Flex : DisplayStyle.None;
            if (_titleLabel != null) _titleLabel.style.display = d;
            if (_subtitleLabel != null) _subtitleLabel.style.display = d;
        }

        private void SetDebugStatus(string message)
        {
            if (_debugStatusLabel != null) _debugStatusLabel.text = message;
            Debug.Log($"[MainMenuWindow] {message}");
        }

        private void OnDebugDeleteAllClicked() => SetDebugStatus(PersistenceDebugTools.DeleteAllSaves());
        private void OnDebugDeletePositionClicked() => SetDebugStatus(PersistenceDebugTools.DeleteCharacterPositionSaves());
        private void OnDebugDeleteInventoryClicked() => SetDebugStatus(PersistenceDebugTools.DeleteCharacterInventory());
        private void OnDebugDeleteProgressionClicked() => SetDebugStatus(PersistenceDebugTools.DeleteCharacterProgression());
        private void OnDebugDeleteCustomisationClicked() => SetDebugStatus(PersistenceDebugTools.DeleteCharacterCustomisation());
        private void OnDebugDeleteQuestsClicked() => SetDebugStatus(PersistenceDebugTools.DeleteQuestSaves());
        private void OnDebugDeleteSkillsClicked() => SetDebugStatus(PersistenceDebugTools.DeleteSkillBindingSaves());
        private void OnDebugDeleteKeysClicked() => SetDebugStatus(PersistenceDebugTools.DeleteKeyInstanceSaves());
        private void OnDebugDeleteTimeClicked() => SetDebugStatus(PersistenceDebugTools.DeleteWorldTimeSaves());
        private void OnDebugDeleteTradeClicked() => SetDebugStatus(PersistenceDebugTools.DeleteTradeSaves());
        private void OnDebugDeleteVoxelMineClicked() => SetDebugStatus(PersistenceDebugTools.DeleteVoxelMineSaves());

        private void OnHostClicked()
        {
            var pilot = FindAnyObjectByType<ProjectC.World.FloatingOrigin.Pilot.GlobalMotionPilotRuntime>();
            if (pilot != null && pilot.isActiveAndEnabled)
            {
                pilot.StartPilotHost();
                return;
            }

            var n = FindAnyObjectByType<NetworkManagerController>();
            if (n != null) { n.StartHost(); Hide(); }
            else Debug.LogError("[MainMenuWindow] NMC not found");
        }
        private void OnConnectClicked() { if (_ipPanel != null) { if (_ipField != null) _ipField.value = "127.0.0.1"; NavigateTo(_ipPanel); } }
        private void OnIpConnectClicked() { var ip = _ipField?.value?.Trim() ?? "127.0.0.1"; if (string.IsNullOrEmpty(ip)) ip = "127.0.0.1"; var n = FindAnyObjectByType<NetworkManagerController>(); if (n != null) { n.ConnectToServer(ip, 7777); Hide(); } else Debug.LogError("[MainMenuWindow] NMC not found"); }
        private void OnSettingsClicked() { NavigateTo(BuildSettingsPanel()); }
        private void OnQuitClicked() {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private VisualElement BuildSettingsPanel()
        {
            var panel = new VisualElement();
            panel.style.flexDirection = FlexDirection.Column;
            panel.style.alignItems = Align.Stretch;
            panel.style.width = 480;
            panel.style.backgroundColor = new Color(0.071f, 0.086f, 0.125f, 0.95f);
            panel.style.borderTopLeftRadius = 8; panel.style.borderTopRightRadius = 8;
            panel.style.borderBottomLeftRadius = 8; panel.style.borderBottomRightRadius = 8;
            panel.style.borderLeftWidth = 2; panel.style.borderRightWidth = 2;
            panel.style.borderTopWidth = 2; panel.style.borderBottomWidth = 2;
            var bc = new Color(0.314f, 0.392f, 0.549f);
            panel.style.borderLeftColor = bc; panel.style.borderRightColor = bc;
            panel.style.borderTopColor = bc; panel.style.borderBottomColor = bc;
            panel.style.paddingTop = 12; panel.style.paddingBottom = 16;
            panel.style.paddingLeft = 16; panel.style.paddingRight = 16;
            panel.style.maxHeight = 460;

            var headerRow = new VisualElement();
            headerRow.style.flexDirection = FlexDirection.Row;
            headerRow.style.alignItems = Align.Center;
            headerRow.style.marginBottom = 12;

            var backBtn = new Button(NavigateToRoot);
            Loc.Bind(backBtn, "ui.main_menu.button.back", "<- BACK");
            backBtn.AddToClassList("main-menu-btn"); backBtn.AddToClassList("main-menu-btn-back");
            backBtn.style.width = 100;
            headerRow.Add(backBtn);

            var st = new Label();
            Loc.Bind(st, "ui.esc_menu.root_title", "SETTINGS");
            st.style.color = new Color(0.863f, 0.863f, 0.863f);
            st.style.fontSize = 20; st.style.unityFontStyleAndWeight = FontStyle.Bold;
            st.style.unityTextAlign = TextAnchor.MiddleCenter; st.style.flexGrow = 1;
            headerRow.Add(st);
            panel.Add(headerRow);

            var scroll = new ScrollView();
            scroll.style.flexGrow = 1; scroll.style.width = Length.Percent(100);
            scroll.Add(GraphicsSettingsSection.Create());
            scroll.Add(AudioSettingsSection.Create());
            scroll.Add(GameplaySettingsSection.Create());
            panel.Add(scroll);
            return panel;
        }
    }
}
